using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Operating System core the squad defends. Sits at the centre of the arena.
/// Takes damage from the breach timer and from enemies that reach it ("leaks").
/// When its HP reaches 0 it publishes <see cref="OSDestroyedEvent"/> and the run is lost.
///
/// Phase 1: HP is stored in PlayerService (so the existing OS HP UI keeps working) and is
/// refilled at the start of every run. Phase 4 moves HP/regen to OS upgrades.
/// </summary>
public class OSCore : MonoBehaviour, IDamageable
{
    [SerializeField] private float leakRadius = 1.5f;
    [SerializeField] private float regenPerSecond = 0f;

    private PlayerService player;
    private IEnemyManager enemyManager;
    private bool destroyed;
    private readonly List<EnemyService> leakBuffer = new();

    public bool isDead => destroyed;
    public float CurrentHealth => player?.GetCurrentHealth() ?? 0f;
    public float MaxHealth => player?.GetMaxHealth() ?? 0f;

    /// <summary>Creates the core at <paramref name="position"/> and registers it with the ServiceLocator.</summary>
    public static OSCore Create(Vector3 position, PlayerService player)
    {
        var go = new GameObject("OSCore");
        go.transform.position = position;
        var core = go.AddComponent<OSCore>();
        core.Initialize(player);
        return core;
    }

    public void Initialize(PlayerService player)
    {
        this.player = player;
        enemyManager = ServiceLocator.Get<IEnemyManager>();
        destroyed = false;
        player.Heal(); // full HP at the start of every run
        GameServices.Container.RegisterSingleton(this);
    }

    public void SetRegen(float perSecond) => regenPerSecond = Mathf.Max(0f, perSecond);

    public void TakeDamage(float amount, GameObject source = null) => ApplyDamage(amount, fromLeak: false);

    private void ApplyDamage(float amount, bool fromLeak)
    {
        if (destroyed || player == null || amount <= 0f) return;

        player.TakeDamage(amount);
        SceneEventBus.Publish(new OSDamagedEvent
        {
            Damage = amount,
            CurrentHealth = player.GetCurrentHealth(),
            MaxHealth = player.GetMaxHealth(),
            FromLeak = fromLeak,
        });

        if (player.IsDead())
        {
            destroyed = true;
            SceneEventBus.Publish(new OSDestroyedEvent());
        }
    }

    private void Update()
    {
        if (destroyed || player == null) return;

        if (regenPerSecond > 0f && player.GetCurrentHealth() < player.GetMaxHealth())
            player.HealAmount(regenPerSecond * Time.deltaTime);

        CheckLeaks();
    }

    private void CheckLeaks()
    {
        if (enemyManager == null) return;

        leakBuffer.Clear();
        float r2 = leakRadius * leakRadius;
        Vector2 center = transform.position;
        foreach (var enemy in enemyManager.ActiveEnemies)
        {
            if (!SkillTargeting.IsValid(enemy)) continue;
            if (((Vector2)enemy.transform.position - center).sqrMagnitude <= r2)
                leakBuffer.Add(enemy);
        }

        foreach (var enemy in leakBuffer)
        {
            float damage = enemy.GetAttack();
            enemy.Leak();
            SceneEventBus.Publish(new EnemyLeakedEvent { Damage = damage });
            ApplyDamage(damage, fromLeak: true);
            if (destroyed) break;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, leakRadius);
    }
}
