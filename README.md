# tarea

a retro terminal task manager built with rooms and cards.

![tarea screenshot](Assets/Screenshots/TareaMain.png)

tarea is a desktop kanban app with a crt aesthetic — monospace type, scanline overlays, typewriter effects, and a boot sequence. 
it runs on windows and macos. this is completely local and doesn't connect to the internet at all. 

---

## download

[windows](https://github.com/Villux-NV/_tarea/releases/latest/download/tarea-win-x64.zip) · [macos intel](https://github.com/Villux-NV/_tarea/releases/latest/download/tarea-osx-x64.zip) · [macos apple silicon](https://github.com/Villux-NV/_tarea/releases/latest/download/tarea-osx-arm64.zip)

---

## install

download the latest release for your platform:

- **windows** — `tarea-win-x64.zip`
- **macos (intel)** — `tarea-osx-x64.zip`
- **macos (apple silicon)** — `tarea-osx-arm64.zip`
> **windows note:** the app is not code-signed. if you see "windows protected your pc", click **more info**, then **run anyway**.

> **macos note:** the app is not code-signed. on first launch, macos will block it.  
> open terminal and run `xattr -cr /path/to/Tarea.app` then launch again.

unzip and run. no installer needed. data is stored in your local app data folder.

### updating

download the new zip and replace your old copy of the app. your rooms and cards are stored separately from the app, so they stay. the same first-launch warning can show up again.

---

## terminology

tarea uses a layered structure. here's how the hierarchy works:

| english | spanish | what it is |
|---------|---------|------------|
| home | casa | the top-level view — shows all your rooms |
| room | sala | a project or workspace that holds cards |
| topic | tema | a grouping within a room to organize cards by subject |
| card | ficha | a single task, note, or item |
| note | nota | a line item inside a card |

```
casa (home)
 └─ sala (room)
     └─ tema (topic)
         └─ ficha (card)
             └─ nota (note)
```

---

## rooms and cards

tasks live inside **cards**, cards live inside **rooms**. a room is a project, a card is a task. the home view shows all your rooms — click into one to see its cards.

<!-- clip: click into a room from casa, show cards inside -->

![rooms and cards](Assets/Screenshots/tarea-clickintocard.gif)

### topics

rooms can be divided into **topics** (temas) — named groups that keep related cards together.

- **+ add tema** at the bottom of a room creates a topic
- drag a card into a topic by its `///` handle, or pick a tema on the back of the card
- click a topic's title to rename it, or **×** to delete it (its cards become unassigned)
- cards without a topic sit at the top of the room, with no heading

a rail on the left side of the room shows a marker for each topic, plus **○** for the unassigned cards at the top. click a marker to jump there.

the marker positioning can be set in settings:
- **proportional** — markers sit at positions matching where the topic appears in the scrollable content
- **evenly spaced** — markers are distributed evenly along the rail regardless of content position

<!-- clip (cardnotedrag): drag cards, add a tema, drag two cards into it, assign a tema on the back of a card -->

![organizing cards into topics](Assets/Screenshots/tarea-cardnotedrag.gif)

<!-- clip (topicmarker): switch the marker positioning between proportional and evenly spaced -->

![topic markers](Assets/Screenshots/tarea-topicmarkers.gif)

### card types

cards aren't one-size-fits-all. tarea ships with two built-in types and lets you create your own:

**task** — the default. shows title, status, urgency, and due date.  
**note** — a lightweight card with no title, status, or tracking — just notes.

pick the type from the dropdown next to **+ add nota**.

the **custom card type builder** in settings (**+ new type**) lets you create new types by toggling which features are visible:
- status (with an option to lock it to a single static status)
- urgency
- due date
- title

a live preview shows the front and back of the card as you configure it.

<!-- clip: settings > + new type, name it, toggle a few features so the preview changes, save, then add a card of that type in a room -->

![card types](Assets/Screenshots/tarea-cardtypes.gif)

### status cycling

click a card's status badge to cycle through your statuses. the default order is **todo → wip → done**, and any custom statuses join the cycle.

### hiding done cards

a done card can be hidden. it collapses to a small `[x]` icon in the bottom bar of the room; click the icon to bring it back. hidden cards stay hidden after a restart.

- **by hand** — flip a done card with **⟲** and click **hide**
- **automatically** — turn on **auto-hide cards when done** in settings and choose a delay. turning it on also hides cards that are already done

<!-- clip (hide): hide and unhide from the bottom bar, hide from the back of a card, then auto-hide from settings -->

![hiding done cards](Assets/Screenshots/tarea-cardhide.gif)

### custom statuses

you can create custom statuses beyond the default todo / wip / done with **+ new status**. each one gets a name and a color swatch. custom statuses count as work in progress.

drag the statuses under **status order** to change the order they cycle in. cards using a card type with **static status** stay locked to the status you choose.

the default status labels (todo, wip, done) are also editable — rename them to whatever fits your workflow.

<!-- clip (cardstatus): create a status, drag it in the status order, cycle a card through it -->

![custom statuses](Assets/Screenshots/tarea-cardstatus.gif)

### urgency tinting

cards have a four-level urgency system: **none, low, medium, high**. higher urgency adds a subtle background tint to the card face, making urgent tasks visible at a glance without breaking the aesthetic.

the tint colors for each level are customizable in settings using ARGB hex values — the alpha channel controls subtlety.

<!-- clip: cycle through urgency levels on a card, show the background tint changing -->

![urgency](Assets/Screenshots/tarea-duedateurgency.gif)

### due dates

cards can have a due date. a configurable warning threshold (1, 3, or 7 days) highlights approaching deadlines.

### notes

each card has its own note list. notes support selection, inline editing, and drag reordering.

**long-press** a note to cross it out without deleting it.  
**drag** notes between cards to reorganize across tasks.

<!-- clip (dragcrossoutnote): drag a note from one card to another, then long-press to cross it out -->

![notes demo](Assets/Screenshots/tarea-dragcrossoutnote.gif)

---

## settings

### appearance

#### themes

three built-in presets plus a full custom palette editor.

**rose** — the default. rose text on near-black  
**amber** — monochrome phosphor monitor  
**integrale** — inspired by the lancia delta hf

the custom editor exposes all eight palette keys with live preview. save and name as many custom themes as you want.

<!-- clip: switch between rose, amber, integrale in settings, then tweak a custom color -->

![themes](Assets/Screenshots/tarea-settingstheme.gif)

#### font

customize the font family and size used throughout the app.

#### card dimensions

adjust the default card width and height to fit your screen and workflow.

### cards

- **card types** — create and edit types (see above)
- **due date warning threshold** — 1, 3, or 7 days
- **urgency tint colors** — one color each for low, medium, and high
- **topic marker positioning** — proportional or evenly spaced

### status

- **default status for new cards**
- **status labels** — rename todo, wip, and done
- **status order** — drag to set the cycle order, or add a new status

### behavior

- **confirm on delete** — require confirmation before deleting rooms or cards (separate toggles for each)
- **auto-hide cards when done** — hide cards when they reach done, with a configurable delay
- **auto-sort crossed-out notes** — move crossed-out notes to the bottom of the note list
- **hold to cross out** — set how long you need to press a note before it crosses out
- **boot sequence** — toggle the terminal startup animation on launch

### animations

the retro layer is built from individual effects, each with its own toggle:

- **scanlines** — horizontal line overlay
- **vignette** — darkened edges
- **card hover scale** — cards grow slightly on mouseover
- **done pulse** — green flash when a card completes
- **smooth card hide** — animated collapse when a card is hidden
- **footer typewriter** — text reveals character by character on navigation

there's a master animations toggle to turn everything off at once.

### keyboard shortcuts

all shortcuts are rebindable in settings. the full shortcut system can be enabled or disabled with a master toggle.

| default | action |
|---------|--------|
| `n` | quick add card/room |
| `s` | open settings |
| `esc` | go back |
| `1`–`9` | jump to a room from casa |
| `↑` `↓` | scroll the page |

### data

- **data path** — shows where your data is stored on disk
- **open data folder** — quick access to the data directory
- **export to markdown** — export all rooms and cards to a structured markdown file

---

## export

export all rooms and cards to a structured markdown file. statuses map to checkboxes, crossed-out notes render as strikethrough, and metadata (due dates, urgency) is preserved.

```markdown
# project name

## TODO
- [ ] card title
  - note one
  - ~~crossed out note~~
  due: 2026-09-15 | urgency: high
```

---

## build from source

```
git clone https://github.com/Villux-NV/_tarea
cd _tarea
dotnet build
dotnet run
```

requires [.net 8 sdk](https://dotnet.microsoft.com/download/dotnet/8.0).

debug builds have a test mode that uses separate data, so your own notes aren't touched:

```
dotnet run -- --test            # keeps test data between runs
dotnet run -- --test --fresh    # starts again from the starter room
```

---

## stack

c# / .net 8 / avalonia ui / communitytoolkit.mvvm
