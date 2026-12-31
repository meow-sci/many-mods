---
type: Verification
description: Reproduce the native placement, staging, asymmetric suspension and XML round trips.
---
# Running the tests

Use an isolated harness instance. Run `harness/ksa-agent.cmd --mod clamps launch --build --profile high` and then `harness/ksa-agent.cmd --mod clamps run NAME` for each scenario below. The harness spawns uncrewed rockets, enables control override during firing tests, and clears the test site. The stock mixed-engine designs derive from the repository's Zimple fixture via tests/fixture.py.

| Scenario | Coverage |
|---|---|
| editor | Four-way FaceSnap on a stock tank, separate settings on symmetry copies, range limiting, redraw, vehicle save, reload and symmetric delete |
| two-stage | Move the four releases to sequence 2 in KSA's editor, save, launch, activate four liquid engines and two SRBs, hold at 6 m for five seconds and release together |
| staggered | Place three individual clamps at different elevations with 1× symmetry, move a motor and undo, launch with 2, 3 and 6 m requests, verify separate mast lengths, a shared 6 m clearance, powered hold and release |
| last-clamp | Stage two of three clamps first. Verify an unchanged arm length, fixed foot, pin height, intermediate and settled angles, six powered engines, the original 6 m gap on a single 2 m clamp and liftoff on the third sequence |
| pad | Native scenery reload, zero detached clamp vehicles, 1,000× warp with the rocket in orbit, a launch elsewhere, and cleanup on return to the original site with harness site clearing disabled |
| powered | Burn at full throttle, release opposite pairs separately, check mass loss, level attitude, zero drift, then upward flight |
| offset | One off-axis attachment with a low motor, height and reach at their limits, release with engines off and measure descent |
| save | Change both fields on separate parts, save the game, change them again, load and compare the restored positions and values |

All eight passed on 2026.12.16.6121. Check the ClampsHoldDownData rows in Vehicles/ClampsDesign/vehicle.xml and saves/ClampsFlight/universe.xml. For the popup, position the harness pointer over the window, call clamps.gap with open=true, and operate both sliders. Drag through several values and release. One Undo should restore the original value, and Redo should restore the final value. Verify the nonselected settings stay unchanged. Paused height changes take effect on the next physics step.

# Bridge commands

- `clamps.pads` reports released scenery, its measured arm and foot geometry, and any single-clamp vehicles.
- `clamps.state` reports module settings, layout, effective request, active engines, mass, assembly drift, tilt, clearance and speed. A zero drift only means a hold when held is true.
- `clamps.gap index=0 gap=4.2 horizontal=5.2 open=true` edits one module or opens its regular part menu. All arguments are optional.
- `clamps.symmetry order=4` selects an editor symmetry count before a native editor.place.
- `clamps.sequence number=2` moves all clamp releases through the editor sequence list.

Run `python mods/clamps/tests/check.py` without the game for the template, mesh and map contracts.
