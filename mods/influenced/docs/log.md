# Update log

## 2026-12-24
* **Update**: [Testing Influenced in the game](game-tests.md): quitting after logos were drawn no longer ends in a fatal error (`ShutdownHook` frees the logo renderer before the game disposes its own), and how to check it.
* **Update**: [Testing Influenced in the game](game-tests.md) and [Branding in the vehicle editor](vehicle-editor.md) cover KSA 2026.12.16.6121 (screen space shadows on logos); from this build on the review is the entry in the touchpoint map's upgrade history.

## 2026-12-11
* **Update**: [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) records the in-game runs on 6067 (every scenario passed with MSAA off and with MSAA x2, SSAO and vessel reflections; pictures match 5949).
* **Create**: [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md): the shared decal pass reads the g-buffer normals (`OpaquePrePassData.Target` is gone) and names the D32S8 depth's layout; lighting re-checked against the deferred `PbrMaterial.frag`; in-game checks pending. [Index](index.md) gains a Game upgrades section pointing at `docs/upgrade-ksa/mods/influenced.md`.
* **Update**: [Testing Influenced in the game](game-tests.md) and [Branding in the vehicle editor](vehicle-editor.md) name the deferred lighting pass of KSA 6067.

## 2026-12-10
* **Update**: [Overview](overview.md): a placing click's release is consumed too (the editor picked the part up on it). [Testing Influenced in the game](game-tests.md): editor-place clicks through the game's callbacks (`ui.pointer` `game`).
* **Update**: [Overview](overview.md): logos placed by hand wrap round a curved hull (`TryMeasureCurve`, `DecalFrame.TryWrap`, R toggles it); `influenced.state` reports each logo's `wrap`.
* **Update**: [Overview](overview.md): the Vessel tab's list is numbered, is the draw order and reorders by dragging (`MoveNextTo`). [Testing Influenced in the game](game-tests.md) adds the `reorder` scenario.

## 2026-12-09
* **Update**: [Overview](overview.md): logos are drawn before the sun bloom, so the glare lies over them as over the hull. [Testing Influenced in the game](game-tests.md) adds the `backlit` scenario.
* **Update**: [Overview](overview.md): place mode shows "Loading. . ." while a new image builds and waits for it before placing. [Testing Influenced in the game](game-tests.md): the gifs scenario checks it (`big-spinner.gif`, `touchImages`, `placing.image`) and warms the Edit row before measuring allocations.
* **Update**: [Overview](overview.md): GIF logos (animated in an atlas, per-logo Animate and Speed, the Vessel tab's Edit row), images built to BC7 off the game thread and cached in `cache/images/`. [Testing Influenced in the game](game-tests.md) adds the test GIFs, the `gifs` scenario, `imageDir` (was `pngDir`) and the animation state.
* **Update**: [Overview](overview.md): Influencer plans on samples of the hull (`HullSampler`, `InfluencerPlanner`) instead of the bounding cylinder, so side boosters are covered; `ReplaceAuto`. [Testing Influenced in the game](game-tests.md) adds the zimple vehicle, the `influencer-coverage` scenario, `influenced.coverage` and `influenced.brand`'s `seed`, `ms` and `timings`.
* **Update**: [Overview](overview.md): the logo pane fits the window at any Thumb Size; Create Brand and Import Image... (renamed); the import window in the console style. [Testing Influenced in the game](game-tests.md) adds `logoPaneOverflow` and `thumbScale`, and the window scenario checks the biggest previews.
* **Update**: [Branding in the vehicle editor](vehicle-editor.md), [Overview](overview.md): place mode works in the editor, and placing a logo again from the Vessel tab too; [Testing Influenced in the game](game-tests.md) adds the `editor-place` scenario and each logo's `screen` point.
* **Update**: [Overview](overview.md): the Vessel tab's rows highlight their logo in red, place it again on a click (`BeginReplace`), and remove it with a yellow X. [Testing Influenced in the game](game-tests.md) adds the `vessel-tab` scenario, the `highlighted`, `replacing`, `hidden`, `position` and `vesselRow` state, and `windowPos`.
* **Update**: [Overview](overview.md), [Branding in the vehicle editor](vehicle-editor.md): placed logos are stored with each game save (`influenced.json` in its folder, `SaveHooks`), no longer in a mod-wide `placed-logos.json`; designs keep only their own `influenced.json` (the `designs/` copy is gone); the "NotTasteful" name is no longer read. [Testing Influenced in the game](game-tests.md) adds the `saves` scenario and `lastSaveEvent`.
* **Update**: [Overview](overview.md): logos load at the size the player made them (no downscale).
* **Update**: [Overview](overview.md) records the second performance pass (numbers in flight and in the editor, 0 bytes a frame) and the 1024 px logo cap.
* **Update**: [Overview](overview.md): the RocketWerkz PNGs are at most 1024 px on the long edge.
* **Update**: [Testing Influenced in the game](game-tests.md) records the smooth-lighting fix (logos lit with the game's pre-pass normals, not per-triangle ones).
* **Update**: [Overview](overview.md) adds the built-in RocketWerkz brand (shipped `brands/`, installed once, `InstalledBuiltInBrands`); [Testing Influenced in the game](game-tests.md) records the checks.
* **Update**: [Branding in the vehicle editor](vehicle-editor.md): moving or turning a part keeps its logos, rescaling or rearranging it removes them; [Testing Influenced in the game](game-tests.md) adds those checks.
* **Update**: [Branding in the vehicle editor](vehicle-editor.md) and [Overview](overview.md): a logo whose part is deleted or taken off the craft is removed; [Testing Influenced in the game](game-tests.md) adds the part-edit checks.
* **Update**: [Branding in the vehicle editor](vehicle-editor.md) records step 1 as built; [Overview](overview.md) adds the editor hooks, `designs/` and the Vessel tab in the editor; [Testing Influenced in the game](game-tests.md) adds the `editor` scenario, the new state fields and grabbing the editor with `PrintWindow`.
* **Update**: [Overview](overview.md) and [Testing Influenced in the game](game-tests.md) call the middle amount "Tacky" (was "Not Tasteful"; settings.json still reads the old name).
* **Update**: [Overview](overview.md) notes the window's section gaps.
* **Update**: [Overview](overview.md) adds "Allocations" (0 bytes a frame, what the profiler's Alloc column means, patterns to avoid); [Testing Influenced in the game](game-tests.md) records the allocation checks.
* **Update**: [Overview](overview.md) describes the window in the game's console style and its pitfalls; [Testing Influenced in the game](game-tests.md) records the runs.
* **Create**: [Branding in the vehicle editor](vehicle-editor.md), a design study (research only).
* **Update**: [Overview](overview.md) describes the profiler rows and their cost; [Testing Influenced in the game](game-tests.md) adds the `game-profiler` scenario and `gameProfiler` state.
* **Update**: [Overview](overview.md) says how logos are lit; [Testing Influenced in the game](game-tests.md) adds the `lighting` scenario.
* **Update**: [Overview](overview.md) notes the InputText length quirk behind the Confirm fix; [Testing Influenced in the game](game-tests.md) adds the mouse-driven `dialogs` scenario and the `ui` button map.
* **Update**: [Overview](overview.md) adds the Thumb Size slider; [Testing Influenced in the game](game-tests.md) checks previews in view rather than cached.
* **Update**: [Overview](overview.md) adds the window (tabs, shared brand selection, clipped preview pane, thumbnail eviction); [Testing Influenced in the game](game-tests.md) adds the window scenario and the new setup and state fields.

## 2026-12-08
* **Update**: [Overview](overview.md) explains the anchor frame and part scale; [Testing Influenced in the game](game-tests.md) adds the scaled-parts scenario and `influenced.state`'s `shape`.
* **Create**: Bundle created with the mod; added [Overview](overview.md) and [Testing Influenced in the game](game-tests.md).
