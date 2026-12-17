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

        private IShellModel _model;
        private ShellContext _ctx;
        private VisualElement _root;
        private Mode _mode = Mode.Start;
        private ShellTab _tab = ShellTab.Upgrades;
        private bool _dirty = true;
        private long _shownPower = -1;
        private readonly List<RunFx> _fx = new List<RunFx>();

        // top bar
        private Label _slotLabel, _powerValue, _powerDelta, _coinsValue, _drivesValue;
        private VisualElement _powerPlate, _coinsChip, _drivesChip, _topBar;
        // arena
        private ArenaView _arena;
        private VisualElement _arenaEl, _idlePill, _runHud;
        private Label _arenaStatus, _idleRate, _runStage, _breach, _offlineText;
        // strip
        private VisualElement _strip, _stripHub, _stripRun, _stagePath, _waveBar, _osBar;
        private Label _stripSector, _stripStage, _recPower, _riskPill, _waveCaption, _waveValue, _osValue;
        private Button _deploy, _retreat;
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
        private int _coachStepIndex = -1;

        private bool SettingsOpen => !_settings.ClassListContains("hidden");
        private bool WelcomeOpen => !_welcome.ClassListContains("hidden");

        // ================================================================== lifecycle

        private void OnEnable()
        {
            _model = (modelProvider as IShellModelProvider)?.CreateModel() ?? new StubShellModel();
            _root = GetComponent<UIDocument>().rootVisualElement;
            Bind();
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
            _slotLabel = Ui.Q<Label>(_root, "slotLabel");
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
            _runStage = Ui.Q<Label>(_root, "runStageLabel");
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
            _retreat.clicked += () => { if (_mode == Mode.Run) _model.Retreat(); };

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
            };

            _upgrades = new UpgradesTabPresenter(_pages[0], _ctx);
            _squad = new SquadTabPresenter(_pages[1], _ctx);
            _os = new OsTabPresenter(_pages[2], _ctx);
            _campaign = new CampaignTabPresenter(_pages[3], _ctx, DeployEndless);
            _runPanel = new RunPanelPresenter(_runPage, _ctx);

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
            _coachNext.clicked += () => { if (_coachStepIndex == 1) SetCoachStep(2); };
            Ui.Q<Button>(_root, "coachSkip").clicked += EndCoach;

            _start = new StartScreenPresenter(Ui.Q<VisualElement>(_root, "startScreen"), _model, LoadSlot, OpenSettings, QuitToDesktop);
            Ui.FixBadgedButtons(_root);
        }

        // ================================================================== frame

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // Keep keyboard focus off buttons so Space/Enter only act through the hotkeys below.
            _root.focusController?.focusedElement?.Blur();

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
                else OpenSettings();
                return;
            }
            if (SettingsOpen) return;

            switch (_mode)
            {
                case Mode.Start:
                    for (int i = 0; i < 3; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) LoadSlot(i);
                    break;

                case Mode.Hub when WelcomeOpen:
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)) CollectOffline();
                    break;

                case Mode.Hub when _coachStepIndex >= 0:
                    // Onboarding: only the highlighted action works (Space = DEPLOY on the last step).
                    if (_coachStepIndex == 2 && Input.GetKeyDown(KeyCode.Space)) Deploy();
                    break;

                case Mode.Hub:
                    for (int i = 0; i < 4; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) SwitchTab((ShellTab)i);
                    if (Input.GetKeyDown(KeyCode.Space)) Deploy();
                    break;

                case Mode.Run:
                    if (Input.GetKeyDown(KeyCode.S)) SetSpeed(_model.Run == null ? 1 : _model.Run.Speed % 3 + 1);
                    if (Input.GetKeyDown(KeyCode.R)) _model.Retreat();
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
            else if (_model.IsFirstTime) _root.schedule.Execute(() => SetCoachStep(0)).StartingIn(450);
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

            _slotLabel.text = $"SLOT {_model.ActiveSlot + 1}";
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

            _stripSector.text = sel.BestSeconds is double best
                ? $"CAMPAIGN · BEST {Fmt.Clock((float)best)} · PAR {Fmt.Clock((float)sel.ParSeconds)}"
                : $"CAMPAIGN · PAR {Fmt.Clock((float)sel.ParSeconds)}";
            _stripStage.text = $"STAGE {sel.Label}";
            StageView patrolStage = _model.PatrolStage;
            if (patrolStage == null) _arenaStatus.text = "NO PATROL YET · CLEAR A STAGE";

            string sig = $"{sel.Id}|{patrolStage?.Id}|{string.Join(",", stages.ConvertAll(s => s.Cleared ? "c" : s.Unlocked ? "u" : "l"))}";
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
                    node.EnableInClassList("path-node--cleared", st.Cleared && !st.IsSelected);
                    node.EnableInClassList("path-node--current", st.IsSelected);
                    node.EnableInClassList("path-node--boss", st.IsBoss && !st.IsSelected);
                    node.EnableInClassList("path-node--patrol", st.IsPatrol);
                    string id = st.Id;
                    bool unlocked = st.Unlocked;
                    node.clicked += () =>
                    {
                        if (unlocked) _model.SelectStage(id);
                        else _ctx.NotEnough(node, "progress: clear the previous stage");
                    };
                    _ctx.AttachTooltip(node, () => ($"STAGE {st.Label}{(st.IsBoss ? " · BOSS" : "")}",
                        $"Rec. Power {Fmt.Number(st.RecommendedPower)} · " + (st.BestSeconds is double b ? $"best {Fmt.Clock((float)b)} / par {Fmt.Clock((float)st.ParSeconds)}" : $"par {Fmt.Clock((float)st.ParSeconds)}"),
                        st.IsPatrol ? "Your squad is patrolling here while idle."
                        : st.Unlocked ? (st.Cleared ? "Cleared. Patrol it from the Campaign tab, or replay it." : "Next up. Click to select.") : "Locked"));
                    _stagePath.Add(node);
                    if (st.IsSelected) UiTween.Pop(node, 0f, 0.7f, 0.35f);
                }
            }

            long power = _model.Power;
            _recPower.text = Fmt.Number(sel.RecommendedPower);
            float ratio = power / (float)Mathf.Max(1, sel.RecommendedPower);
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
            if (animate && changed) UiTween.SlideIn(_pages[(int)tab]);
        }

        // ================================================================== run

        private void Deploy()
        {
            if (_mode != Mode.Hub || WelcomeOpen || _model.IsRunning) return;
            UiTween.Punch(_deploy, 0.1f, 0.25f);
            _model.StartRun();
            EnterRunLayout();
            if (_coachStepIndex >= 0) EndCoach();
        }

        private void DeployEndless()
        {
            if (_mode != Mode.Hub || _model.IsRunning) return;
            _model.StartEndless();
            if (_model.IsRunning) EnterRunLayout();
        }

        private void EnterRunLayout()
        {
            if (!_model.IsRunning) return;
            _mode = Mode.Run;
            _ctx.HideTooltip();
            RunView run = _model.Run;
            Ui.Show(_stripHub, false);
            Ui.Show(_stripRun, true);
            UiTween.SlideIn(_stripRun, -30f, 0.3f);
            Ui.Show(_idlePill, false);
            Ui.Show(_runHud, true);
            UiTween.Pop(_runHud, 0f, 0.8f, 0.3f);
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
            for (int i = 0; i < _speed.Length; i++)
                _speed[i].EnableInClassList("segmented__item--active", i == speed - 1);
            UiTween.Punch(_speed[speed - 1], 0.12f);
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
            string clock = Fmt.Clock(run.Seconds) + (run.ParSeconds > 0 ? $" / PAR {Fmt.Clock(run.ParSeconds)}" : "");
            _runStage.text = endless ? $"ENDLESS · {wave} · {clock}" : $"STAGE {run.StageLabel} · {wave} · {clock}";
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
            UiTween.Punch(_coinsChip, 0.15f, 0.35f);
            UiTween.Fade(_welcome, false, 0.2f);
            if (_model.IsFirstTime) _root.schedule.Execute(() => SetCoachStep(0)).StartingIn(300);
        }

        // ================================================================== settings

        private void OpenSettings()
        {
            if (SettingsOpen) return;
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
            Ui.Show(_settings, false);
        }

        // ================================================================== purchases & coach

        private void OnPurchased(long powerGain)
        {
            if (_coachStepIndex == 0) SetCoachStep(1);
        }

        private void SetCoachStep(int step)
        {
            if (_mode != Mode.Hub || !_model.IsFirstTime) return;
            if (step == 0) SwitchTab(ShellTab.Upgrades, animate: false);
            ClearCoachTarget();
            _coachStepIndex = step;
            Ui.Show(_coach, true);
            _coachStep.text = $"{step + 1} / 3";
            Ui.Show(_coachNext, step == 1);

            switch (step)
            {
                case 0:
                    _coachText.text = "Welcome, Commander! The squad fights on its own. Your job is to make it stronger. Buy an ATTACK upgrade.";
                    _coachTarget = _upgrades.AttackRow;
                    break;
                case 1:
                    _coachText.text = "Each stage has a recommended Power. Match it and the squad should win. Your Power is shown at the top.";
                    _coachTarget = _recPower.parent;
                    break;
                default:
                    _coachText.text = "Press DEPLOY (or Space). The battle plays itself. Coins you earn are kept even if the OS falls.";
                    _coachTarget = _deploy;
                    break;
            }
            _coachTarget.AddToClassList("coach-target");
            UiTween.Pulse(_coachTarget, 0.03f, 1.0f);
            _ctx.HideTooltip();
            PlaceCoachBlockers();
            _root.schedule.Execute(() => { PlaceCoachBubble(); PlaceCoachBlockers(); }).StartingIn(30);
            UiTween.Pop(_coachBubble, 0f, 0.85f, 0.35f);
        }

        private void PlaceCoachBubble()
        {
            if (_coachTarget == null) return;
            VisualElement overlay = _coach.parent;
            Rect r = _coachTarget.worldBound;
            Vector2 tl = overlay.WorldToLocal(new Vector2(r.xMin, r.yMin));
            Vector2 br = overlay.WorldToLocal(new Vector2(r.xMax, r.yMax));
            float w = 360f;
            float h = Mathf.Max(120f, _coachBubble.resolvedStyle.height);
            float x, y;
            if (_coachStepIndex == 0)
            {
                x = tl.x - w - 24f;                 // to the left of the side panel row
                y = tl.y - 10f;
            }
            else
            {
                x = Mathf.Min(br.x - w, overlay.resolvedStyle.width - w - 16f);
                y = tl.y - h - 24f;                 // above the strip
            }
            _coachBubble.style.left = Mathf.Max(16f, x);
            _coachBubble.style.top = Mathf.Max(16f, y);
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

        private void EndCoach()
        {
            _model.CompleteTutorial();
            EndCoachSilently();
        }

        private void EndCoachSilently()
        {
            ClearCoachTarget();
            _coachStepIndex = -1;
            Ui.Show(_coach, false);
        }
    }
}
