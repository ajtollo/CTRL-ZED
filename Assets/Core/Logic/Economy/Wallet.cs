using System;

namespace CtrlZed.Logic.Economy
{
    /// <summary>
    /// Coins and Drives. Balances never go negative; additions clamp at <see cref="long.MaxValue"/>.
    /// Raises <see cref="Changed"/> after every balance change.
    /// </summary>
    public sealed class Wallet
    {
        /// <summary>Raised after Coins or Drives changed.</summary>
        public event Action Changed;

        public long Coins { get; private set; }
        public long Drives { get; private set; }

        /// <exception cref="ArgumentOutOfRangeException">A starting balance is negative.</exception>
        public Wallet(long coins = 0, long drives = 0)
        {
            if (coins < 0) throw new ArgumentOutOfRangeException(nameof(coins), coins, "Balance must be >= 0.");
            if (drives < 0) throw new ArgumentOutOfRangeException(nameof(drives), drives, "Balance must be >= 0.");
            Coins = coins;
            Drives = drives;
        }

        /// <summary>Balance of <paramref name="currency"/>.</summary>
        public long Get(Currency currency)
        {
            switch (currency)
            {
                case Currency.Coins: return Coins;
                case Currency.Drives: return Drives;
                default: throw new ArgumentOutOfRangeException(nameof(currency), currency, "Unknown currency.");
            }
        }

        /// <summary>
        /// Adds <paramref name="amount"/>. Zero is a no-op (no event). Clamps at <see cref="long.MaxValue"/>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is negative.</exception>
        public void Add(Currency currency, long amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use TrySpend to remove currency.");
            if (amount == 0) return;

            long current = Get(currency);
            long next = amount > long.MaxValue - current ? long.MaxValue : current + amount;
            if (next == current) return;
            Set(currency, next);
            Changed?.Invoke();
        }

        /// <summary>True if the balance covers a positive <paramref name="amount"/>.</summary>
        public bool CanAfford(Currency currency, long amount) => amount > 0 && Get(currency) >= amount;

        /// <summary>
        /// Spends <paramref name="amount"/>. Returns false and changes nothing when
        /// <paramref name="amount"/> &lt;= 0 or the balance is too low.
        /// </summary>
        public bool TrySpend(Currency currency, long amount)
        {
            if (!CanAfford(currency, amount)) return false;
            Set(currency, Get(currency) - amount);
            Changed?.Invoke();
            return true;
        }

        public void AddCoins(long amount) => Add(Currency.Coins, amount);
        public void AddDrives(long amount) => Add(Currency.Drives, amount);
        public bool TrySpendCoins(long amount) => TrySpend(Currency.Coins, amount);
        public bool TrySpendDrives(long amount) => TrySpend(Currency.Drives, amount);

        private void Set(Currency currency, long value)
        {
            if (currency == Currency.Coins) Coins = value;
            else Drives = value;
        }
    }
}
