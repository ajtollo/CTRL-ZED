using System;
using System.Collections.Generic;
using System.IO;
using CtrlZed.Logic.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// The player's options (one file for the whole computer, not per save slot):
    /// persistentDataPath/settings.json, written with JsonUtility. Loads and applies them at start, saves
    /// on every change, and pushes each value to the part of the game that uses it (screen mode,
    /// frame cap, audio gains, UI scale, brightness, screen shake). The rules and defaults live in
    /// CtrlZed.Logic.Settings.GameSettings.
    /// </summary>
    internal sealed class SettingsStore
    {
        private readonly PanelSettings _panel;
        private readonly ShellMusic _music;
        private readonly ShellSfx _sfx;
        private readonly VisualElement _brightness;
        private readonly float _baseScale;
        private bool _focused = true;

        public SettingsStore(PanelSettings panel, ShellMusic music, ShellSfx sfx, VisualElement brightnessLayer)
        {
            _panel = panel;
            _music = music;
            _sfx = sfx;
            _brightness = brightnessLayer;
            _baseScale = panel != null ? panel.scale : 1f;
            Current = Load();
            Application.focusChanged += focused =>
            {
                _focused = focused;
                ApplyAudio();
            };
        }

        public static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");

        /// <summary>The live options. Change a field, then call <see cref="Changed"/>.</summary>
        public GameSettings Current { get; private set; }

        /// <summary>Saves and applies everything after a field changed.</summary>
        public void Changed()
        {
            Current.Validate();
            Apply();
            Save();
        }

        public void Apply()
        {
            ApplyScreen();
            ApplyAudio();
            ApplyLook();
        }

        // ------------------------------------------------------------------ display

        /// <summary>Resolutions the monitor offers (one entry per size, biggest first). Empty in some editors.</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = new List<Vector2Int>();
            foreach (Resolution r in Screen.resolutions)
            {
                var size = new Vector2Int(r.width, r.height);
                if (!list.Contains(size)) list.Add(size);
            }
            list.Sort((a, b) => (b.x * b.y).CompareTo(a.x * a.y));
            return list;
        }

        public static Vector2Int DesktopSize => new(Screen.currentResolution.width, Screen.currentResolution.height);

        private void ApplyScreen()
        {
            GameSettings s = Current;
            FullScreenMode mode = s.windowMode switch
            {
                WindowMode.Windowed => FullScreenMode.Windowed,
                // Exclusive fullscreen only exists on Windows; elsewhere it falls back to borderless.
                WindowMode.Fullscreen => Application.platform == RuntimePlatform.WindowsPlayer
                    ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow,
                _ => FullScreenMode.FullScreenWindow,
            };
            Vector2Int size = s.UsesDesktopResolution ? DesktopSize : new Vector2Int(s.resolutionWidth, s.resolutionHeight);
#if !UNITY_EDITOR
            if (Screen.fullScreenMode != mode || Screen.width != size.x || Screen.height != size.y)
                Screen.SetResolution(size.x, size.y, mode);
#endif
            QualitySettings.vSyncCount = s.vSync ? 1 : 0;
            Application.targetFrameRate = s.frameRateCap <= 0 ? -1 : s.frameRateCap;
        }

        // ------------------------------------------------------------------ audio

        private void ApplyAudio()
        {
            bool muted = Current.muteInBackground && !_focused;
            AudioListener.volume = muted ? 0f : 1f;
            if (_music != null) _music.Gain = Current.MusicGain;
            if (_sfx != null) _sfx.Gain = Current.SfxGain;
        }

        // ------------------------------------------------------------------ look

        private void ApplyLook()
        {
            GameSettings s = Current;
            if (_panel != null) _panel.scale = _baseScale * s.uiScale / 100f;
            UiTween.ShakeEnabled = s.screenShake;

            if (_brightness != null)
            {
                // Below 100 darkens with black, above 100 lifts with a faint white veil.
                float b = s.brightness / 100f;
                Color veil = b < 1f ? new Color(0f, 0f, 0f, (1f - b) * 0.7f) : new Color(1f, 1f, 1f, (b - 1f) * 0.25f);
                _brightness.style.backgroundColor = veil;
            }
        }

        /// <summary>
        /// PanelSettings is an asset: in the Editor a scale set in Play mode would stay in the file.
        /// The controller calls this when it shuts down.
        /// </summary>
        public void RestorePanelScale()
        {
            if (_panel != null) _panel.scale = _baseScale;
        }

        // ------------------------------------------------------------------ file

        private static GameSettings Load()
        {
            GameSettings s = null;
            try
            {
                if (File.Exists(FilePath)) s = JsonUtility.FromJson<GameSettings>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Settings] Could not read {FilePath} ({e.Message}); using defaults.");
            }
            s ??= GameSettings.CreateDefault();
            List<string> repairs = s.Validate();
            if (repairs != null && repairs.Count > 0) Debug.Log("[Settings] Repaired: " + string.Join("; ", repairs));
            return s;
        }

        private void Save()
        {
            try
            {
                string temp = FilePath + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(Current, true));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(temp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Settings] Save failed: {e.Message}");
            }
        }
    }
}
