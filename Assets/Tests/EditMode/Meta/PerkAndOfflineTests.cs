using System;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Meta
{
    public class PerkTests
    {
        private static Profile NewProfile(int drives = 0) =>
            new Profile(GameCatalog.CreateDefault(), new SaveDataV2 { drives = drives });

        [Test]
        public void SixPerks_FirstThreeAvailableFromStart()
        {
            var p = NewProfile();
            Assert.AreEqual(6, p.Perks.Count);
            Assert.IsTrue(p.IsPerkAvailable("spyware_bane"));
            Assert.IsTrue(p.IsPerkAvailable("coin_magnet"));
            Assert.IsFalse(p.IsPerkAvailable("botnet_bane"));
        }

        [Test]
        public void Unlock_CostsDrives_AndNeedsEnough()
        {
            var p = NewProfile(drives: 4);
            Assert.IsFalse(p.TryUnlockPerk("coin_magnet")); // costs 5
            Assert.IsTrue(p.TryUnlockPerk("slow_breach")); // costs 3
            Assert.AreEqual(1, p.Drives);
            Assert.IsTrue(p.IsPerkUnlocked("slow_breach"));
            Assert.IsFalse(p.TryUnlockPerk("slow_breach"), "already unlocked");
        }

        [Test]
        public void LatePerks_NeedTheFirstBoss()
        {
            var p = NewProfile(drives: 50);
            Assert.IsFalse(p.TryUnlockPerk("malware_bane"));
            for (int n = 1; n <= 5; n++) p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 100);
            Assert.IsTrue(p.IsPerkAvailable("malware_bane"));
            Assert.IsTrue(p.TryUnlockPerk("malware_bane"));
        }

        [Test]
        public void Effects_CombineUnlockedPerks()
        {
            var p = NewProfile(drives: 50);
            Assert.AreEqual(1, p.GetPerkEffects().CoinMultiplier);
            p.TryUnlockPerk("coin_magnet");
            p.TryUnlockPerk("slow_breach");
            p.TryUnlockPerk("spyware_bane");
            var fx = p.GetPerkEffects();
            Assert.AreEqual(1.15, fx.CoinMultiplier, 1e-9);
            Assert.AreEqual(1.2, fx.BreachIntervalMultiplier, 1e-9);
            Assert.AreEqual(1.25, fx.DamageMultiplier(EnemyFamily.Spyware), 1e-9);
            Assert.AreEqual(1.0, fx.DamageMultiplier(EnemyFamily.Botnet), 1e-9);
            Assert.AreEqual(3, fx.Active.Count);
        }
    }

    public class NewSaveTests
    {
        [Test]
        public void NewSave_StartsWithOnboardingCoins()
        {
            var catalog = GameCatalog.CreateDefault();
            var p = new Profile(catalog, Profile.NewSave(catalog, DateTime.UtcNow));
            Assert.AreEqual(300, p.Coins);
            Assert.IsTrue(p.QuoteUpgrade("enforcer", CtrlZed.Logic.Economy.Stat.Attack, 1).Affordable);
        }

        [Test]
        public void IntrosSeen_RecordedOncePerId()
        {
            var p = new Profile(GameCatalog.CreateDefault(), new SaveDataV2());
            Assert.IsFalse(p.HasSeenIntro("squad"));
            Assert.IsTrue(p.MarkIntroSeen("squad"));
            Assert.IsFalse(p.MarkIntroSeen("squad"));
            Assert.IsTrue(p.HasSeenIntro("squad"));
            Assert.IsFalse(p.HasSeenIntro("campaign"));
        }
    }

    public class ChangeEventTests
    {
        [Test]
        public void CoinGain_IsRoutine_PurchaseIsImportant()
        {
            var p = new Profile(GameCatalog.CreateDefault(), new SaveDataV2 { coins = 1000 });
            int changed = 0, important = 0;
            p.Changed += () => changed++;
            p.ImportantChanged += () => important++;

            p.Wallet.AddCoins(5);
            Assert.AreEqual(1, changed);
            Assert.AreEqual(0, important);
            Assert.AreEqual(1005, p.Data.coins);

            Assert.IsTrue(p.TryUpgrade("enforcer", CtrlZed.Logic.Economy.Stat.Attack, 1));
            Assert.AreEqual(1, important);

            // A payout is important (an achievement it unlocks may raise it again; saves coalesce per frame).
            p.ApplyRun("1-1", true, 10, 100);
            Assert.GreaterOrEqual(important, 2);
        }
    }

    public class PatrolStageTests
    {
        [Test]
        public void Patrol_DefaultsToFurthestClear_AndOnlyAcceptsClearedStages()
        {
            var p = new Profile(GameCatalog.CreateDefault(), new SaveDataV2());
            Assert.IsNull(p.PatrolStageId);
            for (int n = 1; n <= 3; n++) p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 100);
            Assert.AreEqual("1-3", p.PatrolStageId);
            Assert.IsFalse(p.SetPatrolStage("1-4"));
            Assert.IsTrue(p.SetPatrolStage("1-1"));
            Assert.AreEqual("1-1", p.PatrolStageId);
            Assert.AreEqual("1-1", p.Data.patrolStageId);
            Assert.IsTrue(p.SetPatrolStage(null));
            Assert.AreEqual("1-3", p.PatrolStageId);
        }
    }

    public class OfflineTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

        private static Profile ProfileWith(int clearedStages, TimeSpan away)
        {
            var data = new SaveDataV2 { lastSaveUtcTicks = (Now - away).Ticks };
            var p = new Profile(GameCatalog.CreateDefault(), data);
            for (int n = 1; n <= clearedStages; n++) p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 100);
            p.Data.lastSaveUtcTicks = (Now - away).Ticks; // ApplyRun doesn't save, but keep it explicit
            return p;
        }

        [Test]
        public void NothingCleared_NoEarnings() =>
            Assert.IsNull(ProfileWith(0, TimeSpan.FromHours(2)).CheckOfflineEarnings(Now));

        [Test]
        public void Rate_IsAShareOfThePatrolRate()
        {
            var p = ProfileWith(3, TimeSpan.FromMinutes(10));
            Assert.AreEqual("1-3", p.PatrolStageId);
            double patrol = StagePlanner.Build(3).CoinsPerMinuteAtPar();
            Assert.AreEqual(patrol, p.PatrolCoinsPerMinute, 1e-9);
            Assert.AreEqual(patrol * 0.25, p.OfflineCoinsPerMinute, 1e-9);
            var r = p.CheckOfflineEarnings(Now);
            Assert.IsNotNull(r);
            Assert.AreEqual((long)Math.Floor(patrol * 0.25 * 10), r.Value.Coins);
        }

        [Test]
        public void Rate_FollowsTheChosenPatrolStage()
        {
            var p = ProfileWith(3, TimeSpan.FromMinutes(10));
            double furthest = p.OfflineCoinsPerMinute;
            p.SetPatrolStage("1-1");
            Assert.Less(p.OfflineCoinsPerMinute, furthest);
        }

        [Test]
        public void CoinMagnet_RaisesPatrolRate()
        {
            var p = ProfileWith(1, TimeSpan.FromMinutes(10));
            double before = p.PatrolCoinsPerMinute;
            p.Wallet.AddDrives(5);
            Assert.IsTrue(p.TryUnlockPerk("coin_magnet"));
            Assert.AreEqual(before * 1.15, p.PatrolCoinsPerMinute, 1e-9);
        }

        [Test]
        public void PatrolRateAtPar_Stage1_IsAboutNinetyCoinsAMinute()
        {
            // 1-1: 75 kills of 3-coin Botnets over 148.75s of par.
            Assert.AreEqual(75 * 3 / 148.75 * 60, StagePlanner.Build(1).CoinsPerMinuteAtPar(), 1e-6);
        }

        [Test]
        public void CappedAtEightHours()
        {
            var p = ProfileWith(1, TimeSpan.FromHours(20));
            var r = p.CheckOfflineEarnings(Now);
            Assert.IsTrue(r.Value.WasCapped);
            Assert.AreEqual((long)Math.Floor(p.OfflineCoinsPerMinute * 60 * 8), r.Value.Coins);
        }

        [Test]
        public void Collect_PaysOnce()
        {
            var p = ProfileWith(2, TimeSpan.FromMinutes(5));
            long before = p.Coins;
            var pending = p.CheckOfflineEarnings(Now);
            long expected = pending.Value.Coins;
            Assert.Greater(expected, 0);
            Assert.AreEqual(expected, p.CollectOfflineEarnings());
            Assert.AreEqual(before + expected, p.Coins);
            Assert.AreEqual(0, p.CollectOfflineEarnings());
            Assert.IsNull(p.PendingOffline);
        }

        [Test]
        public void NewProfile_WithNoSaveTime_HasNoEarnings() =>
            Assert.IsNull(new Profile(GameCatalog.CreateDefault(), new SaveDataV2()).CheckOfflineEarnings(Now));
    }
}
