---
type: System
title: Launch complex system and its exit
description: What KSA lacks in launch sites, the signs that it has gained it, and how to hand over and delete ours.
tags: [launch-complex, exit, ooo-launch-complex]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: stable
---

# What the game lacks (build 2026.12.16.6121)

What it must do: the [feature set](../features/launch-complex.md).

Launch sites are a pad model at a point. There are no buildings to enter, no assembly of a craft in the world, no rollout, and no way to
open the editor from a place. Kittens can walk on a pad, because it is a static object, but not on craft.

# What we provide

`ILaunchComplexService` ([contracts](../contracts.md)), the site ([design](../complex/design.md)), its models ([art](../complex/art.md)) and their
connection to the game ([integration](../complex/integration.md)).
The build chooser uses `IRoverDesignService` when the rover system offers it and opens the game's editor itself for
blank and saved craft, so native rover design and setup tools can be substituted through the same contract.

# Signs that the game has its own

Any of: a type in `KSA` named like `SpaceCenter*`, `Building*`, `Facility*`, `MobileLaunch*`, `Crawler*`; a `StaticObject` that can move or has a velocity; emission
or culling added to `StaticObjectRenderer`; more than one static collider per body in `ConstraintSim`; an interior scene behind the vehicle editor.

# Handing over

1. Write an adapter that answers `ILaunchComplexService` from the game's feature and offer it instead.
2. A game that only gained parts of it: drop ours piece by piece. Emission, shadows, culling, colliders and "kittens on vehicles" are separate files in
   `complex/game/`, each with its own patch group and switch.
3. The models stay usable as plain static objects: `PreGameComplex_*.xml` is the game's own format.
4. Delete `complex/`, `assets/PreGameComplex*.xml`, the meshes and textures named `Complex_*`, and the tests.
5. Saved `launchComplex` sections are ignored from then on. Craft standing on our platform stand on the ground or the game's pad after loading: say so in the release notes.
