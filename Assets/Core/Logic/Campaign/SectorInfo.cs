using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Campaign
{
    /// <summary>
    /// Plain data for one campaign sector: an id and its stages in play order.
    /// Structural rules (boss last, ids unique, ...) are checked by <see cref="CampaignRules"/>.
    /// </summary>
    public sealed class SectorInfo
    {
        public string Id { get; }
        public IReadOnlyList<StageInfo> Stages { get; }

        public SectorInfo(string id, IEnumerable<StageInfo> stages)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Sector id must not be null or empty.", nameof(id));
            if (stages == null)
                throw new ArgumentNullException(nameof(stages), $"Sector '{id}' has a null stage list.");

            Id = id;
            Stages = new List<StageInfo>(stages).AsReadOnly();
        }

        /// <summary>The last stage of the sector (the boss in valid data), or null if the sector is empty.</summary>
        public StageInfo BossStage => Stages.Count > 0 ? Stages[Stages.Count - 1] : null;

        public override string ToString() => $"{Id} ({Stages.Count} stages)";
    }
}
