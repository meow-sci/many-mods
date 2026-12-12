---
okf_version: "0.2"
---

# The Dish

The 64 m Parkes radio telescope as a steerable antenna part. Repository-wide knowledge (build layer, releases, commits,
harness) is in [../../../docs/index.md](../../../docs/index.md); agent rules for this mod are in
[../AGENTS.md](../AGENTS.md).

## Orientation

* [The Dish overview](overview.md) - What the mod does, its source map, how it starts under StarMap, and how to build and check it.

## Design

* [The part](part.md) - Axes, names and pivots shared with the art, size against weight, buoyancy, colliders, connector, control, antenna and power numbers, lights and the icon.
* [Steering](steering.md) - What a dish points at, the modes, the limit, the motors, the flight stow rule, when poses and colliders are refreshed, the editor, and what a save keeps.

## Validation and upgrades

* [Testing The Dish in the game](game-tests.md) - The harness layer, the thedish.* bridge commands, the test craft and what each scenario proves.
* The game touchpoint map and upgrade checklist: [docs/upgrade-ksa/mods/the-dish.md](../../../docs/upgrade-ksa/mods/the-dish.md) (repository corpus).
