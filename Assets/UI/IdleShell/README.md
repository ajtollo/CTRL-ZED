# Idle Shell (UI Toolkit)

The redesigned CTRL-ZED UI from the Figma file "CTRL-ZED Redesign", page "Redesign v2 · Idle (GDD)". It is one persistent frame: top bar, arena, campaign strip and a side panel with tabs.

**Changing the UI yourself:** see [UI_GUIDE.md](UI_GUIDE.md), a step-by-step guide to editing layouts, styles, fonts, icons and buttons by hand.

## Try it

1. In Unity, choose **CTRL-ZED ▸ Idle Shell ▸ Create Scene**. This creates `Assets/Scenes/IdleShell/IdleShell.unity` and `IdleShellPanelSettings.asset`. No existing scene is changed.
2. Press Play.
   - Slot 1 is a mid-game sample save.
   - Slots 2 and 3 start a new game with the tutorial.
3. **CTRL-ZED ▸ Idle Shell ▸ Reset Stub Saves** clears the stub's save slots.

The scene is not in Build Settings. Add it there when it should replace the old menus.

## Patrol (idle battle in the hub)

While you're in the hub, the squad patrols a cleared stage. The arena runs a real, looping battle on that stage.

- The patrol stage defaults to your furthest cleared stage. It moves forward automatically when you first clear a new one.
- In the Campaign tab, PATROL on any cleared stage switches the patrol there. The patrolled node on the strip has a cyan ring.
- Idle and offline coins scale with the patrol stage. Coins accrue at that fixed rate and are paid out on patrol kills, so online and offline earnings match.
- If the patrol is overrun (its OS falls), it just restarts on the same stage. Nothing is lost.
- Deploying pauses the patrol. It resumes when you return to the hub.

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

It saves `SaveDataV2` to PlayerPrefs under `CtrlZed.IdleShell.Slot{n}`. This is separate from the game's real save.

Runs are a small simulation in `StubRunSimulation` so they can be watched. It covers waves, the breach timer, enemies leaking into the core, auto-cast skills, leader modes and perks.

## Plugging in the real game

When the Phase 1 and 2 services from `IMPLEMENTATION_PLAN.md` exist:

1. Write a MonoBehaviour that implements `IShellModelProvider` and returns an adapter implementing `IShellModel` over the real services:
   - `CurrencyService`
   - `UpgradeService`
   - `CampaignService`
   - `RunController`
   - and the other services in the plan
2. Assign it to `ShellController.modelProvider`. The UI code does not change.
3. When the real battle renders behind the UI, hide `arenaLayer`. The run HUD, strip and run panel keep reading `RunView`.
