---
type: Reference
title: Game subsystems
description: Cross-index from each game subsystem (renderer, shaders, celestials, clutter, parts, IVA, UI, input, lifecycle...) to the mods that touch it and what to watch in the game's sources.
tags: [ksa, upgrade, index, rendering, shaders, celestials, parts, ui, input, lifecycle]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T14:30:00Z }
status: stable
---

# How to use

Read the new build's `version.json` changelog and its `diff -rq` against the previous build, then find each
changed area below. Every mod named in its row has rows in its [touchpoint map](index.md#touchpoint-maps) that
must be re-checked. Paths are under `ksa-game-assemblies/current/decomp/` (C#) or `current/Content/Core/`
(shaders, XML). "Changelog words" are terms that show up in the game's commit notes for that area.

When a mod starts touching a subsystem, add it to that row in the same commit (see
[maintenance](maintenance.md)).

# Renderer

The development harness also has an opt-in [native asset renderer](mods/agent-bridge-studio.md).
Check it on changes to GLB or XML import, shared device meshes, bindless textures, part instancing,
camera and terrain updates, lighting uniforms, cascade shadows or renderer shutdown.

The fastest-moving area of the game and the source of most silent breaks. Builds 5950-6056 replaced the forward
mesh path with deferred shading; expect more of this.

| Area | Watch in the game | Changelog words | Mods |
|---|---|---|---|
| Render targets, formats, views | `KSA.Rendering/RenderTarget.cs`, `RenderImage.cs` (`ImageView` vs `GetRenderView()`, `HasStencil`), `TargetImage.cs`, `MultiRenderTarget.cs`, the main depth format in the `Program` renderer constructor (D32SFloatS8UInt since 6035), `ImageBarrierInfo` presets, `RenderCore.Pipelines/SimplePipelineCreator.cs` | render target, depth format, stencil, MSAA, DCC, attachment | sky-fawkes, purrtty, shared (ProjectedDecals, ThugLife), unscience (doh, humble-arteest), purr2d2 |
| Pre-pass and g-buffer | `KSA/PrePassRenderer.cs`, `OpaquePrePassData.cs`, `TranslucentPrePassData.cs`, `PrePassData.cs`, `KSA.Rendering/DynamicRendering.cs`, `IDynamicRendering.cs`, `RenderingInfo.cs`, `Content/Core/Shaders/Common/GBuffer.glsl` | pre-pass, g-buffer, material ID, resolve | shared (ProjectedDecals: g-buffer normals), purr2d2 (rewrites `MeshNormalIndirect.frag` for clutter tint and foliage), wobbly-windows (coverage stamps), unscience |
| Deferred lighting | `KSA.Rendering/PbrMaterialRenderer.cs`, `ShadowPrePass.cs`, `Shaders/PbrMaterial.frag`, `PbrMaterialShadowPrePass.frag` | deferred, PBR material, shadow pre-pass | shared (ProjectedDecals mirrors its lighting), shared (IvaRendering interiors), sky-fawkes (point lights), floaty (cabin), unscience (paint, materials) |
| Frame pass order | `KSA/Program.cs` `RenderGame` / `RenderEditor` / `RenderViewport` (exhausts, `TransparenciesMsaaResolve`, `PartModelGlass.WriteCommandsColor`, `SuperMeshRenderSystem.RenderTranslucencyPass`, `ResolveAttachments`, `GizmoPass.Run`, sun bloom, underwater) and `SuperMeshRenderSystem.ClearBuckets` callers | pass, resolve, bloom, translucency | sky-fawkes, purrtty, shared (ProjectedDecals, ThugLife, ExternalCrew), wing-walker, ooo-rovers-core (open seats), spacecat-spiff (editor kitten after `ClearBuckets`; equipment before the part upload) |
| Viewports | `KSA/ViewportType.cs` (`ReflectionProbe` since 6016), `ViewportRegistry.MAX_VIEWPORTS` (14 since 6016), `ViewportEx.cs`, `GameViewport.cs` (`DisplaySize`, `FitToMain`), `KSA.Rendering/VesselReflectionProbe.cs`, `Program.ReceivesVesselReflectionProbe` | viewport, camera window, cubemap reflections, reflection probe | **every mod that draws per viewport**: blasto, sky-fawkes, purrtty, wing-walker, ooo-rovers-core (open seats), floaty (cabin view), unscience, spacecat-spiff (probe skip for the kitten's equipment) |
| Part instance rendering | `KSA/PartModelRenderer.cs`, `PartTreeRenderData.cs` (`StateBit` flags: 6067 added `RECEIVES_REFLECTION_PROBE` = 8192), `PartTree.UpdateRenderData` / `Compose*`, `PartSelectedRenderer.cs`, `InstancedRenderTechnique.cs` | part instancing, highlight, state bits | purrtty (status light bits 6/7), purr2d2 (clutter tint marker, bit 14 since 6067), unscience (paint encoding above the state bits), shared (IvaRendering), wing-walker, spacecat-spiff (EVA equipment submitted in a `PartModelRenderer.UpdateRenderData` prefix), ooo-electrics (marker emission controlled by the part light switch) |
| UI coverage mask | `KSA/UiCoverageMaskSystem.cs`, its stamp sites in `PrePassRenderer.cs` | UI mask, coverage | wobbly-windows, purrtty |
| Planet terrain pipelines | `KSA/PlanetRenderer.cs` (fields, `BuildRenderPipeline`, `CreateRenderPipelines` and every pipeline field it stores, `Render`), `KSA.Rendering.Planet/*` | planet shader, tessellation, terrain pre-pass, shadow | blasto (private pipelines and a transpiler) |
| Particles and exhaust | `KSA.Rendering.Particles/*`, `VolumetricExhaustRenderer.cs`, `Content/Core/ParticleEmitterAssets.xml` | particles, exhaust, volumetric | blasto (dust), sky-fawkes |
| Aero effects | `KSA/AerodynamicEffectsRenderer.cs`, `AeroVoxel*.cs` (6005) | voxelization, aero effects | sky-fawkes (the game may one day draw its own re-entry glow), purr2d2 (its runtime collider meshes are voxelizer sources) |
| Shared mesh buffers | `KSA/DeviceMeshInterleaved.cs` (`Shared.BuildBuffers` / `Rebuild`, usage flags: always `StorageBufferBit` since 6005), `MeshReference.AddToInterleavedBuffers`, `ColliderModule.Template.OnDataLoad`, readers that bind the buffers whole (`AeroVoxelizer.AreMeshBuffersReplaced` / `PrepareBuffers`, ray tracing, thumbnails) | mesh buffer, interleaved, voxelization, BLAS | purr2d2 (slice arena, runtime growth behind a module-MVID gate, runtime fragment and collider uploads) |
| Ground clutter | `KSA/ClutterEcotypePhysicalData.cs`, `ClutterSparseTextures.cs`, `MultiCubeCellGrid.cs`, `ClutterCubeCellGrid.cs`, `GroundClutterRenderer.cs`, `KSA.Rendering/SparseCubeMap.cs` | clutter, sparse texture, collider lookahead | purr2d2 (slicing coverage), unscience (Pebbles: `SetCachedShader` / `ShaderKey`, `PlanetSparseTextures`) |

# Shaders

| Area | Watch in the game | Mods |
|---|---|---|
| Common includes | `Shaders/Common/Global.glsl` (UBO layout: 6056 added `inverseViewProjection`), `Lighting.glsl`, `Shared.glsl`, `TextureSet.glsl`, `SceneDepthTest.glsl`, `GBuffer.glsl`, `Lighting/*`, `CascadedShadows`, `CelestialShadows` | shared (ProjectedDecals compiles against them at runtime), unscience (free-fallin, humble-arteest), purr2d2 |
| Mesh shaders | `Shaders/Mesh/MeshIndirect.frag`, `MeshNormalIndirect.frag`, `ModelPbr.frag`, `UnlitMesh.*` | unscience (humble-arteest edits shader text by anchor), shared (ThugLife: `UnlitMesh.*`), purrtty (state bits 6/7), ooo-electrics (red channel as emission mask) |
| Planet shaders | `Shaders/Planet/Planet.{vert,frag}`, `PlanetTessEvaluation.tese`, `PlanetTessControl.tesc`, `PlanetDepth*`, `PlanetShadowPrePass.frag`, `Common/Planet.glsl` | blasto (text anchors, set 2 binding 13, location 7) |
| Tone mapping | `Tonemapping.glsl`, `CompositeData`, HDR output | purrtty (CPU inverse LUT) |

Mods whose GLSL includes nothing from the game (sky-fawkes, wobbly-windows) are immune to include changes but
not to format and pass changes. Validate mod shaders with the game's own shaderc (`Brutal.ShaderC`) when
`glslc` is not installed; CI installs `glslc` on Linux.

# Celestials, terrain and atmosphere

| Watch | Changelog words | Mods |
|---|---|---|
| `KSA/Celestial.cs`, `CelestialTerrain.cs` (terrain sampling since 5999), `CelestialTemplate.cs`, `Astronomical.cs`, `AstronomicalTemplate.cs`, `IParentBody.cs` (`GetPhysicalAtmosphere`; atmosphere, ocean, clouds moved to `Celestial` in 6000), `PhysicalAtmosphere`, `AtmosphericMixture`, `CopyOnWriteList.cs` (orbiting children since 6036) | terrain, biome, atmosphere, ocean, celestial, orbit | blasto (height, biome), sky-fawkes (atmosphere, shock gas), unscience (kiwis-marbles, rocky-mcrock-face, godzilla, sphinx), spacecat-spiff (surface gravity and atmosphere size its engines) |

# Vehicles, parts and content

| Area | Watch in the game | Mods |
|---|---|---|
| Vehicle solvers and workers | `Universe.ExecuteNextVehicleSolvers` / `ApplyVehicleSolvers` (and their position in `Program.PrepareFrame`), `LimitNextStep` / `GetJobSimStep` (`_stepLimitTime`), `Vehicle.PrepareWorker`, `Vehicle._threadWorkerUpdateState`, `_manualControlInputs`, `VehicleUpdateState.UpdateModules` / `PrepareFromVehicle` / `IsKitten`, `RocketNozzleState`, `Vehicle.SpawnSubPartDebris`, `PhysicsStates.ComputeDerivatives` / `ComputeAerodynamicLoads` | floaty, blasto (nozzle capture), unscience (eternal-flame, garrys-torch, kitchen-sink), spacecat-spiff (frame hook prefix, `IsKitten` cleared for flying kittens, air torque cancelled), the-dish (frame hook prefix, `TakeOffRails` beside a turning dish, displaced volume), ooo-rovers-core (clock pace: `ApplyVehicleSolvers` postfix, `Universe.LimitNextStep` honoured by `GetJobSimStep`), home2 (`_threadWorkerUpdateState`, `Vehicle.CreateVehicle` / `Teleport` at `InputEvents.ApplyInputEvents`) |
| Physics bubble, contacts and rest | `PhysicsBubble.cs` (`UpdateLadderParkStates`, `ComputeBubbleUnconstrainedTime`, `FullPhysicsConstrainedStep` / `FullPhysicsUnconstrainedStep`, `_vehicleStates`), `ConstraintSim.cs` (`DetectCollisions`, `Simulate`), `LadderPark.cs`, `CollisionAvoidancePair.cs`, `PairFreeFlight.cs`, `PhysicsStepLimit` | home2 (parking on the drum), ooo-rovers-core (`Simulate` prefix) |
| Control authority and comms | `Vehicle.Authority`, `ControlAuthority`, `ControlsLockout`, `Vehicle.ComputeAuthority`, `CommsRules.xml`, `Antenna.cs` (6050-6060) | floaty (RCS puff), wing-walker (riders as command points), unscience (Blinky ignition; `HoldWithoutSignal`, `GameRules.RequireSignal`), spacecat-spiff (ignition relies on `KittenEva.Authority`), the-dish (`CommsNetwork.PathHome` / `RelayingFor` / `Explain`, `Antenna` part data) |
| Life support and tanks | `Habitat.ComputeFullLoad`, `HabitatTemplate.MaxMeals`, `LifeSupport.xml`, `Tank*.cs`, `ResourceTransfer.cs` (5958, 5970, 5991, 6020, 6022) | wing-walker (seat habitat, Beverage Cooler), spacecat-spiff (tummy tank: `ApplyTankAssignments`, `Tank.Refill` in flight) |
| Part content and inheritance | `Content/Core/Core*.xml` rows mods inherit with `Parent=`, `MeshAtlasFileReference.GetMeshId` (6043 skips `_Col*` meshes in render atlases unless host-only), `ColliderModule`, `MeshReference.AddToInterleavedBuffers` (6005), `PowerConsumer`, SubPart templates; required attributes (6045 made `Name` required on destination rows and orbit rules) | floaty, purrtty (Flat Terminal), wing-walker, unscience (blinky, its-so-shiny, zippo), spacecat-spiff (CorePropulsionA / CoreFuelTankA meshes, materials, exhaust, sound and `MMH_NTO` by `Ref`; parts attached in flight), the-dish (own part, antenna, battery and hulls), ooo-rovers-core (native part XML, custom PreGame components, virtual wheel launch bounds via `PartTree.ComputeSpawnBoundingBoxAsmb`), ooo-launch-complex (carts and static site XML), ooo-electrics (new parts, KTX2 maps and host-only hulls), home2 (own part of 199 primitive colliders, balls, stock docking ports) |
| Structural strength and crash loads | `PartStructuralLimits.cs` (`ResolveCrashTolerance`, `ReferenceContactSeconds`), `PartContactLoad.cs` (arming speed, contact area), `PartFailure.cs`, `PartTemplate.CrashTolerance`, `Content/Core/CoreLandingA*.xml` | magic-legs (the landing leg's `CrashTolerance`; a changed load model shows only in drop tests), home2 (`PhysicsBubble.DetectStructuralFailure`, for its balls) |
| Flight computer, helm and navball | `FlightComputer.cs` (modes, `RateHold`, `TrackTarget`, `CopyFrom` / `Helm2Asmb` / `Tnm2Asmb`), `Vehicle.Helm2Body`, `Vehicle.UpdateNavBallMarkers` / `NavBallMarkerData`, `Vehicle.IsFlightComputerDisabled`, `ThrusterController.RecomputeDynamicData` / `ManualControlMap`, `ThrusterControllerGlobalState`, `Vehicle.TeleportToLocation` / `GetInitialKinematicStateForLocation` | floaty (RCS puff: `RCSMode`, `ManualThrustMode`), spacecat-spiff (headward helm, navball marker, RCS mapping, feet-down placement, stability assist) |
| Lights | `LightModule.TemplateData`, `Part.LightSwitch`, `ILightSystem.CreateLightInstance`, `Light.CreatePointLight`, `Light.CreateSpotLight`, `KeyframeAnimationModule.ApplyAnimationTransforms` | floaty (cabin light), ooo-electrics (switchable markers, fixed beams and tilting heads), sky-fawkes (plasma lights), unscience (zippo, its-so-shiny), the-dish (aviation lights), home2 (point lights in the drum) |
| Saves and system swap | `GameSave.Populate`, `UncompressedSave.Write` / `ApplyLoaded`, `Universe.DeserializeSave` / `CreateSystem`, `SaveSystemSwap`, `Vehicle.SerializeSave`, `CreateVehicleFromSaveGameData`, `IVASeatData`, `UncompressedVehicleSave`, `GameSaves.UniverseSerializer` / `VehicleSaves.VehicleSerializer`, `XmlHelper.BuildAttributeOverrides`, `PartInstance.DropStaleConnectors`, `Part.GetReferenceWithChildren` | blasto, influenced, floaty (pod swap), purr2d2, unscience, spacecat-spiff (anchor record in `PartInstance.Components`), the-dish (`the-dish.json` beside a save) |

# Crew, IVA and editor

| Area | Watch in the game | Mods |
|---|---|---|
| IVA seats and kittens | `IVASeat.cs` (`UpdateSeatedRenderable` gained a reflection-probe flag in 6016, `IsCameraInThisSeat`, `GetSeatedModelPointAsmb`), `KittenRenderable`, `CharacterAvatar`, `KittenEva.BoardVehicle` → `Vehicle.AddCrew` (6023 native exact-seat boarding), `IVAController` | wing-walker, ooo-rovers-core (open seats), shared (IvaCamera, IvaRendering, ExternalCrew), floaty, unscience (doh, garrys-torch, kitten-animations), spacecat-spiff (`KittenEva` input and render overrides, `EVADoor.PerformEvaForSeat`), home2 (walking: `BuildKittenLocomotionFacts`, `AdvanceKittenLocomotion`, `KittenServoPrecomp`; a copy of `EVADoor.CreateKittenEva`) |
| Vehicle editor | `VehicleEditor.cs` (`_partIds`, `Dispose`, `OnMouseButton`, history), `EditorPartIds.cs`, `PartCloner.Gather`, `PartPicking.OnMouseButton` | influenced, wing-walker, ooo-rovers-core (open seats: shared ExternalCrew), unscience (dont-stifle-me), spacecat-spiff (editing a kitten: root guards, `DuplicateHighlightedPart` / `RequestNewVehicle` / `FinalizeNewVehicle`, `VehicleSaveData.Create`), the-dish (zenith pose while it is open), ooo-electrics (stock Lights category, surface and node mounting) |
| Cameras | `OrbitController.cs` (`GetFrame2Ecl`, `EditorOnScroll`, `OnFrame`), `FlyController.cs`, `IVAController`, `CameraReferenceFrame`, `VehicleEditor.CameraOffset` | spacecat-spiff (editor view and pan of a kitten), unscience (camera-controller-override), shared (IvaCamera), home2 (`GetFrame2Ecl`, the Surface frame in the drum) |

# UI, input and lifecycle

| Area | Watch in the game | Mods |
|---|---|---|
| ImGui binding | `cmp` the `Brutal.ImGui*.dll`; `Brutal.ImGuiApi/ImGuiContext.cs`, `Internal/ImGuiWindow.cs`, draw-data types; `ImGuiBackendVulkanImpl.RenderState` | wobbly-windows (native draw data), purrtty (draw callback) |
| Gauges | `GaugeCanvas.IsVisibleInAll`, `GaugeComponent.IsContextVisible`, `GaugeButtonFlightComputer.IsDisabled` / `PackData`, `GaugeCanvas.AllCanvases` | spacecat-spiff (EVA/vessel context and button-policy transpilers), unscience (You Didn't See Anything hides the stock gauge windows found through `AllCanvases`) |
| Game windows and menus | `KSA/ConsoleStyle.cs` (5968 collapse, 6053 clamp), `ConsoleWidgets.cs`, `ImGuiWindow.cs`, `ImGuiHelper.cs`, `Program.DrawProgramMenusHook`, `DrawMenuBar`, `ConsoleWindow.Print` | every mod with a window or menu (multi-entry menus through `shared/ModsMenu`); wobbly-windows (window internals) |
| Part menu and details window | `Part.ShowContextMenu`, `Part.ShowControlFromHereItem`, `Part.OnDrawUi` (both call the first), `KeyframeAnimationModule.ShowContextMenu` (stock Deploy / Retract or Actuate), `PowerConsumer.DrawStateInfo` | ooo-electrics (Light Switch and Actuate), the-dish (Track / Stow / Manual on the part) |
| Input | `Program.OnKey` dispatch order, `DispatchKeyEvent`, `GameSettings.OnKeyAll`, `InputAction`, `KfsTextBoxWidget.IsTyping` (5972), `Program.OnMouseButton` / `OnCursorPos` | shared (KsaAbstractions HotkeyGuard: influenced, unscience, wing-walker), purrtty, wobbly-windows, blasto, spacecat-spiff (`KittenEva.OnKey` / `ProcessInput` prefixes, `Vehicle` reverse patches) |
| Frame lifecycle | `Program.OnFrame` order, `PrepareImGui`, `PostRender`, `OnDrawUiConsole`, `ImGui.Render` / `NewFrame` call sites | wobbly-windows, purrtty, sky-fawkes, blasto |
| Shutdown and process | `Program.Dispose` order, `ImGuiBackend.Shutdown`, `Environment.Exit` / `Process.Start` sites (the game relaunches itself) | blasto (GPU cleanup), wobbly-windows, purrtty (pty shells) |
| Profiler | `Profiler.cs`, `CpuProfiler.cs` (6007 gating), `GpuProfiler.cs`, `ProfilerUi` | shared (GameProfiler: influenced, purr2d2, the-dish), sky-fawkes, purrtty |
| Loader and runtime | StarMap load contexts and lifecycle attributes, the .NET runtime shipped with the game | shared (RuntimeBootstrap: purr2d2, unscience), all mods; ooo-rovers-core exports a contract consumed by ooo-launch-complex |
