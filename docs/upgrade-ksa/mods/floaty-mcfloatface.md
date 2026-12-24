---
type: Touchpoint Map
title: floaty-mcfloatface game touchpoints
description: Floaty McFloatface inherits the stock Mk1 pod and interior in XML with a generated hollow collider set, spawns one-part debris inside the cabin, rebuilds vessels through save and load, fires RCS through the flight computer's worker inputs and leases a secondary camera viewport; its riskiest seams are the string-reflected Vehicle worker fields, the stock content it inherits and the shared IVA rendering it depends on.
tags: [ksa, upgrade, floaty-mcfloatface, lifecycle, parts, content, physics, vehicles, crew, iva, flight-control, comms, viewports, camera, rendering, lights, ui, save]
resource: ../../../mods/floaty-mcfloatface/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T15:45:00Z }
status: stable
---

# Summary

Floaty McFloatface adds a Mk1 pod you can see into: XML parts that inherit the stock pod and interior
(`Parent=`, `Modify=`) with the window covers removed and a generated hollow collider set, the interior drawn from
outside through `shared/IvaRendering`, and loose zero-g indicators (stock sardine props and its own plushie art)
spawned as one-part debris vehicles inside the cabin. A console-style window also swaps a vessel's pod through the
game's own save and load, puffs its RCS through the flight computer's worker inputs, sets the cabin light by
re-pointing light template data, leases one of KSA's spare secondary viewports as a cabin camera, and unlocks the
IVA free camera from `shared/IvaCamera`. The core patch set (spawner, interior render) fails closed at startup with
`floaty-mcfloatface: initialization:`; the puff, cabin view, pod swap and IVA camera each fail alone with a log line
and their window controls greyed out; per-frame faults log once. Silent failure modes: a renamed private
`Vehicle` field (spawn refuses "not in a physics bubble", puffs and the engine check go inert), stock content
moving under the inherited rows (missing windows, a solid cabin, colliders off the walls) and the interior rule
changing under `shared/IvaRendering` (no visible cabin). The single riskiest seam is the string reflection on
`Vehicle._threadWorkerUpdateState`, which three features share.

No GLSL, pipelines, descriptor sets, render targets or struct layouts are owned by this mod; all its drawing is
the game's (stock and own PBR materials, part models, interior models via `shared/IvaRendering`, the secondary
viewport's render).

# Fast path

```sh
# from the repository root
dotnet build mods/floaty-mcfloatface/FloatyMcFloatface.slnx -c Release
python mods/floaty-mcfloatface/tools/check_assets.py --stage artifacts/stage/floaty-mcfloatface
python tools/release/validate-stage.py artifacts/stage/floaty-mcfloatface --mod-id floaty-mcfloatface --project mods/floaty-mcfloatface/FloatyMcFloatface.csproj
python tools/release/check-release-archive.py artifacts/stage/floaty-mcfloatface artifacts/dist/floaty-mcfloatface-0.1.0.zip

# the coupled game files (any "changed" line: read its diff, not just the member)
for f in Vehicle Universe VehicleUpdateState PhysicsBubble Part PartTree PartTreeRenderData IVASeat KittenEva \
         FixedController GameViewport ViewportBase ViewportRegistry ViewportEx Camera LightModule ModLibrary \
         MeshAtlasFileReference MeshReference ColliderModule ConvexHullColliderTemplate FlightComputer \
         ConsoleStyle ConsoleWidgets Program; do
  cmp -s ../ksa-game-assemblies_prev/current/decomp/KSA/$f.cs ../ksa-game-assemblies/current/decomp/KSA/$f.cs || echo "changed $f"; done
rg -n '_threadWorkerUpdateState;|_manualControlInputs =|public virtual void PrepareWorker|public static void ExecuteNextVehicleSolvers' \
   ../ksa-game-assemblies/current/decomp/KSA/Vehicle.cs ../ksa-game-assemblies/current/decomp/KSA/Universe.cs
for f in CoreCommandAGameData CoreCommandAAssets CoreIVASpaceAAssets CoreIVASpaceAGameData CoreIVAPropAAssets; do
  cmp -s ../ksa-game-assemblies_prev/current/Content/Core/$f.xml ../ksa-game-assemblies/current/Content/Core/$f.xml || echo "changed $f.xml"; done

# a moved interior: regenerate the colliders into a scratch copy and compare (see Parts and content below)
python mods/floaty-mcfloatface/tools/gen_colliders.py --dry-run --game "C:/Program Files/Ahwoo/Games/Kitten Space Agency"

# in game (one game at a time)
harness/ksa-agent --mod floaty-mcfloatface launch --build
harness/ksa-agent --mod floaty-mcfloatface run smoke
for s in sardines indicators cabin puff cabin-view swap messages; do
  harness/ksa-agent --mod floaty-mcfloatface run mods/floaty-mcfloatface/tests/game/scenarios/$s.json; done
harness/ksa-agent logs   # floaty-mcfloatface: lines, content errors, Vulkan validation
```

`check_assets.py` needs no game files: it checks the four parts, the inherited stock ids, the generated collider
block (inside the stock hull, every hull mesh in the host-only atlas), the spawn point clearance, tin masses, the
indicator XML, GLBs and textures, and the stage. `gen_colliders.py` reads the interior layout from the snapshot's
`Content/Core` and the interior and prop meshes from a KSA installation (the snapshot has no `CoreIVA*` GLBs).

# Touchpoints

## Lifecycle (StarMap entry points and patch installation)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs:OnFullyLoaded` | `[StarMapAllModsLoaded]` (after `ModLibrary.LoadAll`): runtime, `Patcher.Patch`, Mods menu item | lifecycle | StarMap `RuntimeMod.cs`; `KSA/Program.cs` boot (`LoadAll`, `AssignDefaults`) | silent-inert | low |
| `src/Mod.cs:OnAfterFrame` | `[StarMapAfterOnFrame]`: cabin light, IVA camera checks, cabin view lease upkeep | lifecycle | StarMap; `KSA/Program.cs` `OnFrame` | silent-inert | low |
| `src/Mod.cs:OnAfterUi` | `[StarMapAfterGui]`: both windows | lifecycle | StarMap; `KSA/Program.cs` `OnDrawUiViewports` | silent-inert | low |
| `src/Mod.cs:Unload`, `src/Patcher.cs:Unload` | `[StarMapUnload]`: unpatch everything under `MeowSci.FloatyMcFloatface`, give lights and viewport back | lifecycle | StarMap `ModsLoader.cs` | crash | low |
| `src/Patcher.cs:Patch` | core set (`VehicleInteriorRender`, `IvaForceRender`, spawner) throws into the init catch; IVA camera, puff, cabin view, swap each in their own try | lifecycle | this file | patch-install | low |
| `src/Game/AgentCommands.cs` | `[AgentCommand]` bridge (`harness/sdk/AgentHooks.props`, compiled in, nothing shipped) | lifecycle | `harness/` | silent-inert | low |

## Physics and vehicle solvers (spawning, state writes)

All game-state writes happen in prefixes on `Universe.ExecuteNextVehicleSolvers` (main thread, after the last
physics step applied, before `PrepareVehicleWorkers` snapshots the next one). Three features patch it. Since r6115 the
shape registry lock is taken on the solver thread after these prefixes, so spawns, clears and swaps never meet it.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/IndicatorSpawner.cs:Apply`, `PodSwapper.Apply`, `RcsPuffer.Apply` | `Universe.ExecuteNextVehicleSolvers(double, SimStep)` prefixes (by `nameof`, no argument filter) | harmony-prefix | `KSA/Universe.cs` (`ExecuteNextVehicleSolvers`, `PrepareVehicleWorkers`); `KSA/Program.cs` call site (after `PartTree.FlushDirtyDerived`, since 6067 after `_aerodynamicEffectsRenderer.GatherVoxelSources`) | patch-install | medium |
| `src/Game/IndicatorSpawner.cs:WorkerState` | `Vehicle._threadWorkerUpdateState` (private `VehicleUpdateState`, `GetField` by string) -> `.Bubble` | reflection-string | `KSA/Vehicle.cs`, `KSA/VehicleUpdateState.cs` | silent-inert (spawn says "not in a physics bubble") | high |
| `src/Game/IndicatorSpawner.cs:TrySpawnTin` | the game's debris recipe, mirrored: `new Part(id, template)`, `Part.Scale`/`RefreshScale`/`UpdateBounds`, `PartTree.CreateFromNewPartTree`, `Vehicle.CreateVehicle(system, body2Cce, bodyRates, parent, id, root, orbit)`, `Parent.Children.Add`, `AddToBubble`, `GetPhysicsStatesMutable` (`Kinematic.*`, `Props.SetOnRails`), `MarkAsDebris`, `SetFlightPlan(new FlightPlan(...ComputeOrbit, Hash))`, `UpdatePerFrameData`, `GenerateSplitId` | typed-call | `KSA/Vehicle.cs` (`SpawnSubPartDebris`: diff it, the mod follows it step by step), `KSA/Part.cs`, `KSA/PartTree.cs`, `KSA/PhysicsStates*.cs`, `KSA/FlightPlan.cs` | silent-inert / crash | medium |
| `src/Game/IndicatorSpawner.cs:TrySpawnTin` | `IParentBody.Children` is a `CopyOnWriteList<T>` since 6036 (array re-made on every add; fine for one add per press) | typed-call | `KSA/CopyOnWriteList.cs`, `KSA/Celestial*.cs` | silent-inert | low |
| `src/Game/IndicatorSpawner.cs:WakeUp` | `PhysicsStatesMutable.UpdateFromAnalytic(orbit, in StateVectors, Body2Cce, BodyRates, Situation.Maneuvering)`; `Situation.Freefall` means on rails | typed-call | `KSA/Vehicle.cs` (shedding debris wakes the parent the same way), `KSA/Situation.cs` | silent-inert | medium |
| `src/Game/IndicatorSpawner.cs:Clear`, `PodSwapper.ClearLoose` | `Universe.DestroyVehicle(vehicle)` | typed-call | `KSA/Universe.cs` | silent-inert | low |
| `src/Game/Pods.cs` | `Universe.CurrentSystem.All.AsSpan()`, `Vehicle.Parts.Parts`, `Part.Template.Id`, `Part.PositionVehicleAsmb`, `Asmb2VehicleAsmb`, `Vehicle.CenterOfMassAsmb`, `Body2Cce`, `GetPositionEcl` | typed-call | `KSA/Vehicle.cs`, `KSA/Part.cs`, `KSA/LookupCollection.cs` | wrong-draw (spawn point off) | low |
| `src/Game/Pods.cs:Template` | `ModLibrary.Get<PartTemplate>(id)` (throws `NullReferenceException` when missing); `ModLibrary.TryGet<PartTemplate>` still has no `PartTemplate` case in 6121 | typed-call | `KSA/ModLibrary.cs` (`Get<T>`, `TryGet<T>`) | silent-inert | medium |

## Parts and content (XML the mod inherits and defines)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/FloatyMcFloatface.xml` Pod | `Parent="CoreCommandA_Prefab_MediumCapsuleVariantA"`: inherits every stock row (6067 added `<Antenna>` 1000 km and `Habitat MaxMeals="18"`, 6121 the antenna's `TransmitPower` and `Bands`; all inherited, harmless) | content-id | `Content/Core/CoreCommandAGameData.xml`, `CoreCommandAAssets.xml` | silent-inert | high |
| `assets/FloatyMcFloatface.xml` Pod | `SubPart Key="CoreCommandA_Subpart_MediumCapsuleWindowA/B" Modify="Remove"` (the opaque window covers) | content-id | `Content/Core/CoreCommandAAssets.xml` | wrong-draw (windows covered) | high |
| `assets/FloatyMcFloatface.xml` Pod | `Components Modify="Patch"` > `AttachedInternal` > `Internal Ref="FloatyMcFloatface_Prefab_Interior"`; `Collider Key="Collider1" Modify="Replace"` | xml-schema | `Content/Core/CoreCommandAGameData.xml` (`AttachedInternal`), `CoreCommandAAssets.xml` (`Collider1`); `KSA/ColliderModule.cs` | silent-inert (solid cabin) | high |
| `assets/FloatyMcFloatface.xml` Interior | `Parent="CoreIVASpaceA_Prefab_MediumCapsuleA"` (seats, light, glass, props) | content-id | `Content/Core/CoreIVASpaceAAssets.xml`, `CoreIVASpaceAGameData.xml` | silent-inert | high |
| `assets/FloatyMcFloatface.xml` tins | `Mesh Ref="CoreIVAPropA_Subpart_DeanSardineA/B"`, `Material Ref="CoreIVAPropA_Material"`, `EditorTag Ref="Hidden"`, `SolidCuboidMass`, `CrashTolerance`, `Box` collider | content-id | `Content/Core/CoreIVAPropAAssets.xml`, `CoreEditorTagsGameData.xml` | silent-inert | medium |
| generated block in `assets/FloatyMcFloatface.xml`, `assets/Meshes/FloatyCabin_Collision.glb` (`tools/gen_colliders.py`, `cabin_surface.py`) | stock interior geometry and layout: `CoreIVASpaceA_MeshAtlas.glb`, `CoreIVAPropA_MeshAtlas.glb` (installation), IVASeat rows, `KittenLocomotionTuning.SeatedOffset` (a constant in the script) | content-id | `Content/Core/CoreIVASpaceAAssets.xml`, `CoreIVASpaceAGameData.xml`, `KSA/KittenLocomotionTuning.cs`; meshes in the installed game | wrong-draw (colliders off the walls, things pass through) | high |
| `MeshAtlas ... HostOnly="true"` (cabin and indicator collision atlases), hull meshes named `_ColMesh_FloatyMcFloatface_*` | 6043: render atlases skip meshes starting `_Col` unless the atlas is host-only; keep collision atlases host-only | xml-schema | `KSA/MeshAtlasFileReference.cs` (`GetMeshId`) | silent-inert (hull mesh missing) | high |
| `ConvexHull` colliders on the pod and indicators | 6005: `ColliderModule` calls `MeshReference.AddToInterleavedBuffers` on every mesh collider's mesh (GPU vessel voxelization); needs an index buffer (the generated hulls have 32-bit, the indicator hulls 16-bit indices; the loader fills missing normals and UVs, so the vertex stride matches stock) | typed-call (game-side) | `KSA/ColliderModule.cs`, `KSA/MeshReference.cs`, `KSA/DeviceMeshInterleaved.cs`, `RenderCore.Gltf/GltfUtils.cs` (`LoadMeshAssetForPrim`) | crash | medium |
| `ConvexHull` | hull centre outside its points logs an error (`ConvexHullColliderTemplate.EnsureBaseHull`) | xml-schema | `KSA/ConvexHullColliderTemplate.cs` | silent-inert | low |
| `assets/FloatyIndicators.xml` | own `MeshAtlas`, `Texture Category="Vessel"`, `PbrMaterial` (`Diffuse`, `Normal`, `AoRoughMetal`), `PartModel`, `Sphere`/`ConvexHull` colliders, subpart `Transform` `Scale` (1.3) | xml-schema | `KSA/PbrMaterial*.cs`, `KSA/PartModelModule.cs`, `Content/Core/*Assets.xml` for current schema | wrong-draw | medium |
| `mod.toml` | `assets = [ "FloatyMcFloatface.xml", "FloatyIndicators.xml" ]` | content-id | `KSA/Mod.cs` | silent-inert | low |

## Crew and IVA (seats, interior drawing, IVA camera)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patcher.cs` -> `shared/IvaRendering` (`VehicleInteriorRender.SetSelector`, `IvaForceRender`) | `PartTree.UpdateRenderData`/`ComposeRenderData` prefix+finalizer clearing `PartModelModule.Template.Internal`; `PartModel` ctor postfix. Owned by the shared lane: see [shared.md](shared.md) | harmony-prefix | `KSA/PartTree.cs`, `KSA/PartTreeRenderData.cs` (`Internal && !RendersInterior`), `KSA/ViewportEx.cs` (`RendersInterior`) | wrong-draw (no visible cabin) | high |
| `src/Game/Pods.cs:HasInterior` | selector: a tree holding `FloatyMcFloatface_Prefab_Interior` | typed-call | this mod | silent-inert | low |
| `src/Game/CabinCamera.cs` | `GameViewport.IvaController.Seat`, `Vehicle.Parts.Modules.Get<IVASeat>()`, `IVASeat.Parent.Template.Id`, `SetCameraMode(CameraMode.IVA)`, `BaseCamera.SetFollow(..., changeControl: true)` | typed-call | `KSA/GameViewport.cs`, `KSA/IVAController.cs`, `KSA/IVASeat.cs` | silent-inert | medium |
| `src/Game/IvaCameraVehicles.cs` (partials of `shared/IvaCamera`'s `IvaCameraUnlock`) | `FindVehicle` (by id over `CurrentSystem.All`), `PlaceInCabin`: `Vehicle.Asmb2Cce`, `Part.Asmb2VehicleAsmb`, `PosAsmbToBody`, `PositionVehicleAsmbOffset`, `Camera.LookAtRotation`, the shared `_active` state | typed-call | `KSA/Vehicle.cs`, `KSA/Part.cs`, `KSA/Camera.cs`; `shared/IvaCamera` ([shared.md](shared.md)) | wrong-draw | medium |
| `src/Game/AgentCommands.cs` (`floaty.crew`) | `Vehicle.SetSeatCrew(seat, hash, id, hasLaunched)`, `Universe.KittenRoster` | typed-call | `KSA/Vehicle.cs` (`SetSeatCrew`, `AddCrew` reworked in 6023 to take the `IVASeat`), `KSA/KittenRosterData.cs` | silent-inert | low |
| boarding a Floaty pod from EVA | 6023: `KittenEva` boards the door's `AlignedSeat` directly (fixes two identical pods); the Floaty interior's seats are the stock seat rows | content-id | `KSA/KittenEva.cs`, `KSA/Vehicle.cs` (`AddCrew`) | silent-inert | low |

## Save and load (pod swap)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/PodSwapper.cs:Swap` | `Vehicle.SerializeSave()` -> `VehicleData.RootPartInstance` (`PartInstance.InstanceOf`, `Children`, `SubPartInstances`), `Universe.DestroyVehicle(v, CrewDisposition.Boarded)`, `Vehicle.CreateVehicleFromSaveGameData(system, data)`, `Parent.Children.Add` | typed-call | `KSA/Vehicle.cs` (`SerializeSave`, `CreateVehicleFromSaveGameData`, `ApplySaveData`), `KSA/PartInstance.cs`, `KSA/VehicleSaveData.cs`, `KSA/Universe.cs` (`DestroyVehicle`) | save-format | high |
| `src/Game/PodSwapper.cs:Swap` | seats restore kittens by name (`IVASeatData AssignedKittenName`) because the Floaty interior has the stock seat rows | content-id | `KSA/IVASeat.cs`, `Content/Core/CoreIVASpaceAGameData.xml` | silent-inert (kittens dropped) | high |
| `src/Game/PodSwapper.cs:Swap` | camera and control handover: `Program.ControlledVehicle`, `MainViewport.BaseCamera/MapCamera.SetFollow`, `Mode`, `SetCameraMode(IVA)` | typed-call | `KSA/Program.cs`, `KSA/GameViewport.cs`, `KSA/Camera.cs` | silent-inert | medium |
| `src/Game/PodSwapper.cs:ManualInputs` | `Vehicle._manualControlInputs` (private `ManualControlInputs`, `GetField` by string) -> `EngineOn`, with `Vehicle.GetManualThrottle()` | reflection-string | `KSA/Vehicle.cs`, `KSA/ManualControlInputs.cs` | silent-inert (the engine check passes) | high |
| `src/Game/PodSwapper.cs:CanSwap` | `Situation` values (`Freefall`, `Maneuvering`, ground and water names in `Describe`), `KittenEva` excluded | typed-call | `KSA/Situation.cs` | silent-inert | low |

## Flight control and comms (RCS puff)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/RcsPuffer.cs:Worker` | `Vehicle._threadWorkerUpdateState` (`AccessTools.FieldRefAccess` by string) -> `VehicleUpdateState.ManualControlInputs.ThrusterCommandFlags` | reflection-string | `KSA/Vehicle.cs`, `KSA/VehicleUpdateState.cs` (`PrepareFromVehicle`) | patch-install (puff greyed out) | high |
| `src/Game/RcsPuffer.cs:AfterPrepareWorker` | `Vehicle.PrepareWorker(SimStep)` postfix (`__instance`); the worker copy is taken at the end of `PrepareWorker` | harmony-postfix | `KSA/Vehicle.cs` (`PrepareWorker`: clears held input for the controlled vessel while ImGui wants the keyboard) | silent-inert | high |
| `src/Game/RcsPuffer.cs:Step` | `FlightComputer.RCSMode` (`Enabled`), `ManualThrustMode` (`Direct`), `VehicleConfig.HasRcs`, `Ctrl2Asmb`; `ThrusterMapFlags.Translate*` with control frame forward +X, right +Y, down +Z | typed-call | `KSA/FlightComputer.cs` (`ComputeRcsControl`), `KSA/ThrusterController.cs` (`ComputeControlMap`), `KSA/ThrusterMapFlags.cs` | wrong-draw (wrong direction) | medium |
| `src/Game/RcsPuffer.cs:CanTranslate` | `Vehicle.Authority` (`ControlAuthority`: `None`, `NoSignal`, `Full` since r6109; `NoSignal` replaces 6067's `AttitudeOnly` and `UploadedBurnsOnly`). `NoSignal` (a probe without signal under Require Signal) makes the game refuse every command (`CommandDelay`, `ControlsLockout`), so the puff refuses too; `None` still puffs (owner's choice, uncrewed test vehicles). The puff writes the worker inputs, not an `InputEvents` buffer, so the game neither refuses nor delays it: this check is the only gate | typed-call | `KSA/Vehicle.cs` (`ComputeAuthority`, `ControlsLockout`), `KSA/ControlAuthority.cs`, `KSA/CommandDelay.cs`, `KSA/CommsNetwork.cs`, `Content/Core/CommsRules.xml` (`SasHoldsWithoutSignal` is about the SAS hold only) | silent-inert | medium |

## Viewports and camera (cabin view window)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/CabinViewport.cs:Show/Hide/Update` | `ViewportRegistry.TryClaimSecondaryViewport(IViewportOwner, out IGameViewport)`, `ReleaseSecondaryViewport(owner)`, `TryGetOwned`; 4 secondary viewports (6067 raised `MAX_VIEWPORTS` to 14 for 6 reflection-probe faces, secondary count unchanged) | typed-call | `KSA/ViewportRegistry.cs`, `KSA/Program.cs` ("Build Viewports") | silent-inert ("all camera windows in use") | medium |
| `src/Game/CabinViewport.cs:Configure` | `SetName`, `SetCameraMode(CameraMode.Fixed)`, `SetResizeAllowed`, `RequestResize`, `SetInsideVehicle(true)` (drives `RendersInterior`), `BaseCamera.SetFieldOfView`, `SetFollow`, `SetVisible` | typed-call | `KSA/ViewportBase.cs`, `KSA/GameViewport.cs`, `KSA/ViewportEx.cs` (`RendersInterior`) | wrong-draw (no cabin) | medium |
| `src/Game/CabinViewport.cs:BeforeFixedFrame` | `FixedController.OnFrame(IViewport, double)` prefix (explicit argument array), skips the stock pose for the leased viewport only; 6067 skips reflection-probe viewports inside it | harmony-prefix | `KSA/FixedController.cs`, `KSA/GameViewport.cs` (controller then matrix bake order), `KSA/Camera.cs` (`UpdateViewMatrices`) | patch-install | high |
| `src/Game/CabinViewport.cs:BeforeDrawImGui` | `GameViewport.DrawImGui()` prefix: skipped for the leased viewport (the mod draws it). 6021 moved display size and `FitToMain` into `DrawImGui`; skipping it leaves `DisplaySize` = `Size` | harmony-prefix | `KSA/GameViewport.cs` (`DrawImGui`, `DisplaySize`, `UpdateScreenSize`, `FitToMain`), `KSA/Program.cs` (`RebuildRenderer` calls `FitToMain` on every game view) | wrong-draw | high |
| `src/Game/CabinViewport.cs:Pose` | `Vehicle.GetMatrixAsmb2Ego(camera)`, `Part.MatrixAsmb2Ego`, `Camera.PositionEcl`, `EgoToEcl`, `ClampCamera`, `WorldRotation`, `Camera.LookAtRotation` (right = forward x up) | typed-call | `KSA/Camera.cs`, `KSA/Vehicle.cs`, `KSA/Part.cs` | wrong-draw | medium |
| `src/Game/CabinViewport.cs:SynchronizeCelestial` | mirror of the main camera's nearby-body update: `Program.FindNearbyCelestial`, `Camera.NearbyCelestial`, `DistanceToNearbyCelestial*Km`, `NearbyCelestialTerrainHeight`, `CurrentAltitudeKm`, `Celestial.GetTerrainHeight`, `GetTerrainHeightFromDirCce` (terrain now in `CelestialTerrain`, 5999-6002, still reachable on `Celestial`) | typed-call | `KSA/Program.cs` (main camera nearby-celestial block, 80,000 km rule), `KSA/Celestial.cs`, `KSA/CelestialTerrain.cs` | wrong-draw (terrain, atmosphere) | medium |
| `src/Ui/CabinViewWindow.cs:DrawPicture/Settle` | `IGameViewport.ImGuiTexture`, `SetPosition`, `ImGuiId`, `Size`, `RequestResize` (settle 10 frames like KSA); the picture stays inside the main view because `ConsoleStyle.BeginWindow` pins the window (6021's crash on a camera bigger than the game window cannot happen) | typed-call | `KSA/ViewportBase.cs`, `KSA/GameViewport.cs`, `KSA/ConsoleStyle.cs` (`pinToMainViewport`, `ClampNextWindowToScreen`) | crash | medium |

## Rendering and lights (cabin light, what the mod relies on)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/CabinLights.cs:Adopt/Copy` | `LightModule.Template` re-pointed to a `MemberwiseClone` (`GetMethod("MemberwiseClone")` on `object`) of the interior's room light `TemplateData` with its own `Intensity` (`FloatReference`) and `ColorRgb` (`ColorRgbReference.OnDataLoad`); face-fill lights skipped by `DisableInIva` | reflection-string | `KSA/LightModule.cs` (reads template every frame), `Content/Core/CoreIVASpaceAGameData.xml` (room light 0.05) | silent-inert | medium |
| `src/Game/CabinLights.cs:Adopt/Dispose` | `Part.LightSwitch = null` then `PartTreeRenderData.InvalidateMembership()`; `Part.ResolveLightSwitch()` on dispose | typed-call | `KSA/Part.cs`, `KSA/PartTreeRenderData.cs` | silent-inert | medium |
| the cabin in the main view | most meshes are deferred-shaded since 6042 (`PbrMaterialRenderer`, g-buffer, material id in stencil); interior models and the room point light go through the game's own path (clustered lights) | lifecycle (game-side) | `KSA.Rendering/PbrMaterialRenderer.cs`, `KSA.Rendering.Lighting/ClusteredLightSystem.cs`, `Content/Core/Shaders/Mesh/PbrMaterial*.frag` | wrong-draw | medium |
| the cabin in the cabin view | secondary viewports still draw forward in `Program.RenderViewport` (no g-buffer, AO, shadow pre-pass, cascaded shadows, screen space shadows: `ScreenSpaceShadowHandle` is -1 there): the cabin looks sunlit | lifecycle (game-side) | `KSA/Program.cs` (`RenderViewport`), `KSA/ViewportPresets.cs` (`LightModeFor`) | wrong-draw | low |
| vessel reflection probe (6016, experimental, off by default) | captures from the followed vessel's centre and excludes only that vessel: loose indicators in the cabin are other vehicles and would show in the pod's reflections; parts of the followed vessel receive the probe outside IVA (the forced-visible interior too) | lifecycle (game-side) | `KSA.Rendering/VesselReflectionProbe.cs` (`Excludes`, `Receives`), `KSA/Program.cs` | wrong-draw | low |

## UI (windows)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Ui/SpawnerWindow.cs`, `src/Ui/CabinViewWindow.cs` | game console style: `ConsoleStyle.BeginWindow(id, title, signature, ref open, initialSize, flags)`, `BeginBody`, `CurrentLayout`, `PushWidgetStyle`, footer, fonts and colours; `ConsoleWidgets.Button/PrimaryButton/Checkbox/SliderFloat/ColorEdit3/ValueText/ItemTooltip/BeginRow`. 6067 added a collapsible overload and clamps before `Begin` | imgui | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs` | compile / wrong-draw | medium |
| both windows | `Brutal.ImGui` (`ImGui.Image`, `InvisibleButton`, `IsItemActive`, `GetIO().MouseDelta`, `GetWindowViewport`, `NoScrollbar`) | imgui | `dll/Brutal.ImGui.dll` (cmp) | compile | low |
| `src/Mod.cs` | `IModMenuService.AddModMenuItem` (StarMap Mods menu) | lifecycle | StarMap `ModMenu` | silent-inert | low |

# Watch signals

Open this map when the changelog or decomp diff mentions:

* `Vehicle` private fields or `PrepareWorker`, `VehicleUpdateState`, `ManualControlInputs`, `ExecuteNextVehicleSolvers`,
  `PrepareVehicleWorkers`, `SpawnSubPartDebris`, `CreateVehicle`, `AddToBubble`, debris, rails, physics bubble.
* `CoreCommandA*` or `CoreIVASpaceA*`/`CoreIVAPropA*` content (pod, interior, props, seats, room light), the Mk1 pod's
  meshes or collider, the seated kitten model or `KittenLocomotionTuning`: re-run `gen_colliders.py` into a scratch copy.
* Mesh atlases, `_Col`/`HostOnly`, mesh or convex-hull colliders, `MeshReference`, voxelization.
* Save/load (`SerializeSave`, `CreateVehicleFromSaveGameData`, `PartInstance`, seat data), crew boarding and seats.
* RCS, `FlightComputer` modes, thruster control maps, control authority, comms and signal rules.
* Viewports and cameras (`ViewportRegistry`, `GameViewport`, `FixedController`, `Camera`, secondary or "camera window",
  reflection probes), IVA, `PartTreeRenderData` interior rules (`Internal`, `RendersInterior`).
* Lights (`LightModule`, `Part.LightSwitch`, clustered or deferred lighting), `ConsoleStyle`/`ConsoleWidgets`.

Decomp folders: `KSA/` (Vehicle, Universe, Part*, Viewport*, Camera, ConsoleStyle), `KSA.Rendering/`,
`KSA.Rendering.Lighting/`, `RenderCore.Gltf/`. Content: `Content/Core/CoreCommandA*.xml`, `CoreIVA*.xml`,
`CommsRules.xml`.

# In-game acceptance

Scenarios in `mods/floaty-mcfloatface/tests/game/scenarios/` (details in the mod's `docs/game-tests.md`):

* `sardines`: tins release at the spawn point, drift, stay inside the hull, Clear All removes them.
* `indicators`: every indicator part loads and releases; judge the art from the `closeup-*` shots (deferred PBR).
* `cabin`: cabin light on/off, brightness, colour (`floaty.light` modules), Place Camera in IVA, free camera.
* `puff`: each direction fires its translate flag, the player's RCS/thrust mode come back, the teddy drifts the other way
  (for the back puff it is released at x = -0.4: the instrument panel is only about 20 cm ahead of the usual spot).
  Not covered by a scenario: the no-signal refusal (needs a powered probe core out of range with Require Signal on;
  by hand: add a `CoreCommandC_Prefab_ProbeCoreSmallA` to a copy of `floaty-pod-rcs`, take the kitten names out of its
  seats, `vehicle.place` it over Luna at longitude 180, read `floaty.puff`).
* `cabin-view`: the leased viewport opens, ten vantage points, drag-to-look, picture size settles.
* `swap`: stock to Floaty and back, same kittens in the same seats, controlled, refused with the engine on.
* `messages`: sixteen releases in a row stay inside the hull; footer messages.
* By eye: the cabin is visible from outside through the windows in the main view (deferred shading), the room
  light lights it, no `_ColMesh` or duplicate-id content errors, no Vulkan validation errors.

# Upgrade history

* **2026.12.16.6121** (from 6067): one break. `ControlAuthority` lost `AttitudeOnly` and `UploadedBurnsOnly` (r6109), so
  `RcsPuffer.CanTranslate` is now `Authority != NoSignal`, with the game's own wording in the window. Re-verified from
  source: `Vehicle.PrepareWorker` and `SpawnSubPartDebris`, `VehicleUpdateState`, the viewport, camera, seat, light and
  collider classes and the interior content are identical; the inherited Mk1 antenna gained `TransmitPower` and `Bands`.
  Verified: Release build, `check_assets.py --stage`, `validate-stage.py`, `check-release-archive.py`. In game (6121,
  `low` profile): `smoke` 12, `sardines` 80, `indicators` 194, `cabin` 94, `puff` 134, `cabin-view` 123, `swap` 79 and
  `messages` 93 steps, all passed. Pictures beside 6067's: the cabin through the windows, the cabin light and the plushies look
  the same, with no speckle from the screen space shadows; contact shadows differ slightly. The no-signal refusal was seen in the game for the first time, by hand with a scratch craft (`floaty-pod-rcs` with a small probe core and empty seats) behind the Moon: `authority` `NoSignal`, a puff does not fire, it fires with Require Signal off, and stops when the rule comes back; with a crew aboard the same craft keeps full control there.

* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md)): compiled unchanged. One
  semantic fix: the RCS puff now refuses (and stops) while 6054's comms rule locks a probe-flown vessel's
  translation out (`RcsPuffer.CanTranslate`), instead of bypassing it through the worker inputs. Re-verified from
  source: both reflected `Vehicle` fields, the solver and `PrepareWorker` hooks, the debris recipe (identical),
  `FixedController.OnFrame` and `GameViewport.DrawImGui` (6021 display size, `FitToMain`), secondary viewports
  (still 4, still forward-shaded), 6043 `_Col` filtering (collision atlases are host-only), 6005
  `AddToInterleavedBuffers` on the hull meshes (indices present, stride matches), inherited Mk1 content (antenna and
  meal cap added), `LightModule` (unchanged). Colliders regenerated from the 6067 content into a scratch copy: XML
  and GLB identical. Verified: compile, `check_assets.py --stage`, `validate-stage.py`, `check-release-archive.py`.
  In game (harness, the installed 6067, `low` profile at 1920x1080): `smoke` 12/12, `sardines` 80/80, `indicators`
  194/194, `cabin` 94/94, `cabin-view` 123/123, `swap` 79/79, `messages` 93/93, and `puff` 134/134 after one scenario
  fix. `puff` first failed at its back check (teddy at x = 0.006, wanted at least 0.05) in three runs: the puff fired
  `TranslateBackward` and the teddy left at about 0.28 m/s, but from the usual spot (x = -0.05) it reaches the
  instrument panel within about 0.6 s and bounces back (probed: x 0.144 at 0.6 s, then -0.16 by 2.8 s); the pod
  does not turn (body rates under 1e-4 rad/s). The thruster code and the test craft are unchanged since 5949, where
  the check passed, so why the teddy now reaches the panel sooner is not known. The back check now releases the
  teddy at x = -0.4 and wants it past -0.25 (got 0.052). The uncrewed craft reports `authority` `None` and still
  puffs. By eye: the cabin shows through both windows under deferred shading, the room light lights it (stock,
  default, bright, pink, off), the indicators' PBR art and the cabin view picture look right, and swap and the
  window behave as before. Then a relaunch with `vesselCubemapReflections = true` (set back to false after):
  `sardines` 80/80 and `cabin` 94/94, the interior still drawn through the windows. The game log had
  `floaty-mcfloatface: IVA camera unlock available` and no `_ColMesh`, duplicate-id, convex hull, Vulkan or exception
  lines: the whole second launch, and the first up to the start of `puff` (the relaunch overwrote the rest). Not
  checked in game: the no-signal puff refusal (no scenario has a powered probe out of range).
