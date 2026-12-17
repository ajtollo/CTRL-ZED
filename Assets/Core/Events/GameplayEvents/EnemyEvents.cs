using UnityEngine;

/// <summary>
/// Gameplay events related to enemies.
/// Publish via SceneEventBus - destroyed with gameplay scene.
/// </summary>

public struct EnemySpawnedEvent
{
    public int EnemyId;
    public string EnemyType;
    public Vector3 Position;
}

public struct EnemyDefeatedEvent
{
    public EntityId EnemyId;
    public Vector3 Position;
    public bool Leaked; // reached the OS core instead of being killed (no loot)
    public bool Silent; // removed by the game (wave end, kill-all): not a real kill
    public bool IsBoss;
    public long Coins;  // coins this kill pays (0 for leaks and silent removals)
}

public struct EnemyReachedGoalEvent
{
    public int EnemyId;
    public int DamageToPlayer;
}
