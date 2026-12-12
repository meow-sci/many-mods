# War Paint library

War Paint owns kitten material coloring for Unscience. Every painted EVA kitten, including native
crew and DOH spawns, has a named preset assignment and independent private GPU materials.

## Using the panel

1. Pick a preset in the filterable dropdown. **NEW...** asks for a name and creates a white preset; names must be
   unique. **(None)** clears the choice and discards unsaved previews without removing kitten assignments.
2. **Colours** has a colour for all materials (**APPLY TO ALL MATERIALS**) and, with a filter, one swatch per material,
   with alpha. Materials are discovered from live EVA kittens without painting or allocating GPU slots. Partial results
   retry every half second, including while paused. Discovery retries native bridge initialization and merges late
   body/attachment materials without replacing edits. Tint-only presets remain usable when no kitten is on EVA. Each
   target retains its own textures.
3. Edits preview at once on every kitten assigned to the preset. **SAVE CHANGES** is live only when the recipe differs
   from its saved colours and commits the global preset. Picking another preset or creating one discards unsaved
   previews and restores the saved colours.
4. **APPLY TO KITTENS...** opens a list of live kittens to switch on. It uses the current draft, including unsaved
   colours. Failed targets stay selected with an error for another try; successful ones are taken out of the selection.
5. **Painted kittens** lists kitten and preset names; **X** restores one kitten's original material bindings.
   **DELETE...** asks first, then removes the global preset, unsets every kitten assigned to it and clears the choice. A
   failed disk deletion leaves assignments intact.

**Show visor glass** (Visors, on by default) is a global setting: off hides the glass on every kitten, including newly
spawned ones. It works without a preset; helmet shells and vehicle glass remain native. Preset action confirmations and
errors use KSA's `DefaultCategory.Log` (Info/Error), with no persistent status label. Dialog validation stays next to
its input.

Presets live in `My Games/Kitten Space Agency/.unscience/war-paint-presets.json` in Documents,
separately from scene saves. File replacement is atomic. DOH reads the same library and carries the
preset name into each spawned kitten's assignment. Its prepared spawn recipe stays detached; reselect
in DOH to refresh that recipe after changing the library.

## Ownership and scene saves

`WarPaintService.Shared` applies named recipes, previews all matching assignments, deletes presets
with their assignments, unsets paint and returns detached snapshots. Legacy API callers without a
name import/reuse a named preset rather than creating anonymous paint. `PaintPresetEditor` owns
selection, detached draft, saved baseline, dirty comparison and preview rollback separately from ImGui.
`DescribeMaterials` reads original binding roles; it never binds/clones/writes native materials.

`Materials/` owns cloning, GPU uploads, pool accounting and release. Original renderable bindings
are retained. Unset restores still-owned bindings before freeing slots. Allocation preserves KSA's
64-slot material reserve; insufficient budgets leave original bindings intact. Missing/incompatible
source+slot roles report an error instead of coloring a different material. Legacy exact-name
recipes remain accepted.

The unchanged `war-paint` v1/order85 scene participant adds an optional `PresetName` to each existing
vehicle/character/recipe record. Effective live colors, including unsaved previews, remain scene
state. Alpha uses the existing RGBA recipe fields in presets and scenes. Replay preserves those
colors without overwriting an existing global preset. Missing global entries are recovered from
the scene snapshot; earlier nameless v1 and DOH/Humble recipes import
named presets. Consequently an older save can recover a preset deleted after that save was written.
Malformed/unresolved records warn and retain their original payload. Repeated reconstruction reuses
only exact surviving owned assets and clears stale bindings. Vanilla/new scenes remove assignments.

Visor draw ownership is `KittenVisorPatches` in this library. Both Unscience's consolidated patcher
and the War Paint development host install/remove the existing per-view visor draw gate. For save
compatibility the global flag still round-trips through `humble-arteest` v1 `HideVisor`; that adapter
continues resetting/restoring it, even though Humble Arteest has no visor UI or patch. No save ID,
field or version changes. New scenes and War Paint unload restore shown glass.

Selection, brush, filters, dialog selection and the editor's saved baseline are transient and reset
on scene replacement. The global library remains outside sidecars. Only the Unscience host registers
scene persistence; the [development host](../war-paint/README.md) supplies UI/global storage.

## Validation

`war-paint.tests` links the production service, editor, library and scene adapter. Checks cover
preview/save/discard/delete across multiple kittens, write failures, named/legacy scene replay and
native ownership fixtures. Managed checks and compilation do not prove native Vulkan rendering or
pixel layout. See the [acceptance checklist](../docs/plans/WAR_PAINT_PRESET_EDITOR.md) for in-game checks.
