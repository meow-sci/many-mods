---
type: Touchpoint Map
title: sky-fawkes game touchpoints
description: Where sky-fawkes (volumetric re-entry plasma) meets KSA - eleven Harmony hooks, the atmosphere and flight-state reads, the game's aero voxelizer in instances of its own, compute and draw passes recorded into the game's command buffer, point lights and the game profiler; its riskiest surfaces are the voxelizer's buffers and the main view's render target (depth resolve, colour attachment, pass order).
tags: [ksa, upgrade, sky-fawkes, rendering, shaders, lighting, celestials, atmosphere, aero, vehicles, lifecycle, profiler, imgui]
resource: ../../../mods/sky-fawkes/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T14:30:00Z }
status: stable
---

# Summary

sky-fawkes samples every vehicle's flight state and the atmosphere it flies through each frame. For each vehicle that
glows it voxelizes the part meshes with `AeroVoxelizer` instances of its own, solves the gas round them in compute passes
recorded right after the game's own voxelization, and marches the result in each view right after
`SuperMeshRenderSystem.RenderTranslucencyPass` (or before the window glass from inside a cabin). Plus unshadowed point
lights. When the game moves: a missing hook target fails initialization with its name in the log (all are resolved before
anything is patched, and the mod's menu stays to show the fault); any exception in a hook is caught and latched, and the
renderer turns into a no-op with `[sky-fawkes] ... failed` once. A change of a render target, the pass order or the
voxelizer's **buffer layout** does **not** fail closed: it draws wrong, draws nothing, or raises Vulkan validation
errors. Those are the riskiest seams.

The mod's GLSL includes nothing of the game's, so `Global.glsl`, `Lighting.glsl` and the other shared includes cannot
move its offsets. It does read the voxelizer's fraction buffer by its layout.

# Fast path

```sh
dotnet build mods/sky-fawkes/SkyFawkes.slnx -c Release
dotnet run -c Release --no-build --project mods/sky-fawkes/tests/core/SkyFawkes.CoreChecks.csproj
dotnet run --file mods/sky-fawkes/tools/inspect_host.cs -- ../ksa-game-assemblies/current/dll/KSA.dll \
  artifacts/stage/sky-fawkes/SkyFawkes.dll --project mods/sky-fawkes/SkyFawkes.csproj   # 11 hook signatures and every game member used
python mods/sky-fawkes/tools/check_shaders.py  # compiles with the installed game's shaderc
python mods/sky-fawkes/tools/validate.py --source --stage artifacts/stage/sky-fawkes
mods/sky-fawkes/tools/check_all.sh             # all of the above
# in game (one GPU, one game at a time):
harness/ksa-agent --mod sky-fawkes launch --build
harness/ksa-agent --mod sky-fawkes run smoke
harness/ksa-agent --mod sky-fawkes run entry-conditions   # then iva, break-up, distance, hook-cost, game-profiler, gas-body, mods-menu
```

`inspect_host.cs` checks metadata (hook signatures, the voxelizer's members, all game types and members the mod was
compiled against); it says nothing about render targets or buffer layouts.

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
| `tools/inspect_host.cs:Targets` | all 11 hook targets, exact signatures and parameter names | typed-call | `KSA.dll` metadata | patch-install | low |

## Frame loop and simulation

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/ReentryRuntime.cs:Frame` | `Program.VehiclesInFrame`, `ControlledVehicle`, `EditorFlag`, `Editor`, `FrameNumber` | typed-call | `KSA/Program.cs` | silent-inert | medium |
| `src/Runtime/ReentryRuntime.cs` | `Universe.CurrentSystem`, `GetSimulationSpeed()`, `GetAchivedSpeedFraction()`, `GetLastSimStep()`, `IsPaused` | typed-call | `KSA/Universe.cs`, `KSA/SimStep.cs` | wrong-draw | medium |
| `src/Runtime/ReentryRuntime.cs`, `src/Core/Gpu/CraftShape.cs` | `Vehicle.BoundingBoxHalfExtentsAsmb`, `Vehicle.Props.GeometricCenterAsmb`, body axes (`VehicleReferenceFrameEx`, `BODY2UPFRAME`) | typed-call | `KSA/Vehicle.cs`, `KSA/VehicleProperties.cs`, `KSA/VehicleReferenceFrameEx.cs` | wrong-draw | medium |
| `src/Runtime/VehicleEffect.cs` | `Vehicle.Id`, `Vehicle.IsDisposed` (effects keyed by vehicle) | typed-call | `KSA/Vehicle.cs` | silent-inert | low |

## Celestials and atmosphere

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/FlightSampler.cs:Sample` | `Vehicle.Parent` (`IParentBody`) -> `GetPhysicalAtmosphere()` (on `Celestial` since 6000), `GetCci2Cce()` | typed-call | `KSA/IParentBody.cs`, `KSA/Celestial.cs`, `KSA/Vehicle.cs` | compile, silent-inert | medium |
| `src/Runtime/FlightSampler.cs:Sample` | `PhysicalAtmosphere.Height`, `ComputeConditionsAtAltitude(double)`, `Mixture.ComputeSpeedOfSound(double)` | typed-call | `KSA/PhysicalAtmosphere.cs`, `KSA/AtmosphericMixture.cs` | wrong-draw | medium |
| `src/Runtime/FlightSampler.cs:Sample` | `ref readonly Vehicle.PhysicsEnvironment` (`ClosestParent`, `AtmosphericDensity/Pressure/Temperature`, `SpeedOfSound`), `GetBarometricAltitude()`, `GetSurfaceVelocityCci()`, `Body2Cce`, `Situation.HasAnyContact()` | typed-call | `KSA/PhysicsEnvironment.cs`, `KSA/Vehicle.cs`, `KSA/SituationEx.cs` | wrong-draw | medium |
| `src/Runtime/VehicleEffect.cs:SmoothAirflow` | `Vehicle.Body2Cce` holds the attitude the frame is drawn with at the frame hook, so after `Universe.ApplyVehicleSolvers()`; the airflow is smoothed in CCE axes | typed-call | `KSA/Vehicle.cs`, `KSA/Program.cs:PrepareFrame` | wrong-draw (plasma trails behind a craft that tumbles; `tumbling-debris`) | medium |
| `src/Runtime/ReentryRuntime.Gas.cs:WithAtmosphere` | `CelestialSystem.All` (`LookupCollection<Astronomical>.Get/AsSpan`), `(body as IParentBody)?.GetPhysicalAtmosphere()` | typed-call | `KSA/CelestialSystem.cs`, `KSA/Celestial.cs`, `KSA/Barycenter.cs`, `KSA/StellarBody.cs` | compile | medium |
| `src/Runtime/AtmosphereCache.cs` | `AtmosphericMixture.Id`, `Components` (`AtmosphericComponent`) | typed-call | `KSA/AtmosphericMixture.cs` | wrong-draw | low |
| `src/Runtime/GameShockGas.cs` | `AtmosphericMixture.FrozenConditions` (`ThermalCondition`), `EquilibriumConditions` (`EquilibriumGasTable.LnEnthalpy/LnPressure/Properties`), `ComputeEnthalpy`, `ComputeEquilibriumState`; units J/kg from 0 K, Pa | typed-call | `KSA/AtmosphericMixture.cs`, `KSA/EquilibriumGasTable.cs` | wrong-draw (falls back to the built-in model with a log line) | medium |
| `tests/game/scenarios/gas-body.json` | body ids with an atmosphere: Earth, Venus, Mars, Jupiter, Io, Saturn, Titan, Uranus, Neptune, Triton, Pluto | content-id | `Content/Core/Astronomicals.xml`, `SolSystemAstronomicals.xml` | silent-inert | medium |

## Vehicles and the aero voxelizer

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs:Install` -> `PlasmaRenderer.Gather` | `AerodynamicEffectsRenderer.GatherVoxelSources()` postfix: the point of the frame where part transforms are flushed and may be read | harmony-postfix | `KSA/AerodynamicEffectsRenderer.cs`; caller in `Program.OnFrame` | patch-install, silent-inert | high |
| `src/Runtime/GameHooks.cs:Install` -> `CrewShapes.Add` | `AeroVoxelSourceGatherer.Gather(PartTree tree, AeroVoxelSourceType sourceType, AeroVoxelSources sources)` postfix, static; argument names bind. Runs inside `AeroVoxelVolume.Gather`, before it compares the sources with the last ones. If the game starts gathering seated kittens itself, drop this | harmony-postfix | `KSA/AeroVoxelSourceGatherer.cs`, `AeroVoxelVolume.cs` | patch-install, wrong-draw | med |
| `src/Rendering/CrewShapes.cs` | `AeroVoxelSources.AddMesh`, `AddBounds`; mesh id `SphereLowPoly` (a ball of radius 1); `PartTree.Modules.Get<IVASeat>`, `IVASeat.AssignedKittenHash`, `Renderable`, `GetSeatedBonePointAsmb` (gives the place in the axes of the seat's part), `KittenLocomotionTuning.Current.SeatedOffset`, `KittenRenderable.TryFindBoneIndex`, `Part.ComputeMatrixAsmb2VehicleAsmb` | typed-call, content-id | `KSA/AeroVoxelSources.cs`, `IVASeat.cs`, `KittenRenderable.cs`; `Content/Core/DefaultAssets.xml` | compile, wrong-draw | med |
| `src/Rendering/CrewShapes.cs:Balls` | bone names of the kitten's skeleton (`JawJoint_M`, `Chest_M`, `Spine1_M`, `Root_M`, `Shoulder_*` ... `Toes_*`); one that is missing is left out | content-id | `Content/Core/Characters/Kitten/KSA_Cat.gltf` in an installed game, joint names | silent-inert | med |
| `src/Runtime/GameHooks.cs:Install` -> `PlasmaRenderer.Compute` | `AerodynamicEffectsRenderer.Voxelize(CommandBuffer commandBuffer, int frameIndex)` postfix; argument names bind. Must be outside any render pass and before the first view | harmony-postfix | `KSA/AerodynamicEffectsRenderer.cs`; caller in `Program.RenderGame` | patch-install, validation-error | high |
| `src/Rendering/GasVoxels.cs` | two own `AeroVoxelizer` (constructor `(Renderer, int framesInFlight, int cells)`, `SetResolution`, `CellsOnLongestAxis`, `Voxelize(commands, frameIndex, volumes)`, `ToShaderData(volume).FirstFractionsCell`, `DescriptorSet`, `DescriptorSetLayout`, `Dispose`), `AeroVoxelVolume` (constructor `(Vehicle, int slot)`, `Gather(AeroVoxelSourceType.PartMeshes, force:)`, `NeedsVoxelizing`, `MeshCount`, `Cells`, `CellSize`, `GridOriginAsmb`) | typed-call | `KSA/AeroVoxelizer.cs`, `AeroVoxelVolume.cs`, `AeroVoxelSourceType.cs`, `AeroVoxelSourceGatherer.cs` | compile, wrong-draw | high |
| `Assets/Shaders/GasSolid.comp`, `GasPick.comp`, `GasEmitters.comp` | binding 8 of the voxelizer's descriptor set: one uint per cell, unorm8 open fractions of the -X, -Y, -Z faces and the volume, from `FirstFractionsCell`, x fastest | shader-anchor | `Content/Core/Shaders/Aero/Voxelization/AeroVoxelizeFractions.comp`, `AeroVoxelGrid.glsl` | wrong-draw | high |
| `src/Rendering/GasVoxels.cs:Gather` | identity of `Vehicle.Parts` and `PartTree.Aerodynamics.Mesh`: a new object means parts came, went or deployed (otherwise found within half a second or more by collecting again) | typed-call | `KSA/PartTree.cs`, `KSA.Aero/Aerodynamics.cs` | silent-inert | low |

## Rendering: passes, targets and pipelines

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs:Install` | `SuperMeshRenderSystem.RenderTranslucencyPass(IViewport viewport, CommandBuffer commandBuffer, bool useCustomRenderPass)` postfix; argument names bind | harmony-postfix, field-injector | `KSA/SuperMeshRenderSystem.cs`; callers `Program.RenderGame` and `Program.RenderViewport` | patch-install, silent-inert | high |
| `src/Runtime/GameHooks.cs:Install` | `PartModelGlass.Shared.WriteCommandsColor(CommandBuffer, IViewport, int)` prefix (main view from inside a vehicle) | harmony-prefix | `KSA/PartModelGlass.cs`; order in `Program.RenderGame`: exhausts -> `ApplyTransparenciesMsaaIfEnabled` -> glass -> translucency -> particles -> `ResolveAttachments` | wrong-draw | high |
| `src/Rendering/PlasmaRenderer.Draw.cs:DrawView` | `viewport.OffscreenTarget`: `ColorAttachment.GetRenderView()` (multisampled when there is one; the game resolves it afterwards), `DepthImage` **sampled** through its depth-only `ImageView` and already resolved at that point; `BarrierBatch` with `ImageBarrierInfo.Presets.DepthSampledReadF`, `ColorAttachmentReadWrite`, and `DepthStencilAttachmentReadWrite` to put the depth back | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `RenderImage.cs`, `TargetImage.cs`, `BarrierBatch.cs`, `ImageBarrierInfo.cs`; `Program.RenderGame` (depth resolve before glass) | validation-error, wrong-draw | high |
| `src/Rendering/PlasmaRenderer.Resources.cs:ViewPipelines` | pipelines by `RenderTarget.Samples` and colour format, no depth attachment; `PipelineCaches.Shared`, `Presets.*` | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `Core/PipelineCaches.cs` | validation-error | high |
| `src/Rendering/PlasmaRenderer.Draw.cs` | `Program.CompositeViewportSizeOverride`, `IViewport.Size`, `Camera.MVP` (reverse-Z projection: far is depth 0), `IsSphereOutsideFrustum`, `Camera.Following`, `Vehicle.GetMatrixAsmb2Ego(camera)` | typed-call | `KSA/Program.cs`, `KSA/Camera.cs`, `RenderCore.Cameras/Camera.cs` | wrong-draw | medium |
| `src/Rendering/PlasmaRenderer.cs:IsPlasmaView` | `ViewportRegistry.Views`, `IViewport.Visible/Type/HasAny(RenderVehicles)/LightMode`, `ViewportEx.IsMain/RendersInterior`; only `ViewportType.Main` and `Secondary` (6016 `ReflectionProbe` views are skipped) | typed-call | `KSA/ViewportRegistry.cs`, `KSA/ViewportEx.cs`, `KSA/ViewportType.cs` | silent-inert | medium |
| `src/Rendering/GasBox.cs`, `PlasmaRenderer.Resources.cs` | `RenderImage.CreateVolumeStorage`, mapped and device-local buffers, descriptor layouts, pools and writes, `RetiredResourceQueue.Retire` (frees what frames in flight may use); `RenderImage.Generation` of the view's depth image, which goes up when `Rebuild` replaces it (its handles can come back) | typed-call | `KSA.Rendering/RenderImage.cs`, `RetiredResourceQueue.cs`, `RenderCore/Utils.cs` | compile, crash | medium |

## Shaders and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `Assets/sky-fawkes.xml`, `src/Rendering/PlasmaRenderer.Resources.cs` | 18 `<Shader Id Path>` assets `SkyFawkes_*` (ten compute, eight graphics stages); `ModLibrary.TryGet<ShaderReference>` and `ShaderReference.Shader` (the module is replaced on recompile: pipelines are then rebuilt) | content-id, xml-schema | `KSA/ShaderReference.cs`, `KSA/ModLibrary.cs` | silent-inert | medium |
| `Assets/Shaders/**` | the game's shader compiler (shaderc, includes resolved relative to the including file, no include path); no game include | shader-include | `KSA/ShaderReference.cs` | validation-error | low |

## Lighting

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/GameHooks.cs:Install` | `Program.UpdateRenderingResources(int frameIndex)` prefix: lights are added after the game clears and before it writes them | harmony-prefix, lifecycle | `KSA/Program.cs` | silent-inert | high |
| `src/Rendering/PlasmaRenderer.Lights.cs:AddLight` | `Program.LightSystem` (`ILightSystem.CreateLightInstance(Light, IViewport)`), `Light.CreatePointLight`; intensity / distance² falloff | typed-call, shader-anchor | `KSA.Rendering.Lighting/*`, `Content/Core/Shaders/Lighting/PunctualLighting.glsl`, `PbrMaterial.frag` (deferred meshes) | wrong-draw | medium |
| `src/Rendering/PlasmaRenderer.Lights.cs:AddWindowLights` | `LightModule.PointLightsRayTrace` (16 slots, cleared in `RenderGame` when not IVA), `Program.Instance.IsRaytracingActive`, `GameSettings.Current.Graphics.IVARayTracing`, `ViewportOptionFlags.UseRaytracing` | typed-call | `KSA/LightModule.cs`, `KSA.Rendering.Raytracing/RaytracingRenderer.cs`, `KSA/GameSettings.cs` | wrong-draw | medium |
| `src/Rendering/PlasmaRenderer.Lights.cs:GatherWindows` | `vehicle.Parts.Modules.Get<PartModelGlassModule>()`, `PartModelGlass.Template.Mesh.Value`, `MeshReference.PositionsCompare/BoundsCenter/BoundsRadius`, `Part.PositionVehicleAsmbOffset` | typed-call | `KSA/PartModelGlassModule.cs`, `KSA/PartModelGlass.cs`, `KSA/MeshReference.cs`, `KSA/Part.cs` | wrong-draw | medium |

## Profiler and UI

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/GameProfiler.cs` | `Profiler.GetOrRegisterTag`, `Profiler.MainThread.IsActive/Begin/End`, `Profiler.Gpu.IsActive/Begin/End`, `IProfilerSource.Frames/LastCompleteFrameIndex/CurrentFrameIndex`, `ProfilerFrame`, `Sample`, `ProfilerWindowBase.TicksToMs` | typed-call | `KSA/Profiler.cs`, `KSA/CpuProfiler.cs` (6007: `Begin/End` test only `_frameInitialized`), `KSA/GpuProfiler.cs` | crash (profiler throws on an open zone) | medium |
| `tests/game/scenarios/game-profiler.json` | `reflect.call KSA.ProfilerUi.ToggleWindow`, `reflect.get KSA.ProfilerUi.IsWindowOpen` | reflection-string | `KSA/ProfilerUi.cs` | silent-inert | high |
| `tests/game/scenarios/wing-walker-seats.json` | wing-walker's `wingwalker.assign` and part ids `Unscience_WingWalker_Seated`, `Unscience_WingWalker_Standing` (design `capsule-riders`) | content-id | `mods/wing-walker/src/Game/AgentCommands.cs`, `mods/wing-walker/assets/WingWalker.xml` | silent-inert | low |
| `tests/game/scenarios/iva.json` | `reflect.set KSA.Program.MainViewport.IvaController.LastFollowing` | reflection-string | `KSA/GameViewport.cs`, `KSA/IVAController.cs` | silent-inert | high |
| `tests/game/scenarios/second-view.json` | `reflect.call KSA.ViewportRegistry._gameViews[1].SetVisible`, `.GetCamera().SetFollow(IFollowable, bool, bool, bool)` | reflection-string | `KSA/ViewportRegistry.cs`, `KSA/GameViewport.cs`, `KSA/Camera.cs` | silent-inert | medium |
| `tests/game/scenarios/mods-menu.json` | `reflect.set KSA.GameSettings.Current.Interface.AutoHideMenuBar`; pointer positions of the flight menu bar; the auto-hidden bar's reveal test in `Program.DrawMenuBar` (`ImGui.GetMousePos().Y > GetTextLineHeightWithSpacing()`, desktop coordinates with multi-viewport on, so the scenario moves the window to desktop y = 0 for that part) | reflection-string, imgui | `KSA/GameSettings.cs`, `KSA/Program.cs` (`DrawMenuBar`) | silent-inert | high |
| `src/Runtime/ReentryRuntime.Ui.cs` | Brutal.ImGui (`ImGui.*`, the menu entries), `Program.DrawUI` (the Mods menu headers, `ImGuiHelper.BeginMenu` and `Program.HoveredViewport` are in `shared/ModsMenu`) | imgui | `KSA/ImGuiHelper.cs`, `Brutal.ImGuiApi/*` | compile | low |
| `src/Runtime/ReentryRuntime.Ui.cs:DrawSettingsWindow` | Settings window in the game's console style: `ConsoleStyle.BeginWindow` (id `SkyFawkes.Settings`, ImGui name `##SkyFawkes.Settings`, signature `MSC-SFX`; `NoScrollbar \| NoScrollWithMouse`; size and condition from `shared/ConsoleUi` `ConsoleWindowFit`), `BeginBody`/`EndBody`, `PushWidgetStyle`/`PopWidgetStyle`, `BeginFooter`/`FooterStatus`/`FooterWarning`/`EndFooter`, `EndWindow`, `ContentAvailWidth`, `FrameHeightPx`; `ConsoleWidgets.Segmented` (tabs), `BeginRow`/`EndRow`, `ItemTooltip`; rows, drag wells, combos and buttons through `shared/ConsoleUi` (rows in `shared.md`); `ImGui.Selectable` in the Gas From list, `ImGui.BeginDisabled`, `SetClipboardText` | typed-call | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs`, `shared/ConsoleUi/ConsoleUi.cs` | compile; silent-inert | medium |
| `src/Runtime/ReentryRuntime.Ui.cs:Track`, `SettingsUiJson` | `ConsoleUi.LastControl`, `ConsoleUi.CloseButton`, `ImGui.GetItemRectMin/Max` (Gas From items), `GetMainViewport().Pos`; tab points are five equal `Segmented` segments across `ContentAvailWidth` x `FrameHeightPx` (the game's own split): control points for the harness pointer (`settings-window`, `settings-fields`) | imgui | `Brutal.ImGuiApi/ImGui.cs`, `KSA/ConsoleWidgets.cs` (`Segmented`) | silent-inert (a scenario click misses) | low |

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
* **Aero**: `AeroVoxelizer`, `AeroVoxelVolume`, `Shaders/Aero/Voxelization/*`, "voxel"; `PartTree.Aerodynamics`; and
  `AerodynamicEffectsRenderer` (6005: the game's own aerodynamic effects renderer; so far voxelization and a debug view only, no stock
  re-entry glow. When it starts drawing, decide how the two effects coexist).
* **Lifecycle**: `Program.OnFrame`/`OnFrameEditor`, `UpdateRenderingResources`, `OnGameLoaded`, `Dispose`,
  `SaveSystemRestart`, `ModLibrary.LoadAll`, StarMap releases.
* **Profiler**: `Profiler`, `CpuProfiler`, `GpuProfiler`, `ProfilerUi`.

# In-game acceptance

* `smoke`: sky-fawkes healthy, its menu hook installed, a picture can be taken.
* `entry-conditions`: at four fixed entry conditions the mod solves and draws, and the picture shows the layer, trail,
  streamers and sparks over the hull, with the craft's outline sharp (its depth is sampled).
* `tumbling-debris`: a booster that spins has its plasma on the side that meets the air, in every picture.
* `break-up`: the pieces of a craft that comes apart glow, each with gas of its own.
* `distance`: the craft stays a bright streak as the camera backs away.
* `iva`: from the seat all of the main view's draws are recorded before the glass and the plasma shows through
  the windows; from outside none are.
* `hook-cost`: zero bytes allocated per frame by the hooks, about 2 us with nothing glowing.
* `game-profiler`: the mod's four main-thread rows and its GPU rows record time while the Profiler window is open.
* `gas-body`: every body with an atmosphere gives its gas from the game's equilibrium table.
* `mods-menu`: Mods > Sky Fawkes works with the pointer, with the menu bar shown and set to hide itself.
* `settings-fields`, `large-craft`, `capsule` as needed (docs in `mods/sky-fawkes/docs/game-tests.md`).
* Once on the `high` profile (the game's default MSAA x2) as well as `low` (no MSAA): `entry-conditions` and
  `iva`, ideally with `graphics.vesselCubemapReflections = true` in the instance's `settings.toml`.
* The game log: no `sky-fawkes needs ...` (missing hook), no `[sky-fawkes] ... failed`, no Vulkan validation
  message naming a sky-fawkes pipeline or the offscreen depth/stencil attachment.

# Upgrade history

* **On 2026.12.7.6067, after the upgrade**: the mesh renderer was replaced by the volumetric one. Gone with it: the reads
  of the aero mesh's panels, mesh uploads, the own depth and stencil attachment, and `tools/aero_host.py`. New: the two
  `AerodynamicEffectsRenderer` hooks, the own `AeroVoxelizer` instances and the sampled depth. The record below is of the
  old renderer; the new one's runs are in `mods/sky-fawkes/docs/DESIGN.md` 9.1.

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
