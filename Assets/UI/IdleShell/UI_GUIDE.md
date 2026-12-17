# Updating the Idle Shell UI by hand

A practical guide to changing the game's UI yourself. Every path below is relative to `Assets/UI/IdleShell/` unless it says otherwise.

The UI is built with **UI Toolkit**, Unity's web-like UI system. If you know a little HTML and CSS you already know most of it:

| Web | UI Toolkit | Where it lives here |
| --- | --- | --- |
| HTML | **UXML** (the layout: what is on screen, and in what order) | `Layouts/` |
| CSS | **USS** (the look: colours, sizes, fonts, spacing) | `Styles/` |
| JavaScript | **C#** (behaviour: what happens on click, what numbers show) | `ShellController.cs`, `Views/` |

Rule of thumb: **change the look in USS, change the layout in UXML, change behaviour in C#.** Most visual changes never touch C#.

---

## 1. Before you start

1. Open the project in Unity and choose **CTRL-ZED ▸ Idle Shell ▸ Open Scene**.
2. Press **Play** to see the UI. Pick **slot 1**, a mid-game sample save with lots to look at.
3. Make a change, save the file and look at the result.
   - **USS changes** show up when you save, even in Play mode.
   - **UXML and C# changes** need Play mode restarted: stop, then press Play again.
   - Saving a USS file while playing can bounce you back to the title screen, because Unity rebuilds the UI. That's normal. Pick the slot again.
4. Keep the **Console** window open (Window ▸ General ▸ Console). Typos in USS show up there as yellow warnings with a line number. C# mistakes show up as red errors, and the game won't run until you fix them.
5. Commit to git before big changes, so you can always undo:
   `git add -A` then `git commit -m "before UI change"`.

### Two Unity tools worth knowing

- **UI Builder** (Window ▸ UI Toolkit ▸ UI Builder): double-click any `.uxml` file to open it visually. You can drag elements, edit text and see classes. It's good for exploring. Save carefully: UI Builder sometimes rewrites the file's formatting.
- **UI Toolkit Debugger** (Window ▸ UI Toolkit ▸ Debugger): while the game is playing, pick the Game view panel and click any element on screen. It shows the element's **name**, its **classes** and every style that applies, with the file and line it came from. **This is the fastest way to find out which USS rule controls the thing you want to change.**

---

## 2. Where everything is

```
IdleShell/
├── Layouts/                 UXML: what is on screen
│   ├── Shell.uxml           the whole frame: top bar, arena, bottom strip, side panel, tab buttons
│   ├── StartScreen.uxml     title screen with the 3 save slots
│   ├── Tabs/                one file per side-panel tab
│   │   ├── UpgradesTab.uxml
│   │   ├── SquadTab.uxml
│   │   ├── OsTab.uxml
│   │   ├── CampaignTab.uxml
│   │   └── RunPanel.uxml    side panel during a run
│   └── Modals/              pop-up windows
│       ├── WelcomeBack.uxml offline earnings
│       ├── Results.uxml     stage clear / failed
│       └── Settings.uxml
├── Styles/
│   ├── Tokens.uss           the colour palette and corner radii (change colours HERE)
│   └── Shell.uss            every other style
├── Fonts/                   Lilita One + Baloo 2 (with their licence files)
├── ShellController.cs       screen flow, top bar, bottom strip, hotkeys, pop-ups
├── Views/                   one C# "presenter" per tab, plus the arena
│   └── OrdersUi.cs          the stance switch + target button (Squad tab and run panel share it)
├── Util/
│   ├── Ui.cs                helpers that create elements from C#
│   ├── UiTween.cs           animations (DOTween)
│   └── Fmt.cs               number formatting (1,234 / 1.2K / 0:45)
└── Model/                   game data the UI shows (don't need to touch for visual changes)
```

### How a screen gets its data

1. The game data lives in the **model** (`Model/IShellModel.cs`).
2. When something changes (coins, a purchase, a stage clear), the model raises `Changed`.
3. `ShellController.Refresh()` then updates the top bar and strip, and calls the open tab's presenter, for example `UpgradesTabPresenter.Refresh()`.
4. The presenter finds elements **by name** and sets their text or classes.

So the link between UXML and C# is the element's **`name="..."`**. Each UXML element with a name is looked up in C# with `Ui.Q<Label>(root, "theName")`.

> ⚠️ **Never rename or delete an element that has a `name` without searching for that name in the C# files first.** If C# can't find it, the game throws an error on start (`Ui.Q` reports which name is missing). Search with your editor's "Find in files" for `"coinsValue"`, for example.

Elements **without** a name, like most labels, can be changed freely.

---

## 3. Recipes: change the look (USS only)

### 3.1 Change a colour everywhere

Open `Styles/Tokens.uss`. Every colour in the UI comes from these variables:

```css
--cyan: #2EE6F0;      /* main accent: buttons, highlights */
--magenta: #FF4FA3;   /* hot buttons (DEPLOY), boss */
--lime: #A6F04A;      /* "go"/buy buttons, good things */
--amber: #FFC23D;     /* coins, warnings */
--violet: #8A5CFF;    /* squad power plate */
--red: #FF5A5F;       /* danger, damage */
--space-900 … 600     /* dark backgrounds, darkest first */
--panel, --panel-well /* light panels on the right */
--ink: #121735;       /* outlines and dark text */
--muted: #5B648F;     /* secondary text */
```

Change the hex value, save, done. All buttons, pills and panels using that colour update.

### 3.2 Change one thing's colour, size or spacing

1. Use the **UI Toolkit Debugger** to click the element and read its classes, for example `stat-row__value`.
2. Open `Styles/Shell.uss`, search for `.stat-row__value {` and edit it:

```css
.stat-row__value {
    font-size: 22px;       /* text size */
    color: var(--ink);     /* text colour: use a token */
    margin-top: 2px;       /* space above */
}
```

Useful properties:

| What | Property | Example |
| --- | --- | --- |
| Text size | `font-size` | `18px` |
| Text colour | `color` | `var(--cyan)` or `#FFFFFF` |
| Background | `background-color` | `var(--panel)` |
| Outline | `border-width`, `border-color` | `3px`, `var(--ink)` |
| Rounded corners | `border-radius` | `var(--radius-md)` |
| Space inside | `padding` | `6px 12px 6px 12px` (top right bottom left) |
| Space outside | `margin` | `0 0 8px 0` |
| Size | `width`, `height`, `min-width` | `120px`, `50%` |
| Text alignment | `-unity-text-align` | `middle-center`, `upper-left` |
| Hide | add the class `hidden` | (see 4.3) |
| Transparency | `opacity` | `0.5` |

> USS is **not** full CSS. There is no `display: grid`, no `em`/`rem`, and no `:nth-child`. Use `px` or `%`. Layout is always **flexbox** (see section 5).

### 3.3 Change the fonts

Fonts are set in `Styles/Shell.uss`:

- **Body text** (default for everything): the `.shell-root` rule near the top sets `Baloo2-Bold.ttf`, and every element inside inherits it.
- **Headings** (Lilita One): the `.display` class, plus the list under `/* Headings, buttons, tabs and big numbers. */` near the end of the file.
- **Numbers** (Baloo 2 ExtraBold): the list under `/* Stat values, wallet and other counters. */`.

To make some text use the heading font, either add the class `display` to it in UXML, or add its class to the heading list in USS.

To use a **new font**:

1. Put the `.ttf` or `.otf` file in `Fonts/`. Unity imports it automatically.
2. Point a rule at it: `-unity-font: url("../Fonts/MyFont.ttf");`
3. If the font file is already bold, also set `-unity-font-style: normal;`. Otherwise Unity makes it extra-bold on top.
4. Check the Console. Missing characters (like `→` or `·`) show up as empty boxes. Pick a font that has them, or avoid those characters in that text.

Free fonts: [fonts.google.com](https://fonts.google.com). Download the family and use the **static** `.ttf` files (for example `Baloo2-Bold.ttf`), not the single "variable" file. Keep the licence `.txt` next to the font.

### 3.4 Change an icon or picture

Icons are USS classes that set a background image, around the top of `Shell.uss`:

```css
.icon--coin { background-image: url("project://database/Assets/Art/Icons/Coin.png"); }
```

- **Swap an icon:** change the path to another PNG in the project.
- **Add an icon:** import your PNG under `Assets/Art/...`. In its Import Settings, set **Texture Type: Sprite (2D and UI)** or Default, then Apply. Add a new rule:
  ```css
  .icon--star { background-image: url("project://database/Assets/Art/Icons/Star.png"); }
  ```
  Then use it in UXML: `<ui:VisualElement class="icon icon--star" />`, or in C#: `Ui.Icon("icon--star")`.
- **Size:** `.icon` is the default size. Add `icon--sm` or `icon--lg` for small or large.
- **The image looks too small inside its box** (lots of transparent border in the PNG): zoom it with `background-size: 130% 130%;`, as the enemy rules near the end of `Shell.uss` do.

### 3.5 Hover, pressed and active states

USS supports `:hover`, `:active` (while pressed), `:focus` and `:disabled`:

```css
.btn:hover  { translate: 0 -2px; }
.btn:active { translate: 0 3px; border-bottom-width: 3px; }
```

"Selected" states are classes added by C#, for example `tab--active`, `class-chip--active` or `btn--off` (can't afford). Style them like any class.

### 3.6 Smooth transitions

Add to a rule and any property change animates:

```css
transition-duration: 0.15s;
transition-property: background-color, scale;
```

---

### 3.7 Scrollbars

Every scroll area (Upgrades, Squad, OS, Campaign, the battle panel, the Achievements list) shares one look, set in the **SCROLLBARS** block of `Shell.uss`: an 8 px rail with a violet thumb that turns cyan on hover.

- Colour: change `background-color` on `.unity-base-slider__dragger` (thumb) or `.unity-base-slider__tracker` (track).
- Width: change every `8px` in the block together (Unity's own theme forces a wider slider unless all levels are pinned).
- Mouse-wheel step: `ShellController.WheelStep` (60 px).
- A new scroll area in UXML picks the look up automatically. Use `vertical-scroller-visibility="Auto"` so the bar only appears when the content overflows.

### 3.8 Font sizes come from Figma

The UI is scaled to 1600 × 900, the same size as the Figma frames, so a font size in Figma is the same number of px in USS. Headings use Lilita One (`.display`), body text Baloo 2 Bold, and small labels Baloo 2 ExtraBold.

## 4. Recipes: change the layout (UXML)

UXML files are plain text. Open them in any editor. The building blocks:

```xml
<ui:VisualElement class="row">                         <!-- a box (like <div>) -->
    <ui:Label text="HELLO" class="display h2" />        <!-- text -->
    <ui:Button name="myButton" text="CLICK" class="btn btn--go" />
    <ui:VisualElement class="icon icon--coin" />        <!-- an icon -->
    <ui:ScrollView class="page-scroll">…</ui:ScrollView> <!-- scrollable area -->
</ui:VisualElement>
```

### 4.1 Change a text that never changes

Find the label in UXML and edit `text="..."`. For example, section titles in `Layouts/Tabs/OsTab.uxml`:

```xml
<ui:Label text="COIN UPGRADES" class="section-title" />
```

If the text you see on screen isn't in any UXML file, C# sets it. Search the `.cs` files for the words. For example, "Clear a stage to start patrolling" is in `ShellController.cs`. Edit the string there, keeping any `{...}` parts: those are numbers filled in by the game.

### 4.2 Move, reorder or remove something

- **Reorder:** move the element's lines up or down in the UXML. Order on screen = order in the file.
- **Remove:** if it has **no** `name`, delete it. If it **has** a name, hide it instead (4.3), or search C# first (see the warning in section 2).
- **Move between areas:** cut and paste the element into another parent. Names keep working, because C# searches the whole tree.

### 4.3 Hide something

Add the class `hidden`:

```xml
<ui:Label name="riskPill" text="READY" class="pill pill--lime hidden" />
```

From C#: `Ui.Show(element, false);` to hide, and `Ui.Show(element, true);` to show.

> Some elements are shown and hidden by C# at runtime (the run HUD, modals, the strip's hub and run halves). If yours keeps reappearing, C# is toggling it. Search the `.cs` files for its name.

### 4.4 Add a decorative element (no behaviour)

Copy a similar element and change its text or classes. A new info pill in the arena, in `Layouts/Shell.uxml`:

```xml
<ui:Label text="BETA" class="pill pill--amber" picking-mode="Ignore" />
```

`picking-mode="Ignore"` means it doesn't block mouse clicks on things behind it.

### 4.5 Useful ready-made classes

| Class | Look |
| --- | --- |
| `panel` | light rounded panel with outline |
| `well` | inset lighter box inside a panel |
| `card` | white card (stat rows, perk rows) |
| `btn` + `btn--go` / `btn--hot` / `btn--amber` / `btn--dark` / `btn--ghost` | buttons: lime / magenta / amber / dark / pale |
| `btn--sm`, `btn--xl` | small or extra-large button |
| `btn--off` | greyed out ("can't afford") |
| `pill` + `pill--lime` / `--amber` / `--magenta` / `--cyan` / `--red` / `--muted` | small rounded badge |
| `display` | heading font (Lilita One) |
| `h1`, `h2` | big and medium headings |
| `caption`, `hint`, `muted` | small or secondary text |
| `section-title` | "STATS"-style heading |
| `row` | lay children out left to right |
| `grow` | take all the leftover space |
| `hidden` | not shown |

---

## 5. Layout basics (flexbox)

Every box lays out its children in a **column** (top to bottom) by default.

```css
flex-direction: row;            /* children left to right instead */
justify-content: space-between; /* along the main direction: flex-start | center | flex-end | space-between */
align-items: center;            /* across it: flex-start | center | flex-end | stretch */
flex-grow: 1;                   /* this child takes leftover space (the "grow" class) */
flex-shrink: 0;                 /* this child must not be squashed */
position: absolute;             /* take it out of the flow; place with left/top/right/bottom */
```

Common problems:

- **Things get squashed or overlap** when there isn't enough room. Give the important ones `flex-shrink: 0;`. Put long lists in a `ScrollView`, as the Upgrades tab does with `upgradesScroll`.
- **Something has zero height and is invisible.** A box with no content and no `height` collapses. Give it a `height`, or `flex-grow: 1` inside a parent that has a height.
- **Text is cut off**: raise `min-width` or lower `font-size`.

The game is designed for **1600×900** (desktop, 16:9). Test at that size: Game view ▸ resolution dropdown ▸ add 1600×900.

---

## 6. Recipes: add behaviour (C#)

You only need C# when something should **react** (a click) or show **live data** (numbers from the game).

### 6.1 Make a new button do something

1. In UXML, give the button a unique name:
   ```xml
   <ui:Button name="helpButton" text="HELP" class="btn btn--ghost btn--sm" />
   ```
2. Find where the screen wires its buttons:
   - Top bar, strip or pop-ups: `ShellController.cs`, in `Bind()`. Look for the other `Ui.Q<Button>(_root, "...").clicked += ...` lines.
   - A tab: that tab's presenter constructor in `Views/`, for example `OsTabPresenter(...)`.
3. Add one line next to the others:
   ```csharp
   Ui.Q<Button>(_root, "helpButton").clicked += () => _ctx.Toast("Tip: SHIFT-click buys ×10");
   ```
   Inside a presenter, use the `page` variable instead of `_root`.

Things you can call from a click:

| Want | Code |
| --- | --- |
| A message popping up at the bottom | `_ctx.Toast("text", good: true);` |
| Switch tab | `_ctx.OpenTab(ShellTab.Squad);` |
| A bounce animation | `UiTween.Punch(element);` |
| A shake ("not allowed") | `UiTween.Shake(element);` |
| Show or hide | `Ui.Show(element, true/false);` |
| Game actions | anything on the model, for example `_ctx.Model.TryUpgradeStat(...)` or `_ctx.Model.TryUnlockPerk(id)`. See `Model/IShellModel.cs` for the full list. |

### 6.2 Show a live number or text

1. Give the label a name in UXML: `<ui:Label name="killsValue" text="0" class="h2" />`.
2. In the presenter (or `ShellController`), grab it once in the constructor or `Bind()`:
   ```csharp
   private readonly Label _kills;
   // in the constructor:
   _kills = Ui.Q<Label>(page, "killsValue");
   ```
3. Set it in that presenter's `Refresh()`, which runs whenever game data changes:
   ```csharp
   _kills.text = Fmt.Number(_ctx.Model.Coins);       // plain: 12,345
   UiTween.Count(_kills, _ctx.Model.Coins, Fmt.Number); // animated count-up
   ```

Number formats in `Util/Fmt.cs`: `Fmt.Number(12345)` → `12,345`, `Fmt.Short(12345)` → `12.3K`, `Fmt.Clock(75)` → `1:15`.

### 6.3 Change a style from C#

Prefer **adding or removing a class** over setting colours in code, so the look stays in USS:

```csharp
element.EnableInClassList("pill--red", hp < 0.35f);  // add when true, remove when false
element.AddToClassList("tab--active");
element.RemoveFromClassList("tab--active");
```

Then style `.pill--red` in USS.

### 6.4 Create elements from C# (lists)

Lists that change, like stage rows and perk rows, are built in C# with the helpers in `Util/Ui.cs`:

```csharp
VisualElement row = Ui.El("card", "perk-row");       // a box with these classes
row.Add(Ui.Text("FIREWALL", "stat-row__name"));      // a label
row.Add(Ui.Icon("icon--lock"));                      // an icon
Button b = Ui.Btn("BUY", () => DoSomething(), "btn", "btn--go", "btn--sm");
row.Add(b);
list.Add(row);
```

To change how those rows look, edit their classes in `Shell.uss` (`.perk-row`, for example). To change what's in them, edit the presenter. `OsTabPresenter.Refresh()` builds the perk rows, for example.

Where the main lists are built:

| What | Built in | Styled by |
| --- | --- | --- |
| Campaign stage rows (with "BEST 8:42 · PAR 9:10") | `CampaignTabPresenter.BuildStageRow` and `TimeLine` | `.stage-row`, `.stage-row__time`, `.stage-row__time--under` (best beat par) |
| Bottom stage track (all 10 stages) | `ShellController.RefreshHubStrip` | `.path-node`, `.path-link`; the smaller 10-stage size is `.stage-path--long` |
| Squad orders rows | `SquadTabPresenter.Refresh` using `OrdersUi.Build(..., compact: false)` | `.orders-row`, `.orders`, `.orders__priority` |
| Orders in the run panel | `RunPanelPresenter.Update` using `OrdersUi.Build(..., compact: true)` | `.orders--compact` |
| Results time tile and NEW BEST | `ShellController.OnRunEnded` | `.reward-tile`, `.reward-tile__value--under`, `.results-newbest` |

The words on the orders controls (stance names, tooltips like "Shooters first (spyware).") are all in `Views/OrdersUi.cs`.

### 6.5 Animations

`Util/UiTween.cs` has ready-made animations. They all ignore game pause and speed:

| Call | Effect |
| --- | --- |
| `UiTween.Pop(e)` | scale in from small (things appearing) |
| `UiTween.Punch(e)` | quick bounce (reward, purchase) |
| `UiTween.Shake(e)` | side-to-side shake (error, hit) |
| `UiTween.Fade(e, show)` | fade in or out |
| `UiTween.SlideIn(e)` | slide in from the right |
| `UiTween.Count(label, to, Fmt.Number)` | number counts up to a value |
| `UiTween.Fill(bar, 0.75f)` | progress bar fills to 75% |
| `UiTween.Pulse(e)` / `UiTween.Bob(e)` | gentle looping breathe / float |
| `UiTween.FloatAway(e)` | rise and fade (damage numbers, +coins) |

### 6.6 Add a hotkey

Hotkeys are in `ShellController.cs`, in the `Update()` method, using `Input.GetKeyDown(KeyCode.X)`. Copy an existing line, for example the one for `KeyCode.S` (run speed). Then update the table in `README.md`.

---

## 7. Bigger changes

### 7.1 Add a new section to a tab

1. Add the UXML to the tab file, for example `Layouts/Tabs/SquadTab.uxml`. Copy an existing `section-head` block and a list container with a new `name`.
2. In the tab's presenter (`Views/SquadTabPresenter.cs`), grab the container in the constructor and fill it in `Refresh()` (see 6.2 and 6.4).

### 7.2 Add a new pop-up (modal)

The easiest way is to copy one:

1. Copy `Layouts/Modals/Settings.uxml` to `Layouts/Modals/MyPopup.uxml`. Rename the root element's `name` and its buttons' names.
2. In `Layouts/Shell.uxml`, register it at the top next to the others:
   `<ui:Template name="MyPopup" src="Modals/MyPopup.uxml" />`
   Then place it where the other modals are placed (search `Settings` in that file and copy that `<ui:Instance ...>` line).
3. In `ShellController.cs`, search for how `Settings` is opened and closed (`OpenSettings`), and copy that pattern for your pop-up.

### 7.3 Add a new tab

This touches several files, so take it slowly:

1. `Layouts/Tabs/MyTab.uxml`: copy `OsTab.uxml` and change its root `name` (for example `myPage`).
2. `Layouts/Shell.uxml`:
   - Add `<ui:Template name="MyTab" src="Tabs/MyTab.uxml" />` at the top.
   - Add a tab button next to `tabCampaign` (copy the whole `<ui:Button name="tabCampaign" ...>` block, name it `tabMy`).
   - Add the page instance next to where `CampaignTab` is instantiated.
3. `Model/ShellTypes.cs`: add `My = 4` to `enum ShellTab`.
4. `Views/MyTabPresenter.cs`: copy `OsTabPresenter.cs`, rename the class, keep a `Refresh()` method.
5. `ShellController.cs`, by searching for `_campaign` and `tabCampaign` and doing the same for yours:
   - Add `tabMy` to the `_tabs` array.
   - Create the presenter where the others are created.
   - Add `case ShellTab.My: _my.Refresh(); break;` in `RefreshTab`.
   - Optionally add key `5`: in `Update()`, the loop that calls `SwitchTab((ShellTab)i)` runs over the 4 tabs, so raise its count to 5.

---

## 8. If something breaks

| Symptom | Likely cause / fix |
| --- | --- |
| Whole screen blank | `Ui.Q` couldn't find a named element (red error in Console names it). Undo the rename, or update the C# string. A UXML syntax error (unclosed tag) also does this. Check the Console. |
| Style change does nothing | A more specific rule further down `Shell.uss` overrides it. Use the **UI Toolkit Debugger** to see which rule wins, and edit that one. Rules lower in the file win when they're equally specific. |
| Yellow USS warning in Console | Invalid value or typo. It gives the line number. Common causes: missing `px`, missing `;`, CSS-only features. |
| Text shows as empty boxes | The font lacks that character. Use another character or font (3.3). |
| Button doesn't react | It has no `clicked +=` in C# (6.1), or something with normal picking sits on top of it. Give overlays `picking-mode="Ignore"`. |
| Button text squashed when it has an icon inside | Known UI Toolkit quirk. `Ui.FixBadgedButtons` handles it, and `Ui.SetText(button, "text")` sets text safely. |
| Things appear but are tiny or zero height | Flexbox collapsed them (section 5). Add `flex-shrink: 0` or a height. |
| Game view jumps back to the title after saving USS | Normal during Play mode (Unity rebuilt the UI). Pick the slot again. |
| Want to start over with clean saves | Stand-in model: **CTRL-ZED ▸ Idle Shell ▸ Reset Stub Saves**. Real game: delete `profile_slot1.json`–`profile_slot3.json` in the game's save folder, `Application.persistentDataPath` (on Windows `%USERPROFILE%\AppData\LocalLow\<company>\<product>`). |
| Want to try UI changes without touching real saves | **CTRL-ZED ▸ Idle Shell ▸ Use Stand-in Model**. Switch back with **Use Real Game Model**. |
| Want to change an onboarding tip | Edit its text in `ShellController.cs`, in `StartTour` (first-game tour) or `MaybeStartTabIntro` (first visit to a tab). |
| The scene itself is broken | **CTRL-ZED ▸ Idle Shell ▸ Create Scene** rebuilds `Assets/Scenes/IdleShell/IdleShell.unity` (it asks before replacing). It only rebuilds the scene: your UXML and USS are untouched. |
| Anything else | `git diff` shows what you changed. `git checkout -- <file>` throws away changes to one file. `git stash` sets all changes aside. |

---

## 9. The design source

The look comes from the Figma file **"CTRL-ZED Redesign"**, page **"Redesign v2 · Idle (GDD)"** (10 screens at 1600×900). When adding something new, copy colours from `Tokens.uss` and fonts from section 3.3 so it matches:

- **Lilita One:** headings, buttons, tabs, stat names, big numbers
- **Baloo 2 ExtraBold:** stat values and counters
- **Baloo 2 Bold:** everything else
- Thick dark outlines (`var(--outline)`), chunky bottom border on buttons, rounded corners (`var(--radius-md)`)
