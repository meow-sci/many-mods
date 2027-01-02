---
type: Touchpoint Map
title: Out of Lifeline game touchpoints
description: Native EVA popup and part assets, BEPU worker gate, procedural line drawing and profiling.
tags: [ksa, upgrade, ooo-lifeline, eva, physics, rendering]
resource: ../../../mods/ooo-lifeline/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: experimental
---
# Summary

Out of Lifeline adds four surface anchors, a launch spool, a backpack fitting, saved links and distance limits for an EVA or two vessels. Only linked bodies should wake. Most severe failure modes are stale solver handles and a changed body frame.

# Fast path

Build mods/ooo-lifeline/OutOfLifeline.slnx, run HostChecks and follow [game tests](../../../mods/ooo-lifeline/docs/game-tests.md).

# Touchpoints

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs | StarMapAllModsLoaded, StarMapAfterGui, StarMapUnload, ModsMenu.Install, Program.DrawProgramMenusHook, HotkeyGuard and GameSettings.OnKeyAll | lifecycle | StarMap.API, GameSettings.cs | Missing toggle or typing leaks | medium |
| src/Mod.cs | Part.ShowContextMenu(Vehicle,Vehicle), Part.IsPartWindowOpen, Program.ControlledVehicle, Part.BoundingBoxVehicleAsmb | harmony-postfix | KSA/Part.cs and Brutal.ImGuiApi | No nearby EVA button or incorrect projected pins | medium |
| assets/OutOfLifeline.xml | OutOfOptions_TetherAnchor{250,500,1000,2000}, OutOfOptions_TetherSpool, OL_Meshes, OL_Colliders, HostOnly, _ColMesh_OL_Bracket, OL_MetalAndSleeve, OL_Badge, SubPart, EditorTagDef Tethers, Radial, ToSurface, MeshView, Collider, CustomMass | content-id | Core/CoreCouplingAGameData.xml, PartTemplate.cs | Missing surface placement, picking, mass or meshes | high |
| ooo-lifeline.lib/Coast.cs | PhysicsBubble.FullPhysicsConstrainedStep, FullPhysicsUnconstrainedStep, _vehicleStates, PhysicsContext, SimStep, VehicleUpdateState.Kinematic, PairFreeFlight, PhysicsStates.RecomputePositionalEnvironmentValues | harmony-prefix and typed delegate | PhysicsBubble.cs, VehicleUpdateState.cs, PhysicsStates.cs | Double advance, changed origin or body axes, missing contact solve or stale orbit on return from warp | high |
| ooo-lifeline.lib/Lifelines.cs | Universe.ExecuteNextVehicleSolvers, SimStep.DeltaTime, CurrentSystem.All.Get, Vehicle.NearbyVehicles, PartTree.States, PositionVehicleAsmbOffset, GetPositionEcl, Body2Cce, CenterOfMassAsmb | harmony-prefix | Universe.cs, PartTree.cs, Vehicle.cs, KittenEva.cs | Races if snapshot published after worker dispatch or stale links after destruction | high |
| ooo-lifeline.lib/Backpack.cs and src/Mod.cs | PartModelRenderer.UpdateRenderData, VehiclesInFrame, KittenEva, GetMatrixAsmb2Ego, PartModel.AddInstance, OL_Harness_Model | harmony-prefix | PartModelRenderer.cs, KittenEva.cs and the stock EVA pack mesh | Missing fitting or misaligned ring and capsule | high |
| ooo-lifeline.lib/TetherSaves.cs and src/Mod.cs | StarMapBeforeMain, XmlHelper.BuildAttributeOverrides, AttributeOverrides, PartInstance.Components, ModuleBase.SaveDataBase | harmony-postfix | XmlHelper.cs and PartInstance.cs | Missing extension or serializer collision | high |
| ooo-lifeline.lib/TetherSaves.cs and src/Mod.cs | CelestialSystem.SerializeSave and DeserializeSave, PartInstanceTreeIterator, LocalInstanceId, GlobalInstanceId, PartTreeIterator, Universe.DeserializeSave | harmony-prefix and postfix | CelestialSystem.cs, PartInstance.cs, Universe.cs | Lost or incorrectly rebound endpoints, stale HUD | high |
| ooo-lifeline.lib/Tension.cs | VehicleUpdateTask.MergeBubbles, Vehicle._threadWorkerUpdateState, PhysicsBubble.MergeFrom, Parent, NumVehicles | harmony-prefix | VehicleUpdateTask.cs, Vehicle.cs, PhysicsBubble.cs | Distant endpoints simulate separately or stale bubble membership | high |
| ooo-lifeline.lib/Tension.cs | PhysicsBubble.KittenWantsWake, ComputeBubbleUnconstrainedTime, _vehicleStates, ConstraintSim.UpdateIsAnyConstrained | harmony-postfix | PhysicsBubble.cs and ConstraintSim.cs | Freefall skips BEPU or unlinked craft wake | high |
| ooo-lifeline.lib/Tension.cs | ConstraintSim.Simulate, HandleToState, BepuHandles.Body, GetReadOnlyProps, Solver.Add/Remove, DistanceLimit, SpringSettings | harmony-prefix and finalizer | ConstraintSim.cs, VehicleUpdateState.cs, BepuPhysics.Constraints | Stale handles, wrong torque, missing spring or contacts | high |
| ooo-lifeline.lib/Draw.cs and SleeveSampler.cs | Universe.UpdateRenderData, viewport.IsMain, GetMatrixAsmb2Ego, PbrMaterialReference bindless indices, SplineCurve.BuildSamples, SplineRenderer.AddTube, AtlasPatch | harmony-postfix | Program.cs before spline descriptor update, SplineCurve.cs, SplineRenderer.cs, Spline.frag | Missing cable, incorrect UV or glow | high |
| ooo-lifeline.lib/Coast.cs | PhysicsBubble.FullPhysicsConstrainedStep, FullPhysicsUnconstrainedStep, _vehicleStates, PhysicsContext, SimStep, VehicleUpdateState.Kinematic, PairFreeFlight, PhysicsStates.RecomputePositionalEnvironmentValues | harmony-prefix and typed delegate | PhysicsBubble.cs, VehicleUpdateState.cs, PhysicsStates.cs | Double advance, changed origin or body axes, missing contact solve or stale orbit on return from warp | high |
| ooo-lifeline.lib/Lifelines.cs | ModLibrary.TryGet, SoundBehavior, LedButtonDown, GameAudio.Play2DSound | typed-call | Core/Sounds.xml | Missing throw or latch cue | low |
| ooo-lifeline.lib/HullIndex.cs | Module<ColliderModule>.TryGetFrom, ShapeTemplate, Scale, PositionVehicleAsmb, Collider2VehicleAsmb, ConvexHullColliderTemplate.GetBaseHull, HullBoundingPlanes | typed-call | KSA/ColliderModule.cs, ColliderRaycast.cs, BepuPhysics.Collidables/ConvexHull.cs | Stale poses, wrong primitive dimensions or incorrect hull planes | high |
| ooo-lifeline.lib/Contacts.cs | Vehicle.BoundingSphereRadiusBody, NearbyVehicles, Body2Cce.Inverse, GetPositionEcl, GetVelocityEcl, BodyRates, Face fallback | typed-call | Vehicle.cs, CrewPortraitPanel.cs | Incorrect route, hidden anchors or slip against rotating hulls | high |
| src/Hud.cs, QuickConnect.cs and Mod.cs | Constants.DocumentsFolderPath, MainViewport.GetCamera, EgoToScreen, GetForwardEcl, FramebufferSize, ImDrawListPtr.VtxBuffer.Span, ImGui.SliderInt, ImGui.IsItemDeactivatedAfterEdit, Program.DrawUI and IsModalOpen | typed-call | Camera.cs, Program.cs, Brutal.ImGuiApi/ImDrawListPtr.cs | Glass panel, cat position or label hit regions drift | medium |
| src/Commands.cs | Profiler.GpuTag.Spline, LightShadowSpline, PBRMaterial, GameProfiler, KittenRoster, IVASeat, EVADoor.PerformEvaForSeat, PartClicked | typed-call | Profiler.cs, EVADoor.cs, Part.cs | Missing pass readouts or fixture EVA | medium |

# In-game acceptance

Run warp and warpeva in a fresh system. Verify the unconstrained call consumes the substep exactly once, frame-end orbit reconstruction uses the corrected kinematics, and the next substep refreshes BEPU poses before solving. Check part counts and separation after returning to 1×.

Run save and spool. Inspect universe.xml for a record per source link. Confirm both suit directions, preserved reel targets, occlusion at the spool, payout past 50 m and advancing solver steps after reload. Inspect the fixed fitting in profile at several chest poses. The 56 mm red plate should overlap the animated MMU rear panel while the ring at X = −0.3744 m stays clear of the capsule. Confirm a single Tethers category, two tapered support colliders per bar and one box around the spool.

Run reach with the default HUD layout. Check that ImGui.SliderInt in Tuning controls both EVA and vessel search and placement, persists at `.mods/ooo-lifeline/hud.json` via ModDataDirectory.Open with Constants.DocumentsFolderPath and leaves existing lines alone. Verify Quick Connect occlusion out to the selected reach and the stock EVA popup just inside and outside it.

HostChecks must match SplineCurve.BuildSamples rings bit for bit on supported SIMD hosts. Recheck the 16-way unpinned curve, arc search and double reflection orientation with each KSA upgrade. The gate still uses stock sampling. Verify both moving endpoints when several lines share one ship and when switching between ships, since the last transform for each role is reused within the draw pass.

Confirm Vehicle.BodyRates remains body-local, GetVelocityEcl gives centre velocity and the transform agrees with the point velocity in Vehicle.cs. The main thread subtracts motion of the sliding anchor before computing sleeve friction. Verify the rotating surface check and inspect sleeveRms through lifeline.state on four settled lines.

On refit or part tree replacement, check that HullIndex assigns a fresh generation before a cached leaf can be used again. Verify moving hulls and fallback casts with PacketChecks. Run partial with two, three and four sleeves for different attachment times. Dispatch reuses the delta for a stationary slide and recomputes it after loaded motion.

Dispatch queues only independent sleeve work, flushing before the prefix returns. Check the perf scenario for four latched lines with 4,976 triangles and confirm unchanged worker constraint installation.

Check a vessel without anchors and a distant EVA for an unchanged popup. Select a near EVA, move the clip and watch a jetpack pull. Join separate rotating craft and release. Run quick with a default HUD, check visible tags, cat position, the four-line limit and reel controls. Verify that native contacts remain active and worker steps cease adding links after release. Inspect atlas detail and ensure the HUD hides independently of cable rendering.

# Upgrade history

- 2026.12.16.6121 — Initial integration.
