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
* Three strips of land and three of farmland, 60 degrees each, where O'Neill drew land and windows in 1974. The farmland is paint: the
  floor is one flat quad for every half facet and 10 m whatever is on it, and `art/check.py` holds its triangle count.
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
* The game draws one material per mesh, so the shell is three meshes: outside hull, and the floor inside as `Home2_Floor` (land and
  roads) and `Home2_Farm` (farmland).
* `RayTracing` is on, so the drum shades itself.

# Textures

Four tiling sheets of 2048 px (hull, floor, farm, structure), painted by `art/textures.py` in metres, with diffuse, normal and
occlusion-roughness-metal maps; the structure also has a glow map for the hub's small windows. Nothing painted on the floor glows.
`art/sheets.py` is the layout that painter and model share. Paint is worn, never clean. `art/textures.py -- Floor Farm` paints only
the sheets named.

# The floor

* **Roads** are light concrete in 5 m slabs: one along each border of a land strip, one down the middle of every strip, cross roads
  10 m wide every 50 m on the land and every 100 m through the farmland. The road band is half a road, so each road is two half
  facets, mirrored about its centre line and shifted so that the halves do not look mirrored.
* **Farmland** is five crops (`sheets.CROPS`) in fields of about 45 by 54 m, never the same crop in two fields that touch. Rows run
  along the drum and are the same after a flip across the band; each quad takes another piece of its crop's band, flipped or not, so
  that no stripe repeats. An irrigation channel in grass runs along the middle of each half strip, and across where no lane crosses.
* **Road lights** are painted unlit into the road band: a dark pane in a metal frame every 4 m on the centre line. Where they are is
  `roadLights` in the dimensions file, and the model takes the roads themselves from it: a road along the drum lies on each angle of
  a row along the axis, a cross road on each x of a row round it. Each span of a row round the drum has its own first angle, chosen so
  that no light is cut by a road junction or by the foot of a tube's ramp. `art/check.py` finds every painted light on the mesh and
  compares with the file, both ways; the only lights painted and not listed lie under a ramp.
* **Tube lamps** are small red lenses on a dark strip at the top of one ramp of each tube, `tubeLights` in the dimensions file.

## Lights in the dimensions file

```json
"roadLights": { "sizeM": 1.0, "liftM": 0.025, "rows": [
  {"along": "axis",  "anglesDeg": [...], "firstM": -348, "lastM": 340, "spacingM": 4},
  {"along": "round", "xsM": [...], "spacingDeg": 1, "spansDeg": [[first, last], ...]} ] },
"tubeLights": { "firstM": -320, "lastM": 320, "spacingM": 5, "insetM": 0.25, "sizeM": [0.42, 0.22] }
```

* A row along the axis: at each angle of `anglesDeg` a light at x = `firstM`, `firstM` + `spacingM`, ... up to `lastM`.
* A row round the drum: at each x of `xsM`, and in each span, a light at `first`, `first` + `spacingDeg`, ... up to `last` degrees.
  One degree is 3.91 m of floor.
* A light at angle t and x lies on the floor at radius `floorRadiusM` / cos(t - the middle of its facet), square to the radius through
  it. `Home2_RoadLightLit` (sub-part `Home2_Subpart_RoadLightLit`) is one lit light, two triangles, no collider: put its origin on that
  point and turn it about X by t, as a weight is placed. Its face stands `liftM` above its origin, which clears the floor everywhere,
  also on the edge between two facets.
* A tube lamp: for each rod along the axis one at x = `firstM`, `firstM` + `spacingM`, ... `lastM`, `insetM` down the ramp of rising
  angle from the roof's edge. `Home2_TubeLightLit` (sub-part `Home2_Subpart_TubeLightLit`) is one lit lamp: its origin goes on the
  rod's line (`radiusM`, `angleDeg`) at the lamp's x, turned about X by the angle, exactly as `Lamp-<rod>` is placed.
* Neither lit sub-part is placed by the part: the code is to place them. The glow map adds white, so the red of a tube lamp is its
  paint and its glow is weak (`sheets.FLAT_SHEETS`); a colour set by code for each instance would be stronger.
* `gen_drum.py length` moves the ends of the rows along the axis with the drum and leaves the cross roads where they are.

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
