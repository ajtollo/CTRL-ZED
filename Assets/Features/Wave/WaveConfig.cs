using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class WaveConfig
{
  public List<EnemyConfig> enemyConfigs;
  public float spawntTimer;
  public float spawnInterval;
  public float attackTimer;
  public float minAttackTimerDamage;
  public float maxAttackTimerDamage;
  public int requiredKills;
  public List<LootDropData> waveRewards;

  // Campaign stages (Phase 3): when set, the wave follows the stage plan (kill quota, field cap,
  // family mix, boss) instead of the authored fields above. Built at run time, never serialized.
  [System.NonSerialized] public CtrlZed.Logic.Campaign.WavePlan plan;
  [System.NonSerialized] public CtrlZed.Logic.Campaign.StagePlan stage;

  /// <summary>Wave configs for every wave of a campaign stage.</summary>
  public static List<WaveConfig> FromStage(CtrlZed.Logic.Campaign.StagePlan stage)
  {
    var list = new List<WaveConfig>();
    foreach (var wave in stage.Waves)
      list.Add(new WaveConfig { plan = wave, stage = stage, requiredKills = wave.KillQuota, enemyConfigs = new List<EnemyConfig>(), waveRewards = new List<LootDropData>() });
    return list;
  }
}
