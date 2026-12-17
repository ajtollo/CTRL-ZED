using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Campaign
{
    /// <summary>
    /// The campaign content: 10 stages, shown to the player as 1-1 … 1-10.
    /// Stage 1-5 is a mid-campaign boss and 1-10 is the final boss, which unlocks Endless.
    /// Internally it is two halves (1-1–1-5 and 1-6–1-10), because a boss must close a sector.
    /// More stages can be added later without changing the save (clears are stored by stage id).
    /// </summary>
    public static class CampaignCatalog
    {
        public const string FirstHalfId = "sector1a";
        public const string SecondHalfId = "sector1b";
        public const int StageCount = 10;

        /// <summary>Recommended Power of stage 1; each stage asks for <see cref="PowerGrowth"/> times more.</summary>
        public const double BasePower = 450;
        public const double PowerGrowth = 1.45;
        public const double BossPowerBonus = 1.25;

        public const int FirstClearDrives = 1;
        public const int BossFirstClearDrives = 3;

        public static readonly int[] BossStageNumbers = { 5, 10 };

        public static string StageId(int stageNumber) => $"1-{stageNumber}";

        /// <summary>1-based stage number from an id like "1-7", or 0 if it isn't a campaign id.</summary>
        public static int StageNumber(string stageId)
        {
            if (string.IsNullOrEmpty(stageId) || !stageId.StartsWith("1-", StringComparison.Ordinal)) return 0;
            return int.TryParse(stageId.Substring(2), out int n) && n >= 1 && n <= StageCount ? n : 0;
        }

        public static bool IsBossStage(int stageNumber) => Array.IndexOf(BossStageNumbers, stageNumber) >= 0;

        public static long RecommendedPower(int stageNumber)
        {
            double rec = BasePower * Math.Pow(PowerGrowth, stageNumber - 1) * (IsBossStage(stageNumber) ? BossPowerBonus : 1.0);
            return (long)Math.Round(rec / 10.0) * 10;
        }

        public static List<SectorInfo> Build()
        {
            var sectors = new List<SectorInfo>();
            int start = 1;
            foreach (int bossNumber in BossStageNumbers)
            {
                string sectorId = sectors.Count == 0 ? FirstHalfId : SecondHalfId;
                var stages = new List<StageInfo>();
                for (int n = start; n <= bossNumber; n++)
                {
                    bool boss = n == bossNumber;
                    stages.Add(new StageInfo(StageId(n), sectorId, n - start, boss, RecommendedPower(n),
                        boss ? BossFirstClearDrives : FirstClearDrives));
                }
                sectors.Add(new SectorInfo(sectorId, stages));
                start = bossNumber + 1;
            }
            return sectors;
        }
    }
}
