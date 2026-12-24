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

Nine places: the hub, and two on each spoke, 60 and 110 m from the axis. One track crosses the turntable and lines up with two opposite spokes at a time, and no
sled can pass another. So an order names only a sled and where it is to be, and the rest is worked out:

* `src/Math/SledPlanner.cs` finds the cheapest order of runs by Dijkstra over who stands where. A sled that is in the way is moved too, at 1.5 times the cost, so
  others stay where they are when there is a choice. With no way at all, as with every place taken, the order is refused with an error.
* `SledPath` is one run: 3 m/s along the spoke, 12 degrees a second for the table, with soft starts and stops. The table turns to the spoke
  before the sled sets off, with the sled on it if it comes from the hub.
* `SledControl` lets a sled go, moves it 35 cm over its place and joins it to the drum again. Orders wait in a queue; one run goes at a time.
* **Stop** forgets what is still to be done. A sled on its way goes on to its next place.
* A launched drum has a sled at the hub and one at the inner place of three spokes.

`docks` changes the sled at the hub for another one with everything worked out by itself, `window-docks` does it with a pointer in the plan.

# Elevators

Eight cabins, two to a spoke, run 207 m between the drum's floor and the hub at 3 m/s. A cabin is a picture without colliders, because the colliders of a part do not move
with its sub-parts. It has two floors at a right angle: at the bottom kittens stand on the drum's floor with the spin's gravity, at the hub on the deck.

**Ladders carry the riders.** Each cabin has three on its wall to the spoke, sub-parts with `Grabs` like the ladders of the game's own crafts. The game looks up where a
rung is anew every frame, so a kitten that holds on goes along with the cabin. When a cabin sets off, whoever stands in it takes hold of the nearest free ladder
(`KittenEva.RequestLadderAttach`), and it waits 1.5 s for that. A kitten can also take hold and let go with the game's own keys.

One thing is added. A kitten at rest on a ladder is frozen by the game to a place on the craft (`LadderParkOffsetHostBody`); `ElevatorControl.Carry`
moves that place with the cabin, on the bubble's thread. A rider went up to 18 m from the axis and down again at 10x (`elevator`).

# On the outside

There is no gravity along the axis, and the deck turns under what stands on it. On both ends' outside **magnetic boots** pull a kitten that is within 3 m to the deck with
5 m/s^2 and hold it against the spin (`KittenPatches`, `FloorStand.IsOverDeck`). To the game it then stands on ground whose up is away from the drum: it walks, stops and
parks as on the floor (`deck`). The jetpack beats the boots, and a kitten that jumps with its jetpack on leaves.
