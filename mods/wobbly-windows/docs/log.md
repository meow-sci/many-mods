# Update log

## 2026-12-24
* **Update**: [Testing Wobbly Windows in the game](game-tests.md), [Release maintenance](releases.md) and [Implementation research](implementation-research.md) point at KSA 2026.12.16.6121; from this build on the review is the entry in the touchpoint map's upgrade history.

## 2026-12-11 (console style)
* **Update**: [Overview](overview.md) describes the settings window, now in the game's console style (`ConsoleStyle` shell, `MSC-WOB` signature, WOBBLE / WINDOWS / DIAGNOSTICS tabs). [Testing Wobbly Windows in the game](game-tests.md) adds the `settings-window` scenario, `wobble.state` `settingsUi`, `wobble.settings` `tab`, the window's new ImGui name `##WobblyWindows.Settings`, and the run where all nine scenarios pass.

## 2026-12-11 (Mods menu)
* **Update**: The menu moved from its own top-level "Wobbly Windows" menu into StarMap's Mods menu (Mods > Wobbly Windows > Enabled, Settings) through `shared/ModsMenu`. [Testing Wobbly Windows in the game](game-tests.md) documents the new `wobble.state` menu fields (`modsHeader`, `modsOpen`) and the `menu` scenario's Mods-first path (not yet run live).

## 2026-12-11
* **Update**: [Testing Wobbly Windows in the game](game-tests.md) records the first live run (all eight scenarios pass) and the placements 6067's full-height windows need; [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) records the scripted in-game pass.
* **Create**: Added [Testing Wobbly Windows in the game](game-tests.md): `wobble.*` bridge commands (`src/Runtime/AgentCommands.cs`) and eight harness scenarios in `tests/game/scenarios/`.
* **Create**: Added [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md); compatibility reviews now get their own concept, and the game touchpoints moved to `docs/upgrade-ksa/mods/wobbly-windows.md` (replacing the former repository's `upgrade-ksa` skill).
* **Update**: [Release maintenance](releases.md) and [Implementation research](implementation-research.md) point at the 6067 target.
* **Update**: [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) records the first in-game pass on Windows.

## 2026-12-06
* **Create**: Bundle created during the move into many-mods; added [Overview](overview.md).
