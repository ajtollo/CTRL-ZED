using UnityEngine;
using Enemies;

/// <summary>
/// Detection Skill - Reveals all enemies on the minimap temporarily
/// Allows the player to see enemy positions for strategic planning
/// Auto-cast: whenever at least one enemy is alive and the previous reveal has ended
/// (the minimap is purely informational, so keep it revealed while a wave is on).
/// </summary>
public class Detection : MonoBehaviour, ISkill, ISkillAutoCast
{
    [Header("Assigned Via Execution time -- Dont touch")]
    [SerializeField] private SkillConfig config;
    [SerializeField] private GameObject user;
    [SerializeField] private float lastUsedTime;

    [Header("Detection Settings")]
    [Tooltip("Duration in seconds that enemies remain visible on minimap")]
    public float detectionDuration = 5f;

    [Header("Visual Feedback")]
    [SerializeField] private GameObject vfx;
    private AudioSource audioSource;
    private float revealEndTime;

    public void Initialize(SkillConfig config, GameObject user)
    {
        this.config = config;
        this.user = user;
        audioSource = GetComponent<AudioSource>();
    }

    public void Activate()
    {
        if (!CanActivate())
        {
            Debug.Log("[Detection] Skill on cooldown!");
            return;
        }

        lastUsedTime = Time.time;

        // Use configured duration or fallback to serialized field
        float duration = config.skillLifetime > 0 ? config.skillLifetime : detectionDuration;
        revealEndTime = Time.time + duration;

        // Reveal all enemies on minimap
        if (MinimapManager.Instance != null)
        {
            Debug.Log($"[Detection] ===== DETECTION SKILL ACTIVATED ===== Revealing enemies for {duration} seconds");
            // MinimapManager schedules a single global HideAllEnemies via Invoke; cancel a pending
            // hide from an earlier cast so it can't cut this reveal short.
            MinimapManager.Instance.CancelScheduledHide();
            MinimapManager.Instance.RevealEnemiesTemporarily(duration);
        }
        else
        {
            Debug.LogError("[Detection] MinimapManager instance not found! Make sure MinimapManager is in the scene.");
        }

        // Spawn visual effect
        if (config.vfxPrefab != null)
        {
            vfx = Instantiate(config.vfxPrefab, user.transform.position, Quaternion.identity);
            Destroy(vfx, duration);
        }

        // Play sound effect
        if (audioSource != null)
        {
            audioSource.Play();
        }
    }

    public bool ShouldAutoCast(AutoCastContext context)
    {
        // Nothing to reveal to (and Activate would log an error every check).
        if (MinimapManager.Instance == null) return false;
        // The asset's cooldown is 0: don't recast while the previous reveal is still showing.
        if (Time.time < revealEndTime) return false;
        foreach (var enemy in SkillTargeting.ActiveEnemies)
            if (SkillTargeting.IsValid(enemy)) return true;
        return false;
    }

    public bool CanActivate()
    {
        if (lastUsedTime == 0) return true;
        return Time.time >= lastUsedTime + config.cooldown;
    }

    public SkillConfig GetSkillConfig()
    {
        return config;
    }

    private void OnDestroy()
    {
        // Clean up VFX if skill holder is destroyed
        if (vfx != null)
        {
            Destroy(vfx);
        }
    }
}
