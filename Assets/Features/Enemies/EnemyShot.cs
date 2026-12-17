using UnityEngine;

/// <summary>
/// A shot fired by a Shooter or Siege enemy. Flies straight and hits the first ship or the OS core it
/// touches. Ships apply their own Defense and 2s hit immunity, the same as contact hits; stealthed and
/// destroyed ships are passed through. Built at runtime, so it needs no prefab or physics layer.
/// </summary>
public class EnemyShot : MonoBehaviour
{
    private const float ShipHitRadius = 0.6f;
    private const float CoreHitRadius = 1.3f;
    private const float Size = 0.28f;
    private const float Lifetime = 4f;

    private Vector2 velocity;
    private float damage;
    private float age;
    private IFollowerManager followerManager;

    public static EnemyShot Fire(Vector2 from, Vector2 direction, float speed, float damage, Color color)
    {
        var go = new GameObject("EnemyShot");
        go.transform.position = from;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = ArenaArt.White;
        sr.color = color;
        sr.sortingOrder = 15;
        go.transform.localScale = new Vector3(Size, Size, 1f);
        go.transform.up = direction;

        var shot = go.AddComponent<EnemyShot>();
        shot.velocity = direction.normalized * speed;
        shot.damage = damage;
        shot.followerManager = ServiceLocator.TryGet<IFollowerManager>();
        return shot;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= Lifetime) { Destroy(gameObject); return; }

        transform.position += (Vector3)(velocity * Time.deltaTime);
        Vector2 pos = transform.position;

        var ships = followerManager?.GetShips();
        if (ships != null)
        {
            foreach (var ship in ships)
            {
                if (ship == null || ship.isDead || ship.IsStealthed) continue;
                if (((Vector2)ship.transform.position - pos).sqrMagnitude > ShipHitRadius * ShipHitRadius) continue;
                ship.TakeDamage(damage, gameObject);
                Destroy(gameObject);
                return;
            }
        }

        var core = ServiceLocator.TryGet<OSCore>();
        if (core != null && !core.isDead &&
            ((Vector2)core.transform.position - pos).sqrMagnitude <= CoreHitRadius * CoreHitRadius)
        {
            core.TakeDamage(damage, gameObject);
            Destroy(gameObject);
        }
    }
}
