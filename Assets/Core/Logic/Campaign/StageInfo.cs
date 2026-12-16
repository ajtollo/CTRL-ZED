using System;

namespace CtrlZed.Logic.Campaign
{
    /// <summary>
    /// Plain data for one campaign stage. The Unity side builds these from
    /// StageData ScriptableObjects; the rules never touch the assets themselves.
    /// </summary>
    public sealed class StageInfo
    {
        public string Id { get; }
        public string SectorId { get; }

        /// <summary>Zero-based position of the stage inside its sector.</summary>
        public int IndexInSector { get; }

        public bool IsBoss { get; }

        /// <summary>Advisory only: stages below this Power stay playable.</summary>
        public long RecommendedPower { get; }

        /// <summary>Drives awarded the first time this stage is cleared (never again).</summary>
        public int FirstClearDrives { get; }

        public StageInfo(string id, string sectorId, int indexInSector, bool isBoss,
            long recommendedPower, int firstClearDrives)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Stage id must not be null or empty.", nameof(id));
            if (string.IsNullOrWhiteSpace(sectorId))
                throw new ArgumentException($"Stage '{id}' has no sector id.", nameof(sectorId));
            if (indexInSector < 0)
                throw new ArgumentException($"Stage '{id}' has a negative index in sector ({indexInSector}).", nameof(indexInSector));
            if (recommendedPower < 0)
                throw new ArgumentException($"Stage '{id}' has a negative recommended power ({recommendedPower}).", nameof(recommendedPower));
            if (firstClearDrives < 0)
                throw new ArgumentException($"Stage '{id}' has negative first-clear drives ({firstClearDrives}).", nameof(firstClearDrives));

            Id = id;
            SectorId = sectorId;
            IndexInSector = indexInSector;
            IsBoss = isBoss;
            RecommendedPower = recommendedPower;
            FirstClearDrives = firstClearDrives;
        }

        public override string ToString() => $"{SectorId}/{Id}{(IsBoss ? " (boss)" : string.Empty)}";
    }
}
