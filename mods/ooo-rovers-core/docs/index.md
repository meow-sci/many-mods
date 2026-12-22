---
okf_version: "0.2"
type: Index
title: OutOfOptions knowledge
description: Ground vehicle simulation, parts, integration, testing and public contracts.
---

# Out of Options Rovers (Core)

* [Overview](overview.md) - projects, startup and the standalone rover system.
* [Known issues](known-issues.md) - open faults and game constraints.
* [Rover features](features/rovers.md) - every player requirement and its proof.
* [Contracts](contracts.md) - the StarMap service, part XML and dependencies.
* [Rovers, the stopgap](systems/rovers.md) - the path to native KSA rover support.
* [Verification and game tests](game-tests.md) - Release builds, headless checks, harness and live verification.
* [Testing rovers](rovers/testing.md) - headless checks and rovers-lab.
* [Stock terrain-body tests](rovers/terrain-bodies.md) - native launch, crew, wheel contact, traction and braking across the Solar System.

## Rovers in depth

* [Known issues](rovers/known-issues.md) - open faults, unproven behaviour and postponed work, each with the next step.
* [Physics](rovers/physics.md) - the wheel, soil, obstacle, suspension and drive simulation, with its equations and checks.
* [Sounds](rovers/sounds.md) - motor, wheel hit, chassis crunch and scrape sounds: what they follow, 3D placement, files, limits and cost.
* [Game integration](rovers/integration.md) - hooks, threads, terrain and boulder access, parking, time compression, power, keys, HUD and window.
* [Official parts](../../ooo-rovers/docs/rovers/parts.md) - the part catalogue: axes, pivots, sizes, masses, names.
* [Making parts](rovers/making-parts.md) - how anyone makes a rover wheel, motor, suspension or open seat in an asset-only mod: every OutOfOptions element and attribute.
* [Official art](../../ooo-rovers/docs/rovers/art.md) - how the models and textures are made and judged.
* [Real rovers](research/real-world-rovers.md) - measured facts about real rover wheels, suspensions and motors, with sources.

## History

* [Rovers implementation plan](plans/rovers.md) - historical first-version tasks, written before extraction.
* [Structure log](log.md) - structural changes, newest first.
