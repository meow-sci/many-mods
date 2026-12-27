---
type: Validation Guide
title: Testing sky-fawkes in the game
description: How sky-fawkes is tested in the running game through the repository harness - the working loop, the rules for waiting, timing and measuring, its test vehicles, its bridge commands and its twenty-seven scenarios.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# The harness for sky-fawkes

sky-fawkes's harness layer is `mods/sky-fawkes/ksa-agent.json`: it builds `SkyFawkes.slnx` in Release, deploys
`artifacts/stage/sky-fawkes`, copies `tests/game/saves` (when present) and installs the designs in
`tests/game/vehicles`. Its bridge commands are `skyfawkes.state`, `skyfawkes.settings`, `skyfawkes.animate`
and `skyfawkes.gas` (`src/Runtime/AgentCommands.cs`).

```sh
harness/ksa-agent --mod sky-fawkes setup            # once per machine
harness/ksa-agent --mod sky-fawkes launch --build
harness/ksa-agent --mod sky-fawkes run smoke
harness/ksa-agent stop
```

# Rules

The repository's harness (`harness/`) starts the real game with the mod and drives it with nobody at the keyboard.
How to use it is in [HARNESS.md](../../../harness/docs/HARNESS.md); the commands that run inside the game are in
[BRIDGE.md](../../../harness/docs/BRIDGE.md). Commands below run from the repository root; every `ksa-agent`
command that builds, deploys or runs a scenario takes `--mod sky-fawkes` (or set `KSA_AGENT_MOD=sky-fawkes`).

- The loop: `harness/ksa-agent --mod sky-fawkes restart --build`, then
  `harness/ksa-agent --mod sky-fawkes run <name>` (a file in `tests/game/scenarios/`) or
  single `call` and `shot` commands, then `harness/ksa-agent stop`. A change to a shader alone needs no restart:
  `harness/ksa-agent --mod sky-fawkes deploy --build --force`, then `harness/ksa-agent call shader.reload mod=sky-fawkes`.
- Use the default `low` profile for routine checks and `--profile high` only for validation pictures. Stop the
  game before a long stretch of editing; never leave it running idle.
- Wait inside the game (`bridge.wait`, `time.advance`, `vehicle.waitUntil`, a scenario's `sleep`), never with a
  sleep in the shell: the game drops to a few frames a second while no command is running.
- How fast something moves is judged from pictures a known time apart: pause (`time.set speed=0`), then
  `skyfawkes.animate seconds=0.0333` before each `shot`. `tests/game/scenarios/entry-motion.json` does this;
  `skyfawkes.animate phase=<n>` with `skyfawkes.settings flowSpeed=0` holds the flow at one moment instead, so that
  pictures from several places show the same gas (`distance-look.json`);
  `docs/reference/reentry-footage.md` holds the same kind of strip from recordings of real entries, the measure to
  compare them with (its section G), and what a look change should be checked against. The motion runs at the
  game's speed, up to ten times real time (`docs/DESIGN.md` 5.2), so a look is judged at 1x;
  `tests/game/scenarios/animation-speed.json` checks the clock at each speed.
- Motion at the full frame rate: `harness/ksa-agent video start`, run the scenario, `harness/ksa-agent video stop`,
  then `harness/ksa-agent video frames <file> --at <s> --out <strip.png>` to read consecutive frames as one
  picture. OBS records only the game's window, in a profile and scene collection of the harness's own, and is put
  back afterwards; `harness/ksa-agent video setup` says what is missing. The game's frame caps decide how many new
  pictures a video holds: `call bridge.pacing fps=60 idleFps=60` for the recording ("Video" in HARNESS.md).
- A change that shows only in motion, a pop between two distances or angles, is looked at live:
  `python3 mods/sky-fawkes/tests/game/flythrough.py --instance <name> [--world titan|earth|triton] [--loops <n>]`
  holds the controlled capsule in an entry and flies the camera round it for two minutes a loop, out to 60 radii,
  round the front and 30 seconds along the inside of the trail. `--check` needs no game: it fails when that leg leaves
  the trail (more than the capsule's radius from its middle line).
- `skyfawkes.state` and `skyfawkes.settings` (`src/Runtime/AgentCommands.cs`) are the mod's own commands on the
  bridge. A picture shows that something is wrong and the state shows what, so when a change adds something a
  picture cannot show, add it to `skyfawkes.state`.
- `harness/` knows nothing about this mod and stays that way. What is specific to sky-fawkes lives in this mod's
  `ksa-agent.json` (its harness layer), `tests/game/` and `src/Runtime/AgentCommands.cs` (which uses the harness's
  source-shared `[AgentCommand]` attribute, `harness/sdk/AgentHooks.props`).
- Test vehicles are designs under `tests/game/vehicles` (a folder with `vehicle.xml`, or a bare `.xml` file); a
  deploy installs them and `vehicle.spawn` launches one. `tests/game/scenarios/launched-design.json` is the
  pattern for a test against a particular vehicle: copy it and change the design's name.
- Two large craft of stock parts are kept there for the shapes the launcher does not have: `flexo-1i` (63 m long
  and 57 m across) and `purrpose-two-1a` (a station of 4310 parts; give its `vehicle.spawn` `--timeout-ms 300000`).
  `tests/game/scenarios/large-craft.json` runs both. A design must use stock parts only: the test instance loads
  no mod but this one and the harness's bridge. The one exception is `capsule-riders`, the capsule with Wing Walker's
  External Seat and Standing Mount: `wing-walker-seats.json` needs that mod beside this one, so launch an instance of its
  own with `--mod sky-fawkes,wing-walker --instance <name>`.
- `booster-cluster` (74 stock parts) is a core with four boosters on decouplers: several hulls side by side, each with
  streamers of its own, for the views along the flow.
- `simple-capsule-1` (five stock parts) is the capsule: a heat shield with a side wall leaning 20 degrees behind
  it. `tests/game/scenarios/capsule.json` holds it heat shield first and takes the pictures from the side that
  show that streamers leave at the shield's rim and none starts along that wall; run it after a change to where they
  shed (`GasStreams.comp`).
- `skyfawkes.gas` lists every craft's box (cells, steps left, where its gas came from, and for one that turns `pace`, `turns` and `flowLag`), how many craft glow, and the
  profiler's rows. `{"profile": true}` has the profiler record without its window, `{"profile": false}` stops it; wait
  a few seconds between that and reading, or the averages are of nothing. `{"count": true}` has the next frame count
  cells, `{"restart": true}` starts all gas over, and `{"crew": false}` leaves the kittens out of the craft's shape until
  `{"crew": true}`.
- A scenario that checks that nothing glows (`hook-cost`) fails while a craft of an earlier one still does, held in an
  entry by `vehicle.place`: release it or start the game anew.
- The order of craft in that list is not fixed: a scenario reads the controlled one from
  `skyfawkes.state controlled.gas`, and several from `glowing`.
- A menu or a window is worked with `ui.pointer` (pointer events to the game's ImGui, "Menus and windows without a
  mouse" in BRIDGE.md; `ui.keys` types into a field) and checked by the mod's state and a picture
  taken with `ui`. `tests/game/scenarios/mods-menu.json` does this for the mod's own menu and
  `tests/game/scenarios/settings-window.json` and `settings-fields.json` for its settings window, clicking at the
  control centres in `skyfawkes.state settingsUi`; run the one for what was changed.
- A new scenario is checked without the game by `harness/ksa-agent --mod sky-fawkes run <file> --check`, then run once with
  `--continue-on-error` to see every expectation's actual value; set the ranges from those.
- What the effect costs is judged by the game's frame time. Make the GPU the limit (`call window.set width=2560
  height=1052` on a display of twice that in pixels), hold the vehicle and pause, then alternate the two states
  being compared eight times or so, `call bridge.frameTimes frames=240 uncapped=true` after each, and take the
  median of the differences: one reading drifts by more than the difference sought whenever anything else uses
  the machine. Two shader versions are alternated by copying files into the instance and `shader.reload`; the
  effect against no effect by `skyfawkes.settings enabled=`. The main thread's share is in `skyfawkes.state`
  with `debugTimings` on: `frameHookMilliseconds`, `renderHooksMilliseconds`, `hooksAllocatedBytes`. The game's own
  Profiler window shows the mod's rows (`docs/DESIGN.md` 3.1; `skyfawkes.state` reports them as `gameProfiler`);
  its GPU rows are the effect's GPU time, also read by `skyfawkes.gas {"profile": true}` without the window, but the profiler and its window cost the game time of
  their own, so compare with it closed. A change
  made for speed is kept only when a measurement of this kind shows it, and must leave the picture as it was:
  compare full-size pictures of the same paused frame pixel for pixel, against the difference two pictures of
  the same shaders show. Read GPU rows with the frame rate free: the frame caps off (`bridge.pacing fps=0 idleFps=0`)
  **and** the game launched with `display.vsync = false`, which the harness's profiles do not set (a profile of
  one's own in `harness/ksa-agent.local.json` with the `low` profile's settings and `"display.vsync": false`). With
  vsync on the game stays at the display's 60 frames a second whatever the caps say, the card is a tenth busy and
  its clocks rise and fall by themselves: one held picture then read 0.05 to 0.40 ms over a quarter of a minute, and
  a far craft reads dearer than a near one. With vsync off (400 to 600 frames a second, the card fully busy) four
  readings of a view agree to 1 to 3%. Hold the flow for a reading as for a picture (`flowSpeed` 0 and
  `skyfawkes.animate phase=`): the trail sways through the view, and what a view along it costs sways with it. After
  `shader.reload` wait until `skyfawkes.state` `renderer.shaderReloads` has risen and the gas has settled again
  before the 300 frames of a reading begin. A pass over a few pixels is not nearly
  free: its time is that of the longest chain of reads one after the other (a ray's steps, a loop in a vertex
  shader), so count those, not the pixels. Two builds are compared in one sitting, one after the other and back;
  numbers of different hours differ by half.

# Webcast Telemetry Overlay

To reproduce the missing plasma on KSA 6121 with StarMap 0.5.4, use the
[1.3.0 release](https://github.com/elevatorctln/KSA-Public-Telemetry/releases/tag/1.3.0) in a separate harness
instance. In the ignored `harness/ksa-agent.local.json`, set `mods` to two entries with `id` and `stage` each.
Use `sky-fawkes` with `artifacts/stage/sky-fawkes` from the Release build and `KSATelemetryOverlay` with the
absolute path of the extracted folder containing its `mod.toml`. Run `setup` or `deploy` with `--mod sky-fawkes`,
check the instance's manifest, launch and run `capsule`. Repeat with the order reversed, deploying before launch.

Leave Flight Recorder enabled (the default). Check for `[GameCapture] installed hardware capture hook on
Program.RenderGame` in the log. Neither starting a recording nor showing the overlay is necessary. With the old
hook the capsule was submitted at Mach 22 but had zero gas cells, voxelizations and views marched. The smoke
test still passed. Setting `settings.EnableFlightRecorder` to `false` in the instance's
`KSATelemetryOverlay/config.json` **before launch** restored the plasma. The fixed build must pass with the
recorder enabled. Remove the local override before returning to single-mod tests.

To check for inlining, launch with `DOTNET_JitDisasm=*RenderGame*` and `DOTNET_JitStdOutFile` set to a local
file. In the failing run the compiled `KSA.Program.RenderGame_Patch1` called `PlanetRenderer.OnPreRender`
and then `AeroVoxelizer.Voxelize` directly. No call to `AerodynamicEffectsRenderer.Voxelize` remained for
the old hook to intercept.

# Shot lists

`tests/game/shots/` holds the reference pictures two builds are compared with: `reference-capsule.json` (36),
`reference-robot.json` and `reference-station.json` (29 each; the designs `flexo-1i` and `purrpose-two-1a`). Each
launches its craft, holds it in an entry over two or three worlds and takes it from several sides, close, medium and
far, and from inside the trail. `harness/ksa-agent --mod sky-fawkes shots reference-robot --out <folder> --sheet` takes
about 20 seconds (the capsule 27).

`reference-ahead.json` (6) turns the view round a capsule held at 45 degrees of pitch from straight ahead to 10, 20, 30, 45
and 90 degrees from there, over Earth. Up to 30 the glow beside the hull must be smooth, with no rays round it.

`reference-tumble.json` (18, 72 seconds) is another kind: a booster that tumbles at 2.5 and at 1 rad/s and about all
three axes. Each picture puts it down anew and is taken after a fixed time, so two builds show the same attitudes, but
the streaks have moved on: compare by eye.

- The flow is held at phase 1000 with sparks off, so a picture does not depend on when it is taken. Only the stars
  move, a little every second: compare two builds' pictures taken one after the other, and judge the sky apart.
- A picture waits for `skyfawkes.gas`: no steps left for any craft and a box that no longer changes. The hull heats up
  at ten times the simulation speed, which takes 5 seconds instead of 40.
- The large craft fly at 45 degrees of pitch, so in the `Chase` frame their trail runs towards azimuth 180, elevation
  45, and they are seen head-on from azimuth 0, elevation -45.

# Scenarios

`tests/game/scenarios/`, with how long each took in the `low` profile. A scenario works on whatever vehicle is
there unless a step launches one.

| File | What it does | Steps, time |
| --- | --- | --- |
| `smoke.json` | The game is in flight with a vehicle, every deployed mod loaded (`bridge.mods`), sky-fawkes healthy with its menu hook installed, a picture can be taken. | 15, under 1 s |
| `entry-conditions.json` | Holds the controlled vehicle at four fixed entry conditions and checks what the mod computes and draws at each. | 42, 34 s |
| `entry-flight.json` | Flies a whole entry at 8x with the attitude held, with a picture and a reading at five points. | 33, 62 s |
| `entry-motion.json` | Holds the controlled vehicle until its hull is hot, pauses, and takes six pictures one thirtieth of a second of animation apart, to judge how the motion looks from frame to frame. | 30, 28 s |
| `launched-design.json` | Launches a design, checks it stands on the pad in one piece, moves it to an entry condition, checks the mod and takes pictures in two attitudes, removes it. The pattern for testing against a particular vehicle. | 38, 12 s |
| `large-craft.json` | Launches the two large designs kept under `tests/game/vehicles`, one after the other, holds each at an entry condition in three attitudes, reads its box, trail and GPU time and takes a picture of each, removes it. | 102, 85 s |
| `capsule.json` | Launches the capsule kept under `tests/game/vehicles`, holds it heat shield first at an entry condition and takes four pictures from the side; then 30 degrees off the flow and heat shield last, a picture each. | 54, 16 s |
| `end-on-views.json` | The views along the flow, where flat streamers folded into shards: the booster cluster and the capsule from ahead, from inside the wake looking forward and a little beside both, with the gas frozen and the sparks off, each with the streamers and without. `python3 mods/sky-fawkes/tests/game/check_edges.py <run folder>` (Pillow, numpy) then counts the hard edges the streamers alone add to each picture: at most 400 pixels, 0 to 383 with round streamers, up to 4,656 with the flat ones. | 127, 80 s |
| `distance.json` | One large craft against the night sky from 3, 12, 40 and 110 of its radii: its box must stay the same down to 40, the trail stays a streak; from 3000 it has no box, and gets one again. GPU time at each. | 64, 46 s |
| `distance-look.json` | The same look near, medium and far: the capsule over Titan and over Earth from the side at 3.4, 12 and 40 radii, the flow held at one phase and the sparks off, each with the effect and without, and once more with its gas started at 40 radii. The box and the number of streamers must be the same at all three; the craft is drawn from the full field at 3.4 and 12 radii (`gas.halfCopy` 0) and from the quarter-size copy at 40 (`gas.quarterCopy` 1); strands close by the camera are spread out at 3.4 radii and not at 40 (`gas.closeStrands`). `python3 mods/sky-fawkes/tests/game/check_distance.py <run folder>` then shrinks each nearer picture to the craft size of the farther one and compares the hue, the width of the trail at twelve places (where it is at least half as bright as its brightest there, so the game's bloom, as many pixels wide at every distance, does not count), its brightness there and how much its strands stand out; it needs Pillow and numpy. | 135, 125 s |
| `soft-glow.json` | The soft glow at a quarter of the resolution up close and at half with `fineGlow`: the capsule from the side, from behind and inside the trail, the flow held, one picture each way; at 40 radii neither may draw it at a quarter. Then the window is resized twice with the gas glowing and put back. | 93, 44 s |
| `break-up.json` | A stock Gemini 7 let go at 62 km and 7 km/s and staged four times: at least three pieces must glow. Pictures of them from close, far and very far, with the GPU time of all together. | 63, 38 s |
| `second-view.json` | Opens one of the game's spare camera windows beside the main view: of the solar system, where nothing may be drawn for a craft that small, then following the capsule, where both views draw it. | 29, 12 s |
| `planet-colours.json` | The capsule held in a usual entry at every body with an atmosphere (Io's own air is too thin to glow: its gas is shown over Earth; Ganymede has a mixture but no air to fly through): the mixture and the channel that leads the colour are checked, with a picture from close and one of the trail. | 207, 110 s |
| `wing-walker-seats.json` | Needs `--mod sky-fawkes,wing-walker`. The capsule with a kitten on the External Seat and one on the Standing Mount: each must add to the craft's shape and be gone from it when it leaves, and the gas must settle and stay asleep while they move. Pictures with and without their shapes, from among the streamers, and tilted 45 degrees with the standing kitten in the stream and the chair in the lee. | 73, 80 s |
| `trail-length.json` | Holds the capsule at one entry condition with the trail at 1, 0.25 and 2, then the streamers at 2 and 0, and checks that each setting acts on its own part alone. A picture at each. | 46, 18 s |
| `tumbling-debris.json` | A booster that broke off spins end over end at 2.5 rad/s and then about all three axes, with six pictures of each: the bright layer must lie on the side that meets the air. Its gas must be solved at 3.5 times the usual pace or more, in a box of 64 cells or fewer, for the airflow of the same frame; held still, it must get the usual pace and the full box back (DESIGN 5.1, "A craft that turns"). | 75, 45 s |
| `steady-shape.json` | Holds the launcher still where its measured box and the game's bounding box call for voxels of different sizes, and checks that its size stays the same and that it is not voxelized again (DESIGN 5, "Its shape"). | 19, 14 s |
| `hook-cost.json` | Holds the controlled vehicle above the atmosphere and then at an entry condition and reads what the mod's hooks cost the main thread in each (time, and bytes allocated, which must be 0). | 48, 44 s |
| `game-profiler.json` | Holds the controlled vehicle glowing, opens the game's Profiler window (`reflect.call KSA.ProfilerUi ToggleWindow`) and checks that the mod's main-thread and GPU rows record time, that `skyfawkes.state` reads them back, and that nothing is recorded with the window closed. | 46, 14 s |
| `animation-speed.json` | Holds the controlled vehicle glowing and sets the game to 1x, 0.25x, 4x, 10x, 50x, 1000x and paused in turn; checks that the effect's motion runs at the game's speed, held at 10x above that, and that the effect stays drawn. A picture at 10x. | 78, 27 s |
| `settings-window.json` | Opens the mod's settings window over the glowing launcher and clicks through it at the control centres in `skyfawkes.state settingsUi`: the Plasma switch off and on, each tab with a picture, the Preview switch on (footer "Preview on") and off, the title strip's X. Nobody at the mouse. | 103, 13 s |
| `settings-fields.json` | Opens the mod's settings window over the glowing launcher and works its fields with the pointer (at the control centres in `skyfawkes.state settingsUi`) and `ui.keys`: a value double-clicked and typed, one typed above the field's range, one dragged, one typed and left with Escape; then the STATUS tab, where a body is picked from Gas From; then the LOOK tab, scrolled with the wheel, where two values are typed and reset. Checks every value in the mod's settings and state. Nobody at the mouse. | 170, 20 s |
| `advanced-look.json` | Holds the launcher glowing and paused, and sets each setting of the LOOK tab low and high in turn, with a picture of each, the two distance settings from far away; then resets them, and runs the speed at 0 and 4. | 292, 33 s |
| `gas-body.json` | Holds the launcher glowing over Earth and has every effect take its gas from each body with an atmosphere in turn (`skyfawkes.settings gasBody`), with a picture of each, then from its own body again. | 145, 47 s |
| `iva.json` | Launches the capsule kept under `tests/game/vehicles`, holds it heat shield first at an entry condition and checks that from outside no plasma is drawn before the window glass and that from its seat (IVA) all of the main view's draws are, as many as from outside; a picture of each, and one from the seat with the effect off. | 66, 9 s |
| `mods-menu.json` | Opens Mods > Sky Fawkes in the menu bar with `ui.pointer`, clicks Enabled and Settings twice each and checks the mod's state after every click; then again with the game's menu bar set to hide itself. The pattern for testing a menu. Its pointer positions are those of this game build's menu bar in flight, and nobody may move a real mouse over the window while it runs. For the auto-hide part it moves the game window to the top of the desktop and back, because the game reveals an auto-hidden bar by the pointer's desktop position (multi-viewport), and the harness's window starts 72 px down. | 108, 18 s |

The expected ranges were set from what the game gave when they were first run, with margin; they are there to
catch a change, not to say what is physically right. What has been run and what has not is in
[DESIGN.md](DESIGN.md) section 9.
