using System;
using CtrlZed.Logic.Combat;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Combat
{
    public class BreachTimerTests
    {
        private static readonly Func<double> Half = () => 0.5;

        [Test]
        public void Unconfigured_DealsNoDamage()
        {
            var t = new BreachTimer();
            Assert.AreEqual(0, t.Tick(100, Half));
        }

        [Test]
        public void FirstCountdown_UsesConfiguredInterval()
        {
            var t = new BreachTimer();
            t.Configure(30, 2, 4);
            Assert.AreEqual(30, t.Remaining, 1e-9);
            Assert.AreEqual(0, t.Tick(29.9, Half));
            Assert.AreEqual(3, t.Tick(0.1, Half), 1e-9);
            Assert.AreEqual(30, t.Remaining, 1e-9);
        }

        [Test]
        public void LongStep_CanBreachSeveralTimes()
        {
            var t = new BreachTimer();
            t.Configure(5, 10, 10);
            Assert.AreEqual(20, t.Tick(12, Half), 1e-9);
            Assert.AreEqual(3, t.Remaining, 1e-9);
        }

        [Test]
        public void Damage_UsesRandomBetweenMinAndMax()
        {
            var t = new BreachTimer();
            t.Configure(1, 2, 6);
            Assert.AreEqual(2, t.Tick(1, () => 0), 1e-9);
            Assert.AreEqual(6, t.Tick(1, () => 1), 1e-9);
        }

        [Test]
        public void SwappedRange_IsNormalised()
        {
            var t = new BreachTimer();
            t.Configure(1, 8, 2);
            Assert.AreEqual(2, t.MinDamage);
            Assert.AreEqual(8, t.MaxDamage);
        }

        [Test]
        public void Reconfigure_RestartsCountdown()
        {
            var t = new BreachTimer();
            t.Configure(10, 1, 1);
            t.Tick(9, Half);
            t.Configure(20, 1, 1);
            Assert.AreEqual(20, t.Remaining, 1e-9);
            Assert.AreEqual(0, t.Elapsed, 1e-9);
        }

        [TestCase(0.0)]
        [TestCase(-1.0)]
        [TestCase(double.NaN)]
        public void BadDeltas_AreIgnored(double dt)
        {
            var t = new BreachTimer();
            t.Configure(1, 1, 1);
            Assert.AreEqual(0, t.Tick(dt, Half));
            Assert.AreEqual(1, t.Remaining, 1e-9);
        }

        [Test]
        public void InvalidInterval_Throws()
        {
            var t = new BreachTimer();
            Assert.Throws<ArgumentException>(() => t.Configure(0, 1, 1));
            Assert.Throws<ArgumentException>(() => t.Configure(double.PositiveInfinity, 1, 1));
        }
    }
}
