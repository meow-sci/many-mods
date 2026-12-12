# The Dish: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md). Keeping a mod healthy, harness hooks and scenarios in general:
[docs/agent-maintenance.md](../../docs/agent-maintenance.md), [harness/docs/adopting.md](../../harness/docs/adopting.md)
and [docs/upgrade-ksa/maintenance.md](../../docs/upgrade-ksa/maintenance.md).

- Commit scope: `the-dish`. Player-facing names: the mod, its window and its editor category are **The Dish**, the parts
  **Parkes** and **Parkes (2m)**. Player texts are terse; no walls of text in the window.
- **Never rename** the part ids `TheDish_Prefab_ParkesTelescope` (64 m) and `TheDish_Prefab_ParkesTelescopeSmall` (2 m)
  or reorder their six sub-parts: saved craft use them, and `src/Game/Dish.cs` finds the moving ones by
  `TheDish_Subpart_<X>`.
- Both sizes do the same, but the full-size one reaches four times as far and is a rocket (the `Tower` tank, fuel
  through its foot, solar panels on its wall): any other component or number changed on one part changes on the other
  (`tools/check-stage.py`). The owner wants the model left alone: weight, tank and connectors are the knobs for flying. Ask `Dish.Is(part)`, never for one part id.
- Meshes and textures are made in `art/` and exported to `assets/`; the part's axes, names and pivots are the contract
  in [docs/part.md](docs/part.md). `tools/check-stage.py` checks that XML and meshes agree.
- `src/Core/` has no game types: the tests compile it alone. Pointing maths, motors, the stow rule and the save format
  belong there.
- The controls on the part (`DishPartMenu`) and in the window (`DishWindow`) go through the same controller methods.
- The antenna behaves exactly as the game's: pointing never changes range.
- The frame update (`DishController.Update`) allocates nothing; the `profiler` scenario checks it.

## Which docs to update for which change

| Change | Update in the same commit |
|---|---|
| A patch, typed game call, content id or lifecycle hook | its row in [docs/upgrade-ksa/mods/the-dish.md](../../docs/upgrade-ksa/mods/the-dish.md) |
| Mass, size, power, hulls, axes | `assets/TheDish.xml`, `tools/mass-model.py`, [docs/part.md](docs/part.md), [README.md](README.md) |
| Modes, targets, speeds, the stow rule, what is saved | [docs/steering.md](docs/steering.md) and the checks in `tests/TheDish.Tests` |
| Weight, tank, connector or battery of the full-size part | run `tools/fly-to-orbit.py` again; the editor button ships that craft |
| A feature | its scenario in `tests/game/scenarios/` and [docs/game-tests.md](docs/game-tests.md) |

Every structural docs change gets a line in [docs/log.md](docs/log.md).

## Checks

```sh
dotnet build mods/the-dish/TheDish.slnx -c Release
dotnet run -c Release --no-build --project mods/the-dish/tests/TheDish.Tests/TheDish.Tests.csproj
python3 mods/the-dish/tools/check-stage.py artifacts/stage/the-dish
python3 tools/release/validate-stage.py artifacts/stage/the-dish --mod-id the-dish --project mods/the-dish/TheDish.csproj
```
