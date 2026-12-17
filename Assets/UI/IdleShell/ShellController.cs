using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Drives the CTRL-ZED idle shell (UI Toolkit): Start → Hub (Upgrades / Squad / OS / Campaign) →
    /// Run → Results → Hub, all inside one persistent frame. Desktop controls:
    /// 1–4 tabs (or slots on the title), Space deploy / next, S speed, R retreat, U upgrades,
    /// Enter collect, Esc settings, Shift-click buy ×10.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ShellController : MonoBehaviour
    {
        private enum Mode { Start, Hub, Run, Results }

        [Tooltip("Optional MonoBehaviour implementing IShellModelProvider. Empty = StubShellModel.")]
        [SerializeField] private MonoBehaviour modelProvider;

        [Tooltip("Optional. Empty = uses a ShellMusic on this GameObject, if any.")]
        [SerializeField] private ShellMusic music;

        [Tooltip("Optional. Empty = uses a ShellSfx on this GameObject, if any.")]
        [SerializeField] private ShellSfx sfx;

        private IShellModel _model;
        private ShellContext _ctx;
        private VisualElement _root;
        private Mode _mode = Mode.Start;
        private ShellTab _tab = ShellTab.Upgrades;
        private bool _dirty = true;
        private long _shownPower = -1;
        private readonly List<RunFx> _fx = new List<RunFx>();

        // top bar
        private Label _powerValue, _powerDelta, _coinsValue, _drivesValue;
        private VisualElement _powerPlate, _coinsChip, _drivesChip, _topBar;
        // arena
        private ArenaView _arena;
        private VisualElement _arenaEl, _idlePill, _runHud, _runPerks, _speedrun;
        private Label _speedrunClock, _speedrunTarget;
        private double? _speedrunBest;      // best time of the stage being run, read at deploy
        private Label _arenaStatus, _idleRate, _runStage, _breach, _offlineText;
        // strip
        private VisualElement _strip, _stripHub, _stripRun, _stagePath, _waveBar, _osBar;
        private Label _stripSector, _stripStage, _recPower, _riskPill, _waveCaption, _waveValue, _osValue;
        private Button _deploy, _retreat;
        // A cleared stage picked on the strip: the button patrols it instead of deploying. Null = the deploy stage.
        private string _viewStageId;
        private Button[] _speed;
        // side panel
        private VisualElement _sidePanel;
        private Button[] _tabs;
        private VisualElement[] _pages;
        private VisualElement _runPage;
        private UpgradesTabPresenter _upgrades;
        private SquadTabPresenter _squad;
        private OsTabPresenter _os;
        private CampaignTabPresenter _campaign;
        private RunPanelPresenter _runPanel;
        private CommanderPresenter _commander;
        // overlays
        private StartScreenPresenter _start;
        private VisualElement _welcome, _welcomeCard, _results, _resultsCard, _settings, _quickBuyList;
        private Label _offlineCoins, _offlineAway, _offlineCap, _offlineRate;
        private VisualElement _offlineBar;
        private Label _resultsTitle, _resultsSubtitle, _resultsCoins, _resultsDrives, _goalLabel, _goalValue, _settingsNote;
        private Label _resultsTime, _resultsTimeNote, _resultsNewBest;
        private VisualElement _goalBar, _rewardCoins, _rewardDrives, _rewardTime;
        private Button _resultsPrimary, _resultsSecondary, _settingsTitle, _settingsFullscreen;
        private RunResult _lastResult;
        private int _runSpeed = 1;
        // coach
        private VisualElement _coach, _coachBubble, _coachTarget;
        private VisualElement[] _coachBlocks;   // top, bottom, left, right
        private IVisualElementScheduledItem _coachFollow;
        private Label _coachText, _coachStep;
        private Button _coachNext;
        // The coach runs one "tip set" at a time: the hub tour (first game) or a tab's first-visit intro.
        private enum CoachAdvance { Next, Purchase, Deploy }
        private sealed class CoachStep
        {
            public Func<VisualElement> Target;
            public string Text;
            public CoachAdvance Advance;
            public Action Enter;            // optional, e.g. scroll the target into view
        }
        private const string TourId = "tour";
        private string _coachId;            // null when no tips are showing
        private List<CoachStep> _coachSteps;
        private int _coachStepIndex = -1;

        private bool SettingsOpen => !_settings.ClassListContains("hidden");
        private bool WelcomeOpen => !_welcome.ClassListContains("hidden");

        // ================================================================== lifecycle

        /// <summary>Wheel step for every scroll view in the shell (Unity's default, 18 px, feels stuck).</summary>
        public const float WheelStep = 60f;

        internal static void StyleScrollViews(VisualElement root) =>
            root.Query<ScrollView>().ForEach(s => s.mouseWheelScrollSize = WheelStep);

        private void OnEnable()
        {
            _model = (modelProvider as IShellModelProvider)?.CreateModel() ?? new StubShellModel();
            _root = GetComponent<UIDocument>().rootVisualElement;
            if (music == null) music = GetComponent<ShellMusic>();
            if (sfx == null) sfx = GetComponent<ShellSfx>();
            if (sfx != null) sfx.Attach(_root);
            Bind();
            StyleScrollViews(_root);
            _model.Changed += MarkDirty;
            _model.RunEnded += OnRunEnded;
            ShowStart();
        }

        private void OnDisable()
        {
            if (_model != null)
            {
                _model.Changed -= MarkDirty;
                _model.RunEnded -= OnRunEnded;
                if (_model.ActiveSlot >= 0) _model.SaveAndUnload();
            }
            UiTween.KillEverything();
        }

        private void OnApplicationQuit()
        {
            if (_model != null && _model.ActiveSlot >= 0) _model.SaveAndUnload();
        }

        private void MarkDirty() => _dirty = true;

        // ================================================================== binding

        private void Bind()
        {
            Backdrop.Fill(Ui.Q<VisualElement>(_root, "backdrop"), 140);

            _topBar = Ui.Q<VisualElement>(_root, "topBar");
            _powerPlate = Ui.Q<VisualElement>(_root, "powerPlate");
            _powerValue = Ui.Q<Label>(_root, "powerValue");
            _powerDelta = Ui.Q<Label>(_root, "powerDelta");
            _coinsChip = Ui.Q<VisualElement>(_root, "coinsChip");
            _drivesChip = Ui.Q<VisualElement>(_root, "drivesChip");
            _coinsValue = Ui.Q<Label>(_root, "coinsValue");
            _drivesValue = Ui.Q<Label>(_root, "drivesValue");
            Ui.Q<Button>(_root, "settingsButton").clicked += OpenSettings;

            _arenaEl = Ui.Q<VisualElement>(_root, "arena");
            _arena = new ArenaView(Ui.Q<VisualElement>(_root, "arenaLayer"));
            _arenaStatus = Ui.Q<Label>(_root, "arenaStatus");
            _idlePill = Ui.Q<VisualElement>(_root, "idlePill");
            _idleRate = Ui.Q<Label>(_root, "idleRateLabel");
            _offlineText = Ui.Q<Label>(_root, "offlineText");
            _runHud = Ui.Q<VisualElement>(_root, "runHud");
            _runPerks = Ui.Q<VisualElement>(_root, "runPerks");
            _runStage = Ui.Q<Label>(_root, "runStageLabel");
            _speedrun = Ui.Q<VisualElement>(_root, "speedrun");
            _speedrunClock = Ui.Q<Label>(_root, "speedrunClock");
            _speedrunTarget = Ui.Q<Label>(_root, "speedrunTarget");
            _breach = Ui.Q<Label>(_root, "breachLabel");

            _strip = Ui.Q<VisualElement>(_root, "strip");
            _stripHub = Ui.Q<VisualElement>(_root, "stripHub");
            _stripRun = Ui.Q<VisualElement>(_root, "stripRun");
            _stripSector = Ui.Q<Label>(_root, "stripSector");
            _stripStage = Ui.Q<Label>(_root, "stripStage");
            _stagePath = Ui.Q<VisualElement>(_root, "stagePath");
            _recPower = Ui.Q<Label>(_root, "recPower");
            _riskPill = Ui.Q<Label>(_root, "riskPill");
            _deploy = Ui.Q<Button>(_root, "deployButton");
            _deploy.clicked += Deploy;
            _waveCaption = Ui.Q<Label>(_root, "waveCaption");
            _waveBar = Ui.Q<VisualElement>(_root, "waveBar");
            _waveValue = Ui.Q<Label>(_root, "waveValue");
            _osBar = Ui.Q<VisualElement>(_root, "osBar");
            _osValue = Ui.Q<Label>(_root, "osValue");
            _speed = new[] { Ui.Q<Button>(_root, "speed1"), Ui.Q<Button>(_root, "speed2"), Ui.Q<Button>(_root, "speed3") };
            for (int i = 0; i < _speed.Length; i++)
            {
                int s = i + 1;
                _speed[i].clicked += () => SetSpeed(s);
            }
            _retreat = Ui.Q<Button>(_root, "retreatButton");
            _retreat.clicked += Retreat;

            _sidePanel = Ui.Q<VisualElement>(_root, "sidePanel");
            _tabs = new[] { Ui.Q<Button>(_root, "tabUpgrades"), Ui.Q<Button>(_root, "tabSquad"), Ui.Q<Button>(_root, "tabOs"), Ui.Q<Button>(_root, "tabCampaign") };
            _pages = new[] { Ui.Q<VisualElement>(_root, "pageUpgrades"), Ui.Q<VisualElement>(_root, "pageSquad"), Ui.Q<VisualElement>(_root, "pageOs"), Ui.Q<VisualElement>(_root, "pageCampaign") };
            _runPage = Ui.Q<VisualElement>(_root, "pageRun");
            for (int i = 0; i < _tabs.Length; i++)
            {
                ShellTab t = (ShellTab)i;
                _tabs[i].clicked += () => SwitchTab(t);
            }

            VisualElement overlay = Ui.Q<VisualElement>(_root, "overlayLayer");
            _ctx = new ShellContext
            {
                Model = _model,
                Overlay = overlay,
                ToastLayer = Ui.Q<VisualElement>(_root, "toastLayer"),
                Tooltip = IgnorePointer(Ui.Q<VisualElement>(_root, "tooltip")),
                TooltipTitle = Ui.Q<Label>(_root, "tooltipTitle"),
                TooltipPower = Ui.Q<Label>(_root, "tooltipPower"),
                TooltipBody = Ui.Q<Label>(_root, "tooltipBody"),
                PowerPlate = _powerPlate,
                OpenTab = SwitchTab,
                Purchased = OnPurchased,
                Sfx = sfx,
            };

            _upgrades = new UpgradesTabPresenter(_pages[0], _ctx);
            _squad = new SquadTabPresenter(_pages[1], _ctx);
            _os = new OsTabPresenter(_pages[2], _ctx);
            _campaign = new CampaignTabPresenter(_pages[3], _ctx, DeployEndless);
            _runPanel = new RunPanelPresenter(_runPage, _ctx);
            _commander = new CommanderPresenter(_root, _model, _ctx, PlaySfx)
            {
                CanOpen = () => _mode == Mode.Hub && !WelcomeOpen && !SettingsOpen && _coachId == null,
            };

            // Welcome back
            _welcome = Ui.Q<VisualElement>(_root, "welcomeBack");
            _welcomeCard = Ui.Q<VisualElement>(_root, "welcomeCard");
            _offlineCoins = Ui.Q<Label>(_root, "offlineCoins");
            _offlineAway = Ui.Q<Label>(_root, "offlineAway");
            _offlineCap = Ui.Q<Label>(_root, "offlineCap");
            _offlineRate = Ui.Q<Label>(_root, "offlineRate");
            _offlineBar = Ui.Q<VisualElement>(_root, "offlineCapBar");
            Ui.Q<Button>(_root, "collectButton").clicked += CollectOffline;

            // Results
            _results = Ui.Q<VisualElement>(_root, "results");
            _resultsCard = Ui.Q<VisualElement>(_root, "resultsCard");
            _resultsTitle = Ui.Q<Label>(_root, "resultsTitle");
            _resultsSubtitle = Ui.Q<Label>(_root, "resultsSubtitle");
            _rewardCoins = Ui.Q<VisualElement>(_root, "rewardCoins");
            _rewardDrives = Ui.Q<VisualElement>(_root, "rewardDrives");
            _resultsCoins = Ui.Q<Label>(_root, "resultsCoins");
            _resultsDrives = Ui.Q<Label>(_root, "resultsDrives");
            _rewardTime = Ui.Q<VisualElement>(_root, "rewardTime");
            _resultsTime = Ui.Q<Label>(_root, "resultsTime");
            _resultsTimeNote = Ui.Q<Label>(_root, "resultsTimeNote");
            _resultsNewBest = Ui.Q<Label>(_root, "resultsNewBest");
            _goalLabel = Ui.Q<Label>(_root, "goalLabel");
            _goalValue = Ui.Q<Label>(_root, "goalValue");
            _goalBar = Ui.Q<VisualElement>(_root, "goalBar");
            _quickBuyList = Ui.Q<VisualElement>(_root, "quickBuyList");
            _resultsPrimary = Ui.Q<Button>(_root, "resultsPrimary");
            _resultsSecondary = Ui.Q<Button>(_root, "resultsSecondary");
            _resultsPrimary.clicked += ResultsPrimary;
            _resultsSecondary.clicked += ResultsSecondary;

            // Settings
            _settings = Ui.Q<VisualElement>(_root, "settings");
            _settingsNote = Ui.Q<Label>(_root, "settingsNote");
            _settingsTitle = Ui.Q<Button>(_root, "settingsTitle");
            _settingsFullscreen = Ui.Q<Button>(_root, "settingsFullscreen");
            Ui.Q<Button>(_root, "settingsResume").clicked += CloseSettings;
            _settingsFullscreen.clicked += () =>
            {
                Screen.fullScreen = !Screen.fullScreen;
                Ui.SetText(_settingsFullscreen, $"FULLSCREEN: {(!Screen.fullScreen ? "ON" : "OFF")}");
            };
            _settingsTitle.clicked += QuitToTitle;
            Ui.Q<Button>(_root, "settingsQuit").clicked += QuitToDesktop;

            // Coach
            _coach = Ui.Q<VisualElement>(_root, "coach");
            _coachBubble = Ui.Q<VisualElement>(_root, "coachBubble");
            _coachText = Ui.Q<Label>(_root, "coachText");
            _coachStep = Ui.Q<Label>(_root, "coachStep");
            _coachNext = Ui.Q<Button>(_root, "coachNext");
            _coachBlocks = new[]
            {
                Ui.Q<VisualElement>(_root, "coachBlockTop"),
                Ui.Q<VisualElement>(_root, "coachBlockBottom"),
                Ui.Q<VisualElement>(_root, "coachBlockLeft"),
                Ui.Q<VisualElement>(_root, "coachBlockRight"),
            };
            // The blockers swallow clicks; they also hide any open tooltip when the pointer reaches them.
            foreach (VisualElement b in _coachBlocks) b.RegisterCallback<PointerEnterEvent>(_ => _ctx.HideTooltip());
            _coachFollow = _root.schedule.Execute(() => { if (_coachTarget != null) { PlaceCoachBlockers(); } }).Every(100);
            _coachNext.clicked += () => ShowCoachStep(_coachStepIndex + 1);
            Ui.Q<Button>(_root, "coachSkip").clicked += SkipAllTips;

            _start = new StartScreenPresenter(Ui.Q<VisualElement>(_root, "startScreen"), _model, LoadSlot, OpenSettings, QuitToDesktop);
            Ui.FixBadgedButtons(_root);
        }

        // ================================================================== frame

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // Keep keyboard focus off buttons so Space/Enter only act through the hotkeys below
            // (except while the commander name is being typed).
            if (_commander == null || !_commander.IsTyping) _root.focusController?.focusedElement?.Blur();

            HandleHotkeys();
            if (SettingsOpen || _mode == Mode.Start) return;

            _fx.Clear();
            if (_mode == Mode.Hub || _mode == Mode.Results)
            {
                if (_mode == Mode.Hub && !WelcomeOpen) _model.Tick(dt, _fx);
                if (_mode == Mode.Hub)
                {
                    RunView patrol = _model.Patrol;
                    if (patrol != null)
                    {
                        // The squad is defending its patrol stage: a live, looping battle.
                        _arena.UpdateRun(dt, patrol, _model.GetClasses(), _fx);
                        if (sfx != null) sfx.PlayFx(_fx, patrol: true);
                        UpdatePatrolStatus(patrol);
                        foreach (RunFx f in _fx)
                            if (f.Type == RunFx.Kind.PatrolReset) OnPatrolReset(f);
                    }
                    else
                    {
                        _arena.UpdateIdle(dt, _model.GetClasses(), _model.LeaderMode, _model.OsMaxHp);
                        _arena.PlayIdleFx(_fx);
                    }
                }
            }
            else if (_mode == Mode.Run)
            {
                _model.Tick(dt, _fx);   // may end the run → OnRunEnded
                if (_mode == Mode.Run && _model.Run != null)
                {
                    RunView run = _model.Run;
                    _arena.UpdateRun(dt, run, _model.GetClasses(), _fx);
                    if (sfx != null) sfx.PlayFx(_fx, patrol: false);
                    _runPanel.Update(run, _fx);
                    UpdateRunStrip(run);
                }
            }

            if (_dirty)
            {
                _dirty = false;
                Refresh();
            }
        }

        private void HandleHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (SettingsOpen) CloseSettings();
                else if (_commander != null && _commander.HandleEscape()) { }
                else OpenSettings();
                return;
            }
            if (SettingsOpen) return;
            if (_commander != null && _commander.IsOpen) return;   // dialogs over the hub take no hotkeys

            switch (_mode)
            {
                case Mode.Start:
                    for (int i = 0; i < 3; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) LoadSlot(i);
                    break;

                case Mode.Hub when WelcomeOpen:
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)) CollectOffline();
                    break;

                case Mode.Hub when _coachId != null:
                    // Tips showing: only the highlighted action works (Space = DEPLOY on the tour's last step).
                    if (CurrentCoachStep?.Advance == CoachAdvance.Deploy && Input.GetKeyDown(KeyCode.Space)) Deploy();
                    break;

                case Mode.Hub:
                    for (int i = 0; i < 4; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) SwitchTab((ShellTab)i);
                    if (Input.GetKeyDown(KeyCode.Space)) Deploy();
                    break;

                case Mode.Run:
                    if (Input.GetKeyDown(KeyCode.S)) SetSpeed(_model.Run == null ? 1 : _model.Run.Speed % 3 + 1);
                    if (Input.GetKeyDown(KeyCode.R)) Retreat();
                    break;

                case Mode.Results:
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) ResultsPrimary();
                    else if (Input.GetKeyDown(KeyCode.U)) ResultsSecondary();
                    break;
            }
        }

        // ================================================================== start / slots

        private void ShowStart()
        {
            _mode = Mode.Start;
            if (music != null) music.Play(ShellMusic.Track.Title);
            Ui.Show(_welcome, false);
            Ui.Show(_results, false);
            EndCoachSilently();
            _start.Show();
            Ui.FixBadgedButtons(_root);
        }

        private void LoadSlot(int index)
        {
            if (_mode != Mode.Start) return;
            _model.LoadSlot(index);
            _mode = Mode.Hub;
            PlaySfx(ShellSfx.Ui.StartGame);
            if (music != null) music.Play(ShellMusic.Track.Hub);
            _shownPower = -1;
            _coinsValue.userData = null;
            _drivesValue.userData = null;
            _powerValue.userData = null;
            _ctx.SelectedClass = ShipClass.Defender;
            _campaign.ShowSelectedSector();
            ExitRunLayout();
            SwitchTab(ShellTab.Upgrades, animate: false);
            Refresh();
            _start.Hide(null);

            // Intro: panels slide in, then the welcome-back modal or the tutorial.
            UiTween.SlideIn(_sidePanel, 60f, 0.4f);
            UiTween.Pop(_topBar, 0.05f, 0.96f, 0.35f);
            UiTween.Pop(_strip, 0.1f, 0.96f, 0.35f);

            if (_model.PendingOfflineEarnings != null) ShowWelcomeBack(_model.PendingOfflineEarnings);
            else if (_model.IsFirstTime) _root.schedule.Execute(StartTour).StartingIn(450);
        }

        private void QuitToTitle()
        {
            CloseSettings();
            if (_mode == Mode.Start) return;
            _model.SaveAndUnload();
            ExitRunLayout();
            _arena.ClearEnemies();
            ShowStart();
            UiTween.Fade(_start.Root, true, 0.25f);
        }

        private void QuitToDesktop()
        {
            if (_model.ActiveSlot >= 0) _model.SaveAndUnload();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ================================================================== refresh

        private void Refresh()
        {
            if (_mode == Mode.Start || _model.ActiveSlot < 0) return;

            _commander?.RefreshChip();
            UiTween.Count(_coinsValue, _model.Coins, Fmt.Number);
            UiTween.Count(_drivesValue, _model.Drives, Fmt.Number);

            long power = _model.Power;
            if (_shownPower >= 0 && power > _shownPower)
            {
                _powerDelta.text = $"+{Fmt.Number(power - _shownPower)}";
                _powerDelta.AddToClassList("delta-pill--show");
                _powerDelta.schedule.Execute(() => _powerDelta.RemoveFromClassList("delta-pill--show")).StartingIn(1600);
                UiTween.Punch(_powerPlate, 0.06f, 0.3f);
            }
            _shownPower = power;
            UiTween.Count(_powerValue, power, Fmt.Number, 0.6f);
            StageView patrolAt = _model.PatrolStage;
            _idleRate.text = patrolAt != null && _model.IdleCoinsPerMinute > 0
                ? $"+{_model.IdleCoinsPerMinute:0} / min · patrol {patrolAt.Label}"
                : "Clear a stage to start patrolling";

            if (_mode != Mode.Run) RefreshHubStrip();
            RefreshTab(_tab);
            Ui.FixBadgedButtons(_root);
        }

        private void RefreshTab(ShellTab tab)
        {
            if (_model.ActiveSlot < 0) return;   // nothing loaded yet (title screen)
            switch (tab)
            {
                case ShellTab.Upgrades: _upgrades.Refresh(); break;
                case ShellTab.Squad: _squad.Refresh(); break;
                case ShellTab.Os: _os.Refresh(); break;
                case ShellTab.Campaign: _campaign.Refresh(); break;
            }
        }

        private void RefreshHubStrip()
        {
            StageView sel = _model.SelectedStage;
            if (sel == null) return;
            // The whole campaign (1-1 … 1-10) on one track; the model's two halves are not shown.
            var stages = new List<StageView>();
            foreach (SectorView s in _model.GetCampaign()) stages.AddRange(s.Stages);
            if (stages.Count == 0) return;

            // Cleared stages are patrol-only: viewing one turns DEPLOY into PATROL. When everything is
            // cleared the "selected" stage is itself cleared, so it shows as patrol too.
            StageView view = _viewStageId != null ? stages.Find(s => s.Id == _viewStageId && s.Cleared) : null;
            if (view == null) _viewStageId = null;
            if (view == null && sel.Cleared) view = sel;
            StageView shown = view ?? sel;

            if (view != null)
            {
                _stripSector.text = view.BestSeconds is double vb
                    ? $"CLEARED · BEST {Fmt.Clock((float)vb)} · PATROL TO EARN COINS"
                    : "CLEARED · PATROL TO EARN COINS";
                _stripStage.text = $"STAGE {view.Label}";
                _deploy.text = view.IsPatrol ? "PATROLLING" : "PATROL HERE  ›";
            }
            else
            {
                _stripSector.text = sel.BestSeconds is double best
                    ? $"CAMPAIGN · BEST {Fmt.Clock((float)best)} · PAR {Fmt.Clock((float)sel.ParSeconds)}"
                    : $"CAMPAIGN · PAR {Fmt.Clock((float)sel.ParSeconds)}";
                _stripStage.text = $"STAGE {sel.Label}";
                _deploy.text = "DEPLOY  ›";
            }
            _deploy.EnableInClassList("btn--hot", view == null);
            _deploy.EnableInClassList("btn--go", view != null);
            StageView patrolStage = _model.PatrolStage;
            if (patrolStage == null) _arenaStatus.text = "NO PATROL YET · CLEAR A STAGE";

            string sig = $"{shown.Id}|{patrolStage?.Id}|{string.Join(",", stages.ConvertAll(s => s.Cleared ? "c" : s.Unlocked ? "u" : "l"))}";
            if (!Equals(_stagePath.userData, sig))
            {
                _stagePath.userData = sig;
                _stagePath.Clear();
                _stagePath.EnableInClassList("stage-path--long", stages.Count > 6);
                for (int i = 0; i < stages.Count; i++)
                {
                    StageView st = stages[i];
                    if (i > 0)
                    {
                        VisualElement link = Ui.El("path-link");
                        link.EnableInClassList("path-link--done", stages[i - 1].Cleared);
                        _stagePath.Add(link);
                    }
                    Button node = Ui.Btn(st.IsBoss ? "" : (stages.Count > 6 ? st.Label.Substring(st.Label.IndexOf('-') + 1) : st.Label), null, "path-node");
                    if (st.IsBoss) node.Add(Ui.Icon("icon--skull"));
                    bool current = st.Id == shown.Id;
                    node.EnableInClassList("path-node--cleared", st.Cleared && !current);
                    node.EnableInClassList("path-node--current", current);
                    node.EnableInClassList("path-node--boss", st.IsBoss && !current);
                    node.EnableInClassList("path-node--patrol", st.IsPatrol);
                    string id = st.Id;
                    bool unlocked = st.Unlocked;
                    bool cleared = st.Cleared;
                    node.clicked += () =>
                    {
                        if (cleared) { _viewStageId = id; RefreshHubStrip(); }          // patrol-only: show PATROL HERE
                        else if (unlocked) { _viewStageId = null; _model.SelectStage(id); RefreshHubStrip(); }
                        else _ctx.NotEnough(node, "progress: clear the previous stage");
                    };
                    _ctx.AttachTooltip(node, () => ($"STAGE {st.Label}{(st.IsBoss ? " · BOSS" : "")}",
                        $"Rec. Power {Fmt.Number(st.RecommendedPower)} · " + (st.BestSeconds is double b ? $"best {Fmt.Clock((float)b)} / par {Fmt.Clock((float)st.ParSeconds)}" : $"par {Fmt.Clock((float)st.ParSeconds)}"),
                        st.IsPatrol ? "Your squad is patrolling here while idle."
                        : st.Unlocked ? (st.Cleared ? "Cleared. Click, then PATROL HERE to patrol it." : "Next up. Click, then DEPLOY.") : "Locked"));
                    _stagePath.Add(node);
                    if (current) UiTween.Pop(node, 0f, 0.7f, 0.35f);
                }
            }

            long power = _model.Power;
            _recPower.text = Fmt.Number(shown.RecommendedPower);
            float ratio = power / (float)Mathf.Max(1, shown.RecommendedPower);
            _riskPill.text = ratio >= 1f ? "READY" : ratio >= 0.8f ? "RISKY" : "TOO HARD";
            _riskPill.EnableInClassList("pill--lime", ratio >= 1f);
            _riskPill.EnableInClassList("pill--amber", ratio >= 0.8f && ratio < 1f);
            _riskPill.EnableInClassList("pill--red", ratio < 0.8f);
        }

        // ================================================================== tabs

        private void SwitchTab(ShellTab tab) => SwitchTab(tab, animate: true);

        private void SwitchTab(ShellTab tab, bool animate)
        {
            if (_mode == Mode.Run) return;
            _ctx.HideTooltip();
            bool changed = tab != _tab;
            _tab = tab;
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].EnableInClassList("tab--active", i == (int)tab);
                Ui.Show(_pages[i], i == (int)tab);
            }
            Ui.Show(_runPage, false);
            RefreshTab(tab);
            if (animate && changed)
            {
                UiTween.SlideIn(_pages[(int)tab]);
                PlaySfx(ShellSfx.Ui.Tab);
            }
            if (changed) _root.schedule.Execute(() => MaybeStartTabIntro(tab)).StartingIn(animate ? 320 : 60);
        }

        // ================================================================== run

        private void Deploy()
        {
            if (_mode != Mode.Hub || WelcomeOpen || _model.IsRunning) return;
            // Viewing a cleared stage (or everything is cleared): the button moves the patrol there.
            string patrolTarget = _viewStageId ?? (_model.SelectedStage is StageView s && s.Cleared ? s.Id : null);
            if (patrolTarget != null)
            {
                UiTween.Punch(_deploy, 0.1f, 0.25f);
                if (_model.PatrolStage?.Id != patrolTarget) _model.SetPatrolStage(patrolTarget);
                RefreshHubStrip();
                return;
            }
            UiTween.Punch(_deploy, 0.1f, 0.25f);
            PlaySfx(ShellSfx.Ui.Deploy);
            _model.StartRun();
            EnterRunLayout();
            if (_coachId != null) FinishCoach();
        }

        private void DeployEndless()
        {
            if (_mode != Mode.Hub || _model.IsRunning) return;
            _model.StartEndless();
            if (_model.IsRunning)
            {
                PlaySfx(ShellSfx.Ui.Deploy);
                EnterRunLayout();
            }
        }

        private void EnterRunLayout()
        {
            if (!_model.IsRunning) return;
            _commander?.CloseAll();
            _mode = Mode.Run;
            _ctx.HideTooltip();
            RunView run = _model.Run;
            bool bossStage = run.WaveCount > 0 && _model.SelectedStage != null && _model.SelectedStage.IsBoss;
            if (music != null) music.Play(bossStage ? ShellMusic.Track.Boss : ShellMusic.Track.Battle);
            Ui.Show(_stripHub, false);
            Ui.Show(_stripRun, true);
            UiTween.SlideIn(_stripRun, -30f, 0.3f);
            Ui.Show(_idlePill, false);
            Ui.Show(_runHud, true);
            UiTween.Pop(_runHud, 0f, 0.8f, 0.3f);
            _speedrunBest = run.WaveCount > 0 ? _model.SelectedStage?.BestSeconds : null;
            Ui.Show(_speedrun, true);
            UiTween.Pop(_speedrun, 0f, 0.8f, 0.3f);
            BuildRunPerks();
            _arenaEl.AddToClassList("arena--run");
            _arenaStatus.text = run.WaveCount <= 0 ? "ENDLESS · IN BATTLE" : "CAMPAIGN · IN BATTLE";
            _arena.ClearEnemies();   // drop the patrol's enemies
            _arenaStatus.RemoveFromClassList("arena-status--warn");
            foreach (Button t in _tabs)
            {
                t.AddToClassList("tab--disabled");
                t.SetEnabled(false);
            }
            foreach (VisualElement p in _pages) Ui.Show(p, false);
            Ui.Show(_runPage, true);
            UiTween.SlideIn(_runPage);
            _runPanel.Begin(run);
            SetSpeed(_runSpeed);   // keep the speed the player chose last run
            UpdateRunStrip(run);
            UiTween.Fill(_osBar, run.OsMaxHp <= 0 ? 1f : run.OsHp / (float)run.OsMaxHp, instant: true);
        }

        private void ExitRunLayout()
        {
            _arena.ClearEnemies();   // drop the finished run's enemies; the patrol spawns its own
            _patrolStatus = null;
            Ui.Show(_stripHub, true);
            Ui.Show(_stripRun, false);
            Ui.Show(_idlePill, true);
            Ui.Show(_runHud, false);
            Ui.Show(_speedrun, false);
            _arenaEl.RemoveFromClassList("arena--run");
            foreach (Button t in _tabs)
            {
                t.RemoveFromClassList("tab--disabled");
                t.SetEnabled(true);
            }
            Ui.Show(_runPage, false);
            for (int i = 0; i < _pages.Length; i++) Ui.Show(_pages[i], i == (int)_tab);
        }

        private string _patrolStatus;

        private void UpdatePatrolStatus(RunView patrol)
        {
            int os = patrol.OsMaxHp <= 0 ? 100 : Mathf.RoundToInt(100f * patrol.OsHp / patrol.OsMaxHp);
            string text = $"PATROLLING {patrol.StageLabel} · WAVE {patrol.Wave}/{patrol.WaveCount} · OS {os}%";
            if (text == _patrolStatus) return;
            _patrolStatus = text;
            _arenaStatus.text = text;
            _arenaStatus.EnableInClassList("arena-status--warn", os < 35);
        }

        /// <summary>The patrol was overrun. No penalty: it restarts on the same stage.</summary>
        private void OnPatrolReset(RunFx f)
        {
            _arena.ClearEnemies();
            _ctx.Toast($"Patrol overrun at {f.Text}. Regrouping and restarting.");
            UiTween.Shake(_arenaEl, 6f, 0.35f);
            _arenaEl.AddToClassList("patrol-flash");
            _arenaEl.schedule.Execute(() => _arenaEl.RemoveFromClassList("patrol-flash")).StartingIn(450);
        }

        private void SetSpeed(int speed)
        {
            if (_mode != Mode.Run) return;
            _runSpeed = speed;
            _model.SetRunSpeed(speed);
            PlaySfx(ShellSfx.Ui.Speed);
            for (int i = 0; i < _speed.Length; i++)
                _speed[i].EnableInClassList("segmented__item--active", i == speed - 1);
            UiTween.Punch(_speed[speed - 1], 0.12f);
        }

        private void Retreat()
        {
            if (_mode != Mode.Run) return;
            PlaySfx(ShellSfx.Ui.Retreat);
            _model.Retreat();
        }

        private void PlaySfx(ShellSfx.Ui sound)
        {
            if (sfx != null) sfx.Play(sound);
        }

        private void UpdateRunStrip(RunView run)
        {
            bool endless = run.WaveCount <= 0;
            string wave = endless ? $"WAVE {run.Wave}" : $"WAVE {run.Wave}/{run.WaveCount}";
            _waveCaption.text = wave;
            UiTween.Fill(_waveBar, run.WaveProgress01, instant: true);
            _waveValue.text = $"{Mathf.RoundToInt(run.WaveProgress01 * 100f)}%";
            float os01 = run.OsMaxHp <= 0 ? 0f : run.OsHp / (float)run.OsMaxHp;
            UiTween.Fill(_osBar, os01, instant: false, duration: 0.2f);
            _osBar.Q(className: "bar__fill").EnableInClassList("bar__fill--red", os01 < 0.3f);
            _osValue.text = $"{Fmt.Number(run.OsHp)} / {Fmt.Number(run.OsMaxHp)}";
            _runStage.text = endless ? $"ENDLESS · {wave}" : $"STAGE {run.StageLabel} · {wave}";
            UpdateSpeedrun(run, endless);
            _breach.text = $"BREACH IN {Fmt.Clock(run.BreachSeconds)}";
            _breach.EnableInClassList("run-hud__breach--warn", run.BreachSeconds <= 3f);
            for (int i = 0; i < _speed.Length; i++)
                _speed[i].EnableInClassList("segmented__item--active", i == run.Speed - 1);
        }

        // ================================================================== results

        private void OnRunEnded(RunResult result)
        {
            _lastResult = result;
            _mode = Mode.Results;
            if (music != null) music.PlayRunEnd(result.Reason);
            _dirty = true;
            _runPanel.Finish(result);
            if (result.Reason == RunEndReason.Victory)
            {
                UiTween.Fill(_waveBar, 1f, instant: true);
                _waveValue.text = "100%";
            }

            switch (result.Reason)
            {
                case RunEndReason.Victory:
                    SetRibbon("STAGE CLEAR", "ribbon--lime");
                    _resultsSubtitle.text = result.FirstClear
                        ? $"{result.StageLabel} cleared for the first time!" + (result.UnlockedEndless ? "  ENDLESS is now unlocked." : "")
                        : $"{result.StageLabel} cleared again. Coins banked.";
                    if (result.NewBestTime && result.PreviousBestSeconds is double prev)
                        _resultsSubtitle.text += $"  New best time, {Fmt.Clock((float)(prev - result.Seconds))} faster.";
                    if (result.NewPatrolStageLabel != null)
                        _resultsSubtitle.text += $"  Your squad now patrols {result.NewPatrolStageLabel}.";
                    Ui.SetText(_resultsPrimary, "NEXT STAGE  ›");
                    Ui.SetText(_resultsSecondary, "UPGRADES");
                    break;
                case RunEndReason.Defeat:
                    SetRibbon("OS BREACHED", "ribbon--red");
                    long shortBy = result.NextRecommendedPower - result.Power;
                    _resultsSubtitle.text = shortBy > 0
                        ? $"You keep every coin you earned. You are {Fmt.Number(shortBy)} Power short of the recommended Power."
                        : "You keep every coin you earned. Try different squad orders or upgrade the OS.";
                    Ui.SetText(_resultsPrimary, "RETRY");
                    Ui.SetText(_resultsSecondary, "UPGRADE SQUAD");
                    break;
                default:
                    SetRibbon("RETREATED", "ribbon--violet");
                    _resultsSubtitle.text = "You pulled out safely. Coins earned so far are kept.";
                    Ui.SetText(_resultsPrimary, "DEPLOY AGAIN");
                    Ui.SetText(_resultsSecondary, "UPGRADES");
                    break;
            }
            // Commander XP from this payout (first clear, first par, new Endless best).
            if (result.Xp > 0)
                _resultsSubtitle.text += result.LevelUps > 0
                    ? $"  +{Fmt.Number(result.Xp)} XP: commander level up!"
                    : $"  +{Fmt.Number(result.Xp)} commander XP.";
            _resultsCoins.userData = 0L;
            _resultsCoins.text = "+0";
            _resultsDrives.text = $"+{result.Drives}";
            Ui.Show(_rewardDrives, result.Drives > 0 || result.Reason == RunEndReason.Victory);
            // Clear time vs par (campaign stages only; Endless and patrol have no par).
            bool timed = result.ParSeconds > 0;
            Ui.Show(_rewardTime, timed);
            if (timed)
            {
                _resultsTime.text = Fmt.Clock((float)result.Seconds);
                bool won = result.Reason == RunEndReason.Victory;
                _resultsTimeNote.text = won
                    ? (result.Seconds <= result.ParSeconds ? $"under par {Fmt.Clock((float)result.ParSeconds)}" : $"par {Fmt.Clock((float)result.ParSeconds)}")
                    : $"run time · par {Fmt.Clock((float)result.ParSeconds)}";
                _resultsTime.EnableInClassList("reward-tile__value--under", won && result.Seconds <= result.ParSeconds);
                Ui.Show(_resultsNewBest, result.NewBestTime);
                if (result.NewBestTime) UiTween.Pop(_resultsNewBest, 0.6f, 0.4f, 0.35f);
                UiTween.Pop(_rewardTime, 0.45f, 0.6f, 0.35f);
            }
            RefreshResultsGoal();

            UiTween.Fade(_results, true, 0.2f);
            UiTween.Pop(_resultsCard, 0.05f, 0.8f, 0.4f);
            UiTween.Pop(_rewardCoins, 0.25f, 0.6f, 0.35f);
            UiTween.Pop(_rewardDrives, 0.35f, 0.6f, 0.35f);
            _resultsCoins.schedule.Execute(() => UiTween.Count(_resultsCoins, result.Coins, v => $"+{Fmt.Number(v)}", 0.8f)).StartingIn(300);
        }

        private void SetRibbon(string text, string cls)
        {
            _resultsTitle.text = text;
            foreach (string c in new[] { "ribbon--lime", "ribbon--red", "ribbon--violet", "ribbon--cyan" })
                _resultsTitle.EnableInClassList(c, c == cls);
        }

        private void RefreshResultsGoal()
        {
            RunResult r = _lastResult;
            if (r == null) return;
            long power = _model.Power;
            _goalLabel.text = r.Reason == RunEndReason.Victory ? $"NEXT GOAL · STAGE {r.NextStageLabel}" : $"GOAL · STAGE {r.NextStageLabel}";
            _goalValue.text = $"{Fmt.Number(power)} / {Fmt.Number(r.NextRecommendedPower)} Power";
            UiTween.Fill(_goalBar, power / (float)Mathf.Max(1, r.NextRecommendedPower), duration: 0.6f);

            _quickBuyList.Clear();
            int count = r.Reason == RunEndReason.Defeat ? 2 : (power < r.NextRecommendedPower ? 1 : 0);
            if (count == 0) return;
            _quickBuyList.Add(Ui.Text(r.Reason == RunEndReason.Defeat ? "QUICK FIXES" : "BEST BUY", "caption"));
            foreach (BestBuyView b in _model.GetBestBuys(count))
            {
                VisualElement row = Ui.El("card", "quick-buy");
                row.Add(Ui.Icon("ship--" + Fmt.ClassKey(b.Class), "icon--lg"));
                row.Add(Ui.Text($"{b.Label}   +{Fmt.Number(b.PowerGain)} Power", "quick-buy__label"));
                Button buy = Ui.Btn("", null, "btn", "btn--go", "btn--sm", "cost-btn");
                buy.Add(Ui.Icon("icon--coin", "icon--sm"));
                buy.Add(Ui.Text(Fmt.Short(b.Cost), "cost-btn__value"));
                buy.EnableInClassList("btn--off", !b.Affordable);
                BestBuyView captured = b;
                buy.clicked += () =>
                {
                    long before = _model.Power;
                    if (_model.TryUpgradeStat(captured.Class, captured.Stat, BuyAmount.One))
                    {
                        _ctx.AfterPurchase(before);
                        RefreshResultsGoal();
                    }
                    else _ctx.NotEnough(buy, "coins");
                };
                row.Add(buy);
                _quickBuyList.Add(row);
                UiTween.Pop(row, 0.45f, 0.9f, 0.3f);
            }
        }

        private void ResultsPrimary()
        {
            if (_mode != Mode.Results) return;
            bool endless = _lastResult != null && _lastResult.StageLabel.StartsWith("ENDLESS");
            PlaySfx(ShellSfx.Ui.Deploy);
            CloseResults(() =>
            {
                if (endless) _model.StartEndless();
                else _model.StartRun();
                EnterRunLayout();
            });
        }

        private void ResultsSecondary()
        {
            if (_mode != Mode.Results) return;
            CloseResults(() => SwitchTab(ShellTab.Upgrades));
        }

        private void CloseResults(System.Action then)
        {
            _mode = Mode.Hub;
            if (music != null) music.Play(ShellMusic.Track.Hub);
            _arena.ClearEnemies();
            ExitRunLayout();
            _dirty = true;
            UiTween.Fade(_results, false, 0.15f);
            then?.Invoke();
        }

        // ================================================================== welcome back

        private void ShowWelcomeBack(OfflineView offline)
        {
            _offlineCoins.userData = 0L;
            _offlineCoins.text = "+0";
            StageView patrolled = _model.PatrolStage;
            _offlineText.text = patrolled != null
                ? $"Your squad kept patrolling {patrolled.Label} while you were away."
                : "Your squad kept watch while you were away.";
            _offlineAway.text = $"{Fmt.Duration(offline.Away)} away" + (offline.WasCapped ? " (capped)" : "");
            _offlineCap.text = $"cap {offline.Cap.TotalHours:0}h";
            _offlineRate.text = $"Rate: {offline.CoinsPerMinute:0} coins / min";
            UiTween.Fill(_offlineBar, 0f, instant: true);

            UiTween.Fade(_welcome, true, 0.2f);
            UiTween.Pop(_welcomeCard, 0.1f, 0.8f, 0.4f);
            PlaySfx(ShellSfx.Ui.Popup);
            _welcomeCard.schedule.Execute(() =>
            {
                UiTween.Count(_offlineCoins, offline.Coins, v => $"+{Fmt.Number(v)}", 1.0f);
                UiTween.Fill(_offlineBar, (float)(offline.Away.TotalSeconds / offline.Cap.TotalSeconds), duration: 0.9f);
            }).StartingIn(350);
        }

        private void CollectOffline()
        {
            if (!WelcomeOpen) return;
            _model.CollectOfflineEarnings();
            PlaySfx(ShellSfx.Ui.Collect);
            UiTween.Punch(_coinsChip, 0.15f, 0.35f);
            UiTween.Fade(_welcome, false, 0.2f);
            if (_model.IsFirstTime) _root.schedule.Execute(StartTour).StartingIn(300);
        }

        // ================================================================== settings

        private void OpenSettings()
        {
            if (SettingsOpen) return;
            PlaySfx(ShellSfx.Ui.OpenMenu);
            _ctx.HideTooltip();
            _settingsNote.text = _mode == Mode.Run ? "The run is paused while this menu is open." : "Your progress saves after every purchase and run.";
            Ui.Show(_settingsTitle, _mode != Mode.Start);
            Ui.SetText(_settingsFullscreen, $"FULLSCREEN: {(Screen.fullScreen ? "ON" : "OFF")}");
            UiTween.Fade(_settings, true, 0.15f);
            UiTween.Pop(Ui.Q<VisualElement>(_root, "settingsCard"), 0f, 0.85f, 0.3f);
        }

        private void CloseSettings()
        {
            if (!SettingsOpen) return;
            PlaySfx(ShellSfx.Ui.CloseMenu);
            Ui.Show(_settings, false);
        }

        // ================================================================== speed-run timer

        /// <summary>
        /// Big run clock (game time, so speed ×2/×3 counts the same as ×1). Under the clock: the time to
        /// beat. Lime while on record pace (under best, or under par with no best yet), amber once past
        /// best but still under par, red past par.
        /// </summary>
        private void UpdateSpeedrun(RunView run, bool endless)
        {
            float t = run.Seconds;
            _speedrunClock.text = Fmt.ClockTenths(t);
            float par = run.ParSeconds;
            string state;
            if (endless || par <= 0f)
            {
                _speedrunTarget.text = "RUN TIME";
                state = "";
            }
            else
            {
                string best = _speedrunBest is double b ? $"BEST {Fmt.ClockTenths((float)b)}  ·  " : "";
                _speedrunTarget.text = $"{best}PAR {Fmt.Clock(par)}";
                float target = _speedrunBest is double bb ? (float)bb : par;
                state = t <= target ? "speedrun--ahead" : t <= par ? "speedrun--behind" : "speedrun--over";
            }
            _speedrun.EnableInClassList("speedrun--ahead", state == "speedrun--ahead");
            _speedrun.EnableInClassList("speedrun--behind", state == "speedrun--behind");
            _speedrun.EnableInClassList("speedrun--over", state == "speedrun--over");
        }

        // ================================================================== run perk badges

        /// <summary>One status badge per owned perk under the run HUD; hover for its name and effect.</summary>
        private void BuildRunPerks()
        {
            _runPerks.Clear();
            foreach (PerkView perk in _model.GetPerks())
            {
                if (!perk.Unlocked) continue;
                var badge = Ui.El("perk-badge");
                string id = perk.Id ?? "";
                if (id.EndsWith("_bane"))
                {
                    string family = id.Substring(0, id.Length - "_bane".Length);
                    badge.AddToClassList("perk-badge--bane");
                    var img = Ui.El("perk-badge__enemy", "enemy--" + family);
                    img.pickingMode = PickingMode.Ignore;
                    badge.Add(img);
                    badge.Add(Ui.Icon("icon--attack", "perk-badge__corner"));
                }
                else if (id.Contains("coin")) { badge.AddToClassList("perk-badge--coins"); badge.Add(Ui.Icon("icon--coin")); }
                else if (id.Contains("breach")) { badge.AddToClassList("perk-badge--breach"); badge.Add(Ui.Icon("icon--sleep")); }
                else badge.Add(Ui.Icon("icon--power"));
                PerkView p = perk;
                _ctx.AttachTooltip(badge, () => (p.Name.ToUpperInvariant(), "Perk active", p.Description));
                _runPerks.Add(badge);
            }
            Ui.Show(_runPerks, _runPerks.childCount > 0);
        }

        // ================================================================== purchases & coach

        private void OnPurchased(long powerGain)
        {
            if (CurrentCoachStep?.Advance == CoachAdvance.Purchase) ShowCoachStep(_coachStepIndex + 1);
        }

        private CoachStep CurrentCoachStep =>
            _coachSteps != null && _coachStepIndex >= 0 && _coachStepIndex < _coachSteps.Count ? _coachSteps[_coachStepIndex] : null;

        /// <summary>First game: a guided tour of the hub, ending on DEPLOY. Then the player is on their own.</summary>
        private void StartTour()
        {
            if (_mode != Mode.Hub || !_model.IsFirstTime || WelcomeOpen) return;
            SwitchTab(ShellTab.Upgrades, animate: false);
            StartCoach(TourId, new List<CoachStep>
            {
                new CoachStep
                {
                    Target = () => _arenaEl,
                    Text = "Welcome, Commander! This is the battlefield. Your squad defends the OS core in the middle. " +
                           "Once you clear a stage they keep patrolling it here, earning coins even while you're idle.",
                },
                new CoachStep
                {
                    Target = () => _pages[0],
                    Text = "This is UPGRADES. Pick a ship at the top, then spend coins on its stats. Upgrades are how you get stronger.",
                },
                new CoachStep
                {
                    Target = () => _upgrades.AttackRow,
                    Text = "Buy an ATTACK upgrade now: more damage per shot.",
                    Advance = CoachAdvance.Purchase,
                },
                new CoachStep
                {
                    Target = () => Ui.Q<VisualElement>(_root, "powerPlate"),
                    Text = "This is your Squad Power, your combat power. Every upgrade raises it.",
                },
                new CoachStep
                {
                    Target = () => _recPower.parent,
                    Text = "Each stage has a recommended Power. Reach it before you deploy, or the OS may fall. " +
                           "Coins you earn are kept even if you lose.",
                },
                new CoachStep
                {
                    Target = () => _deploy,
                    Text = "Press DEPLOY (or Space) to fight this stage and progress. From here you're in command: " +
                           "each tab explains itself the first time you open it.",
                    Advance = CoachAdvance.Deploy,
                },
            });
        }

        /// <summary>First visit to a tab (after the tour): what the tab is for, one or two tips.</summary>
        private void MaybeStartTabIntro(ShellTab tab)
        {
            if (_mode != Mode.Hub || _tab != tab || _coachId != null || WelcomeOpen || SettingsOpen || _model.IsFirstTime) return;
            string id = "tab." + tab.ToString().ToLowerInvariant();
            if (_model.IsIntroSeen(id)) return;

            var steps = new List<CoachStep>();
            switch (tab)
            {
                case ShellTab.Squad:
                    steps.Add(new CoachStep
                    {
                        Target = () => Ui.Q<VisualElement>(_root, "squadGrid"),
                        Text = "SQUAD: one ship per class. Unlock new ships with Drives (from first clears and bosses). " +
                               "MAKE LEADER picks who leads the formation.",
                    });
                    steps.Add(new CoachStep
                    {
                        Target = () => Ui.Q<VisualElement>(_root, "ordersWell"),
                        Enter = () => Ui.Q<ScrollView>(_root, "squadScroll").ScrollTo(Ui.Q<VisualElement>(_root, "ordersWell")),
                        Text = "SQUAD ORDERS: stance sets how far each ship ranges from the OS; target picks who it shoots first. " +
                               "You can change them mid-battle too.",
                    });
                    break;
                case ShellTab.Os:
                    steps.Add(new CoachStep
                    {
                        Target = () => Ui.Q<VisualElement>(_root, "osStatList"),
                        Text = "OS: your core. MAX HP lets it take more hits, HP REGEN heals it during runs. " +
                               "If it reaches 0 the run is lost, but you keep the coins.",
                    });
                    steps.Add(new CoachStep
                    {
                        Target = () => Ui.Q<VisualElement>(_root, "perkScroll"),
                        Text = "PERKS: permanent bonuses bought with Drives: more coins, slower breaches, extra damage against one enemy type.",
                    });
                    break;
                case ShellTab.Campaign:
                    steps.Add(new CoachStep
                    {
                        Target = () => Ui.Q<VisualElement>(_root, "stageScroll"),
                        Text = "CAMPAIGN: 10 stages, with bosses at 1-5 and 1-10. Click a stage to choose what DEPLOY plays. " +
                               "Each row shows your best time against par.",
                    });
                    steps.Add(new CoachStep
                    {
                        Target = () => Ui.Q<VisualElement>(_root, "endlessCard"),
                        Text = "PATROL a cleared stage to fight it on a loop in the hub for idle coins. Clear 1-10 to unlock ENDLESS.",
                    });
                    break;
                default:
                    _model.MarkIntroSeen(id);   // UPGRADES is covered by the tour
                    return;
            }
            StartCoach(id, steps);
        }

        private void StartCoach(string id, List<CoachStep> steps)
        {
            EndCoachSilently();
            _coachId = id;
            _coachSteps = steps;
            ShowCoachStep(0);
        }

        private void ShowCoachStep(int index)
        {
            if (_coachSteps == null) return;
            if (index >= _coachSteps.Count)
            {
                FinishCoach();
                return;
            }
            ClearCoachTarget();
            _coachStepIndex = index;
            CoachStep step = _coachSteps[index];
            step.Enter?.Invoke();
            Ui.Show(_coach, true);
            _coachStep.text = $"{index + 1} / {_coachSteps.Count}";

            string text = step.Text;
            bool showNext = step.Advance == CoachAdvance.Next;
            if (step.Advance == CoachAdvance.Purchase)
            {
                // With no coins for it (a fresh save with 0 coins), the tip just moves on.
                bool affordable = false;
                foreach (StatView s in _model.GetStats(_ctx.SelectedClass, BuyAmount.One))
                    if (s.Stat == CtrlZed.Logic.Economy.Stat.Attack) affordable = s.Affordable;
                if (!affordable)
                {
                    showNext = true;
                    text = "ATTACK (more damage per shot) is a good first buy once you have coins. Clear stages to earn them.";
                }
            }
            _coachText.text = text;
            Ui.Show(_coachNext, showNext);
            Ui.SetText(_coachNext, index == _coachSteps.Count - 1 ? "GOT IT" : "NEXT  ›");

            _coachTarget = step.Target();
            _coachTarget.AddToClassList("coach-target");
            UiTween.Pulse(_coachTarget, 0.03f, 1.0f);
            _ctx.HideTooltip();
            PlaceCoachBlockers();
            _root.schedule.Execute(() => { PlaceCoachBubble(); PlaceCoachBlockers(); }).StartingIn(30);
            UiTween.Pop(_coachBubble, 0f, 0.85f, 0.35f);
        }

        /// <summary>Puts the bubble beside its target: left of side-panel targets, above the strip, below the top bar, else right.</summary>
        private void PlaceCoachBubble()
        {
            if (_coachTarget == null) return;
            VisualElement overlay = _coach;
            float W = overlay.resolvedStyle.width, H = overlay.resolvedStyle.height;
            Rect r = _coachTarget.worldBound;
            Vector2 tl = overlay.WorldToLocal(new Vector2(r.xMin, r.yMin));
            Vector2 br = overlay.WorldToLocal(new Vector2(r.xMax, r.yMax));
            Vector2 c = (tl + br) * 0.5f;
            float w = 360f;
            float h = Mathf.Max(120f, _coachBubble.resolvedStyle.height);
            float x, y;
            if (c.x > W * 0.6f)
            {
                x = tl.x - w - 24f;                                 // side panel: to its left
                y = tl.y;
            }
            else if (c.y > H * 0.7f)
            {
                x = br.x - w;                                       // bottom strip: above
                y = tl.y - h - 24f;
            }
            else if (br.y < H * 0.2f)
            {
                x = c.x - w * 0.5f;                                 // top bar: below
                y = br.y + 20f;
            }
            else
            {
                x = br.x + 24f;                                     // arena: to the right
                y = tl.y + 24f;
            }
            _coachBubble.style.left = Mathf.Clamp(x, 16f, W - w - 16f);
            _coachBubble.style.top = Mathf.Clamp(y, 16f, H - h - 16f);
        }

        /// <summary>
        /// Lays the four spotlight panels around the coach target, leaving a hole over it, so the
        /// rest of the screen can't be clicked or hovered during onboarding.
        /// </summary>
        private void PlaceCoachBlockers()
        {
            if (_coachTarget == null || _coachBlocks == null) return;
            VisualElement coach = _coach;
            float W = coach.resolvedStyle.width, H = coach.resolvedStyle.height;
            if (float.IsNaN(W) || W <= 0f) return;
            Rect r = _coachTarget.worldBound;
            const float pad = 6f;
            Vector2 tl = coach.WorldToLocal(new Vector2(r.xMin - pad, r.yMin - pad));
            Vector2 br = coach.WorldToLocal(new Vector2(r.xMax + pad, r.yMax + pad));
            float x0 = Mathf.Clamp(tl.x, 0f, W), y0 = Mathf.Clamp(tl.y, 0f, H);
            float x1 = Mathf.Clamp(br.x, 0f, W), y1 = Mathf.Clamp(br.y, 0f, H);
            SetBlock(_coachBlocks[0], 0f, 0f, W, y0);              // top
            SetBlock(_coachBlocks[1], 0f, y1, W, H - y1);          // bottom
            SetBlock(_coachBlocks[2], 0f, y0, x0, y1 - y0);        // left
            SetBlock(_coachBlocks[3], x1, y0, W - x1, y1 - y0);    // right
        }

        private static void SetBlock(VisualElement b, float x, float y, float w, float h)
        {
            b.style.left = x;
            b.style.top = y;
            b.style.width = Mathf.Max(0f, w);
            b.style.height = Mathf.Max(0f, h);
        }

        /// <summary>Makes an element and everything inside it ignore the pointer (for overlays like the tooltip).</summary>
        private static VisualElement IgnorePointer(VisualElement e)
        {
            e.Query<VisualElement>().ForEach(x => x.pickingMode = PickingMode.Ignore);
            return e;
        }

        private void ClearCoachTarget()
        {
            if (_coachTarget == null) return;
            _coachTarget.RemoveFromClassList("coach-target");
            UiTween.KillAll(_coachTarget);
            _coachTarget.style.scale = StyleKeyword.Null;
            _coachTarget = null;
        }

        /// <summary>The current tip set is done: the tour completes the tutorial, a tab intro is marked seen.</summary>
        private void FinishCoach()
        {
            if (_coachId == TourId)
            {
                _model.CompleteTutorial();
                _model.MarkIntroSeen("tab.upgrades");
            }
            else if (_coachId != null) _model.MarkIntroSeen(_coachId);
            EndCoachSilently();
        }

        /// <summary>"Skip tips": ends the tour and turns off every tab intro too.</summary>
        private void SkipAllTips()
        {
            _model.CompleteTutorial();
            foreach (ShellTab t in new[] { ShellTab.Upgrades, ShellTab.Squad, ShellTab.Os, ShellTab.Campaign })
                _model.MarkIntroSeen("tab." + t.ToString().ToLowerInvariant());
            EndCoachSilently();
        }

        private void EndCoachSilently()
        {
            ClearCoachTarget();
            _coachStepIndex = -1;
            _coachId = null;
            _coachSteps = null;
            Ui.Show(_coach, false);
        }
    }
}
