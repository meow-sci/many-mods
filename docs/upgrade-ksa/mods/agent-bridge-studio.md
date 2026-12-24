---
type: Touchpoint Map
title: AgentBridge studio game touchpoints
description: The optional asset preview hooks depend on the lifetime and byte layout of the shared static part buffers.
tags: [ksa, upgrade, harness, renderer, assets, camera]
resource: ../../../harness/src/AgentBridge/Game/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: experimental
---

# Summary

The [studio profile](../../../harness/docs/studio.md) adds native animated part, light and facility previews to the shared development harness. A failed hook installation disables loading. A changed stride, allocation order or draw contract can cause invalid GPU access. Check these first.

# Fast path

```sh
dotnet build harness/Harness.slnx -c Release
dotnet run --project harness/tests/Checks/KsaAgent.Checks.csproj -c Release --no-build
harness/ksa-agent --instance studio setup
harness/ksa-agent --instance studio launch --deploy --profile studio
harness/ksa-agent --instance studio run harness/scenarios/studio.json
harness/ksa-agent --instance studio call studio.load path=harness/studio/battery.json
harness/ksa-agent --instance studio shots harness/studio/angles.json --sheet
harness/ksa-agent --instance studio shots harness/studio/worlds.json --sheet
harness/ksa-agent --instance studio stop
```

# Touchpoints

## Loader and assets

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
| --- | --- | --- | --- | --- | --- |
| `GameHooks.cs:Install` | `StarMapBeforeMain`, before binders, and `InputEvents.ApplyInputEvents` for commands | lifecycle | `KSA/Program.cs`, `KSA/InputEvents.cs` | silent-inert | high |
| `StudioAssets.cs:PrepareMesh` | `GltfLoader.GltfJson`, `GetBufferView`, `MeshReference.Load(createDeviceMesh:false)`, `HostMesh`, `GetVertexSpan`, indices widened to uint32 | typed-call | `Brutal.GltfApi/GltfLoader.cs`, `RenderCore.Gltf/GltfUtils.cs`, `KSA/MeshReference.cs` | validation-error | high |
| `StudioAssets.cs:Material` | `TextureReference.ReadAsset` without startup binder, `OnDataLoad`, `Bind`, `Dispose`, `TextureCategory.Vessel`, `ModLibrary.TryGet<PbrMaterialReference>` | reflection-string | `KSA/TextureReference.cs`, `KSA/SerializedId.cs`, `KSA/PbrMaterialReference.cs`, `RenderCore.Systems/BindlessTextureLibrary.cs` | patch-install | high |
| `StudioView.cs` | `Sol`, `Earth`, `Luna`, `Mars`, `Universe.WorldSun` | content-id | `Core/Astronomicals.xml`, `KSA/Universe.cs` | validation-error | medium |
| `harness/studio/part_scene.py` | Flat `Part`, `SubPart`, `Components/PartModel`, `MeshAtlas`, `PbrMaterial`, `Texture` and XYZ rotation radians | xml-schema | `KSA/PartModelModule.cs`, `KSA/MeshAtlasFileReference.cs`, `KSA/TransformReference.cs`, `KSA/QuaternionEx.cs`, `KSA/PbrMaterialReference.cs` | wrong-draw | medium |
| `part_scene.py`, `StudioMotion.cs` | `KeyframeAnimationModule`, `KeyframeAnimationData.Template.Load`, `InstanceLookup`, `PartLookup`, `Duration`, `EvaluateWorldMatrix`, GLB first clip and descendant keys | typed-call | `KSA/KeyframeAnimationModule.cs`, `KSA/KeyframeAnimationData.cs`, `KSA/FileReference.cs` | wrong-draw | high |
| `part_scene.py`, `lighting_demo.py` | `StaticObject/PartModels`, `PartModelGlass`, `Alpha`, `Light`, RGB, cone radians, Core medium capsule glass and interior IDs | xml-schema | `KSA/LightModule.cs`, `KSA/PartModelGlassModule.cs`, `Core/CoreIVASpaceAAssets.xml` | validation-error | medium |
| `StudioAssets.cs:Load` | `ModLibrary.Get<MeshReference>`, interleaved Core mesh host positions and borrowed GPU lifetime | typed-call | `KSA/MeshReference.cs`, `KSA/DeviceMeshInterleaved.cs` | validation-error | high |

## Renderer and camera

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
| --- | --- | --- | --- | --- | --- |
| `StudioAssets.cs:Reserve` | `DeviceMeshInterleaved.Shared.BuildBuffers`, `RunningVertexBufferSize`, `RunningIndexBufferSize`, `IsBuilt` | harmony-prefix | `KSA/DeviceMeshInterleaved.cs` | crash | high |
| `StudioAssets.cs:PrepareMesh` | `DeviceMeshInterleaved` constructor, `Bind`, `VertexAllocation`, `IndexAllocation`, 32-byte XYZ normal UV and 4-byte index, `StagingPool.Dispose` waits | struct-layout | `KSA/DeviceMeshInterleaved.cs`, `Brutal.VulkanApi.Abstractions/StagingPool.cs` | crash | high |
| `Studio.cs:Submit` | `PartModelRenderer.UpdateRenderData`, `PartModel.Get`, `Template`, `ClearInstanceLists`, `AddInstance(PerInstanceData,IViewport,int)`, `Program.MainViewport` | harmony-prefix | `KSA/PartModelRenderer.cs`, `KSA/PartModel.cs`, `KSA/Program.cs` | wrong-draw | high |
| `StudioMotion.cs:Evaluate`, `Studio.cs:Submit` | `Light.CreatePointLight`, `CreateSpotLight`, +X cone axis, `ELightFlags`, `Program.LightSystem.CreateLightInstance` before `UpdateRenderResources` | typed-call | `KSA/LightModule.cs`, `KSA.Rendering.Lighting/Light.cs`, `KSA/Program.cs` | wrong-draw | high |
| `StudioSlot.cs:Submit` | `PartModel.PerInstanceData.StateBitFlag` bit 6 switches off emission, `PartModelGlass` and `StaticObjectModel` per-viewport submission and cleanup, `AlphaMap` selects blended bucket | struct-layout | `KSA/PartTreeRenderData.cs`, `KSA/PartModelGlass.cs`, `KSA/StaticObjectModel.cs`, `Core/Shaders/Mesh/MeshGlassIndirect.frag`, `Core/Shaders/Mesh/StaticObject.frag` | wrong-draw | high |
| `Studio.cs:StartStaticPass,EndStaticPass` | `StaticObjectRenderer.WriteCommandsColor` and finalizer supply and restore `Camera.NearbyCelestial` for non-terrain draws when null, `Luna` as airless reference | harmony-prefix | `KSA/StaticObjectRenderer.cs`, `KSA/Camera.cs`, `KSA/PlanetRenderer.cs` | wrong-draw | high |
| `Studio.cs:Position`, `StudioView.cs:Pose` | `Camera.OnFrame`, `PositionEcl`, `LocalRotation`, `LookAtRotation`, `GetFieldOfView`, `SetFieldOfView`, `Celestial.GetTerrainHeightFromDirCce`, `GetPositionEcl` | harmony-prefix | `KSA/Camera.cs`, `KSA/GameViewport.cs`, `KSA/Celestial.cs` | wrong-draw | high |
| `Studio.cs:Illuminate` | `Program.UpdateShaderData`, injected `_lightingData` and `_sunPositionEgo`, `UboLightingData.SunPositionRadius`, `SunColor`, `IViewport.ShaderSlot`, unit direct attenuation | harmony-postfix | `KSA/Program.cs`, `KSA/UboLightingData.cs`, `Core/Shaders/Mesh/MeshIndirect.frag` | wrong-draw | high |
| `Studio.cs:Stars,Shadows` | `GameSettings.ShowStars`, `ShowVesselInCascadeShadows`, `Program.RenderGame`; the `studio` profile keeps `ScreenSpaceShadowSystem` off (`graphics.screenSpaceShadowsQuality`), whose contact shadows ignore the cascade setting, and six cascades, so that `CascadedShadowSystem.GetDefaultDepthSlices` ends the nearest at 2 m | harmony-postfix, content-id | `KSA/GameSettings.cs`, `KSA/Program.cs`, `KSA/ScreenSpaceShadowSystem.cs`, `KSA.Rendering.Lighting/CascadedShadowSystem.cs` | silent-inert | high |
| `Studio.cs:Release` | `Program.Dispose` before renderer teardown, `Program.GetRenderer().Device.WaitIdle`, `BindlessTextures.TextureCount` | harmony-prefix | `KSA/Program.cs`, `RenderCore.Systems/BindlessTextureLibrary.cs` | crash | high |

# Watch signals

Check the rows above on changes to mesh atlases, glTF loading, texture streaming, bindless descriptors, render batching, camera transforms, shadow cascades or sunlight falloff.

# In-game acceptance

Repeat the [electrics study](../../../harness/docs/studio.md#repeat-the-electrics-study). Verify moving and fixed transforms, coloured spill, local shadow silhouettes, capsule tint and facility alpha blending with and without a nearby planet. Compare registered animation count and bound textures after reload and clear.

The studio scenario switches scenes, reloads a two-mesh pair, checks a quarter-strength Sun at 2 AU and releases the scene without changing the controlled vehicle. Inspect all six faces and both planetary and eclipse pictures. Compare identical camera poses with `shadows` on and off. Quit once with a scene still attached.

# Upgrade history

* [2026.12.16.6121](../builds/2026.12.16.6121.md): the hooks bind unchanged, the `studio` profile moved in two settings.
  Screen space shadows are off, since they stay when a view turns `shadows` off. Cascades went from 4 to 6: the depth slices now
  depend on the count (4 cascades: nearest one 8 m deep, before 2 m), and at 4 the shadow bias swallowed a battery's rib
  shadows (`shadows` on against off, sun behind: 0 pixels changed with 4 cascades, 9422 with 6). The cascades are also fitted
  to a sphere now, by reading a little coarser than before at the same map size. On Windows: Release build, 608 harness
  checks, the harness smoke (12 steps), the studio scenario (25 steps), both shot
  lists (18 pictures, looked at) and clean shutdown passed. The electrics study
  passed: 45 pictures (all but `aim` looked at), five pose checks (`check_poses.py` now knows the placards on the lamp heads
  move with them), reload 80 steps. Its `turn` and `sweep` animations were not captured.

* [2026.12.7.6067](../builds/2026.12.7.6067.md) extended the studio with animations, emitters and glass. Both scenarios, five pose checks, 189 native captures and clean shutdown passed on Windows.

* [2026.12.7.6067](../builds/2026.12.7.6067.md) added studio. Release build and 608 harness checks passed. On Windows both shot lists, the studio scenario, repeated reloads, bad map recovery and clean shutdown passed.
