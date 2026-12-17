using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>Shared services the tab presenters use: the model, toasts, the hover tooltip, navigation.</summary>
    internal sealed class ShellContext
    {
        public IShellModel Model;
        public VisualElement Overlay;
        public VisualElement ToastLayer;
        public VisualElement Tooltip;
        public Label TooltipTitle;
        public Label TooltipPower;
        public Label TooltipBody;
        public VisualElement PowerPlate;

        public ShipClass SelectedClass = ShipClass.Defender;
        public BuyAmount Amount = BuyAmount.One;

        public Action<ShellTab> OpenTab;
        /// <summary>Raised after a successful purchase with the power gained (for the power plate + tutorial).</summary>
        public Action<long> Purchased;
        /// <summary>Optional sound effects (null = silent).</summary>
        public ShellSfx Sfx;

        public static bool ShiftHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        /// <summary>×10 when Shift is held, else the selected amount.</summary>
        public BuyAmount AmountFor(bool shiftFromEvent) => shiftFromEvent || ShiftHeld ? BuyAmount.Ten : Amount;

        public void Toast(string text, bool good = false)
        {
            Label toast = Ui.Text(text, "toast");
            if (good) toast.AddToClassList("toast--good");
            ToastLayer.Add(toast);
            while (ToastLayer.childCount > 3) ToastLayer.RemoveAt(0);
            UiTween.Toast(toast);
        }

        public void NotEnough(VisualElement source, string currency)
        {
            UiTween.Shake(source);
            if (Sfx != null) Sfx.Play(ShellSfx.Ui.Denied);
            Toast($"Not enough {currency}");
        }

        public void AfterPurchase(long powerBefore)
        {
            long gain = Model.Power - powerBefore;
            if (Sfx != null) Sfx.Play(ShellSfx.Ui.Purchase);
            Purchased?.Invoke(gain);
        }

        // ---------------------------------------------------------------- tooltip

        public void AttachTooltip(VisualElement target, Func<(string title, string power, string body)> content)
        {
            target.RegisterCallback<PointerEnterEvent>(_ =>
            {
                (string title, string power, string body) = content();
                TooltipTitle.text = title;
                TooltipPower.text = power;
                Ui.Show(TooltipPower, !string.IsNullOrEmpty(power));
                TooltipBody.text = body;
                PlaceTooltip(target);
                Tooltip.AddToClassList("tooltip--show");
            });
            target.RegisterCallback<PointerLeaveEvent>(_ => HideTooltip());
            target.RegisterCallback<DetachFromPanelEvent>(_ => HideTooltip());
        }

        public void HideTooltip() => Tooltip.RemoveFromClassList("tooltip--show");

        private void PlaceTooltip(VisualElement target)
        {
            Rect r = target.worldBound;
            Vector2 local = Overlay.WorldToLocal(new Vector2(r.xMin, r.yMin));
            float width = 240f;
            float x = local.x - width - 12f;
            if (x < 8f) x = local.x + r.width + 12f;
            Tooltip.style.left = x;
            Tooltip.style.top = Mathf.Max(8f, local.y - 6f);
        }
    }
}
