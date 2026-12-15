---
type: Guide
title: Making the rover models
description: The Blender pipeline, texture sets, realism targets, the game's rules for meshes and the fidelity checklist for the final pass.
tags: [rovers, art, blender, textures]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: draft
---

# Sources

Shapes follow published dimensions and the photographs in `art/reference/` (one folder per topic, `SOURCES.md` with page,
author and licence each). Photographs guide the eye; none of their pixels go into a texture.

# Pipeline

Python scripts build everything, so any model can be rebuilt and tuned: `art/make.ps1 [-Part <Name>] [-Stage model|bake|export|preview]`.
Blender 5.3 headless (`--background --factory-startup --python`), 5.1 if a feature fails; the Blender MCP for looking
and trying things out. Each family has a module (`wheels.py`, `motors.py`, `corners.py`, `rockers.py`, `chassis.py`,
`mast.py`) over shared helpers (`geo.py`: lathe, sweep tube, bolt, weld bead, bevel, coil; `surfaces.py`: procedural
materials; `bake.py`; `export.py`; `check.py`). `art/*.blend` keeps the built scenes with materials.

Look at `mods/the-dish/art` first: export, hull and bake rules there already satisfy the game.

What exists, in `art/` (`out/` is scratch and not in git):

| File | Does |
|---|---|
| `dims.json` | parts.md's numbers plus the pivots and joint points the art chose; the only source of sizes for every script |
| `spec.py` | reads `dims.json`, builds left-hand parts from their right-hand twins (`mirrorOf`), names meshes, hulls, textures |
| `geo.py` | closed solids in part space (`Shape`: revolve, lathe, cylinder, tube, box, beam, sweep, coil, bolt ring) |
| `blockout.py` | every part as simple shapes, `out/blockout.blend`; kept as `art/blockout.blend` |
| `<family>.py` | a finished family; a part whose `dims.json` entry has `"model": "<family>"` is built there into `out/<Name>.blend` |
| `textures.py` | flat 1024 maps for every set that has no finished part yet; PNG writer |
| `export.py` | `assets/Meshes/<Name>.glb` (render and `_VM` meshes) and `<Name>_Collision.glb` (hulls from `dims.json`) |
| `check.py` | the exported files against `dims.json` (below); plain Python with numpy |
| `preview.py` | fixed views, a sheet of several, a photograph beside a render |

`./make.ps1` runs everything (`-Part`, `-Stage model|bake|export|keep|check|preview`). The block-out takes about 15 s.

Conventions the scripts keep:

* Blender holds a part upright: part (X, Y, Z) is Blender (Y, Z, X), so +Z is up and +X outboard in the viewport;
  `geo.TO_PART` turns it back at export, with glTF's own Y-up turn switched off. Objects are named `<Name>_<Sub>` with the
  origin at the pivot; their mesh data is relative to it. Each part is one collection.
* Parts without a moving piece have one sub-part `Body` (chassis, cores, batteries); the mast is `Base` and `Head`.
* Hulls in `dims.json` are given in the space of the sub-part named by `on`. Wheels and motors have no fixed sub-part:
  their hull is a cylinder on the spin axis, the same in any turn.
* A wheel's `diameter` is the skin (physics' `R`); grousers stand on it, so the mesh reaches `R + h`.
* Texture files are named as their ids: `assets/Textures/PreGame_Rover_<Set>_{Diffuse,Normal,ORM}.png`.

`check.py` refuses: a missing or extra mesh or file, a mesh whose node is moved, more than one primitive, open edges or
an inside-out shell (after welding seams), a part over its triangle budget, a picking mesh of 400 triangles or more, a hull
that is not closed and convex, a spinning sub-part not centred on its axis, sizes off by more than 2 mm (wheel, motor,
chassis, core, battery, mast), a corner or rocker-bogie whose pieces do not reach their hub and joint points, and a texture
of the wrong size.

# What the game asks

* One material and one primitive per mesh, no see-through, no double-sided faces, real geometry for open mesh and spokes.
* Sub-part origin is the pivot; transforms applied; axes as in [parts.md](parts.md); glTF's axis turn undone by the exporter.
* Bakes never carry occlusion across a moving joint.
* Budgets (triangles): small wheel 12k, medium 25k, mesh wheel 60k, spring wheel 60k, motor 6k, corner 20k, rocker-bogie 25k,
  chassis 30k, mast 10k, cores and batteries 6k. Picking meshes under 400.
* Textures per set: diffuse (sRGB), normal, ORM (occlusion, roughness, metal). 2048 for wheels and chassis, 1024 for the rest;
  texel density at least 8 px/cm on parts a player stands beside.

| Set | Parts |
|---|---|
| `WheelScout`, `WheelChevron`, `WheelFineTread`, `WheelMesh`, `WheelSpring` | the wheel, both sub-parts in one atlas |
| `Motors` | all four |
| `CornerL`, `CornerXL` | one each |
| `RockerBogieS`, `RockerBogieM` | left and right share |
| `ChassisS`, `ChassisM`, `ChassisL`, `ChassisDune` | one each |
| `Mast` | the mast |
| `Cores` | both cores, with the arrow and "FWD" mark |
| `Batteries` | all three |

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
* Diffuse values between 0.04 and 0.75; the game's sunlight washes middle greys out, so keep metals below 0.6.

# Judging

`preview.py` renders each part from fixed views next to its reference photograph. Then in the game:
`tests/game/shots/parts.json` (each part, three sides, Moon light from 9 o'clock) and `rovers.json` (the ready-made rovers).

Final pass checklist, per part: outline matches the reference at first glance; proportions within 5 %; the parts that make it
recognisable are there (listed in the research page); no flat untextured area larger than a hand; roughness variation
visible in a moving highlight; seams and joints credible through the whole travel (pose at both ends); nothing floats or
passes through; icon readable; looks right beside a stock part.
