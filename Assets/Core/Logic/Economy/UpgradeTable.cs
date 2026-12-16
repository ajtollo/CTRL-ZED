using System;

namespace CtrlZed.Logic.Economy
{
    /// <summary>The <see cref="GrowthCurve"/> of every <see cref="Stat"/> for one class.</summary>
    public sealed class UpgradeTable
    {
        private readonly GrowthCurve _attack;
        private readonly GrowthCurve _health;
        private readonly GrowthCurve _defense;
        private readonly GrowthCurve _fireRate;

        /// <exception cref="ArgumentNullException">Any curve is null.</exception>
        public UpgradeTable(GrowthCurve attack, GrowthCurve health, GrowthCurve defense, GrowthCurve fireRate)
        {
            _attack = attack ?? throw new ArgumentNullException(nameof(attack));
            _health = health ?? throw new ArgumentNullException(nameof(health));
            _defense = defense ?? throw new ArgumentNullException(nameof(defense));
            _fireRate = fireRate ?? throw new ArgumentNullException(nameof(fireRate));
        }

        /// <summary>Curve used by <paramref name="stat"/>.</summary>
        public GrowthCurve GetCurve(Stat stat)
        {
            switch (stat)
            {
                case Stat.Attack: return _attack;
                case Stat.Health: return _health;
                case Stat.Defense: return _defense;
                case Stat.FireRate: return _fireRate;
                default: throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown stat.");
            }
        }

        /// <summary>Current value of <paramref name="stat"/> for the given levels.</summary>
        public double GetValue(Stat stat, ClassUpgradeLevels levels)
        {
            if (levels == null) throw new ArgumentNullException(nameof(levels));
            return GetCurve(stat).ValueAt(levels.GetLevel(stat));
        }

        /// <summary>Coin cost of the next level of <paramref name="stat"/>.</summary>
        public long GetCost(Stat stat, ClassUpgradeLevels levels)
        {
            if (levels == null) throw new ArgumentNullException(nameof(levels));
            return GetCurve(stat).CostAt(levels.GetLevel(stat));
        }
    }
}
