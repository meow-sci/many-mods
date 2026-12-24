---
type: Design Study
title: Branding in the vehicle editor
description: Branding a craft in the vehicle editor so every launch of it, from the editor or from a saved vehicle, wears the same logos; the game seams, three options, the recommendation, and step 1 as built (target, editor pass, save sidecar, both launch paths).
tags: [influenced, vehicle-editor, design, persistence]
generated: { by: claude-code/opus-5.5, at: 2026-12-09T03:40:00Z }
---

# Branding in the vehicle editor

Status 2026-12-09: **step 1 of option A is built** (see "As built" at the end) and checked in the game by the
`editor` scenario; place mode in the editor (step 2's input work) is built too, checked by `editor-place`
(2026-12-09). Copying a logo onto a part's symmetry partners is not started. Game sources read at the pinned
snapshot (`../ksa-game-assemblies/current/decomp/KSA`). The first sections are the study as written before
building; "As built" says where the build differs.

## Why it does nothing today

* The decal pass returns early while `Program.EditorFlag` is set (`shared/ProjectedDecals/DecalPassHook.cs`),
  because the editor renders through the same `OffscreenTarget` and main viewport as flight.
* Every logo is keyed to a `Vehicle` (`PlacedLogo.VehicleId`) and composed with `Vehicle.GetMatrixAsmb2Ego`. The
  craft in the editor is not a vehicle: it is a `PartTree` held by `VehicleEditor.EditingSpace`
  (`VehicleEditingSpace`, an `IFollowable` floating ten sun radii out), plus loose `UnattachedPartTrees`.

Nothing in the game stops it working there. The editor already does what the mod needs:

| Need | Game seam |
| --- | --- |
| Where the craft is | `VehicleEditingSpace.GetMatrixAsmb2Ego(Camera)` (`VehicleEditingSpace.cs:119`), the editor's own stand-in for `Vehicle.GetMatrixAsmb2Ego` |
| Picking a part under the cursor | the editor calls the same `Part.RayCastEgo(in matrixVehicleAsmb2Ego, ray, ...)` the mod uses (`VehicleEditor.cs:3123`) |
| Saving a design | every editor save goes through `UncompressedVehicleSave.FromRootPart(PartTree, string name)` (`UncompressedVehicleSave.cs:320`; called at `VehicleEditor.cs:6829,8082`), which writes `<Constants.DocumentsFolderPath>/Vehicles/<name>/` (`vehicle.xml` and metadata) |
| Loading a design | `UncompressedVehicleSave.Load(IViewport)` returns a fresh `PartTree` (`:47`); the launch menu (launch, preview, Open in Editor: `VehicleLaunchMenu.cs:329,345`) and the editor's load all use it |
| Launch from the editor | `VehicleEditor.Dispose` builds the vessel from `EditingSpace.Parts.Root` and then sets `ExistingVehicle.Parts = EditingSpace.Parts` (`VehicleEditor.cs:2699-2738`): the launched vessel is made of the same `Part` objects that were in the editor. Influenced already hooks this method |
| Launch from a saved vehicle | the launch menu queues `InputEvents.CreateVehicleData { Id = vehicle name, Root = loadedTree.Root }` (`VehicleLaunchMenu.cs:380`); Influenced already hooks `CreateVehicleData.Apply` |
| Part identity in the editor | undo and redo rebuild parts from snapshots (`snapshot.Rebuild(_partIds, partReuse)`, `VehicleEditor.cs:8442`), so a `Part` reference can die; the editor's private `EditorPartIds _partIds` (`:826`) keeps each part's id across rebuilds |
| Part identity in a save | the save writes the tree depth first with `LocalInstanceId` in that order and rebuilds children in list order (`Part.cs:2442-2460,2590`), so the mod's existing `TreePath` address (child indices from the root) means the same part after a save and reload, as long as the design is not edited |

## What a player would see (recommended option)

1. In the vehicle editor, the Influenced window works as in flight. The Vessel tab shows "Design: <name>"
   instead of a vessel. **Auto apply brand** and **place mode** put logos on the craft being built, drawn live
   with the same lighting.
2. Saving the craft (the editor's Save) also saves its logos with it. Loading it in the editor brings them back.
3. Launching, from the editor or from the launch menu, gives the new vessel its own copy of the design's
   logos. Changing logos in flight then changes only that vessel; the design keeps its own.
4. Launching a saved design that has no logos follows the existing **Auto apply** setting, as today.
5. Editing the design (adding parts, re-rooting) keeps logos on their parts. Deleting a part deletes its logos.
   A loose part off the craft keeps its logos and they come back when it is attached.

## How it would work

* **A brandable target, not a vehicle.** The branding layer gets a small target abstraction: a `PartTree`, an
  assembly-to-ego matrix and a key. A vehicle is one (matrix from `Vehicle.GetMatrixAsmb2Ego`, key its id); the
  editor craft is another (matrix from `EditingSpace.GetMatrixAsmb2Ego`, key "editor"). Composing, culling,
  picking and auto placement then run unchanged on either.
* **The pass in the editor.** `DecalPassHook` lets the consumer opt in to editor frames (a flag), instead of a
  hard `EditorFlag` return. Unscience's graffiti keeps it off. Influenced draws editor logos only while the
  editor is open and flight logos only while it is closed.
* **Following parts through undo.** Editor logos are keyed by the editor's part id (`_partIds.IdOf(part)` through
  a field reference), re-resolved after each undo or redo rebuild, and converted to `TreePath`s whenever the
  design is saved or launched.
* **Saving.** A postfix on `UncompressedVehicleSave.FromRootPart` writes `influenced.json` into the save folder
  it just wrote, with each logo's `TreePath`, `SubPartPath`, part template, pose, size, brand and logo file
  name. It does not store an absolute image path, so a shared craft folder works on another machine that has
  the same brand. The game replaces the whole folder on every save (`SaveDirectory.TryReplace`), and our postfix
  runs after that.
* **Knowing which design a launch came from.** A postfix on `UncompressedVehicleSave.Load` remembers which
  save each returned `PartTree` came from (a `ConditionalWeakTable<PartTree, string>`). The existing
  `CreateVehicleData.Apply` postfix looks up `Root.Tree`, so the launch menu's `_1` name suffix and the
  player's typed vessel name do not matter.
* **Launch from the editor.** The existing `VehicleEditor.Dispose` hook re-keys the editor logos to the new
  vehicle. Its parts are the same objects, so nothing has to be matched.
* **Editing a launched vessel.** When the editor opens an existing vessel
  (`new VehicleEditingSpace(existingVehicle)`), its logos move to the editor target. Closing the editor moves
  them back, with fresh `TreePath`s.
* **Input in place mode.** The editor has its own mouse handling (highlight, grab, gizmos). Place mode would
  need a prefix that holds the editor's click handling while placing, like the `PartPicking.OnMouseButton`
  prefix in flight. This is the part most likely to need iteration.

## Options

| | A. Brand the design (recommended) | B. A brand rule per design | C. Copy a flown vessel's logos to its design |
| --- | --- | --- | --- |
| Player | sees and places logos in the editor; exact layout on every launch | picks "Brand: X, Tasteful" for a design in the editor; each launch auto-brands, same layout every time (seeded by the design name) | brands in flight, then "Save logos to design" |
| Editor rendering and picking | yes | no | no |
| Manual placement in the editor | yes | no | no |
| Work | largest: target abstraction, editor pass, undo tracking, editor input, save sidecar, launch mapping | small: one setting per save name, the existing auto-brander at launch | small, but only works when the vessel was launched from that design unchanged (no staging yet) |
| Risk | editor input conflicts; undo rebuilds | low | confusing when tree paths no longer match |

**Recommendation: A, in two steps.** Step 1: the target abstraction, logos drawn in the editor, Auto apply in
the editor, the save sidecar and both launch paths. That alone gives "brand it once in the editor, every launch
wears it". Step 2: manual place mode in the editor (the input work) and copying a logo onto the part's
symmetry partners. B is a fallback if A's editor input proves fragile. It reuses the step-1 save sidecar, so
building step 1 first loses nothing.

## Open questions to settle in the game before building

* Does the editor light parts with the same `MeshIndirect` path (it sits ten sun radii out with its own
  backdrop)? The decal lighting follows the hull either way, but the harness should compare. Since KSA 6067
  parts are lit by the deferred `PbrMaterial.frag` in both, but the editor runs no shadow pre-pass, so compare
  the logos' shadow with the hull's there ([6067 review](ksa-6067-compatibility.md)). Since KSA 6121 flight adds screen
  space shadows, which the logos take too; the editor has none.
* Confirm that the `TreePath` of a design survives save, reload and launch unchanged (a harness test: save,
  load, launch and compare part templates along every path).
* Which editor method handles the left click on a part. Place mode must take that click before the editor
  selects or grabs the part.
* The harness has no editor commands yet. Testing this needs `editor.open`, `editor.load <save>`,
  `editor.save <name>` and `editor.launch` bridge commands, or terminal actions (`savevehicle`, `loadvehicle`
  exist as game console commands).

## As built (step 1, 2026-12-09)

What a player sees matches points 1 to 4 above. Place mode came a little later the same day, when Alex asked for
it: no editor-specific input work was needed, because `Program.OnMouseButton` asks `PartPicking.OnMouseButton`
(which place mode's prefix already consumes) before `VehicleEditor.OnMouseButton`, and `GameSettings.OnKeyAll`
before the editor's keys. A placing click therefore never selects, grabs or gizmo-drags a part (the
`editor-place` scenario checks `Program.Editor.Selected` stays null). Place mode picks the craft's attached parts
only (`EditingSpace.Parts`, not loose part groups) and anchors through `BrandingLayer.TryAnchor`, so a hand-placed
logo is an editor logo like an auto one and follows the same removal rules below. Opening or closing the editor
ends place mode. Point 5 is simpler than planned, as Alex asked
(2026-12-09: "if the decals are impacted, just remove them"): a logo stays only while its part is attached to the
craft. Deleting a part, or dragging it off the craft (it becomes a loose part group), removes the logos on it and on
everything hanging from it, at once and for good: undo brings the part back without them. A reroot keeps every
logo (same parts, same poses; a before and after picture is identical). Moving or turning a whole part (the
TRANS and ROTATE tools, or its part menu) carries its logos along, since they live in the part's frame. Rescaling
a part, or moving, turning or rescaling one of its sub-parts, removes every logo on that part: a projected logo
paints all the sub-part surfaces its box covers, so a sub-part turned inside the part smears it across the ones
that stayed (seen in the game before this rule). Undo and redo of other edits keep logos, because rebuilt parts
keep their editor id. A design loaded as a loose part group brings no logos.

| Piece | Where |
| --- | --- |
| The pass in editor frames | `DecalPassHook.DrawInEditor` (shared), set by Influenced's layer while it lives. Unscience leaves it off. |
| Picking parts of any tree | `PartRaycast.TryHitParts(parts, matrix, ray, ...)` (shared); `TryHit(vehicle, ...)` wraps it. |
| A vessel or the editor's craft | `BrandTarget` (`Of(Vehicle)`, `Of(VehicleEditor)`): id, name, `PartTree`, assembly-to-ego matrix. `AutoBrander.Apply`, `BrandingLayer.RemoveFrom/LogosOn/TryAnchor`, the Vessel tab and `influenced.brand` take one. |
| Editor logos | `BrandingLayer.Editor.cs`: kept apart from vessel logos (`EditorLogos`, never in a game save's `influenced.json`), keyed by `EditorPartIds.IdOf(part)` read through `AccessTools.FieldRefAccess<VehicleEditor, EditorPartIds>("_partIds")`. Each frame, a logo whose part is no longer in `EditingSpace.Parts` is looked up once by id on the craft (an undo or redo rebuilt it); not found, it is removed (`DropEditorLogos`, counted in `EditorLogosDropped`). Each logo also keeps a checksum of its part's shape (the part's
scale and every sub-part's position, rotation and scale within it, `ShapeOf`, computed once per part per frame);
a changed checksum removes it. 300 idle frames on flexo-1i (57 logos) and the capsule (48) removed none. Composed with `EditingSpace.GetMatrixAsmb2Ego`. |
| Opening the editor on a vessel | the vessel's logos move into the editor (by part id). Its design tag is marked imported, so a vessel launched from a design does not get the design's logos twice. |
| Closing the editor | `LaunchHooks.EditorClosed` (the `VehicleEditor.Dispose` postfix, launched or not): each editor logo goes to the vessel whose `Parts` tree holds its part (`ExistingVehicle` after a launch or an edit), re-addressed with fresh `TreePath`s. |
| Saving | `DesignHooks` postfix on `UncompressedVehicleSave.FromRootPart`: writes `influenced.json` into the save folder (none when the craft has no logos; the game replaced the folder already), each logo addressed from the saved tree's root. |
| Loading | postfix on `UncompressedVehicleSave.Load`: tags the new `PartTree` (and its root `Part`) with the design. When that tree is the craft, the next frame imports the logos onto it (from its `influenced.json`), checking each part's template id. Undo and redo rebuild the tree; the tag is carried over when the root keeps its editor id. |
| Launch from the launch menu | the `CreateVehicleData.Apply` postfix raises `LaunchHooks.CreatingVehicle(id, Root)`; a tagged root gives the new vessel the design's logos (replacing any it had), and `TakeDesignLaunch` makes launch-time Auto apply skip it. |

Answers to the open questions above: the editor's craft is lit like a flown one (the decals look the same); a
design's `TreePath`s survive save, reload, launch and an edit round trip (the scenario checks all 48 logos come
back live each time), and a rerooted, trimmed design saves and launches with exactly the logos it kept; the
harness gained `editor.open`, `editor.load`, `editor.save`, `editor.exit`, `editor.state`, `editor.parts` and
`editor.edit` (delete, detach, reroot, move, rotate, scale, also of one sub-part), and `vehicle.spawn` is the
launch-menu path.

Not checked in the game yet: sharing a craft folder with another machine, and a part whose sub-parts the editor
animates (it would lose its logos at once; none seen so far).

