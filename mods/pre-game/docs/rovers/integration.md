---
type: Design
title: Rovers in the game
description: How the rover simulation connects to KSA - hooks, threads, terrain, boulders, contact state, parking, time compression, keys, power, posing, saving and failure handling.
tags: [rovers, integration, harmony, ksa]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: draft
---

Verified by reading build 2026.12.7.6067 unless marked *to check in the game*.

# Hooks

| Hook | Kind | Thread | Why |
|---|---|---|---|
| `ConstraintSim.Simulate(double, ref readonly SimStep)` | prefix | solver worker | solve every rover in this simulation, write body velocities, push boulders |
| the same | postfix | solver worker | report wheel contact to the game, parking |
| `ConstraintSim.UpdateIsAnyConstrained()` | postfix | worker | wheels are not Bepu contacts, so say "constrained" while an active rover is in the bubble; otherwise the game skips the contact step |
| `Vehicle.PrepareWorker(SimStep)` | prefix | main | turn held keys into a drive command, take them away from the thrusters |
| `Vehicle.OnKey(GlfwKeyEvent)` | prefix | main | keys the game does not hand to vehicles (Shift) or uses otherwise (Space) while driving |
| `Universe.SetSimulationSpeed(SimSpeed)`, `(double, bool)` and the private `SetSimulationSpeedDirect` | prefix | main | time guard |
| StarMap before and after GUI, after frame | | main | scan for rovers, pose sub-parts, window, power |

All patches go in together or not at all.

# Threads and data

* **Main thread, once a frame at the point where solver results are applied** (a postfix on `Universe.ApplyVehicleSolvers`,
  no solver running): `RoverRegistry.Refresh()` finds vehicles whose part tree has catalogue parts (checked when the tree or
  its version changes), builds a `RoverInstance` (rig, pressure tables, buffers, hull cache) and publishes an immutable array of
  instances. Nothing is built on a worker.
* **Worker**: looks an instance up by `VehicleUpdateState` from `ConstraintSim.HandleToState` through a field on the
  published array (linear search over the few rovers; no dictionary, no lock). A rover belongs to one bubble, so its state has one
  writer.
* **Back to main**: after each step the instance fills one of two `RoverSnapshot`s and swaps. Posing, window, contracts and
  the harness read snapshots only.
* The command goes the other way as one immutable struct copied at `PrepareWorker`.

# One step (prefix on `Simulate`)

For each rover that is not on rails:

1. Body pose and velocity from `Simulation.Bodies[handle]`; what the game will add from `VehicleUpdateState.Disturbances[0]`
   (`ForceBody`, `TorqueBody`, `AccelPhys`), as `PoseIntegratorCallbacks` applies it. Gravity direction from the bubble origin.
2. Mass and inertia from the vehicle's properties when they changed.
3. Ground patch: heights from `HeightTiles`, a cache of our own per body: 16 x 16 samples at 0.5 m, from
   `Celestial.GetTerrainHeightFromDirCcf` (the same function the terrain mesh, the game's own 2 m contact grid and placement
   use), keyed on a local grid like `BubbleTerrainGrid`'s. Filled on demand, ahead of the direction of travel, at most 64 new
   samples a step ahead of need; the samples needed now are always made. Spacing is one constant to tune against the
   visible ground *(to check in the game)*.
4. Obstacles: `Simulation.BroadPhase` static and active trees, overlap with the swept box of each wheel. Skip our own body,
   and terrain (`IsTerrainStatic`). Shapes through `ConstraintSim.ReadOnlyShapes`: sphere, capsule, box, cylinder, convex hull
   (vertices copied once per shape index and `ShapesVersion`), compounds and big compounds child by child.
   Boulders are `ClutterStatics.IsClutterStatic` / `TryGetClutterBody`.
5. `RoverSolver.Step`.
6. Velocity back to the body (awake). Loose bodies: `ApplyImpulse` and wake. Fixed boulders: `ClutterStatics.ReportHit` with the
   kinetic energy along the contact normal, computed as `HandleManifoldForVehicle` does.

Postfix: if any wheel touches, `BodyHasFreshTerrainContact.Add(handle, BufferPool)`, which makes the game call the rover
`Rolling`, or `Landed` when on rails. The flight computer, felt acceleration and structure limits see the wheel forces as
ordinary acceleration.

Errors are caught inside the hook, counted and shown; the rover is switched off after repeated ones. Never a throw.

# Parking and time compression

| State | Meaning | Time compression |
|---|---|---|
| Off (parked) | brakes hold, motors dead, keys go to the vehicle as usual | no limit once it stands still |
| On, idle | brakes hold themselves at rest | no limit once it stands still |
| On, moving or in the air, or keys held | simulated in full | at most **4x** |

* At rest (all speeds below 0.02 m/s and 0.02 rad/s for 1 s, at least 3 wheels or 2 on a two-wheeler touching) the postfix sets
  `MotionlessTime` to 1 s, and the game itself puts it on rails as `Landed`. It keeps its pose to the last bit. Nothing moves, so
  no physics is skipped.
* Driving keys on a rover that is on and on rails: `Vehicle.TakeOffRails()`, `MotionlessTime = 0`.
* Asking for more than the limit: the speed is set to the limit and a game alert says
  "Rover is driving: stop or switch it off to go faster". Switching off brakes the rover; the limit stays until it stands.
* The guard is `ITimeGuard`: the rover system takes a limit while any rover moves and gives it back after.
* KSA never lengthens contact steps under time compression; it slows the clock if the computer cannot keep up. So 4x is
  the same physics, four times as often.

# Keys (while a rover is controlled, switched on, controllable, and the map is not open)

| Key | Does |
|---|---|
| W / S | drive forward / brake, then reverse |
| A / D | steer |
| Space | brakes on all wheels (does not stage) |
| Left Shift | full power (otherwise 60 %) |
| Q / E | crab: all wheels turn the same way |
| J / L | turn on the spot |
| I / K | ride lower / higher (sprung suspensions) |
| H / N | raise / lower the cruise speed limit |
| X | switch the rover on or off |

Bindings follow the player's own for the game's actions (Forward, Left, Roll, Translate...); only Space, Shift and X are
direct. On the ground these never reach thrusters. With all wheels in the air, W, S, A, D, Q and E also go to the vehicle, so
reaction wheels or thrusters can steer a jump. Analogue feel: demand ramps over 0.15 s, steering over 0.25 s.

A crewed rover needs an able kitten in a seat with control, a robotic one its powered probe core and signal: the game's
`IsControllable` decides, as for flying.

# Power

Each motor part has a `PowerConsumer`. Every frame its `RelaySwitch` is true, `IsRelaying` is whether it draws, and `Consumed`
its share of electrical power from the last step, so the game's batteries, circuits and forecasts do the rest. If its state
went inactive while it asked for power, the motor gets none until charge returns. Regeneration reduces the draw of the other
motors in the same frame, never below zero.

# Looks

From the snapshot, interpolated to the drawn frame: sub-parts of wheels, motors and suspensions get
`PositionParentAsmb` and `Asmb2ParentAsmb`. A wheel and its motor are parts of their own hanging on the suspension: the part
stays where it was built, its sub-parts are drawn where the suspension carries them. Parts themselves are never moved (that
would rebuild aerodynamics). Posed after the GUI, or after the frame when the interface is hidden. Only rovers within 2 km
of a camera. At rest nothing is written.

Dust and tracks: dust puffs from slip and speed through the game's particle emitters, at most 8 at a time; tracks from the
rut field as projected decals. Both can be switched off, and both are last in the plan.

# Window

Console style (`shared/ConsoleUi`), signature `MSC-PGR`, Mods menu "pre-game: Rovers". Sections: Drive (power switch, speed,
limit, steering mode, aids), Wheels (a small top view: load, slip, sinkage, motor state per wheel), Power (draw, charge, range at this
rate), Setup in the editor (wheels found, missing partners, track, tipping angle, ready-made rovers). Terse texts.

# Saving

`pre-game.json` beside the save, `{"schema": 1, "rovers": {"vehicles": [...]}}`, by vehicle id: power, steering mode, limits, aids, ride
height, distance, joint coordinates and steering angles. Written and read as The Dish does it. A newer schema is kept untouched
and not used.

# Failure

Patch missing at startup: rovers `Unavailable`, parts stay usable as dead weight, one log line and a line in the window.
