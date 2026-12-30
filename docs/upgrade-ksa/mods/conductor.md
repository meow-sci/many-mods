---
type: Touchpoint Map
title: Conductor game touchpoints
description: Flight engine commands, light controls, stage gates, HUD geometry and radial input.
tags: [ksa, upgrade, conductor, physics, camera, input, lifecycle]
resource: ../../../mods/conductor/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: stable
---

# Summary

Conductor adjusts individual engine commands, controls vehicle lights and projects part centers and light origins into an ImGui overlay. The riskiest dependency is the solver writing fresh engine commands on every call. A missing hook aborts load and removes the patches. A changed throttle path might silently bypass limits.

# Fast path

Run `dotnet build mods/conductor/Conductor.slnx -c Release`, `dotnet run -c Release --no-build --project mods/conductor/tests/Conductor.Tests.csproj` and the [harness scenarios](../../../mods/conductor/docs/game-tests.md).

# Touchpoints

## Vehicles, parts and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| lib/EngineControls.cs, src/EngineHud.cs | Vehicle._manualControlInputs by UnsafeAccessor, ManualControlInputs.EngineThrottle, GetManualThrottle, GetMinThrottle, ControlsLockout.Create, Authority, Universe.GetSimulationSpeed, FlightComputer.BurnMode, AttitudeMode, PlannedBurnThrottle, EngineController.MinimumThrottle | field-access, typed-call | KSA/Vehicle.cs, ManualControlInputs.cs, Universe.cs, FlightComputer.cs, EngineController.cs | missing-field, control-lockout, wrong-range | high |
| src/Mod.cs, lib/EngineControls.cs | FlightComputer.CommandEngineThrottles, ref FlightComputerOutput outputs, Engines.GetModulesAndNewStates, CommandThrottle and CommandBurnTime | harmony-postfix | KSA/FlightComputer.cs, FlightComputerOutput.cs, EngineControllerState.cs, Rocket.ApplyCommand in Rocket.cs | patch-install, silent-inert | high |
| lib/EngineControls.cs, src/EngineHud.cs | Vehicle.Parts.Modules.Get<EngineController>, IsControllable, Parent.FullPart.Tree, SequenceList.ActiveSequence, EngineController.Sequence, IsActive, SetIsActive, InstanceId, TemplateId | typed-call | KSA/Vehicle.cs, PartTree.cs, SequenceList.cs, EngineController.cs, ModuleBase.cs, InputEvents.cs | compile, silent-inert | medium |
| src/Mod.cs, lib/EngineControls.cs | PartTree.Dispose and ownership of transferred engines, CommandEngineThrottles boolean result | harmony-prefix, harmony-postfix | KSA/PartTree.cs, FlightComputer.cs | patch-install, silent-inert | high |
| lib/LegControls.cs, src/Wheel.cs, src/Commands.cs | KeyframeAnimationModule.TemplateId, LandingLegAnimation, TimeGoal, Shared.Duration, State.TimeCurrent | typed-call, content-id | KSA/KeyframeAnimationModule.cs, Core/CoreLandingAGameData.xml | missed legs or moving unrelated parts | high |
| lib/LightControls.cs, src/LightHud.cs, src/Wheel.cs, src/Commands.cs | Vehicle.LightsOn, ToggleLights, Part.FullPart.LightSwitch, PowerConsumer.LightIsActive, Modules.Get<LightModule>, TemplateData, DisableInIva, IsActive, ColorRgbReference.Value, FloatReference.Value, LightModule.UpdateRenderData | typed-call | KSA/Vehicle.cs, Part.cs, PowerConsumer.cs, LightModule.cs, ColorRgbReference.cs, Core/CoreCommandAGameData.xml, Core/CoreIVASpaceAGameData.xml | shared-template mutation, wrong grouping or brightness | high |
| src/LightHud.cs, src/Schematic.cs | Transform.PositionValue, Part.MatrixAsmb2VehicleAsmb, DisplayName, ImGui.ColorPicker3, BeginPopup | typed-call, imgui | KSA/Part.cs, LightModule.cs, Brutal.ImGuiApi/ImGui.cs | wrong origin or tint | medium |
| src/Schematic.cs | PartTree.Parts, Count, States identity during ClearAllDerivedValues, BoundingBoxVehicleAsmb, PositionVehicleAsmb, Vehicle.GetMatrixAsmb2Ego | typed-call | KSA/PartTree.cs, Part.cs, Vehicle.cs | wrong-draw | medium |
| src/Commands.cs, tests/game/scenarios | EngineController.TryGetFrom, Rocket.TryGetFrom, Parts.States, GetState, Rockets, RocketState.Throttle, default Rocket | typed-call, content-id | KSA/ModuleStateful.cs, RocketState.cs, Core/defaultvehicles/Rocket/vehicle.xml | compile, validation-error | medium |

## UI, input and lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs | StarMapMod, StarMapAllModsLoaded, StarMapUnload, IModMenuService.AddModMenuItem | lifecycle | StarMap.API, KSA/Program.cs | silent-inert | low |
| src/Wheel.cs, shared/RadialMenu | AnchorAtPointer, RadialMenuImGui.Draw, foreground icon callbacks | imgui | [Shared radial menu](shared.md#ui-radialmenu), Brutal.ImGuiApi | wrong-draw, missed clicks | medium |
| src/Mod.cs, src/Commands.cs | Program.DrawUI setter, Program.OnKey with F2, visibility of the viewport draw pass | harmony-postfix, typed-call | KSA/Program.cs | patch-install, missed clicks | medium |
| src/Mod.cs, src/DrawProbe.cs | Program.OnDrawUiViewports, direct no-argument postfix with idle return | harmony-postfix | KSA/Program.cs | patch-install, silent-inert | high |
| src/HudHandles.cs, src/VehicleHud.cs | Constants.DocumentsFolderPath, ImGui viewport work area, IsItemActivated, IsItemActive, ResizeAll, ResizeNWSE, GetScrollY | typed-call, imgui | KSA/Constants.cs, Brutal.ImGuiApi | compile, wrong-draw | medium |
| src/Mod.cs, src/Commands.cs | GameSettings.OnKeyAll, GlfwKeyEvent, Program.GetWindow, KfsTextBoxWidget.IsTyping, ImGui.GetIO | harmony-postfix | KSA/GameSettings.cs, Program.OnKey, RenderCore.Input/GlfwKeyEvent.cs | patch-install, silent-inert | high |
| src/Mod.cs | Program.OnMouseButton, GlfwMouseButton, GlfwButtonAction | harmony-prefix | KSA/Program.cs | patch-install | high |
| src/Mod.cs | Program.ControlledVehicle, IsDisposed, KittenEva, EditorFlag, DrawUI, ConsoleWindow.IsOpen, IsModalOpen, MainViewport.Mode, CameraMode.Map | typed-call | KSA/Program.cs, Vehicle.cs | compile, silent-inert | medium |
| src/VehicleHud.cs, src/EngineHud.cs, src/LightHud.cs, src/Schematic.cs | ImGui main viewport, draw lists, child clip, item hit testing, Program.MainViewport.GetCamera, Camera.EgoToScreen, ScreenSize | imgui, typed-call | Brutal.ImGuiApi, KSA/Camera.cs | compile, wrong-draw | medium |

# Watch signals

Check engine dispatch, minimum throttle, module update buffers, stage numbering, input routing, HUD scaling and camera coordinates.

# In-game acceptance

* `lights` checks Rocket switch grouping, the mixed-state toggle, the 100% master brightness default, both reset paths and linked versus capped lights at 500%, independent fill lights, 0/100/500%, color picker, resets, projection and allocation samples.
* `switches` clicks both direct toggles on a probe with ten lights and two landing legs. Check leg travel, unchanged light mount targets, no panel opening and warmed hover allocations.
* `wheel` checks dismissal, clamped positions, allocations, F2 with both panels open and blocking Shift+T while hidden.
* `hud` checks Shift+T, wheel selection, both switch targets at sequence zero, reactivation after reopening, inactive upper-stage locks, master min/max, individual and global resets, row limits and projection. Inspect the locked tooltip and whole-row outline.
* `burn` verifies cut, 50% cap and linked engines at 80%, 40% and 100% master against live rocket state with the HUD closed. Reset and disposal must restore the previous limited engine count.
* `lightLayout` checks the eight-row viewport, wheel input, compact slider and color targets, and reset across ten switches.
* `layout` exercises both handles, slider width before scaling, narrow layout persistence, reopening, right-click reset and steady-state open and closed allocation samples.

# Upgrade history

* [2026.12.16.6121](../builds/2026.12.16.6121.md) — Native throttle access, engine caps, direct HUD draw, layout persistence, cached projection and limiter cleanup. Release build, stage validation and all four live scenarios.
