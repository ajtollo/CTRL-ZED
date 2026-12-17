using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Idle;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using CtrlZed.UI.IdleShell;
using UnityEngine;
using ShellRunEnd = CtrlZed.UI.IdleShell.RunEndReason;

/// <summary>
/// The idle shell running on the real game instead of <see cref="StubShellModel"/>.
///  - Saves and every meta value come from <see cref="ProfileService"/> / <see cref="Profile"/>
///    (shell slots 0..2 are the game's slots 1..3): coins, Drives, upgrades, OS, perks, squad, orders,
///    campaign, best times, offline earnings, onboarding flags.
///  - Battles run inside the shell (the same battle as the stand-in, built from the profile's stats,
///    orders and perks). A finished run is paid out with <see cref="Profile.ApplyRun"/>.
///  - Hub patrol also runs in the shell, on Profile.PatrolStageId (the player's pick, else the furthest
///    cleared stage).
///  - Not in the game yet, so empty / zero here: skill upgrades, leader movement mode.
/// </summary>
public sealed class GameShellModel : IShellModel, IRunSimHost
{
    private const int SlotCount = ProfileService.SlotCount;
    private static readonly Stat[] Stats = { Stat.Attack, Stat.Health, Stat.Defense, Stat.FireRate };

    public event Action Changed;
    public event Action<RunResult> RunEnded;
    public event Action<int> LevelUp;
    public event Action<string> AchievementUnlocked;
    private Profile _hooked;   // the profile whose level / achievement events are forwarded

    // Before the save had a patrol stage the shell kept it here; read once on load and moved into the save.
    private const string LegacyPatrolKey = "CtrlZed.IdleShell.Game.PatrolStage.Slot";

    private int _slot = -1;
    private StubRunSimulation _run;
    private StubRunSimulation _patrol;
    // Patrol pays the same kill coins as a deploy on that stage. The hub's "+N / min" shows the
    // patrol's measured rate over the last minute (Unity time, so it pauses with the game).
    private const float PatrolRateWindow = 60f;
    private readonly Queue<(float time, long coins)> _patrolIncome = new Queue<(float, long)>();
    private float _patrolTime;

    private static ProfileService Service => ProfileService.Instance;
    private Profile P => _slot >= 0 ? Service.Profile : null;

    // ------------------------------------------------------------------ slots

    public int ActiveSlot => _slot;
    public DateTime? LastSavedUtc =>
        _slot >= 0 && P != null && P.Data.lastSaveUtcTicks > 0 ? new DateTime(P.Data.lastSaveUtcTicks, DateTimeKind.Utc) : (DateTime?)null;

    public IReadOnlyList<SaveSlotView> GetSaveSlots()
    {
        var list = new List<SaveSlotView>(SlotCount);
        for (int i = 0; i < SlotCount; i++)
        {
            SaveDataV2 data = Service.PeekSlot(i + 1);
            if (data == null)
            {
                list.Add(new SaveSlotView { Index = i, IsEmpty = true, StageLabel = "NEW GAME", LastPlayed = "Empty slot" });
                continue;
            }
            var rules = new CampaignRules(Service.Catalog.Campaign, data.clearedStageIds);
            StageInfo next = rules.GetNextStage();
            list.Add(new SaveSlotView
            {
                Index = i,
                IsEmpty = false,
                StageLabel = next != null ? $"CAMPAIGN · {next.Id}" : "CAMPAIGN CLEARED",
                Power = Profile.ComputePower(Service.Catalog, data),
                LastPlayed = StubShellModel.Ago(data.LastSaveUtc()),
            });
        }
        return list;
    }

    public void LoadSlot(int index)
    {
        if (index < 0 || index >= SlotCount) throw new ArgumentOutOfRangeException(nameof(index));
        Service.Changed -= OnProfileChanged;
        // Coming back from a battle the slot is still loaded: keep it (reloading would re-read the file).
        if (Service.ActiveSlot != index + 1 || !Service.IsLoaded) Service.LoadSlot(index + 1);
        _slot = index;
        _run = null;
        _patrol = null;
        ResetPatrolRate();
        MigrateLegacyPatrol();
        Service.Changed += OnProfileChanged;
        HookProfile(Service.Profile);
        Changed?.Invoke();
    }

    private void HookProfile(Profile p)
    {
        if (_hooked != null)
        {
            _hooked.LevelUp -= OnLevelUp;
            _hooked.AchievementUnlocked -= OnAchievementUnlocked;
        }
        _hooked = p;
        if (p == null) return;
        p.LevelUp += OnLevelUp;
        p.AchievementUnlocked += OnAchievementUnlocked;
    }

    private void OnLevelUp(int level) => LevelUp?.Invoke(level);
    private void OnAchievementUnlocked(AchievementDef def) => AchievementUnlocked?.Invoke(def.Name);

    /// <summary>Saves and leaves the slot. The profile stays loaded in ProfileService: a battle may need it.</summary>
    public void SaveAndUnload()
    {
        if (_slot < 0) return;
        if (_run != null) FinishRun(ShellRunEnd.Retreat, notify: false);
        _patrol = null;
        Service.Save();
        Service.Changed -= OnProfileChanged;
        HookProfile(null);
        _slot = -1;
    }

    public bool IsFirstTime => P != null && P.IsFirstTime;
    public void CompleteTutorial() => P?.CompleteTutorial();
    public bool IsIntroSeen(string introId) => P != null && P.HasSeenIntro(introId);
    public void MarkIntroSeen(string introId) => P?.MarkIntroSeen(introId);

    public OfflineView PendingOfflineEarnings
    {
        get
        {
            Profile p = P;
            if (p?.PendingOffline is not OfflineEarningsResult r) return null;
            return new OfflineView
            {
                Coins = r.Coins,
                Away = r.AwayTime,
                Cap = p.OfflineCap,           // grows by 1 h per commander rank
                CoinsPerMinute = r.CoinsPerMinute,
                WasCapped = r.WasCapped,
            };
        }
    }

    public void CollectOfflineEarnings() => P?.CollectOfflineEarnings();

    // ------------------------------------------------------------------ wallet / power

    public long Coins => P?.Coins ?? 0;
    public long Drives => P?.Drives ?? 0;
    public long Power => P?.Power ?? 0;
    /// <summary>Coins per minute the patrol is earning (measured over the last minute of patrol).</summary>
    public double IdleCoinsPerMinute
    {
        get
        {
            if (PatrolStageInfo() == null) return 0;
            float window = Mathf.Min(_patrolTime, PatrolRateWindow);
            if (window < 5f) return 0; // not enough patrol yet to show a rate
            long sum = 0;
            foreach (var entry in _patrolIncome) sum += entry.coins;
            return sum / (double)window * 60.0;
        }
    }

    private void ResetPatrolRate()
    {
        _patrolIncome.Clear();
        _patrolTime = 0f;
    }

    // ------------------------------------------------------------------ squad & upgrades

    private static string Id(ShipClass c) => StubCatalog.Get(c).Id;
    private static int Amount(BuyAmount a) => a == BuyAmount.Max ? Profile.BuyMax : (int)a;

    public IReadOnlyList<ClassView> GetClasses()
    {
        var list = new List<ClassView>(4);
        foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
        {
            Profile p = P;
            int cost = p?.UnlockCost(def.Id) ?? def.UnlockDrives;
            list.Add(new ClassView
            {
                Class = def.Class,
                Name = Service.Catalog.GetClass(def.Id)?.Name.ToUpperInvariant() ?? def.Name,
                Role = def.Role,
                Unlocked = p != null && p.IsUnlocked(def.Id),
                IsLeader = p != null && p.Leader == def.Id,
                UnlockCostDrives = cost,
                CanAffordUnlock = p != null && cost > 0 && p.Drives >= cost,
                SkillNames = def.Skills,
                Stance = p?.GetStance(def.Id) ?? ShipTactics.DefaultOrders(def.Id).stance,
                Priority = p?.GetPriority(def.Id) ?? ShipTactics.DefaultOrders(def.Id).priority,
            });
        }
        return list;
    }

    public IReadOnlyList<StatView> GetStats(ShipClass shipClass, BuyAmount amount)
    {
        var list = new List<StatView>(4);
        Profile p = P;
        if (p == null) return list;
        string id = Id(shipClass);
        bool unlocked = p.IsUnlocked(id);
        foreach (Stat stat in Stats)
        {
            var q = p.QuoteUpgrade(id, stat, Amount(amount));
            list.Add(new StatView
            {
                Stat = stat,
                Name = StubShellModel.StatName(stat),
                Level = p.GetLevel(id, stat),
                Current = StubShellModel.FormatStat(stat, q.CurrentValue),
                Next = StubShellModel.FormatStat(stat, q.NewValue),
                Count = q.Levels,
                Cost = q.Cost,
                Affordable = unlocked && q.Affordable,
                PowerGain = q.PowerGain,
                Effect = StubShellModel.StatEffect(stat, q.NewValue - q.CurrentValue),
            });
        }
        return list;
    }

    /// <summary>Skill upgrades don't exist in the game yet: names and rules only, nothing to buy.</summary>
    public IReadOnlyList<SkillView> GetSkills(ShipClass shipClass)
    {
        StubCatalog.ClassDef def = StubCatalog.Get(shipClass);
        var list = new List<SkillView>(def.Skills.Length);
        for (int i = 0; i < def.Skills.Length; i++)
            list.Add(new SkillView { Name = def.Skills[i], Rule = def.SkillRules[i], Level = 0, NextCostDrives = 0, Affordable = false });
        return list;
    }

    public bool TryUpgradeStat(ShipClass shipClass, Stat stat, BuyAmount amount) => P != null && P.TryUpgrade(Id(shipClass), stat, Amount(amount));
    public bool TryUpgradeSkill(ShipClass shipClass, int skillIndex) => false;
    /// <summary>
    /// Unlocks a class. The hub patrol restarts so the new ship joins it straight away (ships are
    /// created when a patrol or run starts). A deploy already running gets it from the next run.
    /// </summary>
    public bool TryUnlockClass(ShipClass shipClass)
    {
        if (P == null || !P.TryUnlockClass(Id(shipClass))) return false;
        _patrol = null; // restarted on the next tick with the new squad
        Changed?.Invoke();
        return true;
    }
    public void SetLeader(ShipClass shipClass) => P?.SetLeader(Id(shipClass));

    /// <summary>Leader movement modes were replaced by per-ship orders; nothing to store.</summary>
    public LeaderMode LeaderMode { get => LeaderMode.CircleOs; set { } }

    public void SetStance(ShipClass shipClass, ShipStance stance) => P?.SetStance(Id(shipClass), stance);
    public void SetPriority(ShipClass shipClass, TargetPriority priority) => P?.SetPriority(Id(shipClass), priority);

    public IReadOnlyList<BestBuyView> GetBestBuys(int count)
    {
        var all = new List<BestBuyView>();
        Profile p = P;
        if (p == null) return all;
        foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
        {
            if (!p.IsUnlocked(def.Id)) continue;
            foreach (Stat stat in Stats)
            {
                var q = p.QuoteUpgrade(def.Id, stat, 1);
                all.Add(new BestBuyView
                {
                    Class = def.Class,
                    Stat = stat,
                    Label = $"{def.Name} {StubShellModel.StatName(stat)}",
                    Cost = q.Cost,
                    PowerGain = q.PowerGain,
                    Affordable = q.Affordable,
                });
            }
        }
        all.Sort((a, b) =>
        {
            if (a.Affordable != b.Affordable) return a.Affordable ? -1 : 1;
            double ra = a.PowerGain / (double)Math.Max(1, a.Cost);
            double rb = b.PowerGain / (double)Math.Max(1, b.Cost);
            return rb.CompareTo(ra);
        });
        if (all.Count > count) all.RemoveRange(count, all.Count - count);
        return all;
    }

    // ------------------------------------------------------------------ OS

    public long OsMaxHp => (long)Math.Round(P?.OsMaxHealth ?? 0);

    public IReadOnlyList<OsStatView> GetOsStats(BuyAmount amount)
    {
        var list = new List<OsStatView>(2);
        Profile p = P;
        if (p == null) return list;
        foreach (OsStat stat in new[] { OsStat.MaxHp, OsStat.Regen })
        {
            OsUpgrade os = stat == OsStat.MaxHp ? OsUpgrade.Health : OsUpgrade.Regen;
            var q = p.QuoteOs(os, Amount(amount));
            bool hp = stat == OsStat.MaxHp;
            double delta = q.NewValue - q.CurrentValue;
            list.Add(new OsStatView
            {
                Stat = stat,
                Name = hp ? "MAX HP" : "HP REGEN",
                Level = p.GetOsLevel(os),
                Current = hp ? Fmt.Number((long)q.CurrentValue) : $"{q.CurrentValue:0.0}/s",
                Next = hp ? Fmt.Number((long)q.NewValue) : $"{q.NewValue:0.0}/s",
                Count = q.Levels,
                Cost = q.Cost,
                Affordable = q.Affordable,
                PowerGain = q.PowerGain,
                Effect = hp ? $"+{delta:0} core HP. Breaches and leaks hit the core." : $"+{delta:0.0} HP per second during runs.",
            });
        }
        return list;
    }

    public bool TryUpgradeOs(OsStat stat, BuyAmount amount) =>
        P != null && P.TryUpgradeOs(stat == OsStat.MaxHp ? OsUpgrade.Health : OsUpgrade.Regen, Amount(amount));

    public IReadOnlyList<PerkView> GetPerks()
    {
        var list = new List<PerkView>();
        Profile p = P;
        if (p == null) return list;
        foreach (PerkDef perk in p.Perks)
        {
            bool available = p.IsPerkAvailable(perk.Id);
            list.Add(new PerkView
            {
                Id = perk.Id,
                Name = perk.Name,
                Description = available ? perk.Description : $"Clear stage {RequiredLabel(p, perk)} to unlock",
                Unlocked = p.IsPerkUnlocked(perk.Id),
                Available = available,
                CostDrives = perk.CostDrives,
                Affordable = available && p.Drives >= perk.CostDrives,
            });
        }
        return list;
    }

    /// <summary>A perk needs its stage unlocked, i.e. the stage before it cleared.</summary>
    private static string RequiredLabel(Profile p, PerkDef perk)
    {
        IReadOnlyList<StageInfo> stages = p.Campaign.Stages;
        for (int i = 1; i < stages.Count; i++)
            if (stages[i].Id == perk.RequiredStageId) return stages[i - 1].Id;
        return perk.RequiredStageId;
    }

    public bool TryUnlockPerk(string perkId) => P != null && P.TryUnlockPerk(perkId);

    // ------------------------------------------------------------------ campaign

    public IReadOnlyList<SectorView> GetCampaign()
    {
        var list = new List<SectorView>();
        Profile p = P;
        if (p == null) return list;
        foreach (SectorInfo info in p.Campaign.Sectors)
        {
            StubCatalog.SectorDef def = StubCatalog.GetSector(info.Id);
            var view = new SectorView
            {
                Id = info.Id,
                Name = def?.Name ?? info.Id,
                EnemyName = def?.EnemyName ?? "",
                EnemyClass = def?.EnemyClass ?? "botnet",
                Unlocked = p.Campaign.IsSectorUnlocked(info.Id),
            };
            foreach (StageInfo stage in info.Stages) view.Stages.Add(ToView(p, stage));
            list.Add(view);
        }
        return list;
    }

    public StageView SelectedStage
    {
        get
        {
            Profile p = P;
            if (p == null) return null;
            string id = p.SelectedStageId;
            if (string.IsNullOrEmpty(id) || !p.Campaign.HasStage(id))
                id = (p.Campaign.GetNextStage() ?? p.Campaign.Stages[p.Campaign.Stages.Count - 1]).Id;
            return ToView(p, p.Campaign.GetStage(id));
        }
    }

    /// <summary>
    /// Cleared stages are patrol-only: picking one sets the patrol there. Deploy only targets the next
    /// uncleared stage.
    /// </summary>
    public void SelectStage(string stageId)
    {
        Profile p = P;
        if (p == null || string.IsNullOrEmpty(stageId)) return;
        if (p.Campaign.HasStage(stageId) && p.Campaign.IsStageCleared(stageId)) SetPatrolStage(stageId);
        else p.SelectStage(stageId);
    }

    // ------------------------------------------------------------------ commander profile

    public CommanderView GetCommander()
    {
        Profile p = P;
        if (p == null) return null;
        CommanderLevel lv = p.CommanderLevel;
        int furthest = p.FurthestClearedStage;
        return new CommanderView
        {
            Name = p.CommanderName,
            Slot = _slot + 1,
            AvatarClass = ClassOf(p.Leader),
            Level = lv.Level,
            IsMaxLevel = lv.IsMax,
            XpIntoLevel = lv.XpIntoLevel,
            XpForNext = lv.XpForNext,
            RankLabel = lv.RankLabel,
            RankIndex = lv.RankIndex,
            OfflineCapHours = p.OfflineCap.TotalHours,
            CoinsForNextLevel = lv.IsMax ? 0 : Commander.CoinsForReaching(lv.Level + 1),
            SinceUtc = p.CreatedUtc,
            Power = p.Power,
            FurthestStage = furthest > 0 ? CampaignCatalog.StageId(furthest) : "—",
            StagesCleared = p.Data.clearedStageIds.Count,
            StageCount = CampaignCatalog.StageCount,
            Ships = p.Squad.Count,
            ShipsTotal = Service.Catalog.Classes.Count,
            BestEndlessWave = p.BestEndlessWave,
            TimePlayed = p.TimePlayed,
            TotalKills = p.Data.totalKills,
            BossKills = p.Data.bossKills,
            LifetimeCoins = p.Data.lifetimeCoins,
            AchievementsUnlocked = p.AchievementsUnlockedCount,
            AchievementsTotal = p.Achievements.Count,
            AchievementsClaimable = p.AchievementsClaimableCount,
            NextMilestoneAt = Math.Min(p.NextAchievementMilestone, p.Achievements.Count),
            MilestoneDrives = Commander.DrivesPerMilestone,
        };
    }

    public IReadOnlyList<AchievementView> GetAchievements(AchievementGroup? group = null)
    {
        Profile p = P;
        var list = new List<AchievementView>();
        if (p == null) return list;
        AchievementCategory? cat = group.HasValue ? (AchievementCategory)(int)group.Value : (AchievementCategory?)null;
        foreach (AchievementStatus s in p.GetAchievements(cat))
        {
            bool hidden = s.Def.IsSecret && !s.Unlocked;
            list.Add(new AchievementView
            {
                Id = s.Def.Id,
                Name = hidden ? "???" : s.Def.Name,
                Description = hidden ? "Secret achievement" : s.Def.Description,
                Group = (AchievementGroup)(int)s.Def.Category,
                Progress = s.Progress,
                Target = s.Def.Target,
                Drives = s.Def.Drives,
                Xp = s.Def.Xp,
                Unlocked = s.Unlocked,
                Claimed = s.Claimed,
                Hidden = hidden,
            });
        }
        return list;
    }

    public bool ClaimAchievement(string id) => P != null && P.ClaimAchievement(id);
    public int ClaimAllAchievements() => P?.ClaimAllAchievements() ?? 0;
    public bool SetCommanderName(string name) => P != null && P.SetCommanderName(name);

    private static ShipClass ClassOf(string classId)
    {
        foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            if (def.Id == classId) return def.Class;
        return StubCatalog.Classes[0].Class;
    }

    public bool IsEndlessUnlocked => P?.IsEndlessUnlocked ?? false;

    private StageView ToView(Profile p, StageInfo stage) => new StageView
    {
        Id = stage.Id,
        Label = stage.Id,
        SectorId = stage.SectorId,
        IsBoss = stage.IsBoss,
        Cleared = p.Campaign.IsStageCleared(stage.Id),
        Unlocked = p.Campaign.IsStageUnlocked(stage.Id),
        IsSelected = stage.Id == p.SelectedStageId,
        IsPatrol = stage.Id == PatrolStageIdFor(p),
        RecommendedPower = stage.RecommendedPower,
        FirstClearDrives = p.Campaign.IsStageCleared(stage.Id) ? 0 : stage.FirstClearDrives,
        ParSeconds = p.ParSeconds(stage.Id),
        BestSeconds = p.BestSeconds(stage.Id),
    };

    // ------------------------------------------------------------------ patrol (kept by the shell)

    /// <summary>The stage the squad patrols in the hub: the player's pick, else the furthest cleared stage.</summary>
    private static string PatrolStageIdFor(Profile p) => p?.PatrolStageId;

    private void MigrateLegacyPatrol()
    {
        string key = LegacyPatrolKey + _slot;
        if (!PlayerPrefs.HasKey(key)) return;
        string id = PlayerPrefs.GetString(key, "");
        if (!string.IsNullOrEmpty(id) && string.IsNullOrEmpty(Service.Profile.Data.patrolStageId)) Service.Profile.SetPatrolStage(id);
        PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
    }

    private StageInfo PatrolStageInfo()
    {
        Profile p = P;
        string id = PatrolStageIdFor(p);
        return id == null ? null : p.Campaign.GetStage(id);
    }

    public StageView PatrolStage
    {
        get
        {
            StageInfo stage = PatrolStageInfo();
            return stage == null ? null : ToView(P, stage);
        }
    }

    public bool SetPatrolStage(string stageId)
    {
        Profile p = P;
        if (p == null) return false;
        if (PatrolStageIdFor(p) == stageId) return true;
        if (!p.SetPatrolStage(stageId)) return false;
        _patrol = null;
        Changed?.Invoke();
        return true;
    }

    public RunView Patrol => _run == null ? _patrol?.View : null;
    public int BestEndlessWave => P?.Data.bestEndlessWave ?? 0;

    // ------------------------------------------------------------------ run

    public bool IsRunning => _run != null;
    public RunView Run => _run?.View;

    public void StartRun()
    {
        Profile p = P;
        if (p == null || _run != null) return;
        StageView sel = SelectedStage;
        if (sel == null || !sel.Unlocked || !p.IsDeployable(sel.Id)) return; // cleared stages are patrol-only
        _patrol = null;
        StageInfo stage = p.Campaign.GetStage(sel.Id);
        _run = new StubRunSimulation(this, stage, StubCatalog.StageLabel(stage), endless: false);
        Changed?.Invoke();
    }

    /// <summary>Endless: opens after 1-10; builds on stage 1-10 and runs until defeat or retreat.</summary>
    public void StartEndless()
    {
        Profile p = P;
        if (p == null || _run != null || !p.IsEndlessUnlocked) return;
        _patrol = null;
        StageInfo last = p.Campaign.Stages[p.Campaign.Stages.Count - 1];
        _run = new StubRunSimulation(this, last, "ENDLESS", endless: true);
        Changed?.Invoke();
    }

    public void SetRunSpeed(int speed)
    {
        if (_run != null) _run.View.Speed = Mathf.Clamp(speed, 1, 3);
    }

    public void Retreat()
    {
        if (_run != null) FinishRun(ShellRunEnd.Retreat, notify: true);
    }

    public void Tick(float deltaTime, List<RunFx> fx)
    {
        if (P == null) return;
        P.RecordPlayTime(deltaTime);
        if (_run == null)
        {
            TickPatrol(deltaTime, fx);
            return;
        }
        int first = fx.Count;
        ShellRunEnd? end = _run.Tick(deltaTime * _run.View.Speed, fx);
        // Kill coins go into the wallet as they're earned, so the coin counter grows during the run.
        long paid = KillCoins(fx, first);
        if (paid > 0) P.Wallet.AddCoins(paid);
        RecordKills(fx, first, patrol: false);
        if (end.HasValue) FinishRun(end.Value, notify: true);
    }

    /// <summary>Career kills and commander XP (patrol kills count a tenth).</summary>
    private void RecordKills(List<RunFx> fx, int first, bool patrol)
    {
        int kills = 0, bosses = 0;
        for (int i = first; i < fx.Count; i++)
        {
            if (fx[i].Type != RunFx.Kind.EnemyKilled) continue;
            kills++;
            if (fx[i].Boss) bosses++;
        }
        if (kills > 0) P.RecordKills(kills, bosses, patrol);
    }

    private static long KillCoins(List<RunFx> fx, int first)
    {
        long sum = 0;
        for (int i = first; i < fx.Count; i++)
            if (fx[i].Type == RunFx.Kind.EnemyKilled && fx[i].Amount > 0) sum += fx[i].Amount;
        return sum;
    }

    /// <summary>
    /// Hub patrol: the cleared stage on a loop. Coins accrue at the game's idle rate (the same rate as
    /// offline earnings) and are paid on patrol kills. If the patrol is overrun it restarts; nothing is lost.
    /// </summary>
    private void TickPatrol(float dt, List<RunFx> fx)
    {
        StageInfo stage = PatrolStageInfo();
        if (stage == null) { _patrol = null; return; }
        if (_patrol == null || _patrol.Stage.Id != stage.Id) StartPatrol(stage, 0);

        int first = fx.Count;
        ShellRunEnd? end = _patrol.Tick(dt, fx);
        // Same kill coins as a deploy on this stage (StagePlan.CoinsForKill, coin magnet included).
        long paid = KillCoins(fx, first);
        if (paid > 0) P.Wallet.AddCoins(paid);
        RecordKills(fx, first, patrol: true);

        _patrolTime += dt;
        if (paid > 0) _patrolIncome.Enqueue((_patrolTime, paid));
        while (_patrolIncome.Count > 0 && _patrolIncome.Peek().time < _patrolTime - PatrolRateWindow) _patrolIncome.Dequeue();

        if (end == ShellRunEnd.Defeat)
        {
            int resets = _patrol.View.PatrolResets + 1;
            fx.Add(new RunFx { Type = RunFx.Kind.PatrolReset, Text = StubCatalog.StageLabel(stage), Amount = resets });
            StartPatrol(stage, resets);
        }
    }

    private void StartPatrol(StageInfo stage, int resets)
    {
        _patrol = new StubRunSimulation(this, stage, StubCatalog.StageLabel(stage), endless: false, patrol: true);
        _patrol.View.PatrolResets = resets;
        if (resets == 0) ResetPatrolRate(); // a new patrol stage starts a fresh rate
    }

    /// <summary>Pays the run out through the game's profile (coins, first-clear Drives, best time, next stage).</summary>
    private void FinishRun(ShellRunEnd reason, bool notify)
    {
        StubRunSimulation run = _run;
        _run = null;
        Profile p = P;
        RunView view = run.View;
        string previousPatrol = PatrolStageIdFor(p);

        // Kill coins were already paid into the wallet during the run (see Tick).
        // Endless never "wins": the score is the waves cleared before the run ended.
        RunRewards r = run.Endless
            ? p.ApplyEndlessRun(Mathf.Max(0, view.Wave - 1), view.CoinsEarned, view.Seconds, coinsAlreadyPaid: true)
            : p.ApplyRun(run.Stage.Id, reason == ShellRunEnd.Victory, view.CoinsEarned, view.Seconds, coinsAlreadyPaid: true);
        p.RecordRunEnd(reason == ShellRunEnd.Victory && !run.Endless, reason == ShellRunEnd.Retreat,
            view.OsMaxHp > 0 ? view.OsHp / (double)view.OsMaxHp : 0);

        var result = new RunResult
        {
            Reason = reason,
            StageId = r.StageId,
            StageLabel = run.Endless
                ? $"ENDLESS · WAVE {r.EndlessWaves}{(r.NewBestEndlessWave ? " · NEW BEST" : "")}"
                : $"STAGE {view.StageLabel}",
            Coins = r.Coins,
            Drives = r.Drives,
            FirstClear = r.FirstClear,
            UnlockedEndless = r.UnlockedEndless,
            Power = p.Power,
            Seconds = view.Seconds,
            ParSeconds = view.ParSeconds,
            PreviousBestSeconds = r.PreviousBestSeconds,
            NewBestTime = r.NewBestTime,
            Xp = r.Xp,
            LevelUps = r.LevelUps,
        };
        // A new furthest clear becomes the patrol stage ("cleared 1-2 → now patrolling 1-2").
        if (r.FirstClear)
        {
            p.SetPatrolStage(null);         // follow the furthest clear again
            string patrol = PatrolStageIdFor(p);
            if (patrol != previousPatrol && patrol == run.Stage.Id) result.NewPatrolStageLabel = StubCatalog.StageLabel(run.Stage);
        }
        StageView goal = SelectedStage;
        result.NextRecommendedPower = goal?.RecommendedPower ?? 0;
        result.NextStageLabel = goal?.Label ?? run.Stage.Id;

        Service.Save();
        Changed?.Invoke();
        if (notify) RunEnded?.Invoke(result);
    }

    // ------------------------------------------------------------------ IRunSimHost

    bool IRunSimHost.HasPerk(string perkId) => P != null && P.IsPerkUnlocked(perkId);
    bool IRunSimHost.IsUnlocked(ShipClass shipClass) => P != null && P.IsUnlocked(Id(shipClass));
    ShipStats IRunSimHost.GetShipStats(ShipClass shipClass) => P.GetShipStats(Id(shipClass));
    ShipStats IRunSimHost.GetBaseShipStats(ShipClass shipClass)
    {
        string id = Id(shipClass);
        return new ShipStats(P.StatAt(id, Stat.Attack, 0), P.StatAt(id, Stat.Health, 0),
            P.StatAt(id, Stat.Defense, 0), P.StatAt(id, Stat.FireRate, 0));
    }
    int IRunSimHost.GetSkillLevel(ShipClass shipClass, int index) => 1;     // no skill upgrades yet
    double IRunSimHost.OsRegen => P?.OsRegen ?? 0;
    ShipStance IRunSimHost.GetStance(ShipClass shipClass) => P?.GetStance(Id(shipClass)) ?? ShipTactics.DefaultOrders(Id(shipClass)).stance;
    TargetPriority IRunSimHost.GetPriority(ShipClass shipClass) => P?.GetPriority(Id(shipClass)) ?? ShipTactics.DefaultOrders(Id(shipClass)).priority;

    private void OnProfileChanged() => Changed?.Invoke();
}
