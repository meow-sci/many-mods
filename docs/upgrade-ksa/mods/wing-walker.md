---
type: Touchpoint Map
title: wing-walker game touchpoints
description: Wing Walker adds two native external crew parts and the Beverage Cooler supplies part (XML) and six Harmony patches that render riders of non-controlled and editor craft, pose them (helmet, standing idle) and keep editor copies from duplicating crew; its riskiest seam is the exact-signature patch set on IVASeat/KittenRenderable, where one missing overload rolls back every patch.
tags: [ksa, upgrade, wing-walker, renderer, iva, crew, eva, parts, editor, content, lifecycle]
resource: ../../../mods/wing-walker/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T15:30:00Z }
status: stable
---

# Summary

Wing Walker ships `WingWalker.xml` (parts `Unscience_WingWalker_Seated` / `_Standing`, each with a native
`IVASeat`, `EVADoor`, `Habitat`, `Control`, two tanks and box colliders) and `MeowSci.WingWalkerLib.dll`, whose
Harmony patches submit native `KittenRenderable`s for external seats on vessels the game does not draw crew for
(non-controlled craft, editor trees), force helmet and helmet ears, swap the standing mount to the ground idle,
raise the standing model origin, and unassign external crew before editor selection, grab, gizmo and copy.
It also ships `BeverageCooler.xml` (`Unscience_Cooler_Red` / `_StainlessSteel`, from unscience since 2026-12-11), an
asset-only supplies locker with an animated lid. KSA owns all saved state; there is no sidecar.

Failure modes: `WingWalkerPatches.Apply` (through `shared/ExternalCrew`, see [shared](shared.md); OutOfOptions uses the same module) resolves every target with an exact `Type[]` and five private
`KittenRenderable` fields by name and type, and any miss throws, rolls back every patch and logs the error (the
info window footer then warns "Crew visibility support is unavailable"). So a signature change fails closed for the whole
mod, never partially. What fails silently is semantic: render-pass ordering or viewport rules (missing, duplicate
or wrongly lit riders), animation-selector changes (standing riders sit), seat-data capture order in the editor
(duplicated crew names) and life-support formulas (seat supplies). Riskiest seam: the `IVASeat.UpdateSeatedRenderable`
/ `SuperMeshRenderSystem.ClearBuckets` pair, which re-implements native `Vehicle.UpdateSeatedCrewRenderData` for other
vessels and must copy its viewport rules and arguments.

No GLSL, pipelines, descriptor sets, render targets or struct layouts: under deferred shading riders follow the
game's own avatar routing.

# Fast path

```sh
# from the repository root
dotnet build mods/wing-walker/WingWalker.slnx -c Release
dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.Tests/WingWalker.Tests.csproj
# real KSA.dll signatures, five fields, XML through the native content pipeline, Habitat.ComputeFullLoad,
# BoneAnimRuntime, the cooler's variants, animation, model cache and saves; needs the game-shipped managed deps (same build as current/)
KSA_EXTRA_DLL_DIRS="C:/Program Files/Ahwoo/Games/Kitten Space Agency" \
  dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.NativeTests/WingWalker.NativeTests.csproj
python tools/release/validate-stage.py artifacts/stage/wing-walker --mod-id wing-walker --project mods/wing-walker/WingWalker.csproj
python mods/wing-walker/tools/check-stage.py artifacts/stage/wing-walker
python mods/wing-walker/tools/check-chair-assets.py
python mods/wing-walker/tools/check-cooler-assets.py

# which coupled game files moved
P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in IVASeat KittenRenderable AnimatedRenderable StaticMeshRenderable CharacterAvatar CatEarAnim CatConditionAnim \
         KittenEva EVADoor Vehicle PartCloner VehicleEditor SuperMeshRenderSystem Program Habitat HabitatTemplate \
         ViewportType ViewportEx Universe KeyframeAnimationModule KeyframeAnimationData VariantFamilyCheck PartModel; do cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
rg -n 'UpdateSeatedRenderable|UpdateSeatedCrewRenderData|ExcludedFromViewport|ClearBuckets\(' $N/Program.cs $N/Vehicle.cs
diff ../ksa-game-assemblies_prev/current/Content/Core/CoreSurfacesBAssets.xml ../ksa-game-assemblies/current/Content/Core/CoreSurfacesBAssets.xml

# in game (one game at a time): mods/wing-walker/docs/game-tests.md
harness/ksa-agent --mod wing-walker launch --build
for s in smoke riders probe supplies boarding editor saves cooler; do harness/ksa-agent --mod wing-walker run $s; done
harness/ksa-agent logs   # want "wing-walker: helmeted external crew and immediate standing posture ready"
```

# Touchpoints

Paths in *Mod code* are relative to `mods/wing-walker/`; *Look in* is under `ksa-game-assemblies/current/`.

## Renderer

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:AfterClearBuckets` | `SuperMeshRenderSystem.ClearBuckets(IViewport)` postfix | harmony-postfix | `decomp/KSA/SuperMeshRenderSystem.cs`; callers in `decomp/KSA/Program.cs` (`RenderViewport`, main flight render, `RenderEditor`) | patch-install / silent-inert / wrong-draw | high |
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:AfterClearBuckets` | call order: `ClearBuckets` → native EVA/parachute/controlled-crew submission → `PrePassRenderer.Render`; buckets cleared: OpaquePrePass, TranslucentPrePass, MainOpaque, Translucency, `ShadowRenderablePool` | lifecycle | `decomp/KSA/Program.cs`, `decomp/KSA/SuperMeshRenderSystem.cs` | wrong-draw (riders missing if a pass is cleared after the postfix) | high |
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:AfterClearBuckets` | `Program.Instance.SuperMeshRenderSystem`, `Program.RenderedViewport`, `IViewport.Visible`, `IViewport.Is(ViewportType.CharacterPortrait)`; native portrait and controlled-craft paths draw their own crew | typed-call | `decomp/KSA/Program.cs`, `decomp/KSA/ViewportType.cs`, `decomp/KSA/ViewportEx.cs` | wrong-draw (missing / duplicate crew) | medium |
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:ExcludedFromReflectionProbe` | `ViewportType.ReflectionProbe` faces skip the probe target (`Program.ExcludedFromViewport` → `VesselReflectionProbe.Excludes`); reproduced as `viewport.GetCamera().Following == vehicle` | typed-call | `decomp/KSA.Rendering/VesselReflectionProbe.cs` (`Excludes`, `Update`, `Idle`, `Deactivate`), `decomp/KSA/Program.cs` | wrong-draw (rider drawn into its own vessel's cubemap) | high |
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:AfterClearBuckets` | `Program.ReceivesVesselReflectionProbe(IViewport, Vehicle?)`, passed as `inReceivesReflectionProbe` (editor: `false`) | typed-call | `decomp/KSA/Program.cs`, `decomp/KSA.Rendering/VesselReflectionProbe.cs:Receives`, `decomp/KSA/ReflectionProbeSkinBit.cs` | wrong-draw (rider lit by another environment than its chair) | medium |
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:AfterClearBuckets` | `Program.VehiclesInFrame`, `ControlledVehicle`, `Editor`, `ResourceFrameIndex`, `GetPlayerDeltaTime()`; `Vehicle.IsDisposed/Parts/IsLargeEnoughToRender/GetMatrixAsmb2Ego`; `VehicleEditor.EditingSpace.Parts/GetMatrixAsmb2Ego`, `UnattachedPartTrees`; `PartTree.IsDisposed`, `Modules.Get<IVASeat>()` | typed-call | `decomp/KSA/Program.cs`, `decomp/KSA/Vehicle.cs`, `decomp/KSA/VehicleEditor.cs`, `decomp/KSA/PartTree.cs` | compile / wrong-draw | medium |
| `shared/ExternalCrew/ExternalCrewPatches.Rendering.cs:DrawSeats` | `IVASeat.UpdateSeatedRenderable(IViewport, int, double, ref readonly double4x4, bool inReceivesReflectionProbe)` (also called for empty seats so native avatar cleanup runs) | typed-call | `decomp/KSA/IVASeat.cs`; native twin `Vehicle.UpdateSeatedCrewRenderData` | compile | low |
| `shared/ExternalCrew/ExternalCrewPatches.cs:Apply` (`BeginSeat` / `FinishSeat`) | same method, prefix + finalizer by exact `Type[]` incl. `typeof(bool)` | harmony-prefix | `decomp/KSA/IVASeat.cs` | patch-install (whole set rolls back) | high |
| (game-owned) | rider meshes: `AnimatedRenderable.Draw` routes pre-pass meshes to `MeshPass.OpaquePrePass` only in the main viewport (deferred g-buffer), others to MainOpaque; visor via `MeshRendererStaticTransparentPrePass`; routing keys on `Program.RenderedViewport` | lifecycle | `decomp/KSA/AnimatedRenderable.cs`, `decomp/KSA/StaticMeshRenderable.cs`, `decomp/KSA/CharacterAvatar.cs`, `Content/Core/Shaders/PbrMaterial*.frag` | wrong-draw | medium |

## IVA and crew (EVA)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `shared/ExternalCrew/ExternalCrewPatches.Appearance.cs:BeginExternalAppearance` / `FinishExternalAppearance` | `KittenRenderable.UpdateRenderData(IViewport, int, double, float4x4, double3, double3, in LocomotionState, in KittenAnimInputs)` prefix + finalizer, scoped to `IVASeat.Renderable` of the current external seat | harmony-prefix | `decomp/KSA/KittenRenderable.cs` | patch-install / silent-inert | high |
| `shared/ExternalCrew/ExternalCrewPatches.cs:RequireField`, `ExternalCrewPatches.Appearance.cs` injectors | private `KittenRenderable._seatedIdleAnim`, `_groundIdleAnim` (`AnimationAssetRef?`), `_characterAvatar`, `_catEarAnim`, `_catConditionAnim` (`____name` injection, exact type checked) | field-injector | `decomp/KSA/KittenRenderable.cs` | patch-install | high |
| `lib/WingWalkerPatches.Appearance.cs` (`Hooks.BeginAppearance` / `FinishAppearance`, called inside the shared kitten draw) | animation selection reads `_seatedIdleAnim ?? _groundIdleAnim` inside the render body (may be inlined), constructor starts the seated clip; `AnimatedRenderable.PlayAnimation/SetAnimation(IAnimation, float, bool loop = true)`, `FreezeAnimation` | typed-call | `decomp/KSA/KittenRenderable.cs`, `decomp/KSA/AnimatedRenderable.cs`, `decomp/KSA/BoneAnimRuntime.cs` | silent-inert (standing rider sits) | high |
| `shared/ExternalCrew/ExternalCrewPatches.Appearance.cs` | `CharacterAvatar.Attachments.Helmet.Enabled/HelmetMesh/VisorMesh`, `StaticMeshRenderable.Visible`, `CatEarAnim.ExpressionWeight`, `CatConditionAnim.PoseEars`, `KittenRenderable.HideHead`, `CharacterAvatar.Core.CharacterModel` | typed-call | `decomp/KSA/CharacterAvatar.cs`, `decomp/KSA/StaticMeshRenderable.cs`, `decomp/KSA/CatEarAnim.cs`, `decomp/KSA/CatConditionAnim.cs` | wrong-draw (no helmet, ears through helmet, helmet in own IVA view) | medium |
| `lib/WingWalkerPatches.cs:AdjustStandingOrigin` | `IVASeat.GetSeatedModelPointAsmb(in float3, double): double3` postfix (`__0`, `__result`); `IVASeat.ForwardAxisAsmb`, `UpAxisAsmb`; `ExternalCrewParts.StandingEyeHeight = 0.7552` (native portrait eye height) | harmony-postfix | `decomp/KSA/IVASeat.cs` (also used by portraits and bone queries) | patch-install / wrong-draw (standing kitten sunk or floating) | high |
| `lib/ExternalCrewParts.cs` | `IVASeat.TemplateId == "CrewSeat"`, `IVASeat.Parent.FullPart.Template.Id`, `IVASeat.Renderable` | typed-call | `decomp/KSA/IVASeat.cs`, `decomp/KSA/Part.cs` | silent-inert | medium |
| (none since 6067) | boarding: `KittenEva.BoardVehicle(Vehicle, EVADoor)` → `Vehicle.AddCrew(KeyHash, IVASeat)` on `EVADoor.AlignedSeat` (6023 exact-seat fix; replaced Wing Walker's 5801-5949 boarding patch); EVA exit `EVADoor` → `RemoveCrew` | lifecycle | `decomp/KSA/KittenEva.cs`, `decomp/KSA/Vehicle.cs`, `decomp/KSA/EVADoor.cs` | silent-inert (kitten seated in another copy of the part) | medium |
| (none) | `Universe.ClearInvalidSeats()` during `DeserializeSave` (5946): riders are seated natively, so only pre-existing duplicated-crew saves are emptied, with a native warning | lifecycle | `decomp/KSA/Universe.cs` | save-format | low |
| `src/Game/AgentCommands.cs:Assign` | `Vehicle.SetSeatCrew(IVASeat, KeyHash, string, bool)` (what `CrewAssignmentWindow` calls); `KittenRosterData.Kittens/Find`, `KittenRosterEntryData.Kia/Retired/AssignedToVehicle/NameHash` | typed-call | `decomp/KSA/Vehicle.cs`, `decomp/KSA/CrewAssignmentWindow.cs`, `decomp/KSA/KittenRosterEntryData.cs` | silent-inert | low |
| `src/Game/AgentCommands.cs:Eva` / `Board` | `EVADoor.PerformEvaForSeat(Vehicle, IVASeat)` (crew portrait EVA), `KittenEva.FindBoardTarget()` + `BoardVehicle(Vehicle, EVADoor)` (the private `TryBoardNearest`), `CheckBoarding` (`InputEvents.KittenBoardData`); `approach` copies `EVADoor.CreateKittenEva`'s free-float placement (`Orbit.CreateFromStateCci`, `Vehicle.Teleport`, `GetAsmb2Cci`, `CenterOfMassAsmb`, `Part.PositionVehicleAsmb`) because the game spawns the kitten beyond `KittenEva`'s 1 m boarding range | typed-call | `decomp/KSA/EVADoor.cs`, `decomp/KSA/KittenEva.cs`, `decomp/KSA/InputEvents.cs` | silent-inert | low |

## Parts and vehicles

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/WingWalker.xml` (`Habitat Key="OpenSeat" MaxMeals="4"`, `StorageVolume 0.0105`, `HabitableVolume 0.1`) | `HabitatTemplate` (`MaxMeals` 5991), `Habitat.ComputeFullLoad` meal/canister formula | xml-schema | `decomp/KSA/HabitatTemplate.cs`, `decomp/KSA/Habitat.cs`, `Content/Core/LifeSupport.xml` | silent-inert (supplies, wet mass) | medium |
| `assets/WingWalker.xml` (`<Control />`) | `Control` module; `Vehicle.ScanControls`, `ComputeAuthority` (able pod crew → Full regardless of signal, 6050/6054; since 6121 no crew and no signal → `NoSignal`), `AuthorityWithoutSignal`, `CommandDelay.ReachOf` (Full without signal → commands count as given on board) | xml-schema | `decomp/KSA/Control.cs`, `decomp/KSA/Vehicle.cs`, `decomp/KSA/HabitatZone.cs` | silent-inert (rider-only craft uncontrollable) | medium |
| `assets/WingWalker.xml` (`IVASeat Key="CrewSeat"` position/axes, `EVADoor Key="Door" SeatId="CrewSeat"`) | `IVASeat` / `EVADoor` templates, saved `IVASeatData` (empty seat emits no record) | xml-schema | `decomp/KSA/IVASeat.cs`, `decomp/KSA/EVADoor.cs` | save-format | medium |
| `assets/WingWalker.xml` (`Tank` `SphericalTank`, `RoleAffinity` `Air` / `Water`, `Material Ref="Aluminum.2014" Phase="Solid"`) | `Tank` template, `ConsumerRole` enum, `Content/Core/Materials.xml` | xml-schema / content-id | `decomp/KSA/Tank.cs`, `decomp/KSA/TankGeometry.cs`, `decomp/KSA/ConsumerRole.cs` | crash (content error) / silent-inert | medium |
| `assets/WingWalker.xml` (`Collider` boxes, `InertMasses CustomMass`, `Connector SurfaceMount ToSurface`, Standing `Modify="Extend/Patch/Replace"`) | collider, mass and connector templates; `Modify` inheritance | xml-schema | `decomp/KSA/ColliderModule.cs`, `decomp/KSA/Part.cs`, content pre-pass | crash (content error) | medium |
| `assets/WingWalker.xml` part and subpart ids | `Unscience_WingWalker_Seated/_Standing`, six subpart keys in order (Chair, Headrest, Runners, Base, EvaDoor, then the appended ChairFrame); the sub-part list is built from the template and saved module data is applied by position (`PartTree` deserialize, `Math.Min` of saved and template counts), so new slots go last | content-id | saved craft and scenes; `decomp/KSA/PartTree.cs` (deserialize), `decomp/KSA/Part.cs` (ctor builds `SubPartInstances`) | save-format | high |
| `assets/BeverageCooler.xml` (`Habitat Key="Supplies" MaxMeals="12"`, `StorageVolume 0.03`, `PassesSurfaceAttachments`) | `HabitatTemplate`, `Habitat.ComputeFullLoad` (5991 packs meals 10x denser: 128 without the cap) | xml-schema | `decomp/KSA/HabitatTemplate.cs`, `decomp/KSA/Habitat.cs`, `decomp/KSA/HabitatZone.Build.cs` | silent-inert (supplies, wet mass) | medium |
| `assets/BeverageCooler.xml` (`Variants`, the steel part's `Modify="Extend/Patch"` sub-parts) | `PartTemplate.VariantRefs`, `VariantFamilyCheck.Run`: finishes may differ only in render sub-parts and share `Unscience_Cooler_LidCollision` | xml-schema | `decomp/KSA/PartTemplate.cs`, `decomp/KSA/VariantFamilyCheck.cs` | crash (content error) | medium |
| `assets/BeverageCooler.xml` (`KeyframeAnimationModule Key="LidAnimation" ShowDeployRetract="false"`) + `assets/Animations/BeverageCooler_Lid.glb` | first GLB clip; animated `Hinge` ancestor of the unanimated `Lid`, `LidCollider`, `LidTrim` and `LidFoil` nodes, bound by sub-part key; `CreateComponents` poses a new part at once, so the lid pieces' 70-degree rest pose shows only in the part icon; `ShowContextMenu`'s Actuate slider writes `TimeGoal` | xml-schema / native | `decomp/KSA/KeyframeAnimationModule.cs`, `decomp/KSA/KeyframeAnimationData.cs` | silent-inert (lid does not move, or a placed cooler starts open) | medium |
| `assets/BeverageCooler.xml` part ids, `Supplies` / `LidAnimation` keys, sub-part order `Body`, `Lid`, `LidCollider`, then appended `BodyTrim`, `BodyFoil`, `LidTrim`, `LidFoil` | native `HabitatData` / `KeyframeAnimationData` save records, sub-part data by position | content-id | saved craft and scenes; `decomp/KSA/Part.cs`, `decomp/KSA/PartTree.cs` | save-format | high |
| `src/Game/AgentCommands.cs:Cooler` | `Habitat.ComputeFullLoad/CountMeals/CountCanisters`, `KeyframeAnimationModule.TimeGoal`, `Shared.Duration`, `State.TimeCurrent/DeploymentState` through `PartTree.States.TryGetTypeList`, `Part.SubParts/Asmb2ParentAsmb` | typed-call | `decomp/KSA/Habitat.cs`, `decomp/KSA/KeyframeAnimationModule.cs` | compile | low |

## Editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `shared/ExternalCrew/ExternalCrewPatches.Editor.cs:BeginEditorInteraction` / `FinishEditorInteraction` | `VehicleEditor.OnMouseButton(GlfwWindow, GlfwMouseButton, GlfwButtonAction, GlfwModifier): bool` prefix + postfix; `Selected`, `Highlighted` (`Part.Grabbed`), `GizmoGrabbed` transitions | harmony-prefix | `decomp/KSA/VehicleEditor.cs` | patch-install / silent-inert (duplicated crew) | high |
| `shared/ExternalCrew/ExternalCrewPatches.Editor.cs:BeforeEditorClone` | private static `PartCloner.Gather(Part, uint)` prefix by string name; must run before module save data (`IVASeat.GetSaveData`) is captured for symmetry and copies | reflection-string | `decomp/KSA/PartCloner.cs` | patch-install / silent-inert | high |
| `shared/ExternalCrew/ExternalCrewPatches.Editor.cs:UnassignEditorSubtree` | `Vehicle.SetSeatCrew(IVASeat, KeyHash.Zero, string, bool)`; `VehicleEditor.SyncHistoryBeforeEditFor(PartTree)`, `MarkHistoryStepFor(PartTree, EditorHistoryAction.PartSettings, LString?)`; `ExistingVehicle?.Id/HasLaunched` or `EditingSpace.Id`; `Part.FullPart/Tree/TreeParent` | typed-call | `decomp/KSA/Vehicle.cs`, `decomp/KSA/VehicleEditor.cs`, `decomp/KSA/Part.cs` | compile / silent-inert | medium |
| `src/Game/AgentCommands.cs:Editor` | `VehicleEditor.Highlighted`, `Selected`, `TranslateGizmoEnabled/RotationGizmoEnabled/ScaleGizmoEnabled`, `OnMouseButton(Program.GetWindow(), Number1, Release, Alt)` (`DuplicateHighlightedPart`) | typed-call | `decomp/KSA/VehicleEditor.cs` | silent-inert | low |

## Content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/WingWalker.xml` (`ChairFrameModel` in sub-part `Unscience_WingWalker_ChairFrame`) + `assets/Meshes/WingWalker_BeachChair.glb` UVs U=0.495-0.605 / V=0.39-0.49 | `CoreSurfacesB_Material` and its atlas island (wrinkled foil of `CoreSurfacesB_Subpart_TrussFFoilA`) | content-id | `Content/Core/CoreSurfacesBAssets.xml`, CoreSurfacesB atlas textures | wrong-draw (frame samples the wrong atlas region) | high |
| `assets/BeverageCooler.xml` (twelve `PartModel` keys, `CoreSurfacesB_Material` lining, same atlas island) | `PartModel.Get` caches process-wide by component key alone, so every mesh/material pair has its own key; CCW back-face culling decides what of the tub and lid is seen | content-id / native | `decomp/KSA/PartModel.cs`, `decomp/KSA/PartModelRenderer.cs`, `Content/Core/CoreSurfacesBAssets.xml` | wrong-draw (wrong finish, see-through lid) | high |
| `assets/WingWalker.xml` (own `EditorTagDef Id="Wing Walker" FaceSnapBlacklist="true"`, the only tag of every part, `BeverageCooler.xml`'s too; no `Capsules` since 2026-12-11) | `EditorTagDefinition` attributes/flags, `FillCategories` (every tag without `NotaCategory` is a category, sorted), `VehicleEditor` parts column (`CategoryHasRootPart` greys it on an empty craft), `FaceSnapping` (`FaceSnapBlacklist`) | xml-schema | `decomp/KSA/EditorTagDefinition.cs`, `decomp/KSA/VehicleEditor.cs`, `Content/Core/CoreEditorTagsGameData.xml` (stock flags to compare) | crash (content error) / parts missing from the editor / mount face-snaps | low |
| `assets/WingWalker.xml` (`ThumbnailRotation X="-1.5708" Y="-0.9599" Z="1.5708"`, Standing its own `Y="-0.7854" Z="1.1345"`; one `PartModel` per sub-part) | part icon: `ThumbnailCreator.AddPart` makes one `ThumbnailPart` per sub-part whose ctor keeps only the **last** `PartModelModule` (a second model hides the first); `MoveRootPart` turns by `ThumbnailRotation` (`QuaternionEx.CreateFromXyzRadians`, X first) then `BaseRotation`, `ViewRotation`; `ThumbnailDynamic` spins the same | xml-schema / native | `decomp/KSA.Rendering/ThumbnailCreator.cs`, `decomp/KSA.Rendering.Thumbnails/ThumbnailPart.cs`, `ThumbnailDynamic.cs`, `decomp/KSA/PartTemplate.cs` (`ThumbnailRotation`), `decomp/KSA/QuaternionEx.cs` | wrong-draw (icon lies on its side or misses the cloth) | medium |
| `assets/BeverageCooler.xml` (`ThumbnailRotation`, the last `PartModel` `...Icon` with `RayTracing` `ShadowProxy`, `SteelIconMaterial` / `FoilIconMaterial` over the Core atlas diffuse and normal) | part icon: the last model of each sub-part is drawn whatever its `RayTracing`, while `PartModel.AddInstance` never draws a `ShadowProxy` on a craft; `ThumbnailMesh.frag` lights metal with one sun and no reflections | xml-schema / native | `decomp/KSA.Rendering.Thumbnails/ThumbnailPart.cs`, `decomp/KSA/PartModel.cs` (`AddInstance`), `decomp/KSA/PartModelModule.cs` (`RaytracingMode`), `Content/Core/Shaders/Mesh/ThumbnailMesh.frag`, `Content/Core/CoreSurfacesBAssets.xml` | wrong-draw (black or partial icon; white steel on craft if `ShadowProxy` is ever drawn) | medium |
| `assets/WingWalker.xml` (`MeshAtlas`, `Texture Category="Vessel"`, `PbrMaterial` Diffuse/Normal/AoRoughMetal, `PartModel` Internal/RayTracing, `MeshView`) | mesh atlas loader (6043 skips `_Col*` names; Wing Walker meshes are `Unscience_WingWalker_*`, picking twins `_VM`), texture and PBR material schema | xml-schema | `decomp/KSA/MeshAtlasFileReference.cs`, `decomp/KSA/TextureReference.cs`, `decomp/KSA/PartModel.cs` | crash / wrong-draw | medium |
| `assets/Meshes/*.glb` | atlas reads mesh names and vertices, ignores node transforms (art exported in +X-forward/-Z-up part space); `Part.RayCastEgoSubPart` scans `MeshView` triangles | native | `decomp/KSA/MeshAtlasFileReference.cs`, `decomp/KSA/Part.cs`, `decomp/KSA/Ray.cs` | wrong-draw / picking | medium |

## UI

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Ui/InfoWindow.cs`, `lib/WingWalkerSubmod.cs:RenderContent/RenderFooter` | `ConsoleStyle.BeginWindow(id, title, signature, ref open, initialSize)`, `BeginBody(id)`, `PushWidgetStyle/PopWidgetStyle`, `EndBody`, `BeginFooter/EndFooter`, `FooterStatus`, `FooterWarning`, `EndWindow`, `TextMuted`, `ContentPaddingPx`; `ConsoleWidgets.RegionHeader`, `BeginRow/ValueText/EndRow` | imgui | `decomp/KSA/ConsoleStyle.cs`, `decomp/KSA/ConsoleWidgets.cs` | compile | low |

## Lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | StarMap `[StarMapAllModsLoaded]` (apply under Harmony id `MeowSci.WingWalker`), `[StarMapBeforeGui]`, `[StarMapAfterGui]`, `[StarMapUnload]`; `IModMenuService.AddModMenuItem` | lifecycle | `repos/starmap` `StarMap.API` | silent-inert | medium |
| `src/Patcher.cs`, `lib/WingWalkerSubmod.cs` | `HotkeyGuard`, `ISubmod` from `shared/KsaAbstractions/` (see [shared](shared.md)) | lifecycle | `decomp/KSA/Program.cs` (input) | patch-install | medium |
| `lib/WingWalkerPatches.cs:Apply/Remove`, `shared/ExternalCrew/ExternalCrewPatches.cs:Apply/Remove/AddPatch` | Harmony 2 `Patch`/`Unpatch(target, patch)` per method; rollback on partial install; thread-static scopes cleared on remove | lifecycle | `Directory.Packages.props` (Lib.Harmony) | patch-install | low |
| `src/Game/AgentCommands.cs`, `lib/WingWalkerStats.cs` | `[AgentCommand]` harness bridge (`harness/sdk/AgentHooks.props`, compiled in, nothing shipped; never called without the harness); counters only the commands read | lifecycle | `harness/docs/BRIDGE.md` | silent-inert | low |
| `src/Game/AgentCommands.cs:State` | `ThumbnailCreator.AddPart(new ThumbnailPart(), template)` (children's `Model/ModelDynamic.Template.Mesh.Ref`), `PartTemplate.EditorTags/_thumbnailRotationRaw/SubPartInstances`, `EditorTagDefinition.FillCategories`; `Universe.CurrentSystem.All`, `KittenEva`, `Program.GetMainCamera().Following`, `Program.MainViewport`, `Program.ReceivesVesselReflectionProbe`, `Program.Instance.IsVesselReflectionProbeActive`, `Vehicle.Authority`, `IVASeat.Renderable/GetSeatedModelPointAsmb`, `KittenRenderable.ReceivesReflectionProbe/HideHead`, `Habitat.CountMeals/CountCanisters/ComputeFullLoad/MaxMeals`, `PartTree.Moles.States`, `PartTree.EVADoors`/`EnsureDerived(DerivedData.EvaSeats)`, `ModLibrary.Get<PartTemplate>` | typed-call | `decomp/KSA/Program.cs`, `decomp/KSA/Habitat.cs`, `decomp/KSA/IVASeat.cs`, `decomp/KSA/KittenRenderable.cs`, `decomp/KSA/PartTree.cs` | compile | low |


# Watch signals

* Changelog keywords: IVA, seat, crew, boarding, EVA, kitten, character, avatar, helmet, ears, animation, idle,
  portrait, `KittenRenderable`, `IVASeat`, `EVADoor`, viewport, reflection probe, render buckets, `SuperMeshRenderSystem`,
  pre-pass, deferred, editor selection / symmetry / copy / history, `PartCloner`, life support, meals, habitat, Control,
  signal / authority, tank roles, mesh atlas, CoreSurfacesB, editor tags / categories, part thumbnails / icons,
  console style.
* Decomp: `KSA/IVASeat.cs`, `KittenRenderable.cs`, `AnimatedRenderable.cs`, `StaticMeshRenderable.cs`,
  `CharacterAvatar.cs`, `KittenEva.cs`, `EVADoor.cs`, `Vehicle.cs` (`UpdateSeatedCrewRenderData`, `AddCrew`,
  `SetSeatCrew`, `ComputeAuthority`), `Program.cs` (render order, `ExcludedFromViewport`), `SuperMeshRenderSystem.cs`,
  `ViewportType.cs`, `KSA.Rendering/VesselReflectionProbe.cs`, `VehicleEditor.cs`, `PartCloner.cs`, `Habitat*.cs`,
  `Universe.cs` (`ClearInvalidSeats`), `EditorTagDefinition.cs`, `KSA.Rendering/ThumbnailCreator.cs`,
  `KSA.Rendering.Thumbnails/ThumbnailPart.cs`, `ConsoleStyle.cs`, `ConsoleWidgets.cs`.
* Content: `Core/CoreSurfacesBAssets.xml` and its atlas, `Core/CoreEditorTagsGameData.xml`, `Core/Materials.xml`,
  `Core/LifeSupport.xml`, character animation assets (ground / seated idle).

# In-game acceptance

Scenarios in `mods/wing-walker/tests/game/scenarios/`, the test designs and the `wingwalker.*` commands are described
in `mods/wing-walker/docs/game-tests.md`. The wing-walker harness layer turns on `graphics.vesselCubemapReflections`
for the probe items. All eight passed on 6121 (2026-12-24).

* **Log and patch install** — **smoke**.
  * Want: `wing-walker: helmeted external crew and immediate standing posture ready`.
  * Must not appear: `wing-walker: crew rendering failed`, `MissingMethodException` / `MissingFieldException`, or
    `KittenRenderable.<name> has an unsupported type`.
  * Smoke reads `wingwalker.state` (`applied`, `lastError`, `partsLoaded`); the log line itself is still read by hand
    (`harness/ksa-agent logs`).
* **Editor category and part icons** — **smoke** (`parts.*.editorTags` only `Wing Walker`, `editorCategory.listed`,
  `parts.*.thumbnailMeshes` from the game's thumbnail builder, `thumbnailRotation`). How the icon looks (upright,
  three-quarters on, cloth and frame; the cooler open, in both finishes) is judged from a window grab of the editor (the game takes no screenshots
  there); last checked 2026-12-11.
* **Info window** in the console style — **smoke** (`wingwalker.window`, `drawnFrames`, a picture with the
  interface shown).
* **Riders on both mounts** — **riders** (stats, seat state, pictures).
  * Helmeted on non-controlled craft and on the controlled craft (native).
  * The standing rider stands, also paused, with its model origin 0.7552 m below the eye.
  * Helmet ears and doubled kittens are judged from the pictures.
* **Riders in the editor**, on the focused tree — **editor** (`editorSeatSubmits`). Riders in unattached trees are
  not checked separately.
* **Vessel cubemap reflections** — **probe** (flag per vessel, `probeFaceSkips`, a picture of the debug faces).
  * The followed vessel's riders take the probe flag, and the probe faces leave that vessel out.
  * Whether the rider looks lit like its chair is judged from the pictures.
* **Own IVA view** from either mount hides the head (helmet and visor follow it) — **riders** (`hideHead`). The
  standing portrait height is not checked.
* **Boarding two identical mounts on one craft** — **boarding** (`ww-pair`, native 6023 path).
  * The kitten lands in the door's own seat even when the other seat is empty, and a taken seat refuses.
  * The scenario moves the kitten 0.5 m outside the door first (`approach`), because the game spawns it out of range.
  * The `AlreadyAboard` and `NoFreeSeat` refusals have no scenario.
* **Editor crew release** — **editor**.
  * A select click, a pick-up and an Alt-copy of an occupied mount each release its crew, with no duplicated names.
  * Undo of a select restores the kitten.
  * The gizmo-drag and symmetry paths are not driven.
  * Stock seats are left alone by construction (`ExternalCrewParts.IsExternal`); the fixture tests that.
* **Supplies and control** — **supplies**.
  * A fresh External Seat holds four meals and one scrubber canister.
  * A rider-only craft has Full control authority, also with Require Signal on; the empty craft has None.
* **Save and load** restore seats, posture, crew and consumables natively — **saves**.
* **Beverage Cooler** — **cooler** (`ww-cooler`, both finishes).
  * A fresh cooler holds 12 meals and 2 canisters, its computed full load.
  * The lid opens in 1.2 s, all four lid sub-parts together (`lid.degrees`); half open, it survives a save and load with the stores.
  * Matching finishes and a solid foil lining are judged from the pictures.
  * Choosing a finish in the editor, EVA and cabin access to the stores have no scenario
    (`mods/wing-walker/docs/plans/BEVERAGE_COOLER.md`).

# Upgrade history

* **2026.12.16.6121** (from 6067): no change to the mod. `IVASeat`, `KittenRenderable`, `VehicleEditor` and `PartCloner` are the same; an able
  rider still gives `Full` authority, so the new command delay and no-signal refusals pass a rider's craft by. Verified: Release build,
  managed fixture, stage and asset checks, native tests against the real 6121 `KSA.dll`; in game all eight scenarios on the first run,
  the patch install log line, and the pictures of `riders`, `probe` and `cooler` by eye.
* **2026.12.7.6067** (from 5949, [build record](../builds/2026.12.7.6067.md)): 6016 appended
  `bool inReceivesReflectionProbe` to `IVASeat.UpdateSeatedRenderable` (compile break and an exact-overload miss
  that would have rolled back every patch); riders now pass `Program.ReceivesVesselReflectionProbe` (editor `false`)
  and skip the probe target in `ReflectionProbe` viewports. 6023 removed `Vehicle.AddCrew(KeyHash, string, string)`
  (second install-time miss) and made boarding exact-seat natively, so Wing Walker's boarding patch was deleted.
  5991 denser meals: `MaxMeals="4"` keeps the seat's four meals (would have been 45). Deferred shading needed no
  change. Verified: Release build, managed fixture, native tests against the real 6067 `KSA.dll`, stage and asset
  checks. In game (harness, `low` profile, 2026-12-11): patch install log line, smoke 12/12; seated and standing
  riders drawn with helmets when not controlled; a fresh seat saves `Meals="4" Canisters="1"`; with cubemaps on,
  `KittenRenderable.ReceivesReflectionProbe` is true only for the followed vessel's rider (controlled or not) and
  false for the other, and the probe debug faces of a followed rider craft show no rider. Then the seven harness
  scenarios (`docs/game-tests.md`) all passed: smoke 19, riders 82, probe 57, supplies 38, boarding 68, editor 54
  and saves 37 steps. They cover editor release and undo, native exact-seat boarding on `ww-pair`, IVA head
  hiding, the save and load round trip, and signal-free control. Still not driven: gizmo-drag, symmetry copy, and
  the `AlreadyAboard` / `NoFreeSeat` refusals.
  The Beverage Cooler, in unscience at the time, got `MaxMeals="12"` for the same reason.
* **2026.11.25.5949** (from 5901): no code change; targets, five fields and editor seams unchanged; 5946
  `ClearInvalidSeats` does not evict riders; XML references resolve. Native XML harness could not run then.
* **2026.11.20.5901** (from 5801): 5810 `PlayAnimation/SetAnimation` gained `bool loop = true` (typed calls kept);
  5823 control needs a Control part's own habitat zone, so both mounts gained `<Control />`.
* **2026.11.10.5801**: baseline of the appearance, editor crew-duplication and low-poly chair work (see
  `mods/wing-walker/docs/scope/wing-walker.md`).
