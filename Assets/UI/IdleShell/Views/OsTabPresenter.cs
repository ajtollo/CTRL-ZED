using System.Collections.Generic;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>OS tab: core HP and regen (Coins) and perks (Drives).</summary>
    internal sealed class OsTabPresenter
    {
        private readonly ShellContext _ctx;
        private readonly Label _hp;
        private readonly UpgradeRow[] _rows = new UpgradeRow[2];
        private readonly VisualElement _perkList;

        public OsTabPresenter(VisualElement page, ShellContext ctx)
        {
            _ctx = ctx;
            _hp = Ui.Q<Label>(page, "osHpValue");
            VisualElement list = Ui.Q<VisualElement>(page, "osStatList");
            OsStat[] stats = { OsStat.MaxHp, OsStat.Regen };
            string[] icons = { "icon--health", "icon--regen" };
            for (int i = 0; i < 2; i++)
            {
                OsStat stat = stats[i];
                var row = new UpgradeRow(icons[i], (r, shift) => Buy(r, stat, shift));
                list.Add(row.Root);
                _rows[i] = row;
                UpgradeRow captured = row;
                ctx.AttachTooltip(row.Root, () => (captured.TooltipTitle, captured.TooltipPower, captured.TooltipBody));
            }
            _perkList = Ui.Q<VisualElement>(page, "perkList");
        }

        public void Refresh()
        {
            UiTween.Count(_hp, _ctx.Model.OsMaxHp, Fmt.Number);
            IReadOnlyList<OsStatView> stats = _ctx.Model.GetOsStats(_ctx.Amount);
            for (int i = 0; i < stats.Count; i++)
            {
                OsStatView s = stats[i];
                _rows[i].Set(s.Name, s.Level, s.Current, s.Next, s.Count, s.Cost, s.Affordable, s.PowerGain, s.Effect);
            }

            IReadOnlyList<PerkView> perks = _ctx.Model.GetPerks();
            var sig = new System.Text.StringBuilder();
            foreach (PerkView p in perks) sig.Append(p.Unlocked ? 'u' : '-').Append(p.Available ? 'v' : '-').Append(p.Affordable ? 'a' : '-');
            if (Equals(_perkList.userData, sig.ToString())) return;
            _perkList.userData = sig.ToString();
            _perkList.Clear();
            foreach (PerkView p in perks)
            {
                VisualElement row = Ui.El("card", "perk-row");
                row.EnableInClassList("perk-row--active", p.Unlocked);
                row.EnableInClassList("perk-row--locked", !p.Available);
                VisualElement info = Ui.El("perk-row__info");
                info.Add(Ui.Text(p.Name, "stat-row__name"));
                info.Add(Ui.Text(p.Description, "perk-row__desc"));
                row.Add(info);

                if (p.Unlocked) row.Add(Ui.Text("ACTIVE", "pill", "pill--lime"));
                else if (!p.Available) row.Add(Ui.Icon("icon--lock"));
                else
                {
                    Button buy = Ui.Btn("", null, "btn", "btn--amber", "btn--sm", "cost-btn");
                    buy.Add(Ui.Icon("icon--drive", "icon--sm"));
                    buy.Add(Ui.Text(p.CostDrives.ToString(), "cost-btn__value"));
                    buy.EnableInClassList("btn--off", !p.Affordable);
                    string id = p.Id;
                    string name = p.Name;
                    buy.clicked += () =>
                    {
                        if (_ctx.Model.TryUnlockPerk(id)) _ctx.Toast($"{name} active", good: true);
                        else _ctx.NotEnough(buy, "drives");
                    };
                    row.Add(buy);
                }
                _perkList.Add(row);
            }
        }

        private void Buy(UpgradeRow row, OsStat stat, bool shift)
        {
            long before = _ctx.Model.Power;
            if (_ctx.Model.TryUpgradeOs(stat, _ctx.AmountFor(shift)))
            {
                row.Flash();
                _ctx.AfterPurchase(before);
            }
            else _ctx.NotEnough(row.BuyButton, "coins");
        }
    }
}
