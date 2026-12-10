---
type: Design Note
title: The zero-g indicators
description: The choosable indicators (sardine tins, yarn balls, half kiwi, great white, kiwi shark, teddy bear), how their original art is made by art/make_indicators.py, the XML that loads it, colliders and masses, and what was learned getting it to look right in game.
tags: [indicators, art, blender, glb, textures, parts, floaty-mcfloatface]
resource: ../art/make_indicators.py
generated: { by: claude-code/opus-5.5, at: 2026-12-10T13:30:00Z }
status: stable
---

# The choice

`CabinLayout.Indicators` is the table the window's **Indicator** combo and `floaty.spawn indicator=` read: a key,
a name and the batch of part ids one press of **Release** lets go (one part per free spawn point).

| Key | Name | Batch | Mass each | Collider |
| --- | --- | --- | --- | --- |
| `sardines` | Dean's Sardines | tin A, B, A, B (stock meshes) | 60 g | box |
| `yarn` | Yarn Balls | red, yellow, blue | 40 g | sphere r 3.2 cm |
| `kiwi` | Half Kiwi Plushie | two halves | 35 g | convex hull |
| `shark` | Great White Plushie | one | 80 g | three convex hulls (body, dorsal, tail) |
| `kiwi-shark` | Kiwi Shark Plushie | one | 70 g | three convex hulls (body with feet, snout, dorsal) |
| `teddy` | Teddy Bear Plushie | one | 90 g | two convex hulls (body with arms and legs, head with ears and muzzle) |

Every indicator part is a one-part debris vessel (see [overview](overview.md)): `CrashTolerance="1e12"`, the
`Hidden` editor tag, `Pods.IsLoose` recognises it by `CabinLayout.LooseParts`. Adding one: add its parts, add the
ids to `LooseParts` and a row to `Indicators`; `check_assets.py` then checks the parts.

# The art pipeline

Sardine tins reuse stock meshes. Everything else is original art, made by one script and never edited by hand:

```sh
"C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --factory-startup \
    --python mods/floaty-mcfloatface/art/make_indicators.py [-- --no-preview]
```

It builds the meshes procedurally with `bmesh` (lofted ellipse sections, tubes, UV spheres; each piece carries its
own UV island), paints the textures with numpy and writes:

* `assets/Meshes/FloatyIndicators.glb`: meshes `FloatyMcFloatface_YarnBall`, `_KiwiHalf`, `_Shark`, `_KiwiShark`, `_TeddyBear`,
  in metres, centred on their bounding box (so masses and simple colliders sit at the part origin), exported with
  `export_yup=False`, no materials, tangents on (as unscience's beverage cooler).
* `assets/Meshes/FloatyIndicators_Collision.glb`: `_ColMesh_FloatyMcFloatface_*` convex hulls, low-poly, in the
  same frame as the render meshes.
* `assets/Textures/Floaty*_{Diffuse,Normal,ORM}.png`: diffuse in sRGB, normal and ORM (R occlusion, G roughness,
  B metal) linear. Yarn shares one normal and ORM map across three diffuse colours.
* `art/previews/*.png` (git-ignored): EEVEE studio renders for a quick look before going in game.

The teddy's tee print ("SPACE", "is fun!" below with a star for the i's dot, sparkles) is real
text: `shirt_print()` lays out Blender's built-in font (Inter, OFL) glyph by glyph, fattened with the curve's
`offset`, renders it black on transparent (workbench, orthographic) to `art/previews/_shirt_print.png`, and
`teddy_textures()` wraps it round the torso front and back by angle at the print centre's radius (so every upright
stroke stays on one meridian and looks upright from the front; arc length at each height fanned the letters out
where the torso narrows toward the neck), supersampled 3x3 per texel. The tee is part of the torso surface: a 1.2 mm lip at the hem and the
sleeve ends gives it an edge; seams, hem stitching and a ribbed collar are in the normal map. Both lines sit on
straight baselines with every letter upright: the first version set "SPACE" on an arc with each letter bounced and
tilted, and once wrapped round the body the end letters (S, E) looked out of line. SPACE is 62 mm wide, about 40
degrees either side of the front, so the end letters stay on the part of the torso that faces the viewer.

The fixed RNG seed makes reruns reproducible, so a rerun with no script change rewrites identical files.

# The XML

`assets/FloatyIndicators.xml`: two `MeshAtlas` rows (the collision atlas `HostOnly="true"`), a `Texture` row per
PNG, a `PbrMaterial` per look, one render `SubPart` per mesh and material pair, and the seven parts. KSA caches
part models by `PartModel Key`, so every pair has its own key (`check_assets.py` checks they are unique across both
XML files). The csproj ships `assets/Meshes/*.glb` to `Meshes/` and `assets/Textures/*.png` to `Textures/`.

# Looking right in game

The harness `indicators` scenario puts one of each outside the pod in sunlight, held still (`floaty.spawn` with
`at` and `still`), and takes close-ups (camera `Stars` frame, 1.2 m, a narrow field of view). What that showed:

* **No regular fabric patterns.** A sine-wave weave in the normal and diffuse maps (about 9 pixels a period) turned
  into moire stripes in game, where a plushie covers a few hundred pixels. `plush_nap` (smoothed random noise) reads
  as fleece at any distance.
* **Darker than looks right in Blender.** Sunlight in orbit is harsh; the shark's grey back washed out to white at
  sRGB 0.45 and reads right at 0.30 to 0.39. The kiwi flesh is toned down from lime to (0.38, 0.60, 0.11). The
  teddy's fur read orange-tan at (0.40, 0.26, 0.14) and brown at (0.31, 0.19, 0.10).
* **Plush is thick.** Fins under a third of their chord thick look like paper or pins in game; the script makes them
  34 to 40 % of the chord with a 3 mm minimum, and the kiwi shark's legs short and fat with rounded feet.
* **Orientation is random.** Released indicators tumble; the showroom keeps the pod's frame, so the shark may show
  its belly. Mesh "up" is Blender +Z.
* The cabin itself is dim from inside (IVA); the indicators read best through the windows or with the cabin lit.
