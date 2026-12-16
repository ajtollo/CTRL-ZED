using System;

namespace CtrlZed.Logic.Idle
{
    /// <summary>Outcome of <see cref="OfflineEarningsCalculator.Calculate"/>.</summary>
    public readonly struct OfflineEarningsResult
    {
        public OfflineEarningsResult(long coins, TimeSpan awayTime, TimeSpan cappedTime, bool wasCapped, double coinsPerMinute)
        {
            Coins = coins;
            AwayTime = awayTime;
            CappedTime = cappedTime;
            WasCapped = wasCapped;
            CoinsPerMinute = coinsPerMinute;
        }

        /// <summary>Coins to grant (rounded down, never negative).</summary>
        public long Coins { get; }

        /// <summary>Real time away, clamped to zero if the clock went backwards.</summary>
        public TimeSpan AwayTime { get; }

        /// <summary>
        /// Time actually credited: AwayTime clamped to the cap. Zero when AwayTime
        /// is below the minimum away time (nothing is credited then).
        /// </summary>
        public TimeSpan CappedTime { get; }

        /// <summary>True if AwayTime exceeded the cap.</summary>
        public bool WasCapped { get; }

        /// <summary>The per-minute rate that was used.</summary>
        public double CoinsPerMinute { get; }

        /// <summary>True if anything should be granted / shown.</summary>
        public bool HasEarnings => Coins > 0;
    }
}
