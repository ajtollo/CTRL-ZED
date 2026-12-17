using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Arena art from the Figma "Redesign v2 · Idle" file, baked as circular tokens in Resources/ArenaArt.
/// Returns null when a sprite is missing so callers can keep the old art.
/// </summary>
public static class ArenaArt
{
    // Token sizes in world units, from the Figma run screen (arena 620px tall = 14 units at ortho 7).
    public const float ShipDiameter = 2.2f;
    public const float CoreDiameter = 3.4f;
    public const float EnemyDiameter = 1.5f;

    // Class colours from the design (ring colour of each ship token).
    public static readonly Color Defender = new(0.65f, 0.94f, 0.29f);
    public static readonly Color Hacker = new(0.18f, 0.90f, 0.94f);
    public static readonly Color Analyst = new(1.00f, 0.77f, 0.24f);
    public static readonly Color Enforcer = new(1.00f, 0.31f, 0.64f);
    public static readonly Color Danger = new(1.00f, 0.35f, 0.37f);
    public static readonly Color Ink = new(0.07f, 0.09f, 0.21f);

    private const string Folder = "ArenaArt/";
    private static readonly Dictionary<string, Sprite> Cache = new();

    public static Sprite Core => Load("OSCore");
    public static Sprite Background => Load("ArenaBG");

    public static Sprite Ship(string className) =>
        string.IsNullOrEmpty(className) ? null : Load("Ship_" + className.Trim());

    public static Color ClassColor(string className) => (className ?? "").Trim() switch
    {
        "Defender" => Defender,
        "Hacker" => Hacker,
        "Analyst" => Analyst,
        "Enforcer" => Enforcer,
        _ => Color.white,
    };

    /// <summary>Maps an enemy name to one of the four malware families in the design.</summary>
    public static Sprite Enemy(string enemyName) => Load("Enemy_" + EnemyFamily(enemyName));

    public static string EnemyFamily(string enemyName)
    {
        string n = (enemyName ?? "").ToLowerInvariant();
        if (n.Contains("ransom")) return "Ransomware";
        if (n.Contains("malware") || n.Contains("trojan")) return "Malware";
        if (n.Contains("bot") || n.Contains("minion") || n.Contains("mini")) return "Botnet";
        return "Spyware";
    }

    private static Sprite Load(string name)
    {
        if (Cache.TryGetValue(name, out var s)) return s;
        s = Resources.Load<Sprite>(Folder + name);
        if (s == null)
        {
            // Imported as a plain texture: wrap it so the art still shows.
            var tex = Resources.Load<Texture2D>(Folder + name);
            if (tex != null)
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        Cache[name] = s;
        return s;
    }

    private static Sprite white;

    /// <summary>1x1 white sprite (1 unit = 1 pixel at 1 PPU) for bars and backings.</summary>
    public static Sprite White
    {
        get
        {
            if (white != null) return white;
            var tex = new Texture2D(1, 1) { filterMode = FilterMode.Point };
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            return white;
        }
    }
}
