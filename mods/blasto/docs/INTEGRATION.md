---
type: Design
title: Native integration contract
description: Every KSA hook Blasto installs, the private terrain pipeline and descriptor contract, and state/particle ownership.
tags: [blasto, harmony, rendering, vulkan]
status: stable
---

# Native integration contract

Pinned to KSA `2026.12.16.6121` (reviewed in the upgrade catalog's history; previously `2026.12.7.6067`, see [ksa-6067-compatibility.md](ksa-6067-compatibility.md), `2026.11.25.5949`, `2026.10.10.5554`). `tools/inspect_host.cs` checks every row below against a KSA.dll; the per-touchpoint upgrade catalog is [docs/upgrade-ksa/mods/blasto.md](../../../docs/upgrade-ksa/mods/blasto.md). Core accumulation, geometry, persistence encoding and shader transformation remain independently testable without loading native game libraries.

| Boundary | Implementation | Contract |
| --- | --- | --- |
| StarMap BeforeMain | `Mod.BeforeMain` | Install hooks before terrain pipelines are built; constructors do not access live game state. |
| Nozzle simulation | `VehicleUpdateState.UpdateModules` postfix | Copy immutable worker pose, gimballed nozzle geometry, actual thrust and clipped `ThrustTime`. No terrain/GPU mutation on workers. |
| Completed physics | `Universe.ApplyVehicleSolvers` postfix | Consume completed samples once; sample terrain, accumulate sites and create owned dust on the main thread. |
| Queued controls | Same method prefix | Join workers before clear/reset, preventing an old interval from entering the new capture generation. |
| Terrain pipelines | `PlanetRenderer.BuildRenderPipeline` postfix | Compile private vertex/fragment (and tessellation-evaluation) stages, call the native `CreateRenderPipelines(forward, depth pre-pass, shadow pre-pass, tessellation)` for the plain and hardware-tessellation stage sets with the private layout, and own the resulting solid, wire and depth-equal pipelines (the depth and shadow pre-pass pipelines it also creates are owned and unused). Restore all ten native pipeline fields, the layout and the shader modules even on failure. |
| Other mods' terrain shaders | `ShaderModuleUtils.FromString` postfix | Remember the GLSL and compile name of every module a mod compiles from text, by handle (`TerrainShaderSources`). The private stages are built on the module found in the native stage sets: on the remembered source when it is another mod's, else on the shader file. Without this the private copy drops the other mod's work while Blasto draws. Blasto's own compiles are not remembered. |
| Terrain drawing | `PlanetRenderer.Render` prefix/transpiler/finalizer | Temporarily swap the six forward pipelines Render chooses from (solid, wire, depth-equal; plain and tessellated) and the layout, and substitute set 2 at the single native descriptor-bind call; restore native fields afterward. The native depth and shadow pre-passes are untouched. |
| Save capture/write | `GameSave.Populate` and `UncompressedSave.Write` postfixes | Snapshot managed state during capture; write only after that native save succeeds. Other mods' callbacks are untouched. |
| Scene replacement | `UncompressedSave.ApplyLoaded`, `Universe.DeserializeSave`, `Universe.CreateSystem` | Join workers and reset transient state; restore the sidecar in the native apply scope, which runs immediately or after an in-game star-system swap. `CreateSystem` covers both `LoadSystem` and `Program.SwapSystem`. Missing bodies remain in saved history. |
| GPU cleanup | `PlanetRenderer.Dispose` and `Program.Dispose` prefixes | Wait for outstanding GPU work and free owned resources before the native device disappears. Later StarMap unload is idempotent. |

## Terrain shaders replaced by other mods

EarthStream 0.1.2 splices `Planet.frag` (ground imagery, city lights), compiles it with `ShaderModuleUtils.FromString` and puts the module into the `PlanetFrag` `ShaderReference` in a prefix of the `PlanetRenderer` constructor, so the native stage sets hold its module when `BuildRenderPipeline` runs. Up to 1.52.0 Blasto read `Planet.frag` from disk for its private pipelines, and because those draw the nearby body whenever effects are on, marks or not, EarthStream's imagery and lights vanished. Now `blasto.state` lists such stages in `renderer.shadersFromOtherMods` and the status names them. A source without Blasto's anchors, or one that does not compile, leaves the native pipelines, and so the other mod, in place without marks. Not covered: a mod that compiles its replacement some other way than `FromString` (Blasto then builds on the file, as before).

## Terrain data

The forward pipeline retains six descriptor sets (global, bindless textures, terrain, terrain sun shadow, cascaded shadows, ambient occlusion) and its 128-byte push constants. Private set 2 reproduces native bindings 0–12 and adds a fragment storage buffer at binding 13. Each native frame index and viewport slot (`ViewportRegistry.MAX_VIEWPORTS`, 14 since KSA 6016) has a distinct descriptor set and aligned buffer region; host writes occur after the native frame fence has retired the slot. Native dynamic buffer offsets are forwarded unchanged.

The storage layout is a 48-byte header (`uvec4` flags/count and two `vec4` tuning groups) followed by up to 64 records of 80 bytes, for a 5,168-byte descriptor range. Runtime size/offset assertions guard the CPU layout. CPU positions and tangent frames are body-fixed doubles. Center-minus-camera subtraction happens before float packing using the native camera's precise relative origin. A dedicated location-7 varying carries the actual displaced surface through the tessellation evaluation stage without changing native lighting coordinates.

Capability checks must reinterpret the native bit patterns as unsigned. The pinned Brutal binding exposes Vulkan `uint32_t` limit fields as C# `int`; for example, `MaxStorageBufferRange` bits `0xffffffff` represent 4,294,967,295 bytes, not an invalid negative limit. `TerrainGpuCapabilities` handles that conversion and retains actual/required values in diagnostics before validation. Genuine insufficient limits are still rejected. [Vulkan limit field types](https://docs.vulkan.org/refpages/latest/refpages/source/VkPhysicalDeviceLimits.html).

### Soil relief

The saved site remains the source of the pattern. Display radius is stored radius times live size. The visible dose is `1 − exp(−saved exposure × visibility)`, attenuated at the boundary. Each of the 64 selected sites has its own orientation, stretch, surface profile and seed. No texture uploads, new descriptors or save fields are needed.

Like One Small Step's sole atlas and the rover tread shader, the field carries height and local slope. The blast footprint varies too much in size for a single texture to preserve fine grains. `BlastoDetail` evaluates the height and both derivatives of a smooth noise lattice together. `BlastoRamp` shapes those values into cut walls and banks. A sample around the unit circle gives straight streaks without a seam. Its gradient is projected onto the arc and scaled back into the stretched site frame. Patches of resistant soil split the streaks. The deepest local features taper towards the convergence point. The envelope weights the slopes directly so there is no raised ring at the footprint boundary.

The grain layers have fixed spacings of approximately 12.5 cm, 3 cm and 1 cm. The screen footprint comes from position derivatives before branching. Filter each layer towards its mean as it becomes unresolved. Differencing the final height in screen space produced checkerboard steps on Mars under low sun. Keep the analytic slopes even for close views.

The strongest local contribution counts in full. Additional disturbance reduces the combined slope and ridge contrast to avoid black flecks where multiple nozzles disturb the same grains. The combined slope perturbs the original terrain normal before KSA's PBR or Hapke calculation. A bounded multiplier on the direct solar term adds small-scale ridge contrast, especially where the lunar scattering model flattens it. Native shadows still apply. Ambient and vehicle lighting use the perturbed normal without the solar multiplier. Darkness controls only the optical response. Zero shows the relief and roughness alone. Extinction adds across sites before a bounded response so repeated burns retain terrain texture. Large weights use normalized factors and log products.

### Visibility from above

A second, broad change in reflectance stays visible as fine grains and channels fall below pixel resolution. The saved seed, a coarse noise layer, the angular fan and mottling break up the outer edge. The same irregular distance field that shapes the core keeps this response out of the deepest cuts. The lunar zone reaches farther across the footprint. On Mars the shorter clearing removes more red than blue from the reflected light. Soil and rock keep their previous response.

Exposure, edge softness, visibility and darkness all affect the clearing. Each overlapping nozzle contributes a fraction of the remaining area, so full coverage is the limit. The color multiplier operates on the existing terrain material before lighting. The size and strength of the effect stay tied to the site as the camera moves. Pixel filtering still fades a tiny footprint and the renderer still selects sites within the 5 km view range plus their extent.

### Observational basis

* [NASA's Apollo 11 image notes](https://www.nasa.gov/wp-content/uploads/static/history/alsj/a11/images11.html) distinguish fine radial scouring from the long gouge made by the contact probe. [The Apollo landing review](https://ntrs.nasa.gov/citations/20220014634) reports no measurable Apollo 11 crater. Keep the center shallow.
* [Apollo 12 in LRO imagery](https://www.nasa.gov/missions/lunar-reconnaissance-orbiter-looks-at-apollo-12-surveyor-3-landing-sites/) shows a darker local patch and a brighter surrounding area. [Clegg et al.](https://www.lpi.usra.edu/meetings/lpsc2013/eposter/2171.pdf) measured a mean reflectance increase of about 8% at a phase angle near 30°. Blasto fits the halo within the existing footprint. The material gain is tuned for the game's lighting and tone mapping. It does not reproduce a measured phase curve.
* [InSight's close-up](https://science.nasa.gov/photojournal/soil-churned-up-by-insights-thrusters/) and the [landing site assessment](https://pmc.ncbi.nlm.nih.gov/articles/PMC7507760/) motivate a broken central surface and shorter, darker rays where fine dust is removed. [InSight site geology](https://www.nature.com/articles/s41467-020-14679-1) reports a dark zone about 20 m to the north with roughly 35% lower relative albedo and a more gradual boundary to the south. Treat those measurements as site-specific. Soil gets weaker relief and rock very little. The renderer estimates appearance, with no gas flow, grain transport, collision displacement or crater depth prediction.

Pipeline creation, upload and source-anchor failures retain or restore stock terrain. No installed shaders, game assets, terrain height maps or stock particle definitions are modified. The per-fragment bounded loop still needs profiling at 64 visible sites.

## State and particle ownership

Blasto ships [SurfaceMarks](../../../libs/SurfaceMarks/README.md) privately. Its `MarkCell` lookup checks eight 64 m cells per deposit, covering the full 12 m maximum merge distance. For new sites, `ContactPolicy.SiteSeed` preserves the version 1 pattern based on the body ID and coordinates rounded to tenths of a metre. Loading a site restores its saved seed verbatim.

Blasto merges compatible nearby footprints without changing their seed or tangent frame. Sites with substantially different radii remain separate so a concentrated low-altitude burn does not darken an earlier broad footprint. Exposure saturates; saved sites never silently evict at capacity. Actual engine thrust, incidence, footprint area and burn time determine deposition; ascent/descent velocity is not tested. Buildup scales dose after the configurable pressure threshold, rather than scaling engine thrust. Dust emission remains independent of whether a persistent mark is deposited.

Dust uses a private native emitter reference and only reuses the stock sphere mesh. Its CCF bubble origin anchors it independently of the vehicle. Owned native handles are registered with the body and retained until fenced pool cleanup invalidates them. Physical density and optical opacity are separate: mineral density preserves gravity; native opacity controls visible thickness. Flying particles are not persisted.

UI settings and terrain state belong to the active save. Schema 1 retains the original positional settings fields and adds optional properties with initializers, so older saves retain their recorded intensity and gain the new appearance defaults. DragFloat uses `ImGuiSliderFlags.None`: suggested bounds apply to dragging, while manual input is validated for physical signs and numeric representability without a gameplay ceiling. GPU validation precedes committing the settings snapshot; tuning errors leave the previous values and controls open. Shader resource lifetime spans scene loads; particle handles, queued samples and cached surface hits do not. Settings restoration cannot resurrect stale physics samples.
