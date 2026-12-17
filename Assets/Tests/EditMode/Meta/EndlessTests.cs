using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Meta
{
    public class EndlessTests
    {
        private static Profile ClearedCampaign()
        {
            var p = new Profile(GameCatalog.CreateDefault(), new SaveDataV2());
            for (int n = 1; n <= CampaignCatalog.StageCount; n++) p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 100);
            return p;
        }

        [Test]
        public void Locked_UntilTheFinalStage()
        {
            var p = new Profile(GameCatalog.CreateDefault(), new SaveDataV2());
            Assert.IsFalse(p.IsEndlessUnlocked);
            for (int n = 1; n < CampaignCatalog.StageCount; n++) p.ApplyRun(CampaignCatalog.StageId(n), true, 0, 100);
            Assert.IsFalse(p.IsEndlessUnlocked);
            p.ApplyRun(CampaignCatalog.StageId(CampaignCatalog.StageCount), true, 0, 100);
            Assert.IsTrue(p.IsEndlessUnlocked);
        }

        [Test]
        public void LockedRun_PaysCoinsOnly()
        {
            var p = new Profile(GameCatalog.CreateDefault(), new SaveDataV2());
            var r = p.ApplyEndlessRun(25, 100, 60);
            Assert.AreEqual(100, r.Coins);
            Assert.AreEqual(0, r.Drives);
            Assert.AreEqual(0, p.BestEndlessWave);
        }

        [Test]
        public void NewBest_IsSaved_AndMilestonesPayDrives()
        {
            var p = ClearedCampaign();
            int drives = (int)p.Drives;

            var r = p.ApplyEndlessRun(23, 500, 300, coinsAlreadyPaid: true);
            Assert.IsTrue(r.IsEndless);
            Assert.AreEqual(EndlessPlanner.RunId, r.StageId);
            Assert.IsTrue(r.NewBestEndlessWave);
            Assert.AreEqual(23, p.BestEndlessWave);
            Assert.AreEqual(23, p.Data.bestEndlessWave);
            Assert.AreEqual(2, r.EndlessMilestones);                       // waves 10 and 20
            Assert.AreEqual(2 * EndlessPlanner.DrivesPerMilestone, r.Drives);
            Assert.AreEqual(drives + r.Drives, p.Drives);
            Assert.AreEqual(500, r.Coins);
        }

        [Test]
        public void MilestonesPayOnlyOnce()
        {
            var p = ClearedCampaign();
            p.ApplyEndlessRun(23, 0, 60);
            var again = p.ApplyEndlessRun(28, 0, 60);
            Assert.AreEqual(0, again.Drives, "still below 30");
            Assert.IsTrue(again.NewBestEndlessWave);
            var worse = p.ApplyEndlessRun(12, 0, 60);
            Assert.IsFalse(worse.NewBestEndlessWave);
            Assert.AreEqual(28, p.BestEndlessWave);
            Assert.AreEqual(1, p.ApplyEndlessRun(31, 0, 60).EndlessMilestones);
        }

        [Test]
        public void BestWave_RaisesOfflineRate()
        {
            var p = ClearedCampaign();
            double before = p.OfflineCoinsPerMinute;
            p.ApplyEndlessRun(10, 0, 60);
            Assert.AreEqual(before + 10 * p.Catalog.Offline.CoinsPerMinutePerEndlessWave, p.OfflineCoinsPerMinute, 1e-9);
        }
    }

    public class EndlessPlannerTests
    {
        [Test]
        public void Waves_GrowAndHaveABossEveryTen()
        {
            var w1 = EndlessPlanner.Build(1);
            var w9 = EndlessPlanner.Build(9);
            Assert.AreEqual(5, w1.KillQuota);
            Assert.Greater(w9.KillQuota, w1.KillQuota);
            Assert.GreaterOrEqual(w9.MaxAlive, w1.MaxAlive);
            Assert.IsFalse(w9.IsBossWave);
            Assert.IsTrue(EndlessPlanner.Build(10).IsBossWave);
            Assert.AreEqual(EnemyFamily.Malware, EndlessPlanner.Build(10).BossFamily);
            Assert.AreEqual(EnemyFamily.Ransomware, EndlessPlanner.Build(20).BossFamily);
            Assert.That(EndlessPlanner.Build(500).MaxAlive, Is.LessThanOrEqualTo(EndlessPlanner.MaxAliveCap));
            Assert.That(EndlessPlanner.Build(500).SpawnInterval, Is.GreaterThanOrEqualTo(0.35));
        }

        [Test]
        public void Coins_StartFromStageTen_AndGrow()
        {
            long stage10 = StagePlanner.Build(10).CoinsForKill(EnemyFamily.Botnet, false);
            Assert.AreEqual((long)System.Math.Round(stage10 * 1.05), EndlessPlanner.CoinsForKill(EnemyFamily.Botnet, false, 1));
            Assert.Greater(EndlessPlanner.CoinsForKill(EnemyFamily.Botnet, false, 30), EndlessPlanner.CoinsForKill(EnemyFamily.Botnet, false, 1));
            Assert.AreEqual(CampaignCatalog.RecommendedPower(10), EndlessPlanner.RecommendedPower);
        }

        [Test]
        public void WaveZero_IsRejected() =>
            Assert.Throws<System.ArgumentOutOfRangeException>(() => EndlessPlanner.Build(0));
    }
}
