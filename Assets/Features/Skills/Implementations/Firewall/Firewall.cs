using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Firewall : MonoBehaviour, ISkill, IStatProvider, ISkillAutoCast
{
    [Header("Assigned Via Execution time -- Dont touch")]
    [SerializeField] private SkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;

    [Header("Modifier")]
    [SerializeField] private List<StatModifierData> stats;

    // Firewall settings
    public float range = 20f;         // Controls the size of the area
    public float attackTick = 2f;     // How often damage is applied
    public float damage = 10f;
    public float slowAmount = 0.3f;

    [Header("Auto-cast")]
    [Tooltip("Cast when at least this many enemies are within range of the caster.")]
    [SerializeField] private int autoCastMinEnemies = 4;

    // Internal References
    private Animator vfxAnimator;
    private GameObject vfx;
    private CircleCollider2D triggerCollider;

    public List<EnemyService> enemiesInRange = new List<EnemyService>();
    private float counter;
    private bool activated = false;
    private Vector3 targetSize;
    // Casts whose lifetime hasn't ended yet (cooldown == lifetime, so casts can overlap by a frame).
    private int activeCasts;

    private void Awake()
    {
        triggerCollider = GetComponent<CircleCollider2D>();
        if (triggerCollider == null)
        {
            triggerCollider = gameObject.AddComponent<CircleCollider2D>();
        }

        // Always keep collider as unit circle so transform scale controls its real size
        triggerCollider.isTrigger = true;
        triggerCollider.radius = 0.5f;
    }

    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config;
        this.user = user;
        activated = false;
    }
    public void Activate()
    {
        if (!CanActivate()) return;

        activated = true;
        activeCasts++;
        targetSize = Vector3.one * range;
        transform.localScale = Vector3.zero;
        lastUsedTime = Time.time;
        // Spawn VFX and scale it to match range
        GameObject castVfx = null;
        if (config.vfxPrefab != null)
        {
            vfx = castVfx = Instantiate(config.vfxPrefab, user.transform.position, Quaternion.identity, user.transform);
            vfx.transform.localScale = targetSize * 2f; // diameter scale
        }

        // Get all enemies in range instantly on cast
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, range, LayerMask.GetMask("Enemy"));
        foreach (var hit in hits)
        {
            var enemyService = hit.GetComponent<EnemyService>();
            if (enemyService != null && !enemiesInRange.Contains(enemyService))
            {
                enemiesInRange.Add(enemyService);
                hit.GetComponent<EnemyFollow>()?.ApplySlow(slowAmount);
            }
        }

        Debug.Log($"{user.name} used {config.skillName}");
        user.GetComponent<MonoBehaviour>().StartCoroutine(RemoveAfterLifetime(castVfx));
    }

    public bool ShouldAutoCast(AutoCastContext context)
    {
        return context.EnemiesWithin(range) >= autoCastMinEnemies;
    }

    private IEnumerator RemoveAfterLifetime(GameObject castVfx)
    {
        yield return new WaitForSeconds(config.skillLifetime);
        if (castVfx != null) Destroy(castVfx);
        activeCasts = Mathf.Max(0, activeCasts - 1);
        if (activeCasts > 0) yield break; // a newer cast owns the effect
        activated = false;
        // Release slowed enemies; previously they stayed slowed after the firewall ended.
        foreach (var enemy in enemiesInRange)
        {
            if (enemy == null) continue;
            enemy.GetComponent<EnemyFollow>()?.ClearSlow();
        }
        enemiesInRange.Clear();
    }

    // Update is called once per frame
    private void Update()
    {
        if (!activated) return;

        // Smooth grow to target size
        transform.localScale = Vector3.MoveTowards(transform.localScale, targetSize, Time.deltaTime);

        // Periodic damage
        counter -= Time.deltaTime;
        if (counter <= 0)
        {
            counter = attackTick;
            for (int i = enemiesInRange.Count - 1; i >= 0; i--)
            {
                if (enemiesInRange[i] == null)
                {
                    enemiesInRange.RemoveAt(i);
                    continue;
                }

                enemiesInRange[i].TakeDamage(damage);
            }
        }
    }
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!activated) return; // the trigger collider exists all the time; only slow while active
        if (collision.CompareTag("Enemy"))
        {
            var enemy = collision.GetComponent<EnemyService>();
            if (enemy != null && !enemiesInRange.Contains(enemy))
            {
                enemiesInRange.Add(enemy);
                collision.GetComponent<EnemyFollow>()?.ApplySlow(slowAmount);
            }
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (!activated) return;
        if (collision.CompareTag("Enemy"))
        {
            var enemy = collision.GetComponent<EnemyService>();
            if (enemy != null && enemiesInRange.Contains(enemy))
            {
                enemiesInRange.Remove(enemy);
                collision.GetComponent<EnemyFollow>()?.ClearSlow();
            }
        }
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
        Gizmos.DrawWireSphere(transform.position, range);
    }
    public SkillConfig GetSkillConfig() => config;

}
