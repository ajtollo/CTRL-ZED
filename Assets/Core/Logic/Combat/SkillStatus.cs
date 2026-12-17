using System;

namespace CtrlZed.Logic.Combat
{
    public enum SkillState
    {
        Ready,    // off cooldown, waiting for its auto-cast rule
        Casting,  // effect is running (within its lifetime after a cast)
        Cooldown, // effect over, waiting for cooldown
    }

    /// <summary>A skill's live state for the squad panel ("LIGHTHEAL 4s", "BLOCK CASTING", "STEALTH READY").</summary>
    public readonly struct SkillStatusInfo
    {
        public SkillStatusInfo(SkillState state, double secondsLeft)
        {
            State = state;
            SecondsLeft = secondsLeft;
        }

        public SkillState State { get; }

        /// <summary>Casting: seconds of effect left. Cooldown: seconds until ready. Ready: 0.</summary>
        public double SecondsLeft { get; }

        /// <summary>Whole seconds shown on the panel, rounded up (4.1s left shows "5s").</summary>
        public int DisplaySeconds => (int)Math.Ceiling(SecondsLeft - 1e-9);
    }

    public static class SkillStatus
    {
        /// <summary>
        /// Works out a skill's state from when it was last cast.
        /// <paramref name="lastCastTime"/> is null if it has never been cast this run.
        /// Casting takes priority over cooldown; cooldown is measured from the cast.
        /// </summary>
        public static SkillStatusInfo Evaluate(double now, double? lastCastTime, double cooldown, double lifetime)
        {
            if (lastCastTime is not double cast || now < cast)
                return new SkillStatusInfo(SkillState.Ready, 0);

            double elapsed = now - cast;
            if (lifetime > 0 && elapsed < lifetime)
                return new SkillStatusInfo(SkillState.Casting, lifetime - elapsed);
            if (cooldown > 0 && elapsed < cooldown)
                return new SkillStatusInfo(SkillState.Cooldown, cooldown - elapsed);
            return new SkillStatusInfo(SkillState.Ready, 0);
        }
    }
}
