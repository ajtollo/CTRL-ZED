using System;

namespace CtrlZed.Logic.Run
{
    /// <summary>
    /// What the current run has earned ("THIS RUN" in the design). Coins are kept whatever the outcome
    /// (Victory, Defeat or Retreat). Drives are only granted for a first clear of the stage.
    /// Pure logic: the game feeds collected coins and the run result; Phase 2 moves the totals into the wallet.
    /// </summary>
    public sealed class RunEarnings
    {
        public RunEarnings(int firstClearDrives, bool stageAlreadyCleared)
        {
            if (firstClearDrives < 0) throw new ArgumentOutOfRangeException(nameof(firstClearDrives));
            FirstClearDrives = firstClearDrives;
            StageAlreadyCleared = stageAlreadyCleared;
        }

        public long Coins { get; private set; }
        public int FirstClearDrives { get; }
        public bool StageAlreadyCleared { get; }
        public bool IsFinished { get; private set; }
        public bool Won { get; private set; }

        /// <summary>Drives on offer while the run is going ("+1 on first clear"); 0 if already cleared.</summary>
        public int DrivesOnOffer => StageAlreadyCleared ? 0 : FirstClearDrives;

        /// <summary>Drives actually earned: only after a winning first clear.</summary>
        public int DrivesEarned => IsFinished && Won ? DrivesOnOffer : 0;

        /// <summary>Adds collected coins. Ignored after the run ends or for amounts &lt;= 0.</summary>
        public void AddCoins(long amount)
        {
            if (IsFinished || amount <= 0) return;
            Coins = amount > long.MaxValue - Coins ? long.MaxValue : Coins + amount;
        }

        /// <summary>Closes the run. Only the first call counts.</summary>
        public void Finish(bool won)
        {
            if (IsFinished) return;
            IsFinished = true;
            Won = won;
        }
    }
}
