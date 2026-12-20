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
| E-02 | `LightPod_Cooler` | 84.36 × 57.4 × 15 |
| E-02 | `LightBar_Spacer` | 34 × 32 × 28 |
| E-02 | `LightBracket` | 35 × 86 × 50 |
| E-02 | `LightPivot` | 15.5 × 21.6 × 21.6 |
| [E-03 Round marker family](round-markers.svg) | `LightButtonAmber`, `LightButtonRed`, `LightButtonGreen`, `LightButtonBlue`, `LightButtonWhite` | 108 × 108 × 54 |
| [E-04 Round marker components](round-marker-components.svg) | `LightButton_Housing` | 108 × 108 × 34.8 |
| E-04 | `LightButton_Lens` | 69 × 69 × 21 |
| [E-05 Long markers](long-markers.svg) | `LightAmber`, `LightRed` | 500 × 68 × 40 |
| [E-06 White strips](white-strips.svg) | `LightStripS`, `LightStripL` | 120 / 400 × 16 × 13 |
| [E-07 Common fastener](common-fastener.svg) | `LightBolt` | 14.03 × 4 × 16.2 |

The 14 native part IDs have the `RoverLights_` prefix. Width, height and depth
are Blender X, Z and Y respectively. The amber and red long markers use the
same geometry. White strips use a common thin cross-section with different
lengths. The round marker housing and captive lens form two shared prototypes,
with the lens material providing each of the five colors.

All five projector assemblies use a complete 97 × 90 × 84 mm optical module.
Each uses the canonical front housing and rear seven-fin cassette. Modules are
placed at 125 mm pitch, yielding a 28 mm gap between housing faces. Each plain
34 × 32 × 28 mm chamfered spacer inserts 3 mm at either end. Opposite brackets
and pins are common, with one pair per assembly and a hinge height of 72 mm
above the mounting plane.
The longer bars preserve that kit of components and repeat the optical module
and spacer. The bracket has a solid side and one integral mounting foot,
35 × 8 × 50 mm, flush at the mount plane. The optical ring and pivot bushing
use charcoal metal. The asymmetric V-chip and bent cooling fin are also
captured in the component views. Where useful, a drawing shows the mounting
plane, hinge axis and fastener pitch.

The `LightBolt` prototype has a 16.2 mm hexagonal head across corners,
14.03 mm across flats, a thickness of 4 mm and a 1.4 mm deep hex socket.
Every exposed bolt placement in the projector, long-marker and strip families
shares this geometry at an appropriate uniform scale. The round markers use
their existing captive lens and lock-ring housing. The following corner spans
and counts describe the 80 fastener placements shown in the drawing families.

| Placement | Head across corners (mm) | Count |
| --- | ---: | ---: |
| Projector pivot | 16.2 | 2 per assembly |
| Projector bracket foot | 9.4 | 4 per assembly |
| Projector service plate | 2.8 | 2 per optical module |
| Long amber or red marker | 18 | 2 per assembly |
| White LED strip | 7 | 2 per assembly |

The vector drawings keep orthographic elevations and dimensions legible when
zoomed. Each sheet shares scale across its rows. Columns marked `×2` or `×5`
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
