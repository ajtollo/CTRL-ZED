using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Commander profile: the chip in the top bar, the Commander dialog (Figma 11: level and XP, rank,
    /// career stats, recent achievements) and the Achievements dialog (Figma 13: categories, claim,
    /// milestones). Both dialogs open over the live hub; Esc closes the top one.
    /// </summary>
    internal sealed class CommanderPresenter
    {
        private static readonly string[] ShipArt = { "ship--defender", "ship--enforcer", "ship--analyst", "ship--hacker" };
        private static readonly string[] GroupNames = { "CAMPAIGN", "SQUAD", "COMBAT", "ECONOMY", "SECRET" };

        private readonly IShellModel _model;
        private readonly ShellContext _ctx;
        private readonly Action<ShellSfx.Ui> _sfx;

        // chip
        private readonly VisualElement _chip, _chipAvatar, _chipArt, _chipXpFill;
        private readonly Label _chipName, _chipRank, _chipLevel, _chipBadge;

        // dialogs
        private readonly VisualElement _cmdHost, _cmdCard, _achHost, _achCard;
        private bool _editingName;
        private AchievementGroup? _group;
        private IVisualElementScheduledItem _ticker;

        public CommanderPresenter(VisualElement root, IShellModel model, ShellContext ctx, Action<ShellSfx.Ui> sfx)
        {
            _model = model;
            _ctx = ctx;
            _sfx = sfx;

            _chip = Ui.Q<VisualElement>(root, "commanderChip");
            _chipAvatar = Ui.Q<VisualElement>(root, "chipAvatar");
            _chipArt = Ui.Q<VisualElement>(root, "chipAvatarArt");
            _chipXpFill = Ui.Q<VisualElement>(root, "chipXp").Q(className: "bar__fill");
            _chipName = Ui.Q<Label>(root, "chipName");
            _chipRank = Ui.Q<Label>(root, "chipRank");
            _chipLevel = Ui.Q<Label>(root, "chipLevel");
            _chipBadge = Ui.Q<Label>(root, "chipBadge");
            _chip.RegisterCallback<ClickEvent>(_ => OpenCommander());
            _ctx.AttachTooltip(_chip, () => ("COMMANDER", "", "Your level, rank, career and achievements."));

            (_cmdHost, _cmdCard) = MakeDialog("cmd-modal", "COMMANDER", "ribbon--cyan");
            (_achHost, _achCard) = MakeDialog("ach-modal", "ACHIEVEMENTS", "ribbon--cyan");
            // With the other modals, just under Settings (which can open on top); tooltips and toasts stay above.
            VisualElement settings = Ui.Q<VisualElement>(root, "settings");
            VisualElement layer = settings.parent;
            int at = layer.IndexOf(settings);
            layer.Insert(at, _achHost);
            layer.Insert(at, _cmdHost);

            _model.LevelUp += level =>
            {
                _ctx.Toast($"LEVEL UP! Commander level {level}", good: true);
                _sfx?.Invoke(ShellSfx.Ui.Collect);
            };
            _model.AchievementUnlocked += name =>
            {
                _ctx.Toast($"Achievement unlocked: {name}", good: true);
                _sfx?.Invoke(ShellSfx.Ui.Popup);
            };
        }

        /// <summary>Set by the shell: the dialog opens only in the hub (not during a run or the results).</summary>
        public Func<bool> CanOpen = () => true;

        public bool IsOpen => Visible(_cmdHost) || Visible(_achHost);
        /// <summary>True while the player is typing a name (hotkeys and focus clearing must wait).</summary>
        public bool IsTyping => _editingName && Visible(_cmdHost);

        // ------------------------------------------------------------------ chip

        public void RefreshChip()
        {
            CommanderView c = _model.GetCommander();
            if (c == null) return;
            _chipName.text = c.Name;
            _chipRank.text = c.RankLabel;
            _chipLevel.text = $"LV {c.Level}";
            SetArt(_chipArt, c.AvatarClass);
            SetRank(_chipAvatar, c.RankIndex);
            _chipXpFill.style.width = Length.Percent(XpPercent(c));
            _chipBadge.text = c.AchievementsClaimable.ToString();
            Ui.Show(_chipBadge, c.AchievementsClaimable > 0);
        }

        // ------------------------------------------------------------------ open / close

        public void OpenCommander()
        {
            if (_model.ActiveSlot < 0 || !CanOpen()) return;
            _ctx.HideTooltip();
            _editingName = false;
            Ui.Show(_achHost, false);
            BuildCommander();
            if (!Visible(_cmdHost))
            {
                _sfx?.Invoke(ShellSfx.Ui.OpenMenu);
                UiTween.Fade(_cmdHost, true, 0.15f);
                UiTween.Pop(_cmdCard, 0f, 0.85f, 0.3f);
            }
            StartTicker();
        }

        private void OpenAchievements()
        {
            _sfx?.Invoke(ShellSfx.Ui.Click);
            _editingName = false;
            Ui.Show(_cmdHost, false);
            BuildAchievements();
            UiTween.Fade(_achHost, true, 0.15f);
            UiTween.Pop(_achCard, 0f, 0.9f, 0.25f);
            StartTicker();
        }

        /// <summary>Esc: the name field cancels first, then the top dialog closes. Returns false if nothing was open.</summary>
        public bool HandleEscape()
        {
            if (IsTyping)
            {
                _editingName = false;
                BuildCommander();
                return true;
            }
            if (!IsOpen) return false;
            CloseAll();
            return true;
        }

        public void CloseAll()
        {
            if (!IsOpen) return;
            _sfx?.Invoke(ShellSfx.Ui.CloseMenu);
            _editingName = false;
            Ui.Show(_cmdHost, false);
            Ui.Show(_achHost, false);
            _ticker?.Pause();
        }

        /// <summary>Kills and play time keep changing behind the dialog: refresh the numbers once a second.</summary>
        private void StartTicker()
        {
            if (_ticker == null) _ticker = _cmdHost.schedule.Execute(() =>
            {
                if (Visible(_cmdHost) && !_editingName) BuildCommander();
                else if (Visible(_achHost)) BuildAchievements();
            }).Every(1000);
            else _ticker.Resume();
        }

        // ------------------------------------------------------------------ Commander dialog

        private void BuildCommander()
        {
            CommanderView c = _model.GetCommander();
            if (c == null) return;
            VisualElement body = Body(_cmdCard);

            // hero: avatar, name, tags, XP
            VisualElement hero = Ui.El("well", "cmd-hero");
            VisualElement avatar = Ui.El("cmd-avatar", "cmd-avatar--big");
            SetRank(avatar, c.RankIndex);
            VisualElement art = Ui.El("cmd-avatar__art");
            SetArt(art, c.AvatarClass);
            avatar.Add(art);
            avatar.Add(Ui.Text($"LV {c.Level}", "cmd-level"));
            hero.Add(avatar);

            VisualElement id = Ui.El("cmd-hero__body");
            VisualElement nameRow = Ui.El("row");
            nameRow.style.alignItems = Align.Center;
            if (_editingName)
            {
                var field = new TextField { value = c.Name, maxLength = 16 };
                field.AddToClassList("cmd-name-field");
                field.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == UnityEngine.KeyCode.Return || e.keyCode == UnityEngine.KeyCode.KeypadEnter) SaveName(field.value);
                });
                nameRow.Add(field);
                nameRow.Add(Ui.Btn("SAVE", () => SaveName(field.value), "btn", "btn--go", "btn--sm"));
                field.schedule.Execute(() => field.Focus()).StartingIn(30);
            }
            else
            {
                nameRow.Add(Ui.Text(c.Name, "display", "cmd-name"));
                nameRow.Add(Ui.Btn("EDIT", () => { _editingName = true; _sfx?.Invoke(ShellSfx.Ui.Click); BuildCommander(); }, "btn", "btn--ghost", "btn--sm"));
            }
            id.Add(nameRow);

            VisualElement tags = Ui.El("cmd-tags");
            tags.Add(Ui.Text(c.RankLabel, "pill", "rank-pill"));
            tags.Add(Ui.Text($"SLOT {c.Slot}", "pill"));
            tags.Add(Ui.Text($"OFFLINE CAP {c.OfflineCapHours:0}H", "pill", "pill--muted"));
            id.Add(tags);

            VisualElement xpHead = Ui.El("cmd-xp-head");
            xpHead.Add(Ui.Text("XP", "caption"));
            xpHead.Add(Ui.Text(c.IsMaxLevel ? "MAX LEVEL" : $"{Fmt.Number(c.XpIntoLevel)} / {Fmt.Number(c.XpForNext)}", "caption"));
            id.Add(xpHead);
            VisualElement xp = Ui.Bar("bar__fill--cyan");
            xp.AddToClassList("cmd-xp");
            xp.Q(className: "bar__fill").style.width = Length.Percent(XpPercent(c));
            id.Add(xp);
            id.Add(Ui.Text(c.IsMaxLevel
                ? "Top rank reached. Thanks for defending the OS, Commander."
                : $"{Fmt.Number(c.XpForNext - c.XpIntoLevel)} XP to LV {c.Level + 1} (+{Fmt.Number(c.CoinsForNextLevel)} coins) · earn XP by clearing stages, beating par and destroying viruses",
                "modal__sub"));
            hero.Add(id);
            body.Add(hero);

            // career
            VisualElement career = Section(body, "CAREER", c.SinceUtc is DateTime since ? $"since {since.ToLocalTime():MMM yyyy}" : "");
            VisualElement grid = Ui.El("cmd-grid");
            Stat(grid, Fmt.Number(c.Power), "TOTAL POWER");
            Stat(grid, c.FurthestStage, "FURTHEST STAGE");
            Stat(grid, $"{c.StagesCleared} / {c.StageCount}", "STAGES CLEARED");
            Stat(grid, $"{c.Ships} / {c.ShipsTotal}", "SHIPS");
            Stat(grid, c.BestEndlessWave > 0 ? $"WAVE {c.BestEndlessWave}" : "—", "BEST ENDLESS");
            Stat(grid, Duration(c.TimePlayed), "TIME PLAYED");
            Stat(grid, Fmt.Number(c.TotalKills), "VIRUSES DESTROYED");
            Stat(grid, Fmt.Number(c.BossKills), "BOSSES DEFEATED");
            Stat(grid, Fmt.Number(c.LifetimeCoins), "COINS EARNED");
            career.Add(grid);

            // recent achievements: ready to claim first, then the closest to done
            VisualElement ach = Section(body, "ACHIEVEMENTS", $"{c.AchievementsUnlocked} / {c.AchievementsTotal} unlocked");
            var all = new List<AchievementView>(_model.GetAchievements());
            all.RemoveAll(a => a.Hidden || a.Claimed);
            all.Sort((a, b) =>
            {
                if (a.Claimable != b.Claimable) return a.Claimable ? -1 : 1;
                return (b.Progress / (double)b.Target).CompareTo(a.Progress / (double)a.Target);
            });
            for (int i = 0; i < Math.Min(3, all.Count); i++) ach.Add(Row(all[i], BuildCommander));
            if (all.Count == 0) ach.Add(Ui.Text("Every achievement here is claimed. More arrive with new features.", "modal__sub"));

            // actions
            VisualElement actions = Ui.El("cmd-actions");
            Button open = Ui.Btn(c.AchievementsClaimable > 0 ? $"ACHIEVEMENTS · {c.AchievementsClaimable}" : "ACHIEVEMENTS", OpenAchievements, "btn", "btn--dark");
            actions.Add(open);
            Button close = Ui.Btn("CLOSE", CloseAll, "btn", "btn--go");
            close.Add(Ui.Text("ESC", "key", "key--corner"));
            actions.Add(close);
            body.Add(actions);
            Ui.FixBadgedButtons(actions);
        }

        private void SaveName(string name)
        {
            if (!_model.SetCommanderName(name))
            {
                _ctx.Toast("Enter a name first.");
                return;
            }
            _sfx?.Invoke(ShellSfx.Ui.Purchase);
            _editingName = false;
            BuildCommander();
            RefreshChip();
        }

        // ------------------------------------------------------------------ Achievements dialog

        private void BuildAchievements()
        {
            CommanderView c = _model.GetCommander();
            if (c == null) return;
            VisualElement body = Body(_achCard);
            IReadOnlyList<AchievementView> all = _model.GetAchievements();

            // summary: count, milestone bar, claim all
            VisualElement summary = Ui.El("well", "ach-summary");
            VisualElement count = Ui.El();
            count.Add(Ui.Text($"{c.AchievementsUnlocked} / {c.AchievementsTotal}", "display", "ach-summary__count"));
            count.Add(Ui.Text("UNLOCKED", "caption"));
            summary.Add(count);
            VisualElement mid = Ui.El("ach-summary__body");
            VisualElement bar = Ui.Bar("bar__fill--amber");
            int prevMilestone = Math.Max(0, c.NextMilestoneAt - 4);
            double into = c.NextMilestoneAt > prevMilestone ? (c.AchievementsUnlocked - prevMilestone) / (double)(c.NextMilestoneAt - prevMilestone) : 1;
            bar.Q(className: "bar__fill").style.width = Length.Percent((float)(Math.Clamp(into, 0, 1) * 100));
            mid.Add(bar);
            string ready = c.AchievementsClaimable > 0 ? $" · {c.AchievementsClaimable} reward{(c.AchievementsClaimable == 1 ? "" : "s")} ready to claim" : "";
            mid.Add(Ui.Text(c.AchievementsUnlocked >= c.AchievementsTotal
                ? "Every achievement unlocked." + ready
                : $"Next milestone at {c.NextMilestoneAt}: +{c.MilestoneDrives} Drives (paid automatically){ready}", "modal__sub"));
            summary.Add(mid);
            Button claimAll = Ui.Btn(c.AchievementsClaimable > 0 ? $"CLAIM ALL {c.AchievementsClaimable}" : "CLAIM ALL", () =>
            {
                if (_model.ClaimAllAchievements() > 0) _sfx?.Invoke(ShellSfx.Ui.Collect);
                BuildAchievements();
                RefreshChip();
            }, "btn", "btn--go", "btn--sm");
            claimAll.SetEnabled(c.AchievementsClaimable > 0);
            summary.Add(claimAll);
            body.Add(summary);

            // category tabs with counts
            VisualElement tabs = Ui.El("ach-tabs");
            tabs.Add(Tab($"ALL {all.Count}", null));
            for (int g = 0; g < GroupNames.Length; g++)
            {
                int n = 0;
                foreach (AchievementView a in all) if ((int)a.Group == g) n++;
                tabs.Add(Tab($"{GroupNames[g]} {n}", (AchievementGroup)g));
            }
            body.Add(tabs);

            // grid: claimable, then in progress, then claimed; hidden secrets last
            var list = new List<AchievementView>(all);
            list.RemoveAll(a => _group.HasValue && a.Group != _group.Value);
            list.Sort((a, b) => Order(a).CompareTo(Order(b)));
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("ach-scroll");
            VisualElement grid = Ui.El("ach-grid");
            foreach (AchievementView a in list) grid.Add(Row(a, BuildAchievements));
            scroll.Add(grid);
            body.Add(scroll);

            VisualElement actions = Ui.El("cmd-actions");
            actions.Add(Ui.Btn("‹  BACK", OpenCommander, "btn", "btn--dark"));
            Button close = Ui.Btn("CLOSE", CloseAll, "btn", "btn--go");
            close.Add(Ui.Text("ESC", "key", "key--corner"));
            actions.Add(close);
            body.Add(actions);
            Ui.FixBadgedButtons(actions);
        }

        private static int Order(AchievementView a) =>
            a.Claimable ? 0 : !a.Unlocked && !a.Hidden ? 1 : a.Claimed ? 2 : 3;

        private Button Tab(string text, AchievementGroup? group)
        {
            Button b = Ui.Btn(text, () =>
            {
                _group = group;
                _sfx?.Invoke(ShellSfx.Ui.Tab);
                BuildAchievements();
            }, "btn", "ach-tab");
            b.EnableInClassList("ach-tab--active", _group == group);
            return b;
        }

        // ------------------------------------------------------------------ shared pieces

        private VisualElement Row(AchievementView a, Action rebuild)
        {
            VisualElement row = Ui.El("card", "ach-row");
            row.EnableInClassList("ach-row--done", a.Unlocked);
            row.EnableInClassList("ach-row--hidden", a.Hidden);

            VisualElement medal = Ui.El("ach-medal");
            medal.EnableInClassList("ach-medal--done", a.Unlocked);
            medal.Add(a.Hidden ? Ui.Text("?", "display") : Ui.Icon("icon--trophy", "icon--sm"));
            row.Add(medal);

            VisualElement text = Ui.El("ach-row__body");
            text.Add(Ui.Text(a.Name, "display", "ach-row__name"));
            text.Add(Ui.Text(a.Description, "ach-row__desc"));
            if (!a.Unlocked && !a.Hidden && a.Target > 1)
            {
                VisualElement progress = Ui.El("ach-row__progress");
                VisualElement bar = Ui.Bar("bar__fill--cyan");
                bar.Q(className: "bar__fill").style.width = Length.Percent((float)(100.0 * a.Progress / a.Target));
                progress.Add(bar);
                progress.Add(Ui.Text($"{Short(a.Progress)} / {Short(a.Target)}", "ach-row__count"));
                text.Add(progress);
            }
            row.Add(text);

            VisualElement reward = Ui.El("ach-row__reward");
            if (a.Claimable)
            {
                Button claim = Ui.Btn($"CLAIM +{a.Drives}", () =>
                {
                    if (_model.ClaimAchievement(a.Id)) _sfx?.Invoke(ShellSfx.Ui.Collect);
                    rebuild();
                    RefreshChip();
                }, "btn", "btn--claim");
                claim.Add(Ui.Icon("icon--drive", "icon--sm"));
                reward.Add(claim);
                Ui.FixBadgedButtons(reward);
            }
            else if (a.Claimed) reward.Add(Ui.Text("CLAIMED", "pill", "pill--lime"));
            else if (a.Hidden) reward.Add(Ui.Text("HIDDEN", "pill", "pill--muted"));
            else
            {
                VisualElement pill = Ui.El("pill", "row");
                pill.style.alignItems = Align.Center;
                pill.Add(Ui.Icon("icon--drive", "icon--sm"));
                pill.Add(Ui.Text($"+{a.Drives}"));
                reward.Add(pill);
            }
            row.Add(reward);
            _ctx.AttachTooltip(row, () => (a.Name, a.Hidden ? "" : $"+{a.Drives} Drives · +{a.Xp} XP",
                a.Hidden ? "Keep playing to find out." : a.Unlocked ? (a.Claimed ? "Claimed." : "Unlocked. Claim the reward.") : a.Description));
            return row;
        }

        private static VisualElement Section(VisualElement parent, string title, string note)
        {
            VisualElement s = Ui.El("well", "cmd-section");
            VisualElement head = Ui.El("cmd-section__head");
            head.Add(Ui.Text(title, "display", "cmd-section__title"));
            head.Add(Ui.Text(note, "caption"));
            s.Add(head);
            parent.Add(s);
            return s;
        }

        private static void Stat(VisualElement grid, string value, string label)
        {
            VisualElement s = Ui.El("card", "cmd-stat");
            s.Add(Ui.Text(value, "display", "cmd-stat__value"));
            s.Add(Ui.Text(label, "caption"));
            grid.Add(s);
        }

        private static (VisualElement host, VisualElement card) MakeDialog(string cardClass, string title, string ribbon)
        {
            VisualElement host = Ui.El("modal-host", "hidden");
            VisualElement dim = Ui.El("modal-dim");
            VisualElement card = Ui.El("panel", "modal", cardClass);
            card.Add(Ui.Text(title, "display", "ribbon", ribbon));
            card.Add(Ui.El("cmd-body"));
            dim.Add(card);
            host.Add(dim);
            return (host, card);
        }

        private static VisualElement Body(VisualElement card)
        {
            VisualElement body = card.Q(className: "cmd-body");
            body.Clear();
            return body;
        }

        private static bool Visible(VisualElement e) => !e.ClassListContains("hidden");

        private static void SetArt(VisualElement art, ShipClass ship)
        {
            foreach (string c in ShipArt) art.RemoveFromClassList(c);
            int i = (int)ship;
            if (i >= 0 && i < ShipArt.Length) art.AddToClassList(ShipArt[i]);
        }

        private static void SetRank(VisualElement avatar, int rank)
        {
            for (int i = 0; i <= 5; i++) avatar.EnableInClassList($"rank--{i}", i == rank);
        }

        private static float XpPercent(CommanderView c) =>
            c.IsMaxLevel || c.XpForNext <= 0 ? 100f : (float)(100.0 * c.XpIntoLevel / c.XpForNext);

        private static string Duration(TimeSpan t) =>
            t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{t.Minutes}m {t.Seconds:00}s";

        private static string Short(long v) =>
            v >= 1_000_000 ? $"{v / 1_000_000.0:0.#}M" : v >= 10_000 ? $"{v / 1000.0:0.#}k" : Fmt.Number(v);
    }
}
