using System;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>Small element builders so presenters read like the layout.</summary>
    internal static class Ui
    {
        public static VisualElement El(params string[] classes)
        {
            var e = new VisualElement();
            foreach (string c in classes) e.AddToClassList(c);
            return e;
        }

        public static Label Text(string text, params string[] classes)
        {
            var l = new Label(text);
            foreach (string c in classes) l.AddToClassList(c);
            return l;
        }

        public static Button Btn(string text, Action onClick, params string[] classes)
        {
            var b = new Button(onClick) { text = text };
            foreach (string c in classes) b.AddToClassList(c);
            return b;
        }

        public static VisualElement Icon(string iconClass, params string[] extra)
        {
            VisualElement e = El("icon", iconClass);
            foreach (string c in extra) e.AddToClassList(c);
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        public static VisualElement Spacer() => El("grow");

        public static VisualElement Bar(string fillClass, bool light = true)
        {
            VisualElement bar = El("bar");
            if (light) bar.AddToClassList("bar--light");
            VisualElement fill = El("bar__fill");
            if (!string.IsNullOrEmpty(fillClass)) fill.AddToClassList(fillClass);
            bar.Add(fill);
            return bar;
        }

        /// <summary>
        /// A Button that has child elements (such as a key badge) is no longer sized by its own text,
        /// so it collapses to its padding. Move the text into a Label child so layout measures it.
        /// </summary>
        public static void FixBadgedButtons(VisualElement root)
        {
            // Copy first: SetText inserts children, which would break a live query.
            foreach (Button b in root.Query<Button>().ToList())
            {
                if (b.childCount == 0 || string.IsNullOrEmpty(b.text)) continue;
                SetText(b, b.text);
            }
        }

        /// <summary>Sets a button's caption whether or not it carries a badge.</summary>
        public static void SetText(Button b, string text)
        {
            Label label = b.Q<Label>(className: "btn__text");
            if (label == null && b.childCount == 0) { b.text = text; return; }
            if (label == null)
            {
                label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("btn__text");
                b.Insert(0, label);
            }
            label.text = text;
            b.text = string.Empty;
        }

        public static void Show(VisualElement e, bool show) => e.EnableInClassList("hidden", !show);

        public static T Q<T>(VisualElement root, string name) where T : VisualElement
        {
            T e = root.Q<T>(name);
            if (e == null) throw new InvalidOperationException($"Idle shell layout is missing '{name}' ({typeof(T).Name}).");
            return e;
        }
    }
}
