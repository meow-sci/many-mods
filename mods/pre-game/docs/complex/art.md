---
type: Guide
title: Making the launch complex models
description: Modules, shared materials, budgets, the Blender pipeline, what the game asks of static meshes, and how the models are judged.
tags: [launch-complex, art, blender, textures]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: draft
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
| `surfaces/*.py` | makes the tiling maps and atlases, procedurally, straight to `assets/Textures/Complex_<Name>_{Diffuse,Normal,ORM,Emissive,Alpha}.png` |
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
| `grounds` | paths, plaza, kerbs, parking, lamps, planters, trees, signs, fences | 60 000 |
| `dish` | the Parkes meshes of The Dish, thinned for the distance they are seen from | 60 000 |
| `props` | every repeated small thing, each once | see below |
| `cart` | the golf cart: body, wheels, motors | 12 000 |

**Props** (triangles each): mug 60, paper pad 12, pen 12, keyboard 12, mouse 20, monitor 40, desk phone 40, lamp 60, bin 30, plant 150, chair 220,
cubicle (panels and desk) 120, console 260, theatre seat 160, sofa 200, table 60, locker 24, bunk 120, tool chest 60, rack 40, bollard 40, path lamp 80,
tree 600, shrub 200, cone 40, barrel 50, crate 12, extinguisher 60, suit 900. A desk's small things also exist as four ready-made **clusters**
(mug, pad, pens, sticky notes, photo frame in one mesh), so one instance dresses a desk.

# Materials

Tiling, 2048, with metres per tile: cast concrete 4, floor concrete (polished, joints) 6, pad concrete (scorched, with a stain layer) 8, firebrick 2, paver 3,
asphalt 5, kerb 2, terrazzo 3, carpet tile 2, painted wall 4, white steel 3, grey steel 2, galvanised grating 1, hazard stripe 1, oak slats 2, ceiling panel 2, red sand 4,
ballast 3, rail steel 2, plain glass (tint, smudges, alpha) 4.

**Net glass** is one texture that holds one triangular pane with its grey bars along the edges (alpha 1, rounded in the normal map, a steel star in each corner)
and the pane inside (faint tint and smudges, low alpha). Every pane of the bubbles maps onto it, so the net costs no triangles and never flickers.

Shared atlases, 2048, with named cells (`materials.CELLS`): `Props` (wood, plastics, fabrics, paper, metals, buttons), `Screens` (glowing), `Signs`, `Foliage`.

Hero things get a **baked atlas of their module** (2048, two at most): `bake.py` turns the named surface of each material slot (`<Atlas>_<Surface>`: paint, rust, rubber ... with
occlusion in crevices, worn edges, grime, drips, stencils) into maps, as The Dish does. Parts that move against each other are baked apart.

Textures ship block-compressed with mips if the game takes them (BC7 colour, BC5 or BC7 normal), else PNG: an uncompressed 4096 map costs 85 MB of video memory. Target 600 MB for the whole site.

Large surfaces need **variation at three scales** or they look like a game from 2005: the tile itself, a second layer of geometry in the Blended bucket (stains, tyre marks, scorch, drips,
painted lines) and edges that are modelled (joints, kerbs, trims, skirtings).

# What the game asks

* One material and one primitive per mesh. Every PartModel key is one instanced draw: the same thing twice is a prop, never a copy.
* Buckets: opaque; `Terrain` (samples the ground colour: lawn and banks, so they blend in); blended (has an `<Alpha>` map; back faces culled, so a pane has two faces 4 cm apart).
* Emission needs our shader change; without it the piece must still look right. The emissive map's alpha says when it glows: 1 (or an
  RGB map) always, 0 only after dusk. Glass is glass to the shader only with a `<ThinFilm>` naming its alpha map again
  (`integration.md`, "Glass and glow"); other alpha materials (foliage) are drawn as the game draws them.
* Colliders: boxes, cylinders, closed convex hulls. Floors in large flush pieces, at least 0.3 m thick. Stairs as one ramp per flight under 35 degrees.
  Dome walls in tilted boxes 0.4 m thick. Furniture over 0.4 m tall gets one box; smaller things none.
* Nothing thinner than 3 cm in the steel seen from afar, or it flickers.

# Judging

Each module is judged from `preview.py` beside its photographs, then in the game by the shot list `tests/game/shots/complex.json` (air, plaza, every room at kitten height, noon, dusk, night).
Final pass, per room: recognisable at first glance; no bare surface larger than a door; materials differ in roughness in a moving highlight; contact between
things and floor believable; light comes from somewhere; props disordered a little; nothing floats, pokes through or repeats visibly; a kitten has room to walk.
