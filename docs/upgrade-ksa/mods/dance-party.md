---
type: Touchpoint Map
title: Dance Party game touchpoints
description: Controlled EVA input, the foreground wheel, local pose overrides and per-kitten pack visibility.
tags: [ksa, upgrade, dance-party, kittens, animation, input]
resource: ../../../mods/dance-party/
verified_build: 2026.12.16.6121
verified_how: [compile, in-game]
status: stable
---

# Summary

Dance Party attaches a looping Blender pose processor to the controlled EVA kitten. Avatar identity and the order of pose processors are the most sensitive dependencies.

# Fast path

Build DanceParty.slnx and run [dance](../../../mods/dance-party/docs/game-tests.md). Inspect the first private field below if the menu opens but reports an invalid clip. Check input dispatch if the wheel also rolls the kitten or Escape opens the pause menu.

# Touchpoints

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs | StarMapAllModsLoaded, AfterGui, Unload, Program.ControlledVehicle, EditorFlag, DrawUI, MainViewport.Mode, IsModalOpen, ConsoleWindow, KfsTextBoxWidget.IsTyping | lifecycle | StarMap.API, KSA/Program.cs, KSA.Kfs | silent-inert | medium |
| src/Mod.cs | GameSettings.OnKeyAll(GlfwKeyEvent) consumes Shift+E, Escape and matching releases before Program.DispatchKeyEvent | harmony-postfix | KSA/GameSettings.cs, Program.cs, RenderCore.Input | silent-inert | high |
| src/Mod.cs | Program.OnMouseButton, OnFrameViewports, AnimatedRenderable.Draw(ViewHandle) | harmony-prefix | KSA/Program.cs, AnimatedRenderable.cs | patch-install | high |
| src/Wheel.cs | ImGui main viewport, draw list, mouse state and font metrics | imgui | Brutal.ImGuiApi | wrong-draw | medium |
| lib/Dance.cs | KittenRenderable._characterAvatar | reflection-string | KSA/KittenRenderable.cs | silent-inert | high |
| lib/Dance.cs | KittenEva.Renderable, Vehicle.GetTranslateInput and GetThrusterFlags, FlightComputer.RCSMode, IsDisposed | typed-call | KSA/Vehicle.cs, KittenEva.cs | silent-inert | high |
| lib/Dance.cs | CharacterAvatar.Core.CharacterModel.AnimProcessors, Attachments.Mmu.MmuMesh, GroundAnimPlaybackRate, IAnimProcessor.UpdateLocalPose order and dt | typed-call | KSA/KittenRenderable.cs, IAnimProcessor.cs, AnimatedRenderable.cs | wrong-draw | high |
| lib/BlenderClip.cs, Routine.cs | Skeleton.BoneNames, BoneCount, GetBoneInfo, DefaultLocalPose, TransformTRS.FromMatrix and Lerp, Constants.DocumentsFolderPath | typed-call | RenderCore.Animation, RenderCore, KSA/Constants.cs, Core/CharacterAssets.xml | wrong-draw | high |
| src/Commands.cs | Program.OnKey and GetWindow, KittenRoster.Kittens, Vehicle.SetSeatCrew, Parts.Modules.Get<IVASeat>, EVADoor.PerformEvaForSeat, KittenEva.ProcessInput and LocomotionState, ToggleRCSMode, ClearHeldPlayerInput | typed-call | KSA/Program.cs, Vehicle.cs, EVADoor.cs, KittenEva.cs | validation-error | medium |

# Watch signals

Check the private avatar field and the gait multiplier after every animation refactor. The game should keep updating its own locomotion clock and facial pose. Re-export the sample if bone names, local transforms or parent indices change.

# In-game acceptance

Only a controlled EVA gets the wheel. Check the center dead zone, two successive hotkey presses, selection, two loops, and the rear glove path. Walk or apply manual RCS, then verify the pack and native animation return. Test Escape with the HUD hidden.

# Upgrade history

First verified on 2026.12.16.6121.
