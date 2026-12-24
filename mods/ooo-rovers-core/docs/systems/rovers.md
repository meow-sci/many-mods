---
type: System
title: Rovers system and its exit
description: What KSA lacks for ground vehicles, the signs that it has gained them, and how to hand over and delete ours.
tags: [rovers, exit, ooo-rovers-core]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

# What the game lacks (build 2026.12.16.6121)

No wheels, wheel physics, suspension, drive motors or ground controls. Vehicles are single rigid bodies that slide on
terrain with one friction value for everything.

# What we provide

`IRoverService` and `IRoverDesignService` ([contracts](../contracts.md)), the part set ([parts](../../../ooo-rovers/docs/rovers/parts.md)), the simulation
([physics](../rovers/physics.md)) and its connection to the game ([integration](../rovers/integration.md)).

# Signs that the game has its own

Any of: a type in `KSA` named like `Wheel*`, `Suspension*`, `RoverController`; a `<Wheel>` or similar component accepted
in part XML; new fields for motors or steering in `ManualControlInputs`; a wheel part in `Content/Core`. The upgrade map
lists this check under the fast path.

# Handing over

1. Write `GameRoverService : IRoverService` over the game's feature and offer it instead of ours. Adapt `IRoverDesignService` to the native rover design and setup tools as they become available.
2. Our parts: give each wheel, motor and suspension part the game's own component in `OutOfOptionsRovers.xml`, keeping part
   ids, connector keys and sub-part order, so saved craft keep working on the game's physics.
3. Delete `rovers/game/Physics`, `rovers/game/Patches`, `rovers/physics`, `rovers/lab` and their tests.
4. Saved rover settings (`rovers` section) are ignored from then on; the migration drops them.
5. Update the upgrade map, the listing and this page.

If the game's version covers only part of it (for example wheels without soil), keep ours until it is the better one, and
say here what is still missing.
