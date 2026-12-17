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
        public bool tutorialDone;
        /// <summary>Ids of first-visit intros the player has seen (one per tab or screen; ids chosen by the UI).</summary>
        public List<string> introsSeen = new List<string>();
        /// <summary>Cleared stage the hub patrol fights on; empty = furthest cleared stage.</summary>
        public string patrolStageId;

        // Campaign selection and speed-run records
        public string selectedStageId;
        public List<StageTimeEntry> stageBestTimes = new List<StageTimeEntry>();

        // Squad
        public string leaderClassId;
        public List<ShipOrdersEntry> shipOrders = new List<ShipOrdersEntry>();

        /// <summary>UTC ticks of the last save (DateTime.Ticks of a UTC DateTime). 0 = never.</summary>
        public long lastSaveUtcTicks;

        // Commander profile (see Profile commander section). All default to zero/empty on older saves.
        public string commanderName;
        public long commanderXp;
        /// <summary>UTC ticks when the save was created ("since Dec 2026"). 0 = unknown.</summary>
        public long createdUtcTicks;
        public double secondsPlayed;
        // Career counters
        public long totalKills;
        public long patrolKills;
        public long bossKills;
        public long lifetimeCoins;
        public long coinsSpent;
        public int retreats;
        public int offlineCollections;
        public int ironCoreClears;   // stage wins with the OS above 90% HP
        public int closeCallWins;    // stage wins with the OS under 10% HP
        /// <summary>Stages whose par time has been beaten at least once (XP is paid once per stage).</summary>
        public List<string> parBeatenStageIds = new List<string>();
        // Achievements
        public List<string> achievementsUnlocked = new List<string>();
        public List<string> achievementsClaimed = new List<string>();
        /// <summary>Achievement milestones already paid (one per <c>Commander.AchievementsPerMilestone</c> unlocks).</summary>
        public int achievementMilestonesPaid;

        public static readonly string[] StartingClassIds = { "defender", "enforcer" };

        /// <summary>A fresh profile: no currency, the two starting classes unlocked.</summary>
        public static SaveDataV2 CreateNew(DateTime utcNow)
        {
            var data = new SaveDataV2();
            data.unlockedClassIds.AddRange(StartingClassIds);
            data.lastSaveUtcTicks = ToUtcTicks(utcNow);
            data.createdUtcTicks = data.lastSaveUtcTicks;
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
    /// <summary>Fastest winning clear of a stage, in seconds of game time.</summary>
    [Serializable]
    public class StageTimeEntry
    {
        public string stageId;
        public double bestSeconds;

        public StageTimeEntry() { }

        public StageTimeEntry(string stageId, double bestSeconds)
        {
            this.stageId = stageId;
            this.bestSeconds = bestSeconds;
        }
    }

    /// <summary>A ship's battle orders: stance and target priority (stored as ints of the Combat enums).</summary>
    [Serializable]
    public class ShipOrdersEntry
    {
        public string classId;
        public int stance;
        public int priority;

        public ShipOrdersEntry() { }

        public ShipOrdersEntry(string classId, int stance, int priority)
        {
            this.classId = classId;
            this.stance = stance;
            this.priority = priority;
        }
    }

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
