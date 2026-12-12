---
type: Design
title: The model and its textures
description: Where the shape comes from, how the scripts build the model, textures, meshes and hulls, the rules KSA sets for them, and how to check a change.
tags: [art, blender, textures, collision, the-dish]
generated: { by: claude-code, at: 2026-12-12T03:15:00Z }
status: stable
---

# Sources

The shape is built from scratch by the scripts in `art/`, from published CSIRO dimensions (64.0 m dish, f/D 0.41, depth
9.76 m, 30 ribs, 10.7 m tower, 5.69 m azimuth track) and photographs. Sizes without a published figure (elevation axis
21.4 m up, gear rack radius 8.3 m, hub and cabin sizes) were scaled from CSIRO's section drawing and photographs.

A SketchUp model by a third party served as a measuring check only. It names no licence, so none of its geometry or
textures may go into the mod; the same holds for the reference photographs, which are not in the repository.

# Building it

`art/make.sh` runs everything in about four minutes on a GPU; `--model`, `--textures` or `--export` runs one stage.

| Step | Writes |
| --- | --- |
| `build.py` (with `tower`, `turret`, `hub`, `reflector`, `backstructure`, `cabin`, `geo`, `params`, `materials`) | `out/the-dish.blend`, `dims.json` |
| `check.py` | Clearances from 0 to 60 degrees and the winding of closed shells |
| `surface/reflector.py`, `surface/steel.py` | The painted dish panels and the tiling steel |
| `surface/bake.py` | The other atlases, from the surface named by each material slot (`<Set>_<Surface>`) |
| `surface/install.py` | `assets/Textures/`, maps without fine detail at half size |
| `export.py` | `assets/Meshes/TheDish.glb`, `TheDish_Collision.glb` |
| `save_blend.py` | `art/the-dish.blend`, the kept copy: scene `Textured` as in the game, scene `Source` with the named surfaces |

`out/` is not in git. Edit the scripts, not the kept `.blend`: the next run overwrites it.

# What KSA asks of the model

- A mesh has one material and only its first primitive is drawn, so each sub-part's surfaces share one atlas.
- Parts have no see-through or double-sided materials. The open mesh rim and the lattice are real geometry, and faces seen
  from both sides are modelled twice. Inside-out faces are holes in the game while Blender shows them, so run `check.py`.
- Baked occlusion must not cross a moving joint: `bake.py` hides the parts that move against the one it bakes.
- Colliders are closed convex hulls, written by hand in `export.py`. When a part grows, its hulls have to follow.
- `_VM` meshes are for picking and stay low in detail.

# Checking a change

`preview.py` renders named views beside reference photographs (`--refs` names the folder). `surface/textured.py` first
gives the model its baked textures. The last word is the game: see [Testing The Dish in the game](game-tests.md).
