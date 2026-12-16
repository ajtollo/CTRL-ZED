namespace CtrlZed.Logic.Campaign
{
    /// <summary>Outcome of <see cref="CampaignRules.ApplyClear"/>.</summary>
    public sealed class ClearResult
    {
        public string StageId { get; }

        /// <summary>True only the first time the stage is cleared.</summary>
        public bool IsFirstClear { get; }

        /// <summary>Drives to grant for this clear: the stage's FirstClearDrives on a first clear, otherwise 0.</summary>
        public int DrivesAwarded { get; }

        /// <summary>Id of the sector this clear unlocked, or null.</summary>
        public string UnlockedSectorId { get; }

        public bool UnlockedNewSector => UnlockedSectorId != null;

        /// <summary>True when this clear (the final sector's boss, first time) unlocked Endless.</summary>
        public bool UnlockedEndless { get; }

        public ClearResult(string stageId, bool isFirstClear, int drivesAwarded, string unlockedSectorId, bool unlockedEndless)
        {
            StageId = stageId;
            IsFirstClear = isFirstClear;
            DrivesAwarded = drivesAwarded;
            UnlockedSectorId = unlockedSectorId;
            UnlockedEndless = unlockedEndless;
        }
    }
}
