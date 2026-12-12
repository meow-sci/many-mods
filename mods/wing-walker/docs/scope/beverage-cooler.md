---
type: Game Integration Scope
title: "Beverage Cooler game integration scope"
description: "The Beverage Cooler's native part schema, art bindings, animation, supplies and saves. Cataloged against KSA 2026.11.10.5801, re-checked against 2026.12.7.6067: the Habitat now declares `MaxMeals=\"12\"` because 5991 packs meals 10x denser."
tags: [wing-walker, scope, game-integration, beverage, cooler]
---

# Beverage Cooler

Cataloged against KSA **2026.11.10.5801**. Asset-only content loaded by Wing Walker's `mod.toml`;
there is no C# feature code, Harmony patch or runtime reflection lookup (only the harness command
`wingwalker.cooler` reads it). It shipped in unscience until 2026-12-11; the `Unscience_Cooler_*` IDs are historical
and never change. Where an older section below says unscience's tools or build, it describes that time.
[Usage](../beverage-cooler.md) · [save acceptance](../plans/BEVERAGE_COOLER.md).

| Integration | Source / native contract | Ownership and update risk |
|---|---|---|
| `BeverageCooler.xml`; StarMap `assets` | `mod.toml` (after `WingWalker.xml`, which defines the editor category); `WingWalker.csproj` copies XML, mesh, animation and 9 PNG maps | Ships in the wing-walker release; Art sources excluded. `tools/check-stage.py` verifies byte-identical runtime payloads. |
| `PartTemplate.VariantRefs`; `VariantFamilyCheck.Run` | `KSA/PartTemplate.cs`; `KSA/VariantFamilyCheck.cs` | Head `Unscience_Cooler_Red`; child `Unscience_Cooler_StainlessSteel` inherits all attributes/gameplay and differs only in render subparts. Native validator rejects gameplay/DisplayName drift. |
| `EditorTagDef` / `EditorTags` | `Wing Walker` only (`EditorTagDef` in `WingWalker.xml`, `FaceSnapBlacklist`) | Both variants inherit it from the head, so the editor lists the cooler in the mod's own category and nowhere else. Until 2026-12-11: `Unscience Supplies`, `Life Support`, `Structural`. Tags are not saved in craft. |
| `SubParts` placement keys/order | `BeverageCooler.xml`: `Body`, `Lid`, `LidCollider`, then (2026-12-11) `BodyTrim`, `BodyFoil`, `LidTrim`, `LidFoil` | Saves apply sub-part data by position, so new slots only go last. Stable immediate-child slots bind native animation and saved module matching. Both variants share exactly the same collider-only `Unscience_Cooler_LidCollision` Ref; unique cosmetic subparts contain PartModel/MeshView only. |
| `MeshAtlas`, `PartModel`, `MeshView`, `PbrMaterial` | `Meshes/BeverageCooler.glb`; `Unscience_Cooler_{BodyShell,BodyTrim,BodyFoil,LidShell,LidTrim,LidFoil,Body_VM,Lid_VM}`; `BeverageCooler_{Red,Steel,Common}_{Diffuse,Normal,ORM}.png` | Six visible meshes and two picking proxies; KSA +X forward/−Z up. Body origin at base, lid geometry relative to hinge. Picking follows animated render subparts. |
| `CoreSurfacesB_Material` / `TrussFFoilA` atlas patch | `Content/Core/CoreSurfacesBAssets.xml`; native diffuse/normal/PBR maps | BodyFoil/LidFoil line the tub and lid underside. UVs stay inside U=.495–.605/V=.39–.49, with approximately .16 UV/metre per-face mapping. Only references ship; no Core texture payload is copied. |
| `PartModelRenderer` backface culling | `KSA/PartModelRenderer.cs:197–198,673–674`: BackBit/CCW | Triangle winding determines visibility. Default two-sided Blender display hid the reversed underside; author previews now use backface culling and exported cross-product/ray/seam checks are required. |
| `TextureReference.BindImage`, `BucketType`, `SimpleVkTexture` | `KSA/TextureReference.cs:207–232`; `KSA/BucketType.cs:29–34`; `RenderCore/SimpleVkTexture.cs:260–328` | Nine 128px PNG sources retain native dimensions. BucketType groups summary statistics; allocation uses the source descriptor and only downsizes over-limit textures. Texture references bind once and are shared across cooler instances. |
| `PartModel.Get`, `ModuleBase.TemplateDataBase.Hash` | `KSA/PartModel.cs:413–445`; `KSA/ModuleBase.cs:12–26` | Process-wide render-model cache uses component Key/hash alone, ignoring owning row, mesh and material. All twelve models use globally unique keys: eight drawn (`Unscience_Cooler_{Red,Steel}{Body,Lid}Shell`, `{Body,Lid}{Trim,Foil}`) and four only the part icon draws (`{SteelBodyShell,SteelLidShell,BodyFoil,LidFoil}Icon`). Until 2026-12-11 each finish had its own trim and foil keys; none is saved. |
| `KeyframeAnimationModule.Template` / `KeyframeAnimationData.Template` | `KSA/KeyframeAnimationModule.cs`; `KSA/KeyframeAnimationData.cs`; `Animations/BeverageCooler_Lid.glb` | Head module `LidAnimation`; ShowDeployRetract=false exposes native Actuate slider. Loader selects the first GLB clip (`Actuation`), not by name. Animated Hinge ancestor at (−.19,0,−.409), unanimated Lid, LidCollider, LidTrim and LidFoil children (a lid sub-part without a node would stay behind); directly animated named child would fail binding. +100°Y over 1.2s raises the front. |
| Part icon: `ThumbnailCreator.AddPart`, `ThumbnailPart`, `ThumbnailMesh.frag`, `RaytracingMode.ShadowProxy` | `KSA.Rendering/ThumbnailCreator.cs`; `KSA.Rendering.Thumbnails/ThumbnailPart.cs`; `KSA/PartModel.cs` (`AddInstance`) | Draws the last PartModel of each sub-part at its XML rest pose, metal without reflections. Hence a sub-part per surface, non-metal `...Icon` copies the craft never draws, and lid pieces resting 70° open (`KeyframeAnimationModule.CreateComponents` poses a real part shut). [Overview](../overview.md), "Editor category and part icons". |
| `HabitatTemplate` (incl. `MaxMeals` @6067), `Habitat.ComputeFullLoad`, habitat passages | `KSA/HabitatTemplate.cs:27` @6067; `KSA/Habitat.cs:217-237` @6067; `KSA/HabitatZone.Build.cs` | Head module `Supplies`: 0.03m³ storage, `MaxMeals="12"`, zero habitable volume; native 12 meals +2 scrubbers, 7.8kg full consumables. Since 5991 `ComputeFullLoad` = min(MaxMeals, ⌊StorageVolume·0.25714284/6e-5⌋) meals, so 30 L alone would hold 128. PassesSurfaceAttachments=true permits this side, but both ends/intervening parts must pass. No custom resource, beverage simulation, water or oxygen tank. |
| `ColliderModule.Template`, `Box`, `CustomMass`, surface connector | `KSA/ColliderModule.cs`; `KSA/BoxColliderTemplate.cs`; `KSA/Part.cs` | Root hollow body: base+four walls. Shared lid box moves with animation, same mechanics across variants. SurfaceMount rotates local +X to model +Z. Empty mass 5.5kg; loaded consumable mass native. No pressure/crew passage implied by collider geometry. |
| `Part.GetSaveData`, native module saves | `KSA/Part.cs`; `KSA/KeyframeAnimationModule.cs:383–427`; `KSA/Habitat.cs:383–417` | KSA owns selected template ID, placement, supplies/debts and animation current/goal. No sidecar/state duplication. Blueprint contents follow native blueprint policy. |

## Saves

KSA's `Part.GetSaveData` stores the selected template ID and native placement; `HabitatData` stores remaining
meals/canisters, MealsOwed/WaterOwed and CanisterUsedKittenDays; `KeyframeAnimationData` stores `TimeCurrent` and
`TimeGoal`, and native ApplySaveData reapplies the partial lid pose. Stable root/module keys and the ordered `Body`,
`Lid`, `LidCollider` sub-parts (render-only slots are appended after them) preserve positional matching. Render modules emit no save data, so art, model-key and
editor-tag changes need no migration. Nothing is held by the mod to reset or replay on load.

## KSA 5949 → 6067 verification (2026-12-11)

- **Meal density (5991, data fix).** Meals pack 10x denser: `Habitat.ComputeFullLoad` now computes
  `min(MaxMeals, floor(StorageVolume * 0.25714284 / 6e-5))` (`Habitat.cs:234`), so the 30 L locker would hold 128
  meals. The new `HabitatTemplate.MaxMeals` XML attribute (`HabitatTemplate.cs:27`, default `int.MaxValue`; core
  pods use `MaxMeals="18"`/`"9"`, `CoreCommandAGameData.xml:57`, `CoreCommandBGameData.xml:27`) caps it.
  `BeverageCooler.xml` now declares `<Habitat Key="Supplies" ... MaxMeals="12">`; capacity stays 12 meals + 2 CO₂
  canisters (canisters `floor(0.03 * 26/35 / 0.0078) = 2`, unchanged) and 7.8 kg full consumables.
- **Verified:** the native checks (`CoolerNativeChecks`, now in `WingWalker.NativeTests`) against the 6067 `KSA.dll` (third-party deps from
  `KSA_EXTRA_DLL_DIRS`) passes, including 12 meals with `MaxMeals` read from the decoded template;
  `check-cooler-assets.py` passes. Existing saves keep their stored supplies (native module state); the `cooler`
  scenario confirmed in the game that a fresh cooler of either finish loads 12 meals and 2 canisters.

## KSA 5901 → 5949 verification (2026-11-25)

No change; the asset-only mod has no code seam. Every external reference in `BeverageCooler.xml` still resolves
(`CoreSurfacesB_Material` at `:35` and `:43` x4, whose `CoreSurfacesBAssets.xml:8` is unchanged; EditorTags
`Structural` and `Life Support`, `CoreEditorTagsGameData.xml:13,19`), and every schema class behind the XML
(`IVASeat`, `KeyframeAnimationModule`, `HabitatTemplate`, `Tank`/`SphericalTankTemplate`, `ColliderModule`/
`BoxColliderTemplate`, `PartModelModule`, `MeshViewModule`, `PbrMaterialReference`, `CustomMassTemplate`,
`EditorTagDefinition`) is byte-identical.
- **5944 content.** The new `Thermal` `EditorTagDef` (`CoreEditorTagsGameData.xml:12`) is added; the cooler's tags
  still append after the stock ones. Filled `BridgingAdapter*` parts gained BulkFluid connectors and cargo bays
  gained appended connectors; the cooler references neither.
- **Render path.** `PartModel.Get` (process-wide cache keyed by component Key/hash), and
  `TextureReference.BindImage` are unchanged; the only addition to `TextureReference` is internal
  `ReleaseStreamed`, which frees only streamed celestial textures on a 5916 system swap. The lid's native
  `KeyframeAnimationModule` (`KeyframeAnimationModule.cs:338-361`) writes sub-part transforms through the public
  setters, which 5939 now routes to a targeted transform rewrite (native; no mod code in the path). The cooler's
  own GLB mesh and animation payloads cannot be checked statically (the trees contain no binary payloads).

The native checks under "Validation and remaining native checks" below are unchanged. [5949 review](../../../unscience/docs/plans/KSA_5949_UPGRADE.md).

## Validation and remaining native checks

The foil-lining correction passes the full solution build with zero warnings/errors, source and
packaged surface/budget checks, distribution validation and the native twelve-model cache/variant/
animation/save harness. Exported
underside rays face the viewer, and the welded shell/foil lid has 210 paired, oppositely directed
edges. Core maps are referenced rather than shipped. In-game visual confirmation remains pending.

### Runtime asset budgets

| Exported workload | Original | Low-poly replacement |
|---|---:|---:|
| Visible triangles | 9,260 | 710 |
| Visible vertices, including attribute splits | 18,657 | 1,360 |
| Picking triangles | 9,260 | 112 |
| Picking vertices | 20,557 | 192 |
| Model GLB bytes | 1,505,588 | 82,236 |
| Texture maps | 9 × 512px | 9 × 128px |

The replacement uses low-poly visible geometry and separate coarse open-tub/lid picking proxies.
Smooth bevels and detailed hardware are omitted from the proxies; coarse exterior extent planes
preserve native part bounds. Physical collider XML, part IDs, the earlier six mesh IDs/eight render
keys, placement/module keys, native supplies and actuation are unchanged. Two foil mesh IDs and four
stateless render keys are added. Older craft resolve the new
art under the same asset references.

`tools/check-cooler-assets.py` reads actual GLB JSON accessors and binary data, validates index
ranges/attribute counts, and enforces **≤1,000 visible triangles / 2,000 exported vertices** and
**≤120 picking triangles / 192 exported vertices**. It also checks eight meshes, one indexed
triangle primitive each, baked identity nodes, visible normals/UVs/tangents, no unused accessors,
local proxy bounds enclosing each part's visible geometry, twelve globally unique cache keys
and exactly nine stable PNG names with dimensions ≤128px. `tools/check-stage.py` runs it on the
package after verifying byte equality with source. Native cache checks now cover all twelve models
and exact Core foil material bindings; variant/animation/save behavior is unchanged.

The low-poly source and packaged exports pass the budget/bounds checker and distribution validation.
The full solution builds with zero warnings/errors; the native 5801 cache, variant, animation,
supplies and save-data harness passes against the optimized assets. Blender checks cover both
finishes, the open interior and closed/half/open wireframes. In-game frame-time profiling is pending.

Native `Part.RayCastEgoSubPart` (`KSA/Part.cs:2816–2849`) passes MeshView `PositionCompare` data to
`Ray.RaycastWatertight` (`KSA/Ray.cs:207–281`), which loops over every triangle for CPU tests;
much smaller proxies reduce that scan's work.
This does not establish a particular FPS improvement or
the cause of the reported slowdown. No baseline frame-time trace established that cause. The 128px
maps have **16× fewer source texels** than the former 512px maps, with no native minimum bucket
upscaling; texture references are shared across placed coolers. Compare a fixed scene/camera/settings
before and after, including multiple cooler instances, in the linked native acceptance checks.

### Native behavior

The next in-game report exposed a see-through underside after simplification. The old lid's
underside triangles and exported normals both pointed −Z; native CCW backface culling therefore
rejected them from below. Merely checking normals or a two-sided preview could not catch it.
The repaired tub/underside use native foil meshes with explicit outward winding. The lid foil
outer loop exactly matches the shell, closing the former annular gap; no global normal-recalculation
heuristic is used to decide the winding of these nested surfaces.

`check-cooler-surfaces.py` uses actual binary positions/indices to intersect rays and compute face
normals by cross product. It requires nearest front-facing coverage, agreeing exported normals,
expected foil bindings/heights, nine floor samples, seven underside/edge samples, the exterior
bottom and four inward-facing tub walls. A one-micrometre positional weld also requires every
LidShell/LidFoil edge to have two opposite directed uses, protecting the complete seam beyond the
ray samples. This is visual geometry closure, with no change to native pressure or collider behavior.
Controlled temporary-asset checks reject a central cap whose indices and normals are flipped
together (normal agreement still passes, but the underside ray is a backface), a removed rim
triangle (open welded seam), and a foil XML binding changed to the common material.

The first in-game test confirmed actuation, but exposed an entire body rendered as the lid and
both variants red. Reused Shell/Trim keys made `PartModel.Get` return the first red body's cached
mesh/material templates for the other render definitions. The current XML uses twelve globally
unique render keys. A real-DLL regression reproduces the old cache alias, then checks exact returned
templates, model identity and expected body/lid mesh plus red/steel/common/Core foil refs for all
twelve components. The earlier parser/GLB/serialization checks did not exercise this cache.
Restart KSA after updating; in-game visual retest remains pending. Static render-key changes add no
saved state or migration: existing template IDs, placement slots, supplies and animation keys stay
stable, and PartModelModule has no native save payload.

The full solution builds against CURRENT 5801 DLLs with **0 warnings and 0 errors**; the fresh
Unscience distribution passes `scripts/check-dist.py`, including byte-identical XML, GLB and PNG
payloads and exclusion of editable Art. This host used existing restored dependencies with
`dotnet build ksa-mod-experiments.slnx --no-restore --disable-build-servers -m:1
-p:UseSharedCompilation=false`, explicit CURRENT `KSAFolder` and a temporary `SelectedDistModDir`.
Static GLB inspection confirms six one-primitive meshes, identity node transforms, finite bounds
and visible mesh normals/UVs/tangents.

Supply access also follows `Vehicle.TransferSupplies` (shared zone plus an able crew carrier)
and `KittenEva.CheckCarry` (life support on, suitable EVA cargo, healthy kitten, storage within
2 m). Exterior storage can be retrieved by EVA without a cabin passage; no custom access bypass
is added.

`CoolerNativeChecks` ([README](../../tests/WingWalker.NativeTests/README.md)) uses the actual
game prepass (last run against 6067), strict content deserializer and native VariantFamilyCheck. It verifies
inherited mechanics/stable slot order, rejects a changed variant DisplayName, a unique mechanical subpart or
different Habitat capacity, computes 12 meals+2 scrubbers (with `MaxMeals` read from the decoded template since
6067), and round-trips both variant IDs, distinct depleted
supplies, fractional consumption and partially opening/closing lid data through native PartInstance
XML overrides. It imports the actual animation GLB and samples both lid slots closed, halfway and
fully open, checking rotation and a fixed hinge. These CPU checks do not initialize a renderer, build a live habitat zone, reconstruct
a whole world or exercise contact solving. Native editor appearance, material thumbnails/variants,
lid picking/collisions, accessible supplies and repeated save/load/blueprints remain pending.

On an upstream update, rerun the native parser/variant checks, inspect module serialization and
animation node-binding semantics, then perform the linked save and physical acceptance checks.
