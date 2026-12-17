using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Enemies;

public class EnemyService : MonoBehaviour, IStatHandler, IDamageable
{
    [SerializeField] private EnemyConfig config;
    [SerializeField] private GameObject lootDropPrefab;
    [SerializeField] private float levelScalingFactor = 0.1f; // 10% stronger per player level

    private float currentHP;
    private EnemyFollow follow;
    public bool isInitialized;
    private int playerLevel;
    private float levelMultiplier;

    public bool isDead => currentHP <= 0;
    public float CurrentHP => currentHP;
    /// <summary>Stage scaling, boss settings and coin value; null for enemies spawned outside a stage plan.</summary>
    public EnemySpawnInfo SpawnInfo { get; private set; }
    public bool IsBoss => SpawnInfo != null && SpawnInfo.IsBoss;
    public CtrlZed.Logic.Combat.EnemyRole Role => config != null ? config.role : CtrlZed.Logic.Combat.EnemyRole.Charger;
    private bool hasDied;
    /// <summary>True once killed, leaked or removed (even before the object is destroyed).</summary>
    public bool IsGone => hasDied;
    private readonly List<IStatProvider> statProviders = new();

    // Cached service references
    private ISoundService soundService;
    private IEnemyManager enemyManager;
    private ILootManager lootManager;
    private IWaveManager waveManager;

    public void Initialize(EnemyConfig config, EnemySpawnInfo spawnInfo = null)
    {
        this.config = config;
        SpawnInfo = spawnInfo;

        // Cache services
        soundService = ServiceLocator.Get<ISoundService>();
        enemyManager = ServiceLocator.Get<IEnemyManager>();
        lootManager = ServiceLocator.Get<ILootManager>();
        waveManager = ServiceLocator.Get<IWaveManager>();

        // Calculate level-based scaling
        var playerService = ServiceLocator.Get<IPlayerManager>()?.playerService;
        playerLevel = playerService?.GetLevel() ?? 1;
        // Campaign stages scale enemies by stage; otherwise fall back to the old player-level scaling.
        levelMultiplier = spawnInfo != null ? spawnInfo.StatMultiplier : 1 + (playerLevel * levelScalingFactor);
        if (spawnInfo != null && spawnInfo.Scale != 1f) transform.localScale *= spawnInfo.Scale;

        // Set HP after calculating multiplier
        currentHP = GetMaxHealth();

        var spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && config.sprite != null)
        {
            spriteRenderer.sprite = config.sprite;
        }

        follow = gameObject.GetComponent<EnemyFollow>();
        follow.Initialize(this);
        enemyManager.RegisterEnemy(this);

        // Register with minimap manager for visibility control
        if (MinimapManager.Instance != null)
        {
            MinimapManager.Instance.RegisterEnemy(gameObject);
        }

        isInitialized = true;

        Debug.Log($"[EnemyService] {config.enemyName} spawned - Player Lv.{playerLevel}, Multiplier: {levelMultiplier:F2}x");
    }

    public void TakeDamage(float damage, GameObject source = null)
    {
        if (hasDied) return;

        soundService.Play(SoundCategory.Gameplay, SoundType.Gameplay_Damage);

        // DEF reduces each hit, minimum 1 (same rule as ships). Kill-all passes float.MaxValue.
        if (damage > 0f && damage < float.MaxValue)
        {
            // Bane perks: more damage against one enemy family.
            if (SpawnInfo != null) damage *= (float)RunPerks.Current.DamageMultiplier(SpawnInfo.Family);
            damage = Mathf.Max(damage - GetDefense(), 1f);
        }

        if (damage != -1) ServiceLocator.Get<IDamageNumberService>().CreateNumber(damage, transform.position);

        currentHP -= damage;
        if (isDead)
        {
            Die();
        }
    }

    /// <summary>
    /// Called by OSCore when this enemy reaches the core. Despawns without loot;
    /// still counts toward wave progress so the wave can finish.
    /// </summary>
    public void Leak()
    {
        if (hasDied) return;
        Die(isSilent: true, leaked: true);
    }

    public void SilentKill()
    {
        Die(notifyWaveSystem: false, isSilent: true);
    }

    private void Die(bool isSilent = false, bool notifyWaveSystem = true, bool leaked = false)
    {
        if (hasDied) return;
        hasDied = true;

        if (config.destroyEffect != null)
            Instantiate(config.destroyEffect, transform.position, Quaternion.identity);

        // Publish enemy defeated event - managers subscribe to this
        SceneEventBus.Publish(new EnemyDefeatedEvent
        {
            EnemyId = GetEntityId(),
            Position = transform.position,
            Leaked = leaked,
            Silent = isSilent && !leaked,
            IsBoss = IsBoss,
            Coins = isSilent || leaked || SpawnInfo == null ? 0 : SpawnInfo.Coins,
        });

        // Still need direct call for silent kills (no wave report)
        if (!notifyWaveSystem)
            enemyManager.UnregisterEnemy(this);

        // Unregister from minimap manager
        if (MinimapManager.Instance != null)
        {
            MinimapManager.Instance.UnregisterEnemy(gameObject);
        }

        if (!isSilent) InstantiateLoot(transform.position);

        soundService.Play(SoundCategory.Gameplay, SoundType.Gameplay_Explosion);
        Destroy(gameObject);
    }
    private LootDropData GetDropItem()
    {
        List<LootDropData> possibleItems = new List<LootDropData>();
        foreach (var item in config.lootDrops)
        {
            if (Random.value <= item.dropChance)
            {
                possibleItems.Add(item);
            }
        }
        if (possibleItems.Count > 0)
        {
            LootDropData droppedItem = possibleItems[Random.Range(0, possibleItems.Count)];
            return droppedItem;
        }
        return null;
    }
    private void InstantiateLoot(Vector3 spawnPosition)
    {
        LootDropData droppedItem = GetDropItem();
        if (droppedItem != null)
        {
            GameObject lootGameObject = Instantiate(lootDropPrefab, spawnPosition, Quaternion.identity);
            lootGameObject.GetComponent<SpriteRenderer>().sprite = droppedItem.item.icon;

            float dropForce = 300f;
            Vector2 dropDirection = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f));
            lootGameObject.GetComponent<Rigidbody2D>().AddForce(dropDirection * dropForce, ForceMode2D.Impulse);

            var collect = lootGameObject.GetComponent<LootCollect>();
            collect.data = droppedItem;
            lootManager.RegisterLoot(collect);
        }
    }
    private void OnCollisionEnter2D(Collision2D collision)
    {
        // Any alive ship takes contact damage (ships have a short immunity window after a hit).
        var player = collision.gameObject.GetComponent<PlayerGameplayService>();
        if (player != null && !player.isDead)
        {
            Debug.Log($"Enemy Dealt Damage to player {GetAttack()}");
            player.TakeDamage(GetAttack());
        }
    }
    // Appy Buffs and Debuff
    // -- IStatHanlder
    public void AddStatProvider(IStatProvider provider) => statProviders.Add(provider);
    public void RemoveStatProvider(IStatProvider provider) => statProviders.Remove(provider);
    private float ApplyModifiers(string statId, float basevalue)
    {
        var modifiers = new List<StatModifier>();
        foreach (var provider in statProviders)
        {
            modifiers.AddRange(provider.GetModifiers().Where(m => m.statId == statId));
        }
        modifiers.Sort((a, b) => a.priority.CompareTo(b.priority));

        float flat = 0;
        float percentAdd = 0;
        float percentMult = 1f;

        foreach (var mod in modifiers)
        {
            switch (mod.type)
            {
                case ModifierType.Flat: flat += mod.value; break;
                case ModifierType.PercentAdd: percentAdd += mod.value; break;
                case ModifierType.PercentMult: percentMult *= 1 + mod.value; break;
            }
        }
        return (basevalue + flat) * (1 + percentAdd) * percentMult;
    }
    // Derived Stats (scaled by player level)
    public int GetAttack() => Mathf.RoundToInt(ApplyModifiers("ATK", (config.baseDamage + (config.difficultyMultiplier * 2)) * levelMultiplier * (SpawnInfo?.AttackMultiplier ?? 1f)));
    public int GetDefense() => Mathf.RoundToInt(ApplyModifiers("DEF", (config.defense + (config.difficultyMultiplier * 1.5f)) * levelMultiplier));
    public int GetDexterity() => Mathf.RoundToInt(ApplyModifiers("DEX", config.dex));
    public int GetMaxHealth() => Mathf.RoundToInt(ApplyModifiers("HP", (config.maxHealth + (config.difficultyMultiplier * 10)) * levelMultiplier * (SpawnInfo?.HpMultiplier ?? 1f)));
    public int GetSpeed() => Mathf.RoundToInt(ApplyModifiers("SPD", config.dex));
    public Dictionary<string, int> GetStatMap()
    {
        return new()
        {
            { "ATK", GetAttack() },
            { "DEF", GetDefense() },
            { "DEX", GetDexterity() },
            { "HP", GetMaxHealth() },
            { "SPD", GetSpeed() }
        };
    }
    public float GetStat(string id)
    {
        switch (id)
        {
            case "ATK":
                return GetAttack();
            case "DEF":
                return GetDefense();
            case "DEX":
                return GetDexterity();
            case "HP":
                return GetMaxHealth();
        }
        return -1;
    }
    public EnemyConfig GetConfig() => config;
}
