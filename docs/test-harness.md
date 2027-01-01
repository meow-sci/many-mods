---
type: Pointer
title: Game test harness
description: Where the shared ksa-agent in-game test harness lives, how a mod adopts it, and the scripted coverage (bridge commands, scenarios) every mod keeps; details live in harness/docs.
tags: [harness, testing, mcp, agents]
resource: ../harness/
generated: { by: claude-code/opus-5.5, at: 2026-12-11T15:20:00Z }
status: stable
---

# Summary

`harness/` holds `ksa-agent`, a CLI and MCP server that prepares an isolated KSA instance, deploys StarMap,
the AgentBridge mod and the mod under test, launches and scripts the game, captures screenshots and video, and
runs JSON scenarios. It is mod-agnostic; each mod layers its own configuration, scenarios and optional bridge
hooks on top from its own folder (`mods/<id>/ksa-agent.json`, `mods/<id>/tests/game/`).

For Windows recordings, follow [OBS capture with game audio](obs-capture.md). The default game and
capture settings produce silent video.

# How a mod plugs in

* `harness/ksa-agent.json` is the base configuration; `mods/<id>/ksa-agent.json` layers the mod on top
  (which solution to build, extra mods, saves, vehicles, launch steps). Every top-level mod has one.
* Choose the mod with `harness/ksa-agent --mod <id> ...`, `KSA_AGENT_MOD`, or by running inside the mod's
  folder; the MCP server (root `.mcp.json`) has a `ksa_mods` tool to select it for the session.
  Select multiple layers with `--mod a,b`. Identical mod and vehicle-folder entries shared across layers are included
  once in their first position. Distinct entries with the same mod ID still fail configuration validation.
* Scenarios: `harness/scenarios/smoke.json` works for any mod; mod-specific ones live in
  `mods/<id>/tests/game/scenarios/` and are found by name.
* Bridge commands specific to a mod are compiled into the mod as source from `harness/sdk/AgentHooks.props`.

Details live with the code in the harness bundle, [harness/docs/index.md](../harness/docs/index.md):
[HARNESS.md](../harness/docs/HARNESS.md), [BRIDGE.md](../harness/docs/BRIDGE.md) and
[adopting.md](../harness/docs/adopting.md).

It needs a local KSA installation to launch the game; building and its own checks do not.

For asset iteration, the [studio profile](../harness/docs/studio.md) keeps one dedicated instance running.
It renders local GLBs and KSA texture maps through the native part renderer and captures camera and lighting sweeps.

# Scripted coverage

Every mod keeps its in-game verification scripted, so a KSA upgrade or a change is checked by running scenarios
rather than by hand (AGENTS.md article 8, [agent maintenance](agent-maintenance.md) duty 9).

* **Bridge commands** (`[AgentCommand("<prefix>.<verb>")]`, [adopting.md](../harness/docs/adopting.md) step 4):
  a `<prefix>.state` that reports readiness (patches installed, shaders compiled, faults) and the counters a
  test asserts on, and one command per player action that calls the same method the mod's own button or key
  calls. Drive features through the mod, not the OS mouse: the harness pointer does not reliably hover world
  objects, and `reflect.call` cannot build struct arguments. Keep commands thin and allocation-free on hot
  paths; they ship in the mod but only run under the bridge.
* **Scenarios** (`mods/<id>/tests/game/scenarios/*.json`, [HARNESS.md](../harness/docs/HARNESS.md#scenarios)):
  one per feature area, each starting from a known state (spawn or land a test vehicle from
  `mods/<id>/tests/game/vehicles/`, reset the mod's settings) so they run in any order; assert on state, and take
  `shot` steps where the proof is visual. Leave the shared instance as found (settings, saves, crew).
  ImGui window places are not part of the instance: the game keeps `imgui.ini` in its install folder, so runs share
  them with the player's own game, and a changed first-use place does not show for a window opened there before.
  Validate offline with `ksa-agent --mod <id> run <scenario> --check`, then live.
* **Shot lists** (`mods/<id>/tests/game/shots/*.json`, [HARNESS.md](../harness/docs/HARNESS.md#shot-lists)): sets of
  pictures to look at or compare between builds. Take any set whose views are known beforehand this way
  (`ksa-agent --mod <id> shots <list>`), never with a command and a sleep per picture: the game runs the whole list
  itself and waits only as long as each scene needs.
* **Index**: `mods/<id>/docs/game-tests.md` lists each command and scenario, what it proves, what is still
  manual and why, and the last live run (build, platform, result). The touchpoint map's "In-game acceptance"
  names the scenario per item; bridge commands that read game state are touchpoints too.
* **Upkeep**: a new or changed feature adds or extends its scenario in the same change; a check done by hand
  that could be scripted is a missing scenario; a scenario that breaks on a new game build is triaged as a mod
  break or a scenario that leaned on changed game behaviour ([upgrade procedure](upgrade-ksa/procedure.md)
  step 6). Only one game runs per instance: author scenarios in parallel offline, run them live one mod after
  another.
