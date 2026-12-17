using System;
using System.Collections.Generic;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;

namespace CtrlZed.UI.IdleShell
{
    public enum ShipClass { Defender = 0, Enforcer = 1, Analyst = 2, Hacker = 3 }

    public enum ShellTab { Upgrades = 0, Squad = 1, Os = 2, Campaign = 3 }

    public enum LeaderMode { HoldCenter = 0, CircleOs = 1, Chase = 2 }

    public enum OsStat { MaxHp = 0, Regen = 1 }

    public enum RunEndReason { Victory, Defeat, Retreat }

    /// <summary>Buy amount for the ×1 / ×10 / MAX selector.</summary>
    public enum BuyAmount { One = 1, Ten = 10, Max = int.MaxValue }

    public sealed class SaveSlotView
    {
        public int Index;
        public bool IsEmpty;
        public string StageLabel;
        public long Power;
        public string LastPlayed;
    }

    public sealed class ClassView
    {
        public ShipClass Class;
        public string Name;
        public string Role;
        public bool Unlocked;
        public bool IsLeader;
        public int UnlockCostDrives;
        public bool CanAffordUnlock;
        public string[] SkillNames;
        public ShipStance Stance;            // squad order: how far the ship goes to fight
        public TargetPriority Priority;      // squad order: what it shoots first
    }

    public sealed class StatView
    {
        public Stat Stat;
        public string Name;
        public int Level;
        public string Current;
        public string Next;
        public int Count;          // how many levels the selected amount buys
        public long Cost;          // total coins for Count levels (0 when Count is 0)
        public bool Affordable;
        public long PowerGain;
        public string Effect;
    }

    public sealed class OsStatView
    {
        public OsStat Stat;
        public string Name;
        public int Level;
        public string Current;
        public string Next;
        public int Count;
        public long Cost;
        public bool Affordable;
        public long PowerGain;
        public string Effect;
    }

    public sealed class SkillView
    {
        public string Name;
        public string Rule;
        public int Level;
        public int NextCostDrives;
        public bool Affordable;
    }

    public sealed class PerkView
    {
        public string Id;
        public string Name;
        public string Description;
        public bool Unlocked;
        public bool Available;      // false until its sector is reached
        public int CostDrives;
        public bool Affordable;
    }

    public sealed class StageView
    {
        public string Id;
        public string Label;        // "1-4"
        public string SectorId;
        public bool IsBoss;
        public bool Cleared;
        public bool Unlocked;
        public bool IsSelected;
        public bool IsPatrol;       // the stage the squad patrols in the hub
        public long RecommendedPower;
        public int FirstClearDrives;
        public double ParSeconds;           // expected clear time at recommended Power
        public double? BestSeconds;         // fastest win, null if never won
    }

    public sealed class SectorView
    {
        public string Id;
        public string Name;
        public string EnemyName;
        public string EnemyClass;   // USS class suffix, e.g. "spyware"
        public bool Unlocked;
        public List<StageView> Stages = new List<StageView>();
    }

    public sealed class OfflineView
    {
        public long Coins;
        public TimeSpan Away;
        public TimeSpan Cap;
        public double CoinsPerMinute;
        public bool WasCapped;
    }

    public sealed class RunShipView
    {
        public ShipClass Class;
        public float X;     // arena space, -1..1 (0 = core)
        public float Y;
        public float Hp01;
        public bool Down;
        public string[] SkillNames;
        public float[] SkillCooldown01;  // 0 = ready
    }

    public sealed class RunEnemyView
    {
        public int Id;
        public string EnemyClass;
        public bool IsBoss;
        public float X;     // arena space, -1..1 (0 = core)
        public float Y;
        public float Hp01;
    }

    /// <summary>An enemy projectile in flight (shooters and siege enemies).</summary>
    public sealed class RunShotView
    {
        public int Id;
        public float X;     // arena space
        public float Y;
        public bool Siege;
    }

    /// <summary>One frame of a run, for the arena, strip and run panel.</summary>
    public sealed class RunView
    {
        public string StageLabel;
        public string SectorName;
        public int Wave;
        public int WaveCount;
        public float WaveProgress01;
        public long OsHp;
        public long OsMaxHp;
        public float BreachSeconds;
        public int Speed;
        public long CoinsEarned;
        public int DrivesEarned;
        public int Kills;
        public long Power;
        public long RecommendedPower;
        public float Seconds;       // game time since the run started (not affected by the 1×/2×/3× speed)
        public float ParSeconds;    // 0 for Endless and patrol
        public int PatrolLoop;      // hub patrol only: how many times the stage has looped
        public int PatrolResets;    // hub patrol only: how many times the patrol was overrun and restarted
        public List<RunShipView> Ships = new List<RunShipView>();
        public List<RunEnemyView> Enemies = new List<RunEnemyView>();
        public List<RunShotView> Shots = new List<RunShotView>();
    }

    /// <summary>Things that happened during the last run tick, for one-shot effects.</summary>
    public struct RunFx
    {
        public enum Kind { EnemyKilled, CoreHit, ShipShot, SkillCast, ShipDown, PatrolReset, ShipHit }

        public Kind Type;
        public float X;
        public float Y;
        public long Amount;
        public ShipClass Ship;
        public string Text;
        public bool Boss;       // EnemyKilled: the kill was a boss
    }

    /// <summary>The commander: identity, level and rank, career stats, achievement summary.</summary>
    public sealed class CommanderView
    {
        public string Name;
        public int Slot;                 // 1-based
        public ShipClass AvatarClass;    // the leader ship, shown as the avatar
        public int Level;
        public bool IsMaxLevel;
        public long XpIntoLevel;
        public long XpForNext;           // 0 at the max level
        public string RankLabel;         // "RANGER · II"
        public int RankIndex;            // 0 Recruit … 5 Root (ring colour)
        public double OfflineCapHours;
        public long CoinsForNextLevel;
        // Career
        public DateTime? SinceUtc;
        public long Power;
        public string FurthestStage;     // "1-4", or "—"
        public int StagesCleared;
        public int StageCount;
        public int Ships;
        public int ShipsTotal;
        public int BestEndlessWave;
        public TimeSpan TimePlayed;
        public long TotalKills;
        public long BossKills;
        public long LifetimeCoins;
        // Achievements
        public int AchievementsUnlocked;
        public int AchievementsTotal;
        public int AchievementsClaimable;
        public int NextMilestoneAt;
        public int MilestoneDrives;
    }

    public enum AchievementGroup { Campaign, Squad, Combat, Economy, Secret }

    public sealed class AchievementView
    {
        public string Id;
        public string Name;              // "???" for a secret one still locked
        public string Description;
        public AchievementGroup Group;
        public long Progress;
        public long Target;
        public int Drives;
        public int Xp;
        public bool Unlocked;
        public bool Claimed;
        public bool Hidden;              // secret and still locked
        public bool Claimable => Unlocked && !Claimed;
    }

    public sealed class RunResult
    {
        public RunEndReason Reason;
        public string StageId;
        public string StageLabel;
        public long Coins;
        public int Drives;
        public bool FirstClear;
        public string UnlockedSectorName;
        public long Power;
        public long NextRecommendedPower;  // the goal for the "next" bar
        public string NextStageLabel;
        public double Seconds;              // clear time (game time)
        public double ParSeconds;
        public double? PreviousBestSeconds;
        public bool NewBestTime;
        public bool UnlockedEndless;
        public string NewPatrolStageLabel;  // set when this clear moved the hub patrol forward
        public long Xp;                     // commander XP from this payout (first clear, par, Endless best)
        public int LevelUps;
    }

    /// <summary>A suggested purchase ("best buy") with its power gain.</summary>
    public sealed class BestBuyView
    {
        public ShipClass Class;
        public Stat Stat;
        public string Label;
        public long Cost;
        public long PowerGain;
        public bool Affordable;
    }
}
