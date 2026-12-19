# pre-game: agent notes and constitution

Read the root [AGENTS.md](../../AGENTS.md), the [overview](docs/overview.md), [known issues](docs/known-issues.md) and
[OKF index](docs/index.md). Update feature and scenario docs with code; run Release and the [test guide](docs/game-tests.md).
A red check stays red until fixed or the owner rules on it in writing. Never raise its limit to make it pass.
Every structural docs change gets a line in [docs/log.md](docs/log.md).

- Scope commits `pre-game`. The launch complex is a stopgap and will hand over to KSA's equivalent when it exists;
  see [the system and its exit](docs/systems/launch-complex.md). Missions, goals and unlocks remain the purpose of pre-game.
- Keep the simulation-independent site model in `complex/core/`; `complex/game/` adapts it to KSA; `src/` owns startup and Quick Vessel Switch.
  Systems and dependent mods interact through [contracts](docs/contracts.md). Zoomies is the required provider of rover capability,
  the clock and camera layout. Keep the dependency on its exported contract assembly; rover implementation types stay inside Zoomies.
- Preserve feature requirements in [launch complex features](docs/features/launch-complex.md). Every wish of the owner gets its row there.
- Record open faults, postponed work and anything not proven in [complex known issues](docs/complex/known-issues.md), including next steps.
- Version saves by schema and preserve unknown newer versions. pre-game owns `pre-game.json`. Keep part IDs, sub-part order and connectors stable.
- Preserve the cart bodies, liveries and parked props in pre-game. Zoomies owns the shared suspension, motor, tire meshes and atlas. Their `Zoomies*` components use the [Zoomies parts contract](../zoomies/docs/contracts.md).
  Keep reference material with its model, and edit complex masters in `art/textures`; build them using `art/complex/make.ps1`.
- Update [the upgrade map](../../docs/upgrade-ksa/mods/pre-game.md) whenever a patch, game call, content id or lifecycle hook changes.
- Site, platforms and carts: update [design](docs/complex/design.md), [integration](docs/complex/integration.md),
  [art](docs/complex/art.md) and affected game scenarios together. Run with both mods enabled.
