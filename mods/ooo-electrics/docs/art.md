---
type: Guide
title: Making and reviewing the lights
description: The original LED models, shared atlases, emission masks, Blender project files and proof sheets.
---

# Making and reviewing the lights

These are original designs. All geometry, refractors, screen printing and surface wear are generated locally, with no
external photographs, models or textures. The ten `art/Light*.blend` files use relative paths to the PNG masters
in `art/textures/`. The mod ships the meshes, animations and encoded textures in `assets/`. The Blender scripts use
helpers from `mods/ooo-rovers/art` and the repository's texture encoder at `mods/ooo-launch-complex/art/complex/basis.py`
at authoring time. The game loads the shipped assets directly.

## Model catalogue

| Mesh | Construction | Render triangles | Atlas |
| --- | --- | ---: | --- |
| `LightAmber`, `LightRed` | Gasket, retaining lip and ten dies behind a 500 mm ribbed diffuser | 416 each | Lights |
| `LightFlood` | Eight square spreaders on a 450 mm finned extrusion | 2,644 | Lights |
| `LightTwin` | Two 7 W projector heads on a 360 mm bar | 3,876 | Lights |
| `LightPod` | Single 7 W projector on a 120 mm bracket | 2,184 | Lights |
| `LightButtonAmber`, `LightButtonRed` | A 108 mm round gasket, twelve-sided lock ring and domed lens | 604 each | LightsMini |
| `LightStripS`, `LightStripL` | A 16 mm sealed channel, 120 or 400 mm long, with eight or thirty-two white dies | 456 each | LightsMini |
| `LightFloodS` | Four square spreaders on a 250 mm tilting body | 2,108 | LightsMini |

`dims.json` sets the sizes and pivots in metres. Game +X is up, +Y across and +Z forward. Blender keeps +Z up,
+X across and +Y forward. `lights.py` builds closed shells in millimetres relative to each pivot and converts
to metres before packing and export. Picking meshes have a `_VM` suffix and are hidden in the saved scenes.
The mounting plane is the back of the pad on fixed lights and the underside of the feet on tilting lights.
The four tilting heads rotate a full 360° between stationary bracket ears. `light_aim.py` writes the game animation for each one.
The base bakes separately so the housing never carries an occlusion shadow from the bracket through its travel.

Each atlas has four 1024 × 1024 PNG masters. The texture filenames retain the `PreGame_Rover_` prefix while XML
content IDs start with `RoverLights_`. Each sub-part has one material. A 36° smoothing threshold keeps machined
edges distinct. The bevels, scuffs, bare edges and dust use
`surfaces_cores.py`. The local `surfaces_lights.py` projects the optical patterns and service plates in object
space. `cores.pack` weights their UV islands by 2.25 and 3.5 respectively, with the long white strips at 1.25
so they fit. KSA uses the red emission channel as a white mask. The markers keep the strongest emission on the dies
so the lens tint remains visible in ambient light.

The two tilting flood bars, both spotlights on the twin bar and the single spotlight carry the lowercase
**catman** supplier wordmark and **all the W** slogan on the existing 50 × 18 mm service plates. The final
rising stroke of the W is a yellow lightning bolt with a squared base and a height of 125% of the three silver
strokes. The tongue-in-cheek print leaves the actual rated wattages in the part definitions and player guide.
`art/catman/plate-all-the-w.png` is the approved artwork for all five housings. `catman_plates.py` projects it
into the original UV islands after each atlas bake. The plate border, mounting screws and original normal,
material and emission maps are retained. The print uses the current diffuse atlases and adds no meshes,
materials or texture allocations.

## Shipping sizes

The four colored marker meshes were uniformly enlarged (strips 2×, buttons 3×), retaining their original topology, normals and atlas UVs. The native short-range colored point lights make the lens color visible at night.

Each atlas has a `ship` block in `dims.json`. The encoder takes the top mip for each channel from these limits
and records the chosen size with the master hash in `textures/encoded.json`. Both atlases ship 1024 × 1024
diffuse and emissive maps in BC7, a 512 × 512 normal map in BC5 and a 512 × 512 occlusion, roughness and
metallic map in BC7. The KTX2 files store Basis data. Their TOML sidecars request those block formats on load.

The comparison used the transcoded maps on the ten models in Cycles under daylight and low light. At 512 pixels,
the diffuse and emission maps visibly softened individual LED squares. At 256 pixels the surface maps softened
scuffs and lens highlights. Keeping the two surface maps at 512 retained those details. Each dark hex socket
also tapers to one hidden point inside the fastener after UV packing. This saves ten triangles on each of
56 screws while keeping the socket faces, UV layout and closed shells.

| All ten parts | Initial | Shipped |
| --- | ---: | ---: |
| Render triangles | 14,324 | 13,764 |
| Picking and collision triangles | 444 + 120 | 444 + 120 |
| Mesh GLBs including picking and collision, bytes | 832,484 | 807,620 |
| Eight KTX2 files, bytes | 1,264,911 | 814,280 |
| BC blocks including all stored mip levels, bytes | 11,184,768 | 6,990,464 |

The last row counts the texture blocks once per shared atlas. Driver allocation overhead and render targets are excluded.

## Regeneration

Run these commands from `mods/ooo-electrics/art` in PowerShell with Blender 5.3 installed. Set `BLENDER` to the
executable path for a non-default installation. `make.ps1` sets `KSA_ROVER_ART_ROOT` for the shared scripts
and restores the previous value on exit.

```powershell
./catman/plate-art.ps1              # regenerate the shared print if its layout changes
./make.ps1                         # both atlases and all ten parts
./make.ps1 -Atlas LightsMini       # only the compact set, including the 400 mm white strip
./make.ps1 -Stage encode           # regenerate KTX2 files after changing channel limits
./make.ps1 -Stage check            # inspect all exported meshes, pivots, UVs and master sizes
./lights_review.ps1               # regenerate studio proofs from the saved .blend files
```

Rebuild the whole affected atlas after changing the layout, since repacking can move every member's UVs. A full
run makes the authoring scenes under `out/`, bakes the textures at 32 samples, exports the GLBs, saves the
textured scenes, encodes the changed masters with `mods/ooo-launch-complex/art/complex/basis.py`, checks the meshes and renders proofs.
Use `-Stage model`, `bake`, `export`, `keep`, `encode`, `check` or `review` for a single step.

`lights_review.py` loads the saved models in Cycles. It renders the lamps off, a view showing the mounts with
tilting heads at 24°, and a low-light study using the red channel for white emission. `lights_review.ps1` assembles
the sheets under `out/review/`. The combined dark sheet is `ooo-electrics-family.png`. The original set uses
`ooo-electrics-{day,rear,lit}.png` and the compact set uses `ooo-electrics-mini-{day,rear,lit}.png`. Each panel
is framed individually. For comparison, `ooo-electrics-scale.png` places both white strips, both flood bars and both
round markers together in one orthographic view at 2.2 pixels/mm horizontally. The 100 mm scale spans 220 pixels.
Use `./lights_review.ps1 -ComparisonOnly` for just that sheet, or `-LayoutOnly` to relabel existing renders.
These studio views use the PNG masters. Check the KTX2 versions, beam throw and actual exposure in the game.
