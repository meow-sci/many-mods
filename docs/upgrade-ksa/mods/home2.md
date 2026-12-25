---
type: Touchpoint Map
title: home2 game touchpoints
description: HOME2 is one big part in XML plus Harmony patches in the physics bubble that park bodies on a turning drum, teach kittens and the camera its floor and turn the camera with it; the riskiest seams are private solver methods whose order in the sub-step matters.
tags: [ksa, upgrade, home2, vehicles, physics, kittens, camera, docking, parts, lights, rendering, shaders, ui, lifecycle]
resource: ../../../mods/home2/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

# Summary

HOME2 (`MeowSci.Home2`) adds a drum 448 m across that spins in orbit. It extends the game's ladder parking to anything at rest in the
drum, so that time warp is not held back; how and why is in [physics](../../../mods/home2/docs/physics.md).

Failure modes: a patch target that is gone removes every patch and logs `home2: initialization: ...`; the drum then still spins and
carries things under the game's own physics. An exception inside a patch is counted (`home2.state`: `faults`, `lastFault`) and the
game's own code goes on.

Riskiest seam: the order of one physics sub-step in `PhysicsBubble`. If `UpdateLadderParkStates` stops coming after the rails
decisions and before the origin moves, or a patched method becomes small enough to be inlined, nothing throws: parked bodies drift, or warp is
held back again. The per-patch counters in `home2.state` show a patch that no longer runs.

# Fast path

```sh
# from the repository root
dotnet build mods/home2/Home2.slnx -c Release
dotnet run -c Release --no-build --project mods/home2/tests/Home2.Math.Tests/Home2.Math.Tests.csproj
python3 mods/home2/tools/gen_drum.py check

P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in PhysicsBubble ConstraintSim LadderPark CollisionAvoidancePair PairFreeFlight PhysicsStates VehicleUpdateState \
         KinematicStates KittenLocomotion KittenServoPrecomp LocomotionFacts PoseIntegratorCallbacks VehiclePropertiesEx \
         InputEvents OrbitController FlyController VehicleEditor VehicleEditingSpace Camera KittenEva EVADoor DockingPort VehicleStructuralLimits OrbitLinePass Vehicle LightModule \
         SuperMeshRenderSystem GpuProfiler NarrowPhaseCallbacks GrabRail; do
  cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
rg -n 'UpdateLadderParkStates|UpdateOriginFrame|ComputeBubbleUnconstrainedTime' $N/PhysicsBubble.cs   # order in the sub-step
rg -n 'ApplyLadderParkedMotion|PopulateAnalyticStatesFromKinematicStates' $N/PhysicsBubble.cs         # what AnalyticWrite copies

harness/ksa-agent --mod home2 launch --build
for s in corotate-g unpark-no-kick threat-unpark many-parked walk window; do harness/ksa-agent --mod home2 run $s; done
harness/ksa-agent --mod home2 run warp-matrix     # on a fresh launch
```

# Touchpoints

Paths in *Mod code* are relative to `mods/home2/`; *Look in* is under `ksa-game-assemblies/current/`.

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/ParkPatches.cs:AfterRailsDecisions` | `PhysicsBubble.UpdateLadderParkStates(double time)` (argument by name): once a sub-step, after the rails decisions, before `UpdateOriginFrame` | harmony-postfix | `decomp/KSA/PhysicsBubble.cs` (`FullPhysicsStepUntil`) | patch-install; silent-inert when inlined or moved | high |
| `src/Game/ParkPatches.cs:PairScan` | `PhysicsBubble.ComputeBubbleUnconstrainedTime(double contactDt, out bool anyPairNearContact)`: replaced in a bubble with a drum, so any new rule in it is missed there | harmony-prefix | `decomp/KSA/PhysicsBubble.cs`, `PairFreeFlight.cs` | patch-install; silent: warp held back, or steps too long | high |
| `src/Game/ParkPatches.cs:_accelBound` | `PhysicsBubble.ComputeAccelBound(VehicleUpdateState, out UniverseTime?)`, private static | reflection-string | `decomp/KSA/PhysicsBubble.cs` | patch-install | high |
| `src/Game/ParkPatches.cs:StatesOf` | `PhysicsBubble._vehicleStates` as `List<VehicleUpdateState>` | reflection-string | `decomp/KSA/PhysicsBubble.cs` | patch-install (type initializer) | high |
| `src/Game/ParkPatches.cs:BeforeDetectCollisions`, `BeforeSimulate` | `ConstraintSim.DetectCollisions(double)`, `ConstraintSim.Simulate(double, ref readonly SimStep simStep)` (argument by name); `HandleToState`, `Simulation.Bodies`. ooo-rovers-core prefixes `Simulate` too | harmony-prefix | `decomp/KSA/ConstraintSim.cs` | patch-install; silent: parked bodies sag or collide | high |
| `src/Game/ParkPatches.cs:AfterConstrainedStep`, `BeforeUnconstrainedStep`, `AfterUnconstrainedStep` | `PhysicsBubble.FullPhysicsConstrainedStep` (postfix), `FullPhysicsUnconstrainedStep` (prefix and postfix; `ref SimStep subStep` by name) | harmony-prefix, harmony-postfix | `decomp/KSA/PhysicsBubble.cs` | patch-install; silent drift | high |
| `src/Game/ParkPatches.cs:AfterUnconstrainedStep` | `VehicleUpdateState.Disturbances[0..1].TorqueBody`: the torque on the drum at both ends of the step just taken; body axes are the vehicle's assembly axes | typed | `decomp/KSA/Disturbances.cs`, `PhysicsStates.cs` (`IntegrateVelocityVerlet`, `IntegrateRk8`) | compile; silent: thrusters turn the drum wrongly | medium |
| `src/Game/HeavyInertia.cs:AfterRecompute` | `VehicleProperties.RecomputeMassProperties` (postfix on a struct, `ref VehicleProperties __instance`); `TotalMassPropsInvAsmb.Props.Inertia`. Not needed any more if `Symmetric3x3.Invert` or the mass types become doubles | harmony-postfix | `decomp/KSA/VehicleProperties.cs`, `MassProperties.cs`, `decomp/BepuUtilities/Symmetric3x3.cs` | patch-install; silent when inlined: `inertiaMended` stays 0 | medium |
| `src/Game/BalanceControl.cs:Write`, `Attached` | `Part.SetInertMassPropertiesAsmb`, `PartTree.RefreshStaticMass` / `ComputeInertMassPropertiesAsmb`, `VehicleProperties.InertMassPropsAsmb` and `RecomputeMassProperties(SubstanceStores, Moles.States)`, `FlightComputer.ReadUpdatedVehicleConfiguration`: what `Vehicle.UpdateAfterPartTreeModification` does for the mass. `Modules.Get<InertMass>()` with `Parent` and `MassPropertiesAsmb`, `ISubstanceStore.ComputeMassPropertiesVehicleAsmb` | typed-call | `decomp/KSA/Vehicle.cs`, `PartTree.cs`, `Part.cs`, `InertMass.cs`, `ISubstanceStore.cs` | compile; silent: `balance` finds the centre of mass off the axis | high |
| `src/Game/BalanceControl.cs:Show` | `Part.SubParts`, a sub-part's `Id` being the `Key` of its placement, and the setter of `PositionParentAsmb` moving what is drawn | typed-call | `decomp/KSA/Part.cs` | compile; silent: weights and lamps stay where they rest | medium |
| `src/Game/ParkPatches.cs:Suppress`, `Release` | `CollisionAvoidancePair.Link`, `SuppressAllContacts`, `Exonerated`, `OverlapThisStep`, `VehicleUpdateState.LadderSuppressionPair`, as `RefreshLadderContactSuppression` and `EndCollisionAvoidancePass` use them | typed-call | `decomp/KSA/CollisionAvoidancePair.cs`, `PhysicsBubble.cs` | compile; silent: bodies sink into the floor when let go | high |
| `src/Game/ParkPatches.cs:Block` | The game's own wake tests: `FlightComputerOutput.AnyActuatorCommanded`, `AnyActuatorActive`, `KeyframeAnimationModule.AnyAnimating`, `ManualControlInputs`, `LadderWorkerInputs.PendingAttach`, `LocomotionState.Mode` | typed-call | `decomp/KSA/PhysicsBubble.cs` (`KittenWantsWake`) | compile; a new wake reason is missed | medium |
| `src/Game/AnalyticWrite.cs` | `LadderPark.FreezeOffset` / `ApplyOffset`; a copy of `ApplyLadderParkedMotion` and of `PopulateAnalyticStatesFromKinematicStates` without its time guard; `SetCurrentOrbit`, `CurrentFlightPlan.ExpiryGameTime`, `CurrentPatch.EndTime`, `UpdateData.NewBody2Cce` / `NewBodyRates` | typed-call | `decomp/KSA/LadderPark.cs`, `PhysicsBubble.cs`, `VehicleUpdateState.cs` | compile; silent: bodies fly off on their own orbit under warp | high |
| `src/Game/BallStrength.cs`; `src/Math/LandingRisk.cs` holds landing speeds measured under the same limits (50 g, a kitten 125 g) | `PhysicsBubble.DetectStructuralFailure(VehicleUpdateState vehicleState, SimStep)` (argument by name), `PeakGLoad`, set to at most 20 g for a ball | harmony-prefix | `decomp/KSA/PhysicsBubble.cs`, `VehicleStructuralLimits.cs` | patch-install; balls break on landing, the window warns too early or too late (`pop-up-limits`) | medium |
| `src/Game/BallRolling.cs`, `KittenPatches.cs:BeforeSimulate` | Bepu bodies of the simulation: `Pose`, `Velocity`, `LocalInertia`, `Constraints.Count`, `Solver.SubstepCount` | typed-call | `decomp/BepuPhysics*`, `KSA/ConstraintSim.cs` | compile | medium |
| `src/Game/CabinBodies.cs:MakeShape`, `Place` | A kinematic body for each elevator in the game's own Bepu simulation: `ConstraintSim.UnlockShapes()` (`ShapesUnlock.Shapes`, `BufferPool`), one `Compound` of `Box`es for all, `BodyDescription.CreateKinematic`, `Simulation.Bodies.Add` / `Remove` / `BodyExists`. The game passes over bodies that are not in its `HandleToState`, as over its ground clutter, and empties a simulation that goes back to its pool | typed-call | `decomp/KSA/ConstraintSim.cs`, `ShapesUnlock.cs`, `decomp/BepuPhysics*` | compile; silent: cabins without walls or floor (`elevator`), or an exception in the game for a body it does not know | high |
| `src/Game/CabinBodies.cs:Apply` | `BepuPhysics.CollisionDetection.NarrowPhase<KSA.NarrowPhaseCallbacks>.HandleOverlap(int, CollidableReference a, CollidableReference b)` (arguments by name; the callbacks type by name): the pairs of a cabin that must not touch are left out. `NarrowPhaseCallbacks.AllowContactGeneration` itself is inlined. It takes every kinematic body for a cabin | harmony-prefix, reflection-string | `decomp/BepuPhysics*`, `decomp/KSA/NarrowPhaseCallbacks.cs` | patch-install; silent: cabins push the drum about, or the game gets kinematic bodies of its own | high |
| `src/Game/SimPoint.cs:AfterLoad` | `Universe.DeserializeSave`: finds a loaded game's drums and gives them their rate back before the first step | harmony-postfix | `decomp/KSA/Universe.cs` | patch-install; silent: spin a little off after loading, kittens lean | medium |
| `src/Game/SimPoint.cs` | `InputEvents.ApplyInputEvents()`: no solver runs then; the only place vehicles are made or changed | harmony-postfix | `decomp/KSA/InputEvents.cs`, `Program.cs` (`PrepareFrame`) | patch-install; races if it moves in the frame | high |
| `src/Game/WakePatch.cs` | `Vehicle.TakeOffRails()`, which other mods call to wake a craft | harmony-postfix | `decomp/KSA/Vehicle.cs` | patch-install; silent if inlined: a parked rover does not wake (`rover-park-warp`) | medium |
| `src/Game/InsideSpawner.cs:WorkerOf` | `Vehicle._threadWorkerUpdateState` | reflection-string | `decomp/KSA/Vehicle.cs` | patch-install (type initializer) | high |
| `src/Game/DrumSpawner.cs`, `InsideSpawner.cs`, `Designs.cs` | `Vehicle.CreateVehicle`, `AddToBubble`, `UpdateFromAnalytic`, `SetFlightPlan`, `Orbit.Create`, `OrbitData` (its third number is a radius), `VehicleSaves.VehicleSerializer`, `PartTree.Deserialize`, `ApplyTankAssignments`, `DefaultVehicleSaves.FindSave` | typed-call | `decomp/KSA/Vehicle.cs`, `OrbitData.cs`, `UncompressedVehicleSave.cs` | compile; body in the wrong place | medium |
| `src/Game/SledControl.cs:Lock`, `Release` | `Vehicle.MergeFrom(Part.Connector, Vehicle, Part.Connector, out PoseChange)`, which averages both speeds by mass, and `Vehicle.Split(Part.Connector, double, out PoseChange, string?)`; `Part.GetConnectorInstance`, `Connector.Connection`; how `Part.Connector.ConnectAndMerge` turns the joined craft (`Snap` copies it) | typed-call | `decomp/KSA/Vehicle.cs`, `Part.cs` | compile; silent: sled jumps when it joins (`lockErrorM` in `home2.state`), spin changes | high |
| `src/Game/SledControl.cs:RememberRoot` | `DockingPort.PreDock` (`PreDockRecord`), which `Vehicle.Split` reads to give an undocked craft its old root | typed | `decomp/KSA/DockingPort.cs`, `Vehicle.cs` (`Split`) | compile; silent: a ship leaves with its docking port as root | medium |
| `src/Math/DrumDims.cs:MaxRpm` (`maxRpm` in `assets/home2-dims.json`) | `NarrowPhaseCallbacks.ConfigureContactManifold`: `MaximumRecoveryVelocity` 1.5 m/s and `SpringSettings(30, 1)` at 1/60 s steps decide how fast the drum may turn before things sink into its floor | constant | `decomp/KSA/NarrowPhaseCallbacks.cs` | silent: things sink (`spin-fast`), or more spin would do | medium |
| `src/Game/Docking.cs:DockAtHub` | `DockingPort.Dock(Vehicle, Vehicle, DockingPort, out PoseChange)`, called as the game does when two ports latch: it notes `PreDock` and joins by `Vehicle.MergeFrom` | typed-call | `decomp/KSA/DockingPort.cs`, `DockingEvent.cs` (`Apply`) | compile; the ship that starts docked is not, or does not undock (`dock-test-ship`) | medium |
| `src/Game/SpinControl.cs` | `Vehicle.Teleport(orbit, body2Cce, bodyRates)`, `KinematicStates.AngularVelocityPhys`; restores rates that `KinematicStateData` rounds to 0.0001 rad/s | typed-call | `decomp/KSA/Vehicle.cs`, `KinematicStateData.cs` | compile; spin a little off after loading | medium |
| `src/Game/AttitudeControl.cs:AfterControlSystems` | `FlightComputer.UpdateActiveControlSystems` (private): in Auto `ActiveControlSystem` of a drum's computer becomes None on every axis. The solver has a copy of the computer; it is known by its `BurnPlan`, which the copy shares | harmony-postfix | `decomp/KSA/FlightComputer.cs` (`Update`, the copy constructor), `PerAxisAttitudeControlSystem.cs` | patch-install; silent when inlined or when the copy gets a plan of its own: `drumAxes` stays 0, a docked ship fires against the spin (`docked-thrusters`) | medium |
| `src/Game/AttitudeControl.cs:BeforeHoldWithoutSignal`, `AfterHoldWithoutSignal` | `Vehicle.HoldWithoutSignal()` (private), which drops the target of a craft without signal every frame; the drum's `AttitudeMode` is Manual while it runs | harmony-prefix, harmony-finalizer | `decomp/KSA/Vehicle.cs` (`UpdateSignalControl`) | patch-install; silent when inlined: `drumHeld` stays 0, the axis is let go after a frame (`attitude`) | medium |
| `src/Game/AttitudeControl.cs:SetNow`, `Tick`, `Aim` | `FlightComputer.AttitudeMode`, `AttitudeFrame`, `AttitudeTrackTarget`, `CustomAttitudeTarget`, `TrackTarget`; `FlightComputerNavigation.CreateFromAnalyticStates`, `FlightComputerAttitudeTrackTargetEx.GetTarget`, `VehicleReferenceFrameEx.GetFrame2Cci` / `GetEclBody2Cci` / `EulerAnglesToQuaternion` / `QuaternionToEulerAngles`; `Vehicle.SetNavBallFrame`; writes `KinematicStates.Body2Phys` / `AngularVelocityPhys` and `UpdateData.NewBody2Cce` / `NewBodyRates` | typed-call | `decomp/KSA/FlightComputer.cs`, `FlightComputerAttitudeTrackTargetEx.cs`, `VehicleReferenceFrameEx.cs` | compile; silent: the axis goes the wrong way | medium |
| `src/Game/ParkPatches.cs:MakeUnit` | `KinematicStates.UpdateFromBepu` leaves `Body2Phys` rounded to floats, and `PhysicsStates.SetBodyRates` / `GetBodyRates` expect length 1. Not needed any more if the game normalizes it | typed | `decomp/KSA/KinematicStates.cs`, `PhysicsStates.cs` | silent: a wobble of centimetres builds up (`wobble`) | medium |
| `src/Math/WobbleDamper.cs:StillAngle`, `IsLopsided` | The 1e-6 in `PhysicsBubble.SolveEulerPoinsotAsymmetric` (`ConstantRotation`) and `SYMMETRIC_INERTIA_TOLERANCE` in `VehiclePropertiesEx` | constant | `decomp/KSA/PhysicsBubble.cs`, `VehiclePropertiesEx.cs` | silent: with a load on one side the wobble stays (`wobble`) | medium |
| `src/Ui/Status.cs`, `src/Game/WarpMeter.cs` | `PhysicsBubble.FrameStepDetail` (`PhysicsBubbleStepDetail`, `PhysicsStepLimit`), `Universe.GetSimulationSpeed` / `GetElapsedSeconds`; the second it waits after a change is how long the game takes to raise its pace (`GetJobSimStep`, `_achievedSpeedFraction`) | typed-call | `decomp/KSA/PhysicsBubbleStepDetail.cs`, `Universe.cs` | compile; wrong "Held back by" | low |
| `src/Ui/WindowActions.cs:Remove` | `InputEvents.VehicleDestroyBuffer`, `VehicleDestroyData` | typed-call | `decomp/KSA/InputEvents.cs` | compile | low |

## IVA seats and kittens

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/KittenPatches.cs:AfterFacts` | `PhysicsBubble.BuildKittenLocomotionFacts(VehicleUpdateState vehicleState, ConstraintSim? constraintSim, ...)`: `TerrainContact`, `UpDirPhys`, `GroundNormalPhys`, speeds, alignments, gravity of `LocomotionFacts` | harmony-postfix | `decomp/KSA/PhysicsBubble.cs`, `KittenLocomotion.cs` | patch-install; silent: kittens tumble or do not walk | high |
| `src/Game/KittenPatches.cs:BeforeAdvance`, `AfterAdvance` | `PhysicsBubble.AdvanceKittenLocomotion(..., double deltaTime)`; `LocomotionState.UprightDirPhys` / `FacingDirPhys`, `KittenServoImpulseBudget` | harmony-prefix, harmony-postfix | `decomp/KSA/PhysicsBubble.cs` | patch-install; silent: weak legs | high |
| `src/Game/KittenPatches.cs:BeforeSimulate` | Fields of `KittenServoPrecomp`, limits from `KittenLocomotionTuning` (`TractionFrictionCoeff`, `AngularImpulseBudget`) | typed-call | `decomp/KSA/KittenServoPrecomp.cs`, `PoseIntegratorCallbacks.cs`, `KittenLocomotionTuning.cs` | compile; walks slowly or leans | medium |
| `src/Game/KittenPatches.cs:TrySee` (boots) | The same facts and servo for a kitten on the outside of the drum's ends, with a pull of its own on `Simulation.Bodies[..].Velocity`; `LocomotionMode.Mmu` lets go | typed-call | `decomp/KSA/KittenLocomotion.cs`, `LocomotionMode.cs` | compile; silent: kittens float off the deck (`deck`) | medium |
| `Ladder`, `HubLadder` in `assets/Home2.xml` | A sub-part with `Grabs` is a `GrabRail` whose rungs the game looks up anew every frame | xml-schema | `decomp/KSA/GrabRail.cs`, `KittenEva.cs` | silent: no holding on, or riders on a ladder stay behind | medium |
| `src/Game/ElevatorControl.cs:Carry` | `LocomotionState.LadderParked`, `LadderHostPartInstanceId`, `VehicleUpdateState.LadderParkOffsetHostBody`: where a kitten at rest on a ladder is frozen to its host | typed-call | `decomp/KSA/PhysicsBubble.cs` (`UpdateLadderParkStates`), `LadderPark.cs` | compile; silent: riders hang still while the cabin leaves | high |
| `src/Game/InsideSpawner.cs:CreateKitten` | A copy of `EVADoor.CreateKittenEva`: part `KittenBackPackPart`, private `PartTree.RecreateResourceManagers`, `Universe.KittenRoster`, `KittenRosterEntryData.StartMission` | reflection-string, content-id | `decomp/KSA/EVADoor.cs`, `PartTree.cs`, `KittenRoster.cs` | error in the window; a kitten with no air | medium |

## Cameras

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/CameraPatch.cs` | `OrbitController.GetFrame2Ecl(IFollowable focused, CameraReferenceFrame referenceFrame)`: for `Surface`, and for `Chase` of a kitten, by the drum's floor and on its ends; `Vehicle.OrbitView.Azimuth` is read, about the frame's up | harmony-postfix | `decomp/KSA/OrbitController.cs` | patch-install; the view turns under a walking kitten | medium |
| `src/Game/CameraPatch.cs:AfterSurfaceClamp` | `Camera.TryGetSurfaceClampPositionEcl(double minimumAltitude, out double3 clampedPositionEcl)` (arguments by name), asked by `Camera.ClampCamera` in `Camera.OnFrame` after the controller: the drum's floor and lips as ground, nothing else. At 97 bytes of IL it is small enough to be inlined; it was not, `cameraGround` still counted every frame after some 1,500 | harmony-postfix | `decomp/KSA/Camera.cs`, `GameViewport.cs` (`OnFrame`) | patch-install; silent when inlined: `cameraGround` stops and the camera goes through the floor (`camera-floor`) | medium |
| `src/Game/CameraPatch.cs:IsOrbiting` | `ViewportRegistry.GameViews`, `IGameViewport.BaseCamera`, `Mode`; `Camera.PositionCce`, `Following` | typed-call | `decomp/KSA/ViewportRegistry.cs`, `IGameViewport.cs` | compile; a new camera mode is not held | low |
| `src/Ui/WindowActions.cs:Follow` | `Vehicle.OrbitView` (`ReferenceFrame`, `Azimuth`, `Elevation`, `DistancePower`), `SetCameraMode`, `BaseCamera.SetFollow` | typed-call | `decomp/KSA/OrbitView.cs`, `Camera.cs` | compile; odd view | low |
| `src/Game/PathLines.cs` | `CelestialSystem.OnPreRender(IViewport inViewport)`, `OrbitLinePass.AddLineVertices` / `AddLineEnd`, `Vehicle.GetMatrixAsmb2Ego` (through `DrumIndex.cs:DrumInfo.ToEgo`, which the searchlights use too) | harmony-postfix | `decomp/KSA/CelestialSystem.cs`, `OrbitLinePass.cs` | patch-install; no paths drawn | medium |

## Part content and inheritance

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/Home2.xml`, `assets/Home2Balls.xml` | `EditorTagDef`, `MeshAtlas`, `Texture`, `PbrMaterial` with emissive, `PartModel` with `RayTracing`, `MeshView`, `Collider` (`Box`, `Cylinder`, `Sphere`, `ConvexHull`), `CustomMass` / `MassSpecificInertia`, `SolidSphereMass`, `Light`, `Connector`, `Control`, `CrashTolerance`; own ids `Home2_*` | xml-schema, content-id | `decomp/KSA/PartTemplate.cs`, `*ColliderTemplate.cs`, `Content/Core/*GameData.xml` | content errors at load, part missing | high |
| `assets/Home2.xml` (inertia) | Equal transverse moments within the game's 1e-6 make the drum `Axisymmetric` | typed-call | `decomp/KSA/VehiclePropertiesEx.cs` | silent: slow and inexact spin on rails | medium |
| `tests/game/vehicles/home2-sled-*/vehicle.xml` (shipped), `src/Game/Docking.cs` | `CoreCouplingA_Prefab_DockingPort1WAndrogynousA` and its connector order; `DockingPort.Docked`, `InputEvents.VehicleDockingInputBuffer`, `FlightComputer.AttitudeMode` / `RCSMode`. Since 6121 the game drops what its own buttons add to that buffer for a craft with no able crew and no signal (`CommandDelay`); ours (`home2.undock`, for tests only) adds outside such a scope and is let through | content-id, typed-call | `Content/Core/CoreCouplingAAssets.xml`, `decomp/KSA/DockingPort.cs` | drum does not load, or ports face the wrong way | medium |
| `assets/home2-spawn.json`, `tests/game/vehicles/home2-visitor/` | `CoreCommandC_Prefab_ProbeCoreLargeA`, `CoreCommandA_Prefab_MediumCapsuleVariantA`, the stock design `Gemini7`, `ooo-rovers/Vehicles/Scout/vehicle.xml`, and the visitor's stock parts | content-id | `Content/Core/`, `defaultvehicles/` | that entry gives an error | low |

## Lights

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/Spotlights.cs:Apply` | `Program.UpdateRenderingResources(int)`: a prefix, where vehicles hand in their own lights for the frame. Lights handed in elsewhere are dropped | harmony-prefix | `decomp/KSA/Program.cs` | patch-install; silent: no light when the light lists are cleared after it | medium |
| `src/Game/Spotlights.cs:Submit` | `Program.LightSystem.CreateLightInstance(Light, IViewport)`, `Light.CreateSpotLight` (half angles in radians, place relative to the camera), `ELightFlags` | typed-call | `decomp/KSA/LightModule.cs`, `decomp/KSA.Rendering.Lighting/ClusteredLightSystem.cs` | compile; silent: wrong cone or place | medium |
| `src/Game/Spotlights.cs:Submit` | The intensity undoes the game's fall-off: `intensity / d^2 * (1 - (d / range)^4)` | shader-math | `Content/Core/Shaders/Lighting/LightPrePass.comp` | silent: targets too bright or dark, or not alike | low |
| `src/Game/Daylight.cs:Submit`, `Fittings.cs:Submit` | The same `Program.LightSystem.CreateLightInstance`, with `Light.CreateSpotLight` and `Light.CreatePointLight`: ten to twenty lights for the day, eight for the pillars, one for each lit road light, near safety light and red lamp | typed-call | `decomp/KSA/LightModule.cs`, `decomp/KSA.Rendering.Lighting/ClusteredLightSystem.cs` | compile; silent: a dark drum when the game takes fewer lights | medium |
| `src/Game/Fittings.cs:LightEnds` | `Light.NearPlane` set by hand, with `ELightFlags.CastsShadows`: the light's shadow map takes the part's own mesh from there on (`LightSystemShadowMap.RegisterSpotLight`), which is how the lamps' shades work; number of maps by the setting `ShadowSlots` | typed-call | `decomp/KSA.Rendering.Lighting/Light.cs`, `LightSystemShadowMap.cs` | compile; silent: light from the end lamps inside the drum | low |
| `src/Game/Fittings.cs:Frame` | Setters of `Part.PositionParentAsmb` and `Asmb2ParentAsmb` on sub-parts move what is drawn at once; colliders stay | typed-call | `decomp/KSA/Part.cs` | compile; silent: turntable, cabins, lamps stand still | medium |

## Rendering and shaders

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/SpotlightBeams.cs:AfterTranslucencyPass` | `SuperMeshRenderSystem.RenderTranslucencyPass(IViewport viewport, CommandBuffer commandBuffer, bool useCustomRenderPass)` (arguments by name): with a pass of its own the game has ended it when the postfix runs | harmony-postfix | `decomp/KSA/SuperMeshRenderSystem.cs`, `Program.cs` (`RenderViewport`) | patch-install; validation errors when a pass is still open; silent: no beams | high |
| `src/Game/SpotlightBeams.cs:Draw` | `IViewport.OffscreenTarget`: `ColorAttachment` (multisampled if any), `DepthImage` (resolved, reversed depth), `Extent`, `ColorFormat`, `Samples`; `BarrierBatch`, `ImageBarrierInfo.Presets`; the depth goes back to `DepthStencilAttachmentReadWrite` | render-pass | `decomp/KSA.Rendering/RenderTarget.cs`, `RenderImage.cs` | compile; wrong-draw: beams through walls, or none | high |
| `src/Game/SpotlightBeams.cs:Collect` | `Camera.MVP` (`viewProjection`, `projection.M22`), `IsSphereOutsideFrustum`, `Program.CompositeViewportSizeOverride`, `ViewportType`, `ViewportOptionFlags.RenderVehicles` | typed-call | `decomp/KSA/Camera.cs`, `Program.cs` | compile; beams misplaced | medium |
| `src/Game/SpotlightBeams.cs:SetOf`, `PipelinesFor`, `Build` | `KSA.Rendering.Utils` descriptor helpers, `RenderImage.Generation`, `Program.PointClampedSampler`, `RetiredResourceQueue.Retire`, `PipelineCaches.Shared`, `Presets` | typed-call | `decomp/KSA.Rendering/`, `decomp/RenderCore/` | compile; device lost when an image is replaced without a new generation | medium |
| `src/Game/SpotlightBeams.cs:BeforeProgramDispose` | `Program.Dispose()`: the device is still there, in `[StarMapUnload]` at the game's end it is not | harmony-prefix | `decomp/KSA/Program.cs` | patch-install; leak reports or a crash at exit | medium |
| `assets/Home2Shaders.xml`, `assets/Shaders/` | `Shader` assets by id through `ModLibrary.TryGet<ShaderReference>`, compiled at load, `#include` relative to the including file; own ids `Home2_Beam_*`, `Home2_Mote_*`; 128 bytes of push constants | shader-asset, content-id | `decomp/KSA/ShaderReference.cs`, `ModLibrary.cs` | `spotlights.error` in `home2.state`, no beams | medium |
| `src/Game/SpotlightBeams.cs:GpuCost` | `Profiler.Gpu` (`Begin`, `End`, `Frames`, `IsActive`), `Profiler.GetOrRegisterTag`, `ProfilerWindowBase.TicksToMs` | typed-call | `decomp/KSA/GpuProfiler.cs`, `Profiler.cs` | compile; test command only | low |

## Meshes that only the solver uses

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|

## Game windows and menus

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Ui/Home2Window*.cs` | `ConsoleStyle`, `ConsoleWidgets` through [shared ConsoleUi](shared.md); an ImGui table inside a child | imgui | `decomp/KSA/ConsoleStyle.cs`, `ConsoleWidgets.cs` | compile, wrong-draw | low |
| `src/Mod.cs` | `[StarMapAllModsLoaded]`, `[StarMapAfterGui]`, `[StarMapUnload]`, `IModMenuService.AddModMenuItem` | lifecycle | StarMap 0.5 | silent-inert | medium |

## The vehicle editor

All in `src/Game/EditorRoom.cs`, under the Harmony id `meow.sci.home2.editor`. A number that is gone takes all of these off and nothing else.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `EditorRoom.cs:Constants` | `VehicleEditor.UpdateRenderData(ref double4x4 matrixVehicleAsmb2Ego, IViewport viewport, ...)`: 150.0 three times (box), 130.0 and -130.0 three times each (lamps), 380f (range) and 10000f (strength) once each. ooo-launch-complex prefixes the same method and may skip it | harmony-transpiler, constants | `decomp/KSA/VehicleEditor.cs` | logged, the game's room | medium |
| `EditorRoom.cs:Constants` | `OrbitController.OnCursorPos` 100.0; private `EditorOnScroll` 100.0, ±50.0; `FlyController.ClampEditorCamera` 500.0 twice; `FlyController.GetCurrentSpeed` 15.0 | harmony-transpiler, reflection-string, constants | `decomp/KSA/OrbitController.cs`, `FlyController.cs` | logged, the game's room | medium |
| `EditorRoom.cs:AfterDraw` | `Program.LightSystem.CreateLightInstance(Light.CreateSpotLight(...), IViewport)`; a lamp is dropped below `ATT_EPSILON` 1e-7 before its strength counts | harmony-postfix, typed-call, shader | `decomp/KSA/Rendering/Lighting/`, `Content/Core/Shaders/Lighting/LightPrePass.comp` | compile; dark walls | low |
| `EditorRoom.cs:BeforeFrame`, `BeforeScroll`, `AfterScroll` | `VehicleEditor.OnFrame`, `EditingSpace.AllParts`, `Part.BoundingBoxVehicleAsmb` (inside out until measured), `EditingSpace.OrbitView.DistancePower`, `VehicleEditor.CameraOffset`, `Program.Editor` | harmony-prefix, harmony-postfix, typed-call | `decomp/KSA/VehicleEditor.cs`, `VehicleEditingSpace.cs`, `Part.cs` | compile; camera inside the spine | medium |

# Watch signals

* Changelog words: light, shadow slots, translucency, offscreen target, reversed depth, shader, ladder, EVA, locomotion, bubble, collision, warp, sub-step, on rails, docking, inertia, camera frame.
* `PhysicsBubble.cs`, `ConstraintSim.cs`, `LadderPark.cs`, `PairFreeFlight.cs`, `KittenLocomotion*.cs`, `KittenServoPrecomp.cs`,
  `OrbitController.cs`, `Camera.cs`, `BepuPhysics*`.
* If the game learns to put vehicles at rest on vehicles, most of `ParkPatches` can go: run `warp-matrix` and look at the rows
  measured with parking off (`c`) and with the game's own pair test (`bStock`).

# In-game acceptance

* `spotlight` passes, and the photo list of that name (`harness/ksa-agent --mod home2 shots spotlight`, on a fresh launch) shows soft beams that end at the floor and at the target, seen
  from beside, along and inside.
* `spin-on-rails`, `corotate-g`, `many-parked`, `unpark-no-kick`, `threat-unpark`, `unpark-triggers`, `walk`, `save-load`, `spawn-places`, `window` pass,
  `warp-matrix` on a fresh launch, and `home2.state` shows every patch counter above 0.
* So do `spin-change`, `dock-outside`, `dock-far`, `docks`, `docks-b`, `sled`, `sled-save`, `elevator`, `elevator-b`, `dock-test-ship`, `deck`, `lights`, `window-docks`, `spin-fast`, `docked-thrusters`, `fly-in`, `kitten-moves`, `balls`, `pop-up`, `pop-up-limits` and, with Out of
  Alignment Rovers, the `rover-*` ones: `python mods/home2/tests/game/run-all.py` runs [all of them](../../../mods/home2/docs/game-tests.md).

# Upgrade history

* **2026.12.16.6121** (from 6067): no change to the mod. `PhysicsBubble`, `LadderPark`, `KittenLocomotion*`, `OrbitController` and `BepuPhysics` are
  the same; `ConstraintSim` changed only in how it waits for a shape lock. The game now lets go of held keys on a craft with no able crew and
  no signal, so `docked-thrusters` turns Require Signal off. `pop-up-limits` asked for heights at which a probe core or a kitten breaks now and then, by
  game code that did not change, and asks for lower ones now. Verified: Release build, 43 math tests, `gen_drum.py check`; in game all 32 scenarios, those two after the
  change; warp in full where it was on 6067; no fault counted and no error in the logs.
* **2026.12.7.6067**: first version, written against this build.
