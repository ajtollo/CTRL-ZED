using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Idle;
using CtrlZed.Logic.Save;

namespace CtrlZed.Logic.Meta
{
    /// <summary>Price of buying up to N levels of something.</summary>
    public readonly struct UpgradeQuote
    {
        public UpgradeQuote(int levels, long cost, bool affordable, double currentValue = 0, double newValue = 0, long powerGain = 0)
        {
            Levels = levels;
            Cost = cost;
            Affordable = affordable;
            CurrentValue = currentValue;
            NewValue = newValue;
            PowerGain = powerGain;
        }

        public UpgradeQuote WithPreview(double currentValue, double newValue, long powerGain) =>
            new UpgradeQuote(Levels, Cost, Affordable, currentValue, newValue, powerGain);

        /// <summary>The stat's value now.</summary>
        public double CurrentValue { get; }
        /// <summary>The stat's value after buying <see cref="Levels"/> levels.</summary>
        public double NewValue { get; }
        /// <summary>Squad Power gained by this purchase (0 for a class not in the squad).</summary>
        public long PowerGain { get; }

        /// <summary>Levels this purchase would add (for "Max": as many as the wallet covers, at least 1 to show a price).</summary>
        public int Levels { get; }
        public long Cost { get; }
        public bool Affordable { get; }
    }

    /// <summary>What a finished run paid out.</summary>
    public sealed class RunRewards
    {
        public string StageId { get; internal set; }
        public bool Victory { get; internal set; }
        public long Coins { get; internal set; }
        public int Drives { get; internal set; }
        public bool FirstClear { get; internal set; }
        public bool UnlockedEndless { get; internal set; }
        public double Seconds { get; internal set; }
        /// <summary>True when this win beat the stage's previous best time (or was the first win).</summary>
        public bool NewBestTime { get; internal set; }
        public double? PreviousBestSeconds { get; internal set; }

        // Endless runs only (StageId = EndlessPlanner.RunId).
        public bool IsEndless { get; internal set; }
        /// <summary>Waves cleared this Endless run.</summary>
        public int EndlessWaves { get; internal set; }
        public int PreviousBestEndlessWave { get; internal set; }
        public bool NewBestEndlessWave { get; internal set; }
        /// <summary>10-wave milestones passed beyond the previous best (each pays Drives).</summary>
        public int EndlessMilestones { get; internal set; }

        // Commander
        /// <summary>XP this payout gave (first clear, first par, new Endless best).</summary>
        public long Xp { get; internal set; }
        public bool BeatParFirstTime { get; internal set; }
        /// <summary>Levels gained by this payout (0 if none).</summary>
        public int LevelUps { get; internal set; }
    }

    /// <summary>
    /// One save slot's meta state and every rule that changes it: wallet, class unlocks, stat upgrades,
    /// OS upgrades, Power, leader, stage selection, campaign clears and best clear times.
    /// Pure C#: the game wraps it in a service that loads and saves <see cref="Data"/>.
    /// Every change is written straight into <see cref="Data"/>, then <see cref="Changed"/> fires.
    /// </summary>
    public sealed partial class Profile
    {
        /// <summary>Pass as the amount to buy as many levels as the wallet covers.</summary>
        public const int BuyMax = int.MaxValue;

        private readonly Dictionary<string, ClassUpgradeLevels> _levels = new Dictionary<string, ClassUpgradeLevels>(StringComparer.Ordinal);

        public Profile(GameCatalog catalog, SaveDataV2 data)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Data = data ?? throw new ArgumentNullException(nameof(data));
            Data.Validate();
            Wallet = new Wallet(Data.coins, Data.drives);
            Wallet.Changed += OnWalletChanged;

            foreach (var def in Catalog.Classes)
            {
                // Classes that cost nothing are always owned (also repairs saves that lost them).
                if (def.UnlockDrives == 0) Data.UnlockClass(def.Id);
                var entry = Data.GetOrCreateClassLevels(def.Id);
                var levels = new ClassUpgradeLevels(def.Id);
                levels.SetLevel(Stat.Attack, entry.attackLevel);
                levels.SetLevel(Stat.Health, entry.healthLevel);
                levels.SetLevel(Stat.Defense, entry.defenseLevel);
                levels.SetLevel(Stat.FireRate, entry.fireRateLevel);
                _levels[def.Id] = levels;
            }

            Campaign = new CampaignRules(Catalog.Campaign, Data.clearedStageIds ?? new List<string>());
            if (string.IsNullOrEmpty(Data.leaderClassId) || !IsUnlocked(Data.leaderClassId))
                Data.leaderClassId = Squad.Count > 0 ? Squad[0] : null;
            if (!IsSelectable(Data.selectedStageId))
                Data.selectedStageId = (Campaign.GetNextStage() ?? Campaign.Stages[Campaign.Stages.Count - 1]).Id;
            InitCommander();
        }

        /// <summary>Fires on every change, including plain coin/Drive gains (e.g. patrol kills). Saving can wait a few seconds.</summary>
        public event Action Changed;

        /// <summary>
        /// Fires (after <see cref="Changed"/>) for changes that should be saved straight away: purchases,
        /// unlocks, run payouts, settings. Plain currency gains don't raise it.
        /// </summary>
        public event Action ImportantChanged;

        public GameCatalog Catalog { get; }
        public SaveDataV2 Data { get; }
        public Wallet Wallet { get; }
        public CampaignRules Campaign { get; }

        public long Coins => Wallet.Coins;
        public long Drives => Wallet.Drives;

        // ---------------- classes ----------------

        public bool IsUnlocked(string classId) => Catalog.GetClass(classId) != null && Data.IsClassUnlocked(classId);

        /// <summary>Drives needed to unlock a class (0 for starting classes).</summary>
        public int UnlockCost(string classId) => Catalog.GetClass(classId)?.UnlockDrives ?? 0;

        // ---------------- tutorial ----------------

        public bool IsFirstTime => !Data.tutorialDone;

        /// <summary>A brand-new save with the catalog's starting coins.</summary>
        public static SaveDataV2 NewSave(GameCatalog catalog, DateTime utcNow)
        {
            var data = SaveDataV2.CreateNew(utcNow);
            data.coins = catalog?.StartingCoins ?? 0;
            return data;
        }

        public bool HasSeenIntro(string introId) =>
            !string.IsNullOrEmpty(introId) && Data.introsSeen != null && Data.introsSeen.Contains(introId);

        /// <summary>Records a first-visit intro as seen. Returns false if it already was.</summary>
        public bool MarkIntroSeen(string introId)
        {
            if (string.IsNullOrEmpty(introId) || HasSeenIntro(introId)) return false;
            (Data.introsSeen ??= new List<string>()).Add(introId);
            RaiseChanged();
            return true;
        }

        /// <summary>Shows every first-visit intro again (Settings › Gameplay › Tutorial hints › replay). Returns how many were reset.</summary>
        public int ResetIntros()
        {
            int count = Data.introsSeen?.Count ?? 0;
            if (count == 0) return 0;
            Data.introsSeen.Clear();
            RaiseChanged();
            return count;
        }

        public void CompleteTutorial()
        {
            if (Data.tutorialDone) return;
            Data.tutorialDone = true;
            RaiseChanged();
        }

        public bool TryUnlockClass(string classId)
        {
            var def = Catalog.GetClass(classId);
            if (def == null || IsUnlocked(classId)) return false;
            if (def.UnlockDrives > 0 && !Wallet.TrySpendDrives(def.UnlockDrives)) return false;
            Data.UnlockClass(classId);
            if (string.IsNullOrEmpty(Data.leaderClassId)) Data.leaderClassId = classId;
            RaiseChanged();
            return true;
        }

        /// <summary>Ships deployed in a run: unlocked classes in catalog order, at most <see cref="GameCatalog.MaxSquadSize"/>.</summary>
        public IReadOnlyList<string> Squad
        {
            get
            {
                var squad = new List<string>();
                foreach (var def in Catalog.Classes)
                {
                    if (squad.Count >= GameCatalog.MaxSquadSize) break;
                    if (Data.IsClassUnlocked(def.Id)) squad.Add(def.Id);
                }
                return squad;
            }
        }

        public string Leader => Data.leaderClassId;

        public bool SetLeader(string classId)
        {
            if (!IsUnlocked(classId) || Data.leaderClassId == classId) return false;
            Data.leaderClassId = classId;
            RaiseChanged();
            return true;
        }

        // ---------------- battle orders ----------------

        public ShipStance GetStance(string classId) => OrdersOf(classId).stance is int s && Enum.IsDefined(typeof(ShipStance), s)
            ? (ShipStance)s : ShipTactics.DefaultOrders(classId).stance;

        public TargetPriority GetPriority(string classId) => OrdersOf(classId).priority is int p && Enum.IsDefined(typeof(TargetPriority), p)
            ? (TargetPriority)p : ShipTactics.DefaultOrders(classId).priority;

        public bool SetStance(string classId, ShipStance stance)
        {
            if (Catalog.GetClass(classId) == null || GetStance(classId) == stance) return false;
            OrdersOf(classId).stance = (int)stance;
            RaiseChanged();
            return true;
        }

        public bool SetPriority(string classId, TargetPriority priority)
        {
            if (Catalog.GetClass(classId) == null || GetPriority(classId) == priority) return false;
            OrdersOf(classId).priority = (int)priority;
            RaiseChanged();
            return true;
        }

        private ShipOrdersEntry OrdersOf(string classId)
        {
            Data.shipOrders ??= new List<ShipOrdersEntry>();
            foreach (var e in Data.shipOrders)
                if (e != null && e.classId == classId) return e;
            var (stance, priority) = ShipTactics.DefaultOrders(classId);
            var created = new ShipOrdersEntry(classId, (int)stance, (int)priority);
            Data.shipOrders.Add(created);
            return created;
        }

        // ---------------- stat upgrades ----------------

        public int GetLevel(string classId, Stat stat) => LevelsOf(classId).GetLevel(stat);

        public double GetStat(string classId, Stat stat) => Catalog.GetClass(classId).Table.GetValue(stat, LevelsOf(classId));

        public ShipStats GetShipStats(string classId) => new ShipStats(
            GetStat(classId, Stat.Attack), GetStat(classId, Stat.Health),
            GetStat(classId, Stat.Defense), GetStat(classId, Stat.FireRate));

        /// <summary>Price of the next <paramref name="amount"/> levels, with the value after and the Power gained.</summary>
        public UpgradeQuote QuoteUpgrade(string classId, Stat stat, int amount)
        {
            var curve = Catalog.GetClass(classId)?.Table.GetCurve(stat) ?? throw new ArgumentException($"Unknown class '{classId}'.", nameof(classId));
            int level = LevelsOf(classId).GetLevel(stat);
            var quote = Quote(curve, level, amount);
            long gain = ((List<string>)Squad).Contains(classId) ? PowerWith(classId, stat, level + quote.Levels) - Power : 0;
            return quote.WithPreview(curve.ValueAt(level), curve.ValueAt(level + quote.Levels), Math.Max(0, gain));
        }

        /// <summary>A stat's value at any level (for previews).</summary>
        public double StatAt(string classId, Stat stat, int level) => Catalog.GetClass(classId).Table.GetCurve(stat).ValueAt(level);

        public bool TryUpgrade(string classId, Stat stat, int amount)
        {
            if (!IsUnlocked(classId)) return false;
            var quote = QuoteUpgrade(classId, stat, amount);
            if (!quote.Affordable || !Wallet.TrySpendCoins(quote.Cost)) return false;

            var levels = LevelsOf(classId);
            int level = levels.GetLevel(stat) + quote.Levels;
            levels.SetLevel(stat, level);
            Data.GetOrCreateClassLevels(classId).SetFrom(stat, level);
            RaiseChanged();
            return true;
        }

        // ---------------- OS ----------------

        public int GetOsLevel(OsUpgrade stat) => stat == OsUpgrade.Health ? Data.osHealthLevel : Data.osRegenLevel;

        public double OsMaxHealth => Catalog.OsHealth.ValueAt(Data.osHealthLevel);
        public double OsRegen => Catalog.OsRegen.ValueAt(Data.osRegenLevel);

        public UpgradeQuote QuoteOs(OsUpgrade stat, int amount)
        {
            var curve = Catalog.OsCurve(stat);
            int level = GetOsLevel(stat);
            var quote = Quote(curve, level, amount);
            long gain = stat == OsUpgrade.Health ? PowerWithOsHealth(curve.ValueAt(level + quote.Levels)) - Power : 0;
            return quote.WithPreview(curve.ValueAt(level), curve.ValueAt(level + quote.Levels), Math.Max(0, gain));
        }

        public double OsAt(OsUpgrade stat, int level) => Catalog.OsCurve(stat).ValueAt(level);

        public bool TryUpgradeOs(OsUpgrade stat, int amount)
        {
            var quote = QuoteOs(stat, amount);
            if (!quote.Affordable || !Wallet.TrySpendCoins(quote.Cost)) return false;
            if (stat == OsUpgrade.Health) Data.osHealthLevel += quote.Levels;
            else Data.osRegenLevel += quote.Levels;
            RaiseChanged();
            return true;
        }

        // ---------------- Power ----------------

        public long Power => PowerWith(null, Stat.Attack, 0);

        /// <summary>Power of a save slot that isn't loaded (slot cards). Reads <paramref name="data"/> as a throwaway copy.</summary>
        public static long ComputePower(GameCatalog catalog, SaveDataV2 data) => new Profile(catalog, data).Power;

        private long PowerWith(string overrideClass, Stat overrideStat, int overrideLevel)
        {
            var ships = new List<ShipStats>();
            foreach (var id in Squad)
            {
                if (id != overrideClass) { ships.Add(GetShipStats(id)); continue; }
                var table = Catalog.GetClass(id).Table;
                double Value(Stat s) => s == overrideStat ? table.GetCurve(s).ValueAt(overrideLevel) : GetStat(id, s);
                ships.Add(new ShipStats(Value(Stat.Attack), Value(Stat.Health), Value(Stat.Defense), Value(Stat.FireRate)));
            }
            return PowerCalculator.Calculate(ships, OsMaxHealth, Catalog.Weights);
        }

        private long PowerWithOsHealth(double osHealth)
        {
            var ships = new List<ShipStats>();
            foreach (var id in Squad) ships.Add(GetShipStats(id));
            return PowerCalculator.Calculate(ships, osHealth, Catalog.Weights);
        }

        // ---------------- campaign ----------------

        public string SelectedStageId => Data.selectedStageId;

        public long RecommendedPower(string stageId) => Campaign.HasStage(stageId) ? Campaign.GetStage(stageId).RecommendedPower : 0;
        public int FirstClearDrives(string stageId) => Campaign.HasStage(stageId) ? Campaign.GetStage(stageId).FirstClearDrives : 0;
        public bool IsBossStage(string stageId) => Campaign.HasStage(stageId) && Campaign.GetStage(stageId).IsBoss;
        /// <summary>Par time (seconds) of a campaign stage: the expected clear time at recommended Power.</summary>
        public double ParSeconds(string stageId)
        {
            int n = CampaignCatalog.StageNumber(stageId);
            return n > 0 ? StagePlanner.Build(n).ParSeconds : 0;
        }

        public bool SelectStage(string stageId)
        {
            if (!IsSelectable(stageId) || Data.selectedStageId == stageId) return false;
            Data.selectedStageId = stageId;
            RaiseChanged();
            return true;
        }

        /// <summary>Fastest winning clear in seconds, or null if the stage was never won.</summary>
        public double? BestSeconds(string stageId)
        {
            if (Data.stageBestTimes == null) return null;
            foreach (var e in Data.stageBestTimes)
                if (e != null && e.stageId == stageId) return e.bestSeconds;
            return null;
        }

        /// <summary>
        /// Pays out a finished run. Coins are kept whatever the outcome. A win also records the clear
        /// (first-clear Drives) and the best time, and moves the selection to the next stage on a first clear.
        /// </summary>
        /// <param name="coinsAlreadyPaid">
        /// True when the run paid its kill coins into the wallet as they were earned (so the coin
        /// counter grows during the run): <paramref name="coins"/> is then only reported, not added again.
        /// </param>
        public RunRewards ApplyRun(string stageId, bool victory, long coins, double seconds, bool coinsAlreadyPaid = false)
        {
            var rewards = new RunRewards { StageId = stageId, Victory = victory, Seconds = Math.Max(0, seconds) };
            if (coins > 0)
            {
                if (!coinsAlreadyPaid) Wallet.AddCoins(coins);
                rewards.Coins = coins;
            }

            if (victory && Campaign.HasStage(stageId) && Campaign.IsStageUnlocked(stageId))
            {
                var clear = Campaign.ApplyClear(stageId);
                if (clear.IsFirstClear)
                {
                    rewards.FirstClear = true;
                    rewards.Drives = clear.DrivesAwarded;
                    rewards.UnlockedEndless = clear.UnlockedEndless;
                    if (clear.DrivesAwarded > 0) Wallet.AddDrives(clear.DrivesAwarded);
                    rewards.Xp += Commander.XpPerStageNumber * CampaignCatalog.StageNumber(stageId);
                    Data.clearedStageIds = Campaign.ExportClearedStageIds();
                    var next = Campaign.GetNextStage();
                    if (next != null) Data.selectedStageId = next.Id;
                }

                rewards.PreviousBestSeconds = BestSeconds(stageId);
                if (rewards.PreviousBestSeconds is not double best || rewards.Seconds < best)
                {
                    SetBest(stageId, rewards.Seconds);
                    rewards.NewBestTime = true;
                }
                // First win under par: XP once per stage.
                if (rewards.Seconds <= ParSeconds(stageId) && !Data.parBeatenStageIds.Contains(stageId))
                {
                    Data.parBeatenStageIds.Add(stageId);
                    rewards.BeatParFirstTime = true;
                    rewards.Xp += Commander.XpForPar;
                }
                Data.completedFirstRun = true;
            }

            if (rewards.Xp > 0) rewards.LevelUps = GrantXp(rewards.Xp);
            RaiseChanged();
            return rewards;
        }

        // ---------------- helpers ----------------

        /// <summary>
        /// Deploy targets: unlocked stages not cleared yet (in practice the next stage). Cleared stages
        /// are patrol-only (see <see cref="SetPatrolStage"/>).
        /// </summary>
        public bool IsDeployable(string stageId) =>
            !string.IsNullOrEmpty(stageId) && Campaign.HasStage(stageId) && Campaign.IsStageUnlocked(stageId) && !Campaign.IsStageCleared(stageId);

        // ---------------- Endless ----------------

        /// <summary>Endless opens once 1-10 is cleared.</summary>
        public bool IsEndlessUnlocked => Campaign.IsEndlessUnlocked();
        public int BestEndlessWave => Math.Max(0, Data.bestEndlessWave);

        /// <summary>
        /// Pays out an Endless run that ended (defeat or retreat) after clearing <paramref name="wavesCleared"/> waves.
        /// A new best records it; each new 10-wave milestone beyond the previous best pays
        /// <see cref="EndlessPlanner.DrivesPerMilestone"/> Drives. Coins as in <see cref="ApplyRun"/>.
        /// </summary>
        public RunRewards ApplyEndlessRun(int wavesCleared, long coins, double seconds, bool coinsAlreadyPaid = false)
        {
            var rewards = new RunRewards
            {
                StageId = EndlessPlanner.RunId,
                IsEndless = true,
                Seconds = Math.Max(0, seconds),
                EndlessWaves = Math.Max(0, wavesCleared),
                PreviousBestEndlessWave = BestEndlessWave,
            };
            if (coins > 0)
            {
                if (!coinsAlreadyPaid) Wallet.AddCoins(coins);
                rewards.Coins = coins;
            }
            if (IsEndlessUnlocked)
            {
                var m = CtrlZed.Logic.Idle.EndlessMilestones.GetDrivesForRun(BestEndlessWave, rewards.EndlessWaves,
                    EndlessPlanner.MilestoneEvery, EndlessPlanner.DrivesPerMilestone);
                rewards.EndlessMilestones = m.MilestonesCrossed;
                rewards.Drives = m.Drives;
                if (m.Drives > 0) Wallet.AddDrives(m.Drives);
                if (m.IsNewBest)
                {
                    rewards.Xp += Commander.XpPerEndlessWave * (m.NewBest - BestEndlessWave);
                    Data.bestEndlessWave = m.NewBest;
                    rewards.NewBestEndlessWave = true;
                }
            }
            if (rewards.Xp > 0) rewards.LevelUps = GrantXp(rewards.Xp);
            RaiseChanged();
            return rewards;
        }

        /// <summary>False once every campaign stage is cleared (then only patrol, and Endless later).</summary>
        public bool CanDeploy => Campaign.GetNextStage() != null;

        private bool IsSelectable(string stageId) => IsDeployable(stageId);

        private ClassUpgradeLevels LevelsOf(string classId)
        {
            if (classId != null && _levels.TryGetValue(classId, out var l)) return l;
            throw new ArgumentException($"Unknown class '{classId}'.", nameof(classId));
        }

        private UpgradeQuote Quote(GrowthCurve curve, int level, int amount)
        {
            if (amount < 1) throw new ArgumentOutOfRangeException(nameof(amount));
            long wallet = Wallet.Coins;
            long total = 0;
            int bought = 0;

            if (amount == BuyMax)
            {
                // As many as the wallet covers; if none, quote one level so the UI can show its price.
                while (bought < 10000)
                {
                    long next = curve.CostAt(level + bought);
                    if (next == long.MaxValue || total > wallet - next) break;
                    total += next;
                    bought++;
                }
                if (bought == 0) return new UpgradeQuote(1, curve.CostAt(level), false);
                return new UpgradeQuote(bought, total, true);
            }

            for (; bought < amount; bought++)
            {
                long next = curve.CostAt(level + bought);
                if (next == long.MaxValue || total > long.MaxValue - next) return new UpgradeQuote(amount, long.MaxValue, false);
                total += next;
            }
            return new UpgradeQuote(amount, total, total <= wallet);
        }

        private void SetBest(string stageId, double seconds)
        {
            Data.stageBestTimes ??= new List<StageTimeEntry>();
            foreach (var e in Data.stageBestTimes)
            {
                if (e != null && e.stageId == stageId) { e.bestSeconds = seconds; return; }
            }
            Data.stageBestTimes.Add(new StageTimeEntry(stageId, seconds));
        }

        private void OnWalletChanged()
        {
            // Career: lifetime earned and spent coins, from the change since the last update.
            long delta = Wallet.Coins - Data.coins;
            if (delta > 0) Data.lifetimeCoins += delta;
            else if (delta < 0) Data.coinsSpent -= delta;
            Data.coins = Wallet.Coins;
            Data.drives = Wallet.Drives;
            Changed?.Invoke(); // routine: a purchase that spent this also raises ImportantChanged
            CheckAchievements();
        }

        // ---------------- OS perks ----------------

        public IReadOnlyList<PerkDef> Perks => Catalog.Perks;
        public bool IsPerkUnlocked(string perkId) => Catalog.GetPerk(perkId) != null && Data.IsPerkUnlocked(perkId);

        /// <summary>Can be bought: its required stage is unlocked.</summary>
        public bool IsPerkAvailable(string perkId)
        {
            var perk = Catalog.GetPerk(perkId);
            return perk != null && (string.IsNullOrEmpty(perk.RequiredStageId) || Campaign.IsStageUnlocked(perk.RequiredStageId));
        }

        public bool TryUnlockPerk(string perkId)
        {
            var perk = Catalog.GetPerk(perkId);
            if (perk == null || IsPerkUnlocked(perkId) || !IsPerkAvailable(perkId)) return false;
            if (!Wallet.TrySpendDrives(perk.CostDrives)) return false;
            Data.UnlockPerk(perkId);
            RaiseChanged();
            return true;
        }

        /// <summary>The battle effect of every unlocked perk (applied at run start).</summary>
        public PerkEffects GetPerkEffects()
        {
            var active = new List<PerkDef>();
            foreach (var p in Catalog.Perks) if (Data.IsPerkUnlocked(p.Id)) active.Add(p);
            return new PerkEffects(active);
        }

        // ---------------- offline earnings ----------------

        /// <summary>Coins waiting from time away; null when there are none. Set by <see cref="CheckOfflineEarnings"/>.</summary>
        public OfflineEarningsResult? PendingOffline { get; private set; }

        /// <summary>Highest cleared campaign stage number (0 = none). Drives the offline rate.</summary>
        public int FurthestClearedStage
        {
            get
            {
                int best = 0;
                foreach (var id in Data.clearedStageIds ?? new List<string>())
                    best = Math.Max(best, CampaignCatalog.StageNumber(id));
                return best;
            }
        }

        /// <summary>
        /// Stage the hub patrol fights on: the chosen one if it's still cleared, otherwise the furthest
        /// cleared stage. Null until a stage is cleared.
        /// </summary>
        public string PatrolStageId
        {
            get
            {
                if (!string.IsNullOrEmpty(Data.patrolStageId) && Campaign.IsStageCleared(Data.patrolStageId)) return Data.patrolStageId;
                int furthest = FurthestClearedStage;
                return furthest > 0 ? CampaignCatalog.StageId(furthest) : null;
            }
        }

        /// <summary>Picks the patrol stage; only cleared stages. Pass null to follow the furthest clear.</summary>
        public bool SetPatrolStage(string stageId)
        {
            if (stageId != null && !Campaign.IsStageCleared(stageId)) return false;
            if (Data.patrolStageId == stageId) return true;
            Data.patrolStageId = stageId;
            RaiseChanged();
            return true;
        }

        /// <summary>
        /// Coins per minute patrolling the patrol stage at par (coin magnet included); 0 before the
        /// first clear. The patrol itself pays per kill, so the real rate is higher with more Power.
        /// </summary>
        public double PatrolCoinsPerMinute
        {
            get
            {
                int n = CampaignCatalog.StageNumber(PatrolStageId);
                return n > 0 ? StagePlanner.Build(n).CoinsPerMinuteAtPar() * GetPerkEffects().CoinMultiplier : 0;
            }
        }

        /// <summary>Offline rate: a share of the patrol rate (<see cref="GameCatalog.OfflineShareOfPatrol"/>) plus the Endless part.</summary>
        public double OfflineCoinsPerMinute =>
            PatrolCoinsPerMinute * Catalog.OfflineShareOfPatrol +
            Math.Max(0, Data.bestEndlessWave) * Catalog.Offline.CoinsPerMinutePerEndlessWave;

        /// <summary>
        /// Works out coins earned since the last save. Call once on load, before anything saves
        /// (saving moves the last-save time). Returns the pending result, or null if there's nothing to collect.
        /// </summary>
        public OfflineEarningsResult? CheckOfflineEarnings(DateTime nowUtc)
        {
            PendingOffline = null;
            if (Data.lastSaveUtcTicks <= 0) return null; // brand-new profile
            var result = OfflineEarningsCalculator.CalculateAtRate(Data.LastSaveUtc(), nowUtc, OfflineCoinsPerMinute, OfflineConfigForRank());
            if (result.HasEarnings) PendingOffline = result;
            return PendingOffline;
        }

        /// <summary>Adds the pending offline coins to the wallet. Returns the coins paid (0 if none).</summary>
        public long CollectOfflineEarnings()
        {
            if (PendingOffline == null) return 0;
            long coins = PendingOffline.Value.Coins;
            PendingOffline = null;
            Data.offlineCollections++;
            Wallet.AddCoins(coins);
            return coins;
        }

        private void RaiseChanged()
        {
            // Unlock achievements first, so one change still raises ImportantChanged once.
            CheckAchievements(raiseImportant: false);
            Changed?.Invoke();
            ImportantChanged?.Invoke();
        }
    }

    internal static class ClassLevelsEntryExtensions
    {
        public static void SetFrom(this ClassLevelsEntry entry, Stat stat, int level)
        {
            switch (stat)
            {
                case Stat.Attack: entry.attackLevel = level; break;
                case Stat.Health: entry.healthLevel = level; break;
                case Stat.Defense: entry.defenseLevel = level; break;
                case Stat.FireRate: entry.fireRateLevel = level; break;
            }
        }
    }
}
