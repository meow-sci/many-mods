---
type: Guide
title: Making and reviewing the lights
description: Editable Blender prototypes and assemblies, shared UV atlases, native asset export and proof sheets.
---

# Making and reviewing the lights

The original LED models, refractors, service plates and surface wear are local designs. The editable
source is [Library.blend](../art/Library.blend), the ten individual `art/Light*.blend` assemblies,
[Parts.source.xml](../art/Parts.source.xml) and the PNG masters in `art/textures/`. The game loads
the exported native XML, GLBs and encoded textures in `assets/`. Blender is only needed for art work.

## Model catalogue

| Fixture | Construction | Placed render triangles | Texture atlas |
| --- | --- | ---: | --- |
| `LightAmber`, `LightRed` | Gasket, retaining lip and ten dies behind a 500 mm ribbed diffuser | 416 each | Lights |
| `LightFlood` | Eight square spreaders on a 450 mm finned extrusion | 2,644 | Lights |
| `LightTwin` | Two shared 7 W projector heads on a 360 mm bridge | 3,876 | Lights |
| `LightPod` | One shared 7 W projector on a 120 mm bracket | 2,184 | Lights |
| `LightButtonAmber`, `LightButtonRed` | Shared 108 mm round gasket and lock ring, amber or red domed lens | 604 each | LightsMini |
| `LightStripS`, `LightStripL` | A 16 mm sealed channel, 120 or 400 mm long, with eight or thirty-two white dies | 456 each | LightsMini |
| `LightFloodS` | Four square spreaders on a 250 mm tilting body | 2,108 | LightsMini |

## Editing reusable models

Open `Library.blend` and select the named view layer for the prototype you want to edit.
Each flat prototype collection contains its render mesh at the local origin and, where required,
its `_VM` editor picking mesh and `_Collision` convex hull. The wire helper meshes are hidden
in the assembly previews. In the library, enable their viewport visibility when editing them.

The single head collection `LightPod_Head` is linked into `LightPod.blend` once and
`LightTwin.blend` twice at −84 and +84 mm across the bar. The twin has its original stationary
base and rotating bridge, with the collars shifted 6 mm toward the projectors. This gives the twin
the same projector dimensions as the pod and a level part envelope of 117 × 360 × 84 mm.
The shared round marker housing `LightButton_Housing` contains the original picking mesh and
collision hull. The two lens collections retain their different color UV islands and source XML
light components. Editing the shared prototype propagates to every linked assembly.

Open an individual `Light*.blend` to edit placement. The local collection-instance empties
carry `ksa_key` and `ksa_template` strings that match the native subpart key and the template in
`Parts.source.xml`. They link collections through the portable path `//Library.blend`.
Use metres, with Blender +Z up, +X across and +Y forward. KSA uses +X up, +Y across and +Z forward.
The mounting plane is the back of the pad on fixed lights and the underside of the feet on tilting
lights. Keep the current connector and guard geometry for saved vehicles.

The four tilting assemblies have a `Hinge` empty. Frame 0 is the level rest transform used for
XML placements. At 24 fps, frames 1, 13, 25, 37 and 49 key X-axis quaternion rotations of −10°,
80°, 170°, 260° and 350°. The bridge and both twin heads are direct children of that Hinge,
so KSA applies the native animation to all three. The first frame is the factory aim and the
remaining frames complete the two-second sweep. Edit the pivot or the animation in Blender and
regenerate the clip through the [shared exporter](../../../docs/part-modeling.md).

The native meshes and pick/hull references are generated from the library and placements.
The source XML carries materials, electrical loads, emitters, editor tags, mass and connectors.
See [parts](parts.md) and [dimensions](../art/dims.json) for the checked shipping contract.

## Textures and service plates

The two 1024 × 1024 atlases retain the original UV islands and four PNG masters each.
Texture filenames start with `PreGame_Rover_`, while the XML IDs start with `RoverLights_`.
The projector shares the pod UV islands, and both buttons use the original amber housing islands.
The lens tint remains visible in ambient light because KSA uses the red emission channel as a
white mask. All assemblies refer to the two materials by their original IDs.

The two flood bars and three placements of the shared projector carry the lowercase **catman**
supplier wordmark and the **all the W** slogan on their 50 × 18 mm service plates. The yellow lightning
bolt on the final rising stroke is 125% of the three silver strokes. The approved artwork is
`art/catman/plate-all-the-w.png`. For a freshly edited or baked diffuse atlas, `catman_plates.py`
projects this print into the corresponding three prototype UV islands. The twin and pod use
the single projector print. The border, screws, normal, material and emission masters are retained.

Each atlas has a `ship` block in `dims.json`. The encoder takes the top mip limit for each channel and
records the master hash and limit in `textures/encoded.json`. Both atlases ship 1024 × 1024 diffuse and
emissive maps in BC7 and 512 × 512 normal (BC5) and occlusion/roughness/metallic (BC7) maps.
The KTX2 files contain Basis data and their TOML sidecars select the block format.

| All ten fixtures | Before prototype sharing | Shared assets |
| --- | ---: | ---: |
| Render triangles (placed) | 13,764 | 13,764 |
| Unique render triangles | 13,764 | 10,800 |
| Unique picking and collision triangles | 444 + 120 | 360 + 108 |
| Mesh GLBs | 20 | 2 |
| Mesh GLBs including picking and collision, bytes | 807,548 | 719,096 |
| Eight KTX2 files, bytes | 814,280 | 814,280 |
| BC blocks including stored mips, bytes | 6,990,464 | 6,990,464 |

## Regeneration

Run from `mods/ooo-electrics/art` in PowerShell with Blender 5.3 installed. Set `BLENDER` for a
non-default installation.

```powershell
./make.ps1                         # export library and assemblies, encode masters, verify
./make.ps1 -Stage export           # regenerate native XML, mesh atlases and animation clips
./make.ps1 -Stage encode           # encode edited PNG masters using the existing size limits
./make.ps1 -Stage check            # check deterministic generated assets and shipping contract
./make.ps1 -Review                 # full asset build plus studio proofs
./lights_review.ps1                # studio proofs only
```

For service-plate artwork, use `./catman/plate-art.ps1` after editing the graphic.
With the desired diffuse master ready, run Blender in background with
`--python catman_plates.py -- --atlas Lights` or `--atlas LightsMini` and then encode.
Keep each edited mesh's UVs aligned with its PNG master. If UVs are deliberately repacked, update
the affected atlas masters and every member of that atlas together.

The original procedural recipes remain useful as starting geometry. The explicit
`./make.ps1 -Stage legacy-model -Atlas LightsMini` command writes newly packed scratch scenes
under `art/out/legacy/`. For the larger set use `-Atlas Lights`. Import any desired geometry into
the authored library and adapt its UVs before exporting. These scratch models have their own layouts.

`lights_review.py` previews the linked assembly geometry in Cycles with the master textures. It
renders each fixture off, a view showing the mounts with the tilting assemblies at 24°, and a
low-light study using the red emission channel. `lights_review.ps1` assembles the sheets
under `out/review/`, including `ooo-electrics-family.png` and the individual
`ooo-electrics-{day,rear,lit}.png` and `ooo-electrics-mini-{day,rear,lit}.png` sheets.
The orthographic `ooo-electrics-scale.png` groups the two strips, two flood bars and two round
markers at 2.2 pixels/mm. Use `-ComparisonOnly` to render only that sheet, or `-LayoutOnly`
to relabel existing renders. Check the KTX2 versions, beam throw and actual exposure in the game.

The [showcase manifest](../art/showcase.json) also supplies the ten assemblies, dimensions and ratings
to the [shared studio renderer](../../../tools/modeling/showcase.md). From the art directory, run
`./make.ps1 -Stage showcase` for studio, neutral and dark contact sheets at three angles.
The renderer can also select specific parts, profiles and angles for quick checks.
