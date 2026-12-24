---
type: Validation Guide
title: Testing purrTTY in the game
description: How purrTTY is checked in the running game through the repository harness - its bridge commands (open a terminal, type, read the screen, find a column, point into the grid, place an in-world panel, write kitty images, report the text renderer and memory, read the game-profiler rows) and the terminal, htop, world, profiler, kitty and kittybrowser scenarios.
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
harness/ksa-agent --mod purrtty run profiler     # ~30 s, logs the measured costs
harness/ksa-agent --mod purrtty run kitty        # ~2 min
harness/ksa-agent --mod purrtty run kittybrowser # ~1.5 min, needs kb on the PATH and network
harness/ksa-agent stop
```

# Bridge commands

`src/purrTTY.GameMod/AgentCommands.cs` (compiled in through `harness/sdk/AgentHooks.props`; nothing is added to
the payload, and without the harness they are never called). They run on the main thread, which owns every
terminal surface.

| Command | Does |
| --- | --- |
| `purrtty.state` | `ready`, `visible`, the focused window, and every window with its tabs (title, shell type, custom shell id, session state, whether the process runs, pid, which tab is active). |
| `purrtty.open` | Opens a new window with `shell` `default` (the OS shell, as the menu's Default Shell) or `game` (Game Console) and shows the terminal; returns the window id. Optional `fill` (0.2 to 1) sizes it to that share of the game window, centered. The session starts in the background. |
| `purrtty.send` | Types `text` into a window's active tab, as input to the shell; `\n` is sent as Enter. |
| `purrtty.screen` | The active tab's text (screen and scrollback, read through libghostty-vt's selection formatter, so it also exercises that binding), its last `lines` non-empty lines, and `found` for a `contains` string. Clears the tab's selection. |
| `purrtty.point` | Where to point (`x`, `y`, ImGui units for `ui.pointer`) to reach a fraction `fx`, `fy` (0..1) of a window's grid, its `cols` and `rows`, and how many kitty `placements` the frame holds. For programs that draw their UI as images, where `purrtty.column` finds no text. |
| `purrtty.focus` | Gives a window keyboard and mouse focus, as a click on it would. |
| `purrtty.column` | Finds a column `header` (such as `MEM%`) in a window's frame and returns its cell (`row`, `col`), the point to give `ui.pointer` (`x`, `y`: the grid's origin plus the cell, in ImGui units), the numbers below it (`values`, `count`) and whether they are `sortedDescending`. A click lands only if the grid is drawn where the window's cell geometry says. |
| `purrtty.dialogs` | Opens (`open`: `theme`, `layouts`, `inworld`, `screen`, `hotkey`, or `config` with the in-world terminal's `name`; `tab` from 0) or closes (`close`: a dialog key, `hotkey` or `all`) purrTTY's console-style dialogs, and reports each one (`dialogs.<key>`: `visible`, `drawn` last frame, `tab`, `context`, and under `items` the centre of each control drawn last frame, in `ui.pointer` coordinates) plus the hot key modal (`hotkey`: `visible`, `capturing`, `items`). Layout rows are keyed by index (`Load0`, `Delete0`) and by the layout name's letters and digits (`Load_harnesslayout`). |
| `purrtty.world` | Places an in-world terminal as a camera billboard: `shell`, `distance`, `width`, `height` (metres), `yaw` (degrees, to see it at an angle), `cols`, `rows`, `depth` (depth-test against the scene instead of drawing on top), `brightness` (display brightness, default 1 = the theme's colours). Replaces the panel of the same `name` (default `Harness`); `remove` removes every in-world terminal. |
| `purrtty.worldScreen` | An in-world terminal's screen text, `found` for `contains`, its grid size in pixels, and optionally types `send` first. |
| `purrtty.render` | The text renderer's state: font engine and native versions, families, GPU renderer and hb-gpu, GPU bytes, pending buffer releases, the ImGui bridge's error and missing-context counts, the atlas sizes, glyph-store texels and in-world glyphs; kitty image textures (`imageCount`, `imageBytes`, `imageUploads`, `imageEvictions`, `imageStagingBytes`, `imagePoolBytes`, `imageBudgetBytes`); the device's memory (`deviceMemoryBytes`, `deviceBudgetBytes`, from VMA) and the process's (`workingSetBytes`, `gcHeapBytes`, `gcCommittedBytes`). `collect` runs a full GC first; `mark` remembers the memory figures, and later calls report their growth since then in `sinceMark`, so a scenario can bound it with a plain `max`. |
| `purrtty.profiler` | purrTTY's rows in the game's profiler ([Profiling](profiling.md)): `registered`, `error`, `recordingMainThread`, `recordingGpu` (only while View > Profiler is open), and under `cpu` (`windows`, `windowsDraw`, `inWorldFrame`, `inWorldInput`, `inWorldDraw`, `vt`, `text`) and `gpu` (`windows`, `inWorld`) each row's `name`, `last`, `average`, `frameAverage` (ms) and `frames`. |
| `purrtty.kitty` | Writes kitty graphics bytes into a window's (`window`) or an in-world panel's (`name`) output stream, as a program would print them (zlib raw RGBA, `q=2`, the cursor saved and restored): `show` a generated test image (`id`, `width`, `height`, `cols`, `rows`, `row`, `col`, `z`, `seed`), `delete` one (`d=I`, data freed), `clear` all (`d=A`), `churn` for `frames` frames (`mode` `update`: new pixels under one id; `new`: a new id each frame, deleting the one before), `status` of the churn job. No image tool needs to be installed. |

`window` (an id from `purrtty.state` or `purrtty.open`) picks a window; the default is the focused window, else
the newest. `purrtty.state` also gives each window its grid origin, cell size and grid quad count.

# Scenarios

`tests/game/scenarios/terminal.json`: opens an OS-shell window, checks the shell process runs, types
`echo purrtty""-ok` and finds `purrtty-ok` on the screen (the quotes keep the marker out of the echoed command
line; this assumes a POSIX shell, so it is written for macOS and Linux). Then opens a Game Console window, finds its
banner, runs the game's `help` and finds the line of help text that ends in "semicolon". It takes a picture of each
with the game UI shown. There is no mod `smoke.json`; the shared smoke test applies.

`tests/game/scenarios/dialogs.json`: works every purrTTY dialog with the bridge's pointer at the control centres
`purrtty.dialogs` reports, over a Game Console window: Theme's LOOK, BEHAVIOUR and MANAGE tabs and its close X;
Layouts, saving the open terminals as `harnesslayout` (typed with `ui.keys`) and deleting it; New Screen Terminal on
the spawned `flat-terminals-1` craft, whose Create Terminal button puts a terminal on its first screen; In-World
Terminals' two tabs; that terminal's Configure window, opened from the list, both tabs, closed by its X; the Toggle
Hot Key modal, Capture, Stop and Cancel. A picture of each (eleven). About 30 s. Do not move a real mouse over the
game window while it runs.

`tests/game/scenarios/htop.json`: runs htop in an OS shell, focuses the window, and sorts the process list by
clicking the `MEM%` and then the `CPU%` header with `ui.pointer`, at the point `purrtty.column` computes from the
drawn grid. It expects the column to be sorted descending after each click (htop's mouse reporting through
libghostty-vt), takes a picture of each, and expects no ImGui-bridge errors. Needs htop (`brew install htop`, or
the Linux package).

`tests/game/scenarios/world.json`: hides the game UI (in-world panels must keep ticking: they update at the
end of the frame, which runs with the UI hidden, not in `OnAfterGui`), places a Game Console billboard, finds its
banner, runs `help` and finds `warptonext` (the help's top scrolls off a 24-row panel). Then it photographs the
panel head-on at 4 m, turned 55 degrees, 10 m wide at 25 m, and depth-tested 30 m away behind the vessel, and
removes it. Judge the pictures by eye: text crisp at the angle and the distance, a bright panel (not grey and
see-through) in the HDR scene, and the vessel hiding the middle of the depth-tested panel.

`tests/game/scenarios/profiler.json`: checks the profiler rows. With View > Profiler closed nothing records;
with an OS-shell window and a Game Console billboard and the window opened (`reflect.call KSA.ProfilerUi
ToggleWindow`) every main-thread and GPU row must take time, idle and with `yes` printing flat out in the
window; with the UI hidden the in-world rows keep recording and the windows' stop. Its log lines are the
measured costs. About 30 s.

`tests/game/scenarios/kitty.json`: opens a Game Console window and marks the memory figures; shows two images
(one over the text, one at z = -1 under it), replaces one's pixels and deletes the other (the texture count must
drop at once); churns 300 frames under one id and 300 frames of new ids (at most a few textures, under 2 MB);
puts images on an in-world panel head-on, turned 55 degrees and 25 m away (mipmaps and anisotropic filtering),
churns 300 new ids there; removes the panel, clears the window and waits ~27 s, then expects zero textures,
staging and pooled bytes and no device-memory growth. Last, a soak: 1200 frames of a new 512x512 image every frame
from a fresh mark, after which the working set may grow at most 32 MB, the GC heap 16 MB and device memory 8 MB
(the run before it opens a window, makes panels and takes 1080p pictures, which move the working set by tens of
MB, so the leak bound is on the soak alone). Judge the pictures: images where placed and at their cell size, the
z = -1 image under the text, clean (no shimmer) at the angle and the distance.

`tests/game/scenarios/kittybrowser.json`: runs kittybrowser (`kb`, headless Chrome drawn with kitty graphics:
PNG layers, in-cell X/Y offsets, `a=p` re-placements, z below the text) in an OS-shell window opened with
`fill: 0.9` (90% of the game window, centered, so the grid does not depend on the display or a remembered window
size). Loads google.com, expects placements and textures, clicks the search box (`purrtty.point` at 43% down the
grid, measured with that window in a 1920x1080 game; another game window shape may miss it), types `kitty` (suggestions drop down) and presses Tab twice; then
news.ycombinator.com and a wheel scroll; then Hacker News on a 120x40 in-world panel. Ctrl+Q quits kb. Judge the
pictures against Ghostty: the whole page painted (backgrounds included), the search box focused after the click,
the text and suggestions after typing, the focus ring moved after the Tabs, and no splotches.
Without kb on the PATH the placement checks fail. On Windows kb draws only on the bundled ConPTY ([gotchas](gotchas.md),
45): on the system's, `kb doctor` finds neither kitty graphics nor sixel.

Since 2026-12-11 the config is read from the game's user-data folder (`Constants.DocumentsFolderPath`), which
StarMap's `-InstancePath` moves into the harness instance (`.harness/instances/<name>/.purrTTY/`), so harness runs
start from default settings and never touch the player's own `Documents/My Games/Kitten Space Agency/.purrTTY/`.
With a translucent theme (`BackgroundOpacity` < 1), windows left open by an earlier scenario show through later
pictures. That is the theme, not a drawing fault.

Kitty last run: 2026-12-06 on macOS arm64, KSA v2026.11.25.5949: all 112 steps passed in two consecutive runs in one game
(earlier versions without the soak passed twice before that); the soak ended at working set -0.1 MB, GC heap +0.5 MB, device +0; `chafa -f kitty` in an OS shell drew its
picture at its natural size from one upload.

Windows last run: 2026-12-24 on Windows 11 (build 26300), KSA 2026.12.16.6121, harness instance at 1920x1080: smoke 12/12, terminal
29/29, world 37/37, kitty 112/112, profiler 69/69, dialogs 179/179 and kittybrowser 62/62, log clean. htop stopped at its first check
because htop is not installed there. In a fresh game `world` photographs the default rocket, which stands farther off than the depth-tested panel, so that
picture shows nothing about depth: spawn `flat-terminals-1` first (done with a one-off scenario on 2026-12-24: the craft hides the panel, and its status
lights are green, and red with the portrait switched off).

Windows run on KSA 2026.12.7.6067: 2026-12-11 on Windows 11 (build 26300), harness instance at 1920x1080, profile
`low`: smoke 12/12, terminal 29/29, world 37/37, kitty 112/112 (end: 0 images, 0 bytes, staging 0, pool 0) and
profiler 69/69 steps passed; no `Harmony patch ... failed`, `in-world quad draw failed` or Vulkan validation
line in the log. Rerun after the config moved to `KSA.Constants.DocumentsFolderPath` and the menu moved into
StarMap's Mods menu: the same five pass with the same counts, `.purrTTY/purrtty.toml` is written inside the
harness instance (the player's Documents copy untouched), and Mods > purrTTY shows the full menu. By hand: `flat-terminals-1` loads (8 parts), "Create In-Game Terminal" lists its 3 screens and
puts a shell on one; status lights green when on, red with the portrait switched off. kittybrowser and htop were
not run. Rerun after every dialog moved to the game's console style: dialogs 179/179 (30 s), terminal 29/29 and
world 37/37.

Windows run before that: 2026-12-08 on Windows 11 (build 26300), the installed KSA v2026.11.25.5949, PowerShell 5.1 as the
default shell, kb 0.4.0: kittybrowser 62/62 with every page painted whole (Google's doodle included), terminal
29/29, kitty 112/112, world 37/37. kb also drew google.com from a WSL2 shell (`wsl.exe` typed into the PowerShell
window). htop and profiler were not run there.

Last run: 2026-12-06 on macOS arm64, KSA v2026.11.25.5949, with the TerminalKit grid renderer and the published
`fontstack-ft2.15.0-hb15.2.0` and `libghostty-vt-1.0.2` releases: terminal 29/29, htop 39/39 (`MEM%` read
11.4, 1.9, 1.5, ... and `CPU%` 38.8, 5.7, 3.7, ... after the clicks) and world 37/37 steps passed.
