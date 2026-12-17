using CtrlZed.Logic.Combat;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Combat
{
    public class EnemyTacticsTests
    {
        [Test]
        public void Charger_RunsIntoShip_UntilContact()
        {
            Assert.AreEqual(EnemyMove.Advance, EnemyTactics.Move(EnemyRole.Charger, 1.5, 6, contactStop: 1, targetIsCore: false, holding: false));
            Assert.AreEqual(EnemyMove.Hold, EnemyTactics.Move(EnemyRole.Charger, 0.9, 6, 1, false, false));
        }

        [Test]
        public void Charger_NeverStopsShortOfTheCore() =>
            Assert.AreEqual(EnemyMove.Advance, EnemyTactics.Move(EnemyRole.Charger, 0.5, 6, 1, targetIsCore: true, holding: false));

        [Test]
        public void Charger_NeverFires() =>
            Assert.IsFalse(EnemyTactics.CanFire(EnemyRole.Charger, 0.1, 6));

        [Test]
        public void Shooter_StopsInsideItsRange()
        {
            Assert.AreEqual(EnemyMove.Advance, EnemyTactics.Move(EnemyRole.Shooter, 5.5, 6, 1, false, holding: false)); // 5.5 > 5.1
            Assert.AreEqual(EnemyMove.Hold, EnemyTactics.Move(EnemyRole.Shooter, 5.0, 6, 1, false, holding: false));
        }

        [Test]
        public void Shooter_Holding_OnlyAdvancesWhenOutOfRange()
        {
            Assert.AreEqual(EnemyMove.Hold, EnemyTactics.Move(EnemyRole.Shooter, 5.9, 6, 1, false, holding: true));
            Assert.AreEqual(EnemyMove.Advance, EnemyTactics.Move(EnemyRole.Shooter, 6.1, 6, 1, false, holding: true));
        }

        [Test]
        public void Shooter_StopsShortOfTheCoreToo() =>
            Assert.AreEqual(EnemyMove.Hold, EnemyTactics.Move(EnemyRole.Siege, 5, 7, 1, targetIsCore: true, holding: false));

        [Test]
        public void Ranged_FiresOnlyInRange()
        {
            Assert.IsTrue(EnemyTactics.CanFire(EnemyRole.Shooter, 6, 6));
            Assert.IsFalse(EnemyTactics.CanFire(EnemyRole.Shooter, 6.01, 6));
            Assert.IsTrue(EnemyTactics.CanFire(EnemyRole.Siege, 3, 7));
            Assert.IsFalse(EnemyTactics.CanFire(EnemyRole.Shooter, 0, 0));
        }

        [Test]
        public void Siege_IgnoresShips()
        {
            Assert.IsFalse(EnemyTactics.TargetsShips(EnemyRole.Siege));
            Assert.AreEqual(0, EnemyTactics.AggroRange(EnemyRole.Siege, 4, 7));
        }

        [Test]
        public void Shooter_NoticesShipsJustBeyondItsRange() =>
            Assert.AreEqual(7, EnemyTactics.AggroRange(EnemyRole.Shooter, 4, 6), 1e-9);

        [Test]
        public void Charger_KeepsBaseAggro() =>
            Assert.AreEqual(4, EnemyTactics.AggroRange(EnemyRole.Charger, 4, 6), 1e-9);
    }
}
