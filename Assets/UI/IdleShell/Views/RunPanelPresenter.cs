using System.Collections.Generic;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>Side panel during a run: live squad HP, skill states and orders (changeable mid-run), earnings, power vs recommended.</summary>
    internal sealed class RunPanelPresenter
    {
        private sealed class Row
        {
            public VisualElement Root;
            public VisualElement HpBar;
            public Label[] Skills;
            public bool[] WasReady;
            public VisualElement Orders;
            public string OrdersSig;
        }

        private readonly ShellContext _ctx;

        private readonly VisualElement _live;
        private readonly Label _coins;
        private readonly Label _drives;
        private readonly Label _kills;
        private readonly Label _powerText;
        private readonly VisualElement _powerBar;
        private readonly Dictionary<ShipClass, Row> _rows = new Dictionary<ShipClass, Row>();

        public RunPanelPresenter(VisualElement page, ShellContext ctx)
        {
            _ctx = ctx;
            _live = Ui.Q<VisualElement>(page, "liveSquad");
            _coins = Ui.Q<Label>(page, "runCoins");
            _drives = Ui.Q<Label>(page, "runDrives");
            _kills = Ui.Q<Label>(page, "runKills");
            _powerText = Ui.Q<Label>(page, "runPowerText");
            _powerBar = Ui.Q<VisualElement>(page, "runPowerBar");
        }

        public void Begin(RunView run)
        {
            _live.Clear();
            _rows.Clear();
            int i = 0;
            foreach (RunShipView ship in run.Ships)
            {
                string key = Fmt.ClassKey(ship.Class);
                var row = new Row { Root = Ui.El("card", "live-ship") };
                VisualElement art = Ui.El("live-ship__art", "ship-token--" + key);
                art.Add(Ui.Icon("ship--" + key));
                row.Root.Add(art);
                VisualElement body = Ui.El("live-ship__body");
                VisualElement head = Ui.El("row");
                head.Add(Ui.Text(ship.Class.ToString().ToUpperInvariant(), "stat-row__name", "grow"));
                body.Add(head);
                row.HpBar = Ui.Bar("bar__fill--cyan");
                body.Add(row.HpBar);
                VisualElement skills = Ui.El("live-ship__skills");
                row.Skills = new Label[ship.SkillNames.Length];
                row.WasReady = new bool[ship.SkillNames.Length];
                for (int s = 0; s < ship.SkillNames.Length; s++)
                {
                    row.Skills[s] = Ui.Text(ship.SkillNames[s], "skill-dot");
                    skills.Add(row.Skills[s]);
                }
                body.Add(skills);
                row.Orders = Ui.El("live-ship__orders");
                body.Add(row.Orders);
                row.Root.Add(body);
                _live.Add(row.Root);
                _rows[ship.Class] = row;
                UiTween.Fill(row.HpBar, 1f, instant: true);
                UiTween.Pop(row.Root, i * 0.06f, 0.9f, 0.3f);
                i++;
            }
            _coins.userData = 0L;
            _coins.text = "0";
            _drives.text = "0";
            _kills.text = "0";
            Update(run, NoFx);   // power vs rec belongs to this run from the first frame
        }

        private static readonly List<RunFx> NoFx = new List<RunFx>();

        /// <summary>Shows the final totals (the last tick can add a clear bonus and drives).</summary>
        public void Finish(RunResult result)
        {
            UiTween.Count(_coins, result.Coins, Fmt.Short, 0.25f);
            _drives.text = result.Drives.ToString();
        }

        public void Update(RunView run, List<RunFx> fx)
        {
            // Orders: rebuild a ship's controls only when its stance or priority changed.
            foreach (ClassView c in _ctx.Model.GetClasses())
            {
                if (!_rows.TryGetValue(c.Class, out Row r)) continue;
                string sig = OrdersUi.Sig(c);
                if (r.OrdersSig == sig) continue;
                r.OrdersSig = sig;
                r.Orders.Clear();
                r.Orders.Add(OrdersUi.Build(_ctx, c, compact: true));
            }
            foreach (RunShipView ship in run.Ships)
            {
                if (!_rows.TryGetValue(ship.Class, out Row row)) continue;
                UiTween.Fill(row.HpBar, ship.Hp01, instant: false, duration: 0.2f);
                row.Root.EnableInClassList("ship-token--down", ship.Down);
                for (int s = 0; s < row.Skills.Length; s++)
                {
                    bool ready = ship.SkillCooldown01[s] <= 0.001f;
                    row.Skills[s].EnableInClassList("skill-dot--ready", ready);
                }
            }
            foreach (RunFx f in fx)
            {
                if (f.Type != RunFx.Kind.SkillCast || !_rows.TryGetValue(f.Ship, out Row row)) continue;
                Label dot = row.Skills[(int)f.Amount];
                dot.AddToClassList("skill-dot--cast");
                dot.schedule.Execute(() => dot.RemoveFromClassList("skill-dot--cast")).StartingIn(350);
            }

            UiTween.Count(_coins, run.CoinsEarned, Fmt.Short, 0.25f);
            _drives.text = run.DrivesEarned.ToString();
            _kills.text = run.Kills.ToString();
            _powerText.text = $"{Fmt.Number(run.Power)} / {Fmt.Number(run.RecommendedPower)}";
            UiTween.Fill(_powerBar, run.RecommendedPower <= 0 ? 1f : run.Power / (float)run.RecommendedPower, instant: true);
            _powerBar.Q(className: "bar__fill").EnableInClassList("bar__fill--red", run.Power < run.RecommendedPower);
        }
    }
}
