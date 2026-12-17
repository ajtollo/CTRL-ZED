using System;
using CtrlZed.Logic.Idle;

namespace CtrlZed.Logic.Campaign
{
    /// <summary>
    /// Endless mode, unlocked by clearing 1-10. Waves never end: each one is a little bigger, faster
    /// and richer than the last, with a boss every <see cref="BossEvery"/> waves. Enemy base stats,
    /// family mix and coin values start from stage 1-10; growth per wave comes from <see cref="EndlessScaling"/>
    /// (sizes) and BattleBalance.WaveScale (enemy toughness, +8% per wave).
    /// A run ends on defeat or retreat; the score is the number of waves cleared.
    /// </summary>
    public static class EndlessPlanner
    {
        public const string RunId = "endless";
        /// <summary>The campaign stage Endless builds on (mix, base coins, recommended Power).</summary>
        public const int BaseStage = CampaignCatalog.StageCount;
        public const int BossEvery = 10;
        /// <summary>Drives for each new <see cref="MilestoneEvery"/>-wave milestone beyond the previous best.</summary>
        public const int MilestoneEvery = 10;
        public const int DrivesPerMilestone = 2;
        /// <summary>Coins per kill grow by this share per wave.</summary>
        public const double CoinGrowthPerWave = 0.05;
        public const int MaxAliveCap = 20;

        private static readonly EndlessScalingConfig Scaling = new EndlessScalingConfig();
        private static StagePlan baseStage;

        /// <summary>Stage 1-10's plan, which Endless builds on.</summary>
        public static StagePlan BaseStagePlan => baseStage ??= StagePlanner.Build(BaseStage);

        public static bool IsBossWave(int wave) => wave >= 1 && wave % BossEvery == 0;

        /// <summary>Wave <paramref name="wave"/> (1-based).</summary>
        public static WavePlan Build(int wave)
        {
            if (wave < 1) throw new ArgumentOutOfRangeException(nameof(wave), wave, "Endless waves start at 1.");
            var p = EndlessScaling.GetWave(wave, Scaling);
            bool boss = IsBossWave(wave);
            return new WavePlan
            {
                Number = wave,
                // Half the generic scaling: 5 kills on wave 1, +1 per wave.
                KillQuota = Math.Max(4, p.RequiredKills / 2) + (boss ? 1 : 0),
                MaxAlive = Math.Min(MaxAliveCap, 6 + wave / 3),
                SpawnInterval = Math.Max(0.35, p.SpawnInterval * 0.7),
                Mix = StagePlanner.MixFor(BaseStage),
                IsBossWave = boss,
                // Alternate the two campaign bosses.
                BossFamily = (wave / BossEvery) % 2 == 1 ? EnemyFamily.Malware : EnemyFamily.Ransomware,
                BreachInterval = boss ? 25 : 20,
                BreachMinFraction = boss ? 0.04 : 0.03,
                BreachMaxFraction = boss ? 0.05 : 0.04,
                ParSeconds = 0,
            };
        }

        /// <summary>Coins for a kill on <paramref name="wave"/>: stage 1-10's value, +5% per wave.</summary>
        public static long CoinsForKill(EnemyFamily family, bool boss, int wave) =>
            Math.Max(1, (long)Math.Round(BaseStagePlan.CoinsForKill(family, boss) * (1 + CoinGrowthPerWave * Math.Max(0, wave))));

        public static long RecommendedPower => CampaignCatalog.RecommendedPower(BaseStage);
    }
}
