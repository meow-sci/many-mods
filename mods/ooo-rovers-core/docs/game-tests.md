---
type: Test Guide
title: Testing OutOfOptions in the game
description: How to verify the standalone rover provider, its game-free simulation and KSA adapter, and run its scenarios and shot lists.
tags: [testing, harness, ooo-rovers-core]
status: stable
---

# Running the checks

Run from the repository root using the [pinned game assemblies](../../../build/ksa-game-assemblies.env).

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet build mods/ooo-rovers/OutOfAlignmentRovers.slnx -c Release
dotnet run -c Release --no-build --project mods/ooo-rovers-core/tests/OutOfOptions.Rovers.Game.Tests
dotnet run -c Release --no-build --project mods/ooo-rovers-core/tests/OutOfOptions.Rovers.Physics.Tests
python mods/ooo-rovers-core/tools/check-stage.py artifacts/stage/ooo-rovers-core
python mods/ooo-rovers/tools/check-parts.py
```

The physics suite can take several minutes. Keep recorded red checks in [rover issues](rovers/known-issues.md).
To reproduce the long-step overload stress test independently, filter the physics runner with
`-- Absurd_mass_and_long_steps_stay_sane`. The Ubuntu CI failure on 18 December 2026 reached 155.49 m/s
with 17 rejected steps in the 50 t / 1/20 s case. The finer minimum contact resolution passed on Ubuntu and Windows
with 2.7 m/s peak speed and zero rejected steps, using the original thresholds. The next Ubuntu run exposed a 1 kg craft at 1/20 s exceeding the 20 m/s limit. Consistent scaling of actuator effort and contact damping with the clamped moving-part mass, and finer contact resolution at rim-stiffening loads, brought all six mass/step combinations within the original limits.

## Run in KSA

The [harness guide](../../../harness/docs/HARNESS.md) covers prerequisites and profiles. The
[OutOfOptions harness layer](../ksa-agent.json) supplies rover test craft. Use a dedicated
instance, and deploy the current Release stage when restarting it.

```sh
dotnet build harness/Harness.slnx -c Release
harness/ksa-agent --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core launch --build
harness/ksa-agent --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core run smoke
harness/ksa-agent --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core run standalone-catalogue
harness/ksa-agent --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core run parts
harness/ksa-agent --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core run drive
harness/ksa-agent --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core stop
```

On Windows use `harness\ksa-agent.cmd`. Format-check a scenario offline with `run <name> --check`.
Run `scaled-running-gear` in a fresh OutOfOptions-only instance. It resizes a wheel in the native editor, checks half-size
geometry and mass plus undo and redo, then enlarges the Moon Buggy's four wheels, motors and suspensions independently
to 1.5×. It checks the virtual launch bounds, native Earth launch, drive and braking, and repeats with the saved craft
on Luna. The physics and pose suites also test scales of 0.5, 1.5 and 2 with corner and rocker-bogie rigs.
Run `scaled-rocker-bogie` to verify independent mixed scaling in the live six-wheel Surveyor: 1.5× rocker-bogie
links, 0.75× motors and 2× wheels, with native launch, articulated contact, turning, reverse and braking on Luna.
On 2026-12-19, the Moon Buggy's 0.818 m wheel diameter became 1.227 m, its rated motor torque rose from 160 to
540 N·m, and its expanded launch minimum changed from −0.569 m to −0.8535 m. It drove 15.14 m on Earth and
20.05 m on Luna. The mixed-scale Surveyor reached six contacts and drove 18.86 m on Luna. Both retained all parts
with zero solver failures, exceptions, fallbacks, native recoveries or handoff rejections. All 152 physics and 105 adapter
tests passed.
Run `freecam-keys` to check real key dispatch and held-key cleanup when entering and leaving Free camera mode.
It passed all 64 steps on KSA 2026.12.7.6067 with Pre Game also loaded. Run `editor-arrow` for the editor and
motor-detail setup. Capture the editor window using desktop window capture (the native screenshot command is unavailable
in that scene) and check that the arrow stops at the edge of an overlapping part-detail window.
The asset-only wheel and open-seat fixtures use a separate instance and [fixture config](../ksa-agent.fixture.json):

```sh
harness/ksa-agent --config mods/ooo-rovers-core/ksa-agent.fixture.json --instance ooo-rovers-core-fixture launch --build
harness/ksa-agent --config mods/ooo-rovers-core/ksa-agent.fixture.json --instance ooo-rovers-core-fixture run sample-wheel
harness/ksa-agent --config mods/ooo-rovers-core/ksa-agent.fixture.json --instance ooo-rovers-core-fixture run open-seats
harness/ksa-agent --config mods/ooo-rovers-core/ksa-agent.fixture.json --instance ooo-rovers-core-fixture run sample-sounds
harness/ksa-agent --config mods/ooo-rovers-core/ksa-agent.fixture.json --instance ooo-rovers-core-fixture stop
```

The core-only scenario verifies startup with an empty catalogue using `--mod ooo-rovers-core`. Run `standalone-catalogue` and `native-rover-templates` with `--config mods/ooo-rovers-core/ksa-agent.native.json` on a fresh instance. Before spawning anything, check `call vehicle.saves` and `call editor.state` without requesting a refresh. Expect all nine IDs exactly once, in `ooo-rovers-<Id>` folders. No harness layer should seed the official rovers. Restart to check that matching files stay current, changed template files refresh and same-named saves in other folders survive first install. A separate `independent-prebuilt` scenario uses `--config mods/ooo-rovers-core/ksa-agent.independent.json`; build the generated testing pack with `python mods/ooo-rovers-core/tests/game/make-independent-pack.py` before deploying. It declares distinct part IDs, an arbitrary craft directory, a valid design and an unavailable design with no official pack present. The combined `shared-provider-catalogue` scenario
checks their names plus the three cart designs.

2026-12-19 package split validation: all 152 physics checks and 106 adapter checks passed. In KSA 2026.12.7.6067, core-only started with zero designs, the official asset pack offered seven native designs with no instance vehicle folder, and the independent fixture completed all 18 steps with four driven, grounded wheels. The standalone build workflow verified replacement confirmation and undo. The stock six-wheel build reached six contacts on Luna and the driving course completed with zero solver fallbacks when allowed sufficient wall-clock time; the game-time course limits and assertions stayed the same.

The 2026-12-20 consolidated rover model revision was verified on KSA 2026.12.7.6067 with the official rover asset pack. The `parts` scenario passed 55/55 steps across seven assemblies. `standalone-catalogue` passed 53 required steps and `stock-moon-launch` passed 22 required steps, including driving and braking the updated Moon Buggy on Luna with all 18 parts intact. Each of the latter scenarios reported an optional `editor.exit` miss because the editor was already closed. The staged core meshes also passed eight upright native studio captures.

The reset-range change was verified on KSA 2026.12.7.6067. All 152 physics and 107 adapter checks passed. The mouse-driven reset scenario passed 94/94 steps, including a 50 m lift and 50 m forward move (50.6 m radar altitude with all 18 parts intact), and the paused solver-off reset passed 33/33 steps.

The [ooo-launch-complex guide](../../ooo-launch-complex/docs/game-tests.md) lists scenarios needing both mods (including the Jazzy proving grounds,
rover editor assembly and shared camera layout). Use `--mod ooo-rovers-core,ooo-launch-complex` for those.
Out of Power Systems is an optional, independent asset package with [its own checks](../../ooo-electrics/docs/game-tests.md).

## Custom rover saves

Run `native-rover-defaults` and `custom-rover-saves` in flight with the core and official parts, both normally and after preloading
KSA's serializers. For the latter, start a fresh process with the bridge first in the manifest.

```powershell
$env:KSA_AGENT_PRELOAD_SAVE_SERIALIZERS = "1"
harness\ksa-agent.cmd --mod ooo-rovers-core,ooo-rovers --instance rover-saves launch --build
Remove-Item Env:KSA_AGENT_PRELOAD_SAVE_SERIALIZERS
harness\ksa-agent.cmd --mod ooo-rovers-core,ooo-rovers --instance rover-saves run native-rover-defaults
harness\ksa-agent.cmd --mod ooo-rovers-core,ooo-rovers --instance rover-saves run custom-rover-saves
python mods/ooo-rovers-core/tests/game/custom-rover-schemas.py --instance rover-saves
harness\ksa-agent.cmd --instance rover-saves stop
```

Check for `preloaded KSA` in `.harness/runs/rover-saves.stdout.log`. The provider reports nine part XML
hooks in this configuration and seven on a clean launch. Before the fix, preloading reproduced #64 at the first
`editor.save` with just the 3,750 N·m edit. A wheel-only change also broke `game.save`.

`native-rover-defaults` checks TRAC and STEER on all nine designs, edits every Moon Buggy field, exercises undo, redo and reset,
then reloads and launches a saved Moon Buggy. It changes the flight controls, saves and loads the game,
then opens the flown vehicle in the editor and exports its original launch defaults.

Run `native-rover-layouts` for the Plank and Scout. It saves and reloads the pair twice with an immediate
resave, then checks both restored poses and their separate drive modes. In the 25-step KSA 6121 run the
stock panel root had four steering angles and no suspension coordinates. The Scout had six steering
angles and three coordinates, including the shared rocker differential. With the launch complex loaded,
`shared-provider-catalogue` (38), `rover-aids-hud` (267) and `tire-tracks` (67) also passed.

With the level 1 buggy presets, all 157 steps of `native-rover-defaults` passed. Open each design in a
fresh editor to check its core. A second load in the same editor adds a loose group and leaves the
first vehicle's core selected.

The Python check needs the scenario's `pg-custom-rovers` save. It creates a separate game, mixes schema 1
and future motor and wheel data, and adds newer sub-part, core and game records. It checks applied defaults,
retained extension XML and the absence of a vehicle JSON sidecar after overwrite. A second vehicle
checks exact speed values, a malformed assist level and a mismatched suspension layout.

On KSA 6121 (2026-12-30), `native-rover-defaults` (109), `custom-rover-saves` (82) and `save` (34)
passed with both startup orders. A cold process restored Spin, TRAC 3, STEER 1, power off, ride height
0.25 and one pose. The source and exported designs both contained Sticky and Crab launch defaults,
a 4.5 m/s limit and no game record. The game save contained both types of record and only one rover
sidecar, the compressed tire marks.

On KSA 6121 (2026-12-27), all 82 steps and the schema check passed on normal startup and with both
serializers preloaded. The two Earth Bajas retained 3,750 and 5,000 N·m on their first motors, different
wheel settings and separate Sticky and Car modes. `save`, `saves`, `saves-brake`, `motor-settings` and
`motor-overdrive` passed with preloading. The headless runs passed 122 adapter and 160 physics checks.
With Spacecat Spiff also installed and both caches preloaded, the 82 rover steps and Spiff's 39-step
`saves` scenario passed in the same process. Both mods extend the same XML serializer getters.

## Motor overdrive

Run `motor-settings` for the existing cruise governor and speed-change ramp, `motor-overdrive-ui` for the stock motor
part popup in the editor and flight, and `motor-overdrive` for boosted torque/RPM, independent wheel cap, battery draw,
braking, zero power and a game round trip. `motor-overdrive-speed` verifies road speed above the rated cruise on Earth and Luna, and `motor-overdrive-pan` verifies native driving and braking with the low-gravity traction aid. The combined `rover-wheel-controls`, `rover-wheel-configurations` and
`rover-telemetry` scenarios exercise the shared wheel and telemetry controls. The physics suite's overdrive tests also
check all four motor curves, mixed motor sizes after part loss and the assisted Pan course at the maximum boosts.

Run `rover-torque-help` with TELEM closed on a fresh launch. It sets a 50% cap on the Moon Buggy's first wheel,
opens SETTINGS and hovers over **TORQUE CAP**. Check the `torque-cap-help` screenshot for the gold lamp
and a tooltip explaining how to restore full torque with a right-click.

Run `rover-steering-rate` on a fresh instance with the official rover asset pack. It operates the real TRQ and STR
sliders, verifies the shared lock, scroll and right-click reset, disables STEER and sends the A/D movement keys,
then saves and reloads independent rates of 50%, 100%, 0% and 0%. The six-wheel Surveyor checks linked rates across
both rows and the fixed middle wheels. The physics suite checks rate scaling, both steering directions, recentering,
zero-rate hold, unchanged target angles and steering a wheel without a motor.
On 2026-12-21 (local time), KSA 2026.12.7.6067 and StarMap 0.5.4 passed all 139 scenario steps,
all 153 physics checks and all 109 adapter checks. The live A/D test recorded zero solver fallbacks and exceptions.

## Driver-aid HUD

Run `rover-aids-hud` with the launch complex and official pack. It cycles both HUD levels, checks the Moon Buggy starts
at 1/1 and advances to 2/2, selects levels on Drive, toggles HOLD and checks the gold intervention dots. It also covers Shift bypass,
HUD resizing, 720p, switching vehicles and reloading different levels per rover. The three bars on the right show
saved strength even during bypass. `rover.aidsHud` returns `buttons[i].level` and the first two `menu` entries
contain the four segment rectangles in level order. `rover.window` sets `tractionLevel` and `steeringLevel`.
`rover.drive` defaults to the rover's settings. Course legs keep full assist for historical comparisons.
Both accept explicit `tractionLevel` and `steeringLevel` values from 0 to 3.

The assist HUD test sets a 12 m/s² speed ramp before pressing W, starts the steering check
at 10 m/s, and holds the brakes during the parked vehicle switch. These inputs keep the
interventions repeatable when traction differs between natural ground and the proving ground.
A light pullaway can miss TRAC on a single frame, and HOLD can still be slowing the rover
after a zero-speed request. On KSA 6121 all 279 steps passed both standalone and with Launch
Complex. The steering-rate and Shift pullaway checks also passed.

The lunar Moon Buggy reached 82% peak slip under W and 95% under Shift+W. With TRAC 2, the front-steering MoonBuggy at 6 m/s on Luna
turned right for three seconds then drove straight for three. It finished 20.74 m south of its
starting latitude at 5.97 m/s with STEER 2, compared with 15.14 m at 5.99 m/s with STEER 3.
STEER 1 gave more slip and finished at 4.56 m/s. Off finished at 2.79 m/s. All four runs kept
all 18 parts and recorded zero solver failures or fallbacks.

Run `rover-spin-shortcuts` for real J/L and mouse-button
equivalence, opposing and overlapping input, release on pause, hiding the HUD or switching vehicles, and the fourth-row RESET.
`drive`, `rover-hud-scale`, `rover-hotkeys`, `rover-telemetry`, `rover-crab-assist` and `rover-hud-vehicle-reset` cover the surrounding controls and geometry.
`rover-hotkeys` also checks that the cube, info and power icon centers align in the top row and that the cube toggles native ground-clutter collider drawing in both directions. The 61-step scenario passed with the new layout.

## Wheel dust

Run `wheel-dust` with the official rover asset pack and a fresh isolated high-profile game instance. Deploy the current Release build before launch, and verify the installed provider assembly matches the staged assembly. The scenario drives a Moon Buggy on Luna and Dune Runner on Earth, captures the soil effects from two camera angles, checks parked/airborne/zero-amount/disabled states and opens the Visual effects section. Compare the images for small grains and fine dust wakes and verify the report has no physics fallbacks. Run `wheel-dust-perf` in the 1920×1080 uncapped perf profile. It compares the same paused Earth camera with full dust, grit only and disabled, then measures repeated full-throttle active driving in off/on/on/off order. Local KSA 2026.12.7.6067, RTX 5090, 1920×1080, uncapped: paused medians were 3.201/3.211 ms with both layers, 2.893/2.877 ms with grit only, and 2.838/2.831 ms disabled. Active drive off/on/on/off medians were 3.016/3.620/3.612/3.039 ms. The active runs cover differing travel distances because frame samples are wall-clock based. Lifecycle checks confirmed zero new samples and emissions when disabled or the amount is zero, no airborne emission and complete parked retirement; solver fault/fallback counters remained zero.

## Rover sounds

Run `rover-sounds` with the official rover asset pack. It reads the running channels, not the speakers, so it works with the volume at 0:
silence at rest, a note and loudness that rise with speed on Earth, channels that end on stop, pause and removal, wheel hits from a
drop, crunches and scraping from a chassis-first slide at 12 m/s, and driving and drops on Luna through the airless filter. Run `rover-sounds-perf`
in the uncapped perf profile for the cost with five rovers in earshot. `peakWheelHit`, `peakChassisHit` and `peakScrape` of
`rover.sound` are the raw values behind the thresholds in `SoundMix`. How the sounds are liked needs ears: `tools/make-sounds.py --demo`
mixes a drive, and a normal game does the rest.

`sample-sounds` covers parts that name their own sounds. It needs the [fixture config](../ksa-agent.fixture.json), which deploys the sample mod.

On KSA 2026.12.16.6121, `rover-sounds` passed with the deeper motor mix. Moon Buggy's left motor
rose from 96 to 279 Hz on Earth and reached 304 Hz on Luna. The 126 adapter tests passed.
`tools/make-sounds.py --check` verifies the strongest partial and low-frequency energy of both
decoded loops along with the seams, loudness and peaks of the full set.

The Moon Buggy crash uses an explicit inverted placement 3 m above terrain, moving north at 12 m/s
and down at 3 m/s. Wheel-first drops can trigger only the light crunch. The direct impact registered
6.88 m/s standalone and 7.30 m/s with Launch Complex, with four heavy crunches and zero fallbacks
in each run on KSA 6121.

The sample Scout registered wheel hits but zero chassis impulse in two runs of the 5 m drop at
20 m/s. At 8 m and 25 m/s, `sample-sounds` registered a 2.91 m/s chassis hit and played
`SampleDrum`. Check `peakChassisHit` before `lastCrunch` so a missed impact can be distinguished
from a sound lookup failure.

Verified 2026-12-22 on KSA 2026.12.7.6067: `rover-sounds` and `rover-sounds-perf` pass. `sample-sounds` passes too. A part with an unknown
`Ref` was refused at load, and one with `Volume="7"` kept the default sound with one log line (tried by hand, not in the sample mod). `consolidated-rover-window` passes with the added
section except its `hidden.pageWidth` check, in a 964 x 660 game window where the rover window opened narrower than its page's
least width. Run it at 1920 x 1080 to judge that check.

## Tire tracks

Run `tire-tracks-settings` in a fresh harness instance without `ooo-rovers-core/tire-tracks.json`. It checks the default
2048 marks, opens the World page of the actual console-skinned OutOfOptions window, adjusts the slider by pointer to 8192, 0 and a
chosen intermediate value, and takes UI screenshots. After the last edit, compare the saved `Count` in that
instance's settings file with `chosen.limit` in the scenario report. Stop and relaunch that same instance,
then call `rover.tireTracks` to check the exact chosen limit was retained.

Run `tire-tracks-creep` with the rover pack in a high-profile instance. Surveyor drives on Mars at a
0.7 m/s target. The scenario clears the history in motion and checks the first six short strips and their
growth before any new entries appear. Compare the first, extended and joined views for a tip following the
wheel, stable wear and no long gaps. On build 6121 all six strips were visible at 0.23 s (mean 0.15 m)
and grew to a mean 0.31 m after another 0.20 s. The joined view contained 18 strips.

Run `tire-tracks` for loaded wheel contact, straight and turned strips, global cap reduction, airborne breaks, a second
terrain body, save-load persistence and count-zero behavior. Run `tire-tracks-perf` with the perf profile. Four real rovers
fill the global 2048-segment cap. A matched paused-camera off/on/off comparison gates the draw only, then samples
KSA's native CPU/GPU profiler and managed allocations. The complete disable is checked separately.
Run `tire-tracks-capacity` with the perf profile to measure real strip lengths at 1× simulation speed, then
accumulate 8192 strips by driving four rovers at 8×. Compare 8192 and 2048 in the same scene, including the camera
outside the draw distance, a second body and global eviction. All mark counts remain bounded.

Run `tire-tracks-save` with the perf profile for real 8192-, 2048- and 512-entry sidecars, a single history on Luna
and Mars, the body-fixed projection before/after save load, window render-target recreation, smaller
restore cap, full disable and overwriting supported history with a fresh empty save. The scenario leaves a source
save named `ooo-rovers-core-tracks-8192`. On that same dedicated harness instance run:

```sh
python mods/ooo-rovers-core/tests/game/tire-track-sidecar-faults.py --instance ooo-rovers-core-tracks
```

That exercise creates fresh named fixtures inside the harness save directory, corrupts or removes only their
sidecars, and verifies that native load continues. It also rewrites an unsupported newer schema, then performs
a native overwrite to prove the bounded original sidecar survives byte for byte. The source save is untouched.
The hand-off to a fresh process is checked by launching that instance with `--load ooo-rovers-core-tracks-8192` and
reading `rover.tireTracks` after game startup. The active user limit determines the restored count.

Run `tire-tracks-slip` in a high-profile instance. A Moon Buggy launches, slides and brakes with assists off.
The three detail views use the strongest retained spin, sideways slip and skid on the controlled body.
Check that acceleration roughens the rut, sliding shifts the bank and braking draws long streaks. With three
wheels locked, the fourth digs a single pit. After reload the harness moves the buggy away to expose it.
`rover.tireTracks` reports `spinBack`, `slideBack`, `skidBack` and `pitBack` for `rover.inspectTrack` (−1 if absent).
Headless tests cover stationary jitter, mirrored axles, distance weighting, pit rearming, old unsigned saves
and signed motion after reload. The `aids` flag on a scripted leg defaults to all assists as before.

For the lighting comparisons, start a fresh high-profile instance and run `tire-tracks-lighting` followed by
`tire-tracks-mars-lighting`. Preserve the parked rover and its marks between shots. The scenarios temporarily turn
off native probe and crew warp-stop alerts while advancing the test simulation's light angle, then restore them.
The Mars scene uses the tested terrain at 18° N, 77° E. The camera and tire marks are shared across lighting views.
The lighting runs check that the retained history uses all five variants (`rover.tireTracks.wearVariants`).
In the 9° macro and 18° detail shots, check for crumbled edges, uneven crests, gaps, scattered grains and
a quieter pressed floor. The small shadows should turn with the light. The adapter test `Wear` verifies
that a 512-strip straight path uses all five cells and resolves the same cell for each strip after a sidecar round trip.
The adapter test `Gravity` checks a light wheel under lunar and Martian gravity, the small-body cap, full load
and invalid inputs. In the paused higher-sun scene, use `call rover.inspectTrack back=34 height=1.27 behind=2.9 side=0.85 fov=45`
for both wheel paths. Check the depression remains visible between tread bars as the trail recedes, with the
original wear patches still visible. Repeat on Mars and in the lower sun views.
With the granular atlas and slip enabled, the 1920 × 1080 wide perf trial had 2048 visible marks.
The paused pass averaged 0.0668 ms CPU and 0.0152 ms GPU, with zero managed allocations in the two
track profiler rows. Close-ups sample extra slopes and cover more pixels, so profile them separately
when investigating fill cost.

The detail shots use `rover.inspectTrack` to aim the free camera at a retained strip on the controlled vehicle's body.
With time paused, try `call rover.inspectTrack back=34 height=1.2 behind=1.5 side=1.2 fov=18`. The newest strip
is 0. Offsets are metres in its local frame. Restore `camera.mode mode=Orbit` before driving. Check for a lit lip,
dark inner wall, a change of shading with the sun and tread continuity through turns. To compare builds, save
each paused scene and load the same save before calling the camera command on each build. Use `window.set` with
`framebufferWidth=2560 framebufferHeight=1440` and a scale-1 shot for high resolution. Scale 2 gave black Mars
terrain in the original renderer on build 6121.

On 2026-12-29, before the low-gravity depth adjustment, the worn tread shader passed the 61 Luna and 67 Mars lighting scenario steps on KSA 6121.
The four-rover performance scenario passed 75 steps with 2048 visible strips. The profiler reported
0.0619 ms CPU, 0.0143 ms GPU and zero managed bytes per frame for the track pass on an RTX 5090.
Those figures describe the 1920 × 1080 wide view. A wheel filling the screen shades many more pixels.

## KSA 2026.12.16.6121 (2026-12-24)

72 of the 79 scenarios pass. `rover-telemetry`, `sample-sounds` and `mars-baja-ridge` failed once and passed when run again; the native recovery
scenarios ran on a build with `RECOVERY_TEST`. The arrow in `editor-arrow` was not looked at, which needs a desktop capture. Offline: 160 of 160 physics checks,
121 of 121 adapter checks, stage check. `signal` covers the new rule that a crewless rover without signal takes no keys.
`standalone-catalogue` expects 27 patched methods since the rover sounds came (2026-12-22).

Seven stop at a check, none because of this game version as far as is known ([rover issues](rovers/known-issues.md)):
`roll` and `boulder` at the `pg-on-tank` stand-in (R27; copies without it passed 90 and 67 steps), `moon7` at the Tank Crawler's
lab figure (R28), `collide` because nothing breaks at 25 m/s (R29), `stand` at its step time (R14), `crew` at the hub travel (R4) and
`carried` at the clock check (R23).

## Verification history

On 2026-12-18 tire tracks built in Release with zero warnings or errors. Stage and part checks, all 94 game-free
adapter checks (including the four tire-track tests) and all 148 physics checks passed. Native KSA 2026.12.7.6067,
StarMap 0.5.4, standalone OutOfOptions:

* Before persistent history was implemented, `tire-tracks` passed 63/63. Real Luna wheels emitted 116 straight strips, then 201 after turning. The smaller cap
  retained 48. The 25 m airborne reposition added no strip, the second body drew 129 visible segments, a save
  load cleared all retained marks, and limit zero recorded no collections, draws or uploads.
* Four live Luna rovers generated 2,648 strips, retained 2,048, and completed over 24,000 successful solver steps
  with no solver faults, throws or fallbacks. The initial performance run's Surface camera looked into space.
  After switching the same paused scene to a Chase camera, all 2,048 strips were visible and all 41 remaining
  performance steps passed. The 1920×1080 perf profile with vsync off measured 2.136 / 2.153 / 2.134 ms mean
  frame times (off/on/off), and 2.796 / 2.845 / 2.792 ms at the 95th percentile. With every strip visible,
  each frame used one draw and one upload (163,840 bytes). KSA's profiler measured 0.1004 ms CPU for the pass,
  0.0007 ms for paused sampling and 0.0127 ms GPU, with zero managed allocation per frame in both CPU rows.
  The scenario now selects that Chase camera.
* High-graphics native 1920×1080 matched lighting shots kept 152 visible Luna strips at sun elevations 55.0°,
  22.8° and near the terminator. The first warp was interrupted by native crew alerts. The remaining advance
  completed after temporarily disabling those warp stops in the test instance. Mars's two captures passed
  all 24 checks with the same 164 visible strips at 67.9° and 19.2°. The revised lighting scenarios include
  the runtime alert settings and restoration; those revised scripts were syntax-checked after the native run.
* At approximately 6.8° on Luna, matched on/off screenshots showed 20,663 of 2,073,600 pixels darken by at
  least 2 of 255 luminance levels and 5,683 darken by at least 5, with a maximum reduction of 16. No pixel
  brightened by 2. In the track region 15,586 darkened by at least 2, while an adjacent untouched ground region
  did not change at all. The marks remain visible when the underlying terrain is dimly lit.
* The capacity trial's first high-warp drive generated 4,430 marks after several rovers met rocks. A second real
  drive returned the stalled rovers to nearby positions without clearing old marks, reaching 9,073 emitted
  (8,145.4 m of strips), 8,192 retained (7,396.1 m) and 8,191 visible. All 109 measurement/behavior steps passed.
  Four rovers completed 149,018 successful solver steps with no solver faults, throws or fallbacks. At the same
  camera, off/on/off mean frame timings were 2.156/2.201/2.149 ms for 8192 and 2.149/2.169/2.161 ms for 2048.
  CPU/GPU profiler costs were 0.3667/0.0460 ms and 0.0940/0.0160 ms. Both had zero managed allocations and exactly
  one indexed draw and upload per rendered frame. A distant camera kept all 8192 marks with no draw; on Mars,
  100 new strips displaced older Luna entries while the shared 2048 cap was unchanged. Disable released all GPU
  buffer payload and recorded no sampling or draws. Native diagnostics measured 851,968 B ring, 655,360 B CPU
  instance staging and 1,310,888 B GPU buffer payload (including geometry), about 2.69 MiB combined.
* The subsequent precomputed-basis and float-matrix optimization was compared against the previous packing math
  in one paused native scene. All 121 checks passed, with 8192 visible for both paths. CPU profiler pass time
  was 0.3649/0.2323/0.3662 ms for previous/optimized/previous packing, a 36% reduction. GPU remained
  0.0398/0.0404/0.0374 ms. At 1316 visible, CPU dropped from 0.2545 to 0.1899 ms; at 8192 retained and zero
  visible, it dropped from 0.0602 to 0.0231 ms. Managed allocations stayed zero and the ring payload was unchanged.
  Same-camera full-resolution RGB comparison found 2,073,499 of 2,073,600 pixels identical, 100 differing by
  one level and one differing by two levels, with no larger differences. The comparison-only branch was removed
  from the normal build. Six tire-track headless tests pass, including the allocation-free 8192 wrap and
  camera-relative transform precision below 0.1 mm at 160 m.
* Persistence passed the initial 165-step native trial. Four rovers produced 8192 retained strips with a later
  curved trail on Mars. The final lossless, byte-column gzip format was retested using the exact same native
  history, with all 109 save/load, projection, window-resize and cap checks passing. Both native save/load and
  a fresh KSA process restored 8192 strips, their exact summed length (7122.914675 m), and exactly 158 visible
  marks on Mars and 7967 on Luna in the same cameras. At 512, 2048 and 8192 marks the native-written files were
  21,785 / 87,239 / 342,326 bytes, with sidecar save times 2.2 / 9.5 / 19.7 ms. The final format reduced the
  full native history from 490,938 to 342,326 bytes compared with the first record layout and preserved every
  stored bit. The full in-session load took 10.6 ms, cold startup 24.6 ms, and a 512-cap restore 4.3 ms.
  Paused same-view render diagnostics averaged 0.2201 ms before save and 0.2217 ms after load at 7967 visible,
  one draw and upload per render frame. The original 1920×1080 terrain returned after a real 1280×720 window
  resize. The disabled load allocated no GPU buffers, reenabling had no old marks, and overwriting with an
  empty history wrote 38 bytes. The fault script passed native truncated, missing and newer-version cases,
  including a byte-identical unsupported sidecar after a native save overwrite. All 102 game-free adapter
  tests, including the five lossless persistence checks, passed. Release build, payload and part checks passed.
* After increasing the fresh-install default to 2048, `tire-tracks-settings` passed 39/39 in a dedicated fresh
  KSA instance with no tire-track settings file. The actual Rover window slider displayed 2048 marks; pointer
  drags selected 8192 and 0, with zero disabling the effect and no GPU buffers allocated. Clicking the midpoint selected
  4096, wrote `Count: 4096` to the user settings file on release, and the exact chosen limit survived a fresh KSA
  process. Four native UI screenshots show the settings states. Release, stage and part checks, 102 adapter tests
  and 148 physics tests passed.

The refined driver-aid HUD built in Release on 2026-12-18 with zero warnings or errors and all 95 adapter checks passed.
Native `rover-aids-hud` passed 217/217 steps with the new transparent enabled, gray hover and red disabled fills and all three
intervention lamps. At 1920 × 1080 the HUD is 503 × 151 px, compared with 487 × 151 px before the additional two glyph widths.
The actual aid row is 83.45 px wide. The measured STEER clearance from the dot is 2.58 glyph widths, with left and right insets
of exactly 1 and 1.5 glyph widths. The enlarged HUD is 655 × 197 px (2.52-glyph clearance) and the 1280 × 720 fit is
446 × 134 px (2.53-glyph clearance). Both dividers share the original force readout height. `rover-spin-shortcuts` passed 144/144,
matching physical J/L drive commands, clearing mouse inputs on release, pause, hide and switching, and preserving overlapping keys.
`rover-crab-assist` passed 114/114 with both directions and the six-wheel Hauler after re-targeting the actual button following
synthetic pointer release. `rover-hud-vehicle-reset` passed 73/73: the fourth-row button opens the native popup, both sliders
restore defaults on reopening, and the rover resets forward and drives again. Tire tracks were disabled throughout these HUD tests.

On 2026-12-18 the driver-aid HUD Release build and combined ooo-launch-complex Release build completed with no warnings or errors.
All 90 game-free adapter checks and the focused driver-aid physics check passed, including unused caps, implicit motor
saturation, zero power, skid-steer path limits, automatic brakes and rejected steps; no allocations were added to the
solver. Existing motor, Pan, steering, set-speed, wheel-control, hold and braking filters also passed. Native KSA
2026.12.7.6067, StarMap 0.5.4, combined OutOfOptions/ooo-launch-complex:

* `rover-aids-hud` passed 191/191 required steps, including separate gold traction, steering and hold interventions,
  gray idle dots, red disabled buttons, temporary Shift bypass (saved bits retained), pause, actual HUD and Rover
  window clicks, and independent vehicle settings restored as `5` and `3` on save/load. The actual BRAKE control
  cleared sticky travel before the parked vessel switch, with zero stale active flags before and after switching.
* The HUD measured 487 × 151 px at 1920 × 1080, 634 × 197 px enlarged, and 446 × 139 px at 1280 × 720, with
  equal column button widths and the resize grip outside the controls. Seven native screenshots are in the scenario report.
* `rover-hud-scale` passed 85/85, `rover-telemetry` 126/126, `rover-hotkeys` 45/45 and `drive` 219/219 (including 1920/1280 HUD placement, interaction, pace and parking). No native physics failures or solver faults appeared in the HUD test log.


On 2026-12-18 the motor overdrive Release build completed with zero warnings and errors. Stage and part checks passed;
all 89 game-adapter and 147 game-free physics checks passed. The headless Pan test at 5× torque and
3× no-load RPM retained all four wheel contacts and zero failures in the same throttle and set-speed courses as the
rated motor. Native KSA 2026.12.7.6067 with StarMap 0.5.4 (combined OutOfOptions/ooo-launch-complex instance):

* `motor-overdrive-ui` passed all 80 steps. Actual motor sliders, undo/redo, resetting a temporary cloned motor without
  changing the source, design round trip, and flight motor reset with the paired wheel independently locked at 25% torque
  and steering disabled all passed.
* `motor-overdrive` passed 60/60. The boosted Moon Buggy reached 12.04 m/s and travelled 56.937 m on Earth; it stopped
  at 0.001 m/s with all 18 parts, zero fallbacks, solver throws or native recoveries. A driving frame drew 3,403.2 W and
  battery charge fell from 1 to 0.99999. Zero power share produced zero motor torque. Mixed per-motor settings survived
  a game reload; the reset restored the rated defaults.
* `motor-overdrive-speed` passed 37/37. The Surveyor's rated set speed of 1.788 m/s became 5.365 m/s at full boost;
  it reached 3.950 m/s on Earth and 3.264 m/s on Luna, then stopped at 0 and 0.052 m/s respectively, with no part or
  solver faults.
* `motor-overdrive-pan` passed all 70 checks, with 0.242 m travelled, three supporting wheels, peak 0.014 m/s and
  0 m/s after braking. No fallback or native physics error was logged. The native assisted course retains the
  previously verified rated limit behavior even with the maximum overdrive.
* The default `window` scenario passed its 58 required steps after correcting the inherited stale Scout rocker-bogie index (the exact part and three-driven-wheel assertions are unchanged); `motor-settings` passed 57/57, `rover-wheel-controls` 91/91, `rover-wheel-configurations` 106/106, `rover-telemetry` 126/126 and `drive` 219/219.
* The inherited `saves` wake check remained red at 0.329 m/s versus the existing 0.3 m/s limit (R18). The longer default `planets` and `moon7` scenarios were not rerun for the motor overdrive change; the earlier terrain-body matrix remains recorded below.


On 2026-12-18 the low-gravity traction and downhill-hold regression build passed all 144 game-free physics checks,
including the Pan throttle and two set-speed cases, and all 88 game adapter checks. The stage and part checks passed.
The [stock terrain-body matrix](rovers/terrain-bodies.md#live-results-2026-12-18) inventories all 55 bodies and records
30 clean native driving passes, 10 native orbital limitations and 15 exclusions. Pan travelled 0.242 m in 32.4 s with
three supporting wheels and native braking to zero. The seven supplemental terrain placement runs produced native
orbit worker errors even where their assertions passed, so all seven diagnostics are red. The survey now monitors
native vehicle-update errors and halts its dedicated game immediately on one, preserving the report and native log.

On 2026-12-18 the split Release build completed without warnings or errors. OutOfOptions passed 143 game-free physics
checks and 88 rover adapter checks, including the provider's private reference-boundary checks. Its stage, parts and
release archive validated. The shared harness passed 606 checks.

With KSA 2026.12.7.6067 and StarMap 0.5.4 on Windows, the fresh standalone catalogue passed 52 required steps.
It reported seven named designs, one provider contract assembly, 24 rover patch methods and one clock pacer. The
stock cube's minimum X remained −0.5 m. The Dune Runner's four-wheel launch bounds extended from −0.4375 m
to −0.7300 m, providing 0.2925 m of clearance. Its 19-part craft landed on Earth intact with all four wheels touching.

`stock-rover-build` passed 76 required steps. The stock-root six-wheel rover's minimum X extended from −0.9870 m
to −1.1420 m, adding 0.1550 m of clearance. It launched without part protection, then drove 10.835 m on Luna with all
17 parts intact, zero rover solver faults, zero fallback steps and zero native recoveries. Both scenarios reported
one expected optional editor cleanup failure when no editor was open.

`stock-moon-launch` passed 22 required steps with the ready-made 18-part Moon Buggy, driving 8.77 m on Luna
with zero fallbacks and stopping at 0.04 m/s. `save` passed 33 required steps on that build;
`motor-settings` passed all 57. An earlier split build before the stock launch bounds change passed `smoke` (43),
`rover-hud-vehicle-reset` (73), `multi` (76) and all 168 required `parking` steps.

The explicitly configured asset-fixture instance passed `sample-wheel` (32/32) and `open-seats` (56 required
steps, one optional editor-exit cleanup). It contained only the harness bridge, OutOfOptions and the sample XML asset mod.

`saves` remained red in two runs. It restored the steering, aids, ride height, joint settings and the 0 m drift check,
but the wake velocity at step 52 was 0.321 and 0.327 m/s against the unchanged 0.3 m/s limit. See
[R18](rovers/known-issues.md#r18-wake-velocity-after-a-loaded-save-exceeds-03-ms). The original monolithic checkout
at `63477a10` reproduced the same step failure twice at 0.319 and 0.328 m/s.

The recorded rover results below predate the split from ooo-launch-complex and use KSA 2026.12.7.6067. The complete mixed results
are in [ooo-launch-complex's prior validation](../../ooo-launch-complex/docs/game-tests.md#validation-on-2026-12-16) and
[player interface review](../../ooo-launch-complex/docs/game-tests.md#player-interface-review-2026-12-18). Both split-package
verification guides distinguish the current results from this history.

## Native rover recovery

Build the recovery test version in an isolated checkout and deploy it to a separate KSA test instance.

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release -p:DefineConstants=RECOVERY_TEST
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core-native-recovery launch --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core-native-recovery run rover-native-recovery
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-rovers --instance ooo-rovers-core-native-recovery stop
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-rovers-core-native-recovery-combined launch --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-rovers-core-native-recovery-combined run rover-native-recovery-fallback
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-rovers-core-native-recovery-combined stop
```

The first scenario injects a NaN before the Moon Buggy's native readback and verifies the rover comes to rest with
all parts present. An unrelated Earth vessel continues its descent and both vehicles survive a save and reload.
The second scenario keeps injecting after the automatic retry to exercise the paused Recover prompt. The
`rover.recoveryTest` command is compiled only with `RECOVERY_TEST`.

On 2026-12-18 the split test build passed the standalone native manifold guard (33/33), cached contact impulse
guard (28/28), invalid velocity handoff (23/23), readback recovery (41/41) and paused solver-off reset (33/33).
The intentionally injected native readback NaN in RecoveryBuggy exercised the recovery path in the test-only build.
The recovered rover retained all 18 parts, the unrelated stock vessel continued its descent, and both survived
save and reload. An audit of ten normal production session logs found no unexpected physics faults, NaN, or patch fault entries.
The combined OutOfOptions/ooo-launch-complex recovery test build passed repeated-fault fallback (31/31) and shared-bubble
recovery (61/61). These scenarios deliberately inject the native faults that raise the paused Recover dialog
and verify recovery and the integrity of the remaining vehicles.

On KSA `2026.12.7.6067` the single-fault scenario passed 41 checks with one native NaN in the log. The repeated-fault
scenario passed 31 checks with two native NaNs. The Recover action removed the test rover, after which the Earth
vessel resumed flight within the same session.

Use a fresh combined OutOfOptions/ooo-launch-complex test instance for `rover-native-shared-recovery`, and fresh standalone instances for
`rover-native-contact-impulse-guard`, `rover-native-manifold-guard` and `rover-hud-reset-solver-off`. A bad shared-bubble readback paused the game for both a stock rocket and the Moon Buggy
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

## Rover physics follow-up

Release verification on Windows used KSA `2026.12.7.6067`, StarMap `0.5.4` and the isolated `ooo-launch-complex-physics`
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

# Bridge commands

| Command | What it does |
|---|---|
| `ooo-rovers-core.state` | Startup, each system's state and problem (`systems.<id>`, `problems.<id>`), whether `IClockPace` is offered, and the clock: the pace patch, the pace held and why, the last step limit, the chosen speed and the measured pace (game seconds per real second over the last half second; measured only once a `ooo-rovers-core.*` command has been called, so null in the first reply) |
| `ooo-rovers-core.clock` | Holds the clock at `pace` as a system would; without `pace` lets it go |
| `rover.state` | (`id`: only that vehicle's rover) The rovers system (with `drive`: power switch, set speed, keys, parking, clock pace, motor watts and charge, posing counts, HUD size and place): ready, faults, the physics hook's calls and time (`hook.meanMicros` per call, `reset` zeroes it), and per rover its parts (`parts: true` lists them as written down for the rig, with wheel hubs), near ground or not, microseconds per step for ground and for obstacles, obstacle counts by shape kind, native atmospheric volume and density |
| `rover.bodies` | Inventories the loaded Solar System's body types, mean radius, nominal gravity, resolved terrain heightmap, native launch orbit validity, sphere of influence and a surveyed dry drive site. For Venus it also surveys gentle high terrain. Used by `terrain-bodies.py`. |
| `rover.probe` | Runs one rover's ground and obstacle search now (also for a rover standing on rails): patch heights (`heights: true`), `compare` (heights between grid points against the terrain function, grid points and cell centres against the game's contact ground by a ray), obstacles with kind, source, distance, size and clutter id, `sources.padColliders` (must be 1 on a pad), and the game's own nearest clutter with the obstacle each matched (`clutter.matched`). `spacing` sets the grid for every rover; `reach` looks further out for this probe only; `markers: true` draws the sampled heights cyan and the contact ground red |
| `rover.findBoulder` | The boulders the game loaded around a vehicle, nearest first, and a spot beside the nearest of at least `minSize` (for `vehicle.land`) |
| `rover.launchBounds` | In the open editor, reports `nativeMinX`, `minX`, recognized `wheels` and `clearanceIncrease` in assembly metres from the native result and virtual tread envelope. |
| `rover.place` | (`speed`: set down already rolling along its heading at that many m/s, for hits faster than the motors drive; `besideBoulder` instead of latitude and longitude: beside the nearest boulder as `rover.findBoulder` picks it; `onWheel`: sideways so the right-hand wheels run over that spot's line) Sets a rover down on its wheels at a latitude and longitude (default: where it is) with a `heading`, its lowest wheel `clearance` (0.05 m) above the highest ground or pad under any wheel, moving with the ground. `vehicle.land` stands every craft on its nose, which for a rover is on its side |
| `rover.softWheels` | Task 9c, on by default: soft wheels drawn flattened with the game's part dents (`on`, `reset`); reports frames with dents, dents added, the largest give last frame and the hook's main-thread time |
| `rover.drive` | Drives a rover with one command (`throttle`, `targetSpeed` in m/s, `steer`, `brake`, `spin`, `crab`, `power`) for `seconds` of game time, then parks it (brakes); takes it off rails. No keys needed |
| `rover.course` | Drives a rover through `legs` (each a command held for `seconds` or until `metres` are driven) or a named course (`stand`: brakes 20 s; `roll`: full throttle 50 m then brakes 6 s; `creep`), and waits until done |
| `rover.fleet` | Runs a list of `drivers` with distinct vehicle ids and the same `legs` or `name` options as `rover.course`. A pause, loss of parts, recovery or solver fault stops the drive. `progress` writes positions and counters every two game seconds to stdout. |
| `rover.trace` | Reports the last course or fleet, including start position, distance, offset, top speed, tilt, peak height gain (`maxUp`, measured from the start every frame), fallbacks, step timings, loads and sinkage. Fleet results also include time when every driver moved at least 0.2 m/s along its axis and time in a common physics bubble. Body-fixed distance uses the rotation at the time of each orbit state, so stale states cannot advance the measured course. |
| `rover.dropWheel` | Breaks one wheel part off (the game's own `PartFailureEvent`; refused while `vehicle.protect` is on) |
| `rover.spotNear` | Latitude and longitude of a point `east` and `north` metres from a vehicle |
| `rover.hudReset` | Puts the driving and telemetry HUDs back in their default places, as the OutOfOptions window's Misc page does |
| `rover.cameras` | Reads the HUD camera button, picker, toggles, window positions, chevrons, slot counts, camera mounts and angles. `toggle` takes a zero-based view index. `reassign` simulates KSA giving a rover's camera to another owner. `release: true` returns the test owner's slot. |
| `rover.physicsTuning` | Reports the selected terrain profile, current tuning values and click targets for the Physics tuning page. `toggle` runs the menu action. `rover.state` reports what each solver received. |
| `rover.wheelControls` | Reads or changes one wheel's drive mode, torque and steering-rate limits and steering setting. Reports resolved settings, actual motor torque, tread speed and steering angle across the rover. `partMenu` opens the stock wheel or motor popup. `inspectPart` reports its control positions. |
| `rover.throttleMode` | Reports the selected Sticky/Car mode, whether the rover is coasting, the HUD button centre and the selector positions in the Rover window. |
| `rover.stopAll` | Every rover's set speed to zero, as "Stop All Rovers" in the OutOfOptions window |
| `rover.clear` | Removes every rover but those in `keep` (no explosion); rover scenarios start and end with it, so no rover from an earlier run stands in the way |
| `rover.pieces` | The rovers whose id starts with `prefix` (a broken craft's pieces are named after it): parts, wheels, core; `withCore` is the piece with a core and the most parts |
| `rover.key` | Sends a press or release through `Program.OnKey` (`key` W, A, S, D or LeftShift, `down` true or false, optional `shift` modifier). Returns `captured`, `typing` and `held`. Pair each press with a release. Use `vehicle.input` for direct game actions. |
| `rover.motorSettings` | The player's motor settings of a rover: `maxSpeed` (m/s) and `speedChange` (m/s per second) on all its driven motors, `reset` back to the parts' own; returns top speed, speed change and set speed |
| `rover.window` | The OutOfOptions window: `open`, `page` (Drive, Build, Motors, Status, World, Physics tuning, Visual effects, Sound or Misc), `load` a ready-made rover into the open editor, `undo` native editor edit, `maxSpeed`/`speedChange` on all motors of the editor's craft; returns page, rail state, geometry, section and action click targets, ready-made designs, setup counts and warnings, collision setting, last message and last save outcome |
| `rover.sound` | Reads or changes the rover sounds: `enabled`, `motors`, `impacts`, `airless`, `persist`, `reset` (the counters). Returns the voices (note, load, gain, pitch), hits by kind, raw peaks, channels, filters given back and the profiler rows |
| `rover.debugViews` | Collision debug views for wheel tests, on (default) or off: the game's physics terrain mesh (`Program.ShowPhysicsDebug`, `Vehicle._showTerrain`, `BubbleTerrainBlocks.DebugDraw`; only in the controlled vehicle's bubble, and with the interface shown it opens the craft's Physics window), boulder colliders (`ClutterEcotypePhysicalData.DebugDrawColliders`), and our layer over the controlled rover: the height grid its wheels use (cyan), contact points (red, magenta on rock) and normals (yellow). Every OutOfOptions launch turns it on (`ksa-agent.json` `launch.startup`); scenarios that time steps or judge looks turn it off and say so |
| `rover.findRidge` | A ridge crest near a point on a body (terrain function only): rising `minRise` m over the 20 m before it and falling `minDrop` m after; returns a run-up start, heading, rise and drop for a jump test. `rover.trace` gives `takeOffSpeed` and `longestAirSeconds` |
| `rover.mark` | Remembers a rover's centre of mass (`name`) or returns its distance from a mark (`compare`). Set `footprint: true` on both calls for full 3D movement and ground drift of the fixed assembly origin and posed wheel hubs. |
| `rover.charge` | Empties or fills a rover's batteries, for the out-of-power check |
| `rover.seats` | Open seats (parts with `OutOfOptionsSeat`): patches in and the problem, counters (`flightSeatSubmits`, `editorSeatSubmits`, `probeSeatSubmits`, `probeFaceSkips`, `appearances`, `editorCrewReleased`; `reset` zeroes them), per id in `parts` whether loaded, `hasSeat` and `open`, per vessel (or the editor) its open seats and kittens; `kitten` (roster name, `auto`, or empty) with `id` and `seat` seats or unseats a kitten as the Crew controls do, `all` empties every open seat. Works without Wing Walker |

Call `bridge.rescan` after launch to find commands from the rover assembly.

`rover.state` says how a rover stands on whatever it stands on in `stance` (height of its centre and hubs over the contacts, least share of
its radius a wheel keeps, load over weight), and on a [floor in orbit](rovers/integration.md#floors-in-orbit) `aloft`, `aloftSteps`,
`heldAloft`, `groundSpeed` and `apparentGravity`. The scenarios for that are HOME2's `rover-*`
([its game tests](../../home2/docs/game-tests.md)). `aloftSteps` must be 0 in every scenario on a planet.

# Scenarios

| Scenario | Proves |
|---|---|
| `smoke` | The mod loads, every system runs (`rovers: Running`), the pace patch is in and time compression is free: with no hold the clock runs at the chosen 100x; held at 5x only the pace drops (measured 5x, chosen still 100x); let go, it returns to 100x by itself |
| `probe` | Rover wheels read the ground and obstacles: the Scout rover on the Earth pad beside a second craft (the pad counts once), on open ground on Earth, the Moon and Mars at 0.5 m and 0.25 m (no bad samples; heights between grid points within 0.15 m and 0.05 m of the terrain function), beside a Moon boulder (the game's boulder is in the obstacle list, same place and size to 1 cm), then eleven rovers in orbit (the physics hook never steps a rover) |
| `stand` | The Surveyor stand-in (`pg-on-chassis-m`) set down on its wheels on the Earth pad and on the Moon at latitude 0, longitude 26.15, brakes on for 20 s each: six wheels touching, loads within 25 % of even, sinkage on the Moon within the physics page's range, drift under 2 cm, no step left to the game, step within 120 microseconds |
| `signal` | D13: an uncrewed Surveyor on the Moon's far side (latitude 0, longitude 130) takes no commands from the game (`authority` NoSignal, signal Lost; before build 6121 `authority` was AttitudeOnly); `rover.state` gives `blocked` NoSignal and the HUD's `hudReason` NoSignal, at the same HUD size. Picture `hud-no-signal` (2026-12-16: the HUD's red line reads "NO SIGNAL: OUT OF COMMS RANGE") |
| `surveyor-mars` | The Surveyor stands below 30° tilt at five Mars sites, then drives a measured 50 m under power at latitude 18°, longitude 77° with solid boulders enabled. Braking is a separate leg. The old drive at 4°, −12° remains a [large-boulder reproduction](rovers/known-issues.md#r5-the-original-mars-lane-jams-the-surveyor-on-a-large-boulder). |
| `roll` | The Surveyor, Tank Crawler and Plank stand-ins each roll 50 m on the Moon and brake; two Surveyors drive side by side 4 m apart; a Surveyor loses a wheel while rolling and drives on with five; no step left to the game |
| `boulder` | Each stand-in is set down (`rover.place` `onWheel`) with its right-hand wheels in line with, and 2 m East of, a Moon boulder of 0.3 to 0.6 m (`rover.findBoulder` `maxSize`), checked within 3.5 m of it after the move, and drives 7 m West: a wheel stands on the rock (`wheelOnRockSteps`), it tilts as it climbs, and no step is left to the game. Before 2026-12-16 the rock passed between the wheel tracks under the body; pictures: the rock ahead, then a wheel on it, with collision meshes and contacts (debug views), before the measured drive from the same place |
| `drive` | Start at 1920×1080 with default movement bindings. The lunar Surveyor checks set speed, steering, power, time compression, parking, wheel poses and HUD size at 1080p and 720p. It holds A through mouse-down on BRAKE, presses W while ImGui captures the keyboard, releases both keys under Shift and checks the brake on mouse-up. W and D work immediately after the click. A Shift-first S press tests the reverse modifier order. |
| `multi` | Two Surveyor stand-ins at set speeds 0.5 and 1 m/s (H), control switched between them and to a rover core alone: both keep their set speed and drive within 5 % of it, no faults; `rover.stopAll` zeroes both; then one drives on while control goes to the Rocket on Earth, logging what the game does with a rover outside the controlled bubble |
| `collide` | A Surveyor stand-in set down rolling at 25 m/s hits the side of a parked one, protection off: the game's own collision and breakage between the bodies, our wheels. The rammer must break into pieces; no fallbacks; then a piece with the core and wheels drives away (optional: the game decides what breaks). Seen 2026-12-16: at 7.6 to 20 m/s the rammer's wheels climb the other rover and nothing breaks, at 25 m/s parts break, at 30 m/s both shatter. Three pictures just after the hit |
| `pullaway` | Hauler, Surveyor and Tank Crawler stand-ins each hold W for 8 s from rest on the Moon, state read every 0.25 s: speed, set speed and the largest wheel slip over time (feature D10); measured from the report, not checked |
| `rover-shift-pullaway` | Two fresh Moon Buggies start on the same lunar ground using W and Shift+W through KSA's `Program.OnKey`. Check target speed, traction intervention and bypass, wheelspin, power draw, braking and restored traction control. After about one second in the live run, W set 4.24 m/s with 38% peak slip and 205 W. Shift+W set 12.72 m/s with 95% peak slip and 4,666 W. |
| `rover-sounds` | Rover sounds on Earth and Luna: silence at rest, rising motor note, hits, channels given back, the Sound page |
| `rover-sounds-perf` | Frame time with rover sounds on, off, off, on and five rovers driving, then the profiler rows |
| `consolidated-rover-window` | Verify Build in the rail and compact dropdown, switch sections, adjust and reset Physics tuning, load and launch DuneRunner in the stock editor, use HUD power and the Misc actions. |
| `standalone-build-workflow` | Open the stock editor, place a strut, battery and core, inspect partial setup, resize from 1080p to 720p and back, then open MoonBuggy and check the powered wheels. |
| `native-rover-templates` | Spawn MoonBuggy and DuneRunner by native save name. Verify all four wheels drive, only the two forward wheels steer and each rear switch works independently. |
| `surface-attach` | Mount a stock light on the real picking or collider geometry of each supplied rover part using native snap previews. |
| `standalone-catalogue` | Clean OutOfOptions startup and hook ownership, exactly nine ready-made designs by name, and stock editor loading, launching and driving a Dune Runner. |
| `earth-baja-handling`, `mars-baja-handling` | Load the truck from the rover window with a kitten and set it on its planet by day. Check mass, wheel radius and four driven wheels, take a picture, then accelerate, turn and brake: every part stays, no fallbacks or faults, tilt stays low. |
| `earth-baja-ridge`, `mars-baja-ridge` | Find natural ground that rises and falls away, drive over it at speed and come down on the wheels with every part. |
| `mars-baja-rock` | Drive the Mars Baja onto a real Mars rock: wheels touch it, the truck climbs or passes it with every part. |
| `baja-mounts` | In the stock editor, on both trucks: snap `PanelFA` across the front lip and two `PanelCA` side by side on the rear lip, one `PanelCA` along the whole right side and two `PanelFA` in a row on the left side, stand parts on every equipment node, on a panel and on the bare deck; check positions, connections and clearances. |
| `baja-lamps` | All six rally lamps of each truck: off and dark at first, Light Switch turns on beam, glow and power draw, Actuate moves the head to level, lowest and highest. |
| `stock-rover-build` | Assemble a 17-part six-wheel rover on a stock strut cube in the normal editor. Save, launch on the Moon, accelerate, steer and brake. |
| `stock-moon-launch` | Launch the ready-made Moon Buggy on stock lunar terrain with native bounds and vehicle damage enabled. Let its wheels settle, then drive and brake. |
| `terrain-bodies.py` | Inventory stock Sol and run native launches of a crewed Moon Buggy on eligible solid bodies, with damage enabled, gravity-scaled motion and braking checks. The generated scenarios and complete matrix are described in [stock terrain-body tests](rovers/terrain-bodies.md). |
| `sample-wheel` | The part data line: `tests/game/mods/ooo-rovers-sample-wheel`, an asset-only mod made from rovers/making-parts.md alone (deployed with the explicit fixture config), gives `Sample_KnobblyWheel` with four attributes; the editor loads `pg-sample-wheel` (the Scout craft on those wheels), and on the Moon it is a 6-wheel rover that W drives faster than 0.3 m/s with no fallbacks; picture of it driving |
| `sample-sounds` | Parts of the sample mod with sounds of their own (`pg-sample-sounds`, the Scout rover with `Sample_HumMotor`, `Sample_ClankWheel` and `Sample_DrumChassis`): the motor's low loop from the mod's own file beside the default high loop, the wheel's borrowed hit, the chassis' own crunch and silent scrape, then a Moon Buggy with the defaults; every filter given back |
| `open-seats` | Feature D15: the sample mod's `Sample_OpenSeat` (with `OutOfOptionsSeat`) is open and `Sample_ClosedSeat` (the same seat without it) is not; in the editor (`pg-open-seat`) the open seat is drawn with its kitten in a helmet (`editorSeatSubmits`, `appearances`); in flight a kitten in an open seat of a craft not controlled is drawn by OutOfOptions (`flightSeatSubmits`) and both seated kittens take the helmet; two pictures. Without Wing Walker. On 2026-12-16 (KSA 6067, before the split): every required step passed (56), alone and with Wing Walker; Wing Walker's `riders` and `editor` passed in the same game |
| `custom-rover-saves` | D11, D19, D21. Earth Baja stall torque, two independently customized vehicles in one game, a design overwrite and a fresh copy with its own driving mode. See [custom rover saves](#custom-rover-saves). |
| `motor-settings` | Feature D11: a Hauler stand-in's maximum 2 m/s and change 0.5 m/s2: W ramps at the change to the maximum, a maximum lowered to 1 brings the set speed down at the change, and 1.5 m/s and 0.7 survive a game save and load (`pg-motor-settings`) and a design saved in the editor and spawned again |
| `rover-steering-rate` | Feature D19: both TELEM limit sliders, linked and independent editing, 50% and zero steering rates with STEER off, and native save/load |
| `damaged` | Feature P8: a Hauler stand-in driving on the Moon has a wheel deleted in the editor (in flight); back in flight it has one wheel less, the rig was handed over (`handOvers`), and it drives on more than 1 m in 5 s with no fallbacks |
| `window` | Every ready-made rover loads through the design service into the editor with at least four driven wheels; a Scout without its right rocker-bogie is named as lone; motor settings put on all motors in the editor travel with the saved design; picture of the window in flight |
| `save` | Task 10: a Hauler stand-in driving on the Moon is saved and loaded: the set speed comes back from `universe.xml` and it does not jump in the first second (speed under 5 m/s); position before and after logged, not checked to 5 cm |
| `parts` | Every rover part loads and attaches: each of the seven test craft below spawns on the pad, keeps every part of its design for two seconds (a part whose template failed, or a joint that broke, would drop out) and weighs what parts.md says. Between them they use 25 of the 27 rover parts (the two seat templates have separate crew checks), on our chassis and on a stock tank, panel and strut |
| `functions` | Batch C checks J/L, I/K and the 250 ms W/S pause at zero in both directions through the game's input actions. It also covers HUD dragging, part loss, loss of power, parking on rails and the boulder notice. |
| `rover-control-point` | On `pg-dual-control` (Hauler plus stock small lander, regenerated by `tests/game/make-carried.py`), verify the flight default, select the core, hold W across a capsule handoff and check the real HUD and native pitch flags. Reselect the core and reset while paused. The harness command `rover.controlFrom` queues KSA's control event using the full template ID. Omit the template to clear it. |
| `carried` | Review finding 1: a rocket carrying a complete rover (`pg-carried`, `tests/game/make-carried.py`) keeps its own keys and throttle on the pad, in flight and in orbit with the clock untouched, and shows the driving HUD, since only the rover core controls it; freed and set on its wheels, the rover takes the keys and drives; a jump keeps the set speed |
| `crew` | The Moon Buggy and Dune Runner drive with two kittens at 50 kg each. After a kitten leaves and boards the Moon Buggy, every wheel hub must stay within 5 cm in three dimensions once the suspension settles. The centre of mass and fixed assembly origin are logged for comparison. Uses `rover.seatEva` and `rover.seatBoard` with `--mod ooo-rovers-core,ooo-rovers`. |
| `saves` | Steering mode, aids, ride height and joints kept over a game save and load; the loaded rover takes the keys and stands within 5 cm |
| `saves-brake` | Save and load a raised Hauler on Luna. Hold Space to take it off rails with a zero speed target, check each of four samples against 0.05 m/s and check final displacement against 5 cm. The separate W tap in `saves` keeps its 0.3 m/s limit. |
| `moon7` | Task 11: every ready-made rover drives 50 m on the Moon (no fallback, no fault, every wheel driven); the Tank Crawler's speed after 8 s of W within 20 % of the lab's 3.65 m/s |
| `boulderfield` | Task 11: Surveyor and Moon Buggy drive 30 m through a Moon boulder (clutter collisions on): 25 m or more, a wheel on rock, no fallback |
| `ridge` | Task 11: the Dune Runner leaves a Moon ridge found by `rover.findRidge` at 20 m/s or more, flies 0.5 s or more and lands or tumbles by physics with no fault |
| `planets` | Task 11: Surveyor and Dune Runner drive 50 m on Mars and on Earth |
| `rover-soil-turns` | Drive the Moon Buggy east on Mars at 5 m/s and Luna at 2 and 6 m/s (both full assist and level 2 at 6 m/s), then the Dune Runner on Earth at 6 m/s. Steer right for three seconds then release for three. Check southward travel, forward speed and residual rotation at the end, tilt and solver health. |
| `perf` | Task 11: frame times over 600 uncapped frames with no rover and with five rovers driving, step and solver time per rover, managed allocations; frame caps and vsync logged |
| `soft-wheels-perf` | Task 9c: the `perf` scenario plus frame times with `rover.softWheels` off, on and off again (2026-12-16, `--profile perf`: 2.569, 2.568, 2.560 ms mean) |
| `warp` | Task 11: an orbiting craft at 100 000x with a parked rover on the Moon runs as fast as without it |
| `parking` | The parking fix: a Hauler goes on rails within 1.5 s of standing still (`rover.trace` `standToRails`) on the Moon, Mars and Earth, flat and on a slope; parked on Earth it leaves 100 000x alone; a push from a second rover and W wake it |
| `rover-hud-reset-solver-off` | Test build with RECOVERY_TEST. The HUD Reset remains usable after the wheel solver gives up, including while the game is paused. |
| `rover-hud-airborne` | The driving HUD stays on in flight: a Moon Buggy thrown up from the Moon at 15 m/s (over 40 m high after 9 s, off its wheels by the keys' rule), then held 20 km up at 100 m/s, where the HUD speed must be the real one; back on the ground it takes the keys. Reads `drive.hudShown` (drawn in the last interface frame) and `drive.hudSpeed` of `rover.state` |
| `rover-hud-vehicle-reset` | Check both slider midpoints and 50 m maximums, confirm they return to their defaults when reopened, then move the Moon Buggy forward and drive it again. Finally execute a maximum-range reset while paused and place the rover back on the surface. |
| `rover-native-contact-impulse-guard` | Test build with RECOVERY_TEST. Substitute an invalid batch index for one live cached contact impulse read, then verify the physics group continues. |
| `rover-native-handoff` | Test build with RECOVERY_TEST. Reject an injected invalid rover velocity before anything is committed to Bepu and keep driving. |
| `rover-native-manifold-guard` | Test build with RECOVERY_TEST. Verify malformed point rejection and feature ID preservation, then watch real native contacts while driving past a falling rocket. |
| `rover-native-recovery` | Test build with RECOVERY_TEST. Inject one invalid native readback, keep an independent vessel moving, and save and reload in the same session. |

Batch C scenarios are written by `python3 tests/game/make-batch-c.py` (pass limits at its top, written before the runs); `functions`, `crew`, `moon7`, `ridge` and `planets` need only `--mod ooo-rovers-core,ooo-rovers` (the crewed rovers carry our own seats).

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
the game's experimental clutter collisions, which OutOfOptions' `ksa-agent.json` turns on for the test instance.

Give `vehicle.land` about 3 s (90 frames) before the first `rover.place`: a place sooner can lose to the game's own landing,
which stands the craft on its nose; the tall Surveyor then falls on its back (Mars, 2026-12-16). The physics plays no part: the rover
flies with no wheel load from the first step.

# Test craft

`tests/game/vehicles/pg-on-*`, written by `python3 tests/game/make-part-vehicles.py` from `mods/ooo-rovers/assets/OutOfOptionsRovers.xml` (connector
and sub-part order) and the stock parts' XML beside the repository. Run it again after changing a part's connectors or
sub-parts. `ksa-agent.json` names the folder, so `deploy` installs them.
`pg-open-seat` is written by hand, not by the script: the sample mod's `Sample_OpenSeat` alone as the root (the `open-seats` scenario).
`pg-sample-sounds` is `pg-sample-wheel` with the motors, wheels and chassis swapped for those of `SampleSounds.xml` (the `sample-sounds` scenario).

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
side rails. They are ordinary OutOfOptions test craft; `shots/seats.json` seats two kittens in each with `rover.seats` and
pictures them from five sides:

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-rovers shots mods/ooo-rovers-core/tests/game/shots/seats.json --sheet
```

Until 2026-12-16 these craft carried Wing Walker's External Seats and needed both mods; ours keep that seat's axes, eye
point and place ([parts.md](../../ooo-rovers/docs/rovers/parts.md), "Seats"), so the craft only swapped the part.

# Shot lists

| List | Shows |
|---|---|
| `parts` | The seven test craft held 250 km over Earth by day, each from ahead and from behind (14 pictures). Look for parts off their mounts, wheels not on their hubs, parts inside one another |
| `parts-close` | Written by `tests/game/make-close-shots.py`. Every part alone (`pg-show-*`) from 1.6 to 5 m by day, from ahead, side and behind; bodies also from above; cores also on the night side; both hands of each rocker-bogie also from 1.6 m on either side. Then six test craft from 1.8 to 4 m, five views each (119 pictures, about a minute). Use `--profile high` on `launch`. A part alone shows its bare metal far darker than the same part on a craft (seen 2026-12-16, with and without vessel cubemap reflections): judge metal on the `on-*` pictures, shapes and paint on the single ones |
| `parts-daishi` | Written by `tests/game/make-close-shots.py --daishi`. The eight marked rover parts, two inspection angles each in orbit above Earth. |
| `parts-ground` | Written by `tests/game/make-close-shots.py --luna-noon <longitude>`. The four rover test craft standing on the Moon, sun 55 degrees up in the east, from four sides and from low down (20 pictures). The game starts every launch at the same moment, when Luna's noon (`call game.bodies`, Luna's `subsolar`) is at longitude 61.15. Nothing lights a shadow on airless ground, so these show how paint and metal read in sun alone |
| `wheels-ground` | The Surveyor and Dune stand-ins set down with `rover.place` on the Moon at latitude 0, longitude 26.15 (low sun at the game's start moment), braked 20 s, from low and close (8 pictures): every wheel on the visible ground, at most 3 cm off beyond the sinkage `rover.state` reports |
| `soft-wheels` | Task 9c: the Moon Buggy with `rover.softWheels` on, standing and rolling on the Earth pad (one picture off for comparison), standing on the Moon and on a Moon boulder, from 4 to 6 m with a narrow field of view |
| `seats` | The seat craft of "Seats", kittens in both seats, from 5 m (10 pictures) |
| `rovers` | Rovers moving on screen: the Hauler stand-in with A held (corner wheels turned left) from the front and close, the drive HUD over it at its default place, the Surveyor stand-in 4 s and 7 s into driving over a Moon boulder (`rover.place` `besideBoulder`, `onWheel`) |

# In the editor

The combined [editor scenarios](../../ooo-launch-complex/docs/game-tests.md#in-the-editor) build and launch complete rovers from an empty editor at the proving grounds. The standalone `window` and `parts` scenarios exercise loading, the rover catalogue and the complete part set.

## Standalone OutOfOptions window

Run `consolidated-rover-window` and `standalone-build-workflow` from fresh standalone sessions at default interface scale. The first exercises navigation via `rover.window` click targets and loads DuneRunner with `editor.load`. The second checks the native editor's window placement at 1920 x 1080 and 1280 x 720. Use `stock-rover-build` for the complete native scratch assembly, save, launch and drive checks.

On KSA 6121 the 154-step `consolidated-rover-window` check raised the physical multiplier from 5×
to 8.913× and restored 5× with the global reset. All 121 steps of `rover-soil-turns` passed. The 265-step `functions` run measured 0.266 s and
0.265 s at zero including frame scheduling. Its drag check uses a 1920×1080 framebuffer so there
is room to move the HUD left, then restores the previous dimensions.

Start `consolidated-rover-window` with the default 100% global grip (5×). It increases **Grip at speed**, changes
Earth's lateral grip and steering above 100%, checks that **Reset profile** restores both while preserving the global adjustment, then restores 100% with
**Reset grip at speed**. Run `rover-soil-turns` for the driving checks and compare the headless
[`Speed_grip` results](rovers/testing.md#checking-cornering) for the effect on sideslip.

On KSA 6121 on 2026-12-30, the window scenario passed 178/178 steps and the four soil turns passed
97/97. The Moon Buggy targeting 6 m/s on Luna finished 14.87 m south of its initial line at 5.99 m/s
with zero solver failures. The previous steering limit with the same 3x grip gave 9.28 m at 5.99 m/s.
The window scenario sets a 1920 × 1080 framebuffer for the expanded section
rail and restores the starting window dimensions at the end.

On 2026-12-30, a fresh standalone instance listed each of the nine official IDs once in both the initial
vehicle saves and editor lists. On restart, the registrar refreshed a stale DuneRunner, preserved a
same-named Scout in another folder and left the seven matching templates unchanged.
`native-rover-templates` passed 44 steps, `standalone-build-workflow` passed 47 and
`consolidated-rover-window` passed 154. The front-steering MoonBuggy passed `rover-soil-turns` and
`stock-moon-launch`.

On 2026-12-19, the standalone `consolidated-rover-window` scenario passed 109/109 steps. It opened the
ready-made design picker while controlling the stock rocket, used the tuning controls, loaded and launched
Dune Runner in the native editor, toggled power on and off, cleared a nonzero speed target and reset HUD position.
All 104 adapter checks passed. The combined `complex-editor` run passed 133 required steps, with its optional
cleanup skipped because the editor was already closed; it verified the Rovers-tagged core keeps its native orientation.

The consolidated branch's `surface-attach` sweep passed all 275 required steps across the 27 original
rover part templates, including all wheels, with a stock light. The optional initial editor cleanup was
not needed. `moar-surface-attach` also passed all 65 required steps with the enlarged Out of Power Systems button,
covering a wheel, motor, suspension, core, battery and Dune chassis.

The three visible shared cart gear parts also passed all 35 required `cart-gear-attach` steps. The
`surface-attach` scenario includes those fixtures. The internal cart hub motor has no visible mesh to hit.

## Track ownership

Run `tire-tracks` and the [joint terrain checks](../../magic-legs/docs/game-tests.md#terrain-contacts-with-all-three-mods).
The inverted MoonBuggy must leave no hull marks. The scenario checks `privateCore` and verifies the same
SurfaceMarks path before and after the reload. Compare the paths in `rover.tireTracks`, `marks.state` and
`steps.state`. Each must point inside its own mod folder.

On KSA 6121 with all three mods active, the inverted MoonBuggy left zero hull marks. The rolling
test recorded 152 strips on the lunar straight and 261 after turning. With Earth tracks added
after trimming the history, all 184 retained strips reloaded at the same total length (127.66 m).
The lander kept four pad marks at rest and dropped no segments while sliding. The EVA reload
restored the three newest prints under the reduced limit. All three libraries loaded privately.

All eight tire track scenarios passed. The full save held 8192 marks in 348184 compressed bytes,
and a fresh process loaded the newest 2048 at the default limit. Missing, malformed and future-version
sidecar checks passed on disposable copies.
