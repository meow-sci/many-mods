---
type: Guide
description: Exercising the Conductor wheel, engine controls and live solver through ksa-agent.
---

# Harness

Use the [repository harness](../../../docs/test-harness.md) with `--mod conductor`. Launch with `launch --build`, then run `run layout`, `run hud` and `run burn`. The last two use a temporary stock Rocket called Relay in the isolated instance, restore the previous controlled vehicle and authority override, and hide the interface on completion.

* `conductor.wheel` sends both Alt+C edges through GameSettings. `conductor.engines` selects the panel directly. `conductor.close` hides both.
* `conductor.state` reports hook readiness, wheel and row pointer targets, stage, actual switch and throttle values, limit, hovered or locked index, and whether an arrow was drawn.
* `conductor.edit` takes a zero-based index and an optional integer percent. Omitting percent toggles the switch. Both operations use the HUD’s edit checks.
* `conductor.layout` returns the previous normalized x, y and scale, optionally replacing them to set up and restore the test. The state command reports viewport coordinates for both handles and the global count of limited controllers.
* `conductor.profile` with a frame count starts a bounded sample. Call again without arguments to read it. It measures managed allocations on the calling thread and elapsed time in the draw callback only. It excludes harness serialization, solver work, native allocations and GPU time. Warm up each view before measuring.

# Coverage

* **layout** uses the stock startup Rocket and the low profile. It drags both handles, checks anchoring, reloads saved placement, resets scale by right-click, and samples the closed and visible callbacks for allocations.
* **hud** opens the wheel, selects Engines, clicks a locked label, stages, toggles an engine off by label and on by checkbox, moves a slider and tries the locked upper stage. Inspect its three screenshots for sector alignment, tooltip text, diagram rings and the arrow. Destroying Relay must restore the initial count of limited controllers.
* **burn** checks rejection before staging, reads actual rocket throttles at 80% master with 50%, 0% and default limits after closing the HUD, and verifies the active limit count after reset.
* Manual visual checks cover occlusion, readability and following a part through camera moves. The harness cannot verify a physical keyboard or mouse.

Verified on Windows with KSA 2026.12.16.6121 and StarMap 0.5.4.

On 2026-12-28, all three scenarios passed. Warmed 60-frame samples on the eight-engine Rocket at 960×540 averaged 0.32 µs closed, 19.8 µs on the wheel, 53.0 µs on the panel, 61.4 µs on hover and 58.1 µs while holding the slider. Each sample recorded zero managed bytes. A 48-frame resize sample and a 40-frame moving-slider sample at 1920×1080 also recorded zero managed bytes before release. Initial profiling during development recorded one-off allocations. The closed measurement includes the timing probe and is not a claim of zero hook cost.
