---
type: Design Note
title: The hollow pod colliders
description: Why the pod needs its own collider set, how gen_colliders.py fits convex pieces to the padded walls and the aft wall by ray casting the stock interior, the kitten head and body hulls, bulkheads, floor and props, the pod frame, and what check_assets.py checks.
tags: [colliders, physics, floaty-mcfloatface, xml, convex-hull]
resource: ../tools/gen_colliders.py
generated: { by: claude-code/opus-5.5, at: 2026-12-10T17:10:00Z }
status: stable
---

# Why

Every KSA collider shape (box, cylinder, sphere, capsule, convex hull) is convex. The stock pod has one convex hull,
which fills the cabin: a tin spawned inside it would be pushed straight out. The Floaty pod replaces `Collider1`
with 183 shapes that leave the cabin hollow and follow what you see inside it: the padded wall covers, the aft wall,
the seats, panels and the two seated kittens.

The first set (until 2026-12-10) was a ring of flat boxes inscribed in the outer hull's cone. Measured against the
interior mesh, the padded side covers stand 10 to 30 cm inside that ring, so plushies sank into them; on the window
side the ring was inside the bulging cabin and stuck into open air. The seated kitten was a 34 cm capsule round a
kitten whose head is 68 cm wide.

# Frame

Assembly frame of the pod part: +X towards the nose, -X the heat shield, -Z the side with the windows (the ceiling
from a seated kitten), +Z the floor. The stock hull is close to a cone from radius 1.257 m at x = -0.996 to 0.500 m
at x = 1.036 (`capsule_geometry.r_out`, `CabinLayout.HullX0..HullR1`).

# Shapes

| Shapes | Count | What |
| --- | --- | --- |
| `Wall000..` | 125 | Convex hulls over the cabin wall from x = -0.90 to 0.30 (aft wall to instrument panel bulkhead), all round the axis: the padded covers, window frames and glass. |
| `Aft000..` | 27 | Convex hulls over the aft wall (the heat-shield end), behind the seats. |
| `KittenAHead`, `KittenABody`, `KittenBHead`, `KittenBBody` | 4 | Each seated kitten as two hulls (16-point rounded slabs every 5 cm) measured from the stock kitten model in its seated pose, plus 1.5 cm. Colliders cannot change while the game runs, so the kittens are assumed always seated. |
| `HeatShield`, `PanelBulkhead`, `NosePlug` | 3 | Cylinders: the aft end, the wall behind the instrument panel, and a solid plug that closes the docking tunnel. |
| `Floor1..3` | 3 | Plates at the floor grates. |
| prop boxes | 21 | Seats, headrests, the centre console, instrument panels A to F, sticks, throttles, levers and the utility bag: each the prop mesh's own bounding box (from `CoreIVAPropA_MeshAtlas.glb`), placed and turned as the stock interior places it, at least 4 cm thick so a fast tin does not pass through. |

## How the wall pieces are made

`tools/cabin_surface.py` (standard library) loads the stock interior shell, window glass and hatches from
`CoreIVASpaceA_MeshAtlas.glb` (a KSA installation, read only) and casts rays against them:

1. **Sample.** Side wall: from points on the pod's axis every 2.5 cm, rays outwards every 2.5 degrees; the first hit
   is the surface. Aft wall: rays along -X from x = -0.60 on a polar grid of the cabin's cross-section. Points under
   the floor grates count as hidden.
2. **Cover.** A greedy cover of the sample grid by overlapping rectangles: each grows while the piece would hover
   at most 8 cm (aft: 20 cm) over any sample and at most 4 cm (10 cm) over 90% of them. The hover is how far the
   midpoint of two samples stands proud of the surface between them, which is what a convex piece spanning a
   dip in the padding does. Pieces are at most 1.2 m by 60 degrees (aft: 24 rings by 120 degrees).
3. **Wedge.** Each rectangle becomes a convex hull of its surface samples plus back points at least 4 cm behind
   them (and 1 cm inside the outer hull), written as a mesh `_ColMesh_FloatyMcFloatface_Cabin_<key>` into
   `assets/Meshes/FloatyCabin_Collision.glb`, loaded host-only (`HostOnly="true"`: the game reads the points, never
   draws it). A `ConvexHull` collider takes only the mesh's points.
   Two KSA 2026.12.7.6067 changes touch these meshes and leave them working: render atlases now drop meshes whose
   names start `_Col`, but only when the atlas is not host-only (`MeshAtlasFileReference.GetMeshId`), so keep the
   collision atlases `HostOnly="true"`; and every mesh collider's mesh is now also uploaded to the shared GPU mesh
   buffers for the game's vessel voxelization (`ColliderModule` calls `MeshReference.AddToInterleavedBuffers`),
   which needs an index buffer, as the generated hulls have (32-bit; missing normals and UVs are filled in).

So the pieces sit on the covers' bumps and bridge the dips: a plushie can rest up to 8 cm proud of a seam or a window
well (20 cm on the aft wall, behind the seats), but nothing sinks in. That is on purpose: the owner preferred fewer
pieces that stop things a little early over a tight fit (the first ray-cast set, at 4 cm, needed 369 pieces). The worst corner is 3.3 cm outside the stock hull.

The vehicle's colliders are one Bepu `Compound`, which tests its children one by one, so 183 pieces cost a little
per contact, not per frame.

## The kittens

Measured in Blender from `Characters/Kitten/KSA_Cat.gltf` posed by frame 0 of
`ANI_CHA_KSA_Kitten_Seated_Idle.glb` (on the `DeformationSystem` armature), per 5 cm slab: half width, back and
front. Placed from the interior's `IVASeat` rows (`CoreIVASpaceAGameData.xml`: position, forward and up axes), the
model origin 0.63 m below the seat position along its up axis (`KittenLocomotionTuning.SeatedOffset`). The tables are
`KITTEN_HEAD` and `KITTEN_BODY` in `gen_colliders.py`. Legs and arms are not covered.

`tools/gen_colliders.py` reads the interior layout and seats from the ksa-game-assemblies Content snapshot and the
interior, prop and window-glass meshes from a KSA installation (read only), rewrites the block between the
BEGIN/END markers and writes the collision GLB. It takes about a minute. Re-run it after a KSA upgrade that moves
or reshapes the interior, its seats or the kitten model, or changes the seated offset (a constant in the script).

# The spawn point

The bigger kittens fill most of the cabin behind them: the open air is a thin slab between the instrument panel and
the kittens, widest at x = 0. `CabinLayout.SpawnPoint` is its window end, 18 cm (half a tin and a margin) clear of
every piece ([overview](overview.md)); the generator prints its clearance.

# Checks

`tools/check_assets.py` (CI, no game files): the host-only cabin collision atlas is declared and holds every hull's
mesh, every shape's corners within 5 cm of the stock hull, unique keys, at least 40 shapes, the wall and aft pieces
and the four kitten hulls, the spawn point more than half a tin's length (0.15 m) from every shape, the tins' mass
and colliders. In the game, **View > Debug > Show Physics Debug** with **Draw Colliders** shows the set as a green
wireframe from outside the pod (it is not drawn in the IVA view); the `sardines` scenario takes that picture from the
side and from the heat-shield end.
