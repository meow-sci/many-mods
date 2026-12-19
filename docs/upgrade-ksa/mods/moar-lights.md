---
type: Touchpoint Map
title: moar-lights game touchpoints
description: Native LED parts depend on the stock light switch, the emissive texture mask and the aiming clips that carry the beams with their heads.
tags: [ksa, upgrade, moar-lights, parts, content, lights, renderer]
resource: ../../../mods/moar-lights/
verified_build: 2026.12.7.6067
verified_how: [compile, in-game]
generated: { by: codex, at: 2026-12-17T18:21:00Z }
status: stable
---

# Summary

Moar Lights ships ten physical parts as native XML and assets. Changes to the content schema can hide parts
or break placement. Changes to the switch, emissive mask or animation lookup can leave a glowing lens or
a moving lamp whose beam points the wrong way.

# Fast path

```sh
dotnet build mods/moar-lights/MoarLights.slnx -c Release
python3 mods/moar-lights/tools/check-parts.py artifacts/stage/moar-lights
P=../ksa-game-assemblies_prev/current; N=../ksa-game-assemblies/current
for f in LightModule PowerConsumer KeyframeAnimationData KeyframeAnimationModule PartTreeRenderData; do
  cmp -s "$P/decomp/KSA/$f.cs" "$N/decomp/KSA/$f.cs" || echo "changed $f"
done
diff "$P/Content/Core/CoreElectricalAGameData.xml" "$N/Content/Core/CoreElectricalAGameData.xml"
harness/ksa-agent --mod moar-lights --instance rl-stock launch --build
harness/ksa-agent --mod moar-lights --instance rl-stock run stock-lights
harness/ksa-agent --mod moar-lights --instance rl-stock stop
```

Follow the [game tests](../../../mods/moar-lights/docs/game-tests.md) for the optional Zoomies and pre-game run
and direct KSA launch.

# Touchpoints

## Vehicles, parts and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `mod.toml` | `assets` lists `RoverLights.xml`, paths relative to the mod folder | lifecycle | `KSA/ContentLoader.cs:ReadAssetFiles`, `KSA/Mod.cs:GetPath`, `KSA/GameContentTags.cs` | silent-inert | medium |
| `assets/RoverLights.xml` | `Part`, `SubPart`, `PartModel`, `MeshView`, `CustomMass` with `MassSpecificInertia` | xml-schema | `KSA/PartTemplate.cs`, `KSA/SubPartTemplate.cs`, `KSA/PartModelModule.cs`, `KSA/MeshViewModule.cs`, `KSA/CustomMassTemplate.cs` | validation-error | high |
| `assets/Meshes/` | `MeshAtlas` registers GLB mesh names. `HostOnly` retains `_ColMesh_*` for `Collider` / `ConvexHull` | xml-schema | `KSA/MeshAtlasFileReference.cs:GetMeshId`, `KSA/ColliderModule.cs`, `KSA/ConvexHullColliderTemplate.cs` | validation-error | high |
| `assets/RoverLights.xml` | `PowerConsumer.LightSwitch`, `Consumed W`, `Part.ResolveLightSwitch`, `Part.IsLightSwitchedOff` | xml-schema | `KSA/PowerConsumer.cs`, `KSA/Part.cs`, `Content/Core/CoreElectricalAGameData.xml` | silent-inert | high |
| `assets/RoverLights.xml` | `Light` types `Spot` and `Point`, local +X rotated for spotlights in the owning subpart, range, intensity, colour and cone angles | xml-schema | `KSA/LightModule.cs:UpdateRenderData`, `Content/Core/CoreElectricalAGameData.xml` | wrong-draw | high |
| `assets/Animations/` | `KeyframeAnimationModule`, animated parent and named child `Head`, `PartLookup` by subpart key; five quarter-turn quaternion keys across two seconds prevent shortest-path endpoint collapse | xml-schema | `KSA/KeyframeAnimationData.cs:DoLoad`, `KSA/KeyframeAnimationModule.cs:ApplyAnimationTransforms` | silent-inert | high |
| `tests/game/scenarios/stock-lights.json` | `CoreStructuralA_Prefab_StrutCubeNode1W1WA` (`_connector157`, `_connector159`), `CoreElectricalA_Prefab_InlineBattery2WBankV1A` (`_connector15`) and `CoreStructuralA_Prefab_PanelFA` (`_connector71`) | content-id | `Content/Core/CoreStructuralAAssets.xml`, `Content/Core/CoreElectricalAAssets.xml` | validation-error in fixture | low |
| `tests/game/scenarios/` | `ControlledVehicle.Parts.PowerConsumers._modules` / `_states`, `SetLightIsActive`, `Consumed._value`, `Modules._typeListsByType`, `LightModule.IsActive`, `KeyframeAnimationModule.TimeGoal`, `Parent._subParts[1].Asmb2ParentAsmb.Y/W` | reflection-string | `KSA/PartTree.cs`, `KSA/ModuleList.cs`, `KSA/ModuleStateful.cs`, `KSA/Part.cs`, `KSA/PowerConsumer.cs` | validation-error in scenario | low |

## Crew, IVA and editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/RoverLights.xml` | `EditorTag Ref="Lights"` | content-id | `Content/Core/CoreEditorTagsGameData.xml`, `KSA/PartTemplate.cs` | silent-inert | high |
| `assets/RoverLights.xml` | Separate `ToSurface` and node connectors, root and face snap rules | xml-schema | `KSA/VehicleEditor.cs:IsAllowedAsRootPart`, `ResolveStack`, `ConnectToSurfaceConnector`, `KSA/Part.cs` | silent-inert | high |

## Renderer

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/Textures/` | `PbrMaterial` channels `Diffuse`, `Normal`, `AoRoughMetal`, `Emissive`. KTX2 sidecars set `scblockformatfamily` | xml-schema | `KSA/PbrMaterialReference.cs`, `KSA/TextureReference.cs:ReadAsset`, `KSA/TextureManifest.cs` | wrong-draw | high |
| `assets/Textures/*_Emissive.ktx2` | Red channel supplies the white emission mask. State bit 6 suppresses it when switched off | pipeline-format | `KSA/PartTreeRenderData.cs:ComputeOwnerDynamicState`, `Content/Core/Shaders/Mesh/MeshNormalIndirect.frag` | wrong-draw | high |

## UI, input and lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/RoverLights.xml` | Stock Light Switch and Actuate controls, `TimeGoal / Shared.Duration` slider | xml-schema | `KSA/PowerConsumer.cs:DrawStateInfo`, `KSA/KeyframeAnimationModule.cs:ShowContextMenu` | silent-inert | medium |

# Watch signals

Check changes to electrical parts, editor tags, hull filtering, texture transcoding, emissive materials,
spotlights and subpart animation. Compare the stock lamps in `Content/Core/CoreElectricalA*.xml`.

# In-game acceptance

* `stock-lights` seats all ten fixtures on one powered assembly. Check ten consumers, eight beams, four
  heads at each aim position and zero draw when off.
* `moar-lights` with Zoomies and pre-game checks a Dune Runner. Compare night screenshots for beam width, direction
  and marker visibility.
* In a clean base game, confirm the editor category and stock controls without a loader.

# Upgrade history

* 2026.12.7.6067 (2026-12-18) — Moar Lights' renamed package passed its Release stage and archive checks and all
  ten parts passed `stock-lights` both alone and with Zoomies. All three mods passed `moar-lights` and `catman-lights`.
  A direct KSA launch with only Core and Moar Lights loaded all eight native textures and completed initialization.
* [2026.12.7.6067](../builds/2026.12.7.6067.md) — Added on this build. Release stage and archive checks
  passed. The harness passed `stock-lights` with all ten parts. A direct launch without StarMap loaded
  the ZIP in a clean profile and completed initialization without content errors.
