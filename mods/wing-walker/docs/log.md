# Update log

* 2026-12-18 — The shared open-seat module's rover consumer moved from ooo-launch-complex to OutOfOptions. [Overview](overview.md) records its new owner.

## 2026-12-16 (shared open-seat drawing)
* **Update**: [Overview](overview.md) and `lib/README.md`: the crew drawing, helmet and editor release moved to the repository's `shared/ExternalCrew/` (ooo-launch-complex uses it for its rover seats); Wing Walker keeps its standing posture and stats through the shared hooks. The `smoke`, `riders`, `editor`, `boarding`, `probe` and `saves` scenarios passed unchanged on KSA 6067, and `riders` and `editor` again with ooo-launch-complex loaded.

## 2026-12-11 (Beverage Cooler)
* **Update**: The cooler's part icon shows the whole cooler, lid open, in both finishes: [overview](overview.md) explains the appended sub-parts, the icon-only models and the lid's rest pose; [game tests](game-tests.md) check the icon's meshes and every lid piece.
* **Add**: The Beverage Cooler moved here from unscience: its [page](beverage-cooler.md), [integration scope](scope/beverage-cooler.md) and [acceptance plan](plans/BEVERAGE_COOLER.md). [Overview](overview.md) (payload, editor category, icon) and [game tests](game-tests.md) (`cooler` scenario, `wingwalker.cooler`, the `ww-cooler` design) cover it.

## 2026-12-11
* **Update**: [Overview](overview.md) gains the console-style info window and the Wing Walker editor category and part icons (one `PartModel` per sub-part, the appended `ChairFrame` slot, `ThumbnailRotation`); [game tests](game-tests.md) add `wingwalker.window`, the parts/category/window state and the smoke checks; [scope](scope/wing-walker.md) records the new tag and sixth slot.
* **Add**: [Testing Wing Walker in the game](game-tests.md): `wingwalker.*` harness commands, seven scenarios and the `ww-pair` design; the test designs no longer carry crew. All seven scenarios ran in the game the same day; the [compatibility review](ksa-6067-compatibility.md) records the scripted run.
* **Update**: [KSA 6067 compatibility review](ksa-6067-compatibility.md) records the in-game harness run; rider test designs added under `tests/game/vehicles/`.
* **Add**: [KSA 6067 compatibility review](ksa-6067-compatibility.md). The game touchpoints and upgrade checklist now live in the repository corpus, [docs/upgrade-ksa/mods/wing-walker.md](../../../docs/upgrade-ksa/mods/wing-walker.md); [scope](scope/wing-walker.md) links to it and records the 6067 verification.

## 2026-12-06
* **Create**: Bundle created during the move into many-mods, when Wing Walker left unscience to become its own mod; added [Overview](overview.md). The validation plan and integration scope came from unscience's `plans/` and `scope/`.
