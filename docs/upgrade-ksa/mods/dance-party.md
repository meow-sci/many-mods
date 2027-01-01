---
type: Touchpoint Map
title: Dance Party game touchpoints
description: EVA controls, console editor, FMOD playback, pose overrides and pack visibility.
tags: [ksa, upgrade, dance-party, kittens, animation, input]
resource: ../../../mods/dance-party/
verified_build: 2026.12.16.6121
verified_how: [compile, in-game]
status: stable
---

# Summary

Dance Party places a rest pose before each dancing kitten's facial processors and applies keyed Blender tracks afterward. Avatar identity and the order of pose processors are the most sensitive dependencies.

# Fast path

Build DanceParty.slnx and run [dance](../../../mods/dance-party/docs/game-tests.md). Inspect the first private field below if the menu opens but reports an invalid clip. Check input dispatch if the wheel also rolls the kitten or Escape opens the pause menu.

# Touchpoints

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs, src/Moonwalk.cs | PhysicsBubble.KittenWantsWake and AdvanceKittenLocomotion, VehicleUpdateState.ReadOnlyVehicle, Kinematic.Body2Phys, ManualControlInputs, LocomotionState.GroundSpeed and LocomotionCommand.TargetVelocityPhys | harmony-postfix | KSA/PhysicsBubble.cs, KittenLocomotion.cs, KittenServoPrecomp.cs | silent-inert | high |
| src/Mod.cs | Universe.ApplyClothSolvers after vehicle jobs and before enumeration and dispatch | harmony-postfix | KSA/Program.PrepareFrame, Universe.cs | crash | high |
| lib/GolfBalls.cs | PartTemplate, Part, Vehicle.SpawnSubPartDebris, GetPhysicsStatesMutable, SetFlightPlan, UpdatePerFrameData, Universe.DestroyVehicle, GetElapsedTime | typed-call | KSA/Vehicle.cs, PhysicsStates.cs, Part.cs, Universe.cs | crash | high |
| lib/MoonShot.cs, Assets/Moon.xml | StaticMeshRenderable, LocomotionState.GravityMagnitude, DanceParty_Wedge and DanceParty_GolfBall GLB, MeshAtlas and DanceParty_Ball sphere | content-id | KSA/KittenRenderable.cs, MeshAtlasFileReference.cs, PartTemplate.cs | silent-inert | high |
| src/Mod.cs | Constants.DocumentsFolderPath for `.mods/dance-party/` | typed-call | KSA/Constants.cs | silent-inert | medium |
| src/Mod.cs | StarMapAllModsLoaded, AfterGui, Unload, Program.ControlledVehicle, EditorFlag, DrawUI, MainViewport.Mode, IsModalOpen, ConsoleWindow, KfsTextBoxWidget.IsTyping | lifecycle | StarMap.API, KSA/Program.cs, KSA.Kfs | silent-inert | medium |
| src/Mod.cs | GameSettings.OnKeyAll(GlfwKeyEvent) consumes Shift+E, Escape and matching releases before Program.DispatchKeyEvent | harmony-postfix | KSA/GameSettings.cs, Program.cs, RenderCore.Input | silent-inert | high |
| src/Mod.cs | Program.OnMouseButton, OnFrameViewports after PrepareImGui even with DrawUI false, UpdateRenderingResources, AnimatedRenderable.Draw(ViewHandle) | harmony-prefix | KSA/Program.cs, AnimatedRenderable.cs | patch-install | high |
| src/Mod.cs | IModMenuService.AddModMenuItem, Program.Dispose before native audio shutdown | harmony-prefix | StarMap.API.Services, KSA/Program.cs | crash | high |
| src/SettingsWindow.cs | ConsoleStyle shell, ConsoleWidgets, ImInputString, child panels, shared ConsoleUi and MediaLibrary | imgui | KSA/ConsoleStyle.cs, Brutal.ImGuiApi, [shared map](shared.md) | wrong-draw | medium |
| lib/AudioTrack.cs | GameAudio.System.TryCreateStream, TryGetOpenState, TryPlaySound, TryGetSoftwareFormat, Channel.TryGetDspClock, TryAddFadePoint, TrySetDelay, Channel volume, pitch, pause, state, stop and Sound.TryRelease | typed-call | KSA/GameAudio.cs, Brutal.FmodApi/Fmod.cs | silent-inert | high |
| lib/AudioTrack.cs | Mode._3d and _3dLinearSquareRolloff, TrySet3dMinMaxDistance, TrySet3dLevel, TrySet3dDopplerLevel, TrySet3dAttributes, TryGetMode, TryGet3dAttributes, SpatialAudio(KittenEva).PositionView and VelocityView | typed-call | Brutal.FmodApi/Fmod.cs, KSA/ChannelWrapper.cs, SpatialAudio.cs, GameAudio.GetAudioCamera | silent-inert | high |
| lib/AudioTrack.cs | ModLibrary.Get<ChannelGroupReference>("MusicChannel") | content-id | Core/Sounds.xml, KSA/AudioBindings.cs | silent-inert | high |
| src/Wheel.cs | Draw-list icons and the [shared radial menu](shared.md#ui-radialmenu) | imgui | Brutal.ImGuiApi | wrong-draw | medium |
| lib/Dance.cs | KittenRenderable._characterAvatar | reflection-string | KSA/KittenRenderable.cs | silent-inert | high |
| lib/Dance.cs | KittenEva.Renderable, Vehicle.GetTranslateInput and GetThrusterFlags, FlightComputer.RCSMode, IsDisposed | typed-call | KSA/Vehicle.cs, KittenEva.cs | silent-inert | high |
| lib/PackMotion.cs | CharacterAvatar.Attachments.Mmu transform and socket, AnimatedRenderable.Transform, Skeleton.WorldTransformList, DefaultLocalPose and GetBoneInfo | typed-call | KSA/CharacterAvatar.cs, KittenRenderable.UpdateRenderData, AnimatedRenderable.Draw, RenderCore.Animation/Skeleton.cs | wrong-draw | high |
| lib/Dance.cs | CharacterAvatar.Core.CharacterModel.AnimProcessors, Attachments.Mmu.MmuMesh, IAnimProcessor.UpdateLocalPose order and animation culling | typed-call | KSA/KittenRenderable.cs, IAnimProcessor.cs, AnimatedRenderable.cs, CatExpressionAnim.cs, CatPostAnim.cs | wrong-draw | high |
| src/Mod.cs | Program.GetPlayerDeltaTime, Universe.GetSimulationSpeed and GetAchivedSpeedFraction before the light upload | typed-call | KSA/Program.cs, Universe.cs, KittenRenderable.cs | wrong-draw | high |
| lib/NeatCamera.cs, src/Mod.cs | AnimatedRenderable.Draw(ViewHandle), Transform, StaticMeshRenderable constructor, Draw and Dispose, SuperMeshRenderSystem static PBR and prepass renderers, KittenEva.GetWorldMatrix, CenterOfMassAsmbF, Core.Scale, ViewportRegistry.Views, Program.LightSystem.CreateLightInstance and Light.CreatePointLight | typed-call | KSA/KittenRenderable.cs, AnimatedRenderable.cs, StaticMeshRenderable.cs, SuperMeshRenderSystem.cs, Program.cs, KSA.Rendering.Lighting/Light.cs | wrong-draw | high |
| Assets/Neat.xml | GltfFile Materials index 0, PbrMaterial Diffuse, Normal and AoRoughMetal, DanceParty_Camera and DanceParty_Shutter | content-id | KSA/Gltf2Reference.cs, GltfPbrSystem.cs, PbrMaterialReference.cs | validation-error | high |
| lib/BlenderClip.cs, Routine.cs | Skeleton.BoneNames, BoneCount, GetBoneInfo, DefaultLocalPose, TransformTRS.FromMatrix and Lerp | typed-call | RenderCore.Animation, RenderCore, Core/CharacterAssets.xml | wrong-draw | high |
| src/Commands.cs | Program.OnKey and GetWindow, KittenRoster.Kittens, Vehicle.SetSeatCrew, Parts.Modules.Get<IVASeat>, EVADoor.PerformEvaForSeat, KittenEva.ProcessInput and LocomotionState, ToggleRCSMode, ClearHeldPlayerInput | typed-call | KSA/Program.cs, Vehicle.cs, EVADoor.cs, KittenEva.cs | validation-error | medium |

# Watch signals

Check the private avatar field and the simulation delta and avatar lifetime across vehicle switches after every animation refactor. The game should keep updating its own locomotion clock and facial pose. Check that the Blender tracks still run after CatExpressionAnim mixes the Head_M subtree. The kitten should look toward the glove in the face-sweep capture. Re-export the sample if bone names, local transforms or parent indices change.

# In-game acceptance

Only a controlled EVA gets the wheel. Check the center settings and back controls, two successive hotkey presses, selection, two loops, and the rear glove path. Walk or apply manual RCS, then verify the pack and native animation return. Run `hud` to verify Shift+E, folder navigation, playback and Escape with the HUD hidden. Check KSA/Input.cs for ToggleUi (F2) and Program.OnFrame for the DrawUI gate on StarMap's OnDrawUiViewports hook. Select You can't C me and check both hand sweeps, the 7.224-second loop, and pack restoration after stopping.

Check the helmet tuck in Dab and the alternating heel taps, elbow flare and close paw signs at the visor in Griddy. Confirm Dab wraps and Griddy flows from the hand signs straight into its opening backswing without a pause.

Check Neat in a front view. The lens faces out, the shutter depresses at 67/60 seconds and the flash lights the gloves. The camera disappears on stop and returns on the next cycle.

Run the group scenario to exercise concurrent EVA owners. Check independent phases, native 3D channel distances after camera changes, per-kitten cancellation and owner removal.

Run `defaults` on a fresh install to check that `src/Party.cs` resolves the five `Audio/*.ogg` files next to the loaded mod assembly and the stock FMOD stream path plays them in 3D. Dab, Moonwalk, Running Man and Roger Rabbit remain silent. Running Man (153 samples) and Roger Rabbit (133 samples) use the existing EVA pose processors. Check that buttons 9 and 10 loop in place every 152/60 and 132/60 seconds respectively. Each should drop the pack once and restore it on Escape. Verify that Moonwalk wakes a resting EVA and keeps the MMU attached. Body +X should point opposite the direction of travel at about 0.247 m/s on level ground. Check that the gloves swing beside the pack and the default button stops after four passes (9.6 seconds). Enable Loop and check Escape, manual translation, an owner switch and free flight. Confirm other dancers stay stationary and their packs still drop. Verify that a saved wheel still uses its existing assignments. Run the audio scenario to check the music bus, both delays, repeat limits, nested navigation and cancellation. With Loop unchecked and paired audio repeating, verify that the dance ends after one cycle, the pack returns and the track stops. Check the import browser and label field in the settings window.

# Upgrade history

First verified on 2026.12.16.6121.
