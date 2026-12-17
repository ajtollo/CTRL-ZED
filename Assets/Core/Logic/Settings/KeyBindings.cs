using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Settings
{
    /// <summary>Things the player can rebind (Figma frame 12d). Esc always opens Settings and cannot be rebound.</summary>
    public enum InputAction
    {
        TabUpgrades,
        TabSquad,
        TabOs,
        TabCampaign,
        /// <summary>Deploy from the hub; also "next" on the results screen.</summary>
        Deploy,
        /// <summary>Cycles battle speed 1× → 2× → 3×.</summary>
        BattleSpeed,
        Retreat,
        /// <summary>Results screen: go to Upgrades.</summary>
        OpenUpgrades,
    }

    [Serializable]
    public class KeyBindingEntry
    {
        /// <summary><see cref="InputAction"/> name.</summary>
        public string action;
        /// <summary>Unity KeyCode name, e.g. "Alpha1", "Space", "S".</summary>
        public string key;
    }

    public enum RebindResult
    {
        Ok,
        /// <summary>The key already belongs to another action (see the conflict out-parameter).</summary>
        InUse,
        /// <summary>Esc, mouse buttons or an empty key.</summary>
        Reserved,
    }

    /// <summary>
    /// Key bindings stored in <see cref="GameSettings.keyBindings"/>. Keys are Unity KeyCode names so the
    /// logic stays engine-free; the shell turns them into KeyCodes. Every action has exactly one key and
    /// no two actions share one.
    /// </summary>
    public static class KeyBindings
    {
        public const string PauseKey = "Escape";

        /// <summary>The game's keys before any rebinding (the ones the shell had built in).</summary>
        public static readonly IReadOnlyDictionary<InputAction, string> Defaults = new Dictionary<InputAction, string>
        {
            { InputAction.TabUpgrades, "Alpha1" },
            { InputAction.TabSquad, "Alpha2" },
            { InputAction.TabOs, "Alpha3" },
            { InputAction.TabCampaign, "Alpha4" },
            { InputAction.Deploy, "Space" },
            { InputAction.BattleSpeed, "S" },
            { InputAction.Retreat, "R" },
            { InputAction.OpenUpgrades, "U" },
        };

        public static IReadOnlyList<InputAction> AllActions { get; } = (InputAction[])Enum.GetValues(typeof(InputAction));

        /// <summary>The key bound to an action (the default when the settings have none).</summary>
        public static string Get(GameSettings settings, InputAction action)
        {
            var entry = Find(settings, action);
            return entry != null && !string.IsNullOrEmpty(entry.key) ? entry.key : Defaults[action];
        }

        /// <summary>The action a key is bound to, or null.</summary>
        public static InputAction? ActionFor(GameSettings settings, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var action in AllActions)
                if (string.Equals(Get(settings, action), key, StringComparison.OrdinalIgnoreCase)) return action;
            return null;
        }

        public static bool IsReserved(string key) =>
            string.IsNullOrWhiteSpace(key)
            || string.Equals(key, PauseKey, StringComparison.OrdinalIgnoreCase)
            || key.StartsWith("Mouse", StringComparison.OrdinalIgnoreCase)
            || key.Equals("None", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Binds <paramref name="key"/> to <paramref name="action"/>. Refuses reserved keys and keys used by
        /// another action (<paramref name="conflict"/> names it, so the screen can say "already used by …").
        /// Binding an action to the key it already has is Ok.
        /// </summary>
        public static RebindResult TryRebind(GameSettings settings, InputAction action, string key, out InputAction? conflict)
        {
            conflict = null;
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (IsReserved(key)) return RebindResult.Reserved;
            var owner = ActionFor(settings, key);
            if (owner.HasValue && owner.Value != action)
            {
                conflict = owner;
                return RebindResult.InUse;
            }
            Set(settings, action, key);
            return RebindResult.Ok;
        }

        public static void ResetToDefaults(GameSettings settings)
        {
            settings.keyBindings = new List<KeyBindingEntry>();
            foreach (var action in AllActions)
                settings.keyBindings.Add(new KeyBindingEntry { action = action.ToString(), key = Defaults[action] });
        }

        /// <summary>
        /// Drops unknown, empty, reserved and duplicate entries and gives each missing action its default
        /// key. If a missing action's default key is already taken, every binding goes back to default.
        /// Returns what was repaired (an empty list fills in silently: that's a fresh settings file).
        /// </summary>
        public static List<string> Repair(GameSettings settings)
        {
            var fixes = new List<string>();
            var kept = new List<KeyBindingEntry>();
            var seenActions = new HashSet<InputAction>();
            var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in settings.keyBindings ?? new List<KeyBindingEntry>())
            {
                if (entry == null || !Enum.TryParse(entry.action, out InputAction action) || !Enum.IsDefined(typeof(InputAction), action))
                {
                    fixes.Add($"dropped binding for unknown action '{entry?.action}'");
                    continue;
                }
                if (seenActions.Contains(action)) { fixes.Add($"dropped second binding for {action}"); continue; }
                if (IsReserved(entry.key)) { fixes.Add($"{action}: key '{entry.key}' not allowed"); continue; }
                if (usedKeys.Contains(entry.key)) { fixes.Add($"{action}: key '{entry.key}' already used"); continue; }
                seenActions.Add(action);
                usedKeys.Add(entry.key);
                kept.Add(new KeyBindingEntry { action = action.ToString(), key = entry.key });
            }

            foreach (var action in AllActions)
            {
                if (seenActions.Contains(action)) continue;
                string key = Defaults[action];
                if (usedKeys.Contains(key))
                {
                    fixes.Add($"{action}: default key '{key}' is taken; all keys reset to default");
                    ResetToDefaults(settings);
                    return fixes;
                }
                if (settings.keyBindings != null && settings.keyBindings.Count > 0) fixes.Add($"{action}: missing, set to '{key}'");
                usedKeys.Add(key);
                kept.Add(new KeyBindingEntry { action = action.ToString(), key = key });
            }

            settings.keyBindings = kept;
            return fixes;
        }

        /// <summary>Short label for a key cap: "Alpha1" → "1", "Space" → "SPACE", "Keypad3" → "NUM 3".</summary>
        public static string Label(string key)
        {
            if (string.IsNullOrEmpty(key)) return "—";
            if (key.StartsWith("Alpha", StringComparison.Ordinal) && key.Length == 6) return key.Substring(5);
            if (key.StartsWith("Keypad", StringComparison.Ordinal) && key.Length == 7) return "NUM " + key.Substring(6);
            switch (key)
            {
                case "Return": return "ENTER";
                case "LeftShift": return "L-SHIFT";
                case "RightShift": return "R-SHIFT";
                case "LeftControl": return "L-CTRL";
                case "RightControl": return "R-CTRL";
                case "LeftAlt": return "L-ALT";
                case "RightAlt": return "R-ALT";
                case "UpArrow": return "↑";
                case "DownArrow": return "↓";
                case "LeftArrow": return "←";
                case "RightArrow": return "→";
                case "BackQuote": return "`";
                case "Minus": return "-";
                case "Equals": return "=";
                case "Comma": return ",";
                case "Period": return ".";
                case "Slash": return "/";
                case "Semicolon": return ";";
                case "Quote": return "'";
                case "LeftBracket": return "[";
                case "RightBracket": return "]";
                case "Backslash": return "\\";
            }
            return key.ToUpperInvariant();
        }

        private static KeyBindingEntry Find(GameSettings settings, InputAction action)
        {
            if (settings?.keyBindings == null) return null;
            string name = action.ToString();
            foreach (var b in settings.keyBindings)
                if (b != null && b.action == name) return b;
            return null;
        }

        private static void Set(GameSettings settings, InputAction action, string key)
        {
            var entry = Find(settings, action);
            if (entry != null) { entry.key = key; return; }
            (settings.keyBindings ??= new List<KeyBindingEntry>()).Add(new KeyBindingEntry { action = action.ToString(), key = key });
        }
    }
}
