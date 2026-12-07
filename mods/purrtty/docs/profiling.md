---
type: Design
title: Profiling purrTTY in the game
description: purrTTY's rows in KSA's own profiler (View > Profiler) - the main-thread and GPU rows, which hook each one measures, where they sit in the game's tree, what they cost when the window is closed, and how to read them in a harness run.
tags: [performance, profiler, gpu, diagnostics, harness]
resource: ../src/purrTTY.Display/Diagnostics/GameProfiler.cs
generated: { by: claude-code/opus-5.5, at: 2026-12-07T13:30:00Z }
status: stable
---

# Rows in the game's profiler

KSA has two profilers, both shown by **View > Profiler**: `Profiler.MainThread` (a `CpuProfiler`, Stopwatch
zones, main thread only: `Begin`/`End` from another thread throw) and `Profiler.Gpu` (a `GpuProfiler`,
Vulkan timestamp queries written into the frame's command buffer, at most 256 zones and 32 deep a frame).
purrTTY registers tags on both at load (`GameProfiler.Register`, from `TerminalMod.OnFullyLoaded`), the same
way Sky Fawkes does. Main-thread rows are named `type.step`, GPU rows in words, as the game names its own.

| Row | Profiler | Hook | Under |
| --- | --- | --- | --- |
| `purrTTY.Windows` | main thread | `TerminalMod.OnAfterUi` (StarMap `AfterGui`, a postfix on `Program.OnDrawUiViewports`): the 2D windows' `Update`/`Render`, the dialogs | `OnDrawUi` |
| `purrTTY.Windows.Draw` | main thread | `ImGuiGridBridge.DrawObserver`: recording each window's grid in the ImGui draw callback | `Render` (KSA's ImGui backend) |
| `purrTTY.InWorld.Frame` | main thread | `TerminalMod.TickFrame` from `PostRenderPatch` (postfix on `Program.PostRender`): every panel's tick, text-cache trim | top level, after `PostRender` |
| `purrTTY.InWorld.Input` | main thread | `InWorldInputPatch` (postfix on `Program.OnDrawUiConsole`): picking, focus, typing | `OnDrawUi` |
| `purrTTY.InWorld.Draw` | main thread | `RenderTranslucencyPassPatch.RecordPanels` (from the `GizmoPass.Run` prefix for the main view, the translucency postfix for the others) | `RecordCommandBuffer` |
| `purrTTY.Vt` | main thread | every `Surface.BuildFrame()`: drain the PTY inbox into libghostty-vt, read the screen back | `purrTTY.Windows` or `purrTTY.InWorld.Frame` |
| `purrTTY.Text` | main thread | `TerminalGridView.Build`/`BuildStatus`: shape and rebuild changed rows, kitty image uploads | `purrTTY.Windows` or `purrTTY.InWorld.Frame` |
| `purrTTY Windows` | GPU | each window grid's draw, around the commands `ImGuiGridBridge` records | `UI` |
| `purrTTY In-World Panels` | GPU | the panels' barriers and rendering scope, once per view that draws them | that view's pass |

`purrTTY.Vt` and `purrTTY.Text` appear under two parents; the profiler's totals (and `purrtty.profiler`) add
both up. The shells' PTY reads run on their own pump threads and are not in any row (the main-thread cost of
output is `purrTTY.Vt`).

**Why `PostRenderPatch`.** StarMap's `AfterOnFrame` is a postfix on `Program.OnFrame`, which has already
called `Profiler.MainThread.EndFrame()`: a zone opened there is a no-op, so the in-world tick would be
invisible. The tick moved to the end of `Program.PostRender`, the same point of the frame (after the submit,
with the UI shown or hidden) but inside the profiler's frame. On a frame that ends before `PostRender`
(loading, a renderer rebuild) or if the patch does not apply, `OnAfterFrame` runs the tick as before,
unprofiled (`_frameTicked` makes it run exactly once a frame).

**Cost when closed.** The game records only while the Profiler window is open (`IsActive`). A zone is a
`readonly struct` opened with `using`: closed, it reads `GameProfiler.Registered` and the profiler's
`IsActive` and touches nothing else (no allocation, no timestamp). The profiler and its window cost frame time
of their own, so compare frame times with the window closed. A profiler exception (it throws on an
unbalanced or cross-thread zone) disables every row and is reported as `error`.

**TerminalKit stays KSA-free.** The 2D grids are recorded inside TerminalKit's ImGui callback, so the hook is
TerminalKit's neutral `IGridDrawObserver` (`BeforeDraw`/`AfterDraw` with the command buffer); purrTTY's
implementation lives in `GameProfiler`.

# Reading the rows

`purrtty.profiler` (harness bridge command) returns `registered`, `error`, `recordingMainThread`,
`recordingGpu` and, under `cpu` and `gpu`, every row's `last`, `average` (over the ~300 frames the profiler
keeps), `frameAverage` (the whole frame on that source) and `frames`, all in ms. Open the window with
`reflect.call KSA.ProfilerUi ToggleWindow`. `tests/game/scenarios/profiler.json` checks every row with an
OS-shell window and a Game Console billboard, idle, with `yes` printing flat out, and with the UI hidden, and
logs the figures ([Testing purrTTY in the game](game-tests.md)).

**A baseline** (that scenario, 2026-12-07, the harness's `low` profile on an Apple-silicon Mac, GPU
timestamps supported; ms per frame on average, one 80x24 window and one 80x24 billboard):

| Phase | Main thread | GPU |
| --- | --- | --- |
| idle (frame 9.7 / GPU 11.1) | windows 0.051 (draw 0.008), in-world frame 0.022, input 0.002, draw 0.057; vt 0.018, text 0.014 | windows 0.005, in-world 0.090 |
| `yes` in the window (frame 9.2 / GPU 10.4) | windows 5.96 (draw 0.004), in-world frame 0.009; vt 5.91, text 0.050 | windows 0.003, in-world 0.129 |
| UI hidden, idle | in-world frame 0.030, draw 0.072; windows 0 | in-world 0.143; windows 0 |

Idle, purrTTY costs about 0.13 ms of main thread and 0.1 ms of GPU a frame. A shell printing flat out
is the outlier: nearly all of it is `purrTTY.Vt`, libghostty-vt parsing the output drained that frame, not
text or drawing.

The older perf HUD (Window menu, `TerminalWindow.PerfHud.cs`) still shows one window's own Stopwatch split
(vt write / update / populate, grid build) and throughput; the profiler rows are the per-frame totals.
