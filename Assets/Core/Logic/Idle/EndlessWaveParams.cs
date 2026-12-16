namespace CtrlZed.Logic.Idle
{
    /// <summary>
    /// Numbers for one Endless wave. Maps onto WaveConfig:
    /// RequiredKills → requiredKills, SpawnInterval → spawnInterval,
    /// AttackTimerSeconds → attackTimer, BreachDamageMin/Max → min/maxAttackTimerDamage.
    /// EnemyStatMultiplier scales enemy stats; on boss waves the boss enemy also
    /// gets BossStatMultiplier on top.
    /// </summary>
    public readonly struct EndlessWaveParams
    {
        public EndlessWaveParams(
            int waveNumber,
            int requiredKills,
            float spawnInterval,
            float enemyStatMultiplier,
            float attackTimerSeconds,
            float breachDamageMin,
            float breachDamageMax,
            bool isBossWave,
            float bossStatMultiplier)
        {
            WaveNumber = waveNumber;
            RequiredKills = requiredKills;
            SpawnInterval = spawnInterval;
            EnemyStatMultiplier = enemyStatMultiplier;
            AttackTimerSeconds = attackTimerSeconds;
            BreachDamageMin = breachDamageMin;
            BreachDamageMax = breachDamageMax;
            IsBossWave = isBossWave;
            BossStatMultiplier = bossStatMultiplier;
        }

        public int WaveNumber { get; }
        public int RequiredKills { get; }
        public float SpawnInterval { get; }
        public float EnemyStatMultiplier { get; }
        public float AttackTimerSeconds { get; }
        public float BreachDamageMin { get; }
        public float BreachDamageMax { get; }
        public bool IsBossWave { get; }
        /// <summary>Extra multiplier for the boss enemy; 1 on non-boss waves.</summary>
        public float BossStatMultiplier { get; }
    }
}
