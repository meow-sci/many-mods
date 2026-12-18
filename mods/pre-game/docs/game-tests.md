---
type: Test Guide
title: Testing pre-game in the game
description: How to build and verify pre-game in Release, run its headless and KSA checks, and use its bridge commands, scenarios and shot lists.
tags: [testing, harness, pre-game]
generated: { by: codex, at: 2026-12-16T22:43:18Z }
status: stable
---

# Running the checks

Run these from the Many Mods repository root. The build uses the [pinned game assemblies](../../../build/ksa-game-assemblies.env).
Compare the following headless and payload checks with the [pre-game CI workflow](../../../.github/workflows/pre-game.yml).

```sh
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Complex.Core.Tests
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Rovers.Game.Tests
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Rovers.Physics.Tests
python mods/pre-game/tools/check-stage.py artifacts/stage/pre-game
python mods/pre-game/tools/check-parts.py
```

The physics suite can take several minutes. Read the count of known faults as well as the exit code.
The [rover issues](rovers/known-issues.md#r2-two-contact-checks-miss-their-limits-deep-inside-a-rock) track the two contact checks.

## Run in KSA

Use the installed KSA version matching the assembly pin and a desktop session with GPU access. The shared
[harness guide](../../../harness/docs/HARNESS.md) covers prerequisites and profiles. This mod's
[harness layer](../ksa-agent.json) adds its test craft and asset-only fixtures. Use a dedicated instance name
to keep its data and deployed mods separate from other tests. Run `setup` when creating the instance. It also
deploys the current stage, so run `deploy` after a new Release build and before launching an existing instance.

```sh
dotnet build harness/Harness.slnx -c Release
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game setup
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game launch
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run smoke
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run complex-visit
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run complex-site
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run drive
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game stop
```

Each `run` prints its report path. The report has the observations and assertions, and the output directory holds
any screenshots. Optional steps can fail while the scenario passes, as when a cleanup step closes an editor
that is already closed. Use the scenario list below for coverage beyond these initial checks.

## Native rover recovery

Build the recovery test version in an isolated checkout and deploy it to a separate KSA test instance.

```sh
dotnet build mods/pre-game/PreGame.slnx -c Release -p:DefineConstants=RECOVERY_TEST
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-native-recovery launch --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-native-recovery run rover-native-recovery
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-native-recovery run rover-native-recovery-fallback
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-native-recovery stop
```

The first scenario injects a NaN before the Moon Buggy's native readback and verifies the rover comes to rest with
all parts present. An unrelated Earth vessel continues its descent and both vehicles survive a save and reload.
The second scenario keeps injecting after the automatic retry to exercise the paused Recover prompt. The
`rover.recoveryTest` command is compiled only with `RECOVERY_TEST`.

On KSA `2026.12.7.6067` the single-fault scenario passed 41 checks with one native NaN in the log. The repeated-fault
scenario passed 31 checks with two native NaNs. The Recover action removed the test rover, after which the Earth
vessel resumed flight within the same session.

Use a fresh test instance per scenario for `rover-native-shared-recovery`, `rover-native-contact-impulse-guard`,
`rover-native-manifold-guard` and `rover-hud-reset-solver-off`. A bad shared-bubble readback paused the game for both a stock rocket and the Moon Buggy
in the 57-step test. The 28-step contact test injected an invalid batch index into the cached impulse read and verified
the buggy still drove 4 m. The paused solver-off HUD test passed 28 steps. `rover-hud-vehicle-reset` also runs on a
normal Release build. It adjusts both sliders, checks that reopening restores their defaults, and uses a real HUD
click to check the directional lift, settling, intact craft and resumed driving.
On the final Release build, the 5 m lunar drop settled below 0.2 m/s in both graphics profiles after about 6.2
simulation seconds. The test waits for that speed within a bounded settling period and verifies all wheels touch
with no native recovery. The cart obstacle, proving grounds slab and Hauler launch scenarios also passed.

`rover-native-handoff` rejected an injected nonfinite angular velocity, then drove the Moon Buggy over 4 m with all
18 parts intact and finite native motion. `rover-native-manifold-guard` passed 33 steps. The synthetic cases removed
six bad points across four manifolds and preserved the valid feature IDs. The live drive checked 346 more manifolds,
rejected none, and drove 5.585 m with zero fallbacks.

## Proving grounds stress drives

Build Release and the harness as above. From the repository root, set up the dedicated instance once. Each Python
invocation deploys the current stage, starts KSA with the `perf` profile and stops it after one scenario.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-rover-stress setup
python mods/pre-game/tests/game/proving-stress.py solo --cycles 8
python mods/pre-game/tests/game/proving-stress.py pair --cycles 4 --native-trace --contact-trace
python mods/pre-game/tests/game/proving-stress.py trio
python mods/pre-game/tests/game/proving-stress.py convoy --cycles 30 --native-trace --contact-trace
python mods/pre-game/tests/game/proving-stress.py contact --cycles 30 --native-trace --contact-trace
python mods/pre-game/tests/game/proving-stress.py parked --cycles 2 --push 0.32 --native-trace --contact-trace
```

Each rover launches from the editor at **Jazzy Rover Proving Grounds**. The script checks its spawn
and moves it to its test lane before launching the next. It keeps the eleven carts and leaves part damage enabled.
The drivers start together. Repeating a cycle keeps each rover where the previous cycle ended, so heading and
position can drift. The script measures travel and time moving together to catch a stalled drive.
For the three approach cases, `--push` sets Hauler's forward throttle. It defaults to 0.09.

| Case | Drive |
|---|---|
| `solo`, `restart`, `plank` | Hauler on the north straight's bumps, short starts and reversals on the same slope, or Plank on the straight |
| `pair`, `trio` | Moon Buggy crosses the inner spur's buried slab while Hauler drives the bumps. The third driver takes Dune Runner up the west climb. |
| `alternates`, `scout-slab` | Tank Crawler on the slab, Scout on the bumps and Surveyor on the hill. The second diagnostic puts Scout on the slab where its small wheels can stop against the rock. |
| `convoy` | All three drive forward and reverse side by side near the launch apron. |
| `contact` | Moon Buggy and Hauler approach an idle Dune Runner from opposite sides, brake and reverse. Thirty cycles command 255 game seconds. |
| `parked`, `pinched` | Wait for Dune Runner to go on rails. Hauler approaches while Moon Buggy either passes 5 m to one side or pushes from the opposite side. Check that the target wakes, resumes solving and moves at least 10 cm horizontally. |
| `impact` | Three faster, parallel passes through the boulder field and track markers. This destructive diagnostic reports part loss as a failure. |

The output under `.harness/out/proving-*/` includes the exact scenario, report, game and stdout logs, process status
and `summary.json`. The runner reports scenario success separately from a clean run with no guard rejections.
Use `--check` to validate a generated scenario offline, `--no-deploy` to repeat on a staged instance, or
`--no-collide` to isolate the complex's static colliders. The latter disables the slab check for this control.

For timing, leave both trace flags off and run one game at a time. The drive uncaps the bridge and records
wall-clock frame intervals. `allStepMicrosMean` uses every rover sensing and solve attempt during the drive.
`allSolveMicrosMean` excludes sensing. `sampledStepMicrosP95` and `sampledSubstepsMean` use the latest distinct
published step each frame. The global hook mean covers all bubbles, including parked and unrelated vehicles.
For a failure, inspect the first log error, `saved.native.tail` and `saved.contacts.tail` in the report. The latter
shows whether malformed contacts preceded the native solve. The first vehicle in a shared readback can be a bystander.

For `contact`, `parked`, `pinched` and `convoy` the runner also requires at least 0.1 s per cycle with **every driver moving
in the same bubble**. It bounds this time from below by adding the duration of simultaneous movement to the time
in one bubble, then subtracting the drive duration. When the bubble stays together, this measures the overlap exactly.

### Stress results on 2026-12-17

On KSA `2026.12.7.6067` the earlier build at `6e60aa4` with diagnostics paused on the contact drive after 17.42 s.
The last trace before Bepu solved had 296 invalid contact points across 74 pairs while body motion was still finite.
The shared convoy also paused after 36.30 s. On the updated Release build, the following drives ran with both
traces enabled. The eleven carts remained on rails with zero additional rover solves. No rover lost parts, fell
back to stock physics, entered native recovery or rejected a contact, cached impulse or handoff.

| Case | Cycles | Drive (s) | All moving (s) | Same bubble (s) | Driver distance (m) | Manifolds checked |
|---|---:|---:|---:|---:|---|---:|
| Hauler | 8 | 102.423 | 84.166 | — | 316.389 | 516 |
| Pair | 4 | 59.979 | 37.509 | 0 | 154.458, 160.487 | 58 |
| Trio | 1 | 16.121 | 8.644 | 0 | 38.335, 40.361, 41.746 | 15 |
| Convoy | 8 | 75.831 | 15.488 | 75.831 | 51.743, 49.346, 57.819 | 87 |
| Convoy, final Release | 30 | 282.656 | 57.630 | 282.656 | 194.015, 192.560, 216.696 | 345 |
| Contact | 30 | 255.808 | 98.338 | 255.808 | 52.763, 76.632 | 13,731 |
| Tank Crawler, Scout, Surveyor | 1 | 22.026 | 10.885 | 0 | 39.250, 28.273, 28.752 | 139 |
| Plank | 1 | 22.019 | 19.424 | — | 30.513 | 1 |
| Parked, Hauler at 0.32 throttle | 2 | 17.086 | 5.235 | 17.086 | 9.960, 6.164 | 716 |

With `parked --cycles 2 --push 0.32`, Dune Runner started on rails, woke for 925 solves and moved 0.192 m.
Hauler and Moon Buggy each completed 1,556 solves. The final Release repeat moved Dune Runner 0.209 m and checked
649 convex and 59 nonconvex manifolds. Both runs passed without a fallback or guard rejection.

Both low-throttle parking diagnostics missed the 0.1 m displacement check over two cycles at `--push 0.09`.
The opposing pushes in `pinched` woke Dune Runner for 723 solves and moved it 0.011 m. The one-sided push in
`parked` woke it for 618 solves and moved it 0.046 m. The guard checked 901 and 422 manifolds respectively
and rejected none.

For timing, one uncapped `trio` replay per build ran in isolation with native and contact traces off. Both runs
lasted about 16 s. The course sampled positions every 0.25 s before and 0.2 s after. Distances differed by less
than 0.1 m per rover. These single runs show comparable costs and cannot establish a speedup.

| Metric | Earlier | Updated |
|---|---:|---:|
| Frame interval, median / p95 (ms) | 11.57 / 15.01 | 11.64 / 15.37 |
| Mean rover hook (µs) | 144.74 | 142.29 |
| Hook calls / bytes allocated | 3,990 / 1,224 | 3,903 / 1,224 |
| Mean step, Moon Buggy / Hauler / Dune Runner (µs) | 149.85 / 156.65 / 107.28 | 149.43 / 159.64 / 111.64 |
| Sampled p95 step in the same order (µs) | 205.7 / 200.5 / 140.3 | 208.7 / 198.3 / 142.8 |

The headless suites passed all 248 checks, including 133 wheel physics tests. The six-wheel headless benchmark
measured 121.3 µs per step before the changes and 118.0 µs afterwards against the existing 60 µs goal.

## Validation on 2026-12-16

Main commit `eb5940a`, Windows, .NET SDK 10.0.404, pinned KSA `2026.12.7.6067` and StarMap `0.5.4`. The game
used the `low` harness profile in the dedicated `pre-game-codex` instance. The checked-in CLI and scenarios ran as written.
Twelve of the 14 selected in-game scenarios passed all required steps.

* `ManyMods.slnx` and `PreGame.slnx` built in Release with zero warnings and errors. On this Windows runner,
  `-m:1 --disable-build-servers` let the solution builds complete.
* Architecture passed 12/12, launch-complex core 41/41 and rover adapter 61/61. The payload and parts checks passed.
* Rover physics reported 123/125 passed and two deep-contact faults in this baseline. See the [subsequent contact verification](rovers/physics.md#contact-verification).
* The shared harness passed 603 checks. All 42 pre-game scenarios and 12 shot lists passed format validation.

| In-game scenarios | Result |
|---|---|
| `smoke`, `drive` | Passed startup and clock hold/release. Driving checked the key actions, HUD, cruise, braking and parking. |
| `parts`, `sample-wheel` | Passed loading the representative rover designs and driving on a wheel from the asset-only fixture. |
| `ridge` | Passed with a 22.53 m/s takeoff, 6.084 s airborne and zero faults or fallbacks. See [R6](rovers/known-issues.md#r6-the-ridge-jump-sometimes-takes-off-below-20-ms) for earlier runs. |
| `moon7` | The Scout stopped at a rock after 36.192 m (minimum 50 m). All six wheels drove with zero faults or fallbacks. The scenario stopped before the other six rovers. [R13](rovers/known-issues.md#r13-the-scout-stopped-at-a-rock-in-the-moon-distance-check) |
| `crew` | The Moon Buggy's centre of mass moved 5.37 cm on boarding against the 5 cm limit used at the time. [R4](rovers/known-issues.md#r4-the-parked-moon-buggy-can-move-more-than-5-cm-during-a-crew-change) |
| `complex-visit`, `complex-site`, `complex-proving` | Passed visits, pad placement and clutter zones. The flattened ground was within 3.39 cm of its target and the 40 proving-ground samples were within 2.63 cm of their reference heights. |
| `complex-carts`, `complex-switch` | Passed cart boarding, driving, return and save/load, and the complex's off/on cycle. |
| `complex-rollout` | Passed all 113 steps. The platform carried the rocket and a walking kitten along the 341.2 m rail, handled an obstruction and running engines, and kept rolling empty after the rocket was destroyed. |
| `complex-launch` | Passed the VAB editor and handoff checks, LC-1 launches with the platform at the VAB and while rolling, and liftoff from the pad to 1 km. |

## Rover physics follow-up

Release verification on Windows used KSA `2026.12.7.6067`, StarMap `0.5.4` and the isolated `pre-game-physics`
instance. The test guide above preserves the original baseline outcomes. The new soil and contact checks and their
results are in [rover physics](rovers/physics.md#contact-verification).

* The Release build, the 12 architecture, 41 complex-core and 61 rover-adapter checks, and the stage and part checks passed.
* The complete physics suite passed 127 of 128 on the first run. The tread benchmark was 2.514 µs against a 2.5 µs limit.
  Its rerun on the same build passed at 2.368 µs. Both previous contact checks passed with their waivers removed.

| In-game scenario | Result on the updated solver |
|---|---|
| `crew` | Crew weight, driving and boarding worked. One run recorded 5.92 cm of 3D wheel-hub travel after EVA. The refreshed build recorded 3.73 cm after EVA and 3.81 cm after boarding. The 5 cm limit remains. [R4](rovers/known-issues.md#r4-the-parked-moon-buggy-can-move-more-than-5-cm-during-a-crew-change) |
| `ridge` | Three runs passed with takeoff at 22.52–22.54 m/s, more than 6 s airborne each, and zero solver faults or fallbacks. |
| `surveyor-mars`, original lane | The five standing spots met the tilt limit. The driven course stopped at the compound boulder after 23.927 m, with zero solver faults or fallbacks. |
| `surveyor-mars`, 18°, 77° | Both runs passed the five standing spots and a separate powered drive with solid boulders. The exact checked-in rerun reached 50.038 m at 18.76° peak tilt with zero solver faults or fallbacks. |
| `moon7` | Six rovers drove 50.960–66.938 m on the original lanes. The Scout stopped at 44.616 m. A surveyed alternate lane passed a Scout-only run at 50.822 m, then stopped at 32.363 m in the full scenario. Both stops logged native Bepu invalid-state errors with zero rover solver faults or fallbacks. The original lane remains in the scenario. [R13](rovers/known-issues.md#r13-the-scout-stopped-at-a-rock-in-the-moon-distance-check) |
| `stand` | Six wheels touching, zero drift, and zero solver faults or fallbacks. The refreshed run missed the timing limit and the Moon load-spread and sinkage limits. [R14](rovers/known-issues.md#r14-the-in-game-stand-check-still-misses-load-sinkage-and-timing-limits) |

## Launch complex polish

The Windows Release verification used KSA `2026.12.7.6067`, StarMap `0.5.4` and the isolated `pre-game-complex-polish`
instance. All 128 rover physics checks, 61 rover adapter checks, 41 complex-core checks and 12 architecture checks passed.

| Scenario | Result |
|---|---|
| `drive`, `functions` | Measured 0.532 s and 0.530 s at zero in each direction. The actual gauge Brake click set zero and W resumed driving. |
| `complex-editor` | 133 required steps passed. Moving the low engine and changing the horizontal bounds left the VAB deck origin at assembly X −28 m. |
| `complex-platform-edit` | LC-1 deck at 8.000 m, the edited underside at 8.020 m, and the craft reached 33.6 m radar altitude under thrust with its 25 parts intact. |
| `complex-admin-lights`, `complex-admin-polish` | All 37 moving-camera steps passed. Four daylight and seven night views showed stable stair and couch surfaces, softer pools and subdued gallery reflections. |
| `complex-cart-obstacles` | All 100 steps passed with the tuned cart physics. Hunter crossed both rail beds. Polaris reached the grand staircase's upper landing. Neither course used a solver fallback. |
| `complex-carts`, `complex-rollout` | All 103 fleet steps and 113 rollout steps passed. The cart reached Z 8.347 m up the pad ramp, peaked at 7.8° tilt in a full-speed turn, and the 11 carts passed save/load, 1000x and return. The revised rail colliders also allowed the loaded platform to complete its 341.204 m rollout. |
| `quick-vessel-switch` | All 116 steps passed. Added an EVA kitten and two carts using the actual dropdown and keyboard filter. Both brackets wrapped and skipped unchecked vessels. A destroyed cart disappeared, an empty enabled selection held focus, and disabling matched stock cycling. The StarMap menu entry was clicked separately. |

## Launch complex asset pass

The Release stage passed the payload and part checks. Architecture passed 12/12, complex core 41/41 and the rover adapter 61/61.
The Blender checks passed the mesh, collider, walk and craft-clearance tests. The 82 scene collider placements, collision GLBs and
collider XML definitions match the baseline. All linked textures resolved in the twelve saved Blender models.

With KSA `2026.12.7.6067` and StarMap `0.5.4`, `complex-asset-perf` captured all eleven matched daylight views and the GPU pass
timings. Eight additional matched night views covered glass, screens and interior fittings. Run the same shot list on the baseline
commit `efbcd02` and the optimized build on the same GPU. Start each sweep from a fresh launch.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-complex-assets launch --profile perf --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-complex-assets shots complex-asset-perf --sheet
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-complex-assets stop
```

The [integration guide](complex/integration.md#drawing) records the camera sweep results and the [art guide](complex/art.md)
records the geometry and texture budgets.

| In-game scenario | Result |
|---|---|
| `complex-site`, `complex-visit` | All 59 site and 64 visit steps passed. Terrain and clutter checks passed, and the visiting kitten stood on the expected floors. |
| `complex-cart-obstacles` | All 100 steps passed. Hunter crossed both rail beds. Polaris reached the upper landing of the grand staircase, 14 m above the start. Both drives had zero solver fallbacks. |
| `complex-walk` | All 44 steps passed before and after the asset pass. Real input crossed the route joints in the buildings and on the way to the pad. |

## Plaza parking and the McDEANS stand

On KSA `2026.12.7.6067`, the `plaza-bay-order` picture shows Hunter, Polaris and Banjo starting from the parking sign.
A test save edited to carry the eight legacy body assignments loaded with all eleven carts in the expected liveries,
with their IDs, positions and the seated driver preserved. `complex-cart-obstacles` passed all 103 steps, including
the three bay positions and both obstacle drives with zero solver fallbacks. The six `complex-mcdeans` pictures cover
the placement, all six tins, and the sign in daylight and at night. `complex-visit` passed all 64 steps with the stand installed.

## Rover controls and HUD

On KSA `2026.12.7.6067`, `drive` passed all 219 steps. Holding A through mouse-down on the HUD brake and pressing W
while ImGui owned the keyboard produced full left steering and a 1.366 m/s command. Releasing both under Shift
cleared the held keys. The brake click set zero, and W and D immediately selected 1.70 m/s and full right steering.
With the force column, the driving HUD measured 397 × 151 pixels. It sat beside the navball at 1920 × 1080 and
above it at 1280 × 720.
`rover-hud-vehicle-reset` passed all 73 steps, including a directional drop with both sliders adjusted, and drove the
buggy after it settled. `rover-hud-reset-solver-off` passed all 33 steps, including **Same** while paused.
`functions` passed all 261 steps, including the neutral dwell in both directions, dragging the HUD, switching power,
and continuing to drive after part loss.

`rover-telemetry` clicks **TELEM** on a Moon Buggy on Earth, verifies measured wheel torque, tread speed, load and
forward force, and checks both lamps stay off on a normal drive. It then checks that closing telemetry leaves the main
force readout available and that the Hauler opens with six wheel cards and a taller layout. It drags the telemetry
window by its dotted handle and closes it through the driving HUD. A paused drop captures red wheel markers and labels
in the regular view and the expanded SETTINGS panel. The scenario also checks that hovering a wheel in the diagram,
its torque card or its settings links the same wheel, on both four- and six-wheel vehicles.

`rover-wheel-controls` turns steering off in KSA's wheel menu, re-enables it from SETTINGS, and reads it back through
the paired motor menu. It also exercises shared drive modes and torque caps. The two scenarios capture all three
drive-mode background colors with grounded and airborne numerals. `rover-telemetry` also toggles a wheel in the
second row of the six-wheel SETTINGS view and captures the diagram with steering arcs and the contact count below.
`rover-wheel-editor` clicks the editor part controls, uses undo and redo, and spawns a copy of the saved design.
`rover-wheel-configurations` drives front, rear and all-wheel steering, measures mixed drive, coast, lock and capped
torque on four- and six-wheel rovers, and reloads the wheel settings from a save. `rover-hud-scale` drags both HUD
resize grips and checks that the controls still work at the changed scales.
`rover-hud-drive-mode` clicks the HUD's mode button in both directions, captures Sticky and Car with the driving HUD,
checks it at an enlarged scale and changes the same mode in the Rover window. The 84-step KSA run passed with the
same 397 × 151 pixel default HUD as before, and the button worked at 128.8% scale.
`rover-car-controls` uses the in-game Sticky/Car selector, holds and releases W and S, steers while coasting, stops
with the brake, and reloads the throttle setting and individual wheel modes.
`rover-hotkeys` opens the guide from the driving HUD, takes a screenshot, drives with it open, checks the shortcut
to the Rover settings window, and closes the guide through its own button and the HUD toggle.
`rover-crab-assist` holds the left and right claw buttons, verifies alignment and creep, and measures forward and
sideways motion. It checks that W cannot change the command during the hold and that release or a hidden HUD ends
the maneuver. It tries a disabled steering actuator, a Freespin wheel, and a Locked wheel, and checks the displayed
reasons for unavailable steering and locked wheels.
On KSA `2026.12.7.6067`, it passed 109 steps on the four-wheel MoonBuggy and six-wheel Hauler. It verified that
re-enabling steering during the same hold does not restart a cancelled maneuver.

`rover-cameras` starts with the four shared secondary camera slots free. It opens the camera picker and both columns of the
picker with the pointer, fills the pool and checks the fixed-size error line. It drives the MoonBuggy with two
cameras open, drags the image, closes and reopens the feed, then drags the resize grip and title bar. A test owner
reclaims one viewport and keeps it when hiding the HUD closes the rover's other camera. At 960×540 the Scout
has six wheel and two rocker-bogie toggles. Reset and switching vehicles must return all slots. The scenario
restores the original window size. Inspect the wheel and spring in `wheel-and-suspension-in-motion` and the
three-wheel linkage in `scout-rocker`. Headless `InspectionTests` check the seven designs and rotated core frames.
The footer test clicks both chevrons and verifies that cycling preserves the window size, position and viewport slot.
The Release run on KSA `2026.12.7.6067` passed 204 steps at 1920×1080 and 960×540. The four occupied slots
survived a fifth request, the popup stayed 391×220, and a drag changed only one camera's yaw and pitch.

Release verification on KSA `2026.12.7.6067` passed all six scenarios covering the wheel menus, editor, mixed
configurations, HUD resizing, Car controls and telemetry. The stock drive, motor settings and HUD reset scenarios
also passed. A fresh `proving-fleet` run drove the three rovers together with all eleven carts present.

## Direct rover launch

`ready-made-launch-names` launches all six renamed designs from the stock save list with the suggested name.
It checks the chosen design and the launched vessel ID for each.

On KSA `2026.12.7.6067`, `complex-site` passed all 60 steps with the new landmark. `complex-proving-launch` passed
all 48 steps in an instance whose stock vehicle-save directory started empty. Dune Runner loaded from the mod,
landed on all four wheels at the proving grounds, and drove away with zero solver fallbacks. The VAB rocket stayed
on the crawler. KSA's refreshed stock save list picked up the design after its folder was copied to the instance's
`Vehicles/` folder.

After the landmark was renamed to **Jazzy Rover Proving Grounds**, the `perf` Release run passed all 60
`complex-site` steps and 61 `complex-proving-launch` steps. The rover landed at site coordinates
(-258.001, -286.006) with a lower bound 0.066 m above the ground. Starting KSA with the former site key
in the isolated instance's new-game settings also placed the stock Rocket at (-258, -286).

## Per-cascade shadow culling

Launch in the `perf` profile and run `shots complex-shadow-cascades --sheet`. The shot list alternates between the site-wide
and per-cascade modes at the same eleven camera views. It captures each pair with KSA paused and records two windows of 180
native GPU times and two windows of 220 uncapped frame times per mode. `drawing.shadows` records the tested and skipped batches and
instances across cascades, and the filter's CPU time. The run restores per-cascade culling and releases the camera and clock.
The [integration guide](complex/integration.md#drawing) records the timing and screenshot comparison on KSA `2026.12.7.6067`.

With per-cascade culling enabled, `complex-rollout`, `complex-editor` and `complex-dish` passed all 113, 133 and 114 required steps.
The editor's optional cleanup call found the editor already closed. The Release build, 114 headless architecture, complex-core and
rover-adapter checks, and the staged payload check also passed.

## Launch complex hotspot survey

Run each shot list from a fresh launch in the same `perf` instance and on the same GPU. Keep the game interface
enabled so [Render Diagnostics](complex/render-diagnostics.md) can sample. KSA saves the scene pictures without the
HUD. Both builds need the `complex.renderDiagnostics` details option. To reproduce the original baseline on
`de94a5d`, bring over only the updated `complex/game/AgentCommands.RenderDiagnostics.cs` and the shot lists and
report script from this change. After building and staging the baseline, run the following from the repository root.
Repeat with the candidate and change the output folder from `hotspots-before` to `hotspots-after`.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-art-opt launch --profile perf --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-art-opt shots complex-hotspots --out .harness/out/hotspots-before --sheet
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game-art-opt stop
python mods/pre-game/tests/game/complex-hotspots.py .harness/out/hotspots-before
```

Compare the two captures with
`python mods/pre-game/tests/game/complex-hotspots.py .harness/out/hotspots-before .harness/out/hotspots-after --images`.
The optional image comparison uses FFmpeg to calculate structural similarity (SSIM) for each pair. Inspect the actual
pictures for missing shadows, broken silhouettes and lost detail. The script checks the profiler windows, missing
objects and per-zone and per-model triangle sums. It ranks the highest average submission counts and orders the
cameras by baseline GPU time. Each camera contributes equally. Wall and GPU figures use the mean of two window
medians per camera. P95 figures average the two window P95 values. Blended time comes from the HUD's shorter
sample and includes stock decals and water.

Use `complex-hotspot-closeups` with the same procedure for lower sun and near views. For a single-build comparison
run `shots complex-hotspot-layers --sheet --out .harness/out/hotspots-cost`, then
`python mods/pre-game/tests/game/complex-hotspots.py .harness/out/hotspots-cost --images`.
Compare `no-ray` between `reference` and `restored` with per-cascade
culling still on. Check equal camera triangle totals and compare screenshots for unwanted shadow loss. Compare
`no-shadows`, `no-lights` and `no-site` to the full draws. In `no-site` the renderer is skipped, so use
`drawing.frames` after the counter reset to verify zero site draws. The terrain, site decal and KSA rendering stay
active. Removing buildings can expose more background, so this comparison only estimates the net frame cost.

### Matched art variants

The 2026-12-17 baseline used `de94a5d` with the diagnostics export. Both measured variants used the same
renderer. The first used integrated chair glides, simplified shrubs and a segmented fence with smooth normals.
The second restored the separate glides, the shrub core and the fence's hard edges. The combined version uses
the first variant's chairs and shrubs with the second variant's fence normals. The two complete sweeps below
measure the individual variants.

| Mean over 35 day and six night cameras | Baseline | First variant | Second variant |
|---|---:|---:|---:|
| Camera triangles | 378,102 | 356,598 | 357,745 |
| Offscreen triangles | 301,604 | 43,806 | 43,806 |
| Cascaded shadow triangles | 640,824 | 493,619 | 497,178 |
| Static model batches | 1,154 | 666 | 666 |
| Referenced image allocations, MiB | 344.09 | 235.09 | 235.09 |
| Uncapped frame, ms | 3.7701 | 3.6987 | 3.6963 |
| GPU frame, ms | 3.7627 | 3.6959 | 3.6961 |
| GPU frame P95, ms | 4.1376 | 4.0606 | 4.0609 |
| Static opaque, ms | 0.3297 | 0.3098 | 0.3101 |
| Cascaded shadows, ms | 0.1424 | 0.1317 | 0.1318 |

The VAB work deck submitted 694,925 camera triangles at baseline. Both variants removed over 115,000 of
those triangles. The camera beside the control chairs produced 1,084,394 shadow triangles at baseline and
fewer than 666,000 in either variant. The 20 additional views at 16.2 h averaged 4.1724 ms of GPU time at
baseline, 4.1270 ms in the first variant and 4.1431 ms in the second. Images at low sun showed different cloud
cover even at equal solar hours, so use the noon comparisons for fine differences in foliage, chair feet and
fence highlights.

The combined build passed an 11-view midday check. Five views had matched timing data at baseline
(`day-plaza`, `day-atrium`, `day-mission-control`, `work-deck` and `dish`). Their mean GPU time went from
3.8403 to 3.7760 ms, camera triangles from 528,606 to 493,142 and shadow triangles from 769,493 to 603,053.
The six other cameras used the close-up list's shrubs, palms, chairs, two fence views and near boulder field
at solar hour 12.5. The fence retained its hard highlights and shadow. The shrub core and integrated chair
feet were discernible up close. No profiler samples were dropped and no static objects were missing.

### Whole-complex export audit

The [export audit](complex/art.md#whole-complex-export-audit) compared `f0c9056` with the internal cap, boulder
index and texture changes in the 1920×1080 `perf` profile. Both ran `complex-hotspots` and `complex-hotspot-closeups`
on KSA `2026.12.7.6067`, StarMap `0.5.4`.

| Mean per camera | 41 site views before | After | 20 close-ups before | After |
|---|---:|---:|---:|---:|
| Camera triangles | 349,252 | 348,062 | 255,346 | 253,744 |
| Cascaded shadow triangles | 494,195 | 493,473 | 496,945 | 495,081 |
| Static model batches | 667.88 | 667.88 | 575.50 | 575.50 |
| Referenced image allocations, MiB | 235.09 | 229.97 | 198.54 | 193.58 |
| GPU frame, ms | 3.484 | 3.413 | 3.434 | 3.390 |

The 23 cameras referencing all four changed maps saved 6.67 MiB of measured image allocations. The timings show
the result of one matched sweep for each build. Median screenshot SSIM was 0.999453 for the site views and
0.999482 for the late close-ups. Inspect the silhouettes and shadows at the rail platform, pad and proving
grounds and the finishes around the centrifuge and cranes. Separate matched close views covered the tire walls,
start line and slalom post. No new missing meshes or visible seams appeared. The site passed the full Blender mesh,
collider, eight walking route and rocket clearance checks, and `complex-visit` passed 72 of 72 steps.

### What the held views showed

The 2026-12-17 test on KSA `2026.12.7.6067`, StarMap `0.5.4`, used the 1920×1080 `perf` profile. The five camera
positions were Mission Control, reception, VAB work deck, VAB floor and Parkes. This measurement used the first
optimized art build, before the subsequent visual corrections. Camera submissions stayed at 443,246 triangles
on average with the offscreen ray test enabled and disabled. The test reduced mean offscreen triangles from
246,062 to 32,439 and cascaded shadow triangles from 755,622 to 613,111. Mean GPU time fell from 3.8651 to
3.8257 ms using the average of the two surrounding full draws. Four views scored 1.000000 SSIM to six decimals.
The VAB work deck scored 0.999886, comparable to the unchanged-camera repeat at 0.999867. Differences above
eight RGB levels on that deck were confined to the horizon.

The final full draws in that test averaged 3.8255 ms GPU time. The corresponding means were 3.6772 ms with
site shadows off, 3.7352 ms with site lights off and 3.3645 ms with site drawing off. These measurements
overlap. The biggest net difference was at Mission Control, 3.983 to 3.353 ms with the site hidden. The
0.461 ms average difference includes shading, geometry and lighting. Only part of it is available to mesh work.
The site submission loop averaged 0.1467 ms of CPU time without the offscreen ray test and 0.1260 ms with it,
using the surrounding reference windows. This excludes diagnostic collection frames and does not measure the
entire game thread.

## Launch Complex HUD and viewpoint cameras

Run `complex-hud` and `complex-cameras` in separate fresh `perf` launches. The first uses pointer clicks and
drags for the launcher, map resize, named kitten spawn and control, grouped teleport with the same EVA identity,
platform rollout and return, VAB build directions, and rover, cart and spacecraft switching. It checks visibility
filters, the occupied platform and the advisory to roll clear of the Shed. The screenshots `map-standard` and
`map-large` hold the same scene. In the earlier 1920×1080 run,
the map grew from 342×250 to 538×393 px and the Spawn Kitten button measured 168×29 px in both. The test
also checks the camera follows the rover or cart selected and clears a recovered rover's marker.

The camera scenario opens four live windows with the picker, checks the shared limit, drags and resizes a view,
and cycles through all eight presets in the same slot. It tests closing and reclaiming a window while preserving
main control. The final image shows Mission Control and Parkes at night with independent light histories.

`shared-camera-layout` opens site and rover feeds together, checks the common free-slot count and avoids overlapping
default windows. It moves a feed manually, arranges all owned feeds, resets their default sizes, and verifies that the
camera slot ownership and main controlled vessel remain intact.

## Player interface review (2026-12-18)

The interface review used an isolated `pre-game-ux-review` instance with KSA 2026.12.7.6067 and StarMap 0.5.4.
The Release build passed without warnings. The headless suites passed 16 architecture, 53 complex core, 73 rover
adapter and 143 physics checks (zero known physics faults). Staged payload and part checks also passed.

The following successful live runs cover the new workflows and existing behavior. Each group lists the scenario and
number of passed steps; every listed run had zero failures and zero skipped steps. Captures and reports are under
`.harness/out/` and the scenarios are repeatable in the harness.

| Workflow | Successful game scenarios |
|---|---|
| Map and vessel switching | `complex-hud` 351, `quick-vessel-switch` 229, `complex-hud-quick-switch` 121 |
| Build and launch | `complex-build-workflow` 229, `complex-build-compact` 84, `complex-launch-outside-vab` 59 |
| Kittens and navigation | `complex-kitten-hud` 151, `complex-visit` 72 |
| Rover instruments and controls | `rover-hotkeys` 45, `rover-telemetry` 126, `rover-crab-assist` 111, `rover-wheel-controls` 91, `rover-hud-vehicle-reset` 73, `rover-hud-scale` 85, `rover-hud-drive-mode` 84 |
| Camera layout and ownership | `rover-cameras` 214, `shared-camera-layout` 107, `complex-cameras` 216 |
| Site actions | `complex-hud-dish` 119, `complex-site-feedback` 86, `complex-carts` 103 |
| Layout and restart | `complex-hud-placement` 98, `complex-hud-placement-restart` 55 |
| Startup | `smoke` 43 |

The fleet return regression exposed a parked cart that broke apart when every cart was teleported immediately. The fix
preserves native input ordering, leaves aligned parked carts alone and confirms returned-cart identities and arrival.
The final feedback scenario found 11 intact carts, one moved, one recreated, eight already parked, one in use and zero
failures. The original cart scenario also passed. The build chooser fixes keep its footer reachable at 540p and 720p.
The placement/restart scenario confirmed the actual saved positions and map scale across a full process restart and the
reset action. Its fixture closes the stock Rocket Physics inspector by visiting a kitten and turning debug views off.
The themed build popup uses the existing HUD's amber primary control and neutral secondary controls, including the
checkbox, selected rows and scrollbar. `complex-build-workflow` and `complex-build-compact` capture the rover and rocket
chooser at standard and compact sizes.

## Wheel and HUD performance review

At the end of the matched five-rover `perf` runs on KSA v2026.12.7.6067, the mean of the five solver times fell
from 87.08 to 81.00 µs. Managed allocations attributed to the main-thread rover frame fell from 111,136 to 72,480
bytes over the 600-frame window. The worker hooks allocated zero bytes during both windows. Mean full-frame
time was 2.203 and 2.212 ms. See the [wheel solver review](rovers/physics.md) for the isolated construction,
operation-count and bit-for-bit replay checks.

For HUD timings, a local Harmony probe sampled elapsed draw time and managed bytes allocated on the draw thread.
The game was paused after a six-wheel Hauler settled at the proving grounds. Each window was warmed for 100 frames
and sampled for about 300. The expanded map drew the Hauler and 11 golf carts with one marker center differing
by 0.001 px between runs, consistent with the tiny difference in the Hauler's settled position.

| Draw scope | Mean B/frame before → after | Median µs before → after |
|---|---:|---:|
| Driving HUD while parked | 139.1 → 0 | 34.2 → 29.6 |
| Driving HUD with TELEM and LIMITS open while moving | 193.7 → 21.0 | 62.3 → 59.3 |
| TELEM with LIMITS while moving (included in the row above) | 21.0 → 21.0 | 35.3 → 34.5 |
| Site Controls | 8,896 → 1,752 | 82.1 → 76.1 |
| Dish panel | 456 → 368 | 32.7 → 33.4 |

When parked, TELEM and LIMITS allocated zero in both builds. During the live drive the revised HUD's 95th-percentile
allocation was zero and the remaining samples came from the nested telemetry draw. Site Controls and Dish still
use shared console controls that format slider text and create button IDs.

The expanded map averaged 80.87 and 80.91 µs across the first three samples, with zero managed allocation in both
builds. The isolated marker search took 42–47% less CPU time on the recorded 12-marker layout.

Use a dedicated Harmony prefix per nested draw when measuring allocation. In the original instrumented HUD pair,
`MethodBase __originalMethod` in the TELEM prefix added 96 B per call to the enclosing driving HUD. An isolated
reproduction on .NET 10.0.14 with Harmony 2.4.2 attributed all 96 bytes to that prefix parameter. The probe
is local to the test and is excluded from the Release distribution.

Fourteen scenarios passed 1,691 steps with the Release build. This covers the three-rover proving-ground drive,
four- and six-wheel settings, cart rails and stairs, telemetry and scaling, reset, crab assist, hotkeys, both camera
pickers and the Launch Complex map and Dish controls. The optional `editor.exit` preflight in `perf` found the
editor already closed in both versions.

## Stair and bench texture alignment

Run `shots complex-uv --sheet` on a fresh `perf` launch. The list pauses at solar hour 12.5 and takes matched
views from the top, middle and bottom of the Mission Control grand staircase, then the south VAB stair and
two oak seating areas. The boards should follow the tread nosings and bench edges. The grating should sit
square to the VAB steps. All six matched views passed visual review on KSA v2026.12.7.6067. A comparison of
747 meshes across the three exports found nine UV edits. Triangle positions, normals, colliders and culling
groups matched, with 24 additional split vertices at the capsule seat seams. The full art check passed.

## Mission Control observation bay

Run `shots complex-mission-dome --sheet --out .harness/out/dome-before` after a fresh `perf` launch with an
empty platform. Repeat after the redesign in `dome-after` and compare with
`python mods/pre-game/tests/game/complex-hotspots.py .harness/out/dome-before .harness/out/dome-after`.
The [hotspot survey](#launch-complex-hotspot-survey) explains the frame samples. The shot list parks a stock Rocket
on LC-1, pauses at solar hour 12.5 and takes 13 views. Check the three viewing-tier positions, front deck and
flight director's console for a clear pad and tower. Use `rocket-detail` to check for a seam across the vehicle.
Check the exterior, Science Center, Astronaut Hall and VAB views for gaps and abrupt changes in panel size.
The list releases the camera, removes the test rocket and returns the empty platform to the VAB.

The [Blender check](complex/art.md#judging) uses the five deck positions at 1 m eye height. It casts rays to
one-metre grids across the 26 × 112 m launch envelope and the 10 × 84 m service tower. The first 100 m of each
ray cover the dome and room without counting equipment at the pad itself. A ray must cross glass and miss opaque
objects and NetGlass texels with alpha at least 0.5. The wider 124-position survey separately checks pad and
rocket sightlines from every console and theatre seat and reports obstructions on the side gallery and VAB routes.

The original bay blocked 5,837 of 19,930 sampled rays. The steel ribs accounted for 4,227, the pendant
supports for 172 and painted bars for another 1,438. All 19,930 crossed clear glass after the redesign.
In the wider survey the seven blocked pad or rocket views from the console and theatre rows cleared. The
remaining 33 obstructions were unchanged, with 12 from the side gallery toward LC-1 and 21 toward the VAB.
The [glazing measurements](complex/art.md#dome-glazing) cover all four buildings. The Admin and Shells
collision meshes matched the originals byte for byte, and all 83 scene collider groups were identical.

On KSA `2026.12.7.6067` with StarMap `0.5.4`, `complex-visit` passed all 72 steps. The visitor stood at
14.60 m on the upper deck. The 1920 × 1080 views showed the full stock Rocket and the service tower
between the two screen banks. Mean camera submissions over 13 views fell from 386,550 to 375,251
triangles with unchanged texture memory.

## Render Diagnostics and vessel labels

`complex-render-diagnostics` passed 73 KSA steps. The run verified GPU timing and live geometry in Mission Control, matching
shadow totals and detailed rows by zone and model, a real click on Capture, reversible layer suppression, orbit and free-flight capture, and a
short EVA walk with the HUD open. Closing the HUD released the profiler. `quick-vessel-switch` passed 129 steps with real clicks
on an unchecked vessel name while bracket filtering was on and while it was off.

# Bridge commands

| Command | What it does |
|---|---|
| `pregame.state` | Startup, each system's state and problem (`systems.<id>`, `problems.<id>`), whether `IClockPace` is offered, and the clock: the pace patch, the pace held and why, the last step limit, the chosen speed and the measured pace (game seconds per real second over the last half second; measured only once a `pregame.*` command has been called, so null in the first reply) |
| `complex.gpu` | Native Vulkan timestamp samples from KSA's GPU profiler. `active` controls sampling, and `frames` selects how many completed frames to summarize. Returns the full GPU frame, static opaque color pass, cascaded shadows, and dropped sample counts. |
| `complex.renderDiagnostics` | Opens the diagnostics window or HUD, snapshots live timings and geometry, and drives held-view render comparisons for the harness. Set `details` true to return the full `details.Zones` and `details.Models` rows, with camera, offscreen and shadow loads and batch counts. |
| `pregame.clock` | Holds the clock at `pace` as a system would; without `pace` lets it go |
| `pregame.quickSwitch` | Quick Vessel Switch state, listed vessels, checked count, paused state, current bindings and UI control positions. `surface: hud` or `surface: window` selects the traced controls. `open` shows or hides the standalone window. `key` sends `left` or `right` bracket to KSA's native key handler. |
| `complex.state` | The launch complex: running, rail length, the scene (counts, or why there is none), the site on the loaded world (latitude, longitude, height of the paths over the mean radius) or why there is none, the platform and the contract's status |
| `complex.survey` | Earth's ground for the complex. `latitude`, `longitude` (the pad), `radius` (350), `step` (25), `seaSearch` (6000): the flat disc around the layout's `flatten.centre` from the pad (range, slope, plane residuals), the decal's disc, the sea, biomes, the nearest stock pads and the site rule. `south`, `north`, `west`, `east`, `spacing` (500), `step` (50), `top` (10): every candidate pad in an area from one height grid, best first (Cape Canaveral at 25 m and 100 m spacing: 1.6 M samples, 3 s) |
| `complex.zones` | Ground clutter exclusion zones on Earth: the fill installed and following the camera, uploads so far, the pads competing, the six chosen (pad, radius) and what every ecotype's clutter data holds (null with clutter off). `rival` `first` or `last` patches a stand-in for another mod's fill (KSA-AndoyaSpaceport's kind) before or after ours for that one read. `ok` sums it up |
| `complex.ground` | The flattened ground in the site frame: terrain z every `step` (5) metres over the decal's flat core against `terrainZ` (the proving grounds' hill decal left out: `provingSkipped`), the worst point, and how far the layout and scene reach from `flatten.centre` against the flat core |
| `complex.options` | The launch complex's drawing switches include `draw`, `shader`, `shadows`, `lights` and `cascadeCulling`. With cascade culling on, `rayCulling` controls the offscreen caster test independently. `resetCounters` restarts site-renderer timing and allocation totals. The reply includes scene submission, shadow culling and failure counters, also available under `complex.state` `drawing`. |
| `complex.sun` | Local solar time at the site (12: sun on the meridian) and the sun's height there; `hours` runs the clock to that solar time, fast and slowing as it nears, then puts the speed back; `running` false when there (a shot list settles on it). `warp` (3000) the fastest speed used |
| `complex.camera` | Holds the main camera at `pos` [x, y, z] in the site frame looking at `at`, or at scene place `place` at eye height along its yaw; `fov` in degrees; `release` true gives the camera back. For fixed views that follow the layout |
| `complex.visit` | Sends the visiting kitten to a scene place (`place`) or, for tests, to `at` [x, y, zFloor] facing `yaw` degrees: the controlled or last visiting EVA kitten at the site is moved; only when there is none a free roster kitten comes out. Returns the result line, the visitor and the roster |
| `complex.where` | A vehicle (default the controlled one) in site metres: `pos`, `feet` (z minus the standing kitten's 0.404 m), `spawnBottom` (craft spawn bounds above the site origin), speed, situation, each body axis dotted with up (`axesUp`; a standing kitten has z near -1), locomotion `mode`, tilt, every EVA kitten |
| `complex.walk` | `onPlatform`: waypoints in the platform's axes, riding with it. Walks the controlled kitten through `route` [[x, y, zFloor], ...] by real input (forward key, camera behind it looking at the next waypoint), `sprint`; without `route` the state: `running`, `outcome` (`arrived`, `stuck at ...`, `fell under the floor ...`), each waypoint reached, the deepest dip under the floor hints, a trace with `trace` |
| `complex.ray` | A ray straight down from `x`, `y`, `z` (`length` 40) through the simulations of the site's body: every hit with its distance, ours (`h` the static, `child` the collider), the game's ground or a body. Only what is in a simulation now, so near a body |
| `complex.platform` | The platform's state: `at` (vab, pad, between), `state`, `distance`, `speed`, `target`, `craft`, `onDeck`, `held`, `craftSituation`, `craftOffset` [along, across, up, tilt, turn] (metres and degrees off where it was taken on), `offRails`, `riders`, `drawnDistance`, `collidersAt`, `message`, `failures`, `problem`. `at` `vab` or `pad` puts it there at once (a jump: refused while something is on it) |
| `complex.roll` | `to` `pad`, `vab` or `stop`: as the window's buttons; `ok`, `message`, `obstacle` |
| `complex.editor` | `open` (the controlled kitten opens the vehicle editor), `location` (initial entry from the game's launch list, defaults to the VAB), `launch` (the editor's launch through `LaunchCheck.Run`), `confirm` (confirms open confirmation popups), `switch` (control to the craft launched last). Returns `open`, `location`, `opener`, `controlled`, `launched`, `lastLaunch` |
| `complex.menu` | Without parameters: `open` menu, `hint`, `hintId`, `lastPick`, `blockedAt`. `locate` an interactable's screen point (`screen` [x, y], for `ui.pointer`), `open` or `close` a menu; `pick` an id: what a right click at its centre picks now (`picked`: the id, "nothing" or "hidden by a wall") |
| `complex.vab` | The editor in the VAB: `room`, `everywhere`, `horizontal` set the options, `spawn` a part id as the parts list does, `distance` the orbit camera's metres. Returns `active`, `problem`, `anchor`/`deck`, camera clamps and `cameraInside`, `horizontal`/`turned`, each part's asmb +X axis (`parts`, `held`), `bounds`, and `endZ`/`endX` screen points for `ui.pointer` |
| `complex.heights` | `points` [[name, x, y, h], ...]: the game's height above the flat ground (`SiteFrame.TerrainHeight`) against `h`; `maxError`, `worst`, `rms`, each row |
| `complex.saved` | The saved section as it would be written now (`state`), what the last save or load did (`last`), hooks `installed`/`problem`, other mods' scene files (`extensions`, `added`, `skipped`) |
| `complex.carts` | The golf carts: per cart `id`, `colour`, `placed`, `home`, `vehicle`, `pos`, `offBay`, `speed`, `seated`, `controlled`, `charge`, `axesUp`, `tiltDeg`, `situation`, actual root body and seat geometry; counts `vehicles`, `placed`, `stoodUp`, `switchedOn`, `charged`, `held`, `doublesRemoved`. `do`: `return`, `board`/`leave` (`cart`), `move` (`cart`, `at`, `yaw` degrees, a test jump), `reset` (removes them all and forgets they were made) |
| `complex.dish` | Aim with `altitude` and `azimuth` in degrees. Accepts `stow`, `track`, and `lights`. Returns current and target angles, motion, tracking, and the count of dish lights submitted. |
| `complex.physics` | Collision: installed, colliders, missing objects, simulations and statics now, counts (`syncs`, `added`, `removed`, `failures`, kitten-on-vehicle contacts); `collide`, `kittensOnVehicles` switch those; `measure` times the contact passes per frame from now on; `debug` lists each simulation's bodies and statics |
| `complex.window` | Opens or closes Site Controls (`open`) |
| `complex.hud` | Invokes the launcher's Mods menu toggle or reads the launcher, scale and real ImGui control centres for pointer tests |
| `complex.cameras` | Reports the site's secondary views, their shared capacity, ownership, render state and window controls |
| `complex.walk.joints` | `hops` [[[x, y, z], ...], ...] starts the joint walk inside the game (kittens made and moved at the simulation's safe point); without: `running`, `done`, `hopsDone`, `hops`, `seconds`, `worstDip`, `failed`, `failures` [[hop, x, y, z, what], ...]; `stop` ends it |
| `rover.state` | (`id`: only that vehicle's rover) The rovers system (with `drive`: power switch, set speed, keys, parking, clock pace, motor watts and charge, posing counts, HUD size and place): ready, faults, the physics hook's calls and time (`hook.meanMicros` per call, `reset` zeroes it), and per rover its parts (`parts: true` lists them as written down for the rig, with wheel hubs), near ground or not, microseconds per step for ground and for obstacles, obstacle counts by shape kind |
| `rover.probe` | Runs one rover's ground and obstacle search now (also for a rover standing on rails): patch heights (`heights: true`), `compare` (heights between grid points against the terrain function, grid points and cell centres against the game's contact ground by a ray), obstacles with kind, source, distance, size and clutter id, `sources.padColliders` (must be 1 on a pad), and the game's own nearest clutter with the obstacle each matched (`clutter.matched`). `spacing` sets the grid for every rover; `reach` looks further out for this probe only; `markers: true` draws the sampled heights cyan and the contact ground red |
| `rover.findBoulder` | The boulders the game loaded around a vehicle, nearest first, and a spot beside the nearest of at least `minSize` (for `vehicle.land`) |
| `rover.place` | (`speed`: set down already rolling along its heading at that many m/s, for hits faster than the motors drive; `besideBoulder` instead of latitude and longitude: beside the nearest boulder as `rover.findBoulder` picks it; `onWheel`: sideways so the right-hand wheels run over that spot's line) Sets a rover down on its wheels at a latitude and longitude (default: where it is) with a `heading`, its lowest wheel `clearance` (0.05 m) above the highest ground or pad under any wheel, moving with the ground. `vehicle.land` stands every craft on its nose, which for a rover is on its side |
| `rover.softWheels` | Task 9c, on by default: soft wheels drawn flattened with the game's part dents (`on`, `reset`); reports frames with dents, dents added, the largest give last frame and the hook's main-thread time |
| `rover.drive` | Drives a rover with one command (`throttle`, `steer`, `brake`, `spin`, `crab`, `power`) for `seconds` of game time, then parks it (brakes); takes it off rails. No keys needed |
| `rover.course` | Drives a rover through `legs` (each a command held for `seconds` or until `metres` are driven) or a named course (`stand`: brakes 20 s; `roll`: full throttle 50 m then brakes 6 s; `creep`), and waits until done |
| `rover.fleet` | Runs a list of `drivers` with distinct vehicle ids and the same `legs` or `name` options as `rover.course`. A pause, loss of parts, recovery or solver fault stops the drive. `progress` writes positions and counters every two game seconds to stdout. |
| `rover.trace` | Reports the last course or fleet, including start position, distance, offset, top speed, tilt, fallbacks, step timings, loads and sinkage. Fleet results also include time when every driver moved at least 0.2 m/s along its axis and time in a common physics bubble. Body-fixed distance uses the rotation at the time of each orbit state, so stale states cannot advance the measured course. |
| `rover.dropWheel` | Breaks one wheel part off (the game's own `PartFailureEvent`; refused while `vehicle.protect` is on) |
| `rover.spotNear` | Latitude and longitude of a point `east` and `north` metres from a vehicle |
| `rover.hudReset` | Puts the drive HUD back in its default place, as the Mods menu entry does |
| `rover.cameras` | Reads the HUD camera button, picker, toggles, window positions, chevrons, slot counts, camera mounts and angles. `toggle` takes a zero-based view index. `reassign` simulates KSA giving a rover's camera to another owner. `release: true` returns the test owner's slot. |
| `rover.physicsTuning` | Reports the selected terrain profile, current tuning values and click targets for the real window controls. `toggle` runs the menu action. `rover.state` reports what each solver received. |
| `rover.wheelControls` | Reads or changes one wheel's drive mode, cap and steering setting. Reports resolved settings, actual motor torque, tread speed and steering angle across the rover. `partMenu` opens the stock wheel or motor popup. `inspectPart` reports its control positions. |
| `rover.throttleMode` | Reports the selected Sticky/Car mode, whether the rover is coasting, the HUD button centre and the selector positions in the Rover window. |
| `rover.stopAll` | Every rover's set speed to zero, as "Pre-game: stop all rovers" in the Mods menu |
| `rover.clear` | Removes every rover but those in `keep` (no explosion); rover scenarios start and end with it, so no rover from an earlier run stands in the way |
| `rover.pieces` | The rovers whose id starts with `prefix` (a broken craft's pieces are named after it): parts, wheels, core; `withCore` is the piece with a core and the most parts |
| `rover.key` | Sends a press or release through `Program.OnKey` (`key` W, A, S, D or LeftShift, `down` true or false, optional `shift` modifier). Returns `captured`, `typing` and `held`. Pair each press with a release. Use `vehicle.input` for direct game actions. |
| `rover.motorSettings` | The player's motor settings of a rover: `maxSpeed` (m/s) and `speedChange` (m/s per second) on all its driven motors, `reset` back to the parts' own; returns top speed, speed change and set speed |
| `rover.window` | The rover window: `open`, `load` a ready-made rover into the open editor, `maxSpeed`/`speedChange` on all motors of the editor's craft; returns open, ready-made rovers, the editor craft's setup lines with wheels and driven wheels, the boulder collision setting, the last message and the last save outcome |
| `rover.debugViews` | Collision debug views for wheel tests, on (default) or off: the game's physics terrain mesh (`Program.ShowPhysicsDebug`, `Vehicle._showTerrain`, `BubbleTerrainBlocks.DebugDraw`; only in the controlled vehicle's bubble, and with the interface shown it opens the craft's Physics window), boulder colliders (`ClutterEcotypePhysicalData.DebugDrawColliders`), and our layer over the controlled rover: the height grid its wheels use (cyan), contact points (red, magenta on rock) and normals (yellow). Every pre-game launch turns it on (`ksa-agent.json` `launch.startup`); scenarios that time steps or judge looks turn it off and say so |
| `rover.findRidge` | A ridge crest near a point on a body (terrain function only): rising `minRise` m over the 20 m before it and falling `minDrop` m after; returns a run-up start, heading, rise and drop for a jump test. `rover.trace` gives `takeOffSpeed` and `longestAirSeconds` |
| `rover.mark` | Remembers a rover's centre of mass (`name`) or returns its distance from a mark (`compare`). Set `footprint: true` on both calls for full 3D movement and ground drift of the fixed assembly origin and posed wheel hubs. |
| `rover.charge` | Empties or fills a rover's batteries, for the out-of-power check |
| `rover.seats` | Open seats (parts with `PreGameSeat`): patches in and the problem, counters (`flightSeatSubmits`, `editorSeatSubmits`, `probeSeatSubmits`, `probeFaceSkips`, `appearances`, `editorCrewReleased`; `reset` zeroes them), per id in `parts` whether loaded, `hasSeat` and `open`, per vessel (or the editor) its open seats and kittens; `kitten` (roster name, `auto`, or empty) with `id` and `seat` seats or unseats a kitten as the Crew controls do, `all` empties every open seat. Works without Wing Walker |

`complex.*` live in the system's own assembly, which loads after the bridge's first scan: call `bridge.rescan` once after launch.

# Scenarios

**Test only where it can fail, and wait on conditions.** A long scenario tests the joints (floor height changes, edges, doors), not
the flat middles that `art/complex/check.py` already proves; a loop that waits runs inside the game behind one command the scenario
polls, ends each step the moment it is done and returns one table of failures. Full runs stay as `*-full`, for releases.

| Scenario | Proves |
|---|---|
| `smoke` | The mod loads, every system runs (`rovers: Running`), the pace patch is in and time compression is free: with no hold the clock runs at the chosen 100x; held at 5x only the pace drops (measured 5x, chosen still 100x); let go, it returns to 100x by itself |
| `complex-site` | The site: all three landmarks among Earth's pads, including Jazzy Rover Proving Grounds, the ground at `terrainZ` within 0.1 m (worst point logged), the clutter zones ours with and without a rival fill, the far stock pad Mahia LC-1A getting its zone back when the camera is there; at noon with the camera outdoors no light of the site sent or even ranked; pictures of the clearing. Run it with profiles `low` and `high` (clutter on) and with clutter off (a local profile setting `graphics.groundClutter` false); the game's clutter collisions are off by default (`simulation.groundClutterCollisions`) |
| `complex-visit` | One visiting kitten at every scene place: made once from a free roster kitten, then moved; upright (`axesUp` z under -0.98), centre of mass 0.40 m over each floor (plaza, reception, Mission Control at 14.6, VAB gallery at 8, VAB floor, Science Center, Astronaut Hall, the LC-1 deck, the ground station), one EVA kitten in all. Checks for missing objects from the upper deck and captures Mission Control, the observation bay and the window. Run it right after launch. |
| `complex-hud` | Drag and click the launcher, resize the map HUD, spawn two kittens at separate places and click a map marker to take control. Roll the platform both ways, open the two build modes, select a rover and cart from their markers, and verify marker cleanup on recovery. Run on a fresh `perf` launch. |
| `complex-hud-quick-switch` | Pin live EVA, seated crew's host, rover, cart and spacecraft from map markers. Verify duplicate prevention, fixed-width switch column when the map grows, and pruning on destruction. |
| `complex-build-workflow` | Choose a blank or ready-made design, build horizontally at Jazzy and vertically at LC-1, verify setup/forward guidance, cancellation and occupied launch checks; take control of the actual launched vehicle with and without a local EVA opener. |
| `complex-build-compact` | At 960×540 and 1280×720, scroll the build catalogue and click its fixed Open Editor and Cancel controls. Restore the original window size after the checks. |
| `complex-kitten-hud` | Real-click the contextual kitten panel and hotkey guide. Check absent or full boarding targets, board and exit a cart, exit the named occupant of a multiseat rover while retaining its other crew, and verify map coexistence, destruction and editor/UI visibility. |
| `complex-hud-placement`, `complex-hud-placement-restart` | Open and dismiss the complex guide, drag launcher and panel, resize the map, and verify saved placement. Fully restart KSA with the same isolated instance and profile, then run the restart scenario to check normalized placement and reset. |
| `complex-hud-dish` | Verify the launcher starts visible and folded, open **Dish** from the map and click both angle sliders, Track, Stow and Lights. Verify target name, actual tracking state and wrong-body feedback. Check that the menu toggle still hides and shows the launcher. |
| `complex-site-feedback` | Exercise live cart return outcomes, refusal and latest action feedback, and the advanced site options fold with diagnostic access. |
| `complex-cameras` | Open and cycle live secondary views, verify slot ownership and resize/close controls, and confirm that the main camera and controlled vessel stay put. |
| `complex-walk` | The fast walk, about 95 s: `complex.walk.joints` runs 28 hops inside the game, one across each joint of the full walk's routes (a change of floor height: ramp and stair ends, steps; joints within 2 m are one hop), from 1 m before to 1.5 m past, by real input; a hop ends on arrival or after 2 s without headway. Hops come from `tests/game/walk-joints.py` (run it after a route changes). Known failure: the last hop on the pad stair, stuck at (12.0, -47.3). |
| `complex-walk-full` | For releases only (about 20 minutes, 1056 s of sleeps). A kitten walks the eight routes of `art/complex/check.py` (`tests/game/complex/routes.json`, written by `dump_routes.py` with Blender's Python) by real input, each ending `arrived` and never more than 0.35 m under the floor hints. The four stops measured on 2026-12-16 (both ramp feet, the VAB stair head, the gallery balustrade) are fixed in the models and the route. About 20 minutes |
| `complex-rollout` | The platform with the default Rocket rolls to the pad (a kitten walks on the rolling deck, then 1000x), stops at the pad with the craft 0 m and 0 degrees off; engines running and a kitten on the rail refuse a roll; a kitten put on the rail ahead stops it; the rocket destroyed while rolling leaves it rolling empty. Pictures from Mission Control and at the pad. About 6 minutes |
| `complex-launch-outside-vab` | Roll the stock Rocket clear of the VAB and ignite before LC-1. Verify flight above 150 m from the rolling and stationary crawler, braking on ignition while rolling, and an empty deck after both launches. |
| `complex-launch` | The kitten opens the editor at the VAB, launches the Rocket onto the platform and gets control back; a second launch asks (platform occupied) and recovers the first; leaving without a launch returns control; LC-1 launches with the platform in the VAB and while rolling put it at the pad first; a rolled-out rocket flies off it to 1 km. About 5 minutes |
| `complex-carts` | From no carts: a kitten at the plaza makes the eleven carts in their bays. The board key at admin-0's door boards the cart and powers it on. Drive backwards out of the bay and up the pad ramp, run a full-lock turn at full speed, and exit standing. Save and load keep eleven carts, then exercise 1000x, Return and charging. |
| `complex-dish` | Opens the Parkes menu by right click, checks night fixture submission with Lights on and off, slews to altitude 50° and azimuth 90°, stows, and tracks a rocket at LC-1. |
| `complex-editor` | The editor opened from the VAB floor stands in the VAB (camera kept inside when pulled out to 100 m), with a fixed room origin while the assembly bounds change. With the option off the stock room appears. Horizontal lays the first tank and a held tank along north, a rover core stays as built, and a horizontal launch stands on its side at deck height. Pictures of a rocket and a rover in the VAB |
| `complex-platform-edit` | Roll a capsule and tank on the platform to LC-1, close the stock editor without changes, then reopen it and attach an engine with the editor snap. Measure the new underside at deck clearance and light the engine in flight. |
| `complex-cart-obstacles` | Check the models and world positions in the three plaza bays, then drive fleet carts across both running rails and up the grand staircase. Measures progress, upright angle and whether the wheel solver used fallback steps. |
| `quick-vessel-switch` | Use the dropdown and its keyboard filter to add fleet carts. Follow an unchecked vessel by clicking its name with the shortcut toggle on and off. Exercise both native bracket shortcuts, live removal, and stock behavior when disabled. |
| `complex-render-diagnostics` | Check live KSA timings and submitted scene work, click Capture, compare hidden layers, switch between orbit and free-flight capture, and verify the HUD and cleanup. |
| `complex-admin-lights` | Move the camera between the Admin interior and outside after dark. Check light counts on the first frame and after fades in each direction. |
| `complex-proving` | Compares KSA terrain with `tests/game/proving-points.py` within 5 cm and captures the course, southwest hill, impact crater and boulder field. |
| `complex-proving-launch` | Launches a Dune Runner at Jazzy Rover Proving Grounds with the crawler occupied, drives 6 m from the spawn and crosses an embedded boulder on the inner spur. Checks wheel contact with the rock. |
| `complex-jazzy-gate` | Board a golf cart, drive the final stretch of the cart spur under the gateway and verify that the passenger reaches the other side upright and without a physics fallback. |
| `complex-proving-hauler` | Blocks an editor launch onto an existing Plank and keeps it intact. After the Plank is moved, launches Hauler and checks six loaded wheels, all 21 parts and an 8 m drive. |
| `proving-fleet` | One simultaneous Moon Buggy, Hauler and Dune Runner drive on the slab, bumps and climb. See [Proving grounds stress drives](#proving-grounds-stress-drives) for repetitions and contact tests. |
| `complex-save` | Fixtures `tests/game/mods/complex-testmod` and `-broken` (deployed by `ksa-agent.json`): one file added, two skipped by name; the hut's sign opens by action from outside and is hidden by its wall from inside; saved with the Rocket rolling out and the dish aimed, loaded after moving both: platform rolling from its distance with the rocket held, dish where it was, arrives at the pad |
| `complex-switch` | The whole complex off and on: no site, no unused carts, then eleven carts in their bays again. |
| `probe` | Rover wheels read the ground and obstacles: the Scout rover on the Earth pad beside a second craft (the pad counts once), on open ground on Earth, the Moon and Mars at 0.5 m and 0.25 m (no bad samples; heights between grid points within 0.15 m and 0.05 m of the terrain function), beside a Moon boulder (the game's boulder is in the obstacle list, same place and size to 1 cm), then eleven rovers in orbit (the physics hook never steps a rover) |
| `stand` | The Surveyor stand-in (`pg-on-chassis-m`) set down on its wheels on the Earth pad and on the Moon at latitude 0, longitude 26.15, brakes on for 20 s each: six wheels touching, loads within 25 % of even, sinkage on the Moon within the physics page's range, drift under 2 cm, no step left to the game, step within 120 microseconds |
| `signal` | D13: an uncrewed Surveyor on the Moon's far side (latitude 0, longitude 130) has attitude control only from the game (`authority` AttitudeOnly, signal Lost); `rover.state` gives `blocked` NoSignal and the HUD's `hudReason` NoSignal, at the same HUD size. Picture `hud-no-signal` (2026-12-16: the HUD's red line reads "NO SIGNAL: OUT OF COMMS RANGE") |
| `surveyor-mars` | The Surveyor stands below 30° tilt at five Mars sites, then drives a measured 50 m under power at latitude 18°, longitude 77° with solid boulders enabled. Braking is a separate leg. The old drive at 4°, −12° remains a [large-boulder reproduction](rovers/known-issues.md#r5-the-original-mars-lane-jams-the-surveyor-on-a-large-boulder). |
| `roll` | The Surveyor, Tank Crawler and Plank stand-ins each roll 50 m on the Moon and brake; two Surveyors drive side by side 4 m apart; a Surveyor loses a wheel while rolling and drives on with five; no step left to the game |
| `boulder` | Each stand-in is set down (`rover.place` `onWheel`) with its right-hand wheels in line with, and 2 m East of, a Moon boulder of 0.3 to 0.6 m (`rover.findBoulder` `maxSize`), checked within 3.5 m of it after the move, and drives 7 m West: a wheel stands on the rock (`wheelOnRockSteps`), it tilts as it climbs, and no step is left to the game. Before 2026-12-16 the rock passed between the wheel tracks under the body; pictures: the rock ahead, then a wheel on it, with collision meshes and contacts (debug views), before the measured drive from the same place |
| `drive` | Start at 1920×1080 with default movement bindings. The lunar Surveyor checks set speed, steering, power, time compression, parking, wheel poses and HUD size at 1080p and 720p. It holds A through mouse-down on BRAKE, presses W while ImGui captures the keyboard, releases both keys under Shift and checks the brake on mouse-up. W and D work immediately after the click. A Shift-first S press tests the reverse modifier order. |
| `rover-physics-tuning` | Click all three live tuning sliders and verify their values reach a Moon Buggy on Earth. Drive a turn, switch to the Moon profile, close and reopen the window, then reset Earth and verify the solver defaults. |
| `multi` | Two Surveyor stand-ins at set speeds 0.5 and 1 m/s (H), control switched between them and to a rover core alone: both keep their set speed and drive within 5 % of it, no faults; `rover.stopAll` zeroes both; then one drives on while control goes to the Rocket on Earth, logging what the game does with a rover outside the controlled bubble |
| `collide` | A Surveyor stand-in set down rolling at 25 m/s hits the side of a parked one, protection off: the game's own collision and breakage between the bodies, our wheels. The rammer must break into pieces; no fallbacks; then a piece with the core and wheels drives away (optional: the game decides what breaks). Seen 2026-12-16: at 7.6 to 20 m/s the rammer's wheels climb the other rover and nothing breaks, at 25 m/s parts break, at 30 m/s both shatter. Three pictures just after the hit |
| `pullaway` | Hauler, Surveyor and Tank Crawler stand-ins each hold W for 8 s from rest on the Moon, state read every 0.25 s: speed, set speed and the largest wheel slip over time (feature D10); measured from the report, not checked |
| `sample-wheel` | The part data line: `tests/game/mods/pre-game-sample-wheel`, an asset-only mod made from rovers/making-parts.md alone (deployed by ksa-agent.json, never shipped), gives `Sample_KnobblyWheel` with four attributes; the editor loads `pg-sample-wheel` (the Scout craft on those wheels), and on the Moon it is a 6-wheel rover that W drives faster than 0.3 m/s with no fallbacks; picture of it driving |
| `open-seats` | Feature D15: the sample mod's `Sample_OpenSeat` (with `PreGameSeat`) is open and `Sample_ClosedSeat` (the same seat without it) is not; in the editor (`pg-open-seat`) the open seat is drawn with its kitten in a helmet (`editorSeatSubmits`, `appearances`); in flight a kitten in an open seat of a craft not controlled is drawn by pre-game (`flightSeatSubmits`) and both seated kittens take the helmet; two pictures. Without Wing Walker. On 2026-12-16 (KSA 6067): every required step passed (56), alone and with `--mod pre-game,wing-walker`; Wing Walker's `riders` and `editor` passed in the same game |
| `motor-settings` | Feature D11: a Hauler stand-in's maximum 2 m/s and change 0.5 m/s2: W ramps at the change to the maximum, a maximum lowered to 1 brings the set speed down at the change, and 1.5 m/s and 0.7 survive a game save and load (`pg-motor-settings`) and a design saved in the editor and spawned again |
| `damaged` | Feature P8: a Hauler stand-in driving on the Moon has a wheel deleted in the editor (in flight); back in flight it has one wheel less, the rig was handed over (`handOvers`), and it drives on more than 1 m in 5 s with no fallbacks |
| `window` | Task 10: every ready-made rover loads from the window into the editor with at least four driven wheels; a Scout without its right rocker-bogie is named as lone; motor settings put on all motors in the editor travel with the saved design; picture of the window in flight |
| `save` | Task 10: a Hauler stand-in driving on the Moon is saved and loaded: the set speed comes back from pre-game.json and it does not jump in the first second (speed under 5 m/s); position before and after logged, not checked to 5 cm |
| `parts` | Every rover part loads and attaches: each of the seven test craft below spawns on the pad, keeps every part of its design for two seconds (a part whose template failed, or a joint that broke, would drop out) and weighs what parts.md says. Between them they use all 25 rover parts, on our chassis and on a stock tank, panel and strut |
| `functions` | Batch C checks J/L, I/K and the 500 ms W/S pause at zero in both directions through the game's input actions. It also covers HUD dragging, part loss, loss of power, parking on rails and the boulder notice. |
| `carried` | Review finding 1: a rocket carrying a complete rover (`pg-carried`, `tests/game/make-carried.py`) keeps its own keys and throttle on the pad, in flight and in orbit with the clock untouched; freed and set on its wheels, the rover takes the keys and drives; a jump keeps the set speed |
| `crew` | The Moon Buggy and Dune Runner drive with two kittens at 50 kg each. After a kitten leaves and boards the Moon Buggy, every wheel hub must stay within 5 cm in three dimensions once the suspension settles. The centre of mass and fixed assembly origin are logged for comparison. Uses `rover.seatEva` and `rover.seatBoard` with `--mod pre-game`. |
| `saves` | Steering mode, aids, ride height and joints kept over a game save and load; the loaded rover takes the keys and stands within 5 cm |
| `moon7` | Task 11: every ready-made rover drives 50 m on the Moon (no fallback, no fault, every wheel driven); the Tank Crawler's speed after 8 s of W within 20 % of the lab's 3.65 m/s |
| `boulderfield` | Task 11: Surveyor and Moon Buggy drive 30 m through a Moon boulder (clutter collisions on): 25 m or more, a wheel on rock, no fallback |
| `ridge` | Task 11: the Dune Runner leaves a Moon ridge found by `rover.findRidge` at 20 m/s or more, flies 0.5 s or more and lands or tumbles by physics with no fault |
| `planets` | Task 11: Surveyor and Dune Runner drive 50 m on Mars and on Earth |
| `perf` | Task 11: frame times over 600 uncapped frames with no rover and with five rovers driving, step and solver time per rover, managed allocations; frame caps and vsync logged |
| `soft-wheels-perf` | Task 9c: the `perf` scenario plus frame times with `rover.softWheels` off, on and off again (2026-12-16, `--profile perf`: 2.569, 2.568, 2.560 ms mean) |
| `warp` | Task 11: an orbiting craft at 100 000x with a parked rover on the Moon runs as fast as without it |
| `parking` | The parking fix: a Hauler goes on rails within 1.5 s of standing still (`rover.trace` `standToRails`) on the Moon, Mars and Earth, flat and on a slope; parked on Earth it leaves 100 000x alone; a push from a second rover and W wake it |

Batch C scenarios are written by `python3 tests/game/make-batch-c.py` (pass limits at its top, written before the runs); `functions`, `crew`, `moon7`, `ridge` and `planets` need only `--mod pre-game` (the crewed rovers carry our own seats).

`moon7` turns boulder collisions on. The Surveyor drives on latitude 0.0008, not 0: on latitude 0 it meets a rock taller than
itself after 26 m. It used to hang there on the game's wheel hub colliders, left at their build pose while the drawn wheels
moved (2026-12-16, fixed: rovers/integration.md, "Looks"). Since then it passes the rock or, in about half the runs, climbs it
and rolls over. That was judged physics, not a fault: the impact takes energy out (1.64 to 0.77 m of height equivalent), the
motors at full set speed then walk it up over 8 s, and it goes over at 58 to 60 degrees, its own tipping angle (`tipSide`
58.3). With the new lane all seven passed with solid boulders (2026-12-16: 51 to 67 m, tilt at most 22 degrees; Tank Crawler
3.62 m/s after 8 s against the lab's 3.65).

Measured with `probe` (2026-12-16, build 6067, profile low; terrain tessellation on, the game's only terrain detail
setting; heights and contact ground do not depend on graphics settings):

| Place | Grid points vs terrain function, max (0.5 m / 0.25 m) | Contact ground vs function, max | Hook per rover step after landing: ground, obstacles (mean) |
|---|---|---|---|
| Earth | 0.7 mm / 0.7 mm | 12 mm | 2.9 us, 0.9 us |
| Moon | 0.6 mm / 0.3 mm | 1.7 mm | 6.0 us, 1.0 us |
| Moon, beside a boulder | 0.7 mm | 2.3 mm | 4.0 us, 1.0 us |
| Mars | 0.3 mm / 0.2 mm | 0.3 mm | 2.3 us, 1.0 us |

The first step on new ground fills the patch at once: 35 to 100 samples in 0.09 to 0.96 ms, since the terrain function
costs some 7 to 10 us a sample on ground it has not touched yet against about 0.2 us after. A wheeled craft 5 km up at
300 m/s costs 1.4 us a check; over a boulder it is sensed as on raised ground up to 9 m above it (4 to 5 us), and passed
over at 12 m. Heights with the map's anchor 900 m away match the contact ground to 1.6 mm, 1.01 samples a point. Each
wheel's height over our patch matches its height over the game's contact ground by ray to 1 mm (Moon, Mars; 5 mm Earth). With twelve rovers in orbit the physics hook is never called. Boulders are solid only with
the game's experimental clutter collisions, which pre-game's `ksa-agent.json` turns on for the test instance.

Give `vehicle.land` about 3 s (90 frames) before the first `rover.place`: a place sooner can lose to the game's own landing,
which stands the craft on its nose; the tall Surveyor then falls on its back (Mars, 2026-12-16). The physics plays no part: the rover
flies with no wheel load from the first step.

# Test craft

`tests/game/vehicles/pg-on-*`, written by `python3 tests/game/make-part-vehicles.py` from `assets/PreGameRovers.xml` (connector
and sub-part order) and the stock parts' XML beside the repository. Run it again after changing a part's connectors or
sub-parts. `ksa-agent.json` names the folder, so `deploy` installs them.
`pg-open-seat` is written by hand, not by the script: the sample mod's `Sample_OpenSeat` alone as the root (the `open-seats` scenario).

| Craft | Parts | Mass (kg) |
|---|---|---|
| `pg-on-chassis-s` | Rover Body S, CoreS, BatteryS, both RockerBogieS, 6 MotorS and WheelScout | 45.7 |
| `pg-on-chassis-m` | Rover Body M, CoreM, BatteryM, the mast, both RockerBogieM, 6 MotorM, WheelChevron in front, WheelFineTread behind | 357.0 |
| `pg-on-chassis-l` | Rover Frame L, BatteryL in the open front bay, CoreM on the rear deck, 4 CornerL, MotorL and WheelMesh | 244.6 |
| `pg-on-chassis-dune` | Dune Frame, CoreM on the hood, 2 BatteryL in the rear tray, 4 CornerXL, MotorXL and WheelSpring | 552.0 |
| `pg-on-tank` | a stock 1 m tank lying down (96.6 kg dry), CoreM and BatteryM on top, a CornerL with MotorL and WheelMesh on each side, a bare MotorS with WheelScout and a bare WheelScout on its skin | 176.6 |
| `pg-on-panel` | a stock panel (0 kg in the game), CoreS, BatteryS, 4 MotorS with WheelScout on its edges | 13.3 |
| `pg-on-strut` | a stock strut cube (0 kg in the game), CoreM, BatteryS, CornerXL with MotorXL and WheelSpring on both sides, a CornerL stacked on its end node with MotorL and WheelMesh, a bare MotorS with WheelScout and a bare WheelScout | 186.6 |

The script also writes `pg-show-<part>`, each rover part alone as the root of a craft (a core or battery alone loads from
a file, though the editor would not take it as the root), for the close pictures below, and the seat craft of "Seats".

# Seats

`pg-seats-chassis-l` and `pg-seats-chassis-dune` are `pg-on-chassis-l` and `pg-on-chassis-dune` with two of our seats side
by side (Y +-0.46 on a stock plate across the frame): Rover Seats on Frame L, Rover Bucket Seats across the Dune Frame's upper
side rails. They are ordinary pre-game test craft; `shots/seats.json` seats two kittens in each with `rover.seats` and
pictures them from five sides:

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game shots mods/pre-game/tests/game/shots/seats.json --sheet
```

Until 2026-12-16 these craft carried Wing Walker's External Seats and needed both mods; ours keep that seat's axes, eye
point and place ([parts.md](rovers/parts.md), "Seats"), so the craft only swapped the part.

# Shot lists

| List | Shows |
|---|---|
| `parts` | The seven test craft held 250 km over Earth by day, each from ahead and from behind (14 pictures). Look for parts off their mounts, wheels not on their hubs, parts inside one another |
| `complex-survey` | The launch complex's site candidates: a Surveyor rover at the centre of each candidate's flat disc, from kitten height to the north and south and from 1.4 km. Look for the ground cover (it was pine forest on grass) and the light |
| `complex` | The launch complex's fixed views, kept until the project ends: from the air (south-east, pad side), plaza toward Mission Control, the VAB door, reception, Mission Control toward the pad, the gallery over the platform, Science Center, Astronaut Hall, pad and trench, dish, at 12.5 h local solar time; the whole site at dusk (17.2 h) and night (21 h). Cameras by site coordinates or scene places (`complex.camera`), time by `complex.sun`, so they follow the layout. Look for glass that reads as glass, shadows under the frames, lit rooms at dusk |
| `complex-night` | The site by night (integration.md, "Lights"): lights sent and frame time at noon outdoors and in reception with lights on and off, the plaza and the site at dusk (17 h), then at 21 h the plaza at outdoor gains 0.3 to 2.4 and the reception steps at indoor gains 0.3 and 1.2 (defaults 0.6), frame time on the plaza on and off, the road to the pad, the pad with a rocket, the VAB door, the reception steps, the site from 400 m and 1.5 km. Look for warm pools that just touch, no burnt-out spots, faces readable, dark fields |
| `complex-art` | The art pass views (art.md, "Judging"): by day (12.5 h) the site from the air, plaza, carts in their bays, VAB floor, atrium, Mission Control, Science Center, Astronaut Hall, crew quarters, pad from above and on its deck, railway, engine site and asphalt up close; at dusk (17.6 h) plaza, atrium, VAB and site; at night (21 h) the VAB floor, crown and door, Mission Control's steps and back, atrium, control room, Astronaut Hall outside and in, Science Center, carts, the pad from across the field and the site from 400 m (36 shots, about 4 minutes). Look for surfaces that do not repeat or shimmer, light wear, lamps without white blobs, rooms readable at dusk |
| `complex-branding` | Check the atrium from the entrance and close up. The seal reads upright and the brass passes behind it. Compare the reception sign, wayfinding, VAB lettering, LC-1, engine site and crew hall with the [facility signs](complex/design.md#facility-signs). `complex-visit` checks the PSSPS console signature. |
| `complex-memorial` | Check the ivory Simon’s Shed lettering with its individual navy backings and night lighting from the front and an angle, the PSSPS letters on the dome's left shoulder in context and close up, and the Jazzy gateway's raised gold foil letters (including the wrinkle normals and ivory outline) in matched daylight and night views. Check the ROVER PROVING GROUNDS subtitle and ivory post accents from player height. Review the Shed road plate, Jazzy junction plate and course map. `complex-proving-launch` checks the renamed native launch site and its placement. |
| `complex-pssps-dome` | Nine matched captures of the curved, relocated Mission Control sign, from the plaza, face-on and oblique, at 09:30, 17:12 and 22:00 local solar time. |
| `complex-jazzy-lighting` | Matched views of the whole gateway and the foil letters at local solar times 07:42, 10:30, 14:00, 17:00 and 22:00. The native foil highlights change with sun direction and the letter outlines illuminate in darkness. |
| `complex-catman` | Matched close and contextual views of the seven approved equipment locations, including the two crane hoists, crawler cabinet and locomotive, Science Center machinery, proving-ground clock and workshop, centrifuge and Mission Control equipment. The crawler is photographed at the VAB and LC-1, with the same plates following its pose. |
| `complex-admin-polish` | Matched daylight and night views of the grand staircase landings, lounge sofas, office cubicles, Mission Control seating and the viewing gallery. Nearby viewpoints exercise the surfaces as the camera moves. |
| `complex-mission-dome` | [Observation bay and glazing](#mission-control-observation-bay) from five deck positions, a close look at LC-1, the original pad camera, plaza, VAB, Science Center, Astronaut Hall and all four shells from the air. |
| `complex-asset-perf` | Matched visual and performance samples at 11 fixed views. Launch with `--profile perf`. Pauses at solar hour 12.5 and records two 220-frame uncapped windows and two 180-frame GPU samples at each view. Then releases the camera and restores 1x. |
| `complex-hotspots` | [Hotspot survey](#launch-complex-hotspot-survey) of 35 day and six night views, with two 220-frame uncapped windows, two 180-frame GPU samples and detailed static submissions per camera. Covers Mission Control from entry to gallery, plaza and carts, VAB, railway, pad, dish, proving grounds, engines, labs and crew areas. |
| `complex-hotspot-closeups` | Same measurements at 20 views at 16.2 h. Check foliage, parked carts, seats and desks, the platform, fence, boulders, Parkes truss and long shadows. |
| `complex-hotspot-layers` | Five held midday views. Compare offscreen caster filtering, shadows, lights and the total site rendering contribution with bracketed full draws. |
| `complex-shadow-cascades` | Compares site-wide and per-cascade shadow culling at eleven midday and late-afternoon views. Captures matched images, native GPU timing, frame timing and submitted caster counts in the `perf` profile. |
| `complex-mcdeans` | Shows the McDEANS stand in the plaza, the six stock packages in the recessed well, and matched daytime and nighttime views of the marquee. |
| `complex-cart-liveries` | The plaza row from the parking sign side, then the three carts posed in the plaza at 14.3 h. Check the bay order, names, race numbers, PSSPS sidewall and compass hub, tread, front springs, rear lamps and the seated kitten's helmet and feet. |
| `parts-close` | Written by `tests/game/make-close-shots.py`. Every part alone (`pg-show-*`) from 1.6 to 5 m by day, from ahead, side and behind; bodies also from above; cores also on the night side; both hands of each rocker-bogie also from 1.6 m on either side. Then six test craft from 1.8 to 4 m, five views each (119 pictures, about a minute). Use `--profile high` on `launch`. A part alone shows its bare metal far darker than the same part on a craft (seen 2026-12-16, with and without vessel cubemap reflections): judge metal on the `on-*` pictures, shapes and paint on the single ones |
| `parts-daishi` | Written by `tests/game/make-close-shots.py --daishi`. The eight marked rover parts, two inspection angles each in orbit above Earth. |
| `parts-ground` | Written by `tests/game/make-close-shots.py --luna-noon <longitude>`. The four rover test craft standing on the Moon, sun 55 degrees up in the east, from four sides and from low down (20 pictures). The game starts every launch at the same moment, when Luna's noon (`call game.bodies`, Luna's `subsolar`) is at longitude 61.15. Nothing lights a shadow on airless ground, so these show how paint and metal read in sun alone |
| `wheels-ground` | The Surveyor and Dune stand-ins set down with `rover.place` on the Moon at latitude 0, longitude 26.15 (low sun at the game's start moment), braked 20 s, from low and close (8 pictures): every wheel on the visible ground, at most 3 cm off beyond the sinkage `rover.state` reports |
| `soft-wheels` | Task 9c: the Moon Buggy with `rover.softWheels` on, standing and rolling on the Earth pad (one picture off for comparison), standing on the Moon and on a Moon boulder, from 4 to 6 m with a narrow field of view |
| `seats` | The seat craft of "Seats", kittens in both seats, from 5 m (10 pictures) |
| `rovers` | Rovers moving on screen: the Hauler stand-in with A held (corner wheels turned left) from the front and close, the drive HUD over it at its default place, the Surveyor stand-in 4 s and 7 s into driving over a Moon boulder (`rover.place` `besideBoulder`, `onWheel`) |

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game shots parts --sheet
```

# In the editor

The following scenarios start with an empty editor, add one part at a time, launch the new assembly at the Earth proving
grounds, and drive and brake it. They check wheel contacts and rover physics faults in flight, steering on the suspended
builds, and reversing on the direct-mounted build.

| Scenario | Assembly | Editor interaction |
|---|---|---|
| [`rover-editor-four`](../tests/game/scenarios/rover-editor-four.json) | Mod chassis, four wishbone corners, hub motors and wheels, plus a stock spotlight | Catalogue click and native snap placement assisted by `editor.place` |
| [`rover-editor-six`](../tests/game/scenarios/rover-editor-six.json) | Stock structural strut cube, paired rocker-bogies and six driven Chevron wheels | Native snap placement assisted by `editor.place` |
| [`rover-editor-catalogue`](../tests/game/scenarios/rover-editor-catalogue.json) | Stock truss cubes with direct-mounted hub motors and four Spring wheels | Catalogue and canvas mouse events, editor rotation keys, and the editor launch button |

On 2026-12-17, all 130 four-wheel, 127 six-wheel, and 428 catalogue scenario steps passed in KSA. The suspended builds
traveled 10.2 m and 8.1 m. TrussBug traveled 14.8 m forward and 14.9 m in reverse. All three stopped with every wheel in contact.

`editor.place` supplies the camera and cursor position for KSA's snap preview, then accepts that preview through the
editor's drop action. The catalogue scenario sends mouse and key events through the game, including the editor's camera
controls. Use the viewport size and HUD scale in each scenario description so the catalogue clicks land on the correct icons.
Pass the scenario name to `ksa-agent run` with the pre-game mod and a prepared instance, as in [Run in KSA](#run-in-ksa).
For a windowed `low` session, use `call window.set width=1920 height=1080` before the catalogue run.

`complex-editor` covers the VAB room and `window` covers loading the ready-made rovers. The broader manual catalogue
check on 2026-12-15 found icons for every rover part family and checked attachment to the mod chassis and stock tank, panel
and strut parts.

Things to know for the next one:

* The game can stop with `Collection was modified` in `SequencePerformanceList.Compute` (seen twice on 2026-12-16, opening the
  editor on a craft just after `vehicle.spawn`). It is the game's own: a worker walks the craft's parts while the main thread
  opens the editor (`Program.cs`, `_sequencePerformanceJob`); none of our code is in the stack. Launch again and run the rest.
* The VAB in the editor (`complex-editor`) is pictured the same way; `ksa-agent` shots are refused there. It always shows night, lit by
  the hall's lamps (`VabRoom.PutSunUnderFloor`), so the hour at the site does not matter.
* Two things that ruined whole runs: a second game on the PC, and `complex.sun` still running its fast time when the next scenario
  begins (now any `time.set` ends it, and `running` says so). `ksa-agent.json` holds the idle rate at 30 frames a second, because a
  sleeping step otherwise drops to 4 and physics with it.
* The game takes no pictures in the editor; grab the window with Win32 `PrintWindow` (flag 3) from a DPI-aware process, or
  the picture comes out at a quarter size.
* The editor camera ignores `camera.orbit`; set `KSA.Program.MainViewport.GetCamera().Following.OrbitView.DistancePower`
  (metres for a 1 m target) and `.Elevation` (radians) with `reflect.set`.
* Picking a part is a press and a release over its icon; it then follows the pointer and a press and release over a part
  attaches it. The first part of an empty craft needs one more press and release before it lets go of the pointer; a press
  over the picker while a part is held drops it in the bin.
* A chassis has only node connectors, so it attaches to nodes (a tank's end) and not to faces.
