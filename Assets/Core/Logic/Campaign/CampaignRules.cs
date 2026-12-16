using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Campaign
{
    /// <summary>
    /// Campaign progression rules: unlocks, next stage, Endless unlock and first-clear rewards.
    /// Works on plain <see cref="SectorInfo"/>/<see cref="StageInfo"/> data plus the cleared stage ids
    /// from the save. The cleared set is owned here and changes only through <see cref="ApplyClear"/>;
    /// write it back to the save with <see cref="ExportClearedStageIds"/>.
    ///
    /// Unlock rules:
    /// - The first stage of the first sector is always unlocked.
    /// - Any other stage needs the previous stage of the same sector cleared.
    /// - The first stage of sector N needs the boss (last stage) of sector N-1 cleared.
    /// - A stage that is already cleared always counts as unlocked.
    /// - Endless unlocks when the final sector's boss is cleared.
    /// </summary>
    public sealed class CampaignRules
    {
        private readonly List<SectorInfo> _sectors;
        private readonly List<StageInfo> _orderedStages = new List<StageInfo>();
        private readonly Dictionary<string, int> _stageOrder = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _sectorOrder = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _cleared = new HashSet<string>(StringComparer.Ordinal);

        // Ids from the save that no longer match any stage (content removed/renamed).
        // Kept so a content change never silently erases save data; they affect no rule.
        private readonly List<string> _unknownClearedIds = new List<string>();

        public IReadOnlyList<SectorInfo> Sectors { get; }

        /// <summary>All stages in campaign order (sector by sector).</summary>
        public IReadOnlyList<StageInfo> Stages { get; }

        public int ClearedStageCount
        {
            get
            {
                int count = 0;
                foreach (StageInfo stage in _orderedStages)
                    if (_cleared.Contains(stage.Id)) count++;
                return count;
            }
        }

        /// <param name="sectors">Sectors in campaign order, each with its stages in play order.</param>
        /// <param name="clearedStageIds">Cleared stage ids from the save (may be null for a new game).</param>
        /// <exception cref="ArgumentException">The campaign data is invalid.</exception>
        public CampaignRules(IEnumerable<SectorInfo> sectors, IEnumerable<string> clearedStageIds)
        {
            if (sectors == null) throw new ArgumentNullException(nameof(sectors));

            _sectors = new List<SectorInfo>(sectors);
            Validate(_sectors);

            for (int s = 0; s < _sectors.Count; s++)
            {
                _sectorOrder.Add(_sectors[s].Id, s);
                foreach (StageInfo stage in _sectors[s].Stages)
                {
                    _stageOrder.Add(stage.Id, _orderedStages.Count);
                    _orderedStages.Add(stage);
                }
            }

            Sectors = _sectors.AsReadOnly();
            Stages = _orderedStages.AsReadOnly();

            if (clearedStageIds != null)
            {
                foreach (string id in clearedStageIds)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    if (_stageOrder.ContainsKey(id)) _cleared.Add(id);
                    else if (!_unknownClearedIds.Contains(id)) _unknownClearedIds.Add(id);
                }
            }
        }

        // ---------------------------------------------------------------- queries

        public bool HasStage(string stageId) => stageId != null && _stageOrder.ContainsKey(stageId);

        public StageInfo GetStage(string stageId) => _orderedStages[StageIndex(stageId)];

        public SectorInfo GetSector(string sectorId) => _sectors[SectorIndex(sectorId)];

        public bool IsStageCleared(string stageId)
        {
            StageIndex(stageId);
            return _cleared.Contains(stageId);
        }

        public bool IsStageUnlocked(string stageId)
        {
            return IsUnlockedAt(StageIndex(stageId));
        }

        /// <summary>A sector is unlocked when its first stage is unlocked.</summary>
        public bool IsSectorUnlocked(string sectorId)
        {
            SectorInfo sector = _sectors[SectorIndex(sectorId)];
            return IsUnlockedAt(_stageOrder[sector.Stages[0].Id]);
        }

        /// <summary>First unlocked, uncleared stage in campaign order, or null when everything is cleared.</summary>
        public StageInfo GetNextStage()
        {
            for (int i = 0; i < _orderedStages.Count; i++)
            {
                StageInfo stage = _orderedStages[i];
                if (!_cleared.Contains(stage.Id) && IsUnlockedAt(i)) return stage;
            }
            return null;
        }

        /// <summary>Endless unlocks once the final sector's boss is cleared.</summary>
        public bool IsEndlessUnlocked()
        {
            return _cleared.Contains(_sectors[_sectors.Count - 1].BossStage.Id);
        }

        /// <summary>The cleared stage furthest along the campaign order, or null when nothing is cleared.</summary>
        public StageInfo GetFurthestClearedStage()
        {
            for (int i = _orderedStages.Count - 1; i >= 0; i--)
                if (_cleared.Contains(_orderedStages[i].Id)) return _orderedStages[i];
            return null;
        }

        /// <summary>Advisory Power gate. A stage that is Below stays playable.</summary>
        public PowerComparison CompareToPower(string stageId, long playerPower)
        {
            return playerPower >= GetStage(stageId).RecommendedPower ? PowerComparison.Meets : PowerComparison.Below;
        }

        // ---------------------------------------------------------------- mutation

        /// <summary>
        /// Records a victory on <paramref name="stageId"/>. Drives are awarded only on the first clear;
        /// replays return a result with <see cref="ClearResult.IsFirstClear"/> false and 0 drives.
        /// </summary>
        /// <exception cref="ArgumentException">Unknown stage id.</exception>
        /// <exception cref="InvalidOperationException">The stage is still locked.</exception>
        public ClearResult ApplyClear(string stageId)
        {
            int index = StageIndex(stageId);
            StageInfo stage = _orderedStages[index];

            if (_cleared.Contains(stageId))
                return new ClearResult(stageId, false, 0, null, false);

            if (!IsUnlockedAt(index))
                throw new InvalidOperationException($"Stage '{stageId}' is locked and cannot be cleared.");

            bool endlessBefore = IsEndlessUnlocked();
            int sectorIndex = _sectorOrder[stage.SectorId];
            bool nextSectorWasUnlocked = sectorIndex + 1 < _sectors.Count && IsSectorUnlocked(_sectors[sectorIndex + 1].Id);

            _cleared.Add(stageId);

            string unlockedSectorId = null;
            if (sectorIndex + 1 < _sectors.Count && !nextSectorWasUnlocked && IsSectorUnlocked(_sectors[sectorIndex + 1].Id))
                unlockedSectorId = _sectors[sectorIndex + 1].Id;

            bool unlockedEndless = !endlessBefore && IsEndlessUnlocked();

            return new ClearResult(stageId, true, stage.FirstClearDrives, unlockedSectorId, unlockedEndless);
        }

        /// <summary>
        /// Cleared ids for the save: known stages in campaign order, then any unknown ids that came from the save.
        /// Returns a new list each call.
        /// </summary>
        public List<string> ExportClearedStageIds()
        {
            var result = new List<string>(_cleared.Count + _unknownClearedIds.Count);
            foreach (StageInfo stage in _orderedStages)
                if (_cleared.Contains(stage.Id)) result.Add(stage.Id);
            result.AddRange(_unknownClearedIds);
            return result;
        }

        // ---------------------------------------------------------------- internals

        private bool IsUnlockedAt(int index)
        {
            if (index == 0) return true;
            StageInfo stage = _orderedStages[index];
            if (_cleared.Contains(stage.Id)) return true;
            // Previous stage in campaign order is either the previous stage of the same
            // sector or, for a sector's first stage, the previous sector's boss.
            return _cleared.Contains(_orderedStages[index - 1].Id);
        }

        private int StageIndex(string stageId)
        {
            if (stageId == null) throw new ArgumentNullException(nameof(stageId));
            if (!_stageOrder.TryGetValue(stageId, out int index))
                throw new ArgumentException($"Unknown stage id '{stageId}'.", nameof(stageId));
            return index;
        }

        private int SectorIndex(string sectorId)
        {
            if (sectorId == null) throw new ArgumentNullException(nameof(sectorId));
            if (!_sectorOrder.TryGetValue(sectorId, out int index))
                throw new ArgumentException($"Unknown sector id '{sectorId}'.", nameof(sectorId));
            return index;
        }

        private static void Validate(List<SectorInfo> sectors)
        {
            if (sectors.Count == 0)
                throw new ArgumentException("Campaign has no sectors.", nameof(sectors));

            var sectorIds = new HashSet<string>(StringComparer.Ordinal);
            var stageOwners = new Dictionary<string, string>(StringComparer.Ordinal);

            for (int s = 0; s < sectors.Count; s++)
            {
                SectorInfo sector = sectors[s];
                if (sector == null)
                    throw new ArgumentException($"Sector at index {s} is null.", nameof(sectors));
                if (!sectorIds.Add(sector.Id))
                    throw new ArgumentException($"Duplicate sector id '{sector.Id}'.", nameof(sectors));
                if (sector.Stages.Count == 0)
                    throw new ArgumentException($"Sector '{sector.Id}' has no stages; every sector must end with a boss stage.", nameof(sectors));

                for (int i = 0; i < sector.Stages.Count; i++)
                {
                    StageInfo stage = sector.Stages[i];
                    if (stage == null)
                        throw new ArgumentException($"Sector '{sector.Id}' has a null stage at index {i}.", nameof(sectors));

                    if (stageOwners.TryGetValue(stage.Id, out string owner))
                        throw new ArgumentException($"Duplicate stage id '{stage.Id}' (in sector '{owner}' and sector '{sector.Id}').", nameof(sectors));
                    stageOwners.Add(stage.Id, sector.Id);

                    if (stage.SectorId != sector.Id)
                        throw new ArgumentException($"Stage '{stage.Id}' says it belongs to sector '{stage.SectorId}' but is listed in sector '{sector.Id}'.", nameof(sectors));
                    if (stage.IndexInSector != i)
                        throw new ArgumentException($"Stage '{stage.Id}' has IndexInSector {stage.IndexInSector} but is at position {i} in sector '{sector.Id}'.", nameof(sectors));

                    bool isLast = i == sector.Stages.Count - 1;
                    if (isLast && !stage.IsBoss)
                        throw new ArgumentException($"Sector '{sector.Id}' has no boss: its last stage '{stage.Id}' must be a boss stage.", nameof(sectors));
                    if (!isLast && stage.IsBoss)
                        throw new ArgumentException($"Sector '{sector.Id}' has boss stage '{stage.Id}' before its last stage; only the last stage may be a boss.", nameof(sectors));
                }
            }
        }
    }
}
