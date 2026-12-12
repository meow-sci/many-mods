# Wing Walker: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `wing-walker`.
- Never rename the part IDs (`Unscience_WingWalker_*`, `Unscience_Cooler_*`), module keys, mesh/texture paths or
  subpart order in `assets/WingWalker.xml` and `assets/BeverageCooler.xml`: saved craft reference them, and sub-part module data loads by position. New sub-parts
  go at the end (as `ChairFrame` did). The `Unscience_` prefix is historical.
- One drawn `PartModel` per sub-part: the editor's part icon draws only the last one of each. The cooler's `ShadowProxy`
  `...Icon` models and its lid's open rest pose are for the icon alone (docs/overview.md).
  The cooler predates the rule: its three models per sub-part are fixed by the variant and cache checks.
- Every part carries only the `Wing Walker` editor tag. It is defined in `WingWalker.xml`, so `mod.toml` lists that
  file first.
- Wing Walker adds no save sidecar; KSA owns part, seat, crew and life-support state. Keep it that way.
- `ISubmod`, `SubmodUI` and `HotkeyGuard` come from `shared/KsaAbstractions/` (also compiled into unscience);
  never reference unscience projects or ship an unscience assembly name.
- A change to a game integration point updates `docs/scope/wing-walker.md` and its row in the touchpoint map
  [docs/upgrade-ksa/mods/wing-walker.md](../../docs/upgrade-ksa/mods/wing-walker.md). A KSA upgrade follows that map
  (fast path, high-risk rows, in-game acceptance) and re-runs the native checks in `tests/WingWalker.NativeTests`
  locally; record the hop in `docs/ksa-<build>-compatibility.md`.
- A feature change updates its scenario in `tests/game/scenarios/` and [docs/game-tests.md](docs/game-tests.md);
  test designs carry no crew (removing a crewed vessel kills its kittens), scenarios seat kittens with
  `wingwalker.assign kitten=auto` and empty the seats again.
- After rebuilding art, run `python3 mods/wing-walker/tools/check-chair-assets.py` and `check-cooler-assets.py`.
