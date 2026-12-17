/// <summary>
/// Implemented by skills that decide for themselves when the auto-battler should cast them.
/// <see cref="SkillAutoCaster"/> only asks when the skill is off cooldown (CanActivate is true).
/// Skills that don't implement this are cast whenever an enemy is within
/// <see cref="SkillAutoCaster.DefaultEngageRadius"/>.
/// </summary>
public interface ISkillAutoCast
{
    bool ShouldAutoCast(AutoCastContext context);
}
