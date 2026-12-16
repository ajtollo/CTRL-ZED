# CTRL-ZED — Game Design (v1)

Status: **Draft**, agreed in the design session of 2026-12-17.
This document describes where the game is going. For how the current code is organised, see `ARCHITECTURE_GUIDE.md`.

---

## 1. Summary

CTRL-ZED is a **fully automatic idle auto-battler** for **PC (Steam / itch.io)**.
A squad of four cybersecurity ships defends the city's Operating System (OS) against waves of malware. The player never steers or shoots during a run: they pick a stage, watch the squad fight, then spend what they earned on upgrades and push further into the campaign.

### Pillars
1. **Watch it fight.** Battles are automatic and readable; the fun is seeing the squad get stronger.
2. **Every run pays.** Even a lost run earns coins, so the player is always moving forward.
3. **Clear goals.** Each stage shows a recommended Power; reaching it is the short-term goal.
4. **Progress while away.** Offline earnings reward coming back.

### Decisions taken

| Topic | Decision |
|---|---|
| Session shape | Campaign with power gates, plus Endless mode after the campaign |
| Battle control | Fully automatic (speed toggle only) |
| Economy | Coins + Drives only |
| Squad | One squad of 4 ships |
| OS | Base HP for a run, upgradable |
| Upgrades | Per-class stat levels, bought with coins |
| Offline income | Yes, capped |
| Platform | PC, keyboard and mouse, no ads or in-app purchases |

---

## 2. Game flow

```
StartMenu (choose save slot)
 └─ Hub
     ├─ Offline earnings popup (on return)
     ├─ Upgrades   — per-class stats (Coins)
     ├─ Squad      — 4 class slots, unlock classes (Drives)
     ├─ OS         — HP, regen, perks (Coins / Drives)
     ├─ Campaign   — Sector ▸ Stage ▸ Boss
     └─ Endless    — unlocked after the Energy Sector boss

Run (Gameplay scene)
 └─ Auto-battle waves
     ├─ All waves cleared  → Stage clear
     └─ OS HP reaches 0    → Run failed
 └─ Results screen: coins earned (always), drives (first clear / boss)
 └─ Back to Hub
```

### First-time experience
The current forced tutorial with auto-generated teams is replaced by a short first stage that plays automatically with the starting classes, followed by a guided first upgrade in the Hub.

---

## 3. Battle (auto-battle)

- **No player input** during a run. The only controls are **speed (1x / 2x / 3x)** and **retreat** (end the run and keep earnings).
- **Squad AI:** the four ships move on their own. One ship acts as the leader and the others use the existing follower behaviour around it. Leader behaviour is an open question (see §10).
- **Shooting:** each ship automatically fires at the nearest enemy in range.
- **Skills:** each ship has two skills that are cast automatically when off cooldown and a valid target exists (e.g. Heal only when an ally is hurt, Stun when enemies are close).
- **Waves:** a stage is a sequence of waves defined in its wave set. A wave ends when its kill requirement is met.
- **OS damage:** the OS loses HP from the **attack timer** (periodic breach damage while a wave is active) and from **enemies that reach the OS**.
- **Ship defeat (proposal, see §10):** a destroyed ship is out for the rest of the run. If all four ships are destroyed, the OS is left undefended and the run fails soon after.
- **Run end:** all waves cleared → stage clear. OS HP at 0 → run failed. In both cases the player keeps the coins earned.

---

## 4. Squad and classes

One squad, four slots, one ship per class.

| Class | Role | Skills (current) |
|---|---|---|
| Defender | Tank, protects the squad | LightHeal, Block |
| Enforcer | Crowd control | Disable, Stun |
| Analyst | Damage, detection | Detection, BirdsEye |
| Hacker | Burst, evasion | Stealth, Bypass |

- The player starts with **two classes** and unlocks the others with **Drives**.
- Unused skills **Firewall** and **Frenzy** become skill upgrades or unlockable alternatives.
- Each class keeps its own stats and a distinct role; the shared "Basic" weapon is replaced by one weapon profile per class (fire rate, range, damage pattern).

---

## 5. Economy

Two currencies only. The four resources (Food, Technology, Energy, Intelligence) and drive "charging" are removed.

| Currency | Earned from | Spent on |
|---|---|---|
| **Coins** | Every kill, stage clears, offline earnings | Per-class stat upgrades, OS HP and regen upgrades |
| **Drives** | First-time stage clears, bosses, Endless milestones | Unlocking classes, skill upgrades, OS perks |

- Coins are the common, uncapped currency; upgrade costs grow so there is always something to buy.
- Drives are rare and mark milestones.

---

## 6. Progression

### Per-class upgrades (Coins)
Each class has its own levels for **ATK, HP, DEF and fire rate**. Each level costs more than the last, with no hard cap.

### Power
A single number summarising the squad's strength, calculated from class stats, upgrades and the OS. It is shown in the Hub and compared against each stage's **recommended Power**.

- Below the recommended Power, the player can still attempt the stage but will probably fail.
- The exact formula is tuned during balancing; it must rise visibly with every upgrade.

### Enemy scaling
Enemy strength comes from the **stage** only, never from the player's progress. (The current code scales enemies with OS level; this is removed.)

---

## 7. OS (Operating System)

The OS is the thing being defended and acts as the run's HP bar.

- **HP** and **HP regen** are upgraded with Coins.
- **Perks** are bought with Drives. The current Antivirus buffs become OS perks (e.g. +damage against a malware type, slower attack timer, coin bonus).
- OS HP is **full at the start of every run**. The separate "repair" action and OS EXP purchase are removed.

---

## 8. Campaign

Four sectors, matching the existing art and enemy families.

| # | Sector | Enemy family | Boss |
|---|---|---|---|
| 1 | Intel Sector | Spyware | Spyware boss |
| 2 | Food Sector | Malware | Trojan / Malware boss |
| 3 | Tech Sector | Ransomware | Ransomware |
| 4 | Energy Sector | Botnet | Botnet boss |

- Each sector has several **stages** and ends with a **boss stage**. Stage count is an open question (§10).
- Each stage has its own wave set with rising difficulty and a **recommended Power**.
- Clearing a sector's boss unlocks the next sector and awards Drives.
- Clearing the Energy Sector boss unlocks **Endless** mode.

---

## 9. Endless mode and offline earnings

### Endless
- Waves continue and scale until the OS falls.
- Records the **best wave** reached.
- Main source of Coins after the campaign; Drives at wave milestones.

### Offline earnings
- While the game is closed, the player earns Coins per minute based on their **furthest campaign stage** and **best Endless wave**.
- Earnings are capped at a maximum duration (see §10).
- A popup in the Hub shows what was earned on return.

---

## 10. Open questions

1. **Stages per sector:** how many stages before each boss?
2. **Squad positioning:** should the leader hold the centre, circle the OS, or chase enemies?
3. **Offline cap:** how many hours of offline earnings at most?
4. **Drive sources:** should Drives be farmable (e.g. Endless milestones repeat) or only from first clears and bosses?
5. **Ship defeat:** do destroyed ships stay down for the whole run, or respawn after a delay?
6. **Power formula:** which stats count and how they are weighted.

---

## 11. Impact on the current game

### Keep or adapt

| System | Change |
|---|---|
| Waves, spawner, enemy AI, enemy configs | Keep; wave sets get multiple waves and rising difficulty |
| Follower AI | Becomes the squad's movement AI, plus a new leader behaviour |
| All 9 skills | Keep; add automatic casting rules |
| Level data | Keep; add stage list, recommended Power and boss flag |
| Save system | Keep; new save format (coins, drives, class levels, OS upgrades, progress, last-played time) |
| Hub UI shell, sector art, boss art | Keep and reuse |
| Status effects | Reused for OS perks |

### Remove

- Player movement, dash, manual shooting and skill input
- Multiple teams, team slots, team switching, revive flow
- Food, Technology, Energy and Intelligence resources; drive charging
- OS EXP purchase and OS repair
- Character shop with duplicate characters (replaced by class unlocks)
- Enemy scaling by player level
- Unity Ads and In-App Purchasing packages

### Known bugs that still matter
- Level-complete rewards are added after the save, and auto-save only runs in development mode, so rewards can be lost.
- Level clears are written into the shared `LevelData` assets instead of the save file.
- Enemy defense is never applied to the damage they take.

---

## 12. Build order

1. **Auto-battle:** squad leader AI, automatic shooting and skill casting, speed toggle, retreat. Riskiest part, so it comes first.
2. **Economy:** Coins and Drives, per-class upgrades, Power, new save format (fixes the save bugs above).
3. **Campaign:** stages per sector, multi-wave sets with rising difficulty, bosses, power gates.
4. **OS and offline earnings:** HP and regen upgrades, perks, earnings popup.
5. **Endless mode:** scaling waves, best-wave record, milestone rewards.
6. **Cleanup:** delete removed systems and packages, update `ARCHITECTURE_GUIDE.md`.
