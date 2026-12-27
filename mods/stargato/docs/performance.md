---
type: Reference
title: Stargato performance audit
description: CPU allocations, GPU camera costs and regression checks on the December 2026 KSA snapshot.
---

# Performance audit

Measured on 2026-12-26 with KSA 2026.12.16.6121, the high profile at 1280 × 720 and only Stargato and Agent Bridge loaded. The baseline was `7b931a63` with the same profiler instrumentation added for measurement. See [profiling](overview.md#profiling) for row definitions and [game tests](game-tests.md) to repeat the measurements.

## CPU and memory

Each reading covers 299 completed CPU frames. Values are managed bytes per frame on the recording thread. These are separate scenarios. Editor is nested inside Hud.

| Activity | Row | Before | After |
|---|---|---:|---:|
| Aim at terrain with both views active | Depth | 648 | 0 |
| Check for sliced kittens in both views | Echo | 192 | 0 |
| Leave console sliders on screen | Settings | 72 | 0 |
| Keep the radial menu open | Editor | 0 | 0 |

The depth sample carries a gate value until a click needs a mount. The crossing check searches existing lenses directly instead of capturing the viewport in a predicate. Slider formatting writes to a stack buffer. The HUD uses frame-local UTF-8 formatting for channel numbers. The menu reuses unit vectors for its 36-step arcs while keeping native ImGui antialiasing and the same hit areas.

With both cameras active, the normal HUD took about 0.018 ms and the open ring about 0.061 ms. In a separate paused rotation-gizmo sample, Input, Hud and Editor each recorded 0 B/frame across 299 frames. The Editor row took 0.0075 ms for the guide and XYZ values. These timings vary between runs. Some initial samples include one-off allocations. The fresh regression run averaged 1.3 B/frame in Hud while aiming, then 0 in subsequent windows. The test allows 4 B/frame and checks for actual samples so missing instrumentation cannot masquerade as an improvement.

## GPU

These historical measurements predate the tighter aperture test and optional alternating refresh. See [the current camera policy](overview.md#traversal-and-views) and the feeds scenario in [game tests](game-tests.md) when measuring the playtest build.

Use two terrain gates at east/north offsets (2, 1) and (−1, 3) metres on Mars, with a 5 m orbit at −13° elevation. Wait more than 300 frames after each move. KSA’s Secondary Viewport row measures all secondary worlds. Each reading below spans 300 GPU frames.

| Orbit azimuth | Front-facing images | Before (ms) | After (ms) |
|---|---:|---:|---:|
| 70° | 2 | 2.888 | 2.979 |
| 160° | 1 | 2.956 | 1.511 |
| 250° | 0 | 2.933 | 0.095 |

The expensive work was rendering a world whose entire image was discarded from behind. The view retains its slot and resumes when the eye returns to the front. Both front-facing views still incur their full cost. There is no demonstrated speedup in that case. The two-sided rim, aperture shape, resolution, reveal, particle counts and fallbacks remain intact.

After the pass, with both images active, the pick dispatch took about 0.005 ms, compositing 0.001 ms and mist 0.006 ms. The compute shader writes each sample once. The solid rim skips dash arithmetic and fully faded particles skip fragment noise. The depth-tested aperture, clipping planes and shader injection still use their original math.

## Regression checks

All 25 scripted scenarios passed across isolated runs (1,962 steps), including Home2, MoonBuggy, the rocket hull and save reload. The settings controls and shortcuts matched the earlier 1280 × 720 capture pixel for pixel in the 510 × 345 region starting at (514, 220). This comparison excluded the title bar, where a transient game notification overlapped the earlier capture.

## Remaining costs

- Placement, removal, host attachment and tool creation have object lifetimes beyond one frame. A crossing can create a new flight plan. Protect the order of the solver handoff and the previous sample for a falling kitten.
- The arm pose reuses its finger rotation. Bone lookup and finger selection run when binding the suit. Channel materials load on demand and reuse handles. KSA batches the actual mesh draws with its own GPU work.
- Settings and saves serialize directly to UTF-8 bytes. These writes, optional diagnostic JSON and startup shader compilation are outside steady-state rendering.
- The numbers cover instrumented code on this scene. They do not establish whole-game FPS, other mods’ costs or a zero-allocation guarantee for every host and input.
