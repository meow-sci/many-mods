# Wobbly Windows: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `wobbly-windows`.
- The mod rewrites live ImGui draw data every frame: keep the warm path allocation-free (a check enforces it)
  and keep restoration transactional so a failure never corrupts the game's draw lists.
- In-game checks are scripted: `wobble.*` bridge commands and `tests/game/scenarios/`, listed in
  [docs/game-tests.md](docs/game-tests.md). A feature change extends the scenario that proves it. The commands only
  read counters on the per-frame path; keep it that way.
- KSA upgrades follow [docs/upgrade-ksa/procedure.md](../../docs/upgrade-ksa/procedure.md) with this mod's
  touchpoint map, [docs/upgrade-ksa/mods/wobbly-windows.md](../../docs/upgrade-ksa/mods/wobbly-windows.md)
  (keep its rows current when a game touchpoint changes). Each upgrade writes its review as an entry in
  that map's upgrade history, moves `Compatibility.ReferenceGameBuild` (diagnostic, not
  a gate; `smoke.json` expects it too) and updates the target in `docs/releases.md`.
