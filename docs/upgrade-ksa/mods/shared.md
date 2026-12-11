---
type: Touchpoint Map
title: shared game touchpoints
description: Game touchpoints of every source-shared module under shared/ and which mods compile each; the riskiest seam is ProjectedDecals' screen-space decal pass, which samples the g-buffer normals and the D32S8 scene depth after a scene resolve (Influenced: colour-only, before the blooms; graffiti: the final one, with depth) and compiles its GLSL against the game's live shader includes.
tags: [ksa, upgrade, shared, renderer, shaders, parts, iva, camera, ui, input, profiler, lifecycle, runtime]
resource: ../../../shared/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# Summary

`shared/` holds code compiled into several mods as source (`<Module>.props` imports, never a shared DLL). A
shared module has no release of its own: a break here is a break in every consumer, and a fix here must be
rebuilt and released by every consumer. Seven modules, from riskiest to safest: **ProjectedDecals** (a Vulkan
pass after the scene resolve, runtime-compiled GLSL against `Content/Core/Shaders/Common/*`, g-buffer normals,
scene depth; fails loudly at shader compile, silently when the frame order, a target or a layout moves),
**IvaRendering** (clears `PartModelModule.Template.Internal`; goes inert or over-reveals silently),
**IvaCamera** (replaces the IVA controller through a protected setter and patches a private seat test),
**KsaAbstractions** (`HotkeyGuard` on `GameSettings.OnKeyAll`), **GameProfiler**, **MediaLibrary** (console
style UI) and **RuntimeBootstrap** (no game coupling; .NET networking assemblies in StarMap's load contexts).

## Consumers

| Module | Compiled into (`.props` importers) | Also linked by tests |
|---|---|---|
| ProjectedDecals | `mods/influenced`, `mods/unscience/graffiti.lib` | `mods/influenced/tests/Influenced.Tests` (`DecalAtlas.cs`) |
| IvaRendering | `mods/floaty-mcfloatface`, `mods/unscience/ksa-abstractions.lib` | `mods/unscience/ksa-upgrade.tests` (`IvaForceRender.cs`) |
| IvaCamera | `mods/floaty-mcfloatface`, `mods/unscience/kitchen-sink.lib` | `mods/unscience/kitchen-sink.tests` |
| KsaAbstractions | `mods/influenced`, `mods/unscience/ksa-abstractions.lib`, `mods/wing-walker/lib` | - |
| GameProfiler | `mods/influenced` | - |
| MediaLibrary | `mods/influenced`, `mods/unscience/ksa-abstractions.lib` | byo-music, pebbles and Influenced tests link `SharedFileLibrary.cs` |
| RuntimeBootstrap | `mods/purr2d2`, `mods/unscience` (`Unscience.csproj`) | `mods/purr2d2/tests/runtime-bootstrap/` fixtures |

# Fast path

```sh
# from the repository root: every consumer of shared/ (never ManyMods.slnx in a parallel upgrade)
dotnet build mods/influenced/Influenced.slnx -c Release
dotnet build mods/unscience/Unscience.slnx -c Release          # graffiti.lib, ksa-abstractions.lib, kitchen-sink.lib, tests
dotnet build mods/floaty-mcfloatface/FloatyMcFloatface.slnx -c Release
dotnet build mods/wing-walker/WingWalker.slnx -c Release
dotnet build mods/purr2d2/Purr2D2.slnx -c Release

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
| `ProjectedDecals/DecalShaders.cs` | `#include` of `Common/Camera.glsl` (pulls `Global.glsl`: camera, lighting `sunPosition`, `sunColor`, `occlusionColor`, `planetColor`), `Common/TextureSet.glsl` (`SET_TEXTURE` 2), `Common/Lighting.glsl` (`getPBRLightingAmbient` 12-arg overload), `Lighting/PunctualLighting.glsl`, `Lighting/CascadedShadows.glsl`, `Common/CelestialShadows.glsl` | shader-include | `Content/Core/Shaders/Common/`, `Content/Core/Shaders/Lighting/` | silent-inert | high |
| `ProjectedDecals/DecalShaders.cs` (lighting parity) | Mirrors `PbrMaterial.frag` (deferred since 6042) and its shadow pre-pass `PbrMaterialShadowPrePass.frag` (CSM x screen cloud shadows x celestial shadow), computed inline because the editor runs no shadow pre-pass; normal decode `(n * 2 - 1)` of `EncodeNormal` | shader-anchor | `Content/Core/Shaders/PbrMaterial.frag`, `PbrMaterialShadowPrePass.frag`, `Common/GBuffer.glsl` | wrong-draw | high |

## Parts and IVA (IvaRendering)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `IvaRendering/IvaForceRender.cs:Patch` | `PartModel(PartModelModule.Template)` constructor (protected) postfix | harmony-postfix | `KSA/PartModel.cs` | patch-install | medium |
| `IvaRendering/IvaForceRender.cs` | `PartModel.Instances`, `PartModel.Template`, `PartModelModule.Template.Internal` (cleared), `RayTracing == RaytracingMode.ShadowProxy` (left alone) | typed-call | `KSA/PartModel.cs`, `KSA/PartModelModule.cs` | silent-inert | medium |
| `IvaRendering/VehicleInteriorRender.cs:Patch` | `PartTree.UpdateRenderData`, `PartTree.ComposeRenderData` prefix + finalizer (by `nameof`, single overloads) | harmony-prefix | `KSA/PartTree.cs`, `KSA/VehicleEditor.cs` (`ComposeRenderData` caller) | patch-install | medium |
| both | Readers of `Template.Internal`: `PartTreeRenderData.Compose` (`!Internal \|\| interiors`), `AeroVoxelSourceGatherer.GatherPartMeshes` (6005, debug "Part Meshes" source only) | typed-call | `KSA/PartTreeRenderData.cs`, `KSA/AeroVoxelSourceGatherer.cs`, every `rg 'Template.Internal\|\.Internal\b'` hit | wrong-draw | medium |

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

## UI (MediaLibrary)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `MediaLibrary/LibraryFileBrowser.cs` | `ConsoleStyle.BeginWindow(id, title, signature, ref open, initialSize, flags)` (no-collapse overload), `BeginBody/EndBody`, `BeginFooter/EndFooter`, `ConsoleWidgets.*`; own `SetNextWindowSizeConstraints` (kept by the 6053 pre-`Begin` clamp) | imgui | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs` | compile | low |
| `MediaLibrary/SharedFileLibrary.cs` | none (filesystem only) | typed-call | - | compile | low |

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
  `GBuffer.glsl`; `GridFrag` in `DefaultAssets.xml`.
* Parts and IVA: interiors, IVA, internal, portraits, `PartModel`, `PartTreeRenderData`, `PartTree` compose,
  aero voxels; `KSA/IVASeat.cs`, `KSA/IVAController.cs`, `KSA/GameViewport.cs`.
* Input and UI: key dispatch, text input, `GameSettings.OnKeyAll`, `ConsoleStyle`/`ConsoleWidgets`, profiler.
* A new StarMap release or a .NET runtime change (RuntimeBootstrap).

# In-game acceptance

No harness scenario belongs to `shared/`; the consumers' scenarios cover it.

* ProjectedDecals: Influenced `run branding`, `lighting`, `backlit`, `editor`, `editor-place`, `scaled-parts`;
  unscience Graffiti placement. Logos and graffiti shade like the hull, smooth on curved parts; dark after
  sunset; under the sun glare; never on stars or sky; MSAA on and off; no `decal pass error`, no shader compile
  line, no Vulkan validation error about image layout or aspect.
* IvaRendering: unscience Kitchen Sink "Always Render IVA Interiors" and Floaty's pod: interiors visible from
  outside in flight and the editor, lit like the hull, no cabins darkened, flags restored when switched off.
* IvaCamera: Floaty `cabin` scenario, Kitchen Sink IVA camera unlock: fly out of the seat, head visible,
  return to seat.
* KsaAbstractions: typing in a mod text field fires no game hotkey; the console still opens.
* GameProfiler: Influenced `game-profiler` scenario rows appear with the profiler open.
* RuntimeBootstrap: purr2d2 and unscience log `Runtime networking: ready`.

# Upgrade history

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
