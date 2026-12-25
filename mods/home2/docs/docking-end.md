---
type: Design Document
title: The docking end
description: How ships are moved between the hub and the spokes on sleds and a turntable, how kittens ride the elevators on the game's own ladders, and how they stand on the outside of the drum.
tags: [docking, elevators, kittens, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T21:30:00Z }
status: stable
---

End A, at -X, is where ships come and go. A ship docks to the port on a sled in the middle of the hub, the sled takes it to a parking place on a spoke, and an
empty sled takes its turn at the hub. Elevators on both sides of each spoke take kittens between the drum's floor and the hub. How a sled is part of the drum while it stands is in
[physics](physics.md#sleds); places, speeds and sizes are `sleds` and `elevators` in `assets/home2-dims.json`.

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
* Each sled has a number, the lowest free one when it is made or loaded: 1 at the hub and 2 to 4 on the spokes of a launched drum. Numbers are not saved.

`docks` has orders that are refused, a sled that goes round by the hub and one that stops before a kitten; `window-docks` does it with a pointer.

# Elevators

Eight cabins, two to a spoke, run 204 m between the drum's floor and the hub at 3 m/s, along the middle of the spoke's side walls. Elevators 1 and 2 are at spoke 1, 3 and 4 at spoke 2 and so on;
the number is painted on the cabin inside and outside. A cabin is a picture without colliders, because the colliders of a part do not move
with its sub-parts: its walls look solid and are not. The side away from the spoke is open.

At the hub the cabins stop 7 m below its deck, so between the spokes the hub is **sunk** to there, and open at the rim. In each quarter a ramp leads up to the deck round the
turntable. At the bottom kittens stand on the drum's floor with the spin's gravity, at the hub on the sunk deck, by their boots.

**Drum** and **Hub** send a cabin. **Hold** stops it on its way until it is pressed again, **Stop** for good (`ElevatorControl`; both brake like a sled).

**Ladders carry the riders.** Each cabin has three on its wall to the spoke, sub-parts with `Grabs` like the ladders of the game's own crafts. The game looks up where a
rung is anew every frame, so a kitten that holds on goes along with the cabin. When a cabin sets off, whoever stands in it takes hold of the nearest free ladder
(`KittenEva.RequestLadderAttach`), and it waits 1.5 s for that. A kitten can also take hold and let go with the game's own keys.

One thing is added. A kitten at rest on a ladder is frozen by the game to a place on the craft (`LadderParkOffsetHostBody`); `ElevatorControl.Carry`
moves that place with the cabin, on the bubble's thread. A rider went up, was held and stopped on the way, and came down again at 10x (`elevator`).

# On the outside

There is no gravity along the axis, and the deck turns under what stands on it. On both ends' outside **magnetic boots** pull a kitten that is within 3 m to the deck with
5 m/s^2 and hold it against the spin (`KittenPatches`, `FloorStand.IsOverDeck`). They pull at right angles to the face, on the ramps too. To the game it then stands on ground whose up is away from the
drum: it walks, stops and parks as on the floor (`deck`). The jetpack beats the boots, and a kitten that jumps with its jetpack on leaves. The camera's part in it is in
[physics](physics.md#the-camera-and-the-floor).
