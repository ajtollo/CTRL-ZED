# Idle Shell (UI Toolkit)

The redesigned CTRL-ZED UI from the Figma file "CTRL-ZED Redesign", page "Redesign v2 · Idle (GDD)". It is one persistent frame: top bar, arena, campaign strip and a side panel with tabs.

**Changing the UI yourself:** see [UI_GUIDE.md](UI_GUIDE.md), a step-by-step guide to editing layouts, styles, fonts, icons and buttons by hand.

## Try it

1. In Unity, choose **CTRL-ZED ▸ Idle Shell ▸ Create Scene**. This creates `Assets/Scenes/IdleShell/IdleShell.unity` and `IdleShellPanelSettings.asset`. No existing scene is changed.
2. Press Play. The scene runs on the **real game** by default (see "Real game or stand-in" below): slots are the game's save slots 1–3, and an empty slot starts a new game (300 coins) with the tour.
3. **CTRL-ZED ▸ Idle Shell ▸ Use Stand-in Model** switches to the stand-in instead. There, slot 1 is a mid-game sample save and slots 2 and 3 start a new game. **Reset Stub Saves** clears the stand-in's slots.

## Real game or stand-in

`ShellController.modelProvider` points at `GameShellModelProvider` (in `Assets/UI/IdleShellGame/`, compiled with the game's scripts):

- **Use Real Game Model** (`useGameModel` on): `GameShellModel`. Saves, coins, Drives, upgrades, OS, perks, squad, orders, campaign, best times, offline earnings and onboarding flags all come from `ProfileService` / `Profile`. Shell slot 0–2 = game slot 1–3 (`profile_slot{n}.json`).
- **Use Stand-in Model** (`useGameModel` off): `StubShellModel`, with its own PlayerPrefs saves. Use it to try UI changes without touching real saves.
- Battles run inside the shell on both models (`StubRunSimulation`, reading stats, orders and perks through `IRunSimHost`). With the real model a finished run is paid out by `Profile.ApplyRun` (coins, first-clear Drives, best time, next stage). The old Gameplay scene isn't used.
- Not in the game save yet, so kept elsewhere or empty on the real model: the patrol stage choice (PlayerPrefs per slot, default the furthest clear), skill upgrades, Endless.

## Onboarding

- **First game: a guided tour** of the hub (6 tips): the battlefield and patrol, UPGRADES, buy ATTACK, Squad Power, recommended Power, then DEPLOY. Only the highlighted thing can be clicked. If the save can't afford ATTACK, that tip just moves on.
- **First visit to each tab** (Squad, OS, Campaign) shows that tab's own 2 tips. They're saved per slot (`IShellModel.IsIntroSeen` / `MarkIntroSeen`; the game save keeps them in `introsSeen`).
- **Skip tips** ends the tour and turns off every tab intro.
- The tips are lists of `CoachStep` in `ShellController.StartTour` and `MaybeStartTabIntro`. Edit the texts there. A step's `Target` is the element to highlight; `Advance` says what moves it on (NEXT, a purchase, or DEPLOY).

## Run screen

- **Speed-run timer** at the top of the arena: game-time clock with tenths, with the stage's best and par underneath. Lime while on record pace (under best, or under par with no best yet), amber once past best but under par, red past par.
- **Active perks** show as badges under the stage/breach labels (coins, slow breach, or the enemy's picture for a bane). Hover for the name and effect.

The scene is not in Build Settings. Add it there when it should replace the old menus.

## Patrol (idle battle in the hub)

While you're in the hub, the squad patrols a cleared stage. The arena runs a real, looping battle on that stage.

- The patrol stage defaults to your furthest cleared stage. It moves forward automatically when you first clear a new one.
- In the Campaign tab, PATROL on any cleared stage switches the patrol there. The patrolled node on the strip has a cyan ring.
- Idle and offline coins scale with the patrol stage. Coins accrue at that fixed rate and are paid out on patrol kills, so online and offline earnings match.
- If the patrol is overrun (its OS falls), it just restarts on the same stage. Nothing is lost.
- Deploying pauses the patrol. It resumes when you return to the hub.

## Campaign, best times and squad orders

- **One campaign of 10 stages**, 1-1 to 1-10. Bosses are at 1-5 and 1-10, and clearing 1-10 unlocks Endless. The Campaign tab and the bottom track show it as one list. Internally `CampaignCatalog` splits it in two halves, `sector1a` and `sector1b`, because `CampaignRules` needs a boss to close a sector.
- **Long runs.** Each stage follows `StagePlanner.Build(n)`: 10 waves (11 on boss stages), each ending on a kill quota. The field refills up to the wave's cap. The breach timer and coins per enemy family come from the plan too.
- **Best time vs par.** The run clock is game time, so 2× and 3× speed don't change it. The best win per stage is saved in `stageBestTimes`. The Campaign rows, the strip and the results screen show best vs par. A faster win shows NEW BEST.
- **Squad orders, per ship.** Stance (Passive / Neutral / Aggressive) and target priority (Nearest, Ranged, Chargers, Siege, Weakest, Toughest).
  - The rules are the real `ShipTactics` (guard / engage / keep distances, `PickTarget`), with class defaults from `ShipTactics.DefaultOrders`.
  - Set them in the Squad tab, or mid-run in the run panel: right-click the priority button to go back. The battle re-reads them every half second.
- Tuning knobs for the shell battle are at the top of `StubRunSimulation`: `ShipBaseDamage` (damage per shot at a class's level-0 attack when Power = recommended), `EnemyBaseHp`, `EarlyWaveHp` (softer enemies in waves 1–2), `CoreShotFactor` and the leak `Attack`. With a fresh real squad, 1-1 at 10% over recommended Power clears in about 490s against a par of 550; under recommended Power the next stage is lost. Wave counts, kill quotas and par come from the game's `StagePlanner`.

## Desktop controls

| Key | Action |
| --- | --- |
| 1–4 | Switch tab. On the title screen, pick a save slot. |
| Space | Deploy on the hub; Next stage or Retry on the results screen |
| S | Cycle run speed (1× / 2× / 3×) |
| R | Retreat (earnings are kept) |
| U | Go to Upgrades from the results screen |
| Enter | Collect offline earnings |
| Esc | Settings (pauses the run) |
| Shift-click | Buy ×10 |

## Structure

| Path | Contents |
| --- | --- |
| `Layouts/` | UXML layouts: the shell, one template per tab, the modals and the start screen. |
| `Styles/` | `Tokens.uss` holds the Figma colour tokens. `Shell.uss` holds every component style. |
| `Model/IShellModel.cs` | The only thing the UI talks to. |
| `Model/StubShellModel.cs` | Runs the shell on the pure logic layer (`CtrlZed.Logic`). See below. |
| `Views/` | One presenter per tab, the arena view, the start screen, and the shared context (tooltips and toasts). |
| `Util/UiTween.cs` | DOTween helpers for UI Toolkit: count-up, bar fill, pop, punch, shake, slide, float-away, pulse and bob. They run on unscaled time. |
| `ShellController.cs` | Screen flow (Start → Hub → Run → Results), hotkeys, the welcome-back screen, settings and the tutorial. |

### What the stub model does

`StubShellModel` builds on these pieces of the logic layer:

- `Wallet`
- `UpgradePurchaser`
- `PowerCalculator`
- `CampaignRules`
- `OfflineEarningsCalculator`
- `EndlessMilestones`

It saves `SaveDataV2` to PlayerPrefs under `CtrlZed.IdleShell.v2.Slot{n}`. This is separate from the game's real save.

Runs are a small simulation in `StubRunSimulation` so they can be watched. It covers the real stage plans (kill-quota waves, boss waves, enemy mix), the real breach timer, enemy roles (`EnemyTactics`), squad orders (`ShipTactics`), enemies leaking into the core, auto-cast skills and perks.

## Plugging in more of the real game

The adapter is `Assets/UI/IdleShellGame/GameShellModel.cs`. When the game save gains patrol, skill upgrades or Endless, replace the matching placeholder there (each is marked "isn't in the game yet"). The UI code does not change.
