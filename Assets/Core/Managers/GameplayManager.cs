using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Cysharp.Threading.Tasks;
using UnityEngine.UI;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Meta;

public enum GameplayState { None, Start, Playing, Revive, End }
public enum GameplayEndGameState { DeathOnTimer, LevelComplete, Retreat }
// This is the brain for this scene.
public class GameplayManager : MonoBehaviour, IGameplayManager
{
    public static GameplayManager Instance { get; private set; }

    [Header("Core References")]
    [SerializeField] private GameplayUIController gameplayUI;
    [SerializeField] private ParallaxBackground parallaxBackground;
    [SerializeField] private DamageNumberService damageNumberService;

    [Header("Gameplay Systems")]
    [SerializeField] private EnemySpawner spawner;
    [SerializeField] private EnemyManager enemyManager;
    [SerializeField] private WaveManager waveManager;
    [SerializeField] private LootManager lootManager;

    [Header("Player Systems")]
    [SerializeField] private FollowerManager followerManager;
    [SerializeField] private PlayerGameplayManager playerGameplayManager;

    [Header("Auto-battle")]
    [Tooltip("Seconds between a wave ending (or the stage loading) and the next wave starting.")]
    [SerializeField] private float autoStartDelay = 1.5f;

    [Header("Tutorial")]
    [SerializeField] private LevelData tutorialLevel;

    [SerializeField] private Button SkipButton;
    // IGameplayManager implementation
    public bool IsGameActive { get; set; } = false;
    public GameplayEndGameState EndGameState { get; set; }
    public GameplayState CurrentState { get; private set; } = GameplayState.None;
    public RunEndReason? LastRunEndReason { get; private set; }
    private OSCore osCore;
    private ClickBoostController clickBoost;
    private RunRewardCollector rewardCollector;

    /// <summary>The campaign stage being played (waves, scaling, coin values).</summary>
    public StagePlan Stage { get; private set; }
    public RunRewardCollector Rewards => rewardCollector;

    public string ActiveTeamID
    {
        get => activeTeamID;
        set
        {
            activeTeamID = value;
            HandleTeamChange();
        }
    }

    // Team tracking
    private string activeTeamID;
    private string previousTeamID;
    private readonly Dictionary<string, bool> deadTeams = new();

    public event Action OnDeadTeamUpdated;

    // Cached references
    private GameManager gameManager;
    private IInputService inputService;
    private ISoundService soundService;
    private IPlayerManager playerManager;
    private bool isInitialized;

    // State Machine
    private StateMachine stateMachine;
    private GameplayStartState startState;
    private GameplayPlayingState playingState;
    private GameplayReviveState reviveState;
    private GameplayEndState endState;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Create SceneEventBus EARLY so other scripts can subscribe in OnEnable()
        EnsureSceneEventBus();
    }

    private void EnsureSceneEventBus()
    {
        if (FindAnyObjectByType<SceneEventBus>() == null)
        {
            var sceneEventBusGO = new GameObject("SceneEventBus");
            sceneEventBusGO.AddComponent<SceneEventBus>();
        }
    }

    private async void Start()
    {
        await UniTask.WaitUntil(() => GameInitiator.Instance != null && GameInitiator.Instance.isFinished);
        Initialize();
        await SetState(GameplayState.Start);
    }
    private void Update()
    {
        stateMachine?.Update();
    }
    private void Initialize()
    {
        if (isInitialized) return;

        // Cache references
        gameManager = GameInitiator.Instance.GameManager;
        inputService = ServiceLocator.Get<IInputService>();
        soundService = ServiceLocator.Get<ISoundService>();
        playerManager = ServiceLocator.Get<IPlayerManager>();

        // Use DI composition root for gameplay services
        GameplayCompositionRoot.Configure(
            GameServices.Container,
            this,
            enemyManager,
            waveManager,
            lootManager,
            followerManager,
            damageNumberService,
            gameplayUI
        );
        // Tutorial setup
        if (!playerManager.playerService.GetPlayerData().completedTutorial)
        {
            GenerateTutorialCharacters();
            SkipButton.gameObject.SetActive(true);
            SkipButton.onClick.RemoveAllListeners();
            SkipButton.onClick.AddListener(SkipWave);
        }

        // Initialize subsystems
        gameplayUI.Initialize(playerManager.playerService);
        enemyManager.Initialize();
        waveManager.Initialize();
        parallaxBackground.Initialize();
        lootManager.Initialize();
        // Initialize state machine
        stateMachine = new StateMachine();
        startState = new GameplayStartState(this);
        playingState = new GameplayPlayingState(this);
        reviveState = new GameplayReviveState(this);
        endState = new GameplayEndState(this);
        isInitialized = true;

        SceneEventBus.Subscribe<OSDestroyedEvent>(HandleOSDestroyed);
        SceneEventBus.Subscribe<WaveCompletedEvent>(HandleWaveComplete);
        Debug.Log("[GameplayManager] Initialized");
    }
    #region  Gameplay Events
    private void OnDestroy()
    {
        SceneEventBus.Unsubscribe<OSDestroyedEvent>(HandleOSDestroyed);
        SceneEventBus.Unsubscribe<WaveCompletedEvent>(HandleWaveComplete);
        RunSpeed.Reset();
        if (Instance == this) Instance = null;
    }

    private void HandleOSDestroyed(OSDestroyedEvent evt) => EndRun(RunEndReason.Defeat);
    private void HandleWaveComplete(WaveCompletedEvent evt)
    {
        if (!evt.IsLastWave)
        {
            SetState(GameplayState.Start).Forget(); // next wave starts automatically
        }
        else
        {
            EndRun(RunEndReason.Victory);
        }
    }

    /// <summary>Ends the run once: stops waves, publishes RunEndedEvent and enters the End state.</summary>
    private void EndRun(RunEndReason reason)
    {
        if (LastRunEndReason.HasValue) return;
        LastRunEndReason = reason;

        EndGameState = reason switch
        {
            RunEndReason.Victory => GameplayEndGameState.LevelComplete,
            RunEndReason.Retreat => GameplayEndGameState.Retreat,
            _ => GameplayEndGameState.DeathOnTimer,
        };

        waveManager.PauseWave(true);
        RunSpeed.Reset();
        PlayRunEndMusic(reason);

        var stageId = Stage?.StageId ?? ServiceLocator.TryGet<ILevelManager>()?.activeLevel?.levelID;
        Debug.Log($"[GameplayManager] Run ended: {reason} (stage {stageId})");
        SceneEventBus.Publish(new RunEndedEvent { Reason = reason, StageId = stageId });

        SetState(GameplayState.End).Forget();
    }

    public void Retreat() => EndRun(RunEndReason.Retreat);

    /// <summary>Fades the battle music out and, for a clear or a loss, plays the matching jingle.</summary>
    private void PlayRunEndMusic(RunEndReason reason)
    {
        if (soundService == null) return;
        soundService.FadeOut(SoundCategory.BGM, 0.6f).Forget();
        if (reason == RunEndReason.Victory)
            soundService.Play(SoundCategory.Jingle, SoundType.Jingle_StageClear, 0.9f);
        else if (reason == RunEndReason.Defeat)
            soundService.Play(SoundCategory.Jingle, SoundType.Jingle_RunFailed, 0.9f);
    }

    /// <summary>Called by the Start state: begins the next wave after a short pause.</summary>
    public void QueueAutoStart() => AutoStartAsync().Forget();

    private async UniTaskVoid AutoStartAsync()
    {
        await UniTask.Delay(TimeSpan.FromSeconds(autoStartDelay), cancellationToken: destroyCancellationToken);
        if (CurrentState == GameplayState.Start && !LastRunEndReason.HasValue)
            await SetState(GameplayState.Playing);
    }
    #endregion

    #region Statemachine
    public async UniTask SetState(GameplayState newState)
    {
        if (CurrentState == newState) return;

        CurrentState = newState;

        // The state machine drops changes requested mid-transition; wait for it instead.
        await UniTask.WaitUntil(() => !stateMachine.IsTransitioning, cancellationToken: destroyCancellationToken);
        if (CurrentState != newState) return; // superseded while waiting

        // Use state machine for state transitions
        switch (CurrentState)
        {
            case GameplayState.Start:
                stateMachine.ChangeState(startState);
                break;

            case GameplayState.Playing:
                stateMachine.ChangeState(playingState);
                break;

            case GameplayState.Revive:
                stateMachine.ChangeState(reviveState);
                break;

            case GameplayState.End:
                stateMachine.ChangeState(endState);
                break;
        }
    }
    #endregion

    #region Internal Methods by states
    // Internal methods called by states
    public void SetupLevelInternal()
    {
        // Phase 2/3: the run comes from the save profile: the selected campaign stage, the squad
        // (unlocked classes with their bought stats) and the OS upgrades.
        var profile = ProfileService.Instance.EnsureLoaded();
        int stageNumber = CampaignCatalog.StageNumber(profile.SelectedStageId);
        if (stageNumber == 0) stageNumber = 1;
        Stage = StagePlanner.Build(stageNumber);
        waveManager.SetWaveConfig(WaveConfig.FromStage(Stage));
        Debug.Log($"[GameplayManager] Stage {Stage.StageId}: {Stage.Waves.Count} waves, par {RunRewardCollector.FormatTime(Stage.ParSeconds)}, " +
                  $"enemies x{Stage.EnemyStatMultiplier:F2}, squad power {profile.Power} vs recommended {profile.Campaign.GetStage(Stage.StageId).RecommendedPower}");

        // Background still comes from the authored level assets while they exist.
        var currentLevel = ServiceLocator.Get<ILevelManager>().activeLevel;
        if (currentLevel != null) parallaxBackground.SetupParallaxLayerMaterial(currentLevel.background);
        soundService.Play(SoundCategory.BGM, Stage.IsBoss ? SoundType.BGM_Boss : SoundType.BGM_Gameplay1, 0.6f);

        // Auto-battle: the OS core (full HP each run); clicks boost fire rate.
        LastRunEndReason = null;
        if (osCore == null) osCore = OSCore.Create(followerManager.ArenaCenter, (float)profile.OsMaxHealth, (float)profile.OsRegen);
        else osCore.Initialize((float)profile.OsMaxHealth, (float)profile.OsRegen);
        if (clickBoost == null) clickBoost = ClickBoostController.Create(transform);
        if (rewardCollector == null) rewardCollector = RunRewardCollector.Create(transform, profile, Stage);
        else rewardCollector.Begin(profile, Stage);

        RunPerks.Set(profile.GetPerkEffects());
        if (RunPerks.Active.Count > 0)
            Debug.Log($"[GameplayManager] Perks active: {string.Join(", ", System.Linq.Enumerable.Select(RunPerks.Active, p => p.Name))}");
        gameplayUI.StartStateSetup();

        SetupSquad(profile);

        SceneEventBus.Publish(new RunStartedEvent
        {
            StageId = Stage.StageId,
            StageNumber = Stage.StageNumber,
            WaveCount = Stage.Waves.Count,
            ParSeconds = Stage.ParSeconds,
            IsBoss = Stage.IsBoss,
            PerkIds = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(RunPerks.Active, p => p.Id)),
        });
    }

    /// <summary>Spawns the squad: unlocked classes, leader first, each with its upgraded stats.</summary>
    private void SetupSquad(Profile profile)
    {
        var ids = profile.Squad.ToList();
        if (ids.Remove(profile.Leader)) ids.Insert(0, profile.Leader);

        var battleStates = new List<CharacterBattleState>();
        foreach (var id in ids)
        {
            var ship = ClassRegistry.CreateShip(id);
            if (ship == null) continue;
            var service = new CharacterService(ship);
            service.SetUpgradedStats(profile.GetShipStats(id));
            battleStates.Add(new CharacterBattleState(service));
        }

        var followerObjects = followerManager.Initialize(battleStates);
        playerGameplayManager.Initialize(followerObjects, inputService);
        gameplayUI.SetupCharacterUI(battleStates);
        followerManager.SwitchTo(0);

        // Apply any purchased antivirus buffs to all characters in the scene
        ServiceLocator.Get<IStatusEffectManager>()?.ApplyAllStoredBuffsToScene();
    }
    public void HandleTeamChangeInternal() => HandleTeamChange();
    private void HandleTeamChange()
    {
        if (previousTeamID == activeTeamID) return;

        previousTeamID = activeTeamID;

        var teams = ServiceLocator.Get<ITeamManager>().GetActiveTeam();
        var members = teams[0].GetMembers();

        var battleStates = members
            .Select(m => new CharacterBattleState(new CharacterService(m)))
            .ToList();

        var followerObjects = followerManager.Initialize(battleStates);
        playerGameplayManager.Initialize(followerObjects, inputService);
        gameplayUI.SetupCharacterUI(battleStates);
        followerManager.SwitchTo(0);

        // Apply any purchased antivirus buffs to all characters in the scene
        ServiceLocator.Get<IStatusEffectManager>()?.ApplyAllStoredBuffsToScene();
    }
    public void StartWaveInternal()
    {
        if (waveManager.currentWave == null)
            waveManager.StartNextWave();
    }

    public void PauseGameplayInternal()
    {
        enemyManager.ResetTargets();
        waveManager.PauseWave(true);
    }

    public void ResumeGameplayInternal()
    {
        waveManager.PauseWave(false);
    }

    public void EndGameplayInternal()
    {
        gameplayUI.HandleEndGamePanel(EndGameState);
        MarkTutorialComplete();
        // Clear all antivirus buffs when gameplay ends (silently to avoid destroyed object exceptions)
        ServiceLocator.Get<IStatusEffectManager>()?.ClearAllBuffs(invokeEvent: false);
        Debug.Log("[GameplayManager] Cleared all antivirus buffs silently after gameplay ended");
    }


    private void MarkTutorialComplete()
    {
        var playerData = playerManager.playerService.GetPlayerData();
        if (!playerData.completedTutorial)
        {
            playerData.completedTutorial = true;
        }
        ServiceLocator.Get<GameInitiator>().IntroViewed();
    }
    #endregion

    public void TriggerEndGame() => EndRun(RunEndReason.Defeat);

    private void StartWave()
    {
        if (waveManager.currentWave == null)
            waveManager.StartNextWave();
        else
            waveManager.PauseWave(false);
    }

    public void SetDeadTeam(string teamID, bool isDead)
    {
        if (!deadTeams.ContainsKey(teamID)) return;

        deadTeams[teamID] = isDead;
        OnDeadTeamUpdated?.Invoke();
    }

    public bool IsTeamDead(string teamID) => deadTeams.TryGetValue(teamID, out var isDead) && isDead;

    #region TutorialGamePlay
    private void GenerateTutorialCharacters()
    {
        var teamManager = ServiceLocator.Get<ITeamManager>();
        var characters = ServiceLocator.Get<ICharacterManager>().ownedCharacters;

        teamManager.IncreaseMaxTeam();

        CreateTutorialTeam(teamManager, characters);
        CreateTutorialTeam(teamManager, characters);

        // activeLevel is now set by GameInitiator in dev mode

        Debug.Log("[GameplayManager] Tutorial characters generated");
    }

    private void CreateTutorialTeam(ITeamManager teamManager, List<CharacterData> characters)
    {
        var teamID = teamManager.CreateTeam();
        List<CharacterConfig> possibleConfigs = ServiceLocator.Get<ICharacterManager>().characterTemplates;
        var config = possibleConfigs[UnityEngine.Random.Range(0, possibleConfigs.Count)];

        for (int i = 0; i < 4; i++)
        {
            var character = CharacterFactory.CreateFromShop(config);
            characters.Add(character);
            teamManager.AssignedCharacterToSlot(teamID, i, character);
        }

        teamManager.SetActiveTeam(teamID);
    }
    #endregion

    [ContextMenu("Wave Complete")]
    private void SkipWave()
    {
        EndGameplayInternal();
    }
}
