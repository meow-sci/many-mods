---
type: Touchpoint Map
title: influenced game touchpoints
description: Influenced projects brand logos onto vessels through the shared ProjectedDecals pass and hooks frames, keys, mouse clicks, launches, the vehicle editor and saves; its riskiest seam is the shared decal pass (g-buffer normals, D32S8 depth, colour-only resolve before the blooms), then the editor's private _partIds field.
tags: [ksa, upgrade, influenced, renderer, shaders, parts, vehicle-editor, saves, input, ui, profiler, lifecycle]
resource: ../../../mods/influenced/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# Summary

Influenced puts players' logos on vessels, placed by hand with a live preview or planned automatically at
launch, in flight and in the vehicle editor, and stores them with each game save and design. Drawing,
picking, the texture cache and decal framing come from `shared/ProjectedDecals` (see the
[shared map](shared.md)); Influenced adds seven Harmony patch sets. A missing patch target throws from
`Patcher.Patch` and the mod logs it and stays off; a moved render target, a changed shader include or a
moved resolve makes logos vanish or draw wrong with at most one log line (`influenced: decal pass error`, a
shader compile line in the console). The single riskiest seam is the shared decal pass; the riskiest seam of
Influenced's own code is `VehicleEditor._partIds` (string field access, editor logos silently lost).

# Fast path

```sh
# from the repository root
dotnet build mods/influenced/Influenced.slnx -c Release
dotnet run -c Release --project mods/influenced/tests/Influenced.Tests
python tools/release/validate-stage.py artifacts/stage/influenced --mod-id influenced --project mods/influenced/Influenced.csproj
python tools/release/check-release-archive.py artifacts/stage/influenced artifacts/dist/influenced-0.1.0.zip

# the shared decal pass: follow the shared map's fast path (frame order, pre-pass, shader includes)

# Influenced's own seams in the new decomp
rg -n '_partIds|void Dispose\(|ExistingVehicle|LaunchNewVehicle' ../ksa-game-assemblies/current/decomp/KSA/VehicleEditor.cs
rg -n 'void OnFrameViewports|static .*OnMouseButton|bool OnKeyAll|void ApplyLoaded|public bool Write\(' \
   ../ksa-game-assemblies/current/decomp/KSA/{Program,PartPicking,GameSettings,UncompressedSave}.cs

# in game (one game at a time)
harness/ksa-agent --mod influenced launch --build
harness/ksa-agent --mod influenced run branding    # then lighting, backlit, editor, editor-place, saves, window
```

`Influenced.Tests` (22 checks) covers the game-free core (planner, pose, settings, brand store, atlas); it
loads no KSA type, so it proves nothing about patches, rendering or saves.

# Touchpoints

## Renderer (decal pass)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patcher.cs:Patch` -> `shared/ProjectedDecals/DecalPassHook.cs` | `RenderTarget.ResolveAttachments(CommandBuffer, bool)` postfix, Harmony id suffix `influenced`; draws `BrandingLayer.RecordPass` (every row of the shared map's Renderer and Shaders tables applies) | harmony-postfix | `KSA.Rendering/RenderTarget.cs`, `KSA/Program.cs` (`RenderGame`, `RenderEditor`) | wrong-draw | high |
| `src/Game/BrandingLayer.cs` | `Program.GetRenderer()`, `Program.MainViewport`, `Program.GetMainCamera()`, `Program.ControlledVehicle`, `Universe.CurrentSystem` for the decal renderer and per-frame composition | typed-call | `KSA/Program.cs`, `KSA/Universe.cs` | compile | low |
| `src/Game/InfluencedProfiler.cs` -> `shared/GameProfiler` | `Influenced.Frame`, `Influenced.Window`, `Influenced.Draw` CPU rows and the `Influenced Logos` GPU row | typed-call | `KSA/Profiler.cs`, `KSA/CpuProfiler.cs`, `KSA/GpuProfiler.cs` | silent-inert | low |

## Parts (picking, geometry, matrices)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/PlacementMode.cs`, `HullSampler.cs`, `AutoBrander.cs` -> `shared/ProjectedDecals/PartRaycast.cs` | `Part.RayCastEgo` (sub-parts only), `Cursor.GetEgoRay(IViewport)` | typed-call | `KSA/Part.cs`, `KSA/Cursor.cs` | silent-inert | medium |
| `src/Game/VesselGeometry.cs`, `BrandingLayer.cs`, `BrandTarget.cs` | `PartTree.ComputeSpawnBoundingBoxAsmb`, `PartTree.Root`, `Vehicle.GetMatrixAsmb2Ego(Camera)`, `Vehicle.Parts`, `Part.MatrixAsmb2Ego(in double4x4)`, `Part.InstanceId`, `Part.SubParts`, `Part.TreeChildren`, `Part.Template.Id`; part addresses are `TreeChildren` then `SubParts` indices | typed-call | `KSA/PartTree.cs`, `KSA/Vehicle.cs`, `KSA/Part.cs` | save-format | medium |
| `src/Game/AgentCommands.cs` | `Camera.EgoToScreen` (harness `screen` points only) | typed-call | `KSA/Camera.cs` | compile | low |

## Vehicle editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/BrandingLayer.Editor.cs` | `AccessTools.FieldRefAccess<VehicleEditor, EditorPartIds>("_partIds")`, `EditorPartIds.IdOf(Part)`; null field ref leaves editor logos off | reflection-string | `KSA/VehicleEditor.cs`, `KSA/EditorPartIds.cs` | silent-inert | high |
| `src/Game/BrandingLayer.Editor.cs`, `AutoBrander.cs` | `Program.Editor`, `Program.EditorFlag`, `VehicleEditor.EditingSpace.Parts`, `EditingSpace.GetMatrixAsmb2Ego(Camera)`, `VehicleEditor.ExistingVehicle` | typed-call | `KSA/VehicleEditor.cs`, `KSA/Program.cs` | silent-inert | medium |
| `src/Game/AutoBrander.cs:LaunchHooks` | `VehicleEditor.Dispose()` prefix and postfix (launch from the editor: `Program.OnFrame` disposes the editor once `EditorFlag` drops) | harmony-prefix | `KSA/VehicleEditor.cs`, `KSA/Program.cs` (`OnFrame`, after `InputEvents.ApplyInputEvents`) | silent-inert | medium |
| `src/Game/AutoBrander.cs:LaunchHooks` | `InputEvents.CreateVehicleData.Apply` postfix (fields `Id`, `Template`, `Root`); built by `VehicleLaunchMenu` and `Universe` | harmony-postfix | `KSA/InputEvents.cs`, `KSA/VehicleLaunchMenu.cs`, `KSA/Universe.cs` | silent-inert | medium |
| `src/Game/DesignHooks.cs` | `UncompressedVehicleSave.FromRootPart(PartTree, string)` postfix and `UncompressedVehicleSave.Load(IViewport)` postfix (design sidecar `influenced.json` beside the design) | harmony-postfix | `KSA/UncompressedVehicleSave.cs` | save-format | medium |

## Saves

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/SaveHooks.cs` | `UncompressedSave.Write()` postfix (writes `influenced.json` into the save folder) | harmony-postfix | `KSA/UncompressedSave.cs`, `KSA/SaveDirectory.cs` | save-format | medium |
| `src/Game/SaveHooks.cs` | `UncompressedSave.ApplyLoaded()` (private, by string) postfix, `Universe.CreateSystem(string)` and `Universe.DeserializeSave(UniverseData)` postfixes; a missing target throws `influenced: save hook target ... not found` | reflection-string | `KSA/UncompressedSave.cs`, `KSA/Universe.cs`, `KSA/SaveSystemSwap.cs` | patch-install | high |

## Input

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/InputHooks.cs` | `GameSettings.OnKeyAll(GlfwKeyEvent)` prefix (place-mode keys A/D/W/S/Q/E/R/Escape) | harmony-prefix | `KSA/GameSettings.cs`, `KSA/Program.cs` (`OnKey`) | patch-install | medium |
| `src/Game/InputHooks.cs` | `PartPicking.OnMouseButton(GlfwMouseButton, GlfwButtonAction)` (internal static, by string) prefix: takes the placing click and its release; optional, logs `PartPicking.OnMouseButton not found` | reflection-string | `KSA/PartPicking.cs`, `KSA/Program.cs` (`OnMouseButton`) | silent-inert | high |
| `src/Patcher.cs` -> `shared/KsaAbstractions/HotkeyGuard.cs` | `GameSettings.OnKeyAll` prefix while a text field has focus | harmony-prefix | `KSA/GameSettings.cs` | patch-install | medium |

## Lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/FrameHook.cs` | `Program.OnFrameViewports(double dtPlayer)` (private, by string) postfix: per-frame work, runs while the interface is hidden | reflection-string | `KSA/Program.cs` (`OnFrame`) | patch-install | high |
| `src/Game/ShutdownHook.cs` | `Program.Dispose()` (declared override) prefix, `Priority.First`: `JobSystems.WaitAll()`, `Program.GetRenderer().Device.WaitIdle()`, then the whole mod unload, while the renderer still exists (`[StarMapUnload]` comes after it is gone) | harmony-prefix | `KSA/Program.cs` (`Dispose`) | patch-install / crash on exit | medium |
| `src/Mod.cs` | `[StarMapMod]`, `[StarMapAllModsLoaded]` (patch), `[StarMapAfterGui]` (window), `[StarMapUnload]` | lifecycle | `repos/starmap` `StarMap.API` | silent-inert | low |
| `src/Game/AgentCommands.cs` | `[AgentCommand]` from `harness/sdk/AgentHooks.props` (compiled in, nothing shipped) | lifecycle | `harness/docs/BRIDGE.md` | compile | low |

## UI

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Ui/MainWindow*.cs` | `ConsoleStyle.BeginWindow` (no-collapse overload), `BeginBody/EndBody`, `BeginFooter/EndFooter`, `FooterStatus`, `FooterWarning`, `PushWidgetStyle`, `TitlebarHeight`, `FrameHeightPx`, `ContentPaddingPx`, `Transparent`; `ConsoleWidgets.*` (rows, buttons, combo, slider, segmented, readout, input well); own `SetNextWindowSizeConstraints` (kept by the 6053 pre-`Begin` clamp) | imgui | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs` | wrong-draw | medium |
| `src/Ui/ThumbnailCache.cs` | `ImGuiBackend.Vulkan.AddTexture(Program.LinearClampedSampler, VkImageView)` for logo thumbnails | typed-call | `KSA/ImGuiBackendVulkanImpl.cs`, `KSA/Program.cs` | compile | low |
| `src/Ui/MainWindow.Brands.cs` -> `shared/MediaLibrary` | `LibraryFileBrowser` with `ConsoleSignature` (console style import window) | imgui | `KSA/ConsoleStyle.cs` | compile | low |

# Watch signals

Open this map when the changelog or diff shows any of:

* Everything in the [shared map](shared.md)'s ProjectedDecals watch list (pre-pass, g-buffer, deferred,
  depth or stencil format, resolve, bloom, `Content/Core/Shaders/Common/` and `Lighting/`, `PbrMaterial.frag`).
* Vehicle editor, launch, design save/load, part picking, symmetry, part ids; changed `KSA/VehicleEditor.cs`,
  `KSA/EditorPartIds.cs`, `KSA/PartPicking.cs`, `KSA/UncompressedVehicleSave.cs`, `KSA/InputEvents.cs`.
* Saves and star-system swaps: `KSA/UncompressedSave.cs`, `KSA/Universe.cs` (`CreateSystem`,
  `DeserializeSave`), `KSA/SaveSystemSwap.cs`.
* Part tree structure or matrices: `KSA/Part.cs` (`RayCastEgo`, `MatrixAsmb2Ego`, `SubParts`, `TreeChildren`),
  `KSA/PartTree.cs` (`ComputeSpawnBoundingBoxAsmb`), `KSA/Vehicle.cs` (`GetMatrixAsmb2Ego`).
* Key and mouse dispatch (`Program.OnKey`, `Program.OnMouseButton`, `GameSettings.OnKeyAll`), console style UI.

# In-game acceptance

`harness/ksa-agent --mod influenced launch --build`, then (docs: `mods/influenced/docs/game-tests.md`):

* Log: no `influenced: decal pass error`, no decal shader compile failure, no Harmony patch failure, no
  `PartPicking.OnMouseButton not found`, no Vulkan validation error about image layout or aspect.
* `run branding`: logos appear at every level, shaded like the hull, smooth on curved parts.
* `run lighting`: noon, sunset, dusk and night pictures; logos darken with the hull after sunset, lit by the sky on
  the shaded side.
* `run backlit`: the sun's glare lies over the logos as over the hull.
* `run editor`, `run editor-place`: logos in the vehicle editor, placing by click, kept through launch; compare
  the logos' shadow with the hull's (the editor runs no shadow pre-pass for the hull).
* `run saves`, `run scaled-parts`, `run window`, `run vessel-tab`, `run game-profiler`.
* By hand: logos never paint stars or sky; MSAA on and off (profile `high` has MSAA x2 and SSAO); once with
  `vesselCubemapReflections = true` in the instance's `settings.toml` (set it back after).
* The vehicle editor takes no screenshots: grab the game window with `PrintWindow` (game-tests.md) to see logos
  there. The game runs without Vulkan validation layers, so a clean log does not prove a layout is right.

# Upgrade history

* **2026.12.16.6121** (from 2026.12.7.6067, [build record](../builds/2026.12.16.6121.md)): no break in Influenced's own
  code. The logos draw through `shared/ProjectedDecals`, whose shader now takes the game's screen space shadows and the
  stock cascade dither ([shared map](shared.md)). Verified on Windows: Release build, `Influenced.Tests`, stage
  validation. In game: smoke and all 14 scenarios passed on `low`; `lighting`, `branding`, `backlit`, `scaled-parts` and
  `editor` also on `high` (MSAA x2, SSAO, screen space shadows Medium). Pictures looked at: the logos darken with
  the hull, no speckle or stripes. Fixed with it, older than this build (5949 has it): quitting after logos
  were drawn ended in an access violation, because StarMap unloads mods after the game has disposed its Vulkan device;
  `ShutdownHook` now tears the mod down first.
* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md)): the build failed in
  `shared/ProjectedDecals/DecalRenderer.cs` (`OpaquePrePassData.Target` removed by the pre-pass/g-buffer
  refactor); fixed in shared (normals from `OpaquePrePassData.NormalTextureForSampling`, D32S8 depth layout).
  Influenced's own seams unchanged: `_partIds`, `OnFrameViewports`, `OnMouseButton`, `OnKeyAll`,
  `CreateVehicleData.Apply`, `VehicleEditor.Dispose`, save and design hooks all present with the same shapes;
  `ConsoleStyle.BeginWindowCore` gained collapse and a pre-`Begin` clamp that keeps Influenced's own size
  constraints. Verified: Release build, Influenced.Tests 22/22, stage and archive validation, decal GLSL
  compiled offline against the new includes (ad hoc). In game (Windows, 2026-12-11): profile `low`
  smoke 12/12, branding 104/104, lighting 48/48, backlit 25/25, editor 153/153, editor-place 104/104, scaled-parts 23/23, saves 37/37, window 46/46, game-profiler 74/74; profile `high` (MSAA x2, SSAO) with vessel cubemap reflections on: branding 104/104,
  lighting 48/48, backlit 25/25, scaled-parts 23/23, editor 153/153. Pictures match the 5949 runs; a
  `PrintWindow` grab showed logos on the craft in the editor; no error lines in the logs. Details:
  `mods/influenced/docs/ksa-6067-compatibility.md`.
