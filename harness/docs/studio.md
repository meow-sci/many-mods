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

This covers static exterior `PartModel` components of one part and its direct `SubPart` references, including position, XYZ rotation in XML radians, and uniform scale. Paths must resolve beside the XML. Keep the referenced `MeshAtlas`, `PbrMaterial` and `Texture` declarations in the same file. The converter skips host-only and inverted atlases, internal meshes, shadow proxies, collision, animation and gameplay modules. For variants, nested transforms, cross-file references, alternate materials or other assembly logic, construct the explicit scene below. Check unsupported renderers separately in game.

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

* Each entry selects one mesh by its exact GLB mesh name. Omit `mesh` only in a single-mesh GLB. `primitive` is zero-based. List each visible primitive explicitly. KSA mesh atlases use raw mesh coordinates. The preview ignores node hierarchy, skeletons, animation, embedded glTF materials, colliders and editor-only meshes.
* Apply positive uniform `scale`, XYZ `rotation` in degrees, then `position` in metres. The frame is right-handed, +Y up and +Z toward the zero-azimuth viewer. Asset axes are preserved. To stand a +X-up part upright, use `rotation: [0,0,90]`.
* Supply diffuse, normal and packed AO/roughness/metallic map paths. Optional `emissive` and `thinFilm` select those native map slots. KSA reads neighbouring texture TOML settings. Alternatively use `material` with an already loaded PbrMaterial ID such as Core's `DebrisMetal` (takes precedence over files). That material stays loaded with the game, so use file paths for maps being revised.
* The scene shares repeated mesh/primitive selections and repeated map paths. The limits are 128 draws, 524,288 unique mesh vertices and 2,097,152 indices per scene. Use triangles, tightly packed float32 POSITION/NORMAL/TEXCOORD_0, and uint16 or uint32 indices. Sparse accessors, interleaved input accessors and vertex-only meshes are rejected. KSA's device layout is 32 bytes per vertex and four bytes per index.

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

# What this validates

The studio profile boots KSA once, pauses time, hides the UI and runs at 3 fps when idle. KSA initializes its GLFW window, swapchain, descriptor tables, world, shadow and atmosphere renderers together in `Program`. This is a persistent display-backed host. Normal screenshots read GPU output independently of window focus.

The preview uses the real opaque `PartModel` mesh, material, normal, UV, prepass, depth, cascaded-shadow, colour and post-processing paths. It creates no vehicle or save. It positions the camera and model together relative to the real Sun so that terrain, clouds and shadows line up. Solar distance changes the lighting uniform and intensity. The physical system, atmospheric lookup data and rendered solar disc still belong to the game. The presets are lighting checks. They do not run an orbit, land an assembly, simulate animated modules, emit light from an emissive map or test glass and IVA ray tracing. Backlighting may put the Sun itself in view even with stars hidden. Surface samples can intersect clutter, terrain or water. Increase altitude or change site.

The [upgrade map](../../docs/upgrade-ksa/mods/agent-bridge-studio.md) lists the opt-in hooks. Only `studio` reserves two 24 MiB regions in KSA's shared mesh buffers. Reload validates inputs, waits for the GPU and uploads into the unused region. A failed read keeps the old scene. The next successful load releases the old mesh and owned bindless textures. `studio.clear` gives the orbit controller its original field of view and releases assets. KSA keeps the reusable draw slots and buffer reservation until exit. `studio.state` reports any render fault, successful generation, frames, upload time, counts and view. Bound texture count includes KSA's streamed content, which can change between planets.

# Repeat the verification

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
