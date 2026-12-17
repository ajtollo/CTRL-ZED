using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;

namespace CtrlZed.Logic.Meta
{
    /// <summary>What a perk does in battle.</summary>
    public enum PerkEffectKind
    {
        /// <summary>Squad deals more damage to one enemy family.</summary>
        DamageVsFamily,
        /// <summary>The breach timer runs slower (longer interval between breaches).</summary>
        BreachSlow,
        /// <summary>More coins from every kill.</summary>
        CoinBonus,
    }

    /// <summary>
    /// An OS perk: unlocked once with Drives, active in every run after that.
    /// <see cref="RequiredStageId"/> must be unlocked before the perk can be bought.
    /// </summary>
    public sealed class PerkDef
    {
        public PerkDef(string id, string name, string description, string requiredStageId, int costDrives,
            PerkEffectKind kind, double amount, EnemyFamily family = EnemyFamily.Botnet)
        {
            Id = id; Name = name; Description = description; RequiredStageId = requiredStageId;
            CostDrives = costDrives; Kind = kind; Amount = amount; Family = family;
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public string RequiredStageId { get; }
        public int CostDrives { get; }
        public PerkEffectKind Kind { get; }
        /// <summary>Multiplier: 1.25 = +25% damage, 1.2 = breach 20% slower, 1.15 = +15% coins.</summary>
        public double Amount { get; }
        /// <summary>The enemy family for <see cref="PerkEffectKind.DamageVsFamily"/>.</summary>
        public EnemyFamily Family { get; }
    }

    /// <summary>The combined battle effect of a set of perks. Neutral (all 1) when none are active.</summary>
    public sealed class PerkEffects
    {
        private readonly Dictionary<EnemyFamily, double> damage = new Dictionary<EnemyFamily, double>();

        public static readonly PerkEffects None = new PerkEffects(Array.Empty<PerkDef>());

        public PerkEffects(IEnumerable<PerkDef> active)
        {
            var list = new List<PerkDef>();
            BreachIntervalMultiplier = 1;
            CoinMultiplier = 1;
            foreach (var perk in active)
            {
                list.Add(perk);
                switch (perk.Kind)
                {
                    case PerkEffectKind.DamageVsFamily:
                        damage[perk.Family] = DamageMultiplier(perk.Family) * perk.Amount;
                        break;
                    case PerkEffectKind.BreachSlow:
                        BreachIntervalMultiplier *= perk.Amount;
                        break;
                    case PerkEffectKind.CoinBonus:
                        CoinMultiplier *= perk.Amount;
                        break;
                }
            }
            Active = list;
        }

        /// <summary>The perks in effect, in catalog order (for the run screen's status icons).</summary>
        public IReadOnlyList<PerkDef> Active { get; }
        public double BreachIntervalMultiplier { get; }
        public double CoinMultiplier { get; }
        public double DamageMultiplier(EnemyFamily family) => damage.TryGetValue(family, out var m) ? m : 1;
    }

    public static class PerkCatalog
    {
        /// <summary>The six perks (same ids, names and prices the UI shows). First three from the start, last three after the 1-5 boss.</summary>
        public static List<PerkDef> CreateDefault()
        {
            string early = CampaignCatalog.StageId(1);
            string late = CampaignCatalog.StageId(6);
            return new List<PerkDef>
            {
                new PerkDef("spyware_bane", "SPYWARE BANE", "+25% damage against Spyware", early, 3, PerkEffectKind.DamageVsFamily, 1.25, EnemyFamily.Spyware),
                new PerkDef("slow_breach", "SLOW BREACH", "Breach timer runs 20% slower", early, 3, PerkEffectKind.BreachSlow, 1.2),
                new PerkDef("coin_magnet", "COIN MAGNET", "+15% coins from every kill", early, 5, PerkEffectKind.CoinBonus, 1.15),
                new PerkDef("malware_bane", "MALWARE BANE", "+25% damage against Malware", late, 4, PerkEffectKind.DamageVsFamily, 1.25, EnemyFamily.Malware),
                new PerkDef("ransomware_bane", "RANSOMWARE BANE", "+25% damage against Ransomware", late, 5, PerkEffectKind.DamageVsFamily, 1.25, EnemyFamily.Ransomware),
                new PerkDef("botnet_bane", "BOTNET BANE", "+25% damage against Botnets", late, 6, PerkEffectKind.DamageVsFamily, 1.25, EnemyFamily.Botnet),
            };
        }
    }
}
