---
type: Validation Guide
title: Testing Floaty McFloatface in the game
description: The test vehicle, the floaty.* bridge commands and what the sardines scenario checks.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-10T02:30:00Z }
status: stable
---

# Harness layer

`ksa-agent.json` deploys the mod and the test vehicles in `tests/game/vehicles/`. `floaty-pod-1` is a Floaty pod
with the Floaty interior and nothing else (a copy of the stock simple capsule with its root and internal swapped and
the window subparts dropped).

# Bridge commands

| Command | Params | Result |
| --- | --- | --- |
| `floaty.state` | | `partsLoaded` per part id, the view switches, the spawner (`status`, `statusIsError`, `pending`, `spawnedTotal`, `wakeCount`), `windowVisible`, `windowTarget`, `pods` (id, situation, onRails, controlled, tins), `sardines` (id, part, situation, onRails, isDebris, mass, pod, positionPod, insideHull, relativeSpeed) and the totals `looseTins`, `tinsInsideHull`, `maxRelativeSpeed`. |
| `floaty.spawn` | `vehicle`, `count` | Releases tins (default one batch of 4) into the vessel, or the window's target. |
| `floaty.clear` | `vehicle` | Destroys the tins near that vessel, or all tins. |
| `floaty.view` | `floaty`, `every`, `keepAwake`, `window` | Sets the switches and the window's visibility. |

Collider wireframes: `reflect.set KSA.Program.ShowPhysicsDebug true` and `KSA.Program.DrawColliders true`, then a
`shot` with `ui` (the wireframe is drawn only while the interface is visible).

# The sardines scenario

`tests/game/scenarios/sardines.json`, about 50 s: spawns `floaty-pod-1` as "Floaty" in a 300 km orbit at local
noon; checks all four parts loaded; releases four tins and checks each is debris of 0.06 kg, inside the hull, slower
than 0.5 m/s relative to the pod; waits 25 s and checks all four are still inside, then 10 s more with Keep Tins
Awake; pictures through the window (Chase camera, azimuth 180, elevation -50, 0.55 radii), the collider wireframe
from the side and the end, the cabin hidden and shown, and the window; clears and checks no tin is left.

First run (2026-12-09, KSA 2026.11.25.5949): all expectations passed; after 25 s the fastest tin moved at 0.025
m/s relative to the pod and every tin was inside. In longer manual runs tins changed direction against the
colliders and slowed from 0.15 m/s to about 0.01 m/s over 25 s.
