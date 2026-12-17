using System;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>One buyable stat line: icon, name + level, "now → next", and a coin cost button.</summary>
    internal sealed class UpgradeRow
    {
        public readonly VisualElement Root;
        public readonly Button BuyButton;

        private readonly Label _name;
        private readonly Label _level;
        private readonly Label _value;
        private readonly Label _cost;

        public string TooltipTitle { get; private set; }
        public string TooltipPower { get; private set; }
        public string TooltipBody { get; private set; }

        public UpgradeRow(string iconClass, Action<UpgradeRow, bool> onBuy)
        {
            Root = Ui.El("card", "stat-row");
            Root.Add(Ui.Icon(iconClass));

            VisualElement info = Ui.El("stat-row__info");
            VisualElement title = Ui.El("row");
            _name = Ui.Text("", "stat-row__name");
            _level = Ui.Text("", "pill");
            title.Add(_name);
            title.Add(_level);
            info.Add(title);
            _value = Ui.Text("", "stat-row__value");
            info.Add(_value);
            Root.Add(info);

            BuyButton = new Button { name = "buy" };
            BuyButton.AddToClassList("btn");
            BuyButton.AddToClassList("btn--go");
            BuyButton.AddToClassList("cost-btn");
            BuyButton.Add(Ui.Icon("icon--coin", "icon--sm"));
            _cost = Ui.Text("", "cost-btn__value");
            BuyButton.Add(_cost);
            // Shift-click buys ×10: read the modifier from the click event itself.
            BuyButton.clickable = new Clickable(evt =>
            {
                bool shift = evt is IPointerEvent p && p.shiftKey || evt is IMouseEvent m && m.shiftKey;
                onBuy(this, shift);
            });
            Root.Add(BuyButton);
        }

        public void Set(string name, int level, string current, string next, int count, long cost, bool affordable, long powerGain, string effect)
        {
            _name.text = name;
            _level.text = $"Lv {level}";
            _value.text = $"{current}  →  {next}";
            _cost.text = Fmt.Short(cost);
            BuyButton.EnableInClassList("btn--off", !affordable);
            TooltipTitle = $"{name}  Lv {level} → {level + count}";
            TooltipPower = powerGain > 0 ? $"+{Fmt.Number(powerGain)} squad Power" : "";
            TooltipBody = $"{effect}\nCost: {Fmt.Number(cost)} coins" + (count > 1 ? $" for {count} levels" : "");
        }

        public void Flash()
        {
            Root.AddToClassList("stat-row--flash");
            Root.schedule.Execute(() => Root.RemoveFromClassList("stat-row--flash")).StartingIn(160);
            UiTween.Punch(Root, 0.04f, 0.25f);
            UiTween.Punch(_value, 0.15f, 0.3f);
        }
    }
}
