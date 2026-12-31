---
type: Touchpoint Map
title: clamps game touchpoints
description: Native placement, per-part clearance XML and rigid launch constraints depend on solver and staging order.
tags: [ksa, upgrade, clamps, physics, editor, saves, staging]
resource: ../../../mods/clamps/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: stable
---
# Summary

Clamps fits a radial tower and holds the assembly until the final release. The greatest risk is a change to solver writeback or center-of-mass conventions that permits drift under thrust. An invalid XML registration can prevent loading. Startup patch failures are logged.

# Fast path

Build mods/clamps/Clamps.slnx in Release, run mods/clamps/tests/check.py and follow the [game tests](../../../mods/clamps/docs/game-tests.md).

# Touchpoints

## Part content and inheritance

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Mod.cs | StarMapBeforeMain, StarMapAllModsLoaded, StarMapUnload, ModLibrary.Get | typed-call | StarMap.API and KSA/ModLibrary.cs | Late registration or missing hook | medium |
| assets/Clamps.xml | Clamps_HoldDown, ToSurface, PartModel, MeshView, Decoupler, Coupling, Radial, HD_Meshes, HD_Steel | content-id | Core/CoreFuelPortGameData.xml, Core/CoreCouplingAGameData.xml, KSA/Decoupler.cs | Missing model, snap or release | high |
| src/HoldDown.cs | ModuleList.CreateModules | harmony-postfix | KSA/ModuleList.cs | No module on part | high |

## Saves and system swap

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/HoldDown.cs | XmlHelper.BuildAttributeOverrides, AttributeOverrides, PartTemplate.Components, PartInstance.Components | harmony-postfix | KSA/XmlHelper.cs, PartTemplate.cs, PartInstance.cs | Unknown ClampsHoldDown or ClampsHoldDownData | high |
| src/HoldDown.cs | ModuleStateful.CreateStates, StateUpdater, GetSaveData, ApplySaveData, ModuleStateList | subclass | KSA/ModuleStateful.cs, ModuleList.cs | Offset loss or copy aliasing | medium |

## Vehicle editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/HoldDown.cs | VehicleEditor.SyncHistoryBeforeEditFor, MarkHistoryStepFor, EditingSpace, PartTree.HasUnsavedChanges | typed-call | KSA/VehicleEditor.cs | Edits fail to persist | medium |
| src/Mod.cs | Program.Editor, VehicleEditor._symmetryIndex, PartMenus, PartClicked, SequenceList.MoveModule, EngineController.IsActive | reflection-string, typed-call | KSA/VehicleEditor.cs, Part.cs, SequenceList.cs, EngineController.cs | Harness selection or telemetry fails | high |
| src/Tower.cs | PartTree.ComputeSpawnBoundingBoxAsmb, ComputeBoundingBoxAsmb | harmony-postfix | KSA/PartTree.cs, Vehicle.GetInitialKinematicStateForLocation | Wrong initial gap | high |

## Part menu and details window

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/HoldDown.cs | Part.DrawPartInfo(), Part.ShowContextMenu(Vehicle,Vehicle), IsPartWindowOpen, ImGui.SliderFloat, IsItemActivated, IsItemDeactivatedAfterEdit | harmony-postfix | KSA/Part.cs, Brutal.ImGui | Missing or duplicate sliders | high |

## Part instance rendering

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Tower.cs | PartTreeRenderData.EnsureBuilt, _builtFrame, Part.SubParts, PositionParentAsmb, Asmb2ParentAsmb, Scale, BoundingBoxVehicleAsmb | harmony-prefix | KSA/PartTreeRenderData.cs, Part.cs | Wrong tower pose or stale instances | high |

## Pad scenery and launch lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Pad.cs | Decoupler.Decouple, PartTree.Split, PartitionSymmetryLinksByTree, UpdateVehicleConfiguration, ResetStaging, RemoveSpentSequences | harmony-prefix | KSA/Decoupler.cs, Vehicle.Split, PartTree.cs | Payload separation or the remaining stages break | high |
| src/Pad.cs | Celestial.UpdateRenderData, PartTree.UpdateRenderData, GetCcf2Cce | harmony-postfix | KSA/Celestial.cs, LocationReference.cs | Towers disappear or drift | high |
| src/Pad.cs, src/HoldDown.cs | CelestialSystem.SerializeSave, DeserializeSave, DestroyAllVehicles, CelestialSystemData.GroundClutter, ClutterEcotypeSaveData | harmony-prefix, harmony-postfix | KSA/CelestialSystem.cs, XmlHelper.cs | Released scenery lost or duplicated | high |
| src/Pad.cs | Vehicle.GetInitialKinematicStateForLocation, Vehicle.CreateVehicle | harmony-postfix | KSA/VehicleEditor.cs, InputEvents.cs, Vehicle.cs | Stale towers left at launch | high |

## Physics bubble, contacts and rest

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/Anchor.cs | VehicleUpdateState.PrepareFromVehicle, Part.Connectors[0].Connection | harmony-postfix | KSA/VehicleUpdateState.cs, Part.cs | Stale hold after split | high |
| src/Anchor.cs | ConstraintSim.ReadBackFromSim, UpdateVehicleFromSim, KinematicStates.CopyToBepu | harmony-postfix | KSA/ConstraintSim.cs, KinematicStates.cs | Accumulated solver velocity | high |
| src/Anchor.cs | PhysicsBubble.IngestStepKinematicMeasurements, PhysicsStates.UpdateFromSurface, GetStatesCcf, VehicleProperties.CenterOfMassAsmb, MotionlessTime, Situation.IsOnRails, ConstraintSim.IsAnyConstrained | harmony-prefix | KSA/PhysicsBubble.cs, PhysicsStates.cs | Drift above ground or while burning | high |
| src/Anchor.cs | Vehicle.GetLaunchPadHeightAtDirCcf, Celestial.GetTerrainHeightFromDirCcf, MeanRadius | reflection-string, typed-call | KSA/Vehicle.cs, Celestial.cs | Floating feet or incorrect height | high |

# Watch signals

Inspect physics worker scheduling, readback, launch sites, part transform batching, XML caches, editor symmetry and sequence numbering.

# In-game acceptance

Run editor, staggered, two-stage, last-clamp, pad, powered, offset and save. Verify slider undo per drag, editor refit on moving an engine and scenery motion and cleanup without detached vehicles. Confirm the first release pair leaves the rocket still. Confirm continued fuel consumption and immediate free motion after the last release. Check both native XML rows and the popup.

# Upgrade history

- [2026.12.16.6121](../builds/2026.12.16.6121.md) • Initial integration. Verified Release, asset contracts, native save round trips and live sequences.
