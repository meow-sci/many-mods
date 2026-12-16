---
type: Guide
title: Making the launch complex models
description: Modules, shared materials, budgets, the Blender pipeline, what the game asks of static meshes, and how the models are judged.
tags: [launch-complex, art, blender, textures]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: stable
---

# Principle

Large things get **tiling materials** laid out in metres and shared by the whole site; small things share a few **atlases**. So the site needs
about 20 materials, stays sharp at a kitten's eye and loads fast. Curves come from normals: a 12-sided column
with smooth normals, not a 48-sided one. Photographs in `art/reference/complex/` guide the eye; none of their
pixels go into a texture. Sizes come from `layout.json`, never typed twice.

# Pipeline (`art/complex/`)

Blender 5.3 headless, `make.ps1 [-Module <name>] [-Stage model|surfaces|export|check|preview]`. It may import `art/geo.py`
(`Shape`: boxes, lathes, sweeps, tubes) but not change it.

| File | Does |
|---|---|
| `layout.py` | reads `layout.json`; site, building and rail frames; dome, egg and intersection functions |
| `kit.py` | module API: `piece(...)`, `prop(...)`, `place(...)`, `light(...)`, `collider_box/cylinder/hull(...)`, `interactable(...)` |
| `domes.py` | the pentagon frame and panes on any surface of revolution |
| `materials.py` | the material table: metres per tile, preview shader, texture ids |
| `surfaces/*.py` | makes the tiling maps and atlases, procedurally, straight to `art/textures/Complex_<Name>_{Diffuse,Normal,ORM,Emissive,Alpha}.png` |
| `m_<module>.py` | one module each, listed below; a module never edits another's file |
| `export.py` | `assets/Meshes/Complex/<Module>.glb`, `assets/PreGameComplex_<Module>.xml`, and the merged `complex/game/Content/scene.json` |
| `check.py` | closed shells, winding, one material per mesh, budgets, kitten clearances (doors, stairs, gaps over 0.3 m at floor level), colliders against meshes, nothing in the craft's way |
| `preview.py` | fixed views in daylight and at night, at kitten height and from the air; a sheet beside photographs |

`.blend` files with the built modules stay in `art/complex/`; `out/` is scratch.

Blender holds the site upright as it is (x east, y north, z up); the exporter turns it into the game's asset frame (+X up, +Y east, +Z north).
Pieces are cut so that a frustum test is worth something: at most 40 m across indoors, each building's shell in 4 to 8 sectors.

# Modules

| Module | Contents | Triangles |
|---|---|---|
| `shells` | structure, glazing (panes and net), plinths, ribs, portals, entrance steps of all four bubbles | 220 000 |
| `vab` | floor, gallery, stairs, work decks, cranes, portal machinery, shop floor | 90 000 |
| `railway` | slab, tracks, buffer stops, signals; the platform and locomotives as own pieces | 70 000 |
| `pad` | disc, bay, trench, deflector, banks, ramp, service tower, deluge, lightning towers, tanks, lights | 120 000 |
| `admin` | atrium, reception, offices, stair, second floor with ribs, tiers, gallery | 90 000 |
| `science` | clean room, crane, labs, test yard, the builds | 80 000 |
| `crew` | training, pool, centrifuge (arm as own piece), upper floor | 70 000 |
| `grounds` | paths, plaza, kerbs, parking, the site's night lighting (`grounds_lights.py`), planters, trees, signs, fences | 60 000 |
| `dish` | the Parkes meshes of The Dish, thinned for the distance they are seen from | 60 000 |
| `props` | every repeated small thing, each once | see below |
| `cart` | the golf cart: body, wheels, motors | 12 000 |

**Triangles.** Round things get only the sides their size needs: the module kit (`kit.sides`, `SAG`) caps the sides of
every cylinder, tube, ring, lathe and revolve so the silhouette strays at most 2.5 cm (6 sides at least, never more than
asked), and smooth normals carry the round. The bubbles round each fork's fillet with 4 points (`domes.ARC`) and cut the
glazing into panes of about 5.3 m (`frame.glazing.pane`); The Dish is thinned harder (decimate 0.13 to 0.22). Most of what
is left are boxes (beams, treads, rails: 70 % of the VAB); their hidden faces stay because `check.py` wants closed shells.

**Props** (triangles each): mug 60, paper pad 12, pen 12, keyboard 12, mouse 20, monitor 40, desk phone 40, lamp 60, bin 30, plant 150, chair 220,
cubicle (panels and desk) 120, console 260, theatre seat 160, sofa 200, table 60, locker 24, bunk 120, tool chest 60, rack 40, bollard 40, path lamp 80,
tree 600, shrub 200, cone 40, barrel 50, crate 12, extinguisher 60, suit 900. A desk's small things also exist as four ready-made **clusters**
(mug, pad, pens, sticky notes, photo frame in one mesh), so one instance dresses a desk.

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

**Net glass** is one texture that holds one triangular pane with its grey bars along the edges (alpha 1, rounded in the
normal map, a steel star in each corner) and the pane inside (faint tint and smudges, low alpha). Every pane of the bubbles
maps onto it (`NET_UV`, `net_uv(k)`), so the net costs no triangles and never flickers.

**Shared atlases** with named cells (`materials.CELLS`, drawn by `surfaces/atlases.py` with the rasteriser in
`surfaces/draw.py`, Blender's fonts for text): `Props` (2048, 8 x 8 cells of 256: woods, plastics, fabrics, paper and
pictures, metals, safety colours, keyboards, panels, buttons, gauges, cables, suits, the emblem patch), `Screens` (2048,
24 screens and 4 tickers, all glowing), `Signs` (2048: the Meow Space Center emblem and wordmark, 12 safety signs, 32 room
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
roads every 22 to 28 m on alternating sides 0.8 m off the kerb, always at junctions and spur ends; plaza edge, entrance
bollards and canopy downlights every 5 m over the steps, uplights at the bubbles' rib feet (found from `domes.Frame` like `domes.feet`), VAB apron
floods and lettering floods, rail lamps every 30 m outside the platform's clearance; pad: tower floods at three levels (5500), mast
floods (22000, range 170, so the pad reads from across the field), trench rim, ramp, bank stairs, tank farm. Light pools: `LampPool` discs (glass, alpha 0, night-only emissive written
by `grounds_lights.pool_textures`) under street and plaza lamps, a glow decal (integration.md "Glass and glow"). Colour 3000 K
on paths, 3500 K on buildings; positions keep out of roads, the plaza, bays, the rail's and the craft's clearance and the line
of sight from Mission Control to the pad. `preview.py --night` gives only lights of range 120 m and more a shadow (EEVEE's
shadow pool overflows with 300 lights and lights without pages go black).
Inside the VAB (end of `m_vab.py`, all `night`): 17 floor floods (`VabWallFloods`, grey steel, yoke, lit lens) 1.6 m inside the
wall between the ribs, clear of the door, the masts and the admin portal, each aimed at the wall 30 m up (range 95 m, soft
cone 18 to 52 degrees, 3000 K); 8 cooler lamps (`VabFrameLamps`) clamped to the frame at 62 m between the work decks, aimed
up the wall to the crown; four broad fills 18 m over the floor.

The Admin atrium, office strips and Mission Control galleries use broad, lower-powered light from above the occupied space.
Honed terrazzo roughness spreads reflections from spill light. The wooden grand staircase landings meet the surrounding floor
at a seam, and the sofa arms and bases have separate exposed surfaces. The Admin collision meshes are shared with the previous
layout. `complex-admin-polish` captures the stairs, sofas, atrium, offices and gallery in the game's lighting.

The cart's 2048-pixel atlas uses hand-laid UVs shared by the parked and drivable meshes, with dedicated texel density for the
tires, alloy rims, stitched upholstery and floor. Each wheel has an explicit 40-section rounded carcass, raised tread and spokes.
The normal map carries tread cuts and other shallow relief. `cart_liveries.py` draws Hunter's orange bands, Polaris's layered
red and blue stripes, and Banjo's burgundy dashes, including all three names on the left roof trim. The cart model
stage draws the three masters automatically. The [cart model guide](../../art/complex/cart_parts.md) covers the
UVs, model axes, rebuild, budget and Blender Lab MCP preview loop. The `complex-cart-liveries` shot list checks
all three designs, the suspension and the seated kitten in KSA.

Hero things get a **baked atlas of their module** (2048 at most, two at most; Builds and VabMachines were 4096 until the art pass): `bake.py` turns the named surface of each face
(`with mesh.surface('YellowPaint'):`, the names in `surfaces/library.py`) into maps, with occlusion in crevices, worn
edges, grime, streaks and stencils, as The Dish does, and light everyday wear (key `wear`, default 1: smudges, fine
scratches, edge chips, dust on top, faint rust runs and oil on steel; 0.3 on flight hardware, 0 on leaves and soot; a module
raises or lowers it with a variant in `surfaces/library.py` (like the `Used...` and `Flight...` ones), e.g. `wear=2` for hard-used kit). UVs are unwrapped and packed once at the model stage
(`bake.unwrap`), so the bake can run again. Parts that move against each other are baked apart.
`blender ... --python bake.py -- --example` bakes and renders a test machine.

**Texture compression** (`basis.py`; `make.ps1 -Stage textures`): the PNG masters in `art/textures` (the rovers' too) are not
shipped. `basis.py --all` writes each changed one to `assets/Textures/<name>.ktx2` (Basis Universal, every mip level, encoded by
the libktx that comes with Blender) with a `<name>.toml`, and records it in `art/textures/encoded.json`; `tools/check-stage.py`
fails when a master changed without it. 2026-12-16: 218 textures, 70 MB (the PNGs were 471 MB before they were made smaller).
Seen in the game: the extension picks the loader; the `.toml` (`scblockformatfamily` 6 = BC7, 5 = BC5 for normals, which takes
Basis' colour as red and its alpha as green) says what the file is unpacked to at load. **Without the `.toml` it becomes RGBA8
and takes four times the video memory.** 24 textures at 2048 and 4096 took about 670 MB less; loading took as long as before.
The game never makes mip levels for compressed textures, so the file holds them. The shader linearises the diffuse itself, so
colour is stored UNORM. The small format (ETC1S) rounds a block's colour to 5 bits per channel, which gave pale concrete pink
and green clouds: diffuse maps get a random offset per block first, and a texture that still drifts takes the larger UASTC.
Two things stay cheap: grain at the one-pixel scale kept small, and sizes by use ("Texture budget").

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
