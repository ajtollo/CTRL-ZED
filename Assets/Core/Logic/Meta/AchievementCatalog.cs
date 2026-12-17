using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Economy;

namespace CtrlZed.Logic.Meta
{
    public enum AchievementCategory { Campaign, Squad, Combat, Economy, Secret }

    /// <summary>
    /// One achievement. Progress is read from the profile; once it reaches <see cref="Target"/> the
    /// achievement unlocks for good (even if the value later drops, e.g. coins spent) and its
    /// <see cref="Drives"/> and <see cref="Xp"/> can be claimed.
    /// </summary>
    public sealed class AchievementDef
    {
        public AchievementDef(string id, string name, string description, AchievementCategory category,
            long target, int drives, int xp, Func<Profile, long> progress)
        {
            Id = id;
            Name = name;
            Description = description;
            Category = category;
            Target = Math.Max(1, target);
            Drives = drives;
            Xp = xp;
            Progress = progress ?? throw new ArgumentNullException(nameof(progress));
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public AchievementCategory Category { get; }
        public long Target { get; }
        public int Drives { get; }
        public int Xp { get; }
        /// <summary>Secret achievements hide their name and description until unlocked.</summary>
        public bool IsSecret => Category == AchievementCategory.Secret;
        public Func<Profile, long> Progress { get; }
    }

    /// <summary>The achievements that work with today's game (pilots, attachments and ascension add more later).</summary>
    public static class AchievementCatalog
    {
        public static IReadOnlyList<AchievementDef> CreateDefault()
        {
            var c = AchievementCategory.Campaign;
            var s = AchievementCategory.Squad;
            var k = AchievementCategory.Combat;
            var e = AchievementCategory.Economy;
            var x = AchievementCategory.Secret;
            return new List<AchievementDef>
            {
                // Campaign
                new AchievementDef("first_deploy", "FIRST DEPLOY", "Clear stage 1-1", c, 1, 1, 100, p => p.Data.clearedStageIds.Count),
                new AchievementDef("sector_sweeper", "SECTOR SWEEPER", "Clear stages 1-1 to 1-3", c, 3, 2, 150, p => p.FurthestClearedStage),
                new AchievementDef("boss_breaker", "BOSS BREAKER", "Defeat the first boss at stage 1-5", c, 1, 3, 200, p => p.FurthestClearedStage >= 5 ? 1 : 0),
                new AchievementDef("system_restored", "SYSTEM RESTORED", "Clear all 10 campaign stages", c, CampaignCatalog.StageCount, 5, 500, p => p.FurthestClearedStage),
                new AchievementDef("speedrunner", "SPEEDRUNNER", "Beat par time on 3 stages", c, 3, 2, 150, p => p.Data.parBeatenStageIds.Count),
                new AchievementDef("overclocked", "OVERCLOCKED", "Beat par time on every stage", c, CampaignCatalog.StageCount, 5, 500, p => p.Data.parBeatenStageIds.Count),
                new AchievementDef("infinite_loop", "INFINITE LOOP", "Reach wave 10 in Endless", c, 10, 2, 200, p => p.BestEndlessWave),
                new AchievementDef("stack_overflow", "STACK OVERFLOW", "Reach wave 25 in Endless", c, 25, 3, 300, p => p.BestEndlessWave),
                new AchievementDef("kernel_panic", "KERNEL PANIC", "Reach wave 50 in Endless", c, 50, 5, 500, p => p.BestEndlessWave),
                new AchievementDef("iron_core", "IRON CORE", "Finish a stage with the OS above 90% HP", c, 1, 1, 100, p => p.Data.ironCoreClears),

                // Squad
                new AchievementDef("new_recruit", "NEW RECRUIT", "Unlock a third ship class", s, 3, 1, 100, p => p.Squad.Count),
                new AchievementDef("full_roster", "FULL ROSTER", "Unlock every ship class", s, 4, 3, 300, p => p.Squad.Count),
                new AchievementDef("powered_up", "POWERED UP", "Reach 1,000 Power", s, 1_000, 1, 100, p => p.Power),
                new AchievementDef("power_surge", "POWER SURGE", "Reach 5,000 Power", s, 5_000, 2, 200, p => p.Power),
                new AchievementDef("mainframe", "MAINFRAME", "Reach 25,000 Power", s, 25_000, 4, 400, p => p.Power),
                new AchievementDef("trigger_happy", "TRIGGER HAPPY", "Reach 2.0 shots/s on any ship", s, 20, 2, 150, p => MaxOverSquad(p, id => (long)Math.Floor(p.GetStat(id, Stat.FireRate) * 10 + 1e-6))),
                new AchievementDef("specialist", "SPECIALIST", "Upgrade any ship stat to level 25", s, 25, 2, 200, p => MaxOverSquad(p, id => MaxLevel(p, id))),
                new AchievementDef("hardened_os", "HARDENED OS", "Upgrade the OS's max HP 10 times", s, 10, 2, 150, p => p.GetOsLevel(OsUpgrade.Health)),
                new AchievementDef("fully_patched", "FULLY PATCHED", "Unlock every OS perk", s, Math.Max(1, PerkCatalog.CreateDefault().Count), 4, 400, p => CountPerks(p)),

                // Combat
                new AchievementDef("first_blood", "FIRST BLOOD", "Destroy your first virus", k, 1, 1, 50, p => p.Data.totalKills),
                new AchievementDef("exterminator", "EXTERMINATOR", "Destroy 1,000 viruses", k, 1_000, 2, 150, p => p.Data.totalKills),
                new AchievementDef("antivirus", "ANTIVIRUS", "Destroy 10,000 viruses", k, 10_000, 3, 300, p => p.Data.totalKills),
                new AchievementDef("quarantine", "QUARANTINE", "Destroy 100,000 viruses", k, 100_000, 5, 500, p => p.Data.totalKills),
                new AchievementDef("boss_hunter", "BOSS HUNTER", "Defeat 10 bosses", k, 10, 3, 300, p => p.Data.bossKills),

                // Economy
                new AchievementDef("savings", "SAVINGS", "Bank 10,000 coins", e, 10_000, 1, 100, p => p.Coins),
                new AchievementDef("coin_hoarder", "COIN HOARDER", "Bank 250,000 coins", e, 250_000, 3, 300, p => p.Coins),
                new AchievementDef("big_spender", "BIG SPENDER", "Spend 1,000,000 coins", e, 1_000_000, 4, 400, p => p.Data.coinsSpent),
                new AchievementDef("millionaire", "MILLIONAIRE", "Earn 1,000,000 coins in total", e, 1_000_000, 4, 400, p => p.Data.lifetimeCoins),
                new AchievementDef("night_shift", "NIGHT SHIFT", "Collect offline earnings 10 times", e, 10, 2, 150, p => p.Data.offlineCollections),

                // Secret
                new AchievementDef("tactical_retreat", "TACTICAL RETREAT", "Retreat from a run", x, 1, 1, 50, p => p.Data.retreats),
                new AchievementDef("close_call", "CLOSE CALL", "Win a stage with the OS under 10% HP", x, 1, 2, 150, p => p.Data.closeCallWins),
                new AchievementDef("marathon", "MARATHON", "Play for 10 hours", x, 10 * 3600, 3, 300, p => (long)p.Data.secondsPlayed),
            };
        }

        private static long MaxOverSquad(Profile p, Func<string, long> value)
        {
            long best = 0;
            foreach (string id in p.Squad) best = Math.Max(best, value(id));
            return best;
        }

        private static long MaxLevel(Profile p, string id) => Math.Max(
            Math.Max(p.GetLevel(id, Stat.Attack), p.GetLevel(id, Stat.Health)),
            Math.Max(p.GetLevel(id, Stat.Defense), p.GetLevel(id, Stat.FireRate)));

        private static long CountPerks(Profile p)
        {
            long n = 0;
            foreach (var perk in p.Perks) if (p.IsPerkUnlocked(perk.Id)) n++;
            return n;
        }
    }
}
