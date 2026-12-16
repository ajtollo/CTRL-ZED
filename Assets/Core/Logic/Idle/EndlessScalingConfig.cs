using System;

namespace CtrlZed.Logic.Idle
{
    /// <summary>
    /// Tuning values for Endless wave scaling (IMPLEMENTATION_PLAN task 5.1).
    /// All curves are expressed relative to wave 1 (n - 1 steps of growth/decay).
    /// </summary>
    public sealed class EndlessScalingConfig
    {
        // --- Kills ---
        /// <summary>Kills required on wave 1. Must be &gt;= 1.</summary>
        public int BaseKills { get; set; } = 10;
        /// <summary>Extra kills per wave (linear, floored). Must be &gt;= 0.</summary>
        public double KillsGrowthPerWave { get; set; } = 2.0;

        // --- Spawn interval (seconds, lower = harder) ---
        public double BaseSpawnInterval { get; set; } = 2.0;
        /// <summary>Hard floor for the spawn interval. Must be &gt; 0 and &lt;= BaseSpawnInterval.</summary>
        public double MinSpawnInterval { get; set; } = 0.25;
        /// <summary>Multiplicative decay per wave, in (0, 1].</summary>
        public double SpawnIntervalDecay { get; set; } = 0.97;

        // --- Enemy stats ---
        /// <summary>Enemy stat multiplier on wave 1. Must be &gt; 0.</summary>
        public double BaseEnemyMultiplier { get; set; } = 1.0;
        /// <summary>Compound growth per wave (0.05 = +5% per wave). Must be &gt;= 0.</summary>
        public double MultiplierGrowthPerWave { get; set; } = 0.05;

        // --- OS attack timer (seconds between breach hits, lower = harder) ---
        public double BaseAttackTimer { get; set; } = 30.0;
        /// <summary>Floor for the attack timer. Must be &gt; 0 and &lt;= BaseAttackTimer.</summary>
        public double MinAttackTimer { get; set; } = 10.0;
        /// <summary>Multiplicative decay per wave, in (0, 1]. 1 = constant.</summary>
        public double AttackTimerDecay { get; set; } = 0.99;

        // --- Breach damage ---
        public double BaseBreachDamageMin { get; set; } = 5.0;
        public double BaseBreachDamageMax { get; set; } = 10.0;
        /// <summary>Compound growth per wave for both min and max breach damage. Must be &gt;= 0.</summary>
        public double BreachDamageGrowthPerWave { get; set; } = 0.04;

        // --- Bosses ---
        /// <summary>A boss wave every N waves (10, 20, ...). Must be &gt;= 1.</summary>
        public int BossEvery { get; set; } = 10;
        /// <summary>
        /// Extra stat multiplier the wave builder applies to the boss enemy only
        /// (on top of the wave's EnemyStatMultiplier). Kept separate so the
        /// wave curve stays monotonic. Must be &gt;= 1.
        /// </summary>
        public double BossStatMultiplier { get; set; } = 5.0;

        /// <summary>Throws <see cref="ArgumentException"/> if any value is out of range.</summary>
        public void Validate()
        {
            if (BaseKills < 1) throw Bad(nameof(BaseKills), ">= 1");
            if (!Finite(KillsGrowthPerWave) || KillsGrowthPerWave < 0) throw Bad(nameof(KillsGrowthPerWave), ">= 0");
            if (!Finite(MinSpawnInterval) || MinSpawnInterval <= 0) throw Bad(nameof(MinSpawnInterval), "> 0");
            if (!Finite(BaseSpawnInterval) || BaseSpawnInterval < MinSpawnInterval) throw Bad(nameof(BaseSpawnInterval), ">= MinSpawnInterval");
            if (!Finite(SpawnIntervalDecay) || SpawnIntervalDecay <= 0 || SpawnIntervalDecay > 1) throw Bad(nameof(SpawnIntervalDecay), "in (0, 1]");
            if (!Finite(BaseEnemyMultiplier) || BaseEnemyMultiplier <= 0) throw Bad(nameof(BaseEnemyMultiplier), "> 0");
            if (!Finite(MultiplierGrowthPerWave) || MultiplierGrowthPerWave < 0) throw Bad(nameof(MultiplierGrowthPerWave), ">= 0");
            if (!Finite(MinAttackTimer) || MinAttackTimer <= 0) throw Bad(nameof(MinAttackTimer), "> 0");
            if (!Finite(BaseAttackTimer) || BaseAttackTimer < MinAttackTimer) throw Bad(nameof(BaseAttackTimer), ">= MinAttackTimer");
            if (!Finite(AttackTimerDecay) || AttackTimerDecay <= 0 || AttackTimerDecay > 1) throw Bad(nameof(AttackTimerDecay), "in (0, 1]");
            if (!Finite(BaseBreachDamageMin) || BaseBreachDamageMin < 0) throw Bad(nameof(BaseBreachDamageMin), ">= 0");
            if (!Finite(BaseBreachDamageMax) || BaseBreachDamageMax < BaseBreachDamageMin) throw Bad(nameof(BaseBreachDamageMax), ">= BaseBreachDamageMin");
            if (!Finite(BreachDamageGrowthPerWave) || BreachDamageGrowthPerWave < 0) throw Bad(nameof(BreachDamageGrowthPerWave), ">= 0");
            if (BossEvery < 1) throw Bad(nameof(BossEvery), ">= 1");
            if (!Finite(BossStatMultiplier) || BossStatMultiplier < 1) throw Bad(nameof(BossStatMultiplier), ">= 1");
        }

        private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        private static ArgumentException Bad(string name, string rule) =>
            new ArgumentException(name + " must be " + rule + ".", name);
    }
}
