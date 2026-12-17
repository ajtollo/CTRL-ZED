using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// CAMPAIGN tab: one campaign of 10 stages (1-1 … 1-10, bosses at 1-5 and 1-10) with best time vs par,
    /// the stage list (pick which stage DEPLOY runs) and the Endless card. The model still groups stages in
    /// two halves (the real CampaignRules needs a boss to close a sector); this tab shows them as one list.
    /// </summary>
    internal sealed class CampaignTabPresenter
    {
        private readonly ShellContext _ctx;
        private readonly VisualElement _sectorTabs;
        private readonly Label _sectorTitle;
        private readonly Label _sectorEnemy;
        private readonly VisualElement _stageList;
        private readonly ScrollView _stageScroll;
        private readonly Label _endlessText;
        private readonly Button _endlessButton;
        private readonly Action _startEndless;

        public CampaignTabPresenter(VisualElement page, ShellContext ctx, Action startEndless)
        {
            _ctx = ctx;
            _startEndless = startEndless;
            _sectorTabs = Ui.Q<VisualElement>(page, "sectorTabs");
            _sectorTitle = Ui.Q<Label>(page, "sectorTitle");
            _sectorEnemy = Ui.Q<Label>(page, "sectorEnemy");
            _stageList = Ui.Q<VisualElement>(page, "stageList");
            _stageScroll = Ui.Q<ScrollView>(page, "stageScroll");
            Ui.Show(_sectorTabs, false);
            _endlessText = Ui.Q<Label>(page, "endlessText");
            _endlessButton = Ui.Q<Button>(page, "endlessButton");
            _endlessButton.clicked += () =>
            {
                if (_ctx.Model.IsEndlessUnlocked) _startEndless();
                else _ctx.NotEnough(_endlessButton, "progress: clear 1-10");
            };
        }

        public void Refresh()
        {
            IReadOnlyList<SectorView> sectors = _ctx.Model.GetCampaign();
            StageView selected = _ctx.Model.SelectedStage;

            var sig = new System.Text.StringBuilder().Append(selected?.Id).Append(_ctx.Model.IsEndlessUnlocked).Append(_ctx.Model.BestEndlessWave).Append('|').Append(_ctx.Model.PatrolStage?.Id);
            foreach (SectorView s in sectors)
                foreach (StageView st in s.Stages) sig.Append(st.Cleared ? 'c' : st.Unlocked ? 'u' : 'l').Append(st.BestSeconds?.ToString("0") ?? "-");
            if (Equals(_stageList.userData, sig.ToString())) return;
            _stageList.userData = sig.ToString();

            int cleared = 0, total = 0;
            foreach (SectorView s in sectors)
                foreach (StageView st in s.Stages) { total++; if (st.Cleared) cleared++; }
            _sectorTitle.text = $"CAMPAIGN · {cleared}/{total} CLEARED";
            _sectorEnemy.text = "BOSSES 1-5 · 1-10";

            _stageList.Clear();
            VisualElement selectedRow = null;
            foreach (SectorView s in sectors)
                foreach (StageView st in s.Stages)
                {
                    VisualElement row = BuildStageRow(st);
                    if (st.IsSelected) selectedRow = row;
                    _stageList.Add(row);
                }
            if (selectedRow != null) _stageScroll.schedule.Execute(() => _stageScroll.ScrollTo(selectedRow)).StartingIn(30);

            bool endless = _ctx.Model.IsEndlessUnlocked;
            _endlessText.text = endless ? $"Best wave: {_ctx.Model.BestEndlessWave}. Drives every 10 waves." : "Clear 1-10 to unlock";
            _endlessButton.EnableInClassList("btn--off", !endless);
        }

        /// <summary>Kept for callers that used to jump to the selected stage's sector: the list now shows every stage.</summary>
        public void ShowSelectedSector()
        {
            _stageList.userData = null;
        }

        private VisualElement BuildStageRow(StageView st)
        {
            VisualElement row = Ui.El("card", "stage-row");
            row.EnableInClassList("stage-row--current", st.IsSelected);
            row.EnableInClassList("stage-row--locked", !st.Unlocked);
            row.Add(Ui.Text(st.Label, "display", "stage-row__id"));

            VisualElement info = Ui.El("stage-row__info");
            info.Add(Ui.Text(st.IsBoss ? "BOSS STAGE" : $"STAGE {st.Label}", "stat-row__name"));
            string reward = st.FirstClearDrives > 0 ? $"  ·  first clear +{st.FirstClearDrives} drive{(st.FirstClearDrives > 1 ? "s" : "")}" : "";
            info.Add(Ui.Text($"Rec. Power {Fmt.Number(st.RecommendedPower)}{reward}", "muted"));
            info.Add(TimeLine(st));
            row.Add(info);

            if (!st.Unlocked) row.Add(Ui.Icon("icon--lock"));
            else if (st.IsSelected) row.Add(Ui.Text("SELECTED", "pill", "pill--magenta"));
            else if (st.Cleared) row.Add(Ui.Text("CLEARED", "pill", "pill--cyan"));
            else row.Add(Ui.Text("NEW", "pill", "pill--lime"));

            // Cleared stages can be patrolled while idle in the hub.
            if (st.Cleared)
            {
                if (st.IsPatrol)
                {
                    VisualElement tag = Ui.El("pill", "pill--patrol");
                    tag.Add(Ui.Icon("icon--eye", "icon--sm"));
                    tag.Add(Ui.Text("PATROLLING", "pill--patrol__text"));
                    row.Add(tag);
                }
                else
                {
                    Button patrol = Ui.Btn("PATROL", null, "btn", "btn--ghost", "btn--sm", "stage-row__patrol");
                    patrol.clicked += () =>
                    {
                        if (_ctx.Model.SetPatrolStage(st.Id)) _ctx.Toast($"Now patrolling {st.Label}", good: true);
                    };
                    // Don't let the row's select-for-deploy click fire too.
                    patrol.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                    _ctx.AttachTooltip(patrol, () => ($"PATROL {st.Label}", "Idle battle in the hub",
                        "The squad fights this stage on a loop while you're in the hub. Idle and offline coins scale with the patrol stage. If it's overrun it just restarts."));
                    row.Add(patrol);
                }
            }

            if (st.Unlocked)
            {
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    _ctx.Model.SelectStage(st.Id);
                    UiTween.Punch(row, 0.03f);
                });
                _ctx.AttachTooltip(row, () => (
                    $"STAGE {st.Label}",
                    _ctx.Model.Power >= st.RecommendedPower ? "Your Power meets this stage" : $"{Fmt.Number(st.RecommendedPower - _ctx.Model.Power)} Power short",
                    (st.IsBoss
                        ? (st.Label == "1-10" ? "Ends with the final boss wave. Clearing it unlocks Endless." : "Ends with a boss wave. Clearing it opens 1-6.")
                        : "Click to select, then DEPLOY (Space).")
                    + $" Par {Fmt.Clock((float)st.ParSeconds)}: the clear time at recommended Power. More Power clears faster."));
            }
            return row;
        }

        /// <summary>"BEST 8:42 · PAR 9:10", lime when the best beats par; just the par before the first win.</summary>
        private static Label TimeLine(StageView st)
        {
            string par = Fmt.Clock((float)st.ParSeconds);
            if (st.BestSeconds is double best)
            {
                Label l = Ui.Text($"BEST {Fmt.Clock((float)best)}  ·  PAR {par}", "stage-row__time");
                l.EnableInClassList("stage-row__time--under", best <= st.ParSeconds);
                return l;
            }
            return Ui.Text($"PAR {par}", "stage-row__time");
        }
    }
}
