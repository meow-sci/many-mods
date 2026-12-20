---
type: Guide
title: Native KSA asset previews
description: Load and reload local GLB meshes and PBR maps in one paused KSA instance and capture repeatable views and lighting sweeps.
tags: [harness, rendering, camera, assets]
status: experimental
---

# Preview a model in KSA

Run from the repository root with a local game matching `build/ksa-game-assemblies.env`, a working Vulkan display and the normal [harness prerequisites](HARNESS.md). In Windows PowerShell use `harness\ksa-agent.cmd` for `harness/ksa-agent`. Use a dedicated instance with no mod layers or save. The sample files use the existing rover assets on disk.

```sh
dotnet build harness/Harness.slnx -c Release
harness/ksa-agent --instance studio setup
harness/ksa-agent --instance studio launch --profile studio --deploy
harness/ksa-agent --instance studio call studio.load path=harness/studio/battery.json
harness/ksa-agent --instance studio shots harness/studio/angles.json --out .harness/out/inspection --sheet
harness/ksa-agent --instance studio shots harness/studio/worlds.json --out .harness/out/planets --sheet
```

Open `sheet.png` in each output folder. The full PNGs and `shots.json` live beside it. The first set moves the light for each face. The second uses real Earth, Luna and Mars terrain, orbit and orbital night. Night pictures can be almost black. Change `--out` between revisions to keep both sets.

Leave this instance running while editing. Save the new files and call `studio.load` without arguments to re-read the last successful scene and all its files. A view change alone reuses the GPU data. One-off crops or precise inspection views can use the normal screenshot command.

```sh
harness/ksa-agent --instance studio call studio.load
harness/ksa-agent --instance studio call studio.view preset=luna-surface azimuth=75 elevation=14 sunAzimuth=40 sunElevation=9
harness/ksa-agent --instance studio shot --warm-frames 25 --scale 2 --out .harness/out/detail.png
harness/ksa-agent --instance studio call studio.state
harness/ksa-agent --instance studio call studio.clear
harness/ksa-agent --instance studio stop
```

# Start from a KSA XML part

The optional [Python 3 converter](../studio/part_scene.py) reads one self-contained `Assets` XML file and writes a local scene with absolute paths. It indexes the named meshes in the JSON headers of the GLB atlases without importing the geometry. Run it again after changing the XML or renaming a mesh. For geometry or texture edits at the same paths, just call `studio.load`.

```sh
python harness/studio/part_scene.py mods/ooo-rovers/assets/OutOfOptionsRovers.xml OutOfOptions_Rover_WheelChevron --out .harness/wheel.json
harness/ksa-agent --instance studio call studio.load path=.harness/wheel.json
harness/ksa-agent --instance studio shots harness/studio/angles.json --out .harness/out/wheel --sheet
```

The converter reads exterior `PartModel`, `PartModelGlass` and `Light` components on the part and its direct `SubPart` instances, including position, XYZ rotation in XML radians, positive scale and native `KeyframeAnimationModule` clips. It also reads a single `StaticObject` and its `PartModels`. Use `--materials` for a separate PBR and texture library beside the input XML. Other references must resolve locally. It skips host-only and inverted atlases, internal meshes, shadow proxies, collision and gameplay logic. For variants, nested assemblies, indexed colours or alternate materials, construct the explicit scene below.

# Scene format

Use [one battery](../studio/battery.json) or [two batteries](../studio/pair.json) as a starting point. `path` is absolute or relative to the launching repository root. Relative asset paths in a file are relative to that file. Inline `studio.load` parameters with `models` and optional `view` resolve paths from the repository root. This makes it possible to point the running instance at assets in another worktree. Use trusted, fully written exports.

```json
{
  "models": [
    {
      "glb": "Meshes/Pack.glb", "mesh": "Housing", "primitive": 0,
      "diffuse": "Textures/Diffuse.ktx2", "normal": "Textures/Normal.ktx2",
      "orm": "Textures/ORM.ktx2", "position": [0,0,0]
    },
    {
      "glb": "Meshes/Pack.glb", "mesh": "Housing", "primitive": 0,
      "material": "DebrisMetal", "position": [1,0,0], "rotation": [0,30,0],
      "scale": 1, "shadowCaster": true
    }
  ],
  "view": { "azimuth": 40, "elevation": 15, "sunAzimuth": 65, "sunElevation": 30 }
}
```

* Each entry selects one mesh by its exact GLB mesh name. Omit `mesh` only in a single-mesh GLB. `primitive` is zero-based. List each visible primitive explicitly. KSA mesh atlases use raw mesh coordinates. The preview ignores node hierarchy, skeletons, embedded glTF materials, colliders and editor-only meshes. A `coreMesh` ID can replace `glb` and `mesh` to borrow an already loaded KSA interleaved mesh.
* Apply positive `scale` (a scalar or an XYZ vector), XYZ `rotation` in degrees, then `position` in metres. The frame is right-handed, +Y up and +Z toward the zero-azimuth viewer. Asset axes are preserved. To stand a +X-up part upright, use `rotation: [0,0,90]`.
* Supply diffuse, normal and packed AO/roughness/metallic map paths. Optional `emissive` and `thinFilm` select those native map slots. KSA reads neighbouring texture TOML settings. Alternatively use `material` with an already loaded PbrMaterial ID such as Core's `DebrisMetal` (takes precedence over files). That material stays loaded with the game, so use file paths for maps being revised.
* The scene shares repeated mesh/primitive selections and repeated map paths. The limits are 256 draws, 524,288 unique mesh vertices and 2,097,152 indices per scene. Use triangles, tightly packed float32 POSITION/NORMAL/TEXCOORD_0, and uint16 or uint32 indices. Sparse accessors, interleaved input accessors and vertex-only meshes are rejected. KSA's device layout is 32 bytes per vertex and four bytes per index.
* Set `focus:false` on walls or other receivers to omit them from auto-fit. Leave one or more meshes in focus. Bounds use the initial pose. Use explicit camera coordinates for moving subjects.

# Lights and moving assemblies

Use a top-level `lights` array of up to 128 native emitters. This example places a light and its housing on the same hinge and rotates the +X-up assembly upright. Reuse the same `parent` placement on every mesh and light mount. The light's own transform is relative to the mount. Omit `mount` to place a stationary light directly in scene space.

```json
{
  "models": [{
    "glb": "Meshes/Pack.glb", "mesh": "Projector", "material": "DebrisMetal",
    "key": "Head", "animation": "Animations/LightPod.glb", "parent": {"rotation": [0,0,90]}
  }],
  "lights": [
    {
      "type": "Spot", "range": 25, "intensity": 800, "color": [1,0.417266,0.100008],
      "innerAngle": 5, "outerAngle": 12, "position": [0,0,0.046], "rotation": [0,-90,0],
      "mount": {"key": "Head", "animation": "Animations/LightPod.glb", "parent": {"rotation": [0,0,90]}}
    },
    {"type": "Point", "position": [0.25,0.12,0.1], "range": 0.5, "intensity": 0.05, "color": [0.1,0.6,1]}
  ],
  "view": {"actuation": 10}
}
```

* `animation` selects a native GLB clip. `key` must match a named descendant of an animated node in its first animation, as in KSA's `KeyframeAnimationData`. A sampled pose replaces the local transform. Then `parent` applies scale, rotation and position. Leave fixed supports without an animation. Multiple meshes and emitters share a clip per path.
* Range is in metres. Intensity and RGB use KSA's numeric values. RGB components span 0–1. The spot axis is local +X. Inner and outer half-angles use degrees in JSON and radians in XML. Each light requests soft shadows by default. Use `shadows:false` on individual emitters to opt out. The game graphics settings and shadow-slot budget still apply.
* `studio.pose` returns each model's origin and transformed local +Z, plus each light's origin, direction, RGB, intensity and angles in scene space. Use frozen poses to compare transforms exactly. Live playback advances by wall clock while simulation time remains paused.

# Glass

`renderer:"glass"` selects the native `PartModelGlass` raster pass with its own Fresnel and transparency shader. For facility materials use `renderer:"static"` and a file path in `alpha` to select the blended static bucket. It samples the map's red channel. Without an explicit renderer, an alpha map selects static and other materials select the ordinary part renderer. The XML converter follows the owning component type.

KSA skips the static colour pass in deep space. For previews containing static draws with no nearby body, the studio temporarily binds airless Luna for that pass only and restores the camera binding on exit. Check `studio.state.staticFallback`. Planetary views keep their native body. The studio does not create a vessel reflection probe or simulate IVA ray tracing, refraction or electrical controls.

# Camera and lighting

Each `studio.view` starts from the manifest's optional `view` object. Omitted values use defaults. The same parameters are accepted in the [inspection](../studio/angles.json) and [world](../studio/worlds.json) shot lists. Use `studio.state.frames` to wait for submitted frames, typically five for the isolated model and 25 or more for a planet cut. Terrain, cloud and shadow histories may need more frames on another GPU.

| Parameter | Meaning |
| --- | --- |
| `target`, `eye`, `up` | Local XYZ vectors. Target defaults to the transformed bounds centre. Explicit eye overrides the orbit angles and distance. Up must be independent of the sight line. |
| `azimuth`, `elevation`, `distance`, `roll`, `fov` | Azimuth runs from +Z toward +X. Elevation spans −90° to 90° with a stable pole orientation. Default 35°, 20°, auto-fit in metres, zero roll and 32° vertical field of view. KSA clips inside 0.1 m. |
| `preset` | `isolated` (default) places the subject away from planets with stars hidden. `transit` restores the sky. For a planet choose `earth`, `luna` or `mars` followed by `-surface`, `-orbit` or `-shadow`. |
| `altitude`, `site` | Surface height of the **scene origin** above sampled terrain or Earth sea level in metres. Defaults leave camera clearance. For orbit and shadow use height above mean radius, default 100 km for Luna and 400 km otherwise. Site rotates around the Sun axis in degrees, changing the terrain while preserving solar elevation. |
| `sunAzimuth`, `sunElevation` | Direction toward the Sun in the same axes as the camera. Defaults are 55° and 35°. Shadow presets use −90° elevation. Overriding it can move the scene into sunlight. |
| `distanceAu`, `irradiance` | Distance in AU, default 1 or 1.524 for Mars. The native part shader uses unit direct attenuation. We multiply its Sun RGB by 1 / distance². Explicit irradiance replaces that multiplier, with 1 meaning KSA's unmodified light and 0 suppressing direct Sun. |
| `stars`, `shadows` | Toggle the star field and Milky Way, or vessel cascade shadows for the whole preview. The mesh's `shadowCaster` controls KSA's per-model local-light shadow bounds. Terrain, atmospheric attenuation and planetary eclipse remain native. |
| `actuation`, `playback` | 0–360° of travel maps linearly onto the clip duration. Zero playback freezes the sample. Speeds up to 16 loop each clip in real time. The electrics clips start at −10° tilt, so 10° travel points forward. |
| `lightsOn`, `emission` | Lights default on. Emissive part maps follow the switch unless overridden. Set `lightsOn=false emission=true` to see only the emissive response. Separate Point or Spot lights illuminate other geometry. |
| `lightScale`, `lightColor`, `lightShadows` | Multiply all emitter intensities by 0–1000 and RGB by a vector in [0,1]. Defaults preserve XML output. Set `lightShadows=false` to disable local-light shadows independently of the Sun. |
| `glass` | Hide both glass parts and blended static instances with `false`. Geometry behind the glass remains present. |

# Repeat the electrics study

[Generate scenes and shot lists](../studio/lighting_demo.py) in an output folder. The script reads the exported XML directly. Substitute an absolute path from another worktree to examine the latest exports. The part catalog follows available IDs. The 15-part export includes five projectors, five buttons and five strips.

```sh
python harness/studio/lighting_demo.py mods/ooo-electrics/assets/RoverLights.xml --out .harness/out/electrics
harness/ksa-agent --instance studio shots .harness/out/electrics/poses.json --out .harness/out/electrics/poses --sheet
python harness/studio/check_poses.py .harness/out/electrics/poses/shots.json
harness/ksa-agent --instance studio shots .harness/out/electrics/colors.json --out .harness/out/electrics/colors --sheet
harness/ksa-agent --instance studio shots .harness/out/electrics/beam.json --out .harness/out/electrics/beam --sheet
harness/ksa-agent --instance studio shots .harness/out/electrics/aim.json --out .harness/out/electrics/aim --sheet
harness/ksa-agent --instance studio shots .harness/out/electrics/catalog.json --out .harness/out/electrics/catalog --sheet
harness/ksa-agent --instance studio shots .harness/out/electrics/glass.json --out .harness/out/electrics/glass --sheet
harness/ksa-agent --instance studio call studio.load path=.harness/out/electrics/LightTwin.json
harness/ksa-agent --instance studio call studio.view playback=0.5
harness/ksa-agent --instance studio call studio.view actuation=90
harness/ksa-agent --instance studio call studio.pose
harness/ksa-agent --instance studio run .harness/out/electrics/reload.json --out .harness/out/electrics/reload
```

The coloured panel uses original point intensities. The short-range wall study uses 3.5% intensity to show the cone and shadow edge, then full intensity in `rated`. The chamber uses 1.2% at roughly 55 cm. The laboratory uses 28% for its markers. The glass study compares the launch complex glassware and a Core capsule window against the uncovered background. Use the generated `wall.json`, `buttons.json`, `chamber.json`, `glassware.json` or `window.json` directly with `studio.load` for interactive work.

For a synchronized animation, capture 72 poses in five-degree steps in each view. This optional FFmpeg command puts the native frames side by side at 1280×720 capture resolution, trimming the chamber's empty sides. At 24 fps a turn lasts three seconds.

```sh
harness/ksa-agent --instance studio shots .harness/out/electrics/turn.json --out .harness/out/electrics/turn
harness/ksa-agent --instance studio shots .harness/out/electrics/sweep.json --out .harness/out/electrics/sweep
cd .harness/out/electrics
ffmpeg -framerate 24 -i turn/frame-%03d.png -framerate 24 -i sweep/frame-%03d.png -filter_complex "[1:v]crop=720:720[beam];[0:v][beam]hstack=inputs=2" -c:v libx264 -crf 16 -pix_fmt yuv420p -movflags +faststart preview.mp4
```

# What this validates

The studio profile boots KSA once, pauses time, hides the UI and runs at 3 fps when idle. KSA initializes its GLFW window, swapchain, descriptor tables, world, shadow and atmosphere renderers together in `Program`. This is a persistent display-backed host. Normal screenshots read GPU output independently of window focus.

The preview uses KSA's native part, glass, static object, local light, shadow, colour and post-processing paths. It creates no vehicle or save. It positions the camera and model together relative to the real Sun so that terrain, clouds and shadows line up. Solar distance changes the lighting uniform and intensity. The physical system, atmospheric lookup data and rendered solar disc still belong to the game. Presets check lighting without running an orbit or landing an assembly. Backlighting may put the Sun itself in view even with stars hidden. Surface samples can intersect clutter, terrain or water. Increase altitude or change site.

The [upgrade map](../../docs/upgrade-ksa/mods/agent-bridge-studio.md) lists the opt-in hooks. Only `studio` reserves two 24 MiB regions in KSA's shared mesh buffers. Reload validates inputs, waits for the GPU and uploads into the unused region. A failed read keeps the old scene. The next successful load releases the old mesh and owned bindless textures. `studio.clear` gives the orbit controller its original field of view and releases assets. KSA keeps the reusable draw slots and buffer reservation until exit. `studio.state` reports any render fault, successful generation, frames, upload time, counts and view. Bound texture count includes KSA's streamed content, which can change between planets.

# Repeat the verification

The 15-part electrics study on KSA 2026.12.7.6067 captured 189 PNGs across eight shot lists in 27.15 s of game time spent capturing, excluding CLI startup and sheet assembly. [The pose check](../studio/check_poses.py) compared nine moving meshes, ten stationary meshes and two beams at five positions. The 80-step reload scenario loaded the 19-draw Twin twelve times, taking 18.05–33.59 ms each, median 18.41 ms. All ten stock animation registrations remained unchanged. Four texture handles returned on clear. A missing track preserved the active animation. The global texture count can also change during planetary streaming, so run the reload scenario after the isolated close-up.

All 27 parts from `OutOfOptionsRovers.xml` rendered from converted scenes on KSA 2026.12.7.6067. A separate test drew the same battery twice, once with its supplied maps and once with Core's `DebrisMetal` material. Those 28 PNGs took 5.16 s including per-part loading and six settle frames each.

```sh
dotnet run --project harness/tests/Checks/KsaAgent.Checks.csproj -c Release
python -m unittest discover -s harness/studio -v
harness/ksa-agent --instance studio run harness/scenarios/studio.json --check
harness/ksa-agent --instance studio shots harness/studio/angles.json --check
harness/ksa-agent --instance studio shots harness/studio/worlds.json --check
# With the studio profile running
harness/ksa-agent --instance studio run harness/scenarios/studio.json --out .harness/out/reload
```

On Windows with KSA 2026.12.7.6067, the 25-step scenario passed. Twenty additional two-model loads in one process measured 20.84–28.25 ms each (median 21.38 ms in `studio.state.loadMs`, excluding CLI startup). Two reusable slots and three extra texture handles stayed constant. Clearing returned all three handles. A changed GLB and then a changed KTX2 file at the same paths changed the pictures. An absent normal map failed and preserved the previous PNG pixel for pixel. The game recorded 1.11 s for nine inspection PNGs and 4.09 s for nine planetary PNGs at 1280×720, excluding contact sheet assembly and initial launch. All three dedicated sessions exited cleanly.
