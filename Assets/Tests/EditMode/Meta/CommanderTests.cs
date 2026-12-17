using System;
using System.Linq;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Meta
{
    public class CommanderRulesTests
    {
        [Test]
        public void Levels_FollowTheCurve()
        {
            Assert.AreEqual(1, Commander.LevelFor(0).Level);
            Assert.AreEqual(1, Commander.LevelFor(99).Level);
            Assert.AreEqual(2, Commander.LevelFor(100).Level);
            Assert.AreEqual(160, Commander.XpToNext(2));
            Assert.AreEqual(3, Commander.LevelFor(260).Level);
            var l = Commander.LevelFor(Commander.TotalXpFor(10) + 5);
            Assert.AreEqual(10, l.Level);
            Assert.AreEqual(5, l.XpIntoLevel);
            Assert.AreEqual(Commander.XpToNext(10), l.XpForNext);
            Assert.IsTrue(Commander.LevelFor(long.MaxValue).IsMax);
            Assert.AreEqual(Commander.MaxLevel, Commander.LevelFor(long.MaxValue).Level);
        }

        [TestCase(1, "RECRUIT · I")]
        [TestCase(3, "RECRUIT · II")]
        [TestCase(9, "RECRUIT · V")]
        [TestCase(10, "SCOUT · I")]
        [TestCase(42, "RANGER · II")]
        [TestCase(49, "RANGER · V")]
        public void Ranks_HaveFiveTiers(int level, string label) =>
            Assert.AreEqual(label, Commander.LevelFor(Commander.TotalXpFor(level)).RankLabel);

        [Test]
        public void MaxLevel_IsRoot() => Assert.AreEqual("ROOT", Commander.LevelFor(long.MaxValue).RankLabel);

        [Test]
        public void OfflineBonus_OneHourPerRank()
        {
            Assert.AreEqual(0, Commander.OfflineBonusHours(9));
            Assert.AreEqual(1, Commander.OfflineBonusHours(10));
            Assert.AreEqual(5, Commander.OfflineBonusHours(50));
        }
    }

    public class CommanderProfileTests
    {
        private static Profile NewProfile() => new Profile(GameCatalog.CreateDefault(), Profile.NewSave(GameCatalog.CreateDefault(), new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));

        [Test]
        public void NewSave_RecordsCreationDate_AndDefaultName()
        {
            var p = NewProfile();
            Assert.AreEqual(new DateTime(2026, 12, 1), p.CreatedUtc.Value.Date);
            Assert.AreEqual(Profile.DefaultName, p.CommanderName);
            Assert.IsTrue(p.SetCommanderName("  KHXXR_aj_with_a_very_long_name "));
            Assert.AreEqual(Profile.MaxNameLength, p.CommanderName.Length);
            Assert.IsFalse(p.SetCommanderName("   "));
        }

        [Test]
        public void LevelUp_PaysCoins_AndRaisesEvent()
        {
            var p = NewProfile();
            long coins = p.Coins;
            int raised = 0;
            p.LevelUp += _ => raised++;
            Assert.AreEqual(2, p.AddXp(260));            // 1 → 3
            Assert.AreEqual(3, p.Level);
            Assert.AreEqual(2, raised);
            Assert.AreEqual(coins + 100 + 150, p.Coins);
        }

        [Test]
        public void FirstClear_AndPar_GiveXpOnce()
        {
            var p = NewProfile();
            string s1 = CampaignCatalog.StageId(1);
            var r = p.ApplyRun(s1, true, 0, 1);           // 1 s is under par
            Assert.AreEqual(100 + Commander.XpForPar, r.Xp);
            Assert.IsTrue(r.BeatParFirstTime);
            var again = p.ApplyRun(s1, true, 0, 1);
            Assert.AreEqual(0, again.Xp);
            Assert.AreEqual(100 + Commander.XpForPar, p.CommanderXp);
        }

        [Test]
        public void Kills_CountAndGiveXp_PatrolAtATenth()
        {
            var p = NewProfile();
            p.RecordKills(5, bosses: 1);
            Assert.AreEqual(5, p.CommanderXp);
            p.RecordKills(25, patrol: true);
            Assert.AreEqual(7, p.CommanderXp);
            p.RecordKills(5, patrol: true);              // 30 patrol kills in all → 3 XP
            Assert.AreEqual(8, p.CommanderXp);
            Assert.AreEqual(35, p.Data.totalKills);
            Assert.AreEqual(1, p.Data.bossKills);
        }

        [Test]
        public void Wallet_TracksLifetimeEarnedAndSpent()
        {
            var p = NewProfile();
            long start = p.Data.lifetimeCoins;
            p.Wallet.AddCoins(1000);
            Assert.AreEqual(start + 1000, p.Data.lifetimeCoins);
            Assert.IsTrue(p.Wallet.TrySpendCoins(400));
            Assert.AreEqual(400, p.Data.coinsSpent);
        }

        [Test]
        public void Achievements_Unlock_ThenClaimPaysDrivesAndXp()
        {
            var p = NewProfile();
            AchievementDef unlockedNow = null;
            p.AchievementUnlocked += d => unlockedNow = d;
            Assert.IsFalse(p.IsAchievementUnlocked("first_blood"));
            p.RecordKills(1);
            Assert.IsTrue(p.IsAchievementUnlocked("first_blood"));
            Assert.AreEqual("first_blood", unlockedNow.Id);
            Assert.AreEqual(1, p.AchievementsClaimableCount);

            long drives = p.Drives, xp = p.CommanderXp;
            Assert.IsTrue(p.ClaimAchievement("first_blood"));
            Assert.AreEqual(drives + 1, p.Drives);
            Assert.AreEqual(xp + 50, p.CommanderXp);
            Assert.IsFalse(p.ClaimAchievement("first_blood"));
            Assert.IsFalse(p.ClaimAchievement("kernel_panic"));
        }

        [Test]
        public void Unlocks_StayAfterTheValueDrops()
        {
            var p = NewProfile();
            p.Wallet.AddCoins(20_000);
            Assert.IsTrue(p.IsAchievementUnlocked("savings"));
            p.Wallet.TrySpendCoins(p.Coins);
            Assert.IsTrue(p.IsAchievementUnlocked("savings"));
            Assert.AreEqual(1, p.GetAchievements().Single(a => a.Def.Id == "savings").Fraction);
        }

        [Test]
        public void EveryFourUnlocks_PayAMilestone()
        {
            var p = NewProfile();
            long drives = p.Drives;
            p.RecordKills(1);                              // first_blood
            p.RecordRunEnd(false, true, 0.5);              // tactical_retreat
            p.Wallet.AddCoins(20_000);                     // savings
            Assert.AreEqual(3, p.AchievementsUnlockedCount);
            Assert.AreEqual(drives, p.Drives);
            p.RecordRunEnd(true, false, 0.95);             // iron_core
            Assert.AreEqual(4, p.AchievementsUnlockedCount);
            Assert.AreEqual(drives + Commander.DrivesPerMilestone, p.Drives);
            Assert.AreEqual(8, p.NextAchievementMilestone);

            Assert.AreEqual(4, p.ClaimAllAchievements());
            Assert.AreEqual(0, p.AchievementsClaimableCount);
        }

        [Test]
        public void OldSave_UnlocksEarnedAchievementsQuietly()
        {
            var data = new SaveDataV2 { totalKills = 1500, achievementsUnlocked = null, parBeatenStageIds = null };
            var p = new Profile(GameCatalog.CreateDefault(), data);
            Assert.IsTrue(p.IsAchievementUnlocked("exterminator"));
            Assert.IsFalse(p.IsAchievementClaimed("exterminator"));
        }

        [Test]
        public void OfflineCap_GrowsWithRank()
        {
            var p = NewProfile();
            var baseCap = p.OfflineCap;
            p.AddXp(Commander.TotalXpFor(20));
            Assert.AreEqual(baseCap + TimeSpan.FromHours(2), p.OfflineCap);
        }

        [Test]
        public void Catalog_HasUniqueIds_AndEveryCategory()
        {
            var all = AchievementCatalog.CreateDefault();
            Assert.AreEqual(all.Count, all.Select(a => a.Id).Distinct().Count());
            foreach (AchievementCategory c in Enum.GetValues(typeof(AchievementCategory)))
                Assert.IsTrue(all.Any(a => a.Category == c), c.ToString());
            var p = NewProfile();
            foreach (var a in all) Assert.DoesNotThrow(() => a.Progress(p), a.Id);
        }
    }
}
