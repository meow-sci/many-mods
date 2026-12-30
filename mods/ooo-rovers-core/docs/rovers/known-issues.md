---
type: Known Issues
title: Rover known issues
description: Open faults, unproven behaviour and postponed work of the rovers, each with how to see it, what is known and tried, the files and the next step.
tags: [rovers, issues, ooo-rovers-core]
generated: { by: codex, at: 2026-12-17T22:15:52Z }
status: stable
---

# How to use this page

State of 2026-12-17. Take one, fix it, prove it, then delete its entry here and set its row in the [feature set](../features/rovers.md)
in the same commit. Numbers are not reused. The launch complex has [its own list](../../../ooo-launch-complex/docs/complex/known-issues.md); limits of the game
itself are in the [overview](../known-issues.md).

* **Never raise a limit to make a check pass.** A red check stays red until it is fixed or the owner rules on it in writing.
* Run the [headless and in-game checks](../game-tests.md). Deploy the current Release build before starting a new game test.

# Faults

For a missing HUD on a mixed vehicle, first inspect `drive.controlPart` in `rover.state`.
A null selection means automatic control. A command pod or stock probe takes priority in that case.
Select the rover core with **Control From Here** and compare with [the control-point test](../game-tests.md).

## R3. Thin-plate entry can be ambiguous between host physics calls

* **Covered** by the headless plate checks: continuous substeps inside the solver keep the entry side even if the
  hub travels more than 1 cm and the pre-solve sweep underestimates its travel. Relative sweeps also cover moving plates.
* **Limit** across separate host calls: the measured hub must be within 1 cm of the previous or predicted hub position
  in the obstacle frame. If both comparisons fail, the solver uses the least-clearance exit because a teleport and
  an unexpectedly large continuous displacement can have the same sampled positions.
* **Next** is to exercise that boundary with high-speed contact in KSA and look for an authoritative continuous pose
  handoff from the host if the entry side is lost. See [contact checks](physics.md#contact-verification).

## R4. The parked Moon Buggy can move more than 5 cm during a crew change

* **See** `crew`. After settling, the maximum full 3D movement of any wheel hub must stay within 5 cm. The scenario
  also records movement of the centre of mass and a fixed assembly point.
* **Measured** with only the new diagnostics on the previous solver: the centre of mass moved 5.31 cm and the hubs
  moved up to 4.61 cm on EVA and 4.66 cm on boarding. With the updated solver in one run the hubs moved up to 5.92 cm
  on EVA and 5.91 cm on boarding, almost entirely horizontally. Both measurements were taken on rails after settling.
* **Traced** on the refreshed build: at 0.76 s the rover was still on rails and the hubs had moved about 2.5 mm. As the
  kitten dropped back near the deck, the rover woke at 1.43 s and a hub shifted 5.32 cm. The shift settled to 3.03 cm
  after EVA and 2.96 cm after boarding in that run. The exact `crew` rerun measured 3.73 and 3.81 cm. The earlier
  runs had no additional solved rover steps during boarding.
* **Reproduced on 2026-12-18** in standalone OutOfOptions. The largest hub movement from the original parked pose was
  6.59 cm after EVA (6.57 cm along the ground, still off rails at 0.010 m/s) and 7.16 cm after boarding
  (7.16 cm along the ground, back on rails at 0.007 m/s). Both exceeded the 5 cm limit. The Moon Buggy then
  drove 3.011 m in three seconds. The run recorded no solver failures, exceptions or fallbacks.
* **On 2026.12.16.6121** (2026-12-24) `crew` stopped at the same check after boarding with 6.81 and 6.79 cm.
* **Next** is to repeat EVA from the same parked pose with the same kitten, measuring the native body velocity just
  before and after the landing impulse and the wheel slip and brake forces while the rover settles.
* **Files**: `tests/game/make-batch-c.py`, `rovers/game/AgentCommands.Drive.cs`, `AgentCommands.Seats.cs`, and
  `rovers/physics/Solve/RoverSolver.cs`.

## R5. The original Mars lane jams the Surveyor on a large boulder

* **Reproduce** with the Surveyor at latitude 4, longitude -12, heading 90°, solid boulders on. With the corrected
  ground-distance measurement, the earlier solver travelled 24.093 m before the end of the 90 s drive and tilted up
  to 89.75°. It had 582 rock-contact samples and zero rover solver faults or fallbacks.
* **Measured** at the rollover: a compound boulder with a hull about 5.52 × 8.13 × 6.26 m in body-fixed axes, plus three
  more pieces, against a wheel radius of 0.263 m. An earlier run also logged native KSA Bepu invalid-state errors while
  stuck. The course previously treated subsequent planet rotation as travel because the rover's orbit sample had stopped updating.
* **Coverage**: `surveyor-mars` still checks standing at 4, -12 and now checks the separate powered 50 m drive at
  18, 77 with solid boulders enabled. Three lanes adjacent to the original reached 50 m but exceeded the 30° tilt limit.
* **Next** is to isolate the native KSA failure on the original lane. `rover.trace.maxOrbitLag` can show whether the
  failure stops pose updates.

## R6. The ridge jump sometimes takes off below 20 m/s

* **See**: scenario `ridge` wants 20 m/s or more at the crest. Four of the first six runs passed, with speeds from 18.8 to 22.2 m/s.
  Flight and landing worked in all six runs.
  The run on main `eb5940a` passed at 22.53 m/s and spent 6.084 s airborne. Two runs of the updated solver passed at
  22.54 and 22.52 m/s with 6.097 and 6.088 s airborne, starting at 24.999 m/s from the same run-up.
* **Known**: the rover coasts up the run-up without power, so each bump on the way changes its speed. Whether the place it is set down
  differs was not checked.
* **Next**: log the starting place and speed of several runs. If they are equal, drive the run-up at a set speed instead of coasting.
* **Files**: `tests/game/scenarios/ridge.json`, `rover.findRidge` in `rovers/game/`.

## R13. The Scout stopped at a rock in the Moon distance check

* **See** in `moon7` on main `eb5940a` with solid boulders. The Scout starts at Luna latitude 0, longitude 26.15,
  heading 90 degrees. The 50 m check stopped at 36.192 m after 153 s, before the other six rovers ran.
* **Trace** shows the Scout at 1.358 m/s after 23.6 m. At 36 m it had one wheel on a rock, near-zero speed and
  slip above 1, and stayed there to the end of the drive. All six wheels were driven with zero faults or fallbacks.
* **Repeats** on the same lane reached 50.813 m with the earlier solver and 44.616 m with the updated solver. In the
  latter run the Scout stopped at a contact point about 43 m east and 7 m north of its start. The course recorded 1,118
  rock-contact samples and repeated native KSA Bepu invalid-state errors. The updated trace kept the recorded position
  fixed during stale samples.
* **Measured** at the two old-lane stops with collision probes: a hull up to 7.4 m across at the first point and a
  compound boulder with pieces up to 0.82 m at the second. The Scout's wheel radius is 0.131 m. A surveyed lane 48 m
  south passed at 50.822 m with the Scout alone, then stopped at 32.363 m during the full scenario with native Bepu errors.
  The checked-in scenario keeps the original lane and the 50 m limit.
* **Next** is to use the stopped pose to reproduce the native invalid state and capture the velocities handed back
  by the rover solver alongside KSA's first invalid readback. A repeatable alternate lane needs to pass the full scenario.
  A Moon Buggy encounter on the same KSA build produced the same readback error. Two isolated Moon Buggy crawls
  had valid pose updates throughout, including 958 steps of wheel contact while stalled on a larger rock. Native
  recovery is tested with an injected fault. The original rock failure still needs a reproducible pose.

  A separate report on Earth at the Rover Proving Grounds involved Moon Buggy `bug2`. The last game log entries
  show Bepu readback failures in a 15-vehicle group. The Windows dump identifies an access violation in Bepu's cached
  contact impulse lookup. A bounds guard covers that read and passes an injected invalid-batch test. The
  [shared-bubble contact failure](integration.md#native-physics-recovery) was reproduced separately and fixed.
  The original dump does not establish how the cached location became invalid. The earlier
  `RunUnconstrainedVehicleStep` index error also needs a reproduction.

  The first successful tuning window run also logged one readback NaN for the Moon Buggy at the Proving Grounds.
  Its timestamp precedes the first slider press, while the presets were still at their defaults. Automatic recovery
  resumed the test. Repeating the direct spawn with the defaults ran cleanly. The tuning regression now places the rover
  on its wheels before starting time and checks that the solver completes the drive without recovery.

## R14. The in-game stand check still misses load, sinkage and timing limits

* **See** `stand` on KSA `2026.12.7.6067`. On the refreshed build the Moon rover held its position with six wheels touching
  and zero solver faults or fallbacks. Its load spread was 0.293 (limit 0.25), maximum sinkage was 30.1 mm (limit 30 mm),
  and the reported mean step was 181.7 µs (limit 120 µs). The Earth pad met the mechanical checks with a 149.3 µs step.
* **Compared** with the prior integrated run, which passed the Moon mechanical checks with load spread 0.18 and sinkage
  12.5–22.2 mm. Both runs had only two trace snapshots and one solved sample before parking on rails, and both missed the timing limit.
* **Next** is to reproduce the standing measurements across placements with the same terrain pose, then separate the step
  cost of sustained active simulation from the single step immediately before parking. Keep the original assertions.

* **On 2026.12.16.6121** (2026-12-24) the Earth pad half passed its mechanical checks and missed the time limit again: 130.5 µs beside
  two other games. A run with no other game measured 704 µs from its single solved step.

## R17. Obstacle vertex buffers can grow on a worker

* **Reproduce headless** by adding 23 hulls of 33 vertices each to a fresh `ObstacleSet`. Clear the set and
  add 24 such hulls. Passing the initial 768 vertices causes `AddVertices` to resize four arrays. The first
  792-vertex fill allocated 36,960 bytes on .NET 10. Repeating it after `Clear` allocated zero.
* **Impact** is a possible allocation during `ObstacleGather.TryHandOver`, before `RoverSolver.Step`. Both
  `378ce10` and the revised solver showed this in the synthetic test. Whether actual game scenes reach the
  threshold is unproven.
* **Next** is to record peak vertex counts during boulder and vehicle contact in KSA. Use those data to size
  reusable storage on the main thread. Preserve every selected hull and vertex. Reserving 24 hulls of 4,096
  vertices up front would cost 2.25 MiB of vertex data per rover.
* **Files** are `rovers/game/Physics/ObstacleGather.cs` and `rovers/physics/Obstacles/ObstacleSet.cs`.

## R18. Wake velocity after a loaded save exceeds 0.3 m/s

* **2026-12-27 retest on 6121.** With both native serializers preloaded, `saves` restored the raised
  Hauler with zero measured drift and 0.015 m/s at `w3`. `saves-brake` also passed. The separate
  [custom rover checks](../game-tests.md#custom-rover-saves) cover #64 without depending on wake timing.
  The single powered run leaves the frame-dependent variation below open.
* **Reproduction:** run `saves` in a standalone OutOfOptions game on the pinned build. It loads a saved rover, checks restored
  steering, driving aids, ride height, joints and stationary drift, then wakes it. Step 52 checks
  `w3.rovers.0.drive.velocity` against 0.3 m/s.
* **Observed 2026-12-18:** two split-package runs reached 0.321 and 0.327 m/s after the wake, although the restored
  settings, joints and zero-drift checks all passed. Two independent runs of the original combined build at
  `63477a10` reproduced the same failing step at 0.319 and 0.328 m/s, confirming the issue predates the split.
* **Matched controls on 2026-12-18.** The lunar Hauler stood still before waking in both runs. After a three-frame
  W tap, `w3` exceeded 0.3 m/s even without a save or load. The same input duration in frames produced different
  speed targets. Forward acceleration contributed to both failures.

  | W tap | Target (m/s) | First speed `w0` (forward) | Speed `w3` (forward) | After braking `w4` |
  |---|---:|---:|---:|---:|
  | After load | 0.264 | 0.250 (0.003) | 0.318 (0.293) | 0.011 |
  | Without saving | 0.398 | 0.030 (0.030) | 0.384 (0.384) | 0.035 |

* **Brake only.** Holding Space instead of tapping W took both rovers off rails with zero target speed. On a cold
  reload `w0` had no speed sample. Speeds at `w1` through `w4` were 0.251, 0.191, 0.110 and 0.005 m/s. At `w1`
  forward speed was only −0.006 m/s. The rover settled 1.5 mm from its starting point. Without saving, speeds
  stayed at or below 0.002 m/s and the final offset was 0.5 mm.
* **Cause of the lunar brake-only transient.** The solver began with zero spring adjustments despite restoring the
  raised joint angles. The lunar Hauler in the lab dropped 68 mm before settling. Saves now keep the actual
  [spring adjustments](integration.md#saving), including partial adjustments. In the stock lab Hauler's
  brake-only regression the raised chassis moved at most 6.4 mm vertically at 0.0188 m/s peak speed, and
  the lowered one 1.6 mm at 0.0041 m/s. The physics step is unchanged. The [native XML snapshot](integration.md#saving)
  keeps the offsets together with the pose and checks their rig layout before restoring them.
* **Native lunar retest, 2026-12-18.** The same saved universe with only `rideOffsets` omitted reached 0.228 m/s
  at `w1`. Restoring all six adjustments gave a maximum recorded speed of 0.032 m/s across the four samples.
  A separate cold start reached 0.040 m/s. Both runs ended 5.6 mm from the mark. The original `saves` W tap
  passed at 0.272 m/s. With the speed governor set to 0.264 m/s, `w3` measured 0.271 m/s after loading and
  0.286 m/s without saving. Keep the 0.3 m/s check because the target from three frames of W can vary.
* **Open on the Earth launch pad.** Start a Hauler on CCSFS LC-39A, hold Space through a full raise and two more
  seconds of settling, release it, wait for parking, then repeat the `saves-brake` wake. The same universe on
  the hard pad reached 0.116 m/s with the adjustment field omitted and 0.160 m/s with it restored, both above
  the exploratory 0.05 m/s check. Final offsets were 3.1 and 14.2 mm respectively. Without saving, `w1` was
  0.003 m/s with 0.2 mm final movement. All six wheels contacted the pad with no chassis contacts, pushes
  or solver faults. The cause of the remaining pad movement is open. Check hard-contact state across loading.

## R19. KSA native stationary surface orbits fail on ten positive-mass stock bodies

* **Reproduce** by launching the standard Moon Buggy in stock Sol on Eris, Haumea, MakemakeComet, Ceres, Pallas,
  Eros, HalleysComet or HaleBoppComet. The native surface launch throws `Cannot construct a UniverseTime from NaN`.
  Vesta and Hygiea read back a different latitude and below ground, then lose the vehicle. Positive-mass 3I_ATLAS
  has a negative sphere of influence and the vehicle leaves it for Sol.
* **Traced**: fresh Moon Buggies placed with nonzero tangential velocity could run their contact and driving checks on
  seven bodies, but native `PhysicsBubble.ApplySurfaceMotion` called `Orbit.CreateFromStateCci` repeatedly with an
  invalid stationary orbital state. The KSA worker stack ended at `Orbit.GetTimeFromPeTo` with NaN time. All seven are
  red, including 469 native error lines across the group. The game was stopped normally when the errors were reported.
* **Next**: a KSA fix for the stationary/radial orbit and the interstellar SOI is required before retesting these native
  limits. The harness now monitors new native update errors, immediately pauses and stops its isolated game on failure,
  and records an invalid native initializer without inserting the failed orbit. See [the 55-body inventory and evidence](terrain-bodies.md#live-results-2026-12-18).

## R24. Limits of driving on a floor in orbit

[Floors in orbit](integration.md#floors-in-orbit) work for the Scout, Surveyor and Moon Buggy inside HOME2. Known gaps:

* **See it**: throw a rover more than about 5 m off the floor. It is left to the game until it is back within reach, and its HUD then
  has no floor to measure speed against: it keeps the last speed on the floor (`rover-hud` in HOME2), also if the rover leaves the drum for good,
  until it is near ground or a floor again.
* A rover on top of another craft that is itself over 100 times its mass and rides on the drum takes that craft as its floor. Not tested.
* At the hub, or with the drum turning so slowly that the floor pulls less than 0.05 m/s2, the rover lies on its body box with its wheels
  through the floor, as every rover did in orbit before.
* **Reset** does nothing there: a checkpoint is a place on a planet.
* Each rover awake there takes 12 substeps far more often than on a pad (4), about 100 to 180 microseconds a step.

**Next**: a checkpoint in the floor's own frame, then Reset can work there.

## R25. A Hauler that has lost a corner can get stuck

* **See it**: `functions`, "out of power while driving". Once, on 2026-12-24, the four-wheeled Hauler stood still at 0.01 m/s with W held
  (0.77 to 1.14 in every other run), also after charging.
* **Where it stood**: on the Moon's flat ground with its nose up. The front left wheel hung in the air, the other three turned with 0.45 to 0.96
  slip, and the body touched something on nearly every step (3,202 contacts, then 5,545; free runs had at most 1,561). One hull-shaped solid was
  in reach; the report does not say whether that is a boulder or the lost corner.
* **How often**: 1 of 28 runs with floors in orbit in the core (10 of `functions`, 18 of its part without the parking and HUD steps), 0 of 26 with the
  core before it (8 and 18). That is too few to tell the two apart. The code for floors in orbit took no step in the
  stuck run (`aloftSteps` 0), so it is probably not the cause, but that is not proven.
* **Next**: record what the obstacle is (`ObstacleGather.Info`) when a wheel turns and the rover does not.

## R26. `functions` fails at the dragged HUD

* **See it**: `functions`, "HUD drag": `h1.rovers.0.drive.hudGrip.0` is 509, above the maximum 215. It failed in every run on 2026-12-24, with floors
  in orbit in the core and with the core before it. The runs above used `--continue-on-error` to get past it.
* **On 2026.12.16.6121** (2026-12-24, 1920 x 1080) the whole scenario passed once, all 261 steps. Why is not known.
* **Next**: find out whether the HUD's place or the limit is out of date. The limit was left as it is.

## R21. A saved telemetry position can carry over the temporary SETTINGS lift

* **Reproduce:** open TELEM and its SETTINGS panel, quit the game while SETTINGS is expanded, then reopen TELEM and
  SETTINGS in a new session. The previous ImGui window position can already include the lift for the expanded panel;
  expanding it again moves the panel higher, potentially over the native orbit readouts.
* **Workaround:** use **Misc > Reset HUD Position** to restore the driving and telemetry HUDs to their default positions,
  or drag telemetry to a clear position. The default position leaves room above the lower-right flight controls.
* **Next:** distinguish the telemetry panel's chosen position from the temporary SETTINGS lift when persisting window
  geometry. Preserve user-dragged positions and the current HUD layout.
* **Files:** `rovers/game/Ui/RoverTelemetryHud.cs` and KSA's ImGui window placement persistence.

## R22. The distance driven keeps growing in flight

* **See it:** drive off a tall crest on Luna and watch `distance` in the saves or the rover service while the rover is more than 5 m up.
* **Known (read from the code, not measured):** `RoverControl.Frame` adds `Latest.ForwardSpeed` times the game time every frame. Above about 5 m no step
  is solved, so the last speed near the ground is added for as long as the flight lasts, also in orbit.
* **Next:** add distance only for steps that are new and have a touching wheel, then compare a jump with `rover.mark`.

## R23. The clock check in flight of `carried` passes or fails by chance

* **See it:** run `carried` a few times. `fClock.clock.measuredPace` must be 60 or more with 100x chosen and nothing holding the clock.
* **Known:** 2026-12-23, six measurements each with and without the change that keeps the HUD on in flight: 38 to 98x and 27 to 91x. No hold
  was active in all but one of them. On the ground and in orbit the same check reads 97x or more.
* **Likely, not proven:** the rocket starts 8 km up and 2 s at 100x is a 200 s fall, enough to reach the ground, so the game steps
  a crash during the measurement.
* **On KSA 2026.12.16.6121** (2026-12-24): twice in two runs the clock was held at 50 ("rover Carried is driving"), as in a run on
  2026.12.7.6067 the night before. A copy of the scenario that starts at 40 km passed all 138 steps, so the ground is the reason.
* **Next:** start it higher (40 km) and measure six times. Keep the limit of 60.

## R27. The `pg-on-tank` stand-in drags its tank and does not drive

* **See it**: `roll` stops at `RollTank.distance` (0.036 m, minimum 50) and `boulder` at `ClimbTank.distance` (0.01 m, minimum 5). Only
  the two front wheels touch; the two small wheels on the tank's skin carry nothing and the tank's tail lies on the ground.
* **Not from KSA 2026.12.16.6121**: the tank's XML, the game's physics library and its contact code are the same as in 6067. On 2026-12-16
  the craft already dragged its tail: 38.5 of 50 m in `roll`, 0.07 m/s in `pullaway`, although `boulder` still passed with 7.4 m.
  Which of our changes since then took the rest of the pull is not known. The real Tank Crawler drives (66 m in `moon7`).
* The other parts of both scenarios were run on 2026-12-24 from copies without this craft, see [game tests](../game-tests.md).
* **Next**: give the stand-in rear wheels that reach the ground in `tests/game/make-part-vehicles.py`, then run both scenarios.

## R28. `moon7` compares the Tank Crawler with an old lab figure

* **See it**: the last check, `tp.rovers.0.drive.speed`, is 4.863 m/s against 2.92 to 4.38 (3.65 m/s, 20 % either way). All seven
  rovers drive their 50 m before it.
* **Known**: 3.65 m/s is the lab's figure of 2026-12-16. `rovers-lab slip` gave 5.00 m/s for the same case on 2026-12-24, 3 % from the
  game. The rover's defaults changed on 2026-12-20; the game did not change here.
* **Next**: the owner decides on the new figure (`LAB_TANK_8S` in `tests/game/make-batch-c.py`). The limit was left as it is.

## R29. In `collide` nothing breaks at 25 m/s any more

* **See it**: `ramPieces.count` is 1, minimum 2, in four of four runs on 2026-12-24. The rovers hit and tumble, whole. At 30 m/s the
  rammer breaks and every step passes; at 40 m/s it is destroyed at once.
* **Known**: on 2026-12-16 it broke in the four recorded runs at 24.4 to 24.9 m/s. The game's strength and contact code is the same in 6067 and 6121, and the
  part models and colliders were reworked in between (2026-12-19 and 20), so these are the likely cause. Not proven.
* **Next**: the owner decides whether rovers may be this tough. Then set the speed or the parts' strength.

# Not proven yet

The 100% default for **Grip at speed** matches the previous 5× maximum. The [cornering checks](testing.md#checking-cornering)
measure slip and course change. Compare 50%, 100% and 200% on the same lunar route with the same rover and
driver aids. Keep **Steering at speed** at 100% when comparing grip settings,
then try 125% with grip fixed to compare tighter assisted turns. Record speed, steering feel and recovery after releasing the wheel.
With steering assistance off, full lock at 12 m/s can still spin the Moon Buggy around.

| No. | What | Next |
|---|---|---|
| R7 | Frame cost: five driving rovers cost 0.53 ms in the last `perf` run, 0.41 to 0.44 before; the run without rovers was slower too | run `perf` three times with `--profile perf` on a quiet PC; compare before and after 4d18905, which makes the game rebuild the rover's collision shape while wheels move |
| R8 | A piece broken off with its core and wheels driving on by itself (P8, P9): the one in `collide` moved 0.03 m | a set-up that cuts a rover in two on purpose, then keys to the piece with the core |
| R9 | No contact missed at every speed (P3): proven to 7.3 m/s over Moon boulders and 19 m/s on Earth | `boulderfield` at 10, 15 and 20 m/s |
| R11 | OutOfOptions' parts in a game without its code: read from the game's sources (unknown elements are skipped), never run | a test game with the XML and meshes only |
| R12 | The fallback to the game's own physics after ten failed solver steps: unit logic only | a harness command that makes the solver fail |
| R15 | The parked Dune Runner wakes when pushed. At 9% throttle it moved 46 mm with one pusher and 11 mm with two opposing pushers, below the 100 mm check. At 32% with one pusher it moved 192 mm. All three tests had finite motion, intact craft and zero fallbacks. | Repeat [`parked` and `pinched`](../../../ooo-launch-complex/docs/game-tests.md#proving-grounds-stress-drives) at 9% and compare push force with the target's brake and soil forces to establish expected displacement. |
| R16 | [`drive`](../game-tests.md) injects movement through KSA's `Program.OnKey` with the default bindings. The OS focus event, typing and custom movement bindings still need a live check. | Remap Forward and hold it through a HUD click. Switch away from the game, release it, then return. The set speed should stop changing. Type the rebound key in a text box and check that driving resumes only on a fresh press outside it. |
| R20 | [Assisted cornering](physics.md#cornering-on-soil) is checked on level ground. The preset cannot predict the remaining side force during heavy braking or on a side slope. A fast Dune Runner on Luna still needs room to turn. | Repeat [the turn and recovery check](testing.md#checking-cornering) on a cross slope under power and braking. Record ground track and the angle of motion relative to the nose. |

# Postponed work

* **Wheel dust.** The planned dust through the game's particle emitters, at most 8 puffs, remains postponed. Blasto's
  surface dust is the example to follow. Tire tracks now have their own bounded instanced pass, with a player budget in
  the Rover window ([integration](integration.md) "Looks").
* **Tire-track visibility.** The visual marks follow solved soil contact. Native terrain can disagree with the physics
  height grid, especially at steep or coarse terrain edges. The shallow projection may fade there and dense vegetation
  can obscure it, as in the Earth scene. Buildings and deferred vehicle meshes are masked out. The effect is visible
  in the main flight viewport; secondary inspection cameras do not draw the marks. Older saves without a tire sidecar
  begin with an empty history. Relief is a shading effect. It cannot change the silhouette at grazing angles.
  The first 2 to 5 cm of travel after each strip boundary suppress stationary jitter. Check `tire-tracks-creep`
  for delayed marks or shifting wear on Surveyor. With a limit below the number of active wheels, older
  tips can be evicted before they finish. Older rolling strips can pick a different wear pattern after
  this update because the texture now follows the strip start. The saved geometry stays intact.
  Short bars can overlap or soften where wear variants meet. An isolated spin pit projects up to 25 cm from
  its contact plane to tolerate terrain detail changes. It can still fade if the rendered terrain moves farther.
  Older unsigned marks cannot distinguish wheelspin from braking. Overlapping front and rear strips multiply
  their shading, so retracing a path can deepen the contrast. Check
  `tire-tracks-lighting` close-ups and the turn in `tire-tracks` when tuning this. If repeated passes become
  too pronounced, compare the overlap against a single wheel before changing the global strength.
* **The final art pass** over all rover parts ([plan](../plans/rovers.md) Task 25, [art](../../../ooo-rovers/docs/rovers/art.md)), on hold at the owner's wish until
  the functions were done. Open in it: judge the wear in the game, which must stay light (B7); the Rover Bucket Seat has no reference
  photograph, which the [constitution](../../AGENTS.md) (article 9) asks for.
* **Pictures for the listing**: `mod-listings/` has no rover pictures yet. Shot lists `rovers`, `seats` and `soft-wheels` are a start.
* **Coil springs and tie rods** are aimed but do not stretch (D6): a part's matrix cannot stretch along a tilted axis. It would need
  coils made of several sub-parts.

* **Rover sounds** ([sounds](sounds.md)) were checked by measurement and by their running channels. The deeper motor mix was also reviewed with a rendered drive. Check its balance from the driving camera on Earth and Luna.
  Listen to `tools/make-sounds.py --demo`, then drive; loudness and thresholds are the constants of `SoundMix`. A hit that breaks off a rover's last wheel is not heard.

# Looks like a fault, is none

* A Surveyor climbing a rock taller than itself rolls over at 58 to 60 degrees, its own tipping angle. Judged right physics; why and
  where is in [game tests](../game-tests.md), `moon7`.
* A rover without a crew takes no keys out of comms range: the game's rule (D13).
* Soft wheels flatten a little at the hub at Earth weight: accepted by the owner (D8).
* Wheels that look buried or floating on slopes: G1 in the [overview](../known-issues.md).
