using System;
using System.Globalization;

namespace CtrlZed.UI.IdleShell
{
    internal static class Fmt
    {
        public static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>Short form for tight spots: 12.3K, 4.5M.</summary>
        public static string Short(long value)
        {
            if (value < 10_000) return Number(value);
            if (value < 1_000_000) return (value / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K";
            if (value < 1_000_000_000) return (value / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M";
            return (value / 1_000_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + "B";
        }

        public static string Duration(TimeSpan t)
        {
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes}m";
            if (t.TotalMinutes >= 1) return $"{t.Minutes}m {t.Seconds}s";
            return $"{t.Seconds}s";
        }

        public static string Clock(float seconds)
        {
            int s = Math.Max(0, (int)Math.Ceiling(seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        /// <summary>Speed-run clock with tenths: 4:07.3 (rounds down, so it never shows a time not yet reached).</summary>
        public static string ClockTenths(float seconds)
        {
            int tenths = Math.Max(0, (int)Math.Floor(seconds * 10f));
            int s = tenths / 10;
            return $"{s / 60}:{s % 60:00}.{tenths % 10}";
        }

        public static string ClassKey(ShipClass c) => c.ToString().ToLowerInvariant();
    }
}
