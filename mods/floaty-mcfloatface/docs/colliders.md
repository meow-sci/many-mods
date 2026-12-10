---
type: Design Note
title: The hollow pod colliders
description: Why the pod needs its own collider set, the shapes gen_colliders.py writes (hull ring, bulkheads, floor, window slabs, props, seated kittens), the pod frame, and what check_assets.py checks.
tags: [colliders, physics, floaty-mcfloatface, xml]
resource: ../tools/gen_colliders.py
generated: { by: claude-code/opus-5.5, at: 2026-12-10T02:30:00Z }
status: stable
---

# Why

Every KSA collider shape (box, cylinder, sphere, capsule, convex hull) is convex. The stock pod has one convex hull,
which fills the cabin: a tin spawned inside it would be pushed straight out. The Floaty pod replaces `Collider1`
with 67 shapes that leave the cabin hollow and give what floats there the seats, panels and kittens to bounce off. They are crude on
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
| `WindowA`, `WindowB` | 2 | A 4 cm slab behind each window pane, its cabin face on the glass. The panes sit in wells up to 25 cm below the hull's cone, in front of the instrument-panel bulkhead, where neither the hull ring nor the bulkhead reaches: before these slabs a third of the glass had nothing behind it and tins poked up to 9 cm through it. Each slab is fitted to the stock glass mesh (`CoreIVASpaceA_Subpart_MediumCapsuleAWindowGlass`): its plane by least squares, its extent the glass's plus 1 cm. |
| `KittenA`, `KittenB` | 2 | A capsule (radius 17 cm, 85 cm end to end) where each seated kitten sits. Colliders cannot change while the game runs, so the kittens are assumed always seated. Placed from the interior's `IVASeat` rows (`CoreIVASpaceAGameData.xml`: position, forward and up axes) and the game's seated pose: the model origin 0.63 m below the seat position along its up axis (`KittenLocomotionTuning.SeatedOffset`), the eyes 0.755 m above that (`CrewPortraitPanel`); the capsule runs from 0.10 to 0.95 m above the origin, 3 cm behind the seat position. Legs and arms are not covered. |
| prop boxes | 21 | Seats, headrests, the centre console, instrument panels A to F, sticks, throttles, levers and the utility bag: each the prop mesh's own bounding box (from `CoreIVAPropA_MeshAtlas.glb`), placed and turned as the stock interior places it, at least 4 cm thick so a fast tin does not pass through. |

`tools/gen_colliders.py` reads the interior layout and seats from the ksa-game-assemblies Content snapshot and the
prop and window-glass meshes from a KSA installation (read only), and rewrites the block between the BEGIN/END
markers. Re-run it after a KSA upgrade that moves the interior, its seats or its windows, or changes the seated
offset in `KittenLocomotionTuning` (a constant in the script).

# Checks

`tools/check_assets.py` (CI, no game files): every shape's corners within 5 cm of the stock hull, unique keys, at
least 40 shapes, both kitten capsules and window slabs (the slabs' outer corners come closest to the hull limit, at
4.9 cm), every spawn point more than half a tin's length (0.15 m) from every shape, the tins' mass and
colliders. In the game, **View > Debug > Show Physics Debug** with **Draw Colliders** shows the set as a green
wireframe; the `sardines` scenario takes that picture from the side and from the heat-shield end.
