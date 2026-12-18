# Rover proving grounds: the terrain decal

`proving_terrain.py` holds the one height function of the proving grounds and writes the decal that carries it into the
game. Run it with any Python that has numpy (Blender's: `"C:\Program Files\Blender Foundation\Blender 5.3\5.3\python\bin\python.exe" proving_terrain.py --verify`).
Everything below was read from the decompiled build in `ksa-game-assemblies/current` and proved by evaluating that code
in Python (`verify()`); nothing here has been run in the game yet.

## What the game does with a decal (build 2026.12.7)

* `DecalModifierReference.Evaluate` (CPU: physics, rovers, `GetTerrainHeightFromDirCcf`) and `Modifier_Decal` in
  `Shaders/Planet/ProceduralModifiersLibrary/Modifiers.glsl` (GPU: the terrain mesh) do the same thing:
  `local = q * (dir * R - forward * R)`, `u = (local.x / Radius + 1) / 2`, `v = (local.y / Radius + 1) / 2`, nothing
  outside 0..1; `feather = 1 - smoothstep(1 - SmoothFactor, 1, 2 * |uv - 0.5|)`;
  `add = (sample(uv).r - 0.5) * Amplitude * weight * feather`. With `Additive` true that is added to the height and
  `AltitudeOffset` is not used. Without it the height is pulled to `AltitudeOffset` first (the flat site decal).
* Units: the code calls them km, but the body radius it uses is the mean radius in metres, so `Radius`, `Amplitude`
  and `AltitudeOffset` are metres (the site decal already relies on this, `integration.md`).
* `q = Rz(Rotation + 90 deg - longitude) * FromTo(forward, +Z)` (Hamilton product, `doubleQuat.operator *`). With
  `Rotation` 0 at our site, **u grows to the west and v grows to the south**: the picture's column 0 is the east edge,
  row 0 the north edge (a plan with north up, mirrored left to right). Proof: 100 m east of the centre lands at
  u = 0.14286 (= 0.5 - 100/280), 100 m north at v = 0.14286; the bearing error from the meridians' convergence is
  1e-5 (3 mm over 100 m), the scale error 1.3e-5 (mean radius against the site's height).
* `weight`: the biome mask (no `<Biomes>` list means every biome, weight 1) times the amplitude-height curve (default
  1). The image is read by `TextureAsset.SampleBilinearWrapped` (CPU, texel centres at (i + 0.5) / size, wraps at the
  edges: ours is zero there) and `texture()` with the linear sampler (GPU, mip 0).
* Format: a PNG without a manifest is forced to RGBA8 by `TextureReference.ReadAsset` and only the red byte is read
  (/255). A `.toml` beside it with `format = 70` (`VkFormat.R16_UNORM`) loads a 16 bit greyscale PNG as one 16 bit
  channel (`Stb.Load16`, `SampleSingleComponent` reads a ushort / 65535). `Category="TerrainHeight"` keeps it at full
  size on the GPU (`GameSettings.GetMaxTextureSize` gives 0 = no cap).
* Order: the modifiers run sorted by `Order` (`TerrainReference`, `List.Sort`, not stable), so ours must have a higher
  `Order` than the flat site decal (9999), or it may run first and be flattened away.
* Texture slots: a body has 16 modifier texture slots (`ProceduralModifiersRenderData.NUM_TEXTURES`), one per texture
  of every modifier, even a shared one. Earth uses 13 (5 tiling details, 2 tiling colours, 6 launch-site decals), the
  site decal 14, **this one 15**. One slot is left for the whole mod; a 17th would index past the array.

## The map

| | |
|---|---|
| File | `assets/Textures/Complex_ProvingHeight.png`: 2048 x 2048, 16 bit greyscale, red channel, with `Complex_ProvingHeight.toml` (`format = 70`, `mipMaps = false`) |
| Decal | centre = layout `proving.centre` (-300, -345), `Radius` 140 m: the map covers 280 m square, 0.137 m a texel |
| Values | `texel = round(32767.5 + h / 20 * 65535)` at 20 m amplitude. Heights span −3.63 to +9.22 m. |
| Feather | `SmoothFactor` 0.05: full strength out to 133 m from the centre; h is already zero, with zero slope, outside the ellipse (130 x 95 m) |
| Zero level | Texel 32768 is 0.15 mm above the zero level before feathering. |

Measured against h at 200 000 random points in the ellipse (`--verify`):

| Map, positions | max error | rms | flat ground (< 2 deg) | slopes over 10 deg |
|---|---|---|---|---|
| 16 bit, exact positions | 2.15 mm | 0.25 mm | 0.24 mm | 2.15 mm |
| 16 bit, float32 positions | 363 mm | 17.8 mm | 31 mm | 363 mm |
| 8 bit, exact positions | 39.2 mm | 23.8 mm | 39.2 mm | 38.3 mm |
| 8 bit, float32 positions | 374 mm | 29.6 mm | 46 mm | 374 mm |

The 16-bit map keeps each height increment near 0.31 mm. An 8-bit map at this amplitude has increments of 78 mm.

**The game's own float32 is the larger error.** `Evaluate` works with `TextureNormal` (the direction as float3) times
the radius in metres, about 6.4e6: the sampled point is off by up to 0.15 m east-west and 0.46 m north-south (rms 0.04
and 0.12 m), the same for every point of a float32 cell, so on a slope the CPU height is a staircase with treads of
0.2 to 0.4 m and risers of slope x tread: 4 cm on the 10 degree banks, 7 to 8 cm on the whoops' flanks (12 degrees),
nothing on the flat. The GPU mesh has the same kind of error at its own vertices. This is not the map's fault and
applies to every decal; the stock decals are flat, so nobody noticed. **Suggestion for the code track**: a Harmony
prefix on `DecalModifierReference.Evaluate` for our key that computes `local` in double from `modData.Direction` (it
is a `double3`) brings the CPU (physics, rovers) to the 1.5 mm line above; the drawn ground then differs from the
physical one by at most slope x 0.46 m where it is sloped (visual only). Compare with `rover.probe`.

## The XML for `assets/PreGameComplexSite.xml` (code track; I do not edit that file)

A texture entry beside the static objects, and a second decal after the site decal in Earth's `Modifiers`:

```xml
  <Texture Id="PreGameComplex_ProvingHeight" Path="Textures/Complex_ProvingHeight.png" Category="TerrainHeight" />
```

```xml
          <Decal Key="PreGameComplex_ProvingGrounds">
            <Amplitude Value="20" />
            <Order Value="10000" />

            <Radius Value="140" />
            <Rotation Degrees="0" />
            <Location Key="MeowSpaceCenterProvingGrounds">
              <Latitude Degrees="28.67118734" />
              <Longitude Degrees="-80.72337496" />
            </Location>

            <AltitudeOffset Km="0" />
            <SmoothFactor Value="0.05" />
            <Additive Value="true" />

            <HeightMap Ref="PreGameComplex_ProvingHeight" />
          </Decal>
```

The location is site (-300, -345) from LC-1 (28.67429, -80.72030) through `SiteFrame` (east and north of the landmark,
origin 80.25 m over the mean radius of 6371 km), to 8 places. If `layout.json` `proving.centre` moves, run the script
again: it prints the new location (`--verify`), the map and this table change with it.

Note: `layout.json` `flatten` now says centre (-150, -190), radius 640, clear 430, while the XML's site decal still has
(-170, -95), 520 m. The ellipse's farthest point from (-150, -190) is 332 m away (at (-414, -391)), inside the flat
416 m of the new decal; from (-170, -95) it is 387 m (at (-389, -414)), **outside the old decal's flat 338 m**, on its
feathered rim. The proving decal adds to whatever ground is under it, so it must sit on the flat: please ship it with
the new flat decal (and the ground clutter clearance of 430 m, which covers the ellipse's farthest 332 m).

## The ground: what h holds

All in `proving_terrain.py`; h is metres above `terrainZ`, zero with zero slope on and outside the ellipse.

* **Tracks**: the drawing's polylines (`layout.json`), Catmull-Rom (`layout.spline`), resampled every 0.5 m and smoothed
  with sigma 4 m. Running width 7 m, shoulders 6 m. Main loop 455 m, link 70 m, inner spur 69 m, outer spur 98 m. The
  smoothed lines are in `proving_heights.json` (`tracks`) and `track_lines()`: everything placed along a track uses them.
* Track surface = the ground under it smoothed along the track (sigma 6 m), 2 % crown on straights, banked turns from
  the curvature (radius 40 m: 8 deg, 14 m and less: 15 deg; gentler turns stay crowned), the bank faded in and out over
  about 10 m, through zero between opposite turns, and nowhere within 20 m of a junction. Outer edge raised 1.5 x 3.5 m x
  tan(bank), inner edge 0.5 x 3.5 m x tan lower: water runs to the inside, along the low edge, and out where the bank
  ends. Main loop banks reach 14.4 deg, the link 11.3 deg.
* **Whoops**: seven waves of 0.3 m, 4.5 m long, from (-306, -300) westward on the north straight (steepest 12 deg).
* The **link hill** tops out at 4.9 m at (-342, -333). The marked west climb from (-367, -333) to (-351, -333)
  reaches 33°. The **southwest hill** sits at (-385, -379) with a rounded summit, a steep southwest face, and other
  approaches. The tallest point on the course reaches 9.22 m and the steepest local slope reaches 50°.
* **Summit** (-306, -337.5), 3.1 m, flat-topped: the inner spur ends on it (flag).
* Crests on the north straight (-366, -298.5, 2 m) and the east climb (-270, -371, 2.1 m); a rise under the south
  hairpin; a **dip** of 1.2 m on the middle straight at (-349, -366).
* Smaller craters sit west, south and in the infield. The **impact crater** at (-237, -380) has a 15.5 m nominal rim
  radius, a 3.7 m depression and roughly 1.1 m of raised rim. A lowered northwest rim and broader inner slope provide an
  entry. Spoil heaps sit at (-222, -372), (-212, -383) and (-412, -360).
* Relief between the tracks: value noise of 0.2 m at 30 m, 0.08 m at 11 m, 0.03 m at 4.5 m.
* Flat (h = 0): the gate compound (discs at (-246, -272) r 16, (-263, -288) r 14, (-250, -295) r 10) and the skills
  lane of the outer spur ((-203, -328) r 27).
* Waves are all 4.5 m and longer (rovers read the ground on a 0.5 m grid); kerbs, steps and ramps are boxes and hulls
  in m_proving.py, never terrain.

## Placing things: `height(x, y)`

`proving_terrain.height(x, y)` takes floats or numpy arrays (site metres) and gives h, bilinear on the texel grid
(cached in `out/proving_h.npz`); `normal(x, y)`; `track_lines()`. `proving_heights.json` has the decal settings, the
features, the smoothed track lines, and h on a 1 m grid over the ellipse's box (`grid`, rows north from y0, columns east
from x0, bilinear between) for code that cannot import the script. A static object on the ground stands at
z = terrainZ + h(x, y).

## Rock strips and stunt lanes

`proving_bands.json` records 140 rocks in ten hill and crater strips, with site coordinates, body size, yaw, shape,
exposed cap height, training category and a traverse heading. The placements load after the original rock garden and
its gravel, preserving their random sequence. The initial strip locations were sampled with seed 614 against the original
230 rocks and 7 m tracks. Small rounded shoulders and moderate broad rocks use the existing meshes with deliberately
deep embedment. Flat slabs use bodies 2.86–4.05 m in length and expose low 2.29–3.14 m traverses. Rounded broad rocks
have caps 0.14–0.26 m above their centre terrain. Three steeper wedges add a harder roll-over and eight planted tall or
large boulders provide distinct avoidance challenges. The layout check samples the actual top and bottom hull surfaces
against the terrain, their exposed approach profile, and clearances. New visible cap envelopes are at least 2.12 m apart.
The additional 32 stones, laid out with seeds 83214 and 83222, fill the strips with eleven small rounded, eleven low rounded, six broad embedded and four
flat slab profiles, with further variation in size, exposed height and orientation. Their placement preserves the earlier
108 rock transforms and the swept paths of the driven approach, traversal, gap and avoidance scenarios.
The lower northwest entry to the impact crater remains open.

`proving_stunt.py` aligns the two concrete lanes on y = -350.5 m. Their 22 m run-ups lie nearly flush with the flat
terrain and the twelve metre ramp tops follow `terrainZ + .062 + 2(t/12)^2`. The 6.2 cm allowance keeps the slab above
the game's visual terrain tessellation. A one-metre entrance apron outside each run-up eases the transition from the
natural ground. The visible continuous shell and matching
convex wedges share the same one-metre stations. West runs from x = -454 toward -420 and east from x = -146 toward -180.
Both have a 24 m clear fence opening with 9 m bypass lanes on each side of the 6 m ramp and a landing corridor without
scenery or other colliders. The underlying height
decal keeps its original terrain settings and coordinates.

## Ground colour

A decal cannot choose a biome: `<Biomes>` on a modifier only limits where it applies, and the biome comes from Earth's
biome maps (Grass here). So the proving grounds would be lawn coloured. Two ways to sandy ground, for the code track:
1. A `LatLonAltColorMask` modifier (colour only, no texture slot): a latitude curve and a longitude curve that are 1
   over 28.67033 .. 28.67204 N and 80.72471 .. 80.72204 W (longitude -80.72471 .. -80.72204) (the ellipse's box) and 0 outside, `EdgeSoftness` and noise
   for a ragged edge, `Color` a dry sand (about #b59c72, alpha 0.8). The colour then covers the box, a little more than
   the ellipse.
2. Or our own ground: the static ground pieces could carry a `Terrain`-bucket material in sand; that is a lot of
   triangles for 18 000 m^2 and would hide the terrain decal's own shading.

The first is cheap and matches "sandy colours, unlike the lawn" in the design.
