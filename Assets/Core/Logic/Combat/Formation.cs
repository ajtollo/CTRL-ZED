using System;

namespace CtrlZed.Logic.Combat
{
    /// <summary>
    /// Squad formation around the OS core (Figma "07 · Run"): ships sit on an arc above the core,
    /// with the leader in the front-centre slot. Offsets are relative to the core, +Y toward the enemies.
    /// </summary>
    public static class Formation
    {
        public const double DefaultRadiusX = 3.6;
        public const double DefaultRadiusY = 3.4;
        public const double DefaultArcStart = 150; // degrees, left end of the arc
        public const double DefaultArcEnd = 30;    // degrees, right end of the arc

        /// <summary>
        /// Returns one (x, y) offset per ship. Ships are spread evenly from <paramref name="arcStartDeg"/>
        /// to <paramref name="arcEndDeg"/> on an ellipse; the leader takes the slot closest to straight ahead
        /// (90°) and the others fill the remaining slots left to right, keeping their order.
        /// </summary>
        public static (double x, double y)[] Slots(
            int count,
            int leaderIndex = 0,
            double radiusX = DefaultRadiusX,
            double radiusY = DefaultRadiusY,
            double arcStartDeg = DefaultArcStart,
            double arcEndDeg = DefaultArcEnd)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            var result = new (double x, double y)[count];
            if (count == 0) return result;
            if (leaderIndex < 0 || leaderIndex >= count) leaderIndex = 0;

            var arc = new (double x, double y)[count];
            for (int i = 0; i < count; i++)
            {
                double deg = count == 1 ? 90 : arcStartDeg + (arcEndDeg - arcStartDeg) * i / (count - 1);
                double rad = deg * Math.PI / 180.0;
                arc[i] = (Math.Round(Math.Cos(rad) * radiusX, 6), Math.Round(Math.Sin(rad) * radiusY, 6));
            }

            // Front slot: highest y (closest to 90°); ties go to the left-most.
            int front = 0;
            for (int i = 1; i < count; i++)
                if (arc[i].y > arc[front].y + 1e-9) front = i;

            result[leaderIndex] = arc[front];
            int slot = 0;
            for (int ship = 0; ship < count; ship++)
            {
                if (ship == leaderIndex) continue;
                if (slot == front) slot++;
                result[ship] = arc[slot++];
            }
            return result;
        }
    }
}
