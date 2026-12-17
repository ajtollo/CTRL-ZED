using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class HealSkill : MonoBehaviour, ISkill, ISkillAutoCast
{
    [Header("Auto-cast")]
    [Tooltip("Cast when an alive ally (caster included) is below this HP fraction.")]
    [SerializeField] private float autoCastHealthThreshold = 0.6f;

    [SerializeField] private HealSkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;

    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config as HealSkillConfig;
        this.user = user;
    }


    public bool CanActivate()
    {
        if (lastUsedTime == 0) return true;
        return Time.time >= lastUsedTime + config.cooldown;
    }
    public void Activate()
    {
        if (!CanActivate()) return;

        lastUsedTime = Time.time;

        // Heal the most injured alive ally (may be the caster). Falls back to the caster.
        var target = SkillTargeting.LowestHealthAlly(SkillTargeting.Squad);
        GameObject targetGO = target != null ? target.gameObject : user;
        var state = target != null
            ? target.GetCharacterState()
            : user.GetComponent<PlayerGameplayService>()?.GetCharacterState();
        state?.Heal(config.healAmount);

        SpriteRenderer renderer = targetGO.GetComponent<SpriteRenderer>();
        if (renderer != null)
        {
            StartCoroutine(FadeFlashColor(renderer, Color.green, 2f));
        }
        // VFX from config, spawned on the healed ship
        if (config.vfxPrefab != null)
        {
            GameObject vfx = Instantiate(config.vfxPrefab, targetGO.transform.position, Quaternion.identity);
            Destroy(vfx, config.skillLifetime);
        }

        Debug.Log($"{user.name} used {config.skillName} on {targetGO.name}");
    }

    public bool ShouldAutoCast(AutoCastContext context)
    {
        var ally = context.LowestHealthAlly();
        return ally != null && SkillTargeting.HealthFraction(ally) < autoCastHealthThreshold;
    }

    private IEnumerator FlashColor(SpriteRenderer renderer, Color flashColor, float duration)
    {
        Color originalColor = renderer.color;
        renderer.color = flashColor;

        yield return new WaitForSeconds(duration);

        renderer.color = originalColor;
    }
    private IEnumerator FadeFlashColor(SpriteRenderer renderer, Color flashColor, float duration)
    {
        // Only the RGB channels are tinted so another effect's alpha (e.g. Stealth on the
        // healed ship) is not captured and later restored by mistake.
        Color originalColor = renderer.color;
        float halfDuration = duration / 2f;

        float timer = 0f;

        // Phase 1: Fade to flashColor
        while (timer < halfDuration)
        {
            if (renderer == null) yield break;
            timer += Time.deltaTime;
            float t = timer / halfDuration;
            SetTint(renderer, Color.Lerp(originalColor, flashColor, t));
            yield return null;
        }

        timer = 0f;

        // Phase 2: Fade back to originalColor
        while (timer < halfDuration)
        {
            if (renderer == null) yield break;
            timer += Time.deltaTime;
            float t = timer / halfDuration;
            SetTint(renderer, Color.Lerp(flashColor, originalColor, t));
            yield return null;
        }

        if (renderer != null) SetTint(renderer, originalColor); // Ensure it finishes at the original
    }

    private static void SetTint(SpriteRenderer renderer, Color tint)
    {
        tint.a = renderer.color.a;
        renderer.color = tint;
    }
    public SkillConfig GetSkillConfig() => config;

}
