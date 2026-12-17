using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>Title screen: three save slots (keys 1–3), settings, quit to desktop.</summary>
    internal sealed class StartScreenPresenter
    {
        private readonly VisualElement _root;
        private readonly VisualElement _slotList;
        private readonly IShellModel _model;
        private readonly Action<int> _onSlot;
        private readonly List<VisualElement> _cards = new List<VisualElement>();

        public VisualElement Root => _root;

        public StartScreenPresenter(VisualElement root, IShellModel model, Action<int> onSlot, Action onSettings, Action onQuit)
        {
            _root = root;
            _model = model;
            _onSlot = onSlot;
            _slotList = Ui.Q<VisualElement>(root, "slotList");
            Ui.Q<Button>(root, "startSettings").clicked += onSettings;
            Ui.Q<Button>(root, "startQuit").clicked += onQuit;
            Ui.Q<Label>(root, "startVersion").text = $"PC · v{Application.version}";
            Backdrop.Fill(Ui.Q<VisualElement>(root, "startBackdrop"), 110);
            BuildArt(Ui.Q<VisualElement>(root, "startArt"));
            UiTween.Pulse(Ui.Q<Label>(root, "startLogo"), 0.025f, 2.4f);
        }

        public void Show()
        {
            Ui.Show(_root, true);
            _root.style.opacity = StyleKeyword.Null;
            _slotList.Clear();
            _cards.Clear();
            IReadOnlyList<SaveSlotView> slots = _model.GetSaveSlots();
            for (int i = 0; i < slots.Count; i++)
            {
                SaveSlotView s = slots[i];
                int index = s.Index;
                VisualElement card = Ui.El("card", "slot-card");
                card.EnableInClassList("slot-card--empty", s.IsEmpty);
                card.Add(Ui.Text((s.Index + 1).ToString(), "display", "slot-card__num"));
                VisualElement info = Ui.El("slot-card__info");
                info.Add(Ui.Text(s.IsEmpty ? "NEW GAME" : s.StageLabel, "h2"));
                info.Add(Ui.Text(s.IsEmpty ? "Empty slot · starts with the tutorial" : $"Power {Fmt.Number(s.Power)}  ·  {s.LastPlayed}", "muted"));
                card.Add(info);
                Button go = Ui.Btn(s.IsEmpty ? "NEW" : "CONTINUE", () => _onSlot(index), "btn", s.IsEmpty ? "btn--ghost" : "btn--hot");
                go.Add(Ui.Text((s.Index + 1).ToString(), "key", "key--corner"));
                card.Add(go);
                card.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.target is Button) return;
                    _onSlot(index);
                });
                _slotList.Add(card);
                _cards.Add(card);
                UiTween.Pop(card, 0.08f * i, 0.9f, 0.35f);
            }
        }

        public void Hide(Action done) => UiTween.Fade(_root, false, 0.25f, done);

        private static void BuildArt(VisualElement art)
        {
            VisualElement core = Ui.El("core");
            core.Add(Ui.El("core__inner"));
            core.style.left = 205f;
            core.style.top = 95f;
            art.Add(core);
            UiTween.Pulse(core, 0.06f, 1.6f);

            Vector2[] spots = { new Vector2(236, -10), new Vector2(420, 120), new Vector2(236, 250), new Vector2(52, 120) };
            ShipClass[] order = { ShipClass.Defender, ShipClass.Hacker, ShipClass.Analyst, ShipClass.Enforcer };
            for (int i = 0; i < order.Length; i++)
            {
                string key = Fmt.ClassKey(order[i]);
                VisualElement token = Ui.El("ship-token", "ship-token--" + key);
                token.Add(Ui.Icon("ship--" + key, "ship-token__art"));
                token.style.left = spots[i].x;
                token.style.top = spots[i].y;
                art.Add(token);
                UiTween.Bob(token, 8f, 2f, i * 0.4f);
            }
        }
    }

    /// <summary>Star field for the backdrop, with a few twinkling stars.</summary>
    internal static class Backdrop
    {
        public static void Fill(VisualElement backdrop, int count)
        {
            var rng = new System.Random(7);
            for (int i = 0; i < count; i++)
            {
                VisualElement star = Ui.El("star");
                if (i % 9 == 0) star.AddToClassList("star--big");
                star.pickingMode = PickingMode.Ignore;
                star.style.left = Length.Percent((float)rng.NextDouble() * 100f);
                star.style.top = Length.Percent((float)rng.NextDouble() * 100f);
                star.style.opacity = 0.25f + (float)rng.NextDouble() * 0.6f;
                backdrop.Add(star);
                if (i % 5 == 0) UiTween.Pulse(star, 0.8f, 1.2f + (float)rng.NextDouble() * 2f);
            }
        }
    }
}
