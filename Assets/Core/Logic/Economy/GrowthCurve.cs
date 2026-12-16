using System;

namespace CtrlZed.Logic.Economy
{
    /// <summary>
    /// Linear value curve plus exponential cost curve for one upgradeable stat.
    /// value(level) = baseValue + perLevel * level;
    /// cost(level)  = ceil(baseCost * growth^level), clamped to <see cref="long.MaxValue"/>.
    /// </summary>
    public sealed class GrowthCurve
    {
        // (double)long.MaxValue rounds up to 2^63, which no longer fits in a long.
        private const double LongLimit = 9223372036854775807.0;

        /// <summary>Stat value at level 0.</summary>
        public double BaseValue { get; }

        /// <summary>Value added per level.</summary>
        public double PerLevel { get; }

        /// <summary>Cost of buying level 1 (the cost "at level 0").</summary>
        public double BaseCost { get; }

        /// <summary>Cost multiplier per level; must be &gt;= 1.</summary>
        public double Growth { get; }

        /// <exception cref="ArgumentOutOfRangeException">
        /// Non-finite numbers, negative <paramref name="baseCost"/> or <paramref name="growth"/> below 1.
        /// </exception>
        public GrowthCurve(double baseValue, double perLevel, double baseCost, double growth)
        {
            RequireFinite(baseValue, nameof(baseValue));
            RequireFinite(perLevel, nameof(perLevel));
            RequireFinite(baseCost, nameof(baseCost));
            RequireFinite(growth, nameof(growth));
            if (baseCost < 0) throw new ArgumentOutOfRangeException(nameof(baseCost), baseCost, "Base cost must be >= 0.");
            if (growth < 1) throw new ArgumentOutOfRangeException(nameof(growth), growth, "Growth must be >= 1.");

            BaseValue = baseValue;
            PerLevel = perLevel;
            BaseCost = baseCost;
            Growth = growth;
        }

        /// <summary>Stat value at <paramref name="level"/> (level &gt;= 0).</summary>
        public double ValueAt(int level)
        {
            RequireLevel(level);
            return BaseValue + PerLevel * level;
        }

        /// <summary>
        /// Coin cost to go from <paramref name="level"/> to level + 1, rounded up.
        /// Returns <see cref="long.MaxValue"/> when the true cost does not fit in a long.
        /// </summary>
        public long CostAt(int level)
        {
            RequireLevel(level);
            double raw = BaseCost * Math.Pow(Growth, level);
            if (double.IsNaN(raw) || raw >= LongLimit) return long.MaxValue;

            // Trim floating-point noise (e.g. 100 * 1.1^2 = 121.00000000000002) before rounding up.
            double cost = Math.Ceiling(Math.Round(raw, 6));
            return cost >= LongLimit ? long.MaxValue : (long)cost;
        }

        private static void RequireLevel(int level)
        {
            if (level < 0) throw new ArgumentOutOfRangeException(nameof(level), level, "Level must be >= 0.");
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(name, value, "Value must be a finite number.");
        }
    }
}
