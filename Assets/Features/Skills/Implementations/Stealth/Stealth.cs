using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stealth: hides the caster (only) from enemies for the skill lifetime.
/// Per-ship: sets <see cref="PlayerGameplayService.IsStealthed"/> on the caster instead of the old
/// global IEnemyManager.SetStealth, which hid the whole squad and could be switched off by another
/// ship's stealth ending.
/// </summary>
public class Stealth : MonoBehaviour, ISkill, IStatProvider, ISkillAutoCast
{
    [Header("Assigned Via Execution time -- Dont touch")]
    [SerializeField] private SkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;

    [Header("Modifier")]
    [SerializeField] private List<StatModifierData> stats;

    [Header("Auto-cast")]
    [Tooltip("Cast when the caster's HP fraction drops below this value.")]
    [SerializeField] private float autoCastHealthThreshold = 0.4f;

    // Internally referenced and controlled
    private Animator vfxAnimator;
    private GameObject vfx;
    private PlayerGameplayService ship;
    // Casts whose lifetime hasn't ended yet. Cooldown == lifetime, so a new auto-cast can start in
    // the same frame the previous one ends; only the last expiry removes stealth.
    private int activeCasts;

    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config;
        this.user = user;
        ship = user != null ? user.GetComponent<PlayerGameplayService>() : null;
    }
    public void Activate()
    {
        if (!CanActivate()) return;
        lastUsedTime = Time.time;
        if (ship == null) ship = user.GetComponent<PlayerGameplayService>();
        if (ship != null) ship.IsStealthed = true;
        activeCasts++;

        if (config.vfxPrefab != null)
        {
            vfx = Instantiate(config.vfxPrefab, user.transform.position, Quaternion.identity, user.transform);
            vfx.transform.localScale = new Vector3(2f, 2f, 1f);
            Destroy(vfx, vfx.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).length);
        }
        var sr = user.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            Color c = sr.color;
            c.a = 0.5f;
            sr.color = c;
        }
        user.GetComponent<MonoBehaviour>().StartCoroutine(RemoveAfterLifetime());
    }

    public bool ShouldAutoCast(AutoCastContext context)
    {
        if (ship != null && ship.IsStealthed) return false;
        return context.CasterHealthFraction < autoCastHealthThreshold;
    }

    private IEnumerator RemoveAfterLifetime()
    {
        yield return new WaitForSeconds(config.skillLifetime);
        activeCasts = Mathf.Max(0, activeCasts - 1);
        if (activeCasts > 0) yield break; // a newer cast is still running
        if (ship != null) ship.IsStealthed = false;
        var sr = user.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            Color c = sr.color;
            c.a = 1f;
            sr.color = c;
        }
    }

    private void OnDisable()
    {
        // Don't leave the ship permanently invisible to enemies if the skill is torn down mid-effect.
        if (activeCasts > 0 && ship != null) ship.IsStealthed = false;
        activeCasts = 0;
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
