using System;
using System.Collections.Generic;
using CtrlZed.Logic.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Settings pop-up (Figma 12 · Sound and 12b · Display): a category rail on the left, the chosen
    /// page on the right, and SAVE &amp; QUIT / QUIT GAME / RESUME underneath. Every control writes
    /// straight into <see cref="SettingsStore.Current"/> and calls <see cref="SettingsStore.Changed"/>,
    /// so changes apply instantly and are saved. Gameplay, Controls and Account come later.
    /// </summary>
    internal sealed class SettingsPresenter
    {
        private enum Page { Sound, Display }

        private static readonly (Page page, string title, string accent)[] Pages =
        {
            (Page.Sound, "SOUND", "set-accent--cyan"),
            (Page.Display, "DISPLAY", "set-accent--violet"),
        };

        private const int KeepSeconds = 10;

        private readonly SettingsStore _store;
        private readonly IShellModel _model;
        private readonly Action<ShellSfx.Ui> _sfx;
        private readonly VisualElement _rail, _options, _saveBox, _actions;
        private readonly Label _saveTitle, _saveNote;
        private readonly Button _saveQuit;
        private Page _page = Page.Sound;
        private VisualElement _menu;           // open dropdown list, if any

        // resolution keep / revert
        private VisualElement _keepBar;
        private Label _keepText;
        private IVisualElementScheduledItem _keepTimer;
        private int _keepLeft;
        private (int w, int h) _revertTo;

        public SettingsPresenter(VisualElement card, SettingsStore store, IShellModel model, Action<ShellSfx.Ui> sfx,
            Action resume, Action saveAndQuit, Action quitGame)
        {
            _store = store;
            _model = model;
            _sfx = sfx;

            VisualElement body = card.Q("settingsBody");
            body.Clear();

            VisualElement main = Ui.El("set-main");
            _rail = Ui.El("set-rail");
            _options = Ui.El("set-options");
            main.Add(_rail);
            main.Add(_options);
            body.Add(main);

            // rail: categories, then the auto-save box at the bottom
            foreach (var p in Pages)
            {
                Page page = p.page;
                Button b = Ui.Btn("", () => Show(page), "set-cat");
                b.userData = page;
                b.Add(Ui.El("set-cat__accent"));
                b.Add(Ui.Text(p.title, "display", "set-cat__text"));
                b.Add(Ui.El("grow"));
                b.Add(Ui.Text("›", "display", "set-cat__arrow"));
                _rail.Add(b);
            }
            _rail.Add(Ui.El("grow"));
            _saveBox = Ui.El("set-save");
            VisualElement status = Ui.El("set-save__status");
            status.Add(Ui.El("set-save__dot"));
            _saveTitle = Ui.Text("AUTO-SAVED", "set-save__title");
            status.Add(_saveTitle);
            _saveBox.Add(status);
            _saveNote = Ui.Text("", "set-save__note");
            _saveBox.Add(_saveNote);
            _rail.Add(_saveBox);

            // actions
            _actions = Ui.El("set-actions");
            _saveQuit = Ui.Btn("SAVE & QUIT", saveAndQuit, "btn", "btn--ghost", "set-actions__btn");
            _actions.Add(_saveQuit);
            _actions.Add(Ui.Btn("QUIT GAME", quitGame, "btn", "btn--dark", "set-actions__btn"));
            _actions.Add(Ui.El("grow"));
            Button resumeBtn = Ui.Btn("RESUME", resume, "btn", "btn--go", "set-actions__resume");
            resumeBtn.Add(Ui.Text("ESC", "key", "set-actions__key"));
            _actions.Add(resumeBtn);
            body.Add(_actions);
            Ui.FixBadgedButtons(_actions);

            // a click anywhere else closes an open dropdown
            card.RegisterCallback<PointerDownEvent>(e =>
            {
                if (_menu != null && !(e.target is VisualElement t && _menu.Contains(t))) CloseMenu();
            }, TrickleDown.TrickleDown);
        }

        /// <summary>Called each time the pop-up opens.</summary>
        public void Refresh(bool inRun, bool atTitle)
        {
            Ui.Show(_saveQuit, !atTitle);
            if (inRun)
            {
                _saveTitle.text = "RUN PAUSED";
                _saveNote.text = "The battle waits while this menu is open.";
            }
            else
            {
                _saveTitle.text = "AUTO-SAVED";
                _saveNote.text = atTitle ? "Options are saved on this computer." : SavedAgo(_model.LastSavedUtc);
            }
            _saveBox.EnableInClassList("set-save--paused", inRun);
            Show(_page, quiet: true);
        }

        /// <summary>Closing with a resolution still waiting for KEEP puts the old one back.</summary>
        public void OnClosed()
        {
            CloseMenu();
            if (_keepTimer != null) Revert();
        }

        // ------------------------------------------------------------------ pages

        private void Show(Page page, bool quiet = false)
        {
            if (!quiet && page != _page) _sfx?.Invoke(ShellSfx.Ui.Tab);
            _page = page;
            CloseMenu();
            foreach (VisualElement c in _rail.Children())
                if (c.userData is Page p) c.EnableInClassList("set-cat--active", p == page);

            _options.Clear();
            var info = Array.Find(Pages, x => x.page == page);
            VisualElement head = Ui.El("set-head");
            head.Add(Ui.El("set-head__accent", info.accent));
            head.Add(Ui.Text(info.title, "display", "set-head__title"));
            head.Add(Ui.El("grow"));
            head.Add(Ui.Text("changes apply instantly", "set-head__note"));
            _options.Add(head);

            if (page == Page.Sound) BuildSound();
            else BuildDisplay();
        }

        private GameSettings S => _store.Current;

        private void Changed() => _store.Changed();

        private void BuildSound()
        {
            Row("Master", null, Slider(0, 100, S.masterVolume, v => { S.masterVolume = v; Changed(); }, v => v.ToString()));
            Row("Music", null, Slider(0, 100, S.musicVolume, v => { S.musicVolume = v; Changed(); }, v => v.ToString()));
            Row("Sound FX", null, Slider(0, 100, S.sfxVolume, v => { S.sfxVolume = v; Changed(); }, v => v.ToString(),
                onRelease: () => _sfx?.Invoke(ShellSfx.Ui.Click)));
            _options.Add(Ui.El("set-divider"));
            Row("Mute in background", "When the game window loses focus",
                Toggle(S.muteInBackground, on => { S.muteInBackground = on; Changed(); }));
        }

        private void BuildDisplay()
        {
            var modes = new List<(string, int)>
            {
                ("WINDOWED", (int)WindowMode.Windowed),
                ("BORDERLESS", (int)WindowMode.Borderless),
                ("FULLSCREEN", (int)WindowMode.Fullscreen),
            };
            Row("Window mode", "Borderless switches apps fastest", Segmented(modes, (int)S.windowMode,
                v => { S.windowMode = (WindowMode)v; Changed(); }));
            Row("Resolution", "Changes ask to keep or revert", ResolutionDropdown());
            if (_keepTimer != null) _options.Add(KeepBar());

            var rates = new List<(string, int)>();
            foreach (int r in GameSettings.FrameRateOptions) rates.Add((r <= 0 ? "MAX" : r.ToString(), r));
            Row("Frame rate", S.vSync ? "V-Sync is on: the monitor sets the pace" : null,
                Segmented(rates, S.frameRateCap, v => { S.frameRateCap = v; Changed(); }));
            Row("V-Sync", "Stops screen tearing", Toggle(S.vSync, on => { S.vSync = on; Changed(); Show(Page.Display, quiet: true); }));
            _options.Add(Ui.El("set-divider"));
            Row("UI scale", null, Slider(GameSettings.MinUiScale, GameSettings.MaxUiScale, S.uiScale,
                v => { S.uiScale = v; }, v => $"{v / 100f:0.00}×", step: 5,
                onRelease: Changed));   // rescaling while dragging would move the slider under the mouse
            Row("Brightness", null, Slider(GameSettings.MinBrightness, GameSettings.MaxBrightness, S.brightness,
                v => { S.brightness = v; Changed(); }, v => v.ToString(), step: 5));
            Row("Screen shake", "On hits and OS breaches", Toggle(S.screenShake, on => { S.screenShake = on; Changed(); }));
        }

        // ------------------------------------------------------------------ resolution

        private VisualElement ResolutionDropdown()
        {
            Vector2Int desktop = SettingsStore.DesktopSize;
            var options = new List<(string label, int w, int h)> { ($"Desktop ({desktop.x} × {desktop.y})", 0, 0) };
            foreach (Vector2Int r in SettingsStore.Resolutions())
                if (r != desktop) options.Add(($"{r.x} × {r.y}", r.x, r.y));

            string current = S.UsesDesktopResolution ? options[0].label : $"{S.resolutionWidth} × {S.resolutionHeight}";
            var labels = new List<string>();
            foreach (var o in options) labels.Add(o.label);

            return Dropdown(current, labels, i =>
            {
                var o = options[i];
                if (o.w == S.resolutionWidth && o.h == S.resolutionHeight) return;
                _revertTo = (S.resolutionWidth, S.resolutionHeight);
                S.resolutionWidth = o.w;
                S.resolutionHeight = o.h;
                Changed();
                StartKeepTimer();
            });
        }

        private void StartKeepTimer()
        {
            _keepLeft = KeepSeconds;
            _keepTimer?.Pause();
            _keepTimer = _options.schedule.Execute(() =>
            {
                _keepLeft--;
                if (_keepLeft <= 0) Revert();
                else if (_keepText != null) _keepText.text = KeepMessage();
            }).Every(1000).StartingIn(1000);
            Show(Page.Display, quiet: true);
        }

        private VisualElement KeepBar()
        {
            _keepBar = Ui.El("set-keep");
            _keepText = Ui.Text(KeepMessage(), "set-keep__text");
            _keepBar.Add(_keepText);
            _keepBar.Add(Ui.El("grow"));
            _keepBar.Add(Ui.Btn("REVERT", Revert, "set-chip"));
            _keepBar.Add(Ui.Btn("KEEP", Keep, "set-chip", "set-chip--go"));
            return _keepBar;
        }

        private string KeepMessage() => $"Keep this resolution? Reverting in {_keepLeft} s";

        private void Keep()
        {
            _sfx?.Invoke(ShellSfx.Ui.Purchase);
            StopKeepTimer();
            if (_page == Page.Display) Show(Page.Display, quiet: true);
        }

        private void Revert()
        {
            StopKeepTimer();
            S.resolutionWidth = _revertTo.w;
            S.resolutionHeight = _revertTo.h;
            Changed();
            if (_page == Page.Display) Show(Page.Display, quiet: true);
        }

        private void StopKeepTimer()
        {
            _keepTimer?.Pause();
            _keepTimer = null;
            _keepText = null;
        }

        // ------------------------------------------------------------------ rows and controls

        private void Row(string label, string sub, VisualElement control)
        {
            VisualElement row = Ui.El("set-row");
            VisualElement text = Ui.El("set-row__text");
            text.Add(Ui.Text(label, "display", "set-row__label"));
            if (!string.IsNullOrEmpty(sub)) text.Add(Ui.Text(sub, "set-row__sub"));
            row.Add(text);
            row.Add(control);
            _options.Add(row);
        }

        /// <summary>Pill switch (Figma Settings/Toggle): lime with the knob right when on.</summary>
        private VisualElement Toggle(bool value, Action<bool> set)
        {
            VisualElement t = Ui.El("set-toggle");
            t.Add(Ui.El("set-toggle__knob"));
            t.EnableInClassList("set-toggle--on", value);
            t.RegisterCallback<ClickEvent>(_ =>
            {
                bool on = !t.ClassListContains("set-toggle--on");
                t.EnableInClassList("set-toggle--on", on);
                _sfx?.Invoke(ShellSfx.Ui.Click);
                set(on);
            });
            return t;
        }

        /// <summary>Slider (Figma Settings/Slider): cyan fill up to a round knob, value on the right.</summary>
        private VisualElement Slider(int min, int max, int value, Action<int> set, Func<int, string> format,
            int step = 1, Action onRelease = null)
        {
            VisualElement root = Ui.El("set-slider");
            VisualElement track = Ui.El("set-slider__track");
            VisualElement fill = Ui.El("set-slider__fill");
            VisualElement knob = Ui.El("set-slider__knob");
            track.Add(fill);
            track.Add(knob);
            Label label = Ui.Text(format(value), "set-slider__value");
            root.Add(track);
            root.Add(label);

            int current = value;
            void Draw()
            {
                float t = max > min ? (current - min) / (float)(max - min) : 0f;
                fill.style.width = Length.Percent(t * 100f);
                knob.style.left = Length.Percent(t * 100f);
                label.text = format(current);
            }
            void SetFrom(float localX)
            {
                float w = track.layout.width;
                if (w <= 0f) return;
                float t = Mathf.Clamp01(localX / w);
                int v = Mathf.RoundToInt((min + t * (max - min)) / step) * step;
                v = Mathf.Clamp(v, min, max);
                if (v == current) return;
                current = v;
                Draw();
                set(v);
            }

            track.RegisterCallback<PointerDownEvent>(e =>
            {
                track.CapturePointer(e.pointerId);
                track.AddToClassList("set-slider__track--drag");
                SetFrom(e.localPosition.x);
                e.StopPropagation();
            });
            track.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (track.HasPointerCapture(e.pointerId)) SetFrom(e.localPosition.x);
            });
            track.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!track.HasPointerCapture(e.pointerId)) return;
                track.ReleasePointer(e.pointerId);
                track.RemoveFromClassList("set-slider__track--drag");
                onRelease?.Invoke();
            });
            Draw();
            return root;
        }

        /// <summary>Row of small option buttons (Figma: 30 · 60 · 120 · MAX); the chosen one is dark.</summary>
        private VisualElement Segmented(List<(string label, int value)> options, int value, Action<int> set)
        {
            VisualElement group = Ui.El("set-seg");
            foreach (var o in options)
            {
                int v = o.value;
                Button b = Ui.Btn(o.label, null, "set-seg__item");
                b.EnableInClassList("set-seg__item--on", v == value);
                b.clicked += () =>
                {
                    foreach (VisualElement c in group.Children()) c.RemoveFromClassList("set-seg__item--on");
                    b.AddToClassList("set-seg__item--on");
                    _sfx?.Invoke(ShellSfx.Ui.Click);
                    set(v);
                };
                group.Add(b);
            }
            return group;
        }

        /// <summary>A button showing the current choice; clicking opens the list under it.</summary>
        private VisualElement Dropdown(string current, List<string> labels, Action<int> pick)
        {
            VisualElement wrap = Ui.El("set-drop");
            Button field = Ui.Btn("", null, "set-drop__field");
            field.Add(Ui.Text(current, "set-drop__value"));
            field.Add(Ui.El("grow"));
            field.Add(Ui.Text("▾", "set-drop__arrow"));
            wrap.Add(field);
            field.clicked += () =>
            {
                if (_menu != null) { CloseMenu(); return; }
                _sfx?.Invoke(ShellSfx.Ui.Click);
                _menu = new ScrollView(ScrollViewMode.Vertical);
                _menu.AddToClassList("set-drop__menu");
                ((ScrollView)_menu).mouseWheelScrollSize = ShellController.WheelStep;
                for (int i = 0; i < labels.Count; i++)
                {
                    int index = i;
                    Button item = Ui.Btn(labels[i], () =>
                    {
                        CloseMenu();
                        _sfx?.Invoke(ShellSfx.Ui.Click);
                        pick(index);
                    }, "set-drop__item");
                    item.EnableInClassList("set-drop__item--on", labels[i] == current);
                    _menu.Add(item);
                }
                // Added last to the options panel (not inside the row) so the rows below can't draw over it.
                Rect f = field.worldBound;
                Vector2 at = _options.WorldToLocal(f.position);
                _menu.style.left = at.x - _options.resolvedStyle.borderLeftWidth;
                _menu.style.top = at.y - _options.resolvedStyle.borderTopWidth + f.height + 4f;
                _menu.style.width = f.width;
                _options.Add(_menu);
            };
            return wrap;
        }

        private void CloseMenu()
        {
            _menu?.RemoveFromHierarchy();
            _menu = null;
        }

        private static string SavedAgo(DateTime? utc)
        {
            if (utc is not DateTime t) return "Your progress saves after every purchase and run.";
            TimeSpan ago = DateTime.UtcNow - t;
            if (ago.TotalSeconds < 60) return "Saved just now";
            if (ago.TotalMinutes < 60) return $"Saved {(int)ago.TotalMinutes} min ago";
            if (ago.TotalHours < 24) return $"Saved {(int)ago.TotalHours} h ago";
            return $"Saved {t.ToLocalTime():MMM d}";
        }
    }
}
