# Update log

## 2026-12-24 (KSA 2026.12.16.6121)
* **Creation**: [KSA 6121 compatibility review](ksa-6121-compatibility.md), listed in the [index](index.md).
* **Update**: 6121 sections in every [scope](scope/FULL_SCOPE.md) area, [game tests](game-tests.md) (results, `dropdowns` and `pages` fixes), [REPOSITORY_INDEX](REPOSITORY_INDEX.md) and [known issues](ISSUES.md).

## 2026-12-11 (hideable feature list)
* **Update**: The Toolbox's feature list can be hidden: [overview](overview.md), the `toolbox-list` scenario and `unscience.window` `list` in [game tests](game-tests.md), and the [player README](../unscience/README.md).

## 2026-12-11 (Beverage Cooler moved out)
* **Deprecate**: The Beverage Cooler is part of [Wing Walker](../../wing-walker/docs/beverage-cooler.md) now. Its scope page, acceptance checks, `unscience.cooler` command and `cooler` scenario went with it; updated [overview](overview.md), [REPOSITORY_INDEX](REPOSITORY_INDEX.md), [game tests](game-tests.md) (twelve scenarios), [saves scope](scope/saves.md) and [game integration surface](scope/game-integration-surface.md).

## 2026-12-11 (console-style Toolbox)
* **Update**: The Toolbox and every panel use the game's console style: a searchable list of features with one page each (`unscience/ToolboxWindow.cs`), page frame, pickers and dialogs in `ksa-abstractions.lib/Ui/`, controls from `shared/ConsoleUi`. Skittles has its own theme editor. Updated [overview](overview.md), [REPOSITORY_INDEX](REPOSITORY_INDEX.md), the [architecture](scope/00-architecture-and-abstractions.md) and [UI](scope/ui-customization.md) scopes, the feature READMEs' control names, and the feature template.
* **Update**: [Testing unscience in the game](game-tests.md): new `dropdowns` and `pages` scenarios, the `unscience.ui` command, `unscience.window` with `page` and `tour`; all thirteen scenarios pass on 6067.

## 2026-12-11 (live run on 6067)
* **Update**: [Testing unscience in the game](game-tests.md): first live run, all eleven scenarios pass on KSA 6067; results table, history, the new `unscience-probe-1` test design, the bridge's `shown` field, and Blinky no-signal no longer listed as unscriptable.
* **Update**: [KSA 6067 compatibility review](ksa-6067-compatibility.md): live results, and the three defects found and fixed in the game (Hot Pursuit window size, Pebbles commit point, War Paint startup log).
* **Update**: [Camera scope](scope/camera.md) and [ground clutter scope](scope/ground-clutter.md) for the Hot Pursuit window fit and Pebbles' `BeforePhysics` commit; [architecture scope](scope/00-architecture-and-abstractions.md) Pebbles lifecycle line.

## 2026-12-11 (Thug Life lift)
* **Update**: Thug Life's renderer, slide and kitten pose moved to the repository's `shared/ThugLife` module (source-shared, internal) so Spacecat Spiff can put the same sunglasses on its kitten; `thug-life.lib` keeps the panel, the **animate thug** button and the `thug-life` save participant, with no change for players. Updated [REPOSITORY_INDEX](REPOSITORY_INDEX.md), [pixel-grids-and-render scope](scope/pixel-grids-and-render.md) (and its stale "no persistence" note), [integration surface](scope/game-integration-surface.md) paths, and the thug-life READMEs; the touchpoint rows moved to the root `docs/upgrade-ksa/mods/shared.md`.

## 2026-12-11 (Mods menu)
* **Update**: Unscience's menu moved into StarMap's Mods menu: one entry, Mods > Unscience, with Toolbox (the window, as F11) and the Don't Stifle Me submenu below it, drawn by the host through `shared/ModsMenu` (`unscience/UnscienceMenu.cs`; submods add submenus through `ksa-abstractions.lib/IModsMenuEntries.cs`). The standalone dont-stifle-me and jplrepo development hosts draw Mods > Don't Stifle Me and Mods > JPL Repo; jplrepo's `DrawMenuBar` transpiler is gone. Updated [overview](overview.md), [REPOSITORY_INDEX](REPOSITORY_INDEX.md), [architecture scope](scope/00-architecture-and-abstractions.md), [part editor scope](scope/part-editor-and-robotics.md), [integration surface](scope/game-integration-surface.md), [FULL_SCOPE](scope/FULL_SCOPE.md) and [game-tests](game-tests.md) (the `unscience.menu` command and `menu` scenario, not yet run in the game).

## 2026-12-11
* **Move**: Iron Man left unscience for its own mod, Spacecat Spiff (`mods/spacecat-spiff/docs/`); `scope/iron-man.md` deleted and Iron Man rows and sections removed from the READMEs, [overview](overview.md), [game-tests](game-tests.md) (the `iron-man` scenario and `unscience.ironMan` command), scope, ISSUES, REPOSITORY_INDEX, TODOs and the [6067 review](ksa-6067-compatibility.md) (one-line pointers kept; no Iron Man save compatibility anywhere: Spacecat Spiff is a separate mod with its own save format, and unscience treats leftover Iron Man records like any unknown record); 31 submods. `plans/iron-man/` stays as history.
* **Create**: [Testing unscience in the game](game-tests.md): the `unscience.*` harness bridge commands and eleven scenarios in `tests/game/scenarios/`, one per KSA 6067 acceptance item plus suite readiness and every panel; not yet run in the game.
* **Update**: [Architecture scope](scope/00-architecture-and-abstractions.md): `KsaPaths.UserDataDir` follows `Constants.DocumentsFolderPath` (StarMap `-InstancePath`), and the entry project carries the harness bridge commands.
* **Create**: [KSA 6067 compatibility review](ksa-6067-compatibility.md) at the bundle root; it is now the current compatibility concept and the 5949 review moves to Historical.
* **Move**: The old repository's `upgrade-ksa` skill is replaced by the repository-root touchpoint map `docs/upgrade-ksa/mods/unscience.md`; [AGENTS.md](../AGENTS.md), [maintenance rules](maintenance-rules.md) and [FULL_SCOPE](scope/FULL_SCOPE.md) point at it.
* **Update**: Every scope area, ISSUES, REPOSITORY_INDEX, saves acceptance and the affected library READMEs re-checked against KSA 6067; [decals](scope/decals.md) now points at the shared ProjectedDecals rows instead of restating them.
* **Delete**: Remaining Wing Walker rows and sections removed from scope, ISSUES, REPOSITORY_INDEX and saves acceptance (one-line pointers kept); Wing Walker lives in `mods/wing-walker/docs/`.

## 2026-12-09
* **Update**: [Decals scope](scope/decals.md) notes that the shared decal pass now records before sunbloom.
* **Update**: [Decals scope](scope/decals.md) notes that decal lighting (cloud shadows, ambient) was fixed in `shared/ProjectedDecals`.

## 2026-12-06
* **Create**: Bundle created during the move into many-mods: `plans/`, `scope/`, `REPOSITORY_INDEX.md`, `ISSUES.md`, `TODOs.md` and `NAVBALL_INFO.md` moved under `docs/`; frontmatter added to every concept; added [Overview](overview.md) and sub-folder indexes.
* **Move**: Wing Walker's plan and integration scope moved to the `wing-walker` mod (`mods/wing-walker/docs/`).
