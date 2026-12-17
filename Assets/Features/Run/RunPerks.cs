using CtrlZed.Logic.Meta;

/// <summary>
/// The OS perks in effect for the current run, set by GameplayManager at run start from the profile.
/// Read by enemy damage (bane perks), the breach timer (slow breach) and kill coins (coin magnet).
/// The run screen can show <see cref="Active"/> as status icons (id, name, description per perk).
/// </summary>
public static class RunPerks
{
    public static PerkEffects Current { get; private set; } = PerkEffects.None;

    public static System.Collections.Generic.IReadOnlyList<PerkDef> Active => Current.Active;

    public static void Set(PerkEffects effects) => Current = effects ?? PerkEffects.None;
}
