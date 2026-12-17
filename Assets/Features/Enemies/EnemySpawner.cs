using System;
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Random = UnityEngine.Random;

public class EnemySpawner : MonoBehaviour
{

    public Transform minPos;
    public Transform maxPos;
    public GameObject prefab;
    public EnemyService SpawnEnemy(EnemyConfig enemyConfig, EnemySpawnInfo spawnInfo = null)
    {
        Vector2 spawnPoint = GetRandomSpawnPoint();
        var go = Instantiate(prefab, spawnPoint, Quaternion.identity);
        var enemy = go.GetComponent<EnemyService>();
        enemy.Initialize(enemyConfig, spawnInfo);

        // Apply any active antivirus debuffs to the newly spawned enemy
        ServiceLocator.Get<IStatusEffectManager>()?.ApplyActiveBuffsToEntity(go);
        return enemy;
    }

    public Vector2 GetRandomSpawnPoint()
    {
        Vector2 spawnPoint;
        if (Random.Range(0, 1f) > 0.5)
        {
            spawnPoint.x = Random.Range(minPos.position.x, maxPos.position.x);
            if (Random.Range(0f, 1f) > 0.5)
            {
                spawnPoint.y = minPos.position.y;

            }
            else
            {
                spawnPoint.y = maxPos.position.y;

            }
        }
        else
        {
            spawnPoint.y = Random.Range(minPos.position.y, maxPos.position.y);
            if (Random.Range(0f, 1f) > 0.5)
            {
                spawnPoint.x = minPos.position.x;

            }
            else
            {
                spawnPoint.x = maxPos.position.x;
            }
        }

        return spawnPoint;
    }
}
