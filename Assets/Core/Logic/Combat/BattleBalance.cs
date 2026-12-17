using System;
using CtrlZed.Logic.Campaign;

namespace CtrlZed.Logic.Combat
{
    /// <summary>
    /// Balance numbers for the idle shell's battle (deploy runs and hub patrol), in one tested place.
    /// The battle simulation reads these; wave sizes, quotas and breaches come from <see cref="StagePlanner"/>.
    ///
    /// "Strength" is squad Power / the stage's recommended Power (clamped 0.25–4). Above 1 the squad
    /// hits harder and takes less; below 1 the reverse. Tuned so a squad at recommended Power clears
    /// about at the stage's par time.
    /// </summary>
    public static class BattleBalance
    {
        // ---------------- strength ----------------

        public const double MinStrength = 0.25;
        public const double MaxStrength = 4.0;

        /// <summary>Power / recommended, clamped to [<see cref="MinStrength"/>, <see cref="MaxStrength"/>].</summary>
        public static double Strength(long power, long recommendedPower) =>
            Clamp(power / (double)Math.Max(1, recommendedPower), MinStrength, MaxStrength);

        // ---------------- ships ----------------

        /// <summary>Ship damage per shot at its class's level-0 attack and strength 1.</summary>
        public const double ShipBaseDamage = 140;
        /// <summary>Seconds between shots at fire rate 1.0.</summary>
        public const double ShipBaseFireInterval = 0.9;

        /// <summary>Damage per shot: scales with strength and with attack relative to the class's level-0 attack.</summary>
        public static double ShipDamage(double attack, double baseAttack, double strength) =>
            ShipBaseDamage * strength * (attack / Math.Max(0.01, baseAttack));

        public static double ShipFireInterval(double fireRate) => ShipBaseFireInterval / Math.Max(0.01, fireRate);

        // ---------------- enemies ----------------

        /// <summary>Enemy HP before family, early-wave and wave-scale multipliers.</summary>
        public const double EnemyBaseHp = 600;
        /// <summary>Boss HP as a multiple of <see cref="EnemyBaseHp"/>.</summary>
        public const double BossHpMultiplier = 12;
        /// <summary>Enemy attack per hit on a ship (before ship DEF), at strength 1 and wave scale 1.</summary>
        public const double EnemyBaseAtk = 12;
        public const double BossBaseAtk = 36;

        public static double FamilyHp(EnemyFamily family) => family switch
        {
            EnemyFamily.Botnet => 0.7,      // swarm
            EnemyFamily.Malware => 1.3,     // bruiser
            EnemyFamily.Spyware => 0.9,
            _ => 1.1,                       // ransomware
        };

        /// <summary>Enemy toughness in the first waves of a stage, so a run starts gently (wave 1 = 0.6, wave 2 = 0.8).</summary>
        public static double EarlyWaveHp(int wave) => wave <= 1 ? 0.6 : wave == 2 ? 0.8 : 1.0;

        /// <summary>Per-wave growth inside a run: +5% per wave in the campaign, +8% per wave in Endless.</summary>
        public static double WaveScale(int wave, bool endless) => 1 + wave * (endless ? 0.08 : 0.05);

        public static double EnemyHp(EnemyFamily family, int wave, bool boss, bool endless)
        {
            double hp = boss
                ? BossHpMultiplier * EnemyBaseHp
                : EnemyBaseHp * FamilyHp(family) * (endless ? 1.0 : EarlyWaveHp(wave));
            return hp * WaveScale(wave, endless);
        }

        /// <summary>Enemy attack on ships: weaker against a stronger squad.</summary>
        public static double EnemyAttack(bool boss, int wave, bool endless, double strength) =>
            (boss ? BossBaseAtk : EnemyBaseAtk) * WaveScale(wave, endless) / Math.Max(0.01, strength);

        // ---------------- OS core ----------------

        /// <summary>Share of OS max HP a charger takes when it reaches the core (it's then gone: a leak).</summary>
        public const double LeakFraction = 0.02;
        /// <summary>Share of OS max HP a boss takes each second it's touching the core.</summary>
        public const double BossContactFraction = 0.05;
        /// <summary>Enemy shots hit the core for this share of their ship damage (full damage drained the core too fast on 1-7+).</summary>
        public const double CoreShotFactor = 0.1;

        /// <summary>Core damage from a leak (or one second of boss contact): softened by √strength.</summary>
        public static double CoreHit(double osMaxHp, bool boss, double strength) =>
            osMaxHp * (boss ? BossContactFraction : LeakFraction) / Math.Sqrt(Math.Max(0.01, strength));

        public static double CoreShotDamage(double shotDamage) => shotDamage * CoreShotFactor;

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
