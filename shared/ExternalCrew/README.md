# Shared open-seat crew (source)

KSA draws the crew of a seat only inside the controlled vessel's interior pass and, in the editor, not at all; a seat out in
the open also needs the kitten in its helmet. This module does that for seats a consumer calls its own. Lifted out of Wing
Walker's patches; compiled into each consumer through `ExternalCrew.props`, as `internal` types in `MeowSci.ExternalCrew`.

Consumers: wing-walker (its two mount templates by id, plus its standing posture through the hooks) and OutOfOptions (any part
whose XML carries `<OutOfOptionsSeat Key="OpenSeat" />`).

| File | What it is |
| --- | --- |
| `ExternalCrewHooks.cs` | What a consumer brings: `IsOwnSeat(IVASeat)`, `LogName`, `Count(ExternalCrewEvent)` for its stats, `BeginAppearance` / `FinishAppearance` to change and restore a kitten's posture inside the draw (recorded in `ExternalCrewPose` first, so a throw is still undone), `Reset` for its caches. |
| `ExternalCrewPatches.cs` | `Apply(harmony, hooks, more)` / `Remove(harmony)`, `IsApplied`, `LastError`; `Required` and `AddPatch` for the consumer's own extra patches, which `Remove` and a failed `Apply` also take out. The seat prefix/finalizer on `IVASeat.UpdateSeatedRenderable` marks an own seat for the kitten draw. |
| `ExternalCrewPatches.Rendering.cs` | Postfix on `SuperMeshRenderSystem.ClearBuckets`: submits own seats of every vessel but the controlled one (stock draws that one) and of the editor's craft and loose part trees, with the vessel reflection probe flag stock passes, and leaves the probe's own vessel out of its faces. Render errors are logged once. |
| `ExternalCrewPatches.Appearance.cs` | Prefix/finalizer on `KittenRenderable.UpdateRenderData` for a kitten in an own seat: helmet on, helmet ears, helmet and visor hidden when the head is hidden (own first-person view), everything restored after the draw. Reads `_characterAvatar`, `_catEarAnim`, `_catConditionAnim`, `_seatedIdleAnim`, `_groundIdleAnim` (checked by name and type in `Apply`). |
| `ExternalCrewPatches.Editor.cs` | Prefix/postfix on `VehicleEditor.OnMouseButton` and a prefix on `PartCloner.Gather`: a picked-up, newly selected, gizmo-grabbed or copied own seat lets its kitten go (one history step), so no kitten sits in two places. |

## Two consumers at once

Each consumer's copy is its own type in its own assembly: its own static state, its own Harmony id (the consumer's), its
own patch methods. Both copies patch the same game methods; each copy's seat prefix marks only its own seats and each
copy's `ClearBuckets` postfix submits only its own seats, so no seat is drawn twice as long as no seat is claimed by
both (OutOfOptions claims parts by their `OutOfOptionsSeat` element, Wing Walker by its two part ids). Unloading one takes out
only its own patches (`Harmony.Unpatch(target, method)`).

## Game touchpoints

Each consumer lists these in its row of `docs/upgrade-ksa/mods/<id>.md`; the module's own rows are in
`docs/upgrade-ksa/mods/shared.md`.
