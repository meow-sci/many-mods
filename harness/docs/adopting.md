---
type: How-To
title: Adopting the harness in a mod
description: The steps that let ksa-agent build, deploy, launch and test one mod of this repository in the game - a layer file, then optionally scenarios, vehicle designs, saves and the mod's own bridge commands.
tags: [harness, ksa-agent, adoption, testing, agent-commands]
resource: ../sdk/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What the harness gives every mod

One harness serves the whole repository: `harness/ksa-agent` (CLI and MCP server) and the AgentBridge mod,
configured by `harness/ksa-agent.json`. Everything specific to a mod lives in the mod's own folder, so a mod adopts
the harness without changing anything in `harness/`.

# Steps

1. **A layer file**, `mods/<name>/ksa-agent.json`. The minimum names the mod and its solution:

   ```jsonc
   {
     "mods": [
       { "id": "<installed folder>", "solution": "<Name>.slnx" }
     ]
   }
   ```

   `id` is the folder the mod is installed as (the project's `ModId`; for purrTTY that differs from the source folder
   name `purrtty`). The mod.toml `name` can be a separate display name. `solution` is relative to the layer; it becomes `dotnet build <solution> -c Release`, whose
   Release build stages the mod in `artifacts/stage/<id>`, the default `stage`. A mod that needs another mod in
   the game (a dependency) lists it as a second entry; one that should be loaded but not copied sets
   `"enabled": false`.

   With only that, `harness/ksa-agent --mod <name> launch --build` builds, deploys and starts the game with the mod,
   and `harness/ksa-agent --mod <name> run smoke` runs the shared `harness/scenarios/smoke.json`: in flight, every
   deployed mod's entry assembly loaded (`bridge.mods`), a picture taken.

2. **Scenarios**, `mods/<name>/tests/game/scenarios/*.json` ([HARNESS.md](HARNESS.md#scenarios)). A bare name
   finds them: `ksa-agent --mod <name> run <scenario>`. A `smoke.json` of the mod's own (copy
   `harness/scenarios/smoke.json` and add the mod's state checks) replaces the shared one for that mod. CI checks
   every scenario's format. Pictures without expectations go in a [shot list](HARNESS.md#shot-lists) instead,
   `mods/<name>/tests/game/shots/*.json`: one command takes them all.

3. **Vehicle designs and saves**: add to the layer
   `"vehicles": ["tests/game/vehicles"]` and `"content": [{ "from": "tests/game/saves", "to": "saves" }]`.
   Use stock parts only: the instance loads no other mods.

4. **Bridge commands of the mod's own** - the most useful step: a command that reports what the mod computed
   this frame shows why a picture looks wrong. In the mod's entry project:

   ```xml
   <Import Project="$(RepoRoot)harness/sdk/AgentHooks.props" />
   ```

   then mark static methods `[AgentCommand("<mod>.<verb>", Summary = "...", Params = [...])]`; they take nothing
   or the call's parameters as JSON text and return JSON text or any value
   ([BRIDGE.md](BRIDGE.md#commands-from-other-mods)). The attribute is compiled in as an internal type, so the mod
   references no harness DLL and its payload does not change; players without the harness never see the commands
   run. Example: `mods/sky-fawkes/src/Runtime/AgentCommands.cs`.
   Add `'harness/sdk/**'` to the trigger paths of `.github/workflows/<mod>.yml`, since the mod now compiles
   that source.

   A mod that must keep test code out of its shipped assembly can instead put the commands in a test-only
   companion mod in `mods/<name>/tests/game/hooks/`: an `IsKsaMod` project with its own `mod.toml`
   (`name = "<id>-agent-hooks"`, `[StarMap] EntryAssembly`), `CreateModZip=false`, no release workflow, and an
   `InternalsVisibleTo` from the mod if it reads internals; list it as a second entry in the layer's `mods`.

5. **Settings or launch steps the mod needs** (a `settings` key, `launch.startup` calls, a profile of its own) go
   in the layer too; they merge over the base.

6. **Document** the mod's scenarios and commands in its own bundle (`mods/<name>/docs/`), not here.

# What not to do

- Do not put mod-specific values in `harness/ksa-agent.json` or code in `harness/`.
- Do not add the bridge or any harness file to a mod's payload; the bridge is never released.
- Do not wait with a shell `sleep`; wait inside the game ([HARNESS.md](HARNESS.md#profiles-and-gpu-load)).
