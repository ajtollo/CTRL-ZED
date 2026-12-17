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

/// <summary>After a run ends and its rewards are saved: coins, Drives, first clear, clear time and best time.</summary>
public struct RunRewardsEvent
{
    public CtrlZed.Logic.Meta.RunRewards Rewards;
    public RunEndReason Reason;
}

/// <summary>A run has been set up (squad spawned, stage loaded); waves start shortly after.</summary>
public struct RunStartedEvent
{
    public string StageId;
    public int StageNumber;
    public int WaveCount;
    public double ParSeconds;
    public bool IsBoss;
    /// <summary>Ids of the OS perks active this run (show as status icons; details in RunPerks.Active).</summary>
    public string[] PerkIds;
}

/// <summary>A ship auto-cast one of its skills.</summary>
public struct SkillCastEvent
{
    public string ClassId;
    public int SkillIndex;
    public string SkillName;
    public UnityEngine.Vector3 Position;
}
