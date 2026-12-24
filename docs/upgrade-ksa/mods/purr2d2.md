---
type: Touchpoint Map
title: purr2d2 game touchpoints
description: Where Purr2D2 (lightsabers, slicing, Furce, capes, somersaults) meets KSA - about seventy Harmony hooks and transpilers, private physics/clutter/save fields, the shared mesh buffers it grows at runtime, native PartModel shader rewrites, the saber/water render passes and generated part content; its riskiest surface is runtime mesh growth and anything that writes into the native shared mesh buffers.
tags: [ksa, upgrade, purr2d2, rendering, shaders, render-targets, pre-pass, deferred, viewports, part-rendering, aero, ground-clutter, lights, particles, vehicles, physics, kittens, eva, saves, audio, input, lifecycle, imgui]
resource: ../../../mods/purr2d2/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T18:00:00Z }
status: stable
---

# Summary

Purr2D2 gives EVA kittens lightsabers and the Furce: it slices stock parts and ground clutter into new
runtime parts (generated GLB/XML fragments registered into the live `ModLibrary`, uploaded into a private
arena inside the game's shared mesh buffers, given native colliders, mass and debris status), grabs and throws
vehicles and clutter through Bepu, draws HDR blades, lights and water glow with its own pipelines, animates
kittens (poses, somersaults, capes) through avatar animation processors, and keeps per-kitten choices in a save
sidecar. Most hooks are resolved and checked before patching and fail closed with a `[purr2d2] ... unavailable`
log line, leaving native behaviour; transpilers refuse and return the incoming IL; runtime mesh growth refuses
unless five rendering module MVIDs match the audited build. What does **not** fail closed: shader rewrites
whose anchors survive but whose meaning moved (draws wrong), native state-bit or struct-layout reuse, and any
game code that starts reading the shared mesh buffers or mesh colliders differently (GPU reads of garbage, device
loss). The riskiest seam is the shared mesh buffers: runtime growth (`src/Rendering/NativeMeshGrowth*`) and every
native consumer of `DeviceMeshInterleaved` (raster, RT, thumbnails, and since 6005 the aero voxelizer).

Durable data: with "Save sliced pieces" on, a save folder holds `purr2d2-pieces.zip` (XML and GLB of its generated
parts); versions before 2026-12-12 kept all of them in `Generated/Slices` in the mod's folder. Saves refer to pieces by
id. When an upgrade changes what generated XML or meshes must look like, change the writers (`FragmentAssetWriter`,
`AuthoredDebrisAssets`) and raise `SaveData.Version`: saves of other versions load without the mod's data, nothing is converted.

# Fast path

```sh
dotnet build mods/purr2d2/Purr2D2.slnx -c Release
export KSA_DLL_DIR=../ksa-game-assemblies/current/dll
export KSA_DEPENDENCY_DIR="<installed game folder>"   # snapshot lacks Microsoft.Extensions.Logging.Abstractions (6067, 6121)
python mods/purr2d2/tools/check_fragment_templates.py   # frame/input/save hooks, water ABI, env lights, fragment XML vs real KSA
python mods/purr2d2/tools/check_mesh_growth_host.py     # growth contract + MVID gate + shared-buffer readers (real IL)
python mods/purr2d2/tools/check_force_host.py           # clutter/Bepu private fields, contact callbacks
python mods/purr2d2/tools/check_clutter_tint.py <Content/Core>   # tint/foliage rewrites of the real shaders (needs glslangValidator)
python mods/purr2d2/tools/check_saber_shaders.py        # needs glslangValidator
dotnet run --file mods/purr2d2/tools/inspect_host.cs -- "$KSA_DLL_DIR/KSA.dll" mods/purr2d2/bin/Release/net10.0/Purr2D2.dll   # render/frame/save call orders
python mods/purr2d2/tools/check_cape_cloth.py
python mods/purr2d2/tools/check_slices.py "<installed>/Content/Core"   # cuts every part, tree and rock of the game
python mods/purr2d2/tools/validate.py --run-tests --stage artifacts/stage/purr2d2
python tools/release/validate-stage.py artifacts/stage/purr2d2 --mod-id purr2d2 --project mods/purr2d2/Purr2D2.csproj
harness/ksa-agent --mod purr2d2 launch --build && harness/ksa-agent --mod purr2d2 run smoke
```

The CI `checks:` block in `.github/workflows/purr2d2.yml` runs the same set. Without glslangValidator, the game's
own `shaderc_shared.dll` can compile the rewritten shaders (see the 6067 record).

# Touchpoints

## Loader, content and lifecycle

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | StarMap `BeforeMain` / `AllModsLoaded` / unload attributes | lifecycle | StarMap.API | patch-install | medium |
| `src/Rendering/FragmentContentSource.cs` | `ContentLoader.ReadSource` postfix (before `PrepareAll`), private `_bootSource`; `ModLibrary.LoadAll` no-arg postfix | harmony-postfix, reflection-string | `KSA/ContentLoader.cs`, `KSA/ModLibrary.cs` | the mod does not start | high |
| `src/Rendering/FragmentTemplateLoader.cs`, `FragmentAssetWriter.cs` | Part/SubPart/PartModel/Collider/`ConvexHull`/`CustomMass` XML, `DataReference<T>` Ref/Value, `TransformDataReference<SubPartTemplate>`, wrapped Components/Colliders/SubParts/InertMasses, `TagTable` | xml-schema | `KSA/PartTemplate.cs`, `SubPartTemplate.cs`, `ColliderModule.cs`, `Content/Core/Core*Assets.xml` | save-format, crash on load | high |
| `src/Rendering/MemoryGltf.cs` | `GltfLoader` built without its constructor (which takes only a path) through the backing fields of `GltfJson`, `LoadedBuffers`, `LoadedImages`; `GltfUtility.LoadModel(Stream)`; `MeshReference.Load(gltf, i, createDeviceMesh: false)` | reflection-string | `Brutal.GltfApi/GltfLoader.cs`, `KSA/MeshReference.cs` (`check_fragment_templates.py` fails when the fields changed) | slower (falls back to a temporary file) | medium |
| `src/Rendering/FragmentAssetRegistration.cs` | runtime `ModLibrary` registration of mesh/part/subpart rows, `OnDataLoad` order | typed-call | `KSA/ModLibrary.cs`, `AssetBundle.cs` | silent-inert | medium |
| `src/Runtime/GameHooks.cs` | `Program.OnGameLoaded` postfix, `Universe.DeserializeSave` prefix (`Priority.Last`), `Program.Dispose` prefix, `SaveSystemRestart.RestartInto` prefix | harmony-prefix/postfix | `KSA/Program.cs`, `Universe.cs`, `SaveSystemRestart.cs` | silent-inert | medium |
| `src/Runtime/DroppedSaberBody.cs` | `ModLibrary.Get<PartTemplate>("Purr2D2_DroppedHilt")`, private `Vehicle._threadWorkerUpdateState`, `AdoptSeparatedVehicle` | content-id, reflection-string | `KSA/Vehicle.cs`, `Assets/purr2d2.xml` | crash on drop | high |
| `src/Runtime/DroppedHiltArrivals.cs` | private `ArrivalService.Check(Tracked,double,long)` prefix | harmony-prefix, reflection-string | `KSA/ArrivalService.cs` | silent-inert (hilt in visit log) | medium |
| `src/Slicing/SliceJitWarmup.cs` | nested `IsolationBulkChanges`, `Dispose` lookups; warm-up graph of native bodies | reflection-string | `KSA/PartTree*.cs`, `Vehicle.cs` | silent-inert (first-cut hitch) | medium |

## Frame lifecycle and input

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs` | `Program.PrepareFrame(double,double)` transpiler (sim-point after `MeowSci.Unscience`; needs order of `KfsIntegration.BeforeInputEvents`, cloth dispatch, `Editor?.UpdateAerodynamics`, `FlushDirtyDerived`) | transpiler | `KSA/Program.cs` | patch-install (refuses) | high |
| `src/Runtime/GameHooks.cs` | `Program.OnFrameEditor`, `OnDrawUiThreadSafe` postfixes; `PartTree.FlushDirtyResourceManagers` delegate | harmony-postfix, reflection-string | `KSA/Program.cs`, `PartTree.cs` | silent-inert | medium |
| `src/Runtime/GameHooks.cs` | `Program.OnMouseButton/OnCursorPos/OnScroll/OnFocus/OnKey`, `KittenEva.OnKey`, `ImGuiBackendGlfwImpl.OnMouseButton/OnScroll/OnCursorPos/OnKey` prefixes; native `PartPicking` runs after; `OnKey` reads `ConsoleWindow.IsOpen`/`KfsTextBoxWidget.IsTyping` early since 5972 | harmony-prefix | `KSA/Program.cs`, `KittenEva.cs`, `ImGuiBackendGlfwImpl.cs`, `KSA.Kfs/KfsTextBoxWidget.cs` | silent-inert (keys swallowed or leak) | medium |
| `src/Runtime/SaberRuntime.cs:Initialize` -> `SaberRuntime.Ui.cs:DrawMenuEntries` | `Program.DrawProgramMenusHook()` postfix via `shared/ModsMenu` (Mods > purr2d2 inside StarMap's Mods menu; headers, `ImGuiHelper.BeginMenu` and `SetMenuBarInUse` in the module, rows in `shared.md`); `ImGui.MenuItem` entries | harmony-postfix, imgui | `KSA/Program.cs` (`DrawMenuBar`, `DrawProgramMenusHook`), `shared/ModsMenu/ModsMenu.cs` | silent-inert | low |
| `SaberRuntime.Ui.cs` (settings window), `SaberRuntime.SaberOverlay.cs` (`DrawKittenColorPicker`, kitten saber window), `SaberRuntime.ConsoleUi.cs`, `SliceMethodsUi.cs`, `SliceResourceUi.cs` | `ConsoleStyle.BeginWindow(id, title, signature, ref open, float2, flags, ImGuiCond, pinToMainViewport)` (returns false after ending the window itself), `CurrentLayout` (`ConsoleLayout.BodyPos/BodySize/WindowPos/WindowSize`), `BeginBody(id)` and `BeginBody(id, pos, size, flags)`, `BodyContentWidth`, `PushWidgetStyle/PopWidgetStyle`, `BeginFooter/FooterWarning/FooterStatus/FooterRightAlign/EndFooter`, `EndWindow`, `ContentPaddingPx`, `ContentAvailWidth`, `FrameHeightPx`, `FrameRoundingPx`, `WindowBorderThicknessPx`, `BezelInsetPx`, colours `InsetU32/FrameU32/TextMutedU32/TopHighlightU32/TextPrimaryU32/TextMuted/Transparent`, `ApplyAlpha`, `PushValueFont/PopFont`; `ConsoleWidgets.NavRail/NavRailWidth` (laid out as `GameSettings` does), `RegionHeader`, `BeginRow/EndRow/RowHovered/RowControlWidth`, `ValueText`, `Checkbox`, `Segmented`, `BeginComboControl/EndComboControl`, `Button/PrimaryButton/PositiveButton/DangerButton(label, id, size)`, `ButtonWidth`, `ButtonHeight`, `ComboTextPaddingPx`, `ItemTooltip/WrappedTooltip`; drags are native `ImGui.DragFloat/DragInt` inside a well copied from the private `ConsoleWidgets.BeginHostedControl` (uses `ImGui.Internal.TempInputIsActive`) | imgui | `decomp/KSA/ConsoleStyle.cs`, `decomp/KSA/ConsoleWidgets.cs`, `decomp/KSA/GameSettings.cs` (`DrawWindow` rail layout) | compile / wrong-draw | medium |
| `src/Runtime/Purr2D2Profiler.cs`, zones in `SaberRuntime*.cs`, `SaberRenderer*.cs`, `ArbitrarySlicer.cs`, `ClutterSlicer.cs` | [shared GameProfiler](shared.md) rows: `Purr2D2.Update` and its nested rows inside `PrepareFrame`, `Purr2D2.Frame`, `.Overlay`, `.Window`, `.Draw`; GPU `Purr2D2 Effects` (translucency pass) and `Purr2D2 Water Blades` (after the ocean) | typed-call | `KSA/Profiler.cs`, `KSA/CpuProfiler.cs`, `KSA/GpuProfiler.cs` | silent-inert | low |
| overlays, HUD View menu (`SaberRuntime.Hud.cs`) | `ImGuiHelper.BeginMenu`, ImGui windows | imgui | `KSA/ImGuiHelper.cs`, `Brutal.ImGui*` | wrong-draw | low |

## Part instance rendering and native PartModel shaders

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/ClutterTintShader.cs` | `ShaderModuleUtils.FromFile` prefix for `Shaders/Mesh/MeshIndirect.frag`, `MeshIndirectRaytraced.frag`, `MeshNormalIndirect.frag` (deferred g-buffer pre-pass), `ShadowPassNoPushCSM.vert`, `ShadowPassNoPush.vert` | harmony-prefix, shader-anchor | `RenderCore/ShaderModuleUtils.cs`, `Content/Core/Shaders/Mesh/*` | wrong-draw (fails closed to native look on anchor loss) | high |
| `src/Rendering/ClutterSurfaceTint.cs` | anchor `vec3 sampledColor = gammaToLinear(texture(sampler2D(globalTextures[drawData.diffuseTextureIndex], textureSampler), inUv).xyz);`, `inStateFlags`, `inEmissiveColor`; PartModel state bits 0-13 native (13 = `RECEIVES_REFLECTION_PROBE`, 6016), tint marker bit 14, luminosity in bits 15-31 + RGB10 alpha | shader-anchor, struct-layout | `KSA/PartTreeRenderData.cs` (`StateBit`, `GetSharedBitFlags`), `Shaders/Mesh/MeshIndirect*.frag`, `PartHighlight.glsl` | wrong-draw (a new native bit at 14+ collides) | high |
| `src/Rendering/ClutterFoliageSurface.cs` | anchors `PerDrawData drawData = perDrawStorageBuffer.Data[inDrawIndex];`, `layout(set = 2, binding = 1) uniform sampler textureSampler;`, the five `int *TextureIndex;` fields, `drawData.tfiTextureIndex >= 0`, pre-pass `rough = SpecularAaRoughness(worldNormal, rough);` + `outColor[GBUFFER_NORMAL_TARGET] = EncodeNormal(worldNormal);`, forward `return lightColor;` and the native sun cloud-shadow term | shader-anchor | `Shaders/Mesh/MeshIndirect.frag`, `MeshNormalIndirect.frag`, `Common/GBuffer.glsl` | wrong-draw | high |
| `src/Rendering/ClutterFoliageMaterial.cs` | `PartModel.WriteInstancesToGpu(IViewport,int)` and `PartModelRaytracingData.WriteInstancesToGpu(PartModel,int,int)` transpilers; `PartModel.PerInstanceData.packing1` (80-byte struct, offset 72) | transpiler, struct-layout | `KSA/PartModel.cs`, `KSA.Rendering.Raytracing/PartModelRaytracingData.cs` | wrong-draw | high |
| `src/Rendering/RuntimeFragmentAssets.cs` | `PartModel.WriteInstancesToGpu(IViewport,int)` prefix (rewrites `ViewportData.InstanceList` filled by `PartTreeRenderData.Compose`) and private `PartModel.AddInstance(PerInstanceData,PerInstanceDent,IViewport,int)` prefix (RT IVA); state bits 6 (no emissive) / 7 (add emissive color) on caps | harmony-prefix, struct-layout | `KSA/PartModel.cs`, `PartTreeRenderData.cs`, `MeshNormalIndirect.frag` `addEmissiveColor` | wrong-draw (caps cold) | high |

## Shared mesh buffers, runtime growth and aero voxels

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/RuntimeFragmentAssets.cs:MakeDeviceMesh` | `DeviceMeshInterleaved` plain fields `HostMesh, HasNormal, HasUV, VertexStride, VerticesOffset, VerticesSize, IndexCount, IndexType, IndicesStride, IndicesOffset, IndicesSize` (32-byte pos/normal/uv, u32 indices); `DeviceMeshInterleaved.Shared` startup counters, `Build`/`Bind`/`Rebuild` | struct-layout, native | `KSA/DeviceMeshInterleaved.cs` (Planet.Render.Core assembly) | crash, GPU garbage | high |
| `src/Rendering/FragmentLoader.cs:ColliderUploads` | `ColliderModule.Template.OnDataLoad` → `MeshReference.AddToInterleavedBuffers` (6005; no-op when `DeviceMeshesInterleaved != null`), `MeshColliderTemplate.Mesh` | lifecycle, typed-call | `KSA/ColliderModule.cs`, `MeshReference.cs` | crash, GPU garbage (counters advance, never uploaded) | high |
| `src/Core/SliceMeshArena.cs`, `SliceMeshGrowth.cs`, `RuntimeFragmentAssets.Growth.cs` | arena reserved before `Shared.Build`; growth after settled frames | lifecycle | `KSA/Program.cs` startup, `ModLibrary.PrepareAll` | silent-inert (no growth) | high |
| `src/Rendering/NativeMeshGrowthHost.cs` | MVID gate: KSA (both 6121 builds), Brutal.Vulkan, Brutal.Vulkan.Abstractions, Planet.Render.Core, Planet.Core; private `Device._queues`, `Queue._lock`, `RaytracePipeline._createInfo`, `_descriptorSet` | reflection-string, native | `Brutal.VulkanApi/Device.cs`, `Queue.cs`, `KSA.Rendering.Raytracing/RaytracePipeline.cs` | silent-inert (growth refused, message) | high |
| `src/Rendering/NativeMeshGrowthBackend.cs`, `DedicatedMeshBufferAllocator.cs` | `RaytraceAllocator` device-address flag via `AllocationInfo.CreateInfo.Next`; usage: `StorageBufferBit` always (6005), device-address/AS-input only with RT; storage-buffer range limit | native | `KSA.Rendering.Raytracing/RaytraceAllocator.cs`, `DeviceMeshInterleaved.Shared.BuildBuffers` | crash, validation-error | high |
| `tests/MeshGrowthHostChecks.cs` (contract) | every reader of the shared handles: raster draws, RT descriptors bindings 3/4, BLAS, `ThumbnailDynamic.Render`/`ThumbnailCreator.PreparePartThumbnails` (`KSA.Rendering.Thumbnails/`), `AeroVoxelizer.AreMeshBuffersReplaced` → `PrepareBuffers` → `ReplaceDescriptorSet`, `AeroVoxelSources.AddMesh` offsets | native | `KSA/AeroVoxel*.cs`, `KSA.Rendering.Raytracing/*`, `KSA.Rendering.Thumbnails/*` | crash (stale VkBuffer) | high |

## Saber, water and light render passes

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/SaberRenderer.cs` | `SuperMeshRenderSystem.ClearBuckets` and `RenderTranslucencyPass` postfixes; `Program.UpdateRenderingResources` prefix; `Program.Dispose` | harmony-postfix/prefix, lifecycle | `KSA/SuperMeshRenderSystem.cs`, `Program.cs` (`RenderGame`, `RenderViewport`, `RenderEditor`) | wrong-draw | high |
| `src/Rendering/SaberRenderer.cs` | live `RenderTarget` color/depth formats and samples (`B10G11R11UfloatPack32`, D32S8 since 6035, stencil attached when `HasStencil`), `ViewportType` Main/Secondary only (ReflectionProbe 6016 excluded), 128-byte push constants | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `RenderImage.cs`, `ViewportRegistry.cs` | validation-error, wrong-draw | high |
| `src/Rendering/SaberRenderer.Water.cs` | `OceanRenderer.PerformScreenCopy(CommandBuffer,IViewport)` postfix, `SunbloomRenderer.Render` prefix; private `_target`, `_depthCopyTarget` (R32SFloat), `_sharedOceanDataDescriptorSetLayout`, `_oceanDataDescriptorSetLayout`, `_sharedDataDescriptorSet`; `ModLibrary.Get<ShaderReference>("UnderwaterPostProcessCompute")` | harmony-postfix/prefix, reflection-string, descriptor-layout, content-id | `KSA.Rendering.Water.Rendering/OceanRenderer.cs`, `KSA/SunbloomRenderer.cs` | wrong-draw | high |
| `Assets/Shaders/Content/Purr2D2/SaberWaterFragment.glsl` | includes native `Shared.glsl`, `Camera.glsl`, `Global.glsl` (6056 inserted `inverseViewProjection`; members read by name), `OceanFunctions.glsl`; native Global set bindings 0-2, ocean sets | shader-include | `Content/Core/Shaders/Common/*`, `Shaders/Ocean*` | validation-error (compile at load) | high |
| `src/Rendering/SaberRenderer.cs` | `LightSystem.CreateLightInstance` after `ClearLights`, before uploads | typed-call | `Program.LightSystem` (`KSA/Program.cs`), `KSA.Rendering.Lighting/*` | silent-inert | medium |
| `src/Rendering/EnvironmentLightingPatch.cs` | `ClusteredLightSystem.WriteForwardLights(IViewport, ref UboLightingData)` transpiler, private `_forwardCandidates`, `UboLightingData.MAX_FORWARD_LIGHTS` 8/16, `IViewport` getter; deferred resolve reads forward lights via `SampleMeshForwardLights` | transpiler, struct-layout | `KSA.Rendering.Lighting/ClusteredLightSystem.cs`, `KSA/UboLightingData.cs`, `PbrMaterial.frag` | patch-install (refuses, option off) | high |
| `src/Rendering/SaberVfx.cs`, `DarkSaberSparks.cs`, `ForceCaptureBubble.cs` | own pipelines in the same pass | pipeline-format | as above | wrong-draw | medium |

## Ground clutter

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Force/ClutterForceNative.cs` | private `BubbleClutterStatics._statics, _dynamicBodies, _displacedBodyHandles, _pendingExclusions, _describedOriginPositionBub, _describedCelestial, _describedEcotypes, _instanceData`; nested `CellKey`, `ClutterPhysicalInstance`, `PendingHit`; `ClutterInstanceKey.EcotypeIndex/Cell`; `TryDisplaceInstance`; `Clear(ConstraintSim)` prefix; emitted delegates | reflection-string, field-injector | `KSA/BubbleClutterStatics.cs` | silent-inert (Furce/clutter cut off) | high |
| `src/Force/ClutterForceTargets.cs` | `NarrowPhaseCallbacks.AllowContactGeneration` prefix with `ConstraintSim ___Sim` | field-injector | `KSA/NarrowPhaseCallbacks.cs` | patch-install | high |
| `src/Cutting/ClutterSliceSourceCapture.cs`, `ClutterSliceNative.cs` | native clutter rows `PackedColor`, `PackedModifierColor`, GroundClutter `ClutterObject/LODs/LOD/Meshes/Mesh Ref`, `GroundClutterMaterial` Opacity/Thickness/DoubleSided | content-id, struct-layout | `Content/Core/GroundClutter/*.xml`, `KSA/ClutterEcotype*.cs` | wrong-draw | medium |

## Vehicles, physics and workers

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Force/ForcePhysicsPatches.cs`, `src/Runtime/SomersaultMotionController.cs` | `Universe.PrepareVehicleWorkers(SimStep)` transpilers (both compose in either order), `Vehicle._threadWorkerUpdateState`, `Vehicle.PrepareWorker`, `PrepareCharacterWorkerState`, `KittenEva.UpdateLadderDetection`, `ManualControlInputs` | transpiler, reflection-string | `KSA/Universe.cs`, `Vehicle.cs`, `KittenEva.cs`, `VehicleUpdateState.cs` | silent-inert / wrong motion | high |
| `src/Slicing/NativeSlicePhysics*.cs`, `NativeSliceIsolation.cs` | `Vehicle.Split`, `Part.Connection`/`PartTree.CreateFromNewPartTree`, `Vehicle.CreateVehicle`, `AdoptSeparatedVehicle`, `MarkAsDebris`, `ConvexHullColliderTemplate`, `CustomMass`, private `BodyRates` setter, incremental `PartTreeRenderData` (5939) | typed-call, reflection-string | `KSA/Vehicle.cs`, `PartTree*.cs`, `PartTreeRenderData.cs` | crash, wrong physics | high |
| `src/Slicing/NativeSliceIsolation.cs` (`Crossing`), `NativeSliceQuiescence.cs`, `SliceSourceMass.cs` | `Part.Connections`, `Part.Connection.Connectors/Connect/Disconnect`; that `Vehicle.Split` releases only the connection it is given; `Parachute.HasCanopy/Fitted/CanopyMassKg/CutAway` (a cut canopy no longer counts as mass) | typed-call, semantic | `KSA/Part.cs`, `Vehicle.cs`, `Parachute.cs` | compile, wrong mass of the pieces | medium |
| `src/Cutting/SliceSourceCapture.cs` (`Dents`, `Press`) | `FxDeformation.TryGetDentsForTree/GatherForSubPart/MaxDents/Shared.Params`, `DentField.Evaluate`; gathered dents hold `1 / r²` in `Radius` | typed-call, semantic | `KSA/FxDeformation.cs`, `KSA.Deformation/DentField.cs`, `Shaders/Mesh/DentField.glsl` | silent: fragments of a dented part lose or exaggerate its dents | medium |
| `src/Slicing/QuietSliceQuiescence.cs` | nested `UpdateModulesJob`, three `UpdateModules` call sites (transpilers), `PhysicsBubble.ApplySingleVehicleMotion`, `PartFailureEvent.Apply`, `PartFailure.Detect`, `PhysicsBubble.DetectStructuralFailure` prefixes | transpiler, reflection-string | `KSA/PhysicsBubble.cs`, `PartFailure*.cs`, `Vehicle.cs` | silent-inert (debris breaks up) | high |
| `src/Runtime/SliceWorkerHooks.cs` | `JobScheduler.ExecuteJobs` prefix; `BepuWorkerDispatcher._pool`; `PhysicsBubble.BeginBubbleTerrainStep/UpdateBubbleTerrainBlocks/SnapOriginToLeader/FullPhysics(Un)ConstrainedStep`; `VehicleUpdateTask.TrimBubbles/AssignOrphanVehicles/MergeBubbles/BuildContactIslands/CommitIslandClearances/ReassignDivergentVehicles/SplitBubbles` | harmony-prefix, reflection-string | `Brutal.Concurrency.Jobs/JobScheduler.cs`, `KSA.Concurrency/BepuWorkerDispatcher.cs`, `KSA/VehicleUpdateTask.cs` | silent-inert (diagnostics) | medium |
| `src/Slicing/Detection/SwingContactDetector.cs` | `Universe.CurrentSystem.All`, `Vehicle.GetMatrixAsmb2Ego(Camera)`, `BoundingSphereRadiusBody`, `IsEditedVehicle`, `Camera.GetPositionEgo`; `Part.MatrixAsmb2VehicleAsmb`, `SubParts`, `IsAttachedInternal`; the meshes of `PartModelModule`, `PartModelDynamicModule`, `PartModelGlassModule` (`Template.Mesh`), else `MeshViewModule.MeshView`; `MeshReference.PositionsCompare` as three points per triangle, never changed in place | typed-call, semantic | `KSA/PartModel*.cs`, `KSA/MeshReference.cs`, `KSA/Part.cs`, `KSA/Vehicle.cs` | silent-inert (swings find nothing) | high |
| `src/Slicing/Detection/GroundContactDetector.cs`, `src/Runtime/SaberRuntime.ManualContact.cs` (`FixedToGround`) | through `ClutterForceTargets`: Bepu ray casts in the kitten's bubble; `PhysicsBubble.Origin.BubFrame/Time`, `GetCci2Ccf(time)` | typed-call, semantic | `KSA/PhysicsBubble.cs`, `KSA/BubbleClutterStatics.cs` | silent-inert (swings miss trees and rocks) | medium |
| `src/Slicing/PieceAerodynamics.cs` | `PartTree.RefreshAerodynamics()` (private) and `AwaitAerodynamics()` prefixes, private field `_aerodynamicsBuilder` (`AerodynamicsBuilder.IsBuilding`), `ExchangeAerodynamics(null)`, `MarkDerivedDirty(DerivedData.AeroMesh)`; that the solver uses its own drag formula for a vehicle without `Aerodynamics` | harmony-prefix, reflection-string, semantic | `KSA/PartTree.cs`, `KSA/PhysicsStates.cs`, `KSA.Aero/AerodynamicsBuilder.cs` | slow with many pieces, pieces without drag, or a crash if a missing mesh is no longer allowed | medium |
| `src/Slicing/SpinDamping.cs` | `PhysicsStates.ComputeDrag` postfix, repeats its spin brake (`0.1 * surfaceArea * 0.5 * density * (rate * radius)²`); `GetBodyRates`, `VehiclePropertiesEx.get_TotalInertiaInvBody`. Remove when the game limits the brake itself (`check_fragment_templates.py` fails then) | harmony-postfix, semantic | `KSA/PhysicsStates.cs` | thin pieces spin up and vanish | medium |
| `src/Slicing/LaunchPadColliders.cs` | `ConstraintSim.UpdateStaticObjectCollider`, its only `Statics.ApplyDescription<StaticsShouldntAwakenBodies>` (`inspect_host.cs` counts it) | transpiler | `KSA/ConstraintSim.cs` | reported, slow with many pieces by a launch pad | low |
| `src/Slicing/HullCollisionMethods.cs` | `KSA.NarrowPhaseCallbacks`; Bepu's `CollisionTaskRegistry.tasks`, `ExecuteBatch`, the testers' `Test`, `NarrowPhase<>.CollisionCallbacks` and `PendingConstraintAddCache.AddToSimulationSpeculative` | reflection-string | `KSA/NarrowPhaseCallbacks.cs`, `BepuPhysics` | long frame at the first cut (`check_slice_warmup.py` fails) | low |
| `src/Slicing/PhysicsBodyCapacity.cs` | `ConstraintSim.AddVehicle(VehicleUpdateState)` prefix; `BodyTerrainAccumulatedImpulse.EnsureBodyCapacity`. Works around a game bug: the buffer holds 128 bodies and is written past its end. Remove when the game calls `Allocate` (`inspect_host.cs` fails then) | harmony-prefix | `KSA/ConstraintSim.cs` | crash with more than 128 vehicles in a bubble | medium |
| `src/Force/ForceDebrisDeformation.cs` | `FxDeformation.CreateComponents` postfix | harmony-postfix | `KSA/FxDeformation.cs` | silent-inert | low |
| `src/Capes/CapeCloth.cs` | native `ChuteBepuClothSolver` | typed-call | `KSA/ChuteBepuClothSolver.cs` | crash | medium |

## Kittens, animation and capes

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Capes/CapeController.cs`, `src/Pose/*`, `src/Runtime/SaberRuntime.Kittens.cs` | private `KittenRenderable._characterAvatar` (field type checked in every consumer), `CharacterAvatar`, `CharacterModel.AnimProcessors`, `IAnimProcessor` order; `KittenRenderable.UpdateRenderData` postfix | reflection-string, harmony-postfix | `KSA/KittenRenderable.cs`, `CharacterAvatar.cs`, `AnimatedRenderable.cs` | silent-inert (no poses/cape) | high |
| `src/Pose/SaberPoseMath.cs`, `SaberPoseController.Clash.cs` | rig bones `Shoulder_R`, `Elbow_R`, `Wrist_R`, `Chest_M`/`Spine1_M`, fingers; angry expression catalog | content-id | character GLBs (installed game), `KSA/CharacterExpressionsReference.cs`, `CatExpressionAnim.cs` | wrong-draw | medium |

## Saves, audio and UI

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/KittenSaveHooks.cs` | `GameSave.Populate`, bool `UncompressedSave.Write`, private `UncompressedSave.ApplyLoaded`, `Universe.DeserializeSave(UniverseData)`, `Universe.LoadSystem(string)` (boot only), `Program.SwapSystem(SystemTemplate)` passive prefix | harmony-prefix/postfix, reflection-string | `KSA/GameSave.cs`, `UncompressedSave.cs`, `SaveSystemSwap.cs`, `Universe.cs` | save-format (sidecar mismatch) | high |
| `src/Rendering/SavedPieceData.cs`, `src/Runtime/SaberRuntime.SavedPieces.cs` | `UniverseData.CelestialSystems[].Vehicles`, `VehicleData.RootPartInstance`, `PartInstance.InstanceOf`/`Children`, changed in the `DeserializeSave` prefix before vehicles are built; `GameSaves.SaveFolderPath` (folders below it are deleted from); that replacing or deleting a save removes its whole folder (`SaveDirectory`) | typed-call, semantic | `KSA/UniverseData.cs`, `PartInstance.cs`, `CelestialSystem.cs:DeserializeSave`, `GameSaves.cs`, `SaveDirectory.cs` | red message per vessel with a missing piece | medium |
| `src/Runtime/SaberDropHooks.cs` | `GameSave.Populate` prefix | harmony-prefix | `KSA/GameSave.cs` | save-format | medium |
| `src/Audio/*`, `src/Rendering/SaberRenderer.cs` | `GameAudio.UpdateAudio(double)`/`Release` prefixes, `SoundBehavior`, `IChannel`, `SpatialAudio`; `Assets/Sounds.xml` ids | harmony-prefix, content-id | `KSA/GameAudio.cs`, `SpatialAudio.cs` | silent-inert, crash at shutdown | medium |

## Harness bridge commands (test-only, compiled in)

The `purr2d2.*` commands drive the in-game scenarios. Their attribute comes from `harness/sdk/AgentHooks.props`, so
they are in the shipped DLL but inert without the harness, which is the only caller. If one breaks, the scenarios
fail; players are not affected.

| Mod code | Game target | Kind | Look in | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/AgentCommands.cs` (`purr2d2.kitten`) | `EVADoor.PerformEvaForSeat(Vehicle, IVASeat)`, `PartTree.EnsureHabitatZones()`, `HabitatZone.Seats`, `IVASeat.AssignedKittenHash`; `Program.ControlledVehicle` set; `Camera.SetFollow(…, tidalLocking, changeControl, alert)` | typed-call | `KSA/EVADoor.cs`, `KSA/HabitatZone.cs`, `KSA/Camera.cs` | compile | low |
| `src/Runtime/AgentCommands.cs` (`purr2d2.clutter`, `approach`, `slice`) | `ClutterForceTargets.GatherNear` (needs `simulation.groundClutterCollisions`, set in `ksa-agent.json`), `ForceTargeting.TryPick` with `ForcePickRay`; `Celestial.GetCci2Ccf`, `GetLatitudeFromCcf` / `GetLongitudeFromCcf` | typed-call | `KSA/GameSettings.cs`, `KSA/Celestial.cs` | compile | low |
| `src/Runtime/SaberRuntime.Agent.cs` | ego pick ray from `Camera.GetPositionEgo(owner)` and `Parent.GetCce2Cci().Inverse()`, then the `CutPicked` command as a click | typed-call | `KSA/Camera.cs`, `KSA/Celestial.cs` | silent-inert | low |
| `src/Runtime/AgentCommands.cs` (`purr2d2.face`) | private `Vehicle._threadWorkerUpdateState` as `VehicleUpdateState`, `LocomotionState.FacingDirPhys` (the direction a kitten last walked in, in the turning frame) | reflection-string | `KSA/Vehicle.cs`, `KSA/VehicleUpdateState.cs`, `KSA/KittenEva.cs` | the command says so | low |
| `src/Runtime/AgentCommands.cs` (`purr2d2.view`) | `ViewportRegistry.TryClaimSecondaryViewport(IViewportOwner, out IGameViewport)`, `ReleaseSecondaryViewport`, `TryGetOwned`; `IGameViewport.SetVisible/RequestResize/SetCameraMode/SetName`, `BaseCamera` | typed-call | `KSA/ViewportRegistry.cs`, docking camera as the stock user | compile | low |
| `tests/game/scenarios/slice-part.json` | private statics `AerodynamicEffectsRenderer._showVoxels`, `_voxelizeEveryFrame` (`reflect.set`) | reflection-string | `KSA/AerodynamicEffectsRenderer.cs` | silent-inert | medium |
| `tests/game/scenarios/game-profiler.json` | `ProfilerUi.IsWindowOpen`, `ProfilerUi.ToggleWindow()` (`reflect.get`/`reflect.call`) | reflection-string | `KSA/ProfilerUi.cs` | silent-inert (test only) | low |
| `src/Rendering/RuntimeFragmentAssets.Growth.cs` (`RequestAgentGrowth`) | the growth path of a slice upload that does not fit (no new game target) | typed-call | as Shared mesh buffers above | silent-inert | low |

# Watch signals

* Changelog words: shared mesh buffers, interleaved, `AddToInterleavedBuffers`, collider, voxel, aero, BLAS,
  raytracing, storage buffer, allocator, g-buffer, deferred, pre-pass, `PbrMaterial`, state flags / StateBit,
  reflection probe, highlight, viewport count, depth/stencil format, MSAA, resolve, translucency, ocean, sunbloom,
  global UBO, forward lights, clutter (cells, sweep, lookahead, sparse), Bepu, contact callbacks, split, debris,
  structural failure, worker, `PrepareWorker`, EVA, avatar, animation processor, expression, save, system swap,
  arrival, input/OnKey, kFS text box.
* Decomp folders: `KSA/DeviceMeshInterleaved.cs`, `KSA/MeshReference.cs`, `KSA/AeroVoxel*.cs`, `KSA/AeroGeometry*.cs`,
  `KSA.Rendering.Raytracing/`, `KSA/PartModel*.cs`, `KSA/PartTreeRenderData.cs`, `KSA/SuperMeshRenderSystem.cs`,
  `KSA.Rendering/RenderTarget.cs`, `TargetImage.cs`, `KSA.Rendering.Water.Rendering/`,
  `KSA.Rendering.Lighting/`, `KSA/BubbleClutterStatics.cs`, `KSA/MultiCubeCellGrid.cs`, `KSA/Universe.cs`,
  `KSA/Vehicle.cs`, `KSA/PhysicsBubble.cs`, `KSA/Kitten*.cs`, `KSA/Character*.cs`, `KSA/UncompressedSave.cs`.
* Shaders: `Shaders/Mesh/MeshIndirect.frag`, `MeshIndirectRaytraced.frag`, `MeshNormalIndirect.frag`,
  `ShadowPassNoPush*.vert`, `Common/Global.glsl`, `GBuffer.glsl`, `PartHighlight.glsl`, ocean includes.
* Modules: any MVID change of the five growth modules means the growth contract must be re-audited before
  `NativeMeshGrowthHost.cs` is re-pinned (the two shipped KSA.dll builds, snapshot and installed game, differ only in the names of
  generated regex classes, on 6067 and on 6121; compare IL with resolved tokens, not bytes).

# In-game acceptance

Run the scenarios in `mods/purr2d2/tests/game/scenarios/` (`mods/purr2d2/docs/game-tests.md`) with profiles `low`
and `purr2d2-rt`:

- `smoke` covers item 1;
- `slice-part` covers item 2 (a stock tank, with the aero voxelizer run every frame);
- `growth` covers item 3 without thumbnails;
- `slice-clutter` covers item 4 in the main and a secondary view;
- `saves` covers the save/reload half of item 7.

The rest is by hand, on Earth near trees and rocks, with Vulkan validation on when possible: a strut, editor
thumbnails after growth, items 5 and 6, and system switch. On 6121 all twelve scenarios passed with RT off and on
(2026-12-24), and a beach rock and a tree were cut by script.

1. Startup log has no `[purr2d2] ... unavailable` lines and no `requires the audited KSA` growth message.
2. Slice a stock tank and a strut: fragments separate, carry native mass, and are debris; the aero-effects
   overlay (voxelization) shows no garbage and no device loss while the fragments fly.
3. Slice enough to force arena growth (settings shows growth), with RT off and on; thumbnails and the editor
   still draw; no validation errors.
4. Cut rocks and trees: sliced pieces keep the ground object's color in the main view and in a secondary view;
   foliage cards are opaque-clipped and double-sided; the vessel reflection-probe option on does not tint them.
5. Blades draw over water and atmosphere, glow under water, light the scene; extended lights option on/off.
6. Furce lift/throw of clutter and vessels; somersault; clash pose; cape follows.
7. Save, reload, switch system: choices, dropped hilts and generated fragments return (the `saves`, `saves-restored`, `saves-cleaned` and `saves-outdated` scenarios).

# Upgrade history

* **2026.12.16.6121** (from 6067): only the growth gate broke (new module ids), so growth would have been refused. Re-audited by IL and
  source, then re-pinned to both 6121 `KSA.dll` builds; 6067 is refused. Unchanged for this mod: the shared mesh buffers and all their readers,
  except that `AeroVoxelSourceGatherer.Gather` now voxelizes a part without part meshes from its colliders (meshes in the same buffers) and the type rename
  `AeroVoxelVolume` to `AeroGeometryVolume`. Clutter: up to 8 LODs and tree impostors do not matter, the mod reads LOD 0; the new BeachRocks are cut as rock. State
  bit 14 is still free. Screen-space shadows are made for the main view only, and the leaf back-light is drawn only in secondary views, so
  `ClutterFoliageSurface` needs no change. Verified: Release build, host and managed checks (3,189), `check_slices.py` on all 894 stock models, all
  twelve scenarios with RT off and on, a beach rock and a tree cut by script with RT off and on, clean game logs. Not run here: the glslang link and
  reflection checks (CI has them). Unverified in game: Furce, water, system switch and editor thumbnails.

* **2026.12.7.6067** (from 5949; record `../builds/2026.12.7.6067.md`): compile break in clutter coverage
  (6012 swept cells, `InstanceBounds`, `stepSeconds`) fixed; clutter tint marker moved to bit 14 because 6016
  took bit 13 for reflection probes; tint and foliage now also rewrite the deferred g-buffer pre-pass (6006/6041);
  runtime collider meshes uploaded into the slice arena because 6005 put mesh colliders into the shared buffers
  for the aero voxelizer; growth no longer refuses the always-present storage usage; growth re-pinned to the 6067
  modules after re-auditing. Host checks updated (OnKey order, `SyncGroundClutter(double)`, 6056 camera UBO
  offsets, resolve modes moved to attachments). Verified: Release build, host/managed checks, real 6067 clutter
  and structural stock meshes, shaders compiled with the game's shaderc. In game (harness, RT off and RT on with vessel cubemap
  reflections): smoke 12/12; clean logs; tint, foliage, growth and light hooks all ready; EVA, overlay and the
  lit blade drew. Then purr2d2's harness scenarios (bridge commands drive the click) passed with RT off and on:
  smoke, slice-part (fragments with colliders, aero voxelizer every frame), slice-clutter (tint and foliage in the
  main and a secondary view), growth (128 to 256 MiB) and saves (fragments restored).

  They found a stale absolute CCI clutter ray after multi-frame part searches, which refused part clicks as
  terrain. It is fixed (`SnapshotClutterSliceRay` is now kitten-relative). Unverified in game: Furce, water, system
  switch and editor thumbnails.
* **2026.11.25.5949**: save window moved to `ApplyLoaded`/`SwapSystem`, arrival filter, ocean/Global set
  bindings, incremental part-tree render data; managed/host checks only (mod's own `docs/ACCEPTANCE.md`).
* **2026.11.16.5901**, **2026.11.10.5801**, **2026.10.25.5707**: see the mod's `docs/ACCEPTANCE.md` and
  `docs/COMPATIBILITY.md` (content wrappers, `PrepareFrame` order, inverted mesh atlases, allocation flags).
