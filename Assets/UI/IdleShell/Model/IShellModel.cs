using System;
using System.Collections.Generic;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Everything the idle shell reads and asks for. The UI never touches game systems directly.
    /// <see cref="StubShellModel"/> runs it on the pure logic layer today; a game-side adapter
    /// replaces it once the Phase 2+ services exist (see IMPLEMENTATION_PLAN.md).
    /// </summary>
    public interface IShellModel
    {
        /// <summary>Raised after any change to currencies, levels, unlocks or the selected stage.</summary>
        event Action Changed;

        /// <summary>Raised once when a run ends, with what was earned.</summary>
        event Action<RunResult> RunEnded;

        // ---- save slots / session ----
        IReadOnlyList<SaveSlotView> GetSaveSlots();
        void LoadSlot(int index);
        void SaveAndUnload();
        int ActiveSlot { get; }
        /// <summary>When the active slot was last written to disk (null with no slot loaded).</summary>
        DateTime? LastSavedUtc { get; }
        bool IsFirstTime { get; }
        void CompleteTutorial();
        /// <summary>First-visit tips per tab ("tab.squad", ...), saved per slot.</summary>
        bool IsIntroSeen(string introId);
        void MarkIntroSeen(string introId);

        /// <summary>Earnings since the last session, or null when there is nothing to collect.</summary>
        OfflineView PendingOfflineEarnings { get; }
        void CollectOfflineEarnings();

        // ---- wallet / power ----
        long Coins { get; }
        long Drives { get; }
        long Power { get; }
        double IdleCoinsPerMinute { get; }

        // ---- squad & upgrades ----
        IReadOnlyList<ClassView> GetClasses();
        IReadOnlyList<StatView> GetStats(ShipClass shipClass, BuyAmount amount);
        IReadOnlyList<SkillView> GetSkills(ShipClass shipClass);
        bool TryUpgradeStat(ShipClass shipClass, Stat stat, BuyAmount amount);
        bool TryUpgradeSkill(ShipClass shipClass, int skillIndex);
        bool TryUnlockClass(ShipClass shipClass);
        void SetLeader(ShipClass shipClass);
        LeaderMode LeaderMode { get; set; }
        /// <summary>Squad orders, per ship. Ships read them live, so they can change mid-run.</summary>
        void SetStance(ShipClass shipClass, ShipStance stance);
        void SetPriority(ShipClass shipClass, TargetPriority priority);
        IReadOnlyList<BestBuyView> GetBestBuys(int count);

        // ---- OS ----
        long OsMaxHp { get; }
        IReadOnlyList<OsStatView> GetOsStats(BuyAmount amount);
        bool TryUpgradeOs(OsStat stat, BuyAmount amount);
        IReadOnlyList<PerkView> GetPerks();
        bool TryUnlockPerk(string perkId);

        // ---- campaign ----
        IReadOnlyList<SectorView> GetCampaign();
        StageView SelectedStage { get; }
        void SelectStage(string stageId);
        bool IsEndlessUnlocked { get; }

        // ---- patrol (hub idle battle) ----
        /// <summary>The cleared stage the squad patrols while in the hub; null until the first clear.</summary>
        StageView PatrolStage { get; }
        /// <summary>Patrol to a cleared stage. Idle income follows the patrol stage.</summary>
        bool SetPatrolStage(string stageId);
        /// <summary>The live patrol battle shown in the hub arena; null with no patrol stage or during a run.</summary>
        RunView Patrol { get; }
        int BestEndlessWave { get; }

        // ---- commander profile ----
        CommanderView GetCommander();
        /// <summary>All achievements, or one group's.</summary>
        IReadOnlyList<AchievementView> GetAchievements(AchievementGroup? group = null);
        bool ClaimAchievement(string id);
        int ClaimAllAchievements();
        bool SetCommanderName(string name);
        /// <summary>Raised when a commander level is reached (new level) and when an achievement unlocks (its name).</summary>
        event Action<int> LevelUp;
        event Action<string> AchievementUnlocked;

        // ---- run ----
        bool IsRunning { get; }
        RunView Run { get; }
        void StartRun();
        void StartEndless();
        void SetRunSpeed(int speed);
        void Retreat();

        /// <summary>Advance the run by scaled time. Fills <paramref name="fx"/> with this tick's events.</summary>
        void Tick(float deltaTime, List<RunFx> fx);
    }
}
