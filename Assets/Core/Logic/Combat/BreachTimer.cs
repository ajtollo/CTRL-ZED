using System;

namespace CtrlZed.Logic.Combat
{
    /// <summary>
    /// Wave breach timer: every <see cref="Interval"/> seconds the attackers breach the OS
    /// for a random amount between <see cref="MinDamage"/> and <see cref="MaxDamage"/>.
    /// Pure logic: the caller feeds elapsed time and applies the returned damage to the OS core.
    /// </summary>
    public sealed class BreachTimer
    {
        private const double Epsilon = 1e-9;

        public double Interval { get; private set; }
        public double MinDamage { get; private set; }
        public double MaxDamage { get; private set; }

        /// <summary>Seconds until the next breach.</summary>
        public double Remaining { get; private set; }

        /// <summary>Total time ticked since <see cref="Configure"/>.</summary>
        public double Elapsed { get; private set; }

        public bool IsConfigured => Interval > 0;

        /// <summary>Sets the wave's interval and damage range and restarts the countdown.</summary>
        public void Configure(double interval, double minDamage, double maxDamage)
        {
            if (!(interval > 0) || double.IsInfinity(interval)) throw new ArgumentException("interval must be > 0", nameof(interval));
            if (double.IsNaN(minDamage) || double.IsNaN(maxDamage)) throw new ArgumentException("damage must be a number");

            Interval = interval;
            MinDamage = Math.Max(0, Math.Min(minDamage, maxDamage));
            MaxDamage = Math.Max(0, Math.Max(minDamage, maxDamage));
            Remaining = interval;
            Elapsed = 0;
        }

        /// <summary>
        /// Advances the timer. Returns the total breach damage dealt during this step (0 if none).
        /// A long step can contain several breaches. <paramref name="random01"/> returns a value in [0,1).
        /// </summary>
        public double Tick(double deltaSeconds, Func<double> random01)
        {
            if (!IsConfigured || !(deltaSeconds > 0)) return 0;
            if (random01 == null) throw new ArgumentNullException(nameof(random01));

            Elapsed += deltaSeconds;
            Remaining -= deltaSeconds;

            double damage = 0;
            while (Remaining <= Epsilon) // tolerate float drift from many small frame steps
            {
                double r = Math.Min(Math.Max(random01(), 0), 1);
                damage += MinDamage + (MaxDamage - MinDamage) * r;
                Remaining += Interval;
            }
            return damage;
        }
    }
}
