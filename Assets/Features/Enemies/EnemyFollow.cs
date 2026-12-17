using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CtrlZed.Logic.Combat;

public class EnemyFollow : MonoBehaviour
{
    [Header("Movement Setting")]
    [SerializeField] private float m_Speed = 4f;
    [SerializeField] private float m_RotationSpeed = 8f;
    [SerializeField] private float m_StopDistance = 3f;
    [SerializeField] private float m_SlowMultiplier = 1f;
    [Header("Boids Setting")]
    [SerializeField] private float m_DetectionDistance = 1f;
    [SerializeField] private float m_SeparationWeight = 1f;
    [SerializeField] private float m_AlignmentWeight = 1f;
    [SerializeField] private float m_CohesionWeight = 1f;

    private Vector2 m_direction = Vector2.zero;
    private float m_MovementSpeedBlend;

    public Transform target;
    public Rigidbody2D rb;
    public float followRange = 5f;
    public bool alwaysFollow = false;
    private Vector2 m_SeparationFore = Vector2.zero;
    public LayerMask ignoreLayer;

    private EnemyService service;
    private bool isStunned = false;
    [Header("Targeting")]
    [Tooltip("Enemies attack a ship closer than this; otherwise they head for the OS core.")]
    [SerializeField] private float m_AggroRange = 4f;
    private const float RetargetInterval = 0.5f;
    private float m_NextRetarget;
    private bool m_TargetIsCore;

    // Attack role (from EnemyConfig): chargers hit on contact, shooters/siege stop at range and fire.
    private EnemyRole m_Role;
    private float m_AttackRange;
    private float m_FireInterval;
    private float m_ShotSpeed;
    private float m_NextShot;
    private bool m_Holding;

    public EnemyRole Role => m_Role;

    private IFollowerManager followerManager;
    private IEnemyManager enemyManager;

    public void Initialize(EnemyService service)
    {
        this.service = service;
        target = null;
        var config = service.GetConfig();
        m_StopDistance = config.stopDistance;
        m_DetectionDistance = config.detectionRange;
        m_Role = config.role;
        m_AttackRange = Mathf.Max(0f, config.attackRange);
        m_FireInterval = Mathf.Max(0.2f, config.fireInterval);
        m_ShotSpeed = Mathf.Max(1f, config.shotSpeed);
        m_AggroRange = (float)EnemyTactics.AggroRange(m_Role, m_AggroRange, m_AttackRange);
        m_NextShot = Time.time + UnityEngine.Random.Range(0.3f, m_FireInterval); // stagger first shots
        m_Holding = false;

        // Cache DI references
        followerManager = ServiceLocator.Get<IFollowerManager>();
        enemyManager = ServiceLocator.Get<IEnemyManager>();
        m_NextRetarget = Time.time + UnityEngine.Random.Range(0f, RetargetInterval); // spread retargeting across frames
        Refresh();
    }

    /// <summary>
    /// Picks a target: the nearest alive, non-stealthed ship within aggro range, otherwise the OS core.
    /// </summary>
    public void Refresh()
    {
        Transform best = null;
        float bestSqr = m_AggroRange * m_AggroRange;
        Vector2 pos = transform.position;

        if (EnemyTactics.TargetsShips(m_Role) && (enemyManager == null || !enemyManager.InStealth))
        {
            var ships = followerManager?.GetShips();
            if (ships != null)
            {
                foreach (var ship in ships)
                {
                    if (ship == null || ship.isDead || ship.IsStealthed) continue;
                    float d = ((Vector2)ship.transform.position - pos).sqrMagnitude;
                    if (d <= bestSqr) { bestSqr = d; best = ship.transform; }
                }
            }
        }

        m_TargetIsCore = best == null;
        if (best == null)
        {
            var core = ServiceLocator.TryGet<OSCore>();
            best = core != null && !core.isDead ? core.transform : null;
        }
        target = best;
    }

    private void Update()
    {
        if (Time.time >= m_NextRetarget)
        {
            m_NextRetarget = Time.time + RetargetInterval;
            Refresh();
        }

        if (target != null && !isStunned)
        {
            FollowTarget();
            TryFire();
        }
    }
    private void FollowTarget()
    {
        m_SeparationFore = Vector2.zero;
        m_direction = target.position - transform.position;
        float distance = m_direction.magnitude;

        var neigbours = GetNeighbours();
        if (neigbours.Length > 0)
        {
            CalculateSeparationForce(neigbours);
            ApplyAllAlignment(neigbours);
            ApplyCohesion(neigbours);
        }
        // Chargers run into their target (all the way into the core, so they leak).
        // Shooters and siege enemies stop at range and hold.
        var move = EnemyTactics.Move(m_Role, distance, m_AttackRange, m_StopDistance, m_TargetIsCore, m_Holding);
        m_Holding = move == EnemyMove.Hold;
        if (move == EnemyMove.Advance)
        {
            MoveTowardsTarget();
        }
        else
        {
            StopMove();
        }
        RotateTowardsTarget();
    }

    private void TryFire()
    {
        if (Time.time < m_NextShot) return;
        Vector2 toTarget = target.position - transform.position;
        if (!EnemyTactics.CanFire(m_Role, toTarget.magnitude, m_AttackRange)) return;

        m_NextShot = Time.time + m_FireInterval;
        Vector2 dir = toTarget.normalized;
        Color color = m_Role == EnemyRole.Siege ? new Color(1f, 0.55f, 0.15f) : ArenaArt.Danger;
        EnemyShot.Fire((Vector2)transform.position + dir * 0.5f, dir, m_ShotSpeed, service.GetAttack(), color);
    }

    private void ApplyCohesion(Collider2D[] neigbours)
    {
        Vector2 averagePosition = Vector2.zero;
        foreach (var neigbour in neigbours)
        {
            averagePosition += (Vector2)neigbour.transform.position;
        }
        averagePosition /= neigbours.Length;
        Vector2 cohesionDir = (averagePosition - (Vector2)transform.position).normalized;
        m_SeparationFore += cohesionDir * m_CohesionWeight;
    }

    private void ApplyAllAlignment(Collider2D[] neigbours)
    {
        Vector2 neighboursForward = Vector2.zero;

        foreach (var neigbour in neigbours)
        {
            neighboursForward += (Vector2)neigbour.transform.forward;
        }

        if (neighboursForward != Vector2.zero)
        {
            neighboursForward.Normalize();
        }

        m_SeparationFore += neighboursForward * m_AlignmentWeight;
    }

    private void CalculateSeparationForce(Collider2D[] neigbours)
    {
        // calculate direction to the neigbour
        // calcuate distance from the neighbour
        // calculate opposite vector
        foreach (var neigbour in neigbours)
        {
            Vector2 dir = (Vector2)neigbour.transform.position - (Vector2)transform.position;
            var distance = dir.magnitude;
            var away = -dir.normalized;

            if (distance > 0)
            {
                m_SeparationFore += (away / distance) * m_SeparationWeight;
            }
        }

    }

    private Collider2D[] GetNeighbours()
    {
        var followerMask = LayerMask.GetMask("Enemy");
        return Physics2D.OverlapCircleAll(transform.position, m_DetectionDistance, followerMask);
    }

    private void MoveTowardsTarget()
    {
        float effectiveSpeed = service.GetSpeed() * m_SlowMultiplier;

        m_direction = m_direction.normalized;
        var combinedDirection = (m_direction + m_SeparationFore).normalized;
        Vector2 movement = combinedDirection * effectiveSpeed * Time.deltaTime;
        rb.MovePosition(rb.position + movement);

        m_MovementSpeedBlend = Mathf.Lerp(m_MovementSpeedBlend, 1, Time.deltaTime * effectiveSpeed);
        // Animator blending here (optional)
    }

    private void StopMove()
    {
        m_MovementSpeedBlend = Mathf.Lerp(m_MovementSpeedBlend, 0, Time.deltaTime * service.GetSpeed());
        // Animator blending here (optional)
    }

    private void RotateTowardsTarget()
    {
        if (m_direction.sqrMagnitude > 0.001f) // Avoid NaN errors
        {
            float angle = Mathf.Atan2(m_direction.y, m_direction.x) * Mathf.Rad2Deg - 90f;
            rb.rotation = Mathf.LerpAngle(rb.rotation, angle, Time.deltaTime * m_RotationSpeed);
        }
    }
    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (((1 << collision.gameObject.layer) & ignoreLayer) != 0)
        {
            Physics2D.IgnoreCollision(collision.collider, GetComponent<Collider2D>());
            return;
        }
    }
    public void ApplySlow(float slowMultiplier)
    {
        m_SlowMultiplier = Mathf.Clamp(slowMultiplier, 0f, 1f);
    }
    public void ClearSlow()
    {
        m_SlowMultiplier = 1f;
    }
    public void ApplyStun(float slowMultiplier)
    {
        isStunned = true;
        var sr = gameObject.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            Color c = sr.color;
            c.a = 0.5f;
            sr.color = c;
        }
    }
    public void ClearStun()
    {
        isStunned = false;
        var sr = gameObject.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            Color c = sr.color;
            c.a = 1f;
            sr.color = c;
        }
    }
}
