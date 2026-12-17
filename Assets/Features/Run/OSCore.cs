using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Operating System core the squad defends.
/// Takes damage from the breach timer, from enemy shots and from enemies that reach it ("leaks").
/// When its HP reaches 0 it publishes <see cref="OSDestroyedEvent"/> and the run is lost.
/// Max HP and regen come from the profile's OS upgrades; HP is full at the start of every run.
/// </summary>
public class OSCore : MonoBehaviour, IDamageable
{
    [SerializeField] private float leakRadius = 1.5f;
    [SerializeField] private float regenPerSecond = 0f;

    private float maxHealth;
    private float currentHealth;
    private IEnemyManager enemyManager;
    private bool destroyed;
    private readonly List<EnemyService> leakBuffer = new();

    public bool isDead => destroyed;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public float RegenPerSecond => regenPerSecond;

    /// <summary>Creates the core at <paramref name="position"/> and registers it in the DI container.</summary>
    public static OSCore Create(Vector3 position, float maxHealth, float regenPerSecond)
    {
        var go = new GameObject("OSCore");
        go.transform.position = position;
        var core = go.AddComponent<OSCore>();
        core.Initialize(maxHealth, regenPerSecond);
        return core;
    }

    public void Initialize(float maxHealth, float regenPerSecond)
    {
        this.maxHealth = Mathf.Max(1f, maxHealth);
        currentHealth = this.maxHealth;
        this.regenPerSecond = Mathf.Max(0f, regenPerSecond);
        enemyManager = ServiceLocator.Get<IEnemyManager>();
        destroyed = false;
        GameServices.Container.RegisterSingleton(this);
    }

    public void SetRegen(float perSecond) => regenPerSecond = Mathf.Max(0f, perSecond);

    public void TakeDamage(float amount, GameObject source = null) => ApplyDamage(amount, fromLeak: false);

    private void ApplyDamage(float amount, bool fromLeak)
    {
        if (destroyed || amount <= 0f) return;

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        SceneEventBus.Publish(new OSDamagedEvent
        {
            Damage = amount,
            CurrentHealth = currentHealth,
            MaxHealth = maxHealth,
            FromLeak = fromLeak,
        });

        if (currentHealth <= 0f)
        {
            destroyed = true;
            SceneEventBus.Publish(new OSDestroyedEvent());
        }
    }

    private void Update()
    {
        if (destroyed) return;

        if (regenPerSecond > 0f && currentHealth < maxHealth)
            currentHealth = Mathf.Min(maxHealth, currentHealth + regenPerSecond * Time.deltaTime);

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
