using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>CAMPAIGN tab: sector tabs, stage list (pick which stage DEPLOY runs), Endless card.</summary>
    internal sealed class CampaignTabPresenter
    {
        private readonly ShellContext _ctx;
        private readonly VisualElement _sectorTabs;
        private readonly Label _sectorTitle;
        private readonly Label _sectorEnemy;
        private readonly VisualElement _stageList;
        private readonly Label _endlessText;
        private readonly Button _endlessButton;
        private readonly Action _startEndless;
        private string _viewSectorId;

        public CampaignTabPresenter(VisualElement page, ShellContext ctx, Action startEndless)
        {
            _ctx = ctx;
            _startEndless = startEndless;
            _sectorTabs = Ui.Q<VisualElement>(page, "sectorTabs");
            _sectorTitle = Ui.Q<Label>(page, "sectorTitle");
            _sectorEnemy = Ui.Q<Label>(page, "sectorEnemy");
            _stageList = Ui.Q<VisualElement>(page, "stageList");
            _endlessText = Ui.Q<Label>(page, "endlessText");
            _endlessButton = Ui.Q<Button>(page, "endlessButton");
            _endlessButton.clicked += () =>
            {
                if (_ctx.Model.IsEndlessUnlocked) _startEndless();
                else _ctx.NotEnough(_endlessButton, "progress: beat the Energy boss");
            };
        }

        public void Refresh()
        {
            IReadOnlyList<SectorView> sectors = _ctx.Model.GetCampaign();
            StageView selected = _ctx.Model.SelectedStage;
            if (_viewSectorId == null) _viewSectorId = selected?.SectorId ?? sectors[0].Id;

            var sig = new System.Text.StringBuilder(_viewSectorId).Append(selected?.Id).Append(_ctx.Model.IsEndlessUnlocked).Append(_ctx.Model.BestEndlessWave).Append('|').Append(_ctx.Model.PatrolStage?.Id);
            foreach (SectorView s in sectors)
                foreach (StageView st in s.Stages) sig.Append(st.Cleared ? 'c' : st.Unlocked ? 'u' : 'l');
            if (Equals(_stageList.userData, sig.ToString())) return;
            _stageList.userData = sig.ToString();

            _sectorTabs.Clear();
            SectorView shown = sectors[0];
            foreach (SectorView s in sectors)
            {
                if (s.Id == _viewSectorId) shown = s;
                string id = s.Id;
                Button tab = Ui.Btn(s.Name.Replace(" SECTOR", ""), () =>
                {
                    _viewSectorId = id;
                    Refresh();
                    UiTween.SlideIn(_stageList, 18f);
                }, "btn", "btn--sm", "sector-tab");
                tab.AddToClassList(s.Id == _viewSectorId ? "btn--hot" : s.Unlocked ? "btn--ghost" : "btn--off");
                if (!s.Unlocked) tab.Add(Ui.Icon("icon--lock", "icon--sm", "key--corner"));
                _sectorTabs.Add(tab);
            }

            _sectorTitle.text = shown.Unlocked ? shown.Name : $"{shown.Name} · LOCKED";
            _sectorEnemy.text = shown.EnemyName;

            _stageList.Clear();
            foreach (StageView st in shown.Stages) _stageList.Add(BuildStageRow(st));

            bool endless = _ctx.Model.IsEndlessUnlocked;
            _endlessText.text = endless ? $"Best wave: {_ctx.Model.BestEndlessWave}. Drives every 10 waves." : "Beat the Energy boss to unlock";
            _endlessButton.EnableInClassList("btn--off", !endless);
        }

        public void ShowSelectedSector()
        {
            _viewSectorId = _ctx.Model.SelectedStage?.SectorId;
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
                    st.IsBoss ? "Ends with the sector boss. Clearing it opens the next sector." : "Click to select, then DEPLOY (Space)."));
            }
            return row;
        }
    }
}
