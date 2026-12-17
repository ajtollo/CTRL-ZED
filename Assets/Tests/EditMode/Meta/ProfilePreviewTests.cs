using System;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Meta
{
    public class ProfilePreviewTests
    {
        private static Profile NewProfile(long coins = 0) =>
            new Profile(GameCatalog.CreateDefault(), new SaveDataV2 { coins = coins });

        [Test]
        public void Quote_ShowsCurrentAndNewValue()
        {
            var p = NewProfile(100_000);
            var q = p.QuoteUpgrade("enforcer", Stat.Attack, 10);
            Assert.AreEqual(p.GetStat("enforcer", Stat.Attack), q.CurrentValue, 1e-9);
            Assert.AreEqual(p.StatAt("enforcer", Stat.Attack, 10), q.NewValue, 1e-9);
        }

        [Test]
        public void Quote_PowerGain_MatchesPowerAfterBuying()
        {
            var p = NewProfile(100_000);
            var q = p.QuoteUpgrade("defender", Stat.Defense, 3);
            long before = p.Power;
            Assert.IsTrue(p.TryUpgrade("defender", Stat.Defense, 3));
            Assert.AreEqual(p.Power - before, q.PowerGain);
            Assert.Greater(q.PowerGain, 0);
        }

        [Test]
        public void Quote_ForClassNotInSquad_HasNoPowerGain() =>
            Assert.AreEqual(0, NewProfile(100_000).QuoteUpgrade("hacker", Stat.Attack, 1).PowerGain);

        [Test]
        public void OsQuote_HealthGainsPower_RegenDoesNot()
        {
            var p = NewProfile(100_000);
            var hp = p.QuoteOs(OsUpgrade.Health, 1);
            Assert.AreEqual(p.OsMaxHealth + 60, hp.NewValue, 1e-9);
            Assert.Greater(hp.PowerGain, 0);
            Assert.AreEqual(0, p.QuoteOs(OsUpgrade.Regen, 1).PowerGain);
            Assert.AreEqual(p.OsAt(OsUpgrade.Regen, 1), p.QuoteOs(OsUpgrade.Regen, 1).NewValue, 1e-9);
        }

        [Test]
        public void StageLookups()
        {
            var p = NewProfile();
            Assert.AreEqual(450, p.RecommendedPower("1-1"));
            Assert.AreEqual(3, p.FirstClearDrives("1-5"));
            Assert.IsTrue(p.IsBossStage("1-10"));
            Assert.IsFalse(p.IsBossStage("1-9"));
            Assert.That(p.ParSeconds("1-1"), Is.InRange(130, 170));
            Assert.IsNull(p.BestSeconds("1-1"));
            Assert.AreEqual(0, p.RecommendedPower("nope"));
        }

        [Test]
        public void UnlockCost()
        {
            var p = NewProfile();
            Assert.AreEqual(0, p.UnlockCost("defender"));
            Assert.AreEqual(8, p.UnlockCost("analyst"));
            Assert.AreEqual(12, p.UnlockCost("hacker"));
        }

        [Test]
        public void Tutorial_Flag_IsSaved()
        {
            var p = NewProfile();
            Assert.IsTrue(p.IsFirstTime);
            p.CompleteTutorial();
            Assert.IsFalse(p.IsFirstTime);
            Assert.IsTrue(p.Data.tutorialDone);
        }

        [Test]
        public void ComputePower_ForPeekedSlot_MatchesLoadedProfile()
        {
            var p = NewProfile(100_000);
            p.TryUpgrade("enforcer", Stat.Attack, 5);
            var copy = new SaveDataV2
            {
                coins = p.Data.coins,
                unlockedClassIds = new System.Collections.Generic.List<string>(p.Data.unlockedClassIds),
                classLevels = p.Data.classLevels,
            };
            Assert.AreEqual(p.Power, Profile.ComputePower(GameCatalog.CreateDefault(), copy));
        }
    }
}
