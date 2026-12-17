using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Run;
using UnityEngine;

/// <summary>
/// Tracks what the current run earns and pays it out when the run ends.
///  - Coins: every real kill pays its stage-scaled value (leaks and wave-end clean-ups pay nothing).
///    Kept whatever the outcome (Victory, Defeat or Retreat).
///  - Clear time: game-time seconds while the battle is playing (the 1x/2x/3x speed button does not
///    change it, so best times measure squad strength, not the speed setting).
///  - On RunEndedEvent: <see cref="Profile.ApplyRun"/> (coins, first-clear Drives, best time), save,
///    then <see cref="RunRewardsEvent"/> for the results screen.
/// Registered in the DI container so the UI can read the live numbers.
/// </summary>
public class RunRewardCollector : MonoBehaviour
{
    private Profile profile;
    private IGameplayManager gameplayManager;
    private RunEarnings earnings;
    private bool paid;

    public StagePlan Stage { get; private set; }
    public string StageId => Stage?.StageId;
    public long Coins => earnings?.Coins ?? 0;
    public int DrivesOnOffer => earnings?.DrivesOnOffer ?? 0;
    public int Kills { get; private set; }
    public float Seconds { get; private set; }
    public double? BestSeconds => profile != null && Stage != null ? profile.BestSeconds(Stage.StageId) : null;
    public RunRewards Result { get; private set; }

    public static RunRewardCollector Create(Transform parent, Profile profile, StagePlan stage)
    {
        var go = new GameObject("RunRewardCollector");
        go.transform.SetParent(parent, false);
        var c = go.AddComponent<RunRewardCollector>();
        c.Begin(profile, stage);
        return c;
    }

    public void Begin(Profile profile, StagePlan stage)
    {
        this.profile = profile;
        Stage = stage;
        bool cleared = profile.Campaign.IsStageCleared(stage.StageId);
        var info = profile.Campaign.HasStage(stage.StageId) ? profile.Campaign.GetStage(stage.StageId) : null;
        earnings = new RunEarnings(info?.FirstClearDrives ?? 0, cleared);
        Kills = 0;
        Seconds = 0;
        paid = false;
        Result = null;
        gameplayManager = ServiceLocator.TryGet<IGameplayManager>();
        GameServices.Container.RegisterSingleton(this);
    }

    private void OnEnable()
    {
        SceneEventBus.Subscribe<EnemyDefeatedEvent>(OnEnemyDefeated);
        SceneEventBus.Subscribe<RunEndedEvent>(OnRunEnded);
    }

    private void OnDisable()
    {
        SceneEventBus.Unsubscribe<EnemyDefeatedEvent>(OnEnemyDefeated);
        SceneEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
    }

    private void Update()
    {
        if (!paid && gameplayManager != null && gameplayManager.CurrentState == GameplayState.Playing)
            Seconds += Time.deltaTime;
    }

    private void OnEnemyDefeated(EnemyDefeatedEvent evt)
    {
        if (paid || evt.Leaked || evt.Silent) return;
        Kills++;
        earnings.AddCoins(evt.Coins);
    }

    private void OnRunEnded(RunEndedEvent evt)
    {
        if (paid || profile == null || Stage == null) return;
        paid = true;
        bool won = evt.Reason == RunEndReason.Victory;
        earnings.Finish(won);
        Result = profile.ApplyRun(Stage.StageId, won, earnings.Coins, Seconds);
        ProfileService.Instance.Save();

        string best = Result.NewBestTime ? " NEW BEST" : "";
        Debug.Log($"[RunRewardCollector] {evt.Reason} on {Stage.StageId} in {FormatTime(Seconds)}{best}: " +
                  $"+{Result.Coins} coins, +{Result.Drives} drives (first clear: {Result.FirstClear})");
        SceneEventBus.Publish(new RunRewardsEvent { Rewards = Result, Reason = evt.Reason });
    }

    public static string FormatTime(double seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt((float)seconds));
        return $"{s / 60}:{s % 60:00}";
    }
}
