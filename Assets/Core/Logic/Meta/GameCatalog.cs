using System;
using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Economy;

namespace CtrlZed.Logic.Meta
{
    /// <summary>A ship class: stable id (as stored in saves), unlock price and upgrade curves.</summary>
    public sealed class ShipClassDef
    {
        public ShipClassDef(string id, string name, int unlockDrives, UpgradeTable table)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Class id is required.", nameof(id));
            Id = id;
            Name = name ?? id;
            UnlockDrives = Math.Max(0, unlockDrives);
            Table = table ?? throw new ArgumentNullException(nameof(table));
        }

        public string Id { get; }
        public string Name { get; }
        /// <summary>0 = owned from the start.</summary>
        public int UnlockDrives { get; }
        public UpgradeTable Table { get; }
    }

    /// <summary>Which OS stat to upgrade.</summary>
    public enum OsUpgrade
    {
        Health = 0,
        Regen = 1,
    }

    /// <summary>
    /// All static numbers of the meta game: classes, curves, Power weights and the campaign.
    /// <see cref="CreateDefault"/> matches the numbers the idle-shell UI was built on.
    /// </summary>
    public sealed class GameCatalog
    {
        public const int MaxSquadSize = 4;

        public GameCatalog(IEnumerable<ShipClassDef> classes, GrowthCurve osHealth, GrowthCurve osRegen,
            PowerWeights weights, IEnumerable<SectorInfo> campaign)
        {
            Classes = new List<ShipClassDef>(classes ?? throw new ArgumentNullException(nameof(classes)));
            OsHealth = osHealth ?? throw new ArgumentNullException(nameof(osHealth));
            OsRegen = osRegen ?? throw new ArgumentNullException(nameof(osRegen));
            Weights = weights;
            Campaign = new List<SectorInfo>(campaign ?? throw new ArgumentNullException(nameof(campaign)));
        }

        public IReadOnlyList<ShipClassDef> Classes { get; }
        public GrowthCurve OsHealth { get; }
        public GrowthCurve OsRegen { get; }
        public PowerWeights Weights { get; }
        public IReadOnlyList<SectorInfo> Campaign { get; }
        /// <summary>OS perks bought with Drives.</summary>
        public IReadOnlyList<PerkDef> Perks { get; private set; } = PerkCatalog.CreateDefault();
        /// <summary>Coins a brand-new save starts with (enough for the onboarding's first upgrades).</summary>
        public long StartingCoins { get; set; } = 300;
        /// <summary>Coins earned while the game is closed (up to 8 hours).</summary>
        public CtrlZed.Logic.Idle.OfflineEarningsConfig Offline { get; private set; } =
            new CtrlZed.Logic.Idle.OfflineEarningsConfig { CoinsPerMinutePerStage = 12, CoinsPerMinutePerEndlessWave = 4 };

        public GameCatalog WithPerks(IEnumerable<PerkDef> perks) { Perks = new List<PerkDef>(perks); return this; }
        /// <summary>
        /// Offline earnings = this share of the patrol stage's coins per minute at par (plus the
        /// Endless part of <see cref="Offline"/>). Below 1 so playing beats being away.
        /// </summary>
        public double OfflineShareOfPatrol { get; set; } = 0.25;

        public GameCatalog WithOffline(CtrlZed.Logic.Idle.OfflineEarningsConfig offline) { Offline = offline; return this; }

        public PerkDef GetPerk(string perkId)
        {
            foreach (var p in Perks) if (p.Id == perkId) return p;
            return null;
        }

        public ShipClassDef GetClass(string classId)
        {
            foreach (var c in Classes)
                if (string.Equals(c.Id, classId, StringComparison.Ordinal)) return c;
            return null;
        }

        public GrowthCurve OsCurve(OsUpgrade stat) => stat == OsUpgrade.Health ? OsHealth : OsRegen;

        public static GameCatalog CreateDefault()
        {
            return new GameCatalog(
                new[]
                {
                    MakeClass("defender", "Defender", 0, atk: 0.7, hp: 1.6, def: 1.5, rate: 0.9),
                    MakeClass("enforcer", "Enforcer", 0, atk: 1.0, hp: 1.1, def: 1.0, rate: 1.0),
                    MakeClass("analyst", "Analyst", 8, atk: 0.9, hp: 0.9, def: 0.9, rate: 1.15),
                    MakeClass("hacker", "Hacker", 12, atk: 1.4, hp: 0.7, def: 0.7, rate: 1.1),
                },
                osHealth: new GrowthCurve(500, 60, 80, 1.15),
                osRegen: new GrowthCurve(2, 0.5, 150, 1.2),
                weights: new PowerWeights(attack: 6, health: 0.5, defense: 8, osHealth: 0.3),
                campaign: CampaignCatalog.Build());
        }

        private static ShipClassDef MakeClass(string id, string name, int unlockDrives,
            double atk, double hp, double def, double rate)
        {
            return new ShipClassDef(id, name, unlockDrives, new UpgradeTable(
                new GrowthCurve(10 * atk, 2 * atk, 50, 1.13),
                new GrowthCurve(120 * hp, 12 * hp, 40, 1.12),
                new GrowthCurve(4 * def, 1 * def, 60, 1.14),
                new GrowthCurve(1.0 * rate, 0.05 * rate, 120, 1.18)));
        }
    }
}
