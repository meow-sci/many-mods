---
type: Guide
description: Exercising the Conductor wheel, engine controls, lights and live solver through ksa-agent.
---

# Harness

Use the [repository harness](../../../docs/test-harness.md) with `--mod conductor`. Launch with `launch --build`. On the stock Rocket, run `run wheel` and `run layout`. Then run `run hud`, `run burn`, `run lights`, `run lightLayout` and `run switches`. Those five scenarios use a temporary vehicle called Relay in the isolated instance, restore the previous controlled vehicle and authority override, and hide the interface on completion.

* `conductor.wheel` sends Shift+T through GameSettings. The previous binding must leave the wheel closed. `conductor.toggleHud` sends F2 through Program.OnKey. `conductor.engines` selects the engine panel directly. `conductor.close` hides both panels and the wheel.
* `conductor.lights` opens Lights. `conductor.lightState` reports each emitter’s switch, group, color, link state, saved and effective brightness, intensity, the vehicle limit and the HUD targets.
* `conductor.switches` reports wheel targets, panel visibility, live switch states, leg targets and travel, and other animation targets.
* `conductor.state` reports hook readiness, wheel and row pointer targets, stage, actual switch and throttle values, limit, hovered or locked index, and whether an arrow was drawn.
* `conductor.edit` takes a zero-based index and an optional integer percent. Passing `reset: true` relinks it. Omitting both toggles the switch. All operations use the HUD’s edit checks.
* `conductor.layout` returns the previous normalized x, y, scale and width reduction (trim) for Engines or, with `lights: true`, Lights, optionally replacing them to set up and restore the test. The state command reports viewport coordinates for both handles and the global count of limited controllers.
* `conductor.profile` with a frame count starts a bounded sample. Call again without arguments to read it. It measures managed allocations on the calling thread and elapsed time in the draw callback only. It excludes harness serialization, solver work, native allocations and GPU time. Warm up each view before measuring.

# Coverage

* **switches** clicks both quick switches twice on the ten-light probe. It checks all ten switches, both legs and their actual motion, unchanged light mount goals, closed panels and warmed allocations over the Legs button.
* **wheel** checks center, right-click and outside dismissal and both panel selections at opposite viewport corners. It warms up the hover for 24 frames and measures the next 24. It presses F2 with the wheel and both panels open. Hidden panel clicks and Shift+T must do nothing. The panels return when the HUD is shown.
* **layout** uses the stock startup Rocket and the low profile. It sets and clears a cap on an active engine at sequence zero, drags both handles, checks anchoring, narrows the sliders before scaling, reloads the narrow layout, edits a short slider, resets width and scale by right-click, and samples the closed and visible callbacks for allocations.
* **hud** opens the wheel, selects Engines, clicks a locked label, toggles an already active engine off by label, reopens the panel and turns it back on by checkbox before staging, exercises master bounds, capped and linked rows, both single reset paths and reset all, then tries the locked upper stage. Inspect its three screenshots for sector alignment, tooltip text, diagram rings and the arrow. Destroying Relay must restore the initial count of limited controllers.
* **lights** opens the right sector and checks five Rocket emitters across three controls. It checks the initial 100% ceiling, right-click and Reset all at 100%, linked lights at 500% alongside a 100% cap, relinking, the master toggle from mixed, on and off states, capping and restoring saved brightness across close and reopen, group labels and boxes, three arrows, the slider extremes and midpoint, color picker edits, resets, reopening and a warmed allocation sample. Verify the selected map rings and the fan of arrows in the screenshot.
* **lightLayout** uses the ten-switch conductor-lights test probe at 960×540. Drag the grip through the width and scaling ranges, reopen the narrow layout, scroll to the tenth row, edit and locate it, open its picker, scroll back, reset offscreen limits and restore the starting layout.
* **burn** rejects a cap on the inactive upper engine, sets one on an active engine before staging, then stages and reads actual rocket throttles at 80%, 40% and 100% master with a 50% cap, zero cut and linked engine after closing the HUD, and verifies the active limit count after reset.
* Manual visual checks cover occlusion, readability and following a part through camera moves. The harness cannot verify a physical keyboard or mouse.

Verified on Windows with KSA 2026.12.16.6121 and StarMap 0.5.4.

For 0.3.7, the 75% wheel measured 330 pixels across with the 20-pixel game font at 960×540. The four captions use the full 20-pixel font. The warmed 24-frame Legs hover recorded zero managed bytes. The Engines and Lights tests check icon positions at this scale.

For 0.3.6, the four-button wheel accepted Shift+T and ignored Shift+D. The quick switches changed all ten lights and both landing leg targets without opening a panel. Both legs moved and the sampled light mount goals stayed unchanged. The warmed 24-frame hover over Legs recorded zero managed bytes.

For 0.3.5, the wheel at 960×540 measured 220 pixels across with a 20-pixel game font. The first 24-frame sample recorded 288 managed bytes in one frame, followed by zero bytes over the next 24 frames. F2 with the wheel and both panels open dismissed the wheel. While hidden, the draw probe recorded no callbacks, Shift+D did not open the wheel and clicks on both slider positions left their link states unchanged. F2 restored the two panels.

For 0.3.4, all five scenarios passed at 960×540. The ten-switch probe showed eight rows and kept the master fixed when scrolling. The panel narrowed from 455 to 415 pixels at the same 317-pixel height. The row ten hover sample recorded zero managed bytes over 24 frames. A repeat at 1920×1080 also passed.

For 0.3.3, all four scenarios passed at 960×540. The stock Rocket loaded with seven editable controllers and one locked upper engine. Dragging left shortened a 94-pixel track to 54 pixels with the panel still 317 pixels tall. Further movement reduced scale. Closed and open layout samples and the lights hover sample each recorded zero managed bytes over 24 warmed frames. One run missed the light row after dismissing the picker. The repeat and a 1080p check both showed three arrows. The 1080p engine check covered the shortest tracks at 100% scale.

For 0.3.2, layout and lights passed at 960×540, including the 100% initial setting, both master resets, and zero managed bytes in the warmed 24-frame hover sample. At 1080p the linked fill light reached 2.5 intensity at 500% while the explicitly capped fill light stayed at 0.5. Right-clicking the shared cabin slider relinked three lights without changing the selected color.

For 0.3.1, all four scenarios passed at 960×540. A separate 1080p run verified a 306% limit on a 500% group and two unchanged 100% lights. Switching to the original vehicle and back with the HUD closed preserved distinct 500% and 100% master limits. Warmed master drag and hover samples each recorded zero managed bytes in 48 frames.

For 0.3.0, all four scenarios passed at 960×540. Lights showed three rows for five modules, with three arrows on the shared cabin circuit. Its two 2.0 lamps and one 0.05 lamp read 10, 10 and 0.25 at 500%. The 24-frame warmed hover check recorded zero managed bytes. Separate 48-frame samples at 1920×1080 recorded zero managed bytes with the color picker open and with both panels open. The first use of the probe can allocate, so the scenario warms it up first.

For 0.2.1, layout, hud and burn passed at 960×540. The master matched KSA’s manual throttle at the stock Rocket minimum of 10%, at 80% and at 100%. Both 24-frame draw samples recorded zero managed bytes. The release DLLs no longer reference the two G-load fields.

For 0.2.0, layout, hud and burn passed at 960×540. The 50% cap yielded 50%, 40% and 50% actual throttle at 80%, 40% and 100% master. At 1920×1080, warmed 60-frame samples recorded zero managed bytes each with the panel closed, hovering a capped slider, hovering the master and dragging the master. Closed draw time including the probe averaged 0.21 µs. The harness did not exercise an automatic maneuver or a G-load intervention.

For 0.1.1 on 2026-12-28, all three scenarios passed. Warmed 60-frame samples on the eight-engine Rocket at 960×540 averaged 0.32 µs closed, 19.8 µs on the wheel, 53.0 µs on the panel, 61.4 µs on hover and 58.1 µs while holding the slider. Each sample recorded zero managed bytes. A 48-frame resize sample and a 40-frame moving-slider sample at 1920×1080 also recorded zero managed bytes before release. Initial profiling during development recorded one-off allocations. The closed measurement includes the timing probe and is not a claim of zero hook cost.
