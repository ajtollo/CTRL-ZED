using System;

namespace CtrlZed.Logic.Idle
{
    /// <summary>
    /// Pure Endless wave scaling (IMPLEMENTATION_PLAN task 5.1).
    /// With n = waveNumber and s = n - 1:
    ///   requiredKills  = BaseKills + floor(KillsGrowthPerWave * s)
    ///   spawnInterval  = max(MinSpawnInterval, BaseSpawnInterval * SpawnIntervalDecay^s)
    ///   enemyMult      = BaseEnemyMultiplier * (1 + MultiplierGrowthPerWave)^s
    ///   attackTimer    = max(MinAttackTimer, BaseAttackTimer * AttackTimerDecay^s)
    ///   breachMin/Max  = BaseBreachDamageMin/Max * (1 + BreachDamageGrowthPerWave)^s
    ///   isBossWave     = n % BossEvery == 0
    /// Every value is monotonic (never easier) as n grows. Results are clamped to
    /// float/int range so very high waves cannot overflow.
    /// </summary>
    public static class EndlessScaling
    {
        public static EndlessWaveParams GetWave(int waveNumber, EndlessScalingConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (waveNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(waveNumber), waveNumber, "Endless waves start at 1.");
            config.Validate();

            int steps = waveNumber - 1;

            double kills = config.BaseKills + Math.Floor(config.KillsGrowthPerWave * steps);
            int requiredKills = kills >= int.MaxValue ? int.MaxValue : (int)kills;

            double spawn = Math.Max(config.MinSpawnInterval, config.BaseSpawnInterval * Math.Pow(config.SpawnIntervalDecay, steps));
            double mult = config.BaseEnemyMultiplier * Math.Pow(1.0 + config.MultiplierGrowthPerWave, steps);
            double attack = Math.Max(config.MinAttackTimer, config.BaseAttackTimer * Math.Pow(config.AttackTimerDecay, steps));
            double breachGrowth = Math.Pow(1.0 + config.BreachDamageGrowthPerWave, steps);
            double breachMin = config.BaseBreachDamageMin * breachGrowth;
            double breachMax = config.BaseBreachDamageMax * breachGrowth;

            bool isBoss = waveNumber % config.BossEvery == 0;

            return new EndlessWaveParams(
                waveNumber,
                requiredKills,
                ToFloat(spawn),
                ToFloat(mult),
                ToFloat(attack),
                ToFloat(breachMin),
                ToFloat(breachMax),
                isBoss,
                isBoss ? ToFloat(config.BossStatMultiplier) : 1f);
        }

        public static bool IsBossWave(int waveNumber, int bossEvery = 10)
        {
            if (bossEvery < 1) throw new ArgumentOutOfRangeException(nameof(bossEvery));
            return waveNumber >= 1 && waveNumber % bossEvery == 0;
        }

        private static float ToFloat(double v) => v >= float.MaxValue ? float.MaxValue : (float)v;
    }
}
