using System;

namespace CtrlZed.Logic.Save
{
    /// <summary>
    /// Detects the save format of raw JSON and migrates legacy (v1) saves.
    /// Legacy saves have no "version" field; per the plan they become a fresh v2
    /// profile that keeps only the player's coins.
    /// JSON is inspected with a tiny top-level scanner (string- and nesting-aware),
    /// not a full parser, so it needs neither Unity nor a JSON library.
    /// </summary>
    public static class SaveMigration
    {
        public const int LegacyVersion = 1;

        /// <summary>
        /// Returns the top-level "version" number if it is 2 or higher, otherwise 1 (legacy).
        /// Empty or malformed text also returns 1.
        /// </summary>
        public static int DetectVersion(string json)
        {
            int root = FindRootObject(json);
            if (root < 0) return LegacyVersion;

            int valueIndex = FindValueOfKey(json, root, "version");
            if (valueIndex < 0) return LegacyVersion;

            long version;
            if (!TryParseInteger(json, valueIndex, out version)) return LegacyVersion;
            return version >= SaveDataV2.CurrentVersion && version <= int.MaxValue ? (int)version : LegacyVersion;
        }

        /// <summary>Reads playerData.coins from a legacy save. Returns 0 if absent, malformed or negative.</summary>
        public static long ExtractLegacyCoins(string legacyJson)
        {
            int root = FindRootObject(legacyJson);
            if (root < 0) return 0;

            int playerData = FindValueOfKey(legacyJson, root, "playerData");
            if (playerData < 0 || legacyJson[playerData] != '{') return 0;

            int coinsIndex = FindValueOfKey(legacyJson, playerData, "coins");
            if (coinsIndex < 0) return 0;

            long coins;
            if (!TryParseInteger(legacyJson, coinsIndex, out coins)) return 0;
            return Math.Max(0, coins);
        }

        /// <summary>A fresh v2 profile that keeps only the legacy coins.</summary>
        public static SaveDataV2 FromLegacy(long legacyCoins, DateTime utcNow)
        {
            var data = SaveDataV2.CreateNew(utcNow);
            data.coins = Math.Max(0, legacyCoins);
            return data;
        }

        /// <summary>Convenience: <see cref="ExtractLegacyCoins"/> then <see cref="FromLegacy"/>.</summary>
        public static SaveDataV2 FromLegacyJson(string legacyJson, DateTime utcNow)
        {
            return FromLegacy(ExtractLegacyCoins(legacyJson), utcNow);
        }

        // ---- minimal JSON scanning ----

        private static int FindRootObject(string json)
        {
            if (string.IsNullOrEmpty(json)) return -1;
            int i = SkipWhitespace(json, 0);
            return i < json.Length && json[i] == '{' ? i : -1;
        }

        /// <summary>
        /// Given the index of a '{', finds a direct child key (not nested deeper) and returns the
        /// index of the first non-whitespace character of its value, or -1.
        /// </summary>
        private static int FindValueOfKey(string json, int objectStart, string key)
        {
            int depth = 0;
            int i = objectStart;
            while (i < json.Length)
            {
                char c = json[i];
                if (c == '"')
                {
                    int start = i + 1;
                    int end = SkipString(json, i);
                    if (end < 0) return -1;
                    i = end;
                    if (depth == 1)
                    {
                        int next = SkipWhitespace(json, i);
                        if (next < json.Length && json[next] == ':'
                            && end - 1 - start == key.Length
                            && string.CompareOrdinal(json, start, key, 0, key.Length) == 0)
                        {
                            int value = SkipWhitespace(json, next + 1);
                            return value < json.Length ? value : -1;
                        }
                    }
                    continue;
                }
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']')
                {
                    depth--;
                    if (depth <= 0) return -1;
                }
                i++;
            }
            return -1;
        }

        /// <summary>Index is at an opening quote; returns the index just past the closing quote, or -1.</summary>
        private static int SkipString(string json, int quoteIndex)
        {
            for (int i = quoteIndex + 1; i < json.Length; i++)
            {
                if (json[i] == '\\') { i++; continue; }
                if (json[i] == '"') return i + 1;
            }
            return -1;
        }

        private static int SkipWhitespace(string json, int i)
        {
            while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == '﻿')) i++;
            return i;
        }

        /// <summary>Parses an optional '-' and digits; a fractional part (e.g. 20000.0) is truncated.</summary>
        private static bool TryParseInteger(string json, int i, out long value)
        {
            value = 0;
            bool negative = false;
            if (i < json.Length && json[i] == '-') { negative = true; i++; }
            int digits = 0;
            while (i < json.Length && json[i] >= '0' && json[i] <= '9')
            {
                int d = json[i] - '0';
                if (value > (long.MaxValue - d) / 10) value = long.MaxValue; // saturate
                else value = value * 10 + d;
                digits++;
                i++;
            }
            if (digits == 0) return false;
            if (negative) value = -value;
            return true;
        }
    }
}
