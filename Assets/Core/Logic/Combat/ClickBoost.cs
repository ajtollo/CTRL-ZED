using System;

namespace CtrlZed.Logic.Combat
{
    /// <summary>Tuning for <see cref="ClickBoost"/>.</summary>
    public sealed class ClickBoostConfig
    {
        /// <summary>Meter gained per click (meter runs 0..1).</summary>
        public double GainPerClick = 0.08;

        /// <summary>Fire-rate multiplier when the meter is full.</summary>
        public double MaxMultiplier = 2.5;

        /// <summary>Seconds after the last click before the meter starts draining.</summary>
        public double DecayDelay = 0.3;

        /// <summary>Meter lost per second while draining.</summary>
        public double DecayPerSecond = 0.6;

        public static ClickBoostConfig Default => new ClickBoostConfig();
    }

    /// <summary>
    /// Idle-clicker fire-rate boost. Ships fire at their normal rate on their own; each click
    /// fills a meter, and the squad's fire rate is multiplied by up to <see cref="ClickBoostConfig.MaxMultiplier"/>
    /// while the meter is up. Stop clicking and the meter drains back to 1x.
    /// Pure logic: the caller feeds clicks and elapsed (unscaled) time.
    /// </summary>
    public sealed class ClickBoost
    {
        private readonly ClickBoostConfig config;
        private double sinceLastClick = double.MaxValue;

        public ClickBoost(ClickBoostConfig config = null)
        {
            this.config = config ?? ClickBoostConfig.Default;
            if (this.config.MaxMultiplier < 1) throw new ArgumentException("MaxMultiplier must be >= 1");
            if (this.config.GainPerClick < 0 || this.config.DecayPerSecond < 0 || this.config.DecayDelay < 0)
                throw new ArgumentException("Gain, decay and delay must be >= 0");
        }

        /// <summary>Meter fill, 0..1.</summary>
        public double Meter { get; private set; }

        /// <summary>Fire-rate multiplier, 1..MaxMultiplier.</summary>
        public double Multiplier => 1 + Meter * (config.MaxMultiplier - 1);

        public bool IsActive => Meter > 0;

        public void RegisterClick()
        {
            Meter = Math.Min(1, Meter + config.GainPerClick);
            sinceLastClick = 0;
        }

        /// <summary>Advance time. Negative or NaN values are ignored.</summary>
        public void Tick(double deltaSeconds)
        {
            if (!(deltaSeconds > 0)) return;

            double before = sinceLastClick;
            sinceLastClick = before >= double.MaxValue - deltaSeconds ? double.MaxValue : before + deltaSeconds;

            // Only the part of this step that falls after the delay drains the meter.
            double draining = sinceLastClick - Math.Max(before, config.DecayDelay);
            if (draining > 0)
                Meter = Math.Max(0, Meter - draining * config.DecayPerSecond);
        }

        public void Reset()
        {
            Meter = 0;
            sinceLastClick = double.MaxValue;
        }
    }
}
