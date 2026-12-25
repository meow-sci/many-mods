---
okf_version: "0.2"
---

# HOME2

A spinning O'Neill cylinder in orbit, with things at rest inside it under any time warp. Repository-wide knowledge (build layer,
releases, commits, harness) is in [../../../docs/index.md](../../../docs/index.md); agent rules for this mod are in
[../AGENTS.md](../AGENTS.md).

## Orientation

* [HOME2 overview](overview.md) - What the mod does, its source map, how it starts under StarMap, and how to build and check it.

## Design

* [Spin gravity, parking and time warp](physics.md) - What the game does with a turning drum, why anything inside it held time warp to a few hundred times, how parking generalises the game's ladder parking, and the limits.
* [The window](window.md) - The HOME2 window tab by tab, how it reads and changes the game without touching the simulation, and how a test presses its buttons.
* [The docking ends](docking-end.md) - How ships are moved between the hub and the spokes on sleds and a turntable, how the elevators carry what stands in them by contact, and how they stand on the outside of the drum.
* [Day, night and the lights in the floor](lights.md) - The light bar on the axis with a day of its own, the road lights that go on when something moves by, and the red lamps that show where a counterweight is.
* [Searchlights](searchlights.md) - Lamps on the drum's axis that light what is picked inside it: which head lights what, the light itself, the disco, and how the beam in dusty air is drawn, with what it costs.
* [The editor's room](editor.md) - How the vehicle editor's room, its lamps and the camera's reach grow with a craft too large for them, what limits the light, and what happens beside the launch complex.
* [The model and its textures](art.md) - The one dimensions file, what is generated from it, the rules the shape keeps, and how to rebuild and check the art.

## Validation and upgrades

* [Testing HOME2 in the game](game-tests.md) - The harness layer, the home2.* bridge commands and what each scenario proves.
* [Known issues](known-issues.md) - Faults and gaps left open, how to see each, what was tried and the next step.
* The game touchpoint map and upgrade checklist: [docs/upgrade-ksa/mods/home2.md](../../../docs/upgrade-ksa/mods/home2.md) (repository corpus).
