---
okf_version: "0.2"
type: Index
title: pre-game knowledge
description: Entry point to what is known about the pre-game mod, its systems, its rovers and its launch complex.
---

# pre-game

Read from top to bottom only as far as the task needs: what the mod is, what it must do, what is open, and only then how it works.

## Start here

* [Overview](overview.md) - what the mod is for, its projects and systems, and how it starts.
* [Known issues](known-issues.md) - where open faults and postponed work are written down, which to pick first, and limits of the game that are not ours.

## What it must do

What the owner asked for and what must stay true, with state and proof. Read before changing a system; keep current.

* [Rover features](features/rovers.md) - everything rovers must do, one numbered row each.
* [Launch complex features](features/launch-complex.md) - the same for the launch complex.
* [Quick Vessel Switch](quick-vessel-switch.md) - a player-selected list for KSA's vessel cycling shortcuts.

## Rules between systems

* [Contracts](contracts.md) - the interfaces systems offer each other, the part XML that asset-only mods build on, and the rules for both.
* [Rovers, the stopgap](systems/rovers.md) - what the game lacks, how to tell it has gained it, and how to remove ours.
* [Launch complex, the stopgap](systems/launch-complex.md) - the same for the launch complex.

## Testing

* [Verification and game tests](game-tests.md) - Release build and headless checks, isolated KSA setup, validation results, bridge commands, scenarios and shot lists.
* [Testing rovers](rovers/testing.md) - headless checks, the rovers-lab tool and the order to use them in.

## Rovers in depth

* [Known issues](rovers/known-issues.md) - open faults, unproven behaviour and postponed work, each with the next step.
* [Physics](rovers/physics.md) - the wheel, soil, obstacle, suspension and drive simulation, with its equations and checks.
* [Game integration](rovers/integration.md) - hooks, threads, terrain and boulder access, parking, time compression, power, keys, HUD and window.
* [Parts](rovers/parts.md) - the part catalogue: axes, pivots, sizes, masses, names.
* [Making parts](rovers/making-parts.md) - how anyone makes a rover wheel, motor, suspension or open seat in an asset-only mod: every PreGame element and attribute.
* [Art](rovers/art.md) - how the models and textures are made and judged.
* [Real rovers](research/real-world-rovers.md) - measured facts about real rover wheels, suspensions and motors, with sources.

## Launch complex in depth

* [Known issues](complex/known-issues.md) - open faults and postponed work, each with the next step.
* [Design](complex/design.md) - the architecture of the site, its rooms, sizes, levels and what a player does there.
* [Game integration](complex/integration.md) - site frame, drawing, glass, shadows, lights, collision, platform, launch, editor, carts, saving, failure.
* [Art](complex/art.md) - modules, shared materials, budgets, pipeline, texture compression and how the models are judged.
* [Render diagnostics](complex/render-diagnostics.md) - live pass timings, asset rankings, and same-view comparisons in KSA.
* [Credits](complex/credits.md) - code adapted from other mods, with author, licence and what was taken.

## History

* [Rovers implementation plan](plans/rovers.md) - how the first version was built, task by task; what is left of it is in the known issues.
* [Launch complex implementation plan](plans/launch-complex.md) - the same for the launch complex.
* [Structure log](log.md) - structural changes to these docs, newest first.
