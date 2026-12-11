---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What changed in KSA from 5949 to 6067 that affects Wing Walker (vessel reflection probe seat flag, native exact-seat boarding, denser meals, deferred shading), how it was fixed, what was verified offline and what needs in-game testing.
tags: [wing-walker, ksa-upgrade, compatibility, rendering, crew, life-support]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:45:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review (December 11, 2026)

- Previous build: **KSA 2026.11.25.5949** (`ksa-game-assemblies_prev/current`). Target: **KSA 2026.12.7.6067**
  (`ksa-game-assemblies/current`, revisions 5950-6067). The installed game is also 6067.
- The touchpoints and the upgrade checklist live in
  [docs/upgrade-ksa/mods/wing-walker.md](../../../docs/upgrade-ksa/mods/wing-walker.md). Integration details stay in
  [scope/wing-walker.md](scope/wing-walker.md#ksa-5949--6067-verification-2026-12-11).

**Outcome: one compile break, two install-time breaks the compiler could not see, one rendering parity gap and one
life-support drift. All fixed; offline checks pass; in-game acceptance pending.**

## Compile break

| Wing Walker code | Change in the game | Fix |
|---|---|---|
| `lib/WingWalkerPatches.Rendering.cs:DrawSeats` calls `IVASeat.UpdateSeatedRenderable(viewport, frame, dt, in matrix)` | 6016 (vessel cubemap reflections) appended `bool inReceivesReflectionProbe`; the seat copies it to `KittenRenderable.ReceivesReflectionProbe`, which sets bit `ReflectionProbeSkinBit.BIT` (2^23) in every avatar mesh's instance data so the shader samples the vessel probe instead of the global environment. | Pass the value the game uses for the same vessel: `Program.ReceivesVesselReflectionProbe(viewport, vehicle)` (native `Vehicle.UpdateSeatedCrewRenderData` and `PartTree.UpdateRenderData` both call it). It is true only for the vessel the main camera follows, outside probe viewports and interior views, so a rider matches the chair it sits in. Editor trees pass `false`: `VesselReflectionProbe.Update` clears the target while `Program.Editor != null`, so native editor parts compose without the bit. |

## Silent breaks (compiled, wrong at run time)

* **Harmony overload array (6016).** `WingWalkerPatches.Apply` looks up `IVASeat.UpdateSeatedRenderable` with an exact
  `Type[]`. Without `typeof(bool)` the lookup returns null, `Apply` throws `MissingMethodException` and rolls back
  every patch: no remote riders, no helmets, no standing pose, no editor crew guard. Fixed by adding `typeof(bool)`.
* **Boarding target removed (6023).** `Vehicle.AddCrew(KeyHash, string, string)` no longer exists;
  `KittenEva.BoardVehicle` now calls `Vehicle.AddCrew(KeyHash, IVASeat)` on the door's aligned seat, which checks tree
  membership, AlreadyAboard and SeatTaken and then calls `SetSeatCrew`. The `nameof(Vehicle.AddCrew)` lookup still
  compiled (other overloads exist) but returned null, so `Apply` would have failed the same way. The native fix is
  exactly what Wing Walker's boarding patch did (keep the exact door's seat when several copies of a part share
  `FullPart.Id`), so the patch and `lib/WingWalkerPatches.Boarding.cs` were removed rather than retargeted. Six
  Harmony targets remain.
* **Reflection probe capture faces (6016).** The probe renders six `ViewportType.ReflectionProbe` viewports through
  `Program.RenderViewport`, which calls `ClearBuckets` and therefore the Wing Walker postfix. Native code leaves the
  probe's own vessel out of them (`Program.ExcludedFromViewport` → `VesselReflectionProbe.Excludes`). Wing Walker
  would have drawn that vessel's riders into its own cubemap when the camera follows a vessel other than the
  controlled one. The postfix now skips a vehicle when the viewport is a probe face and its camera follows that
  vehicle (a visible face always follows the probe target; `Deactivate`/`Idle` hide the faces otherwise).
* **Denser meals (5991).** `Habitat.ComputeFullLoad` now packs ten times more meals per volume; the seat's
  0.0105 m³ storage would have stocked 45 meals (about 12 kg, doubling the chair's mass) instead of 4.
  `WingWalker.xml` sets `MaxMeals="4"` on `OpenSeat` (inherited by Standing Mount), as stock capped the Mk1 pod at 18
  and the lander at 9. Scrubber canisters stay at 1.

## Reviewed, no change

* **Deferred shading** (5967-6051: g-buffer, D32S8 depth, pre-pass split, `PbrMaterialRenderer`). Riders are the
  game's own `KittenRenderable`s; Wing Walker submits them after `ClearBuckets` (unchanged: clears OpaquePrePass,
  TranslucentPrePass, MainOpaque, Translucency and the shadow pool) like native EVA kittens and controlled crew.
  `AnimatedRenderable.Draw` now routes pre-pass meshes only to `OpaquePrePass` in the main viewport and the visor uses
  `MeshRendererStaticTransparentPrePass`; that routing keys on `Program.RenderedViewport`, which the postfix requires
  to be the viewport it draws. Wing Walker owns no pipeline, format, descriptor or shader.
* `KittenRenderable` private fields (`_seatedIdleAnim`, `_groundIdleAnim`, `_characterAvatar`, `_catEarAnim`,
  `_catConditionAnim`), `UpdateRenderData`, `HideHead`, helmet `Enabled`/`HelmetMesh`/`VisorMesh`/`Visible`, ear and
  condition state, `PlayAnimation`/`SetAnimation(…, bool loop = true)`: unchanged. `KittenRenderable` gained
  `ReceivesReflectionProbe`, applied before `CharacterModel.Draw`; the appearance patch does not touch it.
* `IVASeat.GetSeatedModelPointAsmb`, `PartCloner.Gather(Part, uint)` (file byte-identical), `EVADoor` (identical),
  `VehicleEditor.OnMouseButton`/`Selected`/`Highlighted`/`GizmoGrabbed`/`SyncHistoryBeforeEditFor`/`MarkHistoryStepFor`
  and `Vehicle.SetSeatCrew` (gained a KIA/retired guard for non-zero kittens; the editor guard passes `KeyHash.Zero`).
* **Control (6050/6054).** `Vehicle.ComputeAuthority` gives `Full` whenever the pod crew is `Able`, regardless of
  signal or the Require Signal rule, so an able rider still flies a rider-only craft.
* **Content.** `CoreSurfacesBAssets.xml` is byte-identical (`CoreSurfacesB_Material`), `Capsules` and `Aluminum.2014`
  resolve. 6043 skips atlas meshes named `_Col*`: Wing Walker's meshes are `Unscience_WingWalker_*`. The OLD tree has
  no Core texture payload, so the foil atlas island cannot be diffed offline.

## Verified (offline, Windows)

* `dotnet build mods/wing-walker/WingWalker.slnx -c Release --no-incremental`: 0 warnings, 0 errors, against
  `ksa-game-assemblies/current/dll` (6067).
* `dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.Tests/WingWalker.Tests.csproj`: PASS
  (now also checks the probe flag for target/other/editor riders and probe-face exclusion; the boarding fixture
  was removed with the patch), 32 editor crew checks PASS.
* `KSA_EXTRA_DLL_DIRS="C:/Program Files/Ahwoo/Games/Kitten Space Agency" dotnet run -c Release --no-build --project
  mods/wing-walker/tests/WingWalker.NativeTests/WingWalker.NativeTests.csproj`: PASS against the real 6067 `KSA.dll`
  (signatures incl. the new `bool`, native `AddCrew(KeyHash, IVASeat)`, the removed part-ID overload,
  `Program.ReceivesVesselReflectionProbe`; 20 rows / zero content errors; `MaxMeals` 4 → four meals, one canister;
  BoneAnimRuntime; empty-seat save data).
* `python tools/release/validate-stage.py artifacts/stage/wing-walker --mod-id wing-walker --project
  mods/wing-walker/WingWalker.csproj`, `python mods/wing-walker/tools/check-stage.py artifacts/stage/wing-walker`,
  `python mods/wing-walker/tools/check-chair-assets.py`: PASS.

## Not verified (needs the game)

Patch install on 6067 (`wing-walker: helmeted external crew and immediate standing posture ready` in the log), rider
lighting/reflections under deferred shading, probe-face exclusion, native boarding of two identical mounts, the
four-meal load, and the carried-forward acceptance list in the touchpoint map.
