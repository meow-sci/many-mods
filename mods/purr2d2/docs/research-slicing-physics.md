---
type: Research
title: "Arbitrary slice physics and persistence"
description: "Mass, inertia, momentum and save behavior of sliced fragments, including the stock strut and panel mass investigation."
tags: [slicing, physics, persistence]
---

# Arbitrary slice physics and persistence

## The mass never stops a cut

Both fragments share the dry mass that `SliceSourceMass` reads when the cut starts, and their motion follows from their own
masses. The mass of the source is not read again, because it can change while the cut is prepared, and other mods change it.
Nor is a part refused for an odd mass: one that is not a positive number gives way to the game's own estimate for massless
structure, and the least is 1 g.

Until 2026-12-12 five checks compared masses. One of them refused every cut of a KSACars (Fast and Purrious) car with
"Native fragment mass changed during creation." `Quiesce` empties the isolated source one or more frames before the swap;
that mod refills a car as soon as its cabin has room for a meal (`KsaWorld.StockCabin`), so by then 162 kg were back in the
Eldorado and 82 kg in the buggy. Its models alone, without its code, had passed every test.

## Stock strut and panel mass investigation, 5801

The reported "The part has no finite positive inert mass." originated in
`NativeSlicePhysics.ValidateSource`. `SliceSourceCapture` runs this check before
reading render geometry. The previous `SourceMass` summed `Part.ComputeSubtreeInertMass()` over
the selected structural shell and internally attached parts. KSA's method sums
`InertMass` modules built from authored mass templates and `IInertMass`
components. Visible geometry and colliders alone supply no part-level mass.

All 19 strut and 32 panel templates in CoreStructuralA have no authored inert mass in their
definitions, parent definitions, referenced subparts or Core GameData patches.
This accounts for the reported refusal on both bare trusses and their foil variants.

KSA handles a vehicle whose total authored inert mass is zero in
`Vehicle.UpdateAfterPartTreeModification`. Its
`ComputeFallbackVehicleMassPropsAsmb` computes solid-cuboid mass and inertia from
the assembly-space MeshView bounding box, using a density of 100 kg/m³. Invalid
or zero box dimensions use a one-metre cube. The result belongs to the vehicle's
physics properties and is exposed through `Vehicle.InertMass`. The individual
parts still report zero from `ComputeSubtreeInertMass()`. A massless strut attached
to a positive-dry-mass vessel starts using fallback vehicle mass when native
isolation makes it its own massless vessel.

Purr2D2 needs finite positive mass to construct fragment inertia, split source
mass between fragments and assign balanced separating motion. Removing the
preflight check alone would reach the worker's invalid-fragment-mass refusal.

`SourceMass` now delegates to `SliceSourceMass.Resolve`. Authored positive mass
keeps its original value. Without one, an already isolated
source uses `Vehicle.InertMass`, which includes native fallback mass and excludes
stores.

For an attached massless structural source, the resolver predicts the native
detached frame. A root retained while its children separate keeps its existing
assembly-space bounds. A detached child keeps its position and scale, receives
identity root rotation, and carries internally retained full parts through the
same native pose transformation. Bounds are recomputed from the same direct
visual subparts, MeshView primitive and float32-transformed picking vertices as
KSA. This preserves the native rounding behavior for scaled parts far from the
assembly origin. Neighboring parts and consumables contribute no source mass.

Current source references are `KSA/InertMass.cs` (`ComputeTotalAsmb` and
`CreateComponents`), `KSA/Part.cs` (`ComputeSubtreeInertMass` and
`ComputeSubPartBoundingBox`), `KSA/PartTree.cs` (`ComputeBoundingBoxAsmb`), and
`KSA/Vehicle.cs` (`UpdateAfterPartTreeModification` and
`ComputeFallbackVehicleMassPropsAsmb`) under
`../ksa-game-assemblies/current/decomp/`.

### Reproducible structural tests

Run from the repository with the full stock Content/Core directory, including
mesh atlases and GameData XML.

```sh
python3 mods/purr2d2/tools/check_slices.py /path/to/Content/Core
```

It cuts every part of the game, struts and panels among them, with a mass that the test supplies
(see [arbitrary slicing](research-slicing.md#tests)). The audit of the 51 templates' missing mass declarations was a
one-off and is no longer a tool. Native source capture, isolation, replacement and live physics need the in-game cases in
`ACCEPTANCE.md`.

`python3 mods/purr2d2/tools/check_fragment_templates.py` also runs
`SliceSourceMassHostChecks` against real KSA meshes, Part/PartTree instances,
`SetRootPose` and the engine's own fallback mass routine. It covers retained
roots, detached children at 45-degree rotation and 10 km translation, scales
0.5×/1×/2× and nonuniform scale, retained internal parts, stored-content exclusion,
authored/invalid mass and native empty-bounds behavior.

## Existing slice transaction

The slice geometry is authored in the original vehicle's assembly frame in physical metres. Every source subpart transform, including scale, is baked before clipping. `SlicePrincipalFrame` recentres each closed component on its exact volume centroid, diagonalizes its complete unit-density inertia tensor, and rotates the geometry into a proper right-handed principal frame. Its diagonal specific moments are persisted in native `CustomMass` XML. This preserves offdiagonal inertia through ordinary native save/load without a runtime-only mass override.

`NativeSlicePhysics.ValidateSource` accepts any part of a native-physics vessel, including occupied vessels. Tanks, service modules and capsules can become inert wreckage; their functional modules are discarded. Dents are carried into the fragments. Open parachutes are cut loose with the game's `CutAway` when the part is isolated, and `SliceSourceMass` leaves their canopies out beforehand, as the game does afterwards. Any connections between parts are accepted: isolation releases all that cross a boundary before native Split (`Crossing`).

`TryReplace` is synchronous and must run at the joined simulation handoff after input events, before new workers dispatch. It requires two registered, GPU-ready, durably written fragment templates and their already constructed native Part/PartTree instances. Lazy convex-hull cooking, module construction and detached tree preparation run on separate earlier preparation frames while the source remains intact. Commit transfers each single-use instance to its native vehicle.

After the assisted swing (or confirmed manual contact) and fragment preparation, the source is isolated with stock `Vehicle.Split` calls, preserving attached neighboring branches as their own native vessels. The original external boundaries are captured before mutation: the parent is split first, then children are split from the smaller current owner. Touched owning trees use nested-safe `BeginBulkChange` / `EndBulkChange` scopes that all close before the hook returns. The final replacement occurs on a later settled update, after native derived-data flushing and worker preparation. The source remains a live native shell in that interval, but its contents are already released, its engines/thrusters switched off, and its functional module updates held. Gravity, terrain contact and normal simulation can still move separated vessels. Cancelling retains the separated, empty source with its engines off rather than reconstructing native connections or restoring released stores. The old target transform and its new isolated transform give the original-assembly to isolated-assembly mapping; no source scale is applied twice. Source capture and hit coordinates are rebased for that known isolation, then revalidated before replacement. Final pose and velocity are read from the live isolated owner at the swap, so the intervening physics step is not overwritten with stale motion. `Vehicle.CreateVehicle` adopts each prepared root/tree, and a narrow delegate to native `AdoptSeparatedVehicle` establishes bubble ownership and collision-avoidance links. This follows the native debris path without its repeated Part construction or temporary box-inertia override. Exact durable template inertia is present from construction, so a second full configuration pass is unnecessary. Immediately after isolation, native depletion affects only the selected shell and its internal parts. Native mass/collision refresh preserves its assembly pose and rigid velocity field across an off-center COM shift. Nozzle performance caches are cleared too, so a firing source cannot retain stale thrust. An immutable exact-worker identity hold gates all three module-update call sites in `PhysicsBubble.UpdateModulesJob.ExecuteOnBubble` and `PhysicsBubble.ApplySingleVehicleMotion`; caller transpilers avoid bypass through `AggressiveInlining`. The hold also freezes deployed leg/engine animation for the required intervening solver interval. Cancelling releases the module hold; released stores and disabled engines are not restored.

After creation, motion is assigned in parent CCI coordinates rather than rotating CCF physics coordinates. `QuietSliceMotion` preserves inherited source angular velocity and balances total linear momentum around the generated mass centroid. With source bulk velocity `v0`, angular velocity `omega0`, fragment centres `r_i`, masses `m_i`, and side signs `s_i`:

```text
c1 = sum(m_i * r_i) / sum(m_i)
meanSign = sum(m_i * s_i) / sum(m_i)
opening_i = normal * (s_i - meanSign) * (0.24 m/s / 2)
v_i = v0 + omega0 cross (r_i - c1) + opening_i
omega_i = omega0
```

The named 0.24 m/s constant is the relative opening speed between opposite sides, not a per-piece impulse. Added opening energy is bounded by `M * (0.12 m/s)^2 / 2`, and no angular kick is introduced. A uniform surface/orbital velocity boost produces the same relative motion. Final CCI velocities are converted through native CCI-to-CCF helpers as needed, preserving the bubble origin. The fragment's cached `BodyRates` is synchronized through its exact private setter so a same-frame native save records inherited rotation. Flight-plan and navigation refresh happens once after this assignment.

`QuietSliceContacts` upgrades only native avoidance relationships among the source and branches separated by this cut, then reapplies `SuppressAllContacts` to replacement/neighbor and sibling relationships because native adoption copies links without their suppression flag. Existing active matches are reused, including duplicates that could otherwise precede the protected match in native lookup. The manager never suppresses terrain or unrelated craft. Native narrowphase still records actual penetration and retires pairs after a clear pass; a timer cannot release a trapped overlap. Settled updates log long-lived overlap and remove managed ownership on native retirement, disposal, world changes or bubble changes. Cancellation and disabling keep pumping clearance. Unload releases managed references while leaving live same-bubble pairs to native retirement, preventing a last-frame collision kick.

`PartFailure.Detect` and the current two-argument `PhysicsBubble.DetectStructuralFailure` report newly scheduled failures for the held source and replacements during their first solver interval. `PartFailureEvent.Apply` is also observed for those exact participants; no event is swallowed. Existing damage, terrain collisions and unrelated failure events remain native behavior. This revision does not add a global failure/explosion guard; native acceptance must identify any remaining source of destructive initialization failures.

Only after every fragment exists with valid mass and kinematics is the isolated source deleted with `Universe.DestroyVehicle` and `CrewDisposition.Kill`, matching native destructive events. Crew in separated neighboring branches is not removed. Before that deletion, a failure destroys newly created fragment vehicles and retains the source. Native isolation itself is not rolled back: a later failure can leave the original part intact in a separated vessel with an explicit diagnostic. Once source disposal has begun, replacements are retained even if native teardown reports an error; deleting them would lose the already removed geometry.

Uniform-density slicing conserves total source dry mass but approximates an authored primitive mass distribution. Visible geometry is held fixed, so its new group COM can differ from the original physical COM. We preserve bulk linear momentum and angular velocity rather than forcing exact angular momentum about a displaced, fixed old COM: the latter previously converted absolute orbital translation into enormous spin. Exact angular-momentum preservation across arbitrary source mass distributions is not claimed.

Native collision uses a convex hull of all fragment positions. The visible mesh remains the exact closed clipped surface, including holes and concavities; its exact geometric inertia is retained. The collision proxy fills holes and concavities. This is a stated experimental limitation, not an assertion of exact collision geometry. A hollow cut tube can look hollow while its collision proxy remains solid.

Durability is owned by `RuntimeFragmentAssets`: immutable content-addressed GLB/XML files are written before commit, and native `PartInstance.InstanceOf` records their stable generated template IDs. Startup loads generated XML at `StarMapImmediateLoad`, before ordinary global file loading and binding and before native missing-part validation. Old generated assets must not be removed merely because the current save does not use them; another saved vessel or save can still reference those IDs. Moving a save to another installation requires the corresponding generated assets.

Verified current-source paths under `../ksa-game-assemblies/current/decomp/`:

| Source | Integration |
|---|---|
| `KSA/Part.cs`, `GetReferenceWithChildren` | Native saves reference `Template.Id`; generated geometry must have a durable registered template. |
| `KSA/PartInstance.cs`, `CollectMissingParts` | Generated IDs must exist before native saved-vessel validation. |
| `KSA/PartTemplate.cs`, `OnDataLoad` | Registers native generated templates and initializes their component references. |
| `KSA/CustomMassTemplate.cs`, `InertiaTemplate.cs` | Native durable principal inertia and mass. |
| `KSA/ConvexHullColliderTemplate.cs`, `MeshColliderTemplate.cs` | Lazy hull cooking; the first host primitive supplies hull positions. The exporter therefore provides a separate combined collision mesh. |
| `KSA/Vehicle.cs`, `Split`, `CreateVehicle`, `AdoptSeparatedVehicle`, `UpdateAfterPartTreeModification` | Native separation, adoption, collision links and mass refresh; checked against the stock debris route. |
| `KSA/PhysicsStates.cs`, `ReadOnlyPhysicsStates.cs` | CCI state extraction and rotating-frame conversion. |
| `KSA/VehicleReferenceFrameEx.cs` | Native CCI-to-CCF position/velocity conversion. |
| `KSA/FxDeformation.cs`, `KSA.Deformation/DentField.cs` | Dents near a mesh and their displacement, the CPU twin of `Mesh/DentField.glsl`. `GatherForSubPart` returns `1 / r²` as radius. |
| `KSA/Parachute.cs` | `HasCanopy`, `CanopyMassKg` and `CutAway` for open parachutes. |
| `KSA/Universe.cs`, `DestroyVehicle` | Final source removal without native failure/debris/explosion behavior. |
| `KSA/Mod.cs`, `ModLibrary.cs`, `FileReference.cs`, `XmlLoader.cs` | Early generated asset registration and later native loader/binder lifecycle. |

`tests/SlicingPhysicsChecks.cs` verifies principal-axis reconstruction, centroid transforms, positive-inertia rejection, complete parallel-axis products, boost-invariant relative motion, inherited spin, balanced linear momentum with shifted geometric COM, and bounded opening energy. New managed fixtures cover collision ownership/clearance, isolation drain ordering, stale-nozzle quiescence and parts joined by any kind of connection. `tools/check_fragment_templates.py` also audits, installs and JITs the exact current KSA module caller hooks without invoking physics. Native GPU, collision, structural mutation and save restoration require the documented in-game acceptance pass; they cannot be executed on the current macOS ARM host.

## Cuts by touch (2026-12-12)

Holding SWING, or a lit blade with **Cut while moving** on, cuts the parts, trees and rocks the blade goes through,
as often as [the time between cuts](#the-time-between-cuts) allows. These
pieces do it, one after the other, once per drawn frame:

| Piece | Does |
|---|---|
| `SwingPath` | Keeps two seconds of the blade's way in the kitten's frame and divides it into strokes |
| `SwingContactDetector` | Vessel parts: exact triangles against the surface the blade swept since the frame before |
| `GroundContactDetector` | Trees and rocks, which are physics shapes: rays through that surface, about 5 cm apart |
| `SwingWay` | Follows the blade a little further into each touched thing, for [the plane](research-slicing.md#the-plane) |
| `SaberRuntime.ManualContact` | Keeps what was touched in order, also after SWING was let go |
| `SaberRuntime.ContactCuts` | Prepares up to four cuts at once and carries them out |

**Nothing is skipped to save time.** Every mesh near the blade is looked at in the frame of the movement. That is cheap
because `TriangleTree` keeps a bounding volume tree per mesh (shared by all parts with that mesh). Trees are built on a
worker, from the moment a lit blade is near; until one is ready its mesh is tested triangle by triangle. `SwingContactDetector`
rejects whole meshes by their transformed bounds first.

**The swept surface.** Between two drawn frames the hilt moves straight and the blade turns, so the tip follows its arc and
not the chord. The surface is cut into strips of at most 0.12 rad, and `BladeSweep` makes up to 16 flat pieces of each. A very
twisted strip gets 16 pieces too; it is never refused. Both poses are taken in the vessel's own frame, the older one as it was
a frame ago, so a drifting vessel or a walking kitten is right as well. Trees and rocks use the ground's turning frame: in any
other the planet's rotation looks like a very fast swing. Frames may be up to 0.5 s apart.

**Strokes.** A stroke ends when the blade turns back by 4 cm, has gone round, rests for 0.12 s or stops cutting. A thing is
cut once in a stroke, so a swipe does not cut the pieces it is still passing through, and the next swipe cuts them however soon
it comes, apart from the time between cuts. A stroke counts once the blade got 8 cm from where it began (both lengths grow
with the kitten); that is distance, not length of the way, so a trembling hand cuts nothing.

**Several cuts at once.** Each touched thing gets its own cut, up to four at a time (fewer with less than six
processors), in the order they were touched. Geometry is worked out on worker threads. The steps that only the game thread can
do share a budget per frame: 2 ms for copying meshes, 2 ms for uploads, 4 ms for creating native parts; at least one step always
gets through. Further contacts wait, up to 5 s. A contact is kept in the part's own frame, so the part may turn, fall or change
vessel meanwhile. It is dropped only when the part is gone, for example because the cut before it replaced it. In that case the
pieces are tested against every later stroke as soon as they appear, also when SWING was let go by then.
`SliceStrokeProvenance` remembers which stroke made a piece.

<a id="the-time-between-cuts"></a>**The time between cuts.** `SliceIntervalMs`, 5 to 1000 ms, default 100: what the blade touches
within that time of something it cut stays whole. It is left out, not cut later, because a queue would make just as many pieces
after the swing. The time counts between the moments of touch (`_cutTouches`), not between the starts of the cuts, so a slow
frame or a busy cutter changes nothing, nor does the order in which cuts get ready: a contact waits while one touched
shortly before it is undecided. A part that cannot be cut does not count. Clicks on Slice are not limited. At 5 ms a swing cuts
practically everything it goes through.

**The plane.** The contact is the first point of the movement that touches the mesh. How the cut lies comes from the blade's way
into the part, seen from the part, and not from one frame: [the plane](research-slicing.md#the-plane). Blade and direction are
transformed into the assembly before their cross product is taken, which keeps scaled and mirrored parts right.

SWING cuts while the blade is still coming out, with its length at that moment. The blade does not cut while the Furce holds
something, a part is being selected, a menu is open, blades clash, or the simulation runs too fast.

### Trees and rocks far from the kitten

The game loads the collision shapes of trees and rocks around a kitten by itself. The old "Clutter Coverage" setting extended
that for long blades through a patch of the game. On 2026-12-12 240 places around five trees and five rocks, 2 to 6.5 m away and
from six directions, all had their shapes without it, so the patch and the setting were removed.

### What was wrong before

The first version looked at a few meshes per frame within a time budget and kept one unfinished query. `purr2d2.swings`
measured it with swings that truly went through a mesh: 13 of 80 cut nothing. The causes were the search being spread over
frames (a stroke could be over before the part was found), detection being off while a cut was prepared and 0.25 s after,
movements over 1 m or with much twist being thrown away, and contacts expiring. See [testing](game-tests.md).
