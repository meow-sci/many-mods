# Update log

## 2026-12-30
* Documented broad lunar brightening and Martian dust clearing in INTEGRATION.md. Extended the relief and exhaust camera checks in game-tests.md and recorded the distance comparisons in VALIDATION.md.

## 2026-12-29
* Documented seeded soil relief, landing observations and the direct sunlight hook in INTEGRATION.md. Updated tuning, validation and the game touchpoint map.
* Added a matched-camera relief scenario for Luna and Mars, documented in game-tests.md and the upgrade map.

## 2026-12-24
* **Update**: Blasto targets KSA 2026.12.16.6121, which needed no code fix. INTEGRATION.md, VALIDATION.md, game-tests.md, overview.md, README.md and AGENTS.md follow; from this build on the review is the entry in the root touchpoint map's upgrade history.

## 2026-12-22
* **Update**: Blasto builds its terrain shaders on another mod's version when there is one (EarthStream lost its ground imagery and city lights). INTEGRATION.md, game-tests.md (recipe with EarthStream, live run), README.md and the root touchpoint map follow.

## 2026-12-13
* **Update**: The mod id is `blasto` everywhere: installed folder, `ModId`, `mod.toml` name and ZIP were `Blasto`. Blasto stays the display and assembly name. overview.md, VALIDATION.md and game-tests.md follow.

## 2026-12-11
* **Update**: The window takes the open tab's height when it opens and when the tab changes (`ConsoleWindowFit` in `shared/ConsoleUi`); the root touchpoint map says so.
* **Update**: The window is drawn in the game's console style (MSC-BLS, EFFECTS / TUNING / DIAGNOSTICS tabs, messages in the footer) with `shared/ConsoleUi`; game-tests.md (`blasto.window tab`, the window scenario's new pictures and texts), overview.md, VALIDATION.md, README.md and the root touchpoint map follow.
* **Update**: game-tests.md records the first live run of all eight scenarios (times, pass counts, the pointer release in every prelude). ksa-6067-compatibility.md and VALIDATION.md add what the scenarios covered. The window is now opened from StarMap's Mods menu (Mods > Blasto); README.md, game-tests.md and the root touchpoint map follow.
* **Create**: game-tests.md (harness layer and `blasto-reflections` profile, `blasto.*` bridge commands in `src/Harness/AgentCommands.cs`, eight scenarios in `tests/game/scenarios/`). overview.md and VALIDATION.md point at it.
* **Update**: ksa-6067-compatibility.md and VALIDATION.md record the in-game harness run on 6067 (what passed and what is still untested).
* **Create**: ksa-6067-compatibility.md (KSA 2026.11.25.5949 -> 2026.12.7.6067 review). INTEGRATION.md, VALIDATION.md and overview.md updated for 6067; the coupling catalog of the standalone repository's `upgrade-ksa` skill now lives in the root touchpoint map `docs/upgrade-ksa/mods/blasto.md`.

## 2026-12-06
* **Create**: Bundle created during the move into many-mods (IMPLEMENTATION_PLAN.md, INTEGRATION.md and VALIDATION.md moved from the repository root into docs/; overview and the KSA 5949 compatibility review added).
