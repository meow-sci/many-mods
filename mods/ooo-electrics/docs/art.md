---
type: Guide
title: Making and reviewing the lights
description: Editable Blender prototypes and assemblies, shared UV atlases, native asset export and proof sheets.
---

# Making and reviewing the lights

The original LED models, refractors, service plates and surface wear are local designs. The editable
source is [Library.blend](../art/Library.blend), the fifteen individual `art/Light*.blend` assemblies,
[Parts.source.xml](../art/Parts.source.xml) and the PNG masters in `art/textures/`. The game loads
exported native XML, GLBs and encoded textures in `assets/`. Blender is needed for art work.

## Model catalogue

| Fixture | Construction | Placed render triangles | Texture atlas |
| --- | --- | ---: | --- |
| `LightAmber`, `LightRed`, `LightStripGreen`, `LightStripBlue`, `LightStripS` | Common 250 mm five-die diffuser, housing and two hex heads in five colors | 296 each | LightsMini, StripLens and color diffuse |
| `LightPod` | One projector, one cooler and two ends, 125 mm overall | 1,856 | Lights and LightsMini |
| `LightTwin` | Two projector assemblies and one spacer, 250 mm overall | 3,100 | Lights and LightsMini |
| `LightFloodS` | Four projector assemblies and three spacers, 500 mm overall | 5,588 | Lights and LightsMini |
| `LightFlood` | Six projector assemblies and five spacers, 750 mm overall | 8,076 | Lights and LightsMini |
| `LightBar8` | Eight projector assemblies and seven spacers, 1,000 mm overall | 10,564 | Lights and LightsMini |
| `LightButtonAmber`, `LightButtonRed`, `LightButtonGreen`, `LightButtonBlue`, `LightButtonWhite` | Shared 108 mm round gasket, lock ring and domed lens in five colors | 512 each | LightsMini, ButtonLens and color diffuse |

The [measured blueprints](../art/blueprints/README.md) show the full modular family and the
front projector, cooling cassette, spacer, mounting hardware and dimensions of the other ten fixtures.

## Editing reusable models

Open `Library.blend` and select the named view layer for the prototype you want to edit.
Reusable flat prototype collections contain a render mesh at their local origin and, where required,
a `_VM` editor picking mesh and `_Collision` convex hull. The five stationary guard collections
contain a convex hull only. The helper meshes are hidden in the assembly previews. In the library,
enable their viewport visibility when editing them.

The 90 × 97 × 84 mm modular head is built from two linked render and picking collections.
`LightPod_Head` (700 render triangles) contains one continuous octagonal casing mesh and the optics. Its front and rear castings meet at local Blender Y = 12 mm and share 0.7 mm single-segment chamfers.
The continuous shell has a single visible seam. Five physically sized UV islands in free space in the original Lights atlas cover the front, rear, top, bottom and sides. The gray satin alloy uses near-full metallic reflectance, restrained colour variation, local handling scratches and dirt at the cooling-fin, placard and optic contact footprints. The 0.7 mm geometry chamfers provide the edge highlights. Explicit UASTC encoding of the housing diffuse, normal and ORM channels retains the fine surface detail at the existing GPU texture sizes.
`LightPod_Cooler` (360 triangles) contains the seven rear cooling fins, including the asymmetric chip and bent fin. Its yellow and charcoal warning stripes use the rover core's approved paint colours and 18.56 mm cycle at 45° in the fin's physical plane. Each fin has its own centreline-relative stripe phase, with irregular offsets between neighbours. The individual fin-face and exposed-edge islands carry the original core's irregular metal rubs at slightly reduced scale and intensity, together with fine directional scratches and chipped lips. All five projectors reuse the same cassette and shared material.
`LightBar_Spacer` (44 triangles) connects successive heads along a 125 mm pitch. Its plain body is 34 × 32 × 28 mm (width, height, depth) and leaves a 28 mm gap between adjacent heads with a 3 mm overlap into each housing. Every variant
uses these exact same prototypes at full scale. The four native projector wrappers share the same
model key, material and mesh, with their own focused, left, parallel or right beam configuration.
The cooling and spacer templates carry only their mesh and picking components.

All five tilting lamps share `LightBracket` (112 triangles with a 24-triangle picking mesh) and
`LightPivot` (120 triangles). Each places two instances of both collections. The left-hand
placements are rotated 180° about Blender +Z. The weathered 304 stainless bracket has a straight taper from the single integral foot to the bearing cap and a
0.7 mm outer chamfer. Its one connected casting rests directly on the mounting plane, with an 8 mm thick foot. Both sides connect directly to the outer projector
housing. The pivot's 15 mm shaft ends 0.25 mm behind the outer face of the 21.6 mm charcoal collar,
so it cannot protrude between the collar and the hex head. The five fixed `Light*_Guard` collections each retain a single box hull scaled in the source
mesh to the required assembly width. They have no visual or picking component.

All visible fasteners link the canonical `LightBolt` collection from the library. The solid 304
stainless steel hex head (32 render triangles) measures 16.2 mm across corners, 14.03 mm across flats and 6.35 mm high
at full scale. One native `RoverLights_Bolt` SubPart and one PartModel key serve 124 placements
across the mod. The native transform scales the same mesh uniformly for pivot, foot, service plate
and marker strip locations. Each projector has four plate bolts that rotate with the head. Each aimable
fixture has two stationary pivot bolts and four stationary foot bolts. The pivot heads and collars sit
2.35 mm inward to preserve the exact nominal bar widths. Each of the five fixed marker strips has two
fixed bolts. The five round marker housings use their captive retaining rings.

The 250 × 34 × 20 mm (width, height, depth) strip family links one `LightStrip_Housing` collection (188 render
triangles) and one `LightStrip_Lens` geometry (44 render triangles) with five color-material overrides. The dark
weathered housing is a single closed cast shape with 0.7 mm chamfers. Its integral raised lens seat reaches 15.1 mm
from the rear mounting face and the end bolt seats sit at 11.82 mm. The housing carries the common editor picking
mesh and collision hull. Each of the five color variants has its own lens PartModel key and one native point
emitter. External bolts are the same `LightBolt` prototype along both ends of the strip.

The shared round marker housing `LightButton_Housing` contains the picking mesh and collision hull.
All five lenses use the same canonical `LightButton_Lens` geometry, UV layout and mesh data.
Amber uses that collection directly. The other four preview collections link the same mesh data
with object-level material slot overrides. Each color has its own native material, PartModel key
and point-light component. Editing the shared mesh propagates to every linked assembly.

Open an individual `Light*.blend` to edit placement. The local collection-instance empties
carry `ksa_key` and `ksa_template` strings that match the native subpart key and the template in
`Parts.source.xml`. They link collections through the portable path `//Library.blend`.
Use metres, with Blender +Z up, +X across and +Y forward. KSA uses +X up, +Y across and +Z forward.
The mounting plane is the back of the pad on fixed lights and the underside of the feet on tilting
lights. Keep connector ordering and established part IDs for saved vehicles.

The five tilting assemblies have a `Hinge` empty 72 mm above the mounting plane. Frame 0 is the
level rest transform used for XML placements. At 24 fps, frames 1, 13, 25, 37 and 49 key X-axis
quaternion rotations of −10°, 80°, 170°, 260° and 350°. The head and cooler in the pod are named
`Head` and `Cooler`. Each bar uses the numbered `HeadNN`, `CoolerNN` and `SpacerNN` children.
The `PlateNN` and `BoltHeadNNPlateNN` placements are also direct children of Hinge. Every moving collection has a static local offset, scale and orientation. The first frame is the factory aim and the
remaining frames complete the two-second sweep. Edit the pivot or the animation in Blender and
regenerate the clip through the [shared exporter](../../../docs/part-modeling.md).

The native meshes and picking/hull references are generated from the library and placements.
The source XML carries materials, electrical loads, emitters, editor tags, mass and connectors.
See [parts](parts.md) and [dimensions](../art/dims.json) for the checked shipping contract.
The [bracket clearance check](../tools/check-bracket-clearance.py) checks every front, cooler,
spacer, hex-head bolt, bracket and pin mesh from all five Blender assemblies. It proves clearance for the full
continuous revolution with a swept envelope calculation and measures pin engagement at the hinge axis.

## Textures and service plates

The two 1024 × 1024 atlases contain the common casing, 304 stainless finish and mechanical details. The existing `LightsMini` atlas is shared by the warning-striped fin cassette, connector spacer, strip housing, round button housing, stainless mounting brackets and charcoal pivot collars. Each references the same three non-emissive finish maps with independent UV islands for gray alloy, warning-striped metal, gasket rubber, stainless mounting hardware and charcoal pivot metal. The atlas retains a black emissive channel for the existing material definition. The projector casing retains its gray satin alloy colour with the rover-core panel's irregular surface grime transferred to the casing islands, including the corresponding roughness and metalness variation.
Texture filenames start with `PreGame_Rover_`, while the XML IDs start with `RoverLights_`.
The modular projector family uses one common set of front, cooler and spacer UVs. The five strip markers use dedicated 256 × 64 px lens maps with one diffuse master per color and shared `StripLens` normal, ORM and emissive masters. All five buttons
reuse the same gray casting and lock ring islands. The button lens uses a normalized 128 × 128 map with one diffuse
master for each color. Its `ButtonLens` normal, ORM and emissive masters are shared across the five
variants. The lens tint remains visible in ambient light because KSA uses the red emission channel
as a white mask. The native white projected beams and warm-white marker point glows all use 2700 K
RGB (1, 0.417266, 0.100008).

Every projector carries the approved [OOPS R03.3 placard](../../../branding/meowsci/out-of-power-systems/README.md), a 50 × 18 × 1 mm shared square-edged plate with a dedicated 512 px diffuse map and 128 px normal and ORM maps. The twelve-triangle, square-edged placard on each of the twenty-one projector heads reads from its rear and rotates with it. Four scaled shared stainless bolts fasten each placard. Its painted texture has a diagonal gouge, partly rubbed lettering, and chipped caution stripes. Marker strips and buttons are too small for this plate. The earlier Catman artwork is preserved in the brand archive.

Each atlas has a `ship` block in `dims.json`. The encoder takes the top mip limit for each channel
and records the master hash and limit in `textures/encoded.json`. The Lights and LightsMini diffuse, normal and ORM maps force UASTC quality 15, with Zstandard compression; this avoids colored block dithering without changing the BC5/BC7 resident size. Both atlases ship 1024 × 1024 diffuse maps in BC7. The projector atlas has a 1024 px emissive map and the shared fitting atlas has a black 512 px emissive map and 512 × 512 normal (BC5) and occlusion/roughness/metallic (BC7) maps.
The eight dedicated button maps use the same BC5/BC7 formats at 128 × 128; the eight strip lens maps ship at 256 × 64. Mips extend down to a 4 px short edge. The KTX2 files contain
Basis data and their TOML sidecars select the block format.

| Measurement | Previous fourteen-fixture library | Current fifteen-fixture library |
| --- | ---: | ---: |
| Render triangles (placed) | 33,080 | 33,224 |
| Unique render triangles | 3,200 | 2,124 |
| Unique picking and collision triangles | 168 + 120 | 132 + 84 |
| Mesh GLBs | 2 | 2 |
| Mesh GLBs including picking and collision, bytes | 235,292 | 156,392 |
| KTX2 files, bytes | 851,778 (16 files) | 2,136,102 (30 files) |
| BC blocks including stored mips, bytes | 7,165,184 | 6,749,920 |

## Regeneration

Run from `mods/ooo-electrics/art` in PowerShell with Blender 5.3 installed. Set `BLENDER` for a
non-default installation.

```powershell
./make.ps1                         # export library and assemblies, encode masters, verify
./make.ps1 -Stage export           # regenerate native XML, mesh atlases and animation clips
./make.ps1 -Stage encode           # encode edited PNG masters using the existing size limits
./make.ps1 -Stage check            # deterministic export, bracket clearance and shipping contract
./make.ps1 -Stage blueprints       # measured orthographic production drawings
./make.ps1 -Stage showcase         # studio proofs for all fifteen parts
```

To check only the bracket geometry, run `blender -b --python-exit-code 1 --python ../tools/check-bracket-clearance.py`
from the art directory with Blender on PATH. The five assemblies are read without editing them.
All five clear their stationary bracket feet and mounting plane by at least 5.18 mm throughout the sweep.
Geometry, UV triangle area and vertex normal orientation are also checked directly from the shipping GLBs.

For approved service-plate artwork, use the shared `tools/modeling/oops_placard.py` helper. Both native asset packs export their own namespace from the common geometry recipe and master artwork.
Keep each edited mesh's UVs aligned with its PNG master. If UVs are deliberately repacked, update
the affected atlas masters and every member of that atlas together.

The earlier procedural geometry recipes are preserved in repository history. The authored
Blender library and its linked assemblies are now the source for all models.

The [showcase manifest](../art/showcase.json) supplies all fifteen assemblies, dimensions and ratings
to the [shared studio renderer](../../../tools/modeling/showcase.md). The earlier review script's
separate ten-part contact sheets have been superseded by the shared renderer. `./make.ps1 -Review`,
`./make.ps1 -Stage review` and `./lights_review.ps1` also run the current showcase. `./lights_review.ps1 -LayoutOnly`
reassembles existing showcase renders. The measured projector-family blueprint replaces the old review's
common-scale comparison option. The renderer can select specific parts, profiles and angles for quick checks.
