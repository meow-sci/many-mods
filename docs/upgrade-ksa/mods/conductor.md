---
type: Touchpoint Map
title: Conductor game touchpoints
description: Flight engine commands, stage gates, HUD geometry and radial input.
tags: [ksa, upgrade, conductor, physics, camera, input, lifecycle]
resource: ../../../mods/conductor/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: stable
---

# Summary

Conductor adjusts individual engine commands and projects part centers into an ImGui overlay. The riskiest dependency is the solver writing fresh engine commands on every call. A missing hook aborts load and removes the patches. A changed throttle path might silently bypass limits.

# Fast path

Run `dotnet build mods/conductor/Conductor.slnx -c Release`, `dotnet run -c Release --no-build --project mods/conductor/tests/Conductor.Tests.csproj` and the [harness scenarios](../../../mods/conductor/docs/game-tests.md).

# Touchpoints

## Vehicles, parts and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| lib/EngineControls.cs, src/EngineHud.cs | Vehicle._manualControlInputs by UnsafeAccessor, ManualControlInputs.EngineThrottle, GetManualThrottle, GetMinThrottle, ControlsLockout.Create, Authority, Universe.GetSimulationSpeed, FlightComputer.BurnMode, AttitudeMode, PlannedBurnThrottle, IsThrottleGLoadLimited, ManualGLoadThrottleCap, EngineController.MinimumThrottle | field-access, typed-call | KSA/Vehicle.cs, ManualControlInputs.cs, Universe.cs, FlightComputer.cs, EngineController.cs | missing-field, control-lockout, wrong-range | high |
| src/Mod.cs, lib/EngineControls.cs | FlightComputer.CommandEngineThrottles, ref FlightComputerOutput outputs, Engines.GetModulesAndNewStates, CommandThrottle and CommandBurnTime | harmony-postfix | KSA/FlightComputer.cs, FlightComputerOutput.cs, EngineControllerState.cs, Rocket.ApplyCommand in Rocket.cs | patch-install, silent-inert | high |
| lib/EngineControls.cs, src/EngineHud.cs | Vehicle.Parts.Modules.Get<EngineController>, IsControllable, Parent.FullPart.Tree, SequenceList.ActiveSequence, EngineController.Sequence, IsActive, SetIsActive, InstanceId, TemplateId | typed-call | KSA/Vehicle.cs, PartTree.cs, SequenceList.cs, EngineController.cs, ModuleBase.cs, InputEvents.cs | compile, silent-inert | medium |
| src/Mod.cs, lib/EngineControls.cs | PartTree.Dispose and ownership of transferred engines, CommandEngineThrottles boolean result | harmony-prefix, harmony-postfix | KSA/PartTree.cs, FlightComputer.cs | patch-install, silent-inert | high |
| src/Schematic.cs | PartTree.Parts, Count, States identity during ClearAllDerivedValues, BoundingBoxVehicleAsmb, PositionVehicleAsmb, Vehicle.GetMatrixAsmb2Ego | typed-call | KSA/PartTree.cs, Part.cs, Vehicle.cs | wrong-draw | medium |
| src/Commands.cs, tests/game/scenarios | EngineController.TryGetFrom, Rocket.TryGetFrom, Parts.States, GetState, Rockets, RocketState.Throttle, default Rocket | typed-call, content-id | KSA/ModuleStateful.cs, RocketState.cs, Core/defaultvehicles/Rocket/vehicle.xml | compile, validation-error | medium |

## UI, input and lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs | StarMapMod, StarMapAllModsLoaded, StarMapUnload, IModMenuService.AddModMenuItem | lifecycle | StarMap.API, KSA/Program.cs | silent-inert | low |
| src/Mod.cs, src/DrawProbe.cs | Program.OnDrawUiViewports, direct no-argument postfix with idle return | harmony-postfix | KSA/Program.cs | patch-install, silent-inert | high |
| src/HudHandles.cs, src/EngineHud.cs | Constants.DocumentsFolderPath, ImGui viewport work area, IsItemActivated, IsItemActive, ResizeAll, ResizeNWSE, GetScrollY | typed-call, imgui | KSA/Constants.cs, Brutal.ImGuiApi | compile, wrong-draw | medium |
| src/Mod.cs, src/Commands.cs | GameSettings.OnKeyAll, GlfwKeyEvent, Program.GetWindow, KfsTextBoxWidget.IsTyping, ImGui.GetIO | harmony-postfix | KSA/GameSettings.cs, Program.OnKey, RenderCore.Input/GlfwKeyEvent.cs | patch-install, silent-inert | high |
| src/Mod.cs | Program.OnMouseButton, GlfwMouseButton, GlfwButtonAction | harmony-prefix | KSA/Program.cs | patch-install | high |
| src/Mod.cs | Program.ControlledVehicle, IsDisposed, KittenEva, EditorFlag, DrawUI, ConsoleWindow.IsOpen, IsModalOpen, MainViewport.Mode, CameraMode.Map | typed-call | KSA/Program.cs, Vehicle.cs | compile, silent-inert | medium |
| src/EngineHud.cs, src/Wheel.cs, src/Schematic.cs | ImGui main viewport, draw lists, child clip, item hit testing, Program.MainViewport.GetCamera, Camera.EgoToScreen, ScreenSize | imgui, typed-call | Brutal.ImGuiApi, KSA/Camera.cs | compile, wrong-draw | medium |

# Watch signals

Check engine dispatch, minimum throttle, module update buffers, stage numbering, input routing, HUD scaling and camera coordinates.

# In-game acceptance

* `hud` checks Alt+C, wheel selection, both switch targets, stage gates, master min/max, individual and global resets, row limits and projection. Inspect the locked tooltip and whole-row outline.
* `burn` verifies cut, 50% cap and linked engines at 80%, 40% and 100% master against live rocket state with the HUD closed. Reset and disposal must restore the previous limited engine count.
* `layout` exercises both handles, reopening, right-click reset and steady-state open and closed allocation samples.

# Upgrade history

* [2026.12.16.6121](../builds/2026.12.16.6121.md) — Native throttle access, engine caps, direct HUD draw, layout persistence, cached projection and limiter cleanup. Release build, stage validation and all three live scenarios.
