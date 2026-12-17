using UnityEngine;

/// <summary>
/// Casts a ship's two skills automatically. Added to each ship at spawn by the squad.
/// Checks a few times per second; a skill is cast when it is off cooldown and its
/// <see cref="ISkillAutoCast"/> rule (or the default rule) says so.
/// </summary>
public class SkillAutoCaster : MonoBehaviour
{
    public const float DefaultEngageRadius = 6f;
    private const float CheckInterval = 0.25f;

    private PlayerGameplayService ship;
    private SkillHolder holder;
    private IGameplayManager gameplayManager;
    private float nextCheck;

    public void Initialize(PlayerGameplayService ship, SkillHolder holder)
    {
        this.ship = ship;
        this.holder = holder;
        gameplayManager = ServiceLocator.Get<IGameplayManager>();
        nextCheck = Time.time + Random.Range(0f, CheckInterval); // spread ships across frames
    }

    private void Update()
    {
        if (ship == null || holder == null || ship.isDead) return;
        if (gameplayManager == null || gameplayManager.CurrentState != GameplayState.Playing) return;
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + CheckInterval;

        var context = new AutoCastContext(ship, SkillTargeting.Squad);
        for (int i = 0; i < 2; i++)
        {
            var skill = holder.GetSkill(i);
            if (skill == null || !skill.CanActivate()) continue;

            bool cast = skill is ISkillAutoCast rule
                ? rule.ShouldAutoCast(context)
                : context.EnemiesWithin(DefaultEngageRadius) > 0;

            if (cast) holder.UseSkill(i);
        }
    }
}
