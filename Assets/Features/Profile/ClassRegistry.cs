using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Maps profile class ids ("defender", "enforcer", "analyst", "hacker") to the CharacterConfig assets in
/// Resources/Characters (matched on className) and builds run-time ships from them.
/// </summary>
public static class ClassRegistry
{
    private static Dictionary<string, CharacterConfig> byId;

    public static CharacterConfig Get(string classId)
    {
        if (byId == null)
        {
            byId = new Dictionary<string, CharacterConfig>();
            foreach (var config in Resources.LoadAll<CharacterConfig>("Characters"))
            {
                if (config == null || string.IsNullOrEmpty(config.className)) continue;
                byId[ToId(config.className)] = config;
            }
        }
        return classId != null && byId.TryGetValue(classId, out var c) ? c : null;
    }

    public static string ToId(string className) => (className ?? "").Trim().ToLowerInvariant();

    /// <summary>A run-time ship for <paramref name="classId"/>, or null if there is no matching asset.</summary>
    public static CharacterData CreateShip(string classId)
    {
        var config = Get(classId);
        if (config == null)
        {
            Debug.LogError($"[ClassRegistry] No CharacterConfig with className '{classId}' in Resources/Characters.");
            return null;
        }
        return new CharacterData
        {
            id = classId,
            baseData = config,
            name = config.className,
            level = 1,
            currentLevel = 1,
            maxHealth = config.baseHealth,
        };
    }
}
