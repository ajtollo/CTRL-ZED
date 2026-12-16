using System;

namespace CtrlZed.Logic.Economy
{
    /// <summary>
    /// Saved upgrade levels of one class. Plain public fields so Unity's JsonUtility can serialize it
    /// (no dictionaries).
    /// </summary>
    [Serializable]
    public class ClassUpgradeLevels
    {
        /// <summary>Stable class id (see ClassRegistry).</summary>
        public string classId;
        public int attackLevel;
        public int healthLevel;
        public int defenseLevel;
        public int fireRateLevel;

        /// <summary>Parameterless constructor for serializers.</summary>
        public ClassUpgradeLevels() { }

        public ClassUpgradeLevels(string classId)
        {
            this.classId = classId;
        }

        /// <summary>Current level of <paramref name="stat"/>.</summary>
        public int GetLevel(Stat stat)
        {
            switch (stat)
            {
                case Stat.Attack: return attackLevel;
                case Stat.Health: return healthLevel;
                case Stat.Defense: return defenseLevel;
                case Stat.FireRate: return fireRateLevel;
                default: throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown stat.");
            }
        }

        /// <summary>Sets the level of <paramref name="stat"/>; must be &gt;= 0.</summary>
        public void SetLevel(Stat stat, int level)
        {
            if (level < 0) throw new ArgumentOutOfRangeException(nameof(level), level, "Level must be >= 0.");
            switch (stat)
            {
                case Stat.Attack: attackLevel = level; break;
                case Stat.Health: healthLevel = level; break;
                case Stat.Defense: defenseLevel = level; break;
                case Stat.FireRate: fireRateLevel = level; break;
                default: throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unknown stat.");
            }
        }
    }
}
