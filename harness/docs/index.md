---
okf_version: "0.2"
---

# The in-game test harness

`ksa-agent` and the AgentBridge mod let an agent launch KSA with any mod of this repository and test it in the real
game. Repository-wide docs (build, CI, releases) are in [../../docs/](../../docs/index.md); a mod's own scenarios
and commands are documented in that mod's bundle.

## Using it

* [Native asset previews](studio.md) - Reload local GLB meshes and PBR maps in a running KSA instance, aim the camera and Sun, and capture inspection and planetary contact sheets.

* [The in-game test harness](HARNESS.md) - How ksa-agent builds, deploys, launches, drives and observes KSA with a mod of this repository loaded - commands, configuration (base file and per-mod layers), profiles, scenarios, video, MCP and what has been run.
* [The in-game bridge](BRIDGE.md) - The AgentBridge mod's protocol, every built-in bridge command (the vehicle editor's included), frame pacing, how a mod contributes commands of its own, and the game patches it installs.

## Adopting it

* [Adopting the harness in a mod](adopting.md) - The steps that let ksa-agent build, deploy, launch and test one mod of this repository in the game - a layer file, then optionally scenarios, vehicle designs, saves and the mod's own bridge commands.
