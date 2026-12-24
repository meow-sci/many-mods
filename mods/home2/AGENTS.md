# HOME2: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md); for anything that moves, [docs/physics.md](docs/physics.md). Keeping a mod healthy, harness
hooks and scenarios in general: [docs/agent-maintenance.md](../../docs/agent-maintenance.md) and
[docs/upgrade-ksa/maintenance.md](../../docs/upgrade-ksa/maintenance.md).

- Commit scope: `home2`. Player-facing name: **HOME2**; players read "the drum", "the floor", "parked", "loose".
- **Never rename** the part `Home2_Prefab_Drum`, its sub-parts or the ball parts: saved games hold them.
- `assets/home2-dims.json` is the only place for a dimension of the drum. Code, colliders, mass and mesh are made from
  it: run `tools/gen_drum.py write` and `art/build.sh` after a change, and never edit the generated blocks of `Home2.xml`.
- What can be spawned and where is `assets/home2-spawn.json`. One more entry is the whole change.
- `src/Math/` has no game types: the tests compile it alone. Decisions and formulas belong there.
- Threads: the park patches run on the thread that solves the bubble and touch only that bubble. Vehicles are made, moved and
  removed only at `SimPoint` on the main thread. The window reads `StatusFeed.Now` and queues to `SimPoint`; it
  never touches the game's state itself.
- Patch only large methods. The small helpers next to them are inlined and a patch on one never runs, without any sign: every
  patch counts its calls in `Hits`, shown by `home2.state`.
- No patch may let an exception into the solver: catch, count with `Hits.Fault`, go on with the game's own behaviour.
  Every scenario ends with `faults` 0.
- Accidents to craft and kittens in the drum are part of the fun: add no protections against them and no tests that they stay safe.
  The maximum spin and the red warning in the window stay.

## Which docs to update for which change

| Change | Update in the same commit |
|---|---|
| A patch, typed game call, content id or lifecycle hook | its row in [docs/upgrade-ksa/mods/home2.md](../../docs/upgrade-ksa/mods/home2.md) |
| Parking, free flight, walking, spin, docking, balls, pop-up | [docs/physics.md](docs/physics.md) and the checks in `tests/Home2.Math.Tests` |
| The window | [docs/window.md](docs/window.md), `home2.window` and the `window` scenario |
| The searchlights | [docs/searchlights.md](docs/searchlights.md) and `SpotlightChecks.cs` |
| Model, textures, dimensions | [docs/art.md](docs/art.md) |
| A feature | its scenario in `tests/game/scenarios/` and [docs/game-tests.md](docs/game-tests.md) |
| A fault found or left open | [docs/known-issues.md](docs/known-issues.md) |

Every structural docs change gets a line in [docs/log.md](docs/log.md).

## Checks

```sh
dotnet build mods/home2/Home2.slnx -c Release
dotnet run -c Release --no-build --project mods/home2/tests/Home2.Math.Tests/Home2.Math.Tests.csproj
python3 mods/home2/tools/gen_drum.py check
python3 tools/release/validate-stage.py artifacts/stage/home2 --mod-id home2 --project mods/home2/Home2.csproj
```
