using System;
using CtrlZed.Logic.Economy;
using NUnit.Framework;

namespace CtrlZed.Tests.Economy
{
    public class UpgradeTests
    {
        private static UpgradeTable CreateTable()
        {
            return new UpgradeTable(
                attack: new GrowthCurve(10, 2, 100, 1.5),
                health: new GrowthCurve(100, 20, 80, 1.2),
                defense: new GrowthCurve(5, 1, 60, 1.3),
                fireRate: new GrowthCurve(1, 0.1, 150, 2));
        }

        [Test]
        public void ClassUpgradeLevels_GetSet_PerStat()
        {
            var levels = new ClassUpgradeLevels("defender");
            levels.SetLevel(Stat.Attack, 1);
            levels.SetLevel(Stat.Health, 2);
            levels.SetLevel(Stat.Defense, 3);
            levels.SetLevel(Stat.FireRate, 4);

            Assert.AreEqual(1, levels.attackLevel);
            Assert.AreEqual(2, levels.GetLevel(Stat.Health));
            Assert.AreEqual(3, levels.GetLevel(Stat.Defense));
            Assert.AreEqual(4, levels.GetLevel(Stat.FireRate));
            Assert.Throws<ArgumentOutOfRangeException>(() => levels.SetLevel(Stat.Attack, -1));
        }

        [Test]
        public void ClassUpgradeLevels_IsSerializable()
        {
            Assert.IsTrue(Attribute.IsDefined(typeof(ClassUpgradeLevels), typeof(SerializableAttribute)));
        }

        [Test]
        public void UpgradeTable_UsesCurvePerStat()
        {
            var table = CreateTable();
            var levels = new ClassUpgradeLevels("enforcer") { healthLevel = 2 };

            Assert.AreEqual(140.0, table.GetValue(Stat.Health, levels), 1e-9);
            Assert.AreEqual(116, table.GetCost(Stat.Health, levels)); // 80 * 1.44 = 115.2 -> 116
            Assert.AreEqual(10.0, table.GetValue(Stat.Attack, levels), 1e-9);
            Assert.AreEqual(100, table.GetCost(Stat.Attack, levels));
        }

        [Test]
        public void UpgradeTable_NullCurve_Throws()
        {
            var c = new GrowthCurve(1, 1, 1, 1);
            Assert.Throws<ArgumentNullException>(() => new UpgradeTable(null, c, c, c));
        }

        [Test]
        public void TryUpgrade_Success_SpendsCostAndIncrementsLevel()
        {
            var wallet = new Wallet(1000, 0);
            var levels = new ClassUpgradeLevels("analyst");
            var purchaser = new UpgradePurchaser(wallet, CreateTable(), levels);

            Assert.AreEqual(100, purchaser.GetNextCost(Stat.Attack));
            Assert.IsTrue(purchaser.TryUpgrade(Stat.Attack));
            Assert.AreEqual(900, wallet.Coins);
            Assert.AreEqual(1, levels.attackLevel);

            Assert.AreEqual(150, purchaser.GetNextCost(Stat.Attack));
            Assert.IsTrue(purchaser.TryUpgrade(Stat.Attack));
            Assert.AreEqual(750, wallet.Coins);
            Assert.AreEqual(2, levels.attackLevel);
            Assert.AreEqual(0, levels.healthLevel);
        }

        [Test]
        public void TryUpgrade_InsufficientCoins_ChangesNothing()
        {
            var wallet = new Wallet(99, 7);
            var levels = new ClassUpgradeLevels("hacker");
            var purchaser = new UpgradePurchaser(wallet, CreateTable(), levels);
            int events = 0;
            wallet.Changed += () => events++;

            Assert.IsFalse(purchaser.CanUpgrade(Stat.Attack));
            Assert.IsFalse(purchaser.TryUpgrade(Stat.Attack));

            Assert.AreEqual(99, wallet.Coins);
            Assert.AreEqual(7, wallet.Drives);
            Assert.AreEqual(0, levels.attackLevel);
            Assert.AreEqual(0, events);
        }

        [Test]
        public void TryUpgrade_DoesNotSpendDrives()
        {
            var wallet = new Wallet(0, 1000);
            var levels = new ClassUpgradeLevels("hacker");
            var purchaser = new UpgradePurchaser(wallet, CreateTable(), levels);

            Assert.IsFalse(purchaser.TryUpgrade(Stat.Defense));
            Assert.AreEqual(1000, wallet.Drives);
        }

        [Test]
        public void TryUpgrade_ZeroCost_IsFree()
        {
            var free = new GrowthCurve(1, 1, 0, 1);
            var wallet = new Wallet();
            var levels = new ClassUpgradeLevels("x");
            var purchaser = new UpgradePurchaser(wallet, new UpgradeTable(free, free, free, free), levels);

            Assert.IsTrue(purchaser.TryUpgrade(Stat.Health));
            Assert.AreEqual(1, levels.healthLevel);
        }

        [Test]
        public void TryUpgrade_AtMaxLevel_Fails()
        {
            var free = new GrowthCurve(1, 1, 0, 1);
            var levels = new ClassUpgradeLevels("x") { fireRateLevel = int.MaxValue };
            var purchaser = new UpgradePurchaser(new Wallet(), new UpgradeTable(free, free, free, free), levels);

            Assert.IsFalse(purchaser.TryUpgrade(Stat.FireRate));
            Assert.AreEqual(int.MaxValue, levels.fireRateLevel);
        }

        [Test]
        public void UpgradePurchaser_NullArguments_Throw()
        {
            var table = CreateTable();
            Assert.Throws<ArgumentNullException>(() => new UpgradePurchaser(null, table, new ClassUpgradeLevels()));
            Assert.Throws<ArgumentNullException>(() => new UpgradePurchaser(new Wallet(), null, new ClassUpgradeLevels()));
            Assert.Throws<ArgumentNullException>(() => new UpgradePurchaser(new Wallet(), table, null));
        }
    }
}
