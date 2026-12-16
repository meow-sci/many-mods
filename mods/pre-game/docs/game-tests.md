---
type: Test Guide
title: Testing pre-game in the game
description: The harness layer, the pregame.* bridge commands, the test craft, and what each scenario and shot list proves.
tags: [testing, harness, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:45:00Z }
status: draft
---

How the harness works: [docs/test-harness.md](../../../docs/test-harness.md). This mod's layer is
[../ksa-agent.json](../ksa-agent.json). Give pre-game its own instance so it does not unload another mod's game.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game launch --build
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run smoke
```

# Bridge commands

| Command | What it does |
|---|---|
| `pregame.state` | Startup, each system's state and problem (`systems.<id>`, `problems.<id>`), whether `IClockPace` is offered, and the clock: the pace patch, the pace held and why, the last step limit, the chosen speed and the measured pace (game seconds per real second over the last half second; measured only once a `pregame.*` command has been called, so null in the first reply) |
| `pregame.clock` | Holds the clock at `pace` as a system would; without `pace` lets it go |
| `rover.state` | (`id`: only that vehicle's rover) The rovers system (with `drive`: power switch, set speed, keys, parking, clock pace, motor watts and charge, posing counts, HUD size and place): ready, faults, the physics hook's calls and time (`hook.meanMicros` per call, `reset` zeroes it), and per rover its parts (`parts: true` lists them as written down for the rig, with wheel hubs), near ground or not, microseconds per step for ground and for obstacles, obstacle counts by shape kind |
| `rover.probe` | Runs one rover's ground and obstacle search now (also for a rover standing on rails): patch heights (`heights: true`), `compare` (heights between grid points against the terrain function, grid points and cell centres against the game's contact ground by a ray), obstacles with kind, source, distance, size and clutter id, `sources.padColliders` (must be 1 on a pad), and the game's own nearest clutter with the obstacle each matched (`clutter.matched`). `spacing` sets the grid for every rover; `reach` looks further out for this probe only; `markers: true` draws the sampled heights cyan and the contact ground red |
| `rover.findBoulder` | The boulders the game loaded around a vehicle, nearest first, and a spot beside the nearest of at least `minSize` (for `vehicle.land`) |
| `rover.place` | (`speed`: set down already rolling along its heading at that many m/s, for hits faster than the motors drive; `besideBoulder` instead of latitude and longitude: beside the nearest boulder as `rover.findBoulder` picks it; `onWheel`: sideways so the right-hand wheels run over that spot's line) Sets a rover down on its wheels at a latitude and longitude (default: where it is) with a `heading`, its lowest wheel `clearance` (0.05 m) above the highest ground or pad under any wheel, moving with the ground. `vehicle.land` stands every craft on its nose, which for a rover is on its side |
| `rover.softWheels` | Task 9c, on by default: soft wheels drawn flattened with the game's part dents (`on`, `reset`); reports frames with dents, dents added, the largest give last frame and the hook's main-thread time |
| `rover.drive` | Drives a rover with one command (`throttle`, `steer`, `brake`, `spin`, `crab`, `power`) for `seconds` of game time, then parks it (brakes); takes it off rails. No keys needed |
| `rover.course` | Drives a rover through `legs` (each a command held for `seconds` or until `metres` are driven) or a named course (`stand`: brakes 20 s; `roll`: full throttle 50 m then brakes 6 s; `creep`), and waits until done |
| `rover.trace` | The last course: distance, offset from the start, top speed, largest tilt, steps solved and left to the game (`fallbacks`), step microseconds (mean, max), slowest ground read and most samples in a step, loads and their spread, sinkage range, and a trace point every `sample` seconds |
| `rover.dropWheel` | Breaks one wheel part off (the game's own `PartFailureEvent`; refused while `vehicle.protect` is on) |
| `rover.spotNear` | Latitude and longitude of a point `east` and `north` metres from a vehicle |
| `rover.hudReset` | Puts the drive HUD back in its default place, as the Mods menu entry does |
| `rover.stopAll` | Every rover's set speed to zero, as "Pre-game: stop all rovers" in the Mods menu |
| `rover.clear` | Removes every rover but those in `keep` (no explosion); rover scenarios start and end with it, so no rover from an earlier run stands in the way |
| `rover.pieces` | The rovers whose id starts with `prefix` (a broken craft's pieces are named after it): parts, wheels, core; `withCore` is the piece with a core and the most parts |
| `rover.motorSettings` | The player's motor settings of a rover: `maxSpeed` (m/s) and `speedChange` (m/s per second) on all its driven motors, `reset` back to the parts' own; returns top speed, speed change and set speed |
| `rover.window` | The rover window: `open`, `load` a ready-made rover into the open editor, `maxSpeed`/`speedChange` on all motors of the editor's craft; returns open, ready-made rovers, the editor craft's setup lines with wheels and driven wheels, the boulder collision setting, the last message and the last save outcome |
| `rover.debugViews` | Collision debug views for wheel tests, on (default) or off: the game's physics terrain mesh (`Program.ShowPhysicsDebug`, `Vehicle._showTerrain`, `BubbleTerrainBlocks.DebugDraw`; only in the controlled vehicle's bubble, and with the interface shown it opens the craft's Physics window), boulder colliders (`ClutterEcotypePhysicalData.DebugDrawColliders`), and our layer over the controlled rover: the height grid its wheels use (cyan), contact points (red, magenta on rock) and normals (yellow). Every pre-game launch turns it on (`ksa-agent.json` `launch.startup`); scenarios that time steps or judge looks turn it off and say so |
| `rover.findRidge` | A ridge crest near a point on a body (terrain function only): rising `minRise` m over the 20 m before it and falling `minDrop` m after; returns a run-up start, heading, rise and drop for a jump test. `rover.trace` gives `takeOffSpeed` and `longestAirSeconds` |
| `rover.mark` | Remembers a rover's place (`name`) or returns how far it is from a remembered one (`compare`) |
| `rover.charge` | Empties or fills a rover's batteries, for the out-of-power check |

# Scenarios

| Scenario | Proves |
|---|---|
| `smoke` | The mod loads, every system runs (`rovers: Running`), the pace patch is in and time compression is free: with no hold the clock runs at the chosen 100x; held at 5x only the pace drops (measured 5x, chosen still 100x); let go, it returns to 100x by itself |
| `probe` | Rover wheels read the ground and obstacles: the Scout rover on the Earth pad beside a second craft (the pad counts once), on open ground on Earth, the Moon and Mars at 0.5 m and 0.25 m (no bad samples; heights between grid points within 0.15 m and 0.05 m of the terrain function), beside a Moon boulder (the game's boulder is in the obstacle list, same place and size to 1 cm), then eleven rovers in orbit (the physics hook never steps a rover) |
| `stand` | The Surveyor stand-in (`pg-on-chassis-m`) set down on its wheels on the Earth pad and on the Moon at latitude 0, longitude 26.15, brakes on for 20 s each: six wheels touching, loads within 25 % of even, sinkage on the Moon within the physics page's range, drift under 2 cm, no step left to the game, step within 120 microseconds |
| `signal` | D13: an uncrewed Surveyor on the Moon's far side (latitude 0, longitude 130) has attitude control only from the game (`authority` AttitudeOnly, signal Lost); `rover.state` gives `blocked` NoSignal and the HUD's `hudReason` NoSignal, at the same HUD size. Picture `hud-no-signal` (2026-12-16: the HUD's red line reads "NO SIGNAL: OUT OF COMMS RANGE") |
| `surveyor-mars` | The Surveyor set down on Mars at latitude 18, longitude 77 and four other spots stands (tilt under 30 degrees over 1.5 s, traced every step with wheels on rock and the obstacles near), then drives 50 m from latitude 4, longitude -12. Debug views on. 2026-12-16: all five stand (8.3, 0.7, 3.5, 15.6 on a slope, 0.8 degrees); the drive is stopped by a rock after 19 m (26.9 m in 90 s), open |
| `roll` | The Surveyor, Tank Crawler and Plank stand-ins each roll 50 m on the Moon and brake; two Surveyors drive side by side 4 m apart; a Surveyor loses a wheel while rolling and drives on with five; no step left to the game |
| `boulder` | Each stand-in is set down (`rover.place` `onWheel`) with its right-hand wheels in line with, and 2 m East of, a Moon boulder of 0.3 to 0.6 m (`rover.findBoulder` `maxSize`), checked within 3.5 m of it after the move, and drives 7 m West: a wheel stands on the rock (`wheelOnRockSteps`), it tilts as it climbs, and no step is left to the game. Before 2026-12-16 the rock passed between the wheel tracks under the body; pictures: the rock ahead, then a wheel on it, with collision meshes and contacts (debug views), before the measured drive from the same place |
| `drive` | The Surveyor stand-in on the Moon driven by the game's own key actions (`vehicle.input`): W ramps the set speed and the clock is held at 10x, released it cruises at 50x, A steers, H, N, X and Space, the HUD bar (click, wheel, right click, the same size in every state, its default place), T off and on, at 100x chosen a standing rover leaves the clock alone and W holds it at 10x, power drawn through 6 consumers, 32 sub-parts posed; last, left alone it is parked on rails within 4 s |
| `multi` | Two Surveyor stand-ins at set speeds 0.5 and 1 m/s (H), control switched between them and to a rover core alone: both keep their set speed and drive within 5 % of it, no faults; `rover.stopAll` zeroes both; then one drives on while control goes to the Rocket on Earth, logging what the game does with a rover outside the controlled bubble |
| `collide` | A Surveyor stand-in set down rolling at 25 m/s hits the side of a parked one, protection off: the game's own collision and breakage between the bodies, our wheels. The rammer must break into pieces; no fallbacks; then a piece with the core and wheels drives away (optional: the game decides what breaks). Seen 2026-12-16: at 7.6 to 20 m/s the rammer's wheels climb the other rover and nothing breaks, at 25 m/s parts break, at 30 m/s both shatter. Three pictures just after the hit |
| `pullaway` | Hauler, Surveyor and Tank Crawler stand-ins each hold W for 8 s from rest on the Moon, state read every 0.25 s: speed, set speed and the largest wheel slip over time (feature D10); measured from the report, not checked |
| `sample-wheel` | The part data line: `tests/game/mods/pre-game-sample-wheel`, an asset-only mod made from rovers/making-parts.md alone (deployed by ksa-agent.json, never shipped), gives `Sample_KnobblyWheel` with four attributes; the editor loads `pg-sample-wheel` (the Scout craft on those wheels), and on the Moon it is a 6-wheel rover that W drives faster than 0.3 m/s with no fallbacks; picture of it driving |
| `motor-settings` | Feature D11: a Hauler stand-in's maximum 2 m/s and change 0.5 m/s2: W ramps at the change to the maximum, a maximum lowered to 1 brings the set speed down at the change, and 1.5 m/s and 0.7 survive a game save and load (`pg-motor-settings`) and a design saved in the editor and spawned again |
| `damaged` | Feature P8: a Hauler stand-in driving on the Moon has a wheel deleted in the editor (in flight); back in flight it has one wheel less, the rig was handed over (`handOvers`), and it drives on more than 1 m in 5 s with no fallbacks |
| `window` | Task 10: every ready-made rover loads from the window into the editor with at least four driven wheels; a Scout without its right rocker-bogie is named as lone; motor settings put on all motors in the editor travel with the saved design; picture of the window in flight |
| `save` | Task 10: a Hauler stand-in driving on the Moon is saved and loaded: the set speed comes back from pre-game.json and it does not jump in the first second (speed under 5 m/s); position before and after logged, not checked to 5 cm |
| `parts` | Every rover part loads and attaches: each of the seven test craft below spawns on the pad, keeps every part of its design for two seconds (a part whose template failed, or a joint that broke, would drop out) and weighs what parts.md says. Between them they use all 25 rover parts, on our chassis and on a stock tank, panel and strut |
| `functions` | Batch C: J/L and I/K through the game's key actions, the 250 ms wait at zero both ways, the HUD dragged, a motor and a suspension lost (a switched-off rover stays off), out of power (coasts, HUD lamp, drives again once charged), parking on rails (the game's 3 to 4.3 s rule), the boulder notice and its button |
| `carried` | Review finding 1: a rocket carrying a complete rover (`pg-carried`, `tests/game/make-carried.py`) keeps its own keys and throttle on the pad, in flight and in orbit with the clock untouched; freed and set on its wheels, the rover takes the keys and drives; a jump keeps the set speed |
| `crew` | Item 2: Moon Buggy and Dune Runner with two kittens (Wing Walker): 50 kg each in mass and rig, W drives, a kitten leaving and boarding moves the rover under 5 cm; pictures of both crewed (needs `--mod pre-game,wing-walker`) |
| `saves` | Steering mode, aids, ride height and joints kept over a game save and load; the loaded rover takes the keys and stands within 5 cm |
| `moon7` | Task 11: every ready-made rover drives 50 m on the Moon (no fallback, no fault, every wheel driven); the Tank Crawler's speed after 8 s of W within 20 % of the lab's 3.65 m/s |
| `boulderfield` | Task 11: Surveyor and Moon Buggy drive 30 m through a Moon boulder (clutter collisions on): 25 m or more, a wheel on rock, no fallback |
| `ridge` | Task 11: the Dune Runner leaves a Moon ridge found by `rover.findRidge` at 20 m/s or more, flies 0.5 s or more and lands or tumbles by physics with no fault |
| `planets` | Task 11: Surveyor and Dune Runner drive 50 m on Mars and on Earth |
| `perf` | Task 11: frame times over 600 uncapped frames with no rover and with five rovers driving, step and solver time per rover, managed allocations; frame caps and vsync logged |
| `soft-wheels-perf` | Task 9c: the `perf` scenario plus frame times with `rover.softWheels` off, on and off again (2026-12-16, `--profile perf`: 2.569, 2.568, 2.560 ms mean) |
| `warp` | Task 11: an orbiting craft at 100 000x with a parked rover on the Moon runs as fast as without it |
| `parking` | The parking fix: a Hauler goes on rails within 1.5 s of standing still (`rover.trace` `standToRails`) on the Moon, Mars and Earth, flat and on a slope; parked on Earth it leaves 100 000x alone; a push from a second rover and W wake it |

Batch C scenarios are written by `python3 tests/game/make-batch-c.py` (pass limits at its top, written before the runs); `functions`, `crew`, `moon7`, `ridge` and `planets` need `--mod pre-game,wing-walker`.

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
a file, though the editor would not take it as the root), for the close pictures below; and, into
`tests/game/vehicles-wing-walker/`, the seat craft of "Seats".

# Seats

`pg-seats-chassis-l` and `pg-seats-chassis-dune` are `pg-on-chassis-l` and `pg-on-chassis-dune` with two Wing Walker
External Seats side by side (Y +-0.46 on a stock plate across Frame L and across the Dune Frame's upper side rails).
The game refuses to load a design that names a part it lacks ("uses parts that are missing ... so it is not loaded"), so
they are not in the pre-game layer's folder: they would fail in every pre-game-only instance. Load both mods in an
instance of their own and copy the designs in by hand:

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game,wing-walker --instance pre-game-seats deploy
cp -r mods/pre-game/tests/game/vehicles-wing-walker/* .harness/instances/pre-game-seats/Vehicles/
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game,wing-walker --instance pre-game-seats launch --profile high
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game,wing-walker --instance pre-game-seats shots mods/pre-game/tests/game/shots/seats.json --sheet
```

On 2026-12-16 two seated kittens fitted on both frames, facing ahead; their helmets touch, and on Frame L the outer
armrests stand a few centimetres past the rails, as on the Lunar Roving Vehicle. The wing-walker layer also turns on
`graphics.vesselCubemapReflections`.

# Shot lists

| List | Shows |
|---|---|
| `parts` | The seven test craft held 250 km over Earth by day, each from ahead and from behind (14 pictures). Look for parts off their mounts, wheels not on their hubs, parts inside one another |
| `parts-close` | Written by `tests/game/make-close-shots.py`. Every part alone (`pg-show-*`) from 1.6 to 5 m by day, from ahead, side and behind; bodies also from above; cores also on the night side; both hands of each rocker-bogie also from 1.6 m on either side. Then six test craft from 1.8 to 4 m, five views each (119 pictures, about a minute). Use `--profile high` on `launch`. A part alone shows its bare metal far darker than the same part on a craft (seen 2026-12-16, with and without vessel cubemap reflections): judge metal on the `on-*` pictures, shapes and paint on the single ones |
| `parts-ground` | Written by `tests/game/make-close-shots.py --luna-noon <longitude>`. The four rover test craft standing on the Moon, sun 55 degrees up in the east, from four sides and from low down (20 pictures). The game starts every launch at the same moment, when Luna's noon (`call game.bodies`, Luna's `subsolar`) is at longitude 61.15. Nothing lights a shadow on airless ground, so these show how paint and metal read in sun alone |
| `wheels-ground` | The Surveyor and Dune stand-ins set down with `rover.place` on the Moon at latitude 0, longitude 26.15 (low sun at the game's start moment), braked 20 s, from low and close (8 pictures): every wheel on the visible ground, at most 3 cm off beyond the sinkage `rover.state` reports |
| `soft-wheels` | Task 9c: the Moon Buggy with `rover.softWheels` on, standing and rolling on the Earth pad (one picture off for comparison), standing on the Moon and on a Moon boulder, from 4 to 6 m with a narrow field of view |
| `seats` | The seat craft of "Seats", kittens in both seats, from 5 m (10 pictures) |
| `rovers` | Rovers moving on screen: the Hauler stand-in with A held (corner wheels turned left) from the front and close, the drive HUD over it at its default place, the Surveyor stand-in 4 s and 7 s into driving over a Moon boulder (`rover.place` `besideBoulder`, `onWheel`) |

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game shots parts --sheet
```

# In the editor

No scenario covers the editor yet; the 2026-12-15 check was by hand through the bridge (`editor.open`, `editor.load`,
`ui.pointer` with `game: true`, `editor.parts`), and it found every part in the Rovers category with an icon, and every
family attaching to our chassis and to a stock tank, panel and strut (`editor.parts` gives each the body as parent).
Things to know for the next one:

* The game takes no pictures in the editor; grab the window with Win32 `PrintWindow` (flag 3) from a DPI-aware process, or
  the picture comes out at a quarter size.
* The editor camera ignores `camera.orbit`; set `KSA.Program.MainViewport.GetCamera().Following.OrbitView.DistancePower`
  (metres for a 1 m target) and `.Elevation` (radians) with `reflect.set`.
* Picking a part is a press and a release over its icon; it then follows the pointer and a press and release over a part
  attaches it. The first part of an empty craft needs one more press and release before it lets go of the pointer; a press
  over the picker while a part is held drops it in the bin.
* A chassis has only node connectors, so it attaches to nodes (a tank's end) and not to faces.
