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
| `tools/gen_drum.py write` (plain Python) | In `assets/Home2.xml` the colliders, the mass and the lights; the design file `tests/game/vehicles/home2-drum/vehicle.xml` with both docking ports |
| `tools/blender_drum.py` | `art/home2.blend` and `assets/Meshes/Home2.glb` |
| `src/Math/DrumDims.cs` | The code's own view: four rectangles in (axis, radius), turned round the axis |

`tools/gen_drum.py check` asserts the geometry, and that the committed files are what `write` would make. CI runs it.

# Axes

+X is the spin axis, the origin the middle of the cylinder and its centre of mass. The open end is at X +140, spokes and hub are at
X -140 to -128. Angles are about +X from +Y towards +Z. In Blender +Z is the spin axis.

# The shape

* The floor is 144 flat facets, in the mesh and in the colliders alike; 224 m is the distance to the middle of a facet. Kittens
  stand on what they see.
* Three strips of land and three of window, 60 degrees each, as O'Neill drew them in 1974.
* A lip 3 m high at the open end, to stop what slides.
* Six square trusses 10 m wide and a round hub of 25 m radius, with a stock docking port in the middle of both faces.
* 199 colliders, all primitives: 144 floor boxes, 48 for the lip, 6 for the spokes, 1 cylinder for the hub.
* Relief is cut *into* the solid, never put on top, so nothing that can be seen lacks a collider, and the mesh
  stays inside the four rectangles that the code measures distance to.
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
