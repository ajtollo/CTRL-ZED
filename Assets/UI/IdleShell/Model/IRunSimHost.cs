using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// What the shell's battle (<see cref="StubRunSimulation"/>) reads from a model: squad stats, orders,
    /// OS values and perks. Both <see cref="StubShellModel"/> and the real-game model implement it.
    /// </summary>
    internal interface IRunSimHost
    {
        long Power { get; }
        long OsMaxHp { get; }
        double OsRegen { get; }
        bool HasPerk(string perkId);
        bool IsUnlocked(ShipClass shipClass);
        ShipStats GetShipStats(ShipClass shipClass);
        /// <summary>The class's level-0 stats: battle damage scales with attack relative to these.</summary>
        ShipStats GetBaseShipStats(ShipClass shipClass);
        int GetSkillLevel(ShipClass shipClass, int index);
        ShipStance GetStance(ShipClass shipClass);
        TargetPriority GetPriority(ShipClass shipClass);
    }
}
