# In-game PTYs for kFS programs — implementation plan

| | |
| --- | --- |
| Status | **Implemented 2026-12-07** on `explore/purrtty-kfs` (phases 0–4); in-game acceptance passed (the `pty` scenario, 112/112 steps, plus a vehicle's Flat Terminals). Approved by Alex 2026-12-07 with every recommended default. Reference: `docs/kfs/host/in-game-ptys.md`. |
| Branch / worktree | `explore/purrtty-kfs`, worktree `repos/many-mods-kfs` |
| KSA build | 2026.11.25.5949 |
| Design doc | https://claude.ai/artifact/D9CrtEcXfTMGfdLeexbXit (this file is the in-repo copy of its decisions) |
| Scope | PTY core, shared-session views, kFS binding, `<purrtui.h>`, built-in example `x_lights_tui`. **No airlock example.** |

## 1. Goal

kFS programs get real terminal semantics fully in-game, with no OS process: a program writes bytes
(including escape sequences) to stdout and reads key/mouse bytes from stdin. Those streams belong to
in-game PTY objects (`PTY[1]`, `PTY[2]`, …) that exist independently of programs and of screens. Any
number of screens (in-world panels, ImGui windows) attach to one PTY and show it.

## 2. Decisions (all approved)

| Decision | Chosen |
| --- | --- |
| Where the VT state lives | **One `GhosttyTerminalSurface` per PTY.** Screens are views of it (tmux-client model). Never one VT per screen. |
| When PTY I/O takes effect | **At once, inside the `SYSCALL`** (`IssueResult` postfix), not at tick latch. |
| Grid size | PTY owns cols × rows. Default policy `fixed`; `program` policy lets the program set it. `follow-focus` is later, not now. Views letterbox (`PanelFit`). |
| Screens on a vehicle separated from the program's vehicle | Keep working (PTYs are global). |
| Persistence | Session-only for now (like in-world panels today). |
| Program API | `x_pty_*` services + a userland kC header `<purrtui.h>`. |

## 3. Background facts (from `mods/purrtty/docs/kfs/`)

- kC tasks run to completion; **kC has no `yield`**. A TUI is a periodic task (`#pragma kfs task ui rate_hz=20`) = one pass of an event loop.
- kFS sleep/wake (MS7) is inactive. Do not patch `RunTick`.
- `SYSCALL` results are synchronous through `ISyscallHost.IssueResult`; purrTTY already postfixes it (`Patches/IssueResultPatch.cs` → `ServiceRouter.Answer`). Only result-bearing services reach `IssueResult`, so every `x_pty_*` service returns one cell.
- `HostComputer.Machine` is public; `KvmMachine.ReadRam(int, Span<byte>)` / `WriteRam(int, ReadOnlySpan<byte>)` are public raw accessors **with no checks**. Validate `ptr >= 0x10 && ptr + len <= Machine.Image.VmRegionBase` (64-bit math) yourself; otherwise return `-X_EFAULT` (never trap, never throw).
- 256 service calls per tick; a service's cycle cost is fixed at image load → cap `len`/`cap` at 1024 per call.
- Dispatch runs on solver worker threads; different vehicles dispatch in parallel; paused = no dispatch. PTY rings must be locked.
- `ApplyRequestPatch` must claim the new ids after the tick and do nothing (the work already happened in `IssueResult`).
- Results of a rejected/dropped call are 0.
- **Unverified (Phase 0):** a builtin prototype with a `const void *` / `void *` parameter compiles to one `ptr` cell, and a string literal argument passes its RAM address.

## 4. Components

| Component | Where (suggested) | Owns |
| --- | --- | --- |
| `PtyRegistry` | `purrTTY.Terminal` (or a new small project if cleaner) | PTY table keyed by small int id (1..), names, create/remove, lookup; main-thread lifecycle; thread-safe lookup for dispatch threads |
| `GamePty` | same | id, name, cols × rows, size policy, flags (`ONLCR` default on), stdin ring (4 KiB), stdout ring (64 KiB), one `GhosttyTerminalSurface`, attached views, slave open count ("carrier"), last-slave-activity time, pending poll edge bits (WINCH, INT, VIEW, HUP), private mode state (view-tag 7700) |
| `PtyLineDiscipline` | same | Output: `ONLCR` (`\n` → `\r\n`). Input: raw passthrough now; `ISIG` (`0x03` → `X_POLLINT` instead of byte) behind a flag. Leave `ICANON`/`ECHO` as defined-but-unimplemented flags unless cheap. |
| `GamePtyProcessManager : IProcessManager` | `purrTTY.Terminal/Pty/` | Lets the existing `TerminalSession` drive a PTY, as `CustomShellPtyBridge` does for in-process shells. Input from session → PTY stdin ring; PTY stdout (post-ldisc) → `DataReceived`. |
| kFS slave adapter | `purrTTY.Kfs/Runtime/` (+ `Catalog/XCatalog.cs`, `ServiceRouter`) | `KfsFdTable` per `VehicleComputer` via `ConditionalWeakTable`; controlling PTY binding per vehicle computer; `x_pty_*` handlers |
| Views | `purrTTY.Display` / `purrTTY.GameMod` | In-world panel and 2D ImGui window render a **shared** session they do not own; placement, fit, brightness, focus cursor only |

Main-thread frame step per PTY: drain stdout ring → ldisc → `surface.Write`; route `surface.PtyReply` bytes into the stdin ring **once**; if the program enabled `?2048` and the size changed, enqueue `ESC[48;rows;cols;0;0t`; mark views dirty. Input: focused view → existing encoders (`TerminalInputEncoder.ProcessKeyboard`, `Surface.EncodeMouse`) against the **PTY's** surface → ldisc → stdin ring. If the program set `?7700`, prefix each input burst from a view different from the previous burst's view with `ESC _ purr;view=<tag> ESC \` (tag = player-set number on the view; default 0).

Mouse with shared surface: each view maps its hit to (col,row) on the PTY grid, then synthesizes the cell-centre pixel using the **PTY's canonical cell size** (the one passed to `SetMouseGeometry`), not the view's font. The view that sent a press owns the release/drag.

Focus: at most one view focused game-wide (existing rule: 2D focus vs in-world focus are exclusive). Keys go only to the focused view's PTY. A click on any view focuses it and, if mouse tracking is on, is delivered on the same click. If the program set `?1004`, send `ESC[I`/`ESC[O` when a view of this PTY gains/loses focus.

Carrier: when the slave open count drops to 0 (program stopped/halted/trapped/unloaded, host died), turn off input-report modes the program enabled (mouse 1000/1002/1003/1006/1016, kitty keyboard flags, 1004, 2048, 7700) by feeding reset sequences into the surface, keep screen contents, and have views draw a "no program" badge (view overlay, not VT content). "Stalled" badge when the slave has had no tick for a few seconds. Detaching the last view is not a hangup.

## 5. kFS services

New block next to the existing `0x50xx` services in `XCatalog` (so `<purrtty.h>`, `purrtty.kinc`, LSP, reference, `CatalogSelfCheck` pick them up):

| Id | kC prototype | Returns | Cost |
| --- | --- | --- | --- |
| `0x5100` | `int32_t x_pty_open(uint32_t pty, uint32_t flags)` | fd ≥ 3, or `-X_ENOENT` (`X_PTY_CREATE` creates it) | Light |
| `0x5101` | `int32_t x_pty_close(uint32_t fd)` | 0 / `-X_EBADF` | Light |
| `0x5102` | `int32_t x_pty_write(uint32_t fd, const void *buf, uint32_t len)` | bytes queued 0..len (short write when full); `-X_EBADF`, `-X_EFAULT`, `-X_ENOTTY` (no controlling PTY bound), `-X_EIO` (PTY deleted) | Medium |
| `0x5103` | `int32_t x_pty_read(uint32_t fd, void *buf, uint32_t cap)` | bytes copied; 0 = nothing waiting | Medium |
| `0x5104` | `uint32_t x_pty_poll(uint32_t fd)` | `X_POLLIN`, `X_POLLOUT`, `X_POLLWINCH`, `X_POLLINT`, `X_POLLVIEW`, `X_POLLHUP`; edge bits clear when returned | Light |
| `0x5105` | `uint32_t x_pty_geti(uint32_t fd, uint32_t prop)` | `X_PTY_ID`, `X_PTY_COLS`, `X_PTY_ROWS`, `X_PTY_VIEWS`, `X_PTY_FOCUSED`, `X_PTY_IN_AVAIL`, `X_PTY_OUT_FREE`, `X_PTY_FLAGS` | Light |
| `0x5106` | `int32_t x_pty_seti(uint32_t fd, uint32_t prop, uint32_t value)` | sets `X_PTY_FLAGS` (`X_ONLCR`, `X_ISIG`, reserved `X_ICANON`, `X_ECHO`) or `X_PTY_SIZE` (`cols << 16 | rows`, only with `program` policy) | Light |

Adjust exact ids if they collide; keep the shape. fds 0/1/2 = the computer's **controlling PTY**, bound by the host side (`purr kfs tty <n>` for the controlled vehicle's computer, and a field in the purrTTY kFS menu). fd 2 → same PTY by default. Writes to an unbound stdout return `-X_ENOTTY`.

## 6. Console verbs / UI

- `purr pty new <id> [--size CxR] [--name N] [--policy fixed|program]`, `purr pty ls`, `purr pty rm <id>`, `purr pty info <id>`
- `purr pty attach <id> <in-world-terminal-name>` / `detach`; `purr pty open <id>` (ImGui window)
- `purr kfs tty <id>` / `purr kfs tty none` (controlled vehicle's computer)
- In-world panel creator: "Source: shell | PTY[n]" + view tag. Terminal menu: "Open PTY[n]".
- Follow the existing `PurrVerbRegistry` / menu patterns; update `docs/kfs/tooling/console-commands.md` and the purrTTY docs.

## 7. `<purrtui.h>` (shipped like `<purrtty.h>`)

Pure kC helpers: `tui_lit(fd, "literal")` (macro: `x_pty_write(fd, s, sizeof(s) - 1)`), `tui_u32(fd, v)`, `tui_goto(fd, row, col)`, `tui_sgr(...)`, `tui_parser` + `tui_feed(&p, byte)` returning `TUI_NONE`, `TUI_KEY` (`p.key`), `TUI_MOUSE_DOWN`/`TUI_MOUSE_UP`/`TUI_MOUSE_MOVE` (`p.button`, 1-based `p.row`/`p.col`), `TUI_RESIZE` (`p.rows`/`p.cols`), `TUI_VIEW` (`p.view`, from the APC tag). Follow kC limits (constant-bound loops + break, no recursion, no `%s`).

## 8. Built-in example `x_lights_tui/lights_tui.c`

Add to `ExampleCatalog` (embedded resource like the others). Behaviour: init task enables alt screen, hides cursor, mouse 1000+1006 and in-band resize 2048; a 20 Hz `ui` task polls, parses input, toggles all vehicle lights (`x_lights_set_all`) on mouse **release inside** a 20×3 button or on Space/Enter, re-reads light state once a second (`X_LIGHT_PRESENT` + `X_LIGHT_ON`), repaints only when dirty. Green "ON" / red "OFF" button, title, hint line. Starting sketch is in the design doc §PoC.

## 9. Phases and acceptance

0. **ABI spike (offline harness, `purrTTY.Kfs.Testing`)** — pointer param compiles to one cell; string literal address < `VmRegionBase`; `ReadRam` bytes correct; `WriteRam` fills a read buffer. Tests in CI.
1. **PTY core** — unit tests: short writes when full; `\n` → `\r\n`; a `ESC[6n` reply reaches stdin exactly once with 3 views attached.
2. **Views** — a test writer's output shows on 2 panels + 1 window; keys from the focused view arrive once.
3. **kFS binding** — 5-line kC hello world prints coloured text on PTY[1] (offline harness test + in game).
4. **Example** — the in-game run below.

In-game acceptance:
1. `purr pty new 1 --size 40x12`; attach PTY[1] to two Flat Terminal panels; open it in one ImGui window.
2. `purr kfs tty 1`; `kfs on`; `purr examples`; `kfs load x_lights_tui/lights_tui.c --vehicle`; `kfs start` → all three views show the red OFF button.
3. Click the button on either panel → lights on, all three views green. Click on the ImGui window → off.
4. Focus a panel, press Space → toggles. With no view focused, keys go nowhere.
5. Switch lights with the game's own control → button follows within ~1 s.
6. `kfs stop` → views keep the picture + "no program" badge; clicks stop producing input.
7. Pause, click twice, unpause → lights toggle twice.
