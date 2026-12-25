---
type: Design Document
title: Spin gravity, parking and time warp
description: What the game does with a turning drum, why anything inside it held time warp to a few hundred times, how parking generalises the game's ladder parking, and the limits.
tags: [physics, time-warp, kittens, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

Read on game build 2026.12.16.6121, whose physics files are those of 2026.12.7.6067. File names are in `ksa-game-assemblies/current/decomp/KSA/`. Numbers were measured in the game on
2026-12-24 (UTC), on 6067 unless they say otherwise, with the harness's `low` profile at 60 frames a second, by the scenario named beside them
([game tests](game-tests.md)). They describe that PC, not every PC.

# The gravity is real

Nothing in the mod pulls on anything. The drum is a rigid body that turns; its colliders push what lies on them round in a
circle, and that push is what a body feels as weight: `omega^2 r`, 9.826 m/s^2 (1.00 g) at 224 m and 2 rpm. The floor moves at
47 m/s.

In the game's own solver, with the mod's parking off, a probe core on the floor felt 0.9994 g for a computed 1.0003 g, and a kitten
0.9977 g; the probe slid by 0.7 mm (`corotate-g`).

Consequences that are correct, and look odd:

* Between the walls there is no gravity. A body let go halfway up, moving with the drum, flies on in a straight line and meets
  the floor. Theory for 112 m says 8.27 s and about 40.6 m/s; 8.14 s were measured, to the first touch of a probe that has a
  size (`free-fall-chord`). It breaks.
* Seen from the floor, what flies straight curves.
* A faster floor is a heavier one: walking with the spin adds weight, against it takes weight away.

# What the game does with the drum

**Alone, it is free.** Outside contact and atmosphere a vehicle is on rails (`Situation.Freefall`): its orbit is a Kepler orbit and its
attitude the closed-form solution for a free rigid body (`PhysicsBubble.ApplyEulerPoinsotRotation`). For that to be exact and
steady the drum's two transverse moments must be equal, which the game tests to a relative 1e-6
(`VehiclePropertiesEx.cs`). So `Iyy` and `Izz` in the part are the same literal, the centre of mass is on the axis, and an open-end ring
weighs what spokes and hub weigh so that it is also at mid length. The axial moment is the largest, as a real drum's must
be to spin stably. After 30 days, about 425 orbits, most of them at a week a second, the spin had changed by 1e-14 rpm and the axis
by 3e-9 degrees (`spin-on-rails`).

**With company, it was not.** Two separate things in the game shorten its steps to 1/60 s, and one second of simulated time then
costs 60 steps:

1. *Bounding spheres.* Before each step, `ComputeBubbleUnconstrainedTime` asks for every pair of vehicles in the bubble how long they
   can fly before they meet. It knows vehicles as spheres. The drum's sphere is 418 m in radius, so anything inside the
   drum counts as touching it, even in the middle with 224 m of nothing round it.
2. *No rest.* The game puts a body to rest against terrain or ocean, in the planet's frame. A body on the drum's
   floor moves at 47 m/s there and never rests. The contact solver goes on for as long as they touch.

There is no rule against warp. The game lowers the warp it reaches to what the solver can keep up with, so the limit is the PC.

# Measured

A probe core in the drum, warp reached (`warp-matrix`):

| Asked for | Drum alone | Floating at the centre, game's own | Floating, with the mod | On the floor, game's own | On the floor, parked by the mod |
|---|---|---|---|---|---|
| 10x | 10x | 10x | 10x | 10x | 10x |
| 100x | 100x | 100x | 100x | 100x | 100x |
| 1,000x | 1,000x | **373x** | 1,000x | **228x** | 1,000x |
| 10,000x | 10,000x | **382x** | 9,999x | **278x** | 9,999x |
| a week a second | full | | | | full |
| a century a second | full | | | | full |

With the game's own physics that took 385 steps a frame (floating) and 300 contact steps a frame (on the floor), 15 to 17 ms of solver
time each frame. Parked it is one step and 0.28 ms.
The two columns "Floating" are from the drum without a spine, where a body stayed exactly at the centre. The spine is there now, and nothing beside it stays: off the drum's centre a body is on an orbit
of its own. At rest at first, probes 112, 60 and 20 m from the axis had drifted to the floor after 16 to 20, 25 to 30 and 30 to 35 minutes, where they parked. On the way 10x and 100x are reached in full,
and 1,000x at 860x, because the steps get short as the floor comes near.
A second run reached 353x floating and 206x on the floor with the game's own physics, and the same as above with the mod.

Twelve bodies, three of them kittens, two of them touching: all parked within 5 s, 1,000x reached 996x, and a week and a century a second
were full too, at 0.6 to 0.7 ms a frame. After all of it none had moved by more than 0.012 mm on the floor (`many-parked`).

# Parking

The game has the answer already, for one case. A kitten that holds still on a ladder for a second is *ladder parked*
(`UpdateLadderParkStates`, `LadderPark.cs`): its place and attitude are frozen in the host vehicle's frame, contacts between the two
are switched off, and after every step it is put where the host has carried it, with the host's velocity plus `omega x r`.
Nothing is left to solve, so no step is too long.

The mod does the same for any vehicle or kitten, with the turning drum as the host.

| Step | Where | What |
|---|---|---|
| Tick | after `UpdateLadderParkStates`, once a sub-step | Measures each body against the drum's material, moves it between Awake, Resting and Parked |
| Pair scan | instead of `ComputeBubbleUnconstrainedTime`, only in a bubble with a drum | Parked pairs never meet. A loose body is as far from the drum as from its nearest wall. All other pairs: the game's formula |
| Contacts | before `ConstraintSim.DetectCollisions` and `Simulate` | Renews the suppressed contact pairs, which the game drops when they are not renewed; puts parked bodies back before each contact step |
| Carry | after `FullPhysicsConstrainedStep` and `FullPhysicsUnconstrainedStep` | Writes the parked body's state from the drum's, and its orbit from that |

**At rest** means `|v|^2 + |w|^2 <= 0.005` against the drum's material, for 1 s, both the game's own values. The wall
pushes once a step, so a body it holds always carries up to one step of spin gravity as radial speed (0.09 m/s at 1 g); the
test leaves that much out. No contact is asked for: away from the axis, only something held up can stay at rest that long.

**It wakes** when a thruster or animation runs on it, something takes it off rails (`WakePatch`), the player moves the kitten, another body comes within 2 m or could within
1 s, the drum leaves its rails or changes mass, or it leaves the drum. Before contacts come back it is written once more exactly
with the wall, so nothing kicks it: let go after an hour at 1,000x a probe slid 0.6 mm and parked again a second later
(`unpark-no-kick`). A probe dropped on a parked one woke it 0.4 s before they touched, and both came to rest
(`threat-unpark`).

Three things that are easy to get wrong:

* The parked body's orbit must be rebuilt even when it is already at the right time (`AnalyticWrite.ForceFromKinematic`): the game has
  just moved it along its own orbit, and its own update skips it for that reason.
* The game ends every closed orbit's flight plan after a revolution and never steps past the end. Parked bodies get a plan
  without an end, or they would limit warp again.
* A pair whose suppression merely lapses counts as two craft that have just separated, which pass through each other. `Release`
  marks it as clear, so the floor is solid at once.

# Orbit height

A body on the floor moves up to 47 m/s faster or slower than the drum at 2 rpm. An orbit from there dips on the far side by up to
`4 a (omega r) / v`. What lies on the floor does not follow that orbit, but what comes off the drum does, such as a kitten that falls from the outside deck.
From a drum at 390 km around Earth probes let go at the outside, every 45 degrees round it, had these lowest points:

| Spin | Lowest points |
|---|---|
| 2 rpm | 208 to 390 km |
| 7.5 rpm | 210 km *under the ground* to 389 km |

So a drum is launched no lower than the air plus that dip plus 50 km (`Inertia.MinSafeAltitude`), and a height has a spin up to which nothing that comes off
is lost (`SpinControl.SafeRpm`): 6.39 rpm at 800 km around Earth, 4.38 around Luna, 2.01 at 390 km around Earth. That is advice. The window says it in red and
sets the faster spin all the same.

On the floor going over it did no harm. At 390 km around Earth and 296 km around Luna, at 7.5 rpm, a probe and a ball lay where they were after some 80,000 s at
10,000x, as they did at 2 rpm. With parking off, 10x, 100x and 1,000x reached 1.00, 0.86 and 0.14 of what was asked for (1.00, 1.00 and 0.18 at 2 rpm).

# Walking

To the game a kitten has ground only on terrain, up is away from the planet, and standing still is relative to the planet's
surface. Near the drum's floor `KittenPatches` says instead: the floor is ground, up is towards the axis, still is
moving with the floor. The game's own walking does the rest. Two of its strengths are raised, because two vehicles rub at 0.95
where terrain gives a kitten 0.4. A kitten walked 10.4 m at 1.8 m/s, upright to 0.98, stopped and parked again (`walk`).
`CameraPatch` turns the camera with the drum, or "ahead" would go round twice a minute ([the camera](#the-camera-and-the-floor)).

It also ran 14.5 m at 4.9 m/s, jumped 0.85 m and landed 4 cm aside, jumped while running and landed on its feet, and parked after each. Its
jetpack gives 0.34 m/s^2: at 2 rpm it cannot lift off. At 0.1 rpm it flew from the floor to 25 m from the axis, upright to 0.95
(`kitten-moves`).

# The camera and the floor

**Which way is up.** Two of the game's own views are given the drum's idea of up (`CameraPatch`, `TrailView`), and the window's **Camera** switches between them:

* **Level** (Surface): up is away from what the body is on, the floor, or the outside of hub, spokes and ramps, and the view turns with the drum. In an elevator it is the cabin's, and turns into the deck's on the way out of it at the hub. North goes round on the way up, so that who walks straight out goes on straight.
* **Turns with it** (Chase): ships and rovers have the game's own, fixed to the craft. A kitten walks to where the camera looks, so a camera fixed to the kitten would turn it round and
  round. Its camera takes only its up from what it stands on and swings round behind it while it walks, 1.6 rad/s at most, no matter how far aside the player has turned it.
* Away from floor and deck both are the game's own again, a kitten's blending over a few metres.

**Out of the ground.** The game keeps a camera out of terrain in one place: after a view's controller has put the camera down, `Camera.ClampCamera` asks
`Camera.TryGetSurfaceClampPositionEcl` whether it is less than 0.5 m over the ground, and if so sets it 0.5 m over the ground straight above or below
where it was. It does not turn it. `CameraPatch.AfterSurfaceClamp` gives that question a second answer: when a view circles something that is in a
drum, the floor is the ground and up is towards the axis. The geometry is `src/Math/CameraGround.cs`, worked out from `DrumDims.Profile`.

* **Floor and tubes**: the game's own rule. A camera asked for 40 m behind a kitten and 30 degrees under the floor is 31.6 m away and 0.5 m over it; 60 m on
  Earth's launch pad become 52.7 (`camera-floor`). Zoom and angle stay as set, so it is back at 40 m when the angle goes up again.
* **Lips**: higher ground, as a hill would be, with a ramp of 6 m in front so that the camera does not hop. They are read from the profile: whatever stands
  on the floor at an end.
* **Ignored**: hub, spokes, the counterweights' columns and feet, docked ships and anything on the axis. Beyond the drum's ends there is no ground.
* **Only the game's rule**: the camera is never brought nearer along its line of sight. Alex wants the game's own terrain logic and no camera system of ours.
* **Left alone**: the free, map, seat and fixed cameras, the drum itself as the focus, and a focus outside.

# Rovers

The rovers of Out of Alignment Rovers are solved by ooo-rovers-core, which needs to know that a floor can move
([its side](../../ooo-rovers-core/docs/rovers/integration.md#floors-in-orbit)). Parking is the same as for everything else.

* **Standing**: wheels carry 0.99 to 1.02 of the weight at 1 g, on the same stance as on the launch pad to 2 cm (`rover-stand`, `rover-stance-earth`).
* **Heavier with the spin, lighter against it**: a Moon Buggy at 4.7 m/s was pulled by 11.79 m/s^2 with the spin and 7.83 against it; the formula
  says 11.83 and 7.96 (`rover-lap`).
* **Braking**: a Moon Buggy stopped from 4.6 m/s in 2.2 m, a Scout from 1 m/s in 8 cm (`rover-brake`).
* **Time warp**: an hour at 1,000x with four of them parked ran at 999.7x. None moved by more than 0.02 mm, and a drive command woke each without a
  kick (`rover-park-warp`).

# Saves

Nothing extra is saved. The elevators are down after loading, the turntable lies as the sled on it does, and a sled keeps its name; one saved on its way goes on to the
nearest place (`sled-save`). A parked body is an ordinary vehicle that moves with the wall, and parks again after loading. The game rounds turning
rates in a save to 0.0001 rad/s; the mod puts a drum's rate back to the whole hundredth of an rpm it was
(`SpinControl.RestoreSaved`).

# Flying in

Both ends have four spokes with open space between them. A ship that enters 110 m beside the axis, between two spokes, at 10 m/s reaches the middle and touches nothing, with a
probe parked on the floor. Asked for 10x it got 9.98x, and it flew on at 100x (`fly-in`). This is what the true wall distance is for: by the
game's own test it touches the drum all the way.

# Docking

**Docking is the game's own, and the mod does nothing to help it.** The ports are stock parts. The game latches two of them that touch hard
enough, within 0.5 m and 10 degrees of straight (`ConstraintSim.DetectDockingEvent`, `DockingPort.Within...`); it does not look at how fast
either craft turns, so a ship can dock without turning with the drum. `home2.approach` puts a ship in front of a port for the tests, not turning.

The ports on the sleds in the hubs of both ends sit on the axis, so a ship of 9.4 t adds no wobble that matters to 1.5 million t
(`dock-outside`, `dock-far`):

| | A ship that does not turn |
|---|---|
| Spin after docking at 0.5 m/s | 0.000007 rpm less |
| Wobble | at most 0.006 degrees, before [the weights took it out](#wobble) |
| Time warp docked, asked for 1,000x | 1,000x |
| A probe parked on the floor | stays parked, within 0.7 mm |

The drum stays `Axisymmetric` and on rails with the ship on it. Undocking changes the spin by 0.0000001 rpm. Docking changes the drum's
mass and moves its centre of mass, not the drum: what is parked keeps its place in it and stays parked (`ParkPatches.Rebase`).

A docked ship that pushes takes the drum off its rails and wakes what is parked. After 5 s of it the spin was the same to 0.00000002 rpm,
the probe had moved 1.4 mm and parked again (`docked-thrusters`).

A docked ship that holds an attitude does nothing: with the flight computer in Auto the [drum's axis](#pointing-the-axis) follows it, not the thrusters, which would fire against the spin
until they are empty. The drum stays on rails and the warp free.

# Pointing the axis

The axis can be turned to face the orbit's normal or antinormal, or held against the stars, while the drum spins on, so that a ship knows where the ports point (`AttitudeControl`, `SteerPlan`).

* **What it follows** is the drum's own flight computer: Auto with any track target turns end B (+X) to that target, Manual or no target lets the axis be. The buttons in [the window](window.md) set normal, antinormal and
  a custom target in the ecliptic frame; the navball can set any other, and a saved game keeps it. A new drum starts free with its axis on the normal, so "Normal" is also how it was launched.
* **How it turns**: nothing on board could do it. The drum has no thrusters, a docked ship's are far too weak for 1.5 million t, and the game's controller would brake the spin first. So the mod turns the whole state, attitude and
  rates, about the centre of mass at each solver tick, as gyros would that push at right angles to the spin. A body nobody pushes moves the same whichever way it faces, so this makes no wobble.
* **How fast**: 0.1 degrees a second, up to that in 30 s and down again: half a turn takes 30.5 min of game time. Any time warp will do.
* What is steered is the angular momentum, the middle of any wobble, not the axis of the moment.
* It works **without a radio signal**. The game then drops the target of a craft without a crew every frame (`Vehicle.HoldWithoutSignal`); it is shown a drum in Manual for that moment.

Measured (`attitude`): turned over in 1,829 s, on target to the last digit, the spin the same to 2 x 10^-13 rpm, on rails all the time. A parked probe moved by 4 x 10^-12 m. The ends went round in a circle of 9 micrometres afterwards.
Half an hour of holding against the stars left the axis within 10^-6 degrees, and a loaded game went on holding. **Loose** things feel the floor sway by up to 0.017 g at the ends: a probe awake at x 310 slid about 4 m up and down the drum in a minute, at 0.9 m/s at most.

# Sleds

A ship docks to the stock port on a sled, not to the drum. A sled that stands is **part of the drum**: the mod joins its underside to
a connector of the drum with the game's own merging of two craft (`Vehicle.MergeFrom`), as if it were docked, so the ship's weight and
thrusters act on the drum and the counterweights take it in. To move, it is split off (`Vehicle.Split`, no push) and is a craft of its own
that is parked like any other body, but at the place its path has for the time, whatever touches it (`SledControl.Place`). At its place it is joined
again. A ship may also dock to a running sled; the heavier craft then stays, and the mod knows the sled by its part.

Joining turns the ship's tree of parts over to hang from the sled. The mod leaves the game's own note for undocking (`DockingPort.PreDock`) in the
ship's port, so that it has its old root again when it leaves.

Measured with a ship of 9.4 t, a sled of 8 t, 60 m out and back at 2 rpm (`sled`): the join moves the sled by the 5 cm it hung over its place; the spin
changed by 6 parts in a million over it all, the wobble stayed under 0.007 degrees, a probe on the floor stayed parked, and 1,000x gave 998x with the
sled joined and 1,000x with it held.

# Thrusters and the drum's inertia

Mass, inertia and inverse inertia are floats in the game (`MassProperties`), while positions, speeds and turning rates are doubles.
`Symmetric3x3.Invert` multiplies the three moments on the way to the inverse. For the drum that is about 10^42, past the largest float, 3.4 x 10^38,
so the inverse came out as 0: no thruster or contact could turn the drum, and a step off rails would have stopped it dead. The inverse itself, some 10^-14, fits
a float.

* `HeavyInertia` works the inverse out in doubles after the game has recomputed a craft's mass, and only where the game got 0.
* That is not enough off rails: the game takes the turning rate through the inertia and its inverse as floats twice a step, which rounds the
  rate by up to 1 part in 10^7 each time, a thousand times more than thrusters change the drum's. So a free drum off rails is turned by
  `RigidTurn`, in doubles, with the torque the game worked out for the step.
* In a step with contacts the contact solver holds rates as floats. At 2 rpm it cannot see a change under 7 x 10^-9 rad/s in a step, so while something loose
  touches the drum a push of less than about 3 x 10^7 N m about its axis is lost.

# Counterweights

What is attached beside the axis moves the drum's centre of mass off the axis and tilts the axis it turns about. Twelve weights on rods move
against that. `assets/home2-dims.json` has the rods (`counterweights`): where each runs, how far, where it rests and what its weight is. More, fewer or longer rods
are a change there, in the model and in the colliders; the code takes any list.

| Rods | Where | Weights | For |
|---|---|---|---|
| `a-1` to `a-4`, `b-1` to `b-4` | cables beside the four spokes of each end, 38 to 212 m from the axis | 5,000 t each | Centre of mass and tilt |
| `trim-1` to `trim-4`, along the drum | in the tubes on the floor, between the ends | 700 t each, 305 m either way | Centre of mass along the axis, and what tilt is left |

* **Where they go** (`Balance.Solve`): the least sum of three squares, the centre's distance from the axis, the tilt (how far off the axis the drum
  would like to turn, measured at its ends) and the distance from mid length, with every weight between its limits and as near its rest as that leaves free.
  The two ends pull against each other to take out tilt.
* **What is counted**: every part of the vehicle but the drum, with its propellant. Loose and parked things are vehicles of their own that the floor pushes; they
  are not counted.
* **How fast**: 0.5 m a second, of simulated time. New targets only come when they are 5 cm from the old, so burning fuel does not keep them running.
* **What can be balanced**, by calculation, to within 1 cm for centre and tilt: 7,700 t to 10,900 t on the floor at mid length, 5,400 t to 7,500 t at 150 m and 3,800 t to 5,400 t at 330 m
  towards either end. The least is for a load right at a spoke. Past that a weight stays at its end and
  some is left. 3,500 t can be anywhere.
* **What a slide does to the drum**: nothing outside pushes, so its angular momentum and the course of its centre of mass stay. The hull moves the other way by
  itself, because a vehicle's position in the game *is* its centre of mass. The spin follows the changed inertia: `Balance.Keep`, on the solver's
  thread. Things parked on the floor stay parked; their places are shifted with the centre.
* The game has a mass for a part that is set once. `BalanceControl` writes the drum's anew every frame while weights move, at the simulation point.
* A drum that is loaded or launched has its weights in place at once.

Measured (`balance`): 300 t on the floor 100 m from mid length, which would put the centre of mass 4.2 cm beside the axis, had it 0.9 mm off while the load was still growing and
within 0.1 mm afterwards. Things parked on the floor moved by 0.02 mm meanwhile, a loose probe by 9 mm in 10 s of sliding. 12,000 t would move the centre 1.68 m, and
the weights stopped at their ends with 0.59 m left; the spin was 0.1% slower and an hour at 1,000x ran as before. A weight stops within 5 cm of its place, which leaves some tenths of a millimetre.

## Wobble

A load that comes on beside the axis tilts the axis the drum would like to turn about before the weights have caught up, and then the drum's own axis goes round the angular momentum: the hubs, and the ports on them, sway in a circle.
Nothing in the game damps that. A real drum would even make it grow, being longer than wide. So the eight weights beside the spokes do (`WobbleDamper`): those of end A go out where those of end B
go in, which leaves the centre of mass and tilts the drum's preferred axis. Kept a quarter turn from the wobble, that takes it away. No further weights are needed for it. It is part of **Balance the drum**.

| Sway of a hub's middle at 2 rpm (`home2.sway`) | Before | With the weights |
|---|---|---|
| Fresh, or a ship of 9.4 t at a hub | 0.013 mm | the same |
| A ship on its sled at the end of a spoke | 3 mm | the same |
| 300 t on the floor at x 100 | 21 mm | 6 mm (`balance`) |
| 4,000 t at x 250, coming on | 1.2 m at most | 4 to 6 mm within 4 min |
| after those 4,000 t are gone | 0.13 m, for good | 0.9 mm |

* It starts at 2 mm and stops at 0.5 mm. It waits while frames are longer than 4 s of game time, above some 240x.
* **With a load on one side** the game has a floor of its own: `PhysicsBubble.SolveEulerPoinsotAsymmetric` takes a wobble under 1.2 x 10^-3 rad, 0.42 m at the ends, for none, and turns the drum steadily about an axis beside its own. One sled out on
  a spoke is enough for that. A tilt a quarter turn off then changes nothing, and the damping stuck at 0.419 m. So a tilt just above that limit is set up to one side, the axis goes round it on an arc through the drum's own, and the weights go back as it gets there. That
  hits within 2 cm, or 6 cm at 7.5 rpm, and only starts above 2 cm. Above some 40x at 2 rpm it waits.
* **An attitude rounded to floats made a wobble by itself.** After a step with contacts the drum's quaternion comes back from the contact solver a ten-millionth off length 1. On rails the game turns the rates into space and back with it at every step, which
  tilts them by as much each time, always the same way: a parked probe was enough for 3 to 5 cm after some seconds. `ParkPatches.MakeUnit` gives it length 1 again; what is left is 0.1 mm.

**Longer than wide.** At 700 m the drum turns about the axis of its *least* moment of inertia (49,454 against 68,038 m^2). A rigid body does that steadily, and the
game's drum is one: over 100 orbits its spin and axis stay as before (`spin-on-rails`). A real one, with water and air in it, would slowly tumble over, which is one
reason why O'Neill coupled two of them.

# Changing the spin

`SpinControl` sets the drum's turning rate, at once or evenly over some simulated seconds. The floor pulls by the new rate straight away
(`spin-change`):

* Parked things go along: from 2 to 1 rpm at once they moved by 0.004 mm, over 10 s by 0.002 mm.
* Loose things feel the floor pull: awake through 20 s from 1 to 2 rpm a probe moved 3.5 mm and a kitten 4.1 mm, upright.
* The probe felt 0.248 g at 1 rpm (0.250 by the formula) and 1.003 g at 2 rpm (1.000).
* Setting the spin sets the rate about the drum's own axis, so it also ends a [wobble](#wobble) at once.
* The most is 7.5 rpm (`maxRpm`), 14 g at the floor, at any height: 50 rpm asked for gave 7.5. A drum launched at that goes high enough by itself (`spin-fast`).

**Why no more than 7.5.** Two bodies that press into each other are pushed apart by 1.5 m/s at most (`NarrowPhaseCallbacks`, `MaximumRecoveryVelocity`). The floor
turns away from a body's straight line by `a dt^2 / 2` in a step of 1/60 s, and above some 8 rpm that is more than the push makes good: at 9 rpm things
lay 11 cm deep when they parked, at 12 rpm they went on sinking, and at 20 rpm they were through the floor in 2 s. At 7.5 rpm a probe, a kitten and two balls
lay 3.5 cm deep and stayed there. Balls thrown along the floor with the spin at 5, 10, 15 and 20 m/s, which presses harder, went no deeper than 18 cm for a moment, by their boxes, and came to rest.

**Kittens** walk and run upright enough up to 5 rpm, 6 g. At 6 rpm they fell over and got up again, at 7 and 7.5 they stayed down. So the window recommends 5 rpm
(`DrumDims.WalkingRpm`), or less where the orbit asks for less.

# Balls

Eight balls, of 3.3 kg to 2,183 kg, lie on the floor (`balls`). The game has no rolling resistance between two vehicles, and the floor is
made of flat plates whose edges lie further out than their middles, so a ball would roll to and fro for ever. The mod adds a
rolling friction of 0.05, about that of grass, for its own balls on the drum's floor and for nothing else (`Rolling.DefaultCoefficient`; it must be
over 0.0218 for a ball to rest anywhere on a plate). All eight then lie still and are parked within 5 s, having moved at most 5 cm.

A wooden ball pushed at a foam one of its size moved it 0.45 to 0.6 m, and both parked again. An aluminium ball of 305 kg rolled against a kitten
stopped there; the kitten moved 2 cm.

# Pop up

A body pushed towards the axis flies in a straight line while the drum turns under it. Seen from the floor it curves, and it comes down
ahead of where it left, with the spin. `PopUpMath` gives the push for a height, and the time and place of the landing; mass is
not in it. Flown against that (`pop-up`):

| Flight | Height off by | Landing place off by | Time off by |
|---|---|---|---|
| All eight balls to 20 m | 0.7 mm | 7 mm | 1.2 ms |
| Steel ball to 100 m | 1.6 mm | 55 mm | 0.6 ms |
| Wooden ball to 20 m, 5 m/s with the spin and 3 m/s along the drum | 0.3 mm | 4 mm | 0.2 ms |
| Kitten to 20 m | 0.3 mm | 1.2 mm | 0.02 ms |

The eight balls reached heights within 0.4 mm of each other and landed within 48 mm.

**What a landing breaks.** The floor stops a body within a step or two, and the game breaks a craft at 50 g (less for a big one) and
kills a kitten at 125 g, whatever the part is made of. A straight push comes down as fast as it went up. The same fall can go either way,
probably by whether it ends in one step or is spread over two. At 2 rpm (`pop-up-limits`, `rover-pop`, 30 falls each of probe, capsule and kitten on
6067, three or four at each height, and 45 each on 6121, 15 at each of three heights):

| Body | Always lived to | Sometimes broke from | Always broke from |
|---|---|---|---|
| Scout | 1 m, 4.4 m/s | 3 m, 7.7 m/s (one height tried) | |
| Surveyor, Moon Buggy | 3 m, 7.7 m/s | not tried higher | |
| Crew ship, one fall at each height | 4 m, 8.9 m/s | 5 m, 9.8 m/s: loses small parts | 30 m: in pieces |
| Probe core | 3 m, 7.8 m/s | 4 m, 9 m/s (1 of 24); 5 m, 10 m/s (6 of 33) | 12 m, 16 m/s |
| Capsule | 6 m, 11 m/s | 7 m, 12 m/s | 15 m, 18 m/s |
| Kitten | 10 m, 14.4 m/s | 15 m, 18 m/s (3 of 29); 20 m, 21.3 m/s (2 of 41); 25 of 25 lived at 18 m and 18 of 18 at 22 m | not found: 3 of 3 lived at 35 m, 1 of 3 at 40 m |
| The mod's balls | 40 m, 32.6 m/s | never: `BallStrength` keeps what the game counts at 20 g | |

The window warns above 7 m/s for craft and 14.4 m/s for kittens (`LandingRisk`), so at a slower spin only from higher up.
The game's code for this is the same on 6067 and 6121. A stop in one full step of 1/60 s gives 50 g from 8.2 m/s and 125 g from 20.4 m/s. That is no
lower limit: the last step of a frame can be shorter, which gives more g, and probably that killed the kittens at 18 m/s.

# Limits

* A loose body near a wall, or touching something, is solved in steps of 1/60 s. Warp is then what the PC can do.
* The pair scan sees only the mod's drum as hollow, and only as rectangles turned round the axis. The gaps between the spokes count
  as solid for the length of a step, not for contacts.
* A bubble holds one drum. Two drums close to each other are not handled.
* Past 24 vehicles in one drum the spawner refuses; the game stops breaking parts off at 30.
* No air and no wind: a real drum's air would push flying things along with it.
