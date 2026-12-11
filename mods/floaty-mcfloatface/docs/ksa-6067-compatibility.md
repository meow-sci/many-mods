---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What the KSA 5949 to 6067 upgrade changed for Floaty McFloatface (the RCS puff now follows the comms signal rule; colliders, cabin view, pod swap, spawning and lights re-verified from source), what was checked offline and what still needs the game.
tags: [compatibility, ksa-upgrade, floaty-mcfloatface, rcs, comms, colliders, viewports]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review (December 11, 2026)

**Outcome: the mod compiled unchanged; one behaviour fix (the RCS puff follows the new comms rule); everything else
re-verified from the decompiled sources and content. Not yet run in game.** Every game touchpoint, and where to
look when it changes, is in the repository's upgrade corpus:
[docs/upgrade-ksa/mods/floaty-mcfloatface.md](../../../docs/upgrade-ksa/mods/floaty-mcfloatface.md). This mod was
born in this repository, so there was no older per-mod upgrade skill to carry over.

* Baseline: KSA `2026.11.25.5949` (`ksa-game-assemblies_prev`), the build the mod was written and tested on.
* Target: KSA `2026.12.7.6067` (`ksa-game-assemblies/current`, `version.json` `fromRevision: 5949`,
  `toRevision: 6067`, so the changelog is contiguous).

## Fixed

| Mod code | Change in the game | Fix |
| --- | --- | --- |
| `src/Game/RcsPuffer.cs`, `src/Ui/SpawnerWindow.cs`, `src/Game/AgentCommands.cs` | 6054 comms network: with the Require Signal rule on (the default) a vessel flown by a probe, with no kitten able to fly it, that has no signal keeps attitude control (`ControlAuthority.AttitudeOnly`) or only its uploaded burns (`UploadedBurnsOnly`); the game refuses its translation keys (`Vehicle.ControlsLockout.AlertIfTranslateThrusterLockedOut`). The puff writes the translate flag straight into the worker inputs after `PrepareWorker`, so it would have bypassed that rule. | `RcsPuffer.CanTranslate`: the puff buttons grey out with "... has no signal ..." and a running puff stops when the signal goes. `ControlAuthority.None` (no crew able to fly and no powered probe, as the harness's uncrewed test vehicles are) still puffs, as before: that is unchanged behaviour, not a new break. `floaty.puff` reports `canTranslate` and `authority`. |

## Re-verified, no change needed

* **Vehicle internals (string reflection).** `Vehicle._threadWorkerUpdateState` (spawner bubble, puff worker inputs)
  and `Vehicle._manualControlInputs` (pod swap engine check) keep their names and types. `Vehicle.PrepareWorker`
  still takes the worker copy last (`_threadWorkerUpdateState.PrepareFromVehicle`), so the puff postfix still lands.
  `Universe.ExecuteNextVehicleSolvers` keeps its shape; 6067 only adds `GatherVoxelSources` before it in
  `Program`, so a release appears in the voxel sources one frame later.
* **Spawning.** `Vehicle.SpawnSubPartDebris`, the recipe `IndicatorSpawner` follows, is identical in both builds.
  `IParentBody.Children` became a `CopyOnWriteList<T>` (6036); one `Add` per press is what it is meant for.
* **Colliders and meshes.** 6043 makes render atlases skip meshes named `_Col...`, but only for atlases that are
  not host-only; both collision atlases are `HostOnly="true"`, and the render atlas has no `_Col` names. 6005
  makes `ColliderModule` upload every mesh collider's mesh to the shared GPU mesh buffers
  (`MeshReference.AddToInterleavedBuffers`); the generated hulls carry 32-bit indices and the indicator hulls
  16-bit (both supported), and the glTF loader fills the missing normals and UVs, so the vertex stride matches the
  stock meshes'. `gen_colliders.py` re-run against the 6067 content (interior layout from the snapshot, meshes
  from the installed game, unchanged since October) into a scratch copy: XML block and GLB identical.
* **Inherited content.** The stock Mk1 pod gained a built-in `<Antenna>` (1000 km, 6050) and `MaxMeals="18"`; the
  Floaty pod inherits both, which is right. The window covers, `Collider1`, `AttachedInternal`, the interior, the
  sardine props, `CoreIVAPropA_Material` and the `Hidden` tag are all still there. `ModLibrary.TryGet<PartTemplate>`
  still has no part case, so `Pods.Template` stays.
* **Pod swap.** Save data renamed `Mission` to `VehicleMission` (no effect: the swap round-trips the game's own
  `VehicleData`); seats still restore kittens by name. 6023 (boarding picks the door's seat) only helps a vessel
  with two pods.
* **Cabin view.** `FixedController.OnFrame(IViewport, double)` and `GameViewport.DrawImGui()` are unchanged in
  signature; 6021 moved the camera window's display size and `FitToMain` into `DrawImGui`, which the mod skips for
  its own viewport, so its display size stays its render size. The picture cannot exceed the main view
  (`ConsoleStyle.BeginWindow` pins the window inside it), so 6021's crash cannot happen here. Still four secondary
  viewports (`MAX_VIEWPORTS` went to 14 for the reflection probe's faces). Secondary viewports still draw forward
  without the main view's deferred g-buffer, AO or shadow pre-pass, so the picture is still brighter than the main
  view. The nearby-celestial mirror matches the main camera's code.
* **Cabin light.** `LightModule` is byte-identical in the decomp; `Part.LightSwitch`, `ResolveLightSwitch` and
  `PartTreeRenderData.InvalidateMembership` unchanged.
* **UI.** `ConsoleWidgets` identical, `Brutal.ImGui.dll` byte-identical; `ConsoleStyle` gained a collapsible
  overload and clamps the window before `Begin` (no effect on the overload used).

## For the shared lane

The interior drawn from outside and the IVA free camera come from `shared/IvaRendering` and `shared/IvaCamera`;
`PartTree.UpdateRenderData`/`ComposeRenderData` and `PartTreeRenderData.Compose*` gained the reflection-probe flag
in 6067. Their audit is in `docs/upgrade-ksa/mods/shared.md`. Worth knowing there: with the experimental vessel
reflection probe on (off by default), the followed vessel's parts receive the probe outside IVA, the forced-visible
interior included, and loose indicators (other vehicles) show in the probe's capture.

## Still to check in game

Run the `sardines`, `indicators`, `cabin`, `puff`, `cabin-view`, `swap` and `messages` scenarios
([game tests](game-tests.md)) and look by eye at the cabin through the windows in the main view under deferred
shading (interior visible, room light lights it, indicators' PBR art), the cabin view picture, and the log for
`floaty-mcfloatface:` lines, content errors (`_ColMesh`, duplicate ids, convex hull warnings) and Vulkan validation
errors. The no-signal puff refusal needs a probe-flown Floaty vessel out of range with Require Signal on: no
scenario covers it yet.
