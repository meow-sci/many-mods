---
type: Touchpoint Map
title: shared game touchpoints
description: Game touchpoints of every source-shared module under shared/ and which mods compile each; the riskiest seam is ProjectedDecals' screen-space decal pass, which samples the g-buffer normals and the D32S8 scene depth after a scene resolve (Influenced: colour-only, before the blooms; graffiti: the final one, with depth) and compiles its GLSL against the game's live shader includes.
tags: [ksa, upgrade, shared, renderer, shaders, parts, iva, camera, ui, menu, input, profiler, lifecycle, runtime, thug-life]
resource: ../../../shared/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# Summary

`shared/` holds code compiled into several mods as source (`<Module>.props` imports). Separate projects under `libs/` may ship private DLLs per mod ([loader guidance](../../shared-code.md)). A
shared module has no release of its own: a break here is a break in every consumer, and a fix here must be
rebuilt and released by every consumer. Modules include **ProjectedDecals** (a Vulkan
pass after the scene resolve, runtime-compiled GLSL against `Content/Core/Shaders/Common/*`, g-buffer normals,
scene depth; fails loudly at shader compile, silently when the frame order, a target or a layout moves),
**ExternalCrew** (helmeted crew in open seats: Harmony on `ClearBuckets`, `IVASeat.UpdateSeatedRenderable`, `KittenRenderable.UpdateRenderData` with five private fields, the editor's mouse handler and private `PartCloner.Gather`; fails loudly at install, silently when the draw order or the kitten's animation fields move), **ThugLife** (its own pipeline in `RenderMainPass`, baked sample count and depth format, stock `UnlitMesh`
shaders), **IvaRendering** (clears `PartModelModule.Template.Internal`; goes inert or over-reveals silently),
**IvaCamera** (replaces the IVA controller through a protected setter and patches a private seat test),
**KsaAbstractions** (`HotkeyGuard` on `GameSettings.OnKeyAll`), **ModsMenu** (every multi-entry mod menu, a
postfix on `Program.DrawProgramMenusHook()` merging into StarMap's Mods menu), **GameProfiler**, **RadialMenu** (foreground ImGui wheel), **ConsoleUi** and **MediaLibrary** (console
style UI) and **RuntimeBootstrap** (no game coupling; .NET networking assemblies in StarMap's load contexts).

## Consumers

| Module | Compiled into (`.props` importers) | Also linked by tests |
|---|---|---|
| RadialMenu | `mods/conductor`, `mods/dance-party` | `mods/conductor/tests`, `mods/dance-party/tests` (standalone project) |
| SurfaceMarks | `mods/one-small-step/lib`, `mods/magic-legs` | Both test the private game-free library. |
| ProjectedDecals | `mods/one-small-step/lib` and `mods/magic-legs` (hook and texture cache), `mods/influenced`, `mods/unscience/graffiti.lib`, `mods/ooo-rovers-core/rovers/game` (`DecalPassHook.cs` only) | `mods/influenced/tests/Influenced.Tests` (`DecalAtlas.cs`) |
| ExternalCrew | `mods/wing-walker/lib`, `mods/ooo-rovers-core/rovers/game` | `mods/wing-walker/tests/WingWalker.Tests` (all of it, against KSA stubs) |
| ThugLife | `mods/unscience/thug-life.lib` (also built into the `thug-life/` development host through it), `mods/spacecat-spiff` | - |
| IvaRendering | `mods/floaty-mcfloatface`, `mods/unscience/ksa-abstractions.lib` | `mods/unscience/ksa-upgrade.tests` (`IvaForceRender.cs`) |
| IvaCamera | `mods/floaty-mcfloatface`, `mods/unscience/kitchen-sink.lib` | `mods/unscience/kitchen-sink.tests` |
| KsaAbstractions | `mods/influenced`, `mods/unscience/ksa-abstractions.lib`, `mods/wing-walker/lib` | - |
| GameProfiler | `mods/influenced`, `mods/purr2d2`, `mods/the-dish`, `mods/ooo-rovers-core/rovers/game` | - |
| VehicleRegistrar | `mods/trek-wars/VehicleRegistrar`, `mods/ooo-rovers-core` | [Fresh instance](../../../mods/trek-wars/docs/game-tests.md#registration) |
| MediaLibrary | `mods/influenced`, `mods/unscience/ksa-abstractions.lib` | byo-music, pebbles and Influenced tests link `SharedFileLibrary.cs` |
| RuntimeBootstrap | `mods/purr2d2`, `mods/unscience` (`Unscience.csproj`) | `mods/purr2d2/tests/runtime-bootstrap/` fixtures |
| ConsoleUi | `mods/blasto`, `mods/home2`, `mods/purrtty` (`purrTTY.GameMod.csproj`), `mods/sky-fawkes`, `mods/the-dish`, `mods/unscience/ksa-abstractions.lib` (its other libraries use it through `InternalsVisibleTo`) | - |
| ModsMenu | `mods/purr2d2`, `mods/purrtty` (`purrTTY.GameMod.csproj`), `mods/sky-fawkes`, `mods/unscience` (`Unscience.csproj`; development hosts `dont-stifle-me/`, `jplrepo/`), `mods/wobbly-windows` | `mods/wobbly-windows/tests/WobblyWindows.Checks.csproj` (compiles the mod sources) |

# Fast path

```sh
# from the repository root: every consumer of shared/ (never ManyMods.slnx in a parallel upgrade)
dotnet build mods/trek-wars/TrekWars.slnx -c Release                # VehicleRegistrar
dotnet build mods/influenced/Influenced.slnx -c Release
dotnet build mods/unscience/Unscience.slnx -c Release          # graffiti.lib, ksa-abstractions.lib, kitchen-sink.lib, thug-life.lib, ModsMenu, ConsoleUi, tests
dotnet build mods/floaty-mcfloatface/FloatyMcFloatface.slnx -c Release
dotnet build mods/wing-walker/WingWalker.slnx -c Release
dotnet build mods/spacecat-spiff/SpacecatSpiff.slnx -c Release   # ThugLife
dotnet build mods/purr2d2/Purr2D2.slnx -c Release
dotnet build mods/purrtty/purrTTY.slnx -c Release                 # ModsMenu, ConsoleUi
dotnet build mods/sky-fawkes/SkyFawkes.slnx -c Release             # ModsMenu, ConsoleUi
dotnet build mods/blasto/Blasto.slnx -c Release                    # ConsoleUi
dotnet build mods/home2/Home2.slnx -c Release                      # ConsoleUi
dotnet build mods/wobbly-windows/WobblyWindows.slnx -c Release     # ModsMenu

# game-free checks that link shared sources
dotnet run -c Release --project mods/influenced/tests/Influenced.Tests
dotnet run -c Release --no-build --project mods/unscience/kitchen-sink.tests/kitchen-sink.tests.csproj   # 47 IVA camera checks
dotnet run -c Release --no-build --project mods/unscience/ksa-upgrade.tests/ksa-upgrade.tests.csproj     # IvaForceRender fixture
python mods/purr2d2/tools/check_runtime_bootstrap.py --entry-assembly mods/purr2d2/bin/Release/net10.0/Purr2D2.dll

# what moved under the decal pass (compare with the previous tree)
for f in KSA/PrePassRenderer.cs KSA/PrePassData.cs KSA/OpaquePrePassData.cs KSA.Rendering/PbrMaterialRenderer.cs \
         KSA.Rendering/RenderTarget.cs KSA.Rendering/RenderImage.cs KSA.Rendering/ImageBarrierInfo.cs KSA/GridPass.cs; do
  cmp -s ../ksa-game-assemblies_prev/current/decomp/$f ../ksa-game-assemblies/current/decomp/$f || echo "changed $f"; done
rg -n 'ResolveAttachments\(|_sunbloomRenderer|PbrMaterialRenderer\.Render|PrePassRenderer\.Render' \
   ../ksa-game-assemblies/current/decomp/KSA/Program.cs        # RenderGame / RenderEditor frame order
for d in Common Lighting; do git diff --no-index --stat ../ksa-game-assemblies_prev/current/Content/Core/Shaders/$d \
                    ../ksa-game-assemblies/current/Content/Core/Shaders/$d; done
```

The decal GLSL is compiled by the game at run time, so a header change only shows in game. An ad hoc check
compiles it offline: a console project that links `shared/ProjectedDecals/DecalShaders.cs`, references
`Brutal.ShaderC` (+ Core, Interop, Strings, Memory) from the pinned dll folder, copies `shaderc_shared.dll` and
`SPIRV-Tools-shared.dll` from a game install, and calls `ShaderModuleUtils.FromString`'s compiler settings
(default include callbacks, debug name `<Content/Core/Shaders>/influenced_decal.vert|frag`, Vulkan 1.4,
SPIR-V 1.6, with and without `RAY_QUERIES_SUPPORTED`). Point it at the new and old `Content/Core/Shaders`.
It is not in the repository yet.

# Touchpoints

## SurfaceMarks

Magic Legs and One Small Step each compile the same renderer. See the [detailed targets](one-small-step.md#frame-pass-order) and [joint tests](../../../mods/magic-legs/docs/game-tests.md#terrain-contacts-with-all-three-mods).

| Source | KSA target | Failure signal |
|---|---|---|
| MarkLayer, PrintRenderer | RenderTarget.ResolveAttachments, MainViewport, depth/stencil and colour formats, ResourceFrameIndex, Program.Dispose | missing marks, double draw or stale GPU resources |
| PrintShaders | Common/Camera.glsl, sun position, depth reconstruction, terrain stencil, bindless texture and instance layout, EyeLow.w enables deeper relief for EVA impacts on all bodies and vehicle marks on `Luna` only (absolute tile ID ≥ 12) | marks on craft, faint impact marks, shifted relief or validation errors |
| MarkLayer | UncompressedSave.Write and ApplyLoaded, save directory and Celestial.Id, CPU and GPU profiler rows | lost history or mixed layers |

The private libs/SurfaceMarks project has no game references. Rovers Core uses its contact policy and variation functions with its own renderer.
Blasto uses its site seeds and grid cells with the [native terrain pipeline](blasto.md). Check each mod's private library path after a loader upgrade.

## Vehicle saves (VehicleRegistrar)

Check that StarMap discovers public inherited BeforeMain hooks on entry classes and applies the
instance override to `Constants.DocumentsFolderPath` before invoking them. Verify that
`VehicleSaves.SaveFolderPath` still uses the `Vehicles` child and `Program` calls
`VehicleSaves.OnApplicationStart` afterward. Confirm `SaveMetaData.FromDirectory` and the name
used by `UncompressedVehicleSave` for first-install conflict checks. Verify that `VehicleLaunchMenu`
still lists the resulting design. Updates compare raw file bytes. Run the [registration test](../../../mods/trek-wars/docs/game-tests.md#registration).
Check first install, replacement of stale files at the registered path, unchanged timestamps on matching files, and isolation of designs in other folders.
For [rover templates](ooo-rovers-core.md#native-ready-made-design-registration), check that KSA still indexes each
pack-prefixed folder by its unprefixed metadata name. Run `native-rover-templates` with both rover packages.

## Renderer (ProjectedDecals: pass seam, targets, formats)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ProjectedDecals/DecalPassHook.cs:Apply` | `RenderTarget.ResolveAttachments(CommandBuffer inCmdBuffer, bool inResolveDepth)` postfix; parameter names are Harmony dependencies | harmony-postfix | `KSA.Rendering/RenderTarget.cs` | patch-install | high |
| `ProjectedDecals/DecalPassHook.cs` (filters) | Runs when `inResolveDepth != Program.EditorFlag`, `__instance == Program.OffscreenTarget`, `Program.RenderedViewport == Program.MainViewport`: flight's colour-only resolve after the translucent passes and before underwater and `_sunbloomRenderer`/overall bloom; the editor's single resolve with depth before its blooms | lifecycle | `KSA/Program.cs` (`RenderGame`, `RenderEditor`, `RenderViewport`) | wrong-draw | high |
| `mods/unscience/graffiti.lib/GraffitiPatches.cs` (not `DecalPassHook`) | Graffiti's own `ResolveAttachments` postfix records only when `inResolveDepth`: in flight the final resolve after the blooms, `SingleToMultisamplePass`, orbit lines and gizmos, just before `GridPass.Run`; never in the editor. Same `DecalRenderer`, so every other row here applies to graffiti too | lifecycle | `KSA/Program.cs` (`RenderGame`), `KSA/GridPass.cs` | wrong-draw | high |
| `ProjectedDecals/DecalRenderer.cs:RecordPass` | `PrePassRenderer.OpaquePrePassData.NormalTextureForSampling` (g-buffer normals since 6006/6035: the opaque pre-pass's own target 0, A2R10G10B10, single-sample resolve, left `SampledReadVfc`); read every frame because `PrePassRenderer.Rebuild` replaces it | typed-call | `KSA/PrePassRenderer.cs`, `KSA/PrePassData.cs`, `KSA/OpaquePrePassData.cs` (`_opaqueColorFormats`) | compile | high |
| `ProjectedDecals/DecalRenderer.cs:RecordPass`, `UpdateDepthDescriptor` | `Program.OffscreenTarget.DepthImage` (`D32SFloatS8UInt` since 6035, default `ImageView` depth-only), `ColorImage` (`Program.Instance.ColorFormat`, B10G11R11), `Extent`; `ImageBarrierInfo.Presets.DepthSampledReadF` (normalised to `DepthStencilReadOnlyOptimal` with stencil), `SampledReadF`, `ColorAttachmentReadWrite`; `BarrierBatch` | pipeline-format | `KSA/Program.cs` (renderer ctor depth format), `KSA.Rendering/RenderImage.cs` (`CreateTexture`, `NormalizeState`), `KSA.Rendering/ImageBarrierInfo.cs`, `KSA/GridPass.cs` (same pattern) | validation-error | high |
| `ProjectedDecals/DecalRenderer.cs` (pipeline) | Dynamic rendering, one colour attachment, no depth attachment; `Presets.Rasterization.Fill.CullFront`, `RenderingPresets.ReverseZDepthStencil.NoDepthTest`, `BlendColorAlphaOver`; reverse-Z (depth 0 = far, stars at 0 since 6040) | pipeline-format | `KSA/RenderingPresets.cs`, `Brutal.VulkanApi.Abstractions/Presets.cs` | wrong-draw | medium |
| `ProjectedDecals/DecalRenderer.cs` (layout) | Sets: 0 `GlobalShaderBindings.DescriptorSet(MainViewport.ShaderSlot)`, 1 own (depth, normals), 2 `Program.Instance.BindlessTextures`, 3 CSM (dynamic offset), 4 light system, 5 `AmbientOcclusionRenderer.GetDescriptorSet()`; specialization constant 10 = CSM filter; the same sets `PbrMaterialRenderer` binds | descriptor-layout | `KSA/GlobalShaderBindings.cs`, `KSA.Rendering/PbrMaterialRenderer.cs`, `KSA/AmbientOcclusionRenderer.cs`, CSM and light-system renderers | crash | high |
| `ProjectedDecals/DecalTextureCache.cs` | `BindlessTextureLibrary.AddTexture/FreeTexture`, `TextureLoader`, KTX upload | typed-call | `RenderCore.Systems/BindlessTextureLibrary.cs`, `Brutal.TextureApi/` | compile | low |
| `ProjectedDecals/PartRaycast.cs` | `Part.RayCastEgo(...)` (sub-parts only), `Cursor.GetEgoRay(IViewport)` | typed-call | `KSA/Part.cs`, `KSA/Cursor.cs` | silent-inert | medium |

## Shaders (ProjectedDecals)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ProjectedDecals/DecalRenderer.cs` (compile) | `ShaderModuleUtils.FromString`; include root found through `ModLibrary.Get<ShaderReference>("GridFrag").ModPath` | content-id | `RenderCore/ShaderModuleUtils.cs`, `Content/Core/DefaultAssets.xml` (`GridFrag`) | silent-inert | high |
| `ProjectedDecals/DecalShaders.cs` | `#include` of `Common/Camera.glsl` (pulls `Global.glsl`: camera, lighting `sunPosition`, `sunColor`, `occlusionColor`, `planetColor`), `Common/TextureSet.glsl` (`SET_TEXTURE` 2), `Common/Lighting.glsl` (`getPBRLightingAmbient` 12-arg overload; pulls `Lighting/ScreenSpaceShadows.glsl`, `GetScreenSpaceShadow`, since 6121), `Lighting/PunctualLighting.glsl`, `Lighting/CascadedShadows.glsl` (`FRAGMENT_SHADER` defined: its cascade dither and disk rotation come from `gl_FragCoord`; it must take no screen derivatives), `Common/CelestialShadows.glsl` | shader-include | `Content/Core/Shaders/Common/`, `Content/Core/Shaders/Lighting/` | silent-inert | high |
| `ProjectedDecals/DecalShaders.cs` (lighting parity) | Mirrors `PbrMaterial.frag` (deferred since 6042) and its shadow pre-pass `PbrMaterialShadowPrePass.frag` (`min(CSM, screen space shadow)` x screen cloud shadows x celestial shadow), computed inline because the editor runs no shadow pre-pass; normal decode `(n * 2 - 1)` of `EncodeNormal` | shader-anchor | `Content/Core/Shaders/PbrMaterial.frag`, `PbrMaterialShadowPrePass.frag`, `Common/GBuffer.glsl` | wrong-draw | high |

## Renderer (ThugLife: main-pass quad)

Lifted from unscience's `thug-life.lib` (2026-12-11); each consumer installs the postfix under its own Harmony id
and draws only its own entries.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ThugLife/ThugLifeRenderPatches.cs:Apply` | `SuperMeshRenderSystem.RenderMainPass` postfix by `nameof` (runs once per rendered viewport: main, crew portraits, reflection probes; binds the `CommandBuffer commandBuffer` parameter by name) | harmony-postfix | `KSA/SuperMeshRenderSystem.cs`, `KSA/Program.cs` (`RenderViewport`) | patch-install | medium |
| `ThugLife/ThugLifeRenderPatches.cs:BeforeGameDispose` | `Program.Dispose()` (declared override) prefix: `JobSystems.WaitAll()`, `Program.GetRenderer().Device.WaitIdle()`, then frees this copy's GPU objects; StarMap unloads mods after the device is gone, and freeing them then is an access violation | harmony-prefix | `KSA/Program.cs` (`Dispose`) | patch-install / crash on exit | medium |
| `ThugLife/ThugLifeQuadRenderer.cs` (pipeline) | Own Vulkan pipeline via `Program.OffscreenTarget.SetupGraphicsPipeline` (dynamic rendering; samples and D32S8 depth baked; guarded per draw by `Program.RenderedViewport.OffscreenTarget.Samples` / `DepthFormat`); `RenderingPresets.ReverseZDepthStencil.DepthTestWrite`, `Presets.BlendState.BlendColorAlpha`, `Renderer.DynamicStateInfo` / `ViewportState`; `SimpleVkTexture`, `VkUtils.UploadBufferToImage` / `StageAndUploadToBuffer` | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `KSA/RenderingPresets.cs`, `KSA/Program.cs`, `RenderCore/SimpleVkTexture.cs` | wrong-draw | high |
| `ThugLife/ThugLifeQuadRenderer.cs:RecordDraw` | `Program.GetRenderCamera()`, `Camera.MVP.viewProjection`, `Program.SetViewport(cmd)`; skips `ViewportType.ReflectionProbe` when `camera.Following` is the wearer (6016); `Vehicle.GetMatrixAsmb2Ego(Camera)`, `Part.PositionEgo`, `Part.Asmb2Ego` | typed-call | `KSA/Program.cs`, `KSA/Camera.cs`, `KSA/Vehicle.cs`, `KSA/Part.cs` | wrong-draw | medium |
| `ThugLife/ThugLifeQuadRenderer.cs:BuildPipeline` | `UnlitMeshVert` / `UnlitMeshFrag` via `ModLibrary.Get<ShaderReference>` (fragment writes alpha 1: transparency is geometry); vertex layout position + UV, push constant one `float4x4` | content-id | `Content/Core/DefaultAssets.xml`, `Content/Core/Shaders/Mesh/UnlitMesh.*` | crash | medium |
| `ThugLife/KittenGlassesPreset.cs` | `KittenEva` (`IsKitten`), `PartTree.Root` as the anchor (the MMU backpack the pose is tuned in); `OffscreenPoint`: `Program.GetMainCamera()`, `Camera.EgoToClip(float3)` (clip space, row vectors) | typed-call | `KSA/KittenEva.cs`, `KSA/PartTree.cs`, `KSA/Camera.cs` | wrong-draw | low |

## IVA and crew (ExternalCrew)

The full rows, with the history of each target, are Wing Walker's ([wing-walker](wing-walker.md), "Renderer" and "IVA and crew");
the module was lifted out of it on 2026-12-16. A break shows in both consumers: Wing Walker's `riders`, `editor`, `probe`
scenarios and OutOfOptions' `open-seats`.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ExternalCrew/ExternalCrewPatches.Rendering.cs:AfterClearBuckets` | `SuperMeshRenderSystem.ClearBuckets(IViewport)` postfix; `Program.VehiclesInFrame`, `ControlledVehicle`, `Editor`, `RenderedViewport`, `ReceivesVesselReflectionProbe`; `IVASeat.UpdateSeatedRenderable(IViewport, int, double, in double4x4, bool)`; `ViewportType.ReflectionProbe` faces skip the camera's followed vessel | harmony-postfix, typed-call | `KSA/SuperMeshRenderSystem.cs`, `KSA/Program.cs`, `KSA/IVASeat.cs`, `KSA.Rendering/VesselReflectionProbe.cs` | patch-install / silent-inert (no crew outside the controlled craft) / double draw if stock starts drawing them | high |
| `ExternalCrew/ExternalCrewPatches.cs:Apply` (`BeginSeat` / `FinishSeat`) | `IVASeat.UpdateSeatedRenderable` prefix + finalizer by exact `Type[]` incl. `bool` | harmony-prefix | `KSA/IVASeat.cs` | patch-install | high |
| `ExternalCrew/ExternalCrewPatches.Appearance.cs` | `KittenRenderable.UpdateRenderData(IViewport, int, double, float4x4, double3, double3, in LocomotionState, in KittenAnimInputs)` prefix + finalizer; private `_characterAvatar`, `_catEarAnim`, `_catConditionAnim`, `_seatedIdleAnim`, `_groundIdleAnim` (checked by name and type); `CharacterAvatar.Attachments.Helmet`, `StaticMeshRenderable.Visible`, `CatEarAnim.ExpressionWeight`, `CatConditionAnim.PoseEars`, `KittenRenderable.HideHead` | harmony-prefix, field-injector, typed-call | `KSA/KittenRenderable.cs`, `KSA/CharacterAvatar.cs`, `KSA/CatEarAnim.cs` | patch-install / silent (bare head in space, helmet in own view) | high |
| `ExternalCrew/ExternalCrewPatches.Editor.cs` | `VehicleEditor.OnMouseButton(GlfwWindow, GlfwMouseButton, GlfwButtonAction, GlfwModifier)` prefix + postfix, private static `PartCloner.Gather(Part, uint)` prefix by name; `Vehicle.SetSeatCrew`, `VehicleEditor.SyncHistoryBeforeEditFor` / `MarkHistoryStepFor` | harmony-prefix, harmony-postfix, reflection | `KSA/VehicleEditor.cs`, `KSA/PartCloner.cs`, `KSA/Vehicle.cs` | patch-install / silent (a kitten in two seats after a copy) | medium |

## Parts and IVA (IvaRendering)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `IvaRendering/IvaForceRender.cs:Patch` | `PartModel(PartModelModule.Template)` constructor (protected) postfix | harmony-postfix | `KSA/PartModel.cs` | patch-install | medium |
| `IvaRendering/IvaForceRender.cs` | `PartModel.Instances`, `PartModel.Template`, `PartModelModule.Template.Internal` (cleared), `RayTracing == RaytracingMode.ShadowProxy` (left alone) | typed-call | `KSA/PartModel.cs`, `KSA/PartModelModule.cs` | silent-inert | medium |
| `IvaRendering/VehicleInteriorRender.cs:Patch` | `PartTree.UpdateRenderData`, `PartTree.ComposeRenderData` prefix + finalizer (by `nameof`, single overloads) | harmony-prefix | `KSA/PartTree.cs`, `KSA/VehicleEditor.cs` (`ComposeRenderData` caller) | patch-install | medium |
| both | Readers of `Template.Internal`: `PartTreeRenderData.Compose` (`!Internal \|\| interiors`), `AeroVoxelSourceGatherer.GatherPartMeshes` (6005, debug "Part Meshes" source only; since 6121 a part whose only models are internal falls back to its colliders there) | typed-call | `KSA/PartTreeRenderData.cs`, `KSA/AeroVoxelSourceGatherer.cs`, every `rg 'Template.Internal\|\.Internal\b'` hit | wrong-draw | medium |

## Camera and IVA (IvaCamera)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `IvaCamera/IvaCameraUnlock.cs:Apply` | `GameViewport.IvaController` protected setter via `AccessTools.PropertySetter` | reflection-string | `KSA/GameViewport.cs` | patch-install | high |
| `IvaCamera/IvaCameraUnlock.cs:Apply` | `IVASeat.IsCameraInThisSeat(IViewport)` (private) postfix | reflection-string | `KSA/IVASeat.cs` | silent-inert | high |
| `IvaCamera/UnlockedIvaController.cs` | `IVAController(Camera, string)` subclass: `Seat`, `LastFollowing`, `LastLocalRotation`, `LastFollowingAsmb2Cce`, `LastCursorDiffs`, `SwitchThisFrame`, input overrides; `FlyController` on the same camera; `Vehicle.Body2Cce`, `Program.InputViewport` | subclass | `KSA/IVAController.cs`, `RenderCore.Input.Controllers/FlyController.cs`, `KSA/Vehicle.cs` | wrong-draw | medium |

## Input (KsaAbstractions)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `KsaAbstractions/HotkeyGuard.cs:Patch` | `GameSettings.OnKeyAll(GlfwKeyEvent)` prefix with `ref bool __result`; swallows keys while `ImGui.GetIO().WantTextInput` and `!Program.ConsoleWindow.IsOpen` | harmony-prefix | `KSA/GameSettings.cs`, `KSA/Program.cs` (`OnKey` order; 5972 added a kFS typing gate after `OnKeyAll`) | patch-install | medium |
| `KsaAbstractions/ISubmod.cs`, `SubmodUI.cs` | ImGui only | imgui | `Brutal.ImGuiApi/` | compile | low |

## UI (ConsoleUi)

Rows, sections, drag wells, wide text and picker rows, filterable dropdowns, modal dialogs and buttons over the
game's console style; the consumer
draws the shell (`ConsoleStyle.BeginWindow` ... `EndWindow`) itself.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ConsoleUi/ConsoleUi.cs` (rows) | `ConsoleWidgets.BeginRow/EndRow`, `RowHovered`, `RowControlWidth`, `Checkbox`, `ValueText`, `SliderInt` (true while dragged), `BeginComboControl/EndComboControl` (width from `RowControlWidth` or `ContentAvailWidth`), `ColorEdit3`, `RegionHeader`, `WrappedTooltip`, `ItemTooltip`, `Button`/`PrimaryButton`/`PositiveButton`/`DangerButton(label, id, size)`, `ButtonHeight`, `RowLabelInsetPx`, `MinRowGapPx`, `ComboTextPaddingPx` | typed-call | `KSA/ConsoleWidgets.cs` | compile | low |
| `ConsoleUi/ConsoleUi.cs:BeginWell`, `EndWell`, `TextField` | Copies the private well of `ConsoleWidgets.DragFloat` (`DrawControlWell`, `BeginHostedControl`: inset fill, frame, top highlight; transparent native frame and text) round a native `ImGui.DragFloat/DragInt/InputText` with its own speed; `ImGui.Internal.TempInputIsActive` shows the typed text; colours `ConsoleStyle.InsetU32`, `FrameU32`, `TextMutedU32`, `TopHighlightU32`, `TextPrimaryU32`, `Transparent`; `FrameRoundingPx`, `BezelInsetPx`, `WindowBorderThicknessPx`, `ScaledFramePaddingPx`, `PushValueFont` | imgui | `KSA/ConsoleWidgets.cs` (`DrawControlWell`, `BeginHostedControl`, `DrawHostedValueText`) | wrong-draw (a well that no longer matches the game's) | low |
| `ConsoleUi/ConsoleUi.cs:BeginWideRow` | Mirrors `ConsoleWidgets.BeginRowCore` (label a third of `ContentAvailWidth`, `RowHoverWashU32`, `PushLabelFont`, `TextLabelU32`) without opening a ConsoleWidgets row, so the next control fills the rest of the line | imgui | `KSA/ConsoleWidgets.cs` (`BeginRowCore`, `EndRow`) | wrong-draw | low |
| `ConsoleUi/ConsoleUi.Rows.cs` | `ConsoleWidgets.Segmented(id, names, index)` (returns the clicked index or -1; leaves the cursor at its lower edge, no item spacing), `SliderFloat(id, ref v, min, max, text, widest, pending)`, `InputWell(min, size)`, `SwatchInsetPx`, `ButtonWidth`; `ConsoleStyle.PushLabelFont/PushValueFont/PopFont` | typed-call | `KSA/ConsoleWidgets.cs` (`Segmented`, `SliderFloat`, `InputWell`) | compile; wrong-draw (doubled or missing gaps when the cursor rule changes) | low |
| `ConsoleUi/ConsoleFilterCombo.cs` | `ConsoleWidgets.BeginComboControl/EndComboControl` (a native `BeginCombo` popup under the game's box; skipped when `Style.Alpha` < 1), `RowControlWidth`, `ComboTextPaddingPx`; `ImGui.SetNextWindowSizeConstraints` consumed by that `BeginCombo`; `ImGuiConfigFlags.ViewportsEnable` (a popup past the main viewport becomes an OS window) | imgui | `KSA/ConsoleWidgets.cs` (`BeginComboControl`), `KSA/Program.cs` (ImGui config flags) | wrong-draw (popup narrower than its box), silent-inert (filter without the keyboard) | medium |
| `ConsoleUi/ConsoleModal.cs` | `ConsoleStyle.BeginModal(id, title, signature, size)`/`EndModal`, `BeginBody/EndBody`, `BeginFooter/EndFooter`, `FooterRightAlign`, `TitlebarHeight`, `FooterHeight` | typed-call | `KSA/ConsoleStyle.cs` (`BeginModal`) | compile | low |
| `ConsoleUi/ConsoleWindowFit.cs` | The size and `ImGuiCond` passed into `ConsoleStyle.BeginWindow` (which hands them to `SetNextWindowSize` after `ConstrainNextWindowToScreen`); the body child's height from `ImGui.GetWindowHeight` and its content from `GetCursorPosY` (window-local, scroll included) plus `Style.WindowPadding.Y` | imgui | `KSA/ConsoleStyle.cs` (`BeginWindowCore`, `BeginBody`) | wrong-draw (a window too short or too tall for its tab) | low |
| `ConsoleUi/ConsoleUi.cs:CloseButton` | The shell's close X from `ConsoleStyle.CurrentLayout` (title strip) less `TitlebarHorizontalPaddingPx` and `CloseButtonSizePx` | imgui | `KSA/ConsoleStyle.cs` (`BeginWindowCore`, `DrawCloseButton`) | silent-inert (a harness click misses) | low |

## UI (RadialMenu)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `RadialMenu/RadialMenu.ImGui.cs` | Main viewport, mouse position and clicks, window bounds, foreground draw list, concave polygons, optional ImColor8 indicator circles, text measurement and wrapping | imgui | Brutal.ImGuiApi | wrong-draw, missed clicks | medium |

Run Dance Party's `hud` scenario at 960 by 540 to verify pointer navigation, icons and captions across F2. Conductor's `wheel` scenario verifies half-size targets and suspension with F2. Each consumer supplies its own draw hook and game input interception.

## Instance files (ModData)

`ModDataDirectory` uses only the filesystem and MediaLibrary's `SharedFileLibrary`. The consuming mod supplies the active instance path and owns its game touchpoint.

## UI (MediaLibrary)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `MediaLibrary/LibraryFileBrowser.cs` | `ConsoleStyle.BeginWindow(id, title, signature, ref open, initialSize, flags)` (no-collapse overload), `BeginBody/EndBody`, `BeginFooter/EndFooter`, `ConsoleWidgets.*`; own `SetNextWindowSizeConstraints` (kept by the 6053 pre-`Begin` clamp) | imgui | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs` | compile | low |
| `MediaLibrary/SharedFileLibrary.cs` | none (filesystem only) | typed-call | - | compile | low |

## Menus (ModsMenu)

StarMap 0.5.4's `IModMenuService.AddModMenuItem` adds only a plain item to its Mods menu, so a mod with several
entries draws `Mods > <Mod> > entries` through this module; one-action mods (floaty-mcfloatface, influenced,
wing-walker) use the service instead and are not listed here.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ModsMenu/ModsMenu.cs:Install` | `Program.DrawProgramMenusHook()` (public, instance, empty; `AccessTools.Method(..., Type.EmptyTypes)`, throws `MissingMethodException` if gone or static) postfix under the consumer's Harmony id; called inside every menu bar after the game's own menus (main window first, then camera windows) | harmony-postfix | `KSA/Program.cs` (`DrawMenuBar`, the `DrawProgramMenusHook()` call site) | patch-install | medium |
| `ModsMenu/ModsMenu.cs:AfterProgramMenus` | Merges into StarMap's `Mods` menu (`ImGui.BeginMenu(new ImString("Mods"))` from a prefix on the same hook, drawn only when an item is registered): Dear ImGui appends to a menu begun under the same label in the same window; the label must stay `"Mods"` | lifecycle | `repos/starmap` `StarMap.Core/UI/ModMenu.cs` | wrong-draw (a second Mods menu) | medium |
| `ModsMenu/ModsMenu.cs:AfterProgramMenus` | `ImGuiHelper.BeginMenu(ImString, bool)` for the Mods and mod headers (pins the popup to the bar's viewport, caps its height); `Program.HoveredViewport` as `IGameViewportLifecycle.SetMenuBarInUse(true)` while Mods is open (what the game's own menus do; else an auto-hiding bar closes under the pointer) | typed-call | `KSA/ImGuiHelper.cs`, `KSA/IGameViewportLifecycle.cs`, `KSA/Program.cs` (`HoveredViewport`, `DrawMenuBar`) | silent-inert | low |
| `ModsMenu/ModsMenu.cs` (test state) | `ImGui.GetFrameCount()`, `ImGui.GetItemRectMin/Max()` after each header (`ModsHeader`, `ModHeader`, `HeaderFrame`, `OpenFrame`, read by wobbly-windows' `wobble.state` and unscience's `unscience.menu`) | imgui | `Brutal.ImGuiApi/ImGui.cs` | silent-inert | low |

## Profiler (GameProfiler)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `GameProfiler/ProfilerRows.cs` | `Profiler.GetOrRegisterTag(string)`, `Profiler.MainThread.IsActive/Begin/End`, `Profiler.Gpu.IsActive/Begin(tag, CommandBuffer)/End`; `CpuProfiler` gates Begin/End on `_frameInitialized` since 6007 | typed-call | `KSA/Profiler.cs`, `KSA/CpuProfiler.cs`, `KSA/GpuProfiler.cs` | silent-inert | low |

## Lifecycle (RuntimeBootstrap)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `RuntimeBootstrap/RuntimeBootstrap.cs` | No game API. `[ModuleInitializer]` preloads `System.Net.Primitives`/`System.Net.Sockets` into `AssemblyLoadContext.Default`; the report reads consumer TypeRefs. Depends on StarMap's load-context order and the .NET runtime the game ships | lifecycle | `repos/starmap` (`ModAssemblyLoadContext`), game folder runtime files | silent-inert | low |

# Watch signals

Open this map when the changelog or diff shows any of:

* Renderer words: pre-pass, g-buffer, deferred, depth format, stencil, MSAA, resolve, bloom, sun glare,
  underwater, render target, dynamic rendering, descriptor, bindless, SSAO, shadows (CSM, cloud, celestial),
  reflection probe, stars. Changed `KSA/PrePassRenderer.cs`, `KSA/*PrePassData.cs`, `KSA.Rendering/PbrMaterialRenderer.cs`,
  `KSA.Rendering/RenderTarget.cs`, `KSA.Rendering/RenderImage.cs`, `KSA/GridPass.cs`, `KSA/Program.cs`
  (`RenderGame`, `RenderEditor`, renderer construction).
* Any change under `Content/Core/Shaders/Common/` or `Content/Core/Shaders/Lighting/`, or to `PbrMaterial.frag`, `PbrMaterialShadowPrePass.frag`,
  `GBuffer.glsl`; `GridFrag` in `DefaultAssets.xml`. For ThugLife: `UnlitMesh.*`, `SuperMeshRenderSystem.RenderMainPass`,
  viewport types, the kitten's part tree (a new EVA root part moves the sunglasses).
* Parts and IVA: interiors, IVA, internal, portraits, `PartModel`, `PartTreeRenderData`, `PartTree` compose,
  aero voxels; `KSA/IVASeat.cs`, `KSA/IVAController.cs`, `KSA/GameViewport.cs`.
* Input and UI: key dispatch, text input, `GameSettings.OnKeyAll`, `ConsoleStyle`/`ConsoleWidgets`, profiler;
  the menu bar (`DrawMenuBar`, `DrawProgramMenusHook`, `ImGuiHelper.BeginMenu`, `SetMenuBarInUse`) for ModsMenu.
* A new StarMap release or a .NET runtime change (RuntimeBootstrap); a StarMap change to its Mods menu (label,
  hook, or a submenu API that would let ModsMenu go) for ModsMenu.

# In-game acceptance

No harness scenario belongs to `shared/`; the consumers' scenarios cover it.

* ConsoleUi: blasto `window` (one picture per tab), home2 `window` (pressed with a pointer), sky-fawkes `settings-window`, purrtty `dialogs`, unscience
  `pages` (a picture of every page) and `dropdowns` (the filterable dropdown, asserted step by step). Rows line
  up with the game's Settings window, drag wells show their value right-aligned and type on double-click, the
  wide rows' text boxes take typing.

* ProjectedDecals: Influenced `run branding`, `lighting`, `backlit`, `editor`, `editor-place`, `scaled-parts`;
  unscience Graffiti placement. Logos and graffiti shade like the hull, smooth on curved parts; dark after
  sunset; under the sun glare; never on stars or sky; MSAA on and off; no `decal pass error`, no shader compile
  line, no Vulkan validation error about image layout or aspect.
* ThugLife: unscience `thug-life` (kitten and capsule pairs drawn, no target mismatch; pictures of the face and
  the portrait); MSAA changed in session stops drawing with one log line.
* IvaRendering: unscience Kitchen Sink "Always Render IVA Interiors" and Floaty's pod: interiors visible from
  outside in flight and the editor, lit like the hull, no cabins darkened, flags restored when switched off.
* IvaCamera: Floaty `cabin` scenario, Kitchen Sink IVA camera unlock: fly out of the seat, head visible,
  return to seat.
* KsaAbstractions: typing in a mod text field fires no game hotkey; the console still opens.
* GameProfiler: Influenced and purr2d2 `game-profiler` scenario rows appear with the profiler open.
* RuntimeBootstrap: purr2d2 and unscience log `Runtime networking: ready`.
* ModsMenu: wobbly-windows `menu` and unscience `menu` (read the header rects the module records), sky-fawkes
  `mods-menu` (also with the menu bar set to hide itself); by hand, Mods > purr2d2 and Mods > purrTTY open and their entries work.

# Upgrade history

* **2026.12.16.6121** (from 2026.12.7.6067, [build record](../builds/2026.12.16.6121.md)): no compile break; one visual
  gap. Part lighting now takes the darker of the cascades and the new screen space shadows
  (`GetScreenSpaceShadow(gl_FragCoord)`), and the cascade choice is dithered per pixel under `FRAGMENT_SHADER`.
  `DecalShaders` had neither, so a logo or graffiti would have stayed lit inside a hull's contact shadow: it now does
  both. Verified: the shader compiled with the game's shaderc and validated; in game (Windows, 2026-12-24) through
  Influenced: `lighting`, `branding` and `backlit` on `low` and on `high` (MSAA x2, SSAO, screen space shadows
  Medium), `editor` and `scaled-parts` too, pictures looked at: logos darken with the hull, no speckle or stripes.
  Graffiti by hand on `high` (unscience's review): lit and shadowed right on a hull, grass and sand. ExternalCrew,
  ThugLife, IvaRendering and IvaCamera are checked with their consumers (see those maps).
* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md)): one compile break,
  `DecalRenderer` read the removed `OpaquePrePassData.Target`; it now reads
  `OpaquePrePassData.NormalTextureForSampling`, the g-buffer normal target, every frame. The depth descriptor
  now names `DepthStencilReadOnlyOptimal` for the new D32S8 depth (depth-only default view per 6035). Frame order
  unchanged: decals still draw on the deferred-lit colour before the blooms. Decal lighting re-checked against
  `PbrMaterial.frag`; comments and README updated. IvaRendering: the 6005 aero voxeliser also reads
  `Template.Internal` (debug source only). IvaCamera, HotkeyGuard, MediaLibrary, GameProfiler, RuntimeBootstrap:
  no change. Verified: Release builds of influenced, unscience (graffiti, ksa-abstractions, kitchen-sink,
  Unscience), floaty-mcfloatface, wing-walker lib, purr2d2; decal GLSL compiled offline against the new
  includes (ad hoc); Influenced.Tests 22/22; kitchen-sink.tests (47 IVA camera checks); runtime bootstrap 19
  cases. In game (Windows, 2026-12-11), ProjectedDecals through Influenced only: harness profile `low` (no MSAA,
  no SSAO) smoke 12/12, branding 104/104, lighting 48/48, backlit 25/25, editor 153/153, editor-place 104/104, scaled-parts 23/23, saves 37/37, window 46/46, game-profiler 74/74; profile `high` (MSAA x2, SSAO) with `vesselCubemapReflections = true`: branding,
  lighting, backlit, scaled-parts, editor all passed. Pictures match the 5949 runs of 2026-12-09: logos smooth
  and with panel ribs on curved parts, dark with the hull at dusk and night and when backlit, under the glare;
  no error lines in the game log or stdout (the game runs without Vulkan validation layers). Graffiti's hook is
  its own (`GraffitiPatches`, final resolve with depth), a pre-existing difference now recorded in a row.
  Not run in game: graffiti, IvaRendering, IvaCamera (their consumers' lanes).
