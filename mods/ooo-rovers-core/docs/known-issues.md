---
type: Known Issues
title: OutOfOptions known issues
description: Where the rover faults, red checks, unproven behavior and postponed work are recorded.
tags: [issues, ooo-rovers-core]
status: stable
---

# Open points

Maintain the [rover issue list](rovers/known-issues.md), including R4 (`crew`), R13 (`moon7`), R14 (`stand`) and R18 (`saves`). Each entry
records what is observed, a reproduction, relevant files and next steps. Delete an entry only when the fault is fixed and
update its [feature row](features/rovers.md). The split does not change existing acceptance limits.

# Game limitations (KSA 2026.12.16.6121)

**Changing the launch body can leave an Earth site selected.** In the stock launch menu, choose
MoonBuggy and change Earth to Luna or Mars without touching Location. Build 6121 displays Apollo11
or Viking1 but can keep CCSFS LC-39A internally. `VehicleLaunchMenu.SetLocations` rebuilds the list
without updating `_selectedLocation`. The lookup in `LaunchVehicle` then returns null and no launch
is queued. The rover mod leaves this stock behavior unchanged. Retest both body changes on a KSA upgrade.

**An uncrewed rover loses signal close to a ground station.** Since build 6121 a station needs a craft at least 5 degrees above its
horizon (`Content/Core/CommsRules.xml`, `StationMinElevation`). Stations sit at the planet's mean radius, so by calculation an uncrewed
rover at the launch complex is linked only within about 0.9 km of a station (the horizon, about 32 km, before) and then stops with
"NO SIGNAL". This is the game's rule for every probe and is not worked around. Seat a kitten, keep a relay or a crewed craft with an
antenna in view, or change the comms rules of the game.

With Terrain Tessellation on, the visible ground and physical ground differ on slopes. KSA's developers confirmed this
on 2026-12-16. See [integration](rovers/integration.md) for measured offsets and how to identify this condition.
The game can stop in `SequencePerformanceList.Compute` when the editor opens on a just-spawned craft. Restart the run.
