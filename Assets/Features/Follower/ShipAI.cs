using System.Collections.Generic;
using CtrlZed.Logic.Combat;
using UnityEngine;

/// <summary>
/// Automatic ship behaviour for the idle auto-battler. Replaces player input and Follower.
///  - Guard: hold a slot on a ring around the OS core, facing outward.
///  - Engage: when an enemy is inside the engage radius (measured from the core), move to
///    keep a firing distance from the chosen target, aim at it and fire.
/// Each ship has orders from the profile (changeable any time, read live):
///  - Stance (Passive / Neutral / Aggressive): how far from the core it fights and how close it gets.
///  - Target priority (Nearest, Ranged, Chargers, Siege, Weakest, Toughest): who it shoots first.
///    Enemies about to reach the core are always shot first.
/// Moves through PlayerMovement (physics velocity), fires through PlayerGameplayService.Fire,
/// which is rate-limited by the weapon itself.
/// </summary>
[RequireComponent(typeof(PlayerGameplayService))]
public class ShipAI : MonoBehaviour
{
    [Header("Guard")]
    [SerializeField] private float guardRadius = 3f;
    [Tooltip("Ships only chase enemies inside this distance from the core.")]
    [SerializeField] private float engageRadius = 12f;

    [Header("Combat")]
    [SerializeField] private float fireRange = 9f;
    [Tooltip("Preferred distance to keep from the target.")]
    [SerializeField] private float keepDistance = 4f;

    private const float RetargetInterval = 0.2f;

    private PlayerGameplayService ship;
    private PlayerMovement movement;
    private IGameplayManager gameplayManager;
    private Transform core;
    private Vector2 guardOffset;
    private EnemyService target;
    private float nextRetarget;
    private Vector2 guardDirection;
    private string classId;
    private readonly List<TargetCandidate> candidates = new();
    private readonly List<EnemyService> candidateEnemies = new();

    public EnemyService CurrentTarget => target;
    public ShipStance Stance { get; private set; } = ShipStance.Neutral;
    public TargetPriority Priority { get; private set; } = TargetPriority.Nearest;

    public void Initialize(PlayerGameplayService ship, Transform core, int slotIndex, int slotCount)
    {
        this.ship = ship;
        this.core = core;
        movement = GetComponent<PlayerMovement>();
        gameplayManager = ServiceLocator.Get<IGameplayManager>();

        float angle = (slotCount > 0 ? slotIndex / (float)slotCount : 0f) * Mathf.PI * 2f + Mathf.PI / 4f;
        guardDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        guardOffset = guardDirection * guardRadius;
        classId = ship.GetCharacterState()?.data?.GetID();
        RefreshOrders();
        nextRetarget = Time.time + Random.Range(0f, RetargetInterval);
    }

    /// <summary>Sets orders directly (e.g. from a test); normally they are read from the profile.</summary>
    public void SetOrders(ShipStance stance, TargetPriority priority)
    {
        Stance = stance;
        Priority = priority;
        ApplyStance();
    }

    private void RefreshOrders()
    {
        var profile = ProfileService.Instance.Profile;
        if (profile != null && !string.IsNullOrEmpty(classId) && profile.Catalog.GetClass(classId) != null)
        {
            Stance = profile.GetStance(classId);
            Priority = profile.GetPriority(classId);
        }
        ApplyStance();
    }

    private void ApplyStance()
    {
        var s = ShipTactics.Settings(Stance);
        guardRadius = (float)s.GuardRadius;
        engageRadius = (float)s.EngageRadius;
        keepDistance = (float)s.KeepDistance;
        guardOffset = guardDirection * guardRadius;
    }

    /// <summary>Stops the ship (used when it is destroyed).</summary>
    public void Halt()
    {
        target = null;
        movement?.SetInput(Vector2.zero);
        enabled = false;
    }

    private Vector2 CorePosition => core != null ? (Vector2)core.position : Vector2.zero;

    private void Update()
    {
        if (ship == null || movement == null) return;

        if (ship.isDead || gameplayManager == null || gameplayManager.CurrentState != GameplayState.Playing)
        {
            movement.SetInput(Vector2.zero);
            target = null;
            return;
        }

        if (Time.time >= nextRetarget || !SkillTargeting.IsValid(target))
        {
            nextRetarget = Time.time + RetargetInterval;
            RefreshOrders(); // orders can change mid-run
            target = PickTarget();
        }

        if (target != null) Engage();
        else Guard();
    }

    private EnemyService PickTarget()
    {
        Vector2 pos = transform.position;
        Vector2 corePos = CorePosition;

        candidates.Clear();
        candidateEnemies.Clear();
        foreach (var e in SkillTargeting.ActiveEnemies)
        {
            if (!SkillTargeting.IsValid(e)) continue;
            Vector2 ep = e.transform.position;
            candidates.Add(new TargetCandidate((ep - pos).magnitude, (ep - corePos).magnitude, e.Role, e.CurrentHP, e.IsBoss));
            candidateEnemies.Add(e);
        }
        int index = ShipTactics.PickTarget(candidates, Priority, engageRadius);
        return index >= 0 ? candidateEnemies[index] : null;
    }

    private void Engage()
    {
        Vector2 pos = transform.position;
        Vector2 targetPos = target.transform.position;
        Vector2 toTarget = targetPos - pos;
        float dist = toTarget.magnitude;
        Vector2 dir = dist > 0.001f ? toTarget / dist : Vector2.up;

        Vector2 move;
        if (dist > keepDistance) move = dir;                       // close in
        else if (dist < keepDistance * 0.6f) move = -dir;          // back off
        else move = new Vector2(-dir.y, dir.x) * 0.5f;             // strafe while in the sweet spot

        // Don't get dragged too far from the core.
        Vector2 fromCore = pos - CorePosition;
        if (fromCore.magnitude > engageRadius) move = (-fromCore).normalized;

        movement.SetInput(move);
        movement.SetAimTarget(targetPos);

        if (dist <= fireRange) ship.Fire();
    }

    private void Guard()
    {
        Vector2 pos = transform.position;
        Vector2 slot = CorePosition + guardOffset;
        Vector2 toSlot = slot - pos;
        float dist = toSlot.magnitude;

        // Slow down as the ship arrives so it doesn't jitter around the slot.
        movement.SetInput(dist > 0.2f ? toSlot / dist * Mathf.Clamp01(dist) : Vector2.zero);
        movement.SetAimTarget(pos + (guardOffset.sqrMagnitude > 0f ? guardOffset : Vector2.up));
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, fireRange);
        if (core != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(core.position, engageRadius);
        }
    }
}
