using System;
using CtrlZed.Logic.Economy;
using NUnit.Framework;

namespace CtrlZed.Tests.Economy
{
    public class PowerCalculatorTests
    {
        private static readonly PowerWeights Weights = new PowerWeights(attack: 2, health: 0.5, defense: 3, osHealth: 0.25);

        private static readonly ShipStats BaseShip = new ShipStats(attack: 10, health: 100, defense: 5, fireRate: 1.5);

        [Test]
        public void Calculate_MatchesFormula()
        {
            var ships = new[] { BaseShip, new ShipStats(20, 50, 0, 1) };
            // ship1: 10*1.5*2 + 100*0.5 + 5*3 = 30 + 50 + 15 = 95
            // ship2: 20*1*2 + 50*0.5 + 0 = 40 + 25 = 65
            // os: 200 * 0.25 = 50
            Assert.AreEqual(210, PowerCalculator.Calculate(ships, 200, Weights));
        }

        [Test]
        public void Calculate_RoundsHalfAwayFromZero()
        {
            var ships = new[] { new ShipStats(0, 1, 0, 0) };
            Assert.AreEqual(1, PowerCalculator.Calculate(ships, 0, new PowerWeights(0, 0.5, 0, 0)));
            Assert.AreEqual(3, PowerCalculator.Calculate(ships, 0, new PowerWeights(0, 2.5, 0, 0)));
        }

        [Test]
        public void Calculate_EmptySquad_IsOsOnly()
        {
            Assert.AreEqual(50, PowerCalculator.Calculate(new ShipStats[0], 200, Weights));
        }

        [TestCase("attack")]
        [TestCase("health")]
        [TestCase("defense")]
        [TestCase("fireRate")]
        [TestCase("osHealth")]
        public void Calculate_IncreasesWhenAnyStatIncreases(string stat)
        {
            const double osHealth = 200;
            long before = PowerCalculator.Calculate(new[] { BaseShip }, osHealth, Weights);

            ShipStats s = BaseShip;
            double os = osHealth;
            switch (stat)
            {
                case "attack": s = new ShipStats(s.Attack + 1, s.Health, s.Defense, s.FireRate); break;
                case "health": s = new ShipStats(s.Attack, s.Health + 10, s.Defense, s.FireRate); break;
                case "defense": s = new ShipStats(s.Attack, s.Health, s.Defense + 1, s.FireRate); break;
                case "fireRate": s = new ShipStats(s.Attack, s.Health, s.Defense, s.FireRate + 0.5); break;
                case "osHealth": os += 10; break;
            }

            long after = PowerCalculator.Calculate(new[] { s }, os, Weights);
            Assert.Greater(after, before);
        }

        [Test]
        public void Calculate_IncreasesWhenUpgradeIsBought()
        {
            var table = new UpgradeTable(
                new GrowthCurve(10, 2, 10, 1.1),
                new GrowthCurve(100, 20, 10, 1.1),
                new GrowthCurve(5, 1, 10, 1.1),
                new GrowthCurve(1, 0.1, 10, 1.1));
            var levels = new ClassUpgradeLevels("defender");
            var purchaser = new UpgradePurchaser(new Wallet(10000, 0), table, levels);

            foreach (Stat stat in Enum.GetValues(typeof(Stat)))
            {
                long before = PowerOf(table, levels);
                Assert.IsTrue(purchaser.TryUpgrade(stat));
                Assert.Greater(PowerOf(table, levels), before, stat.ToString());
            }
        }

        [Test]
        public void Calculate_ClampsAtLongMaxValue()
        {
            var ships = new[] { new ShipStats(1e300, 0, 0, 1e300) };
            Assert.AreEqual(long.MaxValue, PowerCalculator.Calculate(ships, 0, Weights));
            Assert.AreEqual(long.MaxValue, PowerCalculator.Calculate(new ShipStats[0], 1e30, Weights));
        }

        [Test]
        public void Calculate_InvalidInput_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => PowerCalculator.Calculate(null, 0, Weights));
            Assert.Throws<ArgumentOutOfRangeException>(() => PowerCalculator.Calculate(new ShipStats[0], -1, Weights));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                PowerCalculator.Calculate(new[] { new ShipStats(-1, 0, 0, 0) }, 0, Weights));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                PowerCalculator.Calculate(new[] { new ShipStats(0, double.NaN, 0, 0) }, 0, Weights));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                PowerCalculator.Calculate(new[] { BaseShip }, 0, new PowerWeights(-1, 0, 0, 0)));
        }

        private static long PowerOf(UpgradeTable table, ClassUpgradeLevels levels)
        {
            var ship = new ShipStats(
                table.GetValue(Stat.Attack, levels),
                table.GetValue(Stat.Health, levels),
                table.GetValue(Stat.Defense, levels),
                table.GetValue(Stat.FireRate, levels));
            return PowerCalculator.Calculate(new[] { ship }, 100, Weights);
        }
    }
}
