---
type: Pointer
title: Game test harness
description: Where the shared ksa-agent in-game test harness lives and how a mod adopts it; details live in harness/docs.
tags: [harness, testing, mcp, agents]
resource: ../harness/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Summary

`harness/` holds `ksa-agent`, a CLI and MCP server that prepares an isolated KSA instance, deploys StarMap,
the AgentBridge mod and the mod under test, launches and scripts the game, captures screenshots and video, and
runs JSON scenarios. It is mod-agnostic; each mod layers its own configuration, scenarios and optional bridge
hooks on top from its own folder (`mods/<id>/ksa-agent.json`, `mods/<id>/tests/game/`).

# How a mod plugs in

* `harness/ksa-agent.json` is the base configuration; `mods/<id>/ksa-agent.json` layers the mod on top
  (which solution to build, extra mods, saves, vehicles, launch steps). Every top-level mod has one.
* Choose the mod with `harness/ksa-agent --mod <id> ...`, `KSA_AGENT_MOD`, or by running inside the mod's
  folder; the MCP server (root `.mcp.json`) has a `ksa_mods` tool to select it for the session.
* Scenarios: `harness/scenarios/smoke.json` works for any mod; mod-specific ones live in
  `mods/<id>/tests/game/scenarios/` and are found by name.
* Bridge commands specific to a mod are compiled into the mod as source from `harness/sdk/AgentHooks.props`.

Details live with the code in the harness bundle, [harness/docs/index.md](../harness/docs/index.md):
[HARNESS.md](../harness/docs/HARNESS.md), [BRIDGE.md](../harness/docs/BRIDGE.md) and
[adopting.md](../harness/docs/adopting.md).

It needs a local KSA installation to launch the game; building and its own checks do not.
