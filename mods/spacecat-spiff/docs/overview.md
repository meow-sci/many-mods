---
type: Mod Overview
title: Spacecat Spiff overview
description: What the mod does, its source map, how it starts under StarMap, the patch groups and the frame hook, and how to build and check it.
tags: [overview, spacecat-spiff]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T17:00:00Z }
status: stable
---

# What it does

An EVA kitten gets four attachment nodes inside its body and, on one button press, a hidden tank and two gimballed
foot rockets on them. In **Spacecat Spiff mode** the kitten is simulated as a rigid vessel (vessel physics, vessel
input, the flight computer, the vessel HUD) instead of a walking character. Player documentation:
[../README.md](../README.md). Its code started from unscience's Iron Man submod.

# Source map

| Path | What |
|---|---|
| `src/Mod.cs` | StarMap entry: patches after all mods load, the Mods menu item (`IModMenuService`), per-frame update (`StarMapAfterOnFrame`), window (`StarMapAfterGui`), unload. |
| `src/Patcher.cs` | Harmony owner `MeowSci.SpacecatSpiff`: `SpiffFrameHook` then `SpiffPatches`. |
| `src/SpiffController.cs` | Which kittens are configured (have nodes) and enabled (Spacecat Spiff mode); every change is queued to the frame hook. Enable/Disable, EVA settings snapshot, editor opening, teardown. |
| `src/SpiffController.Actions.cs` | The player actions (Transmogrify Now, Transmogrify in Editor, Back to EVA, engines), button enablement and hints, the stability assist, restoring the mode after a load. |
| `src/Ui/SpiffWindow.cs` | The console-style window ([design](design-ux.md)). |
| `src/Game/SpiffFitting.cs` | Attaches the default parts to the nodes on the live kitten (editor stack-mating math), sizes the rockets for the local gravity, fills the tank; strips them again. |
| `src/Game/SpiffTelemetry.cs` | Mass, centre of mass and thrust, inertia, TWR, rates, tilt, gimbal angle (window and harness). |
| `src/Game/SpiffFrameHook.cs` | Main-thread queue drained by a prefix on `Universe.ExecuteNextVehicleSolvers`, between physics steps. |
| `src/Game/SpiffThugLife.cs` | The Thug Life toggle: this mod's copy of `shared/ThugLife` (manager, render postfix, `KittenGlassesToggle`), slides advanced with real time after every frame, cleared on world change and unload ([design](design-ux.md#thug-life)). |
| `src/Game/AgentCommands.cs` | `spiff.*` harness commands ([game tests](game-tests.md)). |
| `src/Core/` | Nodes (`SpiffConnectors`, `SpiffLayout`), their save record (`SpiffAnchorModule`, `SpiffConnectorData`, `SpiffModeStore`, `SpiffModeRecord`), EVA/flight settings snapshots, unload conversion, `SaveJson`/`VehicleProvider` (small helpers, this mod's own copies). |
| `src/Patches/` | The Harmony patch groups, installed together by `SpiffPatches` (all or none). |
| `assets/SpacecatSpiff.xml` | Editor tag, foot rocket and tummy tank from stock meshes ([parts](parts-and-tuning.md)). |
| `tests/` | Game-free test projects and `tests/game/` scenarios and the `spiff-pod` design ([game tests](game-tests.md)). |
| `tools/check-stage.py`, `tools/twr.py` | Payload and XML/code consistency check; TWR table. |

# Patch groups

`SpiffPatches.Apply` installs these transactionally; if one fails, all are removed and the buttons say so:

* **Connectors and saves** (`SpiffConnectorPatches`, `SpiffAnchorSerializers`, `SpiffStaleConnectorGuard`): per-kitten nodes
  restored in the private `Part` constructor before connection indices are rebuilt, the anchor record in
  `PartInstance.Components`, the world and blueprint serializers, and the 5866 stale-connector pass.
* **Flight** (`SpiffFlightPatches`, `SpiffRenderPatches`): enabled kittens are prepared as vessels (`IsKitten` false
  in the worker snapshot) and take vessel input; equipment is drawn before the part batch upload, skipping the
  kitten's own reflection probe (KSA 6016).
* **Air** (`SpiffAeroPatches`): air drag slows an enabled kitten but does not turn it, so RATE holds and Upright works at
  speed ([why](parts-and-tuning.md#why-it-flies-stably)).
* **Flight computer and orientation** (`SpiffFlightComputerPatches`, `SpiffControlFramePatches`, `SpiffNavballPatches`,
  `SpiffRcsOrientationPatches`, `SpiffTeleportPatches`): vessel gauges (`GaugeCanvas.IsVisibleIn`; `IsVisibleInAll` on 6067),
  a head-up control frame, the navball thrust marker, backpack RCS remapped to that frame, head-up surface teleport.
* **Editor** (`SpiffEditorPatches`, `SpiffEditorOrientationPatches`): the kitten is drawn and protected in the vehicle
  editor (no delete, grab, copy or re-root), upright camera.

Hooks for editing act on *configured* kittens; physics, air, input, HUD, control frame, navball and RCS hooks act on
*enabled* kittens only. Every exact game target is in the
[touchpoint map](../../../docs/upgrade-ksa/mods/spacecat-spiff.md).

# Frame hook

Mode changes, fitting parts and flight-computer changes touch part trees and state that physics workers read (and
the worker copies the flight computer back after each step, overwriting changes made elsewhere). This mod prefixes
`Universe.ExecuteNextVehicleSolvers` (as floaty-mcfloatface does), joins
the cloth and orbit/performance workers dispatched just before, and drains its queue. One change is queued at a
time (`IsPending`); the buttons are disabled meanwhile.

# Build and check

See [../AGENTS.md](../AGENTS.md#checks). The Release build stages `artifacts/stage/spacecat-spiff/`: `mod.toml`,
`LICENSE`, `MeowSci.SpacecatSpiff.dll` and its `deps.json`, and `SpacecatSpiff.xml`. No shared or other mod's
assembly ships: `shared/ThugLife` is compiled into the mod's own DLL.
