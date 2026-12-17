using System.Collections.Generic;
using CtrlZed.Logic.Economy;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>UPGRADES tab: class picker, ×1/×10/MAX, four coin stats, two auto skills bought with Drives.</summary>
    internal sealed class UpgradesTabPresenter
    {
        private static readonly Stat[] Stats = { Stat.Attack, Stat.Health, Stat.Defense, Stat.FireRate };
        private static readonly string[] StatIcons = { "icon--attack", "icon--health", "icon--defense", "icon--firerate" };

        private readonly ShellContext _ctx;
        private readonly Dictionary<ShipClass, Button> _chips = new Dictionary<ShipClass, Button>();
        private readonly VisualElement _portrait;
        private readonly Label _name;
        private readonly Label _role;
        private readonly Button[] _mult;
        private readonly UpgradeRow[] _rows = new UpgradeRow[4];
        private readonly VisualElement _skillList;

        public VisualElement AttackRow => _rows[0].Root;
        public VisualElement AttackBuyButton => _rows[0].BuyButton;

        public UpgradesTabPresenter(VisualElement page, ShellContext ctx)
        {
            _ctx = ctx;
            VisualElement picker = Ui.Q<VisualElement>(page, "classPicker");
            foreach (ShipClass c in new[] { ShipClass.Defender, ShipClass.Enforcer, ShipClass.Analyst, ShipClass.Hacker })
            {
                ShipClass captured = c;
                var chip = new Button(() => SelectClass(captured));
                chip.AddToClassList("class-chip");
                chip.Add(Ui.Icon("ship--" + Fmt.ClassKey(c), "class-chip__art"));
                chip.Add(Ui.Text(c.ToString().ToUpperInvariant(), "class-chip__name"));
                picker.Add(chip);
                _chips[c] = chip;
            }

            _portrait = Ui.Q<VisualElement>(page, "classPortrait");
            _name = Ui.Q<Label>(page, "className");
            _role = Ui.Q<Label>(page, "classRole");
            _mult = new[]
            {
                Ui.Q<Button>(page, "multX1"),
                Ui.Q<Button>(page, "multX10"),
                Ui.Q<Button>(page, "multMax"),
            };
            _mult[0].clicked += () => SetAmount(BuyAmount.One);
            _mult[1].clicked += () => SetAmount(BuyAmount.Ten);
            _mult[2].clicked += () => SetAmount(BuyAmount.Max);

            VisualElement statList = Ui.Q<VisualElement>(page, "statList");
            for (int i = 0; i < Stats.Length; i++)
            {
                Stat stat = Stats[i];
                var row = new UpgradeRow(StatIcons[i], (r, shift) => Buy(r, stat, shift));
                statList.Add(row.Root);
                _rows[i] = row;
                UpgradeRow captured = row;
                ctx.AttachTooltip(row.Root, () => (captured.TooltipTitle, captured.TooltipPower, captured.TooltipBody));
            }
            _skillList = Ui.Q<VisualElement>(page, "skillList");
        }

        public void Refresh()
        {
            IShellModel m = _ctx.Model;
            IReadOnlyList<ClassView> classes = m.GetClasses();
            ClassView selected = classes[(int)_ctx.SelectedClass];
            if (!selected.Unlocked)
            {
                foreach (ClassView c in classes)
                    if (c.Unlocked) { _ctx.SelectedClass = c.Class; selected = c; break; }
            }

            foreach (ClassView c in classes)
            {
                Button chip = _chips[c.Class];
                chip.EnableInClassList("class-chip--active", c.Class == _ctx.SelectedClass);
                chip.EnableInClassList("class-chip--locked", !c.Unlocked);
            }

            foreach (string key in new[] { "defender", "enforcer", "analyst", "hacker" })
                _portrait.EnableInClassList("pilot--" + key, Fmt.ClassKey(selected.Class) == key);
            _name.text = selected.Name;
            _role.text = $"{selected.Role}{(selected.IsLeader ? "  ·  LEADER" : "")}";

            for (int i = 0; i < _mult.Length; i++)
                _mult[i].EnableInClassList("segmented__item--active", (int)_ctx.Amount == (i == 0 ? 1 : i == 1 ? 10 : int.MaxValue));

            IReadOnlyList<StatView> stats = m.GetStats(_ctx.SelectedClass, _ctx.Amount);
            for (int i = 0; i < stats.Count; i++)
            {
                StatView s = stats[i];
                _rows[i].Set(s.Name, s.Level, s.Current, s.Next, s.Count, s.Cost, s.Affordable, s.PowerGain, s.Effect);
            }

            BuildSkills(m.GetSkills(_ctx.SelectedClass));
        }

        private void BuildSkills(IReadOnlyList<SkillView> skills)
        {
            var sig = new System.Text.StringBuilder(_ctx.SelectedClass.ToString());
            foreach (SkillView s in skills) sig.Append(s.Level).Append(s.Affordable ? 'a' : '-');
            if (Equals(_skillList.userData, sig.ToString())) return;
            _skillList.userData = sig.ToString();
            _skillList.Clear();
            for (int i = 0; i < skills.Count; i++)
            {
                SkillView s = skills[i];
                int index = i;
                VisualElement card = Ui.El("card", "skill-card");
                VisualElement head = Ui.El("row");
                head.Add(Ui.Text(s.Name, "skill-card__name"));
                head.Add(Ui.Text("AUTO", "pill", "pill--lime"));
                card.Add(head);
                card.Add(Ui.Text(s.Rule, "skill-card__rule"));
                VisualElement foot = Ui.El("row");
                foot.Add(Ui.Text($"Lv {s.Level}", "pill"));
                foot.Add(Ui.Spacer());
                if (s.NextCostDrives > 0)
                {
                    Button up = Ui.Btn("", null, "btn", "btn--amber", "btn--sm", "cost-btn");
                    up.Add(Ui.Icon("icon--drive", "icon--sm"));
                    up.Add(Ui.Text(s.NextCostDrives.ToString(), "cost-btn__value"));
                    up.EnableInClassList("btn--off", !s.Affordable);
                    up.clicked += () =>
                    {
                        long before = _ctx.Model.Power;
                        if (_ctx.Model.TryUpgradeSkill(_ctx.SelectedClass, index))
                        {
                            _ctx.Toast($"{s.Name} → Lv {s.Level + 1}", good: true);
                            _ctx.AfterPurchase(before);
                        }
                        else _ctx.NotEnough(up, "drives");
                    };
                    foot.Add(up);
                }
                else foot.Add(Ui.Text("MAX", "pill", "pill--amber"));
                card.Add(foot);
                _skillList.Add(card);
            }
        }

        private void SelectClass(ShipClass c)
        {
            ClassView view = _ctx.Model.GetClasses()[(int)c];
            if (!view.Unlocked)
            {
                _ctx.Toast($"{view.Name} is locked. Unlock it in SQUAD.");
                _ctx.OpenTab?.Invoke(ShellTab.Squad);
                return;
            }
            _ctx.SelectedClass = c;
            Refresh();
            UiTween.Punch(_chips[c], 0.06f);
        }

        private void SetAmount(BuyAmount amount)
        {
            _ctx.Amount = amount;
            Refresh();
        }

        private void Buy(UpgradeRow row, Stat stat, bool shift)
        {
            long before = _ctx.Model.Power;
            if (_ctx.Model.TryUpgradeStat(_ctx.SelectedClass, stat, _ctx.AmountFor(shift)))
            {
                row.Flash();
                _ctx.AfterPurchase(before);
            }
            else _ctx.NotEnough(row.BuyButton, "coins");
        }
    }
}
