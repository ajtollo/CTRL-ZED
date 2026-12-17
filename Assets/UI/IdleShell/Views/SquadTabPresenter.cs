using System.Collections.Generic;
using CtrlZed.Logic.Combat;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>SQUAD tab: one card per class (unlock with Drives, pick the leader) and per-ship squad orders (stance + target priority).</summary>
    internal sealed class SquadTabPresenter
    {
        private readonly ShellContext _ctx;
        private readonly VisualElement _grid;
        private readonly Label _count;
        private readonly VisualElement _orders;

        public SquadTabPresenter(VisualElement page, ShellContext ctx)
        {
            _ctx = ctx;
            _grid = Ui.Q<VisualElement>(page, "squadGrid");
            _count = Ui.Q<Label>(page, "squadCount");
            _orders = Ui.Q<VisualElement>(page, "ordersList");
            Button reset = Ui.Q<Button>(page, "ordersReset");
            reset.clicked += () =>
            {
                foreach (ClassView c in _ctx.Model.GetClasses())
                {
                    var (stance, priority) = ShipTactics.DefaultOrders(StubCatalog.Get(c.Class).Id);
                    _ctx.Model.SetStance(c.Class, stance);
                    _ctx.Model.SetPriority(c.Class, priority);
                }
                _ctx.Toast("Squad orders reset to class defaults", good: true);
            };
            _ctx.AttachTooltip(reset, () => ("CLASS DEFAULTS", "Defender Passive/Chargers · Enforcer Neutral/Nearest",
                "Analyst Neutral/Ranged · Hacker Aggressive/Ranged."));
        }

        public void Refresh()
        {
            IReadOnlyList<ClassView> classes = _ctx.Model.GetClasses();
            int unlocked = 0;
            var sig = new System.Text.StringBuilder();
            foreach (ClassView c in classes)
            {
                if (c.Unlocked) unlocked++;
                sig.Append(c.Unlocked ? 'u' : 'l').Append(c.IsLeader ? 'L' : '-').Append(c.CanAffordUnlock ? 'a' : '-');
            }
            if (!Equals(_grid.userData, sig.ToString()))
            {
                _grid.userData = sig.ToString();
                _grid.Clear();
                foreach (ClassView c in classes) _grid.Add(BuildCard(c));
            }
            _count.text = $"{unlocked} / 4";

            var osig = new System.Text.StringBuilder();
            foreach (ClassView c in classes) osig.Append(c.Unlocked ? 'u' : 'l').Append(OrdersUi.Sig(c));
            if (!Equals(_orders.userData, osig.ToString()))
            {
                _orders.userData = osig.ToString();
                _orders.Clear();
                foreach (ClassView c in classes)
                {
                    if (!c.Unlocked) continue;
                    VisualElement row = Ui.El("orders-row");
                    VisualElement who = Ui.El("orders-row__who");
                    who.Add(Ui.Icon("ship--" + Fmt.ClassKey(c.Class), "orders-row__ship"));
                    who.Add(Ui.Text(c.Name, "stat-row__name"));
                    row.Add(who);
                    row.Add(OrdersUi.Build(_ctx, c, compact: false));
                    _orders.Add(row);
                }
            }
        }

        private VisualElement BuildCard(ClassView c)
        {
            string key = Fmt.ClassKey(c.Class);
            VisualElement card = Ui.El("card", "squad-card");
            card.EnableInClassList("squad-card--locked", !c.Unlocked);

            VisualElement art = Ui.El("squad-card__art", "ship-token--" + key);
            art.Add(Ui.Icon("ship--" + key, "ship-token__art"));
            if (!c.Unlocked) art.Add(Ui.Icon("icon--lock", "icon--lg"));
            card.Add(art);
            card.Add(Ui.Text(c.Name, "display", "squad-card__name"));
            card.Add(Ui.Text(string.Join(" · ", c.SkillNames), "squad-card__skills"));

            if (c.IsLeader) card.Add(Ui.Text("LEADER", "pill", "pill--amber", "squad-card__tag"));
            else if (!c.Unlocked) card.Add(Ui.Text("LOCKED", "pill", "pill--muted", "squad-card__tag"));

            if (!c.Unlocked)
            {
                Button unlock = Ui.Btn("", null, "btn", "btn--amber", "btn--sm", "cost-btn");
                unlock.Add(Ui.Text("UNLOCK  ", "cost-btn__value"));
                unlock.Add(Ui.Icon("icon--drive", "icon--sm"));
                unlock.Add(Ui.Text(c.UnlockCostDrives.ToString(), "cost-btn__value"));
                unlock.EnableInClassList("btn--off", !c.CanAffordUnlock);
                unlock.clicked += () =>
                {
                    long before = _ctx.Model.Power;
                    if (_ctx.Model.TryUnlockClass(c.Class))
                    {
                        _ctx.Toast($"{c.Name} joined the squad!", good: true);
                        _ctx.AfterPurchase(before);
                    }
                    else _ctx.NotEnough(unlock, "drives");
                };
                card.Add(unlock);
            }
            else if (!c.IsLeader)
            {
                Button lead = Ui.Btn("MAKE LEADER", () => _ctx.Model.SetLeader(c.Class), "btn", "btn--ghost", "btn--sm");
                card.Add(lead);
            }
            else
            {
                card.Add(Ui.Btn("UPGRADE  ›", () =>
                {
                    _ctx.SelectedClass = c.Class;
                    _ctx.OpenTab?.Invoke(ShellTab.Upgrades);
                }, "btn", "btn--sm"));
            }
            return card;
        }
    }
}
