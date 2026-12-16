using System;
using CtrlZed.Logic.Economy;
using NUnit.Framework;

namespace CtrlZed.Tests.Economy
{
    public class WalletTests
    {
        [Test]
        public void Add_IncreasesBalance_AndRaisesChanged()
        {
            var wallet = new Wallet();
            int events = 0;
            wallet.Changed += () => events++;

            wallet.AddCoins(50);
            wallet.Add(Currency.Drives, 3);

            Assert.AreEqual(50, wallet.Coins);
            Assert.AreEqual(3, wallet.Drives);
            Assert.AreEqual(2, events);
        }

        [Test]
        public void Add_Zero_IsNoOpWithoutEvent()
        {
            var wallet = new Wallet(10, 1);
            int events = 0;
            wallet.Changed += () => events++;

            wallet.AddCoins(0);

            Assert.AreEqual(10, wallet.Coins);
            Assert.AreEqual(0, events);
        }

        [Test]
        public void Add_Negative_Throws()
        {
            var wallet = new Wallet(10, 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => wallet.AddCoins(-5));
            Assert.AreEqual(10, wallet.Coins);
        }

        [Test]
        public void Add_ClampsAtLongMaxValue()
        {
            var wallet = new Wallet(long.MaxValue - 5, 0);
            wallet.AddCoins(100);
            Assert.AreEqual(long.MaxValue, wallet.Coins);
        }

        [Test]
        public void NegativeStartingBalance_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Wallet(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Wallet(0, -1));
        }

        [Test]
        public void TrySpend_Succeeds_WhenAffordable()
        {
            var wallet = new Wallet(100, 5);
            int events = 0;
            wallet.Changed += () => events++;

            Assert.IsTrue(wallet.TrySpendCoins(100));
            Assert.IsTrue(wallet.TrySpendDrives(2));

            Assert.AreEqual(0, wallet.Coins);
            Assert.AreEqual(3, wallet.Drives);
            Assert.AreEqual(2, events);
        }

        [TestCase(101)]
        [TestCase(0)]
        [TestCase(-10)]
        [TestCase(long.MaxValue)]
        [TestCase(long.MinValue)]
        public void TrySpend_Failure_LeavesStateUntouched(long amount)
        {
            var wallet = new Wallet(100, 5);
            int events = 0;
            wallet.Changed += () => events++;

            Assert.IsFalse(wallet.TrySpendCoins(amount));
            Assert.IsFalse(wallet.TrySpend(Currency.Drives, amount));

            Assert.AreEqual(100, wallet.Coins);
            Assert.AreEqual(5, wallet.Drives);
            Assert.AreEqual(0, events);
        }

        [Test]
        public void Balances_NeverGoNegative()
        {
            var wallet = new Wallet(10, 0);
            for (int i = 0; i < 20; i++)
            {
                wallet.TrySpendCoins(3);
                wallet.TrySpendDrives(1);
                Assert.GreaterOrEqual(wallet.Coins, 0);
                Assert.GreaterOrEqual(wallet.Drives, 0);
            }
            Assert.AreEqual(1, wallet.Coins);
        }
    }
}
