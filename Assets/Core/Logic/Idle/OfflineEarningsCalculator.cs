using System;

namespace CtrlZed.Logic.Idle
{
    /// <summary>
    /// Pure offline-earnings formula (IMPLEMENTATION_PLAN task 4.3).
    ///
    /// DateTime kinds: both timestamps are normalised to UTC before subtracting.
    /// <see cref="DateTimeKind.Local"/> is converted with ToUniversalTime();
    /// <see cref="DateTimeKind.Unspecified"/> is assumed to already be UTC
    /// (this is what a round-tripped "lastSaveUtc" string or ticks value usually
    /// produces). Nothing is rejected.
    /// </summary>
    public static class OfflineEarningsCalculator
    {
        public static OfflineEarningsResult Calculate(
            DateTime lastSaveUtc,
            DateTime nowUtc,
            int furthestClearedStageIndex,
            int bestEndlessWave,
            OfflineEarningsConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            config.Validate();

            double rate = GetCoinsPerMinute(furthestClearedStageIndex, bestEndlessWave, config);

            TimeSpan away = ToUtc(nowUtc) - ToUtc(lastSaveUtc);
            if (away < TimeSpan.Zero)
                away = TimeSpan.Zero; // clock moved back: ignore

            if (away.TotalSeconds < config.MinimumAwaySeconds)
                return new OfflineEarningsResult(0, away, TimeSpan.Zero, false, rate);

            bool wasCapped = away > config.MaxDuration;
            TimeSpan credited = wasCapped ? config.MaxDuration : away;

            double raw = credited.TotalMinutes * rate;
            long coins = raw >= long.MaxValue ? long.MaxValue : (long)Math.Floor(raw);
            if (coins < 0) coins = 0;

            return new OfflineEarningsResult(coins, away, credited, wasCapped, rate);
        }

        /// <summary>
        /// Coins per minute. Negative progress values are treated as 0.
        /// </summary>
        /// <summary>Same rules (minimum away time, cap, clock moved back) at a rate the caller works out.</summary>
        public static OfflineEarningsResult CalculateAtRate(DateTime lastSaveUtc, DateTime nowUtc, double coinsPerMinute, OfflineEarningsConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            config.Validate();
            double rate = double.IsNaN(coinsPerMinute) || coinsPerMinute < 0 ? 0 : coinsPerMinute;

            TimeSpan away = ToUtc(nowUtc) - ToUtc(lastSaveUtc);
            if (away < TimeSpan.Zero) away = TimeSpan.Zero;
            if (away.TotalSeconds < config.MinimumAwaySeconds)
                return new OfflineEarningsResult(0, away, TimeSpan.Zero, false, rate);

            bool wasCapped = away > config.MaxDuration;
            TimeSpan credited = wasCapped ? config.MaxDuration : away;
            double raw = credited.TotalMinutes * rate;
            long coins = raw >= long.MaxValue ? long.MaxValue : (long)Math.Floor(raw);
            return new OfflineEarningsResult(Math.Max(0, coins), away, credited, wasCapped, rate);
        }

        public static double GetCoinsPerMinute(int furthestClearedStageIndex, int bestEndlessWave, OfflineEarningsConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            int stages = Math.Max(0, furthestClearedStageIndex);
            int waves = Math.Max(0, bestEndlessWave);
            return stages * config.CoinsPerMinutePerStage + waves * config.CoinsPerMinutePerEndlessWave;
        }

        /// <summary>Local → UTC; Unspecified is assumed UTC; UTC unchanged.</summary>
        public static DateTime ToUtc(DateTime value)
        {
            switch (value.Kind)
            {
                case DateTimeKind.Utc: return value;
                case DateTimeKind.Local: return value.ToUniversalTime();
                default: return DateTime.SpecifyKind(value, DateTimeKind.Utc);
            }
        }
    }
}
