using System;

namespace CtrlZed.Logic.Meta
{
    /// <summary>Where a total XP amount puts the commander.</summary>
    public readonly struct CommanderLevel
    {
        public CommanderLevel(int level, long xpIntoLevel, long xpForNext)
        {
            Level = level;
            XpIntoLevel = xpIntoLevel;
            XpForNext = xpForNext;
        }

        public int Level { get; }
        /// <summary>XP earned since this level started.</summary>
        public long XpIntoLevel { get; }
        /// <summary>XP this level needs in total (0 at the max level).</summary>
        public long XpForNext { get; }
        public bool IsMax => XpForNext == 0;
        public long XpToNext => IsMax ? 0 : XpForNext - XpIntoLevel;
        public int RankIndex => Commander.RankIndexFor(Level);
        public string RankName => Commander.RankNames[RankIndex];
        /// <summary>1 to 5 (shown as I to V).</summary>
        public int Tier => Commander.TierFor(Level);
        public string TierRoman => Commander.Roman(Tier);
        /// <summary>"RANGER · II", "ROOT" at the max level.</summary>
        public string RankLabel => IsMax ? RankName.ToUpperInvariant() : $"{RankName.ToUpperInvariant()} · {TierRoman}";
    }

    /// <summary>
    /// Commander level and rank rules. Levels never add combat stats (Power stays honest against a
    /// stage's recommended Power): a level pays coins; a rank-up adds an hour to the offline cap and
    /// a new avatar ring. Drives come from achievements and the campaign, not from levels.
    /// </summary>
    public static class Commander
    {
        public const int MaxLevel = 50;
        public const int LevelsPerRank = 10;
        public static readonly string[] RankNames = { "Recruit", "Scout", "Operator", "Sentinel", "Ranger", "Root" };

        // XP sources
        public const int XpPerStageNumber = 100;     // first clear of stage n: 100 × n
        public const int XpPerKill = 1;              // deploy and Endless kills
        public const int PatrolKillsPerXp = 10;      // patrol kills: 1 XP per 10
        public const int XpForPar = 150;             // first time a stage is won under par
        public const int XpPerEndlessWave = 20;      // per wave beyond the previous best

        // Rewards
        public const long CoinsPerLevel = 50;         // level L pays L × 50
        public const int OfflineHoursPerRank = 1;     // +1 h of offline cap per rank above Recruit

        // Achievements
        public const int AchievementsPerMilestone = 4;
        public const int DrivesPerMilestone = 5;

        /// <summary>XP needed to go from <paramref name="level"/> to the next one (0 at the max).</summary>
        public static long XpToNext(int level) => level >= MaxLevel ? 0 : 100 + 60L * (Math.Max(1, level) - 1);

        /// <summary>Total XP needed to reach <paramref name="level"/> from level 1.</summary>
        public static long TotalXpFor(int level)
        {
            long sum = 0;
            for (int l = 1; l < Math.Min(level, MaxLevel); l++) sum += XpToNext(l);
            return sum;
        }

        public static CommanderLevel LevelFor(long totalXp)
        {
            long xp = Math.Max(0, totalXp);
            int level = 1;
            while (level < MaxLevel && xp >= XpToNext(level))
            {
                xp -= XpToNext(level);
                level++;
            }
            return level >= MaxLevel ? new CommanderLevel(MaxLevel, 0, 0) : new CommanderLevel(level, xp, XpToNext(level));
        }

        public static int RankIndexFor(int level) => Math.Min(RankNames.Length - 1, Math.Max(1, level) / LevelsPerRank);

        /// <summary>Tier I–V inside a rank, one step every 2 levels (Recruit starts at level 1, so 1 = I, 2–3 = II …).</summary>
        public static int TierFor(int level) => Math.Min(5, (Math.Max(1, level) % LevelsPerRank) / 2 + 1);

        /// <summary>Extra offline hours for this level's rank.</summary>
        public static int OfflineBonusHours(int level) => RankIndexFor(level) * OfflineHoursPerRank;

        public static long CoinsForReaching(int level) => CoinsPerLevel * level;

        public static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", _ => n.ToString() };
    }
}
