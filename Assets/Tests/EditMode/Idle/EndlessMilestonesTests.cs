using System;
using CtrlZed.Logic.Idle;
using NUnit.Framework;

namespace CtrlZed.Tests.Idle
{
    public class EndlessMilestonesTests
    {
        [Test]
        public void Best15_Reached32_TwoMilestones()
        {
            var r = EndlessMilestones.GetDrivesForRun(15, 32);
            Assert.AreEqual(2, r.MilestonesCrossed);
            Assert.AreEqual(2, r.Drives);
            Assert.AreEqual(32, r.NewBest);
            Assert.IsTrue(r.IsNewBest);
        }

        [Test]
        public void ReachedEqualsBest_NoDrives()
        {
            var r = EndlessMilestones.GetDrivesForRun(30, 30);
            Assert.AreEqual(0, r.Drives);
            Assert.AreEqual(30, r.NewBest);
            Assert.IsFalse(r.IsNewBest);
        }

        [Test]
        public void ReachedBelowBest_NoDrives_BestKept()
        {
            var r = EndlessMilestones.GetDrivesForRun(45, 12);
            Assert.AreEqual(0, r.MilestonesCrossed);
            Assert.AreEqual(0, r.Drives);
            Assert.AreEqual(45, r.NewBest);
            Assert.IsFalse(r.IsNewBest);
        }

        [Test]
        public void ReachedExactlyOnMilestone_Counts()
        {
            var r = EndlessMilestones.GetDrivesForRun(19, 20);
            Assert.AreEqual(1, r.MilestonesCrossed);
            Assert.AreEqual(20, r.NewBest);
        }

        [Test]
        public void BestExactlyOnMilestone_NotCountedAgain()
        {
            var r = EndlessMilestones.GetDrivesForRun(20, 29);
            Assert.AreEqual(0, r.MilestonesCrossed);
            Assert.AreEqual(29, r.NewBest);
            Assert.IsTrue(r.IsNewBest);

            r = EndlessMilestones.GetDrivesForRun(20, 30);
            Assert.AreEqual(1, r.MilestonesCrossed);
        }

        [Test]
        public void FirstRun_Best0()
        {
            Assert.AreEqual(0, EndlessMilestones.GetDrivesForRun(0, 0).Drives);
            Assert.AreEqual(0, EndlessMilestones.GetDrivesForRun(0, 9).Drives);
            Assert.AreEqual(1, EndlessMilestones.GetDrivesForRun(0, 10).Drives);
            var r = EndlessMilestones.GetDrivesForRun(0, 37);
            Assert.AreEqual(3, r.MilestonesCrossed);
            Assert.AreEqual(37, r.NewBest);
        }

        [Test]
        public void NewBestWithoutMilestone_NoDrives()
        {
            var r = EndlessMilestones.GetDrivesForRun(11, 18);
            Assert.AreEqual(0, r.Drives);
            Assert.AreEqual(18, r.NewBest);
            Assert.IsTrue(r.IsNewBest);
        }

        [Test]
        public void DrivesPerMilestone_Multiplies()
        {
            var r = EndlessMilestones.GetDrivesForRun(15, 32, 10, 3);
            Assert.AreEqual(2, r.MilestonesCrossed);
            Assert.AreEqual(6, r.Drives);
        }

        [Test]
        public void CustomMilestoneInterval()
        {
            var r = EndlessMilestones.GetDrivesForRun(4, 16, 5);
            Assert.AreEqual(3, r.MilestonesCrossed); // 5, 10, 15
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => EndlessMilestones.GetDrivesForRun(-1, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => EndlessMilestones.GetDrivesForRun(0, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => EndlessMilestones.GetDrivesForRun(0, 10, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => EndlessMilestones.GetDrivesForRun(0, 10, 10, -1));
        }
    }
}
