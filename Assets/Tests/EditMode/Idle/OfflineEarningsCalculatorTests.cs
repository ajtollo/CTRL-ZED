using System;
using CtrlZed.Logic.Idle;
using NUnit.Framework;

namespace CtrlZed.Tests.Idle
{
    public class OfflineEarningsCalculatorTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        private static OfflineEarningsConfig Config() => new OfflineEarningsConfig
        {
            MaxDuration = TimeSpan.FromHours(8),
            CoinsPerMinutePerStage = 2.0,
            CoinsPerMinutePerEndlessWave = 0.5,
            MinimumAwaySeconds = 60,
        };

        [Test]
        public void DefaultConfig_HasEightHourCap()
        {
            Assert.AreEqual(TimeSpan.FromHours(8), new OfflineEarningsConfig().MaxDuration);
        }

        [Test]
        public void ZeroElapsed_AwardsNothing()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0, 5, 10, Config());
            Assert.AreEqual(0, r.Coins);
            Assert.AreEqual(TimeSpan.Zero, r.AwayTime);
            Assert.AreEqual(TimeSpan.Zero, r.CappedTime);
            Assert.IsFalse(r.WasCapped);
            Assert.IsFalse(r.HasEarnings);
        }

        [Test]
        public void NormalElapsed_UsesRateTimesMinutes()
        {
            // rate = 5*2 + 10*0.5 = 15 / min; 90 min → 1350
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddMinutes(90), 5, 10, Config());
            Assert.AreEqual(1350, r.Coins);
            Assert.AreEqual(TimeSpan.FromMinutes(90), r.AwayTime);
            Assert.AreEqual(TimeSpan.FromMinutes(90), r.CappedTime);
            Assert.IsFalse(r.WasCapped);
            Assert.AreEqual(15.0, r.CoinsPerMinute, 1e-9);
        }

        [Test]
        public void OverCap_IsClampedToMaxDuration()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddHours(30), 5, 10, Config());
            Assert.AreEqual(15L * 8 * 60, r.Coins);
            Assert.AreEqual(TimeSpan.FromHours(30), r.AwayTime);
            Assert.AreEqual(TimeSpan.FromHours(8), r.CappedTime);
            Assert.IsTrue(r.WasCapped);
        }

        [Test]
        public void ExactlyAtCap_IsNotFlaggedCapped()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddHours(8), 5, 10, Config());
            Assert.AreEqual(15L * 8 * 60, r.Coins);
            Assert.IsFalse(r.WasCapped);
        }

        [Test]
        public void NegativeElapsed_ClockMovedBack_AwardsNothing()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddHours(-3), 5, 10, Config());
            Assert.AreEqual(0, r.Coins);
            Assert.AreEqual(TimeSpan.Zero, r.AwayTime);
            Assert.AreEqual(TimeSpan.Zero, r.CappedTime);
            Assert.IsFalse(r.WasCapped);
        }

        [Test]
        public void UnderMinimum_AwardsNothing()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddSeconds(59), 5, 10, Config());
            Assert.AreEqual(0, r.Coins);
            Assert.AreEqual(TimeSpan.FromSeconds(59), r.AwayTime);
            Assert.AreEqual(TimeSpan.Zero, r.CappedTime);
        }

        [Test]
        public void ExactlyMinimum_Awards()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddSeconds(60), 5, 10, Config());
            Assert.AreEqual(15, r.Coins);
        }

        [Test]
        public void Coins_AreRoundedDown()
        {
            // rate = 1*2 + 1*0.5 = 2.5 / min; 61 s → 2.5416… → 2
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddSeconds(61), 1, 1, Config());
            Assert.AreEqual(2, r.Coins);
            // 3 min → 7.5 → 7
            r = OfflineEarningsCalculator.Calculate(T0, T0.AddMinutes(3), 1, 1, Config());
            Assert.AreEqual(7, r.Coins);
        }

        [TestCase(0, 0, 0.0)]
        [TestCase(3, 0, 6.0)]
        [TestCase(0, 4, 2.0)]
        [TestCase(7, 21, 24.5)]
        [TestCase(-5, -5, 0.0)]
        public void RateFormula(int stage, int wave, double expected)
        {
            Assert.AreEqual(expected, OfflineEarningsCalculator.GetCoinsPerMinute(stage, wave, Config()), 1e-9);
        }

        [Test]
        public void NoProgress_AwardsNothing()
        {
            var r = OfflineEarningsCalculator.Calculate(T0, T0.AddHours(2), 0, 0, Config());
            Assert.AreEqual(0, r.Coins);
            Assert.AreEqual(TimeSpan.FromHours(2), r.CappedTime);
        }

        [Test]
        public void LocalKind_IsConvertedToUtc()
        {
            DateTime localNow = T0.AddMinutes(10).ToLocalTime();
            var r = OfflineEarningsCalculator.Calculate(T0, localNow, 5, 10, Config());
            Assert.AreEqual(TimeSpan.FromMinutes(10), r.AwayTime);
            Assert.AreEqual(150, r.Coins);
        }

        [Test]
        public void UnspecifiedKind_IsTreatedAsUtc()
        {
            DateTime unspecifiedSave = DateTime.SpecifyKind(T0, DateTimeKind.Unspecified);
            var r = OfflineEarningsCalculator.Calculate(unspecifiedSave, T0.AddMinutes(10), 5, 10, Config());
            Assert.AreEqual(TimeSpan.FromMinutes(10), r.AwayTime);
        }

        [Test]
        public void NullConfig_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => OfflineEarningsCalculator.Calculate(T0, T0, 1, 1, null));
        }

        [Test]
        public void InvalidConfig_Throws()
        {
            var c = Config();
            c.MaxDuration = TimeSpan.Zero;
            Assert.Throws<ArgumentException>(() => OfflineEarningsCalculator.Calculate(T0, T0, 1, 1, c));
            c = Config();
            c.CoinsPerMinutePerStage = -1;
            Assert.Throws<ArgumentException>(() => OfflineEarningsCalculator.Calculate(T0, T0, 1, 1, c));
        }
    }
}
