using TMPro;
using UnityEngine;

/// <summary>
/// World-space text in the arena: skill callouts ("BLOCK! auto") that float up and fade,
/// and fixed tags that follow a unit ("LEADER"). Drawn as a coloured pill with dark text, as in Figma.
/// </summary>
public class WorldLabel : MonoBehaviour
{
    private Transform follow;
    private Vector3 offset;
    private float lifetime;   // <= 0 means permanent
    private float age;
    private float rise;
    private TextMeshPro text;
    private SpriteRenderer pill;
    private Color pillColor;

    /// <summary>Floating callout that rises and fades out.</summary>
    public static WorldLabel Callout(Vector3 position, string title, string suffix, Color color, float lifetime = 1.4f)
    {
        var label = Create($"<b>{title}</b> <size=60%>{suffix}</size>", color, 30);
        label.transform.position = position;
        label.lifetime = lifetime;
        label.rise = 0.8f;
        return label;
    }

    /// <summary>Permanent tag that follows <paramref name="target"/> (destroyed with it).</summary>
    public static WorldLabel Tag(Transform target, Vector3 offset, string content, Color color)
    {
        var label = Create($"<b>{content}</b>", color, 25);
        label.follow = target;
        label.offset = offset;
        label.transform.position = target.position + offset;
        return label;
    }

    private static WorldLabel Create(string content, Color color, int order)
    {
        var go = new GameObject("WorldLabel");
        var label = go.AddComponent<WorldLabel>();
        label.pillColor = color;

        var pillGo = new GameObject("Pill");
        pillGo.transform.SetParent(go.transform, false);
        label.pill = pillGo.AddComponent<SpriteRenderer>();
        label.pill.sprite = ArenaArt.White;
        label.pill.color = color;
        label.pill.sortingOrder = order;

        var textGo = new GameObject("Text");
        textGo.transform.SetParent(go.transform, false);
        label.text = textGo.AddComponent<TextMeshPro>();
        label.text.text = content;
        label.text.fontSize = 3.2f;
        label.text.color = ArenaArt.Ink;
        label.text.alignment = TextAlignmentOptions.Center;
        label.text.textWrappingMode = TextWrappingModes.NoWrap;
        label.text.sortingOrder = order + 1;
        label.text.ForceMeshUpdate();

        Vector2 size = label.text.GetRenderedValues(false);
        label.text.rectTransform.sizeDelta = size;
        pillGo.transform.localScale = new Vector3(size.x + 0.35f, size.y + 0.18f, 1f);
        return label;
    }

    private void LateUpdate()
    {
        if (lifetime <= 0f)
        {
            if (follow == null) { Destroy(gameObject); return; }
            transform.position = follow.position + offset;
            return;
        }

        age += Time.deltaTime;
        float t = age / lifetime;
        if (t >= 1f) { Destroy(gameObject); return; }

        transform.position += Vector3.up * (rise * Time.deltaTime / lifetime);
        float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
        text.alpha = alpha;
        pill.color = new Color(pillColor.r, pillColor.g, pillColor.b, alpha);
    }
}
