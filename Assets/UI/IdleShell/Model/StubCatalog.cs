using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Economy;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Static content the stub model uses: classes, curves, sectors, perks.
    /// Mirrors GAME_DESIGN.md; numbers are first-pass placeholders for the UI to run on.
    /// </summary>
    internal static class StubCatalog
    {
        internal sealed class ClassDef
        {
            public ShipClass Class;
            public string Id;
            public string Name;
            public string Role;
            public int UnlockDrives;
            public string[] Skills;
            public string[] SkillRules;
            public UpgradeTable Table;
        }

        internal sealed class SectorDef
        {
            public string Id;
            public string Name;
            public string EnemyName;
            public string EnemyClass;
        }

        internal sealed class PerkDef
        {
            public string Id;
            public string Name;
            public string Description;
            public string SectorId;
            public int CostDrives;
        }

        public const int SkillMaxLevel = 5;
        public const int StagesPerSector = 5;

        public static readonly PowerWeights Weights = new PowerWeights(attack: 6, health: 0.5, defense: 8, osHealth: 0.3);

        public static readonly GrowthCurve OsHpCurve = new GrowthCurve(500, 60, 80, 1.15);
        public static readonly GrowthCurve OsRegenCurve = new GrowthCurve(2, 0.5, 150, 1.2);

        public static readonly ClassDef[] Classes =
        {
            Make(ShipClass.Defender, "defender", "DEFENDER", "Tank · Support", 0,
                new[] { "LIGHT HEAL", "BLOCK" },
                new[] { "Heals an ally below 60% HP", "Shields when 2+ enemies are close" },
                atk: 0.7, hp: 1.6, def: 1.5, rate: 0.9),
            Make(ShipClass.Enforcer, "enforcer", "ENFORCER", "Control · Crowd", 0,
                new[] { "DISABLE", "STUN" },
                new[] { "Disables the toughest enemy in range", "Stuns when 3+ enemies cluster" },
                atk: 1.0, hp: 1.1, def: 1.0, rate: 1.0),
            Make(ShipClass.Analyst, "analyst", "ANALYST", "Recon · Spotter", 8,
                new[] { "DETECTION", "BIRD'S EYE" },
                new[] { "Reveals hidden enemies for the squad", "Scans when the field goes quiet" },
                atk: 0.9, hp: 0.9, def: 0.9, rate: 1.15),
            Make(ShipClass.Hacker, "hacker", "HACKER", "Burst · Evasion", 12,
                new[] { "STEALTH", "BYPASS" },
                new[] { "Vanishes below 40% HP", "Dashes out when surrounded" },
                atk: 1.4, hp: 0.7, def: 0.7, rate: 1.1),
        };

        // One campaign of 10 stages (1-1 … 1-10). The real catalog (CampaignCatalog) splits it in two halves
        // only because a sector must end on a boss; the UI shows it as one campaign.
        public static readonly SectorDef[] Sectors =
        {
            new SectorDef { Id = CampaignCatalog.FirstHalfId, Name = "INTEL SECTOR", EnemyName = "BOTNET", EnemyClass = "botnet" },
            new SectorDef { Id = CampaignCatalog.SecondHalfId, Name = "INTEL SECTOR", EnemyName = "SPYWARE", EnemyClass = "spyware" },
        };

        public static readonly PerkDef[] Perks =
        {
            new PerkDef { Id = "spyware_bane", Name = "SPYWARE BANE", Description = "+25% damage against Spyware", SectorId = CampaignCatalog.FirstHalfId, CostDrives = 3 },
            new PerkDef { Id = "slow_breach", Name = "SLOW BREACH", Description = "Breach timer runs 20% slower", SectorId = CampaignCatalog.FirstHalfId, CostDrives = 3 },
            new PerkDef { Id = "coin_magnet", Name = "COIN MAGNET", Description = "+15% coins from every kill", SectorId = CampaignCatalog.FirstHalfId, CostDrives = 5 },
            new PerkDef { Id = "malware_bane", Name = "MALWARE BANE", Description = "+25% damage against Malware", SectorId = CampaignCatalog.SecondHalfId, CostDrives = 4 },
            new PerkDef { Id = "ransomware_bane", Name = "RANSOMWARE BANE", Description = "+25% damage against Ransomware", SectorId = CampaignCatalog.SecondHalfId, CostDrives = 5 },
            new PerkDef { Id = "botnet_bane", Name = "BOTNET BANE", Description = "+25% damage against Botnets", SectorId = CampaignCatalog.SecondHalfId, CostDrives = 6 },
        };

        public static ClassDef Get(ShipClass shipClass) => Classes[(int)shipClass];

        public static ClassDef GetById(string id)
        {
            foreach (ClassDef c in Classes)
                if (c.Id == id) return c;
            return null;
        }

        public static SectorDef GetSector(string id)
        {
            foreach (SectorDef s in Sectors)
                if (s.Id == id) return s;
            return Sectors[0];
        }

        /// <summary>The real 10-stage campaign (stage ids "1-1" … "1-10").</summary>
        public static List<SectorInfo> BuildCampaign() => CampaignCatalog.Build();

        /// <summary>Stage ids are already the display label ("1-4").</summary>
        public static string StageLabel(StageInfo stage) => stage.Id;

        /// <summary>USS enemy class for an enemy family ("botnet", "spyware", …).</summary>
        public static string EnemyClassOf(EnemyFamily family) => family.ToString().ToLowerInvariant();

        private static ClassDef Make(ShipClass cls, string id, string name, string role, int unlock,
            string[] skills, string[] rules, double atk, double hp, double def, double rate)
        {
            return new ClassDef
            {
                Class = cls,
                Id = id,
                Name = name,
                Role = role,
                UnlockDrives = unlock,
                Skills = skills,
                SkillRules = rules,
                Table = new UpgradeTable(
                    new GrowthCurve(10 * atk, 2 * atk, 50, 1.13),
                    new GrowthCurve(120 * hp, 12 * hp, 40, 1.12),
                    new GrowthCurve(4 * def, 1 * def, 60, 1.14),
                    new GrowthCurve(1.0 * rate, 0.05 * rate, 120, 1.18)),
            };
        }
    }
}
