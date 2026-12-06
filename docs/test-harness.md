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

Usage, configuration and the extension points are documented with the code in `harness/docs/`:
[HARNESS.md](../harness/docs/HARNESS.md) and [BRIDGE.md](../harness/docs/BRIDGE.md).

It needs a local KSA installation to launch the game; building and its own checks do not.
