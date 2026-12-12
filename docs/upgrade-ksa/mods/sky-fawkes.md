---
type: Touchpoint Map
title: sky-fawkes game touchpoints
description: Where sky-fawkes (re-entry plasma) meets KSA - nine Harmony hooks, the atmosphere and flight-state reads, the aero mesh, custom Vulkan pipelines recorded after the translucency pass into the main offscreen target, point lights and the game profiler; its riskiest surface is the main view's render target (formats, attachment views, pass order).
tags: [ksa, upgrade, sky-fawkes, rendering, shaders, lighting, celestials, atmosphere, aero, vehicles, lifecycle, profiler, imgui]
resource: ../../../mods/sky-fawkes/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T14:30:00Z }
status: stable
---

# Summary

sky-fawkes samples every vehicle's flight state and the atmosphere it flies through each frame, builds a plasma
mesh from the game's aero mesh on workers, and draws four kinds of additive geometry (sheath, wake, streamers,
sparks) with its own Vulkan pipelines into each view's offscreen target, right after
`SuperMeshRenderSystem.RenderTranslucencyPass` (or before the window glass from inside a cabin), plus unshadowed
point lights. When the game moves: a missing hook target fails initialization with its name in the log (all
seven are resolved before anything is patched, and the mod's menu stays to show the fault); any exception in a
hook is caught and latched, and the renderer turns into a no-op with `[sky-fawkes] ... failed` once. A render
target, attachment or pass-order change does **not** fail closed: it draws wrong, draws nothing, or raises
Vulkan validation errors. That is the riskiest seam.

The mod's GLSL includes nothing of the game's (push constants only, no descriptor sets), so `Global.glsl`,
`Lighting.glsl` and the other shared includes cannot move its offsets.

# Fast path

```sh
dotnet build mods/sky-fawkes/SkyFawkes.slnx -c Release
dotnet run -c Release --no-build --project mods/sky-fawkes/tests/core/SkyFawkes.CoreChecks.csproj
dotnet run --file mods/sky-fawkes/tools/inspect_host.cs -- ../ksa-game-assemblies/current/dll/KSA.dll \
  artifacts/stage/sky-fawkes/SkyFawkes.dll --project mods/sky-fawkes/SkyFawkes.csproj   # the 9 hook signatures
python mods/sky-fawkes/tools/aero_host.py      # the game's aero mesher on 4 stand-in vehicles, no game process
python mods/sky-fawkes/tools/check_shaders.py  # needs the Vulkan SDK (glslc, spirv-val, spirv-cross)
python mods/sky-fawkes/tools/validate.py --source --stage artifacts/stage/sky-fawkes
mods/sky-fawkes/tools/check_all.sh             # all of the above
# in game (one GPU, one game at a time):
harness/ksa-agent --mod sky-fawkes launch --build
harness/ksa-agent --mod sky-fawkes run smoke
harness/ksa-agent --mod sky-fawkes run entry-conditions   # then iva, hook-cost, game-profiler, gas-body, mods-menu
```

`inspect_host.cs` checks only hook signatures (metadata); it says nothing about render targets.

# Touchpoints

Paths in *Mod code* are relative to `mods/sky-fawkes/`; *Look in* is under `ksa-game-assemblies/current/decomp/`
unless it starts with `Content/`.

## Lifecycle and loading

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/LoadHooks.cs:Install` | `ModLibrary.LoadAll(IContentLoadProgress)` postfix, `__runOriginal` | harmony-postfix | `KSA/ModLibrary.cs` | patch-install | high |
| `src/Mod.cs:InstallMenu` -> `ReentryRuntime.Ui.cs:DrawMenuEntries` | `Program.DrawProgramMenusHook()` postfix via `shared/ModsMenu` under Harmony id `meow-sci.sky-fawkes.menu` (StarMap draws Mods from a prefix on it; headers, `ImGuiHelper.BeginMenu`, `SetMenuBarInUse` in the module, rows in `shared.md`) | harmony-postfix | `KSA/Program.cs` | patch-install | medium |
| `src/Runtime/GameHooks.cs:Install` | `Program.OnFrameEditor(double dtPlayer)` (private, by string name) postfix: frame update | harmony-postfix | `KSA/Program.cs` (`OnFrame` calls it after `PrepareFrame`) | patch-install | high |
| `src/Runtime/GameHooks.cs:Install` | `Program.OnGameLoaded()` postfix (from `UncompressedSave.ApplyLoaded`): forget per-world state | harmony-postfix, lifecycle | `KSA/Program.cs`, `KSA/UncompressedSave.cs` | silent-inert | medium |
| `src/Runtime/GameHooks.cs:Install` | `Program.Dispose()` prefix: GPU teardown while the device lives | harmony-prefix, lifecycle | `KSA/Program.cs` | crash | medium |
| `src/Runtime/GameHooks.cs:Install` | `SaveSystemRestart.RestartInto(string saveName, string systemId)` prefix: flush settings | harmony-prefix | `KSA/SaveSystemRestart.cs` | silent-inert | low |
| `src/Mod.cs` | StarMap `[StarMapMod]`, `[StarMapBeforeMain]`, `[StarMapAfterGui]`, `[StarMapUnload]`; `ModLibrary.Find(id).DirectoryPath` | lifecycle | `repos/starmap` `StarMap.API`; `KSA/ModLibrary.cs` | patch-install | low |
| `tools/inspect_host.cs:Targets` | the 9 targets above, exact signatures and parameter names | typed-call | `KSA.dll` metadata | patch-install | low |

## Frame loop and simulation

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/ReentryRuntime.cs:Frame` | `Program.VehiclesInFrame`, `ControlledVehicle`, `EditorFlag`, `Editor`, `FrameNumber` | typed-call | `KSA/Program.cs` | silent-inert | medium |
| `src/Runtime/ReentryRuntime.cs` | `Universe.CurrentSystem`, `GetSimulationSpeed()`, `GetAchivedSpeedFraction()`, `GetLastSimStep()`, `IsPaused` | typed-call | `KSA/Universe.cs`, `KSA/SimStep.cs` | wrong-draw | medium |
| `src/Runtime/ReentryRuntime.cs:BoundingBoxMesh` | `Vehicle.BoundingBoxHalfExtentsAsmb`, `Vehicle.Props.GeometricCenterAsmb`, body axes (`VehicleReferenceFrameEx`, `BODY2UPFRAME`) | typed-call | `KSA/Vehicle.cs`, `KSA/VehicleProperties.cs`, `KSA/VehicleReferenceFrameEx.cs` | wrong-draw | medium |
| `src/Runtime/VehicleEffect.cs` | `Vehicle.Id`, `Vehicle.IsDisposed` (effects keyed by vehicle) | typed-call | `KSA/Vehicle.cs` | silent-inert | low |

## Celestials and atmosphere

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/FlightSampler.cs:Sample` | `Vehicle.Parent` (`IParentBody`) -> `GetPhysicalAtmosphere()` (on `Celestial` since 6000), `GetCci2Cce()` | typed-call | `KSA/IParentBody.cs`, `KSA/Celestial.cs`, `KSA/Vehicle.cs` | compile, silent-inert | medium |
| `src/Runtime/FlightSampler.cs:Sample` | `PhysicalAtmosphere.Height`, `ComputeConditionsAtAltitude(double)`, `Mixture.ComputeSpeedOfSound(double)` | typed-call | `KSA/PhysicalAtmosphere.cs`, `KSA/AtmosphericMixture.cs` | wrong-draw | medium |
| `src/Runtime/FlightSampler.cs:Sample` | `ref readonly Vehicle.PhysicsEnvironment` (`ClosestParent`, `AtmosphericDensity/Pressure/Temperature`, `SpeedOfSound`), `GetBarometricAltitude()`, `GetSurfaceVelocityCci()`, `Body2Cce`, `Situation.HasAnyContact()` | typed-call | `KSA/PhysicsEnvironment.cs`, `KSA/Vehicle.cs`, `KSA/SituationEx.cs` | wrong-draw | medium |
| `src/Runtime/ReentryRuntime.Gas.cs:WithAtmosphere` | `CelestialSystem.All` (`LookupCollection<Astronomical>.Get/AsSpan`), `(body as IParentBody)?.GetPhysicalAtmosphere()` | typed-call | `KSA/CelestialSystem.cs`, `KSA/Celestial.cs`, `KSA/Barycenter.cs`, `KSA/StellarBody.cs` | compile | medium |
| `src/Runtime/AtmosphereCache.cs` | `AtmosphericMixture.Id`, `Components` (`AtmosphericComponent`) | typed-call | `KSA/AtmosphericMixture.cs` | wrong-draw | low |
| `src/Runtime/GameShockGas.cs` | `AtmosphericMixture.FrozenConditions` (`ThermalCondition`), `EquilibriumConditions` (`EquilibriumGasTable.LnEnthalpy/LnPressure/Properties`), `ComputeEnthalpy`, `ComputeEquilibriumState`; units J/kg from 0 K, Pa | typed-call | `KSA/AtmosphericMixture.cs`, `KSA/EquilibriumGasTable.cs` | wrong-draw (falls back to the built-in model with a log line) | medium |
| `tests/game/scenarios/gas-body.json` | body ids with an atmosphere: Earth, Venus, Mars, Jupiter, Io, Saturn, Titan, Uranus, Neptune, Triton, Pluto | content-id | `Content/Core/Astronomicals.xml`, `SolSystemAstronomicals.xml` | silent-inert | medium |

## Vehicles and aero mesh

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/PlasmaMeshes.cs:Pump` | `Vehicle.Parts` -> `PartTree.Aerodynamics` (Volatile.Read) -> `Aerodynamics.Mesh` (null during rebuilds) | typed-call | `KSA/PartTree.cs`, `KSA.Aero/Aerodynamics.cs` | silent-inert | medium |
| `src/Runtime/AeroMeshExtractor.cs:TryExtract` | `AeroMesh.Vertices/SolidPanels/SheetPanels`, `AeroVertices.Count` and indexer, `AeroMeshTriangulation.AllocateTriangles` | typed-call | `KSA.Aero/AeroMesh.cs`, `AeroVertices.cs`, `AeroMeshTriangulation.cs` | wrong-draw | medium |
| `tools/AeroHost/Program.cs`, `tools/aero_host.py` | `AerodynamicsBuilder.Start/TryTakeFinished`, `AeroMeshSource`, `AeroDump`; KSA's logging through `Microsoft.Extensions.Logging` (ASP.NET Core shared framework) | typed-call | `KSA.Aero/*`, `KSA.csproj` references | compile (tool only) | low |

## Rendering: passes, targets and pipelines

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs:Install` | `SuperMeshRenderSystem.RenderTranslucencyPass(IViewport viewport, CommandBuffer commandBuffer, bool useCustomRenderPass)` postfix; argument names bind | harmony-postfix, field-injector | `KSA/SuperMeshRenderSystem.cs`; callers `Program.RenderGame` and `Program.RenderViewport` | patch-install, silent-inert | high |
| `src/Runtime/GameHooks.cs:Install` | `PartModelGlass.Shared.WriteCommandsColor(CommandBuffer, IViewport, int)` prefix (main view from inside a vehicle) | harmony-prefix | `KSA/PartModelGlass.cs`; order in `Program.RenderGame`: exhausts -> `ApplyTransparenciesMsaaIfEnabled` -> glass -> translucency -> particles -> `ResolveAttachments` | wrong-draw | high |
| `src/Rendering/PlasmaRenderer.cs:Key`, `EnsurePipelines` | `viewport.OffscreenTarget`: `RenderTarget.Samples`, `ColorImage.Format`, `DepthImage.Format` (main depth **D32S8** since 6035); pipelines cached per key | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `KSA/Program.cs` (offscreen target creation) | validation-error, wrong-draw | high |
| `src/Rendering/PlasmaRenderer.cs:BuildPipeline` | `RenderTarget.SetupGraphicsPipeline(ref info)` (colour, depth and **stencil** format, sample count), `RenderingPresets.ReverseZDepthStencil.DepthTestNoWrite` (reverse Z, stencil off), `Presets.*`, `PipelineCaches.Shared`, `Renderer.DynamicStateInfo/ViewportState` | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `KSA/RenderingPresets.cs`, `Core/PipelineCaches.cs`, `Core/Renderer.cs` | validation-error | high |
| `src/Rendering/PlasmaRenderer.Draw.cs:RecordView` | own `BeginRendering` on `target.ColorAttachment` / `DepthAttachment` via `RenderImage.GetRenderView()` (all aspects), stencil attachment when `HasStencil`, `BarrierBatch` with `ImageBarrierInfo.Presets.ColorAttachmentReadWrite` / `DepthStencilAttachmentReadWrite`, Load/Store | pipeline-format | `KSA.Rendering/RenderImage.cs` (`ImageView` is depth-only on D32S8 since 6035), `TargetImage.cs`, `BarrierBatch.cs`, `ImageBarrierInfo.cs` | validation-error | high |
| `src/Rendering/PlasmaRenderer.Draw.cs` | `Program.SetViewport(cmd)`, `Camera.MVP` (reverse-Z projection, camera looks down -z), `IsSphereOutsideFrustum`, `Vehicle.GetMatrixAsmb2Ego(camera)` | typed-call | `KSA/Program.cs`, `KSA/Camera.cs`, `RenderCore.Cameras/Camera.cs` | wrong-draw | medium |
| `src/Rendering/PlasmaRenderer.cs:IsPlasmaView` | `ViewportRegistry.Views`, `IViewport.Visible/Type/HasAny(RenderVehicles)/LightMode`, `ViewportEx.IsMain/RendersInterior`; only `ViewportType.Main` and `Secondary` (6016 `ReflectionProbe` views are skipped) | typed-call | `KSA/ViewportRegistry.cs`, `KSA/ViewportEx.cs`, `KSA/ViewportType.cs` | silent-inert | medium |
| `src/Rendering/PlasmaRenderer.cs:Upload`, `PlasmaGpuMesh.cs` | `SimpleVkMesh` (interleaved), `Renderer.Allocator.CreateStagingPool`, `StagingPool.Submit/Dispose`, `RetiredResourceQueue.Retire` | typed-call | `RenderCore.Mesh/SimpleVkMesh.cs`, `Brutal.VulkanApi.Abstractions/StagingPool.cs`, `KSA.Rendering/RetiredResourceQueue.cs` | crash | medium |

## GPU plasma experiment (off by default)

The spike of `mods/sky-fawkes/docs/experiments/gpu-volumetric.md`; only `skyfawkes.gpu` switches it on, but its
three patches are always installed. Its first exception switches it off and is logged.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs:Install` | `AerodynamicEffectsRenderer.GatherVoxelSources()`, `.Voxelize(CommandBuffer commandBuffer, int frameIndex)`, `.Render(CommandBuffer commandBuffer, IViewport viewport)` postfixes; argument names bind | harmony-postfix | `KSA/AerodynamicEffectsRenderer.cs`; callers in `Program.RenderGame` (Voxelize outside any pass, before all viewports; Render inside the opaque pass) | patch-install, silent-inert | high |
| `src/Experiment/GpuPlasma.cs`, `GpuPlasma.Resources.cs` | own `AeroVoxelizer` (constructor, `SetResolution`, `Voxelize`, `ToShaderData`, `DescriptorSet`, `DescriptorSetLayout`), `AeroVoxelVolume` (`Gather`, `NeedsVoxelizing`, `Cells`, `CellSize`, `GridOriginAsmb`), `AeroVoxelDebugView`, `AeroVoxelSourceType` | typed-call | `KSA/AeroVoxelizer.cs`, `AeroVoxelVolume.cs`, `AeroVoxelDebugView.cs` | compile, wrong-draw | high |
| `Assets/Shaders/GpuFlowMask.comp` | binding 8 of the voxelizer's descriptor set: one uint per cell, unorm8 open fractions of the -X, -Y, -Z faces and the volume, from `FirstFractionsCell` | shader-anchor | `Content/Core/Shaders/Aero/Voxelization/AeroVoxelizeFractions.comp`, `AeroVoxelGrid.glsl` | wrong-draw | high |
| `src/Experiment/GpuPlasma.Resources.cs` | `RenderImage.CreateVolumeStorage`, `ComputePipelineWrapper.BuildPipeline`, `Utils.BuildDescriptorSetLayout/CreateDescriptorPool/WriteDescriptorSets`, `RetiredResourceQueue` | typed-call | `KSA.Rendering/RenderImage.cs`, `ComputePipelineWrapper.cs`, `Utils.cs` | compile | medium |

## Shaders and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `Assets/sky-fawkes.xml`, `src/Rendering/PlasmaRenderer.cs:ResolveShader` | `<Shader Id Path>` assets `SkyFawkes_Plasma_Vert`, `_PlasmaWake_Vert`, `_Plasma_Frag`, `_PlasmaSparks_Vert/_Frag`, `_PlasmaStreamers_Vert/_Frag`; `ModLibrary.TryGet<ShaderReference>` and `ShaderReference.Shader` (module replaced on recompile) | content-id, xml-schema | `KSA/ShaderReference.cs`, `KSA/ModLibrary.cs` | silent-inert | medium |
| `Assets/Shaders/**` | the game's shader compiler (shaderc, includes resolved relative to the including file, no include path); no game include, push constants only (128 bytes), one colour output | shader-include | `KSA/ShaderReference.cs` | validation-error | low |

## Lighting

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs:Install` | `Program.UpdateRenderingResources(int frameIndex)` prefix: lights are added after the game clears and before it writes them | harmony-prefix, lifecycle | `KSA/Program.cs` | silent-inert | high |
| `src/Rendering/PlasmaRenderer.cs:AddLight` | `Program.LightSystem` (`ILightSystem.CreateLightInstance(Light, IViewport)`), `Light.CreatePointLight`; intensity / distance² falloff | typed-call, shader-anchor | `KSA.Rendering.Lighting/*`, `Content/Core/Shaders/Lighting/PunctualLighting.glsl`, `PbrMaterial.frag` (deferred meshes) | wrong-draw | medium |
| `src/Rendering/PlasmaRenderer.cs:AddWindowLights` | `LightModule.PointLightsRayTrace` (16 slots, cleared in `RenderGame` when not IVA), `Program.Instance.IsRaytracingActive`, `GameSettings.Current.Graphics.IVARayTracing`, `ViewportOptionFlags.UseRaytracing` | typed-call | `KSA/LightModule.cs`, `KSA.Rendering.Raytracing/RaytracingRenderer.cs`, `KSA/GameSettings.cs` | wrong-draw | medium |
| `src/Rendering/PlasmaRenderer.cs:GatherWindows` | `vehicle.Parts.Modules.Get<PartModelGlassModule>()`, `PartModelGlass.Template.Mesh.Value`, `MeshReference.PositionsCompare/BoundsCenter/BoundsRadius`, `Part.PositionVehicleAsmbOffset` | typed-call | `KSA/PartModelGlassModule.cs`, `KSA/PartModelGlass.cs`, `KSA/MeshReference.cs`, `KSA/Part.cs` | wrong-draw | medium |

## Profiler and UI

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/GameProfiler.cs` | `Profiler.GetOrRegisterTag`, `Profiler.MainThread.IsActive/Begin/End`, `Profiler.Gpu.IsActive/Begin/End`, `IProfilerSource.Frames/LastCompleteFrameIndex/CurrentFrameIndex`, `ProfilerFrame`, `Sample`, `ProfilerWindowBase.TicksToMs` | typed-call | `KSA/Profiler.cs`, `KSA/CpuProfiler.cs` (6007: `Begin/End` test only `_frameInitialized`), `KSA/GpuProfiler.cs` | crash (profiler throws on an open zone) | medium |
| `tests/game/scenarios/game-profiler.json` | `reflect.call KSA.ProfilerUi.ToggleWindow`, `reflect.get KSA.ProfilerUi.IsWindowOpen` | reflection-string | `KSA/ProfilerUi.cs` | silent-inert | high |
| `tests/game/scenarios/iva.json` | `reflect.set KSA.Program.MainViewport.IvaController.LastFollowing` | reflection-string | `KSA/GameViewport.cs`, `KSA/IVAController.cs` | silent-inert | high |
| `tests/game/scenarios/mods-menu.json` | `reflect.set KSA.GameSettings.Current.Interface.AutoHideMenuBar`; pointer positions of the flight menu bar; the auto-hidden bar's reveal test in `Program.DrawMenuBar` (`ImGui.GetMousePos().Y > GetTextLineHeightWithSpacing()`, desktop coordinates with multi-viewport on, so the scenario moves the window to desktop y = 0 for that part) | reflection-string, imgui | `KSA/GameSettings.cs`, `KSA/Program.cs` (`DrawMenuBar`) | silent-inert | high |
| `src/Runtime/ReentryRuntime.Ui.cs` | Brutal.ImGui (`ImGui.*`, the menu entries), `Program.DrawUI` (the Mods menu headers, `ImGuiHelper.BeginMenu` and `Program.HoveredViewport` are in `shared/ModsMenu`) | imgui | `KSA/ImGuiHelper.cs`, `Brutal.ImGuiApi/*` | compile | low |
| `src/Runtime/ReentryRuntime.Ui.cs:DrawSettingsWindow` | Settings window in the game's console style: `ConsoleStyle.BeginWindow` (id `SkyFawkes.Settings`, ImGui name `##SkyFawkes.Settings`, signature `MSC-SFX`; `NoScrollbar \| NoScrollWithMouse`; size and condition from `shared/ConsoleUi` `ConsoleWindowFit`), `BeginBody`/`EndBody`, `PushWidgetStyle`/`PopWidgetStyle`, `BeginFooter`/`FooterStatus`/`FooterWarning`/`EndFooter`, `EndWindow`, `ContentAvailWidth`, `FrameHeightPx`; `ConsoleWidgets.Segmented` (tabs), `BeginRow`/`EndRow`, `ItemTooltip`; rows, drag wells, combos and buttons through `shared/ConsoleUi` (rows in `shared.md`); `ImGui.Selectable` in the Gas From list, `ImGui.BeginDisabled`, `SetClipboardText` | typed-call | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs`, `shared/ConsoleUi/ConsoleUi.cs` | compile; silent-inert | medium |
| `src/Runtime/ReentryRuntime.Ui.cs:Track`, `SettingsUiJson` | `ConsoleUi.LastControl`, `ConsoleUi.CloseButton`, `ImGui.GetItemRectMin/Max` (Gas From items), `GetMainViewport().Pos`; tab points are four equal `Segmented` segments across `ContentAvailWidth` x `FrameHeightPx` (the game's own split): control points for the harness pointer (`settings-window`, `settings-fields`) | imgui | `Brutal.ImGuiApi/ImGui.cs`, `KSA/ConsoleWidgets.cs` (`Segmented`) | silent-inert (a scenario click misses) | low |

# Watch signals

Open this map when the changelog or the diff touches:

* **Render targets and passes**: `RenderTarget`, `RenderImage`, `TargetImage`, `DynamicRendering`,
  `OffscreenTarget`, depth or colour format, sample count, `SetupGraphicsPipeline`, `RenderTranslucencyPass`,
  `PartModelGlass`, `TransparenciesMsaaResolve`, `ResolveAttachments`, the order of `Program.RenderGame` /
  `RenderViewport` after the atmosphere composite; "translucent", "pre-pass", "g-buffer", "deferred", "stencil".
* **Viewports**: `ViewportType`, `ViewportRegistry`, `ViewportEx`, reflection probes, secondary camera windows.
* **Lighting**: `ILightSystem`, `ClusteredLightSystem`, `Light`, `PunctualLighting.glsl`, `LightModule`,
  ray-traced IVA.
* **Atmosphere and bodies**: `Celestial`, `Astronomical`, `IParentBody`, `PhysicalAtmosphere`,
  `AtmosphericMixture`, `EquilibriumGasTable`, `PhysicsEnvironment`, "atmosphere", body ids in
  `Astronomicals.xml`.
* **Aero**: `KSA.Aero/*`, `PartTree.Aerodynamics`, "aero mesh", "voxel"; and `AerodynamicEffectsRenderer`
  (6005: the game's own aerodynamic effects renderer; so far voxelization and a debug view only, no stock
  re-entry glow. When it starts drawing, decide how the two effects coexist).
* **Lifecycle**: `Program.OnFrame`/`OnFrameEditor`, `UpdateRenderingResources`, `OnGameLoaded`, `Dispose`,
  `SaveSystemRestart`, `ModLibrary.LoadAll`, StarMap releases.
* **Profiler**: `Profiler`, `CpuProfiler`, `GpuProfiler`, `ProfilerUi`.

# In-game acceptance

* `smoke`: sky-fawkes healthy, its menu hook installed, a picture can be taken.
* `entry-conditions`: at four fixed entry conditions the mod computes and draws (state draws > 0), and the
  picture shows sheath, wake, streamers and sparks over the hull, occluded by terrain and the vehicle where they
  should be (depth test against the D32S8 main depth).
* `iva`: from the seat all of the main view's draws are recorded before the glass and the plasma shows through
  the windows; from outside none are.
* `hook-cost`: zero bytes allocated per frame by the hooks, about 2 us with nothing glowing.
* `game-profiler`: the mod's three main-thread rows and its GPU row record time while the Profiler window is open.
* `gas-body`: every body with an atmosphere gives its gas from the game's equilibrium table.
* `mods-menu`: Mods > Sky Fawkes works with the pointer, with the menu bar shown and set to hide itself.
* `settings-fields`, `large-craft`, `capsule` as needed (docs in `mods/sky-fawkes/docs/game-tests.md`).
* Once on the `high` profile (the game's default MSAA x2) as well as `low` (no MSAA): `entry-conditions` and
  `iva`, ideally with `graphics.vesselCubemapReflections = true` in the instance's `settings.toml`.
* The game log: no `sky-fawkes needs ...` (missing hook), no `[sky-fawkes] ... failed`, no Vulkan validation
  message naming a sky-fawkes pipeline or the offscreen depth/stencil attachment.

# Upgrade history

* **2026.12.7.6067** ([build record](../builds/2026.12.7.6067.md)): compile break in
  `ReentryRuntime.Gas.cs` (`Astronomical.GetPhysicalAtmosphere` gone, 6000) fixed by reading the atmosphere
  through `IParentBody`. The plasma's own rendering scope now binds the targets' render views
  (`RenderImage.GetRenderView()`) instead of `ImageView`, because the main depth became D32S8 (6035) and
  `ImageView` of a depth+stencil image is now a depth-only view while the scope binds it as the stencil
  attachment too (the pipelines already take the stencil format from `SetupGraphicsPipeline`). Re-verified
  unchanged: all nine hook signatures and argument names, the render order around glass and translucency, the
  light hook, the atmosphere and gas tables (files byte-identical), the aero mesh members, the profiler contract.
  `tools/aero_host.py` now references the ASP.NET Core shared framework (KSA logs through
  `Microsoft.Extensions.Logging`, which the DLL snapshot omits; the host failed on 5949 too). Verified: compile,
  core checks (926), inspect_host (26), aero_host (124), stage and archive validation, scenario format checks.
  In game (harness, the installed 6067, `low` profile at 1920x1080 without MSAA): `smoke` 15/15,
  `entry-conditions` 42/42, `iva` 66/66, `hook-cost` 50/50, `game-profiler` 44/44, `gas-body` 145/145,
  `mods-menu` 108/108 after a scenario fix (below). The pictures show sheath, wake, streamers and sparks at 80, 60
  and 45 km and nothing at 20 km; the hull-glow-only picture lights only the hull's leading rims; from the
  capsule's seat the plasma fills the window (4 of 4 draws before the glass) and lights the cabin from 2 windows.
  Hook cost: idle 0.0018 ms, glowing 0.0111 ms frame hook and 0.0108 ms render hooks, 0 bytes over 601 frames;
  profiler rows frame 0.01, lights 0.001, draw 0.0098 ms, GPU 0.163 ms of a 4.4 ms GPU frame. Then the `high`
  profile (antialiasing `MultisampleX2`) with `vesselCubemapReflections = true` (read back true in game):
  `entry-conditions` 42/42 and `iva` 66/66, the same pictures. The game log had `[sky-fawkes] Ready.` and no
  `sky-fawkes needs`, no `[sky-fawkes] ... failed`, no Vulkan or pipeline error, in both launches. On `high` a
  row of dark blocks shows on the clouds near the horizon with the effect on and off alike: the game's, not the
  mod's. `mods-menu` failed at its auto-hide step (`top.menu.barShown` false) in two runs: the game reveals an
  auto-hidden bar only while `ImGui.GetMousePos().Y` (desktop coordinates under multi-viewport) is under one line
  height, and the harness opens the window at desktop (60, 60), client area at y 72, so no pointer inside the
  window can reveal it. The code is the same in 5949; the scenario now moves the window to desktop y = 0 for that
  part and puts it back. Not verified: shader compilation (no Vulkan SDK on the machine; the deployed shaders
  compiled and ran in game), ray-traced IVA (`high-rt`), terrain passing in front of the plasma.
* **2026.11.25.5949**: the build the mod was written and run on (`mods/sky-fawkes/docs/DESIGN.md` 9.1).
