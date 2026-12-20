# ooo-launch-complex: agent notes and constitution

Read the root [AGENTS.md](../../AGENTS.md), the [overview](docs/overview.md), [known issues](docs/known-issues.md) and
[OKF index](docs/index.md). Update feature and scenario docs with code; run Release and the [test guide](docs/game-tests.md).
A red check stays red until fixed or the owner rules on it in writing. Never raise its limit to make it pass.
Every structural docs change gets a line in [docs/log.md](docs/log.md).

- Scope commits `ooo-launch-complex`. The launch complex is a stopgap and will hand over to KSA's equivalent when it exists;
  see [the system and its exit](docs/systems/launch-complex.md). Missions, goals and unlocks remain the purpose of ooo-launch-complex.
- Keep the simulation-independent site model in `complex/core/`; `complex/game/` adapts it to KSA; `src/` owns startup and Quick Vessel Switch.
  Systems and dependent mods interact through [contracts](docs/contracts.md). OutOfOptions is the required provider of rover capability,
  the clock and camera layout. Keep the dependency on its exported contract assembly; rover implementation types stay inside OutOfOptions.
- Preserve feature requirements in [launch complex features](docs/features/launch-complex.md). Every wish of the owner gets its row there.
- Record open faults, postponed work and anything not proven in [complex known issues](docs/complex/known-issues.md), including next steps.
- Version saves by schema and preserve unknown newer versions. ooo-launch-complex owns `ooo-launch-complex.json`. Keep part IDs, sub-part order and connectors stable.
- Preserve the cart bodies, liveries and parked props in ooo-launch-complex. The official ooo-rovers asset pack owns the shared suspension, motor, tire meshes and atlas. Their `OutOfOptions*` components use the [OutOfOptions parts contract](../ooo-rovers-core/docs/contracts.md).
  Keep reference material with its model, and edit complex masters in `art/textures`; build them using `art/complex/make.ps1`.
- Update [the upgrade map](../../docs/upgrade-ksa/mods/ooo-launch-complex.md) whenever a patch, game call, content id or lifecycle hook changes.
- Site, platforms and carts: update [design](docs/complex/design.md), [integration](docs/complex/integration.md),
  [art](docs/complex/art.md) and affected game scenarios together. Run with both mods enabled.
