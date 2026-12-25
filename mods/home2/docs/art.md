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
| `tools/blender_drum.py` | `art/home2.blend` and `assets/Meshes/Home2.glb`: every mesh of the drum and of what the code places on it |
| `src/Math/DrumDims.cs` | The code's own view: rectangles in (axis, radius), turned round the axis |

`tools/gen_drum.py check` asserts the geometry, and that the committed files are what `write` would make. CI runs it.

# Axes

+X is the spin axis, the origin the middle of the cylinder and, with the counterweights at rest, its centre of mass.
End A is at X -350, end B at X +350; both have a hub and four spokes from |X| 333 to 345. Angles are about +X from
+Y towards +Z. In Blender +Z is the spin axis.

# The shape

* The floor is 144 flat facets, in the mesh and in the colliders alike; 224 m is the distance to the middle of a facet. Kittens
  stand on what they see. It reaches from lip to lip.
* Three strips of land and three of farmland, 60 degrees each, where O'Neill drew land and windows in 1974. The farmland is paint: the
  floor is one flat quad for every half facet and 10 m whatever is on it, and `art/check.py` holds its triangle count.
* **Both ends are alike**: end B is [end A turned half round](docking-end.md#two-ends-one-set-of-numbers) about spoke 1's line, in the mesh (`TURN` in `tools/blender_drum.py`) and in the colliders (`turn` in `tools/gen_drum.py`); `art/check.py` compares them vertex for vertex. A lip 3 m high to stop what slides, four closed square spokes 12 m wide with rounded corners (1.5 m) and
  bolted clamps where their lengths join, and a round hub of 25 m radius with rows of windows in its side.
  The faces of a hub are plated in strips of 4 m beside each spoke's line, mitred between two spokes.
* **Each end** carries what docks: the turntable's well in the hub's round deck (12.5 of 13 m radius). Between the spokes the hub is
  sunk by 7.25 m and open at the rim, with a ramp up to the deck in each quarter, a track of two rails 4 m apart on each spoke's outer
  face from the well to 15 m past the last sled place, two guide cables for each cabin half way up the spoke's side, and tread plates between
  hazard stripes on the floor where a cabin comes down. The clamps stay clear of track and cabins there.
* **Hub ladders**: one beside each cabin's stop, on the spoke's side at 16.25 m (`ladderRadiusM`), from the sunk deck over the edge onto the spoke's outer face. `hub_ladder` in `tools/gen_drum.py`
  has the shape, from which both the mesh and its `Grabs` are made. A sub-part of its own that never moves.
* **Pillars**: at both ends a beam of 3 m stands 12 m out from the rim over each spoke, with a lamp on either side (`endBeams`). Round each lamp is a
  shade (`shade`): a light-tight hood and a plate whose opening is the outline of the spoke and the hub as seen from the lens, which [cuts the light](lights.md#pillars-at-the-ends).
* **Letters**: on each spoke's outer face a board of 36 m, 172 to 208 m from the axis and beyond the last sled, since the flat of a spoke is only 9 m wide (`endLetters`); its letter stands with its foot to the axis. The same letter,
  narrow, on the spokes' inner faces to be read from the floor, and three to an end on the hull, 68 x 81 m, over the middle of the land strips. Their tops point along +X.
* **The spine** is a tube of 6 m radius from hub to hub. Thirteen stations, rings 2 m wide and 1 m high every 50 m, each carry two
  posts on opposite sides for the searchlights' heads, every other station turned by 90 degrees (as `SpotlightHeads.Places`). The
  cables of the end weights, dark steel rope 1 m thick, run from the spine to the roofs of the tubes beside each spoke.
* The [counterweights](physics.md#counterweights) along the wall run in tubes whose roof is 1 m above the floor with ramps of 1 in 7.5
  on both sides, so that kittens and rovers get over them; the tubes end at the spokes. The end weights are drums on the cables.
* Windows in the tubes are framed openings with nothing in them: the game's glass is always three quarters dark. The colliders behind them are
  solid. The game's glow maps have one channel, white, so the lamps' amber is paint with a weak glow over it. A glowing belt round each weight on a cable shows where it is; on a tube the row of red lamps does.
* 297 colliders, all boxes and cylinders: 144 floor boxes; at each end 48 for the lip, 4 for the spokes, 4 for the pillars, 4 for the letters' boards, 4 for the ramps and two cylinders for the hub and its deck; a cylinder for the spine and 8 for the cables; 12 boxes for the tubes.
  What stands out of them is small: rails 4 cm, clamps and guides a hand, the stations' posts.
* The game draws one material per mesh, so the shell is three meshes: outside hull, and the floor inside as `Home2_Floor` (land,
  roads and aprons) and `Home2_Farm` (farmland).
* `RayTracing` is on, so the drum shades itself.

## What the code places

Each of these is a mesh round its own origin and a sub-part without a collider (the sled is a part of its own with one box).
`art/check.py` holds their axes and sizes; the pictures show them where `shown()` in `tools/blender_drum.py` puts them.

| Mesh | Triangles, times drawn | Origin and axes |
|---|---|---|
| `Home2_Turntable` | 102, 2 | On the axis in end A's outer face; its deck at X = 0 looks along -X; one track along Y; hazard stripes round its rim |
| `Home2_Sled` | 22, 8 | Its middle; +X up, 10 m along Y, 6 m along Z, 0.6 m thick: the port's plate in the middle, tread plate to stand on at both ends |
| `Home2_CabinOdd`, `Home2_CabinEven` | 58, 8 each | The middle of the edge where the outsides of the floor and of the wall to the drum's middle meet; -X out of the end, +Y to the axis, Z from -2 to 2. Exactly the plates of its [body](docking-end.md#elevators) (`CabinPlate`), 6 cm thick, with a sill 33 cm long. The side away from the spoke is open: open at Z = +2 with odd numbers, at Z = -2 with even ones. The name is a mesh of its own on both walls, outside and inside, and on the roof; beside it inside, on both walls, the sign USE GRAB HANDLES (band `sign`). All get the same turn, about X by the spoke's angle + 180 degrees |
| `Home2_CabinLabel1A` to `8B`, `Home2_SledLabel1A` to `4B` | 10 and 8, 1 each | On the cabin's and the sled's own origin; plates from the `Labels` sheet |
| `Home2_Ladder` | 128, 48 | The foot of its wall side: X across (0.45 m), Y up (3 m), standing off a wall at Z = 0 towards +Z; nine yellow rungs from Y 0.4 every 0.3 m at Z 0.15. In an even cabin it is turned half round about Y |
| `Home2_HubLadder` | 368, 16 | As the ladder, 7.4 m high, its top bent over to -Z; rungs every 0.3 m |
| `Home2_Head` | 66, 26 | Its pivot; shines along +X; the lens glows |
| `Home2_Strip` | 36 | On the axis at its middle; a slice of 10 degrees of a tube of 6.15 m radius, as long as the spine, about +Y; warm white, all of it glows (`Strip` sheet) |
| `Home2_WeightEnd`, `Home2_LampEnd` | 180 and 32, 8 each | The weight's middle; the cable runs along Y. A drum 12 m across and 14 m long with hazard bands; the lamp is a glowing belt |
| `Home2_WeightWall` | 36, 4 | As before, without a lamp of its own |
| `Home2_RoadLightLit`, `Home2_TubeLightLit` | 2 each, up to 128 and 20 | See below |
| `Home2_SafetyLights00` to `23` | half the road lights | In the drum's own axes: the lit [safety lights](lights.md#safety-lights) of 15 degrees; put 2 m outwards they are in the hull |

With all of these drawn the drum is about 174,000 triangles (`art/check.py` prints the sum and fails above 220,000), of which the hull has 68,064, the floor
48,224 and the tubes 12,792.

# Textures

Four tiling sheets of 2048 px (hull, floor, farm, structure), painted by `art/textures.py` in metres, with diffuse, normal and
occlusion-roughness-metal maps; the structure also has a glow map for the hubs' small windows and the searchlights' lenses. Three tiny
sheets of one colour each are the lamps of the weights, a lit tube lamp and the light bar (`sheets.FLAT_SHEETS`). Nothing painted on the floor glows.
`art/sheets.py` is the layout that painter and model share. A fifth sheet, `Labels`, holds one cell for each letter, sled and cabin (`label_cell`, `label_uv`); letters and cabin names glow weakly, or the end away from the sun could not be told. Paint is worn, never clean. `art/textures.py -- Floor Farm` paints only
the sheets named.

# The floor

* **Roads** are light concrete in 5 m slabs: one along each border of a land strip, one down the middle of every strip, cross roads
  10 m wide every 50 m on the land and about every 100 m through the farmland, the same from the middle towards both ends. The last
  10 m at each end are an apron of deck plates all round: the roads end there, half a light's spacing after their last light, the
  spokes stand on it and the cabins come down on it. The road band is half a road, so each road is two half
  facets, mirrored about its centre line and shifted so that the halves do not look mirrored.
* **Farmland** is five crops (`sheets.CROPS`) in fields of about 45 by 54 m, never the same crop in two fields that touch. Rows run
  along the drum and are the same after a flip across the band; each quad takes another piece of its crop's band, flipped or not, so
  that no stripe repeats. An irrigation channel in grass runs along the middle of each half strip, and across where no lane crosses.
* **Road lights** are painted unlit into the road band: a dark pane in a metal frame every 4 m on the walkway of each side, up to the edge of the road. Where they are is
  `roadLights` in the dimensions file, and the model takes the roads themselves from it: a road along the drum lies on each angle of
  a row along the axis, a cross road on each x of a row round it. Each span of a row round the drum has its own first angle, chosen so
  that no light is cut by a road junction or by the foot of a tube's ramp. `art/check.py` finds every painted light on the mesh and
  compares with the file, both ways; the only lights painted and not listed lie under a ramp.
* **Tube lamps** are dark lenses 1.6 m long, one every 2 m, on a dark strip at the top of one ramp of each tube, `tubeLights` in the dimensions file.

## Lights in the dimensions file

```json
"roadLights": { "sizeM": 1.0, "liftM": 0.025, "rows": [
  {"along": "axis",  "sideM": 4.388, "anglesDeg": [...], "firstM": -338, "lastM": 338, "spacingM": 4},
  {"along": "round", "sideM": 4.4885, "xsM": [...], "spacingDeg": 1, "spansDeg": [[first, last], ...]} ] },
"tubeLights": { "firstM": -320, "lastM": 320, "spacingM": 2, "insetM": 0.4, "sizeM": [1.6, 0.5] }
```

* Every row stands for a road: its lights lie `sideM` to both sides of the centre line given here.
* A row along the axis: at each angle of `anglesDeg` a light at x = `firstM`, `firstM` + `spacingM`, ... up to `lastM`.
* A row round the drum: at each x of `xsM`, and in each span, a light at `first`, `first` + `spacingDeg`, ... up to `last` degrees.
  One degree is 3.91 m of floor.
* A light at angle t and x lies on the floor at radius `floorRadiusM` / cos(t - the middle of its facet), square to the radius through
  it. `Home2_RoadLightLit` (sub-part `Home2_Subpart_RoadLight`) is one lit light, two triangles, no collider: put its origin on that
  point and turn it about X by t, as a weight is placed. Its face stands `liftM` above its origin, which clears the floor everywhere,
  also on the edge between two facets.
* A tube lamp: for each rod along the axis one at x = `firstM`, `firstM` + `spacingM`, ... `lastM`, `insetM` down the ramp of rising
  angle from the roof's edge. `Home2_TubeLightLit` (sub-part `Home2_Subpart_TubeLight`) is one lit lamp: its origin goes on the
  rod's line (`radiusM`, `angleDeg`) at the lamp's x, turned about X by the angle.
* The code moves a few of each to where they are due (`src/Game/Fittings.cs`). The glow map adds white: the lit road light glows, the
  lit tube lamp does not glow at all. It is bright red paint, and the code puts a small red light over it.
* The rows along the axis are the same at both ends (`firstM` = -`lastM`); the farmland ends at the next 10 m after their last light.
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
