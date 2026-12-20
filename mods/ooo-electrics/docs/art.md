---
type: Guide
title: Making and reviewing the lights
description: Editable Blender prototypes and assemblies, shared UV atlases, native asset export and proof sheets.
---

# Making and reviewing the lights

The original LED models, refractors, service plates and surface wear are local designs. The editable
source is [Library.blend](../art/Library.blend), the thirteen individual `art/Light*.blend` assemblies,
[Parts.source.xml](../art/Parts.source.xml) and the PNG masters in `art/textures/`. The game loads
the exported native XML, GLBs and encoded textures in `assets/`. Blender is only needed for art work.

## Model catalogue

| Fixture | Construction | Placed render triangles | Texture atlas |
| --- | --- | ---: | --- |
| `LightAmber`, `LightRed` | Gasket, retaining lip and ten dies behind a 500 mm ribbed diffuser | 416 each | Lights |
| `LightFlood` | Eight square spreaders on a finned extrusion, 446 mm across the brackets | 2,644 | Lights |
| `LightTwin` | Two shared 7 W projector heads joined by a 92 mm crossbar, 284 mm across the brackets | 3,524 | Lights |
| `LightPod` | One shared 7 W projector, 116 mm across the brackets | 2,140 | Lights |
| `LightButtonAmber`, `LightButtonRed`, `LightButtonGreen`, `LightButtonBlue`, `LightButtonWhite` | Shared 108 mm round gasket, lock ring and domed lens in five colors | 512 each | LightsMini, ButtonLens and color diffuse |
| `LightStripS`, `LightStripL` | A 16 mm sealed channel, 120 or 400 mm long, with eight or thirty-two white dies | 456 each | LightsMini |
| `LightFloodS` | Four square spreaders on a tilting body, 246 mm across the brackets | 2,108 | LightsMini, Lights |

## Editing reusable models

Open `Library.blend` and select the named view layer for the prototype you want to edit.
Reusable flat prototype collections contain a render mesh at the local origin and, where required,
a `_VM` editor picking mesh and `_Collision` convex hull. The four stationary guard collections
contain a convex hull only. The wire helper meshes are hidden
in the assembly previews. In the library, enable their viewport visibility when editing them.

The single head collection `LightPod_Head` is linked into `LightPod.blend` once and
`LightTwin.blend` twice at −84 and +84 mm. The twin has a rotating 92 mm center bridge joining
the housings, with a level part envelope of 117 × 284 × 84 mm.
All four tilting lamps share `LightBracket` (272 triangles with a 24-triangle picking mesh) and
`LightPivot` (160 triangles). Each places two instances of both collections; the left-hand
placements are turned 180° about Blender +Z. Both sides connect directly to the head housing.
The four fixed `Light*_Guard` collections each retain a single box hull sized for the head.

The shared round marker housing `LightButton_Housing` contains the picking mesh and collision hull.
All five lenses use the same canonical `LightButton_Lens` geometry, UV layout and mesh data.
Amber uses that collection directly. The other four preview collections link the same mesh data
with object-level material slot overrides. Their SubPart definitions use `Model="LightButton_Lens"`
and a `Preview` name for the linked collection. Each color has its own native material, PartModel key
and point-light component. Editing the shared mesh propagates to every linked assembly.

Open an individual `Light*.blend` to edit placement. The local collection-instance empties
carry `ksa_key` and `ksa_template` strings that match the native subpart key and the template in
`Parts.source.xml`. They link collections through the portable path `//Library.blend`.
Use metres, with Blender +Z up, +X across and +Y forward. KSA uses +X up, +Y across and +Z forward.
The mounting plane is the back of the pad on fixed lights and the underside of the feet on tilting
lights. Keep the current connector and guard geometry for saved vehicles.

The four tilting assemblies have a `Hinge` empty 72 mm above the mounting plane. Frame 0 is the level rest transform used for
XML placements. At 24 fps, frames 1, 13, 25, 37 and 49 key X-axis quaternion rotations of −10°,
80°, 170°, 260° and 350°. The bridge and both twin heads are direct children of that Hinge,
so KSA applies the native animation to all three. The first frame is the factory aim and the
remaining frames complete the two-second sweep. Edit the pivot or the animation in Blender and
regenerate the clip through the [shared exporter](../../../docs/part-modeling.md).

The native meshes and pick/hull references are generated from the library and placements.
The source XML carries materials, electrical loads, emitters, editor tags, mass and connectors.
See [parts](parts.md) and [dimensions](../art/dims.json) for the checked shipping contract.
The [bracket clearance check](../tools/check-bracket-clearance.py) checks the actual meshes and pins
from the four Blender assemblies. It proves clearance for the full revolution with a swept
envelope calculation and measures the pin engagement at the hinge axis.

## Textures and service plates

The two 1024 × 1024 atlases retain the original UV islands and four PNG masters each.
Texture filenames start with `PreGame_Rover_`, while the XML IDs start with `RoverLights_`.
The projector shares the pod UV islands, and all five buttons use the original housing islands.
The button lens uses a normalized 128 × 128 map with one diffuse master for each color. Its
`ButtonLens` normal, ORM and emissive masters are shared across all five variants. The five material
IDs reference their respective diffuse with the three shared maps. The lens tint remains visible in
ambient light because KSA uses the red emission channel as a white mask. The native white projected
beams and warm-white button point glow all use 2700 K RGB (1, 0.417266, 0.100008).

The two flood bars and three placements of the shared projector carry the lowercase **catman**
supplier wordmark and the **all the W** slogan on their 50 × 18 mm service plates. The yellow lightning
bolt on the final rising stroke is 125% of the three silver strokes. The approved artwork is
`art/catman/plate-all-the-w.png`. For a freshly edited or baked diffuse atlas, `catman_plates.py`
projects this print into the corresponding three prototype UV islands. The twin and pod use
the single projector print. The border, screws, normal, material and emission masters are retained.

Each atlas has a `ship` block in `dims.json`. The encoder takes the top mip limit for each channel and
records the master hash and limit in `textures/encoded.json`. Both atlases ship 1024 × 1024 diffuse and
emissive maps in BC7 and 512 × 512 normal (BC5) and occlusion/roughness/metallic (BC7) maps.
The eight dedicated button maps use the same BC5/BC7 formats at 128 × 128. The KTX2 files
contain Basis data and their TOML sidecars select the block format.

| Measurement | Original ten-fixture designs | Current thirteen-fixture library |
| --- | ---: | ---: |
| Render triangles (placed) | 13,764 | 14,720 |
| Unique render triangles | 13,764 | 7,096 |
| Unique picking and collision triangles | 444 + 120 | 180 + 108 |
| Mesh GLBs | 20 | 2 |
| Mesh GLBs including picking and collision, bytes | 807,548 | 484,208 |
| KTX2 files, bytes | 814,280 (8 files) | 851,778 (16 files) |
| BC blocks including stored mips, bytes | 6,990,464 | 7,165,184 |

## Regeneration

Run from `mods/ooo-electrics/art` in PowerShell with Blender 5.3 installed. Set `BLENDER` for a
non-default installation.

```powershell
./make.ps1                         # export library and assemblies, encode masters, verify
./make.ps1 -Stage export           # regenerate native XML, mesh atlases and animation clips
./make.ps1 -Stage encode           # encode edited PNG masters using the existing size limits
./make.ps1 -Stage check            # check deterministic exports, bracket clearance and shipping contract
./make.ps1 -Review                 # full asset build plus studio proofs
./lights_review.ps1                # studio proofs only
```

To check only the bracket geometry, run `blender -b --python-exit-code 1 --python ../tools/check-bracket-clearance.py`
from the art directory with Blender on PATH. The four assemblies are read without editing them.
The two projector fixtures clear the feet and mounting plane by at least 2.61 mm throughout
the sweep, and either flood bar clears by at least 27.08 mm.

For service-plate artwork, use `./catman/plate-art.ps1` after editing the graphic.
With the desired diffuse master ready, run Blender in background with
`--python catman_plates.py -- --atlas Lights` or `--atlas LightsMini` and then encode.
Keep each edited mesh's UVs aligned with its PNG master. If UVs are deliberately repacked, update
the affected atlas masters and every member of that atlas together.

The original ten procedural recipes and their original proportions remain useful as starting geometry. The explicit
`./make.ps1 -Stage legacy-model -Atlas LightsMini` command writes newly packed scratch scenes
under `art/out/legacy/`. For the larger set use `-Atlas Lights`. The newer round colors are authored
as material variants of the shared lens in the Blender library. Import any desired geometry into
the authored library and adapt its UVs before exporting. These scratch models have their own layouts.

`lights_review.py` previews the ten original fixtures' linked assembly geometry in Cycles with
the master textures. It renders each fixture off, a view showing the mounts with the tilting
assemblies at 24°, and a low-light study of the emissive optics. `lights_review.ps1` assembles the sheets
under `out/review/`, including `ooo-electrics-family.png` and the individual
`ooo-electrics-{day,rear,lit}.png` and `ooo-electrics-mini-{day,rear,lit}.png` sheets.
The orthographic `ooo-electrics-scale.png` groups the two strips, two flood bars and two round
markers at 2.2 pixels/mm. Use `-ComparisonOnly` to render only that sheet, or `-LayoutOnly`
to relabel existing renders. Check the KTX2 versions, beam throw and actual exposure in the game.

The [showcase manifest](../art/showcase.json) supplies all thirteen assemblies, dimensions and ratings
to the [shared studio renderer](../../../tools/modeling/showcase.md). From the art directory, run
`./make.ps1 -Stage showcase` for studio, neutral and dark contact sheets at three angles.
The renderer can also select specific parts, profiles and angles for quick checks.
