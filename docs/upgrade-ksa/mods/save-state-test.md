---
type: Touchpoint Map
title: save-state-test game touchpoints
description: The probe relies on early XML registration and KSA module dispatch.
tags: [ksa, upgrade, save-state-test, editor, saves]
resource: ../../../mods/save-state-test/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
status: stable
---
# Summary

A probe stores a channel in native module state. Early serializer construction is the main risk. A stale type map can reject the element or lose its value.

# Fast path

Build `mods/save-state-test/SaveStateTest.slnx` in Release. Run [channels and the XML checks](../../../mods/save-state-test/docs/game-tests.md).

# Touchpoints

## Part content and inheritance

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| assets/SaveStateTest.xml, tests/game/scenarios/channels.json | CoreCommandC_Prefab_ProbeCoreSmallA, _connector43, _connector44 | content-id | Core/CoreCommandCAssets.xml, Core/CoreCommandCGameData.xml | validation-error | high |
| src/ModEntry.cs | StarMapBeforeMain, StarMapUnload | lifecycle | StarMap.API, KSA/Program.cs | patch-install | medium |
| src/ModEntry.cs | ModuleList.CreateModules, Part.Modules.Add | harmony-postfix | KSA/ModuleList.cs, KSA/Part.cs | silent-inert | high |

## Saves and system swap

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/ModEntry.cs | XmlHelper.BuildAttributeOverrides, AttributeOverrides, PartTemplate.Components, PartInstance.Components | harmony-postfix | KSA/XmlHelper.cs, KSA/VehicleSaves.cs, KSA/GameSaves.cs | save-format | high |
| src/ChannelModule.cs | ModuleStateful.CreateStates, StateList, StateUpdater, ModuleBase.GetSaveData, ApplySaveData, TemplateDataBase, SaveDataBase | subclass | KSA/ModuleStateful.cs, KSA/ModuleBase.cs, KSA/ModuleList.cs, KSA/Part.cs | save-format | medium |

## Vehicle editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| src/ModEntry.cs | Part.DrawPartInfo, Part.ShowContextMenu, IsPartWindowOpen, ImGuiHelper.BeginColumns/EndColumns, ImGui.Combo | harmony-postfix | KSA/Part.cs, KSA/VehicleEditor.cs, KSA/ImGuiHelper.cs | wrong-draw | high |
| src/ChannelModule.cs | VehicleEditor.SyncHistoryBeforeEditFor, MarkHistoryStepFor, EditingSpace, UnattachedPartTrees, PartTree.HasUnsavedChanges | typed-call | KSA/VehicleEditor.cs, KSA/PartTree.cs | silent-inert | medium |
| src/AgentCommands.cs | Program.Editor, ControlledVehicle.Parts, PartMenus, Part.PartClicked | typed-call | KSA/Program.cs, KSA/PartMenu.cs, KSA/Part.cs | compile | medium |

# Watch signals

Check changes in module creation, XML overrides, serializer timing, editor history, part menus and probe inheritance.

# In-game acceptance

Run **channels** for independent values across undo, design reload, launch and game reload. Inspect one Channel row in editor, popup and pinned details. Restart and load SST-Flight.

# Upgrade history

- [6121](../builds/2026.12.16.6121.md) • Initial Release build, staged asset check, live round trips, XML inspection and restart.
