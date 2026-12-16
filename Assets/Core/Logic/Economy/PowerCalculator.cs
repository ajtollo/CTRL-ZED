using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Economy
{
    /// <summary>Weights of the Power formula (tuned in a PowerConfig asset). All must be finite and &gt;= 0.</summary>
    public readonly struct PowerWeights
    {
        public readonly double Attack;
        public readonly double Health;
        public readonly double Defense;
        public readonly double OsHealth;

        public PowerWeights(double attack, double health, double defense, double osHealth)
        {
            Attack = attack;
            Health = health;
            Defense = defense;
            OsHealth = osHealth;
        }
    }

    /// <summary>Final combat stats of one ship. All must be finite and &gt;= 0.</summary>
    public readonly struct ShipStats
    {
        public readonly double Attack;
        public readonly double Health;
        public readonly double Defense;
        /// <summary>Shots per second.</summary>
        public readonly double FireRate;

        public ShipStats(double attack, double health, double defense, double fireRate)
        {
            Attack = attack;
            Health = health;
            Defense = defense;
            FireRate = fireRate;
        }
    }

    /// <summary>
    /// Squad Power: Σ ships (ATK × fireRate × wA + HP × wH + DEF × wD) + osHP × wO,
    /// rounded half away from zero and clamped to <see cref="long.MaxValue"/>.
    /// </summary>
    public static class PowerCalculator
    {
        private const double LongLimit = 9223372036854775807.0;

        /// <exception cref="ArgumentNullException"><paramref name="ships"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Any stat or weight is negative or not finite.</exception>
        public static long Calculate(IReadOnlyList<ShipStats> ships, double osHealth, PowerWeights weights)
        {
            if (ships == null) throw new ArgumentNullException(nameof(ships));
            RequireNonNegative(weights.Attack, "weights.Attack");
            RequireNonNegative(weights.Health, "weights.Health");
            RequireNonNegative(weights.Defense, "weights.Defense");
            RequireNonNegative(weights.OsHealth, "weights.OsHealth");
            RequireNonNegative(osHealth, nameof(osHealth));

            double total = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                ShipStats s = ships[i];
                RequireNonNegative(s.Attack, "ships[" + i + "].Attack");
                RequireNonNegative(s.Health, "ships[" + i + "].Health");
                RequireNonNegative(s.Defense, "ships[" + i + "].Defense");
                RequireNonNegative(s.FireRate, "ships[" + i + "].FireRate");
                total += s.Attack * s.FireRate * weights.Attack
                       + s.Health * weights.Health
                       + s.Defense * weights.Defense;
            }
            total += osHealth * weights.OsHealth;

            if (double.IsInfinity(total) || total >= LongLimit) return long.MaxValue;
            return (long)Math.Round(total, MidpointRounding.AwayFromZero);
        }

        private static void RequireNonNegative(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw new ArgumentOutOfRangeException(name, value, "Value must be finite and >= 0.");
        }
    }
}
