using System;
using CtrlZed.Logic.Economy;
using NUnit.Framework;

namespace CtrlZed.Tests.Economy
{
    public class GrowthCurveTests
    {
        [Test]
        public void ValueAt_IsLinearInLevel()
        {
            var curve = new GrowthCurve(10, 2.5, 100, 1.15);
            Assert.AreEqual(10.0, curve.ValueAt(0), 1e-9);
            Assert.AreEqual(12.5, curve.ValueAt(1), 1e-9);
            Assert.AreEqual(35.0, curve.ValueAt(10), 1e-9);
        }

        [Test]
        public void CostAt_IsExponentialAndRoundedUp()
        {
            var curve = new GrowthCurve(0, 1, 10, 1.15);
            Assert.AreEqual(10, curve.CostAt(0));
            Assert.AreEqual(12, curve.CostAt(1));  // 11.5 -> 12
            Assert.AreEqual(14, curve.CostAt(2));  // 13.225 -> 14
            Assert.AreEqual(41, curve.CostAt(10)); // 40.455... -> 41
        }

        [Test]
        public void CostAt_IgnoresFloatingPointNoise()
        {
            // 100 * 1.1^2 evaluates to 121.00000000000002 in doubles.
            var curve = new GrowthCurve(0, 1, 100, 1.1);
            Assert.AreEqual(121, curve.CostAt(2));
        }

        [Test]
        public void CostAt_GrowthOfOne_IsFlat()
        {
            var curve = new GrowthCurve(0, 1, 50, 1);
            Assert.AreEqual(50, curve.CostAt(0));
            Assert.AreEqual(50, curve.CostAt(1000));
        }

        [Test]
        public void CostAt_NeverDecreases()
        {
            var curve = new GrowthCurve(0, 1, 7, 1.07);
            long previous = curve.CostAt(0);
            for (int level = 1; level < 500; level++)
            {
                long cost = curve.CostAt(level);
                Assert.GreaterOrEqual(cost, previous, "level " + level);
                previous = cost;
            }
        }

        [Test]
        public void CostAt_HugeLevel_ClampsAtLongMaxValue()
        {
            var curve = new GrowthCurve(0, 1, 100, 2);
            Assert.AreEqual(long.MaxValue, curve.CostAt(62));      // 100 * 2^62 > long.MaxValue
            Assert.AreEqual(long.MaxValue, curve.CostAt(5000));    // double overflows to infinity
            Assert.AreEqual(long.MaxValue, curve.CostAt(int.MaxValue));
            Assert.Less(curve.CostAt(55), long.MaxValue);
        }

        [Test]
        public void NegativeLevel_Throws()
        {
            var curve = new GrowthCurve(1, 1, 1, 1.1);
            Assert.Throws<ArgumentOutOfRangeException>(() => curve.ValueAt(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => curve.CostAt(-1));
        }

        [Test]
        public void InvalidConstructorArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GrowthCurve(1, 1, 10, 0.99));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GrowthCurve(1, 1, -1, 1.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GrowthCurve(double.NaN, 1, 10, 1.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GrowthCurve(1, double.PositiveInfinity, 10, 1.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GrowthCurve(1, 1, 10, double.NaN));
        }
    }
}
