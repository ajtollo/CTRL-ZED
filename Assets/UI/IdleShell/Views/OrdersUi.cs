using System;
using CtrlZed.Logic.Combat;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Squad orders controls, shared by the SQUAD tab and the run panel: a stance switch
    /// (Passive / Neutral / Aggressive) and a target priority button that cycles through the six
    /// priorities (right-click goes back). Orders can change at any time, mid-run included:
    /// the battle re-reads them every retarget.
    /// </summary>
    internal static class OrdersUi
    {
        public static readonly ShipStance[] Stances = { ShipStance.Passive, ShipStance.Neutral, ShipStance.Aggressive };
        public static readonly TargetPriority[] Priorities =
        {
            TargetPriority.Nearest, TargetPriority.Ranged, TargetPriority.Chargers,
            TargetPriority.Siege, TargetPriority.Weakest, TargetPriority.Toughest,
        };

        public static string StanceText(ShipStance s) => s switch
        {
            ShipStance.Passive => "Passive",
            ShipStance.Aggressive => "Aggressive",
            _ => "Neutral",
        };

        public static string StanceHelp(ShipStance s) => s switch
        {
            ShipStance.Passive => "Stays close to the OS and only fights what comes near. Safest, slowest.",
            ShipStance.Aggressive => "Hunts across the whole field and fights up close. Fastest clears, takes more hits.",
            _ => "Guards a middle ring and engages what enters it.",
        };

        public static string PriorityHelp(TargetPriority p) => p switch
        {
            TargetPriority.Ranged => "Shooters first (spyware).",
            TargetPriority.Chargers => "Chargers first (botnet, malware): stops leaks.",
            TargetPriority.Siege => "Siege enemies first (ransomware): protects the OS.",
            TargetPriority.Weakest => "Lowest HP first: fastest kill count.",
            TargetPriority.Toughest => "Highest HP first, bosses included.",
            _ => "Closest enemy first.",
        };

        /// <summary>Builds the stance switch + priority button for one ship.</summary>
        public static VisualElement Build(ShellContext ctx, ClassView c, bool compact)
        {
            VisualElement row = Ui.El("orders");
            row.EnableInClassList("orders--compact", compact);

            VisualElement seg = Ui.El("segmented", "orders__stance");
            foreach (ShipStance s in Stances)
            {
                ShipStance stance = s;
                Button b = Ui.Btn(compact ? StanceText(s).Substring(0, 3).ToUpperInvariant() : StanceText(s), null, "segmented__item");
                b.EnableInClassList("segmented__item--active", c.Stance == s);
                b.clicked += () =>
                {
                    ctx.Model.SetStance(c.Class, stance);
                    UiTween.Punch(b, 0.08f);
                };
                ctx.AttachTooltip(b, () => ($"{c.Name} · {StanceText(stance).ToUpperInvariant()}", "Stance", StanceHelp(stance)));
                seg.Add(b);
            }
            row.Add(seg);

            Button prio = Ui.Btn(c.Priority.ToString().ToUpperInvariant(), null, "btn", "btn--ghost", "btn--sm", "orders__priority");
            prio.clicked += () => Cycle(ctx, c, +1, prio);
            prio.RegisterCallback<PointerDownEvent>(e => { if (e.button == 1) Cycle(ctx, c, -1, prio); });
            ctx.AttachTooltip(prio, () => ($"{c.Name} · TARGET {c.Priority.ToString().ToUpperInvariant()}", "Click: next priority · Right-click: previous",
                PriorityHelp(c.Priority) + " Enemies about to reach the OS are always shot first."));
            row.Add(prio);
            return row;
        }

        private static void Cycle(ShellContext ctx, ClassView c, int dir, Button b)
        {
            int i = Array.IndexOf(Priorities, c.Priority);
            TargetPriority next = Priorities[(i + dir + Priorities.Length) % Priorities.Length];
            ctx.Model.SetPriority(c.Class, next);
            UiTween.Punch(b, 0.08f);
        }

        /// <summary>Change signature so presenters only rebuild when orders actually change.</summary>
        public static string Sig(ClassView c) => $"{(int)c.Stance}{(int)c.Priority}";
    }
}
