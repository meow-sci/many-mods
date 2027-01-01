---
type: Touchpoint Map
title: one-small-step game touchpoints
description: EVA boot sampling, terrain projection, profiler and footprint sidecars.
tags: [ksa, upgrade, one-small-step, kittens, rendering, saves, profiler]
resource: ../../../mods/one-small-step/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: stable
---

# Summary

The mod samples a moving EVA kitten's animated boots and projects a bounded history onto terrain. The biggest risks are pose changes and the depth/stencil layout. A renderer or patch exception disables the effect and logs a fault. A missing bone silently skips that model.

## Fast path

Build `mods/one-small-step/OneSmallStep.slnx` in Release. Run the executable project in `tests`, then [the harness scenarios](../../../mods/one-small-step/docs/game-tests.md).

## Touchpoints

### IVA seats and kittens

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| lib/Steps.cs | KittenEva.UpdateRenderData(IViewport,int) postfix, Program.MainViewport, FrameNumber, EditorFlag, KittenRenderable.TryFindBoneIndex, GetBoneAsmbOffset, Ankle_L/R and Toes_L/R | Harmony, content-id | KSA/KittenEva.cs, KittenRenderable.cs, Core character glTF | silent-inert, wrong-draw | high |
| lib/Steps.cs | LocomotionState.Mode (Grounded, Airborne, Mmu, Tumbling), JumpFired, JumpFiredTime, LiftoffTime, UprightAlignment, FaceDownAlignment, KittenLocomotionTuning.Current.FeetDownTiltDeg, GroundSpeed, AnimJumpChainStage, GetSprintInput, KittenLocomotionTuning.Current.IdleSpeedThreshold, SituationEx.HasTerrainContact / HasOceanContact / IsOnRails | typed | KSA/KittenLocomotion.cs, PhysicsBubble.cs, KittenLocomotionTuning.cs, SituationEx.cs | silent-inert | medium |
| lib/Steps.cs | Vehicle.PosAsmbToBody, Body2Cce, GetPositionCce, GetSurfaceVelocityCci, Parent, Celestial.GetCci2Ccf, GetCce2Ccf, MeanRadius, GetTerrainHeightFromDirCcf | typed | KSA/Vehicle.cs, Celestial.cs, CelestialTerrain.cs | wrong-draw | medium |
| src/Mod.cs test hooks | Program.ControlledVehicle, Rocket, EnsureHabitatZones, AssignedKittenHash, EVADoor.PerformEvaForSeat, KittenLocomotionTuning.Current.WalkSpeed, CameraMode.Free, BaseCamera.PositionCce, LocalRotation, LookAtRotation, FlyController.CacheOffset, SetFieldOfView | typed, content-id | KSA/EVADoor.cs, KittenLocomotionTuning.cs, FlyController.cs, Camera.cs | compile, wrong-draw | medium |

### Frame pass order

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| shared/SurfaceMarks/MarkLayer.cs, shared/ProjectedDecals/DecalPassHook.cs | RenderTarget.ResolveAttachments(CommandBuffer,bool) postfix on the flight colour resolve. MainViewport, RenderedViewport, OffscreenTarget, DepthImage.HasStencil, ColorImage, GetEffectiveNearbyCelestial, GetPositionEgo, GetCcf2Cce, IsSphereOutsideFrustum | Harmony, typed | KSA/Program.cs RenderGame, KSA/Camera.cs, RenderTarget.cs | wrong-draw | high |
| shared/SurfaceMarks/PrintRenderer.cs | Program.Dispose prefix, JobSystems.WaitAll, Program.GetRenderer, Device.WaitIdle, MaxFramesInFlight, ResourceFrameIndex, PointClampedSampler, SetViewport. Dynamic rendering with runtime single-sample colour and read-only depth/stencil formats, terrain stencil 0, DstColor blend | Harmony, native | KSA/Program.cs, KSA.Rendering/RenderTarget.cs, planet and mesh prepasses | validation-error | high |
| shared/SurfaceMarks/PrintRenderer.cs, PrintShaders.cs | GridFrag shader include root, Common/Camera.glsl inverseProjection, inverseView, viewProjection, global.lighting.sunPosition, Common/TextureSet.glsl TEXTURE_SAMPLER. Set 0 GlobalShaderBindings and ShaderSlot, 1 scene depth, 2 BindlessTextures and sampler 0, shared DecalTextureCache RGBA8 UNorm with mips. 80 byte body-fixed instance and 80 byte vertex push constants via CommandBuffer.PushConstants (EyeLow.w enables stronger relief on every body for EVA impacts with absolute tile IDs 12–29), ResourceFrameIndex mapped updates, DrawIndexed firstInstance for merged ranges. Four float4 attributes including relief (Low.w stores 1.15 for both boots or normalized force for impacts) and projected dimensions plus R32G32B32A32UInt for Wear | shader, descriptor-layout | Core/Shaders/Common, KSA/Program.cs, BindlessTextureLibrary.cs | wrong-draw, validation-error | high |

### Saves and system swap

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| shared/SurfaceMarks/MarkLayer.cs | UncompressedSave.Write() prefix and bool success postfix, ApplyLoaded() prefix and postfix, Directory, Universe.CurrentSystem.All, Celestial.Id, Constants.DocumentsFolderPath | Harmony, typed | KSA/UncompressedSave.cs, SaveDirectory.cs, Universe.cs | save-format | high |

### Profiler and lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| shared/SurfaceMarks/MarkLayer.cs, shared/GameProfiler | ProfilerRows.Register, Cpu, Gpu, Report, Unregister | typed | KSA/Profiler.cs, CpuProfiler.cs, GpuProfiler.cs | silent-inert | medium |
| src/Mod.cs | StarMapMod, StarMapAllModsLoaded, StarMapAfterGui, StarMapUnload, IModMenuService.AddModMenuItem, KSA.ConsoleStyle window, body, footer and widget styles, shared/ConsoleUi, ImGui SliderInt and AlwaysClamp | lifecycle, imgui | StarMap.API, KSA/ConsoleStyle.cs, Brutal.ImGuiApi/ImGui.cs | compile | low |

See the [shared layer](shared.md#surfacemarks) for the joint checks with Magic Legs.

## Watch signals

Check EVA clip, rig, physics contact, terrain tessellation, stencil, bloom, bindless and save-directory changes.

## In-game acceptance

Use walk for left/right marks, settings and close-ups, slow for low speed and jumping, landing for a pair after reload, tumble for positive FaceDownAlignment with paw impressions, separate body scuffs on back-first falls, slides and version 3 or 4 reload, save for restoration and disabling, profile for CPU and GPU. Use soles.py --impacts and --soft-impacts to check all 18 impact cells at high and low force, including mirrored contacts. Repeat both galleries with --mars after running the mars scenario. Check soles.py and soles.py --landing on both bodies for distinct tread ribs on all bootprints. Check zoom.py on Luna and with --mars for tread shadows and sun-facing walls as the texture filters down. Use crossings.py and capacity.py for layered prints and full buffers.

## Upgrade history

- [2026.12.16.6121](../builds/2026.12.16.6121.md) added the mod and verified against this build.
