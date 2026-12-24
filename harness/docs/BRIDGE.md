---
type: Reference
title: The in-game bridge
description: The AgentBridge mod's protocol, every built-in bridge command (the vehicle editor's included), frame pacing, how a mod contributes commands of its own, and the game patches it installs.
tags: [harness, bridge, agent-bridge, commands, testing]
resource: ../src/AgentBridge/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# The in-game bridge

`agent-bridge` is a StarMap mod that lets a program outside the game drive and observe it: place vehicles, fly them,
move the camera, take pictures, read state, run console commands. It is the game half of the harness; the
controller (`ksa-agent`, see [HARNESS.md](HARNESS.md)) is the other half. The bridge knows nothing about any
particular mod under test.

Everything below marked *run in the game* was exercised on KSA 2026.11.25.5949 under StarMap 0.5.4 on the
Apple-silicon port. On Windows (December 2026, the installed game under StarMap 0.5.4) the bridge has run the
smoke scenario and purrTTY's scenarios, which use `game.state`, `bridge.mods`, `vehicle.info`, `ui.set`,
`ui.pointer`, `bridge.wait`, `shot` and purrTTY's own commands; the rest has not been run there. Nothing has been
run on Linux; the code has no platform-specific branches, but that is a claim about the source, not a test
result.

## Protocol

The bridge listens on the loopback interface. One request is one line of UTF-8 JSON and gets one line back; a
connection can carry any number of requests, one after another, and several connections can be open at once.

```
request   {"id": 7, "token": "...", "method": "vehicle.info", "params": {"id": "Rocket"}, "timeoutMs": 30000}
success   {"id": 7, "ok": true, "result": {...}, "frame": 1234, "ms": 3.1}
failure   {"id": 7, "ok": false, "error": {"code": "invalid_params", "message": "..."}, "frame": 1234, "ms": 0.2}
```

At start the bridge writes `<instance>/agent-bridge/endpoint.json` with `host`, `port`, `token`, `pid`,
`startedUtc`, `bridgeVersion`, `gameVersion` and `protocol`. The port is chosen by the operating system and the
token is new on every run unless the environment fixes them. `<instance>` is the game's user-data folder, the one
StarMap is given as `-InstancePath`.

| Error code | Meaning |
| --- | --- |
| `bad_request` | The line was not a JSON object with a string `method`. |
| `unauthorized` | Missing or wrong `token`. |
| `unknown_method` | No such command; `bridge.commands` lists them. |
| `invalid_params` | A parameter is missing, of the wrong kind or out of range. The message names it. |
| `not_ready` | The game is not in a state where the command makes sense: still loading, in the editor, no vehicle. |
| `timeout` | The command started and did not finish within `timeoutMs` (default 30 s, at most 1 h). |
| `main_thread_idle` | The game's main thread did not pick the command up in time: loading screen, modal loop or hang. |
| `failed` | The command threw, or the game refused what it asked. The message says which. |
| `shutting_down` | The game is exiting. |

Environment variables the bridge reads:

| Variable | Effect |
| --- | --- |
| `STARMAP_INSTANCE_PATH` | The instance folder, when `-InstancePath` is not on the command line. |
| `KSA_AGENT_PORT`, `KSA_AGENT_TOKEN` | Fixed port and token instead of generated ones. |
| `KSA_AGENT_FPS`, `KSA_AGENT_IDLE_FPS` | Frame-rate caps, see [Frame pacing](#frame-pacing). Unset or 0: no cap. |
| `KSA_AGENT_ALLOW_UPDATE_CHECK=1` | Leaves the game's launch-time version check alone (see [Patches](#patches-into-the-game)). |

## Where commands run

A few commands (`bridge.ping`, `bridge.status`, `bridge.commands`, `bridge.log`, `bridge.pacing`) are answered on
the connection's own thread, so they work while the game is loading or its main thread is stuck. `bridge.status`
reports `mainThreadIdleMs`, which is how a controller tells "loading" from "hung".

Every other command runs on the game's main thread, once per frame, at the **simulation point**: right after the
game has applied its own queued input events (`InputEvents.ApplyInputEvents`, called from `Program.PrepareFrame`).
At that moment the previous frame's solver jobs have finished and been applied and the next ones have not started,
so simulation state can be read and changed without racing a worker thread, and what a command reads is the state
for `Universe.GetElapsedTime()`. `game.state` reports `atSimPoint`.

If a game update moves that method, the patch is not installed, commands run from StarMap's after-frame hook
instead, and the commands that change simulation state directly refuse with `failed` rather than risk a race.
Reads, the camera, screenshots, time and the console still work.

A command can span frames (teleport, wait, capture). While one does, later commands on other connections still
run; the time limit covers the whole command.

## Conventions

- SI units; angles in degrees. Times are simulation seconds unless a name says otherwise.
- Vehicle and body ids are the game's (`vehicle.list`, `game.bodies`). A vehicle parameter left out means the
  controlled vehicle.
- **Altitude** is above the body's mean radius; `radarAltitude` and `aboveTerrain` are relative to the terrain
  under the vehicle.
- **Directions** are `[east, north, up]` at the vehicle. `heading` is clockwise from north (90 = east);
  `flightPathAngle` is above the horizon, negative descending.
- **Velocity** is relative to the rotating surface, which is also relative to the air (the game has no wind), unless
  `velocityFrame` is `"inertial"`.
- **Attitude** follows the game's body axes: +X is the nose, +Y the right side, +Z down. `attitude` names where the
  nose points: `prograde` and `retrograde` along and against the air velocity, `up` and `down` along the local
  vertical, `explicit` with `forwardEnu` (and `upEnu` for the direction of the vehicle's top). `yaw` (nose right),
  `pitch` (nose up) and `roll` (right side down) are then applied in that order; with `prograde`, `pitch` is the
  angle of attack. Telemetry reports `noseToVelocityAngle`: 0 flying nose first, 180 tail first.

## Commands

`bridge.commands` (optionally with `prefix`) returns the live list with every parameter; a `!` after a parameter's
type marks it required. This is the map.

| Group | Commands | For |
| --- | --- | --- |
| Bridge | `bridge.ping`, `bridge.status`, `bridge.commands`, `bridge.mods`, `bridge.log`, `bridge.wait`, `bridge.pacing`, `bridge.frameTimes`, `bridge.rescan` | Reachability, health, the command list, which mods beside the bridge have their entry assembly loaded (`allLoaded`, the shared smoke test's check), waiting frames or real seconds, frame caps, frame-time measurement. |
| Game | `game.state`, `game.quit`, `game.bodies`, `game.locations`, `game.saves`, `game.save`, `game.load` | Scene and patch status, clean exit, the system's bodies and their named sites, save games. |
| Time | `time.get`, `time.set`, `time.advance` | Simulation speed (0 pauses), and running the clock forward by a known amount. |
| Vehicles | `vehicle.list`, `vehicle.info`, `vehicle.control`, `vehicle.destroy`, `vehicle.refill` | What exists, full telemetry, which one is controlled. |
| Placement | `vehicle.place`, `vehicle.setOrbit`, `vehicle.setAttitude`, `vehicle.land`, `vehicle.release`, `vehicle.waitUntil`, `vehicle.protect` | Putting a vehicle in a flight condition and keeping it there; see below. |
| Designs | `vehicle.saves`, `vehicle.spawn` | The vehicle designs the game knows and launching one. |
| Editor | `editor.state`, `editor.open`, `editor.place`, `editor.load`, `editor.save`, `editor.parts`, `editor.edit`, `editor.exit` | Open the editor on a new craft or the controlled vessel, place parts, load and save designs, list and edit parts, then leave with or without a launch. |
| Flying | `vehicle.controls`, `vehicle.engine`, `vehicle.stage`, `vehicle.input`, `vehicle.unlockControls` | Engines, throttle, staging, and any of the game's vehicle input actions. |
| Camera | `camera.get`, `camera.orbit`, `camera.mode`, `camera.turn` | An orbit camera around any vehicle or body, by frame, azimuth, elevation and distance; turning the camera where it stands (looking out of a window in IVA). |
| Capture | `capture.screenshot`, `capture.shots` | A PNG of the frame; a whole list of them in one command, each after its scene has settled. |
| Window | `window.get`, `window.set` | Window and framebuffer size. |
| Shaders | `shader.list`, `shader.reload` | Recompiling shader assets from disk while the game runs. |
| Interface | `ui.set`, `ui.popups`, `ui.pointer`, `ui.keys`, `console.run`, `console.tail`, `console.commands` | Hiding the interface, closing popups, a pointer and typing for menus and windows, the game's own terminal. |
| Reflection | `reflect.get`, `reflect.set`, `reflect.call`, `reflect.members`, `reflect.types` | Anything else in the process, by path. |

`reflect.*` is the escape hatch and the discovery tool: `reflect.members {"path": "KSA.Vehicle", "filter": "Thrust"}`
answers "what does the game call this" faster than reading a decompilation, and `reflect.get`/`reflect.call` reach
whatever no command covers yet. A path is a type name followed by members, indices and calls, for example
`KSA.Program.ControlledVehicle.Parts.Count`.

### Telemetry

`vehicle.info` (also returned by the placement commands) gives, for one vehicle: `situation`, `onRails`,
`latitude`, `longitude`, `altitude`, `radarAltitude`, `speed` (`surface`, `inertial`, `vertical`, `horizontal`),
`heading`, `flightPathAngle`, `air` (the body's atmosphere evaluated at the vehicle as `model`, and what the game's
physics last used as `physics`: pressure, density, temperature, speed of sound, Mach number, dynamic pressure),
`attitude`, `orbit` elements, `mass`, `loads` (g and dynamic pressure with the vehicle's limits), and the inertial
position and velocity. `air.physics` is zero while a vehicle is on rails; `air.model` is always there inside an
atmosphere. `sun` is where the star stands in the vehicle's sky: `elevation` above the horizon (negative at night)
and `azimuth` clockwise from north.

### Placing a vehicle

`vehicle.place` teleports a vehicle to a point over a body with a velocity and an attitude. It builds the orbit
through that state and applies it the way the game's own teleport event does, then reads the result back. A state
the game cannot turn into a trajectory is reported as `failed` (the game itself only logs it).

```json
{"method": "vehicle.place", "params": {
  "altitude": 60000, "speed": 7200, "flightPathAngle": -2, "heading": 90,
  "attitude": "retrograde", "hold": "state"}}
```

`localSolarTime` can stand in for `longitude`: hours from 0 to 24 at the point right now, 12 under the star, 0
opposite it, 6 on the sunrise side and 18 on the sunset side. It decides the lighting, which changes what a picture
shows more than anything else. `game.bodies` gives each body's `subsolar` latitude and longitude for the same
purpose. *Run in the game:* a vehicle placed at Earth's sub-solar point reported a sun elevation of 90.00, at the
opposite point -89.99, and 90 degrees east of noon -0.03.

`hold` chooses what happens next:

| `hold` | Behaviour | Use |
| --- | --- | --- |
| absent, `"none"` | The vehicle flies on from the state. Aerodynamic torque will turn most vehicles within seconds. | One-shot placement. |
| `"state"` (or `true`) | The whole state is re-applied every frame. Position, speed and attitude stay exactly as asked; the air and the loads are live; nothing evolves, so the vehicle does not slow down and anything that integrates over time sees a constant condition. | Looking at one flight condition for as long as needed. |
| `"attitude"` | The vehicle flies its real trajectory and decelerates under drag; only its attitude is put back every frame, relative to its current velocity. | A whole entry without tumbling. |

Both holds end with `vehicle.release`, a new placement, or the vehicle's disposal. *Run in the game:* a vehicle
held with `"state"` at 55 km and 6500 m/s stayed there to the last digit for the duration; with `"attitude"` it lost
speed at the same rate as an unheld one while its nose-to-velocity angle stayed at 180; an entry from 110 km to 4 km
ran at 8x speed in under a minute. Neither hold changed the frame time measurably.

`vehicle.setAttitude` turns a vehicle in place (with `hold: true` it starts an attitude hold). It teleports the
vehicle onto the orbit through its current state rather than using the game's attitude-only teleport, because that
path stops a vehicle that is flying in an atmosphere dead.

`vehicle.setOrbit` takes periapsis and apoapsis altitudes (or eccentricity), inclination, node, argument of
periapsis and time since periapsis. `vehicle.land` stands a vehicle on the surface at a named site or a latitude and
longitude, using the game's own surface teleport. Placements outside the body's sphere of influence or at its centre
are refused.

`vehicle.waitUntil` lets the simulation run, optionally at a higher speed, until one quantity of a vehicle goes
below or above a value, then restores the speed:

```json
{"method": "vehicle.waitUntil", "params": {"quantity": "altitude", "below": 60000, "speed": 8}, "timeoutMs": 120000}
```

Quantities: `altitude`, `radarAltitude`, `surfaceSpeed`, `inertialSpeed`, `verticalSpeed`, `flightPathAngle`,
`mach`, `dynamicPressure`, `g`. It stops within one frame's step of the value; `reached` is false if `maxSeconds`
of simulation time ran out first.

`vehicle.protect {"enabled": true}` stops the game from destroying vehicles or breaking parts off, for every
vehicle. The events it held back are listed (repeats merged, with a count), so a run can still tell that a vehicle
would have been lost and why. It is off by default: a test of break-up wants the opposite.

### Vehicle designs

A design is a folder with `meta.toml` and `vehicle.xml`. Those under `<instance>/Vehicles` are the game's saved
vehicles, the list its "Launch Existing Vehicle" menu offers; `vehicle.saves` lists them as `source: "saved"`, and
the ones that ship with the game as `source: "default"`. `vehicle.saves {"refresh": true}` rescans the folder, so
designs copied in while the game runs appear without a restart.

A design's `id` is the `name` written in its `meta.toml`, not the name of its folder: the game reads the one and
ignores the other, so the two differ for a folder that was renamed or copied by hand. `vehicle.saves` gives both
(`id` and `folderName`).

`vehicle.spawn {"save": "<id>"}` launches one the way that menu does: it builds the part tree from the XML, stands
it on the surface at a site (the game's default launch site unless `body` and `site` or `latitude`/`longitude` say
otherwise), takes control of it and points the camera at it. `save` is the design's id or, when no design has that
id, the name of its folder. The reply is the new vehicle's telemetry, with `design` and `removed`. Follow it with
`vehicle.place` or `vehicle.setOrbit` to put it anywhere else. A spawned vehicle has no crew;
`vehicle.unlockControls {"enabled": true}` turns on the game's own "Override Is Controllable" debug switch if it
then refuses control. Since KSA 2026.12.16 a craft that could be controlled but has no able crew and no signal refuses
the player: a held `vehicle.input` lasts one update and stock buttons and keys do nothing. The debug switch brings
held input and engines back but not the buttons and keys; a scenario that needs those seats a kitten, or sets
`KSA.Universe.Rules.RequireSignal` false with `reflect.set` and true again at its end.

The game builds the new vehicle where it is told to, also when something is already there; the two then overlap,
and both break apart within a frame or two. So a spawn onto a site where a vehicle stands (within 150 m, on or
just above the ground) is refused with the names of what is there, unless one of these is given:

| Parameter | Effect |
| --- | --- |
| `clearSite: true` | The vehicles standing on the site are removed first. |
| `replace: true` | The vehicle that already has the requested `id` is removed first, wherever it is. Without it a number is appended to the id. |
| `latitude`, `longitude` | The new vehicle goes somewhere else. |

`{"save": "X", "id": "TestArticle", "replace": true, "clearSite": true}` is the form for a test that launches its
own vehicle: it can run any number of times and always starts with exactly one fresh `TestArticle`.

*Run in the game:* a folder design whose `meta.toml` name differed from its folder, launched by folder name; two
bare-XML designs; a second launch onto the occupied pad refused; `replace`, `clearSite` and other coordinates;
a launch after the earlier vehicle had been moved to 60 km. Before the guard existed, three launches onto one pad
left 26 fragments.

### The vehicle editor

`editor.open` opens the editor as its menus do: on a new, empty craft (Build New Vehicle), or with `vessel: true`
on the controlled vessel (the editor toggle). For a new craft, `location` supplies the initial launch location
key through `VehicleEditor.StartingLocation`. The editor defaults to the first entry if the key is missing
on the current body. Check the selected site before launching.

`editor.place` builds one part at a time. For the root, supply just `template`, a catalogue part id.
The command checks the picker filters and the editor's root rule and calls `VehicleEditor.SpawnPart`.
For later parts supply `parent` (the editor id returned as `id`) and choose how to aim.

* For a surface, give `face` (`+x`, `-x`, `+y`, `-y`, `+z` or `-z`, the side to view from) and a point
  on the surface, `x`, `y`, `z` in assembly metres. Coordinates default to zero. KSA raycasts the surface.
* For a stack, give `connector` (the free key on the parent) and `mount` (the free key on the new part).
  An edge joint (panels) works the same way, but the game only offers a held part's outermost edges, first the ones
  as long as the target edge: a 2 x 0.5 m panel joins by a 2 m side or a 0.5 m end, never by a stretch of its side.
  A miss names the pair it saw.
  In a windowed game the editor looks for edges off by the window's position on the desktop (`VehicleEditor.ResolveEdge` adds
  `IViewport.Position` to the edge, not to the cursor), so the command aims that much further for an edge. Players in a window meet the same offset.
  The command turns the held part almost half a revolution if the two connectors point the same way, so the game's native stack snap can seat it without an ambiguous half-turn twist.
* If a part is already in hand, omit `template`. To test a catalogue button itself, use `ui.pointer`
  to pick the part and check the returned `template` after placing it.

Placement uses the editor's orthographic orbit view at 5 m and leaves it there. The target has to be on screen:
give a larger `distance` for the ends of a craft more than about 4 m long. An optional
`azimuthOffset` in degrees separates overlapping connectors in the side view. Give all three target
coordinates for an oblique view. The command moves the editor cursor, waits for the game's snap preview
and calls `DropGrabbedPart` only when the parent and requested snap match. A miss fails with the part
still held. The result includes `kind`, `parent`, assembly `position` and `rotation` (quaternion xyzw),
`parts` and `looseGroups`. Use `editor.parts` to inspect the resulting trees.

`editor.load {"name": "<design>"}` loads a saved design as
double-clicking it in the Vehicle Saves window does: it becomes the craft, or a loose part group when there is
one. `editor.save {"name": "<name>"}` saves the craft through the game's own `UncompressedVehicleSave.FromRootPart`
(replacing a design of that name) and returns its folder. `editor.exit` leaves without the unsaved-changes
prompt. Its `launch: true` sets the launch flag directly and skips `LaunchCheck.Run`. Use the editor's
Launch Vehicle button or a command that runs its checks to test launch validation. Editing a vessel
takes the changes back to flight either way. `editor.state` reports the editor, its craft (parts, loose groups,
unsaved changes) and the saved designs. `editor.parts` lists the craft and each loose part group with its root and
every part's editor id (the id the editor keeps through undo and redo), template and parent. `editor.edit
{"action": "delete" | "detach" | "reroot", "part": <editor id>}` does what the Bin, dragging a part off the craft,
and the part menu's Reroot do, recorded for undo, and returns `editor.parts`. `move` (`x`, `y`, `z` metres),
`rotate` (`axis`, `degrees`, about the part's origin) and `scale` (`factor`) do what the TRANS, ROTATE and SCALE
tools do: the part and what hangs from it, or with `sub` (an index into its sub-parts) that sub-part alone. Undo and redo have no command: `reflect.call {"path": "KSA.Program.Editor",
"method": "Undo"}` (or `Redo`) does it.

Flight commands (`time.set`, `vehicle.place` and the like) refuse while the editor is open, so a scenario that
fails inside it leaves the next run refused at its first step: `editor.exit` first. The game takes no screenshots
in the editor (`ScreenshotCapture.Request` returns early, and the editor renders through its own `RenderEditor`
path that never runs the capture steps), so `capture.screenshot` refuses there; grab the window with Win32
`PrintWindow` and `PW_RENDERFULLCONTENT` instead.

*Run in the game:* Influenced's `editor` scenario (2026-12-09, AlexPC): a new craft, a design loaded and saved,
the controlled vessel edited and returned, undo and redo of a load, a launch from the editor.

### Flying

`vehicle.engine {"on": true, "throttle": 0.5}`, `vehicle.stage`, and `vehicle.input`, which sends any of the game's
input actions to a vehicle exactly as a key binding would (`state`: `tap`, `press` or `release`). The actions
vehicles act on are listed in the command's summary. `vehicle.controls` reads the result.

`vehicle.destroy` removes a vehicle without an explosion. When it was the controlled one the game hands control to
another vehicle of its choosing; the reply says which, and `vehicle.control` picks a different one.

### Camera and pictures

The [studio profile](studio.md) enables `studio.load`, `studio.view`, `studio.state`, `studio.pose` and `studio.clear`.
Use `studio.pose` to inspect animated model transforms and native light origins and directions in scene space.
They use the normal shot queue and capture commands. The launcher passes the repository root through
`KSA_AGENT_STUDIO_ROOT` so scene paths resolve independently of the game's working directory.

`camera.orbit` points the main camera at a vehicle or body: `frame` is one of the game's camera frames (`Chase`
follows the velocity, `Surface` the local horizon, `Orbit`, `Parent`, `Stars`, ...), `azimuth` and `elevation` in
degrees, and `distance` in metres or `distanceRadii` in multiples of the target's bounding radius. It never changes
which vehicle is controlled. The camera arrives at once and at rest: the command also ends the game's flight to a new
target and stops the spring the camera follows its view with, which would otherwise carry it past the goal for up to a
second. A picture can follow right away.

`camera.turn` turns the camera where it stands, as the mouse would: `yaw` degrees to the right, then `pitch`
degrees up, about the camera's own axes. In IVA, the first-person view from a seat (`camera.mode` IVA), that is
how to look out of a window; the game keeps the turn and holds the view within its limits for the seat.

`capture.screenshot` uses the game's own capture: the finished frame is read back from the GPU, so the window does
not have to be visible, focused or on screen. By default the picture is the 3D scene alone; `hud` keeps in-world
gauges and orbit lines, `ui` captures the window as shown. `scale` renders the scene at a multiple of the window's
framebuffer (2 gives a 3840x2160 picture from a 1920x1080 framebuffer), which is how to get a detailed picture
without running the game at that size. `warmFrames` renders extra frames first; clouds and exhaust need about 30
after a camera cut. The reply has `path`, `width`, `height` and `bytes`. The picture is of the simulation at the
moment of capture: pause first (`time.set {"speed": 0}`) when the exact instant matters.

### A list of pictures

`capture.shots` takes pictures whose views are known beforehand, without a round trip for each step. The list is
checked as a whole before anything runs (the file format is the same: [HARNESS.md](HARNESS.md#shot-lists)). For each
entry of `shots`, in order:

1. `calls`: bridge commands that set the scene, the mods' own included. When one fails (and is not `optional`) the
   picture is left out.
2. `settle`: a command asked once a frame until every condition in `until` has held for `holdFrames` frames (3) and
   `holdSeconds` (0). A condition has a `path` into the result (`craft[0].cells`, or `craft[*].cells` for every one; a
   path that finds nothing never holds) and any of `equals`, `min`, `max` and `steady`, which says how far the value
   may move while it is held. After `timeoutSeconds` (30) the entry counts as failed and its picture is still taken.
3. `warmFrames`: more frames, for what no command can tell has settled.
4. The picture, `<name>.png` in `folder`, with `ui`, `hud` and `scale` as for `capture.screenshot`.
5. `record`: commands whose results go into the manifest beside the picture.

An entry with `"picture": false` only sets the scene for the ones after it; when it fails the list ends, because the
rest would show something else. `defaults` holds `settle`, `warmFrames`, `record`, `ui`, `hud` and `scale` for every
picture that does not give its own, and `null` switches one off. `fps` sets the frame cap for the list (0: none) and
puts it back; `stopOnError` ends the list at the first failed picture. The reply, also written as `shots.json`, says
for each entry how long it settled (`settleMs`), waited for the disk (`diskMs`) and took (`ms`).

The time goes into the scene, not the file: the game reads the frame back within two frames and compresses the PNG
on another thread for some 150 ms, and the queue sets the next scene meanwhile. It waits for that file only before
asking for the next picture, because the game names files by the second.

*Waiting less:* let the scene come to rest at a higher simulation speed (`time.set`) and go back to 1 before the
pictures; watch a value that says it is at rest, with `steady`, instead of a fixed time.

### Menus and windows without a mouse

`ui.pointer` sends pointer events to the game's ImGui: `x` and `y` move the pointer (pixels from the window's top
left corner, in the window's own units, which are half the framebuffer's on a Retina display), `down` presses or
releases a button, `click` presses it and releases it on the next frame, `doubleClick` does that twice, and
`wheel` turns the mouse wheel by a number of notches (negative scrolls a window's contents down). That
is enough to open a menu, walk into a submenu and choose an entry, or to press a button in a window, and a
`capture.screenshot` with `ui` shows the result. No real pointer moves and the 3D scene sees nothing, so this
does not orbit the camera or pick a part. With `game` it does: a move also goes to `Program.OnCursorPos` (the
vehicle editor's hover follows it) and a `down` press or release to `Program.OnMouseButton`, as a real mouse's
do, through every hook mods have on that path. `game` takes `down`, not `click`: a hand's release comes frames
after its press, and a game that acts on the release (the vehicle editor picks a part up on it) is only tested
that way. `ui.keys` types into a text field that is open: `text` types characters,
then `key` presses and releases one key by its ImGui name (`Enter`, `Escape`, `Tab`, `Backspace`). A value in a
window that can be dragged opens as a text field, its old text selected, when it is double-clicked, so
`doubleClick` on it, a few frames, `ui.keys` with the new value and `Enter`, and a few frames more set it.

- Move first, wait a few frames (`bridge.wait`), then click: an item is clicked only if the pointer was already
  over its window in the frame before, as a hand's always is.
- A submenu opens after the pointer has rested on its entry for a moment; wait about 30 frames.
- A real mouse moving over the game's window sends its own position and takes the pointer back. Keep it away
  while a test runs. One resting anywhere, over the window or not, does not: the game's ImGui backend sends the
  real cursor's position every frame while its window has the focus and it has not seen the cursor come in,
  and a move of `ui.pointer` tells it the cursor is in, as a hand's coming in would. The reply's `held` says
  whether it takes the pointer to be over its window.
- Positions are found from a picture: take one with `ui`, read the pixel, halve it when `window.get` reports
  `pixelsPerUnit` 2.
- The game hides its menu bar when its "Auto-Hide Menu Bar" setting is on and the pointer is below the top line.
  `reflect.set {"path": "KSA.GameSettings.Current.Interface.AutoHideMenuBar", "value": false}` turns it off for
  the session.

### Shaders without a restart

The game compiles a mod's shaders once, when it loads the mod's assets, so normally every shader change costs a
restart. `shader.reload` recompiles shader assets from their files while the game runs, chosen by `mod`, id
`prefix` or `ids`:

```json
{"method": "shader.reload", "params": {"mod": "sky-fawkes"}}
```

Each shader comes back with `ok`, `changed` and, when it did not compile, the compiler's message with file and
line. A shader that fails keeps its old module, so the scene goes on drawing the last version that compiled. The
command edits nothing itself: change the files in the installed mod (`<instance>/mods/<id>/...`), which is what
`ksa-agent deploy --build --force` does from the source tree.

It uses the game's own recompile step (`ShaderReference.DoLoad`, internal, reached by reflection), which replaces
the asset's module and destroys the old one. The game's passes pick the new module up when they next build a
pipeline. **A mod that builds its own pipelines has to cooperate**: read the module from the shader asset every
frame, and when it differs from the one the pipelines were built with, retire the pipelines and build new ones.
That is a few lines and is correct behaviour in any case, since the game can replace the module on its own.
sky-fawkes's `PlasmaRenderer.EnsurePipelines` is the example.

*Run in the game:* with the simulation paused and the vehicle held, a reload of three shaders took 0.13 s; an
edited fragment shader changed the picture; a deliberate syntax error came back as
`Plasma.frag:20: error: ...` and the picture stayed that of the last good version; restoring the file and
reloading gave back the first picture (16 of two million pixels differed, by one step of one channel). Paused and
held, two pictures differ by what was changed between them and next to nothing else, which is what makes
before-and-after comparisons trustworthy.

## Frame pacing

The game renders as fast as it can; its own frame limit setting has no effect in this build. Left alone it keeps
the GPU at full load even when nothing is looking. The bridge therefore waits at the end of each frame:

- `fps` (`KSA_AGENT_FPS`) caps the rate while commands are running.
- `idleFps` (`KSA_AGENT_IDLE_FPS`) applies once no main-thread command has run for `idleAfterSeconds` (3). A
  command arriving ends an idle wait at once, so a low idle rate does not make the next command slow.
- `bridge.pacing` reads and changes all three at run time; 0 removes a cap.

*Run in the game*, average GPU power on an M-series Mac, 1920x1080 framebuffer, reduced graphics settings:

| State | GPU power |
| --- | --- |
| Uncapped (about 120 fps) | 18.0 W |
| 60 fps | 8.2 W |
| 30 fps | 4.4 W |
| Idle, 4 fps | 0.6 W |
| Game not running | 0.7 W |

The operating system's "GPU utilisation" figure is a poor guide here: the GPU lowers its clock under light load, so
a low-power state can read as 50 to 60 % busy.

Two things follow from the caps. The game simulates at most 1/30 s per frame, so below 30 fps simulation time runs
slower than the wall clock; keep `fps` at 30 or more. And at the idle cap the scene barely advances, which is the
point, but it means *waiting must be done through the bridge*: `bridge.wait`, `time.advance` and
`vehicle.waitUntil` count as running commands and keep the working rate. `bridge.status` and `bridge.ping` do not
wake the game. To use the window by hand, switch the idle cap off: `bridge.pacing {"idleFps": 0}`.

`bridge.frameTimes {"frames": 300, "uncapped": true}` measures the time between frames (mean, median, 95th
percentile, minimum, maximum) with the cap lifted for the duration. What something costs is the difference between
two such measurements with it switched on and off in the same scene. The display's refresh still limits the rate,
so a cost that fits inside one refresh interval does not show. *Run in the game:* on the macOS port the game stays
locked to the display (8.3 ms at 120 Hz) with `display.vsync` on or off, and the plasma effect on and off measured
the same 8.34 ms; there, GPU power is the only measure of a small cost. On Windows `display.vsync = false` frees
the frame rate (an RTX 5090 at 1920x1080 in the `low` profile's graphics: 400 to 630 frames a second with the caps
off), and with vsync on, which every profile sets, the game stays at the display's rate with `uncapped` too: the
card is then a tenth busy, its clocks hunt, and a GPU zone of the game's profiler reads anything from a fifth to
twice its time. For GPU timings launch with a profile that sets `display.vsync` to false.
With the monitor asleep, vsync holds the game at about 4 frames a second with an idle card (seen on Windows, 2026-12-22): scenarios
then take ten times as long and long `rover.course` calls time out. Put `"display.vsync": false` for the profile in the git-ignored
`harness/ksa-agent.local.json` before long unattended runs; it brought the same scenes to 300 to 400 frames a second. Linux has not been tried.

## Commands from other mods

A mod can add commands without referencing the bridge. The bridge looks, in every loaded assembly, for static
methods carrying an attribute whose simple name is `AgentCommandAttribute` (any namespace), with a string `Name`
and optionally a string `Summary` and a `string[] Params`. In this repository a mod gets that attribute by
importing the harness's source-shared SDK, which compiles it into the mod as an internal type (nothing extra is
shipped and no harness DLL is referenced):

```xml
<!-- in the mod's entry .csproj -->
<Import Project="$(RepoRoot)harness/sdk/AgentHooks.props" />
```

```csharp
// anywhere in the mod (the props file adds `using AgentHooks;`)
internal static class AgentCommands
{
    [AgentCommand("mymod.state", Summary = "What the mod is doing.")]
    internal static string State() => """{"ready": true}""";

    [AgentCommand("mymod.settings", Summary = "Reads settings after applying any given.",
        Params = ["enabled:bool - the whole effect"])]
    internal static string Settings(string parametersJson) => Apply(parametersJson);
}
```

A mod outside this repository can declare the same attribute itself; `harness/sdk/AgentCommandAttribute.cs` is
the whole of it. A mod that must not carry test commands in its shipped assembly can put them in a small test-only
companion mod instead (a second entry in its harness layer's `mods`, see
[Adopting the harness in a mod](adopting.md)).

The bridge finds them by the attribute's name when all mods have loaded (`bridge.rescan` looks again). A method
takes nothing or one string, the call's parameters as JSON text, and returns anything: a string holding JSON is
passed through as JSON, other values are serialised. They run on the main thread at the simulation point. An
`ArgumentException` becomes `invalid_params` with its message; any other exception becomes `failed`. Without the
bridge installed the methods are simply never called, so they can ship in the mod.

This is how a mod under test exposes what cannot be seen from outside: what it computed this frame, why it drew or
did not draw, its settings. sky-fawkes's are in `mods/sky-fawkes/src/Runtime/AgentCommands.cs`.

## Patches into the game

Harmony prefixes and postfixes only. Each is installed separately; `game.state` reports them under `hooks`, and a
missing target costs only the feature that needs it.

| Name | Target | Purpose | Without it |
| --- | --- | --- | --- |
| `studio` | [Renderer hooks and private members](../../docs/upgrade-ksa/mods/agent-bridge-studio.md) | Opt-in asset rendering. Only installed for `KSA_AGENT_STUDIO=1`. | The regular harness remains available. Preview loads refuse. |
| `simPoint` | `InputEvents.ApplyInputEvents` (postfix) | Runs commands at the simulation point. | Commands run after the frame; direct state changes refuse. |
| `console` | `ConsoleWindow.AddPendingMessage`, both overloads (prefix) | Captures console text, including direct prints that never reach the log. | `console.run` cannot return output; capture errors are less specific. |
| `protect` | `VehicleDestructionEvent.Apply`, `PartFailureEvent.Apply` (prefix) | `vehicle.protect`. | That command refuses. |
| `updateCheck` | `VersionInfo.CheckOnLaunch` (prefix, skipped) | The launch-time version check opens a popup that stops the simulation and whose button quits the game; an unattended run must not depend on what the game's server says that day. | A newer game version stalls the run until `ui.popups {"close": true}`. |

Private members reached by reflection, each with a fallback or a clear error when absent:
`Program._screenshotCapture` (falls back to the `screenshot` terminal command), `Vehicle._manualControlInputs`
(throttle), `Vehicle._overrideIsControllable`, `GameSaves.Saves`, `DefaultVehicleSaves.Saves`, `Popup.Popups`,
`OrbitController`'s `_prevView*`, `*Vel` and `_animProgress` fields (so that `camera.orbit` arrives at rest; without
them the camera swings into place over about a second), `TerminalInterface.StaticCommandLibrary` / `CommandLibrary` (for `console.commands`), and `ModLibrary.AllFiles`
with `ShaderReference.DoLoad` (for the shader commands).

## Checks without the game

`harness/tests/Checks` compiles the bridge's core (server, dispatcher, registry, reflection, frame pacing, shot lists) from
source with no game references and runs it against a thread that stands in for the frame loop; mod commands are
checked through the SDK's own `AgentCommandAttribute`, compiled in the way a mod compiles it. The game-facing
commands under `src/AgentBridge/Game` can only be checked in the game.
