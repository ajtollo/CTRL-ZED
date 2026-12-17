# CTRL-ZED — Logic Implementation Plan

Scope: **game logic only.** UI is out of scope for now; each phase lists the events and data the UI will later read, so screens can be wired afterwards.
Design source: `GAME_DESIGN.md` (v1).

---

## Defaults for the open design questions

These let work start now. Each one is a single config value or one class, so it can be changed later.

| Question (GAME_DESIGN §10) | Default used in this plan |
|---|---|
| Squad positioning | An **OS Core** object sits at the centre of the arena. The squad **guards** it and engages enemies that come within a guard radius. |
| Ship defeat | A destroyed ship stays down for the rest of the run. |
| Stages per sector | 5 (4 stages + 1 boss stage). Data-driven, so it can change freely. |
| Offline cap | 8 hours. |
| Drive sources | First-time stage clears, bosses, and each new best Endless milestone (every 10 waves). |
| Power formula | Weighted sum of squad stats and OS HP; weights live in a config asset. |

---

## Target architecture (new or reshaped logic)

```
Run (Gameplay scene)
 ├─ RunController        ← replaces GameplayManager's state logic: Start → Playing → End(Victory | Defeat | Retreat)
 ├─ OSCore               ← new: IDamageable, HP + regen, publishes OSDamaged / OSDestroyed
 ├─ BreachTimer          ← AttackTimer, now damages OSCore instead of the player profile
 ├─ SquadController      ← replaces FollowerManager + FollowerService + PlayerGameplayManager
 │    └─ ShipController ×4   ← replaces PlayerGameplayService + PlayerMovement/Dash/Combat input
 │         ├─ ShipAI         ← guard / engage movement (from Follower.cs)
 │         ├─ WeaponHolder   (kept)
 │         └─ SkillHolder    (kept) + SkillAutoCaster
 ├─ WaveManager / WaveService / EnemySpawner  (kept, extended)
 ├─ EnemyService / EnemyFollow                 (kept, new targeting)
 └─ RunRewardCollector   ← new: coins/drives earned during the run

Persistent (Hub)
 ├─ SaveService (SaveData v2)
 ├─ CurrencyService      ← replaces EconomyService, DrivesService, ResourceService
 ├─ ClassRegistry        ← class id → CharacterConfig
 ├─ UpgradeService       ← per-class stat levels, cost curves
 ├─ PowerCalculator      ← pure C#
 ├─ CampaignService      ← sectors, stages, unlocks, clears (replaces LevelManager)
 ├─ OSService            ← OS HP/regen levels, perks
 ├─ OfflineEarningsService
 └─ EndlessService
```

Rule for new code: **pure C# for formulas and rules** (cost curves, power, offline earnings, unlocks) so they can be unit-tested without Unity; MonoBehaviours only for things that live in the scene.

---

## Phase 0 — Stabilise (before any redesign work)

| # | Task | Where |
|---|---|---|
| 0.1 | Confirm Unity 6.7 leaves Safe Mode and plays; commit the upgrade + compile fixes as their own commit | whole project |
| 0.2 | Create `Assets/Tests/EditMode` with an assembly definition so pure logic can be tested from Phase 1 on | new |

**Done when:** project opens cleanly in 6.7 and an empty EditMode test runs.

---

## Phase 1 — Auto-battle core (highest risk, do first)

| # | Task | Details |
|---|---|---|
| 1.1 | **OSCore** | New MonoBehaviour at arena centre. HP and regen set at run start. `TakeDamage`, regen tick, publishes `OSDamagedEvent` and `OSDestroyedEvent` on `SceneEventBus`. |
| 1.2 | **BreachTimer** | Reuse `AttackTimer`, but deal damage to `OSCore`. Fix: reset the countdown when a wave's time limit is applied (currently the first countdown uses the 5s default). |
| 1.3 | **ShipController** | Replaces `PlayerGameplayService`. Holds `CharacterBattleState`, `WeaponHolder`, `SkillHolder`. No input. On death: disable, publish `ShipDestroyedEvent`. |
| 1.4 | **ShipAI** | Built from `Follower.cs`. States: **Guard** (hold an offset position around the core), **Engage** (move toward the nearest enemy inside guard radius, keep firing range). Auto-aim and fire at the nearest enemy in range. |
| 1.5 | **SquadController** | Replaces `FollowerManager`, `FollowerService`, `PlayerGameplayManager`. Spawns 4 ships from the squad loadout, assigns guard offsets, tracks alive ships, exposes `GetNearestShip(pos)`. Removes keys 1–9 switching and Cinemachine follow. Camera frames the arena. |
| 1.6 | **Skill auto-cast** | Add `ISkillAutoCast.ShouldCast(AutoCastContext)` next to `ISkill`. `SkillAutoCaster` checks both skills every 0.25s and casts when off cooldown and the rule is true. Rules below. |
| 1.7 | **Enemy targeting** | `EnemyFollow`: target = nearest alive ship within `detectionRange`, otherwise `OSCore`. Remove the dependency on `FollowerManager.GetCurrentTarget` and `OnSwitch`. Stealth: ships in stealth are skipped. |
| 1.8 | **Enemy reaches core** | Contact with `OSCore` deals the enemy's ATK to the core, then the enemy despawns (counts as a leak, not a kill). |
| 1.9 | **Damage fix** | `EnemyService.TakeDamage` applies enemy DEF (`max(dmg - DEF, 1)`), matching how ships take damage. |
| 1.10 | **RunController** | States: Start → Playing → End. End reasons: `Victory` (last wave cleared), `Defeat` (`OSDestroyedEvent`), `Retreat` (called by the UI later). Remove Revive state, team switching, `deadTeams`, tutorial team generation. Publishes `RunEndedEvent { reason, stageId }`. |
| 1.11 | **Run speed** | `RunSpeed.Set(1 | 2 | 3)` via `Time.timeScale`; reset to 1 on run end and on leaving the scene. |
| 1.12 | **Temporary run loadout** | Until Phase 2: squad = one ship of each class at base stats, stage = first level. Lets the scene be played immediately. |
| 1.13 | **Click boost** | Idle-clicker mechanic: ships fire at their normal rate on their own; each click fills a meter that multiplies squad fire rate (up to 2.5x), draining after 0.3s without clicks. Logic in `CtrlZed.Logic.Combat.ClickBoost` (tested); `ClickBoostController` feeds clicks, `Weapon` reads `FireRateBoost.Multiplier`. UI reads `ClickBoostController.Meter`. |
| 1.14 | **Enemy roles** | `EnemyConfig.role`: **Charger** (Botnet, Malware) hits on contact; **Shooter** (Spyware) stops at `attackRange` and shoots ships, or the core if no ship is near; **Siege** (Ransomware) ignores ships and shoots the core from range. Shots hit the first ship or core they touch and use the ships' DEF and 2s immunity. Rules in `CtrlZed.Logic.Combat.EnemyTactics` (tested); `EnemyShot` is the projectile. |

### Auto-cast rules (initial)

| Skill | Cast when |
|---|---|
| LightHeal | An ally is below 60% HP |
| Block | 2+ enemies within 2.5 units of the caster |
| Disable | An enemy within skill range (target the toughest) |
| Stun | 3+ enemies within stun radius |
| Detection | Any enemy is in stealth / hidden, or on cooldown otherwise |
| BirdsEye | Fewer than 2 enemies in view but wave not complete |
| Stealth | Caster below 40% HP |
| Bypass | Caster has 3+ enemies within 2 units (escape dash) |
| Firewall, Frenzy | Unassigned for now; Firewall: 4+ enemies in a line ahead, Frenzy: an enemy within range |

**Done when:** pressing Play on the Gameplay scene runs a whole stage to Victory or Defeat with no input, at 1x/2x/3x, and the console shows the `RunEndedEvent`.

**Events for later UI:** `OSDamagedEvent`, `ShipDestroyedEvent`, `WaveStartedEvent`, `WaveProgressUpdatedEvent`, `RunEndedEvent`.

---

## Phase 2 — Economy, upgrades and save v2

| # | Task | Details |
|---|---|---|
| 2.1 | **SaveData v2** | Fields: `version`, `coins`, `drives`, `unlockedClassIds`, `classLevels` (classId → ATK/HP/DEF/FireRate levels), `osHpLevel`, `osRegenLevel`, `unlockedPerkIds`, `clearedStageIds`, `bestEndlessWave`, `lastSaveUtc`. **IDs only, no ScriptableObject references** (the current `CharacterData.baseData` reference is not safe to store with `JsonUtility`). |
| 2.2 | **Save migration** | Old saves (no `version`): start a fresh v2 profile, carry over coins only. |
| 2.3 | **SaveService** | Saves on: run end (after rewards are applied), every purchase, quitting. Works in all builds (today's auto-save only runs in development mode). |
| 2.4 | **ClassRegistry** | Loads `CharacterConfig`s from `Resources/Characters`, adds a stable `classId` to each config. |
| 2.5 | **CurrencyService** | `Coins`, `Drives`; `TrySpendCoins`, `TrySpendDrives`, `Add…`; publishes `CurrencyChangedEvent`. Never goes negative. |
| 2.6 | **UpgradeService** | Per class, per stat: `level`, `GetValue(classId, stat)`, `GetCost(classId, stat)`, `TryUpgrade`. Curves in an `UpgradeConfig` asset: `value = base + perLevel × level`, `cost = baseCost × growth^level`. |
| 2.7 | **Class unlocks** | Start with Defender + Enforcer; unlock Analyst and Hacker with Drives (prices in config). Squad loadout = all unlocked classes (max 4). |
| 2.8 | **PowerCalculator** | Pure C#: `Σ ships (ATK × fireRate × wA + HP × wH + DEF × wD) + OS HP × wO`. Weights in `PowerConfig`. |
| 2.9 | **Ship stats from upgrades** | `CharacterService` reads stats from `UpgradeService` instead of character level × multiplier. |
| 2.10 | **RunRewardCollector** | Adds `coinValue` to `EnemyConfig`; collects coins per kill during the run. On `RunEndedEvent`: apply coins (all end reasons), drives for first clear / boss, then save. Fixes rewards being lost and the Intel-as-Tech bug (that code goes away). |
| 2.11 | **Remove** | `ResourceService`, `DrivesService` charging, `ExpService` (OS EXP), `coinsPerExp`, `healthPerCoin`, multi-team `TeamManager`, character shop duplicates (`CharacterFactory.CreateFromShop`), deployment costs. |

**Tests:** cost curve, upgrade value, power, currency never negative, save round-trip, v1 → v2 migration.

**Done when:** a run's coins are saved, upgrades change ship stats in the next run, and Power changes with each upgrade.

---

## Phase 3 — Campaign

| # | Task | Details |
|---|---|---|
| 3.1 | **SectorData / StageData** | `SectorData`: id, name, ordered stages. `StageData` (replaces `LevelData`): id, waveSet, `recommendedPower`, `isBoss`, `enemyStatMultiplier`, `coinMultiplier`, `firstClearDrives`, background. |
| 3.2 | **CampaignService** | `IsUnlocked(stage)` (previous stage cleared; first stage of a sector needs previous sector's boss), `MarkCleared`, `GetNextStage`. State lives in the save (fixes clears being written into shared `LevelData` assets). |
| 3.3 | **Stage-based enemy scaling** | `EnemyService.Initialize(config, stageModifiers)`; remove scaling by player level. |
| 3.4 | **Multi-wave stages and bosses** | Wave sets with several waves; a boss wave spawns its boss config once and the wave completes when the boss dies. |
| 3.5 | **Content pass** | Author 4 sectors × 5 stages (wave sets, recommended Power). Rough numbers first; tune after playtests. |
| 3.6 | **10-stage campaign (decision)** | Replaces 4 sectors × 5: stages 1-1 … 1-10, bosses at 1-5 and 1-10, Endless after 1-10. `CampaignCatalog` (two internal halves so each boss closes a sector). |
| 3.7 | **Long, kill-quota waves and speed runs** | ~10-minute runs at recommended Power: 10 waves (+ boss wave on boss stages) from `StagePlanner`. Waves end on a kill quota and the field refills up to a cap, so more Power clears faster. Best clear time per stage is saved (game time) and compared to a par time. |
| 3.8 | **Squad orders** | Per ship: stance (Passive / Neutral / Aggressive) and target priority (Nearest, Ranged, Chargers, Siege, Weakest, Toughest), saved in the profile and read live by `ShipAI`. Rules in `ShipTactics` (tested). |

**Tests:** unlock rules, next-stage lookup, first-clear drives granted once.

**Done when:** you can clear Sector 1 stage by stage, the boss unlocks Sector 2, and clears survive a restart.

---

## Phase 4 — OS upgrades, perks and offline earnings

| # | Task | Details |
|---|---|---|
| 4.1 | **OSService** | HP and regen levels (Coins, curves in config); values applied to `OSCore` at run start. Removes OS EXP purchase and repair. |
| 4.2 | **OS perks** | Reuse `StatusEffectData` and the Antivirus buffs as perks; unlock with Drives; apply at run start through `StatusEffectManager`. |
| 4.3 | **OfflineEarningsService** | On load: `elapsed = clamp(now − lastSaveUtc, 0, 8h)`; `coins = elapsed × rate`, where `rate` comes from the furthest cleared stage and best Endless wave. Ignore negative time (clock changed). Grant, save, publish `OfflineEarningsEvent { coins, elapsed }`. |
| 4.4 | **Done (Phase 4 pass)** | OS HP/regen upgrades applied to `OSCore`. Six perks in `PerkCatalog` (four enemy banes +25% damage, slow breach +20% interval, coin magnet +15%); first three buyable from the start, the rest after the 1-5 boss; applied each run through `RunPerks` and listed in `RunStartedEvent.PerkIds` for status icons. Offline earnings: 12 coins/min per furthest cleared stage, 8 h cap, worked out on slot load, collected by the UI. Removing the old OS EXP purchase and repair moves to Phase 6 with 2.11 (old menus still use them). |

**Tests:** offline earnings with 0, normal, over-cap and negative elapsed time.

---

## Phase 5 — Endless mode

| # | Task | Details |
|---|---|---|
| 5.1 | **EndlessWaveGenerator** | Builds `WaveConfig` for wave *n* from all sectors' enemy pools; kills, spawn rate and enemy multiplier grow with *n*; a boss every 10 waves. |
| 5.2 | **EndlessService** | Unlocked after the Energy Sector boss. Records `bestEndlessWave`; grants Drives for each new 10-wave milestone beyond the previous best. |
| 5.3 | **Offline rate** | Best Endless wave feeds the offline earnings rate. |

---

## Phase 6 — Cleanup

- Delete scripts made obsolete by Phases 1–5 (player input systems, followers, teams, resources, revive, tutorial team generation) and the already-unused ones: `GlobalTooltipUsageExamples`, `TooltipIntegrationHelper`, `SkillService`, `Weapons`, `AreaWeapon`, legacy `Enemy.cs`, the `Credits` state.
- Move the 11 loose scripts from the root of `Assets/` into feature folders.
- Remove the Unity Ads and In-App Purchasing packages.
- Pick **one** way to look up services (the DI container or `ServiceLocator`) and migrate the rest.
- Update `ARCHITECTURE_GUIDE.md` to match the code.

---

## Order and dependencies

```
Phase 0 ─► Phase 1 ─► Phase 2 ─┬─► Phase 3 ─► Phase 5
                               └─► Phase 4
Phase 6 runs alongside, deleting each old system once its replacement works.
```

Phase 1 can be played and judged on its own: if automatic battles aren't fun to watch, that's the moment to adjust the design, before the economy and campaign are built on top.
