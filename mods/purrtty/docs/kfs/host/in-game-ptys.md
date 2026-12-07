---
type: Subsystem Reference
title: In-game PTYs (purrTTY)
description: purrTTY's in-game PTYs — terminals a kFS program reads and writes through the x_pty_ services, drawn by one shared emulator on any number of in-world panels and windows — with the services, constants, console verbs, byte path, private modes, badges, the <purrtui.h> helpers and the x_lights_tui example.
resource: ../../../src/purrTTY.Pty/GamePty.cs
tags: [kfs, host, purrtty, pty, terminal, services, extension]
sources:
  - id: game-pty
    resource: ../../../src/purrTTY.Pty/GamePty.cs
    title: GamePty (rings, line discipline, carrier, clock)
  - id: pty-registry
    resource: ../../../src/purrTTY.Pty/PtyRegistry.cs
    title: PtyRegistry (numbers 1..255, size policy)
  - id: mode-scanner
    resource: ../../../src/purrTTY.Pty/PtyModeScanner.cs
    title: PtyModeScanner (modes 1004, 2048, 7700)
  - id: session
    resource: ../../../src/purrTTY.Terminal/Pty/InGame/GamePtySession.cs
    title: GamePtySession (one emulator per PTY, views, badges)
  - id: services
    resource: ../../../src/purrTTY.Kfs/Runtime/PtyServices.cs
    title: PtyServices (descriptor tables, controlling PTY, KfsTty)
  - id: catalog
    resource: ../../../src/purrTTY.Kfs/Catalog/XCatalog.cs
    title: XCatalog (the x_pty_ service definitions)
  - id: verbs
    resource: ../../../src/purrTTY.Kfs/Console/PtyVerbs.cs
    title: PtyVerbs (purr pty, purr kfs tty)
  - id: purrtui
    resource: ../../../src/purrTTY.Kfs/Headers/purrtui.h
    title: <purrtui.h>
  - id: lights-tui
    resource: ../../../src/purrTTY.Kfs/Examples/x_lights_tui/lights_tui.c
    title: x_lights_tui example
  - id: scenario
    resource: ../../../tests/game/scenarios/pty.json
    title: the pty game-test scenario
generated: { by: claude-code, at: 2026-12-07T17:51:51Z }
verified: { by: "process:ksa-agent run tests/game/scenarios/pty.json", at: 2026-12-07T17:47:00Z }
status: stable
ksa_build: "2026.11.25.5949"
---

# Purpose

The game gives a kFS program a log (`kfs_logf`) and the bus, but no screen and no keyboard. purrTTY
adds **in-game PTYs**: numbered terminals, `PTY[1]` to `PTY[255]`,[^pty-registry] that a program writes bytes
(text and escape sequences) to and reads keys and mouse clicks from, as a Unix program uses its
terminal. The player shows a PTY on any number of **views** — in-world terminal panels (on a Flat
Terminal's glass or as camera billboards) and 2D windows — and they all show the same screen.
This is purrTTY's extension, not part of the game; it rides the service mechanism described in
[service request handling](/host/service-request-handling.md) and
[adding a service](/modding/adding-a-service.md).

Checked in the running game (build 2026.11.25.5949, macOS) by the `pty` game-test scenario and by
hand on a vehicle's Flat Terminals: three views, clicks on panels and windows, keys, the game's own
light switch, pause and `kfs stop`.[^scenario]

# For the player

```
purr pty new 1 --size 40x12      create PTY[1] (fixed size; 80x24 when no --size)
purr pty open 1                  show it in a window
purr pty attach 1 <panel>        or show it on an in-world terminal panel
purr kfs tty 1                   PTY[1] is the controlled vehicle's stdin/stdout/stderr
kfs on
purr examples --force
kfs load x_lights_tui/lights_tui.c --vehicle
kfs start
```

| verb | does |
| --- | --- |
| `purr pty new <n> [--size CxR] [--name NAME] [--policy fixed\|program]` | creates `PTY[n]`; `fixed` (the default) keeps the player's size, `program` lets the program set it with `x_pty_seti(X_PTY_SIZE)` |
| `purr pty ls` / `purr pty info <n>` | one line per PTY / its size, program, views, modes, counters |
| `purr pty rm <n>` | deletes it: programs see `X_POLLHUP` and `-X_EIO`, views show "PTY deleted" |
| `purr pty attach <n> <panel> [--view T]` / `purr pty detach <panel>` | makes an in-world terminal show `PTY[n]` / its own shell again |
| `purr pty open <n> [--view T]` / `purr pty close <n>` | a 2D window on `PTY[n]` |
| `purr kfs tty [<n> \| none]` | the controlled vehicle's controlling PTY (descriptors 0–2) |

The view tag (`--view`) defaults to the number of views the PTY already has plus one. The purrTTY
menu's kFS submenu has the same actions ("Controlling PTY", "Open PTY window", "New PTY (80x24)"),
and **Create In-Game Terminal** has a **Source** combo (own shell or `PTY[n]`) and a view-tag field;
for a PTY source the shell, size and theme fields are disabled, because the PTY decides them.[^verbs]

A view only shows and sends: keys reach the program from the **focused** view only (click a panel
or window to focus it; with nothing focused keys go to the game). The first click on an unfocused
view both focuses it and reaches the program.

# Descriptors

A program addresses a PTY through a descriptor. **0, 1 and 2** are the computer's controlling PTY
(stdin, stdout, stderr) — bound by the player per vehicle, so it outlives reloads of the program —
and need no open. `x_pty_open` returns 3 and up; at most 8 per computer. Every descriptor closes
when the run ends; the PTY itself lives on. When the last descriptor on a PTY closes the PTY
**hangs up**: waiting input is discarded, the views keep the last picture with a "no program"
badge, the emulator's mouse reporting is switched off, and input sent while no program has the
PTY open is dropped, so clicks produce nothing.[^services][^game-pty]

# Services

Ids `0x5040`–`0x5046`, inside purrTTY's block `0x5000`–`0x50FF`. All answer synchronously (the
result is in the program's hands on return), none waits.[^catalog]

| id | prototype | returns |
| --- | --- | --- |
| `0x5040` | `int32_t x_pty_open(uint32_t pty, uint32_t flags)` | a descriptor, or `-X_ENOENT`, `-X_EINVAL`, `-X_EMFILE`; `X_PTY_CREATE` creates it (80x24) |
| `0x5041` | `int32_t x_pty_close(uint32_t fd)` | 0, or `-X_EBADF` |
| `0x5042` | `int32_t x_pty_write(uint32_t fd, const void *buf, uint32_t len)` | bytes taken (0..len, at most 1024 a call; a full queue gives a short write), or `-X_EBADF`, `-X_EFAULT`, `-X_ENOTTY`, `-X_EIO` |
| `0x5043` | `int32_t x_pty_read(uint32_t fd, void *buf, uint32_t cap)` | bytes copied (0 when nothing waits, at most 1024), same errors |
| `0x5044` | `uint32_t x_pty_poll(uint32_t fd)` | `X_POLL*` bits; a bad descriptor polls 0 |
| `0x5045` | `uint32_t x_pty_geti(uint32_t fd, uint32_t prop)` | an `X_PTY_*` property; a bad descriptor reads 0 |
| `0x5046` | `int32_t x_pty_seti(uint32_t fd, uint32_t prop, uint32_t value)` | 0, or `-X_EBADF`, `-X_EINVAL`, `-X_EIO` |

Errors are returned negated: `if (n == -X_EBADF)`.

| constant | value | meaning |
| --- | --- | --- |
| `X_PTY_ID`, `COLS`, `ROWS`, `VIEWS`, `FOCUSED` | 0–4 | number, size, views attached, 1 while a view has focus |
| `X_PTY_IN_AVAIL`, `OUT_FREE` | 5, 6 | bytes waiting on stdin, free bytes on stdout |
| `X_PTY_FLAGS` | 7 | line-discipline flags (settable) |
| `X_PTY_SIZE` | 8 | `cols << 16 \| rows` (settable under the `program` policy: 8..400 x 2..200) |
| `X_POLLIN`, `X_POLLOUT` | 1, 2 | levels: input waiting, room to write |
| `X_POLLWINCH`, `X_POLLINT`, `X_POLLVIEW` | 4, 8, 16 | edges, cleared when returned: size changed, Ctrl+C under `X_ISIG`, a view attached, detached or changed focus |
| `X_POLLHUP` | 32 | the PTY was deleted |
| `X_ONLCR`, `X_ISIG` | 1, 2 | newline out becomes CR LF (on by default); Ctrl+C raises `X_POLLINT` instead of arriving |
| `X_ICANON`, `X_ECHO` | 4, 8 | accepted, not implemented (input is always raw) |
| `X_ENOENT`, `X_EIO`, `X_EBADF`, `X_EFAULT`, `X_EINVAL`, `X_EMFILE`, `X_ENOTTY` | 2, 5, 9, 14, 22, 24, 25 | errors |

# The byte path

- **Out:** `x_pty_write` copies from VM RAM into the PTY's 64 KiB stdout ring (ONLCR applied).
  Once a frame, on the main thread, the PTY's one **session** drains the ring into one
  libghostty-vt emulator and builds one frame; every view draws that frame, letterboxed to its
  panel. Adding views costs drawing only, never another emulator.[^game-pty][^session]
- **In:** the focused view encodes keys and mouse events as a terminal does and queues them in the
  4 KiB stdin ring; `x_pty_read` copies them out. Terminal replies (a `ESC[6n` cursor report, a
  device-attributes reply) come from the one emulator, so they reach stdin exactly once however
  many views are attached.
- **Cell size:** the PTY has a canonical cell of 10 x 20 pixels. Mouse reports and pixel sizes
  are computed at that size, whatever size a view draws at, so a program sees the same click
  coordinates from every view.
- **Threads:** services run on the solver's dispatch threads (several vehicles at once); the
  session runs on the main thread. One lock per PTY guards its rings and counters.

# Private modes and view tags

The PTY watches the program's output for three private modes (DECSET/DECRST):[^mode-scanner]

| mode | effect |
| --- | --- |
| `?1004` | focus events: `ESC[I` / `ESC[O` when the PTY gains or loses focus (any view focused counts) |
| `?2048` | in-band resize: `ESC[48;rows;cols;hpx;wpxt` once when enabled and on each size change |
| `?7700` | purrTTY's **view tags**: before input from a view other than the last, `ESC _ purr;view=N ESC \` |

Mouse tracking (`?1000`, `?1006` and the others) is handled by the emulator as usual.

# Badges and the clock

A view draws a small badge over its top-right corner: **"no program"** (nothing has the PTY open),
**"stalled"** (open, but no PTY call for 3 s) or **"PTY deleted"**. The stall clock is pause-aware:
it stands still while the game is paused, so a paused program is not "stalled". Input made while
paused waits in the stdin ring and is read on the first ticks after the game resumes.[^session]

# `<purrtui.h>`

A kC header shipped next to `<purrtty.h>` (`purr header tui` prints it). Pure kC, stb style:
include it in one file; `#define PURRTUI_DECLARE_ONLY` before including it in the others.[^purrtui]

- Output: `tui_lit(fd, "literal")` (a macro over `x_pty_write` with `sizeof - 1`; `tui_try_lit`
  returns the result), `tui_u32`, `tui_goto(fd, row, col)` (1-based), `tui_sgr(fd, n)`,
  `tui_repeat(fd, byte, count)`, `tui_str(fd, s)`.
- Input: `tui_parser p; tui_init(&p);` then `tui_feed(&p, byte)` for each byte read, and
  `tui_flush(&p)` after the read (a lone Escape). Each returns `TUI_NONE` or an event: `TUI_KEY`
  (`p.key`: a byte, or `TUI_K_UP`… for keys sent as sequences; `p.mods`), `TUI_MOUSE_DOWN`,
  `TUI_MOUSE_UP`, `TUI_MOUSE_MOVE` (`p.button`, 1-based `p.row`/`p.col`), `TUI_RESIZE`
  (`p.rows`/`p.cols`), `TUI_VIEW` (`p.view`), `TUI_FOCUS` (`p.focused`).

# The example `x_lights_tui`

`x_lights_tui/lights_tui.c` (written by `purr examples`) draws one 20 x 3 button on its controlling
PTY: red OFF while the vehicle's switchable lights are off, green ON while any is on. A press and
release on the button, or Space or Enter on a focused view, switches every light
(`x_lights_set_all`) and logs `lights_tui: switched the lights 1`. It re-reads the lights once a
second, so the game's own light switch (the U key) turns the button too, and repaints only when
something changed. Without a controlling PTY it logs that once and retries every second.[^lights-tui]

# Modding notes

- The PTY core (`purrTTY.Pty`) has no game or ImGui types; the session (`purrTTY.Terminal`) owns
  the emulator; views live in `purrTTY.Display` (`InWorldTerminalRenderer` for panels, `PtyWindow`
  for windows). Keep that split: a new kind of view attaches to `GamePtySession` and draws its
  frame.
- Allocation-free at rest: with nothing written, a frame of the session allocates nothing (a test
  holds it to that).
- In-game checks: `harness/ksa-agent --mod purrtty run tests/game/scenarios/pty.json` on a fresh
  launch; the bridge command `purrtty.pty` reads a PTY and gives the click point of a cell on any
  of its views ([game tests](../../game-tests.md)).

[^game-pty]: purrTTY.Pty/GamePty.cs — `StdinCapacity` 4096, `StdoutCapacity` 65536, the slave (service) and master (session) sides under one lock, hangup on the last close.
[^pty-registry]: purrTTY.Pty/PtyRegistry.cs — numbers 1..255, default 80 x 24.
[^mode-scanner]: purrTTY.Pty/PtyModeScanner.cs — `FocusEvents` 1004, `InBandResize` 2048, `ViewTags` 7700.
[^session]: purrTTY.Terminal/Pty/InGame/GamePtySession.cs — `CellWidth`/`CellHeight` 10 x 20, `StallMilliseconds` 3000, `Badge`.
[^services]: purrTTY.Kfs/Runtime/PtyServices.cs — `KfsTty` bindings, per-computer descriptor tables, `Sweep`.
[^catalog]: purrTTY.Kfs/Catalog/XCatalog.cs — the seven `Pty(...)` definitions; purrTTY.Kfs/Catalog/Selectors.cs — `PtyProp`, `PtyPollBit`, `PtyFlagBit`, `PtyErrno`.
[^verbs]: purrTTY.Kfs/Console/PtyVerbs.cs — `PtyUsage`, `KfsUsage`; purrTTY.GameMod/Kfs/PtyIntegration.cs — attach, detach, open, close.
[^purrtui]: purrTTY.Kfs/Headers/purrtui.h.
[^lights-tui]: purrTTY.Kfs/Examples/x_lights_tui/lights_tui.c.
[^scenario]: tests/game/scenarios/pty.json — 112 steps passed on 2026-12-07.
