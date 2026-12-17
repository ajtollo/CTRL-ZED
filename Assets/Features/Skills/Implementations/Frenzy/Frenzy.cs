using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Frenzy : MonoBehaviour, ISkill, IStatProvider, ISkillAutoCast
{
    [Header("Assigned Via Execution time -- Dont touch")]
    [SerializeField] private SkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;

    [Header("Modifier")]
    [SerializeField] private List<StatModifierData> stats;

    [Header("Auto-cast")]
    [Tooltip("Cast when an enemy is within this radius of the caster.")]
    [SerializeField] private float autoCastRadius = SkillAutoCaster.DefaultEngageRadius;


    // Internally referenced and controlled
    private Animator vfxAnimator;
    private GameObject vfx;

    public float increasedRate = 10;

    // Fire rate before the first overlapping cast, and how many casts are still running.
    // Cooldown == lifetime, so a new auto-cast can start in the same frame the previous one
    // expires; without this the new cast would capture the boosted rate as "previous" and
    // the ship would keep the boosted fire rate forever.
    private float originalRate;
    private int activeCasts;

    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config;
        this.user = user;
    }
    public void Activate()
    {
        if (!CanActivate()) return;
        var state = user.GetComponent<PlayerGameplayService>();
        lastUsedTime = Time.time;
        if (activeCasts == 0) originalRate = state.GetFirerate();
        activeCasts++;
        state.UpdateFireRate(increasedRate);
        if (config.vfxPrefab != null)
        {
            vfx = Instantiate(config.vfxPrefab, user.transform.position, Quaternion.identity, user.transform);
            vfx.transform.localScale = new Vector3(2f, 2f, 1f);
            Destroy(vfx, vfx.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).length);
        }
        user.GetComponent<MonoBehaviour>().StartCoroutine(RemoveAfterLifetime(state));
    }

    public bool ShouldAutoCast(AutoCastContext context)
    {
        return context.EnemiesWithin(autoCastRadius) > 0;
    }

    private IEnumerator RemoveAfterLifetime(PlayerGameplayService state)
    {
        yield return new WaitForSeconds(config.skillLifetime);
        activeCasts = Mathf.Max(0, activeCasts - 1);
        if (activeCasts == 0) state.UpdateFireRate(originalRate);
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
    public SkillConfig GetSkillConfig() => config;
}
