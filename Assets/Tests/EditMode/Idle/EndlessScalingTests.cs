using System;
using CtrlZed.Logic.Idle;
using NUnit.Framework;

namespace CtrlZed.Tests.Idle
{
    public class EndlessScalingTests
    {
        private const int MaxWave = 200;

        [Test]
        public void WaveOne_UsesBaseValues()
        {
            var c = new EndlessScalingConfig();
            var w = EndlessScaling.GetWave(1, c);
            Assert.AreEqual(1, w.WaveNumber);
            Assert.AreEqual(c.BaseKills, w.RequiredKills);
            Assert.AreEqual(c.BaseSpawnInterval, w.SpawnInterval, 1e-5);
            Assert.AreEqual(c.BaseEnemyMultiplier, w.EnemyStatMultiplier, 1e-5);
            Assert.AreEqual(c.BaseAttackTimer, w.AttackTimerSeconds, 1e-5);
            Assert.AreEqual(c.BaseBreachDamageMin, w.BreachDamageMin, 1e-5);
            Assert.AreEqual(c.BaseBreachDamageMax, w.BreachDamageMax, 1e-5);
            Assert.IsFalse(w.IsBossWave);
            Assert.AreEqual(1f, w.BossStatMultiplier);
        }

        [Test]
        public void Values_AreMonotonicInDifficulty_Waves1To200()
        {
            var c = new EndlessScalingConfig();
            var prev = EndlessScaling.GetWave(1, c);
            for (int n = 2; n <= MaxWave; n++)
            {
                var w = EndlessScaling.GetWave(n, c);
                Assert.GreaterOrEqual(w.RequiredKills, prev.RequiredKills, "kills @" + n);
                Assert.LessOrEqual(w.SpawnInterval, prev.SpawnInterval, "spawn @" + n);
                Assert.GreaterOrEqual(w.EnemyStatMultiplier, prev.EnemyStatMultiplier, "mult @" + n);
                Assert.LessOrEqual(w.AttackTimerSeconds, prev.AttackTimerSeconds, "attack @" + n);
                Assert.GreaterOrEqual(w.BreachDamageMin, prev.BreachDamageMin, "breachMin @" + n);
                Assert.GreaterOrEqual(w.BreachDamageMax, prev.BreachDamageMax, "breachMax @" + n);
                Assert.LessOrEqual(w.BreachDamageMin, w.BreachDamageMax, "min<=max @" + n);
                Assert.IsFalse(float.IsInfinity(w.EnemyStatMultiplier) || float.IsNaN(w.EnemyStatMultiplier), "finite @" + n);
                prev = w;
            }
        }

        [Test]
        public void KillsAndMultiplier_StrictlyGrowWithDefaults()
        {
            var c = new EndlessScalingConfig();
            var w1 = EndlessScaling.GetWave(1, c);
            var w2 = EndlessScaling.GetWave(2, c);
            var w200 = EndlessScaling.GetWave(MaxWave, c);
            Assert.Greater(w2.RequiredKills, w1.RequiredKills);
            Assert.Greater(w2.EnemyStatMultiplier, w1.EnemyStatMultiplier);
            Assert.Greater(w200.EnemyStatMultiplier, w2.EnemyStatMultiplier);
            Assert.Greater(w200.BreachDamageMax, w2.BreachDamageMax);
        }

        [Test]
        public void SpawnInterval_NeverBelowFloor()
        {
            var c = new EndlessScalingConfig { BaseSpawnInterval = 2.0, MinSpawnInterval = 0.5, SpawnIntervalDecay = 0.8 };
            for (int n = 1; n <= MaxWave; n++)
                Assert.GreaterOrEqual(EndlessScaling.GetWave(n, c).SpawnInterval, 0.5f, "wave " + n);
            Assert.AreEqual(0.5f, EndlessScaling.GetWave(MaxWave, c).SpawnInterval, 1e-6);
        }

        [Test]
        public void AttackTimer_NeverBelowFloor()
        {
            var c = new EndlessScalingConfig { BaseAttackTimer = 30, MinAttackTimer = 12, AttackTimerDecay = 0.9 };
            Assert.AreEqual(12f, EndlessScaling.GetWave(MaxWave, c).AttackTimerSeconds, 1e-5);
        }

        [Test]
        public void BossWaves_Every10()
        {
            var c = new EndlessScalingConfig();
            Assert.IsTrue(EndlessScaling.GetWave(10, c).IsBossWave);
            Assert.IsTrue(EndlessScaling.GetWave(20, c).IsBossWave);
            Assert.IsTrue(EndlessScaling.GetWave(200, c).IsBossWave);
            Assert.IsFalse(EndlessScaling.GetWave(9, c).IsBossWave);
            Assert.IsFalse(EndlessScaling.GetWave(11, c).IsBossWave);
            Assert.IsFalse(EndlessScaling.GetWave(15, c).IsBossWave);
            Assert.AreEqual((float)c.BossStatMultiplier, EndlessScaling.GetWave(10, c).BossStatMultiplier);
        }

        [Test]
        public void BossWaveCount_In1To200_Is20()
        {
            var c = new EndlessScalingConfig();
            int bosses = 0;
            for (int n = 1; n <= MaxWave; n++)
                if (EndlessScaling.GetWave(n, c).IsBossWave) bosses++;
            Assert.AreEqual(20, bosses);
        }

        [Test]
        public void IsBossWave_Helper()
        {
            Assert.IsTrue(EndlessScaling.IsBossWave(10));
            Assert.IsFalse(EndlessScaling.IsBossWave(0));
            Assert.IsTrue(EndlessScaling.IsBossWave(5, 5));
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(int.MinValue)]
        public void InvalidWave_Throws(int wave)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => EndlessScaling.GetWave(wave, new EndlessScalingConfig()));
        }

        [Test]
        public void NullConfig_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => EndlessScaling.GetWave(1, null));
        }

        [Test]
        public void InvalidConfig_Throws()
        {
            Assert.Throws<ArgumentException>(() => EndlessScaling.GetWave(1, new EndlessScalingConfig { SpawnIntervalDecay = 1.5 }));
            Assert.Throws<ArgumentException>(() => EndlessScaling.GetWave(1, new EndlessScalingConfig { MinSpawnInterval = 0 }));
            Assert.Throws<ArgumentException>(() => EndlessScaling.GetWave(1, new EndlessScalingConfig { BaseBreachDamageMin = 20, BaseBreachDamageMax = 10 }));
            Assert.Throws<ArgumentException>(() => EndlessScaling.GetWave(1, new EndlessScalingConfig { BossEvery = 0 }));
        }

        [Test]
        public void HugeWave_DoesNotOverflow()
        {
            var w = EndlessScaling.GetWave(int.MaxValue, new EndlessScalingConfig());
            Assert.AreEqual(float.MaxValue, w.EnemyStatMultiplier);
            Assert.AreEqual(int.MaxValue, w.RequiredKills);
            Assert.Greater(w.SpawnInterval, 0f);
        }
    }
}
