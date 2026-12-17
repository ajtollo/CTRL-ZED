using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Combat;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Combat
{
    public class BattleBalanceTests
    {
        [Test]
        public void Strength_IsPowerOverRecommended_Clamped()
        {
            Assert.AreEqual(1.0, BattleBalance.Strength(450, 450), 1e-9);
            Assert.AreEqual(2.0, BattleBalance.Strength(900, 450), 1e-9);
            Assert.AreEqual(BattleBalance.MaxStrength, BattleBalance.Strength(100_000, 450), 1e-9);
            Assert.AreEqual(BattleBalance.MinStrength, BattleBalance.Strength(1, 450), 1e-9);
            Assert.AreEqual(BattleBalance.MaxStrength, BattleBalance.Strength(10, 0), 1e-9);
        }

        [Test]
        public void ShipDamage_ScalesWithStrengthAndAttack()
        {
            Assert.AreEqual(140, BattleBalance.ShipDamage(10, 10, 1), 1e-9);
            Assert.AreEqual(280, BattleBalance.ShipDamage(20, 10, 1), 1e-9);
            Assert.AreEqual(210, BattleBalance.ShipDamage(10, 10, 1.5), 1e-9);
            Assert.AreEqual(0.45, BattleBalance.ShipFireInterval(2), 1e-9);
        }

        [Test]
        public void FirstWaves_AreSofter()
        {
            double w1 = BattleBalance.EnemyHp(EnemyFamily.Botnet, 1, false, false);
            double w3 = BattleBalance.EnemyHp(EnemyFamily.Botnet, 3, false, false);
            Assert.AreEqual(600 * 0.7 * 0.6 * 1.05, w1, 1e-9);
            Assert.Less(w1, w3);
        }

        [Test]
        public void Boss_IsTwelveTimesBaseHp()
        {
            Assert.AreEqual(12 * 600 * 1.3, BattleBalance.EnemyHp(EnemyFamily.Malware, 6, true, false), 1e-9);
        }

        [Test]
        public void EnemyAttack_WeakerAgainstStrongerSquad()
        {
            Assert.AreEqual(12 * 1.05, BattleBalance.EnemyAttack(false, 1, false, 1), 1e-9);
            Assert.Less(BattleBalance.EnemyAttack(false, 1, false, 2), BattleBalance.EnemyAttack(false, 1, false, 1));
        }

        [Test]
        public void CoreHits()
        {
            Assert.AreEqual(20, BattleBalance.CoreHit(1000, false, 1), 1e-9);
            Assert.AreEqual(50, BattleBalance.CoreHit(1000, true, 1), 1e-9);
            Assert.AreEqual(10, BattleBalance.CoreHit(1000, false, 4), 1e-9);
            Assert.AreEqual(3, BattleBalance.CoreShotDamage(30), 1e-9);
        }
    }
}
