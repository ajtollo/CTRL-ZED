using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using NUnit.Framework;

namespace CtrlZed.Tests.Campaign
{
    public class CampaignRulesTests
    {
        // 2 sectors x 3 stages; the last stage of each sector is the boss.
        private static List<SectorInfo> TwoByThree()
        {
            return new List<SectorInfo>
            {
                new SectorInfo("A", new[]
                {
                    new StageInfo("a1", "A", 0, false, 100, 1),
                    new StageInfo("a2", "A", 1, false, 200, 1),
                    new StageInfo("a3", "A", 2, true, 300, 5),
                }),
                new SectorInfo("B", new[]
                {
                    new StageInfo("b1", "B", 0, false, 400, 2),
                    new StageInfo("b2", "B", 1, false, 500, 2),
                    new StageInfo("b3", "B", 2, true, 600, 10),
                }),
            };
        }

        private static CampaignRules Rules(params string[] cleared) => new CampaignRules(TwoByThree(), cleared);

        private static CampaignRules ClearInOrder(CampaignRules rules, params string[] ids)
        {
            foreach (string id in ids) rules.ApplyClear(id);
            return rules;
        }

        // ------------------------------------------------------------ unlocks

        [Test]
        public void NewGame_OnlyFirstStageOfFirstSectorUnlocked()
        {
            CampaignRules rules = Rules();
            Assert.IsTrue(rules.IsStageUnlocked("a1"));
            foreach (string id in new[] { "a2", "a3", "b1", "b2", "b3" })
                Assert.IsFalse(rules.IsStageUnlocked(id), id);
        }

        [Test]
        public void NullClearedList_TreatedAsNewGame()
        {
            var rules = new CampaignRules(TwoByThree(), null);
            Assert.IsTrue(rules.IsStageUnlocked("a1"));
            Assert.IsFalse(rules.IsStageUnlocked("a2"));
            Assert.AreEqual(0, rules.ClearedStageCount);
        }

        [Test]
        public void ClearingStage_UnlocksNextStageInSameSector()
        {
            CampaignRules rules = Rules("a1");
            Assert.IsTrue(rules.IsStageUnlocked("a2"));
            Assert.IsFalse(rules.IsStageUnlocked("a3"));
        }

        [Test]
        public void BossStage_NeedsPreviousStageCleared()
        {
            Assert.IsFalse(Rules("a1").IsStageUnlocked("a3"));
            Assert.IsTrue(Rules("a1", "a2").IsStageUnlocked("a3"));
        }

        [Test]
        public void NextSectorFirstStage_LockedUntilPreviousBossCleared()
        {
            CampaignRules rules = Rules("a1", "a2");
            Assert.IsFalse(rules.IsStageUnlocked("b1"));
            Assert.IsFalse(rules.IsSectorUnlocked("B"));
        }

        [Test]
        public void ClearingBoss_UnlocksNextSectorFirstStageOnly()
        {
            CampaignRules rules = Rules("a1", "a2", "a3");
            Assert.IsTrue(rules.IsStageUnlocked("b1"));
            Assert.IsTrue(rules.IsSectorUnlocked("B"));
            Assert.IsFalse(rules.IsStageUnlocked("b2"));
        }

        [Test]
        public void FirstSector_AlwaysUnlocked()
        {
            Assert.IsTrue(Rules().IsSectorUnlocked("A"));
        }

        [Test]
        public void ClearedStage_StaysUnlockedEvenIfSaveIsInconsistent()
        {
            // A save that has b1 cleared without the A boss (e.g. content was reordered).
            CampaignRules rules = Rules("b1");
            Assert.IsTrue(rules.IsStageUnlocked("b1"));
            Assert.IsTrue(rules.IsStageUnlocked("b2"));
            Assert.IsFalse(rules.IsStageUnlocked("a2"));
        }

        [Test]
        public void UnknownStageOrSector_Throws()
        {
            CampaignRules rules = Rules();
            Assert.Throws<ArgumentException>(() => rules.IsStageUnlocked("nope"));
            Assert.Throws<ArgumentException>(() => rules.IsSectorUnlocked("nope"));
            Assert.Throws<ArgumentException>(() => rules.ApplyClear("nope"));
            Assert.Throws<ArgumentNullException>(() => rules.IsStageUnlocked(null));
        }

        // ------------------------------------------------------------ next / furthest

        [Test]
        public void GetNextStage_WalksCampaignInOrderAcrossSectors()
        {
            CampaignRules rules = Rules();
            var visited = new List<string>();
            StageInfo next;
            while ((next = rules.GetNextStage()) != null)
            {
                visited.Add(next.Id);
                rules.ApplyClear(next.Id);
            }
            CollectionAssert.AreEqual(new[] { "a1", "a2", "a3", "b1", "b2", "b3" }, visited);
        }

        [Test]
        public void GetNextStage_AfterBoss_IsFirstStageOfNextSector()
        {
            Assert.AreEqual("b1", Rules("a1", "a2", "a3").GetNextStage().Id);
        }

        [Test]
        public void GetNextStage_AllCleared_ReturnsNull()
        {
            Assert.IsNull(Rules("a1", "a2", "a3", "b1", "b2", "b3").GetNextStage());
        }

        [Test]
        public void GetNextStage_SkipsClearedStagesWithGap()
        {
            // a1 and a3 cleared but a2 not: a2 is the next playable stage.
            Assert.AreEqual("a2", Rules("a1", "a3").GetNextStage().Id);
        }

        [Test]
        public void GetFurthestClearedStage()
        {
            Assert.IsNull(Rules().GetFurthestClearedStage());
            Assert.AreEqual("a2", Rules("a1", "a2").GetFurthestClearedStage().Id);
            Assert.AreEqual("b1", Rules("a1", "a2", "a3", "b1").GetFurthestClearedStage().Id);
        }

        // ------------------------------------------------------------ endless

        [Test]
        public void Endless_LockedUntilFinalSectorBossCleared()
        {
            Assert.IsFalse(Rules().IsEndlessUnlocked());
            Assert.IsFalse(Rules("a1", "a2", "a3").IsEndlessUnlocked(), "first sector boss is not enough");
            Assert.IsFalse(Rules("a1", "a2", "a3", "b1", "b2").IsEndlessUnlocked());
            Assert.IsTrue(Rules("a1", "a2", "a3", "b1", "b2", "b3").IsEndlessUnlocked());
        }

        [Test]
        public void ApplyClear_FinalBoss_ReportsEndlessUnlockOnce()
        {
            CampaignRules rules = ClearInOrder(Rules(), "a1", "a2", "a3", "b1", "b2");
            ClearResult first = rules.ApplyClear("b3");
            Assert.IsTrue(first.UnlockedEndless);
            Assert.IsFalse(first.UnlockedNewSector, "there is no sector after the final one");
            Assert.IsTrue(rules.IsEndlessUnlocked());

            ClearResult replay = rules.ApplyClear("b3");
            Assert.IsFalse(replay.UnlockedEndless);
        }

        [Test]
        public void ApplyClear_NonFinalBoss_DoesNotUnlockEndless()
        {
            ClearResult result = ClearInOrder(Rules(), "a1", "a2").ApplyClear("a3");
            Assert.IsFalse(result.UnlockedEndless);
        }

        // ------------------------------------------------------------ apply clear / drives

        [Test]
        public void ApplyClear_FirstClear_AwardsFirstClearDrives()
        {
            ClearResult result = Rules().ApplyClear("a1");
            Assert.AreEqual("a1", result.StageId);
            Assert.IsTrue(result.IsFirstClear);
            Assert.AreEqual(1, result.DrivesAwarded);
        }

        [Test]
        public void ApplyClear_Replay_AwardsNoDrives()
        {
            CampaignRules rules = Rules();
            rules.ApplyClear("a1");
            ClearResult replay = rules.ApplyClear("a1");
            Assert.IsFalse(replay.IsFirstClear);
            Assert.AreEqual(0, replay.DrivesAwarded);
            Assert.IsFalse(replay.UnlockedNewSector);
            Assert.IsFalse(replay.UnlockedEndless);
        }

        [Test]
        public void ApplyClear_StageAlreadyClearedInSave_AwardsNoDrives()
        {
            ClearResult result = Rules("a1").ApplyClear("a1");
            Assert.IsFalse(result.IsFirstClear);
            Assert.AreEqual(0, result.DrivesAwarded);
        }

        [Test]
        public void ApplyClear_FullCampaign_TotalDrivesEqualSumOfFirstClearDrives()
        {
            CampaignRules rules = Rules();
            int total = 0;
            for (int pass = 0; pass < 3; pass++)
                foreach (StageInfo stage in rules.Stages)
                    total += rules.ApplyClear(stage.Id).DrivesAwarded;
            Assert.AreEqual(1 + 1 + 5 + 2 + 2 + 10, total);
        }

        [Test]
        public void ApplyClear_Boss_ReportsUnlockedSector()
        {
            ClearResult result = ClearInOrder(Rules(), "a1", "a2").ApplyClear("a3");
            Assert.IsTrue(result.UnlockedNewSector);
            Assert.AreEqual("B", result.UnlockedSectorId);
            Assert.AreEqual(5, result.DrivesAwarded);
        }

        [Test]
        public void ApplyClear_NonBoss_DoesNotReportSectorUnlock()
        {
            ClearResult result = Rules().ApplyClear("a1");
            Assert.IsFalse(result.UnlockedNewSector);
            Assert.IsNull(result.UnlockedSectorId);
        }

        [Test]
        public void ApplyClear_BossReplay_DoesNotReportSectorUnlockAgain()
        {
            CampaignRules rules = ClearInOrder(Rules(), "a1", "a2", "a3");
            Assert.IsFalse(rules.ApplyClear("a3").UnlockedNewSector);
        }

        [Test]
        public void ApplyClear_LockedStage_Throws()
        {
            CampaignRules rules = Rules();
            Assert.Throws<InvalidOperationException>(() => rules.ApplyClear("a2"));
            Assert.Throws<InvalidOperationException>(() => rules.ApplyClear("b1"));
            Assert.IsFalse(rules.IsStageCleared("a2"));
        }

        [Test]
        public void ApplyClear_UpdatesQueries()
        {
            CampaignRules rules = Rules();
            rules.ApplyClear("a1");
            Assert.IsTrue(rules.IsStageCleared("a1"));
            Assert.IsTrue(rules.IsStageUnlocked("a2"));
            Assert.AreEqual("a2", rules.GetNextStage().Id);
            Assert.AreEqual(1, rules.ClearedStageCount);
        }

        // ------------------------------------------------------------ save export

        [Test]
        public void Export_IsCampaignOrderedAndRoundTrips()
        {
            CampaignRules rules = Rules("a2", "a1");
            rules.ApplyClear("a3");
            List<string> exported = rules.ExportClearedStageIds();
            CollectionAssert.AreEqual(new[] { "a1", "a2", "a3" }, exported);

            var reloaded = new CampaignRules(TwoByThree(), exported);
            Assert.AreEqual("b1", reloaded.GetNextStage().Id);
        }

        [Test]
        public void Export_ReturnsCopy_MutatingItDoesNotChangeRules()
        {
            CampaignRules rules = Rules("a1");
            rules.ExportClearedStageIds().Add("a2");
            Assert.IsFalse(rules.IsStageCleared("a2"));
        }

        [Test]
        public void Export_KeepsUnknownIdsFromSave()
        {
            CampaignRules rules = Rules("a1", "removed_stage", "a1");
            CollectionAssert.AreEqual(new[] { "a1", "removed_stage" }, rules.ExportClearedStageIds());
            Assert.AreEqual(1, rules.ClearedStageCount);
        }

        // ------------------------------------------------------------ power

        [Test]
        public void CompareToPower_BelowAndMeets()
        {
            CampaignRules rules = Rules();
            Assert.AreEqual(PowerComparison.Below, rules.CompareToPower("a2", 199));
            Assert.AreEqual(PowerComparison.Meets, rules.CompareToPower("a2", 200));
            Assert.AreEqual(PowerComparison.Meets, rules.CompareToPower("a2", 10_000_000_000L));
        }

        [Test]
        public void CompareToPower_IsAdvisory_BelowPowerStageStillPlayable()
        {
            CampaignRules rules = Rules();
            Assert.AreEqual(PowerComparison.Below, rules.CompareToPower("a1", 0));
            Assert.IsTrue(rules.IsStageUnlocked("a1"));
            Assert.IsTrue(rules.ApplyClear("a1").IsFirstClear);
        }

        // ------------------------------------------------------------ validation

        [Test]
        public void Validation_DuplicateStageIdAcrossSectors_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("x", "A", 0, false, 0, 0), new StageInfo("a2", "A", 1, true, 0, 0) }),
                new SectorInfo("B", new[] { new StageInfo("x", "B", 0, false, 0, 0), new StageInfo("b2", "B", 1, true, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("Duplicate stage id 'x'", ex.Message);
        }

        [Test]
        public void Validation_DuplicateStageIdInSameSector_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("x", "A", 0, false, 0, 0), new StageInfo("x", "A", 1, true, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("Duplicate stage id 'x'", ex.Message);
        }

        [Test]
        public void Validation_LastStageNotBoss_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("a1", "A", 0, false, 0, 0), new StageInfo("a2", "A", 1, false, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("Sector 'A' has no boss", ex.Message);
        }

        [Test]
        public void Validation_BossBeforeLastStage_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("a1", "A", 0, true, 0, 0), new StageInfo("a2", "A", 1, true, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("only the last stage may be a boss", ex.Message);
        }

        [Test]
        public void Validation_EmptySector_Throws()
        {
            var sectors = new List<SectorInfo> { new SectorInfo("A", new StageInfo[0]) };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("Sector 'A' has no stages", ex.Message);
        }

        [Test]
        public void Validation_NoSectors_Throws()
        {
            Assert.Throws<ArgumentException>(() => new CampaignRules(new List<SectorInfo>(), null));
        }

        [Test]
        public void Validation_DuplicateSectorId_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("a1", "A", 0, true, 0, 0) }),
                new SectorInfo("A", new[] { new StageInfo("a2", "A", 0, true, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("Duplicate sector id 'A'", ex.Message);
        }

        [Test]
        public void Validation_StageSectorIdMismatch_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("a1", "B", 0, true, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("belongs to sector 'B'", ex.Message);
        }

        [Test]
        public void Validation_IndexInSectorMismatch_Throws()
        {
            var sectors = new List<SectorInfo>
            {
                new SectorInfo("A", new[] { new StageInfo("a1", "A", 0, false, 0, 0), new StageInfo("a2", "A", 5, true, 0, 0) }),
            };
            var ex = Assert.Throws<ArgumentException>(() => new CampaignRules(sectors, null));
            StringAssert.Contains("IndexInSector 5", ex.Message);
        }

        [Test]
        public void StageInfo_InvalidValues_Throw()
        {
            Assert.Throws<ArgumentException>(() => new StageInfo("", "A", 0, false, 0, 0));
            Assert.Throws<ArgumentException>(() => new StageInfo("a1", "A", -1, false, 0, 0));
            Assert.Throws<ArgumentException>(() => new StageInfo("a1", "A", 0, false, -1, 0));
            Assert.Throws<ArgumentException>(() => new StageInfo("a1", "A", 0, false, 0, -1));
        }

        // ------------------------------------------------------------ real campaign shape (4 x 5)

        [Test]
        public void RealShape_FourSectorsOfFive_FullProgression()
        {
            string[] sectorIds = { "intel", "food", "tech", "energy" };
            var sectors = new List<SectorInfo>();
            foreach (string sectorId in sectorIds)
            {
                var stages = new List<StageInfo>();
                for (int i = 0; i < 5; i++)
                    stages.Add(new StageInfo($"{sectorId}_{i + 1}", sectorId, i, i == 4, 100 * (i + 1), i == 4 ? 5 : 1));
                sectors.Add(new SectorInfo(sectorId, stages));
            }

            var rules = new CampaignRules(sectors, null);
            Assert.AreEqual(20, rules.Stages.Count);

            var sectorUnlocks = new List<string>();
            int drives = 0;
            int clears = 0;
            bool endlessReported = false;
            StageInfo next;
            while ((next = rules.GetNextStage()) != null)
            {
                Assert.IsFalse(rules.IsEndlessUnlocked());
                ClearResult result = rules.ApplyClear(next.Id);
                clears++;
                drives += result.DrivesAwarded;
                if (result.UnlockedNewSector)
                {
                    Assert.IsTrue(next.IsBoss);
                    sectorUnlocks.Add(result.UnlockedSectorId);
                }
                if (result.UnlockedEndless)
                {
                    Assert.AreEqual("energy_5", next.Id);
                    endlessReported = true;
                }
            }

            Assert.AreEqual(20, clears);
            Assert.AreEqual(4 * (4 * 1 + 5), drives);
            CollectionAssert.AreEqual(new[] { "food", "tech", "energy" }, sectorUnlocks);
            Assert.IsTrue(endlessReported);
            Assert.IsTrue(rules.IsEndlessUnlocked());
            Assert.AreEqual("energy_5", rules.GetFurthestClearedStage().Id);
        }

        [Test]
        public void RealShape_TechFirstStageNeedsFoodBoss()
        {
            string[] sectorIds = { "intel", "food", "tech", "energy" };
            var sectors = new List<SectorInfo>();
            var cleared = new List<string>();
            foreach (string sectorId in sectorIds)
            {
                var stages = new List<StageInfo>();
                for (int i = 0; i < 5; i++)
                    stages.Add(new StageInfo($"{sectorId}_{i + 1}", sectorId, i, i == 4, 0, 0));
                sectors.Add(new SectorInfo(sectorId, stages));
            }
            for (int i = 1; i <= 5; i++) cleared.Add($"intel_{i}");
            for (int i = 1; i <= 4; i++) cleared.Add($"food_{i}");

            var rules = new CampaignRules(sectors, cleared);
            Assert.IsTrue(rules.IsSectorUnlocked("food"));
            Assert.IsFalse(rules.IsSectorUnlocked("tech"));
            Assert.AreEqual("food_5", rules.GetNextStage().Id);

            ClearResult result = rules.ApplyClear("food_5");
            Assert.AreEqual("tech", result.UnlockedSectorId);
            Assert.IsTrue(rules.IsStageUnlocked("tech_1"));
            Assert.IsFalse(rules.IsSectorUnlocked("energy"));
        }
    }
}
