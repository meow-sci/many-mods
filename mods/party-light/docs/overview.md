---
type: Mod Overview
title: Party Light overview
description: What Party Light does, how a custom ModuleStateful module is registered with KSA (XML schema, creation, simulation, rendering), why a module that skips those steps never runs, and how it was verified.
tags: [overview, party-light, modules, xml]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T03:00:00Z }
status: stable
---

# What it does

One part, **Party Light** (Lights category): the stock floodlight lamp on its own, with a surface connector on
its back. It carries one module of a type KSA does not have, `PartyLight`, written in XML as

```xml
<PartyLight R="255" G="0" B="200">
  <Consumed Watts="100" />
</PartyLight>
```

While any battery on its circuit has charge it draws `Consumed Watts` from the batteries and shines a spot light of colour
`R G B` (0 to 255) out of the lens; with empty batteries it goes dark and draws nothing. Brightness follows the
stock floodlight (100 W, intensity 10, range 3 m): intensity = W / 10, range = 0.3 x sqrt(W) metres.

Payload: `MeowSci.PartyLight.dll`, `MeowSci.PartyLight.deps.json`, `PartyLight.xml`, `mod.toml`, `LICENSE`.

# Files

| File | Role |
|---|---|
| `src/Mod.cs` | StarMap entry: applies the patches in `[StarMapBeforeMain]` |
| `src/Hooks.cs` | The four Harmony postfixes that register the module with KSA |
| `src/PartyLight.cs` | The module: XML template, creation, power use, light |
| `assets/PartyLight.xml` | The lamp subpart and the part |
| `tests/game/vehicles/party-light-test` | A stock medium battery with one Party Light, for the harness |

# A custom part module, step by step

KSA has no registry for part modules. It names every module type by hand in four places, and a type from a mod
is in none of them. A module class on its own therefore loads, compiles and never runs. Each place needs a
postfix (`src/Hooks.cs`):

1. **XML schema**: `XmlHelper.BuildAttributeOverrides` builds the `XmlArrayItem` list for
   `PartTemplate.Components` from `TemplateDataBase` subclasses in KSA.dll only. The postfix adds
   `new XmlArrayItemAttribute("PartyLight", typeof(PartyLight.Template))`. It must be patched in
   `[StarMapBeforeMain]`: content (and its serializers) loads before `ImmediateLoad`. Without it the game rejects
   the element. A module with saved state would also add an `XmlElementAttribute` for its `SaveDataBase` type to
   `PartInstance.Components`; Party Light saves nothing.
2. **Creation**: `ModuleList.CreateModules` calls `Tank.CreateComponents`, `Battery.CreateComponents`, ... by name.
   The postfix calls `PartyLight.CreateComponents`, which adds a module per `<PartyLight>` to `part.Modules`. From
   there the game's generic machinery takes over: `ModuleStateful` state lists are made per type, so
   `CreateStates`, `StatesIdx` and the updaters work with no further help.
3. **Simulation**: `VehicleUpdateState.UpdateModules` calls `Generator.UpdateModules`,
   `PowerConsumer.UpdateModules`, ... by name. It is `AggressiveInlining`, so a patch on it may never run; the
   postfix sits on `PowerConsumer.UpdateModules` (too large to inline), which puts Party Light in the power phase
   right after the stock consumers.
4. **Rendering**: `PartTree.UpdateRenderData` draws only `LightModule` lights; the postfix adds a spot light for
   each lit Party Light from the read-only state list.

The part window (`Part.DrawStateInfo` list) is hard-coded the same way; Party Light does not show there.

Power: the module holds its own `PowerManager(part)` and calls `ResourceAvailable` and `Consume` on the battery
states, as `PowerConsumer` does. It needs no `IFlowManagerHost`: `PowerManager` resolves its circuit's batteries
from `PartTree.ElectricalCircuits` on each use, and the game rebuilds circuits before the vehicle solvers
(`PartTree.FlushDirtyResourceManagers` in `Program.PrepareFrame`).

The lamp subpart is `PartyLight_Lamp`, not `CoreElectricalA_Subpart_FloodlightA`: the game data patches a stock
`<Light>` onto that subpart, which would shine white beside Party Light. `PartyLight_Lamp` reuses only its mesh,
pick mesh and material. The lamp's lens texture is emissive white in the stock material and stays white.

## Why a module without these steps never runs

A class such as `Rtg : ModuleStateful<...>` with `CreateComponents` and `UpdateModules` written like the stock
ones is only ever called by name from `ModuleList.CreateModules` and `VehicleUpdateState.UpdateModules`. Nothing
discovers it, so no instance is ever created (the constructor never runs), its `UpdateModules` is never called,
and its `DrawStateInfo` is never drawn. Adding the XML element alone only makes the template load.

# Verified

On AlexPC, KSA v2026.11.25.5949, StarMap 0.5.4, harness (2026-12-11):

- `party-light-test` spawned with 2 parts and 57 kg (52 kg battery + 5 kg lamp); the vehicle's state lists held
  a `StateList<PartyLight, ...>`.
- Lit, consuming 100 W (and 250 W with `<Consumed Watts="250" />`, read from the element); battery charge fell 354 J over 3.54 s of simulation. Once the battery was empty: unlit,
  0 W.
- At night the lamp threw a magenta (255, 0, 200) cone across the ground out of its lens, facing away from the
  battery (connector orientation right).
- Saved and reloaded the game: still lit at 100 W.

Not checked: placing the part by hand in the editor (its editor tag is `Lights`), other wattages and colours.

To repeat: `ksa-agent --mod party-light launch --build`, then `vehicle.spawn {"save": "party-light-test"}`; the
light's state is at `KSA.Program.ControlledVehicle.Parts.States._typeStatesByType.Values[i]._states[0]` for the
`i` whose `$type` is `StateList<PartyLight, ...>` (`reflect.get`).

# KSA upgrades

Re-check the four targets in `src/Hooks.cs` against `../ksa-game-assemblies/current/decomp/KSA`: the override
layout in `XmlHelper.BuildAttributeOverrides`, the `CreateModules` signature, that `PowerConsumer.UpdateModules`
is still called from `VehicleUpdateState.UpdateModules` and not inlinable, and the `PartTree.UpdateRenderData`
parameters. A patch target that is gone fails at startup with `[PartyLight] patching failed` in the log.
