# CTRL-ZED: Handoff for working solo (logic + UI)

Written 2026-12-18 so you can keep building on your own until the next AI session.
Read this first, then use the two detailed guides it points to.

| Document | Use it for |
|---|---|
| **HANDOFF.md** (this file) | Where things stand, how a feature flows from logic to screen, recipes, what's next |
| `ARCHITECTURE_GUIDE.md` | The full code map and the 5 architecture rules |
| `Assets/UI/IdleShell/UI_GUIDE.md` | Every UI recipe: colours, fonts, icons, layout, buttons, tabs, pop-ups, scrollbars |
| `IMPLEMENTATION_PLAN.md` | What each phase built, the decisions log (D1–D10), open items |
| `GAME_DESIGN.md` | The design rules the logic follows |
| Figma `CTRL-ZED Redesign`, page **Redesign v2 · Idle (GDD)** | The look. Frames 01–13 are the screens; 12–12e are the new Settings |

---

## 1. Where things stand

**Project folder:** `C:\Users\ajriz\OneDrive\Desktop\Game-ui-shell` (a git worktree).
**Branch:** `feature/idle-ui-shell`, pushed, last commit `2f69df4`.
**The game:** one scene, `Assets/Scenes/IdleShell/IdleShell.unity`. Start → Hub (Upgrades / Squad / OS / Campaign) → Run → Results → Hub, all in UI Toolkit.

| Area | State |
|---|---|
| Hub, upgrades, squad + orders, OS + perks, campaign 1-1…1-10, patrol, offline earnings | Done, on the real save |
| Battle (5 waves per stage, speed-run timer vs par, Endless after 1-10) | Done |
| Onboarding tour + first-visit tips per tab | Done |
| Commander profile (level, rank, XP ring, career) + Achievements (32) | Done, matches Figma 11 and 13 |
| Scrollbars, Figma font sizes | Done |
| **Settings** | Sound and Display pages built and wired (Figma 12, 12b). Gameplay, Controls and Account to go (§7.1) |

The Logic session's Settings commits `659f5c0` and `8fd660e` are merged into `feature/idle-ui-shell`.

---

## 2. Everyday workflow

1. Open `Game-ui-shell` in Unity, open `IdleShell.unity`, press Play.
2. **Real save or stand-in data:** menu **CTRL-ZED ▸ Idle Shell ▸ Use Real Game Model** or **Use Stand-in Model**. The stand-in (stub) needs no save, which makes it handy for testing a screen quickly.
3. **Run the logic tests:** Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All. They should all be green before you commit a logic change.
4. **Commit only your own files.** Unity keeps touching these; never commit them:
   - `Packages/manifest.json`, `Packages/packages-lock.json`
   - anything in `ProjectSettings/`
   - `Assets/Resources/DOTweenSettings.asset`
   - `Assets/Art/MinimapTexture.renderTexture`
   - the TMP `LiberationSans SDF.asset`

   Use `git add <path>` file by file, not `git add .`.
5. Commit messages: plain, no AI attribution lines.

---

## 3. How a feature flows (logic → screen)

```
CtrlZed.Logic (pure C#, tested)        Assets/Core/Logic/...
   Profile state + catalogs + rules     e.g. Profile.TryUnlockPerk, PerkCatalog
          │
          ▼
IShellModel (the only door the UI uses) Assets/UI/IdleShell/Model/IShellModel.cs
   + view types in ShellTypes.cs
          │  implemented twice:
          ├─ GameShellModel  (real save)    Assets/UI/IdleShellGame/GameShellModel.cs
          └─ StubShellModel  (stand-in)     Assets/UI/IdleShell/Model/StubShellModel.cs
          │
          ▼
Presenter (one per screen/tab)          Assets/UI/IdleShell/Views/*Presenter.cs
   finds elements by name, fills text, wires buttons
          │
          ▼
UXML (layout) + USS (look)              Layouts/*.uxml, Styles/Shell.uss, Tokens.uss
```

The rules that keep this working:
- **Numbers and rules go in `CtrlZed.Logic`**, never in a presenter. Logic must not use `UnityEngine`.
- **Presenters never touch `Profile` or `ProfileService`.** They only call `IShellModel`.
- **Anything you add to `IShellModel` must be added to both models,** or it won't compile.
- **`Profile` raises `Changed`; the shell refreshes on it** (ShellController → `MarkDirty`). Fire it whenever state changes and the screens update themselves.

---

## 4. Recipes: assets

| I want to… | Do this |
|---|---|
| Replace a ship's art | Overwrite the PNG in `Assets/Art/Characters/` (e.g. `Defender_ShipUp.png`), keeping the name. The `.ship--defender` class in `Shell.uss` points at it. |
| Replace an enemy | Same, for `Assets/Art/Characters/*_Small.png` (`.enemy--spyware` etc.). If the art has big transparent edges, adjust the `background-size` zoom in the "Enemy art" block of `Shell.uss`. |
| Change the arena background | `Assets/Resources/ArenaArt/ArenaBG.png` |
| Change or add an icon | `Assets/Art/Icons/`, then the matching `.icon--name { background-image: … }` line in `Shell.uss` (UI_GUIDE §3.4). |
| Change music | Select the IdleShell object, **ShellMusic** component: title, hub, battle, boss, stage clear, run failed. Volumes are there too. |
| Change a sound | Same object, **ShellSfx** component: one slot per sound (click, tab, deploy, purchase…). |
| Change colours | `Styles/Tokens.uss` changes them everywhere (UI_GUIDE §3.1). |
| Change fonts | `Fonts/` + the `.shell-root` and `.display` rules (UI_GUIDE §3.3). Figma: Lilita One for headings, Baloo 2 Bold/ExtraBold for body. |

Sizes: the UI is laid out at **1600 × 900**, the same as the Figma frames, so a Figma size in px is the same number in USS.

---

## 5. Recipes: UI

`UI_GUIDE.md` covers these step by step. Quick map:

| I want to… | UI_GUIDE section |
|---|---|
| Change a colour, size, spacing | 3.1, 3.2 |
| Hover/pressed states, transitions | 3.5, 3.6 |
| Scrollbar look, wheel speed | 3.7 |
| Fixed text, move/hide/add elements | 4.1–4.4 |
| Make a button do something | 6.1 |
| Show a live number | 6.2 |
| Build a list from code | 6.4 |
| Animate (DOTween helpers in `UiTween`) | 6.5 |
| Add a hotkey | 6.6 |
| New section, pop-up or tab | 7.1–7.3 |
| Something broke | 8 |

Gotchas worth remembering:
- **Unity's Labels have default margin and padding.** If text sits too low or a box is taller than in Figma, set `margin: 0; padding: 0;` on that label's class.
- **Anything in a column can be squeezed.** If a bar or header shrinks, give it `flex-shrink: 0;` (that's what fixed the top bar).
- **A Button with child elements loses its text size.** Call `Ui.FixBadgedButtons(container)` after adding key badges or icons to buttons (see `CommanderPresenter`).
- **The Commander and Achievements dialogs are built in C#** (`Views/CommanderPresenter.cs`), not UXML. Their styles live in the **COMMANDER PROFILE** block at the end of `Shell.uss`.

---

## 6. Recipes: logic

All under `Assets/Core/Logic/`. After any change: run the EditMode tests, then play once.

| I want to… | Where | Notes |
|---|---|---|
| Tune battle difficulty | `Combat/BattleBalance.cs` | `ShipBaseDamage`, `ShipBaseFireInterval`, `EnemyBaseHp`, `BossHpMultiplier`, `EnemyBaseAtk`… One place for all battle numbers. |
| Tune wave count / composition / par times | `Campaign/StagePlan.cs` (StagePlanner) | 5 waves per stage today; wave 1 and 2 are softened. Par: `WaveParSeconds = 35`, `BossWaveParSeconds = 45` per wave. |
| Change a stage's recommended Power, or the boss stages | `Campaign/CampaignCatalog.cs` | `RecommendedPower(n)`, `BossStageNumbers = { 5, 10 }`. |
| Tune upgrade costs / stat growth | `Economy/UpgradeTable.cs`, `GrowthCurve.cs`, `Meta/GameCatalog.cs` (`CreateDefault`) | Power formula: `Economy/PowerCalculator.cs`. |
| Tune offline earnings | `Idle/OfflineEarningsConfig.cs` | The 25% share is a first guess. |
| Tune Endless | `Campaign/EndlessPlanner.cs`, `Idle/EndlessScaling*.cs`, `Idle/EndlessMilestones.cs` | |
| Add a perk | `Meta/PerkCatalog.cs` → `CreateDefault()` | One line: `new PerkDef(id, NAME, description, sector, cost, PerkEffectKind…, value)`. The OS tab lists it automatically. A new **effect kind** also needs code where effects are applied (search `PerkEffectKind`). |
| Add an achievement | `Meta/AchievementCatalog.cs` → `CreateDefault()` | `new AchievementDef(id, NAME, description, category, target, drives, xp, p => progress)`. The lambda reads the `Profile`; the dialog picks it up automatically. |
| Change levels, ranks, XP rewards | `Meta/Commander.cs`, `Meta/ProfileCommander.cs` | |

### Adding new saved state (e.g. a new resource)

1. Add the field to `Save/SaveDataV2.cs`.
2. Give it a safe default in `Validate` (`SaveDataV2Extensions.cs`) so old saves still load.
3. Read and write it through methods on `Profile` (`Meta/Profile.cs`), and raise `Changed` (or `ImportantChanged` if it must be saved right away).
4. Write a test in `Assets/Tests/EditMode/` next to the matching folder.

### Adding something the screen shows (end to end)

Example: show "total ships lost" on the Commander dialog.

1. **Logic:** track it in `Profile` (and the save, as above) and add a test.
2. **View type:** add `public long ShipsLost;` to `CommanderView` in `Model/ShellTypes.cs`.
3. **Real model:** fill it in `GameShellModel.GetCommander()`.
4. **Stub:** give it a value in `StubShellModel.GetCommander()`.
5. **Presenter:** in `CommanderPresenter.BuildCommander()`, add `Stat(grid, Fmt.Number(c.ShipsLost), "SHIPS LOST");`.
6. Play with both models (§2) to check.

---

## 7. Next up (in order)

### 7.1 Settings: Sound and Display done, Gameplay / Controls / Account to go
The Logic session's Settings logic is merged (merge commit `9720e8a`).

**Built (Figma 12 and 12b):**
- `Settings/SettingsStore.cs` loads and saves `settings.json` in `Application.persistentDataPath`.
  - It applies the settings at start and on every change: fullscreen and resolution (built game only), vSync, frame cap, music and SFX gain, mute in background, UI scale, brightness and screen shake.
  - In the Editor the UI scale is set back on exit, so the PanelSettings asset doesn't change.
- `Views/SettingsPresenter.cs` builds the pop-up: the category rail, the auto-saved box, the pages, and SAVE & QUIT / QUIT GAME / RESUME.
  - Controls: toggle, slider, segmented buttons, dropdown.
  - A resolution change shows KEEP / REVERT and reverts on its own after 10 s.
- `IShellModel.LastSavedUtc` feeds "Saved N min ago".
- `UiTween.ScreenShake` is the battle shake that the Screen shake option turns off. `UiTween.Shake` (can't-afford feedback) always plays.
- The title screen now sits under the overlay layer, so Settings opened from the title is visible.

**To add a page:** add an entry to `Pages` in SettingsPresenter, a `BuildX()` method made of `Row(label, sub, control)` calls, and a branch in `Show`.

**Still to build:**
- Gameplay (12c): start speed, confirm retreat, auto-deploy, damage numbers, skill labels, low OS HP warning, tutorial hints.
- Controls (12d): rebinding with `KeyBindings`. ShellController still uses fixed keys.
- Account (12e): export/import with `SaveTransfer` (needs an `ISaveSerializer` built on JsonUtility), rename, switch slot, and delete behind a "type DELETE" confirm.
- A version label and a "Report a bug" button.

Dropped by agreement: voice volume, language, cloud sync.

### 7.2 Balance pass
Coins per run halved when stages went to 5 waves. Offline share, XP and Endless pacing are first guesses. Play a fresh save to 1-10 and note where it drags or spikes. The knobs are the files in §6.

### 7.3 Features with no design yet
Pilots, a 5th squad slot, attachments, ascension and the Hangar tab are in the Figma hub frames but not in `GAME_DESIGN.md`. Skill upgrades, leader mode and save slot names show on screen as placeholders. Write the design (§8) before building any of them: they touch the battle and the economy.

### 7.4 Small visual gaps
- The Commander avatar shows the leader ship; there's no pilot portrait art yet.
- Ribbons are rectangles; Figma's are slanted.

---

## 8. Writing a UI or logic flow (template)

Write this before you build a feature; it makes it easy to hand to the next session too. Put it in `IMPLEMENTATION_PLAN.md` as a new phase, or in its own file under `Docs/`.

```markdown
## Feature: <name>

**Goal:** one sentence: what the player gets.

**Rules (logic):**
- State saved: <fields, defaults>
- Formulas / numbers: <e.g. cost = 100 × 1.15^level>
- Events: <what changes trigger Changed / a toast / a sound>

**Screens (UI):** Figma frame <id/name>
- Entry: <where the player opens it: tab, button, hotkey>
- Shows: <each value and where it comes from>
- Actions: <button → what happens → what the screen shows after>
- Empty / locked / error states: <text for each>

**Flow:**
1. Player <does X>
2. Model calls <Profile.Y> → <result>
3. Screen shows <Z>; on failure shows <message>

**Model additions (IShellModel):** <members + view types>

**Tests:** <the cases that prove the rules>

**Done when:** <checklist the next session can verify>
```

---

## 9. If something breaks

- **Compile error after an interface change:** the stub or the real model is missing the new member (§3).
- **The screen doesn't update:** the logic didn't raise `Profile.Changed`, or the presenter doesn't refresh on it.
- **Old save fails to load:** a new save field has no default in `Validate`.
- **Layout looks squashed or text is misplaced:** see the gotchas in §5, and UI_GUIDE §8.
- **Undo a bad change:** `git restore <file>` reverts one file to the last commit; `git log` shows history.
