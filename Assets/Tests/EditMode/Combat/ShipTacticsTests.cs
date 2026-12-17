using System;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using NUnit.Framework;

namespace CtrlZed.Tests.EditMode.Combat
{
    public class ShipTacticsTests
    {
        private static TargetCandidate C(double toShip, double toCore, EnemyRole role, double hp = 100) =>
            new TargetCandidate(toShip, toCore, role, hp);

        [Test]
        public void Nothing_InReach_ReturnsMinusOne() =>
            Assert.AreEqual(-1, ShipTactics.PickTarget(new[] { C(1, 30, EnemyRole.Charger) }, TargetPriority.Nearest, 12));

        [Test]
        public void Nearest_PicksClosestToShip() =>
            Assert.AreEqual(1, ShipTactics.PickTarget(new[] { C(5, 8, EnemyRole.Charger), C(2, 9, EnemyRole.Shooter) }, TargetPriority.Nearest, 12));

        [Test]
        public void Ranged_PrefersShooters_EvenIfFurther() =>
            Assert.AreEqual(1, ShipTactics.PickTarget(new[] { C(2, 8, EnemyRole.Charger), C(7, 9, EnemyRole.Shooter) }, TargetPriority.Ranged, 12));

        [Test]
        public void Chargers_PrefersChargers() =>
            Assert.AreEqual(0, ShipTactics.PickTarget(new[] { C(7, 8, EnemyRole.Charger), C(2, 9, EnemyRole.Siege) }, TargetPriority.Chargers, 12));

        [Test]
        public void Siege_PrefersSiege_OverShooters() =>
            Assert.AreEqual(2, ShipTactics.PickTarget(new[] { C(1, 8, EnemyRole.Charger), C(2, 8, EnemyRole.Shooter), C(9, 9, EnemyRole.Siege) }, TargetPriority.Siege, 12));

        [Test]
        public void NoMatch_FallsBackToNearest() =>
            Assert.AreEqual(1, ShipTactics.PickTarget(new[] { C(5, 8, EnemyRole.Charger), C(2, 9, EnemyRole.Charger) }, TargetPriority.Ranged, 12));

        [Test]
        public void Weakest_And_Toughest_UseHp()
        {
            var list = new[] { C(1, 8, EnemyRole.Charger, 50), C(3, 8, EnemyRole.Charger, 10), C(5, 8, EnemyRole.Charger, 300) };
            Assert.AreEqual(1, ShipTactics.PickTarget(list, TargetPriority.Weakest, 12));
            Assert.AreEqual(2, ShipTactics.PickTarget(list, TargetPriority.Toughest, 12));
        }

        [Test]
        public void EnemyAtTheCore_BeatsAnyPriority() =>
            Assert.AreEqual(0, ShipTactics.PickTarget(new[] { C(9, 1.5, EnemyRole.Charger), C(1, 8, EnemyRole.Shooter) }, TargetPriority.Ranged, 12));

        [Test]
        public void Stances_SpreadOutWithAggression()
        {
            var p = ShipTactics.Settings(ShipStance.Passive);
            var n = ShipTactics.Settings(ShipStance.Neutral);
            var a = ShipTactics.Settings(ShipStance.Aggressive);
            Assert.Less(p.EngageRadius, n.EngageRadius);
            Assert.Less(n.EngageRadius, a.EngageRadius);
            Assert.Greater(p.KeepDistance, a.KeepDistance);
        }

        [Test]
        public void Profile_StoresOrdersPerShip_WithClassDefaults()
        {
            var profile = new Profile(GameCatalog.CreateDefault(), SaveDataV2.CreateNew(DateTime.UtcNow));
            Assert.AreEqual(ShipStance.Passive, profile.GetStance("defender"));
            Assert.AreEqual(TargetPriority.Chargers, profile.GetPriority("defender"));

            Assert.IsTrue(profile.SetStance("defender", ShipStance.Aggressive));
            Assert.IsTrue(profile.SetPriority("defender", TargetPriority.Siege));
            Assert.IsFalse(profile.SetStance("defender", ShipStance.Aggressive));

            var reloaded = new Profile(GameCatalog.CreateDefault(), profile.Data);
            Assert.AreEqual(ShipStance.Aggressive, reloaded.GetStance("defender"));
            Assert.AreEqual(TargetPriority.Siege, reloaded.GetPriority("defender"));
            Assert.AreEqual(ShipStance.Neutral, reloaded.GetStance("enforcer")); // untouched ship keeps its default
        }
    }
}
