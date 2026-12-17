using UnityEngine;

/// <summary>
/// Shows a unit as an upright circular token (Figma run screen) instead of its rotating sprite.
/// The root keeps rotating for aiming and firing; the token stays upright.
/// The root SpriteRenderer is hidden but stays the source of truth: its colour (death grey,
/// stealth fade, heal tint) and material (damage flash) are mirrored onto the token every frame.
/// </summary>
public class TokenVisual : MonoBehaviour
{
    private SpriteRenderer source;
    private SpriteRenderer token;

    public SpriteRenderer Renderer => token;
    public float Diameter { get; private set; }

    /// <summary>Adds (or updates) the token on <paramref name="target"/>. Does nothing if sprite is null.</summary>
    public static TokenVisual Apply(GameObject target, Sprite sprite, float diameter, int sortingOrder = 10)
    {
        if (target == null || sprite == null) return null;
        if (!target.TryGetComponent<TokenVisual>(out var visual)) visual = target.AddComponent<TokenVisual>();
        visual.Setup(sprite, diameter, sortingOrder);
        return visual;
    }

    private void Setup(Sprite sprite, float diameter, int sortingOrder)
    {
        source = GetComponent<SpriteRenderer>();
        if (token == null)
        {
            var go = new GameObject("Token");
            go.transform.SetParent(transform, false);
            token = go.AddComponent<SpriteRenderer>();
        }

        token.sprite = sprite;
        Diameter = diameter;
        if (source != null)
        {
            token.sortingLayerID = source.sortingLayerID;
            source.enabled = false;
        }
        token.sortingOrder = sortingOrder;
        Sync();
    }

    private void LateUpdate() => Sync();

    private void Sync()
    {
        if (token == null) return;

        var t = token.transform;
        t.rotation = Quaternion.identity;

        // World diameter regardless of the parent's scale.
        float spriteSize = Mathf.Max(token.sprite.bounds.size.x, token.sprite.bounds.size.y);
        Vector3 parentScale = transform.lossyScale;
        float k = spriteSize > 0f ? Diameter / spriteSize : 1f;
        t.localScale = new Vector3(
            k / Mathf.Max(Mathf.Abs(parentScale.x), 1e-4f),
            k / Mathf.Max(Mathf.Abs(parentScale.y), 1e-4f),
            1f);

        if (source != null)
        {
            token.color = source.color;
            if (token.sharedMaterial != source.sharedMaterial) token.sharedMaterial = source.sharedMaterial;
        }
    }
}
