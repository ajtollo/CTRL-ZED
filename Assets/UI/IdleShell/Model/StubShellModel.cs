using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Idle;
using CtrlZed.Logic.Save;
using UnityEngine;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Runs the shell on the pure logic layer (Wallet, UpgradePurchaser, PowerCalculator, CampaignRules,
    /// OfflineEarningsCalculator, EndlessMilestones) and saves SaveDataV2 to PlayerPrefs under its own keys.
    /// Runs are simulated in <see cref="StubRunSimulation"/>. Replace with a game-side adapter once the
    /// real services exist; nothing in the UI changes.
    /// </summary>
    public sealed class StubShellModel : IShellModel, IRunSimHost
    {
        // v2: 10-stage campaign (stage ids "1-1" … "1-10"). Old v1 slots used the 4-sector ids.
        internal const string PrefsKey = "CtrlZed.IdleShell.v2.Slot";
        private const int SlotCount = 3;

        [Serializable]
        private sealed class SlotFile
        {
            public SaveDataV2 save;
            public string leaderClassId = "defender";
            public int leaderMode = 1;
            public string selectedStageId;
            public string patrolStageId;
            public List<string> skillLevelKeys = new List<string>();
            public List<int> skillLevelValues = new List<int>();
            public bool tutorialDone;
            public List<string> seenIntros = new List<string>();
        }

        public event Action Changed;
        public event Action<RunResult> RunEnded;
#pragma warning disable CS0067 // the stand-in has no commander progression
        public event Action<int> LevelUp;
        public event Action<string> AchievementUnlocked;
#pragma warning restore CS0067

        private readonly OfflineEarningsConfig _offlineConfig = new OfflineEarningsConfig { CoinsPerMinutePerStage = 12, CoinsPerMinutePerEndlessWave = 4 };
        private readonly List<SectorInfo> _sectorInfos = StubCatalog.BuildCampaign();

        private int _slot = -1;
        private SlotFile _file;
        private Wallet _wallet;
        private CampaignRules _campaign;
        private readonly Dictionary<ShipClass, ClassUpgradeLevels> _levels = new Dictionary<ShipClass, ClassUpgradeLevels>();
        private OfflineView _pendingOffline;
        private StubRunSimulation _run;
        private StubRunSimulation _patrol;
        private float _payoutTimer;
        private float _idleAccumulator;
        private bool _suppressChanged;

        // ------------------------------------------------------------------ slots

        public int ActiveSlot => _slot;
        public DateTime? LastSavedUtc => _slot >= 0 ? DateTime.UtcNow : (DateTime?)null;

        public IReadOnlyList<SaveSlotView> GetSaveSlots()
        {
            var list = new List<SaveSlotView>(SlotCount);
            for (int i = 0; i < SlotCount; i++)
            {
                SlotFile file = ReadSlot(i);
                if (file == null)
                {
                    list.Add(new SaveSlotView { Index = i, IsEmpty = true, StageLabel = "NEW GAME", LastPlayed = "Empty slot" });
                    continue;
                }

                var rules = new CampaignRules(_sectorInfos, file.save.clearedStageIds);
                StageInfo next = rules.GetNextStage();
                list.Add(new SaveSlotView
                {
                    Index = i,
                    IsEmpty = false,
                    StageLabel = next != null ? $"{StubCatalog.GetSector(next.SectorId).Name} · {StubCatalog.StageLabel(next)}" : "ENDLESS",
                    Power = ComputePowerFor(file),
                    LastPlayed = Ago(file.save.LastSaveUtc()),
                });
            }
            return list;
        }

        public void LoadSlot(int index)
        {
            if (index < 0 || index >= SlotCount) throw new ArgumentOutOfRangeException(nameof(index));
            _slot = index;
            _file = ReadSlot(index) ?? CreateSlot(index);
            _wallet = new Wallet(_file.save.coins, _file.save.drives);
            _wallet.Changed += RaiseChanged;
            _campaign = new CampaignRules(_sectorInfos, _file.save.clearedStageIds);
            _levels.Clear();
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                ClassLevelsEntry entry = _file.save.GetOrCreateClassLevels(def.Id);
                _levels[def.Class] = new ClassUpgradeLevels(def.Id)
                {
                    attackLevel = entry.attackLevel,
                    healthLevel = entry.healthLevel,
                    defenseLevel = entry.defenseLevel,
                    fireRateLevel = entry.fireRateLevel,
                };
            }
            if (string.IsNullOrEmpty(_file.selectedStageId) || !_campaign.HasStage(_file.selectedStageId) || !_campaign.IsStageUnlocked(_file.selectedStageId))
                _file.selectedStageId = (_campaign.GetNextStage() ?? _campaign.Stages[_campaign.Stages.Count - 1]).Id;
            if (string.IsNullOrEmpty(_file.patrolStageId) || !_campaign.HasStage(_file.patrolStageId) || !_campaign.IsStageCleared(_file.patrolStageId))
                _file.patrolStageId = _campaign.GetFurthestClearedStage()?.Id;
            _patrol = null;

            OfflineEarningsResult offline = OfflineEarningsCalculator.Calculate(
                _file.save.LastSaveUtc(), DateTime.UtcNow, PatrolStageNumber(), _file.save.bestEndlessWave, _offlineConfig);
            _pendingOffline = offline.HasEarnings
                ? new OfflineView { Coins = offline.Coins, Away = offline.AwayTime, Cap = _offlineConfig.MaxDuration, CoinsPerMinute = offline.CoinsPerMinute, WasCapped = offline.WasCapped }
                : null;
            _run = null;
            Save();
            RaiseChanged();
        }

        public void SaveAndUnload()
        {
            if (_file == null) return;
            if (_run != null) FinishRun(RunEndReason.Retreat, notify: false);
            _patrol = null;
            Save();
            PlayerPrefs.Save();
            _wallet.Changed -= RaiseChanged;
            _file = null;
            _slot = -1;
        }

        public bool IsFirstTime => _file != null && !_file.tutorialDone;

        public void CompleteTutorial()
        {
            if (_file == null || _file.tutorialDone) return;
            _file.tutorialDone = true;
            Save();
        }

        public bool IsIntroSeen(string introId) => _file?.seenIntros != null && _file.seenIntros.Contains(introId);

        public void MarkIntroSeen(string introId)
        {
            if (_file == null || IsIntroSeen(introId)) return;
            (_file.seenIntros ??= new List<string>()).Add(introId);
            Save();
        }

        public OfflineView PendingOfflineEarnings => _pendingOffline;

        public void CollectOfflineEarnings()
        {
            if (_pendingOffline == null) return;
            long coins = _pendingOffline.Coins;
            _pendingOffline = null;
            _wallet.AddCoins(coins);
            Save();
        }

        // ------------------------------------------------------------------ wallet / power

        public long Coins => _wallet?.Coins ?? 0;
        public long Drives => _wallet?.Drives ?? 0;
        public long Power => _file == null ? 0 : ComputePower(null, Stat.Attack, 0, 0);
        public double IdleCoinsPerMinute => _file == null ? 0 : OfflineEarningsCalculator.GetCoinsPerMinute(PatrolStageNumber(), _file.save.bestEndlessWave, _offlineConfig);

        // ------------------------------------------------------------------ squad & upgrades

        public IReadOnlyList<ClassView> GetClasses()
        {
            var list = new List<ClassView>(4);
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                list.Add(new ClassView
                {
                    Class = def.Class,
                    Name = def.Name,
                    Role = def.Role,
                    Unlocked = IsUnlocked(def.Class),
                    IsLeader = _file.leaderClassId == def.Id,
                    UnlockCostDrives = def.UnlockDrives,
                    CanAffordUnlock = def.UnlockDrives > 0 && _wallet.CanAfford(Currency.Drives, def.UnlockDrives),
                    SkillNames = def.Skills,
                    Stance = GetStance(def.Class),
                    Priority = GetPriority(def.Class),
                });
            }
            return list;
        }

        // ------------------------------------------------------------------ squad orders

        internal ShipStance GetStance(ShipClass shipClass) => _file == null
            ? ShipTactics.DefaultOrders(StubCatalog.Get(shipClass).Id).stance
            : (ShipStance)OrdersOf(shipClass).stance;

        internal TargetPriority GetPriority(ShipClass shipClass) => _file == null
            ? ShipTactics.DefaultOrders(StubCatalog.Get(shipClass).Id).priority
            : (TargetPriority)OrdersOf(shipClass).priority;

        public void SetStance(ShipClass shipClass, ShipStance stance)
        {
            if (_file == null || GetStance(shipClass) == stance) return;
            OrdersOf(shipClass).stance = (int)stance;
            Save();
            RaiseChanged();
        }

        public void SetPriority(ShipClass shipClass, TargetPriority priority)
        {
            if (_file == null || GetPriority(shipClass) == priority) return;
            OrdersOf(shipClass).priority = (int)priority;
            Save();
            RaiseChanged();
        }

        /// <summary>Same storage and defaults as the real Profile (SaveDataV2.shipOrders, ShipTactics.DefaultOrders).</summary>
        private ShipOrdersEntry OrdersOf(ShipClass shipClass)
        {
            string id = StubCatalog.Get(shipClass).Id;
            _file.save.shipOrders ??= new List<ShipOrdersEntry>();
            foreach (ShipOrdersEntry e in _file.save.shipOrders)
                if (e != null && e.classId == id) return e;
            var (stance, priority) = ShipTactics.DefaultOrders(id);
            var created = new ShipOrdersEntry(id, (int)stance, (int)priority);
            _file.save.shipOrders.Add(created);
            return created;
        }

        public IReadOnlyList<StatView> GetStats(ShipClass shipClass, BuyAmount amount)
        {
            StubCatalog.ClassDef def = StubCatalog.Get(shipClass);
            ClassUpgradeLevels levels = _levels[shipClass];
            var list = new List<StatView>(4);
            foreach (Stat stat in new[] { Stat.Attack, Stat.Health, Stat.Defense, Stat.FireRate })
            {
                int level = levels.GetLevel(stat);
                GrowthCurve curve = def.Table.GetCurve(stat);
                PlanBuy(curve, level, amount, out int count, out long cost);
                list.Add(new StatView
                {
                    Stat = stat,
                    Name = StatName(stat),
                    Level = level,
                    Current = FormatStat(stat, curve.ValueAt(level)),
                    Next = FormatStat(stat, curve.ValueAt(level + count)),
                    Count = count,
                    Cost = cost,
                    Affordable = IsUnlocked(shipClass) && _wallet.Coins >= cost,
                    PowerGain = IsUnlocked(shipClass) ? ComputePower(shipClass, stat, count, 0) - Power : 0,
                    Effect = StatEffect(stat, curve.PerLevel * count),
                });
            }
            return list;
        }

        public IReadOnlyList<SkillView> GetSkills(ShipClass shipClass)
        {
            StubCatalog.ClassDef def = StubCatalog.Get(shipClass);
            var list = new List<SkillView>(2);
            for (int i = 0; i < def.Skills.Length; i++)
            {
                int level = GetSkillLevel(shipClass, i);
                int cost = level >= StubCatalog.SkillMaxLevel ? 0 : level + 1;
                list.Add(new SkillView
                {
                    Name = def.Skills[i],
                    Rule = def.SkillRules[i],
                    Level = level,
                    NextCostDrives = cost,
                    Affordable = cost > 0 && IsUnlocked(shipClass) && _wallet.CanAfford(Currency.Drives, cost),
                });
            }
            return list;
        }

        public bool TryUpgradeStat(ShipClass shipClass, Stat stat, BuyAmount amount)
        {
            if (!IsUnlocked(shipClass)) return false;
            StubCatalog.ClassDef def = StubCatalog.Get(shipClass);
            ClassUpgradeLevels levels = _levels[shipClass];
            PlanBuy(def.Table.GetCurve(stat), levels.GetLevel(stat), amount, out int count, out long cost);
            if (count <= 0 || _wallet.Coins < cost) return false;

            var purchaser = new UpgradePurchaser(_wallet, def.Table, levels);
            _suppressChanged = true;
            int bought = 0;
            for (int i = 0; i < count && purchaser.TryUpgrade(stat); i++) bought++;
            _suppressChanged = false;
            if (bought == 0) return false;
            Save();
            RaiseChanged();
            return true;
        }

        public bool TryUpgradeSkill(ShipClass shipClass, int skillIndex)
        {
            if (!IsUnlocked(shipClass)) return false;
            int level = GetSkillLevel(shipClass, skillIndex);
            if (level >= StubCatalog.SkillMaxLevel) return false;
            if (!_wallet.TrySpendDrives(level + 1)) return false;
            SetSkillLevel(shipClass, skillIndex, level + 1);
            Save();
            RaiseChanged();
            return true;
        }

        public bool TryUnlockClass(ShipClass shipClass)
        {
            StubCatalog.ClassDef def = StubCatalog.Get(shipClass);
            if (IsUnlocked(shipClass)) return false;
            if (!_wallet.TrySpendDrives(def.UnlockDrives)) return false;
            _file.save.UnlockClass(def.Id);
            _patrol = null;   // restart the patrol so the new ship joins it
            Save();
            RaiseChanged();
            return true;
        }

        public void SetLeader(ShipClass shipClass)
        {
            if (!IsUnlocked(shipClass)) return;
            _file.leaderClassId = StubCatalog.Get(shipClass).Id;
            Save();
            RaiseChanged();
        }

        public LeaderMode LeaderMode
        {
            get => _file == null ? LeaderMode.CircleOs : (LeaderMode)_file.leaderMode;
            set
            {
                if (_file == null || _file.leaderMode == (int)value) return;
                _file.leaderMode = (int)value;
                Save();
                RaiseChanged();
            }
        }

        public IReadOnlyList<BestBuyView> GetBestBuys(int count)
        {
            var all = new List<BestBuyView>();
            long power = Power;
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                if (!IsUnlocked(def.Class)) continue;
                foreach (Stat stat in new[] { Stat.Attack, Stat.Health, Stat.Defense, Stat.FireRate })
                {
                    long cost = def.Table.GetCost(stat, _levels[def.Class]);
                    long gain = ComputePower(def.Class, stat, 1, 0) - power;
                    all.Add(new BestBuyView
                    {
                        Class = def.Class,
                        Stat = stat,
                        Label = $"{def.Name} {StatName(stat)}",
                        Cost = cost,
                        PowerGain = gain,
                        Affordable = _wallet.Coins >= cost,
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

        public long OsMaxHp => (long)Math.Round(StubCatalog.OsHpCurve.ValueAt(_file?.save.osHealthLevel ?? 0));
        public double OsRegen => StubCatalog.OsRegenCurve.ValueAt(_file?.save.osRegenLevel ?? 0);

        public IReadOnlyList<OsStatView> GetOsStats(BuyAmount amount)
        {
            var list = new List<OsStatView>(2);
            foreach (OsStat stat in new[] { OsStat.MaxHp, OsStat.Regen })
            {
                GrowthCurve curve = stat == OsStat.MaxHp ? StubCatalog.OsHpCurve : StubCatalog.OsRegenCurve;
                int level = stat == OsStat.MaxHp ? _file.save.osHealthLevel : _file.save.osRegenLevel;
                PlanBuy(curve, level, amount, out int count, out long cost);
                list.Add(new OsStatView
                {
                    Stat = stat,
                    Name = stat == OsStat.MaxHp ? "MAX HP" : "HP REGEN",
                    Level = level,
                    Current = stat == OsStat.MaxHp ? Fmt.Number((long)curve.ValueAt(level)) : $"{curve.ValueAt(level):0.0}/s",
                    Next = stat == OsStat.MaxHp ? Fmt.Number((long)curve.ValueAt(level + count)) : $"{curve.ValueAt(level + count):0.0}/s",
                    Count = count,
                    Cost = cost,
                    Affordable = _wallet.Coins >= cost,
                    PowerGain = stat == OsStat.MaxHp ? ComputePower(null, Stat.Attack, 0, count) - Power : 0,
                    Effect = stat == OsStat.MaxHp
                        ? $"+{curve.PerLevel * count:0} core HP. Breaches and leaks hit the core."
                        : $"+{curve.PerLevel * count:0.0} HP per second during runs.",
                });
            }
            return list;
        }

        public bool TryUpgradeOs(OsStat stat, BuyAmount amount)
        {
            GrowthCurve curve = stat == OsStat.MaxHp ? StubCatalog.OsHpCurve : StubCatalog.OsRegenCurve;
            int level = stat == OsStat.MaxHp ? _file.save.osHealthLevel : _file.save.osRegenLevel;
            PlanBuy(curve, level, amount, out int count, out long cost);
            if (count <= 0 || !_wallet.TrySpendCoins(cost)) return false;
            if (stat == OsStat.MaxHp) _file.save.osHealthLevel += count;
            else _file.save.osRegenLevel += count;
            Save();
            RaiseChanged();
            return true;
        }

        public IReadOnlyList<PerkView> GetPerks()
        {
            var list = new List<PerkView>();
            foreach (StubCatalog.PerkDef perk in StubCatalog.Perks)
            {
                bool available = _campaign.IsSectorUnlocked(perk.SectorId);
                list.Add(new PerkView
                {
                    Id = perk.Id,
                    Name = perk.Name,
                    Description = available ? perk.Description : "Clear the 1-5 boss to unlock",
                    Unlocked = _file.save.IsPerkUnlocked(perk.Id),
                    Available = available,
                    CostDrives = perk.CostDrives,
                    Affordable = available && _wallet.CanAfford(Currency.Drives, perk.CostDrives),
                });
            }
            return list;
        }

        public bool TryUnlockPerk(string perkId)
        {
            foreach (StubCatalog.PerkDef perk in StubCatalog.Perks)
            {
                if (perk.Id != perkId) continue;
                if (_file.save.IsPerkUnlocked(perkId) || !_campaign.IsSectorUnlocked(perk.SectorId)) return false;
                if (!_wallet.TrySpendDrives(perk.CostDrives)) return false;
                _file.save.UnlockPerk(perkId);
                Save();
                RaiseChanged();
                return true;
            }
            return false;
        }

        internal bool HasPerk(string id) => _file.save.IsPerkUnlocked(id);

        // ------------------------------------------------------------------ campaign

        public IReadOnlyList<SectorView> GetCampaign()
        {
            var list = new List<SectorView>();
            foreach (SectorInfo info in _campaign.Sectors)
            {
                StubCatalog.SectorDef def = StubCatalog.GetSector(info.Id);
                var view = new SectorView
                {
                    Id = info.Id,
                    Name = def.Name,
                    EnemyName = def.EnemyName,
                    EnemyClass = def.EnemyClass,
                    Unlocked = _campaign.IsSectorUnlocked(info.Id),
                };
                foreach (StageInfo stage in info.Stages) view.Stages.Add(ToView(stage));
                list.Add(view);
            }
            return list;
        }

        public StageView SelectedStage => _file == null ? null : ToView(_campaign.GetStage(_file.selectedStageId));

        public void SelectStage(string stageId)
        {
            if (!_campaign.HasStage(stageId) || !_campaign.IsStageUnlocked(stageId) || _file.selectedStageId == stageId) return;
            _file.selectedStageId = stageId;
            Save();
            RaiseChanged();
        }

        // Commander profile: the stand-in shows a fixed level-1 commander and no achievements.
        public CommanderView GetCommander() => _file == null ? null : new CommanderView
        {
            Name = "Commander",
            Slot = ActiveSlot + 1,
            Level = 1,
            XpForNext = 100,
            RankLabel = "RECRUIT · I",
            OfflineCapHours = 8,
            Power = Power,
            FurthestStage = "—",
            StageCount = 10,
            Ships = 2,
            ShipsTotal = StubCatalog.Classes.Length,
            NextMilestoneAt = 4,
            MilestoneDrives = 5,
        };
        public IReadOnlyList<AchievementView> GetAchievements(AchievementGroup? group = null) => new List<AchievementView>();
        public bool ClaimAchievement(string id) => false;
        public int ClaimAllAchievements() => 0;
        public bool SetCommanderName(string name) => false;

        public bool IsEndlessUnlocked => _campaign != null && _campaign.IsEndlessUnlocked();

        // ------------------------------------------------------------------ patrol

        public StageView PatrolStage => _file == null || string.IsNullOrEmpty(_file.patrolStageId) ? null : ToView(_campaign.GetStage(_file.patrolStageId));

        public bool SetPatrolStage(string stageId)
        {
            if (_file == null || !_campaign.HasStage(stageId) || !_campaign.IsStageCleared(stageId)) return false;
            if (_file.patrolStageId == stageId) return true;
            _file.patrolStageId = stageId;
            _patrol = null;
            Save();
            RaiseChanged();
            return true;
        }

        public RunView Patrol => _run == null ? _patrol?.View : null;
        public int BestEndlessWave => _file?.save.bestEndlessWave ?? 0;

        // ------------------------------------------------------------------ run

        public bool IsRunning => _run != null;
        public RunView Run => _run?.View;

        public void StartRun()
        {
            if (_run != null) return;
            _patrol = null;
            StageInfo stage = _campaign.GetStage(_file.selectedStageId);
            _run = new StubRunSimulation(this, stage, StubCatalog.StageLabel(stage), endless: false);
            RaiseChanged();
        }

        public void StartEndless()
        {
            if (_run != null || !IsEndlessUnlocked) return;
            _patrol = null;
            StageInfo last = _campaign.Stages[_campaign.Stages.Count - 1];
            _run = new StubRunSimulation(this, last, "ENDLESS", endless: true);
            RaiseChanged();
        }

        public void SetRunSpeed(int speed)
        {
            if (_run != null) _run.View.Speed = Mathf.Clamp(speed, 1, 3);
        }

        public void Retreat()
        {
            if (_run != null) FinishRun(RunEndReason.Retreat, notify: true);
        }

        public void Tick(float deltaTime, List<RunFx> fx)
        {
            if (_file == null) return;
            if (_run == null)
            {
                TickIdle(deltaTime, fx);
                return;
            }
            RunEndReason? end = _run.Tick(deltaTime * _run.View.Speed, fx);
            if (end.HasValue) FinishRun(end.Value, notify: true);
        }

        /// <summary>
        /// Hub patrol: a looping battle on the patrol stage. Idle coins accrue at the fixed idle rate
        /// (so online and offline earnings agree) and are paid out on patrol kills. If the patrol is
        /// overrun it simply restarts on the same stage; nothing is lost.
        /// </summary>
        private void TickIdle(float dt, List<RunFx> fx)
        {
            double perSecond = IdleCoinsPerMinute / 60.0;
            if (perSecond > 0) _idleAccumulator += (float)(perSecond * dt);

            StageInfo stage = string.IsNullOrEmpty(_file.patrolStageId) ? null : _campaign.GetStage(_file.patrolStageId);
            if (stage == null) { _patrol = null; return; }
            if (_patrol == null || _patrol.Stage.Id != stage.Id) StartPatrol(stage, resets: 0);

            int first = fx.Count;
            RunEndReason? end = _patrol.Tick(dt, fx);

            // Turn the battle's kill rewards into idle payouts.
            long paid = 0;
            for (int i = first; i < fx.Count; i++)
            {
                if (fx[i].Type != RunFx.Kind.EnemyKilled) continue;
                RunFx f = fx[i];
                f.Amount = (long)_idleAccumulator;
                _idleAccumulator -= f.Amount;
                paid += f.Amount;
                fx[i] = f;
            }
            // No kills for a while (e.g. right after a reset): still pay what accrued.
            _payoutTimer = paid > 0 ? 0f : _payoutTimer + dt;
            if (_payoutTimer >= 6f && _idleAccumulator >= 1f)
            {
                long coins = (long)_idleAccumulator;
                _idleAccumulator -= coins;
                paid += coins;
                _payoutTimer = 0f;
                fx.Add(new RunFx { Type = RunFx.Kind.EnemyKilled, X = 0f, Y = -0.25f, Amount = coins });
            }
            if (paid > 0) _wallet.AddCoins(paid);

            if (end == RunEndReason.Defeat)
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
            _payoutTimer = 0f;
        }

        private void FinishRun(RunEndReason reason, bool notify)
        {
            StubRunSimulation run = _run;
            _run = null;
            RunView view = run.View;
            var result = new RunResult
            {
                Reason = reason,
                StageId = run.Stage.Id,
                StageLabel = run.Endless ? $"ENDLESS · WAVE {view.Wave}" : $"STAGE {view.StageLabel}",
                Coins = view.CoinsEarned,
                Power = Power,
                Seconds = view.Seconds,
                ParSeconds = view.ParSeconds,
            };

            _suppressChanged = true;
            _wallet.AddCoins(view.CoinsEarned);
            if (run.Endless)
            {
                EndlessMilestoneResult milestones = EndlessMilestones.GetDrivesForRun(_file.save.bestEndlessWave, view.Wave - (reason == RunEndReason.Victory ? 0 : 1));
                result.Drives = milestones.Drives;
                if (milestones.IsNewBest) _file.save.bestEndlessWave = milestones.NewBest;
                _wallet.AddDrives(milestones.Drives);
            }
            else if (reason == RunEndReason.Victory)
            {
                ClearResult clear = _campaign.ApplyClear(run.Stage.Id);
                result.FirstClear = clear.IsFirstClear;
                result.Drives = clear.DrivesAwarded;
                result.UnlockedEndless = clear.UnlockedEndless;
                // Speed-run record: the fastest win, in game time.
                result.PreviousBestSeconds = BestSeconds(run.Stage.Id);
                if (result.PreviousBestSeconds is not double best || view.Seconds < best)
                {
                    SetBestSeconds(run.Stage.Id, view.Seconds);
                    result.NewBestTime = true;
                }
                _wallet.AddDrives(clear.DrivesAwarded);
                _file.save.completedFirstRun = true;
                // A new furthest clear becomes the patrol stage ("cleared 1-2 → now patrolling 1-2").
                StageInfo patrol = string.IsNullOrEmpty(_file.patrolStageId) ? null : _campaign.GetStage(_file.patrolStageId);
                if (clear.IsFirstClear && (patrol == null || GlobalIndex(run.Stage) > GlobalIndex(patrol)))
                {
                    _file.patrolStageId = run.Stage.Id;
                    result.NewPatrolStageLabel = StubCatalog.StageLabel(run.Stage);
                }
                StageInfo next = _campaign.GetNextStage();
                if (next != null) _file.selectedStageId = next.Id;
            }
            _suppressChanged = false;

            StageInfo goal = _campaign.GetStage(_file.selectedStageId);
            result.NextRecommendedPower = goal.RecommendedPower;
            result.NextStageLabel = StubCatalog.StageLabel(goal);
            Save();
            RaiseChanged();
            if (notify) RunEnded?.Invoke(result);
        }

        // ------------------------------------------------------------------ helpers used by the run simulation

        bool IRunSimHost.HasPerk(string perkId) => HasPerk(perkId);
        bool IRunSimHost.IsUnlocked(ShipClass shipClass) => IsUnlocked(shipClass);
        ShipStats IRunSimHost.GetShipStats(ShipClass shipClass) => GetShipStats(shipClass);
        ShipStats IRunSimHost.GetBaseShipStats(ShipClass shipClass)
        {
            UpgradeTable t = StubCatalog.Get(shipClass).Table;
            return new ShipStats(t.GetCurve(Stat.Attack).ValueAt(0), t.GetCurve(Stat.Health).ValueAt(0),
                t.GetCurve(Stat.Defense).ValueAt(0), t.GetCurve(Stat.FireRate).ValueAt(0));
        }
        int IRunSimHost.GetSkillLevel(ShipClass shipClass, int index) => GetSkillLevel(shipClass, index);
        ShipStance IRunSimHost.GetStance(ShipClass shipClass) => GetStance(shipClass);
        TargetPriority IRunSimHost.GetPriority(ShipClass shipClass) => GetPriority(shipClass);

        internal bool IsUnlocked(ShipClass shipClass) => _file.save.IsClassUnlocked(StubCatalog.Get(shipClass).Id);

        internal ShipStats GetShipStats(ShipClass shipClass)
        {
            StubCatalog.ClassDef def = StubCatalog.Get(shipClass);
            ClassUpgradeLevels l = _levels[shipClass];
            return new ShipStats(def.Table.GetValue(Stat.Attack, l), def.Table.GetValue(Stat.Health, l),
                def.Table.GetValue(Stat.Defense, l), def.Table.GetValue(Stat.FireRate, l));
        }

        internal int GetSkillLevel(ShipClass shipClass, int index)
        {
            int i = _file.skillLevelKeys.IndexOf(SkillKey(shipClass, index));
            return i < 0 ? 1 : _file.skillLevelValues[i];
        }

        internal ShipClass Leader => StubCatalog.GetById(_file.leaderClassId)?.Class ?? ShipClass.Defender;

        // ------------------------------------------------------------------ internals

        private void SetSkillLevel(ShipClass shipClass, int index, int level)
        {
            string key = SkillKey(shipClass, index);
            int i = _file.skillLevelKeys.IndexOf(key);
            if (i < 0)
            {
                _file.skillLevelKeys.Add(key);
                _file.skillLevelValues.Add(level);
            }
            else _file.skillLevelValues[i] = level;
        }

        private static string SkillKey(ShipClass c, int index) => $"{StubCatalog.Get(c).Id}.{index}";

        private StageView ToView(StageInfo stage)
        {
            return new StageView
            {
                Id = stage.Id,
                Label = StubCatalog.StageLabel(stage),
                SectorId = stage.SectorId,
                IsBoss = stage.IsBoss,
                Cleared = _campaign.IsStageCleared(stage.Id),
                Unlocked = _campaign.IsStageUnlocked(stage.Id),
                IsSelected = _file.selectedStageId == stage.Id,
                IsPatrol = _file.patrolStageId == stage.Id,
                RecommendedPower = stage.RecommendedPower,
                FirstClearDrives = _campaign.IsStageCleared(stage.Id) ? 0 : stage.FirstClearDrives,
                ParSeconds = ParSeconds(stage.Id),
                BestSeconds = BestSeconds(stage.Id),
            };
        }

        private readonly Dictionary<string, double> _parCache = new Dictionary<string, double>();

        internal double ParSeconds(string stageId)
        {
            if (_parCache.TryGetValue(stageId, out double par)) return par;
            int n = CampaignCatalog.StageNumber(stageId);
            par = n > 0 ? StagePlanner.Build(n).ParSeconds : 0;
            _parCache[stageId] = par;
            return par;
        }

        private double? BestSeconds(string stageId)
        {
            if (_file?.save.stageBestTimes == null) return null;
            foreach (StageTimeEntry e in _file.save.stageBestTimes)
                if (e != null && e.stageId == stageId) return e.bestSeconds;
            return null;
        }

        private void SetBestSeconds(string stageId, double seconds)
        {
            _file.save.stageBestTimes ??= new List<StageTimeEntry>();
            foreach (StageTimeEntry e in _file.save.stageBestTimes)
                if (e != null && e.stageId == stageId) { e.bestSeconds = seconds; return; }
            _file.save.stageBestTimes.Add(new StageTimeEntry(stageId, seconds));
        }

        private int GlobalIndex(StageInfo stage)
        {
            for (int i = 0; i < _campaign.Stages.Count; i++)
                if (_campaign.Stages[i].Id == stage.Id) return i;
            return 0;
        }

        /// <summary>1-based number of the patrol stage (0 = none). Idle and offline income scale with it.</summary>
        private int PatrolStageNumber()
        {
            if (_campaign == null || string.IsNullOrEmpty(_file?.patrolStageId)) return 0;
            return GlobalIndex(_campaign.GetStage(_file.patrolStageId)) + 1;
        }

        /// <summary>Power now, optionally with extra levels on one class stat and/or the OS HP.</summary>
        private long ComputePower(ShipClass? boostClass, Stat boostStat, int boostLevels, int osExtraLevels)
        {
            var ships = new List<ShipStats>(4);
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                if (!IsUnlocked(def.Class)) continue;
                ClassUpgradeLevels l = _levels[def.Class];
                int Lv(Stat s) => l.GetLevel(s) + (boostClass == def.Class && boostStat == s ? boostLevels : 0);
                ships.Add(new ShipStats(
                    def.Table.GetCurve(Stat.Attack).ValueAt(Lv(Stat.Attack)),
                    def.Table.GetCurve(Stat.Health).ValueAt(Lv(Stat.Health)),
                    def.Table.GetCurve(Stat.Defense).ValueAt(Lv(Stat.Defense)),
                    def.Table.GetCurve(Stat.FireRate).ValueAt(Lv(Stat.FireRate))));
            }
            double os = StubCatalog.OsHpCurve.ValueAt(_file.save.osHealthLevel + osExtraLevels);
            return PowerCalculator.Calculate(ships, os, StubCatalog.Weights);
        }

        private static long ComputePowerFor(SlotFile file)
        {
            var ships = new List<ShipStats>(4);
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                if (!file.save.IsClassUnlocked(def.Id)) continue;
                ClassLevelsEntry e = file.save.GetOrCreateClassLevels(def.Id);
                ships.Add(new ShipStats(
                    def.Table.GetCurve(Stat.Attack).ValueAt(e.attackLevel),
                    def.Table.GetCurve(Stat.Health).ValueAt(e.healthLevel),
                    def.Table.GetCurve(Stat.Defense).ValueAt(e.defenseLevel),
                    def.Table.GetCurve(Stat.FireRate).ValueAt(e.fireRateLevel)));
            }
            return PowerCalculator.Calculate(ships, StubCatalog.OsHpCurve.ValueAt(file.save.osHealthLevel), StubCatalog.Weights);
        }

        /// <summary>How many levels the amount buys and their total cost. MAX buys as many as affordable (at least 1 shown).</summary>
        private void PlanBuy(GrowthCurve curve, int level, BuyAmount amount, out int count, out long cost)
        {
            long coins = _wallet.Coins;
            count = 0;
            cost = 0;
            int target = amount == BuyAmount.Max ? 1000 : (int)amount;
            for (int i = 0; i < target; i++)
            {
                long next = curve.CostAt(level + i);
                if (amount == BuyAmount.Max && cost + next > coins)
                {
                    if (count == 0)
                    {
                        count = 1;
                        cost = next;
                    }
                    return;
                }
                cost = cost > long.MaxValue - next ? long.MaxValue : cost + next;
                count++;
            }
        }

        private void Save()
        {
            if (_file == null || _slot < 0) return;
            _file.save.coins = _wallet.Coins;
            _file.save.drives = _wallet.Drives;
            _file.save.clearedStageIds = _campaign.ExportClearedStageIds();
            foreach (KeyValuePair<ShipClass, ClassUpgradeLevels> pair in _levels)
            {
                ClassLevelsEntry entry = _file.save.GetOrCreateClassLevels(StubCatalog.Get(pair.Key).Id);
                entry.attackLevel = pair.Value.attackLevel;
                entry.healthLevel = pair.Value.healthLevel;
                entry.defenseLevel = pair.Value.defenseLevel;
                entry.fireRateLevel = pair.Value.fireRateLevel;
            }
            _file.save.lastSaveUtcTicks = DateTime.UtcNow.Ticks;
            PlayerPrefs.SetString(PrefsKey + _slot, JsonUtility.ToJson(_file));
        }

        private static SlotFile ReadSlot(int index)
        {
            string json = PlayerPrefs.GetString(PrefsKey + index, null);
            if (string.IsNullOrEmpty(json))
                return index == 0 ? CreateSampleSlot() : null;
            try
            {
                SlotFile file = JsonUtility.FromJson<SlotFile>(json);
                return file?.save != null ? file : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static SlotFile CreateSlot(int index)
        {
            var file = new SlotFile { save = SaveDataV2.CreateNew(DateTime.UtcNow) };
            file.save.coins = 300;
            return file;
        }

        /// <summary>Slot 1 starts as a mid-game sample so every screen has something to show.</summary>
        private static SlotFile CreateSampleSlot()
        {
            var file = new SlotFile
            {
                save = SaveDataV2.CreateNew(DateTime.UtcNow - new TimeSpan(5, 12, 0)),
                leaderClassId = "hacker",
                tutorialDone = true,
            };
            SaveDataV2 s = file.save;
            s.coins = 18450;
            s.drives = 12;
            s.UnlockClass("hacker");
            s.clearedStageIds.AddRange(new[] { "1-1", "1-2", "1-3" });
            s.stageBestTimes.Add(new StageTimeEntry("1-1", 452));
            s.stageBestTimes.Add(new StageTimeEntry("1-2", 531));
            s.stageBestTimes.Add(new StageTimeEntry("1-3", 608));
            s.osHealthLevel = 6;
            s.osRegenLevel = 3;
            s.UnlockPerk("spyware_bane");
            SetLevels(s, "defender", 9, 11, 8, 5);
            SetLevels(s, "enforcer", 8, 7, 6, 4);
            SetLevels(s, "hacker", 14, 6, 5, 6);
            file.selectedStageId = "1-4";
            return file;
        }

        private static void SetLevels(SaveDataV2 s, string id, int atk, int hp, int def, int rate)
        {
            ClassLevelsEntry e = s.GetOrCreateClassLevels(id);
            e.attackLevel = atk;
            e.healthLevel = hp;
            e.defenseLevel = def;
            e.fireRateLevel = rate;
        }

        private void RaiseChanged()
        {
            if (!_suppressChanged) Changed?.Invoke();
        }

        internal static string StatName(Stat stat)
        {
            switch (stat)
            {
                case Stat.Attack: return "ATTACK";
                case Stat.Health: return "HULL HP";
                case Stat.Defense: return "DEFENSE";
                default: return "FIRE RATE";
            }
        }

        internal static string FormatStat(Stat stat, double value)
        {
            return stat == Stat.FireRate ? $"{value:0.00}/s" : Fmt.Number((long)Math.Round(value));
        }

        internal static string StatEffect(Stat stat, double delta)
        {
            switch (stat)
            {
                case Stat.Attack: return $"+{delta:0.#} damage per shot";
                case Stat.Health: return $"+{delta:0.#} hull HP";
                case Stat.Defense: return $"-{delta:0.#} damage taken per hit";
                default: return $"+{delta:0.00} shots per second";
            }
        }

        internal static string Ago(DateTime utc)
        {
            TimeSpan t = DateTime.UtcNow - utc;
            if (t.TotalMinutes < 1) return "Just now";
            if (t.TotalHours < 1) return $"{(int)t.TotalMinutes}m ago";
            if (t.TotalDays < 1) return $"{(int)t.TotalHours}h ago";
            return $"{(int)t.TotalDays}d ago";
        }
    }
}
