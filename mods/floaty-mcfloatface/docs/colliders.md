---
type: Design Note
title: The hollow pod colliders
description: Why the pod needs its own collider set, the shapes gen_colliders.py writes (hull ring, bulkheads, floor, props), the pod frame, and what check_assets.py checks.
tags: [colliders, physics, floaty-mcfloatface, xml]
resource: ../tools/gen_colliders.py
generated: { by: claude-code/opus-5.5, at: 2026-12-10T02:30:00Z }
status: stable
---

# Why

Every KSA collider shape (box, cylinder, sphere, capsule, convex hull) is convex. The stock pod has one convex hull,
which fills the cabin: a tin spawned inside it would be pushed straight out. The Floaty pod replaces `Collider1`
with 63 shapes that leave the cabin hollow and give the tins the seats and panels to bounce off. They are crude on
purpose: flat boxes, no curved panels.

# Frame

Assembly frame of the pod part: +X towards the nose, -X the heat shield, -Z the side with the windows (the ceiling
from a seated kitten), +Z the floor. The stock hull is close to a cone from radius 1.257 m at x = -0.996 to 0.500 m
at x = 1.036 (`capsule_geometry.r_out`, `CabinLayout.HullX0..HullR1`).

# Shapes

| Shapes | Count | What |
| --- | --- | --- |
| `Hull1_*`, `Hull2_*` | 24 | Two bands of 12 flat boxes, 0.13 m thick, slanted to the cone and inscribed in it: the outside of the pod and the cabin wall at once. Each is 2% wider than its facet so neighbours overlap. |
| `Hull3_*` | 12 | The nose band, 0.10 m thick. |
| `HeatShield`, `PanelBulkhead`, `NosePlug` | 3 | Cylinders: the aft wall, the wall behind the instrument panel, and a solid plug that closes the docking tunnel. |
| `Floor1..3` | 3 | Plates at the floor grates. |
| prop boxes | 21 | Seats, headrests, the centre console, instrument panels A to F, sticks, throttles, levers and the utility bag: each the prop mesh's own bounding box (from `CoreIVAPropA_MeshAtlas.glb`), placed and turned as the stock interior places it, at least 4 cm thick so a fast tin does not pass through. |

`tools/gen_colliders.py` reads the interior layout from the ksa-game-assemblies Content snapshot and the prop mesh
from a KSA installation (read only), and rewrites the block between the BEGIN/END markers. Re-run it after a KSA
upgrade that moves the interior.

# Checks

`tools/check_assets.py` (CI, no game files): every shape's corners within 5 cm of the stock hull, unique keys, at
least 40 shapes, every spawn point more than half a tin's length (0.15 m) from every shape, the tins' mass and
colliders. In the game, **View > Debug > Show Physics Debug** with **Draw Colliders** shows the set as a green
wireframe; the `sardines` scenario takes that picture from the side and from the heat-shield end.
