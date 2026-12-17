using System;
using System.Linq;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Meta
{
    public class ProfileTests
    {
        private static Profile NewProfile(long coins = 0, long drives = 0)
        {
            var data = SaveDataV2.CreateNew(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            data.coins = coins;
            data.drives = drives;
            return new Profile(GameCatalog.CreateDefault(), data);
        }

        [Test]
        public void NewProfile_StartsWithDefenderAndEnforcer_AndStage1Selected()
        {
            var p = NewProfile();
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, p.Squad.ToArray());
            Assert.AreEqual("defender", p.Leader);
            Assert.AreEqual("1-1", p.SelectedStageId);
        }

        [Test]
        public void Upgrade_SpendsCoins_RaisesStat_AndWritesSave()
        {
            var p = NewProfile(coins: 1000);
            double before = p.GetStat("enforcer", Stat.Attack);
            long cost = p.QuoteUpgrade("enforcer", Stat.Attack, 1).Cost;

            Assert.IsTrue(p.TryUpgrade("enforcer", Stat.Attack, 1));
            Assert.AreEqual(1000 - cost, p.Coins);
            Assert.AreEqual(1000 - cost, p.Data.coins);
            Assert.Greater(p.GetStat("enforcer", Stat.Attack), before);
            Assert.AreEqual(1, p.Data.GetOrCreateClassLevels("enforcer").attackLevel);
        }

        [Test]
        public void Upgrade_ChangesPower()
        {
            var p = NewProfile(coins: 1000);
            long before = p.Power;
            p.TryUpgrade("defender", Stat.Health, 1);
            Assert.Greater(p.Power, before);
        }

        [Test]
        public void Upgrade_FailsWithoutCoins_AndChangesNothing()
        {
            var p = NewProfile(coins: 10);
            Assert.IsFalse(p.TryUpgrade("enforcer", Stat.Attack, 1));
            Assert.AreEqual(10, p.Coins);
            Assert.AreEqual(0, p.GetLevel("enforcer", Stat.Attack));
        }

        [Test]
        public void BuyTen_CostsSumOfTenLevels()
        {
            var p = NewProfile(coins: 1_000_000);
            var curve = p.Catalog.GetClass("enforcer").Table.GetCurve(Stat.Attack);
            long expected = Enumerable.Range(0, 10).Sum(l => curve.CostAt(l));
            Assert.AreEqual(expected, p.QuoteUpgrade("enforcer", Stat.Attack, 10).Cost);
            Assert.IsTrue(p.TryUpgrade("enforcer", Stat.Attack, 10));
            Assert.AreEqual(10, p.GetLevel("enforcer", Stat.Attack));
        }

        [Test]
        public void BuyMax_BuysWhatTheWalletCovers()
        {
            var p = NewProfile(coins: 50 + 56); // 50 + 56.5 → second level costs 57
            var q = p.QuoteUpgrade("enforcer", Stat.Attack, Profile.BuyMax);
            Assert.AreEqual(1, q.Levels);
            Assert.IsTrue(q.Affordable);
        }

        [Test]
        public void BuyMax_WithNoCoins_QuotesOneLevel_NotAffordable()
        {
            var q = NewProfile().QuoteUpgrade("enforcer", Stat.Attack, Profile.BuyMax);
            Assert.AreEqual(1, q.Levels);
            Assert.IsFalse(q.Affordable);
        }

        [Test]
        public void LockedClass_CannotBeUpgraded()
        {
            var p = NewProfile(coins: 1000);
            Assert.IsFalse(p.TryUpgrade("hacker", Stat.Attack, 1));
        }

        [Test]
        public void UnlockClass_CostsDrives_AndJoinsSquad()
        {
            var p = NewProfile(drives: 10);
            Assert.IsFalse(p.TryUnlockClass("hacker")); // 12 drives
            Assert.IsTrue(p.TryUnlockClass("analyst")); // 8 drives
            Assert.AreEqual(2, p.Drives);
            CollectionAssert.AreEqual(new[] { "defender", "enforcer", "analyst" }, p.Squad.ToArray());
            Assert.IsFalse(p.TryUnlockClass("analyst"));
        }

        [Test]
        public void SetLeader_OnlyUnlockedClasses()
        {
            var p = NewProfile();
            Assert.IsFalse(p.SetLeader("hacker"));
            Assert.IsTrue(p.SetLeader("enforcer"));
            Assert.AreEqual("enforcer", p.Data.leaderClassId);
        }

        [Test]
        public void OsUpgrade_RaisesMaxHealth()
        {
            var p = NewProfile(coins: 1000);
            double before = p.OsMaxHealth;
            Assert.IsTrue(p.TryUpgradeOs(OsUpgrade.Health, 1));
            Assert.AreEqual(before + 60, p.OsMaxHealth, 1e-9);
            Assert.AreEqual(1, p.Data.osHealthLevel);
        }

        [Test]
        public void Defeat_KeepsCoins_NoClear()
        {
            var p = NewProfile();
            var r = p.ApplyRun("1-1", victory: false, coins: 120, seconds: 300);
            Assert.AreEqual(120, p.Coins);
            Assert.AreEqual(0, r.Drives);
            Assert.IsFalse(p.Campaign.IsStageCleared("1-1"));
            Assert.IsNull(p.BestSeconds("1-1"));
        }

        [Test]
        public void FirstClear_PaysDrives_UnlocksNext_AndSelectsIt()
        {
            var p = NewProfile();
            var r = p.ApplyRun("1-1", true, 200, 540);
            Assert.IsTrue(r.FirstClear);
            Assert.AreEqual(1, r.Drives);
            Assert.AreEqual(1, p.Drives);
            Assert.IsTrue(p.Campaign.IsStageUnlocked("1-2"));
            Assert.AreEqual("1-2", p.SelectedStageId);
            CollectionAssert.Contains(p.Data.clearedStageIds, "1-1");
        }

        [Test]
        public void ReClear_PaysNoDrives_ButCoins()
        {
            var p = NewProfile();
            p.ApplyRun("1-1", true, 0, 600);
            long before = p.Coins;   // the first clear's XP may have paid level-up coins
            var r = p.ApplyRun("1-1", true, 50, 500);
            Assert.IsFalse(r.FirstClear);
            Assert.AreEqual(0, r.Drives);
            Assert.AreEqual(before + 50, p.Coins);
        }

        [Test]
        public void BestTime_OnlyImproves()
        {
            var p = NewProfile();
            Assert.IsTrue(p.ApplyRun("1-1", true, 0, 600).NewBestTime);
            Assert.IsTrue(p.ApplyRun("1-1", true, 0, 420).NewBestTime);
            var slower = p.ApplyRun("1-1", true, 0, 500);
            Assert.IsFalse(slower.NewBestTime);
            Assert.AreEqual(420, slower.PreviousBestSeconds.Value, 1e-9);
            Assert.AreEqual(420, p.BestSeconds("1-1").Value, 1e-9);
        }

        [Test]
        public void WinOnLockedStage_IsNotRecorded()
        {
            var p = NewProfile();
            var r = p.ApplyRun("1-5", true, 10, 100);
            Assert.IsFalse(r.FirstClear);
            Assert.IsFalse(p.Campaign.IsStageCleared("1-5"));
            Assert.AreEqual(10, p.Coins);
        }

        [Test]
        public void SelectStage_OnlyUnlockedAndUncleared_ClearedStagesArePatrolOnly()
        {
            var p = NewProfile();
            Assert.IsFalse(p.SelectStage("1-3"), "locked");
            p.ApplyRun("1-1", true, 0, 1);
            Assert.AreEqual("1-2", p.SelectedStageId, "first clear moves on to the next stage");
            Assert.IsFalse(p.SelectStage("1-1"), "cleared: patrol only");
            Assert.IsFalse(p.IsDeployable("1-1"));
            Assert.IsTrue(p.IsDeployable("1-2"));
            Assert.IsTrue(p.SetPatrolStage("1-1"));
        }

        [Test]
        public void AllCleared_NothingToDeploy()
        {
            var p = NewProfile();
            Assert.IsTrue(p.CanDeploy);
            for (int n = 1; n <= CampaignCatalog.StageCount; n++) p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 100);
            Assert.IsFalse(p.CanDeploy);
        }

        [Test]
        public void ApplyRun_CoinsAlreadyPaid_AreReportedNotAddedTwice()
        {
            var p = NewProfile();
            long start = p.Coins;
            p.Wallet.AddCoins(40); // paid live during the run
            var r = p.ApplyRun("1-1", false, 40, 30, coinsAlreadyPaid: true);
            Assert.AreEqual(40, r.Coins);
            Assert.AreEqual(start + 40, p.Coins);
        }

        [Test]
        public void ClearingTheFinalStage_UnlocksEndless()
        {
            var p = NewProfile();
            RunRewards last = null;
            int stageDrives = 0;
            for (int n = 1; n <= CampaignCatalog.StageCount; n++)
            {
                last = p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 600);
                stageDrives += last.Drives;
            }
            Assert.IsTrue(last.UnlockedEndless);
            Assert.IsTrue(p.Campaign.IsEndlessUnlocked());
            // 8 normal stages x1 + 2 bosses x3 (achievement milestones pay on top)
            Assert.AreEqual(8 + 6, stageDrives);
        }

        [Test]
        public void ReloadingSavedData_KeepsEverything()
        {
            var p = NewProfile(coins: 5000);
            p.TryUpgrade("enforcer", Stat.Defense, 3);
            p.ApplyRun("1-1", true, 100, 333);
            p.SetLeader("enforcer");

            var reloaded = new Profile(GameCatalog.CreateDefault(), p.Data);
            Assert.AreEqual(p.Coins, reloaded.Coins);
            Assert.AreEqual(3, reloaded.GetLevel("enforcer", Stat.Defense));
            Assert.IsTrue(reloaded.Campaign.IsStageCleared("1-1"));
            Assert.AreEqual(333, reloaded.BestSeconds("1-1").Value, 1e-9);
            Assert.AreEqual("enforcer", reloaded.Leader);
            Assert.AreEqual(p.Power, reloaded.Power);
        }

        [Test]
        public void Save_ThatLostStartingClasses_IsRepaired()
        {
            var data = SaveDataV2.CreateNew(DateTime.UtcNow);
            data.unlockedClassIds.Clear();
            var p = new Profile(GameCatalog.CreateDefault(), data);
            CollectionAssert.AreEqual(new[] { "defender", "enforcer" }, p.Squad.ToArray());
        }
    }

    public class CampaignCatalogTests
    {
        [Test]
        public void TenStages_LabelledOneToTen_BossesAtFiveAndTen()
        {
            var stages = CampaignCatalog.Build().SelectMany(s => s.Stages).ToList();
            Assert.AreEqual(10, stages.Count);
            Assert.AreEqual("1-1", stages[0].Id);
            Assert.AreEqual("1-10", stages[9].Id);
            CollectionAssert.AreEqual(new[] { "1-5", "1-10" }, stages.Where(s => s.IsBoss).Select(s => s.Id).ToArray());
        }

        [Test]
        public void RecommendedPower_RisesEveryStage()
        {
            var stages = CampaignCatalog.Build().SelectMany(s => s.Stages).ToList();
            for (int i = 1; i < stages.Count; i++)
                Assert.Greater(stages[i].RecommendedPower, stages[i - 1].RecommendedPower);
        }

        [Test]
        public void StageNumber_ParsesIds()
        {
            Assert.AreEqual(7, CampaignCatalog.StageNumber("1-7"));
            Assert.AreEqual(10, CampaignCatalog.StageNumber("1-10"));
            Assert.AreEqual(0, CampaignCatalog.StageNumber("2-1"));
            Assert.AreEqual(0, CampaignCatalog.StageNumber("1-11"));
            Assert.AreEqual(0, CampaignCatalog.StageNumber(null));
        }
    }

    public class StagePlannerTests
    {
        [Test]
        public void EveryStage_IsAboutTwoAndAHalfMinutesAtPar_BossStagesAboutThree()
        {
            for (int n = 1; n <= CampaignCatalog.StageCount; n++)
            {
                var plan = StagePlanner.Build(n);
                if (plan.IsBoss) Assert.That(plan.ParSeconds, Is.InRange(170, 220), "stage " + n);
                else Assert.That(plan.ParSeconds, Is.InRange(130, 170), "stage " + n);
            }
        }

        [Test]
        public void FirstWave_IsAGentleWarmUp()
        {
            var s1 = StagePlanner.Build(1);
            var w1 = s1.Waves[0];
            Assert.AreEqual(4, w1.MaxAlive);
            Assert.That(w1.KillQuota, Is.LessThanOrEqualTo(10));
            Assert.AreEqual(30, w1.BreachInterval, 1e-9);
            Assert.Less(w1.BreachMaxFraction, s1.Waves[1].BreachMinFraction + 1e-9);
            Assert.Less(w1.KillQuota, s1.Waves[4].KillQuota);
        }

        [Test]
        public void NormalStage_HasFiveWaves_BossStageAddsBossWave()
        {
            Assert.AreEqual(5, StagePlanner.Build(4).Waves.Count);
            var boss = StagePlanner.Build(5);
            Assert.AreEqual(6, boss.Waves.Count);
            Assert.IsTrue(boss.Waves[5].IsBossWave);
            Assert.AreEqual(EnemyFamily.Ransomware, StagePlanner.Build(10).Waves[5].BossFamily);
        }

        [Test]
        public void WavesEndOnKills_AndGrowThroughTheStage()
        {
            var waves = StagePlanner.Build(3).Waves;
            Assert.Greater(waves[4].KillQuota, waves[0].KillQuota);
            Assert.That(waves[0].SpawnInterval, Is.LessThan(1.0)); // spawning never caps clear speed
        }

        [Test]
        public void LaterStages_AreTougher_AndPayMore()
        {
            var s1 = StagePlanner.Build(1);
            var s8 = StagePlanner.Build(8);
            Assert.Greater(s8.EnemyStatMultiplier, s1.EnemyStatMultiplier);
            Assert.Greater(s8.CoinsForKill(EnemyFamily.Botnet, false), s1.CoinsForKill(EnemyFamily.Botnet, false));
            Assert.Greater(s8.Waves[0].MaxAlive, s1.Waves[0].MaxAlive);
        }

        [Test]
        public void Families_IntroducedGradually()
        {
            bool Has(int stage, EnemyFamily f) => StagePlanner.MixFor(stage).Any(e => e.Key == f);
            Assert.IsFalse(Has(1, EnemyFamily.Malware));
            Assert.IsFalse(Has(3, EnemyFamily.Spyware));
            Assert.IsTrue(Has(4, EnemyFamily.Spyware));
            Assert.IsFalse(Has(6, EnemyFamily.Ransomware));
            Assert.IsTrue(Has(7, EnemyFamily.Ransomware));
        }

        [Test]
        public void PickFamily_FollowsWeights()
        {
            var wave = StagePlanner.Build(2).Waves[0]; // Botnet 70, Malware 30
            Assert.AreEqual(EnemyFamily.Botnet, wave.PickFamily(0.0));
            Assert.AreEqual(EnemyFamily.Botnet, wave.PickFamily(0.69));
            Assert.AreEqual(EnemyFamily.Malware, wave.PickFamily(0.71));
            Assert.AreEqual(EnemyFamily.Malware, wave.PickFamily(1.0));
        }

        [Test]
        public void BossKill_PaysMuchMore() =>
            Assert.Greater(StagePlanner.Build(5).CoinsForKill(EnemyFamily.Malware, true),
                           StagePlanner.Build(5).CoinsForKill(EnemyFamily.Malware, false) * 10);

        [Test]
        public void OutOfRangeStage_Throws() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => StagePlanner.Build(11));
    }
}
