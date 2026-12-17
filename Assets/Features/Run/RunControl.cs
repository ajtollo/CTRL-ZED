using System.Collections.Generic;
using CtrlZed.Logic.Combat;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// What the hub UI calls to drive runs, and the live squad readout for the run panel.
///  - StartStage: selects the stage in the profile and loads the battle scene ("Gameplay").
///    RunStartedEvent fires once the squad is spawned; RunEndedEvent and RunRewardsEvent when it ends.
///  - Retreat: ends the run now and keeps the coins earned.
///  - SetSpeed: 1x / 2x / 3x (Time.timeScale, reset when the run ends).
///  - Endless is Phase 5 and not available yet.
/// </summary>
public static class RunControl
{
    public const string BattleScene = "Gameplay";

    /// <summary>True while a battle is set up and not yet ended.</summary>
    public static bool IsRunning
    {
        get
        {
            var gm = ServiceLocator.TryGet<IGameplayManager>();
            return gm != null && gm.IsGameActive && !gm.LastRunEndReason.HasValue &&
                   (gm.CurrentState == GameplayState.Start || gm.CurrentState == GameplayState.Playing);
        }
    }

    public static string CurrentStageId => ServiceLocator.TryGet<RunRewardCollector>()?.StageId;

    /// <summary>Starts a run on <paramref name="stageId"/> (or the selected stage). False if it's locked or a run is going.</summary>
    public static bool StartStage(string stageId = null)
    {
        if (IsRunning) return false;
        var profile = ProfileService.Instance.EnsureLoaded();
        if (!string.IsNullOrEmpty(stageId) && stageId != profile.SelectedStageId && !profile.SelectStage(stageId)) return false;

        var states = GameStateManager.Instance;
        if (states == null)
        {
            Debug.LogError("[RunControl] No GameStateManager: start the game from the boot scene to load a battle.");
            return false;
        }
        states.SetState(GameState.Gameplay).Forget();
        return true;
    }

    /// <summary>Endless mode is Phase 5; always false for now.</summary>
    public static bool StartEndless() => false;

    public static void Retreat() => ServiceLocator.TryGet<IGameplayManager>()?.Retreat();

    public static void SetSpeed(int speed) => RunSpeed.Set(speed);

    /// <summary>One entry per squad ship, in spawn order (leader first). Empty outside a battle.</summary>
    public static List<ShipStatusView> GetSquadStatus()
    {
        var result = new List<ShipStatusView>();
        var ships = ServiceLocator.TryGet<IFollowerManager>()?.GetShips();
        if (ships == null) return result;
        var profile = ProfileService.Instance.Profile;

        foreach (var ship in ships)
        {
            if (ship == null) continue;
            var state = ship.GetCharacterState();
            string id = state?.data?.GetID();
            float max = state?.data != null ? state.data.GetMaxHealth() : 0f;
            var view = new ShipStatusView
            {
                ClassId = id,
                Hp = state?.currentHealth ?? 0f,
                MaxHp = max,
                Hp01 = max > 0f && state != null ? Mathf.Clamp01(state.currentHealth / max) : 0f,
                Down = ship.isDead,
                IsLeader = profile != null && id == profile.Leader,
                Stance = profile != null && id != null ? profile.GetStance(id) : ShipStance.Neutral,
                Priority = profile != null && id != null ? profile.GetPriority(id) : TargetPriority.Nearest,
            };

            if (ship.TryGetComponent<SkillAutoCaster>(out var caster))
            {
                view.Skills = new SkillStatusView[caster.SkillCount];
                for (int i = 0; i < caster.SkillCount; i++)
                {
                    var config = caster.Holder != null ? caster.Holder.GetSkill(i)?.GetSkillConfig() : null;
                    var status = caster.GetSkillStatus(i);
                    float cooldown = config != null ? config.cooldown : 0f;
                    view.Skills[i] = new SkillStatusView
                    {
                        Name = config != null ? config.skillName : null,
                        State = status.State,
                        SecondsLeft = (float)status.SecondsLeft,
                        DisplaySeconds = status.DisplaySeconds,
                        Cooldown01 = status.State == SkillState.Ready ? 0f
                            : status.State == SkillState.Casting ? 1f
                            : cooldown > 0f ? Mathf.Clamp01((float)status.SecondsLeft / cooldown) : 0f,
                    };
                }
            }
            else view.Skills = new SkillStatusView[0];

            result.Add(view);
        }
        return result;
    }
}

/// <summary>A squad ship as the run panel shows it.</summary>
public sealed class ShipStatusView
{
    public string ClassId;
    public float Hp;
    public float MaxHp;
    public float Hp01;
    public bool Down;
    public bool IsLeader;
    public ShipStance Stance;
    public TargetPriority Priority;
    public SkillStatusView[] Skills;
}

/// <summary>A skill chip: "LIGHT HEAL 4s", "BLOCK CASTING", "STEALTH READY".</summary>
public sealed class SkillStatusView
{
    public string Name;
    public SkillState State;
    public float SecondsLeft;
    public int DisplaySeconds;
    /// <summary>0 = ready, 1 = just cast / casting, falling to 0 as the cooldown ends.</summary>
    public float Cooldown01;
}
