---
okf_version: "0.2"
type: Index
title: pre-game knowledge
description: Entry point to what is known about the pre-game mod, its systems and its rovers.
---

# pre-game

* [Overview](overview.md) - what the mod is for, its projects and systems, and how it starts.
* [Contracts](contracts.md) - the interfaces systems offer each other, the part XML that asset-only mods build on, and the rules for both.
* [Game tests](game-tests.md) - the harness layer, the pregame.* bridge commands, the test craft, and what each scenario and shot list proves.
* [Structure log](log.md) - structural changes to these docs, newest first.

## Systems

* [Rovers](systems/rovers.md) - what the game lacks, how to tell it has gained it, and how to remove ours.
* [Launch complex](systems/launch-complex.md) - the same for the launch complex.

## Feature sets

What the owner asked for and what must stay true, with state and proof. Read before changing a system; keep current.

* [Launch complex features](features/launch-complex.md) - every feature of the launch complex, its state, its specification and its proof.

## Launch complex in depth

* [The launch complex](complex/design.md) - the architecture of the site, its rooms, sizes, levels and what a player does there.
* [The launch complex in the game](complex/integration.md) - site frame, drawing, glass, shadows, collision, platform, launch, editor, carts, saving, failure.
* [Making the launch complex models](complex/art.md) - modules, shared materials, budgets, pipeline and how they are judged.
* [Launch complex credits](complex/credits.md) - code adapted from other mods, with author, licence and what was taken.

## Feature sets

* [Rovers](features/rovers.md) - everything rovers must do, as the owner asked for it, with its state and its proof. Read it first.

## Rovers in depth

* [Physics](rovers/physics.md) - the design of the wheel, soil, obstacle, suspension and drive simulation, with its equations.
* [Game integration](rovers/integration.md) - hooks, threads, terrain and boulder access, parking, time compression, power and keys.
* [Parts](rovers/parts.md) - the part catalogue: axes, pivots, sizes, masses, names.
* [Making parts](rovers/making-parts.md) - how anyone makes a rover wheel, motor or suspension in an asset-only mod: every PreGame element and attribute.
* [Art](rovers/art.md) - how the models and textures are made and judged.
* [Testing](rovers/testing.md) - headless checks, the rovers-lab tool and how to run the game tests.
* [Real rovers](research/real-world-rovers.md) - measured facts about real rover wheels, suspensions and motors, with sources.

## Plans

* [Rovers implementation plan](plans/rovers.md) - tasks, interfaces and acceptance for the first version.
* [Launch complex implementation plan](plans/launch-complex.md) - tasks, interfaces and acceptance for the launch complex.
