---
type: Design Document
title: Spin gravity, parking and time warp
description: What the game does with a turning drum, why anything inside it held time warp to a few hundred times, how parking generalises the game's ladder parking, and the limits.
tags: [physics, time-warp, kittens, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

Game build 2026.12.7.6067. File names are in `ksa-game-assemblies/current/decomp/KSA/`. Numbers were measured in the game on
2026-12-24 (UTC) with the harness's `low` profile at 60 frames a second, by the scenario named beside them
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
   can fly before they meet. It knows vehicles as spheres. The drum's sphere is 352 m in radius, so anything inside the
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

Twelve bodies, three of them kittens, two of them touching: all parked within 5 s, 1,000x reached 996x, and a week and a century a second
were full too, at 0.6 to 0.7 ms a frame. After all of it none had moved by more than 0.006 mm on the floor (`many-parked`).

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

A body on the floor moves up to 47 m/s faster or slower than the drum. The orbit the game computes for it therefore dips on
the far side by up to `4 a (omega r) / v`. If that dipped into air the game would leave rails for it. So a drum is never launched lower than the
atmosphere plus that dip plus 50 km, and its spin is limited by its height (`Inertia.MinSafeAltitude`, `MaxRimSpeed`).

# Walking

To the game a kitten has ground only on terrain, up is away from the planet, and standing still is relative to the planet's
surface. Near the drum's floor `KittenPatches` says instead: the floor is ground, up is towards the axis, still is
moving with the floor. The game's own walking does the rest. Two of its strengths are raised, because two vehicles rub at 0.95
where terrain gives a kitten 0.4. A kitten walked 10.4 m at 1.8 m/s, upright to 0.98, stopped and parked again (`walk`).
`CameraPatch` turns the camera's Surface frame with the drum, or "ahead" would go round twice a minute.

# Saves

Nothing extra is saved: a parked body is an ordinary vehicle that moves with the wall, and parks again after loading. The game rounds turning
rates in a save to 0.0001 rad/s; the mod puts a drum's rate back to the whole hundredth of an rpm it was
(`SpinControl.RestoreSaved`).

# Open: results to fill in

> **Gap, to be filled in by whoever finishes the tests.** The code is in and the scenarios exist; their results are not stated here yet.
>
> * **Docking at the hub**, outside and inside, turning with the drum and not (`dock-outside`, `dock-inside`, `docked-thrusters`).
> * **Flying in** through the open end, and the warp reached while coasting inside (`fly-in`).
> * **Changing the spin** with things parked and with things loose, at once and over a while (`spin-change`).
> * **Balls**: that weight makes no difference to how they fall and roll, and what rolling resistance was added (`balls`).
> * **Pop up**: predicted against flown height, time and landing place (`pop-up`).

# Limits

* A loose body near a wall, or touching something, is solved in steps of 1/60 s. Warp is then what the PC can do.
* The pair scan sees only the mod's drum as hollow, and only as four rectangles turned round the axis. The gaps between the spokes count
  as solid for the length of a step, not for contacts.
* A bubble holds one drum. Two drums close to each other are not handled.
* Past 24 vehicles in one drum the spawner refuses; the game stops breaking parts off at 30.
* No air and no wind: a real drum's air would push flying things along with it.
