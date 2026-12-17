using System;
using System.Collections.Generic;
using CtrlZed.Logic.Idle;

namespace CtrlZed.Logic.Meta
{
    /// <summary>An achievement as the player sees it now.</summary>
    public readonly struct AchievementStatus
    {
        public AchievementStatus(AchievementDef def, long progress, bool unlocked, bool claimed)
        {
            Def = def;
            Progress = Math.Min(Math.Max(0, progress), def.Target);
            Unlocked = unlocked;
            Claimed = claimed;
        }

        public AchievementDef Def { get; }
        /// <summary>Clamped to 0..Target.</summary>
        public long Progress { get; }
        public bool Unlocked { get; }
        public bool Claimed { get; }
        public bool Claimable => Unlocked && !Claimed;
        public double Fraction => Unlocked ? 1 : (double)Progress / Def.Target;
    }

    /// <summary>Commander profile: name, XP and level, rank, career counters and achievements.</summary>
    public sealed partial class Profile
    {
        public const int MaxNameLength = 16;
        public const string DefaultName = "Commander";

        private bool _checkingAchievements;

        /// <summary>Fires once per level gained, with the new level (after its coins are paid).</summary>
        public event Action<int> LevelUp;
        /// <summary>Fires when an achievement unlocks (its reward still has to be claimed).</summary>
        public event Action<AchievementDef> AchievementUnlocked;

        public IReadOnlyList<AchievementDef> Achievements { get; private set; }

        private void InitCommander()
        {
            Achievements = AchievementCatalog.CreateDefault();
            if (Data.createdUtcTicks <= 0 && Data.lastSaveUtcTicks > 0) Data.createdUtcTicks = Data.lastSaveUtcTicks;
            // Older saves: unlock whatever is already earned, without events (nothing to celebrate twice).
            CheckAchievements(raiseEvents: false);
        }

        // ---------------- identity, level, rank ----------------

        public string CommanderName => string.IsNullOrWhiteSpace(Data.commanderName) ? DefaultName : Data.commanderName;

        /// <summary>Trims and caps the name. Returns false for an empty name.</summary>
        public bool SetCommanderName(string name)
        {
            string n = (name ?? "").Trim();
            if (n.Length == 0) return false;
            if (n.Length > MaxNameLength) n = n.Substring(0, MaxNameLength);
            if (n == Data.commanderName) return true;
            Data.commanderName = n;
            RaiseChanged();
            return true;
        }

        public long CommanderXp => Data.commanderXp;
        public CommanderLevel CommanderLevel => Commander.LevelFor(Data.commanderXp);
        public int Level => CommanderLevel.Level;

        public DateTime? CreatedUtc => Data.createdUtcTicks > 0 ? new DateTime(Data.createdUtcTicks, DateTimeKind.Utc) : (DateTime?)null;
        public TimeSpan TimePlayed => TimeSpan.FromSeconds(Data.secondsPlayed);

        /// <summary>Offline earnings cap for the current rank: the base 8 h plus 1 h per rank.</summary>
        public TimeSpan OfflineCap => Catalog.Offline.MaxDuration + TimeSpan.FromHours(Commander.OfflineBonusHours(Level));

        private OfflineEarningsConfig OfflineConfigForRank() => new OfflineEarningsConfig
        {
            MaxDuration = OfflineCap,
            CoinsPerMinutePerStage = Catalog.Offline.CoinsPerMinutePerStage,
            CoinsPerMinutePerEndlessWave = Catalog.Offline.CoinsPerMinutePerEndlessWave,
            MinimumAwaySeconds = Catalog.Offline.MinimumAwaySeconds,
        };

        /// <summary>Adds XP and pays each level reached (level × 50 coins). Returns the levels gained.</summary>
        public int AddXp(long xp)
        {
            int gained = GrantXp(xp);
            if (xp > 0) RaiseChanged();
            return gained;
        }

        private int GrantXp(long xp)
        {
            if (xp <= 0) return 0;
            int before = Level;
            Data.commanderXp = Data.commanderXp > long.MaxValue - xp ? long.MaxValue : Data.commanderXp + xp;
            int after = Level;
            for (int l = before + 1; l <= after; l++)
            {
                Wallet.AddCoins(Commander.CoinsForReaching(l));
                LevelUp?.Invoke(l);
            }
            return after - before;
        }

        // ---------------- career counters (called by the battle) ----------------

        /// <summary>
        /// Records kills. Deploy and Endless kills give 1 XP each; patrol kills 1 XP per 10.
        /// A routine change: saved with the next delayed save.
        /// </summary>
        public void RecordKills(int kills, int bosses = 0, bool patrol = false)
        {
            if (kills <= 0 && bosses <= 0) return;
            kills = Math.Max(0, kills);
            Data.totalKills += kills;
            Data.bossKills += Math.Max(0, bosses);
            long xp;
            if (patrol)
            {
                long old = Data.patrolKills;
                Data.patrolKills += kills;
                xp = Data.patrolKills / Commander.PatrolKillsPerXp - old / Commander.PatrolKillsPerXp;
            }
            else xp = (long)kills * Commander.XpPerKill;
            GrantXp(xp);
            Changed?.Invoke();
            CheckAchievements();
        }

        /// <summary>Adds play time. Silent (no change event): it's saved along with the next save.</summary>
        public void RecordPlayTime(double seconds)
        {
            if (seconds > 0 && !double.IsInfinity(seconds) && !double.IsNaN(seconds)) Data.secondsPlayed += seconds;
        }

        /// <summary>Records how a campaign or Endless run ended, for the career and secret achievements.</summary>
        public void RecordRunEnd(bool victory, bool retreated, double osHpFraction)
        {
            if (retreated) Data.retreats++;
            if (victory && osHpFraction > 0.9) Data.ironCoreClears++;
            if (victory && osHpFraction > 0 && osHpFraction < 0.1) Data.closeCallWins++;
            RaiseChanged();
        }

        // ---------------- achievements ----------------

        public bool IsAchievementUnlocked(string id) => Data.achievementsUnlocked.Contains(id);
        public bool IsAchievementClaimed(string id) => Data.achievementsClaimed.Contains(id);

        public AchievementStatus GetAchievement(AchievementDef def) =>
            new AchievementStatus(def, def.Progress(this), IsAchievementUnlocked(def.Id), IsAchievementClaimed(def.Id));

        public List<AchievementStatus> GetAchievements(AchievementCategory? category = null)
        {
            var list = new List<AchievementStatus>();
            foreach (var def in Achievements)
                if (category == null || def.Category == category) list.Add(GetAchievement(def));
            return list;
        }

        public int AchievementsUnlockedCount => Data.achievementsUnlocked.Count;

        public int AchievementsClaimableCount
        {
            get
            {
                int n = 0;
                foreach (string id in Data.achievementsUnlocked) if (!Data.achievementsClaimed.Contains(id)) n++;
                return n;
            }
        }

        /// <summary>Unlock count of the next milestone (every 4 unlocks pays 5 Drives).</summary>
        public int NextAchievementMilestone => (Data.achievementMilestonesPaid + 1) * Commander.AchievementsPerMilestone;

        /// <summary>Pays an unlocked achievement's Drives and XP. Returns false if locked or already claimed.</summary>
        public bool ClaimAchievement(string id)
        {
            if (!TryClaim(id)) return false;
            RaiseChanged();
            return true;
        }

        /// <summary>Claims every unlocked reward. Returns how many were claimed.</summary>
        public int ClaimAllAchievements()
        {
            int n = 0;
            foreach (string id in new List<string>(Data.achievementsUnlocked))
                if (TryClaim(id)) n++;
            if (n > 0) RaiseChanged();
            return n;
        }

        private bool TryClaim(string id)
        {
            AchievementDef def = FindAchievement(id);
            if (def == null || !IsAchievementUnlocked(id) || IsAchievementClaimed(id)) return false;
            Data.achievementsClaimed.Add(id);
            if (def.Drives > 0) Wallet.AddDrives(def.Drives);
            GrantXp(def.Xp);
            return true;
        }

        private AchievementDef FindAchievement(string id)
        {
            foreach (var def in Achievements) if (def.Id == id) return def;
            return null;
        }

        /// <summary>
        /// Unlocks every achievement whose progress has reached its target, then pays milestones
        /// (5 Drives per 4 unlocks). Runs after each change; cheap enough for that.
        /// </summary>
        private void CheckAchievements(bool raiseEvents = true, bool raiseImportant = true)
        {
            if (_checkingAchievements || Achievements == null) return;
            _checkingAchievements = true;
            try
            {
                List<AchievementDef> unlocked = null;
                foreach (var def in Achievements)
                {
                    if (Data.achievementsUnlocked.Contains(def.Id)) continue;
                    if (def.Progress(this) < def.Target) continue;
                    Data.achievementsUnlocked.Add(def.Id);
                    (unlocked ??= new List<AchievementDef>()).Add(def);
                }
                int due = Data.achievementsUnlocked.Count / Commander.AchievementsPerMilestone - Data.achievementMilestonesPaid;
                if (due > 0)
                {
                    Data.achievementMilestonesPaid += due;
                    Wallet.AddDrives((long)due * Commander.DrivesPerMilestone);
                }
                if (unlocked == null && due <= 0) return;
                if (raiseEvents)
                {
                    if (unlocked != null) foreach (var def in unlocked) AchievementUnlocked?.Invoke(def);
                    if (raiseImportant) ImportantChanged?.Invoke();
                }
            }
            finally { _checkingAchievements = false; }
        }
    }
}
