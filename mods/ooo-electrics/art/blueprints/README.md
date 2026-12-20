# Out of Power Systems design drawings

The approved modular projectors began with the [125 mm pitch design study](approved-125mm-projector-study.svg).
That SVG is the original planning record. The title and design-stage measurements
are preserved as approved. Sheets E-01 through E-07 record the resulting authored
geometry and the other existing light families.

## Drawing index

| Sheet | Native part or prototype | Measured envelope (W × H × D, mm) |
| --- | --- | --- |
| [E-01 Projector family](projector-family.svg) | `LightPod`, `LightTwin`, `LightFloodS`, `LightFlood`, `LightBar8` | 125 / 250 / 500 / 750 / 1000 × 117 × 84 |
| [E-02 Projector components](projector-components.svg) | `LightPod_Head` | 97 × 90 × 70 |
| E-02 | `LightOopsPlacard` | 50 × 1 × 18 |
| E-02 | `LightPod_Cooler` | 84.36 × 57.4 × 15 |
| E-02 | `LightBar_Spacer` | 34 × 32 × 28 |
| E-02 | `LightBracket` | 35 × 86 × 50 |
| E-02 | `LightPivot` | 13.7 × 21.6 × 21.6 |
| [E-03 Round marker family](round-markers.svg) | `LightButtonAmber`, `LightButtonRed`, `LightButtonGreen`, `LightButtonBlue`, `LightButtonWhite` | 108 × 108 × 54 |
| [E-04 Round marker components](round-marker-components.svg) | `LightButton_Housing` | 108 × 108 × 34.8 |
| E-04 | `LightButton_Lens` | 69 × 69 × 21 |
| [E-05 Strip marker family](strip-markers.svg) | `LightAmber`, `LightRed`, `LightStripGreen`, `LightStripBlue`, `LightStripS` | 250 × 34 × 20 |
| [E-06 Strip marker components](strip-marker-components.svg) | `LightStrip_Housing` | 250 × 34 × 15.1 |
| E-06 | `LightStrip_Lens` | 206 × 24 × 5 |
| [E-07 Common fastener](common-fastener.svg) | `LightBolt` | 14.03 × 6.35 × 16.2 |

The 15 native part IDs have the `RoverLights_` prefix. Width, height and depth
are Blender X, Z and Y respectively. Both the round and strip marker families
use two shared prototypes each, a housing and a captive lens. Every color
variant in each family uses its common geometry and a lens material override.
The strip family has one 250 mm length and 5 optical dies per lens. The 15.1 mm
deep housing is a continuous cast shape with 0.7 mm chamfers and integral raised
lens and fastener seats. Each variant draws 1 W, mounts at Y = 0, and shares two
end bolts with a 229 mm pitch.

All five projector assemblies use a complete 97 × 90 × 84 mm optical module.
Each uses the canonical front housing and rear seven-fin cassette. The two housing
castings meet directly at a single local Y = 12 mm seam and have matching 0.7 mm chamfers. Modules are
placed at 125 mm pitch, yielding a 28 mm gap between housing faces. Each plain
34 × 32 × 28 mm chamfered spacer inserts 3 mm at either end. Opposite brackets
and pins are common, with one pair per assembly and a hinge height of 72 mm
above the mounting plane.
The longer bars preserve that kit of components and repeat the optical module
and spacer. The weathered stainless steel 304 bracket has a straight tapered side, a 0.7 mm outer
chamfer and one integral mounting foot, 35 × 8 × 50 mm, flush at the mount plane. The optical
ring and pivot bushing use charcoal metal. The asymmetric V-chip and bent
cooling fin are also captured in the component views. Where useful, a drawing shows the mounting
plane, hinge axis and fastener pitch.

The `LightBolt` prototype has a solid 16.2 mm hexagonal head across corners,
14.03 mm across flats and a thickness of 6.35 mm, finished in stainless steel 304.
Every exposed bolt placement in the projector and strip marker families
shares this geometry at an appropriate uniform scale. The round markers use
their existing captive lens and lock-ring housing. The following corner spans
and counts describe the 124 fastener placements shown in the drawing families.

| Placement | Head across corners (mm) | Thickness (mm) | Scale | Count |
| --- | ---: | ---: | ---: | ---: |
| Projector pivot | 16.2 | 6.35 | 1 | 2 per assembly |
| Projector bracket foot | 9.4 | 3.68 | 0.58025 | 4 per assembly |
| Projector service plate | 2.8 | 1.10 | 0.17284 | 4 per optical module |
| 250 mm strip marker | 9 | 3.53 | 0.55556 | 2 per assembly |

The vector drawings keep orthographic elevations and dimensions legible when
zoomed. Each sheet shares scale across its rows. Columns marked `×2`
are enlarged profile views, and the scale bar belongs to the base views.
Individual measurements are physical millimetres, independent of the drawing
scale. The assembly views are at frame 0. They depict visible rendered parts,
with picking and collision geometry omitted. See [dims.json](../dims.json)
for the shipping dimensions, collision guards and mesh budgets.

## Regenerate

From the repository root, with Blender on PATH:

```sh
blender --background --factory-startup --python-exit-code 1 --python tools/modeling/blueprints.py -- mods/ooo-electrics/art/blueprints.json
```

The [manifest](../blueprints.json) names all authored assembly files and the
reusable collections in `Library.blend`. The [shared drawing tool](../../../../tools/modeling/blueprints.md)
measures evaluated geometry in those Blender files on every run. To review
only E-01 and E-02, add `--sheet projector-family --sheet projector-components`.
For a draft, also add `--output mods/ooo-electrics/art/out/blueprints`.

After changing a model, regenerate and check the affected SVG. Review the
manifest's feature points, notes and fit measurements alongside the model.
Keep the original approved design study as a historical reference.
