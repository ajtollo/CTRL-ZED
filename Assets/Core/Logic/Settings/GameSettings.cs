using System;
using System.Collections.Generic;

namespace CtrlZed.Logic.Settings
{
    /// <summary>
    /// The player's options, shared by every save slot on this computer (Figma frames 12–12d).
    /// Plain public fields so Unity's JsonUtility can write it; the Unity side keeps it in its own
    /// file next to the saves. Call <see cref="Validate"/> after loading: it repairs anything out of range.
    /// Volumes, UI scale and brightness are whole percentages.
    /// </summary>
    /// <summary>How the game window sits on the screen.</summary>
    public enum WindowMode
    {
        Windowed = 0,
        /// <summary>A borderless window covering the whole screen (fast alt-tab).</summary>
        Borderless = 1,
        /// <summary>Exclusive fullscreen: the game takes over the display.</summary>
        Fullscreen = 2,
    }

    [Serializable]
    public class GameSettings
    {
        /// <summary>2: <see cref="windowMode"/> replaced the fullscreen on/off switch.</summary>
        public const int CurrentVersion = 2;

        // Allowed values the screens offer.
        public const int MinUiScale = 80, MaxUiScale = 130;
        public const int MinBrightness = 50, MaxBrightness = 150;
        public const int MaxStartSpeed = 3;
        /// <summary>Frame rate choices; 0 = no cap (MAX).</summary>
        public static readonly IReadOnlyList<int> FrameRateOptions = new[] { 30, 60, 120, 0 };

        public int version = CurrentVersion;

        // ---- sound ----
        public int masterVolume = 80;
        public int musicVolume = 70;
        public int sfxVolume = 80;
        /// <summary>Silence the game while its window is not focused.</summary>
        public bool muteInBackground = true;

        // ---- display ----
        public WindowMode windowMode = WindowMode.Borderless;
        /// <summary>Version 1 only (on = borderless). Read once when upgrading; kept in step with windowMode.</summary>
        public bool fullscreen = true;
        /// <summary>0 × 0 = the desktop's resolution.</summary>
        public int resolutionWidth;
        public int resolutionHeight;
        /// <summary>One of <see cref="FrameRateOptions"/>.</summary>
        public int frameRateCap = 60;
        public bool vSync;
        public int uiScale = 100;
        public int brightness = 100;
        public bool screenShake = true;

        // ---- gameplay ----
        public bool damageNumbers = true;
        /// <summary>BLOCK!, STEALTH… over ships.</summary>
        public bool skillLabels = true;
        /// <summary>Red pulse below 25% OS HP.</summary>
        public bool lowOsWarning = true;
        /// <summary>Battle speed each run starts at, 1–3.</summary>
        public int startSpeed = 1;
        public bool confirmRetreat = true;
        /// <summary>After a clear, deploy the next stage again after a short countdown.</summary>
        public bool autoDeploy;
        /// <summary>First-visit tips on each tab.</summary>
        public bool tutorialHints = true;

        // ---- controls ----
        public List<KeyBindingEntry> keyBindings = new List<KeyBindingEntry>();

        public static GameSettings CreateDefault()
        {
            var s = new GameSettings();
            KeyBindings.ResetToDefaults(s);
            return s;
        }

        /// <summary>Master × channel, 0–1, for the music player.</summary>
        public float MusicGain => masterVolume / 100f * (musicVolume / 100f);

        /// <summary>Master × channel, 0–1, for sound effects.</summary>
        public float SfxGain => masterVolume / 100f * (sfxVolume / 100f);

        public bool UsesDesktopResolution => resolutionWidth <= 0 || resolutionHeight <= 0;

        public GameSettings Clone()
        {
            var copy = (GameSettings)MemberwiseClone();
            copy.keyBindings = new List<KeyBindingEntry>();
            if (keyBindings != null)
                foreach (var b in keyBindings)
                    if (b != null) copy.keyBindings.Add(new KeyBindingEntry { action = b.action, key = b.key });
            return copy;
        }

        /// <summary>
        /// Brings every value back into range and fills in missing key bindings.
        /// Returns a description of each repair (empty when nothing was wrong).
        /// </summary>
        public List<string> Validate()
        {
            var fixes = new List<string>();

            int Clamp(string name, int value, int min, int max)
            {
                int fixedValue = Math.Max(min, Math.Min(max, value));
                if (fixedValue != value) fixes.Add($"{name} {value} → {fixedValue}");
                return fixedValue;
            }

            masterVolume = Clamp(nameof(masterVolume), masterVolume, 0, 100);
            musicVolume = Clamp(nameof(musicVolume), musicVolume, 0, 100);
            sfxVolume = Clamp(nameof(sfxVolume), sfxVolume, 0, 100);
            uiScale = Clamp(nameof(uiScale), uiScale, MinUiScale, MaxUiScale);
            brightness = Clamp(nameof(brightness), brightness, MinBrightness, MaxBrightness);
            startSpeed = Clamp(nameof(startSpeed), startSpeed, 1, MaxStartSpeed);

            if (!Contains(FrameRateOptions, frameRateCap))
            {
                fixes.Add($"{nameof(frameRateCap)} {frameRateCap} → 60");
                frameRateCap = 60;
            }

            if (resolutionWidth < 0 || resolutionHeight < 0 || (resolutionWidth == 0) != (resolutionHeight == 0))
            {
                fixes.Add($"resolution {resolutionWidth}×{resolutionHeight} → desktop");
                resolutionWidth = resolutionHeight = 0;
            }

            if (version < 2 && !fullscreen && windowMode != WindowMode.Windowed)
            {
                fixes.Add($"{nameof(windowMode)} {windowMode} → {WindowMode.Windowed} (was fullscreen off)");
                windowMode = WindowMode.Windowed;
            }
            if (!Enum.IsDefined(typeof(WindowMode), windowMode))
            {
                fixes.Add($"{nameof(windowMode)} {(int)windowMode} → {WindowMode.Borderless}");
                windowMode = WindowMode.Borderless;
            }
            fullscreen = windowMode != WindowMode.Windowed;

            fixes.AddRange(KeyBindings.Repair(this));

            if (version != CurrentVersion)
            {
                fixes.Add($"{nameof(version)} {version} → {CurrentVersion}");
                version = CurrentVersion;
            }
            return fixes;
        }

        private static bool Contains(IReadOnlyList<int> list, int value)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] == value) return true;
            return false;
        }
    }
}
