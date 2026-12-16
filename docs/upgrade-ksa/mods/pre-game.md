---
type: Touchpoint Map
title: pre-game game touchpoints
description: pre-game holds the game's clock below the chosen time compression through one postfix on Universe.ApplyVehicleSolvers and Universe.LimitNextStep, starts its systems from StarMap, adds 25 rover parts in XML (their physics numbers in our own `PreGame*` elements, which a postfix on XmlHelper.BuildAttributeOverrides teaches the part reader), and moves rovers on their wheels around ConstraintSim.Simulate (a prefix that hands the solver's velocity to the body, a postfix that reports wheel contact and boulder hits) and a postfix on UpdateIsAnyConstrained, drives them from the player's keys (prefixes on Vehicle.OnKey, ProcessInput and PrepareWorker), parks them through MotionlessTime, draws their motors' power through PowerConsumer, poses wheels and suspension sub-parts and draws a HUD (postfixes on Program.PrepareImGui and OnDrawUiViewports); the riskiest seams are the step limit, which fails silently if the game stops honouring it, the velocity hand-over, which silently doubles or loses forces if the game's pose integration or disturbances change, and the editor's rules for surface and root parts, which the rover parts are built around.
tags: [ksa, upgrade, pre-game, vehicles, physics, lifecycle, parts, xml]
resource: ../../../mods/pre-game/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code, at: 2026-12-15T23:45:00Z }
status: draft
---

# Summary

pre-game (`MeowSci.PreGame` and its system assemblies) starts its systems from StarMap and puts one limit into the game:
while a system holds the clock, the next simulation step ends no later than the real frame time times the held pace. The
player's chosen time compression is never set or refused. The rovers system adds 25 parts (`assets/PreGameRovers.xml`,
wheels, hub motors, suspensions, cores, batteries, chassis and a mast in a Rovers editor category). In each contact step of
a bubble the rovers' own solver moves every rover near ground: it reads the body's pose, velocity, mass and the game's
disturbances, steps the wheels against our height grid and the shapes around them, and writes the body's velocity back
before Bepu's step.

Failure modes: if `ApplyVehicleSolvers` is gone the pace patch is not installed, startup logs
`pre-game: clock pace not installed, the clock runs free: ...` and `pregame.state` shows `clock.pacer: false`; the
systems still start. Riskiest seam: `Universe.LimitNextStep`. If `GetJobSimStep` stops honouring `_stepLimitTime`, or
`ApplyVehicleSolvers` moves after `GetJobSimStep` in `Program.PrepareFrame`, nothing fails, but holds stop slowing the
clock (the smoke scenario's 5x hold then measures 100x). Second riskiest: the hand-over of velocity in the Simulate
prefix (`docs/rovers/physics.md`, "Handing the velocity back"). It assumes Bepu integrates an unconstrained body once per
step with `ConserveMomentumWithGyroscopicTorque` after `PoseIntegratorCallbacks.IntegrateVelocity` adds exactly the
`Disturbances` (force over mass, torque through the inverse inertia, `AccelPhys`). If that changes, nothing fails: rovers
creep, bounce or sink (the `stand` scenario's drift and load checks show it).

The parts are XML, so a schema change shows as content errors at load and parts missing from the Rovers category (the
`parts` scenario then loses parts from its craft). Quieter: if the editor's rules for surface connectors change (which
parts take surface mounts, which parts may be the root, stack against surface seating), parts still load but no longer
attach the way parts.md says; only the editor check of `mods/pre-game/docs/game-tests.md` shows that.

# Fast path

```sh
# from the repository root
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
python3 mods/pre-game/tools/check-stage.py artifacts/stage/pre-game
python3 mods/pre-game/tools/check-parts.py

P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in Universe Program ConstraintSim PhysicsBubble PoseIntegratorCallbacks Disturbances VehicleProperties MassProperties OffsetMassProperties PartFailureEvent BubbleClutterStatics BubbleOrigin VehicleUpdateState BepuHandles SimStep Celestial CelestialTerrain CelestialSystem Vehicle Part PartTree ClutterEcotypePhysicalData GizmosRenderer PartTemplate SubPartTemplate VehicleEditor EditorTagDefinition; do cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
rg -n 'IsAllowedAsRootPart|ResolveSnapTarget|ResolveFaceSnap|ResolveStack' $N   # surface and root rules (parts.md, "Rules")
rg -n -A6 'void LimitNextStep|SimStep GetJobSimStep' $N/Universe.cs   # the limit still ends the step
rg -n '_stepLimitTime = ' $N/Universe.cs                               # still cleared in ApplyVehicleSolvers only
rg -n 'ApplyVehicleSolvers\(\)|GetJobSimStep\(' $N/Program.cs          # apply still before the next step is chosen
# Signs that the game has its own rovers (docs/systems/rovers.md): any hit means read that page
rg -ln 'class (Wheel|Suspension|RoverController)' $N; rg -n '<Wheel' ../ksa-game-assemblies/current/Content/Core

dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game launch --build
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run smoke
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run parts
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run probe
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run stand
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run roll
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run boulder
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game shots parts --sheet
```

# Touchpoints

Paths in *Mod code* are relative to `mods/pre-game/`; *Look in* is under `ksa-game-assemblies/current/`.

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/ClockPacer.cs` | `Universe.ApplyVehicleSolvers()` (clears `_stepLimitTime`; runs before `GetJobSimStep` in `Program.PrepareFrame`), postfix at `Priority.Last` so systems' own postfixes set their holds first | harmony-postfix | `decomp/KSA/Universe.cs`, `Program.cs` (`PrepareFrame`) | patch-install; silent-inert if the order in the frame moves | high |
| `src/ClockPacer.cs` | `Universe.LimitNextStep(UniverseTime)` with `GetElapsedTime() + seconds`; honoured by `GetJobSimStep` only when the limit lies after the last step's end | typed-call | `decomp/KSA/Universe.cs`, `UniverseTime.cs` | compile; silent-inert (holds no longer slow the clock) | high |
| `src/ClockPacer.cs` | `Universe.CurrentSystem` (no limit without one: only then is it cleared), `GetElapsedSeconds` | typed-call | `decomp/KSA/Universe.cs` | compile | low |
| `src/AgentCommands.cs` | `Universe.GetSimulationSpeed()` (the chosen speed, for the harness only) | typed-call | `decomp/KSA/Universe.cs` | compile | low |

## Rovers: the physics step

All in `rovers/game/` (assembly `MeowSci.PreGame.Rovers`, Harmony id `MeowSci.PreGame.Rovers`); the Simulate prefix and
postfix, the UpdateIsAnyConstrained postfix and the refresh postfix go in together (`RoverPatches.cs`) or the rovers system
stays Unavailable; the markers postfix, a test aid, goes in apart and may fail alone (`rover.state` faults).

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `Physics/SimulateHook.cs` | `ConstraintSim.Simulate(double, ref readonly SimStep)` prefix (`SimStep.DeltaTime`, `PreviousTime`); called only from `PhysicsBubble.FullPhysicsConstrainedStep` when the bubble has contact work, on the vehicle-solver worker, before `BeginContactPass` and `Simulation.Timestep` | harmony-prefix | `decomp/KSA/ConstraintSim.cs`, `PhysicsBubble.cs` | patch-install; silent-inert if Simulate stops being the bubble's step | high |
| `Physics/SimulateHook.cs`, `Physics/RoverInstance.Solve.cs` | the same, postfix: after `Timestep`, `ApplyPendingHits` and `PartContactLoad.Apply`. `BodyHasFreshTerrainContact.Contains` (the game's own contact touched the chassis this step), else `.Add(handle, BufferPool)` and `BodyTerrainAccumulatedImpulse[handle] = 0` (read by the next step's `PoseIntegratorCallbacks.IntegrateVelocity` as a rolling brake); `ClutterStatics.ReportHit(0, StaticHandle, energy, body, mass, offset, separation)` then `ApplyPendingHits(sim)` (the pass start clears earlier reports); `FullPhysicsEndFrame` turns the flag into the `Rolling` situation | harmony-postfix, typed-call | `decomp/KSA/ConstraintSim.cs` (`BeginContactPass`, `DetectTerrainContact`, `HandleManifoldForVehicle`), `BubbleClutterStatics.cs`, `PhysicsBubble.cs` (`FullPhysicsEndFrame`), `PoseIntegratorCallbacks.cs` | patch-install; silent: rovers counted as flying, rolling braked by the game, or boulders never knocked loose | high |
| `Physics/SimulateHook.cs` | `ConstraintSim.UpdateIsAnyConstrained()` postfix: `IsAnyConstrained = true` while a rover off rails is near ground; called from `DetectCollisions` and the end of `FullPhysicsConstrainedStep`; read by `PhysicsBubble` to choose the contact step (1/60 s slices, `Simulate`) over the unconstrained one | harmony-postfix | `decomp/KSA/ConstraintSim.cs`, `PhysicsBubble.cs` (the step choice around `DetectCollisions`) | patch-install; silent: a rover held off the ground by its wheels has no Bepu contact, so the game would step it unconstrained and it falls through | high |
| `Physics/SimulateHook.cs` | private `ConstraintSim._contactPassDt` (float) by `AccessTools.FieldRefAccess`: the contact pass length, so the obstacle reach covers the whole pass | reflection | `decomp/KSA/ConstraintSim.cs` | silent: falls back to the step length (logged at start) | low |
| `Physics/RoverInstance.Solve.cs` (crew, loaded rovers) | `Vehicle.Crew` (span of `IVASeat`: `AssignedKittenHash`, `PositionAsmb`) for 50 kg per seated kitten, the game leaving crew out of `VehicleProperties.TotalMass`; 50 kg is the EVA kitten's mass in `Content/Core/PartGameData.xml` (KittenBackPackSubPart `CustomMass`); `Vehicle.Props` and `Vehicle.TryGetClutterStatics(out, out)` for a rover on rails in a bubble (no `UpdateState`, e.g. after a load) | typed-call, content-id | `decomp/KSA/Vehicle.cs`, `IVASeat.cs`, `Content/Core/PartGameData.xml` | quiet: crew weightless again (`crew` scenario, crewKg), a loaded parked rover ignores keys (`saves`) | medium |
| `Build/RoverRegistry.cs` | `Vehicle.TryGetClutterStatics(out _, out ConstraintSim?)` as the null-safe bubble test (`Vehicle.HasPhysicsBubble` dereferences the worker state and can throw) | typed-call | `decomp/KSA/Vehicle.cs` | compile; rovers not found in bubbles | medium |
| (not hooked: why parking takes 3 to 4.3 s) | `ConstraintSim.ReadBackFromSim` → `VehicleProperties.WakeFromSim` → `SetOnRails(false)` zeroes `MotionlessTime` while Bepu keeps the body awake; Bepu sleeps after 255 steps under 0.005 (`ConstraintSim.cs:248`, `:436`, `:441-442`; `VehicleProperties.cs:81`, `:86-91`; called at `PhysicsBubble.cs:2502`) | reading only | those lines | if the game changes it, the `functions` parking check moves; integration.md "Parking" | low |
| `Physics/RoverInstance.Solve.cs`, `Physics/HandOver.cs` | the hand-over: `Simulation.Bodies[handle]` `Velocity` written, `Awake`, `LocalInertia` (`InverseMass`, `InverseInertiaTensor`, the body's own inertia for the solver), `VehicleUpdateState.Disturbances[0]` (`ForceBody`, `TorqueBody`, `AccelPhys`, `GravitationMagnitude`) as `PoseIntegratorCallbacks.IntegrateVelocity` applies them; Bepu integrates an unconstrained body once per step (`AllowSubstepsForUnconstrainedBodies` false, `ConserveMomentumWithGyroscopicTorque`, copied in `rovers/physics/Solve/HostPose.cs`); loose boulders and other vehicles `ApplyLinearImpulse`, `ApplyAngularImpulse` (about the body's centre), `Awake` | typed-call, behaviour | `decomp/KSA/PoseIntegratorCallbacks.cs`, `Disturbances.cs`, `PhysicsBubble.cs` (`FullPhysicsConstrainedStep` computes the disturbances once per step), `decomp/BepuPhysics/PoseIntegrator.cs` | compile; silent: forces counted twice or lost (rovers creep or sink, `stand` drift and loads) | high |
| `Physics/RoverInstance.Solve.cs` | the rig on the main thread: `VehicleProperties.TotalMass`, `TotalMassPropsAsmb.Props.Inertia` (Bepu `Symmetric3x3`, vehicle axes about the centre of mass), `TotalMassInv`, `TotalMassPropsInvAsmb`, `CenterOfMassAsmb`; `Vehicle.Parent` as `Celestial`, `IParentBody.Mu`, `MeanRadius`, `Id`, `GetAtmosphereReference()` (soil: `Soils.ForBody`) | typed-call | `decomp/KSA/VehicleProperties.cs`, `OffsetMassProperties.cs`, `Celestial.cs`, `IParentBody.cs` | compile; wrong axes show as a rover turning on its own | medium |
| `RoverPatches.cs` | `Universe.ApplyVehicleSolvers()` postfix at `Priority.First` (registry refresh, main thread, no worker running) | harmony-postfix | `decomp/KSA/Universe.cs`, `Program.cs` (`PrepareFrame`) | patch-install | medium |
| `Physics/ProbeMarkers.cs`, `RoverPatches.cs` | private `Program.PrepareImGui(double)` postfix, installed apart (after `GizmosRenderer.ResetInstances`); `Program.GizmosRenderer.DrawSphere`, `Program.MainViewport.GetCamera()`, `Camera.GetPositionEgo`, `Celestial.GetCcf2Cce` | harmony-postfix, typed-call | `decomp/KSA/Program.cs` (`OnFrame`), `GizmosRenderer.cs` | patch-install; markers vanish (test aid only) | low |
| `Physics/GameAccess.cs` | internal static `ConstraintSim.ShapesVersion` by reflection (hull vertex cache key) | reflection | `decomp/KSA/ConstraintSim.cs` | silent: hulls copied every step, logged at start | low |
| `Physics/RoverInstance.cs`, `Build/RoverRegistry.cs` | `Universe.CurrentSystem.All` (`CelestialSystem.All`), `Vehicle.IsDisposed`, `ConstraintSim.HandleToState`, `Simulation.Bodies[...]` pose and velocity, `VehicleUpdateState.BepuHandles` (`Body`, `Terrain`), `.Origin` (`PositionBub`, `BubFrame`, `Parent`, `Time`), `.GetReadOnlyProps()` (`Situation.IsOnRails`, `CenterOfMassAsmb`), `.Bubble.ConstraintSim`, `.ReadOnlyVehicle`; `Vehicle.TryGetClutterStatics(out, out ConstraintSim)`; `Celestial.GetCci2Ccf`, `MaxTerrainRadius`; `ToBepu` / `FromBepu` | typed-call | `decomp/KSA/ConstraintSim.cs`, `VehicleUpdateState.cs`, `BubbleOrigin.cs`, `Vehicle.cs` | compile; wrong frames show as heights off in `rover.probe` | high |
| `Physics/CelestialRadius.cs` | `Celestial.GetTerrainHeightFromDirCcf(double3, accurate)` + `MeanRadius` (the function the terrain mesh and the 2 m contact grid are built from) | typed-call | `decomp/KSA/Celestial.cs`, `CelestialTerrain.cs`, `TerrainPatch.cs` | compile; silent if the contact ground stops following it (`rover.probe` compare) | high |
| `Physics/ObstacleGather.cs` | `Simulation.BroadPhase` (`StaticTree`/`ActiveTree.GetOverlaps`, leaves; sleeping bodies in the static tree; active leaves already grown by their own velocity), `ConstraintSim.ReadOnlyShapes`, `ConstraintSim.BufferPool`, `IsTerrainStatic`, `ClutterStatics` (`IsClutterStatic`, `TryGetClutterBody`), `Simulation.Statics[...]`, `Bodies[...]` (`Velocity`, `LocalInertia`, `Kinematic`), other vehicles' `BepuHandles.StaticObjectCollider` (each vehicle's own copy of the pad: skipped), Bepu `Compound`/`BigCompound.FindLocalOverlaps`, `ConvexHull` faces | typed-call | `decomp/KSA/ConstraintSim.cs`, `BubbleClutterStatics.cs`, `decomp/BepuPhysics/` | compile; the pad counted twice or boulders missed (`probe` scenario) | high |
| `Build/PartScan.cs` | `Vehicle.Parts.Parts`, `Part.TreeParent`, `Template.Id`, `InstanceId`, `PositionVehicleAsmb`, `Asmb2VehicleAsmb`, `Connections` / `Part.Connector.Id` | typed-call | `decomp/KSA/Part.cs`, `PartTree.cs` | compile; rovers not found (`rover.state`) | medium |
| `AgentCommands.Drive.cs` (harness only) | `Vehicle.TakeOffRails()`, `Vehicle.Situation`, `Vehicle.GetBody2Cci()`, `Universe.GetElapsedSeconds()`, `new PartFailureEvent { FailedParts, DestroyWholeVehicle = false }.Apply(vehicle)` (breaks a wheel off; refused while `vehicle.protect` is on) | typed-call | `decomp/KSA/Vehicle.cs`, `PartFailureEvent.cs` | compile | low |
| `AgentCommands.cs` (harness only) | `Simulation.RayCast` against the vehicle's terrain static, `BubbleClutterStatics.GatherNearestInstances` (with and without a simulation), `ShapeBatch.ComputeBounds`, `Compound.GetWorldPose`, `Program.ControlledVehicle`, `Vehicle.Parent`, `Vehicle.Orbit.StateVectors.PositionCci`, `Vehicle.IsControllable`, `Vehicle.Situation`, `Celestial.GetCci2Ccf()`; the probe scenario's boulders need `simulation.groundClutterCollisions` (`GameSettings`, `PhysicsBubble.SyncGroundClutterStatics`) | typed-call | `decomp/KSA/BubbleClutterStatics.cs` | compile | low |

## Rovers: driving, power, looks, HUD

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `Control/KeyHooks.cs`, `RoverPatches.cs` | `Vehicle.OnKey(GlfwKeyEvent)` prefix (`Input.Matches(in GlfwKeyEvent, InputAction)` for Forward, Backward, Left, Right, RollLeft, RollRight, TranslateLeft/Right/Up/Down; direct `GlfwKey` Space, LeftShift, T, X, H, N); reached only for the controlled vehicle and not above 30x (`ControlsLockout.IsLockedOutTimeWarp`), so the key record is our own | harmony-prefix | `decomp/KSA/Vehicle.cs` (`OnKey`), `Program.cs` (`DispatchKeyEvent`), `Input.cs` (default bindings) | patch target missing, or keys stage, fire RCS or stop reaching the rover | high |
| `Control/KeyHooks.cs` | `Vehicle.ProcessInput(InputAction, GlfwKeyAction, GlfwModifier)` prefix (ToggleStabilization = T, Sprint, CameraUp = Space, MainEngineShutdown = X, TranslateForward/Backward = H/N; the harness's `vehicle.input` calls it) | harmony-prefix | `decomp/KSA/Vehicle.cs` (`ProcessInput`) | patch target missing; scenarios cannot press keys | medium |
| `Control/KeyHooks.cs` | `Vehicle.PrepareWorker(SimStep)` prefix clearing drive bits of private `_manualControlInputs.ThrusterCommandFlags` (`ManualControlInputs`, `ThrusterMapFlags`) by `AccessTools.FieldRefAccess` | harmony-prefix, reflection | `decomp/KSA/Vehicle.cs` (`PrepareWorker`, `ThrusterActionLookup`), `ManualControlInputs.cs` | field renamed: throws at start (all patches roll back); thrusters fire while driving | medium |
| `Control/RoverControl.cs` | `Program.ControlledVehicle`, `IsControlledVehicleActive`, `GetPlayerDeltaTime()`, `ImGui.GetIO().WantCaptureKeyboard`, `Vehicle.IsControllable`, `Vehicle.Authority` (`ControlAuthority.AttitudeOnly`/`UploadedBurnsOnly`: signal lost), `Situation.IsOnRails()`, `Vehicle.TakeOffRails()`, `Universe.SimulationSpeed` | typed-call | `decomp/KSA/Program.cs`, `Vehicle.cs` | compile | low |
| `Physics/RoverInstance.Solve.cs` (parking) | `VehicleUpdateState.GetNewProps().MotionlessTime = 1` and `Situation.WithOnRails(true)` (as `ConstraintSim.ReadBackFromSim` does for a sleeping body) in the `Simulate` postfix; the speed it judges is the handed-back velocity plus `Disturbances[0]` times the step; `PhysicsStates.TryToPutOnRails` (from `PhysicsBubble`) puts it on rails as `Landed` at 1 s; the game never counts it up for a craft with contact (`UpdateActivity` returns early) | typed-call | `decomp/KSA/PhysicsStates.cs` (`UpdateActivity`, `TryToPutOnRails`), `PhysicsBubble.cs` (wake loop in `FullPhysicsStepUntil`), `ConstraintSim.cs` (`ReadBackFromSim`) | silent: rovers never park and hold the clock | high |
| `Control/DrivePower.cs` | `PowerConsumer` per motor part (`RelaySwitch`, `IsRelaying`, `Consumed` as `Watts`, `PowerManager.ResourceAvailable(batteries)`), `PartTree.Batteries` (`Modules[].MaximumCapacity`, `States[].Charge`, `Joules.Value()`), `Part.Modules.Get<PowerConsumer>()` | typed-call | `decomp/KSA/PowerConsumer.cs`, `PowerManager.cs`, `Battery.cs`, `ModuleStateful.cs` | silent: motors draw nothing, or never run out | medium |
| `Control/RoverControl.cs` (boulder notice) | `GameSettings.Current.Simulation.GroundClutterCollisions` read once per drive; `KSA.TimedAlert.Create(..)` | typed-call | `decomp/KSA/GameSettings.cs`, `TimedAlert.cs` | compile; no notice | low |
| `Looks/Poser.cs`, `RoverPatches.cs` | private `Program.PrepareImGui(double)` postfix (every frame, before render data); `Part.SubParts`, `Part.Template.SubPartInstances[i]` (`Key`, `Transform.PositionValue`, `RotationValue`, same order as `SubParts`), sub-part `PositionParentAsmb` / `Asmb2ParentAsmb` setters; `Part.FullPart.SubtreeModules.Get<ColliderModule>()` and `ColliderModule.NeedsColliderUpdate` (the game's colliders follow the posed sub-parts through `ConstraintSim.UpdateShape`, as `KeyframeAnimationModule` has them) | harmony-postfix, typed-call | `decomp/KSA/Program.cs`, `Part.cs` (`CreateTemplateSubPart`, `LinkSubPart`), `TransformDataReference.cs`, `ColliderModule.cs`, `KeyframeAnimationModule.cs`, `ConstraintSim.cs` (`UpdateShape`) | wheels drawn still, or in the wrong place; hub colliders left behind, so a rover stands on them with its wheels in the air | medium |
| `Looks/SoftWheelLooks.cs`, `RoverPatches.cs` | private `PartTreeRenderData.RefreshDentCache(PartTree, bool, bool, bool)` postfix, installed apart; private fields `_batches`, `_dentCacheDentsEnabled`, `_dentCacheVersion` and nested `Batch` (`Model`, `Parts`, `Count`, `DentRanges`, `DentStorage`, `DentedSlots`) through `AccessTools`; `KSA.Deformation.Dent`, `FxDeformation.MaxDents`, `MeshReference.BoundsCenter/BoundsRadius`, `GameSettings.Current.Graphics.VesselDeformation`; stored radius is 1/r^2 as `FxDeformation.GatherForSubPart` writes it | harmony-postfix, reflection, typed-call | `decomp/KSA/PartTreeRenderData.cs` (`RefreshDentCache`, `RebuildDentCache`, the batch draw), `FxDeformation.cs`, `Content/Core/Shaders/Mesh/DentField.glsl` | on by default (feature D8); patch-install fails quietly (reported by `rover.softWheels`) | low |
| `Ui/RoverHud.cs`, `RoverPatches.cs` | private `Program.OnDrawUiViewports(double)` postfix (only while `DrawUI`); Brutal ImGui window, draw list, `InvisibleButton`, mouse state; `KSA.Constants.DocumentsFolderPath` for `pre-game/settings.json` | harmony-postfix, typed-call | `decomp/KSA/Program.cs` (`OnFrame`) | no HUD | low |
| `src/Mod.cs` | StarMap `IModMenuService.AddModMenuItem` ("Pre-game: reset rover HUD position", "Pre-game: stop all rovers") | lifecycle | StarMap.API.Services | no menu entry | low |
| `DebugViews.cs` (harness only) | `Program.ShowPhysicsDebug`, private static `Vehicle._showTerrain` by reflection, `BubbleTerrainBlocks.DebugDraw`, `ClutterEcotypePhysicalData.DebugDrawColliders`, `Vehicle.HasPhysicsBubble` | typed-call, reflection | `decomp/KSA/Vehicle.cs` (~5190), `BubbleTerrainBlocks.cs`, `ClutterEcotypePhysicalData.cs` | silent: no debug drawing | low |

## Parts (XML)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/PreGameRovers.xml` | `MeshAtlas` (render and host-only collision glb, `_VM` and `_ColMesh_` naming), `Texture`, `PbrMaterial` (`Emissive` on the cores: the game reads only the map's red channel as a mask and colours it by the part's battery or power status, `PartTreeRenderData.ComputeOwnerDynamicState`, `Shaders/Mesh/MeshIndirect.frag`), `SubPart` with one `PartModel`, `MeshView`, `Collider` / `ConvexHull`, `Connector` (`Flags` `ToSurface`), `ThumbnailRotation` (icon angles in parts.md assume `ThumbnailCreator.MoveRootPart`'s order: ThumbnailRotation, then `BaseRotation`, then `ViewRotation`), `CustomMass` / `MassSpecificInertia` (several per part), `EditorTagDef` (`RootPartWhitelist`, `FaceSnapBlacklist`) | xml-schema, content-id | `decomp/KSA/PartTemplate.cs`, `SubPartTemplate.cs`, `Part.cs` (connector flags), `PartTreeRenderData.cs`, `KSA.Rendering/ThumbnailCreator.cs`, `MeshAtlasFileReference.cs`, `Content/Core/*Assets.xml` | content errors at load, part missing | high |
| `rovers/game/Build/RoverPartXml.cs`, `src/Mod.cs` (`BeforeMain`) | `XmlHelper.BuildAttributeOverrides()` postfix adds our seven `PreGame*` element types (subclasses of `ModuleBase.TemplateDataBase`) to `PartTemplate.Components`; must be patched before the game builds `XmlHelper.AttributeOverrides` (StarMap `BeforeMain`); `PartTemplate.OnDataLoad(Mod)` postfix collects every part carrying one, with `InertMasses[].Mass` summed as its mass and `Mod.Id` | harmony-postfix, xml-schema | `decomp/KSA/XmlHelper.cs`, `PartTemplate.cs` (`Components`, `OnDataLoad`, `ThrowOnDuplicateModuleIdentities`), `ModuleBase.cs` (`TemplateDataBase.DefaultKey`), `ContentDeserializer.cs` | loud: content errors `<PreGameWheel> is not bound` and no rover parts (`rover.state` partTypes 0, the system Unavailable); quiet if `OnDataLoad` stops being called for parts: no rover parts | high |
| `rovers/game/Control/MotorSettings.cs`, `Build/RoverPartXml.cs` | internal `Part.GetReferenceWithChildren(ref uint, PartInstance, bool, EditorSnapshot.PreviousTransforms)` postfix (adds `PreGameMotorSettings` to `PartInstance.Components`), internal `PartTree.ApplyModuleSaveData(Part, List<SaveDataBase>)` prefix (takes it out, ref argument), private `PartCloner.ApplySaveData(PartTree)` postfix with private statics `_sources`, `_clones`; `PartInstance.Components` XML override (saves read through `XmlHelper.AttributeOverrides` in `GameSaves.UniverseSerializer`, `VehicleSaves.VehicleSerializer`) | harmony-postfix, harmony-prefix, reflection, xml-schema | `decomp/KSA/Part.cs` (`GetReferenceWithChildren`), `PartTree.cs` (`ApplyModuleSaveData`), `PartCloner.cs`, `GameSaves.cs`, `VehicleSaves.cs`, `UniverseData.cs` | loud at startup if a method is gone (the part XML hooks unpatch, rovers Unavailable); quiet: settings lost on save, load or copy (`motor-settings` scenario) | medium |
| `rovers/game/Ui/RoverWindow.cs`, `Saving/RoverSaves.cs`, `RoverPatches.cs` | `Program.OnDrawUiViewports` postfix (window); `UncompressedSave.Write()` postfix and private `ApplyLoaded()` prefix (pre-game.json beside the save); `VehicleEditor.DeletePart`, `LoadVehicle`, `EditingSpace.Parts`, `Program.EditorFlag`, `UncompressedVehicleSave.FromDirectory(..).Load(Program.MainViewport)` (ready-made rovers); `GameSettings.Current.Simulation.GroundClutterCollisions`, `GameSettings.Current.Save()` | harmony-postfix, harmony-prefix, typed-call | `decomp/KSA/UncompressedSave.cs`, `VehicleEditor.cs`, `UncompressedVehicleSave.cs`, `GameSettings.cs` | quiet: settings not kept over a load (`save` scenario), ready-made rovers join as loose groups (`window`) | medium |
| `rovers/game/Ui/RoverWindow.cs` (ready-made, forward arrow) | private static `ModLibrary.AllParts` (`SerializedCollection<PartTemplate>`, `.Find(KeyHash)`) by reflection: a ready-made rover is offered only when all its parts exist (Wing Walker seats); editor arrow from `VehicleEditor.EditingSpace.GetMatrixAsmb2Ego(Camera)` and `Camera.EgoToScreen(double3)` | reflection, typed-call | `decomp/KSA/ModLibrary.cs`, `Camera.cs`, `EditingSpace.cs` | quiet: every ready-made rover offered (a missing seat part then fails to load), no arrow | low |
| `assets/PreGameRovers.xml` (cores, batteries, motors) | `Control`, `Avionics` (`ToleranceGy`, `UpsetDoseMSv`), `RadiationShield` (`HullGPerCm2`), `Antenna` (`RangePower Km`, `RelayConsumed W`), `Battery` (`MaximumCapacity J`), `PowerConsumer` (`Consumed W`, `PowerSwitch`, `HasStatusLight`) as the stock probe cores have them | xml-schema | `Content/Core/CoreCommandAGameData.xml` (probe cores), `decomp/KSA/PowerConsumer.cs`, `Antenna.cs`, `CommsRules.xml` (`LossLeaves`) | content errors; a core that gives no control without a link; editor power figures off | medium |
| `assets/PreGameRovers.xml` (connectors), parts.md "Rules" | the editor's seating rules: a part with any `ToSurface` connector cannot be the root (`IsAllowedAsRootPart`); a `ToSurface` connector never joins a node and a node never sits on a face (`ResolveStack`, `CanConnectIgnoringAligned`); surface targets are parts tagged `Structural`, `Panels`, `Fuel Tanks`, `Capsules`, `Booster` or `FaceSnapTarget`; `FaceSnapMode="PhysicsCollider"` seats on hull faces | behaviour | `decomp/KSA/VehicleEditor.cs`, `PartTemplate.cs`, `EditorTagDefinition.cs`, `Content/Core/CoreEditorTagsGameData.xml` | parts load but attach elsewhere or not at all; chassis no longer a root | high |
| `assets/PreGameRovers.xml` (chassis) | Core's `FaceSnapTarget` editor tag | content-id | `Content/Core/CoreEditorTagsGameData.xml` (`FaceSnapTarget`) | nothing sits on a chassis face | medium |
| `tests/game/make-part-vehicles.py`, `tests/game/vehicles/pg-on-*`, `pg-show-*`, `tests/game/vehicles-wing-walker/pg-seats-*` | `CoreFuelTankA_Prefab_LF1W1HA`, `CoreStructuralA_Prefab_PanelAA`, `CoreStructuralA_Prefab_StrutCubeHalfW1HalfHA` (ids, sub-parts, connector order and places); Wing Walker's `Unscience_WingWalker_Seated` (read from `mods/wing-walker/assets/WingWalker.xml`), seated on its `SurfaceMount` connector, its origin 0.3821768 m above the floor point and turned `ry(-pi/2)` (its -Z up, +X ahead); a design naming a missing part is refused whole (`UncompressedVehicleSave.cs`, `PartInstance.FindMissingParts`); the saved-vehicle format (`RootPartRef`, `PartRef`, `SubPartRef`, `PartConnectorRef Index`); tests only | content-id, save-format | `Content/Core/CoreFuelTankAAssets.xml`, `CoreStructuralAAssets.xml`, `decomp/KSA/VehicleSaveData.cs`, `UncompressedVehicleSave.cs`, `PartInstance.cs` | the `parts` scenario loses parts | low |
| `art/surfaces.py` (`for_game`, `GAME_*`), every baked texture in `assets/Textures/` | how the mesh shader lights a part: GGX sun with diffuse `(1 - F)(1 - metal)`, a planet light only near a world with air (`Program.UpdatePlanetShaderData`), sky ambient only inside the air, stars 0.004, no reflections in space; the textures give bare metal 0.45 metal and whites at most 0.75 for it (docs/rovers/art.md, "Metal in the game's light") | shader-behaviour | `Content/Core/Shaders/Mesh/MeshIndirect.frag`, `Common/Lighting.glsl` (`getPBRLightingDirect`, `getPBRLightingAmbient`), `decomp/KSA/Program.cs` (`UpdatePlanetShaderData`) | silent: metal turns black or paint blows out to white (`parts-close` and `parts-ground` pictures) | medium |

## Game windows and menus, profiler, lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | StarMap `[StarMapMod]`, `[StarMapAllModsLoaded]`, `[StarMapUnload]` | lifecycle | StarMap.API | silent-inert (nothing starts) | low |

# Watch signals

Changelog words: time warp, simulation speed, step, sim step, solver, physics rate, frame pacing, on rails; and for the
rovers' exit: wheel, rover, suspension, ground vehicle, motor; for the parts: part editor, snapping, surface attach,
root part, connector, editor category, thumbnail, part XML. Files: `Universe.cs`, `Program.cs`, `VehicleEditor.cs`,
`PartTemplate.cs`.

# In-game acceptance

* `smoke`: every system `Running`; the chosen 100x runs at about 100x with no hold, about 5x with a 5x hold while the
  chosen speed stays 100x, and back at about 100x after letting go.
* `parts`: each of the seven test craft keeps all its parts and weighs what parts.md says (55 steps).
* `probe`: the rover's ground grid within 0.15 m (0.5 m spacing; measured 0.7 mm) of the terrain function on Earth, the
  Moon and Mars, the pad counted once beside another craft, a Moon boulder in the obstacle list piece by piece at the
  game's place and size (needs `simulation.groundClutterCollisions`, set in `mods/pre-game/ksa-agent.json`), and no rover
  step from the physics hook with eleven rovers in orbit. Its four pictures: markers on the visible ground.
* `drive`: keys, HUD, parking, the clock (10x with keys, 50x cruising, free when parked or idle, measured at 100x chosen), power draw, posing.
* `stand`, `roll`, `boulder`: rovers stand still with even loads, roll 50 m, climb a boulder, lose a wheel while rolling;
  no step left to the game (`fallbacks` 0) and the solver's step within 120 microseconds for the Surveyor stand-in.
* Shot list `parts`: look at the 14 pictures; every part on its mount.
* Editor (by hand, `mods/pre-game/docs/game-tests.md`, "In the editor"): all 25 icons in Rovers; parts of every family
  attach to a stock tank, panel and strut and to our chassis.

# Upgrade history

* **2026.12.7.6067**: written for this build; `smoke` run in game. Rover parts added and checked in the game (`parts`
  scenario and shot list, editor by hand).
