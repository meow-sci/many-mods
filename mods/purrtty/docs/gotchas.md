---
type: Design
title: "Key behaviors and gotchas"
description: "Numbered key behaviors and pitfalls: threading, dirty flags, ConPTY pump, the bundled Windows ConPTY, input encoding, kitty graphics, in-world teardown, transparency, frame tick and HDR brightness, layout persistence, the TerminalKit text renderer."
tags: [gotchas, design, threading, rendering]
---

# Key behaviors & gotchas

1. **Single-threaded native access.** `ITerminalSurface.Write` is the only thread-safe entrypoint
   (it enqueues PTY bytes). The engine is mutated only on the frontend tick inside `BuildFrame()`.
   All other surface members must be called on the tick thread.

2. **Data flow per session** (`Sessions/TerminalSession`):
   PTY output → `ProcessManager.DataReceived` → `Surface.Write`; engine replies → `Surface.PtyReply`
   → `ProcessManager.Write`; user input → frontend `Surface.EncodeKey`/`EncodeMouse` → `session.SendInput`.

3. **Encoders return owned bytes.** `KeyEncoder.Encode`/`MouseEncoder.Encode` copy the native
   result into a `byte[]` before returning. (Returning a span into their `stackalloc` scratch was a
   use-after-scope: the caller read clobbered stack memory — `0x00` on macOS/arm64, `0xB0` on win-x64
   — which had been misdiagnosed as a "first-use NUL" libghostty quirk and worked around with a
   re-encode self-heal. Both the bug and the workaround are gone.) Named keys encode from `Key`
   alone; `Text` is only for printable input. **For letter/digit/punctuation keys the event MUST
   also carry the unshifted codepoint** (`KeyEvent.UnshiftedCodepoint`, set in
   `GhosttyTerminalSurface.EncodeKeyOnce` from a `TerminalKey → codepoint` map mirroring
   libghostty's `Key.codepoint()` table). The legacy encoder has a `key.codepoint()` fallback so it
   works without it, but the **kitty keyboard protocol** encoder does **not** — it builds
   `CSI <code>;<mods>u` from the unshifted codepoint (or `utf8`) and returns **zero bytes** if
   neither is set, silently dropping every Ctrl/Alt+letter while an app (e.g. atuin) has the
   protocol enabled. Do not set `utf8` instead: under a held modifier the kitty path writes it
   verbatim (a literal `r`). Pinned by `EncodeKey_CtrlLetter_{Legacy,Kitty}Mode_*`. NB the binding
   exposes only the called key-event setters (`set_key`/`set_action`/`set_mods`/`set_utf8`/
   `set_unshifted_codepoint`); `set_consumed_mods`/`set_composing` exist natively but are not bound.

4. **Pre-resolved colors.** Push the theme via `Surface.SetTheme` so `TerminalFrame` cells carry
   final RGB; the frontend draws them directly (no SGR resolution in the frontend). Resolution
   happens in `GhosttyTerminalSurface.FillCell` from the engine style + palette, mirroring the
   native rules exactly: a `bg_color_*` content tag wins over the style bg (a blank cell erased
   under a background carries its bg in the content tag while reporting no styling — how htop
   paints rows); style palette/RGB colors otherwise; theme defaults as fallback; no bold-is-bright
   promotion (the native C path passes no bold option either). **Reverse video (SGR 7) is resolved
   in `FillCell`** by swapping the resolved fg/bg: the frontend never swaps. (The `Inverse` flag is
   still surfaced as metadata.)

5. **Custom shell discovery** is reflection-based; `GhosttySessionManagerFactory.EnsureGameShellsDiscovered`
   forces the `purrTTY.CustomShells` assembly to load before discovery (do not remove without replacing it).
   It runs once at mod init so Game Console sessions can be launched from the menus at any time.

6. **One `ThemeConfiguration` instance.** The controller owns the loaded config; every writer
   (display defaults, hotkey, window geometry) must mutate **that** instance before `Save()`, or a
   later save from another path silently reverts fields (the hotkey modal reads it via
   `controller.Configuration` for exactly this reason).

7. **Per-window display state lives in `TerminalWindowSettings`,** not in the config: the config only
   stores the *defaults for new windows* (last applied theme/font/opacities) plus the first window's
   geometry. "Save Current As..." snapshots the focused window's settings into a user theme TOML.

8. **Chrome hiding must keep the layout stable.** While hidden, the menu strip and tab bar are still
   submitted (alpha 0 / transparent style colors) so the grid size — and therefore the PTY size —
   does not change when chrome fades in on hover. Only style colors/alpha may differ between the
   hidden and shown states, never layout.

9. **Mouse needs a canvas `InvisibleButton`.** `TerminalWindow.Render` reserves the grid rect with
   `ImGui.InvisibleButton("##grid", ...)` over the painted frame. The window is title-bar-less, so
   without an item under the cursor ImGui treats a body click-drag as a **window move** — text
   selection silently breaks and the window slides instead. The button also supplies the
   `IsItemHovered` (`gridHovered`) state the mouse handlers gate on; the menu-bar strip stays the
   drag handle. Input is dispatched while the window holds ImGui focus. The grid is painted via the
   draw list, so the button stays invisible.

10. **Neutral `MouseButton` is remapped, not cast.** The renderer-neutral `MouseButton`
    (Left=0/Middle=1/Right=2) is **not** libghostty's order (Left=1/Right=2/Middle=3; scroll = 4/5).
    `GhosttyTerminalSurface.EncodeMouse` translates via `ToNativeButton` — a straight `(int)` cast
    mis-sends every button (Left→UNKNOWN, Middle→Left). App-mouse coordinates are **surface-local**
    and **synthesized in integer cell metrics**: the engine's encoder maps pixels→cells by dividing
    by the *integer* cell size pushed via `SetMouseGeometry` (`cols * (int)cellWidth`), so
    `HandleAppMouse` computes the cell with the real (fractional) metrics and reports that cell's
    center in the integer metrics — raw float pixels drift columns off as x grows whenever the
    cell width is fractional. Holding **Shift bypasses app mouse tracking** (xterm behavior), so
    selection and the context menu work inside tmux/nvim; a Release is only forwarded when its
    Press was (presses are hover-gated, releases are not).

11. **App-mouse motion is reported live, gated on cell change, and filtered by the engine.**
    `HandleAppMouse` sends a `MouseAction.Motion` event (with the held button from `HeldMouseButton`,
    or `None` for hover) whenever the pointer crosses into a new grid cell — so drags update live in
    nvim/tmux instead of only on release. It always *offers* the motion; the libghostty mouse encoder
    is **mode-aware** and emits a report only when the active mode wants it (button-event 1002 needs a
    held button; any-event 1003 reports hover too; normal 1000 drops all motion), returning 0 bytes
    otherwise. Reporting on **cell change**, not per pixel, matches xterm/ghostty granularity and keeps
    the PTY from flooding.

12. **Engine dirty flags are consume-and-clear; the frame rebuild honors them.** ghostty's
    `RenderState` raises `Dirty` (False/Partial/Full) plus per-row dirty flags on `update()` and
    **never lowers them** — `GhosttyTerminalSurface.PopulateFrame` clears both after consuming
    (binding additions `ClearDirty`/`ClearRowDirty`); skip the clears and every tick rebuilds the
    whole grid forever (the pre-optimization behavior). Per tick: `False` → no cell reads at all,
    `Partial` → only dirty rows are refilled (clean rows keep their cached `FrameRow` contents —
    safe because anything that shifts row identity — viewport scroll, resize, screen switch,
    selection or palette change — yields `Full` from the engine), `Full`/`_pendingChange` → full
    rebuild including colors. Cursor + scrollbar are read every tick (not covered by row dirt) and
    compared, so `TerminalFrame.Generation`/`FrameChanged` move **only on real changes**. Don't set
    `_pendingChange` when feeding PTY bytes — the engine decides whether they changed anything.

13. **Synchronized output (DEC 2026) gates the frame, with a 1s safety timeout.** While an app has
    mode 2026 set (batching a redraw), `BuildFrame` keeps feeding PTY bytes to the engine but skips
    the render-state update + frame populate, so the previous *complete* frame stays on screen — no
    mid-redraw tearing for apps that use it. If the mode stays set past `SyncOutputTimeout` (1s),
    frames render live until the app clears it (a stuck app cannot freeze the terminal).

14. **The ConPTY output pump must never sleep.** `ConPtyOutputPump` runs a blocking `ReadFile` loop
    on a dedicated long-running thread with a 64 KB buffer; the pipe read itself blocks until data
    arrives, so there is no loop to throttle. (A `Task.Delay(1)` after every 4 KB read previously
    capped throughput at single-digit MB/s, which slowed fast TUIs *and* smeared their full-screen
    redraws across many render ticks — the primary cause of visible tearing.) Teardown closes the
    **pseudoconsole first** — conhost flushes its remaining output and breaks the pipes
    (ERROR_BROKEN_PIPE/ERROR_INVALID_HANDLE exit the loop quietly) — then waits ≤2 s for the pump
    to drain the tail before closing the pipe handles, so a short command's final output is not
    truncated and the read handle is never yanked from under a blocked `ReadFile`. Closing the
    pseudoconsole is the **only** flush/unblock path — conhost never breaks the pipes on its own
    after the client exits (verified empirically; an exit-then-wait "natural drain" just stalls) —
    and the pump's read-cancellation CTS is cancelled only **after** the drain: the token is
    checked between reads, so cancelling earlier raced the pump out of its loop with the flushed
    tail still unread in the pipe. A handle whose pump thread fails to stop is **leaked, never closed**
    (Win32 handle recycling means a write through a recycled handle value lands in an unrelated
    kernel object). ConPTY children are created with `STARTF_USESTDHANDLES` and **null** std handles
    (`StartupInfoBuilder`, same as node-pty/Windows Terminal): without the flag, CreateProcess clones
    the parent's non-console std handles into the child (Win 8.1+ behavior, even with
    `bInheritHandles=false`), so under any parent with redirected stdio — test host, CI runner, the
    game launched with pipes — the shell's text output and stdin silently bypass the pseudoconsole
    (title/console-API calls still work, which makes it look "attached") and the terminal renders empty.

15. **Perf HUD for render diagnostics.** Window menu → "Show performance HUD"
    (`TerminalWindow.ShowPerfHud`, all windows) overlays per-tick numbers: engine write / update /
    populate ms (`GhosttyTerminalSurface.LastFrameStats`), submit ms (grid build + draw-list queuing), dirty state
    (clean/partial/full/sync-hold), PTY MB/s, and the grid's quad count, rows rebuilt this frame and
    instance-buffer size (`grid quads:… rows:… buf:…KB`). Use it before optimizing anything further.

16. **The Unix PTY backend is deliberately fork-free.** `UnixPtySpawner` uses
    `posix_openpt` + `posix_spawnp` (SETSID + addopen of the slave onto stdin → the child acquires
    the pty as controlling terminal; on macOS only through the bash shim below; SETSIGDEF/SETSIGMASK reset signal
    state because .NET ignores SIGPIPE process-wide and SIG_IGN survives exec, which would break
    pipelines in the shell). Never switch this to `fork()`/`forkpty()`: forking the multi-GB,
    heavily-threaded game process risks allocator-lock deadlocks in the child and ENOMEM under
    strict overcommit. Hard-won specifics encoded in the implementation:
    - **macOS needs a shim for the controlling terminal.** XNU's `posix_spawn` runs the file actions
      before `POSIX_SPAWN_SETSID` (glibc and musl run setsid first), so the slave is opened while the
      child is still in the game's session and setsid then leaves it with no controlling terminal:
      `/dev/tty` fails with ENXIO (atuin's up-arrow search: "device not configured: /dev/tty"), ^C/^Z
      signal nothing and closing the master sends no SIGHUP. `tty` still prints the slave, because it
      is only `ttyname(0)`. Every macOS spawn therefore runs `/bin/bash --noprofile --norc -c
      UnixPtySpawner.MacCttyShimScript`, which opens the slave without `O_NOCTTY` as the new session
      leader (attaching it) and `exec -a`s the real program, keeping the pid. A program that does
      not resolve is spawned directly so it still fails as `ProcessStartException`. `Spawn` then
      waits (a few ms, 2 s cap) until `tcgetpgrp` on the master reports the child's group: a master
      closed before the shim's open would leave the shim blocked in that open forever, waiting for a
      carrier, and out of reach of any hangup (`ClosingMaster_WithoutStop_HangsUpShell` caught it).
      `UnixProcessManagerTests.Pty_IsTheControllingTerminal_SoDevTtyOpens`,
      `CtrlC_InterruptsTheForegroundProcessGroup` and `MacLoginShellTests` (login path) guard it.
      The first two probe under `/bin/dash`: macOS's `/bin/sh` is bash, which opens the tty itself
      at startup and so acquires it even without the shim, hiding the bug (zsh, dash and python do not).
    - **winsize must be set on a slave fd** (parent opens the slave `O_NOCTTY`, ioctls, closes it
      after spawn) — set on the master before the slave ever opens, it does not stick.
    - **`ioctl` is variadic and Apple arm64 passes variadic args on the stack** — a plain 3-arg
      P/Invoke sends the `winsize*` in x2 and the kernel reads garbage. `UnixPtyNative.WinSizeIoctl`
      pads with 8 named args so the pointer lands at sp on macOS/arm64; Linux uses the plain form.
    - **`DllImport("libc")` does not reliably resolve on glibc** (libc.so is a linker script); a
      ModuleInitializer DllImportResolver maps it to `libc.so.6` / `libSystem.B.dylib`.
    - **The pty master must be close-on-exec** (`UnixPtyNative.SetCloseOnExec`, the same Apple
      arm64 variadic padding as `ioctl`, applied right after `posix_openpt`).
      - Without it, a copy of the master leaks into every later child: the shell itself, sibling
        shells, and .NET `Process.Start` children such as the relaunched game when KSA 5949
        restarts itself (`Process.Start` + `Environment.Exit`).
      - Any exit that skips `StarMapUnload`, such as that restart, a crash or a kill, then never
        hangs up the pty, and the shells are orphaned.
      - `UnixProcessManagerTests.ClosingMaster_WithoutStop_HangsUpShell` guards this.
      - `posix_openpt` portably accepts only `O_RDWR | O_NOCTTY`, so `O_CLOEXEC` cannot be
        passed there.
    - The output pump (`UnixPtyOutputPump`) mirrors gotcha 14 — no sleeping — but blocks in
      `poll(100ms)` instead of `read` so teardown can cancel without closing the fd under a blocked
      read (`POLLNVAL` also exits the loop); exit is detected by EOF (macOS) / EIO (Linux) after
      the child dies, and a waiter thread `waitpid`s for the real exit code. `CleanupProcess`
      closes the master fd only after **both** the reader and the input-writer threads have joined
      (deliberately leaking the fd if either fails to stop — fd-reuse race), and resets `_pid` so
      `SessionManager.RestartSession` can reuse the manager.
    - Working directory uses `posix_spawn_file_actions_addchdir_np` (glibc ≥ 2.29 / macOS ≥ 10.15)
      with a graceful skip when the entry point is missing.
    - **macOS interactive shells start as login shells through `login(1)`** (`MacLoginShell`), as in
      Terminal.app, iTerm2 and Ghostty: `/usr/bin/login [-q] -flp $USER /bin/bash --noprofile --norc
      -c "exec -l <shell>"`. Without it zsh skips `/etc/zprofile` (path_helper), `~/.zprofile` and
      `~/.zlogin`, and the game's launchd environment leaves PATH bare. Only a known shell with no
      command (`-c`) or script operand is wrapped; `sh -c …` starts unchanged. Linux keeps non-login
      shells (the desktop session already sourced `~/.profile`); WSL already starts a login shell.
      - The tracked pid is `login`, which is setuid root and waits for the shell. The shell leads its
        own process group, so `StopAsync` signals login's children (`proc_listchildpids`) and their
        groups before login's group. `MacLoginShellTests` guards the login shell and the teardown.
      - Without `login(1)` or a user name, the fallback starts the shell with a `-` argv[0].
      - macOS sessions start in the home directory (`GhosttySessionManagerFactory`); other
        platforms keep the game's directory.

17. **The drag-selection anchor is a tracked grid ref, never an untracked one.** An untracked
    `GridRef` is a raw page-node pointer valid only until the next mutating engine call — PTY bytes
    flow between Begin and Extend, so scrollback pruning/reflow mid-drag would leave it dangling
    (the original use-after-free class). `GhosttyTerminalSurface` anchors with
    `Terminal.TrackGridRef` → `TrackedGridRef` (binding addition wrapping
    `ghostty_terminal_grid_ref_track` / `ghostty_tracked_grid_ref_*`): the engine moves the pin
    across mutations and relocates it to the oldest surviving content when its page is pruned;
    `ExtendSelectCells` snapshots it per call and ends the drag gracefully if the value is gone.
    The one tracked object is reused across drags via `Set()` (each tracked ref adds bookkeeping
    to every terminal mutation — don't create them per tick).

18. **Every session is ticked every frame, the inbox is bounded, and a full inbox applies
    BACKPRESSURE before it ever drops.** The PTY pumps never sleep (gotcha 14) and a surface inbox
    drains only inside `BuildFrame` (the whole inbox per tick — `MaxBytesPerTick == MaxInboxBytes`),
    so any unticked session grows its inbox without bound. `TerminalWindow.Render` ticks **all
    tabs** (dirty tracking makes quiet ones nearly free) and `GhosttyTerminalController.Update` —
    which `TerminalMod.OnAfterUi` calls even while the terminal is hidden — drains hidden windows'
    sessions at ~4 Hz on the same tick thread. When a pump-thread `Write` would overflow the 8 MiB
    cap it now **waits for the drain** (`Monitor.Wait` on the inbox lock, 500 ms budget — two
    hidden-drain cycles): this propagates flow control end to end (SSH window → guest PTY → the
    gatOS 9p stream, which drops whole *frames* at the source) instead of shearing the byte stream
    — a mid-stream drop severs a kitty APC start and the remaining base64 prints into cells (seen
    live with 1440×900 screen-stream frames, ~6.9 MB per unit). The **tick thread itself never
    waits** (a custom shell — the game console — can emit output on it; waiting would self-deadlock
    until timeout), a write that could never fit (> the whole inbox) skips straight to the drop
    path, and `Dispose` pulses parked writers out. The drop+CAN/ST heal (logged once per episode,
    `drop:N` in the perf HUD) remains as the last resort when the tick stalls past the budget.
    Pinned by `InboxBackpressureTests`.

19. **Session create/close side effects stay off the published surface.** Creation: configure new
    sessions (theme, surface events) via `SessionManager.SessionConfigurator`, which runs *before*
    the session is initialized and published — after publication the tick thread may already be in
    `BuildFrame`, and the engine is single-threaded; `CreateSessionAsync` also clones launch
    options before stamping dimensions and re-checks disposal before publishing (a window closed
    during a slow spawn disposes the orphan instead of leaking the PTY). Close:
    `TerminalSession.CloseAsync` completes synchronously on the calling thread — it detaches events
    and disposes the native surface before returning (callers must be on the tick thread;
    `TerminalWindow.CloseSession` deliberately blocks on it) and backgrounds only the PTY/process
    teardown. `Activate`/`Deactivate`/session events are raised outside `SessionManager._lock`.

20. **PTY input is queued, never written on the tick thread.** `IProcessManager.Write` on both
    real backends enqueues into a bounded `PtyInputQueue` (`Pty/Process/PtyInputQueue.cs`; 1 MiB
    cap, overflow drops the chunk and reports once per episode) drained by a dedicated writer
    thread: a PTY write blocks indefinitely while the child is not reading its input (SIGSTOPped/
    XOFF'd child + a large paste), and Write is called on the render tick thread (user input and
    engine `PtyReply` during `BuildFrame`). Write *failures* therefore surface via `ProcessError`,
    not exceptions (only "no process running" still throws synchronously). The fd/handle the
    writer uses is closed only **after the writer thread joins** — join-before-close replaces
    holding a lock across the blocking write, and a stuck pump means the fd/handle is leaked, not
    closed (gotchas 14/16). Each `StartAsync` carries a **generation token**; `CleanupProcess` and
    the exit/waiter callbacks no-op when stale, so a timed-out teardown from a previous run can
    never destroy a freshly restarted session. On Windows the command line is built by
    `ShellCommandResolver.ResolveShellCommandLine` with per-argument quoting
    (`AppendQuotedArgument`, CommandLineToArgvW rules) — never bare-space-join argv; it is the
    same join-then-split corruption the Unix side documents. Contracts pinned by
    `PtyInputContractTests`. The error channel terminates at `TerminalSession`, which subscribes
    `ProcessError` and logs at Warning — without that subscription dropped input would be
    silent, defeating the queue's whole reporting design.

21. **Game integration is failure-isolated; the input gate must never get stuck.**
    `TerminalMod.OnAfterUi` calls `controller.Render()` **unconditionally** (not only while visible):
    `Render()` early-outs when hidden and that early-out is the *only* thing that clears
    `_anyTerminalActive` (the `KSA.Program.OnKey` gate). Calling it only while visible stranded the
    flag `true` after hiding a focused terminal — a total game-keyboard black hole until the terminal
    was shown again. `Patcher.patch()` applies each Harmony patch with its own try/catch
    (`CreateClassProcessor(type).Patch()`) and classifies them required vs optional, so one drifted
    target can never abort the mod or block `InitializeTerminal()`; the menu (Mods > purrTTY, inside
    StarMap's Mods menu) is the shared `ModsMenu` module's **postfix on `Program.DrawProgramMenusHook()`**
    (KSA's empty public menu-bar extension point — called inside every menu bar after the game's own
    menus, where StarMap draws its Mods menu from a prefix), installed by `Patcher.InstallMenu` with
    its own try/catch, rather than an IL transpiler. The
    `Harmony` instance is created lazily so a StarMap reload after `unload()` re-patches, and
    `unload()` also forgets the menu callback (`ModsMenu.Uninstall`), resets `Patch01`'s held-key model and
    `Patch04_MouseBindingGate`'s swallowed-button model
    (statics survive a reload without an ALC unload — any cached environment probe must be
    re-evaluated). `Patch01` gates `Program.OnKey` while a terminal is active but **must forward a
    key release only for a key whose press it forwarded** — it tracks the game's held keys in a
    `HashSet<GlfwKey>` (`s_gameHeldKeys`, the keyboard analogue of `TerminalWindow.Input`'s
    `_appMousePressSent`). The reason both halves matter: swallowing a release of a genuinely-held
    movement key strands the game's camera/vehicle controls down (so a key the game saw pressed must
    get its release), **but** unconditionally forwarding *every* release leaks KSA's
    release-triggered toggle hotkeys — `ToggleFps`/`ToggleUi`/`ToggleThreadProfiler`/etc. fire in
    `Program.OnKey`'s `case GlfwKeyAction.Release` arm (F1–F12, Shift+E), so releasing an F-key typed
    into a focused terminal toggled game UI even though the press was correctly swallowed. The
    press-gated rule does both: a key pressed while a terminal was active is never tracked, so its
    release is swallowed too (no toggle leak), while a key pressed game-side then released after focus
    moved to the terminal *is* tracked and released (no stuck controls). NB: in current KSA the game
    only receives input at all when `ImGuiBackend.InputFallthrough` is set — the backend
    (`ImGuiBackendGlfwImpl`) forwards GLFW key/mouse to `Program.OnKey`/`OnMouseButton` **only** while
    the 3D-viewport ImGui window is hovered (`GameViewport.DrawImGui` — the `IGameViewport` implementation since KSA 5402 — sets it + `SetNextFrameWantCaptureKeyboard(false)`);
    `Patch01` gates `Program.OnKey` itself, so it works regardless of how the game routes input to it.
    **Mouse-bound game actions take a second path (KSA 5482+):** rev 5449 added mouse-button
    bindings, and `Program.OnMouseButton` now feeds a bound button straight into the private
    `Program.DispatchKeyEvent` (the same action switch `OnKey` dispatches into after its gate chain),
    bypassing both `Patch01` and `Patch03`. `Patch04_MouseBindingGate` prefixes `DispatchKeyEvent`,
    passes keyboard events through untouched (`GlfwKeyEvent.IsMouse == false` — `Patch01` already gated
    them), and applies the same "never deliver the release of a press the game didn't see" rule to
    mouse buttons — but tracked from the other side: it only sees presses that survived
    `OnMouseButton`'s own filters (popups, ImGui mouse capture), so it records the presses it
    **swallowed** (`s_swallowedButtons`) and swallows exactly their releases; unknown releases pass
    (vanilla traffic), and a press the game does see clears any stale entry. Swallowing reports
    "not handled", so `OnMouseButton` falls through to its ordinary click/camera handling. It is its
    own patch class (required list) so a drift of the private target can't take `Patch01` down with it.
    `Patch03_HotkeyGuard` null-guards the `Program.ConsoleWindow` static; the toggle hotkey is
    `repeat:false` and skipped while any ImGui text field has focus.

22. **Lock mode = `NoMouseInputs` + a separate hot-zone window; focus visuals are overlays.**
    With `TerminalWindowSettings.LockMode` on, an unfocused window is submitted with
    `ImGuiWindowFlags.NoMouseInputs`: ImGui's hover resolution skips it entirely, so clicks (and
    `WantCaptureMouse`) fall through to the game/UI beneath — and drag-move/resize are off too.
    Specifics that must not regress:
    - **Refocus needs a second window.** A `NoMouseInputs` window cannot capture its own refocus
      click, so `RenderHotZone` submits a tiny decoration-less window (anchored to a corner/side of
      the terminal rect) whose `InvisibleButton` calls `RequestFocus()` on *press*
      (`IsItemActivated`). The click-through check includes `!_wantFocus`, so the same frame the
      focus request is applied the window already accepts mouse input — no dead frame. The zone
      window pushes `WindowMinSize=(1,1)` (a small zone must not leave invisible click-eating
      window area) and its fill is drawn on the **foreground draw list** (visible above the
      terminal background regardless of ImGui z-order).
    - **Re-locking is just focus loss.** Clicking the game world or any other ImGui window
      unfocuses the terminal → next frame it is click-through again; the toggle hotkey / menus /
      hot zone refocus it. The key gate (gotcha 21) follows focus, so a locked unfocused terminal
      never eats game keys. The open grid context menu counts as focus for click-through too
      (the popup steals ImGui window focus — same reasoning as the controller's key gate);
      without it, right-clicking a locked terminal turned it click-through under its own popup.
    - **While click-through, hover must not reveal chrome** (`showChrome` gates on `!clickThrough`)
      — chrome the mouse cannot interact with reads as a bug.
    - **Focus visuals never touch layout** (gotcha 8): the focus/hover border is an
      `AddRect` on the foreground draw list; the unfocused cursor is drawn by TerminalKit's
      `GridBuilder` as a steady hollow box (shape forced when `GridStyle.Focused` is false).
    - **Cursor style/blink is the engine default, not a frontend override.**
      `Surface.SetCursorStyle` (pushed in `WireSession` and on menu change) sets libghostty's
      default style/blink: it applies immediately while the app has not issued DECSCUSR, an app's
      explicit DECSCUSR still wins, and `CSI 0 q` returns to the configured default (pinned by
      `SetCursorStyle_AppliesAsDefaultAndYieldsToDecscusr`). Blink animation is the controller's
      shared 0.53 s phase, reset to solid on every keystroke (the window's payload-free
      `InputSent` event — deliberately carries no bytes; copying them per keystroke for a
      consumer that ignores them was avoidable garbage).

23. **Kitty graphics: the engine owns the protocol; we read + composite.** `Terminal.VTWrite`
    parses and stores images + placements from APC graphics commands; purrtty never parses them.
    Each tick `GhosttyTerminalSurface.PopulateImages` reads the engine's *visible* placements
    (`KittyPlacementCursor`, tick-thread-only — the storage/image handles are transient pointers
    into engine-owned maps, valid only for that tick, so image bytes are **copied + decoded
    immediately**) and the engine resolves placement geometry against the live viewport, so scroll
    and resize track for free (no client-side tracked refs). Decoding (zlib/PNG → RGBA) is
    renderer-neutral CPU work in the backend; only ids + geometry + packed RGBA (with a content
    hash) cross the seam, plus the ids of images the engine no longer stores (`DroppedImageIds`:
    shown before, now deleted with their data, so the GPU frees their textures at once; `d=i`
    keeps the data and is not a drop). **Images are grid quads**, drawn by TerminalKit with the
    text, in windows and in-world panels alike ([Text renderer](text-renderer.md#kitty-images)):
    `TerminalGridView.Build` hands `NewImages`/`DroppedImageIds` to `GridGpuHandle.UpdateImages`
    on the render thread, which records non-blocking uploads into KSA's graphics queue. Don't hand
    a frame's images to the GPU twice from two views of one terminal with different grids, and keep
    `ResendImages()` wired: a texture that was evicted while hidden comes back only by the surface
    decoding the image again. Decode failures / oversize payloads are dropped (logged once), so a
    missing texture just means that image doesn't draw — never a crash. Known gap: virtual
    Unicode-placeholder placements (`KITTY_PLAN.md` Phase 2).
    - **The engine decodes no PNG by itself.** `GhosttyTerminalSurface` installs
      `KittyImageDecoder.DecodePngForEngine` once per process (`GhosttySys.SetPngDecoder`, libghostty-vt's
      `sys.h`). Without it every `f=100` transmission is rejected and never stored: kittybrowser's page
      frames never drew and its re-placements answered `ENOENT`. Pinned by `PngTransmission_IsDecodedAndStored`.
    - **Programs size images from the cell size in pixels, so report it.** The PTY winsize carries
      `ws_xpixel`/`ws_ypixel` (`ProcessLaunchOptions.InitialCellPixelWidth/Height`,
      `IProcessManager.Resize(cols, rows, cellW, cellH)`; ConPTY has no pixel fields) and the engine answers
      `CSI 14t/16t/18t` (`TerminalOptions.OnSize`). Both use the framebuffer cell (`TerminalWindow._cellPxW`),
      not the logical one, so images are 1:1 on Retina. Unanswered, kittybrowser guessed 16x34 px cells
      and every layer landed at the wrong scale and place.
    - **Placements carry an in-cell pixel offset** (`X=`/`Y=` → `ImagePlacement.OffsetX/OffsetY`), applied
      by `GridBuilder` in cell pixels scaled to the font cell.
    - **Reproduce kitty bugs off-GPU with `tools/purrTTY.Replay`**: it records a program against the real
      surface and replays it into PNG snapshots of the grid (see its README).

24. **`FilterCombo`/required-name fields must `EvaluateLength()` every frame.** The BRUTAL
    `ImInputString` only refreshes its `.Length` on a **true** `InputText` return, so a live read of
    the typed text reads empty while the user types unless you (a) do **not** pass `EnterReturnsTrue`
    **and** (b) call `filter.EvaluateLength()` each frame before `.ToString()`. `ImGuiWidgets.FilterCombo`
    (`src/purrTTY.GameMod/UI/ImGuiWidgets.cs`) does both; the in-world manager's name field and the theme
    dialog's rename/save fields follow the same rule. Skip it and the filter never narrows / the name
    validation never sees the typed text. Memory `iminputstring-enterreturns-true`. Selectable rows are
    id-disambiguated with `##{index}` so duplicate labels (parts sharing a template id) never collide.

25. **Closing an in-world terminal: detach synchronously, dispose two frames later; no device wait.**
    The render hooks (`GizmoPassPatch` / `RenderTranslucencyPassPatch`, gotcha 42) record each live instance's grid into the game's
    scene command buffer **on the same main thread** that drives the coordinator. So
    `InWorldTerminalManager.Remove` must, in order: remove the instance from `_instances` (the postfix
    stops drawing it at once), clear focus if it was focused, unregister it from the target registry,
    then queue it on `_pendingTeardown` (`TeardownDelayFrames = 2`); `ProcessPendingTeardown` (start of
    `OnAfterGui`) disposes it when the delay is up. `Active` is re-derived (cleared only when the list
    empties). Since the TerminalKit renderer (2026-12-06) the instance owns no GPU object: disposing it
    disposes its `GridGpuHandle`, which **retires** the instance buffers and descriptor sets to the shared
    `TerminalGridRenderer`; they are freed `FramesInFlight + 1` frames later in `BeginFrame`, after every
    command buffer that could reference them has completed. There is **no `WaitIdle`** anywhere on this
    path; do not add one, and never free a grid's buffers directly. A **grid resize is just a record
    change** (`TrySetGridSize` clamps and commits cols×rows): the next `Tick` resizes the engine grid
    + PTY (ConPTY resize / `TIOCSWINSZ`→SIGWINCH, the running app reflows like a 2D-window drag) and the
    grid rebuilds; the instance buffer grows by doubling if needed (the old one retired the same way). No
    recording pause and no GPU rebuild. `Recreate` (Remove + Create preserving name + focus; the shell
    restarts) is only the fallback when a live resize is refused (disposed/failed instance).

26. **Shutdown is the opposite rule: never touch the Vulkan device.** The mod only unloads at game
    shutdown, by which point the game has already destroyed the Vulkan device. Calling `WaitIdle` /
    `Destroy*` on it faults with an `AccessViolationException` — a **corrupted-state exception that
    managed try/catch cannot trap**. So the coordinator's `Dispose` and `InWorldTerminalInstance.Dispose(freeGpu: false)`
    skip every GPU free (the process is exiting; the driver/OS reclaims the VRAM) and only close each
    shell session (device-free) to avoid orphaned child processes. The mid-session Close path
    (gotcha 25) retires buffers to the renderer instead (the device is alive there). Do **not** "fix" the shutdown by
    wrapping the device calls in try/catch; an AVE is uncatchable and the only correct move is not to
    make the call. The same applies to the shared renderer: `TerminalMod`'s unload calls
    `TerminalGpu.Shutdown(freeGpu: false)` (drops the `TerminalGridRenderer` without any Vulkan call) and
    then `TerminalText.Shutdown()` (closes the FreeType faces; CPU only). `freeGpu: true` (device alive)
    waits idle and disposes everything; nothing calls it today.

27. **(Superseded 2026-12-06.) Each in-world instance was one extra off-screen pass + queue submit per
    frame.** That was the deleted render-to-texture path (`OffscreenRenderTarget`, `PerFrameRenderer`,
    `SharedQuadResource`). Now an instance costs one instanced draw (one pipeline bind, two descriptor
    sets, push constants, `Draw(6, quads)`) inside the scene pass, plus a GridBuilder pass that only
    rebuilds changed rows; its GPU memory is its instance buffers (one per frame slot, ≥ 12 KB each).
    The glyph stores are shared with every other terminal. N is still bounded by the CPU cost of N
    shells.

28. **In-world transparency is premultiplied-alpha, and faithful to the theme's three opacities.**
    The panel honors `BackgroundOpacity` / `ForegroundOpacity` / `CellBackgroundOpacity` so the 3D world
    shows through, exactly like a 2D window. `InWorldTerminalRenderer.Tick` builds the grid with
    `GridStyle.FillBackground` (one quad over the whole grid in the default background, alpha ×
    `FillOpacity` = `BackgroundOpacity`), cell backgrounds × `CellBackgroundOpacity` (cells in the
    default colour draw nothing over the fill) and text/decorations/cursor × `ForegroundOpacity`.
    TerminalKit's shader outputs linear, premultiplied colour for world targets and the pipeline blends
    with `One`/`OneMinusSrcAlpha`; keep the two together (a straight-alpha blend over premultiplied
    output double-applies alpha). Text uses Ghostty's linear-corrected alpha (`GridStyle.LinearCorrect`)
    against the cell background, so glyph weight in the linear scene target matches a gamma-blended 2D
    window. `WorldDepthTested` depth-**tests** (reverse-Z `GreaterOrEqual`) but does
    **not write** depth, so translucent fragments don't occlude each other; because it never writes depth,
    the draw must happen **after** every KSA pass that reads the depth buffer to repaint colour from
    scratch (atmosphere/clouds/ocean) — see gotcha 32. Always-on-top billboards use `WorldOnTop` (no
    depth test). The panel's colours are mapped through the inverse of KSA's tone mapping, scaled by its
    `Brightness` (gotcha 42). (Before
    2026-12-06 this was an off-screen texture composited by a custom quad shader; both are gone.)

29. **Saved layouts are an opt-in set on top of session-only terminals.** A *layout* is a named set of
    terminals (2D windows **and** in-world instances) persisted as one TOML file in
    `<config>/.purrTTY/layouts/` (`LayoutCatalog`/`LayoutTomlFormat` in `src/purrTTY.Display/Layouts/`);
    the orchestrator `LayoutManager` + the "Layouts…" dialog live in `src/purrTTY.GameMod/Layouts/`. Rules
    that must not regress: **apply is always user-initiated** — no auto-apply on game start, no default
    layout, no env gate; on apply a terminal whose name collides with a live one is **logged and
    skipped** (`TerminalTargetRegistry.IsNameAvailable` pre-check) and the rest still load;
    `LayoutManager.Apply` is pumped from `TerminalMod.OnAfterUi` (main thread; in-world `Create` used to
    need an active ImGui frame to measure the cell, which the TerminalKit renderer no longer does);
    **2D windows persist position+size only** (cols/rows + font are derived live),
    while in-world entries persist cols/rows (grid size) + anchor; and in-world anchor identity is
    **best-effort** — only `Vehicle.Id` is reliably stable across restart, `Part.Id`/`SubPart.Id`
    resolve "first match" (docs/plans/TERM_MANAGER_PLAN.md §3.5). Teardown of a set uses the same safe paths
    (`controller.CloseWindow` / the in-world deferred teardown).

30. **The layout persistence layer stays dependency-light: no Tomlyn POCO serializer, no `ModLog`.**
    `LayoutTomlFormat` parses to the Tomlyn **DOM** on load and **hand-emits** the TOML text on save,
    and `LayoutCatalog`/`LayoutTomlFormat` do **not** call `ModLog`. Both Tomlyn's reflection-based
    POCO (de)serializer **and** Brutal.Logging's interpolated `LogString` handler pull
    `Microsoft.Extensions.ObjectPool` (assembly v11) from the host runtime — present in the running
    game but **absent from the reference-assembly set used by tests/CI**, where either throws
    `FileNotFoundException` at first use. So the Display-side leaf layer is kept free of both (DOM +
    hand-emit, silent graceful failure); user-facing logging lives in the GameMod `LayoutManager`
    (in-game only). Don't reintroduce `TomlSerializer.Serialize(poco)` or `ModLog.Log.*` into
    `src/purrTTY.Display/Layouts/` — the layout round-trip tests in `purrTTY.Display.Tests` would then fail
    to load ObjectPool.

31. **In-world part anchors follow a decoupled/docked part by object identity (within a session).**
    A part-mode anchor persists `(vehicleId, partId, subPartId)` (best-effort — docs/plans/TERM_MANAGER_PLAN.md
    §3.5), but at runtime `InWorldQuad` resolves that **once** to a live `Part` and then **follows the
    Part object** instead of re-resolving "part-id within vehicle-id" every frame. KSA decoupling/docking
    **moves the same `Part` instance** into the new vehicle (`Decoupler.Decouple` → `Vehicle.Split` →
    `PartTree.TransferPart` re-points `part.Tree`; `Part.InstanceId` is never reassigned), so
    `VehicleLookup.FindContaining(part)` — a reference-identity search across `Universe.CurrentSystem`
    vehicles (and sub-parts) — relocates the part in whatever vessel now owns it, and the transform flows
    through that current vehicle. Caveats baked into the code: identity is **session-only** (the `Part`
    object / `InstanceId` are per-run and NOT persisted — a new run re-resolves from the persisted ids);
    the cache is **invalidated when the target ids change** (a live Configure-panel edit); and only a
    **specifically-targeted** part is followed — the empty-target "first part" default keeps re-resolving
    so it stays with the controlled/target vehicle rather than chasing a decoupled chunk. A tracked part
    that vanishes from every vehicle (destroyed) drops the cache and re-resolves.

32. **The in-world quad postfixes `SuperMeshRenderSystem.RenderTranslucencyPass`, not `RenderMainPass`
    — atmosphere/clouds/ocean draw between the two and don't know about non-depth-writing quads.**
    (The main viewport now draws later still, in a prefix of `GizmoPass.Run` after bloom; gotcha 42.
    The reasoning below is why neither hook may move earlier.)
    KSA's frame (`Program.RenderGame`) draws all *opaque* geometry — vehicle parts, the planet's solid
    terrain/distant-sphere body — inside `SuperMeshRenderSystem.RenderMainPass`'s render pass, all of
    which correctly depth-test/write and so are correctly occluded by/occlude the quad. But **after**
    that render pass ends, `OceanRenderer.Render` (its own `VkRenderPass`, same depth/color images) and
    `PlanetTransparenciesRenderer.Render` → `AtmosphereRenderer.RenderWithCompute` (a **compute** shader
    that `imageLoad`/`imageStore`s the resolved offscreen color image directly, gated by a ray-sphere
    intersection against the atmosphere shell) both run, reading the **existing depth buffer** to decide
    how to repaint color at every pixel — with no notion of a translucent quad that drew color there
    without writing depth. The result: atmosphere/clouds/ocean unconditionally overwrite the quad
    wherever it overlaps a planet, producing a hard cutout following the planet's silhouette (looks like
    normal depth occlusion but isn't). Postfixing `SuperMeshRenderSystem.RenderTranslucencyPass` instead
    — the pass KSA itself uses for translucent scene geometry (glass, particles) — runs after both
    offenders, so the quad survives. **Since KSA 5482 (rev 5408, "bloom renders after translucency")**
    the main flight pass runs the MSAA colour resolve, the underwater tint, sun + global bloom (global
    Kawase bloom is on by default and touches every pixel) and the selected-part outline *after* this
    pass, so the quad is now post-processed like KSA's own glass/particles — slightly softened and
    dimmed by bloom. That is accepted as intended (the quad reads as world geometry); the VAB editor
    pass already bloomed translucency before 5482, and secondary viewports (kitten cams) run their only
    bloom — sun bloom — before it. **KSA 5554 (revs 5530/5534)** adds atmosphere and terrain to
    secondary viewports; their `RenderAtmosphereOnly` call also precedes translucency, so the
    same injection point remains valid. The postfix still draws with the **main camera** in every
    viewport; secondary-camera placement is an existing limitation, not validated by the offline
    upgrade checks. **KSA 6067 (rev 6016)** added six `ViewportType.ReflectionProbe` viewports (the
    experimental vessel cubemap reflections) that run this pass too; the postfix skips them, or every
    vessel would reflect main-camera ghost panels. Review every new `ViewportType` the same way. Since
    6067 (rev 6035) the scene depth is `D32SFloatS8UInt` with the g-buffer material id in the stencil;
    the panel scope attaches it as depth only and the grid pipelines declare no stencil format, which is
    valid only while no stencil attachment is bound. None of those later passes re-derive colour from depth, so gotcha 32's cutout can't
    return through them. Three consequences baked into the fix:
    - **The pipelines are built for dynamic rendering, not a classic `VkRenderPass`.**
      `RenderTranslucencyPass(useCustomRenderPass:true)` uses `vkCmdBeginRendering`/`EndRendering`, not
      a classic `VkRenderPass` handle — a pipeline bound to one is not valid inside a
      dynamic-rendering scope. TerminalKit's grid pipelines chain a `VkPipelineRenderingCreateInfo`
      and are cached per `GridDrawTarget` (colour format, depth format, sample count, kind). The patch
      passes the formats and `Samples` of the viewport's own `OffscreenTarget` (`ColorAttachment`,
      `DepthAttachment`) that it opens the scope over, so the pipeline always matches the attachments,
      like KSA's own `PartModelGlass` pipeline (which draws in the same post-atmosphere slot,
      immediately before the translucency pass). (KSA 2026.8.5.5168 / rev 5154
      deleted `Program.OffScreenPass`, `KSA.OffscreenTarget`, `KSA.RenderTarget` and `KSA.Framebuffer`;
      `ColorAttachment`/`DepthAttachment` on the replacement `KSA.Rendering.RenderTarget` already resolve
      to the MSAA images when multisampled, so no separate `msaa ? … : …` probe is needed.)
    - **The postfix reopens its own dynamic-rendering scope.** Unlike `RenderMainPass` (which leaves its
      render pass open for the caller to `EndRenderPass`), `RenderTranslucencyPass` calls its own
      `BeginRendering`/`EndRendering` internally and returns with the scope already closed — a postfix
      can't simply append draws into it. `RenderTranslucencyPassPatch` instead issues the same entry
      barriers plus a second `BeginRendering` (`LoadOp.Load` for both color and depth) that KSA's own
      `RenderTranslucencyPass` / `PartModelGlass.WriteCommandsColor` use for their identical scopes,
      draws every live instance's grid, then `EndRendering`s — a self-contained second dynamic-rendering
      scope layered on top, not a modification of KSA's own pass.
    - **The entry barriers must declare the write access the quad performs.** Since rev 5154 every
      `RenderImage` tracks its own layout/access state: `PipelineBarrier2(image, state)` takes its
      *source* from the image's recorded state and records `state` as the source of the **next**
      barrier (so no hard-coded source state can drift). The quad blends (reads + writes) colour and
      depth-tests against depth the translucency pass just stored, so the patch declares
      `ColorAttachmentReadWrite` + `DepthStencilAttachmentReadWrite` — exactly what
      `RenderTranslucencyPass` declares. It used to declare the read-only `ColorAttachmentRead` (and no
      depth barrier), which left the quad's writes out of the next barrier's source scope; harmless-ish
      while the next consumers were other colour-attachment passes, but since 5482 the next consumer is
      the MSAA resolve / bloom **compute** read. A write-access state also defeats
      `RenderImage.CreateBarrier`'s "same state and no writes → skip" shortcut, so the barrier is
      always emitted.

33. **Kitty video re-decode is content-hash-driven; the payload LENGTH is not a change signal.**
    Video-style producers (terminal-doom, the gatOS `/sim/display` screen stream) delete and
    re-transmit the *same* image id every frame. `GhosttyTerminalSurface.PopulateImages` used to
    detect the re-transmit by comparing the stored payload's byte length — but raw-format (`f=32`)
    frames of fixed dims **all have identical length**, and consecutive zlib frames often collide
    too, so the frontend texture froze on frame 1 forever. It now compares an FNV-1a-64 content
    hash computed straight over the engine's stored payload (`KittyPlacementCursor.HashImageData`,
    a purrtty binding addition — 8-byte lanes, no copy, no allocation), and evicts hash entries
    whose image lost its last visible placement (an id deleted and later re-created always
    re-decodes). Pinned by `KittyScreenStreamAssetTests` using real gatOS frames vendored under
    `tests/purrTTY.Terminal.Tests/Assets/` (equal-length A→B re-transmit must re-emit; a still image
    must NOT re-decode per tick).

34. **(Fixed since libghostty-vt 1.0.) The pre-GA native memory-corrupted on kitty `o=z` (zlib)
    payloads of compressible data.** Committing a chunked `a=T,o=z`
    transmission whose deflate stream contains real back-references (any real image; minimal
    repro: zlib of 230 KB of zeros → 2 239 B payload) corrupts the heap inside `VTWrite` —
    usually a segfault, sometimes silent (the crash point is layout-dependent), which also
    explains historic in-game misrendering. Payloads that barely compress (noise, ratio ≈ 1)
    happen to survive, which is why small synthetic tests never caught it. Raw `f=32` is fully
    correct end-to-end (pixel-exact vs ground truth) and is what the gatOS stream now sends;
    PNG (`f=100`) transmits are silently ignored by this native build (no placement — treat as
    unsupported). The repro is preserved as the `[Explicit]`
    `KittyScreenStreamAssetTests.ZlibRealFrame_CrashesPinnedNative_KnownBug` — run it after any
    native pin bump; when it passes, zlib may be re-enabled stream-side and gotcha updated.

    **Root cause (isolated 2026-07-02): a `zig 0.15.2 std` bug, NOT ghostty's code — a pin bump
    alone will not fix it.** Ghostty's `LoadingImage.decompressZlib`
    (`src/terminal/kitty/graphics_image.zig`, byte-identical from our pin through ghostty main)
    drives `std.compress.flate.Decompress` through the `std.Io.Reader` plumbing; std's
    `streamIndirectInner` builds its 64 KiB-window `Writer` with `rebase = unreachableRebase`,
    but `writeMatch` calls `writableSlicePreserve(history_len=32 KiB, len)` which *does* rebase
    when a back-reference write straddles the window end — guaranteed once decompressed output
    exceeds ~64 KiB with matches (i.e. any real image). Debug builds panic at the `unreachable`;
    the shipped `ReleaseFast` native turns it into silent heap corruption. Reproduced standalone
    in ~15 lines of zig (fixed Reader over the payload + `appendRemaining`, ghostty's exact
    code). Upstream: zig issues #25032/#25035 (same `flate.Decompress` streaming family,
    milestone "urgent") are **open**, code unchanged on zig master. Paths to re-enable zlib:
    (a) a future zig release fixes flate and the native is rebuilt (zig 0.15, cross-compile
    commands in the vendored README), or (b) patch ghostty's `decompressZlib` to bypass the
    broken Reader plumbing (e.g. drive `streamRemaining` into a `Writer.Allocating`, whose
    rebase is real) and rebuild. Either way, the `[Explicit]` repro test is the gate.

    **RESOLVED 2026-07-02, upstream since libghostty-vt 1.0:** purrTTY first shipped a patched
    native whose `decompressZlib` avoided the broken Reader; the same fix landed upstream (1.0
    decodes kitty zlib through Wuffs), so the GA release purrTTY now builds unmodified decodes
    `o=z` correctly. `ZlibRealFrame_DecodesToGroundTruth` (real o=z frame, pixel-exact decode)
    is the standing gate on every libghostty-vt bump; the gatOS stream default is `rgba-zlib`.
    PNG (`f=100`) still needs a host decoder the lib build does not wire, so it stays unsupported.

35. **(Retired 2026-12-06.) Kitty images drew in the in-world (off-screen) terminals via main-backend
    textures.** That relied on the deleted off-screen ImGui pass. In-world panels now draw kitty
    images as TerminalKit grid quads, like windows (gotcha 23); textures are freed through the
    renderer's retire queue when the panel's grid is disposed.

36. **libghostty-vt lib builds default the kitty image-storage limit to 10 MB — set it.**
    Ghostty's `.lib` artifact defaults `kitty_image_storage_limit` to 10 * 1000 * 1000
    (`Terminal.zig` / `Screen.zig`, "more conservative with memory by default"), vs 320 MB in
    the full app. A large kitty video frame (gatOS screen stream at 1440x900 raw = ~5.2 MB)
    means TWO frames exceed 10 MB — and ghostty's `addImage` limit check runs BEFORE the
    same-id replace frees the old copy, so at the default every re-transmit of the fixed video
    id triggered a full evict+realloc of the whole image, and the eviction path removes
    placements without `untrackPin` (a tracked-pin leak per frame, unbounded; q=2 hides every
    resulting error until placements silently stop being created and the video freezes while
    text keeps working). `GhosttyTerminalSurface` now sets 256 MiB at construction via the
    binding's `Terminal.KittyImageStorageLimit` (C option 16; the get key is `TerminalData` 26),
    which restores the true in-place replace. (1.0.2 still defaults lib builds to 10 MB.) The
    pre-GA native also leaked a tracked pin per replaced or evicted placement; purrTTY carried a
    patch for it, and libghostty-vt 1.0 fixed it upstream, so per-frame `a=T` re-displays no
    longer leak.

    **Since 1.0, re-transmitting an image id deletes that image's placements** (the kitty spec's
    rule; the pre-GA native kept them). A steady-state video frame sent as bare `a=t` therefore
    replaces the pixels but leaves nothing on screen until something re-places it. Re-display
    with `a=T`, or follow the `a=t` with `a=p` for the same id and placement id.
    `ZlibVideo_KeyframeThenTransmitOnlyReplace_DropsPlacement_PutRestoresPixelExact` pins this.
    The gatOS screen stream's old "a=T keyframe ~1/s, a=t in between" shape blanks between
    keyframes against this engine, so it must re-place every frame.

37. **`ImageEx` is a `readonly struct` whose `Dispose()` NREs on `default` — never dispose one
    unguarded.** `Brutal.VulkanApi.Abstractions.ImageEx.Dispose()` is a bare
    `Allocator.FreeAllocation(in AllocationInfo)`, and `Allocator` is a reference: on
    `default(ImageEx)` it is `null`, so calling `Dispose()` throws a bare
    `NullReferenceException` with no useful message. This bites in the recreate-in-place idiom, where
    the constructor calls `Resize()` and `Resize()` starts by tearing down the previous allocation —
    on the *first* call there is no previous allocation. It killed **every** in-world terminal
    creation during the KSA 2026.8.5.5168 upgrade (`OffscreenRenderTarget` had just taken over the
    attachment allocation from the deleted `KSA.RenderTarget`/`KSA.Framebuffer`, whose `Target != null`
    class check the struct rewrite silently dropped). The fix is to hold the allocations as
    `ImageEx?` so `null` unambiguously means "nothing allocated" and teardown is `?.Dispose()`; a
    handle check (`.VkImage.VkHandle != 0`) happens to work too but relies on `ImageAllocationInfo`
    staying a struct. Both in-world catch sites log the full exception (`{ex}`, not `ex.Message`) so
    the next such failure names its frame instead of just "Object reference not set to an instance of
    an object." (`OffscreenRenderTarget` was deleted on 2026-12-06; the rule stands for any `ImageEx`
    owner.)


38. **(Historical since 2026-12-06.) Dispose the whole `VertexInput` on KSA 5801 / Brutal 2026.11.**
    It implements `IDisposable` and owns `Bindings`, `Attributes` **and** a private
    `PtrOwner<VkPipelineVertexInputStateCreateInfo>`; disposing only the lists leaves the create-info
    allocation to its owner's finalizer. The only owner, `SharedQuadResource`, was deleted with the
    off-screen path (TerminalKit pipelines use no vertex input). If a `VertexInput` comes back, dispose it
    once at teardown; the Brutal native collections have no finalizer, so every owned collection needs
    deterministic disposal.

39. **(Historical since 2026-12-06.) The off-screen ImGui pass was colour-only dynamic rendering with
    explicit barriers (KSA 5901).** Rev 5816 moved `ImGuiBackendVulkanImpl` to dynamic rendering with a
    required `ColorFormat` and no depth format, so the deleted `PerFrameRenderer` recorded a colour-only
    `BeginRendering` scope with explicit `Undefined` → attachment → `ShaderReadOnlyOptimal` transitions.
    The off-screen pass is gone; what remains true is that KSA's ImGui backend renders inside a
    dynamic-rendering scope whose colour/depth formats and sample count it publishes in its
    `RenderState`, which is exactly what the grid callback reads (gotcha 40).

40. **Terminal text is TerminalKit, not ImGui.** Terminal fonts are not in the ImGui atlas (no
    `PushFont`, no `CalcTextSize` for cells): `TerminalText` owns the one FreeType/HarfBuzz engine and
    `TerminalGpu` the one Vulkan renderer (design: [Text renderer](text-renderer.md)). Rules:
    - **Build screen grids at font size × framebuffer scale, draw at scale 1.** ImGui layout, cols/rows,
      mouse mapping and the grid snap use the logical cell (pixel cell / scale); the bridge snaps the
      origin to a whole framebuffer pixel so nearest atlas sampling is exact.
    - **Do not rebuild a grid between `AddToDrawList` and the ImGui render.** The callback draws the
      `GridGeometry` as it is when KSA replays the draw data, and instances are copied at most once per
      frame (a mid-frame rebuild shows next frame).
    - **The callback needs KSA's published render state.** `TerminalGpu.ResolveKsaImGui` casts
      `ImGui.GetPlatformIO().Renderer_RenderState` to `ImGuiBackendVulkanImpl.RenderState*`; if KSA stops
      publishing it, grids silently stop drawing (`ImGuiGridBridge.MissingContextCount` counts the
      misses). Check it on every KSA upgrade.
    - **Writers of `FrameRow` must set `Version = FrameRow.NewVersion()`** on every rewrite: renderers
      rebuild only rows whose version changed, so a forgotten bump shows stale text.
    - **Every TerminalKit call is render-thread only**, and steady state must not allocate (see the
      zero-allocation rules in the text-renderer concept).
    - **If the fontstack natives fail to load**, `TerminalText.Engine` is null (logged once) and terminals
      draw no grid; if hb-gpu's shader source is missing, `HbGpuAvailable` is false and in-world text is off.

41. **In-world terminals tick at the end of the frame, not in `OnAfterGui`: StarMap's `AfterGui` hook does not
    run while the game UI is hidden (F2).** `TerminalMod.TickFrame`, run by `PostRenderPatch` (a postfix
    on `Program.PostRender`, inside the game profiler's frame, see [Profiling](profiling.md)) or else by
    `TerminalMod.OnAfterFrame` (`[StarMapAfterOnFrame]`, a postfix on `Program.OnFrame`, after the
    profiler's frame has ended), calls `InWorldTerminalManager.OnFrame(dt)`, which calls each live
    instance's `Frame` → `InWorldTerminalRenderer.Tick` (drain the PTY, resize, rebuild changed rows).
    A failure there retires that instance, like a failed draw. Ticking from `OnAfterGui` froze every
    panel with the UI hidden (the scene pass still drew them, with stale text). Keep in `OnAfterGui`
    only the manager UI and the deferred dev-gate create (it measures the font cell). The tick runs
    after the frame has rendered, so the scene pass draws a tick's grid one frame later, which
    is harmless. Picking, focus and input need an ImGui frame but must not depend on the HUD either:
    `InWorldInputPatch` runs `InWorldTerminalManager.TickInput` in a postfix on
    `Program.OnDrawUiConsole`, which KSA calls every frame inside the ImGui frame (after the UI, before
    `ImGui.Render`) whatever `Program.DrawUI` is. The 2D windows' focus flag counts only in a frame
    whose GUI pass (`OnAfterGui`) ran: with the UI hidden it is stale. Keyed on the pass rather than
    `Program.DrawUI`, so it stays right when Unscience's "You Didn't See Anything" runs the GUI pass
    (and keeps purrTTY windows up) with the UI hidden. If the patch fails, `OnAfterGui` runs the input as before.

42. **In-world panel colours go through the inverse of KSA's tone mapping, and the main view draws them
    after bloom.** The scene is HDR and KSA exposes and tone-maps it (`Program.TonemapData`: tone mapper,
    exposure 1.25 and gamma 2.2 by default, Hable curve; GT7 against the paper white in HDR). A panel
    written at its theme colours reads grey; the old fix, a linear `Brightness` of 4, pushed saturated
    colours into the tone curve's shoulder (htop's green turned pale yellow, cyan white, a navy
    background vivid blue) and made the text bloom. Now `KsaSceneOutput` (GameMod `InWorld/Display`)
    rebuilds TerminalKit's scene output LUT (`TerminalGpuResources.SetSceneOutputLut`) from
    `SceneToneCurve.BuildInverseLut` (purrTTY.Display `Rendering/`, a port of KSA's `Tonemapping.glsl`
    for every tone mapper, pinned by `SceneToneCurveTests`) whenever those settings change, and the
    shader writes, per channel, the scene value KSA turns back into the theme colour (theme white is
    about 1.17 with the defaults). Exact for greys and for per-channel tone mappers (Hable, the
    default); close for AgX, ACES fitted, Reinhard luma and GT7. One LUT serves all viewports: in HDR a
    secondary viewport (which composites in SDR) is slightly off. `GizmoPassPatch` (a prefix on
    `GizmoPass.Run`) draws the main viewport's panels: in flight that runs after the sun/overall bloom
    and the copy back into the MSAA image, with depth still bound, so panels are depth-tested but not
    bloomed (in the vehicle editor it runs before bloom). `RenderTranslucencyPassPatch` skips the main
    viewport once that patch applied (`GizmoPassPatch.Applied`, set by `Patcher`) and still draws
    secondary viewports. `Patcher` withdraws `GizmoPassPatch` when another owner has a `bool` prefix on
    `GizmoPass.Run`: the macOS port's `OverlaySkip` returns false there whenever no gizmo is on screen,
    which skips our prefix too (and the MSAA copy-back and resolve), so the panels never drew. On the
    port the main view's panels therefore draw in the translucency pass, before bloom. `InWorldTerminalRecord.Brightness` (default `DefaultBrightness = 1`, copied by
    `Clone`, not written to layouts or the manager UI yet; the `purrtty.world` agent command takes
    `brightness`) multiplies the display-linear colour before the LUT, so 1 is the theme exactly and
    lower dims; it never touches alpha, so the three opacities (gotcha 28) are unchanged.

43. **On macOS, ImGui's `io.KeyCtrl` is Cmd: read modifiers through `TerminalModifiers`.** Dear ImGui
    1.90.7+ (KSA ships 1.92.2) swaps Ctrl and Super in `AddKeyEvent` while `io.ConfigMacOSXBehaviors`
    is set (the Apple default), so `io.KeyCtrl` is Cmd and `io.KeySuper` is the Ctrl key. Reading
    `io.KeyCtrl` sent Cmd+L to the shell as `^L` and dropped Ctrl+L. `TerminalModifiers.Read` undoes
    the swap from that flag (not the OS); `TerminalInputEncoder` and the window's mouse path use it.
    On macOS Cmd never reaches the PTY (Cmd+C/V copy and paste, other Cmd chords are dropped), the
    AltGr heuristic is off, and Option is Alt: `Ghostty.Vt.KeyEncoder.MacosOptionAsAlt` (default
    `True`, Ghostty's `macos-option-as-alt = true`) is re-applied after every `ConfigureFromTerminal`,
    which resets it. Alt chords are encoded from key presses with no `Text`, so the engine prefixes
    ESC to the unshifted codepoint (Alt+Shift+key sends the unshifted key, on every platform). The
    in-game toggle hotkey still reads ImGui's swapped flags, so a binding saved as Ctrl is Cmd on
    macOS. Option+Left/Right send ESC b / ESC f (`MacTextEditingKeys`, Ghostty's default macOS
    binds, ahead of the encoder): the encoder's `\e[1;3D` is unbound in zsh/bash and prints `;3D`.
    Cmd+Left/Right/Backspace send ^A/^E/^U (also Ghostty's), the only Cmd keys that reach the PTY.
    Pinned by `TerminalModifiersTests`, `KeyEncodingAltTests` and `MacTextEditingKeysTests`.

44. **Every reported key press is owed a release, and the encoder decides what each event is worth.**
    Kitty keyboard apps that push "report event types" (flag 2) treat a key as held until its release
    arrives: terminal-doom (libvaxis) pushes `CSI > 31 u` and moves, turns and fires for as long as a key
    is held. `TerminalInputEncoder` used to send only presses (auto-repeat as more presses, typed text as
    bare text, no modifier keys), so every key stayed held in the app forever and opposite keys cancelled
    out. It now sends what Ghostty's apprt sends: `Press` on ImGui's down edge, `Repeat` on its repeat
    ticks, `Release` when the key comes up, and the Shift/Ctrl/Alt keys themselves (physical keys, the
    macOS Ctrl/Super swap undone; Super never). The engine's encoder (`ConfigureFromTerminal` reads the
    app's flags) emits nothing for a release or a modifier key in legacy mode, so ordinary shells see no
    change. `HeldKeys` records each reported press; lifted keys are released before any early return
    (suppressed frames, Cmd chords), a terminal taking the keyboard releases the previous one's keys, and
    `TerminalInputEncoder.EndFrame` (after `OnAfterUi`) releases them when no terminal took the keyboard
    that frame. Keys a keybind consumed (Cmd chords, `MacTextEditingKeys`) are not recorded, as in
    Ghostty. Under "report all keys as escape codes" (flag 8) text keys are key events too, with the
    frame's typed characters attached (`HeldKeys.PairText`: one key takes all the text, else one each
    when the counts match, else none); otherwise typed text is still sent as text and only the release
    goes through the encoder. Two engine inputs matter, both as Ghostty's apprt sets them: the unshifted
    codepoint is set even when `Text` is (without it a typed key under flag 8 encodes as bare text), and
    Shift is a consumed modifier when it produced the text (without it Shift+W under flag 1 encodes as
    `CSI 119;2u` instead of `W`). `PURRTTY_KEY_DIAG=1` logs every encoded event with its bytes. Pinned
    by `KittyKeyboardEventTests` and `HeldKeysTests`.

45. **Windows: purrTTY runs shells on its own ConPTY, and repairs the control strings ConPTY cuts open.** The
    system's ConPTY (kernel32 `CreatePseudoConsole`, conhost.exe; still so on Windows 11 24H2, build 26100)
    parses everything the shell writes and re-renders it: it answers DA1 itself (no sixel), drops APC
    (kitty graphics, and the `a=q` query) and DCS (sixel). kittybrowser's `kb doctor` then found no graphics
    and forced modes drew nothing. purrTTY therefore ships the ConPTY Windows Terminal ships
    (`Microsoft.Windows.Console.ConPTY`: `conpty.dll` + `OpenConsole.exe`, win-x64, flat beside the mod DLL;
    conpty.dll starts OpenConsole.exe from its own folder, so it is loaded by full path).
    `ConPtyNative` picks it when both files are there and falls back to the system's otherwise;
    `PURRTTY_CONPTY=inbox` forces the system's, and the log line `ConPTY: ...` says which ran. That ConPTY
    passes APC, DCS and the queries through to the engine. One flaw remains: when the program calls a console
    API that needs the cursor while another of its threads is half-way through writing a long string (kb's
    writer sends 16 KiB pieces), ConPTY puts `ESC [ 6 n` and then a CUP *inside* the string, and waits for
    the answer. The engine ends the string at that ESC, so the rest of the image's base64 lands on the
    screen as text. `ConPtyStringRepair` (in the pump) holds each control string back until its terminator
    and hands any complete CSI found inside it on at once, ahead of the string, so the query is answered
    without delay and the image arrives whole (`ConPtyStringRepairTests`). Strings over 8 MiB pass
    unrepaired. ConPTY's winsize still has no pixel fields: programs ask with `CSI 14t/16t`, which the
    engine answers.
