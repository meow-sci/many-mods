---
type: Touchpoint Map
title: ooo-electrics game touchpoints
description: Native LED parts depend on the stock light switch, the emissive texture mask and the aiming clips that carry the beams with their heads.
tags: [ksa, upgrade, ooo-electrics, parts, content, lights, renderer]
resource: ../../../mods/ooo-electrics/
verified_build: 2026.12.16.6121
verified_how: [compile, asset-checks, in-game]
generated: { by: codex, at: 2026-12-17T18:21:00Z }
status: stable
---

# Summary

Out of Power Systems ships fifteen physical parts as native XML and assets. Changes to the content schema can hide parts
or break placement. Changes to the switch, emissive mask or animation lookup can leave a glowing lens or
a moving lamp whose beam points the wrong way.

# Fast path

```sh
dotnet build mods/ooo-electrics/OutOfPowerSystems.slnx -c Release
python3 mods/ooo-electrics/tools/check-parts.py artifacts/stage/ooo-electrics
P=../ksa-game-assemblies_prev/current; N=../ksa-game-assemblies/current
for f in LightModule PowerConsumer KeyframeAnimationData KeyframeAnimationModule PartTreeRenderData; do
  cmp -s "$P/decomp/KSA/$f.cs" "$N/decomp/KSA/$f.cs" || echo "changed $f"
done
diff "$P/Content/Core/CoreElectricalAGameData.xml" "$N/Content/Core/CoreElectricalAGameData.xml"
harness/ksa-agent --mod ooo-electrics --instance rl-stock setup
harness/ksa-agent --mod ooo-electrics --instance rl-stock launch --build
harness/ksa-agent --mod ooo-electrics --instance rl-stock run modular-lights
harness/ksa-agent --mod ooo-electrics --instance rl-stock run stock-lights
harness/ksa-agent --mod ooo-electrics --instance rl-stock run marker-night
harness/ksa-agent --mod ooo-electrics --instance rl-stock stop
harness/ksa-agent --mod ooo-electrics --instance rl-colors setup
harness/ksa-agent --mod ooo-electrics --instance rl-colors launch
harness/ksa-agent --mod ooo-electrics --instance rl-colors run marker-colors
harness/ksa-agent --mod ooo-electrics --instance rl-colors stop
```

Follow the [game tests](../../../mods/ooo-electrics/docs/game-tests.md) for the optional OutOfOptions and ooo-launch-complex run
and direct KSA launch.

# Touchpoints

## Vehicles, parts and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `mod.toml` | `assets` lists `RoverLights.xml`, paths relative to the mod folder | lifecycle | `KSA/ContentLoader.cs:ReadAssetFiles`, `KSA/Mod.cs:GetPath`, `KSA/GameContentTags.cs` | silent-inert | medium |
| `assets/RoverLights.xml` | `Part`, `SubPart`, `PartModel`, `MeshView`, `CustomMass` with `MassSpecificInertia` | xml-schema | `KSA/PartTemplate.cs`, `KSA/SubPartTemplate.cs`, `KSA/PartModelModule.cs`, `KSA/MeshViewModule.cs`, `KSA/CustomMassTemplate.cs` | validation-error | high |
| `assets/Meshes/` | `MeshAtlas` registers GLB mesh names. `HostOnly` retains the shared prototype `*_Collision` meshes for `Collider` / `ConvexHull` | xml-schema | `KSA/MeshAtlasFileReference.cs:GetMeshId`, `KSA/ColliderModule.cs`, `KSA/ConvexHullColliderTemplate.cs` | validation-error | high |
| `assets/RoverLights.xml` | The five aimable fixtures share one projector PartModel key and geometry, with separate native beam wrappers. They share rear cooling cassette and spacer templates and link the same bracket and pivot SubPart templates twice. One shared solid hex-head bolt template and PartModel is placed at 124 uniform-scale transforms, with a separate OOPS placard PartModel on each of the 21 projectors. The five 250 mm marker strips share a housing, MeshView, hull and lens mesh, with separate material and PartModel keys for each tinted lens. Each stationary Base wrapper carries a Collider and no PartModel. The five round buttons share a housing, MeshView, guard and lens mesh, with separate material/PartModel keys for each tinted lens. | xml-schema | `KSA/PartModel.cs:Get`, `KSA/PartModelModule.cs:CreateComponents`, `KSA/MeshViewModule.cs`, `KSA/ColliderModule.cs` | wrong-draw | high |
| `assets/RoverLights.xml` | `PowerConsumer.LightSwitch`, `Consumed W`, `Part.ResolveLightSwitch`, `Part.IsLightSwitchedOff` | xml-schema | `KSA/PowerConsumer.cs`, `KSA/Part.cs`, `Content/Core/CoreElectricalAGameData.xml` | silent-inert | high |
| `assets/RoverLights.xml` | `Light` types `Spot` and `Point`, local +X rotated for spotlights in the owning subpart, range, intensity, colour and cone angles | xml-schema | `KSA/LightModule.cs:UpdateRenderData`, `Content/Core/CoreElectricalAGameData.xml` | wrong-draw | high |
| `assets/Animations/` | `KeyframeAnimationModule`, animated Hinge with directly named `Head`/`Cooler` children for the spot and numbered `HeadNN`, `CoolerNN` and `SpacerNN` children for bars, `PlateNN` and `BoltHeadNNPlateNN` for moving placards and hex-head bolts, `PartLookup` by subpart key; five quarter-turn quaternion keys across two seconds prevent shortest-path endpoint collapse | xml-schema | `KSA/KeyframeAnimationData.cs:DoLoad`, `KSA/KeyframeAnimationModule.cs:ApplyAnimationTransforms` | silent-inert | high |
| `tests/game/scenarios/stock-lights.json` | `CoreStructuralA_Prefab_StrutCubeNode1W1WA` (`_connector157`, `_connector159`), `CoreElectricalA_Prefab_InlineBattery2WBankV1A` (`_connector15`) and `CoreStructuralA_Prefab_PanelFA` (`_connector71`) | content-id | `Content/Core/CoreStructuralAAssets.xml`, `Content/Core/CoreElectricalAAssets.xml` | validation-error in fixture | low |
| `tests/game/scenarios/` | `ControlledVehicle.Parts.PowerConsumers._modules` / `_states`, `NumModules`, `SetLightIsActive`, `Consumed._value`, `Modules._typeListsByType`, `LightModule.IsActive`, `Template.ColorRgb.R/G/B`, `Parent.FullPart.Template.Id`, `KeyframeAnimationModule.TimeGoal`, `Parent._subParts[index].Template.Id`, `Parent._subParts[index].Asmb2ParentAsmb.X/Y/Z/W`, `PositionParentAsmb.X/Y/Z`, `Scale.X/Y/Z`, `Template.Transform.RotationValue`, `Brutal.Numerics.doubleQuat.Multiply`, `Brutal.Numerics.double3.Transform` | reflection-string | `KSA/PartTree.cs`, `KSA/ModuleList.cs`, `KSA/ModuleStateful.cs`, `KSA/Part.cs`, `KSA/PowerConsumer.cs`, `KSA/LightModule.cs` | validation-error in scenario | low |

## Crew, IVA and editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/RoverLights.xml` | `EditorTag Ref="Lights"` | content-id | `Content/Core/CoreEditorTagsGameData.xml`, `KSA/PartTemplate.cs` | silent-inert | high |
| `assets/RoverLights.xml` | Separate `ToSurface` and node connectors, root and face snap rules | xml-schema | `KSA/VehicleEditor.cs:IsAllowedAsRootPart`, `ResolveStack`, `ConnectToSurfaceConnector`, `KSA/Part.cs` | silent-inert | high |

## Renderer

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/Textures/` | `PbrMaterial` channels `Diffuse`, `Normal`, `AoRoughMetal`, `Emissive`. Each family of five round or strip marker materials references distinct diffuse maps and its three shared lens maps. KTX2 sidecars set `scblockformatfamily` | xml-schema | `KSA/PbrMaterialReference.cs`, `KSA/TextureReference.cs:ReadAsset`, `KSA/TextureManifest.cs` | wrong-draw | high |
| `assets/Textures/*_Emissive.ktx2` | Red channel supplies the white emission mask. State bit 6 suppresses it when switched off | pipeline-format | `KSA/PartTreeRenderData.cs:ComputeOwnerDynamicState`, `Content/Core/Shaders/Mesh/MeshNormalIndirect.frag` | wrong-draw | high |

## UI, input and lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/RoverLights.xml` | Stock Light Switch and Actuate controls, `TimeGoal / Shared.Duration` slider | xml-schema | `KSA/PowerConsumer.cs:DrawStateInfo`, `KSA/KeyframeAnimationModule.cs:ShowContextMenu` | silent-inert | medium |

# Watch signals

Check changes to electrical parts, editor tags, hull filtering, texture transcoding, emissive materials,
spotlights and subpart animation. Compare the stock lamps in `Content/Core/CoreElectricalA*.xml`.

# In-game acceptance

The owner approved the fifteen-part revision. The six native harness scenarios below and in the [test guide](../../../mods/ooo-electrics/docs/game-tests.md) passed on the consolidated branch.

* `stock-lights` seats all ten fixed marker fixtures on one powered assembly. Check native consumer and point-light ownership, both shared lens families, RGB, range and intensity, 1 W strip and 0.6 W round ratings, independent strip switching and zero draw when off.
* `modular-lights` seats all five modular variants on separate rows. Check five consumers and actuators, 21 native beams, one active assembly at a time, common templates, hex-head bolt scales and fixed/moving poses, continuous-sweep endpoint and quadrant poses and actual beam direction in part space when aimed.
* `marker-colors` seats all five round variants together. Check five consumers, the matching colored emitters,
  independent switches and the lens colors in the daylight and night captures.
* `ooo-electrics` with OutOfOptions and ooo-launch-complex checks a Dune Runner. Compare night screenshots for beam width, direction
  and marker visibility.
* In a clean base game, confirm the editor category and stock controls without a loader.

# Upgrade history

* **2026.12.16.6121** (from 2026.12.7.6067, 2026-12-24): nothing to change in the mod. All seven scenarios passed in the game.
* 2026.12.7.6067 (2026-12-20) — The common 250 mm strip uses one chamfered casting with integral lens and fastener
  seats. Dedicated projector casing weathering uses a shared atlas patch. Deterministic export, all seven measured
  blueprints, the full 5.18 mm aiming clearance check, Release stage/archive checks, and all seven offline
  scenario schema checks passed. Following approval, 9,199 live scenario steps passed with zero failures.

* 2026.12.7.6067 (2026-12-20) — Refined the common head and bracket to two directly mating chamfered housings and
  one straight-taper bracket casting. The verified assembly envelope and optical pitch are unchanged. Deterministic
  export and drawing regeneration, continuous 5.18 mm clearance, Release stage/archive and all seven offline
  scenario schema checks passed. Live KSA acceptance awaits approval of the current design.

* 2026.12.7.6067 (2026-12-20) — The fifteen-part export with a common 250 mm five-color marker strip family,
  82 solid 304 stainless hex-head bolts and revised casing textures passed deterministic export, asset checks,
  6.55 mm clearance for every continuous aiming sweep, Release stage/archive checks and all seven offline
  scenario schema checks. Live KSA acceptance awaits approval of the current design.

* 2026.12.7.6067 (2026-12-20) — The clean-face modular family with 80 shared socket bolts and plain spacer passed
  all 7,855 `modular-lights` live steps, deterministic export and archive checks. Continuous rotation cleared the
  mounting plane and stationary bracket feet by at least 7.91 mm on every assembly. The previous 316-step `stock-lights`,
  161-step `marker-colors` and 16-step `marker-night` scenarios cover the byte-identical fixed part definitions and mesh payloads.

* 2026.12.7.6067 (2026-12-20) — The modular family with five sizes, common projectors/coolers/spacers and
  164 linked socket bolts passed deterministic export, Release archive, 2.72 mm minimum continuous
  sweep clearance and all 12,391 `modular-lights` live steps. The final sole-plate simplification preserves
  the complete native XML and five animation GLBs byte for byte.

* 2026.12.7.6067 (2026-12-20) — The thirteen-part revision with shared aiming brackets, pivots, guard-only collision
  wrappers, five round lens material variants and 2700 K white beams passed the Release and archive checks, full
  Blender rotation clearance, the 547-step `stock-lights` scenario, the 161-step `marker-colors` scenario, and the
  16-step `marker-night` scenario in an isolated game. A loader-free run of Core and Out of Power
  Systems loaded all 16 BC5/BC7 KTX2 maps, completed initialization and exited with code zero. The
  known master-server DNS failure was logged after initialization.

* 2026.12.7.6067 (2026-12-20) — Shared native model atlas, common projector and button housing passed Release stage
  and archive checks. `stock-lights` passed all 467 steps, including the poses of both twin projector children at
  every aim position. The 16-step `marker-night` also passed. The isolated game exited normally without log warnings
  or errors. A separate native run with Core and Out of Power Systems only loaded all eight expected textures,
  completed initialization without content errors and exited normally.
* 2026.12.7.6067 (2026-12-18) — Out of Power Systems' renamed package passed its Release stage and archive checks and all
  ten parts passed `stock-lights` both alone and with OutOfOptions. All three mods passed `ooo-electrics` and `catman-lights`.
  A direct KSA launch with only Core and Out of Power Systems loaded all eight native textures and completed initialization.
* [2026.12.7.6067](../builds/2026.12.7.6067.md) — Added on this build. Release stage and archive checks
  passed. The harness passed `stock-lights` with all ten parts. A direct launch without StarMap loaded
  the ZIP in a clean profile and completed initialization without content errors.
