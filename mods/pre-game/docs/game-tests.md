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
| `complex.state` | The launch complex: running, rail length, the scene (counts, or why there is none), the site on the loaded world (latitude, longitude, height of the paths over the mean radius) or why there is none, the platform and the contract's status |
| `complex.survey` | Earth's ground for the complex. `latitude`, `longitude` (the pad), `radius` (350), `step` (25), `seaSearch` (6000): the flat disc around the layout's `flatten.centre` from the pad (range, slope, plane residuals), the decal's disc, the sea, biomes, the nearest stock pads and the site rule. `south`, `north`, `west`, `east`, `spacing` (500), `step` (50), `top` (10): every candidate pad in an area from one height grid, best first (Cape Canaveral at 25 m and 100 m spacing: 1.6 M samples, 3 s) |
| `complex.zones` | Ground clutter exclusion zones on Earth: the fill installed and following the camera, uploads so far, the pads competing, the six chosen (pad, radius) and what every ecotype's clutter data holds (null with clutter off). `rival` `first` or `last` patches a stand-in for another mod's fill (KSA-AndoyaSpaceport's kind) before or after ours for that one read. `ok` sums it up |
| `complex.ground` | The flattened ground in the site frame: terrain z every `step` (5) metres over the decal's flat core against `terrainZ` (the proving grounds' hill decal left out: `provingSkipped`), the worst point, and how far the layout and scene reach from `flatten.centre` against the flat core |
| `complex.options` | The launch complex's drawing switches: `draw`, `shader`, `shadows`, `lights` (each alone, so pictures with and without compare), `resetCounters`; returns them with what was drawn last frame (pieces, props, prop cells), CPU time per frame and bytes allocated per frame since the reset, missing static objects and any problem (the same block is `complex.state` `drawing`) |
| `complex.sun` | Local solar time at the site (12: sun on the meridian) and the sun's height there; `hours` runs the clock to that solar time, fast and slowing as it nears, then puts the speed back; `running` false when there (a shot list settles on it). `warp` (3000) the fastest speed used |
| `complex.camera` | Holds the main camera at `pos` [x, y, z] in the site frame looking at `at`, or at scene place `place` at eye height along its yaw; `fov` in degrees; `release` true gives the camera back. For fixed views that follow the layout |
| `complex.visit` | Sends the visiting kitten to a scene place (`place`) or, for tests, to `at` [x, y, zFloor] facing `yaw` degrees: the controlled or last visiting EVA kitten at the site is moved; only when there is none a free roster kitten comes out. Returns the result line, the visitor and the roster |
| `complex.where` | A vehicle (default the controlled one) in site metres: `pos`, `feet` (z minus the standing kitten's 0.404 m), speed, situation, each body axis dotted with up (`axesUp`; a standing kitten has z near -1), locomotion `mode`, tilt, every EVA kitten |
| `complex.walk` | `onPlatform`: waypoints in the platform's axes, riding with it. Walks the controlled kitten through `route` [[x, y, zFloor], ...] by real input (forward key, camera behind it looking at the next waypoint), `sprint`; without `route` the state: `running`, `outcome` (`arrived`, `stuck at ...`, `fell under the floor ...`), each waypoint reached, the deepest dip under the floor hints, a trace with `trace` |
| `complex.ray` | A ray straight down from `x`, `y`, `z` (`length` 40) through the simulations of the site's body: every hit with its distance, ours (`h` the static, `child` the collider), the game's ground or a body. Only what is in a simulation now, so near a body |
| `complex.platform` | The platform's state: `at` (vab, pad, between), `state`, `distance`, `speed`, `target`, `craft`, `onDeck`, `held`, `craftSituation`, `craftOffset` [along, across, up, tilt, turn] (metres and degrees off where it was taken on), `offRails`, `riders`, `drawnDistance`, `collidersAt`, `message`, `failures`, `problem`. `at` `vab` or `pad` puts it there at once (a jump: refused while something is on it) |
| `complex.roll` | `to` `pad`, `vab` or `stop`: as the window's buttons; `ok`, `message`, `obstacle` |
| `complex.editor` | `open` (the controlled kitten at the site opens the vehicle editor at the VAB landmark), `launch` (the editor's launch through `LaunchCheck.Run`), `confirm` (confirms every open game confirm popup, as the player's Yes), `switch` (control to the craft launched last); returns `open`, `location`, `opener`, `controlled`, `launched`, `lastLaunch` |
| `complex.menu` | Without parameters: `open` menu, `hint`, `hintId`, `lastPick`, `blockedAt`. `locate` an interactable's screen point (`screen` [x, y], for `ui.pointer`), `open` or `close` a menu; `pick` an id: what a right click at its centre picks now (`picked`: the id, "nothing" or "hidden by a wall") |
| `complex.vab` | The editor in the VAB: `room`, `everywhere`, `horizontal` set the options, `spawn` a part id as the parts list does, `distance` the orbit camera's metres. Returns `active`, `problem`, `anchor`/`deck`, camera clamps and `cameraInside`, `horizontal`/`turned`, each part's asmb +X axis (`parts`, `held`), `bounds`, and `endZ`/`endX` screen points for `ui.pointer` |
| `complex.heights` | `points` [[name, x, y, h], ...]: the game's height above the flat ground (`SiteFrame.TerrainHeight`) against `h`; `maxError`, `worst`, `rms`, each row |
| `complex.saved` | The saved section as it would be written now (`state`), what the last save or load did (`last`), hooks `installed`/`problem`, other mods' scene files (`extensions`, `added`, `skipped`) |
| `complex.dish` | `azimuth`, `zenith` (degrees, as the sliders), `stow`, `track`; returns `azimuth`, `zenith`, `moving`, `tracking` |
| `complex.physics` | Collision: installed, colliders, missing objects, simulations and statics now, counts (`syncs`, `added`, `removed`, `failures`, kitten-on-vehicle contacts); `collide`, `kittensOnVehicles` switch those; `measure` times the contact passes per frame from now on; `debug` lists each simulation's bodies and statics |
| `complex.window` | Opens or closes the launch complex window (`open`) |

`complex.*` live in the system's own assembly, which loads after the bridge's first scan: call `bridge.rescan` once after launch.

# Scenarios

**Test only where it can fail, and wait on conditions.** A long scenario tests the joints (floor height changes, edges, doors), not
the flat middles that `art/complex/check.py` already proves; a loop that waits runs inside the game behind one command the scenario
polls, ends each step the moment it is done and returns one table of failures. Full runs stay as `*-full`, for releases.

| Scenario | Proves |
|---|---|
| `smoke` | The mod loads, every system runs (`rovers: Running`), the pace patch is in and time compression is free: with no hold the clock runs at the chosen 100x; held at 5x only the pace drops (measured 5x, chosen still 100x); let go, it returns to 100x by itself |
| `complex-site` | The site: both landmarks among Earth's pads, the ground at `terrainZ` within 0.1 m (worst point logged), the clutter zones ours with and without a rival fill, the far stock pad Mahia LC-1A getting its zone back when the camera is there; at noon with the camera outdoors no light of the site sent or even ranked; pictures of the clearing. Run it with profiles `low` and `high` (clutter on) and with clutter off (a local profile setting `graphics.groundClutter` false); the game's clutter collisions are off by default (`simulation.groundClutterCollisions`) |
| `complex-visit` | One visiting kitten at every scene place: made once from a free roster kitten, then moved; upright (`axesUp` z under -0.98), centre of mass 0.40 m over each floor (plaza, reception, Mission Control at 14.6, VAB gallery at 8, VAB floor, Science Center, Astronaut Hall, the LC-1 deck, the ground station), one EVA kitten in all; pictures of Mission Control and of the window. Run it right after launch |
| `complex.walk.joints` | `hops` [[[x, y, z], ...], ...] starts the joint walk inside the game (kittens made and moved at the simulation's safe point); without: `running`, `done`, `hopsDone`, `hops`, `seconds`, `worstDip`, `failed`, `failures` [[hop, x, y, z, what], ...]; `stop` ends it |
| `complex-walk` | The fast walk, about 95 s: `complex.walk.joints` runs 28 hops inside the game, one across each joint of the full walk's routes (a change of floor height: ramp and stair ends, steps; joints within 2 m are one hop), from 1 m before to 1.5 m past, by real input; a hop ends on arrival or after 2 s without headway. Hops come from `tests/game/walk-joints.py` (run it after a route changes). Known failure: the last hop on the pad stair, stuck at (12.0, -47.3). |
| `complex-walk-full` | For releases only (about 20 minutes, 1056 s of sleeps). A kitten walks the eight routes of `art/complex/check.py` (`tests/game/complex/routes.json`, written by `dump_routes.py` with Blender's Python) by real input, each ending `arrived` and never more than 0.35 m under the floor hints. Four stop today and are optional until the art side changes them (measured 2026-12-16): the plaza paving ends 1.7 m short of the entrance ramp at about (-306, -76), so the kitten steps down 0.16 m onto the terrain and cannot climb the ramp's foot; the same 4 m before the pad ramp at (12, -114); the VAB stair's ramp ends 0.075 m under the gallery floor at about (-333.6, -36.2), enough to stop it; and the Mission Control route's straight line from (-371.6, -57.8) to (-363.6, -55.8) crosses the gallery's inner balustrade (needs a waypoint on the arc). About 20 minutes |
| `complex-rollout` | The platform with the default Rocket rolls to the pad (a kitten walks on the rolling deck, then 1000x), stops at the pad with the craft 0 m and 0 degrees off; engines running and a kitten on the rail refuse a roll; a kitten put on the rail ahead stops it; the rocket destroyed while rolling leaves it rolling empty. Pictures from Mission Control and at the pad. About 6 minutes |
| `complex-launch` | The kitten opens the editor at the VAB, launches the Rocket onto the platform and gets control back; a second launch asks (platform occupied) and recovers the first; leaving without a launch returns control; LC-1 launches with the platform in the VAB and while rolling put it at the pad first; a rolled-out rocket flies off it to 1 km. About 5 minutes |
| `complex-dish` | Right clicks by the harness pointer open the menus of dish, platform, rail console, design station and a cart; the kitten's hint and F; the dish turns to 90/45 through 100x, stows, tracks a rocket on LC-1. Pictures of a menu and the dish. About 3 minutes |
| `complex-editor` | The editor opened from the VAB floor stands in the VAB (camera kept inside when pulled out to 100 m), the stock room with the option off; Horizontal lays the first tank and a held tank along north, a rover core stays as built, the lying craft loads lying and the choice stays for the session; a horizontal craft launched stands on its side at deck height. Pictures of a rocket and a rover in the VAB |
| `complex-proving` | `complex.heights` at 40 points (20 obstacles, every track's joints, from `proving_terrain.height` run in Blender's Python, `tests/game/proving-points.py`) within 5 cm; a kitten and a physics ray at the grounds; a picture from the gate |
| `complex-save` | Fixtures `tests/game/mods/complex-testmod` and `-broken` (deployed by `ksa-agent.json`): one file added, two skipped by name; the hut's sign opens by action from outside and is hidden by its wall from inside; saved with the Rocket rolling out and the dish aimed, loaded after moving both: platform rolling from its distance with the rocket held, dish where it was, arrives at the pad |
| `parts` | Every rover part loads and attaches: each of the seven test craft below spawns on the pad, keeps every part of its design for two seconds (a part whose template failed, or a joint that broke, would drop out) and weighs what parts.md says. Between them they use all 25 rover parts, on our chassis and on a stock tank, panel and strut |

# Test craft

`tests/game/vehicles/pg-on-*`, written by `python3 tests/game/make-part-vehicles.py` from `assets/PreGameRovers.xml` (connector
and sub-part order) and the stock parts' XML beside the repository. Run it again after changing a part's connectors or
sub-parts. `ksa-agent.json` names the folder, so `deploy` installs them.

| Craft | Parts | Mass (kg) |
|---|---|---|
| `pg-on-chassis-s` | Rover Body S, CoreS, BatteryS, both RockerBogieS, 6 MotorS and WheelScout | 45.7 |
| `pg-on-chassis-m` | Rover Body M, CoreM, BatteryM, the mast, both RockerBogieM, 6 MotorM, WheelChevron in front, WheelFineTread behind | 357.0 |
| `pg-on-chassis-l` | Rover Frame L, CoreM, BatteryL, 4 CornerL, MotorL and WheelMesh | 244.6 |
| `pg-on-chassis-dune` | Dune Frame, CoreM, 2 BatteryL, 4 CornerXL, MotorXL and WheelSpring | 552.0 |
| `pg-on-tank` | a stock 1 m tank lying down (96.6 kg dry), CoreM and BatteryM on top, a CornerL on each side, a bare MotorS with WheelScout and a bare WheelScout on its skin | 176.6 |
| `pg-on-panel` | a stock panel (0 kg in the game), CoreS, BatteryS, 4 MotorS with WheelScout on its edges | 13.3 |
| `pg-on-strut` | a stock strut cube (0 kg in the game), CoreM, BatteryS, CornerXL with MotorXL and WheelSpring on both sides, a CornerL stacked on its end node with MotorL and WheelMesh, a bare MotorS with WheelScout and a bare WheelScout | 186.6 |

# Shot lists

| List | Shows |
|---|---|
| `parts` | The seven test craft held 250 km over Earth by day, each from ahead and from behind (14 pictures). Look for parts off their mounts, wheels not on their hubs, parts inside one another |
| `complex-survey` | The launch complex's site candidates: a Surveyor rover at the centre of each candidate's flat disc, from kitten height to the north and south and from 1.4 km. Look for the ground cover (it was pine forest on grass) and the light |
| `complex` | The launch complex's fixed views, kept until the project ends: from the air (south-east, pad side), plaza toward Mission Control, the VAB door, reception, Mission Control toward the pad, the gallery over the platform, Science Center, Astronaut Hall, pad and trench, dish, at 12.5 h local solar time; the whole site at dusk (17.2 h) and night (21 h). Cameras by site coordinates or scene places (`complex.camera`), time by `complex.sun`, so they follow the layout. Look for glass that reads as glass, shadows under the frames, lit rooms at dusk |
| `complex-night` | The site by night (integration.md, "Lights"): lights sent and frame time at noon outdoors and in reception with lights on and off, the plaza and the site at dusk (17 h), then at 21 h the plaza at outdoor gains 0.3 to 2.4 and the reception steps at indoor gains 0.3 and 1.2 (defaults 0.6), frame time on the plaza on and off, the road to the pad, the pad with a rocket, the VAB door, the reception steps, the site from 400 m and 1.5 km. Look for warm pools that just touch, no burnt-out spots, faces readable, dark fields |

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game shots parts --sheet
```

# In the editor

No scenario covers the editor yet; the 2026-12-15 check was by hand through the bridge (`editor.open`, `editor.load`,
`ui.pointer` with `game: true`, `editor.parts`), and it found every part in the Rovers category with an icon, and every
family attaching to our chassis and to a stock tank, panel and strut (`editor.parts` gives each the body as parent).
Things to know for the next one:

* The VAB in the editor (`complex-editor`) is pictured the same way; `ksa-agent` shots are refused there. Its pictures need the
  sun up at the site (`complex.sun`) before the editor opens: the editor's sun is placed when it opens.
* The game takes no pictures in the editor; grab the window with Win32 `PrintWindow` (flag 3) from a DPI-aware process, or
  the picture comes out at a quarter size.
* The editor camera ignores `camera.orbit`; set `KSA.Program.MainViewport.GetCamera().Following.OrbitView.DistancePower`
  (metres for a 1 m target) and `.Elevation` (radians) with `reflect.set`.
* Picking a part is a press and a release over its icon; it then follows the pointer and a press and release over a part
  attaches it. The first part of an empty craft needs one more press and release before it lets go of the pointer; a press
  over the picker while a part is held drops it in the bin.
* A chassis has only node connectors, so it attaches to nodes (a tank's end) and not to faces.
