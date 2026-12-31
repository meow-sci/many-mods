---
type: Touchpoint Map
title: Magic Legs game touchpoints
description: Stock deployment, Bepu support, pressure limits, terrain contacts, console and acceptance checks.
tags: [ksa, upgrade, magic-legs, parts, content, physics]
resource: ../../../mods/magic-legs/
verified_build: 2026.12.16.6121
verified_how: [compile, in-game]
---

# Fast path

Build and run [the scripted checks](../../../mods/magic-legs/docs/game-tests.md). Compare these files in the old and new pins. Look for a new stock crash value and native suspension separately. The owner wants the 65 MPa default retained even if Core adds a value. Avoid double support if Core adds springs.

| Source | KSA target and location | Failure signal |
|---|---|---|
| `assets/MagicLegs.xml` | `Content/Core/CoreLandingAAssets.xml`, `CoreLandingAGameData.xml`, `ContentPrePass`, `ModifyVerbs`, `PartTemplate.CrashTolerance` in Pa, `PartStructuralLimits.ResolveCrashTolerance` | missing patch target or wrong pressure |
| `mod.toml`, `Mod.cs` | StarMap 0.5.4 AllModsLoaded, AfterGui, Unload, shared ModsMenu, Harmony, ModLibrary.Get<PartTemplate>, ConsoleStyle and shared ConsoleUi | missing menu, settings or DLL |
| `Gear.Animation` | postfix KeyframeAnimationModule.ApplyAnimationTransforms, Shared.Duration, LandingLegAnimation, CoreLandingA_Prefab_MediumLandingLegA and subpart keys CoreLandingA_Subpart_MediumFootA1 and CoreLandingA_Subpart_MediumPistonA1 | zero legs, wrong deployment |
| `VehicleMarks.BeginContacts/EndContacts` | ConstraintSim.Simulate prefix before Gear and postfix after worker completion, VehicleUpdateState.IsKitten, Part.FullPart for shoe and rigid hits, contacting part Template.Components named OutOfOptionsWheel | duplicate EVA or tire marks, missing mixed-craft pad and hull marks |
| `VehicleMarks.NativeContact` | PartContactLoad.Report postfix, ConstraintSim.IsTerrainStatic, HandleToState, BepuHandles.ColliderParts, body pose and velocity, CoreLandingA_Subpart_MediumFootA1 | wrong part, direction or surface |
| `Gear`, `VehicleMarks.Supported/CommitContacts` | loaded support plane, bubble coordinates and Universe.ApplyVehicleSolvers postfix, [shared layer](shared.md#surfacemarks) | duplicate footpads, shifted or missing prints, lost save |
| `Gear.Frame`, Leg.Draw | postfix Universe.ApplyVehicleSolvers, Part.PositionParentAsmb, Asmb2ParentAsmb, PositionVehicleAsmb, Scale and assembly matrices | stale visuals, wrong travel axis |
| `Gear.NearGround`, Leg.Probe | postfix ConstraintSim.DetectCollisions, IsAnyConstrained, HandleToState, IsGroundSurfaceFor, Bepu BroadPhase.GetOverlaps, Statics, ShapeBatch.RayTest, IShapeRayHitHandler, stock disc and ball dimensions | skipped contact, feet floating |
| `Gear.Before`, Rig.Step | prefix ConstraintSim.Simulate, SimStep.DeltaTime, VehicleUpdateState, Situation, Parts.Modules, Disturbances[0], BodyReference pose, velocities, rotated inverse inertia | incorrect torque, duplicate acceleration or no support |
| Leg.SetStop | BepuHandles.CollisionGeomBody and CenterOfMassAsmb, Vehicle.UpdateColliderCompound ordering, ColliderModule offsets and NeedsColliderUpdate, BigCompound.Children, Shapes.UpdateBounds, TreeLeafBoundsWriter and Tree.Refit | rigid foot bypasses shock or lost collisions |
| `Gear.After`, Rig.Report | postfix ConstraintSim.Simulate, BodyHasFreshTerrainContact, TerrainContactNormalSumPhys and Count, BepuHandles.ContactParts and ContactAccumulators, PartStructuralLimits.ReferenceContactSeconds, PartContactLoad.Apply, PartFailure.Detect and PhysicsBubble | no ground flag, premature or absent failure |
| Rig.Report settling | ConstraintSim.IsTerrainStatic, SimStep.PreviousTime and NextTime, Origin.BubFrame.IsCcf, AnyActuatorActive, FlightComputerOutput.AnyActuatorCommanded, KeyframeAnimationModule.AnyAnimating, Bepu BodyReference.Constraints, Awake and Velocity, GetNewStates, StopRelativeToSurface, MotionlessTime, WithTerrainContact and WithOnRails before ConstraintSim.ReadBackFromSim and UpdateVehicleFromSim | parked craft stays in full physics, sleeps while moving or fails to wake |
| `SuspensionHud.cs`, `HudHandles.cs`, `HudLayout.cs` | Program.OnDrawUiViewports, ControlledVehicle, IsControllable, TakeOffRails, PartTree.OwningVehicle, CenterOfMassAsmb, BoundingBoxVehicleAsmb, Orbit.StateVectors.PositionCci, GetBody2Cci, GetMatrixAsmb2Ego, EgoToScreen, Brutal.ImGuiApi and Constants.DocumentsFolderPath | stale controls, wrong tilt direction, lost layout or map mismatch |
| `SettingsUi.cs` | ConsoleWidgets.SliderFloat, RegionHeader, ConsoleStyle, ImString and shared ConsoleUi | formatting or input regression |
| Optional `MagicLegsProfile` build | Profiler.MainThread, Profiler.Gpu, GpuTag.DrawImGui, ProfilerFrame.AsSpan and ImDrawListPtr buffers | missing zones or invalid profile data |
| Agent commands and scenarios | Program.ControlledVehicle, Parts.Parts, Part.InstanceId, PartTree._parts[22..25], Part.CrashTolerancePascals and PartContactLoadDebug.ShowDebugWindow | test probe failure |

# In-game acceptance

Use `menu` and `hud` for pointer interaction, master limits and tilt, `smoke` for four 65 MPa legs, `suspension` for oblique load, console and changed sag, `soft-landing` for survivable drops and `hard-landing` for part loss. Use `timewarp` to verify sleep, idle suspension counters, retuning and liftoff. Inspect the log for physics exceptions. Check retraction and loaded saves visually on each pin.

# History

* 6121 added mod-side suspension after the XML-only tests had passed.
* 6067 introduced the XML patch and drop scenarios.
