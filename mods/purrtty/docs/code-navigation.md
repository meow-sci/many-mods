---
type: Reference
title: "Code navigation"
description: "File-by-file map of the binding, backend, frontend, text renderer (TerminalKit), PTY layer, game mod, custom shells, in-world subsystem and layouts."
tags: [code, navigation, architecture]
---

# Code Navigation Guide

Start here:
- Solution: `purrTTY.slnx` (in `mods/purrtty/`); entry project `purrTTY.GameMod.csproj` (sources in
  `src/purrTTY.GameMod/`); other projects under `src/`, `vendor/`, `tests/`
- Build config + KSA DLL paths: the repository's root `Directory.Build.props` + `mods/purrtty/Directory.Build.props`
- Migration plan + status: `docs/plans/LIBGHOSTTY_ANALYSIS.md`; provenance/licensing: `vendor/Ghostty.Vt/README.md`, `THIRD-PARTY-NOTICES.md`

## Vendored binding (`vendor/Ghostty.Vt/`)

- Engine surface: `src/Terminal.cs`, `src/RenderState.cs`, `src/TerminalOptions.cs`, encoders (`src/KeyEncoder.cs`, `src/MouseEncoder.cs`)
- Native P/Invoke: `src/Native/NativeMethods.cs` (+ `NativeMethods.Selection.cs`, `NativeMethods.TrackedGridRef.cs`)
- Native loader (KSA ALC): `src/Native/NativeLibraryResolver.cs` (ModuleInitializer + `SetDllImportResolver`)
- purrtty additions: `src/Terminal.Selection.cs` (selection + default cursor style/blink + `Terminal.TrackGridRef` + `Terminal.HasSelection` — a cheap native no-value probe surfaced as `ITerminalSurface.HasSelection` for UI enable-state), `src/TrackedGridRef.cs` (tracked grid refs — engine-owned references that follow their cell across mutations and survive scrollback pruning; used for the drag-selection anchor, see gotcha 17), `MaxScrollback` in `TerminalOptions.cs`, per-row `RowSelection` in `RenderState.cs`, and the **render-hot frame read path** in `src/RenderState.FrameReader.cs`: `RenderFrameReader` (forward-only row/cell reader — ~2 native calls per cell, 3 for styled cells, one reused cells handle per frame), `RawCell` (managed bit-decode of the packed `page.Cell` u64: content tag / codepoint / style_id / wide / content-bg — replaces per-field `ghostty_cell_get` round-trips), `RenderState.ClearDirty()` + `RenderFrameReader.ClearRowDirty()` (the engine only ever RAISES dirty flags — the consumer must clear them after each frame or `Dirty` reads Full forever), `RenderState.ReadColors(...)` (allocation-free palette read for the per-frame path — the convenience `Colors` getter allocates), UTF-8 grapheme-cluster reads into caller buffers, and `RawCellLayout.Validate()` — a runtime cross-check of the managed decode against `ghostty_cell_get` so a native pin bump that changes the bit layout fails loudly (run once per process by `GhosttyTerminalSurface`, and as the `RawCellLayout_MatchesNativeAccessors` test). The older `RenderStateRowEnumerator`/`RenderStateCellEnumerator` remain but are off the render path; use `GridRef.GetCell()` for a fully-populated cell. **Kitty graphics:** `src/KittyGraphics.cs` (`KittyPlacementCursor` — a reusable, tick-thread-only cursor over the active screen's image placements: Reset/MoveNext/Current via `placement_render_info`, plus GetImage / CopyImageData; read-only — the engine parses/stores graphics inside VTWrite) + the `KittyImage{Format,Compression}`/`KittyPlacementLayer` enums. The binding is **pruned to the called surface** (OSC/SGR parsers, sys hooks etc. were removed; the formatter is bound only for selection text — see the divergence section in `vendor/Ghostty.Vt/README.md` before re-vendoring anything from upstream).

## Backend (`src/purrTTY.Terminal/`)

- Seam contract: `ITerminalSurface.cs`; frame value types live in `libs/TerminalKit/src/TerminalKit.Model/` (namespace `TerminalKit.Model`: `TerminalFrame`, `FrameRow` (with `Version` and the process-wide `FrameRow.NewVersion()` every writer must use), `FrameCell`, `RgbaColor`, `CellFlags`/`UnderlineStyle`/`CellWidth`/`CursorShape`, and the kitty-graphics carriers `ImagePlacement` (id + viewport cell geometry + z) and `TerminalImage` (id + version + decoded RGBA) on `TerminalFrame.ImagePlacements`/`NewImages`)
- Kitty graphics: `Ghostty/GhosttyTerminalSurface.PopulateImages` enumerates the engine's visible placements each tick (engine resolves geometry → scroll/resize track for free) and decodes each image once on first sighting via `Ghostty/KittyImageDecoder.cs` (zlib inflate + PNG/JPEG via **StbImageSharp** + raw RGB/RGBA/gray → packed RGBA; size/truncation-guarded). No engine/codec types cross the seam. Virtual (Unicode-placeholder) placements and same-id re-transmit/animation are not yet handled (`KITTY_PLAN.md` Phase 2/3).
- Engine wrapper: `Ghostty/GhosttyTerminalSurface.cs` (single-threads native; theme push; key/mouse encode; drag selection via `BeginSelectCells`/`ExtendSelectCells` with a **tracked** grid-ref anchor that survives viewport scroll *and* scrollback pruning — gotcha 17; bounded PTY inbox with chunked catch-up — gotcha 18; **dirty-aware frame production** — see gotcha 12 — with cell fg/bg resolved managed-side from style + palette in `FillCell`, a per-surface `GraphemeCache` interning cell strings so steady-state rebuilds allocate nothing, DEC 2026 synchronized-output gating — gotcha 13 — and `LastFrameStats` for the perf HUD)
- OSC 52 clipboard / OSC 1 icon: `Ghostty/OscSidecar.cs` (managed tee of the output stream; decides interest in raw bytes before allocating, **discards** payloads that hit the 64 KiB cap — a truncated OSC 52 cut on a base64 boundary would otherwise paste a silent prefix — and treats CAN/SUB as abort-current-sequence, which the inbox-drop heal sequence relies on)
- Neutral input types: `Input/` (`TerminalKey`, `TerminalKeyEvent`, `TerminalMouseEvent`, `GridPoint`, `KeyModifiers`)
- Sessions: `Sessions/` (`TerminalSession`, `SessionManager`, `TerminalSessionFactory` — the construction seam). `SessionManager.SessionConfigurator` runs against each new session *before* it is initialized/published — the safe place for theme push + surface event wiring (`TerminalWindow.WireSession` uses it); a `SessionCreated` subscriber runs post-publication, possibly on a pool thread, and must not touch the surface. Session close (`TerminalSession.CloseAsync`) completes synchronously on the calling thread — see gotcha 19.
- Process exit handling (in `Sessions/`): `TerminalSession.HasProcessExited` / `ExitCode` are a latch set on the PTY pump thread by `OnProcessExited` — only after the back end drained the dying process's last output — and cleared by `ResetProcessExited` before a restart (gotcha 41). `TerminalSession.ShouldCloseAfterExit` combines the latch with the launch options (`CloseOnExit`, or `CloseOnSuccessfulExit` with exit code 0). `SessionManager.CloseExitedSessions()` is the one place sessions are closed because their process ended: called by the frontends on the tick thread, it ticks the surface once (`BuildFrame`, so the final output, title and an OSC 52 clipboard write apply), closes the session and returns the closed ids (gotcha 42). `TerminalSession.Resize(cols, rows, cellW, cellH)` is the only resize entry the frontends use: surface first (a dead session's last frame still reflows), then the recorded dimensions, then the PTY, which is a no-op once the process is gone (gotcha 40). `SendInput` and the engine-reply path (`WriteIfRunning`) drop input for a process that died between the `IsRunning` check and the write.

## Frontend (`src/purrTTY.Display/`)

- Multi-window controller: `Ghostty/GhosttyTerminalController.cs` (implements `Controllers/ITerminalController.cs` — deliberately minimal: IsVisible/Update/Render/Dispose; manages a list of `TerminalWindow`s, routes game-menu actions to the focused window, persists display defaults + first-window geometry through a single shared `ThemeConfiguration` instance — including when the **last** window is closed via its "x")
- Per-window terminal: `Ghostty/TerminalWindow.cs` — a partial class: core (lifecycle/render/chrome/tabs/geometry) in `TerminalWindow.cs`, input encoding in `TerminalWindow.Input.cs`, font/metric resolution in `TerminalWindow.Fonts.cs`, the perf HUD in `TerminalWindow.PerfHud.cs`, the lock-mode hot zone in `TerminalWindow.HotZone.cs` (owns a `SessionManager` whose sessions are tabs — tab bar hidden with one tab; per-window theme/font/opacity **plus cursor style/blink, the focus/hover border, and lock mode + focus hot zone (gotcha 22)** via `TerminalWindowSettings` (own file; its `ApplyThemeOverrides` is the single clamp-and-apply implementation behind both theme application and new-window defaults); AltGr text (Ctrl+Alt + queued chars on Windows international layouts) is delivered as text, not a spurious Ctrl+Alt chord; chrome hiding: transparent WindowBg/MenuBarBg + zero border + `Alpha=0` menu/tab strips when the mouse is not over the window, even while focused; menu-bar strip is the drag handle (no title bar) and an `InvisibleButton` over the grid keeps drag-selection from moving the window; Ctrl+Shift+C/V copy/paste; keyboard encoding is the shared `TerminalInputEncoder` (press/repeat/release and modifier-key events through the engine key encoder, owed releases in `HeldKeys`, gotcha 44; plain text through the ImGui character queue with surrogate pairing unless the app asked for every key as an escape code); a failed session start is shown in the window (`NotifySessionStartFailed`); every placement (saved, cascaded, the default, `RequestCentredPlacement`) is worked out by `Ghostty/WindowPlacement.cs` and clamped to the viewport work area, so a window never pops out into a platform window unless dragged out; `InMainViewport` says when it has; grid snap: when an interactive resize ends, `TrackResizeSnap` shrinks the window by the fractional-cell remainder so the grid exactly fills the content region — chrome is *measured* as `windowSize - avail`, not computed from style metrics, and a resize is recognized only as size-change-while-LMB-held with the snap firing on release, so the snap's own `SetNextWindowSize` can never re-trigger detection (no timers needed))
- Theming: `Theming/` (`ThemeDefinition`/`ThemeColors` + `ToEngineTheme()`, `ThemeTomlFormat` (Tomlyn DOM read/write), `ThemeCatalog` — code-built "Default" + bundled `TerminalThemes/*.toml` beside the assemblies + user themes in `<config>/.purrTTY/themes/`). Theme TOML = alacritty-style `[colors.*]` sections; user-saved themes also carry `[font]` (family/size), `[window]` (3 opacities), `[cursor]` (style `block|bar|underline` + blink), `[focus]` (border_on_focus / border_on_hover / border_opacity), `[lock]` (enabled + hot_zone / hot_zone_placement `top-left`..`bottom-right` / hot_zone_width/height/color/opacity/hover_opacity), and `[meta] name` (the display name — filenames are sanitized on save, so the name cannot be derived from the filename) — those fields are optional and "keep current"/fall back when absent (bundled themes are colors-only). Config and theme writes go through `Configuration/AtomicFile` (temp + rename) so an interrupted write never leaves a truncated file.
- Grid drawing (TerminalKit; design in [text-renderer.md](text-renderer.md)): `Rendering/TerminalText.cs` (the one `TextEngine`: registers the bundled families from `PurrTTYFontManager`, then the fallbacks JetBrainsMono Nerd Font Mono and `TerminalFonts/Fallback/Noto-COLRv1.iamttf`; system fonts come after those), `Rendering/TerminalGpu.cs` (the one `TerminalGridRenderer` on KSA's device, `BeginFrame` per `Renderer.FrameCount`, the `ImGuiGridBridge` context resolver over KSA's `Renderer_RenderState`, `Shutdown(freeGpu)`), `Rendering/TerminalGridView.cs` (one terminal's `GridBuilder` + `GridGpuHandle`: `Build`, `BuildStatus` for session-starting/failed messages, `AddToDrawList` for windows, `RecordWorld` for the scene pass), `Rendering/ImColors.cs` (theme colour → ImGui u32 for chrome and overlays). `TerminalWindow.Fonts.cs` builds the `FontSetOptions` at font size × the window viewport's framebuffer scale (`TrackViewportScale`, read after `ImGui.Begin` and used the next frame) and derives the logical cell (pixel cell / scale); `TerminalText.TrimUnused()` runs once per frame from `TerminalMod.TickFrame`; `TerminalWindow.Render` builds the grid and queues it between the two kitty image layers. The library itself: `libs/TerminalKit/` (see its `README.md`; `TerminalKit.Text` fonts/shaping/sprites/atlases/`Grid/GridBuilder.cs`, `TerminalKit.Brutal` renderer and ImGui bridge). Deleted on 2026-12-06, so do not look for them: `FrameGridRenderer`, `FrameFonts`, `GlyphBatchCache`/`IsAsciiMonospace` run batching, `GridRenderStats`, `TerminalFontConfig`, `PurrTTYFontManager.CreateFontConfigForFamily` and `PurrTTYFontManager.LoadFonts` (terminal fonts are no longer in the ImGui atlas; blocks, Braille and box drawing are TerminalKit sprite glyphs).
- Game profiler rows ([profiling.md](profiling.md)): `Diagnostics/GameProfiler.cs` — registers purrTTY's tags with KSA's `Profiler.MainThread` and `Profiler.Gpu` (`CpuRow`, `GpuRow`), `Cpu(row)`/`Gpu(row, cb)` open a `CpuZone`/`GpuZone` struct for a `using`, `Read` sums a row over the profiler's kept frames, and its `IGridDrawObserver` (set as `ImGuiGridBridge.DrawObserver`) times every window grid's draw. Zones are opened in `TerminalMod.OnAfterUi`/`TickFrame`, `TerminalWindow` (`BuildFrame` → `Vt`, `_grid.Build` → `Text`), `InWorldTerminalRenderer.Tick`, `InWorldInputPatch` and `RenderTranslucencyPassPatch.RecordPanels`; `GameMod/Patches/PostRenderPatch.cs` runs `TickFrame` inside the profiler's frame.
- Kitty graphics rendering (design in [text-renderer.md](text-renderer.md#kitty-images)): `GhosttyTerminalSurface.PopulateImages` (visible placements with the engine cell size and image size, decoded `NewImages` with a content hash, `DroppedImageIds`, `ResendImages`); `Rendering/TerminalGridView.Build` hands them to `GridGpuHandle.UpdateImages` (TerminalKit.Brutal) and asks the surface to resend when a placed image lost its texture; `GridBuilder` turns placements into `GridInstanceKind.Image` quads in three z layers; `ImageResidency<T>` (TerminalKit.Text/Images, pure C#) decides uploads, budget and eviction; `ImageTextureStore` (TerminalKit.Brutal) owns the textures, mips, staging and pools. `Rendering/TerminalGpu.cs` sets the upload queue, 8x anisotropy and the budget (Window menu "Kitty image memory"); the perf HUD shows `img:<placements>/<textures>+<new> <MB>`; the harness drives it with `purrtty.kitty` (`GameMod/AgentKittyCommands.cs`).
- Named-terminal registry: `Ghostty/TerminalTargetRegistry.cs` — `INamedTerminal` (unique case-insensitive `Name` + `Kind` (`Window`/`InWorld`) + `HasFocus` + `ApplyTheme(bundle)` + `TrySetGridSize` + `TryRename`) and the process-wide static `TerminalTargetRegistry` (`All`/`Focused`/`Register`/`Unregister`/`Resolve`/`IsNameAvailable`/`SuggestUniqueName`). Both `TerminalWindow` (2D) and `InWorldTerminalInstance` (3D) self-register here, so the theme dialog and the in-world manager address every terminal — across both render worlds — by name. Main-thread-only and lock-free (mirrors the other addressing statics in this layer). `TerminalWindow` registers on open with a `SuggestUniqueName("Terminal")` auto-name (editable in the theme dialog), shows it in its title bar, and unregisters on prune.
- In-game PTY views ([in-game PTYs](kfs/host/in-game-ptys.md)): `Ghostty/PtyWindow.cs` — the 2D window on a PTY (static `Open`/`Close`/`RenderAll`/`CloseAll`/`IsAnyFocused`; draws the session's shared frame centred at the font's size, the badge, keys in a `BeginInput` scope, mouse at the canonical 10 x 20 cell with press/release ownership; the click that focuses it reaches the program too; `GridOrigin`/`CellSize`/`RequestFocus` for the game tests). `Ghostty/InWorldTerminalRenderer.cs` has a PTY constructor `(config, catalog, ptyId, viewTag, themeName)`: no `SessionManager`, `TickPtyView` attaches the view and builds the shared frame with `PanelFit` at the PTY's size, the badge is a second `TerminalGridView` (`BuildStatus(..., marginRows: 0)`) drawn over the top-right corner.
- Session-manager factory: `Ghostty/GhosttySessionManagerFactory.cs` (one `SessionManager` per window via `CreateSessionManager(config)`; `EnsureGameShellsDiscovered()` runs custom-shell discovery once)
- Reused chrome: `Rendering/PurrTTYFontManager.cs` (font family registry: display names → per-variant font files, read by `TerminalText`; nothing is loaded into the ImGui atlas), `Configuration/` (fonts, `ThemeConfiguration` = global defaults/hotkey/geometry, shell config, `StartupCommandHistory` — MRU list of previously typed `ProcessLaunchOptions.StartupCommand` values in `<config>/.purrTTY/startup-command-history.toml`, loaded once and cached in memory; `Record` updates the cache and rewrites the file, `Entries` never re-reads)

## In-game PTYs (`src/purrTTY.Pty/`, `src/purrTTY.Terminal/Pty/InGame/`)

- `purrTTY.Pty` (no references; namespace `purrTTY.Pty`): `GamePty.cs` (one PTY: 4 KiB stdin and 64 KiB stdout `ByteRing`s, ONLCR/ISIG, carrier and hangup, poll edges, view-tag prefixes, size and the pause-aware idle clock; `Slave*` members for the services on dispatch threads, `Master*` members for the session on the main thread, one lock), `PtyRegistry.cs` (numbers 1..255, `Shared`, `Version`, `SharedClock`), `PtyModeScanner.cs` (watches output for `?1004`, `?2048`, `?7700`), `PtyTypes.cs` (poll bits, flags, size policy).
- `purrTTY.Terminal/Pty/InGame/GamePtySession.cs` — the one emulator per PTY: drains stdout into a `GhosttyTerminalSurface` once a frame, sends the emulator's replies back as input once, tracks views and focus, `Badge`, `IsStalled`, the canonical `CellWidth`/`CellHeight`; `GamePtyProcessManager.cs` adapts the PTY to the session's process seam. `GamePtyHub` (in `GamePtySession.cs`) follows the registry and creates and disposes sessions.

## PTY/process (`src/purrTTY.Terminal/Pty/`, namespace `purrTTY.Core.Terminal`)

- Two real-PTY backends behind `IProcessManager.cs`, selected per-OS by `TerminalSessionFactory`: ConPTY on Windows (`ProcessManager.cs` + `Process/ConPty*` etc.) and POSIX pty on Linux/macOS (`UnixProcessManager.cs` + `Process/UnixPtyNative.cs` / `UnixPtySpawner.cs` / `UnixPtyOutputPump.cs`) — see gotcha 16. Both share one start semantic: start failure = resolve/spawn/attach failure; a shell that spawns and dies promptly reports **once**, via `ProcessExited` with its real exit code. The shared teardown disciplines (cancel-outside-lock CTS handling, bounded never-throwing pump waits, join-before-dispose writer shutdown) live in `Process/PtyTeardown.cs`; the resource-close policies stay per-OS. `IProcessManager.Resize` is a **no-op when no process is running** (before the first start, after exit, after stop) and reports an OS-level failure on a live PTY through `ProcessError` instead of throwing; only `ObjectDisposedException` after `Dispose` remains. Each back end decides under its own state lock, atomically with teardown: `UnixProcessManager.Resize` on `_pid` / `_exited` / `_masterFd`, `ProcessManager.Resize` (ConPTY) on the pseudoconsole handle — not on `Process.HasExited` — and `CustomShellPtyBridge.Resize` on `_isRunning` (gotcha 40). `Process/ProcessLifecycleManager` subscribes `Exited` **before** it sets `EnableRaisingEvents`, so a child that has already exited is still reported.
- Shell resolution: `Process/ShellCommandResolver.cs` — `ResolveShellCommandLine` (quoted CreateProcess command line, ConPTY) vs `ResolveShellCommandArgv` (discrete argv, Unix exec); never join-then-split — Windows args are quoted per CommandLineToArgvW rules (`AppendQuotedArgument`), Unix args stay discrete. `Custom` takes a path or a bare executable name — a bare name (no directory component) resolves via PATH like every other shell type. `Auto` on Unix = `$SHELL`, then zsh/bash/sh from PATH; `Auto` on Windows offers WSL only when `WslDistributionDetector` finds ≥1 distro, then PowerShell, then cmd. `Auto` is also the config **default and unparsable-value fallback** (`ThemeConfiguration`) — the only shell type valid on every platform.
- Input queue: `Process/PtyInputQueue.cs` — bounded queue + dedicated writer thread used by both managers (gotcha 20).
- Auto-run on start: `ProcessLaunchOptions.StartupCommand` is written to the shell as stdin (newline-terminated) right after `ProcessManager.StartAsync` in `Sessions/TerminalSession.InitializeAsync` — works for every shell type incl. the gatOS SSH custom shell (no exec channel, no sleep; PTY line discipline buffers it). Carried on the shared launch spec, so both 2D windows and in-world terminals use it.
- Shell detection for menus: `ShellAvailabilityChecker.cs` (`IsShellAvailable` cached per shell type; availability is defined as **resolvability** — it delegates to `ShellCommandResolver`, so the menus can never offer a shell the launch would reject), `WslDistributionDetector.cs` (Windows; `wsl --list --quiet` with a bounded 15s wait + kill, output read bounded too), `UnixShellDetector.cs` (`/etc/shells` + `$SHELL`, deduped by executable name, default marked) — all cached for the **process lifetime** (no expiry; shell installs do not change mid-game) and deliberately free of game-logging dependencies so they work from the test host; caching contract pinned by `ShellDetectionCachingTests`
- Custom-shell adapter: `CustomShellPtyBridge.cs` (its `StartAsync` triggers the shell's `SendInitialOutput` — banner/prompt parity with a real shell's spawn output — and swaps in a fresh per-run exit-code source, since `GameConsoleShell` raises `Terminated` from its stop hook and a reused completed source made a stop→restart cycle look already-terminated); launch options: `ProcessLaunchOptions.cs` — besides the shell, arguments, working directory, environment and `StartupCommand` it carries `CloseOnExit` (close the session when its process ends, whatever the exit code), `CloseOnSuccessfulExit` (close only on exit code 0; `CloseOnExit` wins when both are set — gotcha 43) and `RemovedEnvironmentVariables` (names removed from the child's environment after the parent's environment and `EnvironmentVariables` are merged; honoured by `UnixPtySpawner.BuildEnvironment`, by `ProcessLifecycleManager.CreateEnvironmentBlock` on Windows and by `CustomShellPtyBridge`). All three are copied by `Clone()`.
- Session/process event args + `SessionState`: `SessionEventArgs.cs`, `ProcessEventArgs.cs`

## Game/integration (`src/purrTTY.GameMod/`)

- Lifecycle + toggle + hotkey/theme modals: `TerminalMod.cs`. The full menu content lives in `TerminalMenus.cs` (`TerminalMenus.DrawMenuContent()` plus the static hook fields — `Toggle`/`MenuController`/`Open*Dialog` — that the mod instance wires at init and clears on dispose) and is registered two ways with identical content: via the `[ModMenuEntry("purrTTY")]` attribute on `TerminalMod.DrawMenu` when the ModMenu companion mod is present, and via a `Patcher.cs` postfix on KSA's empty public `Program.DrawProgramMenusHook()` menu-bar extension point otherwise (replaced the former fragile `DrawMenuBar` IL transpiler — gotcha 21). Menus: Toggle Terminal / Toggle Hotkey, New Tab / New Window (items read from `ShellMenuCache` — an immutable snapshot of shell entries + WSL distros + Unix shells built **once on a background thread at init**; the menu draw path must never run detection itself, because a slow probe — wsl.exe service spin-up, a dead network share in PATH — hangs the render thread; a detection *failure* falls back to Default Shell (`Auto`, valid everywhere, needs no detection) + Game Console, never Game Console alone. The menu draw path is also allocation-free per frame — cached hotkey-shortcut string, static launch delegates reading `MenuController`, static accessor lambdas for the sliders, indexed loops — except the custom-shell enumeration below, a small LINQ read that runs only while a New Tab/New Window menu is open. WSL2 is offered only when ≥1 distribution was detected: wsl.exe ships with stock Windows even when WSL was never set up, so executable presence is not evidence of a working WSL, and bare `wsl` with no distro yields a dead session. Per-shell items via `UnixShellDetector` on Linux/macOS replace the generic "Default Shell" entry; Game Console always offered. Custom shells registered by **other mods** over the exported contract (e.g. gatOS) are appended by `DrawRegisteredCustomShellItems`: it enumerates `CustomShellRegistry.GetAvailableShells()` **live on every draw** (skipping the built-in `GameConsoleShell` id) and launches via `ProcessLaunchOptions.CreateCustomGame(id)`. Live reading instead of a `ShellMenuCache` snapshot solves cross-mod registration timing — load order is undefined, so another mod may register after this mod's init — without a refresh hook, and it honors the never-detect-on-the-draw-path rule: the read is a plain ConcurrentDictionary enumeration, and registry discovery already ran synchronously in `InitializeTerminal` before `MenuController` (the gate on drawing these menus) was published), **Theme…** (opens the `ThemeDialog`, `OpenThemeDialog` delegate), **Create In-Game Terminal…** (`OpenScreenTerminalCreator`) and **In-World Terminals…** (opens the `InWorldManagerUI`, `OpenInWorldManager` delegate — both shown only when the coordinator is live), and a slimmed **Window** submenu (`DrawWindowMenu`: hide-chrome + performance-HUD + kitty-diagnostics checkboxes + kitty-cache limit only). The former scattered **Theme/Font/Focus** submenus and the three opacity sliders were **consolidated into `ThemeDialog`** (per-target appearance bundle); New-Tab/New-Window launch actions still target `controller.FocusTarget`.
- Bundled assets: `TerminalThemes/*.toml` (18 color schemes; parse-tested by `purrTTY.Display.Tests`) + `TerminalFonts/*` (Nerd Fonts, `.iamttf` + one `.otf`, read by `TerminalText`; `TerminalFonts/Fallback/Noto-COLRv1.iamttf` is the colour-emoji fallback), both copied to the build output and the deployed mod dir by the csproj.
- Harness bridge commands (`purrtty.state/open/send/screen`, in-game tests only): `AgentCommands.cs` — see `game-tests.md`.
- Harmony patches: `Patcher.cs` applies each patch **independently** via `CreateClassProcessor(type).Patch()` with a per-class try/catch (gotcha 21) — required (`Patch01` input gate, `Patch03_HotkeyGuard`, `Patch04_MouseBindingGate`) vs optional (`Patch02` menu fallback, `ConsoleWindowPrintPatch`, `RenderTranslucencyPassPatch`, `GizmoPassPatch`); the harmony instance is recreated lazily (`??=`) so a reload after `unload()` nulled it still patches. `Patch01` gates `KSA.Program.OnKey` while a terminal owns the keyboard (`GhosttyTerminalController.IsAnyTerminalActive` or `InWorldTerminalManager.IsInputFocused`) and forwards a key *release* only for a key whose press it forwarded (`s_gameHeldKeys` — no stuck controls, no leaked release-arm toggles). `Patch04_MouseBindingGate` prefixes the private `Program.DispatchKeyEvent` (KSA 5482+: `OnMouseButton` dispatches mouse-bound game actions through it, bypassing `OnKey`) and applies the same rule to mouse buttons via a swallowed-press model (gotcha 21). `Patch03_HotkeyGuard` blocks `GameSettings.OnKeyAll` while `ImGui.GetIO().WantTextInput` is set (null-guards the `Program.ConsoleWindow` static) so typing in mod text fields never fires game hotkeys. The toggle hotkey (`ToggleHotkeyBinding.MatchesPress`) uses `IsKeyPressed(repeat:false)` and is suppressed while a text field has focus. `Patches/ConsoleWindowPrintPatch.cs` (captures game-console output; targets the Brutal sink `ConsoleWindow.Print(ReadOnlySpan<char>, ImColor8, int)` → `GameConsoleShell.OnConsolePrint` — **Brutal-version-sensitive**: an older API used `Print(string, uint, int, ConsoleLineType)`)

## In-world terminals (`src/purrTTY.GameMod/InWorld/`)

Terminals drawn straight into the scene as TerminalKit world grids placed on world-space quads (a part anchor that depth-tests against the scene, or a camera billboard). **Session-only** — created via the manager dialog, never persisted.

- Coordinator: `InWorldTerminalManager.cs` — a thin singleton over `List<InWorldTerminalInstance>`. Owns focus arbitration (mutually exclusive with 2D focus), per-frame driving in three parts (`OnAfterGui`, from `TerminalMod.OnAfterUi`: teardown, the manager UI, the deferred dev-gate create; `TickInput`, from `InWorld/Patches/InWorldInputPatch.cs` (a postfix on `Program.OnDrawUiConsole`, every frame, also with the UI hidden): focus, picking and input; `OnFrame(dt)`, from `TerminalMod.TickFrame` (run by `Patches/PostRenderPatch.cs` at the end of `Program.PostRender`, else by `[StarMapAfterOnFrame]`; both also run while the game UI is hidden with F2): ticks every live instance, gotcha 41), click-to-focus picking (nearest pickable quad under `Cursor.GetEgoRay(Program.MainViewport)` — KSA 5402 dropped the per-frame `Cursor.InputRay`; part-mode always, plus billboards whose `BillboardClickToFocus` toggle is on; see `IsClickPickable`), the **deferred-teardown queue**, and the render-postfix statics: `Active` (≥1 live instance), `Instance`, `IsInputFocused` (read by the key gate). `Create`/`Remove`/`Recreate` manage instances; the `PURRTTY_INWORLD` env gate auto-creates one default instance on the first frame. (Kept the `…Manager` name — not renamed to `…Coordinator` — to reduce churn; it is the coordinator role.)
- Per-instance: `InWorldTerminalInstance.cs` (implements `INamedTerminal`) — dedicated shell + world grid + placement; owns no GPU object. `Frame` calls `InWorldTerminalRenderer.Tick(record.Cols, record.Rows, record.PanelWidthMeters, record.PanelHeightMeters)` (the panel size only decides `PanelFit`: proportions kept, centred, bars filled via `GridStyle.FillPaddingX/Y`) (in `purrTTY.Display`: its own `SessionManager`/shell, a `TerminalGridView` built for `GridSurface.World` at the configured font size, panel fill at `BackgroundOpacity`, a status grid until the shell starts). `RecordDraw(commandBuffer, colorFormat, depthFormat, samples)` maps grid pixels onto the fitted part of the quad's local square (`Scale(sx/W,-sy/H,1)·Translate(-sx/2,sy/2,0)·mvp`, `sx, sy` from `Fit`), calls `Program.SetViewport` and draws with `GridTargetKind.WorldDepthTested`, or `WorldOnTop` for always-on-top billboards, passing `record.Brightness` through `InWorldTerminalRenderer.RecordDraw(cb, target, gridToClip, brightness)` → `TerminalGridView.RecordWorld(..., brightness)` (`InWorldTerminalRecord.Brightness`, default `DefaultBrightness = 1`, a display-linear dimmer before the scene output LUT, cloned but not persisted; the `purrtty.world` agent command takes a `brightness` parameter; gotcha 42). `Display/InWorldQuad.cs` only computes placement: `TryComputeMvp` (part or billboard MVP + on-top flag) and `TryRaycast` (ego-space pick → panel UV, (0,0) = the panel's top-left; `InWorldTerminalRenderer.ProcessMouse` maps it into the grid through `Fit.TryPanelToGrid`). `Display/KsaSceneOutput.cs` keeps TerminalKit's scene output LUT matched to `Program.TonemapData`/`HdrOutput` (`SceneToneCurve` in purrTTY.Display `Rendering/`; gotcha 42). `TrySetGridSize` is a **live resize** that only commits cols×rows to the record; the next tick resizes the PTY (the shell reflows) and the grid. `Dispose(bool freeGpu)` disposes the grid (its buffers are retired to the shared renderer) and closes the shell; `freeGpu:false` at shutdown closes only the shell (the device is already gone). Kitty images are not drawn in the world yet. (The off-screen path — `OffscreenRenderTarget`, `OffscreenImGuiContext`, `OffscreenImGuiBackend`, `PerFrameRenderer`, `SharedQuadResource` and its `QuadFragGlsl` shader — was deleted on 2026-12-06.)
- PTY panels: an `InWorldTerminalRecord` with `PtyId > 0` (and `ViewTag`, both cloned) makes the instance build `InWorldTerminalRenderer`'s PTY constructor instead of a shell; keys go through `Content.ProcessKeyboard(io)` and clicks through the same ray pick as a shell panel. `InWorldTerminalInstance.CellScreenPoint(row, col, cols, rows)` projects a cell's centre to window coordinates (through `Fit` and the quad's MVP) for the game tests. `UI/InWorldManagerUI.ScreenTerminal.cs` (**Create In-Game Terminal**) has the **Source** combo (own shell / `PTY[n]`) and the view-tag field.
- Status light: `../Patches/StatusLightPatch.cs` — optional Harmony postfix on the private static `PartTreeRenderData.ComputeOwnerDynamicState`: for a part whose id starts with `purrTTY_FlatTerminal`, a status light KSA would leave dark (state bit 64, a switched-off `PowerConsumer`) is tinted red instead (bit 128, emissive colour `0xFF0000`). The light is the `StatusLight` sub-part's lens, whose material has an emissive map.
- Screens on parts: `TerminalScreen.cs` — the contract with part assets: a placed sub-part whose template is `purrTTY_Screen_SubPart` is a screen (`IsScreen`, `Find`), and `Fit(record, screen)` anchors a record to it with zero offset/rotation and the screen's placement `ScaleTotal` X/Y as width/height; `FindAll(vehicle)` lists a craft's screens as `Placement(Part, PartIndex, Screen)`. A record with `FitScreen` is re-fitted every frame in `InWorldQuad.ComputePartTransform` (follows part scale). The manager dialog's Vehicle→Part→Sub-part picker selects a picked part's screen and fits to it (create form on create, configure form on pick, plus the **Fill the screen** checkbox). The menu's **Create In-Game Terminal…** window (`UI/InWorldManagerUI.ScreenTerminal.cs`, a partial of `InWorldManagerUI` reusing its shell list, theme picker and startup-command row; `TerminalMenus.OpenScreenTerminalCreator` → `InWorldTerminalManager.OpenScreenTerminalCreator`) creates a fitted terminal from craft + screen + terminal kind + theme + cols (rows from `PanelFit.RowsToFill`). Part anchors are id + index (`TargetPartIndex`; `VehicleLookup.FindPart`/`IndexOf`/`FindSubPart`) because copies of a part share its id. The Flat Terminal part that places one lives in `../../parts/flat-terminal/` (`FlatTerminal.xml`, `Meshes/`, `Textures/`, Blender source in `Art/`).
- Settings: `Settings/InWorldTerminalRecord.cs` — session-only POCO: name, fixed `Cols`/`Rows` (the grid size), `Launch` (shell), `ThemeName`, `Mode` (`part`/`billboard`), part anchor (`TargetVehicleId`/`TargetPartId`/`TargetSubPartId` + offset/rotation/meters), billboard placement (incl. `BillboardClickToFocus` — opt a HUD billboard into ego-space ray click-to-focus), `Brightness` (display brightness, default `DefaultBrightness = 1`; not written to layouts yet), `PanelWidthMeters`/`PanelHeightMeters` (the active mode's size). `Clone()` for the recreate path (only used when a live grid resize fails on a disposed/failed instance; a font change applies live through `ApplyTheme`).
- Vehicle/part resolution: `VehicleLookup.cs` — enumerates `Universe.CurrentSystem` vehicles and resolves a `TargetVehicleId` (empty = controlled vehicle); the quad resolves the top-level part then an optional sub-part within it.
- Render injection: `Patches/GizmoPassPatch.cs` — Harmony **prefix** on `GizmoPass.Run` (optional) that draws the **main** viewport's panels after bloom (gotcha 42; `Patcher` sets `GizmoPassPatch.Applied`). `Patches/RenderTranslucencyPassPatch.cs` — Harmony **postfix** on `SuperMeshRenderSystem.RenderTranslucencyPass` (optional patch) for secondary viewports (and the main one when the gizmo patch is not applied); its `RecordPanels` is the shared draw: reopens its own dynamic-rendering scope (same `ColorAttachmentReadWrite`/`DepthStencilAttachmentReadWrite` entry barriers as KSA's `RenderTranslucencyPass`/`PartModelGlass.WriteCommandsColor`) to draw each live instance's grid **after** atmosphere/clouds/ocean compositing, passing the scene target's colour/depth formats and sample count, not right after the opaque vehicle-mesh pass; since KSA 5482 bloom/underwater/the MSAA resolve run after it — see gotcha 32 for why and for the barrier rule. Guards on `Active`; a per-instance draw failure retires only that instance.
- Manager dialog: `UI/InWorldManagerUI.cs` — non-modal, movable window (menu **"In-World Terminals…"**): a collapsible instance **table** (name + `*`-when-focused / `cols x rows` / Focus / Config / red **Destroy**) and a collapsible **New Terminal** create form (name + shell `FilterCombo` + startup command + cols/rows + theme + *Part*/*Screen* anchor radios in the widget column + tiered Vehicle→Part→SubPart pickers), both on a fixed-width label gutter. The startup-command field spans two rows (`DrawStartupCommandInput`): the free-typed `InputText`, then a blank-label row holding a full-width "History" `FilterCombo` over `StartupCommandHistory.Entries`; picking an entry fills the input, and a successful create records the typed value via `StartupCommandHistory.Record`. **Config** opens a **separate per-terminal window** (a private `ConfigWindow` per instance, so several edit simultaneously) carrying a **Configure** section (live rename via `TryRename` + theme + the three opacity sliders + live grid resize, falling back to a recreate only if the instance cannot resize) and a **Placement** section (collapsible), with half-width **Done**/red **Destroy** footer buttons. Shared fixed-label-gutter helpers (`BeginFormTableFixed`, `MeasureLabelWidth`) + the sizeable `DestructiveButton` live in `UI/ImGuiWidgets.cs`.

## Layouts — saved sets (`src/purrTTY.Display/Layouts/` + `src/purrTTY.GameMod/Layouts/`)

Named **sets** of terminals (2D windows **and** in-world instances) saved as one TOML file per layout
in `<config>/.purrTTY/layouts/`. Opt-in persistence on top of the session-only terminals; **applied
only when the user loads them** (no auto-apply).

- Data + catalog (in `purrTTY.Display`, so the pure-logic tests cover them and reuse the in-assembly
  `AtomicFile`): `Layouts/LayoutDefinition.cs` (`TerminalLayout` → `LayoutHeader` + `TerminalEntry[]`;
  kind-specific placement fields are nullable so a window entry never carries in-world fields and
  vice-versa — 2D persists pos+size px only, in-world persists cols/rows + anchor + transform),
  `Layouts/ShellSpec.cs` (serialisable shell + `StartupCommand` + `CloseOnExit` /
  `CloseOnSuccessfulExit`, with `ToLaunchOptions`/`From`),
  `Layouts/LayoutCatalog.cs` (All/Load/Save/Delete/Rename), `Layouts/LayoutTomlFormat.cs` (DOM parse +
  **hand-emitted** save — gotcha 30). Round-trip tests in `tests/purrTTY.Display.Tests/LayoutTomlTests.cs`.
- Orchestrator + UI (in `purrTTY.GameMod`, the only layer that sees both worlds):
  `Layouts/LayoutManager.cs` (`Apply` with name-collision skip + per-set tracking, `CaptureCurrentAs`
  — which leaves kFS Neovim terminals out, recognised by `NeovimLaunchPlan.IsKfsEditorEnvironment`
  on their launch options; gotcha 55 —,
  `TeardownSet`/`TeardownAllLoaded`, and the `TerminalEntry`↔record mappers) and
  `Layouts/UI/LayoutManagerUI.cs` (the **"Layouts…"** dialog: list/load/teardown/delete, save-current,
  and the per-layout editor). Wired in `TerminalMod` (built after both coordinators; pumped in
  `OnAfterUi`). The 2D side uses `GhosttyTerminalController.CreateConfiguredWindow` / `CaptureWindows` /
  `CloseWindow` + the `WindowLayoutRecord`; the in-world side reuses `InWorldTerminalManager.Create` /
  `Remove` + the `InWorldTerminalRecord`.

## Shared in-game UI widgets (`src/purrTTY.GameMod/UI/`)

- `ImGuiWidgets.cs` — KSA-convention helpers reused across the dialogs: `BeginFormTable`/`FormRow`/`EndFormTable` (2-col ¼/¾ label/widget tables, `NoPadOuterX` + uniform cell padding), `FilterCombo` (a `BeginCombo` with a live `ImInputString` substring filter — see gotcha 24), `DestructiveButton` (red "Destroy"-style), `SetNextModalWidth`, and the `Error`/`Success`/`Warning` status colors.
- `ThemeDialog.cs` — the per-target theme dialog (menu **"Theme…"**): a filtering target picker over `TerminalTargetRegistry.All` (default = focused), then palette / font / opacity / advanced (cursor/border/lock/hot-zone) edits applied to the selected `INamedTerminal`, plus rename and save/load/delete named themes. Edits to a 2D window persist as the new-window defaults; in-world edits are live-only. The mod pumps it via `_themeDialog.Render()` and the manager via `_inWorld.OnAfterGui`; both are non-modal windows (the game stays interactive behind them).

## Custom shells

- Contract: `src/purrTTY.CustomShellContract/` (`ICustomShell`, `CustomShellRegistry`, `BaseLineBufferedShell`, `WellKnownShellEnvironment` — well-known env-var names; shell configuration like the Game Console prompt rides launch-option environment variables so shells never reference display-layer config types)
- The contract is a **published inter-mod ABI**: `mod.toml` exports `purrTTY.CustomShellContract` + `purrTTY.Logging` over the StarMap ALC (`[StarMap] ExportedAssemblies`), so a mod that lists them in its purrTTY `[[StarMap.ModDependencies]]` `ImportedAssemblies` resolves purrTTY's loaded copies — one type identity, one shared `CustomShellRegistry.Instance` (the consumer is gatOS). `purrTTY.Logging` is exported because the contract assembly references it; an importer needs both from the same ALC. Treat both assemblies' public surfaces as versioned API.
- Built-in game shell: `src/purrTTY.CustomShells/GameConsoleShell.cs` (emits VT bytes → `Surface.Write`; prompt from `WellKnownShellEnvironment.GameShellPrompt`, stamped by `ThemeConfiguration.CreateGameShellLaunchOptions` / the menu launch path)

## kFS extension, tools and editor support (`purrTTY.Kfs*`, `purrTTY.GameMod/Kfs/`, `purrTTY.GameMod/nvim/`)

Extends **kFS**, KSA's built-in programmable flight computer (programs in *kC*, a C subset, or
*kASM*, its assembly language, run by a virtual machine on a vehicle's computer), with `x_`
services for lights and part animations, and adds the tools to write such programs: a `purr`
console command, the `purr-kfs` command-line tool, a language server and Neovim support. Design
and task breakdown: [`docs/plans/kfs/KFS_EXTENSION_FOR_PARTS_PLAN.md`](../plans/KFS_EXTENSION_FOR_PARTS_PLAN.md);
background on kFS itself: the [`docs/kfs/`](kfs-info/index.md) bundle.

**Status: wired into the mod and shipped with it, but never run in the game.** Everything below is
tested offline against the game's real kFS toolchain and was audited against the decompiled
2026.11.25.5949 sources. The classes that touch live game objects — marked *(game only)* below —
are compiled against the game but executed by no test. The in-game checks still to be done are
the plan's [§10](../plans/KFS_EXTENSION_FOR_PARTS_PLAN.md#10-in-game-validation-checklist).

How the pieces connect at run time:

```
kFS program ── SYSCALL x_… ──► game VM ──► Harmony hooks (purrTTY.Kfs/Patches) ──► ServiceRouter
   (solver thread)                                                │ getters: answered at once from IVehicleParts
                                                                  │ setters: queued on the vehicle's VehicleBinding
main thread, once per frame: BeforeInputEvents postfix ──► MainThreadPump ──► BindingPump ──► KsaVehicleParts (writes)

editor (Neovim) ◄── LSP over loopback TCP ──► KfsLspListener ──► KfsLanguageServer (one per connection)
                                                  │ builds on its own compile thread (game compiler)
                                                  └ kfs.* commands ──► MainThreadQueue ──► TerminalMod.OnAfterUi (main thread)
```

### `purrTTY.Kfs/` — the extension (shipped; no terminal/display/GameMod reference; game DLLs compile-only)

- Entry: `KfsExtension.cs` (`Install(Harmony, options, gameServices)` all-or-nothing / `Uninstall()` /
  `Status` / `StatusSummary` / `HeaderLeftRegistered`, the patch registry `Patches`; the install
  sequence is numbered in `TryInstall` / `InstallFrom`: option → catalogue self-check → required
  targets and game services resolved → table dry run → publish → required patches → header →
  optional patches → `purr` command → game services attached → registry opened),
  `IKfsGameServices.cs` (the seam between the installer and game-only code: `Name`, `Prepare`,
  `Attach`, `Detach`, optional `Console`, `SystemHeadersInUse`; the offline runtime passes none),
  `KfsExtensionStatus.cs` (state, disabled reason, table publication, game services, console
  command, live counters, the one log line, `Summary`, `Describe()`), `KfsExtensionOptions.cs`,
  `KfsLog.cs` (log once per failure kind, then count), `KfsBuildInfo.cs` (service id block
  `0x5000`–`0x50FF`, `Owns(id)`).
- `Catalog/` — `XCatalog.cs` (**the** list of the 29 services — parts at `0x5000`–`0x5033`, the
  `x_pty_` services at `0x5040`–`0x5046` — and their enumerations; `Svc` holds the ids), `PurrTui.cs`
  (`<purrtui.h>`, read from the embedded `Headers/purrtui.h`), `ServiceDef`/`ParamDef`/`EnumDef`/`ServiceCatalog`, `Selectors.cs` (selector and state enums
  shared with C#: `LightProp`, `DeployState` …), `CatalogEmitter.cs` (services rows, enums entries,
  `<purrtty.h>`, `purrtty.kinc`, builtin names, the `purr services` lines, markdown — byte-stable),
  `CatalogSelfCheck.cs`.
- `Tables/` — `TableAugmenter.cs` (stock tables + catalogue through the game's own loader; origin
  `embedded:KSA+purrtty;catalog=<hash of the emitted rows>`), `TablesPublisher.cs` (assigns the
  private `KfsIntegration._tables`; five outcomes), `SystemHeaderRegistration.cs` (`<purrtty.h>`,
  `<purrtui.h>` and the builtins in the game's `SystemHeaders`, restored exactly; `Release(inUse)` leaves the registration in place
  while a compile may be reading the table and the next registration adopts it; in the same file
  `SystemHeaderReaders` counts purrTTY's running compiles), `StockEditorProbe.cs` (reads the private
  `KfsIntegration._workbench` — without creating the workbench — to tell whether the stock kFS
  editor is building in the background). See gotcha 47.
- `Patches/` — `ApplyRequestPatch` and `IssueResultPatch` (required host hooks, solver thread),
  `BeforeInputEventsPatch` (required: a postfix on `KfsIntegration.BeforeInputEvents()` that runs
  `MainThreadPump.Run()` once per frame on the main thread; `Calls` counts how often it ran),
  `BenchApplyRequestPatch` (optional: a readable workbench), `LoadEmbeddedFallbackPatch` (only when
  `_tables` is not found), `KfsPatch` (registry entry).
- `Runtime/` — `IVehicleParts` + `VehiclePartsBase` (the parts abstraction and its shared logic;
  `ContinueAfter` keeps `X_PARTS_GENERATION` rising when a computer is bound again), `PartSets`
  (frozen lists of `LightSlot`/`AnimSlot`), `PartCommand`, `PartsRegistry` (computer →
  `VehicleBinding`; `TryBind`/`TryGet`, the dispatch-thread `Fallback`), `VehicleBinding` (the
  command queue — a ring that grows to `QueueLimit` and then overwrites the oldest —, rate limiter,
  counters), `ServiceRouter` (`Answer` at issue, `Accept` after the tick), `BindingPump`
  (drain-and-apply, shared by the game pump and the test frame), `PartMath` (clamps), `PartsText`
  (every program-log text), `PtyServices.cs` (the `x_pty_` services: per-computer descriptor
  tables, descriptors 0–2 resolved to the controlling PTY through `KfsTty`, `Sweep` closing the
  descriptors of computers that are gone). Three game-free helpers also live here because the tools share them:
  `ProjectResolver.cs` (which files make up a kFS project — the game workbench's rules — over a
  workspace plus an overlay of unsaved buffers: `IWorkspaceFiles`, `DiskWorkspaceFiles`,
  `MemoryWorkspaceFiles`, `KfsProject`, `ProjectResolution`, and `BoundedFile`, a size-limited read
  that never blocks on a FIFO or device), `ProjectCompiler.cs` (builds a resolved project the way
  the game's `Workbench.BuildText` does, with the game's types in its outcome; writes nothing), and
  `NeovimLaunchPlan.cs` (the launch of the player's `nvim` as plain strings: `NeovimLaunchRequest`,
  `NeovimLaunchPlan.For` / `Problem` / `IsKfsEditorEnvironment`, the `PURRTTY_KFS_*` variable
  names, the login-shell script, `KfsLspEndpoint`, `NeovimOpenIn`).
- `Game/` — the game back end. `KsaGameServices.cs` (the `IKfsGameServices` the mod installs with;
  `Create()` adds the console, `new KsaGameServices()` has none; `Prepare` resolves the host
  directory, `Attach` activates the pump and the dispatch fallback, `Detach` clears both and
  restores light templates), `HostDirectory.cs` (the game's internal `KfsVehicleHost.AllHosts`
  list, found once by reflection and always read under the list's own lock), `GameHostSource.cs`
  *(game only)* (`IPumpHostSource` over the directory, filtered by `KfsVehicleHost.IsAlive`),
  `MainThreadPump.cs` (`IPumpHostSource`, `PumpHost`; `RunFrame`: discover hosts, drain each in
  `Vehicle.Id` order, prune bindings whose host is gone; `BindFromDispatch`, the fallback for a host
  the pump has not seen yet), `KsaVehicleParts.cs` *(game only)* (`IVehicleParts` over a live
  `Vehicle`: collection of `LightModule`s and `KeyframeAnimationModule`s ordered by module instance
  id, raw reads on the solver thread, raw writes on the main thread), `KsaPartRules.cs` (the
  decisions of the back end as pure functions over plain values, unit-tested: effective switch,
  link flags, deployment state, dirty rule), `LightOverrides.cs` (the private copy of a light's
  shared template made at its first appearance write; `EnsurePrivate`, `Reset`, `RestoreAll`,
  `IsOverridden`), `KsaConsoleHost.cs` *(game only, except its owner helper)* (`IKfsConsoleHost`
  over the game console, the controlled vehicle and the workspace; the command's owner object is
  kept in `AppDomain` data — gotcha 49).
- `Console/` (namespace `purrTTY.Kfs.Commands`, because a `…Console` namespace would shadow
  `System.Console`) — the `purr` command. `PurrConsole.cs` (`Execute`, the `[TerminalAction]`
  method the console and the menu both call; `Run`, the dispatcher; `Verbs`; `Attach`/`Detach` for
  the installer and `Register`/`Unregister` for the mod's standing registration;
  `PurrCommandState`; `AsciiOutput`), `PurrVerbRegistry.cs` (`Add(name, help, handler,
  needsExtension)` → `IDisposable`, `PurrVerb`, `PurrContext` with `Args` / `Words` / `Print` /
  `Host` / `ExtensionActive`), `PurrBuiltinVerbs.cs` (`help`, `status`, `parts`, `lights`,
  `examples`, `header` (`header tui` prints `<purrtui.h>`), `kinc`, `services`, `pty`, `kfs`),
  `PtyVerbs.cs` (`purr pty new|ls|rm|info` and `purr kfs tty`; attach, detach, open and close are
  game-side, through the `ViewCommands` hook), `PartsListing.cs` (the index tables of `purr parts`,
  a pure formatter over `IVehicleParts`), `IKfsConsoleHost.cs` (what the command needs from the
  game; `ControlledParts`, `PartsListingSource`), `ConsoleText.cs` (`ToAscii`: the game console's
  font may lack `—`, `→`, `…`, so every line `purr` prints is made ASCII by default).
- `Examples/` (namespace `purrTTY.Kfs.ExamplePrograms`) — `ExampleCatalog.cs` (`All`, `Files`,
  `WriteTo(host, overwrite)`) and the example programs it embeds, one workspace folder each (a
  folder is one project): `x_blink/blink.c`, `x_light_show/light_show.c`,
  `x_deploy/deploy_when_safe.c`, `x_actuator/actuator_sweep.c`, `x_parts/parts_list.c`,
  `x_party_time/party_time.c` (the light show with the light parts' actuators moved now and then
  on staggered, seeded random schedules), `x_lights_tui/lights_tui.c` (a clickable light switch on
  the controlling PTY, using `<purrtui.h>`), `x_blink_kasm/blink.kasm`. `x_blink_kasm/purrtty.kinc` is not a file in the repository: it is
  generated from the catalogue when the examples are written. Line ends are `\r\n`, as the game's
  own examples.

### `purrTTY.Kfs.Lsp/` — the language server (shipped; also hosted by `purr-kfs lsp`)

A language server for kC (`.c`, `.h`) and kASM (`.kasm`, `.kinc`) over the game's own compiler and
assembler. JSON-RPC is hand-written over `System.Text.Json`; the project has no NuGet dependency.

- Host seam: `IKfsLanguageHost.cs` (`IKfsLanguageHost`: tables, workspace root, `CurrentTarget`,
  `TargetChanged`, `RunVerb`, `Live`, `Token`; `BuildTarget`; `CommandResult`; `ILiveProgram`),
  `KfsLanguageHost.cs` (a plain host with a replaceable target; the standalone host derives from it).
- Server: `KfsLanguageServer.cs` (one connection: lifecycle, the token check at `initialize`,
  document sync, publishing diagnostics; `KfsLanguageServerOptions`), `KfsLspListener.cs` (the
  loopback TCP accept loop, one server per client; `KfsLspListenerLimits`), `LspFeatures.cs` (the
  feature registry: `IHoverProvider`, `ICompletionProvider`, `IExecuteCommandHandler`,
  `AddRequest`, `AddNotification`; also `IDocumentSymbolProvider`, `ICodeLensProvider` and
  `IInlayHintProvider`, which no provider implements yet), `LspThreads.cs` (every thread the
  library starts goes through `LspThreads.Start`, which catches everything — gotcha 53),
  `LspLog.cs` (`LspLogSink`; the game log, a writer, or nothing).
- `Protocol/` — `JsonRpcConnection.cs` (JSON-RPC 2.0 with `Content-Length` framing over any pair
  of streams, its own writer thread, `JsonRpcOptions` limits, error codes), `LspTypes.cs`
  (positions, ranges, diagnostics, `PositionEncoding`, the `LspJson` readers).
- `Documents/` — `DocumentStore.cs` (open documents by workspace path; immutable `LspDocument`
  snapshots), `PositionMapper.cs` (kFS line/column ↔ LSP position in UTF-16, UTF-8 or UTF-32;
  `LineIndex`), `WorkspaceUris.cs` (`file:` URI ↔ workspace path, including Windows drive
  spellings and symbolic links).
- `Build/` — `BuildScheduler.cs` (all compiling of one connection: debounce, one compile at a time
  on its own 16 MiB-stack thread, latest-wins, a watchdog that abandons a compile that runs too
  long; `BuildSchedulerOptions`), `DiagnosticMapper.cs` (kFS diagnostics → LSP diagnostics),
  `ProjectBuildResult.cs`.
- `Index/` — what hover and completion look names up in: `KfsIndex.cs` (the merged index of one
  tables/target/system-headers triple; `KfsIndexCache` keeps the last few), `HeaderIndex.cs` (names
  declared by the system headers, found by a line scanner), `TableIndex.cs` (services, kASM
  mnemonics, `sys.*`, directives, the diagnostic manual), `TargetIndex.cs` (the names of
  `<vehicle.h>` and the members of `commands`, `sensors` and the message structs for the current
  build target), `MemberShape.cs`, `IndexEntry.cs`, `StaticTables.cs` (the fixed vocabularies no
  game table holds).
- `Features/` — `StandardFeatures.cs` (`AddTo(server)`: hover, completion and kC semantic tokens,
  every host), `SemanticTokensProvider.cs` (`textDocument/semanticTokens/full`: a kC lexer that
  classifies services, header macros and types from the index, the document's macros, parameters,
  members, project symbols and `printf` conversions), `HoverProvider.cs`, `CompletionProvider.cs` (+ `CompletionList.cs`, `PositionRequest.cs`,
  `ProjectSymbols.cs`, `SourceScan.cs`, `Words.cs`), `HostFeatures.cs` (`AddTo(server, options)`:
  what a host that can act on the game adds — the commands, `purrtty/subscribe`, `purrtty/status`
  and the `experimental.purrtty` capability), `CommandProvider.cs` (`KfsCommands`: `kfs.build`,
  `kfs.load`, `kfs.start`, `kfs.stop`, `kfs.reset`, `kfs.target`, `kfs.manual`, `kfs.parts`,
  `kfs.verb`; `KfsCommandLine.Resolve` turns each into the exact console line; `KfsCommandProvider`),
  `LiveFeed.cs` (the `purrtty/kfsLog`, `purrtty/kfsOutput` and `purrtty/kfsState` notifications
  and the `KFS-TRAP` diagnostic, polled only while a client subscribes), `FeatureTestSeams.cs`.
- `Live/` — `LiveSource.cs` (`ILiveSource`, `LiveState`, `LiveTrap`, `LoadedProgram`: game-free
  shapes the feeds and the tests' fakes use), `HostComputerLive.cs` (the live program of one kFS
  computer, through the computer's thread-safe members only).
- `InGame/` — the in-game server without the game, so it is tested offline:
  `InGameLanguageHost.cs` (`IKfsLanguageHost` inside the game; `IKfsGameSide` is its only access to
  the game; `Frame()` once per frame refreshes workspace root, target and live program, pumps the
  queue and flushes output; `InGameHostOptions`), `MainThreadQueue.cs` (calls marshalled to the
  main thread: a per-frame time budget, a bounded number waiting, a timeout, coalescing),
  `TargetSnapshot.cs` (the build target as an immutable snapshot), `OutputTee.cs` (the writer
  installed in place of `KfsIntegration.Output`; `OutputTeeInstallation` — gotcha 52),
  `LspServiceCore.cs` (listener + per-start token + server info file + status line;
  `LspServiceOptions`, `LspToken`), `LspServerInfoFile.cs` (`<config>/.purrTTY/kfs-lsp.json`),
  `LspServiceText.cs` (the text of `purr lsp` and the menu line — never the token).

### `purrTTY.Kfs.Cli/` — `purr-kfs` (assembly `purr-kfs`; never shipped with the mod)

- `Program.cs` (entry; for `lsp` it reserves stdout for the protocol and wires Ctrl+C / SIGTERM),
  `CliApp.cs` (parsing, dispatch, exit codes 0 / 1 / 2), `CliOptions.cs` (`ParsedArgs`,
  `CliEnvironment`, `LspOptions`, `VehicleOptions`, `WorkspaceFile`), `HelpText.cs` (every help
  text — the reference for the commands and flags). These four files contain no game type by rule
  (the comment at the top of `Program.cs` explains why).
- `Commands/` (game types allowed) — `CheckCommand.cs` (`check`; `RuntimeLease`), `RunCommand.cs`
  (`run`, on a `SimVehicle`), `BuildOutput.cs` (diagnostic lines, the summary, the `--json`
  document), `CatalogCommands.cs` (`header`, `kinc`, `services`), `LspCommand.cs` (`lsp --stdio` /
  `--listen`), `StandaloneLanguageHost.cs` (the host of `purr-kfs lsp`: no vehicle, no live
  program; the build target from the layout flags, else from the workspace's `vehicle.h` through
  `VehicleHeaderLayout`, else the default).

### `purrTTY.GameMod/Kfs/` — the mod side (all *game only*: no test executes these files)

- `KfsConfig.cs` — `<config>/.purrTTY/kfs.toml`, separate from `purrtty.toml`. Keys: `enabled`,
  `nvim_path`, `nvim_open_in`, `lsp_enabled`, `lsp_port`, `lsp_allow_vehicle_commands`; the file is
  written with the defaults and a comment per key when it does not exist. `ConfigRoot()` is the
  folder that contains `.purrTTY/`.
- `KfsMenu.cs` — the **kFS** submenu: the extension's status line, "List parts in console",
  "Reset light overrides", "Write example programs", "Extension status in console"; the language
  server's status line, "Copy server address", "Language server in console"; "Edit in Neovim..."
  (a submenu of the workspace's source files), "Open workspace in Neovim", and under them the
  reason Neovim cannot be opened or why the last launch failed. Every entry runs
  `PurrConsole.Execute` directly, so it works even when registering the console command failed.
- `KfsLspService.cs` — the language server inside the game: reads `kfs.toml`, adds `purr lsp`,
  installs the output tee, builds the `InGameLanguageHost` over `KsaKfsGameSide`, the `LiveFeed`
  and the `LspServiceCore`; `Frame()` per frame; `Dispose()` at unload. `Current` is a static that
  a later load uses to stop a service an earlier load left behind.
- `KsaKfsGameSide.cs` — `IKfsGameSide`: the only code of the language server that touches the
  game (`KfsIntegration.Workbench`, its target, `KfsConsoleCommands.Execute`, `PurrConsole.Execute`).
- `PtyIntegration.cs` — in-game PTYs in the mod: creates the `GamePtyHub` over
  `GhosttyTerminalSurface` (theme applied as each session is made), advances
  `PtyRegistry.SharedClock` only while the game runs (`Tick`, before the in-world manager's frame),
  implements `purr pty attach|detach|open|close` (`PtyVerbs.ViewCommands`; attach rebuilds the
  panel's record with `PtyId`/`ViewTag`), lists views for `purr pty info`, renders `PtyWindow`s
  (`Gui`, after the controller) and disposes all of it at unload. `KfsMenu.cs` has its PTY entries
  ("Controlling PTY", "Open PTY window", "New PTY (80x24)"), labels cached until the registry, the
  bindings or the vehicle change.
- `KfsErrorEchoPatch.cs` — an optional Harmony prefix/finalizer pair on `KfsIntegration.Error`
  that keeps `kfs` errors from appearing twice in the game console while the tee is installed.
- `KfsNeovimLauncher.cs` — `purr nvim [file]` and the menu's Neovim entries: validates the file
  against the workspace, plans the launch (`NeovimLaunchPlan`), opens a 2D window
  (`controller.OpenWindow`, renamed `kFS: <file>`) or queues an in-world terminal that `Pump()`
  creates inside the ImGui frame (a 120×40 camera billboard); `LaunchProblem()` and `LastFailure`
  feed the menu.

### `purrTTY.GameMod/nvim/` — Neovim runtime files (plain Lua, copied to `<mod folder>/nvim/`)

- `purrtty_kfs.lua` — the entry script the launcher loads by path with `--cmd`; it makes `lua/`
  requirable relative to itself (no `runtimepath` change) and calls `setup()`.
  `plugin/purrtty_kfs.lua` does the same when the folder is installed as an ordinary plugin.
- `lua/purrtty_kfs/init.lua` — filetypes (`kc` for `*.c`/`*.h` below a kFS workspace root, `kasm`
  for `*.kasm`/`*.kinc`), workspace roots, finding the language server (environment → server info
  file → `purr-kfs lsp --stdio` → none), attaching, reconnecting; `buffer.lua` (buffer options and
  tree-sitter or syntax), `commands.lua` (the `:Kfs*` commands), `log.lua` (the `kfs://log` buffer, the
  `purrtty/*` feeds, `status()`), `text.lua` (makes text from a server safe to show).
- `colors/purrtty_kfs.lua` — the colour scheme `purr nvim` applies (`colorscheme` option,
  `:KfsColors`): Vim syntax groups, tree-sitter captures and the server's `@lsp.type.*` /
  `@lsp.typemod.*` groups, no background.
- `syntax/kasm.vim` — generated from the game's opcode table and assembler by a test and checked
  in (see "Snapshots" in [build-and-test.md](build-and-test.md)); `doc/purrtty-kfs.txt` — the
  Neovim help file, the user-level reference for all of the above.

### `purrTTY.Kfs.Testing/` — the offline runtime (not shipped)

- `KsaAssemblyResolver.cs` — loads the game assemblies from `KSA_DLL_DIR` / the stamped
  `KSAFolder`, patching `KSA.dll`'s PE machine field in memory on arm64; no game types by rule.
- `KfsRuntime.cs` (+ `KfsRuntimeOptions`) — one per process: installs the extension through
  `KfsExtension.Install`, `BuildKc`/`BuildKasm` (→ `BuildResult`), `Vehicle(...)`/`CreateVehicle`,
  `CreateBench`, `Tables`, `StockTables`, `Current` (the process's runtime, which `purr-kfs`
  commands reuse when a test already owns one); `Dispose` uninstalls and resets `_tables`.
- `SimVehicle.cs` — the game's `FakeVehicle` + simulated parts: `LoadKc`/`LoadKasm` (one file, or
  a folder project as a dictionary), `Frame`/`Run`/`RunTicks`/`RunUntil` in the game's frame order
  (step → pump → dispatch), `Pause`/`Resume`, `Telemetry`/`TelemetryScript`, `ReadGlobal<T>` /
  `WriteGlobal<T>`, machine state (`State`, `TicksRun`, `Overruns`, `RejectedRequests`, `Trap`),
  `Requests` (decoded stock requests), `EndBurn`. `SimVehicleSpec.cs`, `SimVehicleParts.cs`
  (in-memory `IVehicleParts` with scripting helpers; `SimAnimation.CommittedState` is what a
  program reads), `FaultyVehicleParts.cs` (fault injection).
- `SimTelemetry.cs` (plain builders: `SimNav`, `SimFlight`, `SimProps`, `SimBurnStatus`, raw
  `Leaves`) → `TelemetrySampler.cs` (→ the game's `HostSample`); `StockRequest.cs` (decoded
  request + arguments); `SimMachineState.cs` (`SimComputerState`, `SimTrap`, `KfsBuildException`);
  `BuildResult.cs`; `KfsIntegrationTables.cs` (testing-only access to `KfsIntegration._tables`).
- `ProjectBuilder.cs` — builds a `ProjectResolution` through `ProjectCompiler` and converts the
  outcome to game-free types (`ProjectBuild`, `TaskCost`); used by `purr-kfs`.
  `SimConsoleHost.cs` — an offline `IKfsConsoleHost` (fake console, recorded output, in-memory
  workspace). `SimHostSource.cs` — simulated hosts for `MainThreadPump`.

### Test projects (rules and layout in [build-and-test.md](build-and-test.md))

`purrTTY.Kfs.Tests/`:

- Root: `ModuleInit.cs` (the resolver; the game-types rule), `GameFixture.cs`, catalogue / emitter /
  self-check / snapshot / augmented-table / compiler tests, `ResolverTests`, `StockToolchainTests`,
  and the game-free pieces: `KsaPartRulesTests`, `LightOverridesTests`, `PartsListingTests`,
  `PurrConsoleTests`, `NeovimLaunchPlanTests`.
- `Runtime/` (one shared `KfsRuntime`, `RuntimeSetUp.cs`): `ServiceTests` (every service),
  `ScenarioTests`, `PartListTests`, `RobustnessTests`, `StatusTests`, `HarnessTests` (telemetry,
  globals, machine state, time control, misuse), `StockProgramTests` (the game's ascent example),
  `FrameOrderTests` (which values are live and which are committed), `MainThreadPumpTests`,
  `PurrCommandTests`, `ExampleProgramTests` (every shipped example builds and runs),
  `RunLifecycleTests`, `ConcurrencyTests`, `StaleSlotTests`, `NothingValueTests`.
- `Installer/` — `InstallTests.cs` (install, publication cases, uninstall, game services, the
  runtime's lifetime), `HeaderInUseTests.cs` (the header stays registered while a compile runs).

`purrTTY.Kfs.Tools.Tests/`:

- No game: `Usage/CliUsageTests.cs`, `Projects/ProjectResolverTests.cs`, `IncludeScanTests.cs`,
  `Lsp/` (`JsonRpcFramingTests`, `DocumentStoreTests`, `PositionMapperTests`,
  `MainThreadQueueTests`, `OutputTeeTests`, `HardeningUnitTests`; helpers `ServerHarness`,
  `LspTestClient`, `MemoryPipe`).
- `Runtime/` (one shared `KfsRuntime`, `ToolsRuntimeSetUp.cs`): `CliCheckTests`, `CliRunTests`,
  `ProjectParityTests` (the resolver and builder against the game's own `ProjectOf` and
  `BuildText`); `Runtime/Lsp/` (protocol, diagnostics, scheduler, hover, completion, the in-game
  host, commands, live feed, the service core, the standalone host, hardening over real sockets);
  `Runtime/Nvim/` (`NeovimTests`, `InGameNeovimTests`, `KasmSyntaxTests`).
- `Nvim/` — helpers for the Neovim tests: `Neovim.cs` (finding `nvim`, `NvimSandbox`, `NvimRun`),
  `FakeKfsServer.cs`, `InGameStack.cs`, `KasmSyntax.cs` (the generator of `syntax/kasm.vim`),
  `lua/` (the Lua drivers). `PurrKfs.cs` runs the tool in process; `TempWorkspace.cs` is a
  workspace in a temporary folder.

## KSA compatibility

- [KSA 5949 review](ksa-5949-compatibility.md): full 5901 → 5949 coupling audit, the self-restart / close-on-exec pty master fix and offline validation.
- [KSA 5901 review](ksa-5901-compatibility.md): full 5801 → 5901 coupling audit, the (since deleted) off-screen dynamic-rendering migration and offline validation.
- [KSA 5801 review](ksa-5801-compatibility.md): full 5554 → 5801 coupling audit and offline validation.
- `libs/TerminalKit/src/TerminalKit.Brutal/ImageTextureStore.cs`: kitty image textures (`VkImage` + view + VMA, mips by blit), uploads recorded into the queue KSA passes as `UploadQueue` (`Renderer.Graphics`).
- `src/purrTTY.Display/Diagnostics/GameProfiler.cs`: `Profiler.GetOrRegisterTag`, `Profiler.MainThread`/`Profiler.Gpu` (`IsActive`, `Begin`/`End`, `Frames`, `LastCompleteFrameIndex`), `ProfilerFrame`/`Sample`, `ProfilerWindowBase.TicksToMs`; `GameMod/Patches/PostRenderPatch.cs`: private `Program.PostRender(double)` (the last step inside the profiler's frame).
- `src/purrTTY.Display/Rendering/TerminalGpu.cs:ResolveKsaImGui`: reads `ImGuiBackendVulkanImpl.RenderState` through `ImGui.GetPlatformIO().Renderer_RenderState` (the grid callback's coupling to KSA's ImGui backend); `TerminalGpu.Create` uses `Renderer.Device`/`Allocator`/`MaxFramesInFlight`/`FrameCount`.
