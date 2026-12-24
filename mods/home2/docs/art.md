---
type: Art Guide
title: The model and its textures
description: The one dimensions file, what is generated from it, the rules the shape keeps, and how to rebuild and check the art.
tags: [art, blender, textures, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

# One file of dimensions

`assets/home2-dims.json` holds every size, the mass and the inertia. Nothing else states them.

| Made by | From it |
|---|---|
| `tools/gen_drum.py write` (plain Python) | In `assets/Home2.xml` the colliders, the mass, the lights and the counterweights; the design file `tests/game/vehicles/home2-drum/vehicle.xml` with both docking ports |
| `tools/blender_drum.py` | `art/home2.blend`, `assets/Meshes/Home2.glb`, and `Home2_Collision.glb` with the hull the game only reads for contacts |
| `src/Math/DrumDims.cs` | The code's own view: rectangles in (axis, radius), turned round the axis |

`tools/gen_drum.py check` asserts the geometry, and that the committed files are what `write` would make. CI runs it.

# Axes

+X is the spin axis, the origin the middle of the cylinder and, with the counterweights at rest and both ports on, its centre of mass. The open end is at X +350, spokes and hub are at
X -350 to -338. Angles are about +X from +Y towards +Z. In Blender +Z is the spin axis.

# The shape

* The floor is 144 flat facets, in the mesh and in the colliders alike; 224 m is the distance to the middle of a facet. Kittens
  stand on what they see.
* Three strips of land and three of window, 60 degrees each, as O'Neill drew them in 1974.
* A lip 3 m high at the open end, to stop what slides.
* Six square trusses 10 m wide and a round hub of 25 m radius, with a stock docking port in the middle of both faces.
* The [counterweights](physics.md#counterweights) run in square columns 8 m wide with flared feet at both ends, and along the wall in tubes whose roof is 1 m above
  the floor with ramps of 1 in 7.5 on both sides, so that kittens and rovers get over them.
* Windows in columns and tubes are framed openings with nothing in them: the game's glass is always three quarters dark. The colliders behind them are
  solid. The game's glow maps have one channel, white, so the lamps' amber is paint with a weak glow over it. A glowing belt round each weight and a lamp that slides with it on a dark ticked track show where it is.
* Weights and lamps are sub-parts of their own (`Weight-<rod>`, `Lamp-<rod>`), because a sub-part can be moved in flight.
* 226 colliders: 144 floor boxes, 48 for the lip, 6 for the spokes, 27 for columns, feet and tubes, 1 cylinder for the hub. The feet are convex hulls, the rest primitives.
* Relief is cut *into* the solid, never put on top, so nothing that can be seen lacks a collider, and the mesh
  stays inside the rectangles that the code measures distance to.
* The game draws one material per mesh, so the shell is two meshes: outside hull and inside floor.
* `RayTracing` is on, so the drum shades itself.

# Textures

Three tiling sheets of 2048 px (hull, floor, structure), painted by `art/textures.py` in metres, with diffuse, normal and
occlusion-roughness-metal maps; floor and structure also have lights. `art/sheets.py` is the layout that painter and model share.
Paint is worn, never clean.

# The balls

`tools/blender_balls.py` paints one atlas and builds the meshes (`assets/Meshes/Home2Balls.glb`, `art/home2-balls.blend`). The spheres have
exactly the collider's radius from `assets/Home2Balls.xml`. Stripes from pole to pole show how a ball rolls.

# Rebuild

```sh
python3 mods/home2/tools/gen_drum.py write
mods/home2/art/build.sh                   # textures, model, check, pictures; BLENDER names the executable
mods/home2/art/build.sh check             # the exported GLB against the dimensions file only
blender --background --factory-startup --python-exit-code 1 --python mods/home2/tools/blender_balls.py
```

Review pictures go to `art/out/`, which git ignores. They judge form and paint; the light is not the game's. The last look is in the
game: the pictures in `docs/media/` were taken there. General rules for part art: [part modeling](../../../docs/part-modeling.md).
