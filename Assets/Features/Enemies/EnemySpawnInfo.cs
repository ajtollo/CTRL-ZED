using CtrlZed.Logic.Campaign;

/// <summary>
/// Per-spawn settings from the stage plan: stage scaling (replaces scaling by player level),
/// boss multipliers and the coins the kill pays.
/// </summary>
public sealed class EnemySpawnInfo
{
    public float StatMultiplier = 1f;
    public float HpMultiplier = 1f;
    public float AttackMultiplier = 1f;
    public float Scale = 1f;
    public bool IsBoss;
    public long Coins;
    public EnemyFamily Family;

    public const float BossHp = 15f;
    public const float BossAttack = 2f;
    public const float BossScale = 1.8f;
}
