using System;
using System.Collections.Generic;
using System.Text;

namespace CtrlZed.Logic.Save
{
    public enum SaveImportResult
    {
        Ok,
        /// <summary>Nothing was pasted.</summary>
        Empty,
        /// <summary>Doesn't start with the CTRL-ZED save header.</summary>
        NotASave,
        /// <summary>Header is fine but the text was cut or changed (checksum mismatch, bad base64).</summary>
        Damaged,
        /// <summary>Made by a newer version of the game.</summary>
        TooNew,
        /// <summary>The save inside could not be read.</summary>
        Unreadable,
    }

    /// <summary>
    /// Turns a save into a single line of text the player can copy to a file or the clipboard (Settings ›
    /// Account › Backups), and checks such text before it replaces a slot.
    /// Format: <c>CTRLZED1.</c> + base64 of the save JSON + <c>.</c> + 8-digit checksum of the JSON.
    /// The checksum catches cut or mistyped text; it is not meant to stop editing.
    /// </summary>
    public static class SaveTransfer
    {
        public const string Header = "CTRLZED1.";

        public static string Export(SaveDataV2 data, ISaveSerializer serializer)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (serializer == null) throw new ArgumentNullException(nameof(serializer));
            string json = serializer.Serialize(data);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            return Header + Convert.ToBase64String(bytes) + "." + Checksum(bytes).ToString("x8");
        }

        /// <summary>
        /// Reads exported text. On Ok, <paramref name="data"/> is repaired (<see cref="SaveDataV2Extensions.Validate"/>)
        /// and its last-save time set to <paramref name="utcNow"/>, so importing never pays offline earnings.
        /// Spaces and line breaks added when the text was copied are ignored.
        /// </summary>
        public static SaveImportResult Import(string text, ISaveSerializer serializer, DateTime utcNow, out SaveDataV2 data)
        {
            data = null;
            if (serializer == null) throw new ArgumentNullException(nameof(serializer));
            if (string.IsNullOrWhiteSpace(text)) return SaveImportResult.Empty;

            string compact = RemoveWhitespace(text);
            if (!compact.StartsWith(Header, StringComparison.Ordinal)) return SaveImportResult.NotASave;

            string body = compact.Substring(Header.Length);
            int dot = body.LastIndexOf('.');
            if (dot <= 0 || dot == body.Length - 1) return SaveImportResult.Damaged;

            byte[] bytes;
            try { bytes = Convert.FromBase64String(body.Substring(0, dot)); }
            catch (FormatException) { return SaveImportResult.Damaged; }

            string sum = body.Substring(dot + 1);
            if (!string.Equals(sum, Checksum(bytes).ToString("x8"), StringComparison.OrdinalIgnoreCase)) return SaveImportResult.Damaged;

            SaveDataV2 parsed;
            try { parsed = serializer.Deserialize(Encoding.UTF8.GetString(bytes)); }
            catch (Exception) { return SaveImportResult.Unreadable; }
            if (parsed == null) return SaveImportResult.Unreadable;
            if (parsed.version > SaveDataV2.CurrentVersion) return SaveImportResult.TooNew;

            parsed.Validate();
            parsed.lastSaveUtcTicks = utcNow.Ticks;
            data = parsed;
            return SaveImportResult.Ok;
        }

        /// <summary>A sentence the screen can show for a failed import.</summary>
        public static string Describe(SaveImportResult result)
        {
            switch (result)
            {
                case SaveImportResult.Ok: return "Save loaded.";
                case SaveImportResult.Empty: return "Nothing to import. Copy a save code first.";
                case SaveImportResult.NotASave: return "That isn't a CTRL-ZED save code.";
                case SaveImportResult.Damaged: return "The save code is incomplete or was changed. Copy all of it and try again.";
                case SaveImportResult.TooNew: return "This save is from a newer version of the game.";
                default: return "The save inside the code could not be read.";
            }
        }

        private static string RemoveWhitespace(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
                if (!char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>32-bit FNV-1a.</summary>
        private static uint Checksum(IReadOnlyList<byte> bytes)
        {
            uint hash = 2166136261;
            for (int i = 0; i < bytes.Count; i++)
            {
                hash ^= bytes[i];
                hash *= 16777619;
            }
            return hash;
        }
    }
}
