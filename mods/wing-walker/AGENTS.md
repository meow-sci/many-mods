# Wing Walker: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `wing-walker`.
- Never rename the part IDs (`Unscience_WingWalker_*`), mesh/texture paths or subpart order in
  `assets/WingWalker.xml`: saved craft reference them. The `Unscience_` prefix is historical.
- Wing Walker adds no save sidecar; KSA owns part, seat, crew and life-support state. Keep it that way.
- `ISubmod`, `SubmodUI` and `HotkeyGuard` come from `shared/KsaAbstractions/` (also compiled into unscience);
  never reference unscience projects or ship an unscience assembly name.
- A change to a game integration point updates `docs/scope/wing-walker.md`; KSA upgrades also re-run the native
  checks in `tests/WingWalker.NativeTests` locally.
- After rebuilding art, run `python3 mods/wing-walker/tools/check-chair-assets.py`.
