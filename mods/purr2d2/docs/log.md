# Update log

## 2026-12-24 (KSA 2026.12.16.6121)
* **Update**: `COMPATIBILITY.md` has the 6121 audit of the mesh growth gate; `game-tests.md` the results on 6121 and how the beach rocks were cut; `ACCEPTANCE.md` the evidence.

## 2026-12-12 (the mass never stops a cut)
* **Update**: `research-slicing-physics.md` has why no mass is compared any more, and loses the checks; `research-slicing.md` loses mass from what can stop a cut; `game-tests.md` has the cars of the KSACars mod with its code running, and that the launch pad is higher than the terrain; `ACCEPTANCE.md` has the evidence. The mod's `AGENTS.md` has the rule.

## 2026-12-12 (time between cuts)
* **Update**: `research-slicing-physics.md` has the time between cuts; `settings-window.md` its row; `game-tests.md` the longer `swing-contact`, new `purr2d2.swings` fields and results; `ACCEPTANCE.md` the evidence.

## 2026-12-12 (less stutter after cuts)
* **Update**: `slice-performance.md` has why frames are long after a cut, what was changed and measured, and how to measure it; `COMPATIBILITY.md` has four new rows; `game-tests.md` has the results and `game-profiler`'s frame rate; `ACCEPTANCE.md` has the evidence.

## 2026-12-12 (save data versions)
* **Update**: `saved-pieces.md` has the one version of everything the mod keeps with a save and what happens to saves of other versions; `persistence.md` points to it. `research-slicing.md` and `slice-performance.md` lose reading older pieces; `COMPATIBILITY.md` loses the hover repair of old fragments and the conversion of old XML; `game-tests.md` has the `saves-outdated` scenario; `ACCEPTANCE.md` has the results. The mod's `AGENTS.md` has the rule to raise the version.

## 2026-12-12 (sliced pieces in saves)
* **Create**: `saved-pieces.md`, where the meshes of sliced pieces live now: in memory, and beside a save only when the player turns that on; loading without them, deleting them, and the workaround for more than 128 physics bodies.
* **Update**: `persistence.md`, `research-slicing.md`, `slice-performance.md` and `force-breakup.md` lose the files in `Generated/Slices` and the disk budget; `settings-window.md` has the Saved Games part; `COMPATIBILITY.md` has its two new rows; `game-tests.md` has `purr2d2.pieces` and the `saves-restored` and `saves-cleaned` scenarios; `ACCEPTANCE.md` has the results.

## 2026-12-12 (reliable swings)
* **Update**: `research-slicing-physics.md` describes the new swing detection and several cuts at once in "Cuts by touch" in place of the budgeted probe; `research-slicing.md` has how the cut plane follows the swing, with measurements; `game-tests.md` has the `swing-contact` scenario and the `purr2d2.face`, `purr2d2.swing` and `purr2d2.swings` commands; `ACCEPTANCE.md` has the before and after numbers. `IMPLEMENTATION_PLAN.md`, `research-cutting.md`, `COMPATIBILITY.md`, `overview.md`, `releases.md` and `settings-window.md` lose the selectable detectors, cut planes and processing modes, Clutter Coverage, the cached ribbon and the replay tool; the two plans that proposed them say they are superseded.

## 2026-12-12 (new slicer)
* **Update**: `research-slicing.md` is rewritten for the new slicer, which takes any mesh and cuts exactly one plane. `slice-performance.md` has its timings; `research-slicing-physics.md`, `research-cutting.md` and `IMPLEMENTATION_PLAN.md` lose the candidate planes, refusals and the subpart breakup. `releases.md` lists `check_slices.py`, which replaces the stock and clutter slice checks.

## 2026-12-12 (profiler rows, faster slicing)
* **Update**: `slice-performance.md` starts with where a slice spends its time now, how to measure it and what the slicing rework saved; `research-slicing.md` (worker threads, upload pacing), `game-tests.md` (`purr2d2.perf`, the `game-profiler` and `slice-swing` scenarios, steadier `slice-clutter`), `COMPATIBILITY.md` (profiler row), `ACCEPTANCE.md`.

## 2026-12-11 (console-style windows)
* **Create**: `settings-window.md`, the settings and kitten saber windows in the game's console style (section rail, region headers with gaps, short text only) and their `windows` scenario.
* **Update**: `game-tests.md` (`purr2d2.window`, the `windows` scenario and its results), `research-saber-overlay.md` and `hud-layout.md` (where the windows' controls now live), `ACCEPTANCE.md`.

## 2026-12-11 (Mods menu)
* **Update**: The purr2d2 menu moved from the game's menu bar into StarMap's Mods menu (Mods > purr2d2 > Enabled, Kitten List, The Furce HUD, Big Fucking Laster 9000 HUD, Arrange HUD, Reset HUD layout, Settings) through `shared/ModsMenu`; `overview.md`, `research-saber-overlay.md` and `ACCEPTANCE.md` say so.

## 2026-12-11
* **Create**: `game-tests.md`, the harness layer (`purr2d2-pod`, clutter collisions on, `purr2d2-rt` profile), the `purr2d2.*` bridge commands and the smoke, slice-part, slice-clutter, growth and saves scenarios with their 6067 results.
* **Update**: `overview.md` harness section, `ACCEPTANCE.md` 6067 items ticked from the scenarios plus the clutter click fix, `ksa-6067-compatibility.md` in-game results and test plan.
* **Create**: `ksa-6067-compatibility.md`, the KSA 5949 → 6067 review (clutter sweep API, tint marker bit 14, deferred pre-pass tint and foliage, arena-backed collider meshes, mesh-growth storage usage and re-pin).
* **Update**: `COMPATIBILITY.md` rows for 6067 and its "Updating the game" step now point at the repository touchpoint map `docs/upgrade-ksa/mods/purr2d2.md`, which replaces the old `upgrade-ksa` skill; `research-rendering.md` gained the 6067 bit/deferred/collider section; `ACCEPTANCE.md` links the 6067 record.

## 2026-12-06
* **Create**: Bundle created during the move into many-mods: frontmatter added to every existing document, `overview.md` and `index.md` added, `releases.md` rewritten as Purr2D2's checks and release specifics (repository-wide release facts now live in `../../../docs/releases.md`), and the three implemented plans marked deprecated.
