---
type: How-To
title: "How-to recipes"
description: "Recipes for changing rendering, adding themes, extending the binding, adding shells, in-world terminals, terminals on the Flat Terminal part, theming, layouts, startup commands and deploying."
tags: [how-to, themes, shells, in-world, parts, layouts]
---

# How-to Recipes

## Changing terminal/rendering behavior
- Frame production / cell mapping: `src/purrTTY.Terminal/Ghostty/GhosttyTerminalSurface.cs`
- Drawing: the grid is built and drawn by TerminalKit (`libs/TerminalKit/`; design in
  [text-renderer.md](text-renderer.md)). Cell layout, glyph choice, decorations and the cursor:
  `TerminalKit.Text/Grid/GridBuilder.cs` (`GridStyle` for per-frame appearance inputs); box drawing,
  blocks, Braille and Powerline: `TerminalKit.Text/Sprites/`; font fallback order:
  `TerminalKit.Text/Fonts/FontSet.cs`; shaders and pipelines: `TerminalKit.Brutal/`. purrTTY's wiring:
  `src/purrTTY.Display/Rendering/` (`TerminalText`, `TerminalGpu`, `TerminalGridView`) and the grid call
  in `TerminalWindow.Render`. TerminalKit changes are tested in `libs/TerminalKit/tests/`
  (`dotnet test libs/TerminalKit/TerminalKit.slnx -c Release`) and use the `terminalkit` commit scope.
- Window/tab/chrome behavior: `src/purrTTY.Display/Ghostty/TerminalWindow.cs`; keyboard/mouse/
  clipboard input: `TerminalWindow.Input.cs` (same class — partials)
- Add a backend integration test in `purrTTY.Terminal.Tests` and run it.

## Adding or changing themes
- Bundled color schemes: drop an alacritty-style TOML into `src/purrTTY.GameMod/TerminalThemes/`.
- Format/parsing: `src/purrTTY.Display/Theming/ThemeTomlFormat.cs`; discovery: `ThemeCatalog.cs`.
- User themes are written to `<config>/.purrTTY/themes/` by the Save Current As... menu action.

## Extending the engine binding
1. Add the native P/Invoke in `vendor/Ghostty.Vt/src/Native/` (check the declaration in the release's `include/ghostty/vt/*.h` and that the symbol is exported: `nm -gU artifacts/natives/libghostty-vt-<version>/osx-arm64/libghostty-vt.dylib`).
2. Wrap it in the relevant `Ghostty.Vt` class (mark purrtty additions clearly).
3. Surface it through `ITerminalSurface`/`TerminalFrame` if the frontend needs it.

## Adding a custom shell
1. Implement `ICustomShell` (or inherit `BaseLineBufferedShell`) in `purrTTY.CustomShells`.
2. Ensure metadata + a stable shell ID; verify discovery via `CustomShellRegistry`.

From **another mod**: import the exported contract assemblies (see the Custom shells section in
[code-navigation.md](code-navigation.md)), call `CustomShellRegistry.Instance.RegisterShell(id, factory)`
at mod init — registration probe-instantiates and disposes one instance, so the shell ctor must
be trivial and Dispose safe on a never-started instance — and the shell appears in the New Tab /
New Window menus automatically (live registry enumeration, no purrTTY change needed).

## Theming a specific terminal (the Theme dialog)
- Open via the **"Theme…"** menu item (`ThemeDialog`, `src/purrTTY.GameMod/UI/ThemeDialog.cs`).
- The **target picker** (a `FilterCombo` over `TerminalTargetRegistry.All`, defaulting to the focused
  terminal) chooses which terminal — 2D window **or** in-world instance — every edit below applies to.
- A theme is the whole appearance **bundle** (`ThemeDefinition`): palette + font family/size + the
  three opacities + cursor/border/lock/hot-zone. "Save Current As…" snapshots the full bundle into a
  user theme TOML; applying a palette/font/opacity edit calls `target.ApplyTheme(...)`.
- 2D edits also persist as the new-window defaults (via the controller); in-world edits are live-only
  (session). To add appearance state to the bundle, extend `ThemeDefinition` + `ThemeTomlFormat` and
  set it in `TerminalWindow.SnapshotAsTheme`/`ApplyThemeOverrides`.

## Adding a bundled terminal font or fallback
- A family: put its files, named `<base>-Regular` / `-Bold` / `-Italic` / `-BoldItalic`, in
  `src/purrTTY.GameMod/TerminalFonts/` (`.iamttf` preferred: the extension keeps KSA from loading them as
  UI fonts; `.otf`/`.ttf` are found too), register it in `PurrTTYFontManager.InitializeFontRegistry`, add its
  license under `third-party-licenses/` and to `THIRD-PARTY-NOTICES.md`. `TerminalText` registers every
  family from the registry with the font engine.
- A fallback (searched after the chosen family, before system fonts): add it in `TerminalText.Create`
  with `engine.Library.AddFallback(path)`, in search order. Colour faces are preferred for emoji
  presentation wherever they sit in the list.

## Creating an in-world terminal
- Open via **"In-World Terminals…"** (`InWorldManagerUI`, `src/purrTTY.GameMod/InWorld/UI/InWorldManagerUI.cs`).
- The manager window has two **collapsible** sections: the instance **list** and a **New Terminal**
  create form.
- Create form (fixed-width label gutter): a unique **name**, a **shell** (`FilterCombo` over
  `ShellMenuCache.Current` + `CustomShellRegistry` — every registered shell appears automatically),
  fixed **cols×rows**, an **anchor mode** (radio, in the widget column): *Part* (tiered
  Vehicle→Part→optional SubPart pickers, resolved by `VehicleLookup`) or *Screen* (camera billboard),
  and a **theme**. Create → `InWorldTerminalManager.Create(record)` starts the shell, creates the
  world grid and registers the instance in the target registry.
- Instances are **session-only** (never persisted). The list is an ImGui **table** (name with a
  trailing `*` when focused / `cols x rows` / **Focus** / **Config** / red **Destroy**). **Config**
  opens a **separate per-terminal window** (several can be open at once), independent of the manager's
  visibility: a **Configure** section (live rename + theme + the three **opacity** sliders, plus a
  **live grid resize** — the grid rebuilds and the shell reflows via a PTY resize, no restart) and a **Placement** section, both collapsible, with a footer of
  half-width **Done** / red **Destroy** buttons. Set `PURRTTY_INWORLD=1` to auto-create one default
  instance on load (dev convenience).
- **Focusing:** a *Part* terminal is focused (and forwards app-mouse) by **clicking its quad**
  (nearest ego-space ray hit wins). A *Screen* billboard is **focus-from-menu** (the list's **Focus**
  button) by default; tick **Click to focus (ray-pick)** in its **Placement** section to also let it be
  clicked like a part. The toggle round-trips through saved layouts (`BillboardClickToFocus`).
- Lifecycle rules when extending this: respect the deferred teardown (gotcha 25), the
  no-device-touch-at-shutdown rule (gotcha 26), and the per-instance cost (gotcha 27). Kitty images draw
  on in-world panels as in windows (`kitten icat`, `chafa -f kitty`; gotcha 23).

## Showing a terminal on a Flat Terminal part
- The **Flat Terminal (Landscape)** and **Flat Terminal (Portrait)** parts (purrTTY tag, also under
  Electrical; Charcoal and Beige variants each) are a 0.272 × 0.221 m surface-mount screen, about
  31 mm deep, turned either way. A small red triangle inlaid in the top border, barely proud of it, points down at the
  screen so you can tell which way is up in the editor. Place them like any surface part. Both are
  XML over the same meshes, textures and sub-parts (`Bezel`, `Screen`, `Marker`, `StatusLight`): the
  portrait part turns the bezel a quarter and moves the marker and light.
- The status light is a native `PowerConsumer` light (`PowerSwitch`, 10 W): green when on, red when
  switched off or out of power. KSA leaves a switched-off light dark; `Patches/StatusLightPatch.cs`
  turns that red for parts whose id starts with `purrTTY_FlatTerminal`. The switch does not (yet)
  start or stop a terminal. Its assets are in `parts/flat-terminal/` (`FlatTerminal.xml`, the GLB and textures;
  the Blender source and how to rebuild it are in `parts/flat-terminal/Art/README.md`).
- The quickest way is the menu's **Create In-Game Terminal…**
  (`InWorld/UI/InWorldManagerUI.ScreenTerminal.cs`): pick the **Craft** (crafts with a screen part,
  the controlled one first), one of its **Screens** (numbered in part order with their size, and the
  name of any terminal already on it; the first free one is preselected), the **Terminal** (every
  shell and game shell New Tab offers, from `BuildShellList`) with an optional startup command, the
  **Theme**, and **Columns**. **Rows** follow the screen's shape by default (`PanelFit.RowsToFill`
  with the theme's cell size from `InWorldTerminalRenderer.CellSizeFor`), so the grid fills the
  screen with no bars; untick it to set rows yourself (the grid then keeps the font's proportions
  with background bars). Create makes a *Part* terminal with `FitScreen` set.
- `FitScreen`: every frame `InWorldQuad` re-seats the panel on the screen (`TerminalScreen.Fit`):
  no offset or rotation and the screen's `ScaleTotal` X/Y as its size, so it fills the screen
  exactly, follows the part's scale from the vehicle editor, and its top is always the screen's +Y,
  the edge with the red marker, however the part is mounted or turned. The screen opening has square
  corners and is exactly the panel size, so nothing is clipped.
- In **In-World Terminals…**, choosing *Part*, the vehicle, and the Flat Terminal as the **Part**
  does the same: the **Sub-part** switches to its `Screen` and the terminal fills it. In a
  terminal's **Placement**, picking a screen does the same, and **Fill the screen** turns
  `FitScreen` on or off (off keeps the current placement for manual edits; the offset, rotation and
  size rows are read-only while it is on).
- Copies of one part on a craft share its id (the vehicle editor names parts after their template),
  so a part anchor is the id plus its index among parts with that id (`TargetPartIndex`,
  `VehicleLookup.FindPart`); the pickers label copies `#2`, `#3`, and layouts save it as
  `part_index` next to `fit_screen`.
- How it binds (`InWorld/TerminalScreen.cs`): a purrTTY screen is any placed sub-part whose template is
  `purrTTY_Screen_SubPart`. Its frame is the panel's frame (x right, y up, z out of the glass, origin
  at the panel centre, the glass 1.5 mm behind), and its placement `Scale` X/Y is the panel's size in
  metres. `TerminalScreen.Fit` copies that into the record, so a terminal binds to any part that
  places the screen, including another mod's.
- To give your own part a screen, place it in the part's `SubParts`, at the panel's centre, rotated so
  its z axis points out of the screen, with `Scale X="<width m>" Y="<height m>" Z="1"`. The Flat
  Terminal's placement (`Position Z="-0.0285"`, `Rotation X="3.14159265" Z="-1.57079633"`) is an
  example for a part whose screen faces part -Z with its top towards part -X.
  `FlatTerminalPartAssetTests` (purrTTY.Display.Tests) checks the shipped XML, GLB and that rotation
  offline.

## Making an in-world terminal see-through
- The quad honors the theme's **three opacities** so the 3D world shows through, like a 2D window.
  Lower any of **Background** / **Foreground** / **Cell background** opacity below 100%:
  - **Live**, per instance: the **Configure** section of a terminal's **Config** window (opened from
    "In-World Terminals…") has three opacity % sliders. Edits apply instantly and are **session-only**
    (not persisted).
  - **Via a theme**: apply (or save) a theme whose `[window]` table sets `background_opacity` etc.;
    applying it to the in-world target carries the values in. `BackgroundOpacity` is the dominant
    "how see-through is the whole panel" knob.
- It works through `GridStyle`: the grid's background fill carries `BackgroundOpacity`
  (`FillOpacity`), cell backgrounds `CellBackgroundOpacity` and text `ForegroundOpacity`, and
  TerminalKit's premultiplied-alpha world pipeline blends the result over the scene. To change or extend
  the compositing, read **gotcha 28** first.
- Panel colours should match the same theme in a 2D window whatever KSA's exposure or tone mapper.
  If they are washed out or tinted, check that `KsaSceneOutput` still reads KSA's tone mapping and
  that `SceneToneCurve` matches KSA's `Tonemapping.glsl` (a KSA update can change either). `Brightness`
  (default 1; for now only through the `purrtty.world` agent command, see [game-tests.md](game-tests.md))
  only dims. Gotcha 42.

## Saving, loading, and editing a terminal layout (a set)
- Open via the **"Layouts…"** menu item (`LayoutManagerUI`, `src/purrTTY.GameMod/Layouts/UI/LayoutManagerUI.cs`).
- **Save current as…** names the live terminals (2D windows + in-world instances) and writes one TOML
  file to `<config>/.purrTTY/layouts/<name>.toml`. Appearance is captured **by theme name** — custom
  colours/opacities persist only if first saved as a named theme (the Theme dialog).
- **Load** re-creates the whole set; a terminal whose name collides with a live one is **logged and
  skipped** (the rest still load — the banner shows "loaded N / skipped M"). **Tear down** removes a
  loaded set as a unit; **Delete** removes the file.
- **Edit** a saved layout: rename the layout, and per terminal rename / retheme / set the **startup
  command** / grid + anchor ids (in-world) or window geometry, or remove it. Editing changes only the
  saved file — live terminals are untouched until the layout is loaded again. Fine in-world placement
  (offset/rotation/size) is best tuned live in "In-World Terminals…", then re-saved.
- Data model + catalog: `src/purrTTY.Display/Layouts/` (`TerminalLayout`/`TerminalEntry`/`ShellSpec`,
  `LayoutCatalog`, `LayoutTomlFormat`). Orchestrator: `src/purrTTY.GameMod/Layouts/LayoutManager.cs`
  (`Apply`/`CaptureCurrentAs`/`TeardownSet`). There is **no auto-apply** — applying is always a user
  action. See gotchas 29–30 and `plans/TERM_MANAGER_PLAN.md`.

## Auto-running a command when a terminal starts
- Set a per-terminal **startup command** (`ProcessLaunchOptions.StartupCommand`). It is written to the
  shell as stdin (newline-terminated) right after the shell starts (`TerminalSession.InitializeAsync`).
  Works for every shell type, including the gatOS SSH custom shell, because the interactive login PTY
  is already up with its env (no SSH exec channel needed; no fixed sleep — the PTY line discipline
  buffers it until the shell reads it).
- Set it in the **In-World** create form ("Startup command" field) or per terminal in a saved layout
  (the Layouts editor / `startup_command` in the TOML). gatOS recipes:
  `cd /root/land-o-matic && cargo run --release` (landing-guidance TUI),
  `watch -n 0.2 cat /sim/vessels/active/telemetry` (zero-build telemetry).
- The In-World create form's "Startup command" field has a **History** dropdown on the row below it
  (a full-width filterable combo, `InWorldManagerUI.DrawStartupCommandInput`) listing the last 20
  distinct values typed there, most-recent first; picking one fills the field above. History is backed by
  `purrTTY.Display.Configuration.StartupCommandHistory`, persisted to
  `<config>/.purrTTY/startup-command-history.toml` — loaded once and cached in memory (the combo
  never touches disk while drawing), and rewritten only when a terminal is actually created with a
  non-blank startup command.

## Deploying the game mod
1. `dotnet build mods/purrtty/purrTTY.slnx -c Release` (repository root; the first build downloads the
   native libghostty-vt, see `build-and-test.md`) stages the complete mod
   folder at `artifacts/stage/purrTTY/` (recreated from scratch each build) and zips it to
   `artifacts/dist/purrTTY-<version>.zip`. The payload is declared in `purrTTY.GameMod.csproj`:
   every purrTTY DLL + `Ghostty.Vt` (project references), the shipped package DLLs (`Tomlyn`,
   `ModMenu.Attributes`, `Microsoft.Extensions.Logging.Abstractions`, `StbImageSharp` — the
   kitty-graphics image decoder), the `TerminalKit.*` DLLs, and the native libghostty-vt and fontstack
   (FreeType + HarfBuzz, downloaded from the release pinned in `natives/fontstack/FontStack.props`)
   for all three RIDs as `ModContent`.
   Delete any old `purrTTY/` folder in the game's mods dir and copy the staged one in (stale DLLs
   must never linger in the game's mod ALC). `0Harmony.dll`/`StarMap.API.dll` are deliberately
   **not** shipped — the StarMap loader supplies them. `THIRD-PARTY-NOTICES.md` +
   `third-party-licenses/` ship in the mod folder; keep both in sync with what actually ships.
2. Launch KSA; toggle the terminal with the configured hotkey (default F12).
