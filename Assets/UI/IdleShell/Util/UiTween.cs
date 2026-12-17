using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// DOTween helpers for UI Toolkit elements. Every tween runs on unscaled time (so run speed
    /// never speeds up menus), is keyed per element + purpose so a new one replaces the old,
    /// and clears its inline style when done so USS (hover, active) applies again.
    /// </summary>
    internal static class UiTween
    {
        private static readonly Dictionary<VisualElement, Dictionary<string, Tween>> Active = new Dictionary<VisualElement, Dictionary<string, Tween>>();

        public static void KillAll(VisualElement e)
        {
            if (!Active.TryGetValue(e, out var map)) return;
            Active.Remove(e);
            // Kill from a copy: each tween's OnKill edits the map.
            foreach (Tween t in new List<Tween>(map.Values)) t.Kill();
        }

        public static void KillEverything()
        {
            var all = new List<Tween>();
            foreach (var map in Active.Values) all.AddRange(map.Values);
            Active.Clear();
            foreach (Tween t in all) t.Kill();
        }

        private static T Track<T>(VisualElement e, string key, T tween) where T : Tween
        {
            // Kill the previous tween first: its OnKill may drop this element's map.
            if (Active.TryGetValue(e, out var existing) && existing.TryGetValue(key, out Tween old) && old.IsActive()) old.Kill();
            if (!Active.TryGetValue(e, out var map))
            {
                map = new Dictionary<string, Tween>();
                Active[e] = map;
            }
            map[key] = tween;
            tween.SetUpdate(true).SetTarget(e).OnKill(() =>
            {
                if (Active.TryGetValue(e, out var m) && m.TryGetValue(key, out Tween cur) && cur == tween)
                {
                    m.Remove(key);
                    if (m.Count == 0) Active.Remove(e);
                }
            });
            return tween;
        }

        // ---------------------------------------------------------------- numbers & bars

        /// <summary>Counts a label from its last value to a new one.</summary>
        public static void Count(Label label, long to, Func<long, string> format, float duration = 0.45f)
        {
            long from = label.userData is long last ? last : to;
            label.userData = to;
            if (from == to || duration <= 0f)
            {
                label.text = format(to);
                return;
            }
            double v = from;
            Track(label, "count", DOTween.To(() => v, x => { v = x; label.text = format((long)Math.Round(x)); }, to, duration)
                .SetEase(Ease.OutCubic)
                .OnComplete(() => label.text = format(to)));
        }

        /// <summary>Sets a .bar's fill (0..1). Animates unless <paramref name="instant"/>.</summary>
        public static void Fill(VisualElement bar, float value01, bool instant = false, float duration = 0.35f)
        {
            VisualElement fill = bar.Q(className: "bar__fill");
            if (fill == null) return;
            value01 = Mathf.Clamp01(float.IsNaN(value01) ? 0f : value01);
            float from = fill.userData is float f ? f : 0f;
            fill.userData = value01;
            if (instant || Mathf.Approximately(from, value01))
            {
                fill.style.width = Length.Percent(value01 * 100f);
                return;
            }
            float cur = from;
            Track(fill, "fill", DOTween.To(() => cur, x => { cur = x; fill.style.width = Length.Percent(x * 100f); }, value01, duration)
                .SetEase(Ease.OutQuad));
        }

        // ---------------------------------------------------------------- one-shots

        /// <summary>Scale-and-fade in, with a little overshoot. Used for modals, cards, rewards.</summary>
        public static Tween Pop(VisualElement e, float delay = 0f, float fromScale = 0.82f, float duration = 0.35f)
        {
            e.style.opacity = 0f;
            e.style.scale = new Scale(new Vector3(fromScale, fromScale, 1f));
            float t = 0f;
            return Track(e, "pop", DOTween.To(() => t, x =>
                {
                    t = x;
                    float s = Mathf.LerpUnclamped(fromScale, 1f, x);
                    e.style.scale = new Scale(new Vector3(s, s, 1f));
                    e.style.opacity = Mathf.Clamp01(x * 1.6f);
                }, 1f, duration)
                .SetDelay(delay)
                .SetEase(Ease.OutBack)
                .OnComplete(() => { e.style.scale = StyleKeyword.Null; e.style.opacity = StyleKeyword.Null; }));
        }

        /// <summary>Quick squash-and-grow, for confirming a click or a value going up.</summary>
        public static void Punch(VisualElement e, float strength = 0.08f, float duration = 0.28f)
        {
            float t = 0f;
            Track(e, "punch", DOTween.To(() => t, x =>
                {
                    t = x;
                    float s = 1f + Mathf.Sin(x * Mathf.PI) * strength;
                    e.style.scale = new Scale(new Vector3(s, s, 1f));
                }, 1f, duration)
                .SetEase(Ease.OutQuad)
                .OnComplete(() => e.style.scale = StyleKeyword.Null));
        }

        /// <summary>Settings ▸ Display ▸ Screen shake. Only <see cref="ScreenShake"/> obeys it.</summary>
        public static bool ShakeEnabled = true;

        /// <summary>Battle shake (hits, ship down, OS breach): skipped when screen shake is off.</summary>
        public static void ScreenShake(VisualElement e, float strength = 8f, float duration = 0.3f)
        {
            if (ShakeEnabled) Shake(e, strength, duration);
        }

        /// <summary>Horizontal shake, for "can't afford" and core hits.</summary>
        public static void Shake(VisualElement e, float strength = 8f, float duration = 0.3f)
        {
            float t = 0f;
            Track(e, "shake", DOTween.To(() => t, x =>
                {
                    t = x;
                    float offset = Mathf.Sin(x * Mathf.PI * 8f) * strength * (1f - x);
                    e.style.translate = new Translate(offset, 0f);
                }, 1f, duration)
                .OnComplete(() => e.style.translate = StyleKeyword.Null));
        }

        /// <summary>Fades an element in or out; hides it (class "hidden") at the end of a fade-out.</summary>
        public static void Fade(VisualElement e, bool show, float duration = 0.2f, Action done = null)
        {
            if (show)
            {
                Ui.Show(e, true);
                e.style.opacity = 0f;
            }
            float from = show ? 0f : (e.resolvedStyle.opacity > 0f ? e.resolvedStyle.opacity : 1f);
            float cur = from;
            Track(e, "fade", DOTween.To(() => cur, x => { cur = x; e.style.opacity = x; }, show ? 1f : 0f, duration)
                .SetEase(Ease.OutQuad)
                .OnComplete(() =>
                {
                    e.style.opacity = StyleKeyword.Null;
                    if (!show) Ui.Show(e, false);
                    done?.Invoke();
                }));
        }

        /// <summary>Slides content in from the side while fading, for tab switches.</summary>
        public static void SlideIn(VisualElement e, float fromX = 24f, float duration = 0.22f)
        {
            float t = 0f;
            e.style.opacity = 0f;
            Track(e, "slide", DOTween.To(() => t, x =>
                {
                    t = x;
                    e.style.translate = new Translate(fromX * (1f - x), 0f);
                    e.style.opacity = x;
                }, 1f, duration)
                .SetEase(Ease.OutCubic)
                .OnComplete(() => { e.style.translate = StyleKeyword.Null; e.style.opacity = StyleKeyword.Null; }));
        }

        /// <summary>Drifts an element upward while fading, then removes it. For "+12" coins and damage.</summary>
        public static void FloatAway(VisualElement e, float rise = 40f, float duration = 0.9f)
        {
            float t = 0f;
            Track(e, "float", DOTween.To(() => t, x =>
                {
                    t = x;
                    e.style.translate = new Translate(0f, -rise * x);
                    e.style.opacity = x < 0.6f ? 1f : 1f - (x - 0.6f) / 0.4f;
                }, 1f, duration)
                .SetEase(Ease.OutQuad)
                .OnComplete(() => e.RemoveFromHierarchy()));
        }

        /// <summary>Grows and fades out, then removes. For enemy deaths.</summary>
        public static void Burst(VisualElement e, float duration = 0.25f)
        {
            float t = 0f;
            Track(e, "burst", DOTween.To(() => t, x =>
                {
                    t = x;
                    float s = 1f + x * 0.6f;
                    e.style.scale = new Scale(new Vector3(s, s, 1f));
                    e.style.opacity = 1f - x;
                }, 1f, duration)
                .OnComplete(() => e.RemoveFromHierarchy()));
        }

        /// <summary>Endless gentle pulse (scale yoyo). Stop with <see cref="KillAll"/>.</summary>
        public static void Pulse(VisualElement e, float amount = 0.05f, float period = 1.2f)
        {
            float t = 0f;
            Track(e, "pulse", DOTween.To(() => t, x =>
                {
                    t = x;
                    float s = 1f + x * amount;
                    e.style.scale = new Scale(new Vector3(s, s, 1f));
                }, 1f, period * 0.5f)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo));
        }

        /// <summary>Endless vertical bob. Stop with <see cref="KillAll"/>.</summary>
        public static void Bob(VisualElement e, float amount = 5f, float period = 1.6f, float delay = 0f)
        {
            float t = 0f;
            Track(e, "bob", DOTween.To(() => t, x =>
                {
                    t = x;
                    e.style.translate = new Translate(0f, -amount * x);
                }, 1f, period * 0.5f)
                .SetDelay(delay)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo));
        }

        /// <summary>Fades in, holds, fades out, removes. For toasts.</summary>
        public static void Toast(VisualElement e, float hold = 1.4f)
        {
            Pop(e, 0f, 0.9f, 0.2f);
            float t = 0f;
            Track(e, "toast", DOTween.To(() => t, x => { t = x; e.style.opacity = 1f - x; }, 1f, 0.3f)
                .SetDelay(hold)
                .OnComplete(() => e.RemoveFromHierarchy()));
        }
    }
}
