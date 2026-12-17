using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// The ring around the Commander avatar (Figma 11): a light track with a cyan arc that fills
    /// clockwise from the top as XP grows. Colours and thickness come from USS:
    /// --ring-track, --ring-fill, --ring-width (see ".xp-ring" in Shell.uss).
    /// </summary>
    internal sealed class XpRing : VisualElement
    {
        private static readonly CustomStyleProperty<Color> TrackProp = new("--ring-track");
        private static readonly CustomStyleProperty<Color> FillProp = new("--ring-fill");
        private static readonly CustomStyleProperty<float> WidthProp = new("--ring-width");

        private Color _track = new(0.72f, 0.76f, 0.90f);
        private Color _fill = new(0.18f, 0.90f, 0.94f);
        private float _width = 6f;
        private float _progress;

        public XpRing()
        {
            AddToClassList("xp-ring");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                if (e.customStyle.TryGetValue(TrackProp, out Color t)) _track = t;
                if (e.customStyle.TryGetValue(FillProp, out Color f)) _fill = f;
                if (e.customStyle.TryGetValue(WidthProp, out float w)) _width = w;
                MarkDirtyRepaint();
            });
        }

        /// <summary>0..1 share of the current level's XP.</summary>
        public float Progress
        {
            get => _progress;
            set
            {
                float v = Mathf.Clamp01(value);
                if (Mathf.Approximately(v, _progress)) return;
                _progress = v;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            float radius = Mathf.Min(r.width, r.height) * 0.5f - _width * 0.5f;
            if (radius <= 0f) return;
            Vector2 c = r.center;
            Painter2D p = ctx.painter2D;
            p.lineWidth = _width;
            p.lineCap = LineCap.Round;

            p.strokeColor = _track;
            p.BeginPath();
            p.Arc(c, radius, 0f, 360f);
            p.Stroke();

            if (_progress <= 0f) return;
            p.strokeColor = _fill;
            p.BeginPath();
            p.Arc(c, radius, -90f, -90f + 360f * _progress);
            p.Stroke();
        }
    }
}
