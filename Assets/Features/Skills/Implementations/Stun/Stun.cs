using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Stun : MonoBehaviour, ISkill, IStatProvider, ISkillAutoCast
{
    [Header("Assigned Via Execution time -- Dont touch")]
    [SerializeField] private SkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;
    [Header("Modifier")]
    [SerializeField] private List<StatModifierData> stats;
    // Internally referenced and controlled
    private Animator vfxAnimator;
    private GameObject vfx;
    private bool isActivate = false;
    [Header("Area Settings")]
    public float stunRadius = 5f;
    public float slowAmount = 0f;
    private CircleCollider2D triggerCollider;
    // Enemies stunned by casts that are still running. May hold an enemy more than once when casts
    // overlap (cooldown == lifetime); an enemy is released only when no running cast holds it.
    public List<EnemyService> enemiesInRange = new List<EnemyService>();
    [Header("Auto-cast")]
    [Tooltip("Cast when at least this many enemies are within stunRadius of the caster.")]
    [SerializeField] private int autoCastMinEnemies = 3;
    [SerializeField] private Collider2D[] hits;
    private void Awake()
    {
        triggerCollider = GetComponent<CircleCollider2D>();
        if (triggerCollider == null)
        {
            triggerCollider = gameObject.AddComponent<CircleCollider2D>();
        }
        triggerCollider.isTrigger = true;
        triggerCollider.radius = stunRadius;
    }
    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config;
        this.user = user;
    }
    public void Activate()
    {
        if (!CanActivate()) return;
        isActivate = true;
        lastUsedTime = Time.time;
        GameObject castVfx = null;
        var stunnedThisCast = new List<EnemyService>();
        if (config.vfxPrefab != null)
        {
            vfx = castVfx = Instantiate(config.vfxPrefab, user.transform.position, Quaternion.identity, user.transform);
            // Match size to slow radius
            float scale = stunRadius * 2f; // diameter = radius * 2
            vfx.transform.localScale = new Vector3(scale, scale, 1f);
        }

        // Get all enemy within the stunRadius
        hits = Physics2D.OverlapCircleAll(transform.position, stunRadius, LayerMask.GetMask("Enemy"));
        foreach (var hit in hits)
        {
            var enemyService = hit.GetComponent<EnemyService>();
            if (enemyService != null && !stunnedThisCast.Contains(enemyService))
            {
                stunnedThisCast.Add(enemyService);
                enemiesInRange.Add(enemyService);
                hit.GetComponent<EnemyFollow>()?.ApplyStun(slowAmount);
            }
        }

        Debug.Log($"{user.name} used {config.skillName}");
        user.GetComponent<MonoBehaviour>().StartCoroutine(RemoveAfterLifetime(castVfx, stunnedThisCast));
    }

    public bool ShouldAutoCast(AutoCastContext context)
    {
        return context.EnemiesWithin(stunRadius) >= autoCastMinEnemies;
    }

    private IEnumerator RemoveAfterLifetime(GameObject castVfx, List<EnemyService> stunnedThisCast)
    {
        yield return new WaitForSeconds(config.skillLifetime);
        if (castVfx != null) Destroy(castVfx);
        // Only release this cast's enemies, and only if a newer, still-running cast didn't stun
        // them again (previously the older cast's expiry cleared the newer cast's stun).
        enemiesInRange.RemoveAll(e => e == null); // Enemy got destroyed/killed
        foreach (var enemy in stunnedThisCast)
        {
            if (enemy == null) continue;
            enemiesInRange.Remove(enemy);
            if (enemiesInRange.Contains(enemy)) continue;

            var follow = enemy.GetComponent<EnemyFollow>();
            if (follow != null)
                follow.ClearStun(); // or ClearSlow()
        }
        Debug.Log($"{user.name} {config.skillName} expired");
    }
    public bool CanActivate()
    {
        if (lastUsedTime == 0) return true;
        return Time.time >= lastUsedTime + config.cooldown;
    }
    public IEnumerable<StatModifier> GetModifiers()
    {
        foreach (var mod in stats)
        {
            if (mod.value != 0)
            {
                yield return new StatModifier(mod.statId, mod.value, mod.type, mod.priority, this);
            }
        }
    }
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, stunRadius);
    }
    public SkillConfig GetSkillConfig() => config;
}
