---
type: Design
title: The launch complex in the game
description: How the complex connects to KSA - site frame, drawing, glass and glow, shadows, lights, collision, the moving platform, launch, editor, menus, carts, saving and failure handling.
tags: [launch-complex, integration, harmony, ksa]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: draft
---

Verified by reading build 2026.12.7.6067 unless marked *to check in the game*.

# Projects

| Project | Holds | May reference |
|---|---|---|
| `complex/core` (`MeowSci.PreGame.Complex.Core`) | layout, rail path, platform motion and its rules, dish motion, parking bays, zones, ray tests; no game types | .NET only |
| `complex/game` (`MeowSci.PreGame.Complex`) | everything that touches KSA | Contracts, Complex.Core, the game, source from `shared/` |
| `tests/PreGame.Complex.Core.Tests` | headless checks | Complex.Core |

`LaunchComplexSystem : ISystem`, id `launch-complex`. Not referenced by, and not referencing, rovers.

# Where it stands

`assets/PreGameComplexSite.xml` adds two launch-pad landmarks to Earth (`Meow Space Center LC-1` at the site origin, `Meow Space
Center VAB` at the platform's place in the VAB) and one flattening decal. Each landmark refers to a `StaticObject` that has no model and no
collider, only `GroundOffset` 0, `SurfaceHeight` (deck over terrain: 8.15 m) and a `FootprintRadius` that
does not reach the other. So the game's launch menu, editor launch panel, launch checks, crew and placement work unchanged, and all drawing
and collision is ours and can be switched off.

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
at 28.67411009, -80.72378509 (site -340, -20); both `SurfaceHeight` 8.15 m, `FootprintRadius` 20 m. One decal centred on `flatten.centre`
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
one zone of `flatten.clearRadius` (350 m) around the decal's centre, the VAB landmark inside it, the others as the game makes them
(footprint + 50 m). A clean circular clearing 350 m across, trees resuming on the decal's outer slope. When the camera moves so that the six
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
Its checks: `dotnet run -c Release --project tests/PreGame.Complex.Core.Tests`. The same program checks an exported scene:
`dotnet run -c Release --project tests/PreGame.Complex.Core.Tests -- --scene complex/game/Content/scene.json` prints what it holds or the first bad value.

## scene.json

Schema 1, site frame (metres, x east, y north, z up), yaw in degrees counter-clockwise about z, as `layout.json`. Every list may be left out; unknown keys are ignored.

| List | Fields |
|---|---|
| `pieces` | `object` (static object id), `zone` (any name; the pieces of a zone are culled together first), `pos` [x, y, z], `yaw`, `sphere` (a radius around `pos`, or [x, y, z, radius]), `distance` (drawn while the camera is no farther from the sphere's surface: 900 for interiors), `shadow` (true or false, default false); moving pieces add `moves` (`platform`, `dish-turret`, `dish-bowl`, `centrifuge`, ...) and `pivot` [x, y, z], and are culled by their current sphere |
| `props` | `object`, `zone`, `distance` (120, or 45 for small things), `sphere` (radius at scale 1, default 1), `places`: x, y, z, yaw, scale for each place, flat |
| `lights` | `kind` (`point` or `spot`), `pos`, `range`, `color` [r, g, b] linear, `intensity`, `when` (`always`: screens and signs; `night`: outdoor, faded by the sun's height; `indoor`: day and night, dimmer by day); a spot adds `dir` [x, y, z] and `outer`, `inner`: full cone angles in degrees as Blender's spot size (`inner` defaults to `outer`) |
| `interactables` | `id` (unique), `shape` (`box` or `cylinder`), `pos` (the shape's centre), `size` (full extents: a box's [x, y, z], a cylinder's [diameter, diameter, height]), `yaw` |
| `places` | `id` (unique), `title`, `pos` (feet on the floor), `yaw` (the way the kitten faces) |
| `colliders` | `object` (collider-only static object), `zone`, `pos`, `yaw`, `sphere` (holding all its shapes); `moves` and `pivot` as for pieces |

# Drawing

One postfix on `Universe.UpdateRenderData(IViewport, int)`, and one in the editor's frame, hands instances to the game's own renderer with
`StaticObject.UpdateRenderData(viewport, frameIndex, in matrix)`. The game has neither culling nor detail levels, so `SiteRenderer` has both:

* `complex/game/Content/scene.json` (written by the art export) lists **pieces** (a static object, its place, a bounding sphere, a zone, a
  draw distance) and **props** (a static object and many places in a compact array).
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

**Switches and fixed cameras (harness).** `complex.options` reads and sets `draw`, `shader`, `shadows`, `lights` and resets the drawing's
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
* **Glass** is a material with an `<Alpha>` map **and a `<ThinFilm>` map**, which static objects otherwise ignore; the glass names its
  alpha map again (`<ThinFilm Ref="PreGameComplex_Glass_Alpha" />`). Its albedo is scaled by the map before lighting (a pane scatters in
  proportion to its opacity); at the end alpha becomes a Schlick Fresnel curve over the map and the colour is divided by it, so after the
  blend reflections and highlights keep full strength and what lies behind shows through. Without the marker an alpha material is drawn
  as before: the stock pads' gravel edges have alpha maps, and dividing their light by alpha hardened their soft edges (seen in the first
  image diff, 4.7 % of the picture changed).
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
(blended) and lawns (terrain bucket) cast nothing. A piece out of view can still throw a shadow into it, so with shadows on, casting
pieces within 500 m of the camera that the frustum dropped are handed over too (`drawing.shadows.shadowOnlyPieces`, 41 at the plaza).
Three faults or a pipeline that does not build: shadows off, `drawing.shadows.problem`. *Run in the game* (low profile, clear afternoon,
`complex.options shadows` on and off, paused): the dome frames shade the dome floors and each other, the plaza slab shades its edge, the
cone trees cast; 6 % of the picture changes from the VAB side, nothing between two pictures with shadows on. Seen meanwhile: with our
shadows off the rover's shadow on the plaza disappeared too, so a static object seems to receive a part's shadow only when the cascade
also holds static casters near it; with ours on it is there.

**Lights.** `Drawing/SiteLights.cs`: spot and point lights from `scene.json`'s table, handed to `Program.LightSystem.CreateLightInstance`
per viewport and frame from the renderer's postfix (as `LightModule.UpdateRenderData` does for a part; the game keeps at most 256 per
viewport in its forward list and 1024 clustered). The nearest 48 to the camera are sent; when more compete the farthest of them fade over
the last 15 % of the distance. `night` lights fade in as the sun sinks from 6 to -4 degrees at the site; `indoor` lights shine day and night,
at 35 % by day; `always` lights always; all fade out between 1.5 and 2.5 km from the camera. Angles: the table's full cone in degrees,
the game's half angle in radians. `complex.state` `drawing.lights` gives count, sent and the night factor. *Run in the game* at dusk
(sun 2 degrees down, night 0.85): 47 of 78 lights sent from the plaza; the dome rooms, the VAB gallery and the path lamps light up and read
through the glass. Pictures with lights on and off need some 300 frames after a switch: the game's exposure follows the light.

**Editor.** The game edits at a point ten solar radii from the sun inside a box mesh (`VehicleEditor.Build`, `_enclosureMesh`, six spot lights). Ours:

* `EditingSpace.PositionEcl` and `Asmb2Ecl` follow the platform's middle in the VAB (craft +X up, +Z along the rail), moved with the planet before each editor frame. The lowest point of the craft
  stays above the deck; the camera keeps out of walls (distance limit by direction). Only for new craft; an existing craft is edited where it is.
* The box and its lights are left out; site statics, lights, shadows and sun light the craft instead, with a soft fill so that it is never dark at night.
* Beyond the glass the editor draws no planet. Order of preference: let the game's own sky and terrain passes run in the editor frame; else a picture of the surroundings taken from the game's own renderer
  at run time when the editor opens, on a dome around the site; else a plain sky gradient by time of day with the site's lawn.
* Switch off, or no site: the game's room, untouched.

**Horizontal building.** A segmented control drawn after the editor's toolbar; when a part is taken from the parts list in horizontal mode, its start rotation is turned by 90 degrees (its +X along craft +Z).
Not for rover parts (editor tag `Rovers`, or an id listed in any `RoverParts/*.json`: they are modelled with +Z forward and +X up), nor when a connector or face snap sets the rotation. Remembered for the session, off at start.

# Proving grounds

A second decal, order after the flat one, additive, with our height map (`assets/Textures/Complex_ProvingHeight`, made by `art/complex/proving_terrain.py`) and the sandy biome if a decal can choose it.
The script's height function is the one truth: it also writes `proving_heights.json` for placing boulders and posts. Check in the game: terrain mesh, physics and rover ground agree within 5 cm near the camera.
The rovers read heights through `GetTerrainHeightFromDirCcf` on a 0.5 m grid, so waves are at least 3 m long and every sharp edge is a box or hull; at most 24 obstacles near one rover. Compare with `rover.probe` once both branches meet.
If the terrain's own mesh is too coarse for the 0.3 m whoops, those become static hulls.

# Collision

Own statics, one set per `ConstraintSim` (`Physics/SitePhysicsPatches.cs`), the way unscience's Sphinx adds its own
(`mods/unscience/sphinx.lib/SphinxPhysicsPatches.cs`), and beside it in either load order. The game's own landmark collider is not used:
it gives each body only the nearest pad's within 300 m.

* Shapes: the `Colliders` of collider-only static objects (33 in `scene.json`, about 3,400 convex hulls), which the game builds into one
  `BigCompound` each at load. Boxes, cylinders and convex hulls, never triangle meshes (rover wheels drive on them). Stairs are ramps.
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
  it at the pad one launched at the VAB drops 7.4 m to the floor: until Task 7 the platform's place is a setting (`complex.platform`).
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
* **Standing**: an ordinary static under the craft. Nothing holds the craft; the game puts it on rails as `Landed`.
* **Moving**: a prefix on `Vehicle.PrepareWorker` writes the state of the craft standing on it each frame with
  `PhysicsStates.UpdateFromSurface(..., Situation.Landed)` at the pose at the end of that step, after RhensSpaceLaunchCatapult's sled (MIT). Other
  bodies on the deck (kittens, carts) are shifted by the deck's step instead, so kittens can walk about on it. The static is re-posed in the same frame.
* **Drawn** under the craft as drawn, not by its own clock.
* The craft on the platform: the vehicle whose lowest point is within 1 m of the deck and centre within the deck's outline, heaviest first;
  its connected debris does not count. Engines running or thrust: no start, and a moving platform brakes.

**State after Task 6 (2026-12-16), for Task 7.** Until the platform rolls, its place is a setting (`complex.platform {at: vab|pad}`,
refused while something stands on it), read by drawing and colliders alike. With it at the VAB a rocket launched at LC-1 falls into
the open bay; with it at the pad one launched at the VAB drops 7.4 m to the floor. The platform's colliders go through
`MovingPose` (core, tested), but `SiteColliders` re-poses them by publishing a new immutable set, which allocates: rolling needs a
pose updated every frame without allocation, applied in the `DetectCollisions`/`Simulate` prefixes (Collision). Riders are not yet
carried. Never patch the small contact callbacks (Collision: they get inlined).

# Launch and editor

* A vehicle created at the VAB landmark: the platform must be in the VAB, so an empty platform is put there at once, before the first contact step. Same for LC-1.
* Occupied: a prefix on `LaunchCheck.Run` asks first (design page) when the chosen location is ours.
* From a kitten: `Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true)` as the game's menu does, with our location
  chosen. After `VehicleEditor.Dispose` control and camera go back to the kitten if it opened the session and still lives. Closed without a launch: the same.
* Both locations are offered only on Earth, by the game's own lists.

# Pointing and menus

Right click without a drag: a ray from the camera in the site frame against named boxes and cylinders (`Interactables`: dish, platform, design station,
rail console, parked carts), nearest first, stopped by the collider shapes. Runs after the game's own part picking found nothing, not over windows. Opens a small
console-style menu at the pointer. Kittens within 3 m of one get a one-line hint with a key (the player's binding of the game's `Board`
action only where no seat is in reach; otherwise F).

**Visiting** (`Launch/KittenVisits.cs`): the window's Visit list puts one kitten at each place of `scene.json`, upright, facing the place's
yaw, controlled and followed by the camera. The kitten is the controlled EVA kitten at the site, else the last visitor, else any EVA kitten
at the site; only when there is none does a free roster kitten (not aboard, not out elsewhere, not lost, retired or sick) come out, made as
the game's EVA door makes one. A later visit moves it (`Vehicle.Teleport`), never makes a second; a kitten flying elsewhere is never taken.
No free kitten: one line saying so.

Window: `shared/ConsoleUi`, signature `MSC-LCX`, sections Visit, Platform, Dish, Options (shadows, lights, props, editor backdrop). Mods menu entry.

# Dish

Meshes of *The Dish* are copied into this mod (our own work; mods stay independent), tower, turret, and tipping part as three pieces; their matrices come
from `DishMotion` (core): azimuth short way round, zenith 0 to 60, eased speed. Colliders only for the tower.

# Carts

`RoverParts/launch-complex.json` and `PreGameCarts.xml` define cart body (two seats with doors, hidden core and battery), motors, wheels by the rovers
system's rules ([parts](../rovers/parts.md)). Parked carts are **props** until a kitten comes within 6 m: then the real vehicle is made in the
same place, powered on, and the prop is hidden. An empty cart at rest in a bay, with no kitten within 12 m, becomes a prop again. A cart left elsewhere
stays a vehicle; the window can send it home. At most one spawn per frame, from the main thread at the input stage, never inside a solver
step. Without the rovers system (`IContractRegistry.Find<IRoverService>()` is null) carts stay props and the hint says so.

# Contract

`ILaunchComplexService` ([contracts](../contracts.md)): where the platform is, what stands on it, roll to a place, whether a vehicle is at the pad,
events when one arrives, is put on and lifts off. Missions need no more.

# Saving

Section `launchComplex` of `pre-game.json`, `"schema": 1`: platform distance and target, craft id, dish angles, options, carts away from their bays. Loading with a craft on the platform
sets the platform first.

# Extending with data

A hard rule of the mod: our code brings **behaviour**, data brings **things**. Once the code is in place, a mod with nothing but XML, meshes and textures (and our JSON where the game's XML has no words for it) adds more of them, the way the game itself is extended.

| Thing | Comes from | Our code may not |
|---|---|---|
| Golf carts and their parts | ordinary part XML with our rover data, like every rover part ([rovers](../rovers/index.md)); a parked cart is a saved vehicle named in data | know a cart by part id, count its wheels, or hold its sizes |
| Which parts are built lying down | editor tag `Rovers` or `RoverParts/*.json` | list part ids |
| Craft on the platform | any craft | ask for special parts |
| Buildings, props, lamps, colliders, places, clickable things | static objects in asset XML plus a scene file; `scene.json` is ours, and `ComplexScenes/*.json` of every enabled mod is read after it in the same schema and adds to the site | name a piece in code |
| What a clickable thing does | its `action` in the scene file (`open-editor`, `platform`, `dish`, `visit`, `sign`, ...) with its parameters and labels | branch on an interactable's id |
| Moving fixtures | `moves` and `pivot` of pieces; ranges and speeds from `layout.json` | hold numbers of a model |

The platform, the dish and the buildings are fixtures of the site, not parts: they have no mass, crew or staging, and the game has no part module for them. A broken or missing extension file is logged with its mod and file name and skipped; the site still loads.

# Failure

| What fails | What happens |
|---|---|
| clutter prefix | system unavailable, with the advice to switch ground clutter off |
| collision patches, or the ground clutter list's field | system unavailable: a complex one falls through is worse than none |
| shader, shadows, lights, backdrop, kittens on vehicles | that feature off, a line in the window |
| a drawn or stepped piece throws | counted, the feature goes off after three, the game carries on |
