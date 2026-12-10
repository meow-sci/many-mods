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

**The teddy** is a cartoon plush: short arms and legs that are thin where they leave the body and swell into big
round paws and feet (`limb()`: a neck radius up to where the limb leaves the body, a smooth flare, then a ball end;
the sole and paw pads sit on the balls), one arm up waving, a cap sleeve at each shoulder.

**Its tee** is a deep-space print all round: navy jersey with soft violet nebula waves (periodic round the body, so
no seam), about 230 stars of a few tints and sizes and two dozen four-point twinkles with long thin rays and a halo
(`starfield()`, sized in metres on the body because the atlas texel is wider round the torso than it is tall).
On it, front and back, white bubble-letter graffiti: "SPACE" big, "is fun!" below with a star for the i's dot.
`shirt_print()` lays out Blender's built-in font (Inter, OFL) letter by letter, leaning (`shear`), fattened with the
curve's `offset` into bubble letters, tucked into each other, and both lines tilted up to the right at one angle with
every letter on its line's baseline (a first version that bounced and tilted single letters looked misaligned).
It renders two coverage layers (workbench, orthographic, `art/previews/_shirt_print_*.png`): the fill, and the
outline (the same letters fattened 1.1 mm more). `teddy_textures()` wraps them round the torso front and back by angle
at the print centre's radius (every upright stroke stays on one meridian; arc length at each height fanned the
letters out where the torso narrows), supersampled 3x3 per texel, and paints a hot-pink drop shadow (the outline
shifted down-right), the dark outline and the white fill, as slightly glossy raised ink. The print is about 92 mm
wide, so its ends wrap onto the sides. The tee is part of the torso surface: a 1.2 mm lip at the hem gives it an
edge; seams, hem stitching (pale blue) and a ribbed collar are in the normal map.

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
