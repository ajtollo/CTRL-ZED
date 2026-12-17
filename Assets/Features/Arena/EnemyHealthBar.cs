using UnityEngine;

/// <summary>
/// Small HP bar above an enemy token (Figma run screen). Stays upright while the enemy rotates.
/// </summary>
[RequireComponent(typeof(EnemyService))]
public class EnemyHealthBar : MonoBehaviour
{
    private const float Height = 0.16f;
    private const float Gap = 0.18f;

    private EnemyService enemy;
    private Transform root;
    private Transform fill;
    private float width;
    private float yOffset;

    public static EnemyHealthBar Attach(EnemyService enemy, float tokenDiameter, int sortingOrder = 20)
    {
        if (!enemy.TryGetComponent<EnemyHealthBar>(out var bar)) bar = enemy.gameObject.AddComponent<EnemyHealthBar>();
        bar.Build(tokenDiameter, sortingOrder);
        return bar;
    }

    private void Build(float tokenDiameter, int sortingOrder)
    {
        enemy = GetComponent<EnemyService>();
        width = tokenDiameter;
        yOffset = tokenDiameter * 0.5f + Gap;

        if (root != null) Destroy(root.gameObject);
        root = new GameObject("HP Bar").transform;
        root.SetParent(transform, false);

        var back = MakeQuad("Back", ArenaArt.Ink, sortingOrder);
        back.localScale = new Vector3(width + 0.06f, Height + 0.06f, 1f);

        fill = MakeQuad("Fill", ArenaArt.Danger, sortingOrder + 1);
        UpdateBar();
    }

    private Transform MakeQuad(string name, Color color, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = ArenaArt.White;
        sr.color = color;
        sr.sortingOrder = order;
        return go.transform;
    }

    private void LateUpdate() => UpdateBar();

    private void UpdateBar()
    {
        if (root == null || enemy == null) return;

        // Keep upright and unscaled in world space, centred above the token.
        root.rotation = Quaternion.identity;
        root.position = transform.position + Vector3.up * yOffset;
        Vector3 s = transform.lossyScale;
        root.localScale = new Vector3(1f / Mathf.Max(Mathf.Abs(s.x), 1e-4f), 1f / Mathf.Max(Mathf.Abs(s.y), 1e-4f), 1f);

        float max = enemy.GetMaxHealth();
        float pct = max > 0 ? Mathf.Clamp01(enemy.CurrentHP / max) : 0f;
        fill.localScale = new Vector3(width * pct, Height, 1f);
        fill.localPosition = new Vector3(-width * (1f - pct) * 0.5f, 0f, 0f); // anchor left
    }
}
