using System;

namespace CtrlZed.Logic.Combat
{
    /// <summary>How an enemy fights.</summary>
    public enum EnemyRole
    {
        /// <summary>Runs into its target and hits on contact (Botnet, Malware).</summary>
        Charger = 0,
        /// <summary>Stops at range and shoots the nearest ship, or the core if no ship is near (Spyware).</summary>
        Shooter = 1,
        /// <summary>Ignores ships, stops at long range and shoots the OS core (Ransomware).</summary>
        Siege = 2,
    }

    public enum EnemyMove
    {
        Advance,
        Hold,
    }

    /// <summary>
    /// Movement and firing rules for chargers and shooters. Pure logic, so the battle and the
    /// idle-shell stand-in can share it.
    /// </summary>
    public static class EnemyTactics
    {
        /// <summary>A shooter that has to close in stops at this share of its range, so it doesn't jitter at the edge.</summary>
        public const double HoldFraction = 0.85;

        /// <summary>Shooters notice ships a bit beyond their range, so they turn on a ship they can almost hit.</summary>
        public const double AggroMargin = 1.0;

        public static bool IsRanged(EnemyRole role) => role != EnemyRole.Charger;

        /// <summary>Siege enemies never pick ships as targets.</summary>
        public static bool TargetsShips(EnemyRole role) => role != EnemyRole.Siege;

        /// <summary>How close a ship must be before this enemy turns on it instead of the core.</summary>
        public static double AggroRange(EnemyRole role, double baseAggro, double attackRange)
        {
            if (role == EnemyRole.Siege) return 0;
            if (role == EnemyRole.Shooter) return Math.Max(baseAggro, attackRange + AggroMargin);
            return baseAggro;
        }

        /// <summary>
        /// Chargers move until contact (all the way into the core, so they leak). Ranged enemies advance until
        /// <see cref="HoldFraction"/> of their range, then hold until the target is out of range again.
        /// </summary>
        public static EnemyMove Move(EnemyRole role, double distance, double attackRange, double contactStop, bool targetIsCore, bool holding)
        {
            if (!IsRanged(role))
            {
                double stop = targetIsCore ? 0 : contactStop;
                return distance > stop ? EnemyMove.Advance : EnemyMove.Hold;
            }
            double limit = holding ? attackRange : attackRange * HoldFraction;
            return distance > limit ? EnemyMove.Advance : EnemyMove.Hold;
        }

        /// <summary>Ranged enemies fire when the target is within range.</summary>
        public static bool CanFire(EnemyRole role, double distance, double attackRange) =>
            IsRanged(role) && attackRange > 0 && distance <= attackRange;
    }
}
