---
type: Touchpoint Map
title: spacecat-spiff game touchpoints
description: Spacecat Spiff turns an EVA kitten into a small rocket by adding connectors to its backpack, fitting two stock-mesh parts in flight and switching its physics, air torque, input, gauges, helm, navball, editor view and placement to vessel behaviour through 14 Harmony patch groups (six transpiled methods, two reverse patches, nine members found by string name); its riskiest seams are the IL-counting transpilers and the save path (serializer override, private Part constructor, stale-connector guard) that keeps saved kittens loading.
tags: [ksa, upgrade, spacecat-spiff, renderer, viewports, vehicles, parts, flight-computer, iva, crew, eva, editor, camera, celestials, saves, content, gauges, ui, input, lifecycle]
resource: ../../../mods/spacecat-spiff/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T15:45:00Z }
status: stable
---

# Summary

Spacecat Spiff (`MeowSci.SpacecatSpiff`) adds up to 16 instance-owned
connectors (Neck, Torso, LeftFoot, RightFoot) to an EVA kitten's `KittenBackPackPart` root and fits
`SpacecatSpiff_Prefab_TummyTank` and two `SpacecatSpiff_Prefab_FootRocket`s in flight (`SpiffFitting`). Its parts
are made only from stock CorePropulsionA and CoreFuelTankA content. An enabled kitten then flies as a vessel:
`VehicleUpdateState.IsKitten` is cleared, the base `Vehicle` input runs, and vessel gauges and gauge buttons show.
The helm frame points headward, the backpack RCS is mapped by geometry, the navball thrust marker is corrected,
the editor views it head-up and teleports place it feet-down. Every change waits in a queue for the
`Universe.ExecuteNextVehicleSolvers` prefix (`SpiffFrameHook`). The anchors and the mode are saved in KSA's own
save as a module record with the mod's own key, XML type and payload marker.

Failure modes: `Patcher.Patch` installs `SpiffFrameHook` and then 13 groups in `SpiffPatches.Apply`. Any missing
target, private name or IL anchor-count mismatch throws, every group rolls back, and startup logs
`spacecat-spiff: initialization: ...`. No controller or window is created, so the Mods menu item opens nothing and
`spiff.state` reports `started: false` with the error. The navball group is the only exception: it logs and keeps
the stock marker. So signature drift fails closed for the whole mod. The Thug Life postfix (shared `ThugLife`) is installed after them and is optional: if it fails, only the Thug Life button disappears. What fails silently is semantic:

* the meaning of `IsKitten` in the solvers;
* which torque `PhysicsStates.ComputeAerodynamicLoads` adds (RATE tips the kitten over again, or other torque goes
  missing);
* where the hook runs in `Program.PrepareFrame`;
* render submission order (equipment missing, or drawn into the kitten's own reflection probe);
* the thruster-cache reset after recomputing rocket controls (no RCS authority);
* stock content whose numbers change (`MMH_NTO`, the VTR-10 compact bell), which moves thrust off the constants in
  `SpiffLayout`;
* a stock connector added to `KittenBackPackPart`: every saved Spacecat Spiff kitten then fails to load.

Riskiest seam: the six transpiled methods (`GaugeCanvas.IsVisibleIn`, `GaugeButtonFlightComputer.IsDisabled`
and `PackData`, `ThrusterController.RecomputeDynamicData`, `OrbitController.EditorOnScroll`,
`Vehicle.TeleportToLocation`), each of which requires an exact count of IL anchors.

No GLSL, pipelines, descriptor sets, render targets, struct layouts or state bits.

# Fast path

```sh
# from the repository root
dotnet build mods/spacecat-spiff/SpacecatSpiff.slnx -c Release
for p in SpacecatSpiff.Tests SpacecatSpiff.ModeTests SpacecatSpiff.FlightTests SpacecatSpiff.UpgradeChecks; do
  dotnet run -c Release --no-build --project mods/spacecat-spiff/tests/$p/$p.csproj; done
# UpgradeChecks reads the real KSA.dll (KSA_DLL_DIR / KSAFolder) as metadata: private Part constructor chain (5707),
# DropStaleConnectors call sites (5866), RCS cache reset (5807), GetReferenceWithChildren overloads (5939),
# IsVisibleIn delegation (6121), ExecuteNextVehicleSolvers, EVADoor.PerformEvaForSeat and the air torque seam
# (PhysicsStates.ComputeAerodynamicLoads / ComputeDerivatives, 6067). Without KSA.dll it prints WARN and exits 0: read its output, a green exit code alone proves nothing.
python3 mods/spacecat-spiff/tools/check-stage.py artifacts/stage/spacecat-spiff
python3 tools/release/validate-stage.py artifacts/stage/spacecat-spiff --mod-id spacecat-spiff --project mods/spacecat-spiff/SpacecatSpiff.csproj

# which coupled game files moved
P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in Universe Program PhysicsStates Disturbances VehicleUpdateState Vehicle KittenEva KittenRenderable GaugeCanvas GaugeComponent \
         GaugeButtonFlightComputer ThrusterController ThrusterControllerGlobalState FlightComputer NavBallMarkerData \
         OrbitController VehicleEditor VehicleEditingSpace VehicleSaveData SuperMeshRenderSystem PartModelRenderer Part \
         PartInstance EditorSnapshot EditorSnapMath GameSaves VehicleSaves XmlHelper PartTree Tank EVADoor IParentBody \
         ConsoleStyle ConsoleWidgets; do cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
# IL anchors the transpilers count (each must still be exactly this many)
rg -n 'is KittenEva' $N/GaugeCanvas.cs                                   # 2, inside IsVisibleIn
rg -n 'IsFlightComputerDisabled' $N/GaugeButtonFlightComputer.cs         # 1 in IsDisabled, 1 in PackData
rg -n 'ManualControlMap' $N/ThrusterController.cs                        # 1 read in RecomputeDynamicData
rg -n 'double3.UnitX|CameraOffset.X' $N/OrbitController.cs               # 2 + 2 inside EditorOnScroll
rg -n 'GetInitialKinematicStateForLocation\(' $N/Vehicle.cs              # 1 call inside TeleportToLocation
rg -n 'private Part\(|GetReferenceWithChildren\(|class PreviousTransforms|DropStaleConnectors\(' \
   $N/Part.cs $N/EditorSnapshot.cs $N/PartInstance.cs
rg -n 'UpdateNavBallMarkers|_navBallMarkerData|DuplicateHighlightedPart|RequestNewVehicle|FinalizeNewVehicle|GetFrame2Ecl|EditorOnScroll' \
   $N/Vehicle.cs $N/VehicleEditor.cs $N/OrbitController.cs
rg -n 'ExecuteNextVehicleSolvers|FlushDirtyDerived|is KittenEva' $N/Program.cs   # hook position, kitten render phase
C=Content/Core; for f in CorePropulsionAAssets CoreFuelTankAAssets ExhaustAssets Sounds Reactions Materials PartAssets PartGameData; do
  diff -q ../ksa-game-assemblies_prev/current/$C/$f.xml ../ksa-game-assemblies/current/$C/$f.xml; done

# in game (one game at a time; run for this mod on 6121)
harness/ksa-agent --mod spacecat-spiff launch --build
for s in smoke buttons transmogrify flight rate-hold load-editor undo saves render thug-life; do harness/ksa-agent --mod spacecat-spiff run $s; done
harness/ksa-agent logs   # want "spacecat-spiff: flight patches applied" and "native flight-computer gauges enabled";
                         # no "spacecat-spiff: initialization:", no "navball thrust-marker correction unavailable"
```

# Touchpoints

Paths in *Mod code* are relative to `mods/spacecat-spiff/`; *Look in* is under `ksa-game-assemblies/current/`.

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/SpiffFrameHook.cs:Apply` | `Universe.ExecuteNextVehicleSolvers(double, SimStep)` prefix (by `nameof`, no argument binding); every queued change (mode switch, fitting, strip, editor open, load restore) runs here. Flight-computer changes (the stability assist) are made here too: after the frame the worker's copy overwrites them | harmony-prefix | `decomp/KSA/Universe.cs`; also prefixed by floaty-mcfloatface, purr2d2 and unscience (eternal-flame, kiwis-marbles) | patch-install / silent-inert (buttons stay "Working...") | medium |
| `src/Game/SpiffFrameHook.cs:BeforeVehicleSolvers` | position in `Program.PrepareFrame`: after `VehicleSolver.Wait` → `ApplyVehicleSolvers` → `NearestOrbitAndPerformanceWorker.Queue` → `ExecuteNextClothSolvers` → `PartTree.FlushDirtyDerived` / `FlushDirtyResourceManagers`, before the vehicle snapshot. Joins `JobSystems.ClothSolvers` and `NearestOrbitAndPerformanceWorker` first. The comms worker (`JobSystems.CommsSolver`, r6096) may still run here; it reads snapshotted arrays, not part trees. Changes made here miss this frame's dirty flushes, so queued actions call `RecomputeAllDerivedData` themselves | lifecycle | `decomp/KSA/Program.cs` (`PrepareFrame`), `decomp/KSA/JobSystems.cs` | crash (worker race) / silent-inert | high |
| `src/Patches/SpiffFlightPatches.cs:PreparePostfix` | `VehicleUpdateState.PrepareFromVehicle(bool, ManualControlInputs)` postfix: `IsKitten = false` for enabled kittens (`ReadOnlyVehicle is KittenEva`), which selects vessel physics instead of the character servos, locomotion and ground-mode RCS filter. `Remove` waits for `JobSystems.VehicleSolver` and sets `IsKitten = true` again | harmony-postfix | `decomp/KSA/VehicleUpdateState.cs`; `IsKitten` readers `ConstraintSim.cs`, `NarrowPhaseCallbacks.cs`, `PartContactLoad.cs`, `PartFailure.cs`, `PhysicsBubble.cs`, `PoseIntegratorCallbacks.cs` | patch-install / silent-inert (kitten walks instead of flying) | high |
| `src/Patches/SpiffRcsOrientationPatches.cs:ReplaceManualControlMap` | `ThrusterController.RecomputeDynamicData(ref ThrusterControllerState, ...)` transpiler: exactly one `ldfld ThrusterController.ManualControlMap`, replaced by a call that returns null (geometric mapping) for an enabled kitten's backpack jets | transpiler | `decomp/KSA/ThrusterController.cs`; backpack `RocketThrusterController ControlMap` in `Content/Core/PartGameData.xml` (`KittenBackPackSubPart`) | patch-install | high |
| `src/Patches/SpiffRcsOrientationPatches.cs:InvalidateCache` | `PartTree.EnsureDerived(DerivedData.RocketControls)`, then `ModuleStateful<ThrusterController, ThrusterControllerState, ThrusterControllerGlobalState, EmptyStruct>.InitializeHotPathList(...).GetMutableGlobalStateForInitialization() = default`. Relies on `RecomputeRocketControls` resetting the state to `ThrusterControllerGlobalState.Zero` (5807), and on a zero `CachedCtrl2Body` failing `IsCtrl2BodyCurrent` | typed-call | `decomp/KSA/PartTree.cs` (`RecomputeRocketControls`, `FlushDirtyDerived`), `decomp/KSA/ThrusterControllerGlobalState.cs`, `decomp/KSA/Rocket.cs` | silent-inert (no RCS authority after enable or disable) | high |
| `src/Patches/SpiffAeroPatches.cs` | static `PhysicsStates.ComputeDerivatives(..., PartTree? parts)` prefix (the static overload, found by name; binds `parts`, reads `PartTree.OwningVehicle`) marks an enabled kitten for this worker thread; private static `PhysicsStates.ComputeAerodynamicLoads(..., ref Disturbances disturbances, ...)` prefix + postfix by string take back the `TorqueBody` it added (`Disturbances.AddPureTorqueBody`). `ForceBody` (drag) stays. The `ComputeDrag` fallback, used only when the part tree has no surface flow, is not covered | reflection-string | `decomp/KSA/PhysicsStates.cs` (`ComputeDerivatives`, `ComputeAerodynamicLoads`), `decomp/KSA/Disturbances.cs` | patch-install / silent-inert (RATE swings away, UP tumbles near 100 m/s: scenario `rate-hold`) | high |

## Flight computer, helm and navball

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffControlFramePatches.cs:FramePostfix` | `Vehicle.Helm2Body` getter postfix (`AccessTools.PropertyGetter`). Returns `SpiffOrientation.RocketCtrl2Body` (nose = head, -Z) for an enabled kitten that has no `ControlPart` / `ControlConnector`. Feeds `HelmRates`, the navball and the worker `FlightComputer.Helm2Asmb` → `Tnm2Asmb` / `Ctrl2Asmb`. Tiny expression-bodied getter: an inlined call site would bypass the patch | harmony-postfix | `decomp/KSA/Vehicle.cs` (`Helm2Body` and its readers), `decomp/KSA/FlightComputer.cs` | patch-install / silent-inert (nose 90 degrees off) | medium |
| `src/Patches/SpiffNavballPatches.cs:MarkerPostfix` | private `Vehicle.UpdateNavBallMarkers()` postfix by string; private field `_navBallMarkerData` (`NavBallMarkerData`, injected by ref as `____navBallMarkerData`; `ThrustValid`, `ThrustDirHelm`). Stock divides the worker's `FlightComputer.Tnm2Asmb` by the main-thread `Helm2Asmb`, which `FlightComputer.CopyFrom` never copies | reflection-string | `decomp/KSA/Vehicle.cs`, `decomp/KSA/NavBallMarkerData.cs`, `decomp/KSA/FlightComputer.cs` (`CopyFrom`) | silent-inert (logs "correction unavailable", stock marker 90 degrees off) | high |
| `src/SpiffController.Actions.cs:ApplyAssist`, `src/Core/SpiffFlightSettings.cs` | `FlightComputer.AttitudeMode`, `BurnMode`, `SetManualThrustMode(Direct)`, `RCSMode`, `AttitudeFrame`, `AttitudeTrackTarget`, `CustomAttitudeTarget`, `RollMode`, `AngleDeadband`, `RateLimit` (saved, restored, persisted); `RateHold(VehicleReferenceFrame.EnuBody)`, `TrackTarget(FlightComputerAttitudeTrackTarget.Up)`, applied through `SpiffFrameHook` (the worker's copy of the flight computer overwrites main-thread changes after the step). Relies on stock Auto mode turning held steering keys into rate commands (`ManualAxisOverride`) and on TVC winning an axis at 0.1 x RCS authority; "steering held" (`AssistSteering`, reported only) = `Vehicle.GetThrusterFlags() & ThrusterMapFlagsEx.AllRotation` | typed-call | `decomp/KSA/FlightComputer.cs` (`ManualAxisOverride`, `ActiveControlSystem`), `decomp/KSA/ThrusterMapFlagsEx.cs`, `decomp/KSA/VehicleReferenceFrame.cs` | silent-inert (assist fights the pilot or does nothing) | medium |
| `src/SpiffController.cs:StopEngines`, `SpiffController.Actions.cs:ArmEngines` / `RequestEngines` | `EngineController.SetIsActive(null, bool)`, `IsActive`; `Vehicle.SetEnum(VehicleEngine.MainIgnite / MainShutdown)` (`_manualControlInputs.EngineOn`), `ClearHeldPlayerInput()`; then `FlightComputer.ReadUpdatedVehicleConfiguration(Vehicle)`, because `VehicleConfig.Gimbals` lists only gimbals whose engine was active at the last read (without it the gimbals never steer); ignition needs `KittenEva.Authority` (Full unless incapacitated) | typed-call | `decomp/KSA/EngineController.cs`, `decomp/KSA/Vehicle.cs` (`SetEnum`), `decomp/KSA/KittenEva.cs` (`Authority`) | silent-inert (engines will not light, or no thrust vectoring) | medium |
| `src/Game/SpiffTelemetry.cs` | `Vehicle.CenterOfMassAsmb`, `TotalMassPropsBody.Inertia`, `TotalMass`, `PropellantMass`, `ComputeLiveThrust()`, `GetEnu2Cce()`, `Body2Cce`, `BodyRates`, `GetRadarAltitude()`, `GetManualThrottle()`, `GetMinThrottle()`; `PartTree.RocketNozzles` / `Gimbals` `ModulesAndStates`: foot-rocket nozzles only (parent template id), centre of thrust from `RocketNozzle.LocationAsmb` through `Part.MatrixAsmb2VehicleAsmb` (the state is refreshed only while firing), live thrust from `RocketNozzleState.Performance.TotalThrust` x `ThrustDirectionVehicleAsmb` (not `ComputeLiveThrust()`, which adds the MMU RCS), `GimbalState.AngleY/AngleZ`; `TotalFillFraction`; `EngineController` parent template id | typed-call | `decomp/KSA/Vehicle.cs`, `decomp/KSA/PartTree.cs`, `decomp/KSA/RocketNozzleState.cs`, `decomp/KSA/GimbalState.cs` | compile | low |

## Input

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffFlightPatches.cs:OnKeyPrefix` | `KittenEva.OnKey(GlfwKeyEvent keyEvent)` prefix (`Priority.First`, binds `keyEvent`) → reverse patch of `Vehicle.OnKey(GlfwKeyEvent)`, a frozen copy of the base body made at install (a C# call would dispatch back to the override). Since r6109-6111 that body runs inside `using (CommandDelay.From(this))` (a try/finally around a ref struct), which Harmony copies; a `KittenEva` is always `CommandReach.OnBoard`, so its keys are never refused or delayed | harmony-prefix | `decomp/KSA/KittenEva.cs`, `decomp/KSA/Vehicle.cs` (`OnKey`) | patch-install / silent-inert (vessel keys ignored) | high |
| `src/Patches/SpiffFlightPatches.cs:ProcessInputPrefix` | `KittenEva.ProcessInput(InputAction action, GlfwKeyAction keyAction, GlfwModifier modifiers)` prefix (binds all three names) → reverse patch of `Vehicle.ProcessInput` | harmony-prefix | `decomp/KSA/KittenEva.cs`, `decomp/KSA/Vehicle.cs` (`ProcessInput`), `decomp/KSA/InputAction.cs` | patch-install / silent-inert | high |

## Renderer

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffRenderPatches.cs:VehiclePrefix` | `Vehicle.UpdateRenderData(IViewport, int)` (declared virtual; `KittenEva` overrides it) prefix with `Priority.First`: skips the base body for equipped kittens except during the mod's own early call. The method is also patched by unscience I Feel Seen (prefix) and Godzilla (transpiler) | harmony-prefix | `decomp/KSA/Vehicle.cs`, `decomp/KSA/KittenEva.cs` (`UpdateRenderData` override) | patch-install / wrong-draw | medium |
| `src/Patches/SpiffRenderPatches.cs:BeforePartUpload` | `PartModelRenderer.UpdateRenderData(IViewport viewport, int frameIndex)` prefix (binds both names); for each equipped kitten in `Program.VehiclesInFrame`, a `DynamicMethod` makes a nonvirtual `call Vehicle.UpdateRenderData`, so other mods' patches still run and the kitten's animation does not advance twice | harmony-prefix | `decomp/KSA/PartModelRenderer.cs`, `decomp/KSA/Program.cs` | patch-install / wrong-draw (equipment invisible) | high |
| `src/Patches/SpiffRenderPatches.cs` | per-viewport order in `Program`: non-kitten vehicles (`!(vehicle is KittenEva) && !ExcludedFromViewport`) → editor trees → `Universe.UpdateRenderData` → `PartModelRenderer.UpdateRenderData` (part batch upload); kittens are drawn later. Equipment must be submitted before the upload | lifecycle | `decomp/KSA/Program.cs` (per-viewport render data, `ExcludedFromViewport`) | wrong-draw (equipment missing or a frame late) | high |
| `src/Patches/SpiffRenderPatches.cs:BeforePartUpload` | skips `viewport.Is(ViewportType.ReflectionProbe)` when `viewport.GetCamera().Following == kitten`, reproducing `Program.ExcludedFromViewport` → `VesselReflectionProbe.Excludes` (6016); counters `EquipmentSubmissions` / `ProbeSkips` | typed-call | `decomp/KSA.Rendering/VesselReflectionProbe.cs`, `decomp/KSA/Program.cs`, `decomp/KSA/ViewportType.cs` | wrong-draw (equipment in the kitten's own cubemap) | high |
| `src/Patches/SpiffEditorPatches.cs:RenderCharacter` | `SuperMeshRenderSystem.ClearBuckets(IViewport)` postfix, only for `Program.Instance.SuperMeshRenderSystem`, `Program.RenderedViewport == Program.MainViewport`, `EditingSpace.Parts == kitten.Parts`. Calls `KittenRenderable.UpdateRenderData(IViewport, int, double, float4x4, double3, double3, in LocomotionState, in KittenAnimInputs)` with `HideHead` forced false, transform from `EditingSpace.GetMatrixAsmb2Ego(camera)`; `Program.RenderEditor` clears the character buckets after part render data, before the pre-pass | harmony-postfix | `decomp/KSA/SuperMeshRenderSystem.cs`, `decomp/KSA/Program.cs` (`RenderEditor`), `decomp/KSA/KittenRenderable.cs` | patch-install / wrong-draw (no kitten body in the editor) | high |
| `src/Game/SpiffThugLife.cs` (shared `ThugLife`) | Compiles `shared/ThugLife` (its rows are in [shared.md](shared.md#renderer-thuglife-main-pass-quad)): `ThugLifeRenderPatches.Apply` installs this copy's `SuperMeshRenderSystem.RenderMainPass` postfix and `Program.Dispose` prefix under `MeowSci.SpacecatSpiff` (optional: a failure logs "Thug Life unavailable" and leaves the button hidden), `KittenGlassesToggle` on the flown `KittenEva`'s root part; slides advanced with real time (`Stopwatch`) from `OnAfterFrame`; cleared when `Universe.CurrentSystem` changes and on unload. Coexists with unscience's copy (each draws its own pair) | harmony-postfix | `decomp/KSA/SuperMeshRenderSystem.cs`, `decomp/KSA/Program.cs` | patch-install / wrong-draw (no glasses) | low |

## IVA and crew (EVA)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/SpiffController.cs`, `src/Core/SpiffEvaSettings.cs` | `KittenEva.LocomotionState.Mode == LocomotionMode.Ladder` (refusal), `KittenEva.ControlMode` / `SetControlMode(KittenControlMode)`, `Vehicle.SetControlPart(Part?, Part.Connector?)`, `ControlPart`, `ControlConnector`, `FlightComputer` (EVA settings captured and restored); `KittenEva.Character.Id` | typed-call | `decomp/KSA/KittenEva.cs`, `decomp/KSA/Vehicle.cs` | compile / silent-inert | medium |
| `src/Patches/SpiffFlightComputerPatches.cs:Apply` | `Vehicle.IsFlightComputerDisabled<T>(T)` (virtual; `KittenEva` overrides it to disable every action), called nonvirtually as `IsFlightComputerDisabled<Enum>` through a `DynamicMethod` | typed-call | `decomp/KSA/Vehicle.cs`, `decomp/KSA/KittenEva.cs` | patch-install / silent-inert (vessel buttons dead) | medium |
| `src/Game/AgentCommands.cs:Eva` | `EVADoor.PerformEvaForSeat(Vehicle, IVASeat)` → `EvaRequest.Queued`; `Vehicle.SetSeatCrew(IVASeat, KeyHash, string, bool)` → `CrewSeatResult.Seated`; `Universe.KittenRoster.Find/Kittens`, `KittenRosterEntryData.Kia/Retired/AssignedToVehicle/NameHash/Name`, `IVASeat.AssignedKittenHash/TemplateId` (harness only) | typed-call | `decomp/KSA/EVADoor.cs`, `decomp/KSA/Vehicle.cs`, `decomp/KSA/KittenRosterData.cs`, `decomp/KSA/KittenRosterEntryData.cs` | silent-inert | low |

## Vehicle editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffEditorPatches.cs:ClearRootSelection` / `AllowDelete` / `AllowFocus` | `VehicleEditor.OnFrame` postfix; `OnMouseButton`, `OnKey`, `UpdateSelected`, `DeletePart(Part part)`, `SetFocusedTree(PartTree newFocus)` prefixes (argument names bound), all resolved with `AccessTools.Method` by name only, so an added overload throws `AmbiguousMatchException` at install. Keep the kitten's root (`Highlighted`, `Selected`, `Part.Grabbed/Highlighted/Selected`) from being picked, deleted or refocused | harmony-prefix | `decomp/KSA/VehicleEditor.cs` | patch-install / crash (kitten root replaced) | high |
| `src/Patches/SpiffEditorPatches.cs:AllowDuplicate` / `AllowNewVehicle` | private `VehicleEditor.DuplicateHighlightedPart()`, `RequestNewVehicle()`, `FinalizeNewVehicle()` prefixes by string | reflection-string | `decomp/KSA/VehicleEditor.cs` | patch-install | high |
| `src/Patches/SpiffEditorPatches.cs:PreserveCharacter` | `VehicleSaveData.Create(string, PartTree tree)` postfix (exact `Type[]`, binds `tree`): writes `VehicleSaveData.Character = KittenEva.Character.Id` for the live kitten's root, so the edited tree stays a kitten | harmony-postfix | `decomp/KSA/VehicleSaveData.cs`, `decomp/KSA/VehicleEditor.cs` (apply on exit) | save-format (edited kitten comes back as a vessel) | medium |
| `src/SpiffController.cs:OpenEditor` / `Dispose`, `SpiffController.Actions.cs` | `Program.EditorFlag = true` opens the existing-vehicle editor on `Program.ControlledVehicle` (a `KittenEva`); `Program.IsEditorOpen`, `Program.Editor.ExistingVehicle`, `EditingSpace`. Teardown copies the stock frame loop: `Program.Editor.Dispose()`, `Program.Editor = null`, `EditorFlag = false`, `CrewAssignmentWindow.Close()`, `VehicleSaves.Close()` | typed-call | `decomp/KSA/Program.cs` (`EditorFlag` handling), `decomp/KSA/VehicleEditor.cs` | silent-inert / crash (editor left open on unload) | medium |

## Camera

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffEditorOrientationPatches.cs:FramePostfix` | private `OrbitController.GetFrame2Ecl(IFollowable focused, CameraReferenceFrame referenceFrame)` postfix by string (exact `Type[]`, binds both names); rotates the editor camera basis by pi about X when `CameraReferenceFrame.Editor` follows the kitten's `VehicleEditingSpace` (`Asmb2Ecl`) | reflection-string | `decomp/KSA/OrbitController.cs`, `decomp/KSA/VehicleEditingSpace.cs`, `decomp/KSA/CameraReferenceFrame.cs` | patch-install / wrong-draw (kitten shown on its side) | high |
| `src/Patches/SpiffEditorOrientationPatches.cs:ScrollTranspiler` | private `OrbitController.EditorOnScroll(GlfwWindow, double2)` transpiler by string: exactly two `call double3.get_UnitX` and two `ldflda VehicleEditor.CameraOffset; ldfld double3.X` pairs | transpiler | `decomp/KSA/OrbitController.cs` | patch-install | high |

## Parts and vehicles

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Core/SpiffConnectors.cs` | `new Part.Connector(Part.Connector.TemplateBase { Key, Capabilities = ConnectorCapabilityFlags.BulkFluid }, root)`; `Part.Connectors` is a fixed array, grown or shrunk by replacing it (5707); `TemplateBase.Transform.PositionValue/RotationValue/ScaleValue`, `Connector.PositionParentAsmb/Asmb2ParentAsmb/Scale`, `ScaleFactors(Part.Scale).Scale`. Only on a `KittenBackPackPart` root that is not a subpart | typed-call | `decomp/KSA/Part.cs` (`Connector`, `Connectors`), `decomp/KSA/ConnectorCapabilityFlags.cs` | compile / silent-inert | medium |
| `src/Patches/SpiffConnectorPatches.cs:ConstructPrefix` / `ConstructPostfix` | private 11-argument `Part(string?, PartTemplate, PartInstance?, TransformDataReference<SubPartTemplate>?, Part?, TransformReference?, int, int, int, Part?, bool)` prefix (rewrites `__0`, reads `__1` / `__2`) + postfix; every construction path (save load, template subparts, the public constructors, `PartCloner`) chains through it (5801) | reflection-string | `decomp/KSA/Part.cs` | patch-install / save-format | high |
| `src/Patches/SpiffConnectorPatches.cs:CopyPostfix` | `Part(Part source, Part? parent)` postfix: re-adds owned anchors before `PartCloner` reconnects by connector index | harmony-postfix | `decomp/KSA/Part.cs`, `decomp/KSA/PartCloner.cs` | save-format (copies lose attachments) | medium |
| `src/Game/SpiffFitting.cs:Attach` | `ModLibrary.Get<PartTemplate>(id)` (throws for an unknown id; `TryGet` has no part case), `new Part(string, PartTemplate)`, `CreateOwnTree().ReinitializeDerivedValues()`, `Part.Scale` + `RefreshScale()`, `Asmb2ParentAsmb(Safe)`, `PositionParentAsmb(Safe)`, `SetStage`, `Part.Connection.Connect(IConnector, IConnector)`, `Part.AddChild(Part)`, then `PartTree.ResetCachedPosMatrixValues()` before `RecomputeAllDerivedData()` (sub-part matrices are cached; stale ones left the bells at the kitten origin, thrusting sideways). Seating maths copied from `EditorSnapMath.SeatStack` with no twist | typed-call | `decomp/KSA/Part.cs`, `decomp/KSA/PartTree.cs`, `decomp/KSA/ModLibrary.cs`, `decomp/KSA/EditorSnapMath.cs` | silent-inert (parts misplaced or refused) | medium |
| `src/Game/SpiffFitting.cs:Detach` / `Strip`, `src/SpiffController.Actions.cs:Undo` | `Part.Disconnect()`, `PartTree.Dispose()`, `Connection.OtherPart`, `Part.TreeParent`, `PartTree.RecomputeAllDerivedData()`, `Vehicle.UpdateVehicleConfiguration()` | typed-call | `decomp/KSA/Part.cs`, `decomp/KSA/PartTree.cs`, `decomp/KSA/Vehicle.cs` | silent-inert | medium |
| `src/Game/SpiffFitting.cs:FillTanks` | `PartTree.ApplyTankAssignments()`, `ModuleStateful<Mole, MoleState, MoleGlobalState, EmptyStruct>.TryGetFrom(tree.States, out states)`, `Tank.Refill(states)`, `RecomputeTotalFillFraction()`, `Moles.GetMutableGlobalStateForInitialization().ValuesUpdated = true`, `PerformanceSequences.SetDirty()`, then `Vehicle.RecomputeMassAfterSupplyChange()` (mass and flight-computer configuration; without it the fitted kitten weighed 170 instead of 213 kg) | typed-call | `decomp/KSA/PartTree.cs`, `decomp/KSA/Tank.cs`, `decomp/KSA/MoleGlobalState.cs` | silent-inert (empty tank, stale delta-v) | medium |
| `src/Core/SpiffConnectorUnload.cs:PrepareForUnload` | before removing persistence hooks: `Connection.Disconnect()`, re-`Connect` to the stock part endpoints, `HasCapabilities(ConnectorCapability.BulkFluid)`, `ConnectionPart.Connections`, `JobSystems.VehicleSolver.Wait()`; if a link cannot be converted, the passive hooks stay installed | typed-call | `decomp/KSA/Part.cs` (`Connection`) | save-format (attachments lost after unload) | medium |
| `src/Game/SpiffFitting.cs:EngineScaleFor` | `kitten.Parent` as `IParentBody`: `Mu`, `MeanRadius`, `GetPhysicalAtmosphere()` (on `Celestial` since 6000); `Vehicle.TotalMass` | typed-call | `decomp/KSA/IParentBody.cs`, `decomp/KSA/Celestial.cs` | silent-inert (engines sized wrong) | low |
| `src/Patches/SpiffTeleportPatches.cs:ReplacePlacementCall` | `Vehicle.TeleportToLocation(Celestial, double, double)` transpiler: exactly one call to static `Vehicle.GetInitialKinematicStateForLocation(Celestial, UniverseTime, double, double, double3, double3, double3, byte4)`; appends `ldarg.0` and calls `PlaceAtLocation`, which assumes the native +X-nose footprint and rewrites `InitialKinematicState.Body2Cce` / `BodyRates` | transpiler | `decomp/KSA/Vehicle.cs` (`TeleportToLocation`, `GetInitialKinematicStateForLocation`, `InitialKinematicState`) | patch-install / silent-inert (kitten placed on its back) | high |

## Saves

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffAnchorSerializers.cs:WorldPostfix` / `VehiclePostfix` | `GameSaves.UniverseSerializer` and `VehicleSaves.VehicleSerializer` getter postfixes return the mod's own `XmlSerializer(UniverseData / VehicleSaveData, XmlHelper.BuildAttributeOverrides())`, with `XmlElement("SpacecatSpiffAnchors", SpiffAnchorModule.SaveData)` added to `overrides[typeof(PartInstance), "Components"]` | harmony-postfix | `decomp/KSA/GameSaves.cs`, `decomp/KSA/VehicleSaves.cs`, `decomp/KSA/XmlHelper.cs` (`BuildAttributeOverrides`, the `PartInstance` `Components` mapping), `decomp/KSA/PartInstance.cs` | save-format (anchors dropped; every save goes through this serializer) | high |
| `src/Core/SpiffAnchorModule.cs` | `Module<SpiffAnchorModule>` with save key `spacecat-spiff.anchors`, `ModuleBase.SaveDataBase` (`InstanceOf`), XML type `SpacecatSpiffAnchors`, attributes `Payload` (`spacecat-spiff:v1:` + base64 JSON) and `Mode` (`SpiffModeRecord` JSON). The no-op `ApplySaveData` claims the record so native replay does not report it as dropped. Never rename (saves use them) | xml-schema | `decomp/KSA/Module.cs`, `decomp/KSA/ModuleBase.cs`, `decomp/KSA/PartInstance.cs` | save-format | high |
| `src/Patches/SpiffConnectorPatches.cs:SerializePostfix` | internal `Part.GetReferenceWithChildren(ref uint, PartInstance?, bool, EditorSnapshot.PreviousTransforms?)` postfix (exact array; `PreviousTransforms` found with `AccessTools.Inner` by string, 5939); adds the record to `__result.Components` once per node | reflection-string | `decomp/KSA/Part.cs`, `decomp/KSA/EditorSnapshot.cs`, `decomp/KSA/PartTree.cs` (`Serialize`) | patch-install | high |
| `src/Patches/SpiffStaleConnectorGuard.cs` | `PartInstance.DropStaleConnectors()` prefix + postfix (5866): hide the validated owned connector suffix, then put it back in saved order; called by `CelestialSystem.DeserializeSave` and `UncompressedVehicleSave.Load` | harmony-prefix | `decomp/KSA/PartInstance.cs`, `decomp/KSA/CelestialSystem.cs`, `decomp/KSA/UncompressedVehicleSave.cs` | save-format (anchor links dropped with a "dropped connectors" alert, permanently after the next save) | high |
| `src/Core/SpiffConnectorData.cs:Decode` | the payload stores `StockConnectorCount`, and loading throws unless it equals `KittenBackPackPart`'s `Template.Connectors.Count` (0 at 6067). Owned anchors are the suffix after it (at most 16) | content-id | `Content/Core/PartAssets.xml`, `Content/Core/PartGameData.xml` (`KittenBackPackPart`, `KittenBackPackSubPart`), `decomp/KSA/EVADoor.cs` (`KittenBackPackPart` lookup) | save-format (every saved Spacecat Spiff kitten fails to load) | high |
| `src/Core/SpiffModeStore.cs`, `SpiffController.Actions.cs:RestoreLoaded` | mode captured when the root part is serialized, remembered per rebuilt root `Part` on load, and taken when the controller finds the owning `KittenEva` in `Universe.CurrentSystem.All` (engines stay disarmed after a load) | lifecycle | `decomp/KSA/Universe.cs` (`DeserializeSave`), `decomp/KSA/CelestialSystem.cs` | silent-inert (loads in EVA mode) | medium |

## Content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/SpacecatSpiff.xml` own ids | parts `SpacecatSpiff_Prefab_FootRocket` / `_TummyTank`, subparts `SpacecatSpiff_Subpart_FootBell` / `_TummyTank`, connectors `Top` / `Mount`, editor tag `Spacecat Spiff`; mirrored in `src/Core/SpiffLayout.cs` and checked by `tools/check-stage.py` | content-id | saved craft and scenes | save-format | high |
| `assets/SpacecatSpiff.xml` (`EditorTagDef Id="Spacecat Spiff"`, `EditorTag Ref`) | `EditorTagDef` → `EditorTagDefinition` | xml-schema | `decomp/KSA/AssetBundle.cs`, `decomp/KSA/EditorTagDefinition.cs`, `Content/Core/CoreEditorTagsGameData.xml` | crash (content error) / parts missing from the filter | low |
| `assets/SpacecatSpiff.xml` (FootBell `PartModelDynamic` / `MeshView` / `ConvexHull`) | meshes `CorePropulsionA_Subpart_EngineACompactVacAssembly` and `_VM` (`CorePropulsionA_MeshAtlas`), collider mesh `_ColMesh_CorePropulsionA_Subpart_EngineACompactVacAssembly_1` (`CorePropulsionA_CollisionAtlas`, `HostOnly`; since 6043 render atlases skip `_Col*` names); material `CorePropulsionA_Material`. Referenced by id, no `Parent=` | content-id | `Content/Core/CorePropulsionAAssets.xml` (`SubPart Id="CorePropulsionA_Subpart_EngineACompactVacAssembly"`, the two `MeshAtlas` rows; the `.glb` atlases are not in the reference copy), `decomp/KSA/MeshAtlasFileReference.cs` | crash (content error) / wrong-draw | medium |
| `assets/SpacecatSpiff.xml` (TummyTank `PartModelDynamic` / `MeshView`) | meshes `CoreFuelTankA_Subpart_RadialMPQuarterWA` and `_VM` (`CoreFuelTankA_MeshAtlas`), material `CoreFuelTankA_Material` | content-id | `Content/Core/CoreFuelTankAAssets.xml` | crash (content error) / wrong-draw | medium |
| `assets/SpacecatSpiff.xml` (`PlumeTrailTemplate Id="SpacecatSpiffTrail"`, `ReactionPlume` > `PlumeTrail Ref`) | `PlumeTrailTemplate` XML schema (`Color`, `DensityMultiplier`, `EndRadius`, `Lifetime`), `ReactionPlumeReference.PlumeTrail`, `RocketNozzle.EffectivePlumeTrail`, emission in `Vehicle` (`volumetricTrailRenderer.SubmitEmitter`, only while `DutyCycle` > 0) | content-schema | `decomp/KSA/PlumeTrailTemplate.cs`, `RocketNozzle.cs`, `Vehicle.cs` (plume trail submit), `Content/Core/PlumeTrailAssets.xml` (`DefaultPlumeTrail`, the model) | crash (content error) / no trail | low |
| `assets/SpacecatSpiff.xml` (`VolumetricExhaust Ref="EngineACompact"`, `SoundEvent Ref="DefaultEngineSoundBehavior"`) | `VolumetricExhaustTemplate EngineACompact`, `CompoundSound DefaultEngineSoundBehavior` | content-id | `Content/Core/ExhaustAssets.xml`, `Content/Core/Sounds.xml`; stock users in `Content/Core/CorePropulsionAGameData.xml` | crash (content error) / no plume or sound | medium |
| `assets/SpacecatSpiff.xml` (`Reaction Ref="MMH_NTO"`, `MixtureRatio 1.6`), `src/Core/SpiffLayout.cs` (`EngineThrustSeaLevel` 2953 N, `EngineThrustVacuum` 3110 N) | `MixtureReaction MMH_NTO`; the code sizes engines with thrust constants worked out from this reaction, 50 bar, area ratio 4 and the 0.0444 m exit | content-id | `Content/Core/Reactions.xml`, `decomp/KSA/MixtureReaction.cs` | crash (content error) / silent-inert (TWR off target) | high |
| `assets/SpacecatSpiff.xml` (`Material Ref="Aluminum.2014" Phase="Solid"`, `RoleAffinity Engine`) | `Substance Aluminum.2014`, `ConsumerRole.Engine` | content-id | `Content/Core/Materials.xml`, `decomp/KSA/ConsumerRole.cs`, `decomp/KSA/AsmbTankTemplate.cs` | crash (content error) / tank not feeding engines | medium |
| `assets/SpacecatSpiff.xml` (SubPart `Rockets/PressureFedRocket` with `Core KeyRef`, `Nozzles`, `MinimumThrottle`; `RocketCores/Combustor` with `FeedsFrom FromParent`, `Reaction`, `MaxPressure`, `ThermalEfficiency`; `RocketNozzles/DeLavalNozzle` with `ExitDiameter`, `FxExitDiameter`, `AreaRatio`, flow and expansion efficiency, `ExhaustLocation/Direction`, `ReactionPlumes/ReactionPlume`, `SoundEvent Action`) | rocket template schema (element names from `PartTemplate` `XmlArrayItem`s) | xml-schema | `decomp/KSA/PartTemplate.cs`, `RocketTemplate.cs`, `PressureFedRocketTemplate.cs`, `CombustorTemplate.cs`, `RocketCoreTemplate.cs`, `DeLavalNozzleTemplate.cs`, `RocketNozzleTemplate.cs`; stock twin in `Content/Core/CorePropulsionAGameData.xml` | crash (content error) / silent-inert (thrust differs from `SpiffLayout`) | high |
| `assets/SpacecatSpiff.xml` (Part `Gimbals/Gimbal` with `SubPart KeyRef`, `MaxAngleY/Z`, `ConstrainToCircle`, `MaxSlewRate`; `RocketEngineControllers/RocketEngineController` with `Rockets/Rocket SubPart KeyRef`; `ConsumerFeedWirings/ConsumerFeedWiring` with `FeedsFrom/Connector KeyRef="Top"`; `Connectors/Connector` with `Transform`, `Capabilities BulkFluid`; `InertMasses/SolidSphereMass`) | part template schema | xml-schema | `decomp/KSA/PartTemplate.cs`, `Gimbal.cs`, `RocketEngineControllerTemplate.cs`, `ConsumerFeedWiring.cs`, `SolidSphereMassTemplate.cs` | crash (content error) / silent-inert (engine unfed or fixed) | medium |
| `assets/SpacecatSpiff.xml` (`Components`: `PartModelDynamic`, `MeshView`, `Collider` with `ConvexHull` / `Sphere`, `Tank/SphericalTank` with `Material`, `OuterRadius`, `WallThickness`, `RoleAffinity`) | module and collider schema | xml-schema | `decomp/KSA/PartModelDynamicModule.cs`, `MeshViewModule.cs`, `ColliderModule.cs`, `Tank.cs`, `SphericalTankTemplate.cs` | crash (content error) | medium |

## UI and gauges

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Patches/SpiffFlightComputerPatches.cs:ReplaceEvaContext` | static `GaugeCanvas.IsVisibleIn(List<GaugeVisibilityFlag>, GaugeContextMatch)` transpiler (`IsVisibleInAll` on 6067, renamed by r6073): exactly two `isinst KittenEva` (the `EVA` / `Vehicle` cases) replaced, so it serves AND (`All`) and OR (`Any`) canvases alike. The method serves both `GaugeCanvas.IsContextVisible` (with the canvas's `ContextMatch`) and `GaugeComponent.IsContextVisible` (always `All`) | transpiler | `decomp/KSA/GaugeCanvas.cs`, `decomp/KSA/GaugeComponent.cs`, `Content/Core/Gauges.xml` | patch-install (every group rolls back) | high |
| `src/Patches/SpiffFlightComputerPatches.cs:ReplaceButtonPolicy` | `GaugeButtonFlightComputer.IsDisabled()` and `PackData()` transpilers: exactly one call to `Vehicle.IsFlightComputerDisabled<Enum>` in each | transpiler | `decomp/KSA/GaugeButtonFlightComputer.cs` | patch-install | high |
| `src/Game/AgentCommands.cs:Describe` | `GaugeCanvas.IsVisibleIn(new List<GaugeVisibilityFlag> { EVA / Vehicle }, GaugeContextMatch.All)` (reports the transpiled answer) | typed-call | `decomp/KSA/GaugeCanvas.cs`, `decomp/KSA/GaugeVisibilityFlag.cs` | compile | low |
| `src/Ui/SpiffWindow.cs` | `ConsoleStyle.BeginWindow(id, title, signature, ref bool open, float2, ImGuiWindowFlags)` (returns false after ending the window itself; 5968 collapse, 6053 clamp), `BeginBody`, `PushWidgetStyle/PopWidgetStyle`, `EndBody`, `BeginFooter`, `FooterStatus`, `EndFooter`, `EndWindow`, `ContentAvailWidth`; `ConsoleWidgets.PrimaryButton/Button/PositiveButton/DangerButton/Segmented/ItemTooltip/BeginRow/ValueText/EndRow/ButtonHeight`; `ImGui.GetMainViewport` | imgui | `decomp/KSA/ConsoleStyle.cs`, `decomp/KSA/ConsoleWidgets.cs` | compile / wrong-draw | medium |

## Lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | StarMap `[StarMapMod]`, `IModMenuService` constructor injection; `[StarMapAllModsLoaded]` (controller, `Patcher.Patch` under Harmony id `MeowSci.SpacecatSpiff`, then `AddModMenuItem("Spacecat Spiff", toggle)`), `[StarMapAfterOnFrame]` controller `Update`, `[StarMapAfterGui]` window, `[StarMapUnload]` (menu item, controller, unpatch) | lifecycle | `repos/starmap` `StarMap.API` (`OnGuiAttributes.cs`, `Services/IModMenuService.cs`) | silent-inert | medium |
| `src/Mod.cs:OnAfterFrame` → `SpiffController.Update` | StarMap runs `[StarMapAfterOnFrame]` as a postfix on the private `Program.OnFrame(double, double)`, every frame whether the UI is shown or not (it was `[StarMapBeforeGui]`, a prefix on `Program.OnDrawUiFrame`, which stops while the UI is hidden). Drives the stability assist, load restore, post-editor enable and pruning | lifecycle | `repos/starmap/StarMap.Core/ModRepository/RuntimeMod.cs`, `decomp/KSA/Program.cs` (`OnFrame`) | silent-inert | medium |
| `src/Patcher.cs`, `src/Patches/SpiffPatches.cs` | Harmony 2 `Patch` / `Unpatch` / `CreateReversePatcher`; install order frame hook → connector → editor → flight (+ render) → flight computer → control frame → navball → air → editor orientation → RCS → teleport; any throw rolls back all of them; unload keeps the connector, editor and flight hooks if `SpiffConnectorUnload` cannot convert the links | lifecycle | `Directory.Packages.props` (Lib.Harmony) | patch-install | low |
| `src/SpiffController.cs:Dispose` | waits for `JobSystems.VehicleSolver` and `ClothSolvers` outside the frame hook, ends a kitten edit, restores EVA settings and the RCS cache | lifecycle | `decomp/KSA/JobSystems.cs`, `decomp/KSA/Program.cs` | crash (worker race on unload) | medium |
| `src/Core/VehicleProvider.cs`, `SpiffController.cs:Update` | `Universe.CurrentSystem?.All.UnsafeAsList()`, `Vehicle.IsDebris`, `IsDisposed`; a null `CurrentSystem` clears pending work (the mod's own copy, not shared) | typed-call | `decomp/KSA/Universe.cs`, `decomp/KSA/CelestialSystem.cs` | silent-inert | low |
| `src/Game/AgentCommands.cs` | `[AgentCommand]` harness bridge (`harness/sdk/AgentHooks.props`, compiled in, nothing shipped; never called without the harness): `spiff.state/window/eva/transmogrify/load-editor/undo/engines/assist/flight-computer/mark-nose/mode/tune/thugLife`; `Universe.CurrentSystem.Get(id)`, `Program.ControlledVehicle`, `Vehicle.Situation`, `ModLibrary.Get<PartTemplate>`; `spiff.state` diagnostics read `Part.PositionVehicleAsmb`/`Asmb2VehicleAsmb`/`ComputeBoundingBoxVehicleAsmb()`, `RocketNozzle.LocationAsmb`/`ExhaustDirectionAsmb` and `RocketNozzleState`, `Tank` volumes and `PartTree.Moles.States`, and public `FlightComputer` fields (`VehicleConfig.Gimbals`, `ActiveControlSystem`, error angles and rates, `TvcTorqueAuthority`, `RcsTorqueAuthority`, `SteeringInterval`) | lifecycle | `harness/docs/BRIDGE.md` | silent-inert | low |

# Watch signals

* Changelog keywords: EVA, kitten, jetpack, backpack, locomotion, character physics, `IsKitten`, vehicle solver,
  worker, `PrepareFrame`, aerodynamics, drag, surface loads, air torque, flight computer, attitude hold, rate hold, helm, control part, navball, thrust marker,
  RCS, thruster map, control map, gauges, gauge visibility, EVA context, gauge buttons, engine ignite, teleport,
  surface placement, editor (existing vehicle, kitten, duplicate, new vehicle, focus, camera, scroll, pan),
  reflection probe, render data, part batch, save, serializer, `PartInstance`, connectors, stale connectors,
  `Part` constructor, editor snapshot, CorePropulsionA, VTR-10, compact engine, CoreFuelTankA, radial tank,
  MMH/NTO, reactions, exhaust, engine sound, ConsoleStyle, menus.
* Decomp: `KSA/Universe.cs` (`ExecuteNextVehicleSolvers`), `Program.cs` (`PrepareFrame` order, per-viewport render
  data, `RenderEditor`, `EditorFlag`, `DrawUI`), `PhysicsStates.cs`, `VehicleUpdateState.cs` and the `IsKitten` readers, `Vehicle.cs`
  (`OnKey`, `ProcessInput`, `Helm2Body`, `UpdateNavBallMarkers`, `UpdateRenderData`, `IsFlightComputerDisabled`,
  `TeleportToLocation`, `GetInitialKinematicStateForLocation`, `SetEnum`), `KittenEva.cs`, `KittenRenderable.cs`,
  `FlightComputer.cs` (`CopyFrom`), `ThrusterController*.cs`, `PartTree.cs` (`RecomputeRocketControls`,
  `EnsureDerived`, `FlushDirtyDerived`, tanks), `GaugeCanvas.cs`, `GaugeComponent.cs`, `GaugeButtonFlightComputer.cs`,
  `OrbitController.cs`, `VehicleEditor.cs`, `VehicleSaveData.cs`, `Part.cs` (constructors, `Connector`,
  `GetReferenceWithChildren`), `PartInstance.cs`, `EditorSnapshot.cs`, `GameSaves.cs`, `VehicleSaves.cs`,
  `XmlHelper.cs`, `PartModelRenderer.cs`, `SuperMeshRenderSystem.cs`, `KSA.Rendering/VesselReflectionProbe.cs`,
  `EditorSnapMath.cs`, `EVADoor.cs`, `ConsoleStyle.cs`, `ConsoleWidgets.cs`.
* Content: `Core/PartAssets.xml` and `Core/PartGameData.xml` (`KittenBackPackPart` connectors and jets),
  `Core/CorePropulsionAAssets.xml` and its two atlases, `Core/CoreFuelTankAAssets.xml`, `Core/ExhaustAssets.xml`,
  `Core/Sounds.xml`, `Core/Reactions.xml` (`MMH_NTO`), `Core/Materials.xml`, `Core/Gauges.xml`.

# In-game acceptance

Scenarios are in `mods/spacecat-spiff/tests/game/scenarios/`; the bridge commands are `spiff.*`
(`src/Game/AgentCommands.cs`). The harness layer (`mods/spacecat-spiff/ksa-agent.json`) turns on
`graphics.vesselCubemapReflections` and adds the `spiff-pod` test design. Results are
at the end of this list.

* **Startup and patch install** — **smoke**: started without error, `patchesReady`, `frameHook`, both parts loaded.
  The log lines themselves are read by hand (`harness/ksa-agent logs`).
* **Window and button gating** from the Mods menu: disabled with a hint for a non-kitten, enabled for a flown EVA
  kitten — **buttons**.
* **Transmogrify in place**: four nodes, tank and two rockets fitted, full tank, engines armed, Spacecat Spiff
  mode, vessel gauges instead of EVA ones (`IsVisibleIn`), engine scale 1.03 and TWR 0.6 to 3 on Earth —
  **transmogrify**.
* **Flies and stays controllable**: climb, hover, pitch and yaw under the Upright assist (stands back up), Hold stops a turn
  (exercises `IsKitten`, the reverse-patched input, the helm frame, RCS mapping and the flight computer) —
  **flight**.
* **RATE holds in air**: after UP at full throttle, after a W tap, with the engines off, and after a jetpack flight —
  **rate-hold**.
* **Transmogrify in Editor**: the editor opens on the kitten with the tagged parts; leaving it enters Spacecat Spiff mode
  with the engines armed — **load-editor**. Head-up view and scroll pan, the root guards
  (select, delete, duplicate, focus) and the editor body render are only seen in its pictures.
* **Back to EVA** removes parts and nodes, the EVA gauges return, and a second Transmogrify works — **undo**.
* **Save and load** keep nodes, parts and mode (engines disarmed by design) — **saves**.
* **Looks and reflection probes**: tank hidden, rockets barely visible, equipment drawn in the main view, probe
  skips counted (`equipmentSubmissions`, `probeSkips`) — **render** (pictures).
* **Thug Life**: the glasses slide on from off-screen, rest at the unscience pose, are drawn with no render-target
  mismatch, stay on through Transmogrify and slide away — **thug-life** (pictures). Also run with unscience
  loaded: both copies draw their own pair.
* All ten scenarios passed in the game on 6121 (2026-12-24), as on 6067 (2026-12-11, with **rate-hold** 2026-12-12; Luna was spot-checked by hand there). The harness cannot
  picture the open editor.
* No scenario: the reverse-patched `Vehicle.OnKey` (`vehicle.input` calls `ProcessInput`, not `OnKey`). Checked by hand on 6121 with
  `reflect.call` on `KSA.Program.Instance` `OnKey`, arguments `["@KSA.Program._window", "W", 0, "Press", 0]` (then `Release`).
* No scenario: the navball thrust marker, feet-down `TeleportToLocation`, editor copy (`Part(Part, Part)`)
  of an equipped kitten, and unload conversion of anchor links.

# Upgrade history

* **2026.12.16.6121** (from 6067): one break. `GaugeCanvas.IsVisibleInAll` became `IsVisibleIn(contexts, match)` (r6073):
  renamed in both patch sites, the bridge command, the test fixture (which gained an OR case) and UpgradeChecks. The
  IL anchors are unchanged (two `is KittenEva`). `Vehicle.OnKey` gained a `CommandDelay` scope (r6109-6111); the reverse
  patch copies it and it works. The stock Engine Control gauge now shows for a plain EVA kitten (engines or thrusters):
  stock behaviour. Verified: Release build, the four offline suites on the 6121 `KSA.dll`, stage and archive checks; in game
  all ten scenarios, the log lines of the patch install, the pictures, and real key events sent through `Program.OnKey` to a hovering kitten: W and A tilt it by about 8 degrees and it stands up again on release, Up raises the throttle, X stops the engines, Z restarts them.
  Fixed with it, not new (6067 has it): an access violation on exit once Thug Life had been used, in `shared/ThugLife` ([shared map](shared.md)).

* **2026.12.7.6067** ([build record](../builds/2026.12.7.6067.md)): the mod was created on this build (its code
  started from unscience's Iron Man submod). The code accounts for the 6067 gauge refactor (`GaugeCanvas.IsVisibleInAll`),
  reflection probes that follow the kitten (6016), the `GetReferenceWithChildren` overload (5939), stale connectors
  (5866), the RCS cache reset (5807), the private `Part` constructor and module-save envelope (5801) and the fixed
  connector array (5707).
