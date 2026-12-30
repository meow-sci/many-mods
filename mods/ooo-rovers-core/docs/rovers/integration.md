---
type: Design
title: Rovers in the game
description: How the rover simulation connects to KSA - hooks, threads, terrain, boulders, contact state, parking, time compression, keys, power, posing, saving and failure handling.
tags: [rovers, integration, harmony, ksa]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

Verified by reading build 2026.12.7.6067, and again against the changes of 2026.12.16.6121, unless marked *to check in the game*.

# Hooks

| Hook | Kind | Thread | Why |
|---|---|---|---|
| `ConstraintSim.Simulate(double, ref readonly SimStep)` | prefix | solver worker | solve every rover in this simulation, write body velocities, push boulders |
| the same | postfix | solver worker | report wheel contact to the game, parking |
| `ConstraintSim.UpdateIsAnyConstrained()` | postfix | worker | wheels are not Bepu contacts, so say "constrained" while an active rover is in the bubble; otherwise the game skips the contact step |
| `PartTree.ComputeSpawnBoundingBoxAsmb()` | postfix | main | include the nominal virtual wheel envelope when KSA computes the launch clearance of a recognized rover |
| `Program.OnKey` and `Program.OnFocus` | prefixes | main | observe movement before KSA dispatches keys to the UI and clear held keys on focus loss. Both original handlers still run |
| `Vehicle.OnKey(GlfwKeyEvent)` | prefix | main | handle the brake and single presses, and keep ground movement presses away from thrusters |
| `Vehicle.ProcessInput(InputAction, GlfwKeyAction, GlfwModifier)` | prefix | main | handle drive actions independently of physical keys, including a test's `vehicle.input` |
| `Vehicle.PrepareWorker(SimStep)` | prefix | main | take drive keys' thruster flags out of `_manualControlInputs` while the rover drives on the ground |
| `Universe.ApplyVehicleSolvers()` | postfix | main | apply Reset or native recovery, refresh the registry and poses with workers joined, then prepare controls and clock hold for the next step |
| `Program.OnDrawUiViewports(double)` | postfix | main | the HUD, after the game's interface (so hidden with it) |
| `ConstraintSim.AddVehicle(VehicleUpdateState)` | prefix | bubble owner | reserve contact flags and terrain impulses before any parallel manifold callbacks |
| `NarrowPhase<KSA.NarrowPhaseCallbacks>.UpdateConstraintsForPair<T>` | prefix | collision worker | validate the reduced convex and nonconvex contacts before KSA accepts a pair |
| `Simulation.Solve(float, IThreadDispatcher)` | transpiler | bubble owner | optional harness snapshots before and after the velocity solve and after integration |

The driving hooks install together. Recovery, contact storage, manifold and impulse checks and diagnostics install independently.

Rover wheels use a smaller native hub collider than their virtual tread, so KSA's original spawn bounding box can put the
tread inside the surface on launch. `Build/RoverLaunchBounds.cs` expands that box to the effective wheel radius and
width using the scanned hub position and spin axis. KSA still calculates the launch orientation, terrain and placement.
The game receives its original bounds for stock parts without recognized rover wheels. The harness's
`rover.launchBounds` probe compares the native and expanded assembly bounds before launch.

## Editor-scaled running gear

`PartScan` reads the uniform instance scale from KSA's `ScaleFactors(Part.ScaleTotal)`, the same convention used for
native inert mass and connector scaling. The scale is included in the part-tree signature, so changing it (including
undo and redo) refreshes the editor's cached rig, and the saved craft uses the same dimensions at launch.
The ground search, launch bounds, solver and tire tracks use the same scaled radius, width and hub offset. Suspension
travel margins grow with larger suspension parts. The sub-part poser applies the instance scale when converting between
part-local and rover coordinates, so the tire centres, rotating motors and suspension arms keep their physical alignment.
Scaled specifications and pressure tables are constructed with the rig, outside the physics step.
See [scaling rules](physics.md#editor-scale) for the physical quantities that change.

KSA assigns each vehicle a recycled body handle or the next sequential one. Before registration, the upper bound on
the required capacity is `Bodies.HandlePool.HighestPossiblyClaimedId + 2`. This also covers a vehicle joining a bubble
after clutter bodies. KSA indexes the impulse array on registration and writes terrain flags from parallel contact
callbacks. Reserving space here keeps the shared buffer pool out of those callbacks. It does not serialize contact
reports or change which collisions KSA accepts.

Before a new constraint reaches Bepu, the manifold guard checks the offset between two bodies and each contact's
normal, offset and depth. A nonfinite pair offset invalidates all points on a two-body constraint. A single bad
point drops out of a mixed manifold. The remaining points keep their feature IDs so Bepu can match previous impulses.
A fully rejected pair receives no new constraint and its previous entry expires normally.

# Threads and data

* **Main thread, once a frame at the point where solver results are applied** (a postfix on `Universe.ApplyVehicleSolvers`,
  no solver running): `RoverRegistry.Refresh()` finds vehicles whose part tree has wheels from the catalogue, on any body, (checked when the tree or
  its version changes), builds a `RoverInstance` (rig, pressure tables, buffers, hull cache) and publishes an immutable array of
  instances. Nothing is built on a worker.
* **Worker**: looks an instance up by `VehicleUpdateState` from `ConstraintSim.HandleToState` through a field on the
  published array (linear search over the few rovers; no dictionary, no lock). A rover belongs to one bubble, so its state has one
  writer.
* **Back to main**: after each step the instance fills one of two `RoverSnapshot`s and swaps. Posing, window, contracts and
  the harness read snapshots only.
* The command goes the other way as one immutable struct copied at `PrepareWorker`.
* `RoverControl` publishes `Controlled` for the input hooks and `Shown` for the HUD. Each record is immutable.
  The main thread reuses it while the rover and its published values are unchanged. A switch, a change in state
  or a different reason for blocked driving replaces the relevant record.

# One step (prefix on `Simulate`)

For each rover that is not on rails **and near ground**: the lowest wheel within `5 m + 2 * speed * dt` of the terrain, or
anything solid in the wheels' swept boxes. Checked cheapest first: the body's highest terrain; then one terrain sample under
the craft against that limit plus its reach; when the terrain is further, only the obstacle query with the wheel boxes grown
by the same limit (a floor, deck or bridge far above the terrain), and the rover goes on only if it finds something not its
own. Within 30 m more of the limit a rover coming down fills the ground it will land on, in the lookahead budget. A rover in orbit, in a hold or on a rocket is skipped entirely: no solver, no
"constrained" flag, no pace. Its wheels keep their last pose. One exception, a rover on the floor of a big turning craft: [Floors in orbit](#floors-in-orbit).

The contact-step request also checks the unexpanded swept wheel boxes against nearby solids if the local terrain is out of reach and the previous step was not near ground. This allows a rover released from rails over an elevated deck to sense and load its suspension before its chassis reaches the deck. The highest-terrain early-out still applies.

1. Body pose and velocity from `Simulation.Bodies[handle]`; what the game will add from `VehicleUpdateState.Disturbances[0]`
   (`ForceBody`, `TorqueBody`, `AccelPhys`), as `PoseIntegratorCallbacks` applies it. Gravity direction from the bubble origin.
2. Mass and inertia from the vehicle's properties when they changed.
3. Ground patch: heights from `HeightTiles`, a cache of our own per rover (per rover, not per body: rovers in different
   bubbles step on different workers, and a shared cache would need a lock), emptied when the rover changes body: up to
   24 x 24 samples at 0.5 m over the wheels' reach, from
   `Celestial.GetTerrainHeightFromDirCcf` (the same function the terrain mesh, the game's own 2 m contact grid and placement
   use), on a grid of 16 x 16 tiles in East and North axes kept fixed while the rover stays within 1 km (ruts are kept in
   them). A grid height is where the line along Up through the grid point meets the ground: the function answers along a
   ray from the body's centre, so the sample is repeated along the ray through the line at the last height until the
   place moves by under 0.25 mm (one sample when it starts from a neighbour's height; a plain radial sample is off by
   about slope^2 x distance^2 / radius, 12 cm on a 50 % Moon slope 900 m from the anchor). Past 1 km the next map is laid
   under the rover, East carried over and map coordinates going on from the old ones, and filled in the lookahead budget
   while the old one serves; it takes over once it holds the patch (at once only past 2 km). The patch covers the ground
   under each wheel now and at the end of the step, never cut, plus 0.3 m of margin cut to 24 x 24 where needed. At most
   64 new samples a step ahead of need; the samples needed now are always made. Spacing 0.5 m, settled in the game (`probe` scenario, 2026-12-16): heights between grid points stray at
   most 0.7 mm from the terrain function on Earth, the Moon and Mars (0.25 m: 0.6 mm, for four times the samples), while
   the game's own contact ground differs from the function by up to 12 mm on Earth, 2 mm on the Moon, 0.3 mm on Mars.
4. Obstacles: `Simulation.BroadPhase` static and active trees, overlap with the swept box of each wheel. Skip our own body,
   and terrain (`IsTerrainStatic`). Shapes through `ConstraintSim.ReadOnlyShapes`: sphere, capsule, box, cylinder, convex hull
   (vertices copied once per shape index and `ShapesVersion`), compounds and big compounds child by child
   (through the big compound's own tree, since a building can have hundreds), the nearest first when the limit is reached.
   The game adds its own launch pads once **per body** (`BepuHandles.StaticObjectCollider`): use our body's copy and skip
   those of every other body, or a pad counts twice. A static that is no body's collider, such as a floor another ooo-launch-complex
   system adds, is shared by all. A static may be re-posed between steps (a rail platform): read its pose every step and
   treat it as standing still.
   Boulders are `ClutterStatics.IsClutterStatic` / `TryGetClutterBody`; a boulder is a compound of hulls, so it arrives
   as one obstacle per piece near the wheels. The game makes boulders solid only with its experimental "Enable
   Collisions" setting (`simulation.groundClutterCollisions`, off by default): without it rovers drive through them as
   every craft does.
5. `RoverSolver.Step`.
6. Prepare `StepReport.Velocity` and `AngularVelocity` for the native chassis. The solver has taken off what Bepu's
   velocity callback adds (the disturbances, given to it as `StepInput.Acceleration` and `AngularAcceleration`) and has
   chosen the rate so that Bepu's own pose and gyroscopic step (`ConserveMomentumWithGyroscopicTorque`, no substeps for
   a body without constraints) lands on the momentum the step ended with: physics.md, "Handing the velocity back". So
   nothing else is subtracted. `RoverSolver.SetMass` takes a copy of the body's inertia before any wake can move its native storage.
   For a moving compound obstacle, child shapes share the parent's motion and contribute one reaction about its centre of mass.
   Calculate the resulting velocity of every recipient before writing any of them. Reject the whole handoff and roll back the solver
   if a target vanished or the resulting motion cannot be represented safely in Bepu. Valid velocities are committed and the affected
   bodies are woken. `BodyTerrainAccumulatedImpulse` is set to 0 while no chassis contact exists, so the game's own contact friction
   stays out. Fixed boulder hits are remembered
   for the postfix, with the kinetic energy along the contact normal, computed as `HandleManifoldForVehicle` does.

Postfix: `ClutterStatics.ReportHit(0, ...)` for the remembered hits, then `ApplyPendingHits(sim)` (the pass start inside
`Simulate` clears anything reported earlier). If any wheel touches, `BodyHasFreshTerrainContact.Add(handle, BufferPool)`, which makes the game call the rover
`Rolling`, or `Landed` when on rails. The flight computer, felt acceleration and structure limits see the wheel forces as
ordinary acceleration.

When the game's own contact touched the chassis in this step (`BodyHasFreshTerrainContact` already holds the body), the
postfix leaves the flag and the accumulated impulse alone, so the game's friction acts on the chassis as on any craft
(`rover.state` `chassisContacts`).

Errors are caught inside the hook, counted and shown. A step the solver refuses (physics.md, "Failed steps") or that
throws leaves the body untouched: the game's own contact carries the rover for that step, and `rover.state` counts it
(`fallbacks`, `lastFallback`: `SolverFailed`, `Threw`). After 10 failed steps in a row the rover is switched off
(`SwitchedOff`) until the player switches it off and on again (T); a rig rebuilt after a lost part does not switch it
back on. Never a throw.

The rig is built on the main thread in the registry refresh (`RoverInstance.Prepare`): again when the part tree changes,
when the centre of mass moves more than 1 cm, or when the rover changes body (soil, gravity). A rig with no wheel, or a
build that throws, leaves `rigFault` and the rover to the game. With nobody driving, the command is "parked": brakes
held. The ground patch is sized once for the rover's span plus 2.5 m of travel a step each side (`MaxStepTravel`); a
wheel's sweep is cut to that, so the patch never grows on a worker (above 150 m/s a step's travel is cut, not the patch).

# Floors in orbit

A rover inside a turning drum ([HOME2](../../../home2/docs/index.md)) stands on the wall as on a planet. Past the highest-terrain
test, where a rover was simply skipped, `RoverInstance.SenseAloft` (`Physics/RoverInstance.Aloft.cs`) looks once more:

* **The floor** is the heaviest vehicle in the wheel boxes grown by 5 m plus a step's travel, if it has at least 100 times the
  rover's mass and turns fast enough that riding along needs at least 0.05 m/s2. Nothing found: skipped as before.
* **The frame.** The solver runs unchanged in a frame that moves with the floor's material where the rover is: physics.md,
  [Floors that move](physics.md#floors-that-move). There is no ground under it (the patch is one point far below); the floor and
  everything else are obstacles. The floor's own shapes go first in the obstacle list, so a crowd cannot push it off.
* **Rails.** In orbit the game sets the on-rails flag anew on every coasting body each step and clears it on any contact in the
  bubble, so the flag says nothing there. The gate on it holds only in the ground-fixed frame (`BubbleFrame.Ccf`). `RoverInstance.OnRails`
  is what controls, HUD and looks ask: the game's flag on a planet; aloft, whether the rover is held or has not stepped lately.
* **Parking** is left to whoever turns the drum: a rover that slept by itself would be left behind by the floor. Another mod holds a
  rover to the floor by switching off the pair's contacts (`CollisionAvoidancePair.SuppressAllContacts`); the rover then does not step (`heldAloft`).
  A drive command or key calls `Vehicle.TakeOffRails()`, on which HOME2 lets go.
* Off while aloft: **Reset** (its checkpoints are places on a planet), tire tracks, dust, and the terrain contact flags.
* `rover.state`: `aloft`, `aloftSteps` (0 for a rover that stayed on planets), `heldAloft`, `groundSpeed`, `apparentGravity`, `stance`.

# Parking and time compression

Time compression always works. The player's chosen speed is never changed or refused; while a rover really drives, only the
clock's actual pace drops, and it returns to the chosen speed by itself when the rover stands.

The game already works this way: `Universe.GetJobSimStep` shortens the step when the vehicle solver is slow, contact steps
stay at 1/60 s, and `Universe.LimitNextStep(UniverseTime)` lets anyone end the next step early. `ClockPace` (entry project) calls it once a
frame, after `ApplyVehicleSolvers` (which clears the last limit), with `last step end + real frame time * pace`. After a hold the
game doubles its step every frame until it is back at the chosen speed: about 10 frames for 1 000x.

| State | Meaning | Clock |
|---|---|---|
| Off | brakes hold, motors dead, keys go to the vehicle as usual | never held |
| On, standing | brakes hold themselves; it goes on rails about a second after it stands (below) | never held |
| On and in use near ground: drive keys held, a set speed kept (controlled or not), or still rolling at 0.5 m/s or more | simulated in full | at most 10x with keys held; at most 50x on cruise; less if the computer needs it. With several rovers the lowest counts; the hold's reason names the rover |
| On, but not near ground (flown, carried, in orbit) | not simulated | never held |

* At rest (all speeds below 0.02 m/s and 0.02 rad/s for 1 s, at least 3 wheels or 2 on a two-wheeler touching) the postfix sets
  `MotionlessTime` to 1 s and marks the situation on rails, as `ConstraintSim.ReadBackFromSim` does for a body Bepu put to sleep,
  and the game puts it on rails as `Landed`. It keeps its pose to the last bit. Nothing moves, so no physics is skipped.
* The body is put to sleep with it (`Awake = false`, velocity 0): after `Simulate`, `ConstraintSim.ReadBackFromSim` runs
  `WakeFromSim` for a body still awake, which takes it off rails and zeroes `MotionlessTime`. Bepu's own sleep needs a squared speed
  under 0.005 for 255 steps, and a rover's body carries one step of gravity: 0.0007 on the Moon (slept after 4 s), 0.027 on Earth
  (never slept: rovers never parked there and fast time stayed near 30x to 60x; found with eleven golf carts, 2026-12-16).
* Switched off while rolling, it brakes. A creeping rover parks after 10 s of ground contact below 0.5 m/s and 0.02 rad/s.
* Bepu sleeps every body connected by constraints. The mod can put a rover to sleep only if it has no constraints or
  only live one-body contacts against statics. A contact with another body, an unverified handle or a pending boulder
  displacement leaves sleep to Bepu. A bad pose or velocity stays visible to KSA's readback.
* Only `On` rovers hold the clock. A rover nobody drives that rolls by itself (pushed, on a steep slope) while `Off` is treated by
  the game like any other craft that moves on the ground.
* Driving keys on a rover that is on and on rails: `Vehicle.TakeOffRails()`, `MotionlessTime = 0`.
  The last grounded sample keeps drive input and clock pacing active for up to half a real second while the rover
  waits for its first fresh wheel step after waking.
* **Cruise** is driving at a kept set speed with no key held (the key table: released, the set speed stays); X, Space or the HUD
  end it. T is the main switch (the key table); an earlier line here gave T to cruise as well, and one key cannot do both.
* A rover standing with no input never holds the clock; one that still creeps is parked by the 10 s rule.
* The HUD and window use the velocity handed to the body plus what the game's step adds (gravity, thrust).
  Parking takes the higher of these predicted speeds and the actual linear and angular speeds after Bepu contacts.
  A last-step push therefore interrupts parking. The handed-back velocity alone is short by g dt, which made a braked Surveyor on the Moon seem to
  tremble at 0.018 to 0.027 m/s (seen 2026-12-16) and never park by the 1 s rule.
* The game drops held vehicle keys above 30x chosen speed, so `DriveKeys` keeps its own record of pressed keys from `OnKey`.
* Told to the player: the window's clock line ("Time 1 000x, 12x while driving") and one game alert per drive.
* The pace limits are settings; the 60 Hz contact step is not.

# Keys (while a rover is controlled, switched on, controllable, and the map is not open)

KSA's **Control From Here** selects the controller within a vessel. `RoverControl.UsesRoverControls`
checks the selected `Vehicle.ControlPart` for a rover core module. A docking connector, capsule, probe
or explicitly selected seat uses native controls. When KSA clears the selection, a rover with only
cores and open seats uses the core automatically. A mixed craft with another controller defaults to flight.
Input hooks recheck the live selection before intercepting a key or filtering thruster flags, even between
a control point change and the next joined frame.

Giving the same craft to a flight controller clears held keys, queued clicks, spin, crab, steering and
the drive target. Ordinary switching between vessels still preserves sticky cruise. Wheel physics and
tire marks continue on either controller.

The motors run at a **set speed** that stays where the driver leaves it, as with the wheels of earlier space games: W and S
ramp it up and down, and with no key held the rover keeps driving at it.

| Key | Does |
|---|---|
| W / S | Raise or lower the set speed while held. Release to keep that speed. Holding through zero pauses there for 250 ms before reversing. |
| H / N | set speed up / down in steps of 0.5 m/s |
| X | set speed to zero: the motors bring the rover to a stop and hold it |
| Space | brakes on all wheels while held, and the set speed goes to zero (does not stage) |
| Left Shift | ramps the set speed three times as fast, full motor power (otherwise 60 %), and the traction limit off, so the wheels may spin |
| A / D | steer while held |
| Q / E | crab: all wheels turn the same way |
| J / L | turn on the spot (set speed zero) |
| I / K | ride lower / higher (sprung suspensions) |
| T | switch the rover on or off |

The set speed changes at the rate and ends at the maximum of "Motor settings" (or the limit set in the window). Each wheel is told the speed its own place in the turn needs. Motors push or
hold back within their torque, power and traction limits, so uphill a rover may fall behind its set speed and on the way down it is
held to it. The set speed belongs to the rover, not to the keys: it stays with the map open, under time compression, and when the
player takes another vehicle (held keys end there: steering, crab and spin go back to centre). Several rovers can drive at once,
each at its own set speed. It goes to zero when the rover is switched off, loses power or is not controllable. A loaded save
restores each recorded rover's set speed and driving mode from the native universe snapshot. **Stop All Rovers** in the OutOfOptions window sets every set speed to zero. A rover
outside the controlled vehicle's physics bubble is not simulated by the game (it stays on rails where it is); it is not taken
off rails until it is back in a bubble.

Movement follows the player's bindings for Forward, Left, Roll, Translate and the other directions. Space, Left Shift,
T, X, H and N are direct. Exact modifier bindings take priority, then Left Shift can boost an unmodified movement key.
Steering and crab ramp over 0.25 s. On the ground the rover keeps drive keys away from the thrusters. In the air
the vehicle can steer a jump with the reaction wheels or thrusters.

A click or drag on the HUD or another UI control can make ImGui capture the keyboard. KSA then skips
`Vehicle.OnKey`, even for a release. `KeyHooks` observes movement presses in `Program.OnKey` before this check,
without consuming the event. `HeldDriveKeys` remembers the action by physical key until release, even when a
modifier or binding changes. This also keeps an independent record above 30× when KSA drops held vehicle keys.
Free camera mode owns the keyboard: the rover forgets held movement and one-shot keys while the main or input
viewport is free, and resumes taking new key presses on return. Sticky cruise retains its existing target, while Car coasts.
Opening a text field, the console, editor or map, losing window focus, or leaving the rover clears held controls.
The set speed stays until changed by the driver or reset by the power and control rules above.

A rover that is part of a larger craft (carried by a rocket, a lander's cargo) never takes that craft's keys while not all its own
wheels can bear it: with no wheel touching, or the craft much heavier than what the wheels carry, W, S, A, D, Q, E and the throttle
go to the craft as usual, on the pad, in flight and in orbit, and the clock is never held (`DriveRules.TakesKeys`; `carried`
scenario). Once the rover stands on the ground by itself (separated) it takes the keys. In the air after a jump the set speed stays.

A crewed rover needs an able kitten in a seat with control, a robotic one its powered core (the rover core counts as a probe core) and signal: the game's
`IsControllable` decides, as for flying. A craft without a rover core does not take the keys at all. Without signal an uncrewed
rover takes no commands at all, only its SAS hold is left (`Vehicle.Authority` `NoSignal` since build 6121, `AttitudeOnly` before): our keys
then do nothing, and the HUD and the rover window say so (`HudText.Why`); the game's comms rule is never worked around.

Seated kittens weigh on the rover: the game leaves crew out of a vehicle's mass, so the rig adds 50 kg per seated kitten (an EVA
kitten's own mass, `Content/Core/PartGameData.xml`, KittenBackPackSubPart `CustomMass`) at its seat (`IVASeat.PositionAsmb`,
`AssignedKittenHash`) as a point mass, to mass, inertia and the mass handed to the body (`RoverInstance.Solve.cs` `Crew`). A kitten
leaving or boarding rebuilds the rig in place; the rover does not move (`crew`: 0.044 m and 0.022 m).

# Power

Each motor part has a `PowerConsumer`. Every frame its `RelaySwitch` is true, `IsRelaying` is whether it draws, and `Consumed`
its share of electrical power from the last step, so the game's batteries, circuits and forecasts do the rest. If its state
went inactive while it asked for power, the motor gets none until charge returns. Regeneration reduces the draw of the other
motors in the same frame, never below zero. A parked rover (its snapshot unchanged for 0.5 game seconds) draws nothing.

Out of power the set speed goes to zero and the rover coasts and brakes to a stop as switched off; the HUD's power lamp and the
window say so. Charged again, it takes the keys and drives (`functions`: 1.21 m/s after charging).

# Looks

From the latest snapshot, not interpolated (the body is drawn at its last step too, so the two agree): sub-parts of wheels, motors and suspensions get
`PositionParentAsmb` and `Asmb2ParentAsmb`. A wheel and its motor are parts of their own hanging on the suspension: the part
stays where it was built, its sub-parts are drawn where the suspension carries them. Parts themselves are never moved (that
would rebuild aerodynamics). The joined `Universe.ApplyVehicleSolvers` hook writes the poses and populates KSA's collider
transform caches before the next worker dispatch. The pose setters invalidate these caches with NaNs. A render-time write
can place a sentinel between the native collider updater's cache check and its read, so the worker can put a NaN into a
compound collider even when the rover's body pose and its wheel solver outputs are finite.
A rover whose snapshot did not change (at rest, on rails) is not written. Which sub-parts move is found by the part's family
and the sub-part's `Key` only, never by part id: `Wheel`, `Inner` (wheels) and `Rotor` (motors) spin; `Upright`, `SteerFront`,
`SteerRear` ride with the nearest steered wheel; `Rocker`, `Bogie` follow the joint whose pivot is nearest; `UpperArm`, `LowerArm`
swing to the upright's ball joints; `SpringUpper`, `Coil` and `SpringLower` aim at each other; `TieRod` aims at the catalogue's
`tieOuter`. Everything else on a wheel or motor is carried by the upright. A part's matrix cannot stretch along a tilted axis,
so coil and tie rod are aimed, not stretched.

The game's colliders go with the sub-parts they sit on: every posed part's `ColliderModule`s (`FullPart.SubtreeModules`)
get `NeedsColliderUpdate`, as a keyframe animation does, and the game rebuilds the body's compound before its next step
(`ConstraintSim.UpdateShape`). Left at the build pose (before 2026-12-16), a wheel's hub collider was a rigid stilt wherever
the suspension lifted the wheel by more than 0.65 of its radius: a Surveyor driving along a boulder stood on two hubs (one
on the ground, one on the rock, 450 and 360 N measured by its contact constraints) with its wheels in the air, and hung there.

Tire tracks are temporary, visual soil imprints. At the worker join after `ShowLatest()` the rover samples each fresh
solved wheel report with a finite positive soil load and neither a rock contact nor an on-rails or airborne vehicle.
The contact position relative to the sensed physics pose is converted into the parent body's fixed frame in double
precision. Each wheel emits a width-matched strip after a minimum travel distance. The chain stops on gaps, lost
contact, non-finite samples, rig/body changes and rover recovery or reset. The saved phase advances with distance and offsets the tread texture along each strip.
Pressure, sinkage and slip change its strength. The physics rut field is independent of the visual effect.

For display, compute mean surface gravity once per viewed body per frame from `IParentBody.Mu / MeanRadius²`.
Below 5 m/s² the renderer lifts weaker impressions towards full strength. The lift reaches a limit of 66% of
the remaining gap at 1.6 m/s². The result still increases with load. Invalid gravity falls back to the ordinary
curve. Full strength always gives 0.88 coverage before age and projection fades. The lift runs after loading
so old and new strips look alike without rewriting the saved strength. A continuous floor 5.8% of a tire width
deep in the shader carries the shadow between tread bars and at a distance. The height is visual only.

The `Tire tracks` slider on **World** in Mods > Out of Alignment Rovers applies in both flight and the editor
and persists in `ooo-rovers-core/tire-tracks.json` in the KSA documents directory. The global cap defaults to 2048 segments,
from 0 (disabled) to 8192. An existing saved count remains the player's setting. The oldest eighth fades when the
preallocated ring fills. Reducing the cap drops its oldest entries and
disabling clears the ring and releases the graphics resources. System changes and unload also clear it.
On game shutdown, OutOfOptions releases the track renderer before `Program.Dispose` destroys the Vulkan device;
the subsequent StarMap unload only clears the remaining managed state.
Marks are body-fixed and drawn only within 160 m and the main camera's frustum. The current bounded history
is included in game saves through OutOfOptions' compressed sidecar (see "Saving").

Each wheel starts painting after 18% of its width in travel (2 to 5 cm) to reject resting jitter.
Every further 8 mm of progress can extend the same entry up to the pressure-weighted contact.
The open strip is ordinary saved geometry. Stopping, losing contact or breaking the chain leaves the last
visible extent in place. Reversing or moving sharply across the strip starts another at its tip.
The FIFO issues monotonically increasing tickets. A wheel can replace its own retained entry in constant
time without consuming extra slots, resetting its age or overwriting a reused slot. An evicted tip stays
evicted. A stationary pit has its own ticket. Counters add only the new distance on extension.

An ordinary rolling strip finishes after 2.4 tire widths of travel, clamped to 0.30 to 0.95 m.
High slip halves that target to localize changes in grip. Distance-weighted signed slip and lateral scrub
accumulate between strip endpoints. The solver reports tread, hub and sideways contact speeds along with
its existing slip ratio. The adapter rejects near-rest ratios by fading the response in above 0.045 m/s of
relative motion. It orients lateral motion relative to travel so mirrored axles agree. A powered tread moving
at least 0.8 tire widths past a nearly fixed contact can leave one rounded pit. The same contact must move
0.85 widths to rearm. Contact loss or a reset clears the chain. Digging does not advance the tread phase.
Hard launches and slides can therefore consume the mark budget faster than the ordinary rolling estimates below.

At real time in the native capacity trial, two four-wheel Moon Buggies generated 261 strips totalling 153.43 m (mean 0.588 m), and two
six-wheel Surveyors generated 227 totalling 189.56 m (mean 0.835 m). Their estimated single-rover continuous
soil route lengths based on those measurements are:

| Global mark budget | Moon Buggy (four wheels) | Surveyor (six wheels) |
|---|---:|---:|
| 512 | 75 m | 71 m |
| 2048 | 301 m | 285 m |
| 8192 | 1,204 m | 1,140 m |

All rovers share the count; contact gaps, turns, different wheels and faster simulation warp change the actual
length. Only the nearby visible portion draws, even when a kilometre of history is retained. The debug command
reports retained and emitted strip metres, mean length by rover and the allocated payload sizes in bytes.

`Looks/TireTracks/TrackRenderer.cs` draws one indexed cube mesh with a contiguous instance vertex stream for all
visible strips. Each frame-in-flight has its own persistently mapped host-coherent buffer (96 bytes per strip).
The ring and CPU instance array reserve the hard maximum, 917,504 B and 786,432 B respectively. The two frame
slots on build 6067 reserve 1,572,864 B of GPU buffer payload, plus 168 B of static cube geometry. This memory stays bounded
throughout continuous driving and is independent of planet radius. Smaller player limits reduce drawing and
distance culling work without reallocating those buffers.
The strip precomputes its compact float body-fixed basis, tread dimensions and conservative cull radius at creation.
One rotation matrix per frame takes the double-precision camera-relative centre and float directions into ego space.
This eliminates the repeated cross product, radius square roots and double-quaternion transforms during drawing,
with a 112 B ring entry.
The pass reuses the projected-decal flight resolve hook before the blooms, samples the resolved reverse-Z depth and
tests the game's read-only stencil (terrain is 0, opaque deferred objects write 1 or 2). It projects narrow shallow
volumes, rejects wrong-facing and out-of-volume fragments, and modulates the already lit surface with a filtered
tread. The fragment shader models a compressed bed, short irregular bars and a low rim in tire-width units.
Five 256 × 1024 cells in `assets/Tread.png` share the same strokes with different gaps, worn patches and grain.
Red holds the remaining cut, green the local compaction, blue the grain and alpha the displaced material.
The generator warps each edge, breaks its crest where the wall collapses, and scatters clusters of fragments.
Powered spin deepens the bed and churns the crest. Brake lock stretches the soil along the rut. Lateral slip
shears the cut and raises the bank on the sliding side. These visual effects can combine on a single strip.
Regenerate the checked-in PNG from the mod directory with `node tools/tread.mjs` (Node 22.2+). Keep the seed
fixed for reproducible output. For rolling strips, `TrackStrip.WearTile` hashes the start reconstructed from
the saved centre, direction and length in rounded millimetres. Pits and legacy strips retain the centre hash.
The shader reserves the normal rolling crop as the tip grows to keep grains fixed on the soil. No extra save
field, per-frame random state or per-tile draw is needed. The phase offsets the crop along the track. Adjacent
strips crossfade through the existing end overlap. Half-texel insets at the coarser mip keep sampling in the cell.
As in One Small Step, a short view offset gives the floor parallax. Samples along the projected sun direction
supply a broad slope, a close-range grain slope and two tests for shadow inside the cut. The shader multiplies the already lit terrain
by a factor that can brighten or darken it (source factor `DstColor`, destination `OneMinusSrcAlpha`,
RGB output `coverage * value`). Derivatives fade grain, lugs and directional relief as they become too small.
The pass leaves the actual terrain mesh, scene depth and contact forces unchanged.

The pass updates the depth descriptor against the current target after resize. The shared `DecalTextureCache` uploads
one linear atlas with mipmaps per renderer (about 6.67 MiB of RGBA8 texels). Its bindless handle is a fragment
push constant. Renderer disposal releases the texture after the device goes idle. The main-thread and GPU work appears in View > Profiler as
`OutOfOptions.TrackSamples`, `OutOfOptions.TrackPass` and `OutOfOptions Tire Tracks`. The harness's `rover.tireTracks` returns
counts and timings. Dust puffs remain postponed ([known issues](known-issues.md)).

# HUD (while a rover is controlled, on the ground and in flight)

The driving HUD, guide, telemetry and inspection views follow the active rover controller.
Selecting the capsule hides them even while parked on all wheels. Selecting the core shows the HUD
as soon as the rig exists, including in flight. The HUD does not follow the
rule for the keys: after 5 s without a touching wheel the keys go back to the craft and the set speed ends
(`DriveRules.OnWheels`), and the HUD says "WHEELS OFF THE GROUND". More than about 5 m up no wheel step is solved, so the speed shown is the
game's own velocity along the rover's nose (`RoverInstance.ShownSpeed`). A rover thrown off a floor in orbit keeps showing its last
speed against that floor: its speed over the planet there would be orbital speed. The motor pointer keeps its last solved value. Reset needs
ground nearby and is hidden in flight.

The HUD is a translucent black overlay beside the navball, away from the rover in a centred view. It moves above the navball
if space runs short and hides with the game's interface. Its size follows the interface font. Speed, status lights and buttons
keep their places when the numbers change.

* **Speed** shows actual forward speed in white. **Set** shows the command in metres per second. W and S change it by default.
  The coloured throttle at the left fills up for forward and down for reverse. The white pointer shows motor tread speed.
* **Throttle** accepts clicks and drags across the full strip, including the ends. It snaps to zero within 4% of each
  half's travel from the middle notch. Scrolling steps by 0.5 m/s. Right-click or press **Brake** to set the command
  to zero. The brake button lights while braking or holding still.
* **Motor and steering** show rpm, the steering input on a small dial and the turn direction and radius in metres.
  The turn reads Straight beyond 500 m, Pivot for a turn on the spot and Crab L or Crab R for sideways steering.
* **Status lights** show battery charge, slip, the number of wheels off the ground and clock limiting. Slip lights above
  0.3 and goes out below 0.2, only while a wheel or the rover moves at 0.1 m/s or more. The clock lights and shows the
  effective limit when the player has selected a faster clock. Hover PWR, SLIP, AIR and the clock for their meaning. Hover the speed and set-speed readings for an explanation.
* **Why it cannot drive** replaces the motor and steering line with the first applicable reason, in order of flat battery,
  lost signal, no driver or powered core, power switched off (T), and wheels off the ground. Hover the red reason for a corrective hint, also shown on the Drive page. `rover.state` reports it as `blocked` and the last displayed value as `hudReason`.
* **Reset**, in the fourth row of the right-hand column, opens a grid of square buttons styled like the HUD. Pick **Same** or an arrow relative to the rover's heading.
  The slider label identifies the upward arrow with the rover's nose, regardless of the camera or compass heading.
  The horizontal slider above the grid sets the distance from 0 to 50 m, including along diagonals. The vertical slider on
  the left sets the drop height from 0.1 to 50 m. The first 70% of each slider covers values up to 5 m in 0.1 m increments,
  with the remaining 30% covering 5–50 m. They return to 1 m and 0.5 m respectively every time the popup opens. The selected button
  rights the rover, rebuilds wheel and suspension state, and clears set speed and motion. The rover keeps its parts, crew and drive power selection.
  The button works near the ground while paused and after the mod's wheel solver has suspended itself. Resume time to let the rover settle.
* **Spin arrows** (the first two square icons after BRAKE) hold the existing spin-left and spin-right drive keys, J and L by default. Releasing the icon ends only its own held input, so physical keys still work, including simultaneous inputs. Pausing, hiding the HUD or switching control clears the held shortcut.
* **Crab claws** (the next two icons) creep diagonally forward left or right while held. They become available at rest with zero drive demand,
  all wheels grounded and steerable, no locked wheels, and at least one driven wheel with torque available. The helper
  brakes while the steering aligns, then ramps up to at most 0.20 m/s along the wheels. It uses the existing steering
  and motor controls and respects the per-wheel settings. Ordinary driving input resumes on release. Hiding the HUD,
  losing control or losing support cancels the hold. Hover a disabled claw for its specific readiness reason and how to clear it.
* Click **TRAC** or **STEER** to cycle Off, 1, 2, 3, Off. The Drive page has a direct selector for each.
  Both start at 1 on the Moon Buggy and Dune Runner and at 2 on the other official rovers.
  **HOLD** toggles the downhill brake. The three bars to the right of TRAC and STEER
  show the saved level in green, with unused bars gray. The dot to the left turns gold only during an
  intervention. A gray dot means idle. Disabled aids have a red background. Holding Left Shift temporarily
  bypasses TRAC and leaves the bars at the saved level. The three buttons and RESET share the existing column.
* **Place**: kept in `ooo-rovers-core/settings.json` beside the game's documents (`hudX`, `hudY`, fractions of the room the screen leaves
  around the window). Drag by the dots at the top right or anywhere outside the controls. The **Reset HUD Position** button on the Misc page restores its default placement.
* **Size**: drag the lower-right grip to scale the whole HUD, including text and controls. Right-click the grip to return
  to 100%. The driving and telemetry HUDs each keep their own size in `ooo-rovers-core/settings.json`.
* The **settings cog** at the bottom right of the 2×2 grid toggles the same window as **Mods > Out of Alignment Rovers**.
* **Ground clutter** is the wireframe cube at the bottom left. It toggles the native **View > Debug > Show Terrain Debug > Ground Clutter > Draw Colliders** flag, which starts disabled and is shown in gold when enabled. It only affects the collider visualization.
* **(i)** is the square icon immediately to the left of the equally sized power toggle, beside the set-speed readout. It opens the controls and status guide beside the driving HUD. The guide shows the bound movement keys, direct keys,
  throttle bar controls and meanings of the status readouts. Its A/D description follows the rover's steering mode.
  **Rover settings** opens the Drive page of the OutOfOptions window. The guide stays open while driving and closes
  with its **×** button or another click on **(i)**.

`HudText` measures the widest UTF-8 labels and one digit width when the effective font size changes. The default HUD fits beside the centered rover on narrow screens; manual resizing retains its saved scale while fitting the viewport. It writes each number to a
stack buffer with `TryFormat`. Speed, rpm, radius and the air count use invariant formatting. Power and the clock
keep the current culture. The sized `AddText` consumes the byte span immediately, before the buffer is reused.
`HudTests` checks exact labels and layout, including allocations over 1,000 sets of readings after warmup.
The aid intervention bits originate in the solver: `DriveControl.Plan` reports a clipped steering curve, traction tread
speed clamp or automatic friction brake command, and the motor solve reports a real torque limit relative to the same
command without traction assistance. A successful `StepReport.ActiveAids` is copied into the immutable published
snapshot. Failed steps clear it. The HUD masks the result with the rover's effective settings and the current fresh,
solved state, clearing stale lights on rails, during pause, coast or vehicle changes. Steering can still intervene during
coasting because the steering limit remains applicable at speed.

# Inspection cameras

Click the eye icon at the right end of the main action row, beside the spin arrows and crab claws. The left column lists wheels from front to back with the numbers used by
**TELEM**. The right column lists each suspension assembly once, including a whole rocker and bogie together.
A direct wheel mount has no suspension button. Toggle as many views as KSA has spare camera slots. Gold means open.
The last line shows remaining capacity or explains that a camera must be closed. Click outside to dismiss the picker.

The rover and site cameras share a window layout as well as the viewport pool. New camera windows look for free space
inside the main viewport, avoiding open cameras and the HUDs where possible. **Arrange cameras** moves all open rover
and site camera windows using their current sizes. **Reset layout** also restores normal opening sizes. The windows
retain any manual changes between these actions, and cycling preserves the window and its camera slot.
Rover inspection windows use the `OOO-OAR` signature, matching the main rover console.

Drag a title bar to move a window, or its corner to resize it. A left drag on the image looks around from a fixed
point on the chassis. The **×** and the gold toggle both close a view. Opening it again restores the default angle.
The footer chevrons cycle through the picker in order, skipping views already open in another window. Cycling restores
the selected view's default angle in the same window.
KSA renders secondary cameras without its main view's deferred shading and shadows, so lighting can differ.

`InspectionView` computes each mount once from the rest hubs, dimensions and pivots in the immutable rig.
It transforms the sightline and position into assembly space with `RigLayout.Frame` and the stored rig centre of
mass. The wheel shot looks diagonally across the tread. A corner shot looks between the tire and deck at the
arms and spring. A rocker shot spans the pivots and all the hubs it carries. The existing poser animates these
parts. Camera code never reads the worker's live solver state or writes part transforms.

`RoverViews` claims one `ViewportRegistry` secondary viewport per open window. Optional prefixes replace
`FixedController.OnFrame` and `GameViewport.DrawImGui` only while the registry still maps that exact camera to
our owner. The first uses the vehicle's current render matrix before the game bakes the camera matrices. The
second leaves the texture to `RoverViewWindow`, which requests a new surface after ten stable frames.
The main thread checks ownership and the HUD's rover after the solver join, even with the interface hidden.
Hiding the HUD, leaving the rover, a solver fault, reset, rig replacement or unloading the mod releases the views.

# Rover Telemetry

Toggle the separate overlay with **TELEM** on the driving HUD. Its button lights gold while the overlay is open.
Drag the dots in the overlay's upper-right corner to move it. The overlay follows the controlled rover.
The forward arrow and numbered plan view identify the wheel cards. Each card shows actual motor torque in N·m, its
active limit as a tick, tread speed in m/s, and contact load in N. The soil, rock, mixed or air label describes the
wheel's contact. Gold on a wheel marks high longitudinal slip on soil. The window adds a row for each pair of wheels.
In the diagram, green numbers indicate ground contact and red numbers and borders mark airborne wheels. The tile
background shows drive mode. Gray means **Freespin**, translucent gold means **Drive**, and light red means **Locked**.
An airborne wheel's other labels also turn red, including in the expanded **SETTINGS** panel.
Curved arrows around each diagram wheel show its steering setting. Gold means enabled and gray means disabled or fixed.
The side arrows sit vertically centered beside middle wheels.
Hover a wheel in the plan view, its telemetry tile or settings card to see its position (such as Front left, Middle right
or Rear left). A white outline marks the same wheel in all three places without changing its contact or drive-mode colors.
The names match the inspection camera picker and are computed once per rig.
Below the rover diagram, the large **Contact** number is green with all wheels grounded, orange with some grounded, and red at zero.
A white dash indicates that the solver has yet to report wheel contacts.

The first visible telemetry frame for each rig sorts the wheels and computes their relative positions from the
immutable rest hubs. Replacing the rig invalidates both, even if its wheel count stays the same. Contact, torque,
mode and steering still update every frame. The driving HUD keeps updating its force summary with TELEM closed.

Both HUDs show the same signed vehicle force bars on a shared scale. Positive values fill upward from the midpoint and negative
values fill downward. The numbers carry an explicit sign. Hover either bar for its direction and meaning.
**Push** is the net wheel contact force along the supported surface and in the
commanded direction. **Gravity** is the opposing component of gravity along that line, so it reads negative when
gravity assists the selected direction. When there is no drive command the bars use the forward direction. Dashes
mean there is no current surface reading. The solver collects contact force for the controlled rover shown on the driving HUD.

**Chassis Contact** lights when native contact is detected on the chassis. **Grade Limit** lights when the rover is
driving uphill at low speed and its sustained wheel push is close to or below the force of gravity. A chassis contact
takes precedence over the grade warning. Hover the lamps for advice. Check wheel contact, drive mode and torque caps or
try a gentler route for a grade limit. Back away or use Reset if the chassis is stuck.

Click **SETTINGS** at the lower right to expand the window upwards. The settings rows use the same wheel numbers as the
diagram. Each wheel's mode button opens a choice of **Drive**, **Freespin**, and **Locked**. Each vertical slider
has a range of 0% to 100%. **TRQ** limits motor torque on powered wheels and **STR** limits steering rate on
steerable wheels. Each percentage turns gold below 100%. The torque readout gives the cap in N·m.
The gold **TORQUE CAP** lamp indicates at least one motor has a cap below 100%. Hover the lamp for help restoring full torque.
The lock links each slider to all wheels capable of that function. Unlock to adjust wheels independently.
The square steering-wheel toggle before the mode button edits the same steering switch as the part menu. Gold means
steering is enabled. Fixed wheels show a dim, disabled icon. The controls wrap after at most four wheels.
The bottom-right grip scales the expanded controls along with the rest of the HUD.
Scroll either slider to adjust its limit by one point. Right-click either slider to restore 100%.

**STR** scales the wheel's actuator speed independently of the STEER driving aid. At 50%, the wheel can move
at half its rated angular speed and takes twice as long to swing through the same angle. At 0%, it holds its
current steering angle. This also limits the return to centre when the driver releases A/D, as well as steering
for crab and spin. The full actuator rate is the default.

## Per-wheel controls

Right-click a wheel or its paired motor for the three drive-mode buttons, a torque slider with the maximum in N·m,
and the steering setting for an adjustable wheel. Changing a setting here updates **SETTINGS** immediately.

- **Drive** uses the fitted motor subject to the configured torque cap, available power and traction.
- **Freespin** leaves the wheel free to roll and removes motor drive and regeneration. The rover can still apply the
  friction brake on a wheel fitted with a motor.
- **Locked** holds the wheel's spin angle. It also works on an unpowered wheel. The tire can slide on the ground.

The torque slider is a percentage of the fitted motor's nameplate stall torque. A cap of 35% on a 160 N·m motor
gives a 56 N·m maximum. Actual torque can be lower while driving. Steering can be disabled independently of the
drive mode. The wheel centers at its configured actuator rate and the rover recalculates the turning center around the enabled
wheels. This allows front, rear, all-wheel and mixed arrangements without swapping parts.

Settings are stored on each physical wheel in game saves and designs. Older wheels use their factory drive and
steering capabilities at 100% torque and steering rate. The remaining wheels keep their own settings when a rover loses parts.

The TELEM wheel tiles include a slim suspension travel gauge. The moving marker shows the wheel hub's vertical position within its available joint travel relative to the chassis. The top represents full compression and the bottom full extension. Rocker-bogie wheels include the articulated chain, and a dash marks a rigid wheel. Hover over the gauge for the percentage of travel and total travel in centimetres, displayed to at most one decimal place. The dynamic tooltip uses unformatted ImGui text so the percent sign is displayed literally.

## Sticky and Car

Click **STICKY** or **CAR** at the right end of the status row in the driving HUD to switch modes. The button remains visible
when the target readout shows COAST or CRAB, and turns gold in Car mode. The same setting is also available under the
driving controls in **Mods > Out of Alignment Rovers**. Car is the default and begins with the brake engaged. Sticky holds the set speed after W or S is released. Car starts from the rover's measured speed when W or S is
pressed. W increases the target and S reduces it with motor torque, including the normal wait at zero.
Releasing W/S coasts, and the driving HUD changes the speed target readout to **COAST**. The saved wheel modes
stay in place, so a **Locked** wheel stays locked and a **Freespin** wheel remains unpowered the next time you
press W or S.

The steering actuators still respond while coasting. Space applies the rover's friction brakes while held. Releasing Space in Car mode while stationary engages the brake button until a drive command is made.
Dedicated turn-on-the-spot keys still drive and a click on the speed gauge deliberately sets a held target.
The selected throttle mode is kept in the game save.

# Rover Physics Tuning

Open **Mods > Out of Alignment Rovers > Physics tuning**. Under **All rovers**, **Grip at speed** adds sideways
grip on soil as speed increases. Full boost arrives at 6 m/s on the Moon, around 9 m/s on Mars and 15 m/s
on Earth. The 100% default gives the previous maximum of 5×. The 50% to 200% range corresponds
to 2.5× to 10× lateral stiffness at full speed. The stored setting remains the physical multiplier.
Releasing the slider saves the setting in `ooo-rovers-core/physics.json` under the game's documents
folder. **Reset grip at speed** restores the default on every terrain.

Under **Terrain profile**, choose Earth, Moon or Mars to adjust
all rovers currently using that terrain preset. The sliders change lateral grip, how quickly sideways force builds and the
steering cap at speed (25%–150%, default 100%). Each slider is relative to that preset's
[cornering values](physics.md#cornering-on-soil). Steering at speed requires the rover's **Steering limit** aid.
With extra grip, steering assistance allows tighter turns at medium speeds in low gravity. It backs off
as the rover slides or speeds up. Increase **Steering at speed** above 100% for tighter assisted turns.
STEER 3 applies the full rollover limit. Levels 1 and 2 let some of the extra steering through, including on hard surfaces.

The terrain adjustments last until the game closes or you click **Reset profile** for the selected terrain.
Resetting a profile leaves the global slider alone. The readout shows the controlled rover's
sideslip angle and speed while its wheels are down and it is moving at least 0.5 m/s.

The joined `Universe.ApplyVehicleSolvers` hook copies the preset values into each rover solver between steps. Edits
take effect on the next solve and keep wheel, suspension and vehicle state. Solid collider friction uses the wheel's
normal rock grip. Terrain covered by visual paving still uses its underlying terrain profile.

# Open seats

A part with `<OutOfOptionsSeat Key="OpenSeat" />` (making-parts.md) has crew seats open to space. The game draws seated crew only in
the controlled craft's cabin pass and never in the editor, and seats them bareheaded. `Looks/OpenSeats.cs` applies the shared
open-seat drawing (`shared/ExternalCrew`, the code Wing Walker's mounts use) for every `IVASeat` on such a part, whichever mod
brought it: a postfix on `SuperMeshRenderSystem.ClearBuckets` submits those seats of every vessel but the controlled one (the
game submits that one) and of the editor's part trees, a prefix and finalizer on the kitten's draw put on the helmet and helmet
ears and hide them in the kitten's own view, and the editor's mouse handler and `PartCloner.Gather` let a seat's kitten go when
the seat is picked up or copied. Whether a part is open is read once per part template from its `Components`.

It installs under its own Harmony id `MeowSci.OutOfOptions.Seats` at `BeforeMain` and is taken out at
unload. If the game changed and a patch cannot go in, every patch of it comes out again, one log line `open seats: ...` says why
(`rover.seats` shows it), and the rovers and everything else run on; the kittens are then drawn only in the controlled craft.

Wing Walker can be loaded too: each mod has its own copy of the module, its own Harmony id and claims only its own seats
(Wing Walker its two part ids, OutOfOptions parts with `OutOfOptionsSeat`), so no seat is drawn twice, and unloading one leaves the
other working.

# Native physics recovery

On KSA `2026.12.7.6067`, the failing proving grounds replay had finite body poses and velocities before the native
solve. Collision detection had already generated 74 pairs with 296 invalid contact points involving one Moon Buggy,
including carts over 200 m away. The solve left 14 of 15 active bodies with invalid motion. KSA could report the first cart it read
back as the failed vessel. The same fault occurred with the complex's static colliders disabled. On the pinned Bepu
assemblies an isolated five-child compound reproduced the distant pairs and invalid velocities with a single NaN child
transform. All 45 malformed trials had invalid motion without the manifold guard and retained finite motion with it.
All 15 healthy trials matched. Joining native workers before posing the rover removes the concurrent cache reset described in [Looks](#looks).
The [stress scenarios](../../../ooo-launch-complex/docs/game-tests.md#proving-grounds-stress-drives) replay the same shared contact route.

`rover.nativeTrace` can capture the same bubble before rover processing, before and after KSA's constraint step,
and after the rover postfix. The recorder keeps the first failed readback and its recent step history. It samples only when
armed by the game harness, with fixed storage and no logging from physics workers.

`rover.contactTrace` records the same step in more detail. Arm with `{"start":true}` before a drive and read
`{"stop":true,"tail":9}` afterwards. The three points are `BeforeSolve` (collision detection has finished),
`AfterSolve` (constraint velocities and impulses are final), and `AfterIntegration` (the poses have advanced).
The trace freezes on the first invalid body, contact or constraint mapping. Check `badBodies`, `badContacts`,
`invalidHandles` and the first bad stage. Compare body constraints against `pairCount`, then inspect contact
handles, static shapes, normals, offsets, depths, impulse components, local and world inertia, and the inputs
KSA gives its velocity callback. Each body includes its shape, broad-phase bounds, child count and first malformed
child transform if there is one. The ring holds 128 stages, up to 24 active bodies and 128 contact points per stage.
Counts include any entries beyond those limits. The diagnostic only reads the solver between worker batches.

`checkedConvex` and `checkedNonconvex` count nonempty manifolds across KSA while recording. Their sum is
`checkedManifolds`. Even with recording off, `guardInstalled`, `rejectedManifolds` and `rejectedContacts` report
whether both prefixes installed and how many manifolds and points have been affected since startup.

When KSA rejects a rover's Bepu readback with a NaN, the readback finalizer flags that rover and leaves the native
exception in place. KSA aborts the step. After the workers join, OutOfOptions resets the drive command and turns off
drive power. For a rover alone in its physics bubble, it tries a recent body-fixed checkpoint where all wheels
had solid ground support without rock or chassis contact. It checks that the checkpoint is nearby and clear of other
vehicles. KSA's normal teleport detaches the old body and sets the rover down at the checkpoint at rest relative to
the ground. Press T to drive again.

For an isolated rover without a usable checkpoint, or if its teleport fails, the game pauses and offers KSA's Recover action.
A second fault within ten simulation seconds of an automatic recovery takes the same path. Cancel to try the rover HUD's Reset or load a save.

For any bad readback in a shared rover bubble, the game pauses and identifies the vessel whose state was being read.
That vessel may be a bystander. Closing the shared error popup leaves every craft in place. The worker reports the fault
without altering physics. The teleport, alert and prompt
run after `Universe.ApplyVehicleSolvers`. This recovery path requires the game process to stay running long enough
to reach the joined frame. A process-level access violation can end the game before that point.

The Proving Grounds crash dump put the access violation inside Bepu's `Solver.GetAccumulatedImpulseMagnitudeSquared`.
KSA asked for a cached impulse during manifold handling and Bepu dereferenced an invalid batch address. The prefix validates
the handle, set, batch and constraint mapping before Bepu reads the unmanaged buffers. For an invalid entry it gives KSA
zero previous impulse. KSA still processes the current contact.

# Window

The **Mods > Out of Alignment Rovers** menu opens one console-style **OOO_ROVERS** window (signature OOO-OAR), with
a vertical section list like the stock settings and Unscience Toolbox. Click the list icon in the title strip to
hide or restore the rail. Hiding it preserves the page width, and a **Section** dropdown replaces the rail for
compact or manually narrowed windows. Each page scrolls independently. Flight and editor have separate
window positions; the initial placement leaves room for the native gauges and editor launch controls and
adapts when the viewport becomes smaller or larger.

**Build** is the first section in the rail and compact dropdown. Open the window outside a rover or in the editor to start on **Build**. Open it while controlling a rover
or from its HUD guide to start on **Drive**. The page list is always available, including when a rover
cannot drive or there is no assembled rover yet.

* **Drive** identifies the controlled rover and shows its power, blocked reason, current speed, speed target,
  Sticky/Car behavior, speed cap, steering mode and the three driving aids.
* **Build** points to the stock File menu in flight. In the editor it displays
  the current assembly, identifies missing or unpaired running gear, and gives the next assembly or launch
  step. The amber forward arrow appears as soon as a rover core is placed, beneath native part windows.
* **Motors** edits all motors of the controlled rover or the active editor tree. In the editor, values start
  from the current motor settings; applying a changed field keeps the other fields and records one native
  history edit. Individual wheel and motor settings remain available in their part menus.
* **Status** displays battery charge, draw, estimated range, distance driven, top speed, tipping angles
  and a per-wheel table (load, slip, sinkage, torque).
* **World** sets the global tire-track budget, estimates the distance it retains for one typical four- or six-wheel rover, and displays whether the game's experimental boulder collisions are
  enabled. Its collision button turns the setting on and saves it only when clicked.
* **Physics tuning** saves grip at speed for all rovers and adjusts individual terrain profiles for the session.

* **Misc** holds the global **Stop All Rovers** and **Reset HUD Position** actions. Reset HUD Position restores both the driving and telemetry HUDs' default locations. The
driving HUD's lightning-bolt power toggle beside the set-speed number and the Drive checkbox use the same service.

## Building rovers

Use **File > Launch Existing Vehicle** to launch a registered rover or open it in the stock editor.
The core [copies the templates at startup](../contracts.md#asset-only-prebuilt-rovers), before KSA scans the instance.
The game supplies the list, editor and launch naming. Save edited designs under a new name.
MoonBuggy and DuneRunner start with front steering and four powered wheels. Check **Steering** in each
rear wheel's part menu to enable four-wheel steering.

**File > Build New Vehicle** opens the empty stock editor. The Build page explains the Rovers category, chassis,
core orientation, batteries, suspension, motors and wheels. **Frame assembly** fits any nonempty craft in the orbit view.

The Build page and native wheel/motor menus share `EditorRoverPreview` via a weak tree-keyed cache. Its editor-only
signature includes tree identity, the part identities, scales, positions, orientations and parent connector ids.
It counts cores and other rover parts even before the first wheel exists, and uses the same rig builder and
assembled mass properties as native launch when wheels are present. Warnings and summary text are rebuilt with
the preview. Flight keeps its existing rig signature and simulation path.

The launch complex's build chooser still calls the same loader and can open the context-sensitive setup window
through `IRoverDesignService`. The harness uses `rover.window` for page selection and actual click targets.

KSA's `VehicleSaves.Refresh()` discovers designs under the instance's `Vehicles/` folder. The rover window opens
the mod's bundled designs by path, which can register a design for the current session until the stock list is
refreshed. For persistent stock discovery, copy each design folder with `vehicle.xml` and `meta.toml` into the
instance's `Vehicles/` folder. The harness makes those copies during deployment for scenarios that use the stock
save list.

# Motor settings

Each part carrying `OutOfOptionsMotor` has its own settings, using the ratings declared in XML at the part's current scale as the defaults:

* **Stall torque** can be raised to five times the rated N·m. **No-load speed** can be raised to three times the rated RPM.
  Cruise speed is 85% of no-load RPM at the paired wheel; actual road speed depends on load, traction and power.
* **Cruise limit** lowers the set-speed governor from the effective cruise speed, to a minimum of 0.1 m/s at the tread.
  It is saved as a rotation rate (`MaxTurn`, rad/s). A legacy governor higher than the rated cruise cannot overdrive the motor.
* **Speed change** controls how fast W and S adjust the set speed, from 0.05 to 20 m/s per second. Left Shift triples
  this rate. The XML defaults are 1 for S, 2 for M, 4 for L, 6 for XL and 6 for the golf cart. Actual acceleration
  depends on traction, power and terrain.

Open the actual motor's part details in the editor or right-click it in flight. The panel shows its rated torque and RPM
alongside the settings, with **Reset motor to default** restoring all four settings. The paired wheel's part details
also show the motor controls and work on that same motor. An unpaired motor can be tuned before a wheel is attached.
The wheel still owns its independent 0–100% torque and steering-rate limits, drive mode and steering setting. Resetting a motor leaves
those wheel settings in force. The Rover window offers relative stall torque and RPM boosts for every motor, including
mixed motor sizes, and shows their actual current range. Reset there restores all installed motors to their own defaults.

The rover takes the lowest effective cruise limit and speed change among its driven wheels for the keys and speed bar.
A new maximum below the present set speed brings the set speed down at the motor's change rate. The traction limit
still applies, including on very low gravity bodies. The increased torque and speed enlarge the peak power and change
the equivalent winding losses proportionally (see [drivetrain](physics.md#drivetrain)). Motors draw real battery
charge through the game's power consumers. Friction brake torque is still rated by its part.

How (`Control/MotorSettings.cs`): immutable settings live per game `Part`; a postfix on `Part.GetReferenceWithChildren`
writes `<OutOfOptionsMotorSettings Schema="2" MaxTurn="..." SpeedChange="..." StallTorque="..." NoLoadSpeed="..." />` into
its saved components when edited. `NoLoadSpeed` is in rad/s internally. Missing fields use the XML ratings. A prefix on
`PartTree.ApplyModuleSaveData` reads and removes the element before the game's modules see it. A postfix on
`PartCloner.ApplySaveData` copies the unchanged entry to clones (copies, symmetry); later edits replace the entry.
Editor history records slider edits and reset. The element is known to the game's save reader through the existing
`XmlHelper.BuildAttributeOverrides` postfix. Schema 0/1 reads the governor and ramp as before; schema 2 adds explicit
override fields, which are clamped to the ratings and maximum boost on use. Newer XML is preserved for round trips.

On a `MotorSettings.Version` change, `RoverInstance.RefreshMotorSpecifications` prepares immutable effective motor
specifications on the main thread. `Prepare`, when the workers are idle, passes these to the solver without rebuilding
the rig or changing the wheel and suspension state. `DriveControl`, the torque model, the energy budget, reported wheel
power and telemetry use the effective specifications. A rebuilt rig reads the surviving motors by their part identities.
The harness's `rover.motorSettings`, `rover.wheelEditor` and `rover.wheelControls` expose the settings and real UI controls.


## Wheel dust

The experimental Visual effects page offers native, optional slip-driven dust. Wheel dust is enabled by default to show displaced grains and fine wisps from loaded wheels on soil. Amount 0 has the same effect as disabling the feature. The controls independently tune amount, size, ejection speed, persistence and haze density; Fine dust removes the volumetric layer. Settings are global player preferences stored in `ooo-rovers-core/wheel-dust.json`. They are not vehicle or save data.

`RoverInstance.SampleWheelDust` reads the same solved contact snapshot used by tire tracks after joined physics dispatch. It uses signed slip, tread speed, ground normal, wheel width and contact load; it skips air, rock and invalid or stale snapshots. Part definitions and driving mechanics remain independent of the effect. The sample points and the native particle origins use celestial-body-fixed coordinates, so particles stay behind on the soil when the rover moves. KSA simulates native gravity and atmospheric drag. Nearby wheels share a bounded pool of two emission layers, each with one active stream and at most one retiring stream; neither creates emitters per wheel. The active budgets are 192 grains and 208 fine particles, shared per viewed body, before the native graphics quality scaling. The sample buffer holds at most 64 wheel contacts. The disabled path does not sample contacts or submit dust geometry. Idle emitters finish their particles and are recycled. Universe replacement, disabling and early renderer disposal release their native handles.

## Sounds

Motor, impact and scrape sounds read the same solved steps. `RoverInstance.HearWheels` and `HearChassis` tap them in the worker, `RoverSound.Collect` copies the taps in the `ApplyVehicleSolvers` postfix, and an optional prefix on `GameAudio.UpdateAudio` places the channels once the camera has settled. `Program.Dispose` and a world load end them. If the audio hooks do not install, rovers drive on silently. See [sounds](sounds.md).

# Saving

## Parts in a design or game

KSA stores an edited part's settings in `PartInstance.Components` in both `vehicle.xml` and `universe.xml`.
Each motor owns its governor, ramp, stall torque and no-load speed. Each wheel owns its mode, torque cap,
steering switch and steering rate. A new vehicle from the same design gets its own instances. Unedited parts
use their templates. KSA still handles scale, transforms, connections, batteries and other stock module data.
The rover template elements describe the hardware and never become saved components.

A core with edited **Rover launch defaults** stores an `OutOfOptionsRoverDefaults` component (schema 1).
`RoverCoreModule` is a native stateful module created for any template with `OutOfOptionsCore`. It uses
KSA's state lists, editor history and part serialization. A new rover reads its first core in tree order once.
The normal defaults are power on, Car, Steer, TRAC 2, STEER 2, HOLD on, motor speed limit and neutral height.
A zero speed limit leaves the motors in charge. Multiple cores retain their own settings. Changing the active
core or rebuilding the rig on an existing vehicle does not reset the driver's choices.
A newer defaults schema is read-only and retained on save.

The motor and wheel capture hook handles each part's own settings and the sub-parts that KSA emits inline in `SubParts`
order. KSA recurses into ordinary children itself. On restore the prefix passes a filtered list to KSA,
leaving the saved tree available for another load. Unknown newer motor and wheel records keep their extra
attributes and child elements and use default controls until edited.

In build 6121, `GameContentTags.Build` requests fresh XML overrides. Both save serializers instead use
the static `XmlHelper.AttributeOverrides`. If that map was built before the rover hook, the parts still
load but the first edit can break saving ([#64](https://github.com/meow-sci/many-mods/issues/64)).
`RoverPartXml` checks the cached map after patching the builder. When any rover save type is missing,
two early getter postfixes supply one lazy serializer per root from fresh overrides on both read and write.
Other getter postfixes can still extend the mappings. Normal startup keeps KSA's serializers.

## Per-vehicle state in a game

The `GameSave.Populate` postfix adds one `OutOfOptionsRoverState` (schema 1) to the native saved
`RootPartRef` of each rover in `universe.xml`. The root can be a stock part. This happens once KSA has
captured its vehicle tree, before the disk write. Design exports, part copies and editor history do not
go through this hook. Only tire marks use a per-save sidecar. No vehicle JSON is read, converted or written.

* `Controls` records current power, drive and steering modes, speed cap, TRAC and STEER levels, HOLD
  and ride height. These override launch defaults on game load.
* `Flight` records the Sticky speed target, odometer in metres and wheel contact. Car resumes coasting.
* `Flight/Pose` keeps joint angles, steering angles and actual spring offsets in solver order. This preserves
  a shared rocker differential and a height change still in progress. A stable layout key checks part order,
  connections and joint mapping before restore. The entire pose must match the rig and all three array sizes.
  Values are bounded by the rig. Locked or springless coordinates receive no spring adjustment.

KSA rounds numeric attributes to four decimal places. The serializer uses invariant text elements for
floating-point values so the driver's exact target and spring adjustments survive. Bad scalar fields
fall back independently. Unsupported schema versions remain opaque on the loaded vehicle and pass through on save.

The part loader filters out the game record before KSA tries to bind modules. After `UncompressedSave.ApplyLoaded`,
the record waits on the actual loaded vehicle until it has a usable rig, including on rails. Saving earlier
reuses the pending snapshot. Replacing the world clears pending data and another vehicle with the same name
cannot claim it. All capture and restore work happens outside the physics step. See `native-rover-defaults`,
`native-rover-layouts`, `custom-rover-saves`, `save`, `saves-brake` and `saves`.

## Tire marks

`ooo-rovers-core-tracks.bin.gz` in the same save directory holds only the current bounded tire-mark history. It is a
versioned, gzip-compressed binary payload with a table of celestial IDs, oldest-to-newest entries, and 75
uncompressed bytes per strip (body index, three doubles for the body-fixed centre, compact float directions and
appearance). Schema 2 stores signed longitudinal and lateral slip and a contact kind. Schema 1 records
(70 bytes) keep their unsigned tread softening without guessing which wheels spun or braked. Stored directions,
width, length, phase and strength survive reload. The right vector, cull radius and tread dimensions are rebuilt
on restore. The records are arranged in byte columns
before gzip, grouping the same byte positions from neighboring strips to improve compression without losing any
position or appearance bits. The temporary save/load scratch space for this is at most 614,400 record bytes plus 8,192 column
bytes. Neither the GPU buffers nor per-wheel strip chains are serialized.

The original schema 1 two-body trial saved 512 / 2048 / 8192 real strips in 21,785 / 87,239 / 342,326 bytes, respectively,
plus the rest of the game's own save. The largest tire file is 59.7% of its raw 573,468-byte payload. These are
measured sizes rather than a fixed bytes-per-mark estimate. The compression ratio varies with track geometry.
The full native save added 19.7 ms for this sidecar and the in-session load 10.6 ms (24.6 ms on cold startup).

The `UncompressedSave.Write` postfix writes the sidecar only after the native save succeeds. A temporary file in the
new save directory is atomically renamed into place after compression. Native Write first replaces the whole save
directory, so a prefix preserves the exact bytes of a bounded sidecar with a valid newer schema header before that
replacement. On load the prefix on `ApplyLoaded` clears the old world's ring and releases its graphics resources.
After stock deserialization, the postfix checks the compressed payload and resolves the stored body IDs against the
loaded system. It restores the newest known-body strips up to the current user limit. Missing, invalid or unsupported
files leave the trail empty. Zero count skips restore and a fresh supported save writes an empty sidecar. There is no
per-frame persistence work. The `rover.tireTracks` diagnostic reports the saved/restored count, bytes, elapsed
microseconds and last status.

# Failure

Patch missing at startup: rovers `Unavailable`, parts stay usable as dead weight, one log line and a line in the window.
Open seats failing to patch is separate ("Open seats"): one log line, crew shown only in the controlled craft, rovers unaffected.

# Parts lost

When the part tree changes (or the centre of mass moves, or the rover reaches another body) the rig and solver are built anew
and the new solver takes over the old one's state (`RoverSolver.TakeOver`, physics.md "Hand-over (parts lost)"). Wheels are
matched by their wheel part and coordinates by the first of their joints (its suspension part and place among that part's
joints), all by the game's `Part.InstanceId` (`HandOver.Map`, `RoverLayout.Ids`); `rover.state` counts `handOvers`. Set speed,
steering keys and the switched-off state belong to the rover's control and are kept: a switched-off rover that loses a part stays
off (`functions`). The rig is also rebuilt in place when the mass changes by more than 0.5 % near ground (crew, cargo, fuel). A piece that breaks off as a vehicle of its
own starts fresh.

# The ground you see is not the ground you touch (game, builds 6067 and 6121)

With Terrain Tessellation on, `PlanetTessEvaluation.tese` moves the drawn ground by `(displacement texture - 0.5) *
displacementScale` along its normal. `CelestialTerrain.GetTerrainHeight`, which the game's collision ground and our wheels
both use, has no such term. Luna's scale is 0.284 for ground and 1.0 for slope materials, so by that formula the two differ
by up to 0.14 m on level ground and 0.5 m on slopes. Seen in the game with stock plates only (2026-12-16, latitude 0.055 to
0.058, longitude 26.126): drawn ground covers parts of a plate at rest and most of it on a steep slope; with tessellation off
the plates lie on it. Wheels that look buried or floating on slopes are this.
The KSA developers confirmed it to the owner (2026-12-16): it comes from tessellation, is expected and cannot be fixed. Do not
look for it in the wheel code; wheels stay on the collision ground, as every other craft does. It is separate from the sinkage that is too
deep on slopes ([physics](physics.md)), which the headless checks measure without the game's terrain.
