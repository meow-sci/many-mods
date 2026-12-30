---
type: Design
title: The launch complex in the game
description: How the complex connects to KSA - site frame, drawing, glass and glow, shadows, lights, collision, the moving platform, launch, editor, menus, carts, saving and failure handling.
tags: [launch-complex, integration, harmony, ksa]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: stable
---

Verified by reading build 2026.12.7.6067, and again against the changes of 2026.12.16.6121, unless marked *to check in the game*.

# Projects

| Project | Holds | May reference |
|---|---|---|
| `complex/core` (`MeowSci.OutOfOptions.LaunchComplex.Complex.Core`) | layout, rail path, platform motion and its rules, dish motion, parking bays, zones, ray tests; no game types | .NET only |
| `complex/game` (`MeowSci.OutOfOptions.LaunchComplex.Complex`) | everything that touches KSA | Contracts, Complex.Core, the game, source from `shared/` |
| `tests/OutOfOptions.LaunchComplex.Complex.Core.Tests` | headless checks | Complex.Core |

`LaunchComplexSystem : ISystem`, id `launch-complex`. Not referenced by, and not referencing, rovers.

# Where it stands

`assets/PreGameComplexSite.xml` adds three launch-pad landmarks to Earth. LC-1 and the VAB are the crawler's stops,
and **Jazzy Rover Proving Grounds** starts rovers near the track. Each landmark refers to a `StaticObject`
with a footprint and spawn height, with the two platform stops at 8.15 m above the terrain and the rover site at ground level.
The game's own launch menus, checks, crew assignment and placement use these landmarks. The flattening and proving grounds
terrain decals provide the ground.

KSA presents each location by its key. The LC-1 and VAB keep their original Meow Space Center keys.
The proving grounds key is `Jazzy Rover Proving Grounds` in `PreGameComplexSite.xml`, `LaunchComplexSystem`,
the editor selection and bridge payloads.
All three keys are explicitly recognized by the complex for clutter and editor behaviour.
`LaunchLocations.DisplayName` supplies the player-facing names for the mod's recovery question and editor result,
using **OWW LC-1** for the pad and **Simon’s Shed** for the VAB. These aliases are rendered by the mod’s own UI.
The map, camera picker and kitten spawn picker use the facility nicknames. The `Meow Space Center LC-1` and
`Meow Space Center VAB` keys used by native menus, saves and bridge selectors are preserved.

`SiteFrame` gives site to Ccf, Cce, Ecl and Ego, and back. Place, height and slope are chosen with the `complex.survey` bridge
command: flat within 2 m over 350 m before the decal, on grass, at least 3 km from a stock pad, over 3 m above the sea.

## The site (surveyed in build 2026.12.7.6067)

**LC-1, the site origin: 28.67429 N, 80.72030 W** (longitude -80.72030). Terrain there 79.88 m over Earth's mean radius
(KSA's Florida lies some 70 to 130 m up; the sea is below 0). The flat disc, 350 m around `flatten.centre` (-170, -95) from the
pad, at 28.673436 N, 80.722043 W:

| Measure (5 m samples, 15 373 of them) | Value |
|---|---|
| lowest, highest, mean | 79.33, 81.18, 80.10 m |
| range | 1.85 m (rule: 2 m) |
| best-fit plane | 0.063 degrees, 1.1 m per km, falling toward bearing 125 |
| off the plane | 0.35 m rms, 1.25 m at worst: gentle bumps of the game's hills modifier |
| decal disc (520 m, 50 m samples) | range 4.04 m, 0.074 degrees |
| biome | Grass at every sample; the ground cover is pine forest (clutter), which the site must clear |
| sea | 12.3 km to the north-east (bearing 56) |
| nearest stock pad | CCSFS LC-39A, 13.5 km |

Chosen by `complex.survey` over 28.4 to 28.75 N, 80.75 to 80.5 W: a 25 m height grid (1604 x 1024), candidate pads every 100 m
(95 550), of which 4 met the rule. This one has the smallest range at 5 m sampling. **Second: 28.74444 N, 80.70289 W**: range
1.94 m (5 m samples), 0.043 degrees, decal range 4.09 m, Grass, sea 6.5 km, LC-39A 17.9 km. Third: 28.61674 N, 80.73362 W, range
1.99 m. All are knife-edge: a candidate 100 m away already exceeds 2 m, so do not move the site without surveying again.
Pictures: shot list `complex-survey`. The landmark's `SurfaceHeight` and the decal's height come from these numbers.

Asset axes of static objects: +X up, +Y east, +Z north; site (x, y, z) is asset (z, x, y).

**Ground and landmarks (Task 3, measured in the game).** `assets/PreGameComplexSite.xml`: LC-1 at 28.67429, -80.72030; VAB landmark
at 28.67411009, -80.72378509 (site -340, -20). Both use `SurfaceHeight` 8.15 m and `FootprintRadius` 20 m.
The proving grounds landmark is at 28.6717179469, -80.7229444782 (site -258, -286), with zero added spawn height and an 8 m footprint.
The flattening decal is centred on `flatten.centre`
(-150, -190), at 28.672581, -80.721838, radius 640 m, smooth 0.35, so flat inside 416 m, at one height: 80.15 m over the mean radius,
the mean of the natural ground over the 430 m disc of `flatten.clearRadius` (surveyed 2026-12-16 with the decal taken out: 78.36 to
81.96 m, standard deviation 0.61 m, 0.07 degrees; the whole 640 m decal disc 75.8 to 83.9 m), so cut and fill stay within about 2 m
inside the clearing and 4 m at the decal's rim, where it blends back. The paths' z = 0 is then 80.30 m over the mean radius (the deck rule:
terrain at z -0.15, deck at 8.0, `SurfaceHeight` 8.15). Clutter is kept out to the 430 m `clearRadius` (`ClutterZones` reads it from
the layout). The first decal (centre (-170, -95), radius 520 m, height 80.10 m) gave terrain z from -0.1723 to -0.15 m over its flat core
at 5 m: the curve of the Earth under the site's plane (d^2 / 2R); over the larger core expect about 0.05 m at its edge. Survey with
`complex.ground` after any change.

**Clutter.** `GroundClutterPlacementData.PopulateLaunchPadExclusionZones` throws from the seventh launch pad, and Earth has six stock pads
before ours. The six zones feed both the drawn clutter (`Generate.comp`) and the colliding clutter (`GenerateCollision.comp`), through
`BuildEcotypeData`, tested per instance. `ClutterZones` (installed first in `Start`, before the game builds any clutter data, and never
removed, since the landmarks stay) skips the game's fill and writes, in a last postfix, the six pads nearest the main camera: our site as
one zone of `flatten.clearRadius` (430 m) around the decal's centre, with the VAB and proving grounds landmarks inside it, the others as the game makes them
(footprint + 50 m). Trees resume beyond the clearing. When the camera moves so that the six
nearest change (only on a body with more than six pads, checked every 30 frames after 20 km of camera travel), the zones are uploaded again
for the drawn and the colliding clutter and both regenerate, as the game's own clutter panel does. From Florida the pad left out is Mahia
LC-1A; near Mahia it gets its zone back and Baikonur drops out. Another mod's fill for the same throw (KSA-AndoyaSpaceport returns false
and writes the first six in list order) may run before ours or be skipped: our postfix always writes last, so the result is the same six
valid entries (proved with a stand-in rival, `complex.zones rival=first|last`). With ground clutter off the game builds no clutter data
and nothing is patched at run time; switching it on later builds it through our fill. If the install fails the system is Unavailable
with the advice to switch ground clutter off. Scenario `complex-site`.

# The core

`complex/core` reads `layout.json` (`SiteLayout`, every bad value named by its path, as `layout.json: rail.tangent: ...`) and `scene.json`
(`SceneFile`), and holds the rail path (`RailPath`, the line of `plan.py`: 341.2 m from the VAB's rail point to the pad's centre), the platform's
motion (`PlatformRun`), the dish's (`DishMotion`), the cart bays (`ParkingBays`), culling (`ZoneCuller`, `SiteFrustum`) and pointing (`SiteRay`).
Its checks: `dotnet run -c Release --project tests/OutOfOptions.LaunchComplex.Complex.Core.Tests`. The same program checks an exported scene:
`dotnet run -c Release --project tests/OutOfOptions.LaunchComplex.Complex.Core.Tests -- --scene complex/game/Content/scene.json` prints what it holds or the first bad value.

## scene.json

Schema 1, site frame (metres, x east, y north, z up), yaw in degrees counter-clockwise about z, as `layout.json`. Every list may be left out; unknown keys are ignored.

| List | Fields |
|---|---|
| `pieces` | `object` (static object id), `zone` (any name; the pieces of a zone are culled together first), `pos` [x, y, z], `yaw`, `sphere` (a radius around `pos`, or [x, y, z, radius]), `distance` (drawn while the camera is no farther from the sphere's surface: 900 for interiors), `shadow` (true or false, default false); moving pieces add `moves` (`platform`, `dish-turret`, `dish-bowl`, `centrifuge`, ...) and `pivot` [x, y, z], and are culled by their current sphere |
| `props` | `object`, `zone`, `distance` (120, or 45 for small things), `sphere` (radius at scale 1, default 1), `places`: x, y, z, yaw, scale for each place, flat |
| `lights` | `kind` (`point` or `spot`), `pos`, `range`, `color` [r, g, b] linear, `intensity`, `when` (`always`: screens and signs; `night`: outdoor, faded by the sun's height; `indoor`: day and night, dimmer by day); a spot adds `dir` [x, y, z] and `outer`, `inner`: full cone angles in degrees as Blender's spot size (`inner` defaults to `outer`) |
| `interactables` | `id` (unique), `shape` (`box` or `cylinder`), `pos` (the shape's centre), `size` (full extents: a box's [x, y, z], a cylinder's [diameter, diameter, height]), `yaw`; what it does: `action` (`platform`, `open-editor`, `dish`, `visit`, `sign`, `cart`; anything else shows its text), `title` (the menu's heading, default the id), `text` (a line in the menu), `moves` (`platform`: its box rides the platform), `place` (a place id, for `visit`). An entry **without `shape`** is an amendment: it sets the fields it gives on every interactable loaded before it whose id matches (`cart-*` matches by prefix) |
| `places` | `id` (unique), `title`, `pos` (feet on the floor), `yaw` (the way the kitten faces) |
| `colliders` | `object` (collider-only static object), `zone`, `pos`, `yaw`, `sphere` (holding all its shapes); `moves` and `pivot` as for pieces |

Loading order: `Content/scene.json` (the art export's), then `Content/scene-actions.json` (the hand-written interactable amendments,
parked cart assignments, stock meshes in the McDEANS stand and five OutOfOptions displays in the Science Center), then `ComplexScenes/*.json` of every enabled mod in
the manifest's order, files by name. A later file adds to the lists; an interactable or place id that is already taken refuses the whole
file (`SceneFile.Merge`).

The Catman stations use the same floor poses for the fittings in `m_roverlab.py` and the static objects in
`PreGameComplex_RoverDisplays.xml`. Each original OutOfOptions render mesh and PBR material is referenced by name.
The source sub-part pivots are fixed at rest. The two bench assemblies cull at 18 m and the three on plinths at
24 m. Their shadows are off so offscreen shadow submission cannot keep these detailed models alive at a distance.
The exhibit adds no craft, colliders, lights, interactions or save data.

# Drawing

The [Render Diagnostics guide](render-diagnostics.md) covers the in-game frame meter, static triangle counts, and held-view comparisons.

The `Program.UpdateRenderingResources(int)` transpiler wraps its single per-viewport call to
`Universe.UpdateRenderData(IViewport, int)` in flight and in the editor. It preserves the native call, then hands site instances to the
game's own renderer with `StaticObject.UpdateRenderData(viewport, frameIndex, in matrix)` before `StaticObjectRenderer.UpdateRenderData`
uploads them. The small universe forwarding method can be inlined when another mod patches the caller first. In particular, purr2d2
patches the same frame method for its saber lights. Wrapping the call in the caller allows Harmony to rebuild both mods' patches together
regardless of initialization order. The game has neither culling nor detail levels, so `SiteRenderer` has both:

* `complex/game/Content/scene.json` (written by the art export) lists **pieces** (a static object, its place, a bounding sphere, a zone, a
  draw distance) and **props** (a static object and many places in a compact array).
* Repeated architecture exports one `StaticObject` per shared model and uses its ID in multiple `pieces` entries. Each placement
  has its own rotated bounding sphere and retains piece draw distance and shadow behavior. KSA batches the transforms for a shared
  `StaticObjectModel` in one indirect draw command per viewport and pass when the model has visible instances.
* Per viewport: nothing when the camera is over 60 km away; pieces by sphere against the frustum and by distance; interiors within 900 m;
  props within 120 m of the camera, small ones within 45 m. Prop lists are chunked by 12 m cells; chunk results are kept until the camera moves 2 m or turns.
  No allocation per frame.
* Budget: 1.5 ms of GPU time and 0.3 ms of CPU time at the plaza on the development PC, 900 000 triangles at most in view.

**Measured (build 6067, RTX 5090, 1920x1080, game's default graphics, vsync off; `complex.options` and `bridge.frameTimes`, 600
frames uncapped, two rounds each, block-out scene of 346 pieces).** At the plaza 290 pieces and 91 props are drawn (23 prop cells), from
450 m in the air all 345 and no props. Frame time added by each switch (mean, against off; noise between rounds about 0.1 ms):

| Switch | Plaza | Air |
|---|---|---|
| `draw` (pieces and props) | +0.09 ms | +0.21 ms |
| `shader` (glow and glass) | within noise | within noise |
| `shadows` (afternoon sun) | +0.6 to +0.8 ms | +0.0 to +0.14 ms |
| `lights` (dusk, 47 sent) | +0.04 to +0.05 ms | +0.08 to +0.12 ms |

So 0.8 to 1.0 ms at the plaza with everything on, inside the 1.5 ms budget; shadows are most of it. CPU time of the postfix (cull,
matrices, shadow casters, lights): 0.06 to 0.09 ms per frame, largest single frame 0.5 ms; **0 bytes allocated per frame** in every run.
The static objects are looked up once, at the first frame; one that is not loaded is skipped and counted (`complex.state`
`drawing.missingObjects`, `firstMissing`). `Camera.GetFieldOfView()` gives radians although `SetFieldOfView` takes degrees. Three throws
in the frame switch drawing off (`drawing.problem`). The whole site is drawn wherever Earth is drawn within 60 km, also behind the
editor's own scene (Task 7 decides what the editor shows).

**Asset pass measurements (build 6067, RTX 5090).** `complex-asset-perf` captured the same eleven indoor and outdoor views on the
benchmark commit `efbcd02` and with the revised assets, at 1920×1080 in the `perf` profile with vsync off and time paused at local solar
12:30. Each view used two sets of 180 native GPU timestamps. The table averages the two medians per view, then weights the views equally.

| Vulkan timing | Before | After | Change |
|---|---:|---:|---:|
| Static-object opaque color | 0.3331 ms | 0.3278 ms | −1.6% |
| Cascaded shadows | 0.1802 ms | 0.1766 ms | −2.0% |
| Entire GPU frame | 3.7141 ms | 3.7094 ms | −0.1% |

The full-frame difference was below the roughly 0.012 ms average gap between repeat medians. Astronaut Hall's static opaque pass
went from 0.351 ms to 0.330 ms and Mission Control's from 0.481 ms to 0.467 ms. The registered site shadow-caster model keys fell from
1,180 to 1,150. Both sweeps reported zero missing objects and zero dropped profiler zones and frames. See the [art guide](art.md) for
triangle counts and texture storage, and the [test guide](../game-tests.md#launch-complex-asset-pass) for the benchmark command.

**Switches and fixed cameras (harness).** `complex.options` reads and sets `draw`, `shader`, `shadows`, `lights`, the gains `outdoorGain` and `indoorGain` and resets the drawing's
counters. `complex.camera` holds the main camera at a site position looking at a site point (or at a scene place, at eye height, along its
yaw), with a field of view, until `release`; `complex.sun` runs the clock to a local solar time at the site. The shot list `complex`
uses both, so its views and light follow the layout and not world numbers.

**Glass and glow.** `StaticObject.frag` draws no emission although it receives the texture, and its alpha is the map alone. At startup
`Drawing/StaticShader.cs` reads the shader's text and changes it at two anchors: where lighting starts (`vec3 V = normalize(-inWorldPosition);`)
and the line that writes the colour (`outColor = vec4(lightColor, alpha);`). A prefix on `ShaderReference.CompileVariantWithCustomOptions`
compiles the changed text for `StaticObjectFrag` under the original file's name (so its includes resolve beside it), and
`StaticObjectRenderer.Rebuild` (device idle, at the start of a frame's render data) builds the pipelines again; `complex.options shader`
switches between it and the stock text the same way. An anchor missing or the compile failing: the stock shader stays, one line in the log,
`complex.state` `drawing.shader.problem`, the switch off. *Run in the game:* a check written against the wrong file left the shader stock with
that line, and the site drew on.

* **Glow**, as the part shaders add it (`gammaToLinear(rgb * EMISSIVE_MULTIPLIER)`), for every material with an `<Emissive>` map. The
  **emissive map's alpha says when**: 1 (an RGB map, or opaque alpha) glows always (screens, signs), 0 only after dusk (lamps), faded by
  the sun's height over the fragment's horizon (sine -0.06 to 0.10).
* **Glow decal**: glass (alpha and ThinFilm maps) whose alpha map is 0 and that has an emissive map: only its glow is added to what
  lies behind (alpha 0.004, colour = glow / alpha), so by day it adds nothing. The lamp light pools (`LampPool`) are such discs on the
  paving under every street and plaza lamp, faint (0.42 at the centre, sRGB), and keep the site readable where the real lights have
  stopped at their budget.
* **Glass** is a material with an `<Alpha>` map **and a `<ThinFilm>` map**, which static objects otherwise ignore; the glass names its
  alpha map again (`<ThinFilm Ref="PreGameComplex_Glass_Alpha" />`). Its albedo is scaled by the map before lighting (a pane scatters in
  proportion to its opacity); at the end alpha becomes a Schlick Fresnel curve over the map and the colour is divided by it, so after the
  blend reflections and highlights keep full strength and what lies behind shows through. Without the marker an alpha material is drawn
  as before: the stock pads' gravel edges have alpha maps, and dividing their light by alpha hardened their soft edges (seen in the first
  image diff, 4.7 % of the picture changed).
* The [observation bay](art.md#dome-glazing) uses the same `PreGameComplex_NetGlass` material as all four shells.
  The model keeps both glass faces and places the central panels inside the clear part of the texture. The existing
  glass sectors, alpha and ThinFilm maps, shadow rules and dome wall colliders serve the enlarged panes.
* **Cut-out** is a material with a `<ThinFilm>` map and **no** `<Alpha>` map (glass has both); the ThinFilm map is the mask
  (`<ThinFilm Ref="PreGameComplex_Foliage_Alpha" />` in place of `<Alpha .../>`). Without an alpha map the game puts the piece in the
  Opaque bucket: depth written, drawn in the normal pre-pass, cast by our shadows. Fragments whose mask is under 0.5 are discarded
  in the colour pass, in the pre-pass (`StaticObjectNormalIndirect.frag`, changed at the same anchor, the line that reads the draw's
  material) and in our shadow pass (a second depth pipeline with a fragment stage for cut-out casters, reading the per-draw data and
  the bindless textures; a run's first command comes as a push constant because `gl_DrawID` restarts per indirect call). The mask is
  multiplied by 1 + 0.25 per mip level (`textureQueryLod`), so leaves keep their mass into the distance instead of thinning to
  nothing. Two-sided: the game culls back faces in every static pipeline and changing that would touch every stock pad, so a card
  seen from both sides gets its faces doubled with flipped normals in the export. Shader change off: cut-out pieces are drawn and
  cast whole, as cards (`art.md`: the albedo under the holes carries the leaf colour). Only our materials carry the marker; stock
  statics have no ThinFilm map (a part material with one used on another mod's static object would be cut by its red channel).
  *Run in the game* with the marker put into the deployed copy of the Foliage material only: the grounds tree and palm show single
  leaves and sky between them; with the shader off they are pale cards. The cut-out shadow pipeline builds (no log line); the
  shadows themselves were not seen, the sky stayed overcast in every run.
* **Stock pads unchanged**, measured: LC-39A from 120 m, paused, shader on against off (glow and glass; again with the cut-out on
  2026-12-16): 0 pixels differ at the harness's threshold of 12,
  232 of 2 million by one or more steps (the noise between two identical pictures is of that order).
* *Run in the game* with the glass marker and flat glowing maps put into the deployed copy only (the committed materials are the art
  export's): at noon from the plaza the domes read as clear glass with full-strength sun highlights and brighter grazing edges; from
  reception the sky and frames read through the roof; at night screens glow cyan through the glass and night-only lamps orange, and
  at noon the lamps do not glow. Until the art export adds the marker and paints the maps, glass is drawn by the stock path and nothing
  glows (the placeholder maps are black).

**Shadows.** Static objects cast none in the stock game (they receive). `Drawing/SiteShadows.cs` adapts the depth pass of
KSA-AndoyaSpaceport's `SiteShadows.cs` (MIT, Maximilian Neßlauer; notice kept, `credits.md`): the site's indirect draw commands are noted in
`StaticObjectModel.WriteInstancesToGpu` and drawn again into each cascade in a postfix of `PartModelRenderer.DepthData.AddCommandsCSM` with
a depth-only pipeline (vertex shader compiled from text), when the casters' bounding sphere (from the scene's casting pieces: 328 m) can
shade that cascade. Casters: opaque-bucket models of pieces marked `shadow` and of props whose bounding radius is at least 0.5 m; glass
(blended) and lawns (terrain bucket) cast nothing.

**Offscreen pieces.** KSA submits the same opaque instances for the depth and colour passes, so even a caster fully outside
the camera's view costs vertex work. For each casting piece the camera cull dropped within 500 m, `SiteRenderer` checks whether
its shadow can reach the main view before submitting it. `SiteFrustum.CanCastInto` traces a ray from the piece's current sphere
centre along the incoming sunlight. It expands each camera plane by the sphere radius and a margin for shadow filtering.
It keeps the piece if the ray can be inside all the expanded planes at the same time. A sphere already in view always qualifies.
Prop cells, draw distances, the 500 m reach and the set of models allowed to cast shadows are unchanged.

KSA updates its cascades before `Universe.UpdateRenderData`. The third column of each orthographic view-projection matrix gives
the light direction in Ego, which `SiteShadows.TryShadowRay` turns into site coordinates. The margin covers eight texels of
normal offset, four for filtering and interpolation, the larger of the two penumbra settings, and a metre for rounding.
Secondary or orthographic views and absent or inconsistent cascades retain the full nearby caster list.
`drawing.shadows.shadowOnlyPieces` counts the extra pieces actually submitted.

For each cascade, the renderer bounds the placements submitted for each shared model. It projects those bounds into the cascade's
light space and keeps batches overlapping the cascade's sides and receiver-side depth boundary. The sun-facing side stays open so a
caster beyond the cascade can still project a shadow into it. Rotated and moving pieces use their current bounds. All instances in
a shared indirect command stay together. If the mod's count differs from the game's submitted instance count, the batch keeps its
previous shadow behavior. Both `complex.options` switches default to true. For a matched comparison, leave
`cascadeCulling` on and toggle `rayCulling` to isolate the offscreen check. Switch `cascadeCulling` off to disable both
checks and compare against the site-wide shadow bounds alone.

**Per-cascade benchmark before the offscreen ray test (build 6067, RTX 5090, 1080p).** `complex-shadow-cascades` compared both modes within one run at eleven
fixed views, seven at midday and four with the sun 11° above the horizon. Across the views, the finer culling rejected 72% of
candidate model batches and 60% of candidate instances summed over the cascades. The GPU shadow pass fell from 0.236 to 0.179 ms
on average (24%). The full GPU frame fell from 3.879 to 3.826 ms, and the uncapped wall-clock median averaged 3.927 to 3.873 ms.
Site render submission averaged 0.012 ms more CPU time, and filtering the cascades averaged another 0.026 ms.
The biggest shadow-time savings were 0.131 ms at the crew quarters in late afternoon and 0.095 ms at the engine stands at
midday. All paired screenshots scored at least 0.99999 SSIM. See the [test guide](../game-tests.md#per-cascade-shadow-culling).

Three faults or a pipeline that does not build: shadows off, `drawing.shadows.problem`. *Run in the game* (low profile, clear afternoon,
`complex.options shadows` on and off, paused): the dome frames shade the dome floors and each other, the plaza slab shades its edge, the
cone trees cast; 6 % of the picture changes from the VAB side, nothing between two pictures with shadows on. Seen meanwhile: with our
shadows off the rover's shadow on the plaza disappeared too, so a static object seems to receive a part's shadow only when the cascade
also holds static casters near it; with ours on it is there.

**Lights.** `Drawing/SiteLights.cs`: spot and point lights from `scene.json`'s table (325: street, plaza, entrance, rib, VAB, rail and pad
lamps of `grounds_lights.py` and `m_pad.py`, room lights of every module), handed to `Program.LightSystem.CreateLightInstance` per viewport and
frame from the renderer's postfix (as `LightModule.UpdateRenderData` does for a part; the game keeps at most 256 per viewport in its forward
list, `ClusteredLightSystem.MaxLights` 1024 a frame clustered for everything, and each cluster walks only its own lights). The **160** most
important at the camera are sent (intensity x range² over distance², as the game ranks its forward lights; a min-heap, no allocation), a
light selected in the previous frame counting 1.3 times (hysteresis). A light that loses its slot fades over 0.6 s using its
last submitted intensity factor, with up to 32 fading lights alongside the selected set. Distant floods rank lower as
the camera moves into a building so local fixtures keep their light slots. Each main, site and other secondary viewport has independent
light selection and fade history. The three enabled night fixtures at Parkes reserve places in the same light budget while in draw range.
**By day** one sun height check skips the whole night list. Each outdoor lamp has its own
switch-on height (2 to 6 degrees, fixed per lamp from its place, like photocells) and comes up over the next 3 degrees. `indoor` lights
by day: only those of the building the camera is in or within 12 m of (the VAB and the domes from `layout.json`; room lights outside any
bubble within 25 m), at 60 %; at dusk and night all compete, those of other buildings at 0.3 of their weight. Daylight reach inside a room
is not modelled. `always` lights always; all fade out between 1.5 and 2.5 km. Live gains `outdoorGain` and `indoorGain` in
`complex.options`, **0.6 and 0.8** by default (chosen by looking at 0.3 to 2.4 on the plaza and the reception steps, shot list
`complex-night`; indoors raised from 0.6 in the art pass, rooms and dusk read too dark). Angles: the table's full cone in degrees, the game's half angle in radians. `complex.state` `drawing.lights` gives count,
sent, ranked, night factor, sun height and the camera's building. *Run in the game* (6067, 1920x1080, vsync off, `complex-night`): noon on
the road to the pad 0 sent and 0 ranked, frame time with lights on and off the same within noise (7.96 against 8.21 ms); noon in reception
26 sent (+0.05 ms, noise); dusk (sun 1.9 degrees up) 104 from the plaza with lamps coming on one by one; night 160 sent everywhere, plaza
6.87 ms on against 6.79 off (+0.07 ms), CPU of the whole postfix 0.16 to 0.19 ms a frame, 0 bytes per frame. From 400 m the roads read
as a chain of warm pools, the pad and the VAB floodlit, from 1.5 km the site's outline; the fields stay dark. Pictures with lights on and
off need some 300 frames after a switch: the game's exposure follows the light.

**Editor.** The game edits at a point ten solar radii from the sun inside a box mesh (`VehicleEditor.Build`, `_enclosureMesh`, six spot lights). Ours:

* The VAB's deck sits 28 m below the stock assembly origin in the editor (craft +X up, +Z along the rail). The room
  stays in the same place as parts are attached or removed. The orbit camera is kept inside the hall. Existing craft
  use the game's in-flight editor frame.
* The box and its lights are left out; site statics, lights, shadows and sun light the craft instead, with a soft fill so that it is never dark at night.
* Beyond the glass the editor draws no planet. Order of preference: let the game's own sky and terrain passes run in the editor frame; else a picture of the surroundings taken from the game's own renderer
  at run time when the editor opens, on a dome around the site; else a plain sky gradient by time of day with the site's lawn.
* Switch off, or no site: the game's room, untouched.

**Horizontal building.** A segmented control drawn after the editor's toolbar; when a part is taken from the parts list in horizontal mode, its start rotation is turned by 90 degrees (its +X along craft +Z).
Not for rover parts (editor tag `Rovers`, or an id listed in any `RoverParts/*.json`: they are modelled with +Z forward and +X up), nor when a connector or face snap sets the rotation. Remembered for the session, off at start.

# Proving grounds

As built (Task 8c): a second decal in `assets/PreGameComplexSite.xml`, `PreGameComplex_ProvingGrounds`: order 10000 (after the flat
one), additive, amplitude 20 m, radius 140 m, at the proving grounds' centre, with our height map (`Textures/Complex_ProvingHeight.png`,
category `TerrainHeight`, made by `art/complex/proving_terrain.py`). The PNG is 16-bit grey and **needs its `.toml` manifest**
(`format = 70`, R16UNorm, staged by `OutOfOptions.LaunchComplex.csproj`): without it the game loads it as RGBA16, which its CPU height sampling cannot read,
and the game crashes at the first height asked for there. No sandy biome: a decal has no biome of its own (a colour mask was not tried).
The script's height function is the one truth: it also writes `proving_heights.json` for placing boulders and posts. Checked with
`complex.heights` (game height above the flat ground, `SiteFrame.TerrainHeight` less the origin height and the flat ground's z).
The `complex-proving` scenario samples every track, all ten rock strips with clear approaches, the impact crater floor,
rim and entry, and the stunt lanes. Short vertical rays through the strips hit their hulls, while rays stopping above
the running surface in the approaches encounter open air. The ramps' visible tops and solid wedge heights agree.
The embedded boulders reuse the same model and collision hull as the other boulders. `proving_rocks.py` sinks each
obstacle to a specified height above the local terrain and keeps the adjoining courses clear.
The 140 strip placements load from `proving_bands.json` after the original garden and gravel. Every boulder uses one
convex hull and shares the existing prop distance bands. Small and broad embedded training surfaces have terrain-
matched cap heights, and eight larger or taller obstacles are planted beneath the ground surface. Their visible
envelopes maintain at least a 2.12 m gap. Each stunt lane has a box below its 22 m run-up, one
small entrance wedge and twelve convex wedges matching the ramp's continuous profile. The perimeter fence is grouped into four consecutive spans at
most, terminating each group at the gate or stunt opening. The eastern skills flood mesh, base collider and spot emitter
share the relocated position.
Each 24 m stunt opening has a 9 m side passage alongside the 6 m ramp on both sides. The four passages use the local
terrain with no scenery shapes. Native rover steering can exit one of those passages, turn outside and enter the runway.
The rovers read heights through `GetTerrainHeightFromDirCcf` on a 0.5 m grid, so waves are at least 3 m long and every sharp edge is a box or hull; at most 24 obstacles near one rover. Compare with `rover.probe` once both branches meet.
If the terrain's own mesh is too coarse for the 0.3 m whoops, those become static hulls.

# Collision

Own statics, one set per `ConstraintSim` (`Physics/SitePhysicsPatches.cs`), the way unscience's Sphinx adds its own
(`mods/unscience/sphinx.lib/SphinxPhysicsPatches.cs`), and beside it in either load order. The game's own landmark collider is not used:
it gives each body only the nearest pad's within 300 m.

* Shapes: the `Colliders` of collider-only static objects (33 in `scene.json`, about 3,400 convex hulls), which the game builds into one
  `BigCompound` each at load. Boxes, cylinders and convex hulls, never triangle meshes (rover wheels drive on them). Stairs are ramps.
  The pad ramp uses one convex hull from its foot through the flat landing. Matching cutouts in the adjacent deck and banks
  prevent duplicate contact solids under the cart, and the hull's driving surface matches the exported mesh.
  Dome walls are tilted boxes, inside and outside. `SiteColliders` publishes the set (pose of each object in Ccf, bounding sphere) from the
  main thread, rebuilt only when the site's body or the platform's place changes.
* Sync: a prefix on `ConstraintSim.DetectCollisions` and on `Simulate`, the two contact passes of a step. Only in a Ccf bubble of the
  site's body. An object joins a simulation when a body of it is within 150 m of its bounding sphere, leaves beyond 250 m, and is re-posed
  when the bubble's origin moves. Runs on the bubble's worker, allocates nothing after a simulation's first pass, never throws (counted).
  `TryResetForPool` and `Dispose` get a prefix that takes ours out first.
* Ground: each of our statics is also listed in the bubble's ground clutter (`BubbleClutterStatics._statics`, by IL against the private
  field) with an infinite mass. The stock contact filter admits clutter, `IsGroundSurfaceFor` calls it ground for every body, and no hit
  ever reaches the energy that displaces clutter. So kittens stand, walk, get traction and rest; craft land, come to rest and go on rails
  `Landed`, all by the game's own code. Side effects: part loads are not recorded against clutter (a crash into a building does not load
  parts as terrain does), and parachute cloth sees the buildings as clutter shapes.
* Not postfixes on `NarrowPhaseCallbacks.AllowContactGeneration` and `ConstraintSim.IsGroundSurfaceFor`, as first built: both are small and
  AggressiveInlining, and once the JIT recompiles the narrow phase at full optimisation it copies them in and the postfixes stop running.
  Measured: a kitten stood on the Mission Control floor for about four seconds, then fell through it, and the postfix counters stopped at
  that moment. Sphinx's transpiler on `AllowContactGeneration` is exposed to the same (not measured here).
* Measured (2026-12-16, a kitten walking): the contact passes take 0.06 ms per frame in the atrium with our 18 statics in the simulation
  against 0.05 ms without, 0.044 against 0.038 on the plaza, 0.03 against 0.05 at the pad; the sync 0.001 ms. Rockets stand on the LC-1
  deck and on the platform in the VAB at the same height; a kitten stays on Mission Control's floor and the VAB gallery through save,
  load and 1000x warp (it goes on rails `Landed`). With the platform in the VAB a rocket launched at LC-1 falls into the open bay, and with
  it at the pad one launched at the VAB drops 7.4 m to the floor; since Task 8 a launch at either landmark first puts the platform there (Launch and editor).
* `complex.ray` casts a ray down through the simulations and names every hit (ours, the game's ground, a body); `complex.physics` gives
  the counts and, with `measure`, the time of the contact passes.

**Kittens on vehicles** (`Physics/KittensOnVehicles.cs`, own switch, default on). Why a kitten on a craft counts as falling in the stock
game: a kitten is on the ground only when its body is in `ConstraintSim.BodyHasFreshTerrainContact`, which only `DetectTerrainContact`
fills, and only for a contact with a static that `IsGroundSurfaceFor` calls ground (terrain, the pad collider, ground clutter, terrain
blocks). A contact between two bodies goes through `HandleManifoldForVehiclePair` instead, which records part loads and docking and
nothing else: no terrain contact, no ground normal, no impulse budget for the leg servo. `KittenLocomotion` keeps such a kitten Grounded
only for its coyote time, then lets it fall or tumble; the pair's friction is the stock 0.95, not the kitten's traction. The fix is a
postfix on `ConstraintSim.Simulate`: after the step's solve and before the bubble builds the kittens' locomotion facts, for each kitten and
each vehicle that has terrain contact and moves slower than 0.1 m/s, it finds their contact constraint in the pair cache and, when its
normal pushes the kitten within 60 degrees of up, does what `DetectTerrainContact` does: marks the body, keeps the constraint's impulse as
the servo budget, adds the normal. Friction stays the stock pair friction.

# Platform

`PlatformRun` (core) is a state machine over rail distance: `AtVab`, `Rolling(target)`, `AtPad`, `Stopped`. Trapezoidal speed, exact stops; steps of any length
give the same end, so it works under time compression.

* **Pose**: the chord between the two bogie groups on the path.
* **Locomotive tribute**: the exterior service door of locomotive 02 has a unique UV island in the existing
  `PreGameComplex_Railway_Locomotives` piece, whose `moves = platform` transform carries it to LC-1 along this chord.
  The adjacent paint and other locomotive retain their original UVs. The existing collision geometry is shared.
* **Standing**: an ordinary static under the craft. Nothing holds the craft; the game puts it on rails as `Landed`.
* **Moving**: a prefix on `Vehicle.PrepareWorker` writes the state of the craft standing on it each frame with
  `PhysicsStates.UpdateFromSurface(..., Situation.Landed)` at the pose at the end of that step, after RhensSpaceLaunchCatapult's sled (MIT). Other
  bodies on the deck (kittens, carts) are shifted by the deck's step instead, so kittens can walk about on it. The static is re-posed in the same frame.
* **Drawn** under the craft as drawn, not by its own clock.
* The craft on the platform: the vehicle whose lowest point is within 1 m of the deck and centre within the deck's outline, heaviest first;
  its connected debris does not count. Positive thrust releases the craft while the platform continues its existing trip.

**As built (Task 7, `Platform/PlatformCarrier.cs`, 2026-12-16).** One prefix on `Vehicle.PrepareWorker` (virtual and large, so never
inlined; the call made for each vehicle on the main thread before its worker copy is taken, when no physics worker runs):

* The first call of a simulation step advances `PlatformRun` by `SimStep.DeltaTime` (any length), checks engines and the rail ahead, and
  moves the platform's colliders in place (`SiteColliders.MovePlatform`: the set stays published, only the platform's poses are rewritten
  and a stamp bumped; each simulation's contact pass re-poses those statics, no allocation). The physical deck, colliders and riders
  use the same rail distance at the end of the step.
* The craft is chosen when a roll is asked for: not a kitten, centre within the deck's outline, centre of mass no higher over the deck
  than its bounding radius plus 1 m (the stand-in for "lowest point within 1 m"), the heaviest. Its centre of mass in the platform's axes and
  its attitude are taken at the first step of the roll; every step after, `UpdateFromSurface(..., Situation.Landed)` puts it there for the
  platform's pose at the end of the step, turned by the platform's change of heading. So it cannot drift: measured 0.0000 m and 0.000
  degrees off its place at the pad after 341 m at 1x and 1000x (`complex-rollout`).
* Everything else over the deck (outline plus 0.4 m, from 1.5 m under it to 130 m over it) is carried by the deck's step: its position (and,
  on rails, its attitude) is moved with `MovingPose.Carry`. A kitten walks about the rolling deck by its own legs (feet at 8.00 throughout).
* Refused, with one line for the player: a craft wider or taller than the VAB's door
  allows (`vab.craftMaxWidth`, `craftMaxHeight`, judged from its bounding box), a vehicle under deck height in the outline swept between
  here and the target. Rolling, the rail is watched every step for the braking distance plus 3 m: a vehicle there stops it (measured:
  stopped with its edge 8 m short of a kitten put 50 m from the pad). Positive thrust (`Vehicle.ComputeLiveThrust` above 0) hands the craft to stock physics while the crawler continues. The released craft is excluded from the deck rider transfer, including while coasting. A stopped crawler already lets stock physics handle the craft.
  Either can lift off before LC-1. The mod does not block ignition inside the building, where the craft can hit the structure.
* The craft lost (destroyed, recovered) while it rolls: it rolls on empty. A craft more than its radius plus 5 m over the deck has lifted off.
  Each raises the contract's events.
* A launch or `complex.platform {at}` that puts the platform somewhere at once is a jump: nothing rides it.
* The render step can display the carried craft behind its physical pose. At high time compression on a curved track the
  former rail-distance projection yielded a 0.243 m rendered error and 1.662 m on the final moving frame, even with zero
  physical `craftOffset`. `PlatformCarrier.DrawnPose` reconstructs the deck pose from the exact viewport-visible
  craft centre (`Camera.GetPositionEgo(craft)` in the site frame) and heading from `Vehicle.Body2Cce`, with the captured
  deck-relative centre and heading. It keeps this held pose through the final prepared moving step.
* The per-viewport universe render call wrapper applies the same `PlatformPose` to the moving meshes,
  light positions and culling bounds. Site menu picking uses the main viewport pose. The rail distance remains a diagnostic
  readout while the physics step and platform colliders continue to use the end-of-step pose. The game-free `MovingPose`
  transform handles both ordinary rail positions and the displayed rigid pose.

# Launch and editor

As built (Task 8, `Launch/LaunchLocations.cs`, `Launch/EditorVisit.cs`):

* `Vehicle.GetInitialKinematicStateForLocation` (called by the launch menu, the editor's launch and the harness's `vehicle.spawn`),
  prefix: **Meow Space Center VAB** targets the platform at its actual rail distance, whether it is still in Simon’s Shed, between the
  stops or at LC-1. A rolling platform stops at that distance before creation. The distinct **Meow Space Center LC-1** location brings
  the empty platform to the pad. Both use the exact bogie chord centre and heading from `RailPath.PlatformPrecise`, the site plane at
  `layout.deckZ`, and the native spawn box including the OutOfOptions wheel envelope. The box's minimum assembly X sits on the deck, its
  mass centre stands on the deck's centreline, and body +Y and +Z point along the deck and to its left. The initial orbit, attitude and
  rates use the body's rotation and angular velocity at the native launch epoch. `Vehicle.TeleportToLocation` uses the same helper but
  retains its own position and never changes the platform.
* After KSA's crew, supplies and unsaved-design questions, the editor's `FinalizeExit(true)` and the launch menu's `LaunchVehicle`
  defer the actual launch to the safe `InputEvents.ApplyInputEvents` boundary. They check the selected body, current deck and incoming
  spawn bounds. One resting craft can be recovered with the native **PLATFORM OCCUPIED** question. Cancellation leaves the existing
  craft and platform alone. After approval the request is checked again and the native `VehicleDestroyData.Apply` recovery is applied
  at the safe input boundary, before a final clearance check and creation. An occupied destination, a kitten within the new craft's space, another vehicle in the way or a
  craft whose mass-centred spawn box exceeds the deck blocks the attempt. The VAB height limit applies while the deck overlaps the Shed.
  Tall craft that fit the deck can launch directly at LC-1 or farther along the rail. The native editor creates immediately after that input pass, with a final
  clearance check at Dispose. The native saved-vehicle menu queues creation, so `CreateVehicleData.Apply` checks the platform again,
  updates the spawn state at `Universe.GetElapsedTime()` and stops the deck only when the queued vehicle can be created. The queued
  marker was made before the intervening simulation step, so its epoch can lag the body and deck when time runs. A refused queued preview releases its crew
  reservations and its part tree. Direct scripted spawns must clear occupants explicitly. These checks do no per-frame work when no
  launch is pending.
* From a kitten (window or design station) or the HUD build chooser: `VehicleEditor.StartingLocation` set to the selected complex landmark for the constructor only,
  `Program.Editor = new VehicleEditor(controlled, newVehicle: true)`, `ControlledVehicle = null`, `EditorFlag = true`, as the game's menu does.
  A postfix on `VehicleEditor.Dispose` handles only the exact session we opened. A real launch (`LaunchNewVehicle` with a live `ExistingVehicle`)
  is remembered even when no local EVA kitten opened the editor. If a local opener still lives, both cameras and control return to that kitten.
  Canceling an editor preserves a previous last launched craft; changing world/roster or deleting the craft invalidates it. The HUD control button
  rechecks the remembered craft's identity at the input join. The native editor's launch checks and its own subsequent launch site selection remain in charge.
* KSA lists all three locations under Earth. The proving grounds use the game's terrain spawn with 0.2 m clearance.
  `LaunchCheck.Run` checks the craft's footprint for nearby vehicles and kittens before launch confirmation and again at
  launch. Move any obstruction clear before retrying. The crawler and its payload stay in place.
* **Editing an existing craft on the platform** (`Platform/PlatformEdits.cs`). The editor's Build prefix remembers the
  oriented spawn bounds for an eligible parked craft at the pad or VAB. After Dispose updates its configuration, the
  first carrier prepare checks the newly extended underside against deck height and lifts it to 2 cm clear if needed.
  The correction preserves the vehicle's horizontal position and orientation. It also covers the game's debug-menu entry.
* **The VAB round the editor** (Task 8b, `Editor/VabRoom.cs`): for a new craft's editor opened from our window or design station, for our
  locations, and (option *VAB at every site*, on by default) for every other location too. `VehicleEditor.Build` postfix: the editing
  space (which the game puts 10 solar radii from the sun, where its glare covers the whole picture) is moved to 130 radii with the sun
  under the hall's floor. `SiteRenderer` then draws the site in a virtual frame with the deck fixed at assembly X = −28 m.
  Assembly +X is up, +Y east and +Z north. The platform sits at the VAB and the site's lights and shadows come with it.
  `StaticObjectRenderer.WriteCommandsColor` returns at once for a camera without a nearby celestial, while its depth pass still draws:
  black shapes. Our prefix gives the camera a body without air for that call and a finalizer takes it away. The game draws no sun while
  the editor is open (`SHOW_SUN` 0), so our shader variant knows the hall by `SHOW_SUN` 0 and `ATMOS_LIGHTING` 0: lamps glow as at night
  and a steady soft fill light is added, the same at every hour; the site's own lights see the sun under the floor and shine as at night.
  `VehicleEditor.UpdateRenderData` prefix: draws the held part's ghost (`UpdateGhostRenderData`, private) and the craft's six lamps as
  the game does (half as strong), and skips its box (`BoxInterior`). `OnFrame` postfix: keeps the orbit camera inside the hall
  (`OrbitView.DistancePower` and `CameraOffset`, metres here). Part picking is the game's own; our building has no colliders in the
  editor and is never picked. Off (option *VAB in the editor*, a failed patch, three failed frames, no airless body in the system, or a
  site that does not load), the game's room comes back at once. There is no ground outside the doors (it is night there).
  A craft larger than the hall (`Layout.Vab`: `TopZ` high, twice `BulgeRadius` wide), such as HOME2's drum, stands in the game's own room too (`Fits`).
* **Vertical / Horizontal** (`Editor/BuildDirection.cs`): a chip on the second row of the editor's own camera toolbar (`##CameraToolbar`,
  begun again after the game's, beside CENTER OF MASS). Horizontal: `SpawnPart` postfix turns the first part's tree (`PartTree.SetRootPose`)
  and each new held part (`GrabbedUserRotation`) to lie along north, except rover parts (editor tag `Rovers` or `RoverParts/*.json`), which
  are already built lying down; snapping and symmetry are the game's own (a tank snapped to a lying tank's end may take the
  connector's own turn). The choice is kept for the session and in the save (`options.buildHorizontal`), not per design: the editor
  gives every new craft the same id (`NewRocket_1`). A launch takes the craft as built, so a horizontal craft stands on its side, wheels down.

# Player HUD and cameras

`ComplexHud` draws the floating launcher and the scaled map during the same StarMap GUI hook as Site Controls.
Map coordinates use `SiteLayout` and `RailPath`, and spawn choices come from the merged `SceneFile.Places`, sorted by display title when the list changes. Site camera choices are alphabetized using their stable camera indices.
`ComplexHudPreferences` stores a versioned local preference file at the game's Documents folder, `ooo-launch-complex/complex-hud.json`.
The launcher and panel offsets are fractions of the available viewport work area around each window. Their temporary pixel
positions remain during a drag or resize; on release the new fractions and map scale are written, so resizing a display or
changing font scale still clamps them into the available area. A right click on the resize grip resets scale; Reset layout
clears both positions, returns scale to one and restores the right-hand Quick Vessel Switch column. The launcher starts visible with the map folded, 10 pixels from the right edge and 50 pixels down. The Mods menu toggles the map itself. The bottom Settings popup resets positions and sizes or changes the separately persisted floating-button visibility. Unsupported newer preference
files are left intact. The guide's first-use acknowledgment is saved in the same file, and the guide reads current game
bindings for walking, sprinting, boarding and vessel switching.
The `FLAME TRENCH SMOKE` button controls the default-enabled, local `trenchSmokeEnabled` preference. Existing files without the field use the enabled default. Switching it off clears the spaceport's transient plume-trail segments immediately; HUD layout resets preserve the preference. The harness can toggle the same setting through `complex.options` or query its state using `complex.trenchSmoke`.
The map’s filter counts and controlled vehicle indicator have a separate header band above the geographic view.
Controls and their text scale up to 120% of standard size, and filter buttons stop growing at standard size.
Further resizing grows the map using the remaining work area, with Simon’s Shed labelled clear of the rail lines.
The side-panel button in the map header, beside minimize, remembers the switch column's visibility in the same preference file (schema 1 files without this field default to shown). Its width is omitted when hidden. The map and controls use the same scale budget in either mode, and the resize grip follows the visible window dimensions. Toggling keeps the map's top-left position, clamps to the work area and keeps the launcher clear where there is room. The new normalized panel position is saved with visibility. Only the column's picker is closed when it disappears. Map pins and shortcut state remain available even when the column is hidden.
The panel looks up the current EVA vessels, occupied roster seats, live rover IDs and conventional craft each time it draws.
It uses the site frame to locate them and resolves the vessel again when the player clicks a marker. Hull position
represents a seated kitten. `IRoverService` identifies rovers across the system boundary, including carts. Conventional
craft excludes EVA bodies, registered rovers and known scene carts. Debris is excluded from every map marker and count. `HudNavigation` restricts the conventional craft
to the site terrain decal's radius and a vertical band from −10 m to 250 m (or the Shed height plus 100 m if taller).
Four marker filters toggle display only and preserve the underlying counts. Cart hover reads the live seat assignments,
battery charge and closest marked bay; the cart's ground speed distinguishes parked and moving. An empty cart's tooltip
explains that a nearby EVA kitten can board using the current native Board binding. The recharge hint appears only for
an unattended stationary cart in its assigned bay with working cart charging.
A click queues its action for the input-stage join before the physics workers run.

The map samples each `RailPath` once in site metres. It projects those points, the live platform and the markers
again on every draw, using that window's font and size. Overlapping markers still take the nearest free spot
on the first usable ring, with ties decided from top to bottom and left to right. The camera button checks
which windows still own a viewport. The open picker rechecks capacity when a click claims or releases a slot.

Site Controls prepares Visit button IDs when the list of places changes. It resolves cart vehicle IDs and bay
coordinates when the cart list or parking layout changes. Cart counts and distances still use the current
world's vehicles each frame, including carts renamed by KSA. Dynamic hints use ImGui's frame-local UTF-8
buffer. Keep the font pointer and formatted `ImString` values inside the draw call.

The platform commands go through the existing rail service. The occupant readout uses the carried craft during rollout,
otherwise the live deck search; taking control revalidates the occupant at the input join. The Shed advisory uses the
current rail distance and a conservative deck clearance radius, independent of its target. The build chooser records its
site, design source and optional rover setup request in a game-free `BuildChoice`, then opens the native editor at the input join.
The `IRoverDesignService` contract supplies the ready-made list and optional setup window. Selecting a native saved design
opens KSA's `VehicleSaves` window. Selecting a blank craft leaves the editor empty, and a ready-made design loads into its
focused tree using the existing editor history. Spawn chooses a named free
roster entry and rechecks eligibility before creating an EVA body. Teleport captures the controlled EVA's name on the
complex's celestial body, rechecks it at execution, and moves that body to the chosen floor position. Both use the same grouped destination
picker from `SceneFile.Places`, refuse occupied EVA destinations, and focus the moved or created body. The existing
Site Controls Visit action retains its visitor selection and creation behavior. Its preview uses the same selection as
the action, and the Visit button and right-click menu queue at the input join. Both report their latest result in the
shared Site Controls footer. Extensions with unfamiliar place IDs appear in Other locations.
The HUD's **Dish** button opens the scene's existing Parkes interactable menu. The shortcut and the right-click
menu share the same angle, tracking and light controls even when the player's camera is far from the site.

Preset cameras use the game's shared secondary viewport registry. Each owned camera gets its pose in the Earth
site frame, with its own console window, target and resize state. Cycling changes the preset in the same slot.
Closing a window releases its slot so rover inspection cameras and other viewport users can claim it. The site
views keep their own light-selection histories and leave the main view and control with the player. Folding the
map leaves camera windows open. Entering the editor, hiding the game interface or changing the loaded site closes them.

The site camera picker always reports free camera slots, with reserved space for its status text and layout actions.
Drag inside an extra site camera image to change its yaw and pitch, independently of the main view and other cameras. Cycling the camera resets its vantage to the selected preset.

Site and rover camera windows use OutOfOptions' shared `CameraLayout` coordinator to avoid overlapping one
another on opening. It considers each camera's measured size and the viewport work area. **Arrange cameras** moves all
open ooo-launch-complex camera windows using their current sizes where they fit, and **Reset camera layout** restores their
normal opening sizes and positions. Both actions preserve the selected shots and their leases. Manual changes persist
until the player uses one of the layout actions.

# Pointing and menus

Right click without a drag (6 pixels), not over a window and not on something the game picks (`CursorTarget.Current` other than a
celestial): `Camera.ScreenToEgoRay` from the pointer, into the site frame, against scene.json's `interactables` (`SiteRay.Nearest`;
the platform's box rides the platform), within 400 m. Then the same ray through the physics (`SitePhysicsPatches.NearestOurs`, our
static colliders in every simulation of the site's body): one of ours closer than the shape (less 5 cm) hides it (`complex.where`
`lastPick` "hidden by a wall", `blockedAt`). Only where a simulation runs (near a craft or kitten); elsewhere nothing hides. A hit opens a
small console-style menu at the pointer (`Ui/SiteMenus.cs`) by the interactable's `action`: `platform` rolls it, `open-editor` opens the
editor, `dish` has its sliders, `visit` has a Go button to its `place`, `sign` and the rest show their `text`. A kitten within 3 m of one
sees a one-line hint at the bottom of the screen; F opens the same menu (the game's `Board` binding near seats is for Task 11).

**Visiting** (`Launch/KittenVisits.cs`): the window's Visit list puts one kitten at each place of `scene.json`, upright, facing the place's
yaw, controlled and followed by the camera. The kitten is the controlled EVA kitten at the site, else the last visitor, else any EVA kitten
at the site; only when there is none does a free roster kitten (not aboard, not out elsewhere, not lost, retired or sick) come out, made as
the game's EVA door makes one. A later visit moves it (`Vehicle.Teleport`), never makes a second; a kitten flying elsewhere is never taken.
No free kitten: one line saying so.

**Kitten HUD** (`Ui/KittenHud.cs`, `KittenHud.Actions.cs`) is independent of the expanded map. It appears while the player
controls a free EVA kitten within the flattened complex's bounds, outside the editor and map camera with the game interface visible.
It finds the nearest `scene.json` place in three dimensions, using the same site coordinates as the map. The (i) button folds the
live input guide, which uses `Input.GetAssignmentString` and the kitten's current control mode. The transparent panel is anchored
in the lower right of the viewport, clear of the centred native prompts, navball and rover controls.
Folding the guide keeps its top-left corner in place. Its default anchor moves clear of the expanded complex map when space permits.
Drag the kitten's name to position the HUD and use its lower-right grip to scale the panel, text and controls together.
Placement and scale persist with the spaceport HUD preferences. SETTINGS includes KITTEN INFO HUD, which controls visibility
independently of the map, and RESET COMPLEX HUD restores both panels' default positions and scales.
Its extra full boarding-target search is limited to once per 100 ms while the displayed door and seat remain eligible.
Boarding remains one metre from the door, as determined by KSA's `FindBoardTarget`,
`CheckBoarding` and `Vehicle.ControlsLockout`. The button names the exact reachable vessel and seat. The native world prompt and
keyboard action remain available. In an occupied vessel at the complex, Exit names the sole occupant or, in a multi-crew vessel,
the most recently controlled EVA kitten if still seated there. It checks the roster, exact seat and `Vehicle.CheckEva`.

Like the launch complex map, UI clicks wait for the `InputEvents.ApplyInputEvents` safe input join. At that point the HUD
revalidates the same controlled actor, current world and roster, nearest eligible door, seat and occupant by object identity.
The native `KittenBoardData` event runs there. For exit, `EVADoor.PerformEvaForSeat` selects the native door and appends one
`EvaSpawnData` request. The HUD applies that exact request immediately on the main camera, preserving any unrelated queued requests.
The explicit names and identity checks prevent a pending click from boarding a replacement craft or ejecting a different occupant.

The launch complex HUD settings button opens the `OWW` Site Controls console with Visit, Platform, Golf carts and Dish.
The latest action result and error state remain in the footer, and the cart return result also remains in its section.
The normally folded Advanced settings area holds the whole-site, solid-surface, kittens-on-craft and editor-room options.
It explains the effects of disabling the site or collision and offers a Render Diagnostics shortcut and the Mods menu location
of the Physics Tuning tab in Out of Alignment Rovers. Failures remain reported outside the fold. The Dish section shares the Altitude and Azimuth sliders,
Stow, Track and Lights controls with the right-click menu.

# Dish

Meshes of *The Dish* are copied into this mod (our own work; mods stay independent), tower, turret, and tipping part as pieces with
`moves` `dish-turret` and `dish-bowl`; `DishControl` turns them about their pivots from `DishMotion` (core): azimuth the short way round,
zenith 0 to 60, eased speed. At rest it points at the zenith with the turret facing north; the turret turns by -azimuth about up, the bowl
first tips north by the zenith angle (about east), then turns with the turret. Stepped with the simulation (from the platform's step), so
a jump of time compression ends where the dish would be and it stays there. Stow points straight up. Track aims at the controlled
vehicle from the bowl's pivot, clamping altitude to the dish's 30–90° travel. Colliders only for the tower.
The static yard fence has separate collision boxes along each straight rail span. Its west opening is derived from the paver footprint and the other three openings are 5.2 m wide.
The menu converts zenith to altitude above the horizon and reads the actual current angles, the named target and its true requested angles,
and the feasible aim. A target below the horizon or below the lowest possible altitude is explicitly reported and cannot be acquired.
A target on a different celestial body or an unavailable direction reports Waiting and leaves the last commanded aim in place.
A reachable target is Acquired when the current boresight lies within 0.5° of its actual line of sight, otherwise Slewing.
`DishSight` derives these angles and boresight errors in the game-free core, including directly overhead. The readout updates even
when simulation time is paused, while movement itself stays on the existing simulation step.
The `dish` switch group covers the point and spot lights at the observatory. The switch also hides the window and lamp glow
and is saved per world. The enabled fixtures come on at dusk. All static complex lights are independent of vehicle electricity,
battery state and control authority. The aviation beacon rotates with the bowl about the same elevation pivot as the focus cabin.

# Carts

Carts are **real landed vehicles from the start**. `PreGameCarts.xml` holds the ordinary parts with rover data
([parts](../../../ooo-rovers/docs/rovers/parts.md)). Each of the three bodies has one centered IVA seat accessible through an EVA door on either
side, Habitat and Control so a kitten drives it, a 40 MJ battery and the rover core. The front corners steer, and both axles
use the rover's spring and damper animation. The four 2.8 kW rated hub motors and 0.30 m tires in each cart template have per-motor no-load speed settings of 39.215686 rad/s, giving a commanded cruise limit of 10 m/s through the normal rover motor overdrive system.
The three body liveries and their axle subparts have MeshViews that reuse the existing render meshes. The native editor can face-snap lights and other mountable parts directly onto their surfaces. The body collision boxes remain unchanged.
Each body includes four chassis suspension sockets. The ready craft uses reciprocal stack connections to the `ChassisMount` plug on each corner. Either a steering front corner or a fixed rear corner can be connected to any socket, followed by the original hub motor and wheel. The legacy surface-mount and hub connector indices remain valid for existing saves.
The three occupied plaza bays use the original paver slab for support, avoiding a second hidden asphalt slab 5 mm underneath it.
An empty cart respects KSA's control lockout unless the game's own debug control override is enabled.
The battery mass sits low under the footwell, and the increased suspension damping limits roll. `tools/make-cart-craft.py`
writes the three ready craft. The existing body IDs
and craft paths `GolfCartBlue` and `GolfCart` now carry Hunter and Polaris respectively. `GolfCartPink` carries Banjo.
Each body is 300 kg and its seat is at assembly (1.08, 0, −0.42). The front and rear corners are 4 kg each,
with 0.12 m bump and 0.13 m rebound travel; each wheel is 9 kg and 0.19 m wide, and each hub motor is 8 kg.
The models and joint pivots are in [cart parts](../../art/complex/cart_parts.md).

The scene's `carts` list (`scene-actions.json`, merged like every scene list) names each cart: `id`, `craft`, a `bay`
(`row-index` of `layout.json`'s parking rows) or `pos`, `yaw`, `colour` and `replaces` (prop objects within 1 m of its
place that stop being drawn once it stands there). The parked props use those same craft assignments and bay headings.
The default fleet occupies the first three plaza bays from the parking sign with Hunter, then Polaris, then Banjo. The
remaining twenty-three bays keep their positions and charging posts. Loading a world with the old factory liveries updates
the saved body templates for the affected fleet carts before KSA reconstructs them. Cart locations, occupants and the rest
of their saved part data stay with the same vehicles. Extra carts already in older worlds remain ordinary saved rovers.
The site creates and returns only the three carts in its current default fleet.
`Carts/CartFleet.cs`, at the input stage (`SiteCamera`'s postfix on
`InputEvents.ApplyInputEvents`):

* the first time the controlled vehicle is on the site's body within 3 km, makes the carts one per frame
  (`UncompressedVehicleSave.FromDirectory`, `Load`, `Vehicle.CreateVehicle` landed in the bay, vehicle id
  `Golf Cart <id>`), never under time compression, and remembers them in the save (`carts.placed`), so never twice;
  a cart the game renamed (`_1`) is still found, and a doubled cart loses its extra copy;
* under time compression puts every unused cart that stands still on rails at once (at 3000x a cart left to its physics
  is thrown over);
* switches a cart on when control passes to it (`IRoverService.TrySetPower`), and when its kitten gets out stands the
  kitten up 1.1 m beside the driver's door (the game's `EVADoor` puts it out lying in the cart's frame);
* every 2 s fills the battery of an empty cart standing in its bay;
* "Return carts to their bays" first records a request. At the input join it leaves occupied and controlled carts in place, leaves stationary
  upright carts aligned within 5° and 0.3 m of their assigned parking pose alone, recreates missing carts, and sends the remaining moves through
  KSA's `TeleportInputBuffer`. A narrow prefix on `TeleportInputData.Apply` checks each return's exact vehicle and orbit object again before the
  native teleport, so a cart that has become occupied, controlled, missing or invalid since the request is left alone. Other teleports retain their
  usual path. Once the native buffer and the following simulation frame have run, the return confirms that the same cart objects reached their bays.
  Completed moves, recreations, already-parked carts, carts in use and failed operations replace the request in Site Controls, including after
  closing and reopening the window.

Use the game's board key at either door or "Drive" on the part's right-click menu. The `Part.ShowContextMenu` postfix
uses `KittenEva.CheckBoarding` to select a reachable door and `InputEvents.KittenBoardBuffer` to board the seat.
ooo-launch-complex declares OutOfOptions as a required provider. Its cart bodies and parked props reuse the OutOfOptions cart material, suspension, hub motor and wheel from `OutOfOptionsCartGear.xml`. The cart fleet uses its `IRoverService` after the provider starts.
Parked cart physics previously measured about 25 µs per frame at 1x before the rover's parking logic puts it on rails.

# Contract

`ILaunchComplexService` ([contracts](../contracts.md)): where the platform is, what stands on it, roll to a place, whether a vehicle is at the pad,
events when one arrives, is put on and lifts off. Missions need no more.

# Saving

As built (`complex/core/ComplexSave.cs`, `complex/game/ComplexSaves.cs`): section `launchComplex` of `ooo-launch-complex.json` beside the save,
`"schema": 1`: `platform` (`distance`, `target`, `state`, `craft`: the held vehicle's id), `dish` (angles, target angles, `tracking`),
`options` (the window's switches by name, and `buildHorizontal`). Other sections of the file are kept, and a newer schema is neither read nor overwritten (a log line). The rover provider keeps vehicle state in [native universe XML](../../../ooo-rovers-core/docs/rovers/integration.md#saving). Hooks as The Dish: postfixes on `UncompressedSave.Write` (writes),
`Universe.CreateSystem(string)` and `Universe.DeserializeSave` (a new world: platform in the VAB, dish stowed) and
`UncompressedSave.ApplyLoaded` (reads). Loading puts the platform at its distance first (`PlatformCarrier.Place`), where the saved craft
stands on it, and rolls on if it was rolling. A save without the section loads as a new game. `complex.saved` shows what the last save
or load did. Carts are craft, so the game itself saves them where they stand
(`complex-carts`, `complex-save`).

# Extending with data

A hard rule of the mod: our code brings **behaviour**, data brings **things**. Once the code is in place, a mod with nothing but XML, meshes and textures (and our JSON where the game's XML has no words for it) adds more of them, the way the game itself is extended.

| Thing | Comes from | Our code may not |
|---|---|---|
| Golf carts and their parts | ordinary part XML with our rover data, like every rover part ([rovers](../index.md)); a parked cart is a saved vehicle named in data | know a cart by part id, count its wheels, or hold its sizes |
| Which parts are built lying down | editor tag `Rovers` or `RoverParts/*.json` | list part ids |
| Craft on the platform | any craft | ask for special parts |
| Buildings, props, lamps, colliders, places, clickable things | static objects in asset XML plus a scene file; `scene.json` is ours, and `ComplexScenes/*.json` of every enabled mod is read after it in the same schema and adds to the site | name a piece in code |
| What a clickable thing does | its `action` in the scene file (`open-editor`, `platform`, `dish`, `visit`, `sign`, ...) with its parameters and labels | branch on an interactable's id |
| Moving fixtures | `moves` and `pivot` of pieces; ranges and speeds from `layout.json` | hold numbers of a model |

The platform, the dish and the buildings are fixtures of the site, not parts: they have no mass, crew or staging, and the game has no part module for them. A broken or missing extension file is logged with its mod and file name and skipped; the site still loads.

Proven by two data-only fixtures in `tests/game/mods/` (deployed by the harness after ooo-launch-complex): `complex-testmod` (a hut: `TestHut.xml`
with a static object and a collider object, `Meshes/TestHut.glb` from `make_hut.py`, `ComplexScenes/hut.json` with the piece, its
colliders, a lamp, a sign and a door that visits a place inside) and `complex-testmod-broken` (one file with a bad position, one taking the
`platform` id: both skipped by name, the hut and the site still load).

# Failure

| What fails | What happens |
|---|---|
| switched off in the window ("Launch complex"), or a system without Earth | `TryGetSite` answers no: nothing drawn, solid or offered, unused carts go. Off and on is tested (`complex-switch`). Without Earth is not: in build 6067 the game itself does not start with a system that has no ocean (`OceanRenderer.CreateCullingIndexBuffers`, "Vma Failed to create buffer"), and only Earth has one |
| clutter prefix | system unavailable, with the advice to switch ground clutter off |
| collision patches, or the ground clutter list's field | system unavailable: a complex one falls through is worse than none |
| shader, shadows, lights, backdrop, kittens on vehicles | that feature off, a line in the window |
| a drawn or stepped piece throws | counted, the feature goes off after three, the game carries on |
| platform patch (`Vehicle.PrepareWorker`) | the platform does not roll (a line in the window); it still stands and is put at a launch's landmark |
| a step of the platform throws | counted (`complex.platform` `failures`), the craft let go for that step, the game carries on |
| launch location or editor patches | launching at our landmarks works as the game's own, without the question, the platform's move or the kitten's return; a line in the window |
| editor room patches, or three failed editor frames | the game's own room and lamps; a line in the window |
| build direction patches | no Vertical / Horizontal chip; parts as the game places them |
| save hooks | the complex starts as new on every load; a line in the window |
| a save's section unreadable | logged, the complex starts as new; the save itself loads |
| proving height map without its manifest | the game crashes at the first height asked for there (see Proving grounds); the build always stages it |
| an extension scene file | skipped by name (window and log), the rest loads |
