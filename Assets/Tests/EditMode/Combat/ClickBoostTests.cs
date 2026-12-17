using System;
using CtrlZed.Logic.Combat;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Combat
{
    public class ClickBoostTests
    {
        private static ClickBoost Make() => new ClickBoost(new ClickBoostConfig
        {
            GainPerClick = 0.1, MaxMultiplier = 3, DecayDelay = 0.5, DecayPerSecond = 0.5,
        });

        [Test]
        public void NoClicks_IsNormalFireRate()
        {
            var b = Make();
            b.Tick(10);
            Assert.AreEqual(1.0, b.Multiplier, 1e-9);
            Assert.IsFalse(b.IsActive);
        }

        [Test]
        public void EachClick_RaisesMultiplier()
        {
            var b = Make();
            b.RegisterClick();
            Assert.AreEqual(1.2, b.Multiplier, 1e-9); // 1 + 0.1 * (3 - 1)
            b.RegisterClick();
            Assert.AreEqual(1.4, b.Multiplier, 1e-9);
        }

        [Test]
        public void Spamming_CapsAtMaxMultiplier()
        {
            var b = Make();
            for (int i = 0; i < 100; i++) b.RegisterClick();
            Assert.AreEqual(1.0, b.Meter, 1e-9);
            Assert.AreEqual(3.0, b.Multiplier, 1e-9);
        }

        [Test]
        public void Meter_HoldsDuringDecayDelay()
        {
            var b = Make();
            for (int i = 0; i < 5; i++) b.RegisterClick();
            b.Tick(0.5);
            Assert.AreEqual(0.5, b.Meter, 1e-9);
        }

        [Test]
        public void Meter_DrainsAfterDelay()
        {
            var b = Make();
            for (int i = 0; i < 5; i++) b.RegisterClick(); // 0.5
            b.Tick(0.5); // delay
            b.Tick(0.4); // drains 0.2
            Assert.AreEqual(0.3, b.Meter, 1e-9);
        }

        [Test]
        public void SingleLongTick_OnlyDrainsPastTheDelay()
        {
            var b = Make();
            for (int i = 0; i < 5; i++) b.RegisterClick(); // 0.5
            b.Tick(0.9); // 0.5 held, 0.4 draining
            Assert.AreEqual(0.3, b.Meter, 1e-9);
        }

        [Test]
        public void Meter_NeverGoesBelowZero()
        {
            var b = Make();
            b.RegisterClick();
            b.Tick(100);
            Assert.AreEqual(0, b.Meter, 1e-9);
            Assert.AreEqual(1.0, b.Multiplier, 1e-9);
        }

        [Test]
        public void ClickingAgain_RestartsTheDelay()
        {
            var b = Make();
            for (int i = 0; i < 5; i++) b.RegisterClick(); // 0.5
            b.Tick(0.4);
            b.RegisterClick(); // 0.6, delay restarts
            b.Tick(0.4);
            Assert.AreEqual(0.6, b.Meter, 1e-9);
        }

        [Test]
        public void SteadyClicking_KeepsBoostUp()
        {
            var b = Make();
            for (int i = 0; i < 50; i++) { b.RegisterClick(); b.Tick(0.2); } // 5 clicks/s
            Assert.Greater(b.Multiplier, 2.5);
        }

        [TestCase(-1.0)]
        [TestCase(0.0)]
        [TestCase(double.NaN)]
        public void BadDeltas_AreIgnored(double dt)
        {
            var b = Make();
            for (int i = 0; i < 5; i++) b.RegisterClick();
            b.Tick(dt);
            Assert.AreEqual(0.5, b.Meter, 1e-9);
        }

        [Test]
        public void Reset_ClearsMeter()
        {
            var b = Make();
            b.RegisterClick();
            b.Reset();
            Assert.AreEqual(1.0, b.Multiplier, 1e-9);
        }

        [Test]
        public void InvalidConfig_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ClickBoost(new ClickBoostConfig { MaxMultiplier = 0.5 }));
            Assert.Throws<ArgumentException>(() => new ClickBoost(new ClickBoostConfig { DecayPerSecond = -1 }));
        }

        [Test]
        public void DefaultConfig_ReachesMaxInThirteenClicks()
        {
            var b = new ClickBoost();
            for (int i = 0; i < 13; i++) b.RegisterClick();
            Assert.AreEqual(2.5, b.Multiplier, 1e-9);
        }
    }
}
