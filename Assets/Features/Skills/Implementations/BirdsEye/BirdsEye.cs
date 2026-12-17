using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BirdsEye (asset name "Dash"). Despite the asset description ("Increase View Port"),
/// the skill performs a short override dash (x3 dash speed) with a VFX.
/// In the auto-battler it is used as a kiting dash: when enemies crowd the caster,
/// it dashes away from them (<see cref="SkillTargeting.EscapeDirection"/>).
/// </summary>
public class BirdsEye : MonoBehaviour, ISkill, IStatProvider, ISkillAutoCast
{
    [Header("Assigned Via Execution time -- Dont touch")]
    [SerializeField] private SkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;


    [Header("Modifier")]
    [SerializeField] private List<StatModifierData> stats;


    [Header("Dash Settings")]
    [SerializeField] private float dashDuration = 0.25f;
    [SerializeField] private float dashSpeed = 15f;

    [Header("Auto-cast")]
    [Tooltip("Dash away when at least autoCastMinEnemies enemies are within this radius of the caster.")]
    [SerializeField] private float autoCastThreatRadius = 3f;
    [SerializeField] private int autoCastMinEnemies = 2;

    // Internally referenced and controlled
    private Animator vfxAnimator;
    private GameObject vfx;
    private PlayerDash playerDash;
    private Coroutine dashTick;


    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config;
        this.user = user;
        playerDash = user != null ? user.GetComponent<PlayerDash>() : null;
    }
    public void Activate()
    {
        if (!CanActivate()) return;

        lastUsedTime = Time.time;

        // Skill Logic
        if (config.vfxPrefab != null)
        {
            vfx = Instantiate(config.vfxPrefab, user.transform.position, Quaternion.identity, user.transform);
            vfx.transform.localScale = new Vector3(2f, 2f, 1f);
            Destroy(vfx, vfx.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).length);
        }

        // No player input: dash away from nearby enemies.
        Vector2 dashDirection = SkillTargeting.EscapeDirection(user.transform.position);
        if (playerDash == null) playerDash = user.GetComponent<PlayerDash>();
        if (playerDash != null)
        {
            playerDash.HandleDashInput(true, dashDirection, true, 3);
            // PlayerDash only counts a dash down when HandleDashInput is called every frame,
            // which used to happen only for the player-controlled ship. Tick it here so the
            // dash ends on every ship.
            if (dashTick != null) StopCoroutine(dashTick);
            dashTick = StartCoroutine(TickDashUntilDone(playerDash));
        }
        else
        {
            Debug.LogWarning($"[BirdsEye] {user.name} has no PlayerDash");
        }

        Debug.Log($"{user.name} used {config.skillName}");
        user.GetComponent<MonoBehaviour>().StartCoroutine(RemoveAfterLifetime());

    }

    /// <summary>Kiting dash: cast when 2+ enemies are within 3 units and not already dashing.</summary>
    public bool ShouldAutoCast(AutoCastContext context)
    {
        if (playerDash != null && playerDash.IsDashing) return false;
        return context.EnemiesWithin(autoCastThreatRadius) >= autoCastMinEnemies;
    }

    private IEnumerator TickDashUntilDone(PlayerDash dash)
    {
        while (dash != null && dash.IsDashing)
        {
            yield return null;
            if (dash != null) dash.HandleDashInput(false, Vector2.zero);
        }
        dashTick = null;
    }
    private IEnumerator RemoveAfterLifetime()
    {
        yield return new WaitForSeconds(config.skillLifetime);
        Debug.Log($"{user.name} {config.skillName} expired");

    }
    public bool CanActivate()
    {
        if (lastUsedTime == 0) return true;
        return Time.time >= lastUsedTime + config.cooldown;
    }
    public float CooldownRemaining => Math.Max(0, (lastUsedTime + config.cooldown) - Time.time);
    public float CooldPercent => 1f - (CooldownRemaining / config.cooldown);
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
