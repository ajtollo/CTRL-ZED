using System;

namespace CtrlZed.Logic.Idle
{
    /// <summary>
    /// Tuning values for offline earnings (IMPLEMENTATION_PLAN task 4.3).
    /// Rate per minute = furthestClearedStageIndex * CoinsPerMinutePerStage
    ///                 + bestEndlessWave * CoinsPerMinutePerEndlessWave.
    /// </summary>
    public sealed class OfflineEarningsConfig
    {
        /// <summary>Default offline cap from the plan's defaults table.</summary>
        public static readonly TimeSpan DefaultMaxDuration = TimeSpan.FromHours(8);

        /// <summary>Longest away time that is credited. Must be positive.</summary>
        public TimeSpan MaxDuration { get; set; } = DefaultMaxDuration;

        /// <summary>Coins per minute for each campaign stage cleared. Must be &gt;= 0.</summary>
        public double CoinsPerMinutePerStage { get; set; } = 1.0;

        /// <summary>Coins per minute for each wave of the best Endless run. Must be &gt;= 0.</summary>
        public double CoinsPerMinutePerEndlessWave { get; set; } = 0.5;

        /// <summary>
        /// Away time below this (in seconds) awards nothing, so quick restarts
        /// and app switches do not trigger a popup. Must be &gt;= 0.
        /// </summary>
        public double MinimumAwaySeconds { get; set; } = 60.0;

        /// <summary>Throws <see cref="ArgumentException"/> if any value is out of range.</summary>
        public void Validate()
        {
            if (MaxDuration <= TimeSpan.Zero)
                throw new ArgumentException("MaxDuration must be positive.", nameof(MaxDuration));
            if (double.IsNaN(CoinsPerMinutePerStage) || double.IsInfinity(CoinsPerMinutePerStage) || CoinsPerMinutePerStage < 0)
                throw new ArgumentException("CoinsPerMinutePerStage must be a finite value >= 0.", nameof(CoinsPerMinutePerStage));
            if (double.IsNaN(CoinsPerMinutePerEndlessWave) || double.IsInfinity(CoinsPerMinutePerEndlessWave) || CoinsPerMinutePerEndlessWave < 0)
                throw new ArgumentException("CoinsPerMinutePerEndlessWave must be a finite value >= 0.", nameof(CoinsPerMinutePerEndlessWave));
            if (double.IsNaN(MinimumAwaySeconds) || double.IsInfinity(MinimumAwaySeconds) || MinimumAwaySeconds < 0)
                throw new ArgumentException("MinimumAwaySeconds must be a finite value >= 0.", nameof(MinimumAwaySeconds));
        }
    }
}
