using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Save
{
    /// <summary>
    /// Save format v2. Plain data only: public fields, Lists of [Serializable] entries,
    /// string IDs instead of asset references, so JsonUtility can round-trip it.
    /// </summary>
    [Serializable]
    public class SaveDataV2
    {
        public const int CurrentVersion = 2;

        public int version = CurrentVersion;

        // Currencies
        public long coins;
        public long drives;

        // Squad
        public List<string> unlockedClassIds = new List<string>();
        public List<ClassLevelsEntry> classLevels = new List<ClassLevelsEntry>();

        // OS
        public int osHealthLevel;
        public int osRegenLevel;
        public List<string> unlockedPerkIds = new List<string>();

        // Progress
        public List<string> clearedStageIds = new List<string>();
        public int bestEndlessWave;
        public bool completedFirstRun;

        /// <summary>UTC ticks of the last save (DateTime.Ticks of a UTC DateTime). 0 = never.</summary>
        public long lastSaveUtcTicks;

        public static readonly string[] StartingClassIds = { "defender", "enforcer" };

        /// <summary>A fresh profile: no currency, the two starting classes unlocked.</summary>
        public static SaveDataV2 CreateNew(DateTime utcNow)
        {
            var data = new SaveDataV2();
            data.unlockedClassIds.AddRange(StartingClassIds);
            data.lastSaveUtcTicks = ToUtcTicks(utcNow);
            return data;
        }

        /// <summary>Converts to UTC if the DateTime is marked Local; Unspecified is treated as already UTC.</summary>
        public static long ToUtcTicks(DateTime time)
        {
            return time.Kind == DateTimeKind.Local ? time.ToUniversalTime().Ticks : time.Ticks;
        }

        public DateTime LastSaveUtc()
        {
            return new DateTime(lastSaveUtcTicks, DateTimeKind.Utc);
        }
    }

    /// <summary>Per-class upgrade levels, keyed by a stable classId.</summary>
    [Serializable]
    public class ClassLevelsEntry
    {
        public string classId;
        public int attackLevel;
        public int healthLevel;
        public int defenseLevel;
        public int fireRateLevel;

        public ClassLevelsEntry() { }

        public ClassLevelsEntry(string classId)
        {
            this.classId = classId;
        }
    }
}
