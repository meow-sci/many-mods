---
type: Validation Guide
title: Testing purrTTY in the game
description: How purrTTY is checked in the running game through the repository harness - its bridge commands (open a terminal, type, read the screen) and the terminal scenario that opens an OS shell and a Game Console shell.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T13:20:00Z }
status: stable
---

# The harness for purrTTY

purrTTY's harness layer is `mods/purrtty/ksa-agent.json`: it builds `purrTTY.slnx` in Release and deploys
`artifacts/stage/purrTTY`. Build the native libghostty-vt first (`vendor/Ghostty.Vt/build-native.sh`, see
[Build and test](build-and-test.md)). The harness itself is described in `harness/docs/` and the root
[game test harness](../../../docs/test-harness.md) pointer.

```sh
harness/ksa-agent --mod purrtty launch --build
harness/ksa-agent --mod purrtty run terminal     # ~10 s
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

`window` (an id from `purrtty.state` or `purrtty.open`) picks a window; the default is the focused window, else
the newest.

# Scenarios

`tests/game/scenarios/terminal.json`: opens an OS-shell window, checks the shell process runs, types
`echo purrtty""-ok` and finds `purrtty-ok` on the screen (the quotes keep the marker out of the echoed command
line; this assumes a POSIX shell, so it is written for macOS and Linux). Then opens a Game Console window, finds its
banner, runs the game's `help` and finds the line of help text that ends in "semicolon". It takes a picture of each
with the game UI shown. There is no mod `smoke.json`; the shared smoke test applies.

Last run: 2026-12-06 on macOS arm64, KSA v2026.11.25.5949, libghostty-vt 1.0.2: smoke 12/12 and terminal 29/29
steps passed; both terminals drew over the flight scene.
