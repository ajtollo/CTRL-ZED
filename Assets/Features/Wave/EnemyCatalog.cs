using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using UnityEngine;

/// <summary>
/// Enemy assets per malware family, loaded from Resources/Enemy/&lt;Family&gt;.
/// A normal spawn picks a random asset of the family; the boss is the family's toughest asset, scaled up.
/// </summary>
public static class EnemyCatalog
{
    private static readonly Dictionary<EnemyFamily, EnemyConfig[]> cache = new();

    private static string Folder(EnemyFamily family) => family switch
    {
        EnemyFamily.Botnet => "Enemy/Botnet",
        EnemyFamily.Malware => "Enemy/Malware",
        EnemyFamily.Spyware => "Enemy/Spyware",
        EnemyFamily.Ransomware => "Enemy/Ransomeware", // folder name as it is on disk
        _ => "Enemy/Botnet",
    };

    public static EnemyConfig[] All(EnemyFamily family)
    {
        if (!cache.TryGetValue(family, out var list))
        {
            list = Resources.LoadAll<EnemyConfig>(Folder(family));
            if (list.Length == 0) Debug.LogError($"[EnemyCatalog] No EnemyConfig assets in Resources/{Folder(family)}");
            cache[family] = list;
        }
        return list;
    }

    public static EnemyConfig Random(EnemyFamily family)
    {
        var list = All(family);
        return list.Length == 0 ? null : list[UnityEngine.Random.Range(0, list.Length)];
    }

    public static EnemyConfig Boss(EnemyFamily family)
    {
        EnemyConfig best = null;
        foreach (var c in All(family))
            if (best == null || c.maxHealth > best.maxHealth) best = c;
        return best;
    }
}
