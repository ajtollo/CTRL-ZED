# CTRL-ZED Architecture Guide

How the game is put together after the Phase 6 cleanup (2026-12-17). The game is one scene, the **Idle Shell**, built with UI Toolkit, running on a pure C# logic library.

---

## The one scene

```
Assets/Scenes/IdleShell/IdleShell.unity   (the only scene in the build)
 └─ IdleShell GameObject
     ├─ UIDocument              Shell.uxml + Shell.uss, IdleShellPanelSettings
     ├─ ShellController         screen flow, input, presenters
     ├─ GameShellModelProvider  feeds the shell the real game (GameShellModel)
     ├─ ShellMusic              music per screen, fades, run-end jingles
     └─ ShellSfx                UI and combat sounds
ProfileService (created on first use, DontDestroyOnLoad)   saves and the loaded Profile
```

Flow, all inside one persistent frame: **Start (save slots) → Hub (Upgrades / Squad / OS / Campaign) → Run → Results → Hub.** Dialogs (Commander, Achievements, Settings, Welcome Back) open over the hub.

---

## Code layout

```
Assets/
├─ Core/Logic/                 CtrlZed.Logic.asmdef: pure C#, no UnityEngine, unit tested
│   ├─ Economy    GrowthCurve, UpgradeTable, Wallet, PowerCalculator, Stat, ClassUpgradeLevels
│   ├─ Campaign   CampaignCatalog, CampaignRules, StagePlanner / StagePlan / WavePlan, EndlessPlanner
│   ├─ Combat     BattleBalance, ShipTactics, EnemyTactics, ClickBoost, BreachTimer, Formation, SkillStatus
│   ├─ Idle       OfflineEarningsCalculator, EndlessScaling, EndlessMilestones
│   ├─ Meta       GameCatalog, PerkCatalog, Profile (+ ProfileCommander), Commander, AchievementCatalog
│   ├─ Run        RunEarnings
│   └─ Save       SaveDataV2, SaveDataV2Extensions, SaveMigration
│
├─ Features/Profile/ProfileService.cs   Unity side of saves: slots 1–3 (+ dev slot 0), auto-save, backup file
│
├─ UI/IdleShell/               CtrlZed.UI.IdleShell.asmdef (references CtrlZed.Logic only)
│   ├─ ShellController.cs      entry point; builds the presenters below
│   ├─ Model/                  IShellModel (everything the UI reads and calls), ShellTypes (view structs),
│   │                          StubShellModel + StubCatalog (stand-in data), StubRunSimulation (the battle
│   │                          and the hub patrol), IRunSimHost
│   ├─ Views/                  one presenter per screen or tab: StartScreen, UpgradesTab, SquadTab, OsTab,
│   │                          CampaignTab, RunPanel, ArenaView, Commander, OrdersUi, UpgradeRow, ShellContext
│   ├─ Util/                   Fmt (number formatting), Ui (element helpers), UiTween
│   ├─ Layouts/, Styles/, Fonts/   Shell.uxml, Shell.uss, Lilita One + Baloo 2
│   └─ Editor/                 IdleShellSceneBuilder (menu: CTRL-ZED ▸ Idle Shell ▸ Create Scene)
│
├─ UI/IdleShellGame/           Assembly-CSharp: the bridge to the real game
│   ├─ GameShellModel.cs       IShellModel on top of ProfileService / Profile
│   └─ GameShellModelProvider.cs   puts it on the shell (untick useGameModel to run on the stub)
│
├─ Tests/EditMode/             NUnit tests for CtrlZed.Logic
├─ Art/                        sprites, icons, SFX and music
├─ Resources/ArenaArt/         arena background, ship and enemy sprites
└─ Plugins/Demigiant/          DOTween
```

---

## Rules

1. **Rules and numbers live in `CtrlZed.Logic`.** Formulas, costs, rewards, battle balance and saves are pure C#, so they can be unit-tested without Unity. Nothing in it may reference `UnityEngine`.
2. **The UI talks to the game only through `IShellModel`.** Presenters never touch `Profile` or `ProfileService`. `GameShellModel` is the one adapter; `StubShellModel` lets the shell run with no save.
3. **`Profile` owns the player's state** (coins, Drives, classes, upgrades, OS, perks, campaign, commander, achievements). It raises `Changed` (save soon), `ImportantChanged` (save now) and its own events (LevelUp, AchievementUnlocked). `ProfileService` listens and writes the save.
4. **MonoBehaviours only for things that live in the scene:** ShellController, the model provider, music and SFX, ProfileService.
5. **One way to reach services:** `ProfileService.Instance`. There is no DI container or service locator any more.

---

## Saves

- `SaveDataV2` as JSON, one file per slot (`profile_slotN.json` in `Application.persistentDataPath`), written through a temp file with a `.bak` backup. Older saves are migrated by `SaveMigration`; `Validate` repairs missing or bad fields.
- Auto-save: 5 s after a `Changed` (several changes share one save), at the next frame after `ImportantChanged`, and on pause and quit.

---

## Adding a feature

1. Add the rules and state to `CtrlZed.Logic` (usually `Profile` plus a catalog) and write tests.
2. Add what the UI needs to `IShellModel` and `ShellTypes`; implement it in `GameShellModel` and give `StubShellModel` a stand-in.
3. Build the screen as a presenter in `UI/IdleShell/Views`, with styles in `Shell.uss`.
