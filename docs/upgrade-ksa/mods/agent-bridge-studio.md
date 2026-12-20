---
type: Touchpoint Map
title: AgentBridge studio game touchpoints
description: The optional asset preview hooks depend on the lifetime and byte layout of the shared static part buffers.
tags: [ksa, upgrade, harness, renderer, assets, camera]
resource: ../../../harness/src/AgentBridge/Game/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
status: experimental
---

# Summary

The [studio profile](../../../harness/docs/studio.md) adds opaque part previews to the shared development harness. A failed hook installation disables loading. A changed stride, allocation order or draw contract can cause invalid GPU access. Check these first.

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

## Renderer and camera

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
| --- | --- | --- | --- | --- | --- |
| `StudioAssets.cs:Reserve` | `DeviceMeshInterleaved.Shared.BuildBuffers`, `RunningVertexBufferSize`, `RunningIndexBufferSize`, `IsBuilt` | harmony-prefix | `KSA/DeviceMeshInterleaved.cs` | crash | high |
| `StudioAssets.cs:PrepareMesh` | `DeviceMeshInterleaved` constructor, `Bind`, `VertexAllocation`, `IndexAllocation`, 32-byte XYZ normal UV and 4-byte index, `StagingPool.Dispose` waits | struct-layout | `KSA/DeviceMeshInterleaved.cs`, `Brutal.VulkanApi.Abstractions/StagingPool.cs` | crash | high |
| `Studio.cs:Submit` | `PartModelRenderer.UpdateRenderData`, `PartModel.Get`, `Template`, `ClearInstanceLists`, `AddInstance(PerInstanceData,IViewport,int)`, `Program.MainViewport` | harmony-prefix | `KSA/PartModelRenderer.cs`, `KSA/PartModel.cs`, `KSA/Program.cs` | wrong-draw | high |
| `Studio.cs:Position`, `StudioView.cs:Pose` | `Camera.OnFrame`, `PositionEcl`, `LocalRotation`, `LookAtRotation`, `GetFieldOfView`, `SetFieldOfView`, `Celestial.GetTerrainHeightFromDirCce`, `GetPositionEcl` | harmony-prefix | `KSA/Camera.cs`, `KSA/GameViewport.cs`, `KSA/Celestial.cs` | wrong-draw | high |
| `Studio.cs:Illuminate` | `Program.UpdateShaderData`, injected `_lightingData` and `_sunPositionEgo`, `UboLightingData.SunPositionRadius`, `SunColor`, `IViewport.ShaderSlot`, unit direct attenuation | harmony-postfix | `KSA/Program.cs`, `KSA/UboLightingData.cs`, `Core/Shaders/Mesh/MeshIndirect.frag` | wrong-draw | high |
| `Studio.cs:Stars,Shadows` | `GameSettings.ShowStars`, `ShowVesselInCascadeShadows`, `Program.RenderGame` | harmony-postfix | `KSA/GameSettings.cs`, `KSA/Program.cs` | silent-inert | high |
| `Studio.cs:Release` | `Program.Dispose` before renderer teardown, `Program.GetRenderer().Device.WaitIdle`, `BindlessTextures.TextureCount` | harmony-prefix | `KSA/Program.cs`, `RenderCore.Systems/BindlessTextureLibrary.cs` | crash | high |

# Watch signals

Check the rows above on changes to mesh atlases, glTF loading, texture streaming, bindless descriptors, render batching, camera transforms, shadow cascades or sunlight falloff.

# In-game acceptance

The studio scenario switches scenes, reloads a two-mesh pair, checks a quarter-strength Sun at 2 AU and releases the scene without changing the controlled vehicle. Inspect all six faces and both planetary and eclipse pictures. Compare identical camera poses with `shadows` on and off. Quit once with a scene still attached.

# Upgrade history

* [2026.12.7.6067](../builds/2026.12.7.6067.md) added studio. Release build and 608 harness checks passed. On Windows both shot lists, the studio scenario, repeated reloads, bad map recovery and clean shutdown passed.
