using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CtrlZed.Logic.Combat;

[CreateAssetMenu(menuName = "Configs/Enemy")]
public class EnemyConfig : ScriptableObject
{
    public string enemyName;
    public float maxHealth = 50f;
    public float baseDamage = 10f;
    public float defense = 10f;
    public float dex = 10f;
    public int experienceToGive = 10;
    public GameObject destroyEffect;
    public Sprite sprite;
    public int difficultyMultiplier = 3;

    [Header("AI Settings")]
    public float movementSpeed = 3f;

    public float detectionRange = 5f;
    public float stopDistance = 1f;

    [Header("Attack")]
    [Tooltip("Charger: hits on contact. Shooter: stops at range and shoots ships (or the core). Siege: shoots the core from range.")]
    public EnemyRole role = EnemyRole.Charger;
    [Tooltip("Ranged roles: how far away it stops and fires (world units).")]
    public float attackRange = 6f;
    [Tooltip("Ranged roles: seconds between shots.")]
    public float fireInterval = 1.8f;
    [Tooltip("Ranged roles: shot speed (world units per second).")]
    public float shotSpeed = 8f;

    [Header("Misc")]
    public List<LootDropData> lootDrops;
}
