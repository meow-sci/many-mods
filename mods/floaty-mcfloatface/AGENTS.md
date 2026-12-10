# Floaty McFloatface: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `floaty-mcfloatface`.
- Parts are XML only and inherit stock rows (`Parent=`, `Modify=`): never copy a stock mesh, texture or material.
- The collider block in `assets/FloatyMcFloatface.xml` is generated: change `tools/gen_colliders.py` and re-run it,
  never edit the block by hand. `tools/check_assets.py` must pass (CI runs it).
- `src/Core/` is game-free (ids, spawn points, hull cone); `check_assets.py` and `gen_colliders.py` read
  `CabinLayout.cs`, so keep its `SpawnPoints` and constants in the same literal form.
- Interior drawing comes from `shared/IvaRendering/` (also unscience's). Fix it there, never in a copy.
- Game state is written only from the prefix on `Universe.ExecuteNextVehicleSolvers` (`SardineSpawner.Step`).
- `ModLibrary.TryGet<PartTemplate>` always returns false in this KSA build; use `Pods.Template(id)`.
- In-game checks: `ksa-agent --mod floaty-mcfloatface launch --build`, then
  `run mods/floaty-mcfloatface/tests/game/scenarios/sardines.json` (docs/game-tests.md). Game-free:
  `python3 mods/floaty-mcfloatface/tools/check_assets.py`.
