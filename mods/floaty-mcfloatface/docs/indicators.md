---
type: Design Note
title: The zero-g indicators
description: The choosable indicators (sardine tins, yarn balls, half kiwi, great white, kiwi shark, teddy bear, Wide Dean), their sizes and the Size slider, how their original art is made by art/make_indicators.py, the XML that loads it, colliders and masses, and what was learned getting it to look right in game.
tags: [indicators, art, blender, glb, textures, parts, floaty-mcfloatface]
resource: ../art/make_indicators.py
generated: { by: claude-code/opus-5.5, at: 2026-12-10T13:30:00Z }
status: stable
---

# The choice

`CabinLayout.Indicators` is the table the window's **Indicator** combo and `floaty.spawn indicator=` read: a key,
a name and the one part a press of **Release** lets go, at the spawn point (`CabinLayout.SpawnPoint`, see the [overview](overview.md)). One entry per model (the owner
chose that over batches or a random variant, 2026-12-10): each sardine tin and each yarn colour is its own entry. The combo lists them in the table's order, which the owner
set (2026-12-10): Wide Dean, Kiwi Shark, Teddy Bear, Sardines A, red yarn, Half Kiwi, Great White, Sardines B, blue
yarn, yellow yarn. The first is the window's default.

| Key | Name | Model | Drawn size | Mass | Collider |
| --- | --- | --- | --- | --- | --- |
| `sardines-a`, `sardines-b` | Dean's Sardines A, B | tin A or B (stock meshes) | stock tin, x1 | 60 g | box |
| `yarn-red`, `yarn-yellow`, `yarn-blue` | Yarn Ball (Red, Yellow, Blue) | one ball | 8.5 cm (x1.3) | 40 g | sphere r 3.2 cm, scaled |
| `kiwi` | Half Kiwi Plushie | one half | 8.6 cm across (x1.3) | 35 g | convex hull |
| `shark` | Great White Plushie | one | 27 cm long (x1.3) | 80 g | three convex hulls (body, dorsal, tail) |
| `kiwi-shark` | Kiwi Shark Plushie | one | 17 cm tall, 16 cm long (x1.3) | 70 g | three convex hulls (body with face and the tail's top, the curled tail with its fin, dorsal) |
| `teddy` | Teddy Bear Plushie | one | 14 cm tall (x1.3) | 90 g | two convex hulls (body with arms and feet, head with ears and muzzle) |
| `wide-dean` | Wide Dean | one | 29 cm wide, 14 cm tall (x1.3) | 100 g | two convex hulls (body with arms, boots and backpack; helmet with its brim) |

Every indicator part is a one-part debris vessel (see [overview](overview.md)): `CrashTolerance="1e12"`, the
`Hidden` editor tag, `Pods.IsLoose` recognises it by `CabinLayout.LooseParts`. Adding one: add its parts, add the
ids to `LooseParts` and a row to `Indicators`; `check_assets.py` then checks the parts.

# Size

Two scales multiply (the owner's ask, 2026-12-10: everything but the sardines 30 % larger, and a slider):

* **The default, in XML.** Each plushie and yarn part references its render subpart with
  `<SubPart Key="Body" Ref="..."><Transform><Scale X="1.3" Y="1.3" Z="1.3" /></Transform></SubPart>`. A `Part` has
  no scale attribute of its own, and a subpart's scale only reaches components *on that subpart*, so the
  `<Collider>` lives in the subpart definition next to the `PartModel` (stock does this too: 44 Core subparts carry
  colliders). The masses stay on the part as authored; their `InertMasses` shapes were sized up by 1.3 by hand.
  `check_assets.py` checks the scale is a uniform `INDICATOR_SCALE` (1.3) and that no collider is left on the part.
  The sardine tins in `FloatyMcFloatface.xml` keep no scale.
* **The Size slider, at spawn.** `IndicatorSpawner.Size` (0.1 to 3, default 1, clamped by
  `CabinLayout.ClampIndicatorSize`) is captured with each request; `TrySpawnTin` sets `root.Scale` and calls
  `RefreshScale()` and `UpdateBounds()` on the new part before building its vessel. KSA's own part scale carries
  meshes, colliders (an owned scaled shape per `ColliderModule`) and inert mass (by volume, so a 2x teddy weighs
  0.72 kg), and the vessel's save keeps it (`PartInstance` transform). Bigger sizes also need the spawn point
  clearer (`SpawnClearance * max(1, size)`). Right-click the slider to reset it to 1.00x.

At 3x a shark is about 80 cm long; in testing a 3x teddy and shark stayed inside the hull. Much bigger and the
spawn point (18 cm from the colliders) could start one inside a wall.

# The art pipeline

Sardine tins reuse stock meshes. Everything else is original art, made by one script and never edited by hand:

```sh
"C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --factory-startup \
    --python mods/floaty-mcfloatface/art/make_indicators.py [-- --no-preview]
```

It builds the meshes procedurally with `bmesh` (lofted ellipse sections, tubes, UV spheres; each piece carries its
own UV island), paints the textures with numpy and writes:

* `assets/Meshes/FloatyIndicators.glb`: meshes `FloatyMcFloatface_YarnBall`, `_KiwiHalf`, `_Shark`, `_KiwiShark`, `_TeddyBear`, `_WideDean`,
  in metres, centred on their bounding box (so masses and simple colliders sit at the part origin), exported with
  `export_yup=False`, no materials, tangents on (as Wing Walker's Beverage Cooler).
* `assets/Meshes/FloatyIndicators_Collision.glb`: `_ColMesh_FloatyMcFloatface_*` convex hulls, low-poly, in the
  same frame as the render meshes.
* `assets/Textures/Floaty*_{Diffuse,Normal,ORM}.png`: diffuse in sRGB, normal and ORM (R occlusion, G roughness,
  B metal) linear. Yarn shares one normal and ORM map across three diffuse colours.
* `art/previews/*.png` (git-ignored): EEVEE studio renders for a quick look before going in game.

`art/save_blend.py` saves a plushie as an openable `models/<name>.blend` (so far `kiwi-shark`, at the owner's request,
2026-12-10): the mesh with its material and packed textures, its collision hulls hidden in a Collision collection, and
the preview lights and camera. It is a copy to open and look at, not the source: the shapes still come from
`make_indicators.py`, so re-run `save_blend.py` after changing it. `models/` is not part of the release.

**The teddy** is a chibi cartoon plush, shaped over a dozen render rounds with the owner: a small round tummy
(`TEDDY_T` sizes the torso and everything on it: tee, hems, print, stars), a big head (`TEDDY_HEAD_K` sizes the head
alone; the eyes, ears, muzzle and nose keep their sizes and sit on its surface by direction), tall oval bead eyes, a
small button nose, mismatched ears (one bigger and flopping out, turned forward; one smaller, upright, turned back).
The arms are `limb()`s: thin under a cap sleeve where they leave the body (found from the torso's shape), then one
straight taper that meets a round paw tangentially, so there is no kink. `arm_len` and `arm_wide` scale an arm's
reach and its thickness, paw and sleeve; a taper needs at least paw + sqrt(paw^2 - neck^2) of reach, and a shorter
reach is clamped (and reported) because the paw would otherwise sink into the shoulder as a plain bulb. One arm waves.
The legs are plain fur balls under the tummy, pointing down and splayed apart, sunk a third into the body (a short
tube there showed a seam ring where it met the torso).

**Fur, ears, muzzle.** The fur is light caramel with the kiwi shark's grainy stipple (`kiwi_skin`'s offset noise in
colour and height); the ear fronts are a darker brown; the muzzle a lighter sand, so it keeps an edge. Every part
needs its own patch of the atlas with about as many texels per millimetre along as around: a limb lofted over a long
thin strip (512 texels along, 41 around) smeared the stipple into streaks, so each arm has a 123 x 164 patch and each
foot a 256 x 123 one.

**Its tee** is a deep-space print all round: navy jersey with soft violet nebula waves (periodic round the body, so
no seam), about 230 stars of a few tints and sizes and two dozen four-point twinkles with long thin rays and a halo
(`starfield()`, sized in metres on the body because the atlas texel is wider round the torso than it is tall).
On it, front and back, white bubble-letter graffiti: "SPACE!". `shirt_print()` lays out Blender's built-in font
(Inter, OFL) letter by letter, leaning (`shear`), fattened with the curve's `offset` into bubble letters, tucked into
each other, the line tilted up to the right with every letter on its baseline (a first version that bounced and
tilted single letters looked misaligned). It renders two coverage layers (workbench, orthographic,
`art/previews/_shirt_print_*.png`): the fill, and the outline (the same letters fattened more). The print is framed on
its own extent and centred on `TEDDY_PRINT_Z`. `teddy_textures()` wraps the layers round the torso front and back by
angle at the print centre's radius (every upright stroke stays on one meridian; arc length at each height fanned the
letters out where the torso narrows), supersampled 3x3 per texel, and paints a hot-pink drop shadow (the outline
shifted down-right), the dark outline and the white fill, as slightly glossy raised ink. The tee is part of the torso
surface: a lip at the hem and at the neckline gives it edges; seams and a stitched turned hem at both edges are in the
normal map.

**Previews.** `art/previews/teddy.png` (three-quarter), `teddy-front.png`, `teddy-low.png` (from below, for the legs)
and `teddy-back.png`. Iterating on the look, render these (about 15 s) and only check in game once it is settled.

**The kiwi shark** was reshaped with the owner in a Blender lab on 2026-12-10 (three render rounds; it had stubby
legs and a grey snout tube before). Below the belly the egg body (`HYB_PROFILE`, kept above `HYB_JOIN`) runs on as
rings along a spine that bends back (`HYB_TAIL_*`), tapering and flattening side to side into a shark's tail that ends
in a two-lobed caudal fin in the dorsal's purple (`HYB_FIN_*`). The face is a cut kiwi: the egg's front is pressed
onto a plane with a soft edge (`HYB_FACE_CUT`), so the face sits almost flat, and its lower half swells forward into a
shark's muzzle (`HYB_MUZZLE*`) as one surface with the face, green all over. The grin is painted on that green
(`HYB_MOUTH_*`, `HYB_TEETH` eight big teeth a jaw, dark red between), and the kiwi pattern's pale centre and seed
ring are drawn about a point higher up the face (`HYB_CORE_UP`) so the muzzle below them is plain green. The dorsal
fin is 30 % smaller, well back (`HYB_DORSAL_BACK`), stands between square to the body and straight up with a small
lean back, and its root sinks 8 mm into the body so neither corner lifts.

**Wide Dean** is an astronaut plushie, shaped over four render rounds with the owner: a teddy-sized body (the teddy's
torso profile and limb fitting) in a plain white plush EVA suit with a dark belt, grey gloves with dark cuffs, grey
boots with dark soles, a grey collar ring and a little plush backpack (a rounded box with two valves) on the back,
under an ultra-wide helmet (`DEAN_HEAD_R`: 6 x 27.6 x 7.3 cm before scaling) of off-white fur. The helmet has a
squarish face opening (`dean_opening()`, a superellipse, `DEAN_FACE_*`); the face is a separate panel whose rim
sits `DEAN_FACE_INSET` inside it and whose middle bulges `DEAN_FACE_BULGE` forward on a spheroid cap, and a plush
brim (a tube along the opening, `DEAN_BRIM_R`, its centre line `DEAN_BRIM_SINK` of its radius below the helmet
surface) stands round it, so the face reads as framed by a helmet. Along the top the brim runs further back over the
head (`DEAN_BRIM_TOP_PULL`, fading to none at the sides, `dean_top()`), the face's outer part rises there to meet the
helmet flush, and the photo carries on above its crop (forehead) instead of smearing its edge, with no rim shade. The face panel shows the owner's photo, `art/source/wide_dean_face.png`,
stretched to the opening: `dean_photo()` fills the dark studio backdrop left of the cheek row by row (otherwise the
crop shows it at the window edge), divides out the light's fall-off across the face (`DEAN_FACE_EVEN`) and brightens
it; `DEAN_FACE_SHIFT` moves it right so the nose is over the body's middle. One 2048 atlas (UV layout in a comment by
`wide_dean()`). For quick rounds on this one plushie, `art/wide_dean_preview.py` builds and renders only it (about
10 s) into `art/previews/wide-dean-*.png` and the sheet `wide-dean.png`; `make_indicators.py` renders the same views.

Lighting: at first the face was a flat panel set back under a brim of tube radius 7.5 mm standing 0.85 of it proud,
and in game it read dark brown unless the light came straight at it (the brim shaded it and a flat face catches
light at one angle only). The first fix made the brim 20% thinner (6 mm), standing 0.6 of its radius proud, with
a 7.5 mm bulge; the owner still saw a dark band over the eyes. Now the brim stands 0.4 of its radius proud and is
pulled back along the top, and the face bulges 12 mm: the eyes show under the sun from above and in the cabin light
(checked 2026-12-10 in Blender with one hard sun, and in game face-on through the cabin view, light default, 2.0
and off). For lighting checks in Blender, a single sun lamp and a dim world are closer to the game than the studio
preview's three soft area lights. A rise of the face's rim that reaches its middle tilts the face and shades a dark
streak down the nose: keep it to the outer part (`rise` in `dean_helmet()`).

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
  teddy's fur read orange-tan at (0.40, 0.26, 0.14) and brown at (0.31, 0.19, 0.10); the owner then chose a light
  caramel (0.50, 0.355, 0.215), which reads warm caramel in direct sun and is fine.
* **Swept fins need a sunk root.** A fin that leans back has its root chord tilted nose-up, so the great white's
  dorsal fin lifted off the body at its leading edge; `fin(sink=...)` continues the root section into the body.
  `art/previews/shark-side.png` is a straight side view for checking it. Likewise the body ends inside the tail
  fins' root (`SHARK_TAIL_S`); run further back, its blunt end poked out between the two lobes.
* **Fins get atlas room by size.** Every shark fin shares the strip v 0.75 to 1 (256 texels round each), so its u
  slice sets the texels along it: `SHARK_FIN_U` sizes each slice to its span (equal 0.24 slices left the tail lobes
  with half the texels per millimetre along as round, and the grain streaked).
* **Plush is thick.** Fins under a third of their chord thick look like paper or pins in game; the script makes them
  34 to 40 % of the chord with a 3 mm minimum, and the kiwi shark's tail fin lobes 4.5 mm thick at the root.
* **Orientation is random.** Released indicators tumble; the showroom keeps the pod's frame, so the shark may show
  its belly. Mesh "up" is Blender +Z.
* The cabin itself is dim from inside (IVA); the indicators read best through the windows or with the cabin lit.
