using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Combat
{
    /// <summary>How far a ship goes to fight. Set per ship by the player.</summary>
    public enum ShipStance
    {
        /// <summary>Stays tight on the core and only fights what comes close. Safest; slowest clears.</summary>
        Passive = 0,
        /// <summary>Guards the core and engages enemies in the middle of the arena.</summary>
        Neutral = 1,
        /// <summary>Hunts across the whole arena and fights up close. Fastest clears; takes more hits.</summary>
        Aggressive = 2,
    }

    /// <summary>Which enemies a ship shoots first. Set per ship by the player.</summary>
    public enum TargetPriority
    {
        Nearest = 0,
        /// <summary>Shooters and siege enemies first.</summary>
        Ranged = 1,
        /// <summary>Chargers first (Botnet, Malware): protects the core from leaks.</summary>
        Chargers = 2,
        /// <summary>Siege enemies first (Ransomware shooting the core).</summary>
        Siege = 3,
        /// <summary>Lowest HP first: finishes kills quickly.</summary>
        Weakest = 4,
        /// <summary>Highest HP first: bosses and bruisers.</summary>
        Toughest = 5,
    }

    /// <summary>Distances a stance uses (world units).</summary>
    public readonly struct StanceSettings
    {
        public StanceSettings(double guardRadius, double engageRadius, double keepDistance)
        {
            GuardRadius = guardRadius;
            EngageRadius = engageRadius;
            KeepDistance = keepDistance;
        }

        /// <summary>Radius of the guard slot ring around the core when idle.</summary>
        public double GuardRadius { get; }
        /// <summary>Ships only pick targets within this distance of the core, and don't stray further.</summary>
        public double EngageRadius { get; }
        /// <summary>Preferred distance to keep from the target while firing.</summary>
        public double KeepDistance { get; }
    }

    /// <summary>One enemy as the targeting rule sees it.</summary>
    public readonly struct TargetCandidate
    {
        public TargetCandidate(double distanceToShip, double distanceToCore, EnemyRole role, double hp, bool isBoss = false)
        {
            DistanceToShip = distanceToShip;
            DistanceToCore = distanceToCore;
            Role = role;
            Hp = hp;
            IsBoss = isBoss;
        }

        public double DistanceToShip { get; }
        public double DistanceToCore { get; }
        public EnemyRole Role { get; }
        public double Hp { get; }
        public bool IsBoss { get; }
    }

    public static class ShipTactics
    {
        /// <summary>Enemies this close to the core are shot first whatever the priority, so a stance never ignores a leak.</summary>
        public const double CoreEmergencyRadius = 2.5;

        public static StanceSettings Settings(ShipStance stance) => stance switch
        {
            ShipStance.Passive => new StanceSettings(guardRadius: 2.5, engageRadius: 6, keepDistance: 6),
            ShipStance.Aggressive => new StanceSettings(guardRadius: 4.5, engageRadius: 20, keepDistance: 2.5),
            _ => new StanceSettings(guardRadius: 3, engageRadius: 12, keepDistance: 4),
        };

        /// <summary>
        /// Picks the target index, or -1 if nothing is in reach. Order: enemies about to reach the core,
        /// then enemies matching <paramref name="priority"/>, then the rest; inside a group the nearest
        /// to the ship (or the lowest/highest HP for Weakest/Toughest).
        /// </summary>
        public static int PickTarget(IReadOnlyList<TargetCandidate> candidates, TargetPriority priority, double engageRadius)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            int best = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.DistanceToCore > engageRadius) continue;
                if (best < 0 || Better(c, candidates[best], priority)) best = i;
            }
            return best;
        }

        public static bool Matches(TargetPriority priority, in TargetCandidate c) => priority switch
        {
            TargetPriority.Ranged => c.Role != EnemyRole.Charger,
            TargetPriority.Chargers => c.Role == EnemyRole.Charger,
            TargetPriority.Siege => c.Role == EnemyRole.Siege,
            _ => true,
        };

        private static bool Better(in TargetCandidate a, in TargetCandidate b, TargetPriority priority)
        {
            bool aUrgent = a.DistanceToCore <= CoreEmergencyRadius;
            bool bUrgent = b.DistanceToCore <= CoreEmergencyRadius;
            if (aUrgent != bUrgent) return aUrgent;
            if (aUrgent) return a.DistanceToCore < b.DistanceToCore;

            bool aMatch = Matches(priority, a);
            bool bMatch = Matches(priority, b);
            if (aMatch != bMatch) return aMatch;

            switch (priority)
            {
                case TargetPriority.Weakest when a.Hp != b.Hp: return a.Hp < b.Hp;
                case TargetPriority.Toughest when a.Hp != b.Hp: return a.Hp > b.Hp;
                default: return a.DistanceToShip < b.DistanceToShip;
            }
        }

        /// <summary>Default orders per class, matching each class's role.</summary>
        public static (ShipStance stance, TargetPriority priority) DefaultOrders(string classId) => classId switch
        {
            "defender" => (ShipStance.Passive, TargetPriority.Chargers),
            "enforcer" => (ShipStance.Neutral, TargetPriority.Nearest),
            "analyst" => (ShipStance.Neutral, TargetPriority.Ranged),
            "hacker" => (ShipStance.Aggressive, TargetPriority.Ranged),
            _ => (ShipStance.Neutral, TargetPriority.Nearest),
        };
    }
}
