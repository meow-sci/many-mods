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

The fragment variant multiplies the existing albedo using optical attenuation and adjusts roughness and normals before native lighting. Display radius is stored radius times live size; effective strength is `1 − exp(−saved exposure × visibility)`. Darkness, streak weight, center weight and edge softness use the header. Large artistic weights use normalized shape factors and log-space optical products without arbitrary control ceilings. Selection ranks apparent contribution within the fixed 64-record budget. Multi-frequency spokes, broken noise and feathering share a saved seed. Angular filtering differentiates tangent coordinates before footprint rejection, avoiding divergent derivative use and the `atan` seam.

Pipeline creation, upload and source-anchor failures retain or restore stock terrain. No installed shaders, game assets, terrain height maps or stock particle definitions are modified. The per-fragment bounded loop still needs profiling at 64 visible sites.

## State and particle ownership

The spatial index merges compatible nearby footprints without changing their seed or tangent frame. Sites with substantially different radii remain separate so a concentrated low-altitude burn does not darken an earlier broad footprint. Exposure saturates; saved sites never silently evict at capacity. Actual engine thrust, incidence, footprint area and burn time determine deposition; ascent/descent velocity is not tested. Buildup scales dose after the configurable pressure threshold, rather than scaling engine thrust. Dust emission remains independent of whether a persistent mark is deposited.

Dust uses a private native emitter reference and only reuses the stock sphere mesh. Its CCF bubble origin anchors it independently of the vehicle. Owned native handles are registered with the body and retained until fenced pool cleanup invalidates them. Physical density and optical opacity are separate: mineral density preserves gravity; native opacity controls visible thickness. Flying particles are not persisted.

UI settings and terrain state belong to the active save. Schema 1 retains the original positional settings fields and adds optional properties with initializers, so older saves retain their recorded intensity and gain the new appearance defaults. DragFloat uses `ImGuiSliderFlags.None`: suggested bounds apply to dragging, while manual input is validated for physical signs and numeric representability without a gameplay ceiling. GPU validation precedes committing the settings snapshot; tuning errors leave the previous values and controls open. Shader resource lifetime spans scene loads; particle handles, queued samples and cached surface hits do not. Settings restoration cannot resurrect stale physics samples.
