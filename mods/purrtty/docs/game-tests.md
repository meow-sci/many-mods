---
type: Validation Guide
title: Testing purrTTY in the game
description: How purrTTY is checked in the running game through the repository harness - its bridge commands (open a terminal, type, read the screen, find a column, place an in-world panel, report the text renderer) and the terminal, htop and world scenarios.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T20:10:00Z }
status: stable
---

# The harness for purrTTY

purrTTY's harness layer is `mods/purrtty/ksa-agent.json`: it builds `purrTTY.slnx` in Release and deploys
`artifacts/stage/purrTTY`. The harness itself is described in `harness/docs/` and the root
[game test harness](../../../docs/test-harness.md) pointer.

```sh
harness/ksa-agent --mod purrtty launch --build
harness/ksa-agent --mod purrtty run terminal     # ~10 s
harness/ksa-agent --mod purrtty run htop         # ~20 s, needs htop on the PATH
harness/ksa-agent --mod purrtty run world        # ~15 s
harness/ksa-agent stop
```

# Bridge commands

`src/purrTTY.GameMod/AgentCommands.cs` (compiled in through `harness/sdk/AgentHooks.props`; nothing is added to
the payload, and without the harness they are never called). They run on the main thread, which owns every
terminal surface.

| Command | Does |
| --- | --- |
| `purrtty.state` | `ready`, `visible`, the focused window, and every window with its tabs (title, shell type, custom shell id, session state, whether the process runs, pid, which tab is active). |
| `purrtty.open` | Opens a new window with `shell` `default` (the OS shell, as the menu's Default Shell) or `game` (Game Console) and shows the terminal; returns the window id. The session starts in the background. |
| `purrtty.send` | Types `text` into a window's active tab, as input to the shell; `\n` is sent as Enter. |
| `purrtty.screen` | The active tab's text (screen and scrollback, read through libghostty-vt's selection formatter, so it also exercises that binding), its last `lines` non-empty lines, and `found` for a `contains` string. Clears the tab's selection. |
| `purrtty.focus` | Gives a window keyboard and mouse focus, as a click on it would. |
| `purrtty.column` | Finds a column `header` (such as `MEM%`) in a window's frame and returns its cell (`row`, `col`), the point to give `ui.pointer` (`x`, `y`: the grid's origin plus the cell, in ImGui units), the numbers below it (`values`, `count`) and whether they are `sortedDescending`. A click lands only if the grid is drawn where the window's cell geometry says. |
| `purrtty.world` | Places an in-world terminal as a camera billboard: `shell`, `distance`, `width`, `height` (metres), `yaw` (degrees, to see it at an angle), `cols`, `rows`, `depth` (depth-test against the scene instead of drawing on top), `brightness` (default 4). Replaces the panel of the same `name` (default `Harness`); `remove` removes every in-world terminal. |
| `purrtty.worldScreen` | An in-world terminal's screen text, `found` for `contains`, its grid size in pixels, and optionally types `send` first. |
| `purrtty.render` | The text renderer's state: font engine and native versions, families, GPU renderer and hb-gpu, GPU bytes, pending buffer releases, the ImGui bridge's error and missing-context counts, the atlas sizes, glyph-store texels and in-world glyphs. |

`window` (an id from `purrtty.state` or `purrtty.open`) picks a window; the default is the focused window, else
the newest. `purrtty.state` also gives each window its grid origin, cell size and grid quad count.

# Scenarios

`tests/game/scenarios/terminal.json`: opens an OS-shell window, checks the shell process runs, types
`echo purrtty""-ok` and finds `purrtty-ok` on the screen (the quotes keep the marker out of the echoed command
line; this assumes a POSIX shell, so it is written for macOS and Linux). Then opens a Game Console window, finds its
banner, runs the game's `help` and finds the line of help text that ends in "semicolon". It takes a picture of each
with the game UI shown. There is no mod `smoke.json`; the shared smoke test applies.

`tests/game/scenarios/htop.json`: runs htop in an OS shell, focuses the window, and sorts the process list by
clicking the `MEM%` and then the `CPU%` header with `ui.pointer`, at the point `purrtty.column` computes from the
drawn grid. It expects the column to be sorted descending after each click (htop's mouse reporting through
libghostty-vt), takes a picture of each, and expects no ImGui-bridge errors. Needs htop (`brew install htop`, or
the Linux package).

`tests/game/scenarios/world.json`: hides the game UI (in-world panels must keep ticking: they update in
`OnAfterFrame`, which runs with the UI hidden, not in `OnAfterGui`), places a Game Console billboard, finds its
banner, runs `help` and finds `warptonext` (the help's top scrolls off a 24-row panel). Then it photographs the
panel head-on at 4 m, turned 55 degrees, 10 m wide at 25 m, and depth-tested 30 m away behind the vessel, and
removes it. Judge the pictures by eye: text crisp at the angle and the distance, a bright panel (not grey and
see-through) in the HDR scene, and the vessel hiding the middle of the depth-tested panel.

The harness game reads your real purrTTY config (`~/Documents/My Games/Kitten Space Agency/.purrTTY/`): with
a translucent theme (`BackgroundOpacity` < 1), windows left open by an earlier scenario show through later
pictures. That is the theme, not a drawing fault.

Last run: 2026-12-06 on macOS arm64, KSA v2026.11.25.5949, with the TerminalKit grid renderer and the published
`fontstack-ft2.15.0-hb15.2.0` and `libghostty-vt-1.0.2` releases: terminal 29/29, htop 39/39 (`MEM%` read
11.4, 1.9, 1.5, ... and `CPU%` 38.8, 5.7, 3.7, ... after the clicks) and world 37/37 steps passed.
