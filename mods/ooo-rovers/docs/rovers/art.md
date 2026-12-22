---
type: Guide
title: Making the rover models
description: The Blender pipeline, texture sets, realism targets, the game's rules for meshes and the fidelity checklist for the final pass.
tags: [rovers, art, blender, textures]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

# Sources

Shapes follow published dimensions and the photographs in `art/reference/` (one folder per topic, `SOURCES.md` with page,
author and licence each). Photographs guide the eye; none of their pixels go into a texture.

# Pipeline

The bespoke wheels, motors, suspension, mast and seats retain their procedural Blender sources. The cores, batteries
and four chassis are linked collection assemblies authored in `art/Library.blend` and their individual `.blend` files.
The shared [part modeling tools](../../../../docs/part-modeling.md) export `art/Parts.source.xml` to the native asset
catalogue. Use `art/make.ps1 [-Part <Name>] [-Stage model|bake|export|preview|blueprints]`.
Blender 5.3 headless (`--background --factory-startup --python`), 5.1 if a feature fails; the Blender MCP for looking
and trying things out. Each family has a module (`wheels.py`, `motors.py`, `corners.py`, `rockers.py`, `chassis.py`,
`mast.py`) over shared helpers (`geo.py`: lathe, sweep tube, bolt, weld bead, bevel, coil; `surfaces.py`: procedural
materials; `bake.py`; `export.py`; `check.py`). `art/*.blend` keeps the built scenes with materials.

Look at `mods/the-dish/art` first: export, hull and bake rules there already satisfy the game.

What exists, in `art/` (`out/` is scratch and not in git):

| File | Does |
|---|---|
| `dims.json` | parts.md's numbers plus the pivots and joint points the art chose; the only source of sizes for every script |
| `Library.blend`, `Parts.source.xml` | authoritative reusable static geometry and native metadata, including the nine static assemblies and the existing bespoke part definitions |
| `blueprints.json`, `blueprints/`, `showcase.json` | measured SVG design sheets and repeatable render configurations; see [blueprint index](../../art/blueprints/README.md) |
| `spec.py` | reads `dims.json`, builds left-hand parts from their right-hand twins (`mirrorOf`), names meshes, hulls, textures |
| `geo.py` | closed solids in part space (`Shape`: revolve, lathe, cylinder, tube, box, beam, sweep, coil, bolt ring) |
| `blockout.py` | every part as simple shapes, `out/blockout.blend`; kept as `art/blockout.blend` |
| `<family>.py` | bespoke procedural modeling and the historical construction of the modular bodies; the latter's current source is the linked Blender library |
| `surfaces.py` | the procedural surfaces a material slot `<Set>_<Surface>` names |
| `surfaces_<family>.py` | a family's own surfaces, keyed `<Set>_<Surface>`, with their own node builder if they need one; they win over `surfaces.py` (`surfaces_wheels.py` paints every wheel) |
| `bake.py` | Cycles bakes those surfaces into the set's atlas, straight to `art/textures/` |
| `keep.py` | `art/<Name>.blend`: the finished part wearing its installed textures (relative paths, nothing packed) |
| `baja_*.py`, `wheel_*baja.py`, `rally_lamps.py` | the Baja trucks and the rally lamps: light meshes with maps baked from detailed ones, kept in `art/<Name>.blend` and exported from there ([baja-trucks.md](baja-trucks.md#models)) |
| `ship_masters.py` | brings masters baked larger than they ship down to that size |
| `textures.py` | flat 1024 maps for every set that has no finished part yet; PNG writer |
| `export.py` | `assets/Meshes/OutOfOptions_Rover_<Name>.glb` (render and `_VM` meshes) and `OutOfOptions_Rover_<Name>_Collision.glb` (hulls from `dims.json`) |
| `check.py` | the exported files against `dims.json` (below); plain Python with numpy |
| `preview.py` | fixed views, a sheet of several, a photograph beside a render; `--light daylight` (what `make.ps1` uses for finished parts) is a high sun and a clear sky over pale ground, the light to judge metal in |

`./make.ps1` runs the authoring pipeline (`-Part`, `-Stage model|bake|export|textures|keep|check|preview|blueprints`, `-Samples`) in about 80 s with a
GPU: 15 s for the block-out, about a minute per finished wheel (most of it the first Cycles start).

For a static assembly, edit the linked collection or adjust instance placement, then run `-Stage export`,
`-Stage check`, `-Stage blueprints` and `-Stage preview`. The native source includes the existing part
IDs and physics declarations. Legacy model, bake and keep stages skip the modular assemblies. The shared
export writes one render and one host-only collision atlas for these nine parts.

The `textures` stage invokes the repository's `mods/ooo-launch-complex/art/complex/basis.py` encoder with
`KSA_ROVER_ART_ROOT` set to OutOfOptions' art directory. This reads the local PNG masters and sizes, writes KTX2 files and
sidecars under OutOfOptions' assets, and records the hashes in `art/textures/encoded.json`. The release stage checks those fingerprints.

Conventions the scripts keep:

* Blender holds a part upright: part (X, Y, Z) is Blender (Y, Z, X), so +Z is up and +X outboard in the viewport;
  `geo.TO_PART` turns it back at export, with glTF's own Y-up turn switched off. Objects are named `OutOfOptions_Rover_<Name>_<Sub>` with the
  origin at the pivot; their mesh data is relative to it. Each part is one collection.
* The chassis, cores and batteries have their original physical `Body` subpart, plus render-only visual details.
  These details carry no collision, picking geometry, mass or physics modules. The mast is `Base` and `Head`.
* Hulls in `dims.json` are given in the space of the sub-part named by `on`. Wheels and motors have no fixed sub-part:
  their hull is a cylinder on the spin axis, the same in any turn.
* A wheel's `diameter` is the skin (physics' `R`); grousers stand on it, so the mesh reaches `R + h`.
* Texture files are named as their ids: `art/textures/OutOfOptions_Rover_<Set>_{Diffuse,Normal,ORM}.png`.

`check.py` refuses: a missing or extra mesh or file, a mesh whose node is moved, more than one primitive, open edges or
an inside-out shell (after welding seams), a part over its triangle budget, a picking mesh of 400 triangles or more, a hull
that is not closed and convex, a spinning sub-part not centred on its axis, sizes off by more than 2 mm (wheel, motor,
chassis, core, battery, mast), a corner or rocker-bogie whose pieces do not reach their hub and joint points, a texture
of the wrong size, and overlapping UVs on uniquely baked atlases. Shared paint tiles allow UV reuse and require finite coordinates within the atlas.

## How the pilot wheel is made (copy this for the others)

`WheelChevron` in `wheels.py`, class `Chevron`, after the Curiosity photographs and research section 3.2:

* **Skin as one closed shell with real holes**: every angle line carries its own breakpoints across the width, so marker
  holes, lips and the crown join without T-junctions. Faces with extra points on one side are fine (the exporter
  triangulates them). The skin is 1.6 mm thick, not 0.75: it reads the same and keeps the two faces apart.
* **Tread**: grousers are swept chamfered trapezoids standing on the crowned skin, 0.5 mm sunk into it, one closed solid
  per bar; overlapping solids are allowed. 19 chevrons (a V, each arm broken once by a short step), then 8 straight bars
  and three rows of marker holes 25 degrees apart, which read M S C in Morse across the width.
* **Inner**: hub as a revolved profile with radial ribs, six flexures as swept bands that curl from the hub and land on
  a band along the stiffening ring, socket-head bolts. It stays outboard of the mounting face, so the hub motor fits.
* **UV atlas shared by both sub-parts**: outer skin unrolled over the top quarter, inner skin under it, lips and
  ring in thin strips (`Shape.revolve(uv=...)` unrolls and pins), every other face smart-projected and packed below.
  Packing ignores pinned islands as obstacles, so the pinned faces are hidden while it packs. Density: skin 12.7 px/cm,
  everything else 9 to 10.
* **Surfaces** (`surfaces_wheels.py`): black anodised skin with turning lines; wear that a person believes: long soft
  scuffs in the rolling direction that polish the anodise rather than cut it, short stone nicks each with its own
  length, angle and depth (one in some cells of a Voronoi pattern, so they never line up), sparse shallow dents with dust
  in them, peening; grouser tips and convex edges worn to bare aluminium and rounded in the normal map so they catch the
  light; dust packed by a 4 mm occlusion at the foot of each grouser and in corners, a thin film elsewhere; bright
  machined hub with turning rings; brushed titanium flexures; steel bolts. Masks come from Cycles' occlusion and bevel
  nodes in object space, so they follow any shape. Judge it with `preview.py --light daylight`: under a dim sky bare
  aluminium has nothing bright to reflect and reads dark.
* **Avoid**: Blender's `pack_islands` moving pinned islands; projecting large flat rings (lips, rings) with smart
  project, which wastes most of the atlas; `revolve()` and the wheel's own angles count from different axes (+Z toward
  +X, and +X toward +Z), which matters for sectors.

## The other wheels

`wheels.py` keeps the pilot and the shared pieces (`Slots`, `unwrap`, `catmull`, the skin); every other wheel is a
class in its own module, listed in `wheels.MODELS`, that inherits what it can and lays out its own atlas.

* **`WheelFineTread`** (`wheel_finetread.py`, Perseverance, 24 072 triangles): the pilot's skin without marker holes,
  2 mm thick, crown 3.9 mm; 48 grousers 10 mm high, 3.4 mm across the top, each a gentle S that shifts 0.6 of a pitch
  from edge to edge; a hub with 12 radial pockets and six bosses; six spokes 21 x 9 mm that run straight out to 0.7 R
  and curl a quarter radian into clevis pads bolted to a deep ring a third of the width from the outboard edge.
* **`WheelScout`** (`wheel_scout.py`, Spirit and Opportunity, 11 856 triangles, one sub-part): the pilot's skin with a
  15 mm crown and deep lips, 25 straight bars 5 mm high; the outboard face is a machined rim ring and hub plate joined by
  8 spiral flexures over amber foam, 12 real holes in the plate (Blender's exact boolean; `cut()` folds away the
  slivers it leaves, which check.py would see as open edges), a centre cap and pan-head screws. A hub barrel reaches
  back to the mounting face, where the motor flange sits. Its atlas is denser (24 px/cm) because the wheel is small.
* **`WheelMesh`** (`wheel_mesh.py`, the Lunar Roving Vehicle, 59 840 triangles): a real plain weave, since the game has no
  see-through. Two families of 72 wires cross at 45 degrees along loxodromes of the tyre's profile, so the cells stay
  square from bead to crown; every crossing is one vertex where one wire lies over the other, alternating along both.
  Each wire is a closed triangular tube, smooth shaded (`round_faces`, which `wheels.build` honours), 2.6 mm across with
  cells about 2.5 times the real ones: finer wire shimmers at 20 m and breaks the budget. 32 riveted titanium chevrons
  (two arms each, the raised arm 0.3 mm clear of the lower one: faces that touch bake black and the bake fills them
  from elsewhere), bead clamps, and under the mesh the rim drum, the bump stop (a ring at 0.79 R on 20 arched hoops per
  side), the spun disc with a pressed bead and two rivet rows, the hub and a white domed cap. The atlas is laid out by
  hand except a packed remainder: wires unrolled into strips, every turned part unrolled into a band, straps in cells,
  and every stud (rivet, washer, screw) in a small cell of its own, its top flat with its sides around it. Packed, the
  thin rings wasted their middles and the studs fell between texels and rendered black or hollow.
* **`WheelSpring`** (`wheel_spring.py`, the shape-memory spring tyre, about 55 500 triangles): 96 helical coils of 6 mm
  bronze-brown nickel-titanium wire, 48 mm across at a 30 mm pitch, six points a turn, each from bead to bead over the
  crown; neighbours run half a turn apart so their turns thread between each other. The real coils are finer and number
  in the hundreds; fewer, fatter ones read as the same dense mat at 1 m and do not shimmer at 20 m. The coil ends run
  into machined bead clamps; the rim (`Inner`), about 0.68 R across, has twelve ribs on its outboard face, screw rows
  between them and a dish down to a mounting disc with a bolt circle at the hub face; its drum is dark, as the inside
  of the real tyre looks through the coils. The coils are unrolled end to end into rows across the top of the atlas,
  the rest as on `WheelMesh`.

## Cores, batteries and bodies

### Shared physical design

The revised static library uses a nominal 12 mm across-corners solid stainless 304 bolt head with a
6.35 mm exposed height and a single chamfer. It has 32 render triangles and three 128 px material maps.
The hex head is proportionally scaled on smaller fittings. Mounting washers remain on the existing base
mesh. Precision connector screws and rivets retain the appropriate original design. The core cooling fin and protective guard,
the lunar frame chords, uprights, mounting pads and cross tubes, and a Dune mounting plate have linked
collections and native render-only `OutOfOptions_Rover_Visual_*` subparts. The cosmetic parts use positive
instance scales and the existing material atlases for their respective families. The body continues to own
all editor picking, collision and physical interfaces.

The four chassis retain their individual material atlases and UVs. In the body meshes, 1,159 small rivets,
button heads and threaded insert details were simplified after verifying their closed shells and small
surface envelopes. The wheel, hub motor, suspension and other bespoke native meshes are retained.

The initial mesh-reuse pass measured against the integration starting point `8f82873d`:

| Render geometry | Original | Revised |
|---|---:|---:|
| Nine static parts, unique triangles | 101,816 | 71,602 |
| Nine static parts, placed triangles | 101,816 | 88,370 |
| All 27 parts, unique triangles | 416,872 | 386,658 |
| All 27 parts, placed triangles | 416,872 | 403,426 |
| All 27 parts, native mesh storage | 18,067,292 B | 16,932,120 B |

The nine static assemblies use 30 distinct render meshes across 507 placements. Those include 394 hex heads,
24 cooling fins, 12 core face plates and five arrows. The seven non-core picking meshes and their 18 convex hulls
retain the original vertex sets to 1 µm. The core envelopes, hulls, centers of mass and top connectors follow the
100 mm case height. The mount plane stays at zero. The counts above exclude the separate cart pack.

### Rover cores

CoreS measures 150 × 200 × 100 mm and uses 1,908 triangles across 52 placements. CoreM measures
300 × 400 × 100 mm and uses 3,500 triangles across 93 placements. Both use a single physical body. The tiny
core has one lid, one square stainless handle over one five-light panel, one rear cable terminal and one bank
of four fins on either side. The medium core doubles these fittings and leaves a 1.5 mm seam between the lids.
Both carry a 75 × 27 mm OOPS placard with its front edge aligned to the front lid bolt centres and reuse one arrow mesh for forward on the lid and up at the rear. The medium core's face plates align with the outer lid edges and have the same 7.25 × 7.75 mm lid-bolt inset as the tiny core.
The marked lid materials share the plain lid mesh and normal, with separate diffuse and ORM maps for the two
Daishi engravings. Keep distinct PartModel keys for these material variants.

The PNG masters in `art/textures` are the source for the current core finish. Repeated plates, fins and edges
share regions in `CorePanelFinish`. The cooling fins have four UV layouts of the same 12-triangle geometry, each reused six times across the two cores. The APG-inspired, unbeveled 145 × 14 mm profile tapers from a 1.5 mm root to a 0.12 mm tip. The outer rows of each bank are 136.3 mm long. Each broad face has fine scratches, local smudges and rub wear in a satin graphite-gray finish. The skirt uses the established muted yellow metal. The top and side plates have a flat satin-steel finish, with the surface shading from the physical bolts and raised panel edges. Grime and weathering are sampled from the feature-free faces of the battery's baked paint atlas, with irregular deposits near the seams and corners, more dirt toward the bottom of vertical panels, and a corresponding increase in roughness and reduction in metalness. The plate normal maps and grease-pencil artwork are preserved.
The shared set flag protects these atlases from placeholder generation. The core textures use full-resolution
UASTC with encoder quality argument 15. Run `./make.ps1 -Part CoreS,CoreM -Stage textures` after editing masters.

The APG-inspired fin revision passed the deterministic shared exporter check, all rover mesh and atlas checks, the Release build and stage validation. Native KSA 2026.12.7.6067 studio captured both cores from the exported XML, GLB and KTX2 maps, including the outer-row scales and left-bank rotations. The approved yellow skirt is preserved.

### Batteries and chassis

* **Batteries** are sealed packs in white thermal-painted aluminium cases, with retained weathering, vertical side ribs,
  hazard bands and Daishi artwork. A single-chamfer case and lid, shared yellow core skirt, four lid and four mounting
  bolts, two banks of APG-inspired cooling fins on each side, one squared U handle, one compact red/black Y cable and
  five green square status indicators replace the former layered feet, top crossbars, wrapping wires and duplicate
  handles. The lid bolt insets are 7.25 × 7.75 mm, mounting bolt insets are 6 mm, and the centred OOPS placard's outer
  edge aligns to the cable-end lid bolt centres. The normal map and the existing 1024 battery atlas are retained.
  Only obsolete baked shadows on the exposed casing and lid were retouched in the diffuse and ORM masters (6.72% and
  6.92% of their pixels respectively). The yellow skirt samples the clean underside tile of `CorePanelFinish` on its
  upper face, preserving the core's worn yellow finish without carrying scaled bolt marks into the new layout.

  | Part | Nominal W × D × H (mm) | Original placed tris | Revised placed tris | Revised body tris | Placements |
  | --- | ---: | ---: | ---: | ---: | ---: |
  | BatteryS | 140 × 200 × 80 | 4,688 | 1,780 | 468 | 38 |
  | BatteryM | 300 × 400 × 160 | 5,080 | 2,052 | 644 | 46 |
  | BatteryL | 450 × 600 × 240 | 5,384 | 2,324 | 820 | 54 |

  The family uses 6,156 placed triangles (59.4% fewer) and 2,684 unique referenced triangles (79.5% fewer than 13,072).
  Its 15 distinct collection meshes include the three physical bodies, exact linked hex heads, four core fin UV variants,
  the core terminal assembly, cable entry plate, stem and OOPS placard. The battery-specific handle, skirt and green status
  panel are shared by all three and derived from the corresponding core geometry. See the measured [R-09 battery drawing](../../art/blueprints/battery-packs.svg).
  Physical part templates, first `Body` subpart, picking meshes, hulls, attachment points, masses and energy capacities
  are retained. In the pinned KSA loader, `Part` creates the current template subparts and `PartTree.Deserialize` reapplies
  saved module state in overlapping subpart slots. Since the altered later slots are stateless visual meshes, existing saved
  batteries should acquire the new visuals while retaining their state. The seven prebuilt craft and battery-containing test
  craft with full subpart lists are regenerated; the legacy Body-only sample fixture remains valid by the same loader rule.
  The deterministic exporter, all 27 part mesh and atlas checks, and the Release stage validation passed. The approved model
  views use the KSA-like Blender profile. Live native rendering and old-save loading were not part of this iteration.
* **Bodies** (`chassis.py`, one texture set each, 2048 with a 1024 ORM): plain structure. The picking mesh is the
  collider boxes of dims.json, so a held part snaps where it will rest.
* **ChassisS** (10,894 placed triangles): the Mars rovers' warm electronics box in small. The box wears a gold multi-layer
  blanket that bows and wrinkles (a subdivided box pushed out and creased, plus a deep crinkle in the normal map), taped
  at the seams and corners and held by white buttons; machined pads stand through it at Z 0.12 on both sides, flat at
  Y +-0.23, where the rocker-bogies go. A carbon composite deck with an aluminium closeout and a 9 by 13 grid of threaded
  inserts at 50 mm pitch floats on six titanium flexures; laced harnesses run under its edges in P-clamps; a white
  radiator patch on the back, a connector bulkhead on the front, a riveted belly plate. CoreS and BatteryS sit on the deck.
* **ChassisM** (23,856 placed triangles): Curiosity's body as a white-painted aluminium box: corner angles, lower longerons,
  splice straps and rows of rivets show its panels; machined pivot pads with a bearing ring and cap screws stand flat at
  Y +-0.55 around Z 0.27 for the rocker-bogies; lifting handles on both sides; louvred vents and a connector bulkhead on
  the front under the deck's overhang, gold harnesses from it round the corners and aft to the pads; a radiator with
  its serpentine coolant pipe on the back; a stiffened belly. The deck (insert grid at 100 mm) keeps everything below
  its top: harnesses run in troughs along both edges and the differential bar lies across a lowered shelf at the back,
  on a central pivot with rod ends. CoreM goes on the front of the deck, BatteryM behind it, the mast at Y 0.35, Z 0.75.
* **ChassisL** (15,680 placed triangles): the Lunar Roving Vehicle's frame. Each side rail is a welded truss of two box chords,
  posts and diagonals in grey-blue paint, with brushed plates bolted on where the corners mount (Z -1.1, 0 and 1.1,
  flat at Y +-0.50); round cross tubes with flat gussets, end beams, and hinge knuckles at Z +-0.6 where the real frame
  folded for the lander. Bare beaded aluminium floors cover the rear deck and the crew area; two seats stand on the
  crew floor (tie-down plates at Z -0.42 and 0.12), with a lowered foot well and two angled toe boards with raised
  tread in front of them (Z 0.4 to 0.8). In front, an open bay between two channels (Y +-0.25, Z 0.84 to 1.50) with a
  beaded tray at X -0.068, rubber pads, drain holes and a connector on its back wall takes a BatteryL; cables run from
  it along both rails to the rear deck in P-clamps. Its colliders leave the bay open (dims.json), so a battery snaps
  onto the tray. A seat is about 0.62 m wide with its armrests, so two side by side overhang the rails by a few
  centimetres each side, as on the real rover. CoreM goes on the rear deck.
* **ChassisDune** (16,612 placed triangles): a desert racer's welded chromoly space frame in satin dark powder coat, worn to
  steel at the edges and dusty low down. Box-section lower rails flat at Y +-0.60, round upper rails that are also the
  cockpit's door bars, posts, diagonals in the side bays, floor and top cross tubes, bent bumpers front and back, weld
  beads where tubes meet, gussets at the hoops. Thick plates bolted to both rails at Z +-1.25 take the corners. A riveted
  aluminium floor pan at X -0.10 runs from the tail to the firewall at Z 0.8: the two seats stand on it between the side
  walls (Y +-0.57) in front of the hoop, and behind the hoop it is a tray with tie-down rails, rings and straps for two
  BatteryL side by side (Y +-0.25). The roll hoop (2 inch tube, Z -0.45) bends round to its top bar at X 1.175, with a
  harness bar, two braces back to the rails and a bar of four round lamps in front of the top. A bare skid plate curves
  up under the nose; a beaded, desert-tan hood with quarter-turn fasteners covers the nose, and CoreM goes on it. The
  colliders follow: floor, side walls, nose, tail, hoop and lamp bar (dims.json); the braces have none.

## Motors, suspensions and the mast

`motors.py` builds the motors and holds the kit the running gear shares (`corners.py`, `rockers.py`, `mast.py`):
`turn()` makes a whole turned body from one outline of `(radius, y, surface)` points, so a flange, can and gearbox of
different finishes are one shell with no buried end caps eating the atlas; `Paint` tags faces by surface and gives
turned surfaces a second slot for faces square to the axis, so turning rings run round the sides and about the axis on
the faces; `build_set()` builds every part of a set, packs one atlas over them, keeps the part asked for and makes a
left-hand part from its right-hand twin with the twin's UVs. `surfaces_motors.build` paints them all: turned rings,
cast pitting or brushing, edges rounded in the normal map and worn to the metal under paint or anodising, paint chips,
dust on faces that look up and packed in corners.

* **Motors** (`Motors` set, 3 628 to 5 868 triangles): each stands on a bare flange with its cap screws (the face that
  meets any body or suspension) and drives the wheel through the rotor flange. `MotorS`: black anodised brushed motor and
  a three-stage gearhead, one connector with an amber lead into a flange grommet. `MotorM` (Curiosity): narrow motor
  end, brake ring, two stepped gear stages joined by bare flanges with a screw every 30 degrees, a main and an encoder
  connector, the flat amber harness tied in white. `MotorL` (LRV): white painted sealed can with rolled beads, bare
  harmonic drive housing, two round connectors with knurled rings and braided conduits that lie along the can into the
  flange, a riveted data plate, a filler boss; the rotor is the brake drum with cooling ribs and five wheel nuts.
  `MotorXL` (road in-wheel motor): finned cast can, junction box with three orange high-voltage cables through glands,
  a ventilated disc on its hat with five studs, a caliper on a bracket straddling the disc.
* The four share one 1024 atlas, which allows about 5 px/cm; they sit inside their wheels, where that holds up.
* **Corners** (`corners.py`, about 12 600 and 13 500 triangles): a bolted foot plate carrying the hinge lugs, the
  damper's top clevis and the steering actuator's clevis; A-arms of welded tube with bushings on short pins (open in the
  middle so the coil-over passes), a ball-joint yoke, rubber boots; the upright a cast channel with ears over the ball
  studs, a ribbed hub flange and a steering arm; a coil-over (body, threaded collar, chrome rod, bump stop, eyes);
  the steering actuator a screw housing with its motor can and lead. `CornerL` is the LRV look (off-white arms, bare
  bracket, gold damper, steel spring, amber harness tied along the upper arm), `CornerXL` a desert race truck's
  (gunmetal powder coat, blue coil-over with piggyback reservoir, dual-rate black springs with a slider ring).
  The game swings the hub on the virtual arm with the upright held upright, aims each arm at its ball joint and the
  damper halves at each other, and stretches `Coil` and `TieRod` from their pivots. So the arms run parallel to the
  virtual arm (hub minus `Pivot`), which makes a held-upright upright what they really do to first order; the spring line
  runs between the arms from the foot to the lower arm; the spring seats belong to `Coil` and ride with it (they slide a
  few millimetres on the round body and rod instead of the coil leaving them); where the spring line crosses an arm the
  tubes bow out round the coil, and the brace of that arm drops below it.
  `corners.py --part <Name> --poses` poses the corner with its motor and the wheel blockout at both ends of travel and
  full steering, lists clashes between pieces that do not touch by design, and renders each pose to
  `out/previews/<Name>-pose-<pose>.png`; both corners are clear in every pose.
* What the poses cannot hide: an arm of fixed length cannot follow a translating upright exactly. At full travel each
  arm ends short of its ball joint by up to 2.6 cm on `CornerL` and 4.8 cm on `CornerXL` (it was 15 cm with arm lines
  meeting at the virtual pivot). The steering actuator stretches by up to 31 percent at full lock, which reads as an
  actuator extending.
* **Rocker-bogies** (`rockers.py`, about 20 200 and 18 000 triangles per hand): laid out after the Perseverance drawing
  and the Curiosity photograph in `art/reference/rocker-bogie/`. A cast rocker hub on the pivot housing (square bolted
  foot, gussets) with its bolted bearing cover and the differential crank on top; the front tube slopes down and out to
  the front steering actuator, the rear tube runs to the rocker's bearing inboard of the bogie hub. The bogie's front
  leg runs straight to the middle wheel's hub plate, its rear leg to the rear actuator. Actuators: bearing ring, black
  ribbed gear housing, motor can with a round connector. Forks: the output flange with its hard stop, a gooseneck that
  runs inboard just above the wheel, down past its inner side and out to the hub plate, a gusset in the bend. Harnesses
  ride on top of the tubes, tied, with a service loop at the bogie pivot and at each fork. `RockerBogieM` is
  black-coated titanium with dark cast hubs (Curiosity), `RockerBogieS` bare titanium and light fittings (Spirit).
  A long bent tube is built as several closed pieces (`bent_tube`), because one island round a bend folds over itself
  in the atlas. The left hand is the right one mirrored, sharing its texels.
  `rockers.py --part <Name> --poses` poses it with the fitted motors and wheel blockouts (M: `MotorM` and
  `WheelFineTread`, S: `MotorS` and `WheelScout`) at both rocker and bogie limits and at 90 degrees of steering either
  way, alone and together; no pose of either hand clashes. The atlas allows 4 px/cm on M and 7.6 on S.
* **Mast** (`mast.py`, about 8 300 triangles, 10 px/cm): a round bolted foot with gussets (it sits on a deck or a round
  tank alike), the deploy hinge between clevis plates, a white tube with stiffening collars and the amber harness tied
  up its forward side to connectors at the foot, the pan actuator with its motor can at the top. The head turns above
  0.93 m on the actuator's flange: a yoke with the tilt actuator, the camera head with a wide stereo pair and a narrow
  navigation pair (barrels, sunshades, coated glass), heat-sink fins on top and its lead in a loop that takes the pan.

## Seats

`seats.py` builds both seats into the `Seats` set (one 1024 atlas, 2.6 MB: download size wins over texel density here, so
they have 3 px/cm, under the 8 px/cm rule below; their atlas is 30 % used, the long thin webbing islands pack badly). They are
**the one exception to the part axes**: Wing Walker's External Seat axes (+X forward, -Z up; [parts.md](parts.md), "Seats") with
its eye point, but the mount only 0.142 m below the origin: kittens' legs are too short to need chair legs. `seats.py` gives every point as forward,
side and height above the mount (`W(x, y, u)`), and turns the objects upright in Blender only (an object turn, which
export.py ignores; the bake's dust and the previews need it). The Door sub-part has no model, so `dims.json` lists only
`Seat` and gives the door's place as `door`; picking meshes and colliders are the three hull boxes (`blockout.seat`).
`check.py` holds them inside Wing Walker's chair. Mass centre and inertia come from mass spread over the model's surface
(`seats.py` prints `INERTIA`).

* **Rover Seat** (about 4 000 triangles), after the Lunar Roving Vehicle's seats: a pan frame and a hinged low back of
  25 mm bare aluminium tube with rounded corners, five straps by four on the pan and four by three on the back, woven
  over and under and sagging a little, four brackets (a bolted plate, a web and a saddle round the pan tube), a lap belt from anchors on the frame to a steel buckle on the pan.
* **Rover Bucket Seat** (about 4 700 triangles), after off-road suspension seats: one cloth shell (a U section swept along
  the side profile, bolsters rising at the sides, lower at the lip and the head) laced with black cord to a dark
  powder-coated tube hoop, a head pad, a dull orange five-point harness lying on the back and pan (shoulder straps out of
  slots under the pad, lap and crotch straps to a round buckle), on two flat rails with cross members and
  bolted foot plates, struts up to the hoop.

The weave is texture: `surfaces_seats.fabric` lays a wave pattern over the motors' builder, its pitch in metres on the
part (it measures the atlas's scale from the meshes). A bake takes one sample per texel, so the pattern is a smooth wave
at least four texels long: plain weave bumps 14 mm (webbing, belt, harness), mesh holes 16 mm. Both coarser than the real
cloth; finer ones turned into blotches. The Rover Seat's frame and crossed webbing follow
`art/reference/lrv-suspension/lrv-whole-vehicle.jpg`; the bucket seat has no photograph yet and follows the description above.

# What the game asks

* One material and one primitive per mesh, no see-through, no double-sided faces, real geometry for open mesh and spokes.
* Sub-part origin is the pivot; transforms applied; axes as in [parts.md](parts.md); glTF's axis turn undone by the exporter.
* Bakes never carry occlusion across a moving joint.
* Budgets (triangles): small wheel 12k, medium 25k, mesh wheel 60k, spring wheel 60k, motor 6k, corner 20k, rocker-bogie 25k,
  chassis 30k, mast 10k, cores, batteries and seats 6k. Picking meshes under 400.
* Texture sets use sRGB diffuse and data maps for normal and ORM (occlusion, roughness, metal). See
  `dims.json` for each atlas size, explicit map lists and encoding options. The core status panel also
  carries a separate emissive mask. Aim for 8 px/cm or more on parts a player stands beside.
* The PNG masters occupy 117.1 MB. The 74 installed KTX2 files occupy 31.0 MB on disk and transcode to
  about 205 MiB of BC blocks with the full mip chain. Only the compressed assets ship.

| Set | Parts |
|---|---|
| `WheelScout`, `WheelChevron`, `WheelFineTread`, `WheelMesh`, `WheelSpring` | the wheel, both sub-parts in one atlas |
| `Motors` | all four |
| `CornerL`, `CornerXL` | one each |
| `RockerBogieS`, `RockerBogieM` | left and right share |
| `ChassisS`, `ChassisM`, `ChassisL`, `ChassisDune` | one each |
| `Mast` | the mast |
| `CorePanelFinish` | core bodies, base plates, arrow, square handles, fins, face plates, terminals and cables |
| `CoreLid`, `CoreLidTinyMarked`, `CoreLidMediumMarked` | plain lid and size-specific Daishi markings |
| `Cores` | five-light status assembly and its emissive mask |
| `Hardware`, `OopsPlacard` | stainless fasteners and equipment badge |
| `Batteries` | all three |
| `Seats` | both seats |

# Making it look real

* **Metal is never one grey.** Machined aluminium: tool marks along the turning, roughness 0.25 to 0.45 in streaks, slight
  waviness in the normal. Titanium: darker, warmer, straw and blue heat tint near welds. Anodised parts: gold or black
  with bright worn edges. Zinc-coated wire: dull with bright rubbed tops.
* **Edges** carry a 0.5 to 2 mm bevel and a little wear, stronger on grousers and foot-height edges.
* **Dust** gathers from below and in corners, not evenly: a fine layer on upward faces, packed at the base of grousers and
  around bolts. Keep it neutral grey-tan so it suits Moon, Mars and Earth.
* **Fasteners, brackets, harnesses, connectors, tie-wraps, labels** sit where photographs show them. A clean cylinder without
  any is unfinished.
* Scale cues: bolt heads 8 to 13 mm, wire bundles 6 to 15 mm, weld beads 4 to 6 mm.
* Wear is long and faint, never stamped: rolling scuffs that polish the finish, a few shallow dents, dusty patches.
  Short bright lines and nicks repeat over a wheel and read as dashes printed on it, from near and from far.

# Metal in the game's light

What KSA's mesh shader (`Content/Core/Shaders/Mesh/MeshIndirect.frag`, `Common/Lighting.glsl`) does with a part:

* **Sun**: Cook-Torrance (GGX, roughness squared as alpha). Diffuse is `(1 - F) * (1 - metal) * colour / pi`; a metal's
  colour only tints its highlight (F0 = mix(0.04, colour, metal)).
* **Planet** (`Program.UpdatePlanetShaderData`): a second light from the planet's direction, the planet's colour, only
  near a world with air (Earth), dimmed like the ambient light by occlusion. The Moon and airless worlds give none.
* **Ambient**: the sky (inside the air only) and the stars, which are 0.004. In space the atmosphere's reflections are
  switched off ("we don't have a way to reflect the planet"), so a surface reflects black space.

So a fully metallic surface keeps no diffuse colour: lit only where the sun's narrow highlight falls, black elsewhere,
and black on the planet-lit side too. The stock parts' own textures (Core atlases, read from their BC7 blocks) use
metal 1 for most bare metal, with diffuse 0.52 to 0.6 and roughness 0.45 to 0.65, and a middle class at metal about
0.3; they read dark grey in orbit for the same reason. A sphere under the shader's sun, averaged over its lit side
(`brdfsim` numbers, display values):

| Surface | diffuse (sRGB) | metal | rough | mean | the brightest tenth |
|---|---|---|---|---|---|
| white paint | 0.87 | 0 | 0.5 | 0.66 | 0.83 |
| white paint | 0.75 | 0 | 0.5 | 0.57 | 0.72 |
| bare aluminium as photographed | 0.73 | 1 | 0.3 | 0.14 | 0.34 |
| a stock part's bare metal | 0.56 | 1 | 0.55 | 0.22 | 0.48 |
| aluminium for the game | 0.80 | 0.45 | 0.38 | 0.41 | 0.61 |
| dark grey anodising for the game | 0.22 | 0.1 | 0.5 | 0.18 | 0.28 |

### Satin steel on the linked cores

Use the stock battery housing and structural plate in a matching native studio view as controls. On a flat
24 × 24 texel patch of the stock structural plate, median sRGB was 126/124/124, roughness 0.596 and metal 1.
The diffuse standard deviation was about three 8-bit levels, roughness varied by 0.023 and the tangent normals
were almost flat. The battery case also had concentrated wear along seams. The core maps use original artwork.

| CorePanelFinish tile interior | Median sRGB (8-bit) | Roughness | Metal |
| --- | --- | ---: | ---: |
| Stamped plate | 190/190/187 | 0.588 | 0.494 |
| Stainless grip | 183/179/173 | 0.427 | 0.96 |
| Red arrow | 157/43/41 | 0.655 | 0.93 |

Keep broad steel faces quiet, with the strongest normal changes on the actual edges and shallow scratches. Use a little roughness variation across each face and keep the plate surfaces flat around the real fasteners. The graphite-gray cooling fins use a satin finish with local rubs and hairline scratches, shared with the lamp design philosophy.
Uniform RGB and roughness made the first flat sample look plastic. Heavy normal noise and large color patches
made the rough sample look like stone. Check broadside and grazing light before changing the whole atlas.

### Comparing Blender and the isolated KSA studio

Run the [core preview](../../art/core_preview.py) from `mods/ooo-rovers/art` with Blender 5.3. It snapshots
the linked assemblies, copies their materials into temporary scenes and writes to the ignored `out/core-preview`
folder. It never saves a Blender project, exports game assets or starts the game.

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
& $blender -b --factory-startup --python-exit-code 1 --python core_preview.py -- --parts CoreS --views front-quarter --width 640 --samples 4
& $blender -b --factory-startup --python-exit-code 1 --python core_preview.py -- --parts CoreS BatteryS CoreM BatteryM --views front-quarter rear-quarter top --width 960 --samples 8
& $blender -b --factory-startup --python-exit-code 1 --python core_preview.py -- --profiles studio solar native --width 3840 --samples 20 --device OPTIX
```

The first command uses the CPU and renders one angle with the game approximation, the default for fast modeling iterations.
The second compares the cores and batteries at matched angles, lighting, camera targets and physical scales.
The third covers both cores and eight angles on an NVIDIA OptiX device. Omit `--device OPTIX` for CPU rendering.
The plain PNG is the comparison frame. The two directional profiles also save the linear EXR and a `-AgX.png`
control produced from the same Cycles buffer.

| Profile | What the frame tests |
| --- | --- |
| `studio` | Standard orthographic showcase, four large area lights, blue ambient world, six bounces and AgX Medium High Contrast. Useful for geometry inspection. |
| `solar` | Direct Schlick-GGX response in a black world. This isolates the finish under one sun. |
| `native` | Blender approximation of the isolated game studio. Adds short-range contact shading and highlight glow to the solar profile. |

For a matched KSA capture use isolated mode, stars off, vertical FOV 32°, target `[0,0.040,0]` and distance
0.505 m for CoreS and BatteryS, target `[0,0.060,0]` and distance 0.877 m for CoreM and BatteryM. Each entry in `VIEWS` gives camera
azimuth and elevation followed by solar azimuth and elevation in degrees. Both solar profiles use the directional
response of stock Sol at RGB 9/9/9, a power of 2.2 for color inputs and the default SDR Hable curve at exposure
1.25 and gamma 2.2. The status light reads the red emissive channel as a scalar. Keep the ORM and normal images
in Non-Color mode. AO affects indirect illumination, so the direct response leaves it out.

The lighting setup accounted for most of the difference on the approved cores. With matched perspective and
framing, the original showcase lighting produced a mean absolute RGB error of 87.7 levels out of 255 against
KSA. One sun, black world, zero bounces and ordinary Cycles Principled with AgX reduced this to 16.5. The
direct shader with Hable measured 5.6. Adding approximate contact and glow measured 6.2 and improved separation
around the fins and status lights. These numbers cover only the front and rear quarters of the two cores.
Each 4K pair was box-averaged to 960 × 540, keeping pixels whose brightest native channel exceeded 12 and
whose solar projection was nonblack. Each view contributed equally.

Recheck the game settings and `HableFilmicToneCurve`, `MeshIndirect.frag`, `Lighting.glsl` and
`HableTonemapping.glsl` after KSA changes. Blender samples PNGs and full tangent normals. KSA samples
compressed mipmaps and reconstructs normal Z. The preview omits the game's shadow cascades, specular filtering,
planet lighting and reflections. Confirm the result in game before shipping.

### Legacy procedural surfaces

`surfaces.for_game()` adjusts procedural bakes. The authored core maps above bypass these adjustments.

* **Metal × 0.45** (`GAME_METAL`): bare metal goes in at 0.45, so just over half its colour lights like paint and
  shows its form on the planet-lit side; worn edges and polished spots stay a little more metallic than their
  surroundings and still catch the sun.
* **Roughness at least 0.34 for the metal share** (`GAME_METAL_ROUGH`): the sun's highlight spreads over a curved part
  instead of a pinpoint.
* **Whites at most 0.75** (`GAME_WHITE`, sRGB, a soft ceiling on the brightest channel) and **bright metal at most
  0.86** (`GAME_METAL_WHITE`): above that the game's sun blows them out to pure white and seams, holes and dust vanish.

Targets for the recipes (sRGB diffuse before the rule; metal and roughness as the recipe names them):

| Look | diffuse | metal | rough |
|---|---|---|---|
| bright machined aluminium (hubs, flanges, inserts) | 0.78 to 0.82 (`#c9ccd0`, `#ced1d5`) | 1 | 0.27 to 0.34 |
| titanium (flexures, straps, tubes) | 0.66 to 0.72, warm (`#b6b0a7`) | 1 | 0.36 to 0.46 |
| grey cast or forged metal (joints, plates) | 0.38 to 0.62 (`#64676c`, `#9c9ea1`) | 0.75 to 1 | 0.45 to 0.55 |
| steel fasteners | 0.65 to 0.68 (`#a8aaad`) | 1 | 0.3 to 0.32 |
| gold foil and anodising | 0.86 peak (`#dcab47`) | 0.8 to 1 | 0.14 to 0.33 |
| dark anodising, powder coat, tyres | 0.16 to 0.30 (`#38393c`, `#45494e`); never below 0.15 | 0.15 to 0.35 | 0.42 to 0.55 |
| white paint | 0.70 to 0.74 (`#bcbab3`, decks `#b4b3ae`) | 0 | 0.55 to 0.66 |
| rubber, black plastics | 0.15 (`#262628`) | 0 | 0.6 to 0.8 |

`preview.py --light game` gives a render the same handicap (black space, the sun, the planet's blue light from below on
the far side); judge colours there and on the `on-*` pictures of `parts-close` in the game.

# Daishi inspection marks

The original grease-pencil variations are in `art/reference/daishi/D01-grease-pencil-variants.png`.
The owner selected V01, V02 and weathered V03 for the final application.
`art/daishi.py` projects their strokes onto the selected surfaces in part metres during the atlas bake, including
roughness and metallic response. The marks retain the existing texture dimensions and part materials.

| Part | Placement | Variant | Width |
|---|---|---|---:|
| Rover Core M | Rear-left corner of lid below the forward markings, rotated 30 degrees clockwise | V01 | 54 mm |
| Rover Core Tiny | Rear of the lid, beside the forward arrow shaft | V02 | 30.5 mm |
| Rover Battery M | Front-left lid area between nameplate and terminals, rotated 17 degrees clockwise | V01 | 80 mm |
| Rover Battery L | Opposite lid corner between gauge and terminal, rotated 21 degrees counterclockwise | V02 | 115 mm |
| Rover Body M | Left white panel near rear lifting handle | V01 | 105 mm |
| Rover Frame L | Left corner of rear transverse beam | V03 | 125 mm |
| Dune Frame | Front-right tan hood near fasteners | V03 | 125 mm |
| Rover Body S | Underside of the belly plate near the rear edge | V03 | 115 mm |

The Rover Body M's broad exposed left panel is retained at normal UV density despite its centre being covered
by a splice strap. This fixes an existing hidden-face packing false positive while keeping its 2048 px atlas.

# Judging

`preview.py` renders each part from fixed views next to its reference photograph. Then in the game:
`tests/game/shots/parts.json` (each part, three sides, Moon light from 9 o'clock) and `rovers.json` (the ready-made rovers).

Final pass checklist, per part: outline matches the reference at first glance; proportions within 5 %; the parts that make it
recognisable are there (listed in the research page); no flat untextured area larger than a hand; roughness variation
visible in a moving highlight; seams and joints credible through the whole travel (pose at both ends); nothing floats or
passes through; icon readable; looks right beside a stock part.

The reusable cart running gear and its atlas are authored with the Pre Game cart body in the [cart Blender pipeline](../../../ooo-launch-complex/art/complex/cart_parts.md); the separate OutOfOptions GLB, XML and atlas are exported into this mod. Its tire sidewall carries the OWW short mark and its hub uses the approved One Way Works FAREWELL seal. The [spaceport art guide](../../../ooo-launch-complex/docs/complex/art.md#materials) describes the shared brand masters and pending render approval. The running-gear geometry and part IDs remain unchanged.
