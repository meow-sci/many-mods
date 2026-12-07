---
type: Design
title: purrTTY architecture
description: The three-layer design (ImGui frontend drawing with TerminalKit, renderer-neutral backend, vendored libghostty-vt binding), project dependencies, named terminals, in-world terminals and layouts.
tags: [architecture, design, libghostty, terminalkit, in-world, layouts]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

purrTTY delegates all VT emulation to libghostty-vt through the vendored, owned `Ghostty.Vt` binding
(it no longer ships its own emulator) and owns three layers on top of it. Moved here from the mod's
`AGENTS.md` unchanged.

# Architecture — three clean layers

```
FRONTEND   purrTTY.Display (ImGui)          — GhosttyTerminalController + TerminalWindow + Rendering/ (TerminalKit grid)
   │  consumes TerminalFrame (OUT) / drives ITerminalSurface (IN) — NO engine types cross this seam
BACKEND    purrTTY.Terminal (headless, renderer-neutral)
   │  ITerminalSurface + TerminalFrame + GhosttyTerminalSurface + OSC sidecar + sessions
BINDING    vendor/Ghostty.Vt (vendored, owned, net10)  — Terminal/RenderState/encoders + purrtty extensions
NATIVE     artifacts/natives/libghostty-vt-<version>/<rid>/ — the repository's libghostty-vt release (natives/libghostty-vt/), downloaded by the build (osx-arm64, win-x64, linux-x64)
```

The **renderer-neutral seam** is the heart of the design: the backend produces a `TerminalFrame`
snapshot (rows of pre-resolved cells, cursor, scrollbar, colors) and accepts commands/events via
`ITerminalSurface`. **No ImGui/Vulkan/KSA types cross this boundary.** The frame types live in
`TerminalKit.Model` (`libs/TerminalKit`), which both sides reference.

Terminal text is not drawn with ImGui: the frontend hands each frame to
[TerminalKit](../../../libs/TerminalKit/README.md), a standalone FreeType + HarfBuzz text engine and
Vulkan grid renderer (natives from `natives/fontstack`). 2D windows queue the grid as an ImGui
draw-list callback; in-world panels draw it straight into the scene with hb-gpu outlines. ImGui still
draws window chrome; kitty images are TerminalKit grid quads too, and terminal fonts are not in the
ImGui font atlas. See
[Text renderer](text-renderer.md).

## Project dependencies

```
purrTTY.Logging
vendor/Ghostty.Vt              # vendored libghostty-vt binding (+ native lib) — MIT, see its README
libs/TerminalKit               # standalone: TerminalKit.Model (frame types), .Text (fonts/shaping/atlases/
                               #   GridBuilder; fontstack natives), .Brutal (Vulkan renderer, ImGui bridge)
purrTTY.CustomShellContract    # ICustomShell, CustomShellRegistry, WellKnownShellEnvironment (namespace purrTTY.Core.Terminal)
purrTTY.CustomShells           # GameConsoleShell — refs CustomShellContract + KSA DLLs ONLY (deliberately
    │                          #   no purrTTY.Display: shell config arrives via launch-option env vars)
purrTTY.Pty                    # in-game PTYs for kFS programs: GamePty rings + line discipline, PtyRegistry,
                               #   PtyModeScanner — no other refs (no game, no emulator)
purrTTY.Kfs                    # the kFS extension: x_ services (x_pty_ among them), purr verbs, headers, examples
    │  refs purrTTY.Pty + purrTTY.Logging (+ KSA DLLs)
purrTTY.Terminal               # BACKEND: surface + sessions + RELOCATED PTY layer (Pty/) + Pty/InGame/ (GamePtySession)
    │  refs vendor/Ghostty.Vt + TerminalKit.Model + purrTTY.CustomShellContract + purrTTY.Logging + purrTTY.Pty
    └── purrTTY.Terminal.Tests (NUnit integration tests)
purrTTY.Display                # ImGui FRONTEND: refs purrTTY.Terminal + TerminalKit.Brutal (+ .Text through it) + KSA DLLs
    └── purrTTY.Display.Tests  (pure-logic theming/config tests — no ImGui)
purrTTY.GameMod                # final mod DLL: refs Display + CustomShells; StarMap hooks + Harmony patches
```

> The PTY/process layer was relocated out of the retired `purrTTY.Core` project into
> `src/purrTTY.Terminal/Pty/` (its types keep the `purrTTY.Core.Terminal` namespace, which is shared
> with `CustomShellContract`). There is no longer a `purrTTY.Core` project.

## Named terminals, per-target theming, and N in-world terminals

Every terminal — a 2D `TerminalWindow` **or** an in-world instance — is an
`INamedTerminal` (`src/purrTTY.Display/Ghostty/TerminalTargetRegistry.cs`) with a unique, case-insensitive
name in one process-wide `TerminalTargetRegistry`. Names are how the UI addresses terminals:

- **Theme dialog** (`src/purrTTY.GameMod/UI/ThemeDialog.cs`, menu **"Theme…"**) — a filtering target
  picker (defaulting to the focused terminal) selects which terminal each appearance edit applies to.
  A theme is a **complete bundle** (`ThemeDefinition`): palette + font family/size + the three
  opacities + cursor/border/lock/hot-zone. This replaced the old scattered theme/font/opacity menus.
- **In-world manager** (`src/purrTTY.GameMod/InWorld/UI/InWorldManagerUI.cs`, menu **"In-World
  Terminals…"**) — creates/lists/configures **N** independent in-world terminals, each with a name,
  shell, cols×rows (live-resizable in place — the shell reflows via a PTY resize, no restart),
  anchor (vehicle Part/SubPart or camera billboard), and theme.
- **Layouts manager** (`src/purrTTY.GameMod/Layouts/UI/LayoutManagerUI.cs`, menu **"Layouts…"**) —
  saves/loads/edits/tears-down named **sets** of terminals (2D **and** in-world) as TOML files in
  `<config>/.purrTTY/layouts/`. Apply is **always user-initiated** (no auto-apply on game start); a
  terminal whose name collides with a live one is logged and skipped. Each terminal may carry a
  **startup command** (`ProcessLaunchOptions.StartupCommand`) typed into its shell on start — e.g. a
  gatOS flight-computer TUI. The data model + catalog live in `src/purrTTY.Display/Layouts/`; the
  orchestrator (`LayoutManager`) + dialog live in `src/purrTTY.GameMod/Layouts/`.

The in-world subsystem is a **thin coordinator + per-instance objects**: `InWorldTerminalManager`
(coordinator; owns `List<InWorldTerminalInstance>`, focus arbitration, the deferred-teardown queue,
and the render-postfix statics `Active`/`Instance`/`IsInputFocused`) over `InWorldTerminalInstance`
(dedicated shell + a TerminalKit world grid + an `InWorldQuad` placement each). The manager is driven
from two StarMap hooks and one patch: `OnAfterGui` (manager UI), `OnFrame`, from `[StarMapAfterOnFrame]`,
which ticks every instance's shell and grid, and `TickInput` (focus, picking and input, which need an
ImGui frame), from `InWorldInputPatch`, a postfix on `Program.OnDrawUiConsole`. The last two also run
while the game UI is hidden (F2), so the panels can be clicked and typed into then. An instance owns no GPU
object of its own: its grid's instance buffers come from the shared `TerminalGpu` renderer, which
retires them on dispose and frees them once no frame in flight uses them. In-world terminals are
**session-only** — created fresh via the dialog, never persisted as singletons (no `purrtty-inworld.toml`)
— though a **set** of terminals (2D and in-world) can be saved as a named **layout** and re-created
later via the Layouts manager (above). See the in-world lifecycle gotchas in
[docs/gotchas.md](gotchas.md) (deferred teardown mid-session vs. no-device-touch at shutdown).

A *Part* terminal can sit on a **screen**: any placed sub-part whose template is
`purrTTY_Screen_SubPart` (the shipped Flat Terminal part has one). Its frame is the panel's frame and
its placement scale is the panel's size, so `TerminalScreen.Fit` binds a terminal to it with no offset
or rotation; the manager dialog does this when a part with a screen is picked, and the **Create
In-Game Terminal…** window builds such a terminal from a craft + screen pick. With `FitScreen` set,
`InWorldQuad` re-seats the panel on the screen every frame, so it follows the part's scale and its top
is the screen's top (the red marker)
([How-to](how-to.md#showing-a-terminal-on-a-flat-terminal-part)).

## In-game PTYs: terminals for kFS programs

A kFS program has no process and no OS terminal, so purrTTY gives it **in-game PTYs**
(`purrTTY.Pty`): numbered byte pipes with a stdout ring, a stdin ring and a small line discipline,
which the program reaches through the `x_pty_` services (`purrTTY.Kfs/Runtime/PtyServices.cs`;
descriptors 0–2 are the vehicle's controlling PTY, `purr kfs tty n`). Each PTY has exactly **one
emulator**: `GamePtySession` (`purrTTY.Terminal/Pty/InGame/`) drains the stdout ring into a
`GhosttyTerminalSurface` once a frame and builds one `TerminalFrame`. Any number of **views** draw
that frame, tmux-client style: an in-world panel whose record has a `PtyId`
(`InWorldTerminalRenderer`'s PTY constructor) and the 2D `PtyWindow`. A view never owns a shell; it
draws the shared frame letterboxed at the PTY's size, sends its keys and clicks with its view tag
when it is focused, and draws a badge ("no program", "stalled", "PTY deleted"). Mouse coordinates
are reported at a canonical 10 x 20 cell so every view reports the same cell. The hub
(`PtyIntegration` in `purrTTY.GameMod/Kfs/`) follows the registry, ticks the sessions before the
in-world manager's frame, and renders the windows after the controller. The design and the
services are in [in-game PTYs](kfs/host/in-game-ptys.md).

In-world panels honor the theme's **three opacities** (faithful per-pixel transparency over the 3D
scene, like a 2D window): the grid's background fill carries `BackgroundOpacity`, cell backgrounds
`CellBackgroundOpacity` and text `ForegroundOpacity`, and TerminalKit's premultiplied-alpha pipeline
blends it over the scene. The scene is HDR and tone-mapped, so each panel's colours go through the
inverse of KSA's tone mapping, scaled by its `Brightness` (default 1: the theme's colours as in a 2D
window), and the main view draws them after bloom (gotcha 42). The grid keeps fixed cols x rows and the
font's proportions on the panel, centred, the bars filled with the background (`PanelFit`). Kitty images draw on in-world panels as
in windows. See gotcha 28 before touching the compositing.
