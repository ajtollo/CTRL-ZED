using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared queries for automatic skills and ship AI. Reads the live enemy list from IEnemyManager
/// and the squad from IFollowerManager, so no input or camera is needed.
/// </summary>
public static class SkillTargeting
{
    private static readonly List<EnemyService> Empty = new();

    public static IReadOnlyList<EnemyService> ActiveEnemies =>
        ServiceLocator.Get<IEnemyManager>()?.ActiveEnemies ?? Empty;

    public static IReadOnlyList<PlayerGameplayService> Squad =>
        ServiceLocator.Get<IFollowerManager>()?.GetShips() ?? new List<PlayerGameplayService>();

    public static bool IsValid(EnemyService enemy) => enemy != null && enemy.isActiveAndEnabled && !enemy.isDead;

    public static int CountEnemiesWithin(Vector2 center, float radius)
    {
        float r2 = radius * radius;
        int count = 0;
        foreach (var e in ActiveEnemies)
            if (IsValid(e) && ((Vector2)e.transform.position - center).sqrMagnitude <= r2) count++;
        return count;
    }

    public static EnemyService NearestEnemy(Vector2 from, float maxRange = float.PositiveInfinity)
    {
        EnemyService best = null;
        float bestSqr = maxRange * maxRange;
        foreach (var e in ActiveEnemies)
        {
            if (!IsValid(e)) continue;
            float d = ((Vector2)e.transform.position - from).sqrMagnitude;
            if (d <= bestSqr) { bestSqr = d; best = e; }
        }
        return best;
    }

    /// <summary>Enemy with the highest current HP within range (for single-target control skills).</summary>
    public static EnemyService ToughestEnemy(Vector2 from, float maxRange)
    {
        EnemyService best = null;
        float bestHp = float.MinValue;
        float r2 = maxRange * maxRange;
        foreach (var e in ActiveEnemies)
        {
            if (!IsValid(e) || ((Vector2)e.transform.position - from).sqrMagnitude > r2) continue;
            float hp = e.CurrentHP;
            if (hp > bestHp) { bestHp = hp; best = e; }
        }
        return best;
    }

    /// <summary>
    /// Unit direction pointing away from the average position of enemies within <paramref name="radius"/>.
    /// Falls back to the direction away from the nearest enemy, then to Vector2.right.
    /// </summary>
    public static Vector2 EscapeDirection(Vector2 from, float radius = 6f)
    {
        Vector2 sum = Vector2.zero;
        int n = 0;
        float r2 = radius * radius;
        foreach (var e in ActiveEnemies)
        {
            if (!IsValid(e)) continue;
            Vector2 p = e.transform.position;
            if ((p - from).sqrMagnitude <= r2) { sum += p; n++; }
        }
        Vector2 away;
        if (n > 0) away = from - sum / n;
        else
        {
            var nearest = NearestEnemy(from);
            away = nearest != null ? from - (Vector2)nearest.transform.position : Vector2.right;
        }
        return away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.right;
    }

    public static float HealthFraction(PlayerGameplayService ship)
    {
        if (ship == null || ship.isDead) return 0f;
        var state = ship.GetCharacterState();
        float max = state.data.GetMaxHealth();
        return max > 0 ? Mathf.Clamp01(state.currentHealth / max) : 0f;
    }

    public static PlayerGameplayService LowestHealthAlly(IReadOnlyList<PlayerGameplayService> squad)
    {
        PlayerGameplayService best = null;
        float bestFrac = float.MaxValue;
        foreach (var s in squad)
        {
            if (s == null || s.isDead) continue;
            float f = HealthFraction(s);
            if (f < bestFrac) { bestFrac = f; best = s; }
        }
        return best;
    }
}
