# CTRL-ZED — Logic Implementation Plan

Scope: **game logic.** Screens are built separately (the idle shell, `Assets/UI/IdleShell`); each phase lists the data and calls the shell reads. Since Phase 6 both branches hold the same code and the Idle Shell is the only scene.
Design source: `GAME_DESIGN.md` (v1), plus the decisions logged below.

Last updated: 2026-12-17.

---

## Status at a glance

| Phase | Status |
|---|---|
| 0 Stabilise | **Done** |
| 1 Auto-battle | **Done, then superseded.** Built as a Unity battle scene; battles now run inside the idle shell and the old battle is cut off (see decision D1). |
| 2 Economy, upgrades, saves | **Done.** |
| 3 Campaign | **Done** (10 stages, 5 waves each). |
| 4 OS upgrades, perks, offline earnings | **Done.** |
| 5 Endless | **Done.** |
| 5b Commander profile | **Done.** Level, rank, career stats, achievements (Figma frames 11 and 13). |
| 6 Cleanup | **Done.** Old battle, menus, economy and framework deleted; IdleShell is the only scene. |

---

## Decisions log

Changes to the original plan, in order. Each replaces what the plan said before.

| # | Decision | Effect |
|---|---|---|
| D1 | **Battles run inside the idle shell.** The old Gameplay scene, the BattleTest sandbox and `RunControl` were removed; nothing reaches the Unity battle any more. | The Phase 1 Unity battle scripts are unused and are deleted in Phase 6. The shell's battle (`StubRunSimulation`) reads the shared rules (`StagePlanner`, `ShipTactics`, `EnemyTactics`, perks). |
| D2 | **One campaign of 10 stages**, 1-1 … 1-10, bosses at 1-5 and 1-10, Endless after 1-10 (replaces 4 sectors × 5). | `CampaignCatalog`; two internal halves only so each boss closes a sector. |
| D3 | **Short stages:** 5 kill-quota waves, about 2.5 min at recommended Power (about 3 min on boss stages); wave 1 is a gentle warm-up. | Replaces the earlier 10-wave, ~10-minute runs. |
| D4 | **Cleared stages are patrol-only.** Deploy only targets the next uncleared stage; picking a cleared stage sets the hub patrol there. | A stage's best time is its first-clear time (speed-run replays dropped). |
| D5 | **Patrol pays per kill**, the same coins a deploy on that stage pays. | Offline earnings still use a flat rate (see open items). |
| D6 | **Run coins are paid live** into the wallet as kills happen; retreat or defeat keeps them. | `ApplyRun(..., coinsAlreadyPaid: true)` reports them without paying twice. |
| D7 | **Squad orders per ship:** stance and target priority, changeable any time. | `ShipTactics`; saved in the profile. |
| D8 | **Battle balance in shared logic.** The shell battle's numbers (strength, ship damage, enemy HP and attack, early-wave softening, leaks, boss contact, core shots) live in `BattleBalance` and are tested. | Arena geometry and movement stay in the shell's `StubRunSimulation`. |
| D10 | **Commander levels never add combat stats.** XP comes from first clears, first wins under par, kills (patrol at a tenth), Endless records and claimed achievements. A level pays coins; a rank-up adds 1 h of offline cap. Drives come from achievements, not levels. | Keeps Power honest against recommended Power and keeps Drives scarce. |
| D9 | **Offline earnings follow the patrol rate:** 25% of the patrol stage's coins per minute at par (`GameCatalog.OfflineShareOfPatrol`, coin magnet included), plus the Endless part. | Replaces the flat 12 coins/min per cleared stage. 1-1 patrols at about 91 coins/min, so offline pays about 23/min there. |

---

## Architecture as built

```
Shared logic (CtrlZed.Logic, pure C#, unit tested)
 ├─ Economy   GrowthCurve, UpgradeTable, Wallet, PowerCalculator, Stat
 ├─ Campaign  CampaignCatalog, CampaignRules, StagePlanner / StagePlan / WavePlan, EndlessPlanner
 ├─ Combat    BattleBalance, ShipTactics, EnemyTactics, ClickBoost, BreachTimer, Formation, SkillStatus
 ├─ Idle      OfflineEarningsCalculator, EndlessScaling
 ├─ Meta      GameCatalog (classes, OS curves, perks, offline config, starting coins),
 │            PerkCatalog / PerkEffects, Profile (everything the player owns and does)
 └─ Save      SaveDataV2, SaveDataV2Extensions, SaveMigration

Unity side
 ├─ ProfileService   save slots 1–3 (+ dev slot 0), auto-save, backup file
 ├─ GameInitiator    boot and service setup
 └─ Idle shell (UI branch)
      ├─ GameShellModel   adapter: Profile for all meta, shell battle and patrol, ApplyRun payout
      └─ StubRunSimulation the battle and the hub patrol

Deleted in Phase 6: the old battle, menus, economy, DI container and service locator, StartMenu and MainMenu.
```

Rule for new code: **pure C# for formulas and rules** so they can be unit-tested without Unity; MonoBehaviours only for things that live in a scene.

---

## Phase 0 — Stabilise · Done

| # | Task |
|---|---|
| 0.1 | Unity 6.7 opens cleanly and plays; upgrade and compile fixes committed on their own. |
| 0.2 | `Assets/Tests/EditMode` assembly for pure-logic tests. |

---

## Phase 1 — Auto-battle core · Done, then superseded (D1)

Built and playable as a Unity battle scene: OS core with HP and regen, breach timer, auto-moving and auto-firing ships, skill auto-cast, enemy targeting of ships and core, leaks, enemy DEF, run states with Victory / Defeat / Retreat, 1x/2x/3x speed, click boost, and enemy roles (Charger, Shooter, Siege).

What carries over into the shell's battle: the tested rules in `CtrlZed.Logic.Combat` (`EnemyTactics`, `ShipTactics`, `ClickBoost`, `BreachTimer`, `SkillStatus`). The Unity scripts themselves are unused since D1.

---

## Phase 2 — Economy, upgrades and saves · Done

| # | Item | As built |
|---|---|---|
| 2.1 | **Save v2** | `SaveDataV2`: ids only, no asset references. Coins, Drives, unlocked classes, class stat levels, OS levels, perks, cleared stages, selected stage, patrol stage, best times, leader, ship orders, tutorial flag, intros seen, best Endless wave, last save time. |
| 2.2 | **Migration** | Old saves start a fresh v2 profile and keep their coins. |
| 2.3 | **Saving** (`ProfileService`) | Important changes (purchases, unlocks, run payouts, settings) are written at the end of the frame; routine ones (coin gains such as patrol kills) at most every 5 s; always on load, when the app is backgrounded and on quit. Each save writes a temp file and swaps it in; the previous save is kept as `profile_slotN.json.bak` and loaded if the main file is missing or unreadable (the bad file is kept as `.corrupt`). |
| 2.4 | **Classes** | Defender and Enforcer free; Analyst 8 Drives, Hacker 12. Squad = unlocked classes (max 4), with a chosen leader. |
| 2.5 | **Wallet** | Coins and Drives; never negative. |
| 2.6 | **Upgrades** | Per class: ATK, HP, DEF, fire rate; buy x1 / x10 / max. Quotes show the value after and the Power gained. |
| 2.7 | **Power** | Weighted sum of squad stats and OS max HP. Works on an unloaded slot too (slot cards). |
| 2.8 | **New saves** | Start with 300 coins so the onboarding's first upgrade is affordable. |
| 2.9 | **Onboarding flags** | Tutorial done, plus a per-save list of first-visit intros seen. |
| 2.10 | **Remove old economy** | **Moved to Phase 6** (old menus still use it). |

---

## Phase 3 — Campaign · Done

| # | Item | As built |
|---|---|---|
| 3.1 | **Campaign** (D2) | 10 stages, 1-1 … 1-10. Recommended Power 450 × 1.45^(n−1), ×1.25 on bosses. First clear pays 1 Drive, 3 on bosses. Clearing 1-10 unlocks Endless. |
| 3.2 | **Unlocks** | Each stage needs the previous one cleared; state lives in the save. |
| 3.3 | **Stage plan** (D3) | `StagePlanner.Build(n)`: 5 kill-quota waves (quotas 9, 12, 15, 18, 21), field cap 4 on 1-1 wave 1 rising to 12 on 1-10, breach every 30 s for 2–3% OS HP on wave 1 and every 20 s for 3–4% after. Boss stages add a boss wave (6 escorts + boss, needs the boss dead). Enemies ×1.25 and coins ×1.3 per stage. Families introduced gradually: chargers first, shooters from 1-4, siege from 1-7. |
| 3.4 | **Par and best times** | Each stage has a par time; the first clear's time is saved as its best (D4). |
| 3.5 | **Deploy vs patrol** (D4, D5) | Deploy = next uncleared stage. Cleared stages are patrolled from the hub; patrol pays the same per kill as a deploy. |
| 3.6 | **Squad orders** (D7) | Stance: Passive / Neutral / Aggressive. Target priority: Nearest, Ranged, Chargers, Siege, Weakest, Toughest. Enemies about to reach the core are always shot first. |

---

## Phase 4 — OS upgrades, perks and offline earnings · Done

| # | Item | As built |
|---|---|---|
| 4.1 | **OS upgrades** | Max HP and regen, bought with coins. Removing the old OS EXP purchase and repair **moves to Phase 6**. |
| 4.2 | **Perks** | Six perks bought once with Drives, active every run: Spyware / Malware / Ransomware / Botnet Bane (+25% damage vs that family), Slow Breach (breach 20% slower), Coin Magnet (+15% coins). The first three from the start, the rest after the 1-5 boss. Shown as status icons on the run screen. |
| 4.3 | **Offline earnings** (D9) | On slot load: 25% of the patrol stage's coins per minute at par, 8 h cap, nothing under 60 s away. Waits until the shell collects it (welcome-back screen). |

---

## Phase 5 — Endless mode · Done

| # | Item | As built |
|---|---|---|
| 5.1 | **Endless waves** (`EndlessPlanner`) | Builds on stage 1-10 (family mix, base coins, recommended Power). Kill quota 5 on wave 1, +1 per wave; field cap 6 + wave/3 (max 20); spawns speed up; enemy toughness +8% per wave (`BattleBalance.WaveScale`); coins +5% per wave; a boss every 10 waves, alternating Malware and Ransomware. |
| 5.2 | **Endless rules** (`Profile.ApplyEndlessRun`) | Unlocked by clearing 1-10. A run ends on defeat or retreat; its score is the waves cleared. A new best is saved; each new 10-wave milestone beyond the previous best pays 2 Drives. Kill coins are paid live, as in a deploy. |
| 5.3 | **Offline rate** | The best wave adds 4 coins/min to offline earnings. |
| 5.4 | **Shell** | Endless button opens after 1-10; results show the wave reached and NEW BEST. |

## Phase 5b — Commander profile · Done

| Item | As built |
|---|---|
| **Levels** (`Commander`) | Levels 1-50; level *L* needs 100 + 60 × (*L* − 1) XP. XP: first clear of stage *n* 100 × *n*; first win under par 150; deploy and Endless kills 1 each, patrol kills 1 per 10; new Endless best 20 per wave; claimed achievements 50-500. Reaching level *L* pays *L* × 50 coins. |
| **Ranks** | Every 10 levels: Recruit, Scout, Operator, Sentinel, Ranger, Root, with tiers I-V (one every 2 levels), shown as "RANGER · II". Each rank adds 1 h to the offline cap (8 h → 13 h). |
| **Career** (save fields) | Name, creation date, time played, kills, patrol kills, bosses, lifetime coins earned and spent, retreats, offline collections, high-HP and close-call wins, stages beaten under par. |
| **Achievements** (`AchievementCatalog`) | 32 in five groups (Campaign 10, Squad 9, Combat 5, Economy 5, Secret 3). They unlock from profile progress (and stay unlocked), pay Drives and XP when claimed, and every 4 unlocks pays a 5-Drive milestone automatically. Older saves unlock what they already earned on load. |
| **Shell** | Commander chip in the top bar; Commander dialog and Achievements dialog (`CommanderPresenter`); results show XP; toasts for level-ups and unlocks. |
| **Later** | Figma also shows pilots, a 5th squad slot, attachments, ascension and pilot skills. None are designed or built; their achievements (e.g. Full Squad) come with them. |

---

## Phase 6 — Cleanup · Done

- Joined the branches: `feature/idle-ui-shell` merged into `feature/phase2-3-economy-campaign`, so both hold the same code.
- Deleted the StartMenu and MainMenu scenes and everything only they or the old battle used (about 950 files): the Gameplay battle (GameplayManager, waves, enemies, followers/ShipAI, weapons, skills, OSCore, RunRewardCollector, RunPerks), the old menus (level screen, shop, teams), the old economy (ResourceService, DrivesService, ExpService, TeamManager, CharacterFactory), the DI container, `ServiceLocator`, event buses, state machine, managers and their prefabs, the loose scripts in the root of `Assets/`, and the old ScriptableObject data in `Resources/` (Characters, Enemy, Items, Levels, Skills, StatusEffects, Weapons). `ClassRegistry` went with them.
- `ProfileService` no longer registers in the DI container; it is reached through `ProfileService.Instance`.
- IdleShell is now the only scene in the build list.
- `ARCHITECTURE_GUIDE.md` rewritten to match the code.
- Kept: `Art/` (sprites, icons, sounds, music; some are now unused), `Resources/ArenaArt`, DOTween, TextMesh Pro, the URP settings.
- Left for later: removing the Unity Ads and In-App Purchasing packages (`Packages/manifest.json` has uncommitted changes from another session), and pruning unused art.

---

## Open items

| Item | Why it matters |
|---|---|
| **Battle step still in the shell.** The balance numbers moved (D8), but the battle loop itself (movement, targeting, spawning) is still `StubRunSimulation` in the UI code. | Moving the loop into `CtrlZed.Logic` would make whole runs testable (e.g. "recommended Power clears near par"). Larger job; only worth it if balance keeps shifting. |
| **Offline share (25%) is a first guess.** | Tune with the economy pass. |
| **Economy after the shorter stages.** Coins per run roughly halved with D3. | Needs a playtest pass on upgrade pacing. |
| **No design yet:** skill upgrades, leader mode, save slot names. | Shown on the shell's screens but not in any phase. |
| **No design yet: pilots, 5th squad slot, attachments, ascension, Hangar tab.** | In the Figma v2 hub frames, not in `GAME_DESIGN.md`. They touch the battle and the economy, so they need a design pass first. |
| **XP and achievement numbers are first guesses.** | Tune with the economy pass. |

---

## Order and dependencies

```
Phase 0 ─► Phase 1 ─► Phase 2 ─┬─► Phase 3 ─► Phase 5
                               └─► Phase 4
Phase 6 (cleanup) done.
```

Next suggested: a balance pass on the economy (coins per run, offline share, XP, Endless pacing).
