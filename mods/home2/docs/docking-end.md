---
type: Design Document
title: The docking ends
description: How ships are moved between the hub and the spokes on sleds and a turntable, how the elevators carry what stands in them by contact, and how they stand on the outside of the drum.
tags: [docking, elevators, kittens, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-25T04:00:00Z }
status: stable
---

Ships come and go at both ends, A at -X and B at +X, and both have the same hub, sleds, turntable and elevators. A ship docks to the port on a sled in the middle of the hub, the sled takes it to a parking place on a spoke, and an
empty sled takes its turn at the hub. Elevators on both sides of each spoke take kittens between the drum's floor and the hub. How a sled is part of the drum while it stands is in
[physics](physics.md#sleds); places, speeds and sizes are `sleds` and `elevators` in `assets/home2-dims.json`.

# Two ends, one set of numbers

End B is end A turned half round about the line of spoke 1 (`src/Math/DrumEnd.cs`); turned and not mirrored, so letters read right and bodies in the solver need no second shape. Everything about an end,
its turntable, ways, sleds, cabins and ladders, is worked out in the end's own frame, where it is end A. `DrumEnd.Turn` takes a place to the drum's frame and back, `DrumInfo.ToBody(end)` to the craft's.

* **Spokes and elevators count at their own end.** Spoke 1 is the same line at both; spokes 2 and 4 change places against the drum's angles. Never go from an angle in the drum to a spoke or a cabin without the end.
* **Names are in the parts.** Connectors and sub-parts of end B have the letter after their name (`HubB15`, `Sled1NearB`, `CabinB-0`). Each sled is a part of its own, `Home2_Prefab_Sled2B`, because its label is; so it keeps
  its name in a save. `ElevatorCabin.Slot` counts the cabins of both ends, `Index` those of one.
* **Labels**: a large A or B on the hull, "SLED 2B" on the sleds, "3B" on the cabins inside and outside ([art](art.md)).

# Sleds and turntable

Nine places: the hub, and two nodes on each spoke, a third and two thirds of the way from the axis to the floor (74.7 and 149.3 m). One track crosses the turntable and
lines up with two opposite spokes at a time, and no sled can pass another. An order names a sled and where it is to be:

* `src/Math/SledWay.cs` has the way: along its spoke, or in to the hub, round on the table and out again. The window offers every place that a sled can reach like that with
  nothing on the way: no other sled, nothing on the track, no other order for that place. Nothing makes room by itself. A sled that is partly on the turntable holds the table.
* `SledPath` is one run: 3 m/s along the spoke, 12 degrees a second for the table, with soft starts and stops. The table turns to the spoke
  before the sled sets off, with the sled on it if it comes from the hub.
* `SledControl` lets a sled go, moves it 35 cm over its place and joins it to the drum again. Orders wait in a queue; one run goes at a time, and the way is looked at
  again before each.
* While a sled runs, `SledControl.Watch` looks 4 m ahead of it every step, for sleds and for anything low over the deck. Then the sled brakes within 3 m and stands there, held
  but not locked, the orders are dropped, and the window says in red who is in the way. It can be sent on from there.
* **Stop** does the same for every sled on its way. One that is turning on the table stops as soon as it leaves it.
* Four sleds to an end at most, 1A to 4A and 1B to 4B. A new one gets the lowest free number of its end: 1 at the hub and 2 to 4 on the spokes of a launched drum.

`docks` and, at end B, `docks-b` have orders that are refused, a sled that goes round by the hub and one that stops before a kitten; `window-docks` does it with a pointer.

# A ship that starts docked

**Crew ship, docked to the hub** in the window's spawn list appears docked to the sled at the hub of the picked end (`Docking.DockAtHub`). It is put face to face with the port, turning with the drum, and joined by the
game's own `DockingPort.Dock`, so the port's own menu undocks it. When that sled has a ship already, or no sled stands there, nothing is made and a red warning flashes for three seconds and stays. Nothing else is looked at.
`dock-test-ship` has all of it.

# Elevators

Eight cabins at each end, two to a spoke, run 204 m between the drum's floor and the hub at 3 m/s, along the middle of the spoke's side walls. Elevators 1 and 2 are at spoke 1, 3 and 4 at spoke 2 and so on;
the number and the end's letter are painted on the cabin inside and outside. The side away from the spoke is open.

At the hub the cabins stop 7 m below its deck, so between the spokes the hub is **sunk** to there, and open at the rim. In each quarter a ramp leads up to the deck round the
turntable. Outside the cabins kittens stand on the sunk deck by their boots.
Beside each elevator a **ladder** on the spoke's side leads from the sunk deck out to the spoke's outer face, just beyond the beam that holds the cabin's cables; it is part of the drum and does not move.

**Drum** and **Hub** send a cabin. **Hold** stops it on its way until it is pressed again, **Stop** for good (`ElevatorControl`; both brake like a sled).

**A cabin carries what is in it by contact alone** (`src/Game/CabinBodies.cs`). Colliders of a part do not move with its sub-parts, so each cabin has a body of its own in the game's contact
solver: kinematic, six plates exactly where the model has them (`CabinPlate`; floor, roof, the walls to the drum and to the end, the wall to the spoke, all 6 cm thick, and a sill), set anew before every step to
where the cabin is drawn, at the cabin's velocity. Nothing is attached, pulled or moved along; what is not held by friction or a wall slides or falls out.

* The body is there only while something loose is near the cabin, or it would keep the solver at work for ever.
* It touches only what is loose. The solver would also let it push the drum, the sleds held by it and what is parked, so a prefix on `NarrowPhase.HandleOverlap` leaves those pairs out. The drum therefore does not
  feel what its cabins carry.
* What is parked in a cabin, or in its way, wakes when it sets off (`ParkReason.Elevator`), and parks again when it stands. The legs of a kitten get the cabin's floor as their ground (`ElevatorControl.TryStandIn`),
  so it stands and walks in there; the boots do nothing inside.
* The floor is flat, and gravity in the drum points away from the axis: at the floor it leans 2 degrees to the open side, at the hub 22, where there is little of it. On the way the spin pushes sideways as well,
  by the speed of the cabin times twice the spin, whatever the radius. At 2 rpm a kitten stays where it stands by friction, balls roll out. At 1 rpm and below it may slide near the hub: walls and grab handles are for that.
* At rest the floor is 7 cm over the drum's, as low as the flat facets under it let it be, and 2 cm from the hub's deck. An upright edge of 7 cm stops a walking kitten (tried), so a **sill** slopes down from
  the open side, 33 cm long, to 2.5 cm over the drum's floor.

**Ladders** are for holding on: three on the wall to the spoke, sub-parts with `Grabs` like the ladders of the game's own crafts, used with the game's own keys. The game looks up where a rung is anew every
frame, so a kitten that holds on goes along. One thing is added: a kitten at rest on a ladder is frozen by the game to a place on the craft (`LadderParkOffsetHostBody`), and `ElevatorControl.Carry` moves that
place with the cabin, on the bubble's thread.

`elevator`: a kitten walks against the walls, out over the lip and in again, rides up standing free with a probe in the next cabin, is held and stopped on the way, and walks out at the hub. `elevator-b` is the same at end B.

# On the outside

There is no gravity along the axis, and the deck turns under what stands on it. On both ends' outside **magnetic boots** pull a kitten that is within 3 m to the deck with
5 m/s^2 and hold it against the spin (`KittenPatches`, `FloorStand.IsOverDeck`). They pull at right angles to the face, on the ramps too. To the game it then stands on ground whose up is away from the
drum: it walks, stops and parks as on the floor (`deck`). The jetpack beats the boots, and a kitten that jumps with its jetpack on leaves. The camera's part in it is in
[physics](physics.md#the-camera-and-the-floor).
