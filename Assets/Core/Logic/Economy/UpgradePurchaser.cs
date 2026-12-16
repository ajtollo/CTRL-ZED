using System;

namespace CtrlZed.Logic.Economy
{
    /// <summary>
    /// Buys stat levels for one class: spends Coins from a <see cref="Wallet"/> using the costs in an
    /// <see cref="UpgradeTable"/> and increments the matching <see cref="ClassUpgradeLevels"/> entry.
    /// </summary>
    public sealed class UpgradePurchaser
    {
        private readonly Wallet _wallet;
        private readonly UpgradeTable _table;
        private readonly ClassUpgradeLevels _levels;

        public UpgradePurchaser(Wallet wallet, UpgradeTable table, ClassUpgradeLevels levels)
        {
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _table = table ?? throw new ArgumentNullException(nameof(table));
            _levels = levels ?? throw new ArgumentNullException(nameof(levels));
        }

        /// <summary>Coin cost of the next level of <paramref name="stat"/>.</summary>
        public long GetNextCost(Stat stat) => _table.GetCost(stat, _levels);

        /// <summary>True if the next level can be bought right now.</summary>
        public bool CanUpgrade(Stat stat)
        {
            if (_levels.GetLevel(stat) == int.MaxValue) return false;
            long cost = GetNextCost(stat);
            return cost == 0 || _wallet.CanAfford(Currency.Coins, cost);
        }

        /// <summary>
        /// Spends the next level's cost and increments the level. Returns false and changes nothing
        /// when Coins are insufficient or the level is already at <see cref="int.MaxValue"/>.
        /// A level whose cost rounds to 0 is granted for free.
        /// </summary>
        public bool TryUpgrade(Stat stat)
        {
            int level = _levels.GetLevel(stat);
            if (level == int.MaxValue) return false;

            long cost = GetNextCost(stat);
            if (cost > 0 && !_wallet.TrySpend(Currency.Coins, cost)) return false;

            _levels.SetLevel(stat, level + 1);
            return true;
        }
    }
}
