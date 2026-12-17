using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Campaign
{
    /// <summary>The four malware families. Each maps to enemy assets and a fighting role in the game.</summary>
    public enum EnemyFamily
    {
        Botnet = 0,     // swarm charger
        Malware = 1,    // bruiser charger
        Spyware = 2,    // shooter
        Ransomware = 3, // siege (shoots the core)
    }

    /// <summary>One wave of a stage. A wave ends when <see cref="KillQuota"/> enemies are killed.</summary>
    public sealed class WavePlan
    {
        public int Number { get; internal set; }                 // 1-based
        public int KillQuota { get; internal set; }
        /// <summary>Most enemies alive at once. Spawns refill the field up to this, so a stronger squad clears faster.</summary>
        public int MaxAlive { get; internal set; }
        /// <summary>Shortest gap between two spawns (seconds). Kept short so spawning never caps the clear speed.</summary>
        public double SpawnInterval { get; internal set; }
        public IReadOnlyList<KeyValuePair<EnemyFamily, double>> Mix { get; internal set; }
        public bool IsBossWave { get; internal set; }
        public EnemyFamily BossFamily { get; internal set; }
        /// <summary>Breach timer: every <see cref="BreachInterval"/> seconds the core takes this share of its max HP.</summary>
        public double BreachInterval { get; internal set; }
        public double BreachMinFraction { get; internal set; }
        public double BreachMaxFraction { get; internal set; }
        /// <summary>Expected seconds at the stage's recommended Power. Over-powered squads beat it.</summary>
        public double ParSeconds { get; internal set; }

        /// <summary>Picks a family from the mix. <paramref name="random01"/> is in [0, 1).</summary>
        public EnemyFamily PickFamily(double random01)
        {
            double total = 0;
            foreach (var e in Mix) total += e.Value;
            double roll = Math.Max(0, Math.Min(0.999999, random01)) * total;
            foreach (var e in Mix)
            {
                if (roll < e.Value) return e.Key;
                roll -= e.Value;
            }
            return Mix[Mix.Count - 1].Key;
        }
    }

    public sealed class StagePlan
    {
        public string StageId { get; internal set; }
        public int StageNumber { get; internal set; }
        public bool IsBoss { get; internal set; }
        public IReadOnlyList<WavePlan> Waves { get; internal set; }
        /// <summary>Scales enemy HP, ATK and DEF.</summary>
        public double EnemyStatMultiplier { get; internal set; }
        public double CoinMultiplier { get; internal set; }
        /// <summary>Expected full-run seconds at recommended Power (sum of wave pars).</summary>
        public double ParSeconds { get; internal set; }

        /// <summary>Coins for one kill. Leaks give nothing.</summary>
        public long CoinsForKill(EnemyFamily family, bool boss)
        {
            double baseCoins = StagePlanner.BaseCoins(family) * (boss ? StagePlanner.BossCoinMultiplier : 1);
            return Math.Max(1, (long)Math.Round(baseCoins * CoinMultiplier));
        }

        /// <summary>
        /// Coins per minute from this stage's regular waves (no boss wave) at par: what a squad at
        /// recommended Power earns patrolling it. Average kill value is weighted by the family mix.
        /// </summary>
        public double CoinsPerMinuteAtPar()
        {
            double coins = 0, seconds = 0;
            foreach (var wave in Waves)
            {
                if (wave.IsBossWave) continue;
                double weightSum = 0, valueSum = 0;
                foreach (var entry in wave.Mix)
                {
                    weightSum += entry.Value;
                    valueSum += entry.Value * CoinsForKill(entry.Key, false);
                }
                double average = weightSum > 0 ? valueSum / weightSum : 0;
                coins += wave.KillQuota * average;
                seconds += wave.ParSeconds;
            }
            return seconds > 0 ? coins / seconds * 60.0 : 0;
        }
    }

    /// <summary>
    /// Builds the waves for a campaign stage. Runs last about 10 minutes at the recommended Power:
    /// 10 waves of ~55s plus, on boss stages, a boss wave. Waves end on a kill quota (not a timer)
    /// and the field refills quickly, so more Power and gear means faster clears.
    /// </summary>
    public static class StagePlanner
    {
        // About 2.5 minutes a stage at recommended Power (+45s boss wave on 1-5 and 1-10).
        public const int WavesPerStage = 5;
        public const double WaveParSeconds = 35;
        public const double BossWaveParSeconds = 45;
        /// <summary>Wave size ramp: wave 1 is gentle (half size), the last wave is 1.2x.</summary>
        public const double FirstWaveRamp = 0.5;
        public const double LastWaveRamp = 1.2;
        /// <summary>Calibration: kills per second a squad at exactly the recommended Power manages. Tune after playtests.</summary>
        public const double KillsPerSecondAtPar = 0.5;
        public const double SpawnInterval = 0.5;
        public const double EnemyGrowth = 1.25;
        public const double CoinGrowth = 1.3;
        public const double BossCoinMultiplier = 40;
        public const int BossEscortQuota = 6;

        public static double BaseCoins(EnemyFamily family) => family switch
        {
            EnemyFamily.Botnet => 3,
            EnemyFamily.Malware => 5,
            EnemyFamily.Spyware => 6,
            EnemyFamily.Ransomware => 10,
            _ => 3,
        };

        public static StagePlan Build(int stageNumber)
        {
            if (stageNumber < 1 || stageNumber > CampaignCatalog.StageCount)
                throw new ArgumentOutOfRangeException(nameof(stageNumber));

            bool bossStage = CampaignCatalog.IsBossStage(stageNumber);
            var mix = MixFor(stageNumber);
            var waves = new List<WavePlan>();
            double par = 0;

            for (int w = 1; w <= WavesPerStage; w++)
            {
                double ramp = FirstWaveRamp + (LastWaveRamp - FirstWaveRamp) * (w - 1) / (WavesPerStage - 1); // later waves are bigger
                bool firstWave = w == 1;
                var wave = new WavePlan
                {
                    Number = w,
                    KillQuota = Math.Max(5, (int)Math.Round(WaveParSeconds * KillsPerSecondAtPar * ramp)),
                    MaxAlive = MaxAliveFor(stageNumber, w),
                    SpawnInterval = SpawnInterval,
                    Mix = mix,
                    // Wave 1 is a warm-up: slower, lighter breaches.
                    BreachInterval = firstWave ? 30 : 20,
                    BreachMinFraction = firstWave ? 0.02 : 0.03,
                    BreachMaxFraction = firstWave ? 0.03 : 0.04,
                    ParSeconds = WaveParSeconds * ramp,
                };
                par += wave.ParSeconds;
                waves.Add(wave);
            }

            if (bossStage)
            {
                var boss = new WavePlan
                {
                    Number = WavesPerStage + 1,
                    KillQuota = BossEscortQuota + 1, // escorts plus the boss; the wave also needs the boss dead
                    MaxAlive = MaxAliveFor(stageNumber, WavesPerStage),
                    SpawnInterval = SpawnInterval * 2,
                    Mix = mix,
                    IsBossWave = true,
                    BossFamily = stageNumber >= CampaignCatalog.StageCount ? EnemyFamily.Ransomware : EnemyFamily.Malware,
                    BreachInterval = 25,
                    BreachMinFraction = 0.04,
                    BreachMaxFraction = 0.05,
                    ParSeconds = BossWaveParSeconds,
                };
                par += boss.ParSeconds;
                waves.Add(boss);
            }

            return new StagePlan
            {
                StageId = CampaignCatalog.StageId(stageNumber),
                StageNumber = stageNumber,
                IsBoss = bossStage,
                Waves = waves,
                EnemyStatMultiplier = Math.Pow(EnemyGrowth, stageNumber - 1),
                CoinMultiplier = Math.Pow(CoinGrowth, stageNumber - 1),
                ParSeconds = par,
            };
        }

        /// <summary>Field cap: 4 on the first wave of 1-1, +1 per wave, +1 per two stages (max 12 on 1-10).</summary>
        private static int MaxAliveFor(int stage, int wave) => 4 + (wave - 1) + (stage - 1) / 2;

        /// <summary>Which families appear on a stage (weights). Chargers first, shooters from 1-4, siege from 1-7.</summary>
        public static IReadOnlyList<KeyValuePair<EnemyFamily, double>> MixFor(int stage)
        {
            var m = new List<KeyValuePair<EnemyFamily, double>>();
            void Add(EnemyFamily f, double w) => m.Add(new KeyValuePair<EnemyFamily, double>(f, w));
            switch (stage)
            {
                case 1: Add(EnemyFamily.Botnet, 100); break;
                case 2: Add(EnemyFamily.Botnet, 70); Add(EnemyFamily.Malware, 30); break;
                case 3: Add(EnemyFamily.Botnet, 50); Add(EnemyFamily.Malware, 50); break;
                case 4:
                case 5: Add(EnemyFamily.Botnet, 40); Add(EnemyFamily.Malware, 40); Add(EnemyFamily.Spyware, 20); break;
                case 6: Add(EnemyFamily.Botnet, 20); Add(EnemyFamily.Malware, 40); Add(EnemyFamily.Spyware, 40); break;
                case 7: Add(EnemyFamily.Botnet, 20); Add(EnemyFamily.Malware, 30); Add(EnemyFamily.Spyware, 40); Add(EnemyFamily.Ransomware, 10); break;
                case 8: Add(EnemyFamily.Botnet, 20); Add(EnemyFamily.Malware, 30); Add(EnemyFamily.Spyware, 30); Add(EnemyFamily.Ransomware, 20); break;
                case 9: Add(EnemyFamily.Malware, 40); Add(EnemyFamily.Spyware, 35); Add(EnemyFamily.Ransomware, 25); break;
                default: Add(EnemyFamily.Botnet, 20); Add(EnemyFamily.Malware, 30); Add(EnemyFamily.Spyware, 30); Add(EnemyFamily.Ransomware, 20); break;
            }
            return m;
        }
    }
}
