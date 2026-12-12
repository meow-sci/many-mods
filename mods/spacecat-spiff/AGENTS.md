# Spacecat Spiff: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md). How to keep a mod healthy in general, add harness hooks and run scenarios:
[docs/agent-maintenance.md](../../docs/agent-maintenance.md), [harness/docs/adopting.md](../../harness/docs/adopting.md)
and [docs/upgrade-ksa/maintenance.md](../../docs/upgrade-ksa/maintenance.md). Do not copy them here.

- Commit scope: `spacecat-spiff`. Player-facing name everywhere: **Spacecat Spiff**.
- **Never rename** the save identifiers in `src/Core/SpiffAnchorModule.cs` and `src/Core/SpiffConnectorData.cs`
  (`spacecat-spiff.anchors`, `SpacecatSpiffAnchors`, `spacecat-spiff:v1:`): saves use them
  ([docs/saves.md](docs/saves.md)). One save format, read and written plainly: no migration code or fallbacks
  for other mods' data. Never rename the part ids in `assets/SpacecatSpiff.xml`: saved craft use
  them. Nodes are saved by index: only ever append to `SpiffLayout.Anchors`.
- Never reference another mod's projects or assemblies. The only `shared/` module is `shared/ThugLife` (source,
  through `ThugLife.props`); a change there rebuilds this mod.

## Which docs to update for which change

| Change | Update in the same commit |
|---|---|
| A Harmony patch, reflection string, typed game call, content id or lifecycle hook added, moved or dropped | its row in [docs/upgrade-ksa/mods/spacecat-spiff.md](../../docs/upgrade-ksa/mods/spacecat-spiff.md); a new subsystem also in [game-subsystems.md](../../docs/upgrade-ksa/game-subsystems.md); a new exact-signature seam also a check in `tests/SpacecatSpiff.UpgradeChecks` |
| Part numbers (thrust, tank, masses, gimbal, minimum throttle) or node positions | `src/Core/SpiffLayout.cs` constants, `assets/SpacecatSpiff.xml`, then `python3 tools/twr.py` and the tables in [docs/parts-and-tuning.md](docs/parts-and-tuning.md); `tools/check-stage.py` checks XML and code agree |
| Window, buttons, hints, tooltips | [docs/design-ux.md](docs/design-ux.md), [README.md](README.md) |
| What is saved | [docs/saves.md](docs/saves.md) and the round-trip checks in `tests/SpacecatSpiff.Tests` |
| A feature | its scenario in `tests/game/scenarios/` and [docs/game-tests.md](docs/game-tests.md) |
| A KSA upgrade | follow the touchpoint map (fast path, high-risk rows, in-game acceptance), then record the hop in `docs/ksa-<build>.md` and the map's upgrade history |

Every structural docs change gets a line in [docs/log.md](docs/log.md).

## Harness hooks and scenarios

- Bridge commands are `[AgentCommand("spiff.<verb>")]` static methods in `src/Game/AgentCommands.cs` (the
  attribute comes from `harness/sdk/AgentHooks.props`; nothing ships). Add a command per new player action,
  calling the same `SpiffController.Request*` method the window calls, and return `spiff.state` so scenarios
  can `save` and `expect` on it. Put new readings in `spiff.state` (`SpiffTelemetry` for flight numbers).
- A scenario is JSON in `tests/game/scenarios/`: steps `call`/`params`/`save`, `sleep`, `expect` (path,
  equals/min/max/exists), `shot`, `log`. Most start with the same prelude: spawn `spiff-pod`
  (`tests/game/vehicles/`, no crew in the file), `spiff.eva` to send a roster kitten out, then
  `spiff.transmogrify`. Removing a crewed vessel kills its kittens, so scenarios return control to the pod and
  never `destroy` the kitten; repeated runs use up free roster kittens (spiff.eva picks one).
- Check syntax offline: `cmd //c "harness\ksa-agent.cmd --mod spacecat-spiff run mods\spacecat-spiff\tests\game\scenarios\<name>.json --check"`
  (Git Bash). In game: `harness/ksa-agent --mod spacecat-spiff launch --build`, then `... run <name>`. Record
  results in [docs/game-tests.md](docs/game-tests.md).

## Checks

```sh
dotnet build mods/spacecat-spiff/SpacecatSpiff.slnx -c Release
dotnet run -c Release --no-build --project mods/spacecat-spiff/tests/SpacecatSpiff.Tests/SpacecatSpiff.Tests.csproj
dotnet run -c Release --no-build --project mods/spacecat-spiff/tests/SpacecatSpiff.ModeTests/SpacecatSpiff.ModeTests.csproj
dotnet run -c Release --no-build --project mods/spacecat-spiff/tests/SpacecatSpiff.FlightTests/SpacecatSpiff.FlightTests.csproj
dotnet run -c Release --no-build --project mods/spacecat-spiff/tests/SpacecatSpiff.UpgradeChecks/SpacecatSpiff.UpgradeChecks.csproj
python3 mods/spacecat-spiff/tools/check-stage.py artifacts/stage/spacecat-spiff
python3 tools/release/validate-stage.py artifacts/stage/spacecat-spiff --mod-id spacecat-spiff --project mods/spacecat-spiff/SpacecatSpiff.csproj
```

`SpacecatSpiff.UpgradeChecks` prints WARN and passes when it cannot find KSA.dll: read its output.
