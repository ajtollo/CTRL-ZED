using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Campaign;

public class WaveService
{
    private readonly WaveConfig config;
    private readonly EnemySpawner spawner;
    private readonly BreachTimer timer;

    private float spawnTimer;
    private int killCount;
    private bool isActive;
    private bool isComplete = false;

    // Stage-plan mode
    private int spawned;
    private bool bossSpawned;
    private EnemyService boss;
    private IEnemyManager enemyManager;
    private float elapsed;

    /// <summary>Seconds this wave has been running (game time).</summary>
    public float Elapsed => elapsed;
    public WavePlan Plan => config.plan;
    public bool BossAlive => boss != null && !boss.IsGone;

    public WaveService(WaveConfig config, EnemySpawner spawner, BreachTimer timer)
    {
        this.config = config;
        this.spawner = spawner;
        this.timer = timer;
    }

    public void StartWave()
    {
        isActive = true;
        killCount = 0;
        spawnTimer = 0;

        spawned = 0;
        elapsed = 0;
        bossSpawned = false;
        boss = null;
        enemyManager = ServiceLocator.Get<IEnemyManager>();

        if (config.plan != null)
        {
            // Breach damage is a share of the core's max HP, so it stays meaningful as the OS is upgraded.
            var core = ServiceLocator.TryGet<OSCore>();
            float maxHp = core != null ? core.MaxHealth : 500f;
            timer.Configure((float)(config.plan.BreachInterval * RunPerks.Current.BreachIntervalMultiplier), config.plan.BreachMinFraction * maxHp, config.plan.BreachMaxFraction * maxHp);
        }
        else
        {
            // Restarts the countdown with this wave's interval (fixes the old 5s first countdown).
            timer.Configure(config.attackTimer, config.minAttackTimerDamage, config.maxAttackTimerDamage);
        }
        Debug.Log($"[WaveService] Wave started");
    }

    public void Update()
    {
        if (!isActive) return;

        elapsed += Time.deltaTime;
        spawnTimer += Time.deltaTime;
        if (config.plan != null) UpdatePlan();
        else if (spawnTimer >= config.spawnInterval)
        {
            spawnTimer = 0;
            SpawnEnemy();
        }
        float breach = (float)timer.Tick(Time.deltaTime, () => UnityEngine.Random.value);
        if (breach > 0f)
        {
            var core = ServiceLocator.TryGet<OSCore>();
            if (core != null) core.TakeDamage(breach);
        }
    }
    /// <summary>
    /// Stage-plan spawning: the boss first on a boss wave, then refill the field up to MaxAlive
    /// (one spawn per SpawnInterval) until the kill quota's worth of enemies has been sent.
    /// A stronger squad kills faster, the field refills faster, and the wave ends sooner.
    /// </summary>
    private void UpdatePlan()
    {
        var plan = config.plan;
        if (plan.IsBossWave && !bossSpawned)
        {
            bossSpawned = true;
            boss = SpawnFromPlan(plan.BossFamily, isBoss: true);
            spawnTimer = 0;
            return;
        }

        int alive = enemyManager != null ? enemyManager.ActiveEnemies.Count : 0;
        int toSend = plan.KillQuota - (plan.IsBossWave ? 1 : 0);
        if (spawned >= toSend || alive >= plan.MaxAlive || spawnTimer < plan.SpawnInterval) return;

        spawnTimer = 0;
        spawned++;
        SpawnFromPlan(plan.PickFamily(UnityEngine.Random.value), isBoss: false);
    }

    private EnemyService SpawnFromPlan(EnemyFamily family, bool isBoss)
    {
        var enemyConfig = isBoss ? EnemyCatalog.Boss(family) : EnemyCatalog.Random(family);
        if (enemyConfig == null) return null;
        var info = new EnemySpawnInfo
        {
            StatMultiplier = (float)config.stage.EnemyStatMultiplier,
            Family = family,
            IsBoss = isBoss,
            Coins = (long)System.Math.Round(config.stage.CoinsForKill(family, isBoss) * RunPerks.Current.CoinMultiplier),
        };
        if (isBoss)
        {
            info.HpMultiplier = EnemySpawnInfo.BossHp;
            info.AttackMultiplier = EnemySpawnInfo.BossAttack;
            info.Scale = EnemySpawnInfo.BossScale;
        }
        return spawner.SpawnEnemy(enemyConfig, info);
    }

    private void SpawnEnemy()
    {
        var enemyConfigs = config.enemyConfigs[UnityEngine.Random.Range(0, config.enemyConfigs.Count)];
        spawner.SpawnEnemy(enemyConfigs);
    }
    public void RegisterKill()
    {
        killCount++;
        // A boss wave also needs its boss gone, however many escorts died.
        if (killCount >= config.requiredKills && !(config.plan != null && config.plan.IsBossWave && BossAlive))
        {
            isActive = false;
            isComplete = true;
        }
    }

    public void StopWave() => isActive = false;
    public void ResumeWave() => isActive = true;
    public WaveConfig GetConfig() => config;
    public int GetKillCount() => killCount;
    public int GetRequiredKills() => config.requiredKills;
    public bool IsComplete() => isComplete;
}
