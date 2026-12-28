---
type: Guide
description: Exercising the Conductor wheel, engine controls and live solver through ksa-agent.
---

# Harness

Use the [repository harness](../../../docs/test-harness.md) with `--mod conductor`. Launch with `launch --build`, then run `run hud` and `run burn`. Both use a temporary stock Rocket called Relay in the isolated instance, restore the previous controlled vehicle and authority override, and hide the interface on completion.

* `conductor.wheel` sends both Alt+C edges through GameSettings. `conductor.engines` selects the panel directly. `conductor.close` hides both.
* `conductor.state` reports hook readiness, wheel and row pointer targets, stage, actual switch and throttle values, limit, hovered or locked index, and whether an arrow was drawn.
* `conductor.edit` takes a zero-based index and an optional integer percent. Omitting percent toggles the switch. Both operations use the HUD’s edit checks.

# Coverage

* **hud** opens the wheel, selects Engines, clicks a locked label, stages, toggles an engine off by label and on by checkbox, moves a slider and tries the locked upper stage. Inspect its three screenshots for sector alignment, tooltip text, diagram rings and the arrow.
* **burn** checks rejection before staging, then reads actual rocket throttles at 80% master with 50%, 0% and default limits after closing the HUD.
* Manual visual checks cover occlusion, readability, header dragging and following a part through camera moves. The harness cannot verify a physical keyboard or mouse.

Verified on Windows with KSA 2026.12.16.6121 and StarMap 0.5.4.
