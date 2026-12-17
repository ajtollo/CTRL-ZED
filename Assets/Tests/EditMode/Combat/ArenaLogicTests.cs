using System;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Run;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Combat
{
    public class FormationTests
    {
        [Test]
        public void Empty_ReturnsNoSlots() => Assert.AreEqual(0, Formation.Slots(0).Length);

        [Test]
        public void OneShip_IsStraightAhead()
        {
            var s = Formation.Slots(1);
            Assert.AreEqual(0, s[0].x, 1e-6);
            Assert.AreEqual(Formation.DefaultRadiusY, s[0].y, 1e-6);
        }

        [Test]
        public void ThreeShips_MatchDesign_LeaderFrontCentre_FlanksLeftRight()
        {
            var s = Formation.Slots(3, leaderIndex: 0);
            Assert.AreEqual(0, s[0].x, 1e-6);                 // leader centre
            Assert.Less(s[1].x, 0);                           // next ship left
            Assert.Greater(s[2].x, 0);                        // last ship right
            Assert.Greater(s[0].y, s[1].y);                   // leader in front
            Assert.AreEqual(s[1].y, s[2].y, 1e-6);            // flanks level
            Assert.AreEqual(-s[1].x, s[2].x, 1e-6);           // symmetric
        }

        [Test]
        public void Leader_CanBeAnyShip()
        {
            var s = Formation.Slots(3, leaderIndex: 2);
            Assert.AreEqual(0, s[2].x, 1e-6);
            Assert.Less(s[0].x, 0);
            Assert.Greater(s[1].x, 0);
        }

        [Test]
        public void FourShips_AllSlotsDistinct_AndAboveCore()
        {
            var s = Formation.Slots(4);
            for (int i = 0; i < 4; i++)
            {
                Assert.Greater(s[i].y, 0, "slot " + i);
                for (int j = i + 1; j < 4; j++)
                    Assert.IsFalse(Math.Abs(s[i].x - s[j].x) < 1e-6 && Math.Abs(s[i].y - s[j].y) < 1e-6);
            }
            // leader takes a front slot
            Assert.AreEqual(Math.Max(s[1].y, Math.Max(s[2].y, s[3].y)), s[0].y, 1e-6);
        }

        [Test]
        public void BadLeaderIndex_FallsBackToFirstShip()
        {
            var s = Formation.Slots(3, leaderIndex: 9);
            Assert.AreEqual(0, s[0].x, 1e-6);
        }

        [Test]
        public void NegativeCount_Throws() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => Formation.Slots(-1));
    }

    public class SkillStatusTests
    {
        [Test]
        public void NeverCast_IsReady() =>
            Assert.AreEqual(SkillState.Ready, SkillStatus.Evaluate(10, null, 5, 2).State);

        [Test]
        public void WithinLifetime_IsCasting()
        {
            var s = SkillStatus.Evaluate(now: 11, lastCastTime: 10, cooldown: 8, lifetime: 3);
            Assert.AreEqual(SkillState.Casting, s.State);
            Assert.AreEqual(2, s.SecondsLeft, 1e-9);
        }

        [Test]
        public void AfterLifetime_IsCooldown_WithTimeFromCast()
        {
            var s = SkillStatus.Evaluate(now: 14, lastCastTime: 10, cooldown: 8, lifetime: 3);
            Assert.AreEqual(SkillState.Cooldown, s.State);
            Assert.AreEqual(4, s.SecondsLeft, 1e-9);
            Assert.AreEqual(4, s.DisplaySeconds);
        }

        [Test]
        public void DisplaySeconds_RoundsUp()
        {
            var s = SkillStatus.Evaluate(now: 13.9, lastCastTime: 10, cooldown: 8, lifetime: 0);
            Assert.AreEqual(5, s.DisplaySeconds); // 4.1s left
        }

        [Test]
        public void AfterCooldown_IsReady() =>
            Assert.AreEqual(SkillState.Ready, SkillStatus.Evaluate(19, 10, 8, 3).State);

        [Test]
        public void LifetimeLongerThanCooldown_StillCasting() =>
            Assert.AreEqual(SkillState.Casting, SkillStatus.Evaluate(14, 10, 2, 6).State);

        [Test]
        public void ClockBeforeCast_IsReady() =>
            Assert.AreEqual(SkillState.Ready, SkillStatus.Evaluate(5, 10, 8, 3).State);
    }

    public class RunEarningsTests
    {
        [Test]
        public void Coins_Accumulate_AndAreKeptOnDefeat()
        {
            var r = new RunEarnings(1, stageAlreadyCleared: false);
            r.AddCoins(100);
            r.AddCoins(40);
            r.Finish(won: false);
            Assert.AreEqual(140, r.Coins);
            Assert.AreEqual(0, r.DrivesEarned);
        }

        [Test]
        public void FirstClear_PaysDrives()
        {
            var r = new RunEarnings(1, stageAlreadyCleared: false);
            Assert.AreEqual(1, r.DrivesOnOffer);
            r.Finish(won: true);
            Assert.AreEqual(1, r.DrivesEarned);
        }

        [Test]
        public void ReplayingClearedStage_PaysNoDrives()
        {
            var r = new RunEarnings(1, stageAlreadyCleared: true);
            Assert.AreEqual(0, r.DrivesOnOffer);
            r.Finish(won: true);
            Assert.AreEqual(0, r.DrivesEarned);
        }

        [Test]
        public void NoDrivesBeforeTheRunEnds() =>
            Assert.AreEqual(0, new RunEarnings(1, false).DrivesEarned);

        [Test]
        public void CoinsAfterFinish_AreIgnored()
        {
            var r = new RunEarnings(1, false);
            r.Finish(won: false);
            r.AddCoins(50);
            Assert.AreEqual(0, r.Coins);
        }

        [Test]
        public void Finish_OnlyFirstCallCounts()
        {
            var r = new RunEarnings(1, false);
            r.Finish(won: false);
            r.Finish(won: true);
            Assert.IsFalse(r.Won);
        }

        [Test]
        public void NonPositiveCoins_AreIgnored()
        {
            var r = new RunEarnings(1, false);
            r.AddCoins(0);
            r.AddCoins(-5);
            Assert.AreEqual(0, r.Coins);
        }

        [Test]
        public void Coins_SaturateInsteadOfOverflowing()
        {
            var r = new RunEarnings(0, false);
            r.AddCoins(long.MaxValue);
            r.AddCoins(10);
            Assert.AreEqual(long.MaxValue, r.Coins);
        }

        [Test]
        public void NegativeDrives_Throws() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => new RunEarnings(-1, false));
    }
}
