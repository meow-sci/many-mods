---
type: Touchpoint Map
title: Stargato game touchpoints
description: EVA gate placement, native solver handoff, arm animation and depth-tested secondary-camera projection.
tags: [ksa, upgrade, stargato, kittens, rendering, physics, viewports, camera, lifecycle, input]
resource: ../../../mods/stargato/
verified_build: 2026.12.16.6121
verified_how: [compile, in-game]
status: stable
---

# Summary

Stargato moves EVA kittens and vehicles between terrain and vehicle gates and composites two KSA camera images into the main view. The riskiest dependency is sampling the secondary color image during the opaque pass. A changed image layout can cause a GPU error. Managed setup errors are logged, and an unavailable pipeline falls back to a HUD trapezoid.

# Fast path

Run `dotnet build mods/stargato/Stargato.slnx -c Release`, `dotnet run -c Release --no-build --project mods/stargato/tests/core` and `python mods/stargato/tools/projector.py --check`. Follow [game tests](../../../mods/stargato/docs/game-tests.md) on one instance.

# Touchpoints

## Portal sounds

KSA binds `SoundFileReference` and `SoundReference` from XML and updates registered channels in `GameAudio`. Stargato uses that path without patching audio. Check `SfxChannel`, `TwoD`, `SpatialSoundData`, `SimSpeed="Ignore"`, `ModLibrary.TryGet<SoundBehavior>`, `GameAudio.PlaySound` and `IChannel.UpdatePitch` before unpausing. The transit emitter uses the nearest gate relative to `GameAudio.GetAudioCamera()` with zero velocity and a full-band pressure value. Run `traversal` and listen with SFX enabled, then muted. Check a moving gate, a vehicle and repeated falls. Audio trouble must leave placement and handoff intact.

## Frame lifecycle and input

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Performance.cs via shared/GameProfiler | Profiler.MainThread, Profiler.Gpu, GetOrRegisterTag, GpuTag.SecondaryViewport, command buffer timestamps and per-thread allocations | typed-call | KSA/{Profiler,CpuProfiler,GpuProfiler,Program}.cs | silent-inert | low |
| src/Mod.cs | StarMapAllModsLoaded, AfterGui, Unload, Program.ControlledVehicle, EditorFlag, Universe.CurrentSystem | lifecycle | StarMap.API, KSA/Program.cs | silent-inert | medium |
| src/Mod.cs | Program.OnFrameViewports, Program.Dispose before device shutdown | harmony-prefix | KSA/Program.cs, Universe.cs | patch-install | high |
| src/Options.cs, src/Mod.cs | IModMenuService.AddModMenuItem, ConsoleStyle window, body, disabled scope and footer, ConsoleWidgets rows, Checkbox for equip and alternate views, SliderInt, Readout and Button, Constants.DocumentsFolderPath and instance settings | imgui | StarMap.API.Services, KSA/{ConsoleStyle,ConsoleWidgets,Constants}.cs, Brutal.ImGuiApi/ImGui.cs | silent-inert | medium |
| src/GateGizmo.cs | GenericGizmo registration, GetSegmentDataByViewport, PerSegmentData nonuniform mesh scaling, two CircleMesh segments per rotation axis, RaycastEgo segment indices and Dispose, ModLibrary.Get<MeshReference> for ArrowMesh, CircleMesh and BoxedArrowMesh, VehicleEditor.GIZMO_HIGHLIGHT, GameSettings.HideEdgeOnRotationRings, Camera.EgoToScreen and ScreenToEgoRay | typed-call | KSA/{VehicleEditor,GenericGizmo,GizmoParent,GizmoPass,MeshReference,Camera,GameSettings}.cs | wrong-draw | high |
| src/Adjust.cs, src/AdjustHud.cs | KittenEva.OnKey (G / Supplies), Program.OnMouseButton (left press after ImGui queue), Program.DrawUI, GlfwKeyEvent, ImGui mouse state, foreground draw list, AddConcavePolyFilled, CalcTextSizeA | harmony-prefix | KSA/{Program,KittenEva,ImGuiBackendGlfwImpl}.cs, RenderCore.Input/GlfwKeyEvent.cs, Brutal.ImGuiApi/ImDrawListExtensions.cs | wrong-draw | high |
| shared/KsaAbstractions/HotkeyGuard.cs | GameSettings.OnKeyAll, ConsoleWindow.IsOpen, WantTextInput | harmony-prefix | KSA/GameSettings.cs | silent-inert | medium |
| src/Hud.cs | ImGui viewport WorkPos and WorkSize, scaled draw-list text, InvisibleButton, IsItemActivated and IsItemActive, mouse cursor and drag deltas, top-left grip, vertical channel tabs and placement controls | imgui | Brutal.ImGuiApi/ImGui.cs, ImDrawListExtensions.cs | wrong-draw | medium |
| src/Sight.cs | ImGui IO capture, P/O/G/V, G over HUD controls, right-click selection and mouse buttons, Program.IsModalOpen, CursorTarget.IsHitTestViewport, Cursor.ToViewportLocal, Camera.ScreenToEgoRay, EgoToScreen, FramebufferSize | imgui | Brutal.ImGuiApi/ImGui.cs, KSA/{Cursor,CursorTarget,Camera}.cs | wrong-draw | medium |
| src/Placement.cs | Celestial.MeanRadius, MaxTerrainRadius, GetTerrainHeightFromDirCcf, GetPositionCce, GetCce2Ccf | typed-call | KSA/{Celestial,CelestialTerrain}.cs | wrong-draw | medium |
| src/Commands.cs | Universe.CurrentSystem.All, EnsureHabitatZones, Seats, AssignedKittenHash, Universe.KittenRoster.Find, EVADoor.PerformEvaForSeat, BaseCamera.SetFollow, Camera.EgoToScreen for gizmo handle coordinates | typed-call | KSA/{EVADoor,PartTree,Camera}.cs | silent-inert | medium |
| src/PortalSaves.cs | UncompressedSave.Write and ApplyLoaded, Directory, Universe.CreateSystem(string), DeserializeSave(UniverseData) | harmony-postfix | KSA/{UncompressedSave,Universe}.cs | silent-inert | high |
| src/Mod.cs | KittenEva.Id equals roster Name at EVA, Universe.CurrentSystem.All, Parent | typed-call | KSA/{EVADoor,KittenEva,Universe}.cs | silent-inert | high |

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs | Universe.ApplyVehicleSolvers before next dispatch, Vehicle.Situation.IsOnRails, HasPhysicsBubble | harmony-postfix | KSA/Program.cs PrepareFrame, Universe.cs | silent-inert | high |
| src/Traversal.cs | Vehicle.HasPhysicsBubble, BubbleOrigin.BubFrame/Parent, LocomotionState.Mode, GetPhysicsStatesMutable, GetStatesCcf, VehicleReferenceFrameEx.CcfStatesToCci, Orbit.CreateFromStateCci, Vehicle.Teleport, Origin, KinematicStates, ComputeOrbit, SetFlightPlan, Props.SetOnRails, UpdatePerFrameData | typed-call | KSA/{Vehicle,KittenEva,PhysicsStates,FlightPlan}.cs | silent-inert | high |
| src/Traversal.cs | Vehicle._threadWorkerUpdateState, set_Body2Cce, set_BodyRates, VehicleUpdateState.KittenSurfaceVelocity, LocomotionState.FacingDirPhys/UprightDirPhys | field-injector | KSA/{Vehicle,VehicleUpdateState,KittenLocomotion}.cs | silent-inert | high |
| src/Traversal.cs | OrbitController.GetFrame2Ecl(IFollowable, CameraReferenceFrame), _prevViewAzimuth, _prevViewElevation, View, Azimuth, Elevation, Camera.WorldRotation, GetForwardEcl | field-injector | KSA/{OrbitController,Camera}.cs | wrong-draw | high |

## IVA seats and kittens

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Projector.cs, src/ProjectorPose.cs | KittenRenderable._characterAvatar, CharacterAvatar.Core.CharacterModel.AnimProcessors, Skeleton.BoneNames, NodeInfo, WorldTransforms, Shoulder_R, Elbow_R, Wrist_R, finger roots, Attachments.Mmu.Enabled | reflection-string | KSA/{KittenRenderable,CharacterAvatar}.cs, RenderCore.Animation/Skeleton.cs | wrong-draw | high |
| src/Projector.cs | IAnimProcessor.UpdateLocalPose/UpdateSkeleton sharing a single smoothed suit-space target per player frame, Core.Scale, CenterOfMassAsmbF, Body2Cce, StaticMeshRenderable.MaterialIndices[1] for the charge mesh, MaterialSystem.GetOrLoad, MeshRendererStaticPbr/StaticPrePass, Program.RenderedViewport, ViewForViewport, Draw and Dispose | subclass | KSA/{AnimatedRenderable,StaticMeshRenderable,SuperMeshRenderSystem}.cs | wrong-draw | medium |
| Assets/stargato.xml | OutOfOptions_Stargato_Projector, GltfFile slots 0 (Housing, diffuse, normal and ORM) and 1 (Charge, _Pink, _PinkDashed and corresponding materials per channel, EmptyNormal, ORM and emission) | xml-schema | KSA/{GltfFileReference,GltfPbrSystem,PbrMaterialReference}.cs, Core | wrong-draw | high |
| src/GateEcho.cs | KittenRenderable.UpdateRenderData, AnimatedRenderable.Draw, StaticMeshRenderable.Draw, CatFurRenderable.SubmitShells, MeshPassBucketSystem.DrawMeshInstance and DrawMeshInstanceAllPasses | harmony-transpiler | KSA and RenderCore.Systems | wrong-draw | high |
| src/ClipShaders.cs | SuperMeshRenderSystem and CharacterRenderResources SetShaders, SetShadersWithCustomOptions, affine InstanceData, varying 3, ShaderModuleUtils.FromString | harmony-postfix | KSA, RenderCore and Shaders/Mesh | wrong-draw | high |
| src/Mount.cs | Part.RayCastEgo and RayCastEgoColliders, Part.Asmb2VehicleAsmb, Vehicle.GetMatrixAsmb2Ego, CenterOfMassAsmb, GetStatesCcf and GetBodyRates | typed-call | KSA/{Part,Vehicle,PhysicsStates}.cs | wrong-draw | high |

## Renderer and viewports

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/SurfacePick.cs | PrePassRenderer.Render main viewport after depth transitions, frameIndex, Camera.ScreenSize and VPInv, body up −Z | harmony-postfix | KSA/{PrePassRenderer,Camera,PoseIntegratorCallbacks}.cs | wrong-draw | high |
| Assets/Shaders/Pick.comp, src/SurfacePick.cs | Stargato_Pick_Comp, opaque and translucent DepthTextureForSampling in DepthStencilReadOnlyOptimal, PointClampedSampler, ComputePipelineWrapper, per-frame coherent storage and shader-to-host barrier | descriptor-layout | KSA/{PrePassData,PrePassRenderer}.cs, KSA.Rendering/{Utils,ComputePipelineWrapper}.cs | validation-error | high |
| src/GateViews.cs | FixedController.OnFrame(IViewport,double), GameViewport.DrawImGui for owned slots only | harmony-prefix | KSA/{FixedController,GameViewport}.cs | patch-install | high |
| src/GateViews.cs, src/FeedPolicy.cs | Camera.FrustumPlanesEgo normalized plane normals and offsets, Program.FrameNumber, RenderImage identity, hidden camera OnFrame, ViewportRegistry.TryClaimSecondaryViewport/TryGetOwned/ReleaseSecondaryViewport, RequestResize, SetVisible, BaseCamera, Fixed mode, PositionCce, WorldRotation, LookAtRotation, FOV radians to degrees, AspectRatio, ClampCamera, NearbyCelestial and altitude, IsSphereOutsideFrustum, EgoToClipDouble, ImGuiTexture | typed-call | KSA/{ViewportRegistry,Camera,ViewportBase}.cs | wrong-draw | medium |
| src/GatePass.cs | SuperMeshRenderSystem.RenderMainPass main viewport only, RenderGame secondaries before main, dynamic color and reverse-Z writing depth, RenderTarget.SetupGraphicsPipeline with target formats and samples | harmony-postfix | KSA/{Program,SuperMeshRenderSystem}.cs, KSA.Rendering/RenderTarget.cs | crash | high |
| src/GatePass.cs, Assets/Gates.xml, Assets/Shaders/Gate.vert and Gate.frag | ModLibrary ShaderReference Stargato_Gate_Vert/Frag, 112-byte GatePush (matrix, color and time, trapezoid extents and flags, local eye with eased reveal in w), OffscreenTarget.ColorImage.ImageView in ShaderReadOnlyOptimal, set 0 binding 0 combined LinearClampedSampler, ViewportRegistry.MAX_VIEWPORTS sets per ResourceFrameIndex, MaxFramesInFlight, Camera.MVP.viewProjection, WaitIdle before release | descriptor-layout | KSA/Program.cs RenderViewport, KSA.Rendering/{RenderImage,RenderTarget}.cs | validation-error | high |
| src/GatePass.cs, Assets/Shaders/Mist.vert and Mist.frag | Stargato_Mist_Vert/Frag, same GatePush with extent.z selecting solid or dashed and location 3 carrying dash phase and period in tube radii (vec2), ReverseZDepthStencil.DepthTestNoWrite, RGB-only premultiplied blend, TriangleStrip, Draw firstInstance 0 for tube slices and 7 for smoke and sparks, 327 for the split-line mask | pipeline-format | KSA/SuperMeshRenderSystem.cs, KSA.Rendering/RenderTarget.cs, Brutal.VulkanApi/CommandBuffer.cs | wrong-draw | high |

# Watch signals

Check solver dispatch order, physics frame changes, rig or suit updates, camera ownership, render pass order, MSAA, descriptor lifetime and shader loading.

# In-game acceptance

Run hud for V and surface button placement, default size and both HUD grips. Run adjust for persistent radial editing and immediate surface placement, ring and gauge input, position for switching ends and moving along the rotated axes, options for the menu sliders and timed mask, and fall for pre-contact traversal. Verify G opens EVA supplies again after stowing. Check mist with the HUD off for animated rings before and after pairing and depth at a grazing angle. Run controls and pair for input, hand pose, rim changes and camera release. Check swap for manual rim selection, clip for the two back faces, planets for a round trip, drum with Home2 for orbital motion, split for the second pose before transfer, walk for camera continuity, jump for altitude, and traversal for a fast return. Verify size, range, owners and mesh. Run retune to check G after changing channels. Compare solid and dashed rims in the channel tabs, emissive materials and live effects. Confirm a second kitten can finish a link. Run channels with all eight gates to catch descriptor indexing and viewport exhaustion issues. Use the separate MoonBuggy drive to verify non-EVA physics and camera rotation. Inspect the log on shutdown.

# Upgrade history

- 2026-12-26 on [6121](../builds/2026.12.16.6121.md). Verified the Stargato assembly, content IDs, console settings, HUD and two-channel save round trip on the high profile.
