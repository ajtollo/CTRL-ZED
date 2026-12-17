/// <summary>
/// Events for an auto-battle run. Publish via SceneEventBus - destroyed with gameplay scene.
/// </summary>

public enum RunEndReason
{
    Victory,  // last wave cleared
    Defeat,   // OS HP reached 0
    Retreat,  // player ended the run early (keeps earnings)
}

public struct RunEndedEvent
{
    public RunEndReason Reason;
    public string StageId;
}

public struct OSDamagedEvent
{
    public float Damage;
    public float CurrentHealth;
    public float MaxHealth;
    public bool FromLeak; // true when an enemy reached the core, false for breach timer damage
}

public struct OSDestroyedEvent { }

public struct ShipDestroyedEvent
{
    public string CharacterId;
    public int AliveShips;
}

public struct EnemyLeakedEvent
{
    public float Damage;
}
