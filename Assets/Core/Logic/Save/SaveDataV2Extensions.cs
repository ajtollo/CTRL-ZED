using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Save
{
    /// <summary>
    /// Mutation helpers for <see cref="SaveDataV2"/>. Kept out of the data class so the
    /// serialized type stays plain fields. IDs are compared ordinally (case-sensitive).
    /// </summary>
    public static class SaveDataV2Extensions
    {
        /// <summary>Returns the levels entry for a class, adding a zeroed one if missing.</summary>
        public static ClassLevelsEntry GetOrCreateClassLevels(this SaveDataV2 data, string classId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrEmpty(classId)) throw new ArgumentException("classId is required", nameof(classId));

            if (data.classLevels == null) data.classLevels = new List<ClassLevelsEntry>();
            foreach (var entry in data.classLevels)
            {
                if (entry != null && entry.classId == classId) return entry;
            }

            var created = new ClassLevelsEntry(classId);
            data.classLevels.Add(created);
            return created;
        }

        public static bool IsStageCleared(this SaveDataV2 data, string stageId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return !string.IsNullOrEmpty(stageId) && data.clearedStageIds != null && data.clearedStageIds.Contains(stageId);
        }

        /// <summary>Marks a stage cleared. Returns true only on the first clear (useful for first-clear rewards).</summary>
        public static bool MarkStageCleared(this SaveDataV2 data, string stageId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrEmpty(stageId)) throw new ArgumentException("stageId is required", nameof(stageId));
            return AddUnique(ref data.clearedStageIds, stageId);
        }

        public static bool IsClassUnlocked(this SaveDataV2 data, string classId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return !string.IsNullOrEmpty(classId) && data.unlockedClassIds != null && data.unlockedClassIds.Contains(classId);
        }

        /// <summary>Unlocks a class. Returns false if it was already unlocked.</summary>
        public static bool UnlockClass(this SaveDataV2 data, string classId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrEmpty(classId)) throw new ArgumentException("classId is required", nameof(classId));
            return AddUnique(ref data.unlockedClassIds, classId);
        }

        public static bool IsPerkUnlocked(this SaveDataV2 data, string perkId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return !string.IsNullOrEmpty(perkId) && data.unlockedPerkIds != null && data.unlockedPerkIds.Contains(perkId);
        }

        /// <summary>Unlocks a perk. Returns false if it was already unlocked.</summary>
        public static bool UnlockPerk(this SaveDataV2 data, string perkId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrEmpty(perkId)) throw new ArgumentException("perkId is required", nameof(perkId));
            return AddUnique(ref data.unlockedPerkIds, perkId);
        }

        /// <summary>
        /// Repairs a loaded save in place: null lists, null/empty/duplicate IDs, duplicate or null
        /// class entries, negative numbers, out-of-range timestamp, wrong version.
        /// Returns a human-readable description of each repair (empty if the save was valid).
        /// </summary>
        public static List<string> Validate(this SaveDataV2 data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var repairs = new List<string>();

            if (data.version != SaveDataV2.CurrentVersion)
            {
                repairs.Add($"version was {data.version}, set to {SaveDataV2.CurrentVersion}");
                data.version = SaveDataV2.CurrentVersion;
            }

            data.coins = ClampNonNegative(data.coins, nameof(data.coins), repairs);
            data.drives = ClampNonNegative(data.drives, nameof(data.drives), repairs);
            data.osHealthLevel = ClampNonNegative(data.osHealthLevel, nameof(data.osHealthLevel), repairs);
            data.osRegenLevel = ClampNonNegative(data.osRegenLevel, nameof(data.osRegenLevel), repairs);
            data.bestEndlessWave = ClampNonNegative(data.bestEndlessWave, nameof(data.bestEndlessWave), repairs);

            if (data.lastSaveUtcTicks < 0 || data.lastSaveUtcTicks > DateTime.MaxValue.Ticks)
            {
                repairs.Add($"lastSaveUtcTicks was out of range ({data.lastSaveUtcTicks}), set to 0");
                data.lastSaveUtcTicks = 0;
            }

            RepairIdList(ref data.unlockedClassIds, nameof(data.unlockedClassIds), repairs);
            RepairIdList(ref data.unlockedPerkIds, nameof(data.unlockedPerkIds), repairs);
            RepairIdList(ref data.clearedStageIds, nameof(data.clearedStageIds), repairs);
            // Commander fields came later: older saves load them as zero/null, which is fine.
            data.parBeatenStageIds ??= new List<string>();
            data.achievementsUnlocked ??= new List<string>();
            data.achievementsClaimed ??= new List<string>();
            data.commanderXp = ClampNonNegative(data.commanderXp, nameof(data.commanderXp), repairs);
            data.totalKills = ClampNonNegative(data.totalKills, nameof(data.totalKills), repairs);
            data.patrolKills = ClampNonNegative(data.patrolKills, nameof(data.patrolKills), repairs);
            data.bossKills = ClampNonNegative(data.bossKills, nameof(data.bossKills), repairs);
            data.lifetimeCoins = ClampNonNegative(data.lifetimeCoins, nameof(data.lifetimeCoins), repairs);
            data.coinsSpent = ClampNonNegative(data.coinsSpent, nameof(data.coinsSpent), repairs);
            if (double.IsNaN(data.secondsPlayed) || double.IsInfinity(data.secondsPlayed) || data.secondsPlayed < 0) data.secondsPlayed = 0;
            if (data.createdUtcTicks < 0 || data.createdUtcTicks > DateTime.MaxValue.Ticks) data.createdUtcTicks = 0;

            if (data.unlockedClassIds.Count == 0)
            {
                data.unlockedClassIds.AddRange(SaveDataV2.StartingClassIds);
                repairs.Add("unlockedClassIds was empty, restored starting classes");
            }

            RepairClassLevels(data, repairs);
            return repairs;
        }

        private static bool AddUnique(ref List<string> list, string id)
        {
            if (list == null) list = new List<string>();
            if (list.Contains(id)) return false;
            list.Add(id);
            return true;
        }

        private static long ClampNonNegative(long value, string field, List<string> repairs)
        {
            if (value >= 0) return value;
            repairs.Add($"{field} was negative ({value}), set to 0");
            return 0;
        }

        private static int ClampNonNegative(int value, string field, List<string> repairs)
        {
            if (value >= 0) return value;
            repairs.Add($"{field} was negative ({value}), set to 0");
            return 0;
        }

        private static void RepairIdList(ref List<string> list, string field, List<string> repairs)
        {
            if (list == null)
            {
                list = new List<string>();
                repairs.Add($"{field} was null, set to empty list");
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                string id = list[i];
                if (string.IsNullOrEmpty(id))
                {
                    repairs.Add($"{field}[{i}] was null or empty, removed");
                    list.RemoveAt(i--);
                }
                else if (!seen.Add(id))
                {
                    repairs.Add($"{field} had duplicate '{id}', removed");
                    list.RemoveAt(i--);
                }
            }
        }

        private static void RepairClassLevels(SaveDataV2 data, List<string> repairs)
        {
            if (data.classLevels == null)
            {
                data.classLevels = new List<ClassLevelsEntry>();
                repairs.Add("classLevels was null, set to empty list");
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < data.classLevels.Count; i++)
            {
                var entry = data.classLevels[i];
                if (entry == null || string.IsNullOrEmpty(entry.classId))
                {
                    repairs.Add($"classLevels[{i}] was null or had no classId, removed");
                    data.classLevels.RemoveAt(i--);
                    continue;
                }
                if (!seen.Add(entry.classId))
                {
                    repairs.Add($"classLevels had duplicate '{entry.classId}', removed (kept first)");
                    data.classLevels.RemoveAt(i--);
                    continue;
                }

                string prefix = $"classLevels['{entry.classId}'].";
                entry.attackLevel = ClampNonNegative(entry.attackLevel, prefix + nameof(entry.attackLevel), repairs);
                entry.healthLevel = ClampNonNegative(entry.healthLevel, prefix + nameof(entry.healthLevel), repairs);
                entry.defenseLevel = ClampNonNegative(entry.defenseLevel, prefix + nameof(entry.defenseLevel), repairs);
                entry.fireRateLevel = ClampNonNegative(entry.fireRateLevel, prefix + nameof(entry.fireRateLevel), repairs);
            }
        }
    }
}
