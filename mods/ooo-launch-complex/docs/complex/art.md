---
type: Guide
title: Making the launch complex models
description: Modules, shared materials, budgets, the Blender pipeline, what the game asks of static meshes, and how the models are judged.
tags: [launch-complex, art, blender, textures]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: stable
---

# Principle

Large surfaces share **tiling materials** laid out in metres. Small things share **atlases**. The 55 local materials
and one stock foil reference in `materials.py` cover the site, its interiors and the carts. Smooth normals let a 12-sided column look round.
Photographs in `art/reference/complex/` guide the eye. The local texture artwork is original. Sizes come from `layout.json`.

# Pipeline (`art/complex/`)

Blender 5.3 headless, `make.ps1 [-Module <name>] [-Stage model|surfaces|export|textures|check|preview]`. It uses the geometry helper in `mods/ooo-rovers/art/geo.py`
(`Shape`: boxes, lathes, sweeps, tubes).

| File | Does |
|---|---|
| `layout.py` | reads `layout.json`; site, building and rail frames; dome, egg and intersection functions |
| `kit.py` | module API: `piece(...)`, `prop(...)`, `place(...)`, `light(...)`, `collider_box/cylinder/hull(...)`, `interactable(...)` |
| `domes.py` | the geodesic frame, Mission Control observation bay and faceted glass |
| `materials.py` | the material table: metres per tile, preview shader, texture ids |
| `surfaces/*.py` | makes the tiling maps and atlases, procedurally, straight to `art/textures/Complex_<Name>_{Diffuse,Normal,ORM,Emissive,Alpha}.png` |
| `surfaces/compact.py` | applies the per-map sizes and records shared masters in `surfaces/shared.json` and `assets/PreGameComplex_Materials.xml` |
| `basis.py` | encodes the masters, refreshes the block format in each sidecar and reports the full-resolution texture budget |
| `core_foil_preview.py` | optional Blender preview cache for the native Core gold foil atlas; run with Blender's bundled Python and the matching installed game's `Content/Core/Textures` folder as the argument |
| `m_<module>.py` | one module each, listed below; a module never edits another's file |
| `export.py` | `assets/Meshes/Complex/<Module>.glb`, `assets/PreGameComplex_<Module>.xml`, and the merged `complex/game/Content/scene.json` |
| `check.py` | closed shells, winding, one material per mesh, budgets, kitten clearances (doors, stairs, gaps over 0.3 m at floor level), colliders against meshes, nothing in the craft's way |
| `preview.py` | fixed views in daylight and at night, at kitten height and from the air; a sheet beside photographs |

`.blend` files with the built modules stay in `art/complex/`; `out/` is scratch.

The entrance landings sit 25 mm below the interior floor. Their ramp and stair sections meet at the same height,
and the metal nosing also stays below the floor so their overlapping footprint cannot produce z-fighting.
The admin entrance uses the exposed concrete floor and lighter walking path. The old entrance mat was removed.
Road junctions, parking aprons and facility entrances share a non-overlapping pavement partition. Facility pavers and parking claim their footprints first, then the complete asphalt network claims its cores. A second pass adds 0.30 m kerbs to the exposed road boundaries, clipping them at connected roads and aprons. Road surfaces and convex collision cells use the same outlines, with the proving lane, its kerbs and its descending ramp united into a single hull.
The Astronaut Hall parking apron follows the adjacent road tangent. Its road-facing edge is separated from the outer kerb by approximately 0.30–0.43 m of grass, and the charging posts sit at terrain height behind the bays.
The plaza's west outline meets the curved Mission Control and Science Center aprons, covering the triangular gaps with the shared paver material. The pavement partition clips the shared boundaries before generating geometry and collision cells.
Dome arm shoes have horizontal seats on the ring beam and tapered upper joints that follow the arm.
The engine area road shares the grounds spur's cross-section at the entrance, including its tangent and collision surface. Its main road follows a cubic curve from that tangent and reserves the grounds parking footprint to keep the connection flush.
The ground station fence opening follows the tapered paver footprint with 0.6 m of clearance along the fence circle on either side. Three additional openings of 5.2 m give access from the north, east and south, and the fence colliders coincide with the straight rail spans between openings.
Road crossings follow their branch curvature and clear the junction mouths, with markings 20 mm above the road surface.
The 5 m asphalt tile has subtly varied exposed aggregate, sparse low-contrast hairline cracking and shallow surface relief.
Vertical printed signs use viewer-oriented UVs on both faces so the rear face reads correctly.
The suspended Mission Control screen banks, low bollards and artificial perimeter vegetation belt have been removed.
The dome plinths are exposed and the uplights sit 5.5 m beyond the plinth allowance, at the adjacent surface height,
with their lenses inclined 30° toward the building.
VAB walkway panels have an inset at each bend, with their arrows and wear in the shared paint atlas. Their opaque material avoids blended-depth artifacts and reuses the existing texture maps.
The proving-ground flood masts are now kept clear of the entry lane and its terrain ramp. The engine gate and flame-trench apron share exact boundaries. Mission Control's stair landings use the existing floor wherever it covers them, its raised tiers use disjoint radial collision cells, and the four dome plinths share a single footprint partition.
Mission Control's raised deck and VAB-side gallery use the same pavement partition for the visible slab and its convex support hulls. The 9 support hulls follow the 38 visible cells, including the gallery's straight inner chords. The perimeter is extracted from the union of those cells, and the fascia, glass and rails meet on a shared miter at each corner. Interior cell edges produce no railing branches. The stair notch meets the straight overlook edge, eliminating a disconnected triangular floor sliver and its overlapping glass panes.

Run `audit_colliders.py` with Blender's Python after exporting all modules. It tests convex hull and box intersections in site space, lists overlapping upward surfaces by projected area, and flags fully enclosed collision shapes in the same activation group. The exporter removes wholly contained boxes in that group. Curved shell wall panels deliberately meet with collision coverage at their seams. The audit includes these structural intersections for review.
The entrance and gallery pass audited 6,875 colliders. There were no upward surface overlaps in Grounds or wholly contained pairs in the same activation group. The remaining upward intersections include dome-shell joints, engine-yard barrier joins, and Mission Control tier and office wall joins. The gallery driving regression exercises the actual raised wheel-support surfaces.

The workdeck fascias use a closed mitered profile; the telescoping access bridges and their colliders have been removed.
Straight deck braces and ties meet the actual geodesic ribs at angular wall shoes. The lower braces seat into matching
blocks beneath the inner fascia.

For close inspection, open the affected module in the [Blender Lab MCP scratch loop](../../art/complex/cart_parts.md#fast-blender-reviews)
and use the same camera and material settings for each revision. The site pass used Blender 5.3.1 to check mesh silhouettes,
normals, linked textures and repeat placements. Check final glass, emission and shadows in KSA, particularly when EEVEE reports
a full shadow buffer in a complex preview.

Blender holds the site upright as it is (x east, y north, z up); the exporter turns it into the game's asset frame (+X up, +Y east, +Z north).
Pieces are cut so that a frustum test is worth something: at most 40 m across indoors, each building's shell in 4 to 8 sectors.

The launch pad's asphalt ramp and upper landing share a continuous mesh and one convex collider. The concrete deck and
grass banks terminate against the ramp instead of overlapping it. `check_pad_ramp` samples the exported visible and collision
geometry across the driving lane, around its crest and across the deck join to catch coplanar tops and duplicate support solids.

The plaza's parking row lies entirely on the paver slab. It uses that slab alone for support. `check_plaza_cart_bays`
samples the parked positions and the initial reverse lanes for duplicate statics.

The engine-test scorch atlas fans widen along V. `scorch_fan` takes the exhaust origin and direction and maps the downstream
axis accordingly. `check_engine_scorch` verifies the seven exported origins and UV axes against their stands independently of the
authoring helper.

# Modules

| Module | Contents | Triangles |
|---|---|---|
| `shells` | structure, glazing (panes and net), plinths, ribs, portals, entrance steps of all four bubbles | 220 000 |
| `vab` | floor, gallery, stairs, work decks, cranes, portal machinery, shop floor | 90 000 |
| `railway` | slab, tracks, buffer stops, signals; the platform and locomotives as own pieces | 70 000 |
| `pad` | disc, bay, trench, deflector, banks, ramp, service tower, deluge, lightning towers, tanks, lights | 120 000 |
| `admin` | atrium, reception, offices, stair, second floor with ribs, tiers, gallery | 90 000 |
| `science` | clean room, crane, labs, test yard, the builds | 80 000 |
| `roverlab` | Catman exhibit fittings, plinth and workbench tools in the Science Center | 3 000 |
| `crew` | training, pool, centrifuge (arm as own piece), upper floor | 70 000 |
| `grounds` | paths, plaza, kerbs, 26 parking bays and three plaza cart props, the site's night lighting (`grounds_lights.py`), planters, trees, signs, fences | 60 000 |
| `dish` | the Parkes meshes of The Dish, thinned for the distance they are seen from | 60 000 |
| `props` | every repeated small thing, each once | see below |
| `cart` | the golf cart: body, wheels, motors | 12 000 |
| `mcdeans` | the plaza sardine stand with a pressed steel counter, recessed well, raised marquee and skewed boards | 4 000 |

**Triangles.** Round things get only the sides their size needs: the module kit (`kit.sides`, `SAG`) caps the sides of
every cylinder, tube, ring, lathe and revolve so the silhouette strays at most 2.5 cm (6 sides at least, never more than
asked), and smooth normals carry the round. The bubbles round each fork's fillet with 4 points (`domes.ARC`).
The Dish uses decimation ratios of 0.13 to 0.22. At the portal ribs, `domes.rib_loops` keeps the full cross-section
within 25 mm of the sampled curve. The interior glass wall and collision still use every sample. The plaza rings
follow the original endpoints and stay within 10 mm of the circle.
Entrance and pad rails share posts at joints. The engine fence has four continuous rails capped at the gate.
Every sleeper uses four tapered clamps and takes 84 triangles, down from 132. Each appears only within the 45 m
draw range of its cell. Keep the explicit random seeds in `m_railway.py` and `m_engines.py` to reproduce the
original deck plate UVs, decal placement and bunker chair colliders.

Across all twelve site render GLBs, the asset pass reduced stored triangles from 679,165 to 613,769 (9.6%)
and file size from 40.21 MiB to 36.65 MiB. Counting every placement before culling gives 1,282,371 to
1,198,387 triangles (6.5%). The rail sleepers account for 50,784 of those saved placed triangles.
Runtime culling determines how many of those instances reach the GPU in a given view. The [drawing measurements](integration.md#drawing)
use fixed KSA views.

The next pass used [held-camera measurements](../game-tests.md#launch-complex-hotspot-survey) to select the foliage,
proving grounds and Parkes back structure. The count below is per shared model, before placement or culling.

| Shared model | Before | After |
|---|---:|---:|
| Oak | 1,498 | 1,278 |
| Forest-edge oak | 306 | 224 |
| Palm | 632 | 488 |
| Shrub | 140 | 112 |
| Office chair | 172 | 148 |
| Parkes back structure | 22,258 | 20,402 |

The canopy pass thins overlapping cards, keeps the outer sprays, and preserves the atlas UVs and bent normals on
the remaining cards. The palm stems use one segment before the fan. The rear dish structure keeps its beam and brace
layout and uses a lower collapse ratio on the heavier meshes. The simpler shrub core changes close-up shading, and
the chair combines the five glides into its base. Shared foliage and chair meshes remove 38,520 placed prop triangles
before distance and frustum culling.

The proving grounds fence uses 7,668 triangles after widening the new stunt openings to 24 m. The authoring pipeline groups connected
components into 40 m cells after unwrapping. Its 20 draw bounds follow the perimeter and its collider groups end at
the three clear openings. At the proving grounds, 171 small boulder placements use a 120 or 180 m range, 86 medium
rocks use 260 m and 113 larger rocks use 400 m. The range is a property of the placement group, and all ranges share
the same five source meshes and atlas.

After that reuse pass the scene had 606,138 triangles across distinct render meshes and 1,191,106 across all placements, down from
1,231,483 before the pass. Across 5,377 site placements, 4,170 reference one of 116 models used at least twice.
A render-mesh audit compared
material, winding, UVs, positions and normals after factoring out translation and yaw. The remaining equivalent index
groups accounted for only 168 triangles and about 6 KiB of raw mesh data. The largest geometry-only matches were carts
with different atlas cells. Sharing those would need common UVs and per-livery material or instance data.

**Props** (triangles each): mug 60, paper pad 12, pen 12, keyboard 12, mouse 20, monitor 40, desk phone 40, lamp 60, bin 30, plant 150, chair 220,
cubicle (panels and desk) 120, console 260, theatre seat 160, sofa 200, table 60, locker 24, bunk 120, tool chest 60, rack 40, bollard 40, path lamp 80,
tree 600, shrub 200, cone 40, barrel 50, crate 12, extinguisher 60, suit 900. A desk's small things also exist as four ready-made **clusters**
(mug, pad, pens, sticky notes, photo frame in one mesh), so one instance dresses a desk.

**Repeated structures.** Use `M.prop(..., structure='interior')` or `structure='exterior'` for fixed architecture
such as the VAB lift frames and stair flights, pad service stairs, rainbirds and lightning tower lattices. Build the
mesh once, then call `M.place` for each position and yaw at unit scale. Set `distance` or `shadow` on the model
to override the usual piece defaults. Model each collider at its actual site position.

The art fragment holds one mesh with a local bounding sphere. During the scene merge, `export.py` rotates that
sphere's centre about the model origin and translates it for each placement. The resulting scene pieces share
one StaticObject and retain individual culling and offscreen shadow casting. `check.py` counts the mesh once
against the module budget and checks the geometry at every placement. Each visible instance still contributes
its full triangle count to the frame.

## Dome glazing

`domes.Frame.observation_bay` joins the three cells at the fork over the Admin entrance. It follows their outside
edges, removes the two redundant knots on the rim and adjusts the neighbouring cells to share the longer arcs.
The result is one seven-sided bay. The original pattern still locates the feet and their lights. Two tapered arms
from the emblem wall now carry the reception ring light below the view, replacing three suspension wires.

All four domes use a target pane pitch of 10.6 m (`frame.glazing.pane` in `layout.json`). The current shapes give
two divisions along each triangular fan edge. Longer edges and edges at openings split again on both sides of
the joint. The wider observation bay uses four divisions with a half-width border of framed triangles. Trim the
plinth first and the door and neighbouring bubbles second so the glass reaches the corners at the feet of the arches.
At the VAB, the glass ends 1 m above the opening inside the portal and the deep steel ends 2 m above it.

| Dome | Panes before | Panes after | Median face area before | Median face area after |
|---|---:|---:|---:|---:|
| Mission Control | 2,489 | 1,043 | 6.09 m² | 15.88 m² |
| Science Center | 1,513 | 963 | 5.60 m² | 10.99 m² |
| Astronaut Hall | 1,484 | 951 | 4.44 m² | 8.66 m² |
| VAB | 7,187 | 3,879 | 3.86 m² | 7.74 m² |

The shell mesh fell from 128,104 to 115,944 triangles across the same 147 pieces. Including the reception light,
the site went from 614,114 to 601,950 stored triangles and from 1,189,350 to 1,177,186 across all placements.
The site still uses 1,334 render meshes and 5,377 placements. Collision meshes and light positions are unchanged.

A Blender check of this export found no intersections between the inner glass faces and their dome's white frame.
To inspect the seals, sample the retained shell every 0.25 m in height and around each horizontal circle. Cast
along the surface normal from 2.2 m inside to 1.5 m outside, against the whole shells module so a rib or lintel
can close the joint. All 825,798 samples hit the model. The previous export missed 1,044, mostly at openings.
The [sightline check](#judging) separately verifies that the pad is visible through glass from the deck.

## Whole-complex export audit

The audit after the dome redesign covered the 13 site render GLBs. The exporter removes exactly coincident,
opposite-facing caps from 22 opaque meshes in the railway, pad, grounds and proving grounds. It does this on the
temporary export mesh after unwrap, so the authoring models can still be baked. Keep the explicit list in `export.py`.
Only closed solids with hard edges at the contact qualify. A smoothed joint stays intact to preserve its normals.

| Module | Stored triangles saved | Triangles saved across placements |
|---|---:|---:|
| Proving grounds | 3,000 | 3,464 |
| Pad | 1,324 | 1,324 |
| Railway | 424 | 424 |
| Grounds | 124 | 124 |
| Total | 4,872 | 5,336 |

The site now has 597,078 stored triangles and 1,171,850 across placements. The four GLBs save 7,096 exported
vertices and 256,316 bytes. The retained triangles have identical winding, positions, normals and UVs. The
combined exteriors have no additional open edges, and the collision files, bounds and placements match the baseline.

The five instanced proving-grounds rocks now group triangles by shared exported vertex. A breadth-first walk runs
after glTF export, when the UV and normal splits already exist, and only changes the order of whole index triples.
The same 230 placements went from 187,712 to 97,828 misses in a simulated 32-entry FIFO vertex cache. Treat this
as a locality measure. The hardware cache and shader workload depend on the GPU and camera.

Of the 5,377 placements, 4,170 already share 116 repeated model keys. Assigning more keys to common cart details
would add model batches for the parked versions, and the drivable versions already share their wheel and suspension
models. The remaining near-identical architecture groups offer little reuse and some have distinct texture placement
or shadow bounds. The audit also retained the foliage cards, road marking profiles and smooth dome joints.

# Materials

`materials.py` is the one table: name, kind, texture size, metres per tile, preview colour, roughness, metal, and extras
(`emissive`, `alpha`, `glass`, `terrain`). Names there are final; modules refer to them only by name.

**Tiling**, procedural and seamless (`surfaces/tiles.py`, one function each), 2048 for the big surfaces seen close (concretes, paver,
asphalt, terrazzo, oak, steel, sand, lawn, epoxy, rail steel), 1024 where the surface is small, plain or far (kerb, firebrick, carpets,
painted wall, white steel, grating, hazard stripe, ceiling, ballast, rail head, glass), with metres per tile: cast concrete 4
(form fins every 2 m, tie holes), floor concrete 6 (saw cuts every 3 m), pad concrete 8 (4 m slabs, fine stains, rust bleed,
chipped joints; no scorch: the pad's decals carry it), firebrick 2, paver 3, asphalt 5, kerb 2, terrazzo 3 (brass strips every 1.5 m), carpet tile 2 (0.5 m tiles,
quarter turned), painted wall 4, white steel 3, grey steel 2, grating 1, hazard stripe 1, oak slats 2 (0.1 m pitch),
ceiling panel 2.4 (0.6 m grid), epoxy floor 4 (glossy, saw cuts, heel marks, tape ghosts), red sand 4, ballast 3, rail steel 2, rail head 1 (the polished running surface: give the rail head's top faces this,
a tile cannot know where it is), glass 4 (alpha), lawn 4 (terrain). Every map has
three scales: the tile's own blotches (never fewer than three across a tile, so nothing repeats once per tile), middle
features (joints, stones, stains) and fine grain. Albedo is clamped to 0.035..0.72 linear; dark cracks and gaps come from
the occlusion channel and the normal map. Every tile then gets light wear (`tiles.wear`, dose per material in `tiles.WEAR`,
default 1, white steel 0.35, none on lawn, sand and ballast): handling smudges in the roughness, fine scratches, dust in the low parts,
faint rust runs on steel, small oil drops and scuffs on floors; only small marks, all different, never a large stain.
**Nothing at the one-pixel scale**: fine detail is structure (aggregate, flecks, ribs, cracks, stains), never white noise, and
`make` softens the height and the roughness by a pixel before the Normal and ORM maps are written; per-pixel noise shimmered in
the game and is what makes a texture big after compression. A pattern finer than three pixels (carpet loops) is drawn as a
coarser structure instead. `tiles.py` prints each map's albedo (mean, 2nd and 98th percentile).
`surfaces/show.py` renders each one on a 12 m wall, a floor four tiles across, a sphere and from above (the repeat check),
beside its reference photograph, into `out/surfaces/show/`. Previews (`kit.blender_material`) show the real maps
once they exist.

**Net glass** holds a triangular pane with grey bars along the edges (alpha 1, rounded in the normal map), a steel star
at each corner and faintly tinted glass inside. Framed panes use the full `NET_UV` triangle. In the observation bay
the inner panes use the clear region on both faces, keeping the tint, smudges and separate flat normals. The bay
occupies one glass sector so an opaque edge seal cannot cross the launch view.

**Shared atlases** with named cells (`materials.CELLS`, drawn by `surfaces/atlases.py` with the rasteriser in
`surfaces/draw.py`, Blender's fonts for text): `Props` (2048, 8 x 8 cells of 256: woods, plastics, fabrics, paper and
pictures, metals, safety colours, keyboards, panels, buttons, gauges, cables, suits, the emblem patch), `Screens` (2048,
24 screens and 4 tickers, all glowing), `Signs` (2048: the OWW FAREWELL seal and official sign, 12 safety signs, 32 room
and direction plates), `Foliage` (2048, cut-outs with alpha, plus bark, palm trunk, moss and hedge). No texture of the site is larger than 2048
(Props went from 4096 to 2048 in the art pass; its pictures still read at arm's length). A cell has `metres` (a material at its real density) or
none (a picture that fills its cell). Pieces map faces onto a cell with `with mesh.cell('Name', mode='fit'|'box') as c:`
or `mesh.cell_faces(faces, 'Name')`; faces left unmapped on a shared atlas fall on its default cell (`DEFAULT_CELL`).
Emissive alpha 1 glows always, 0 only after dusk (`LampGlow`, at 0.45: at full strength the lenses bloomed into white discs).

**Lamps near their fittings**: a point light within a metre of anything burns it to a white blob in the game. Lamps under a shade or
a ceiling are spots aimed down (cone 150 degrees, starting below the fitting); a glow over a floor hangs well clear of its lamp head;
lamps clamped to a frame start 1.5 m off it. The VAB's wall floods sit at the wall foot but light from 3 m inside and 1.2 m up, aimed at 46 m (6500), so the white frame keeps its shading at the foot, in the hall at night and in the editor.

**Night lighting** (`grounds_lights.py`, the pad's own at the end of `m_pad.py`): props StreetLamp (6 m, arm, shielded head,
160), PlazaLamp (5 m, two heads, 260), FloodPole (9 m, two floods, 200), Uplight (40), all on `Props` with `LampGlow` lenses;
roads every 22 to 28 m on alternating sides 0.8 m off the kerb, always at junctions and spur ends; plaza edge and canopy
downlights every 5 m over the steps, uplights at the bubbles' rib feet (found from `domes.Frame` like `domes.feet`), VAB apron
floods and lettering floods; pad: tower floods at three levels (5500), mast
floods (22000, range 170, so the pad reads from across the field), trench rim, ramp, tank farm. Light pools: `LampPool` discs (glass, alpha 0, night-only emissive written
by `grounds_lights.pool_textures`) under street and plaza lamps, a glow decal (integration.md "Glass and glow"). Colour 3000 K
on paths, 3500 K on buildings; positions keep out of roads, the plaza, bays, the rail's and the craft's clearance and the line
of sight from Mission Control to the pad. `preview.py --night` gives only lights of range 120 m and more a shadow (EEVEE's
shadow pool overflows with 300 lights and lights without pages go black).
Inside the VAB (end of `m_vab.py`, all `night`): 17 floor floods (`VabWallFloods`, grey steel, yoke, lit lens) 1.6 m inside the
wall between the ribs, clear of the door, the masts and the admin portal, each aimed at the wall 30 m up (range 95 m, soft
cone 18 to 52 degrees, 3000 K); 8 cooler lamps (`VabFrameLamps`) clamped to the frame at 62 m between the work decks, aimed
up the wall to the crown; four broad fills 18 m over the floor.

The Admin atrium, office strips and Mission Control galleries use broad, lower-powered light from above the occupied space.
The Astronaut Hall upper level uses low-powered warm downlights and an overhead fill at 7–32 intensity to limit bloom near the crew’s eye height.
The Admin kitchenette sink sits 15 mm proud of its counter and the astronaut corps walnut display projects clear of
the partition trim. The plaza seal and its outer ring have a furniture clearance radius including prop bounds.
The 3.5 m radius seal is 18 mm above the paving, 2 mm above the surrounding dark stone ring (outer radius 4.1 m).
The two intersecting plaza bands use a 40 mm nominal radial allowance and skewed endpoints to follow that ring.
The mesh audit measured the closest band edge 16.8 mm beyond the ring's outer radius.
Honed terrazzo roughness spreads reflections from spill light. The wooden grand staircase landings meet the surrounding floor
at a seam, and the sofa arms and bases have separate exposed surfaces. The Admin collision meshes are shared with the previous
layout. `complex-admin-polish` captures the stairs, sofas, atrium, offices and gallery in the game's lighting.

**One Way Works Spaceport identity.** The approved [brand masters](../../../../branding/meowsci/one-way-works/README.md)
include the full OWW logo in four palettes and the [official FAREWELL seal](../../../../branding/meowsci/one-way-works/oww-farewell-seal.svg).
Both include the approved [Out of Options infinity emblem](../../../../branding/meowsci/out-of-options/README.md).
`surfaces/branding.py` imports the transparent raster masters and fits them at their exact proportions using premultiplied-alpha
sampling. The existing 1024 px `Signs` Emblem cell serves the atrium, plaza and VAB. It uses the navy, porcelain and brass
FAREWELL seal on a porcelain field with a matte, unlit finish so the enamel takes the room lighting. The Wordmark cell
uses the seal alongside the full Porcelain/Navy ONE WAY WORKS SPACEPORT logo on its navy field. The reception wall uses
this 4.4 × 1.1 m rectangular panel centered 3.7 m above the atrium floor, with the 1.6 × 0.4 m RECEPTION plaque centered
0.3 m beneath its lower edge. Each face of the three Admin wayfinding
totems has a 0.60 × 0.30 m `OWWOnly` header, with 0.125 m clearance above its first direction plate. Direction plates
reserve clear margins around centered visible glyphs and arrows, with the OWW mark restricted to the separate header.
The shared image source also feeds the small equipment patches, locomotive plates, crew images and cart hub details.
Monitor displays, stencils and vehicle markings use the shorter OWW name. The safety pictograms, individual cart liveries and memorial names retain
their existing artwork and layout.

The raised OWW / SPACEPORT lettering in `shells_entrance.py` follows the Mission Control dome's curved shoulder left
of the plaza opening. Each row spans 17 m, and the sign is centered at a height of 37.3 m. The OWW capital height is
2.91 m and the final W's ascending arrow extends another 0.73 m. The first W is plain, with the rocket motif omitted.
SPACEPORT has a 1.60 m capital height and a 0.45 m gap below OWW. The expanded letter tracking brings the subtitle
to the same width without distorting glyph proportions. Three curved steel rails and six frame stays connect the
sign to the dome ribs. The existing `AdminLettering` piece uses the shared Props materials for navy painted faces,
night-lit returns, steel rails and brass anchors. Its 2,082 triangles and open O counter were checked in a model-only
shell build, with zero nonmanifold edges and no vertices inside the observation bay. The owner approved the rebrand
after reviewing 57 native KSA captures, including reception, wayfinding, the plaza, day-to-night dome views,
the VAB, rail and facility signs, and all three cart liveries.

**Memorial signs.** `shed_sign.py` builds the two-line **SIMON’S SHED** façade mesh in `shells_vab.py`.
Each letter has a raised ivory enameled face, a fine brass bevel, and a larger navy painted steel silhouette
with open counters and spaces between the letters. The cases sit tangent to the egg in both axes, about 0.4 to 0.96 m
from its glazing. Curved 18 cm steel cable rails and six short stays attach the two rows to the frame ribs.
A recessed continuous diffuser along the face return samples the shared `Props` night-only `LampGlow` cell.
The existing pair of VAB grounds floods reveal the letter faces.
`proving_entrance.py` puts the **JAZZY PROVING GROUNDS** gateway over the cart spur, with protected footings,
raised gold foil lettering with ivory steel stencils and a navy sign panel. The matching ivory post accents and
subtitle use the shared `Props` atlas. The JAZZY foil faces and sides reference the game's existing `CoreSurfacesB_Material`
and sample its gold foil diffuse, normal and PBR region, just as the gold foil on Wing Walker uses the stock material.
`core_foil_preview.py` decodes the matching installed game's maps into ignored `out/core-foil` for detailed Blender previews, including
the BC5 normal map's reconstructed Z component. The portable `.blend` uses a gold material preview. The exported
mesh references Core and contains its UV coordinates.
The cart-road plates, course map and building directions reuse their original Signs atlas cells.
The original map title remains in the Blender packing inputs to preserve the existing Proving UVs. `export.py`
removes those complete glyphs from the game copy, and the Signs plate supplies the visible title.
`complex-memorial` captures the same three elevations by day and night and checks the signs close up.
The signs share the existing texture and light budgets. The eleven Simon’s Shed letter assemblies use a single
2,908-triangle `Props` mesh, 1,368 fewer than the earlier channel letters. The export comparison verified the other
147 shell meshes' vertex, index, normal and UV buffers byte for byte.
The gate has 6.10 m of vertical clearance across the road. The shot list and `complex-jazzy-gate` verify the
approach from player height and a drive with a boarded cart. The revised gate contains 2,294 triangles across the
shared Props and foil meshes, eight fewer than the previous gate. `check.py` verifies the foil UV bounds, UV triangle
areas and stock material binding during the art check.

**Catman supplier plates.** `m_catman.py` places the approved marks using the equipment's own local frames.
The static placements use one four-triangle prop, while the eight crawler plates share a 32-triangle moving
piece with the same pivot as the platform. `catman-art.ps1` generates the one 256 px opaque colour map; its
normal and material maps use the existing flat swatches. Neither model casts shadows or adds collision shapes.
The clock plates sit low in the casing margin, beneath the digits. Crane gearbox, laboratory machinery, monitor
and printer plates sit towards the edges of a housing. Chargers, tool chest, centrifuge and moving equipment use
their approved original positions.
The model pass writes the camera list into `out/complex-catman.json` for matched equipment close-ups and wider views.

**Catman exhibit.** Build with `make.ps1 -Module roverlab -Stage model,export,check`. This separate module in
the science zone leaves the room's baked Builds atlas and geometry intact. It uses 1,220 of the module's 3,000
triangles, including one 180-triangle plinth. The 48-triangle bench uses the science workbench design with a
powder-coated top to cut glare. With repeated plinths, benches and shared props the fittings draw 2,180 triangles.
The five specimens reference 58,156 more from OutOfOptions. `check.py` checks those references against the
part XML and measures the transformed GLB vertices against each culling sphere. Rebuild when the source pivots change.

`roverlab-art.ps1` uses `branding/catman/horizontal-dark.png` for the two-sided sign. Three numbered plates share
its 512 × 512 sheet. The diffuse sheet doubles as the backlight. The supplier's flat normal and ORM are reused.
This adds 36,440 bytes on disk and 0.33 MiB in BC7 blocks with mips.
Run `make.ps1 -Stage textures` after changing the sheet. The Blender preview
`science_preview.py -- --views catman,plinths,benches` loads the original OutOfOptions meshes for inspection only.
Use `complex-roverlab` for the native materials and the actual display transforms.

**Daishi locomotive tribute.** `railway_daishi.py` samples the approved V01 artwork from
`mods/ooo-rovers/art/reference/daishi/D01-grease-pencil-variants.png` and keeps its original pencil strokes, in warm pale
grease pencil on the navy hood. The 300 mm-wide mark tilts 7° upwards and is centred at locomotive-local (-3.07,
-0.995, 2.49) m on locomotive 02's Admin-facing service door below the OWW board and handrail. It clears the door
handle, number plate and catman badge. After shared-instance UV layout the model substitutes five coplanar quads for
the single door face, using a 420 mm square paint island in an unused 168 × 168 px area of the Railway atlas. The
original paint and tangent-space orientation are sampled from the corresponding unmarked door. Existing Diffuse and
ORM maps carry the pencil colour and roughness. The other doors share their original charts. No additional texture,
material, static object or collider is required. The mesh adds eight triangles to the existing moving Locomotives piece.
`railway_daishi.py` can update the existing PNG masters from the rebuilt `out/railway.blend`, and `railway_bake.py` applies
the same decoration during a full bake. The Blender views `rw-daishi-detail`, `rw-daishi-context` and `rw-daishi-control`
are complemented by `complex-daishi` game shots at the VAB, while rolling around the bend and at LC-1.
In direct sunlight at very close range, the existing ETC1S/BC1 colour dithering has a finer pitch in the higher-density
island than on the surrounding door panel. The owner approved the in-game appearance with the existing atlas compression.

**Reception floor.** The brass ring in front of the desk has a radius of 5.5 m. Its centre and radius in
`admin_common.py` guide both the inlay and the concrete paths. The entrance path stops at the emblem and resumes
on the desk side. The paths to the VAB and oak also stop outside the ring. Keep the terrazzo border clear across
the full width of each path. The exported meshes leave at least 27 cm between the paths and the brass.
The brass rings rise 6 mm above the slab, the orbits 8 mm and their planets 10 mm. The 5.898 m seal occupies
the former blue disc. Its flat face is 16 mm above the slab and its underside clears the brass at 12 mm.
It shares the `EmblemSigns` mesh with the raised rectangular reception panel. Its top points toward the desk along negative u so the lettering
reads upright from the entrance. The slab carries the original walk surface. Check the ring and all three orbits with
`admin_preview.py -- --views floor-emblem,entrance`.

**Interior meshes.** Each Admin grid span shares its arch and tie beam. Keep the chamfers smooth at 50° and use
eight sections per half on short spans, ten on longer spans. The fascia and handrails continue through chord joints
without internal caps. Each glass pane retains its original collider. The Astronaut Hall reuses desks, cable trays,
hangers and instrument stands. Science shares the two sizes of monitor housing. For thin printed labels, floor paint
and screen images, `interior_panels.panel` maps the existing atlas cell onto the exposed plane. Both sides use the
same diagonal and opposite normals. Keep the underlying furniture solid.

The Science Center's original layout used a process-dependent random seed. `m_science.py` pins the recovered value
`27905` so the rock and plant geometry, packed `Builds` UVs and test-yard collider rotations reproduce the shipped
layout. A geometry change to a baked object can move the UVs of every object in its atlas. Check those UVs against
the previous GLB before reusing the textures.

The proving grounds use one 2048-pixel height decal for the southwest hill and impact crater. Height, props and collision
hulls come from the same site coordinates. The rock field uses five source meshes, placed as Blender instances and in
KSA's prop table. Bake the `Proving` atlas from the original pieces and source props so each set of UVs is painted once.
The 140 hill and crater placements are fixed in `art/complex/proving_bands.json` (site x, y, body size in metres,
yaw, shape, centre cap height, training category and heading). The original strip layout uses seed 614 against the
230-rock garden, with 32 later additions sampled using seeds 83214 and 83222. The 370 total rocks share the five meshes (346–664 triangles each). Within a six-metre circle there are at most
12 boulders. The new embedded training profiles include 64 small rounded stones, 33 low rounded rocks, 18 broad
embedded rocks, 14 low flat slabs and three harder roll-over wedges. Eight sparse planted large and tall obstacles
offer avoidance challenges with centres exposed 0.99–1.61 m above ground. Minimum visible cap gap is 2.12 m, with
some considerably wider gaps. The existing rock garden and atlases are unchanged.
The two concrete stunt lanes and their eased entrances add 240 triangles of unique geometry. The altered fence opens onto both stunt lanes, and
its changed packing requires rebaking all Proving maps at 2048 pixels. The existing Signs-atlas foil UVs remain intact.
The exported module has 38,014 unique render triangles including reusable props and 543 collision shapes in the six
proving collision compounds. The original 230 garden transforms match exactly. The measured clear openings between
fence collider bounds are 24.050 m west and 24.047 m east, with each adjacent driving envelope verified free of scenery.
The `complex-proving-redesign` shot list covers both aerial and ground views of every strip, both ramps and their clear
landings and the night lamps. `complex-proving-stunt-action` captures the live airborne rovers.
The dish's hut window and lamp use one glow piece. The three local light emitters carry the `dish` switch group.

The cart's 2048-pixel atlas uses hand-laid UVs shared by the parked and drivable meshes, with dedicated texel density for the
tires, alloy rims, stitched upholstery and floor. Each wheel has an explicit 40-section rounded carcass, raised tread and spokes.
The normal map carries tread cuts and other shallow relief. `cart_liveries.py` draws Hunter's orange bands, Polaris's layered
red and blue stripes, and Banjo's burgundy dashes, including all three names on the left roof trim. The cart model
stage draws the three masters automatically. The [cart model guide](../../art/complex/cart_parts.md) covers the
UVs, model axes, rebuild, budget and Blender Lab MCP preview loop. The `complex-cart-liveries` shot list checks
all three designs, the suspension and the seated kitten in KSA.

**McDEANS.** `m_mcdeans.py`, `mcdeans_sign.py`, and `mcdeans_art.py` build the plaza stand and its maps. Individual marquee letters
have raised dark sides and recessed yellow faces. Painted wear, bolt marks, wood grain, and brushed steel come from the atlas and
normal map. The bulbs use the complex shader's night-only emissive alpha, and the two nearby lights are marked `night`.
The stand uses one material and 3,496 triangles. Its 2048 color atlas, 1024 normal and finish maps, and 128 emissive map
add about 8.02 MiB of GPU texture blocks with the full mip chains. The six packages reuse the stock atlas and submit 1,716
triangles across two static model batches within 25 m.
The well's clear floor is 0.82 × 0.34 m, 0.61 m above the stand origin. Its stock contents use the same site pose in
`scene-actions.json`, with local placements defined by `PreGameComplex_McDeansStock.xml`. Preserve that alignment when moving the stand.
Use `make.ps1 -Module mcdeans -Stage model,surfaces,export,textures,check` and the `complex-mcdeans` day and night shots.

Hero things get a **baked atlas of their module** (2048 at most, two at most; Builds and VabMachines were 4096 until the art pass): `bake.py` turns the named surface of each face
(`with mesh.surface('YellowPaint'):`, the names in `surfaces/library.py`) into maps, with occlusion in crevices, worn
edges, grime, streaks and stencils, as The Dish does, and light everyday wear (key `wear`, default 1: smudges, fine
scratches, edge chips, dust on top, faint rust runs and oil on steel; 0.3 on flight hardware, 0 on leaves and soot; a module
raises or lowers it with a variant in `surfaces/library.py` (like the `Used...` and `Flight...` ones), e.g. `wear=2` for hard-used kit). UVs are unwrapped and packed once at the model stage
(`bake.unwrap`), so the bake can run again. Parts that move against each other are baked apart.
`blender ... --python bake.py -- --example` bakes and renders a test machine.

## Surface alignment

By default `kit.finish` projects along the site axes. On the curved grand stair this put the oak grooves up to
36° across the nosings. `kit.oak_boards` follows each tread, landing and straight span of the capsule and Science
Center seats. The grain runs lengthwise on the top and the leading edge, with an 8 cm board and 2 cm gap. The
VAB's two gallery stairs use `kit.project_tiles(..., local=True)` before the building's 8° turn. Both helpers
mark the mapped faces so the final site projection leaves them alone.

Use `complex-uv` for the six daylight views. For a UV-only edit, compare position and normal at each triangle
corner. A mitre can split a vertex at a UV seam. A full VAB rebuild can also group unrelated mast pieces into
neighbouring cells. To preserve culling, copy just the changed UV loops onto the corresponding meshes in the
existing `.blend` after checking vertex positions and loop order, then re-export and compare the scene and colliders.

## Texture budget

After drawing or baking maps, run `blender --background --factory-startup --python surfaces/compact.py` from
`art/complex` (append `-- --dry` to inspect the changes). It resizes the PNGs in `art/textures`, removes redundant
masters and gives each remaining file one XML `Texture` id. Rebuild affected models so their Blender previews
pick up the shared images. Save promoted `.blend` files with `relative_remap=True` as in the [cart guide](../../art/complex/cart_parts.md).

* The screen artwork and always-on glow have identical pixels. Both slots use the same 2048 atlas. A night-only
  glow has different alpha and must keep its own image. The Admin and Crew artwork share a 4×4 swatch for
  occlusion, roughness and metalness (ORM). Opaque black also supplies the lamp pools' zero red-channel mask.
* `materials.SIZE` keeps the artwork and UVs at their original density. Only the low-relief normal maps on
  floor concrete, epoxy and terrazzo drop to 1024. The two carpets share a 512 normal, and dish machinery
  also uses 512. Each reduction gave under 0.5° RMS change in the decoded normals with bilinear upsampling.
  The VAB and pad decals each use a 256 ORM because each rectangle has one finish. The cart's three maps stay at 2048.

Run `make.ps1 -Stage textures` after compaction. `basis.py --all` encodes changed masters with Blender's libktx
as Basis Universal KTX2, records them in `art/textures/encoded.json` and refreshes the `.toml` even when only
the GPU format changed. `tools/check-stage.py` checks the PNG hashes and the presence of the sidecars. The KTX2
stores mips down to 4×4 because KSA does not generate compressed mips. The shader linearises diffuse colour,
so the format is UNORM. ETC1S can shift pale colours. The encoder dithers diffuse blocks and falls back to UASTC
when the mean colour of 32-pixel squares drifts too far.

KSA's `scblockformatfamily` selects the GPU format. Without the sidecar KSA uses RGBA8, costing four to eight
times as much. Only the tested ETC1S maps listed in `basis.py` use the smaller formats. The seven additional colour
maps and seventeen additional ORM maps in this pass differed from their BC7 equivalents by at most 1.12/255 and
1.48/255 RGB RMS respectively over their stored mips. The proving grounds use a 1024 finish map and a 512 glow map.
The compactor averages glow in linear light and preserves the alpha scale. The stage check catches oversized masters.

| Family | Complex maps | Bytes per 4×4 block |
|---|---|---|
| 2 · BC1 | 38 diffuse and 30 ORM | 8 |
| 4 · BC4 | Glass and CrewWater masks sampled through red | 8 |
| 5 · BC5 | 40 normals, with Basis colour and alpha supplying X and Y | 16 |
| 6 · BC7 | 56 remaining maps, including lettering, emission and sharp masks | 16 |

These figures compare the 164 material textures over the two 2026-12-17 passes and sum the stored mips at or below
the game's vessel texture cap. They match libktx's full transcode sizes before driver alignment.
The separate proving ground height map and rover parts are excluded. With the supplier plates and Catman exhibit
the current 166 KTX2 files total 49.3 MB on disk and 317.33 MiB at full resolution.

| Vessel cap | Original | First pass | Whole-complex audit |
|---|---:|---:|---:|
| 2048 or higher | 357.71 MiB | 323.58 MiB | 316.92 MiB |
| 1024 | 143.71 MiB | 131.58 MiB | 128.92 MiB |
| 512 | 43.21 MiB | 39.58 MiB | 38.92 MiB |

The new BC1 maps are CrewMachines and Foliage diffuse and Lawn and VabCranes ORM. Their texel dimensions and
mip levels are identical to the original. The four RGB maps differ from BC7 by 0.80 to 1.44 levels out of 255 RMS
over their stored mips. Foliage still uses a separate alpha mask. Repeating materials and sparsely occupied baked
atlases need the original resolutions for texel density. The on-disk KTX2 payload stays byte-for-byte identical.

Large surfaces need **variation at three scales** or they look like a game from 2005: the tile itself, a second layer of geometry in the Blended bucket (stains, tyre marks, scorch, drips,
painted lines) and edges that are modelled (joints, kerbs, trims, skirtings).

# Wear

Nothing may look clinically clean; nothing may look ruined. Every material and every baked thing shows **light, believable use**, about a tenth to a fifth of its surface, more only where the story asks for it
(flame trench, deflector, bogies, test stands):

* **Metal**: fine scratches and handling smudges in the roughness, dulled edges, small chips to primer or bare steel where hands, boots and tools touch, faint rust runs below bolts and seams, oil near moving parts, heat tint near flames.
* **Paint**: slight fading and unevenness, dirt in corners and along the lower edge, a touched-up patch in a slightly different tone now and then.
* **Concrete and floors**: worn walking lines, tyre marks, filled cracks, water marks, scuffs at doors and corners.
* **Plastic, fabric, wood**: shine where hands and paws rest, dust on top, mug rings, creases.
* **Glass**: dust toward the edges, a few smudges and dried drops, never milky.

Roughness carries most of it, colour a little, the normal map the rest. Wear follows cause: edges, undersides, traffic, drips, reach. The same mark twice in view is worse than none.
Even the clean room and the white bubble steel get it, at the lowest dose.

# What the game asks

* One material and one primitive per mesh. Every PartModel key is one instanced draw: the same thing twice is a prop, never a copy.
* Buckets: opaque; `Terrain` (samples the ground colour: lawn and banks, so they blend in); blended (has an `<Alpha>` map; back faces culled, so a pane has two faces 4 cm apart).
* Emission needs our shader change; without it the piece must still look right. The emissive map's alpha says when it glows: 1 (or an
  RGB map) always, 0 only after dusk. Glass is glass to the shader only with a `<ThinFilm>` naming its alpha map again
  (`integration.md`, "Glass and glow"); other alpha materials are blended as the game draws them.
* Cut-out (leaves, grilles, fences): a material with a `<ThinFilm>` naming its mask and **no** `<Alpha>` (the mask's texture is
  still written, `..._Alpha.png`, red channel; under 0.5 is a hole). Opaque bucket, depth written, casts shadows with its holes.
  Back faces are culled, so a card seen from both sides needs its faces doubled with flipped normals in the export. Without our
  shader the cards are drawn whole: paint the transparent texels of the albedo with the leaves' own colour (dilate the leaf
  colour outward, no pale or black fringe), so the fallback reads as a dense bush rather than pale squares.
* Colliders: boxes, cylinders, closed convex hulls. Floors in large flush pieces, at least 0.3 m thick. Stairs as one ramp per flight under 35 degrees.
  Dome walls in tilted boxes 0.4 m thick. Furniture over 0.4 m tall gets one box; smaller things none.
* Nothing thinner than 3 cm in the steel seen from afar, or it flickers.

# Judging

Each module is judged from `preview.py` beside its photographs, then in the game by the shot list `tests/game/shots/complex.json` (air, plaza, every room at kitten height, noon, dusk, night).
Final pass, per room: recognisable at first glance; no bare surface larger than a door; materials differ in roughness in a moving highlight; contact between
things and floor believable; light comes from somewhere; props disordered a little; nothing floats, pokes through or repeats visibly; a kitten has room to walk.

For glazing changes, build the modules and run `blender --background --factory-startup --python-exit-code 1 --python admin_rays.py`
from `art/complex`. It reports the pane count and median face area for each shell. Both broad faces contribute to the
median, and the thin edge seals are excluded. The script checks the deck underneath each observation camera and tests
the view through the glass. It samples the NetGlass alpha master at the first pane hit to catch painted bars as well as
solid obstructions. Use the [matching game views](../game-tests.md#mission-control-observation-bay) to judge the final
glass, seams, shadows and framing with the actual renderer.
