using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a skill can see when deciding whether to auto-cast.
/// </summary>
public sealed class AutoCastContext
{
    public PlayerGameplayService Caster { get; }
    public IReadOnlyList<PlayerGameplayService> Squad { get; }

    public AutoCastContext(PlayerGameplayService caster, IReadOnlyList<PlayerGameplayService> squad)
    {
        Caster = caster;
        Squad = squad ?? new List<PlayerGameplayService>();
    }

    public Vector2 CasterPosition => Caster.transform.position;

    /// <summary>Caster HP as 0..1.</summary>
    public float CasterHealthFraction => SkillTargeting.HealthFraction(Caster);

    public int EnemiesWithin(float radius) => SkillTargeting.CountEnemiesWithin(CasterPosition, radius);

    public EnemyService NearestEnemy(float maxRange) => SkillTargeting.NearestEnemy(CasterPosition, maxRange);

    /// <summary>Alive squad member with the lowest HP fraction (may be the caster), or null.</summary>
    public PlayerGameplayService LowestHealthAlly() => SkillTargeting.LowestHealthAlly(Squad);
}
