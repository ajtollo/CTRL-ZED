using System;

namespace CtrlZed.Logic.Idle
{
    /// <summary>Outcome of <see cref="EndlessMilestones.GetDrivesForRun"/>.</summary>
    public readonly struct EndlessMilestoneResult
    {
        public EndlessMilestoneResult(int milestonesCrossed, int drives, int newBest, bool isNewBest)
        {
            MilestonesCrossed = milestonesCrossed;
            Drives = drives;
            NewBest = newBest;
            IsNewBest = isNewBest;
        }

        /// <summary>Number of new milestones (e.g. 20 and 30 → 2).</summary>
        public int MilestonesCrossed { get; }
        /// <summary>Drives to grant = MilestonesCrossed * drivesPerMilestone.</summary>
        public int Drives { get; }
        /// <summary>max(previousBest, reachedWave). Store as bestEndlessWave.</summary>
        public int NewBest { get; }
        /// <summary>True if reachedWave beat previousBest.</summary>
        public bool IsNewBest { get; }
    }

    /// <summary>
    /// Endless Drive rewards (IMPLEMENTATION_PLAN task 5.2): Drives for each new
    /// milestone (every <c>milestoneEvery</c> waves) beyond the previous best only.
    /// "reachedWave" is the wave value the caller records as the run's best
    /// (the same number stored in bestEndlessWave); a milestone M counts when
    /// previousBest &lt; M &lt;= reachedWave.
    /// </summary>
    public static class EndlessMilestones
    {
        public static EndlessMilestoneResult GetDrivesForRun(
            int previousBest,
            int reachedWave,
            int milestoneEvery = 10,
            int drivesPerMilestone = 1)
        {
            if (previousBest < 0) throw new ArgumentOutOfRangeException(nameof(previousBest), previousBest, "Must be >= 0.");
            if (reachedWave < 0) throw new ArgumentOutOfRangeException(nameof(reachedWave), reachedWave, "Must be >= 0.");
            if (milestoneEvery < 1) throw new ArgumentOutOfRangeException(nameof(milestoneEvery), milestoneEvery, "Must be >= 1.");
            if (drivesPerMilestone < 0) throw new ArgumentOutOfRangeException(nameof(drivesPerMilestone), drivesPerMilestone, "Must be >= 0.");

            int crossed = Math.Max(0, reachedWave / milestoneEvery - previousBest / milestoneEvery);
            long drives = (long)crossed * drivesPerMilestone;
            int newBest = Math.Max(previousBest, reachedWave);

            return new EndlessMilestoneResult(
                crossed,
                drives > int.MaxValue ? int.MaxValue : (int)drives,
                newBest,
                reachedWave > previousBest);
        }
    }
}
