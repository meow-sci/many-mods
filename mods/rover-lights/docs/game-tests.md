---
type: Validation Guide
title: Testing Rover Lights
description: Exercise all ten parts on a stock assembly and compare beams on a Dune Runner with pre-game installed.
tags: [rover-lights, harness, testing]
resource: ../tests/game/scenarios/
generated: { by: codex, at: 2026-12-17T18:21:00Z }
status: stable
---

# Standalone parts

Run the [package checks](overview.md#build-and-check) first. [ksa-agent.json](../ksa-agent.json)
deploys the Release stage. The [harness](../../../docs/test-harness.md) uses StarMap for its own bridge.
The mod adds no bridge commands. On Windows use `harness\ksa-agent.cmd` in place of `harness/ksa-agent`.

```sh
harness/ksa-agent --mod rover-lights --instance rl-stock launch --build
harness/ksa-agent --mod rover-lights --instance rl-stock run stock-lights
harness/ksa-agent --mod rover-lights --instance rl-stock stop
```

[stock-lights](../tests/game/scenarios/stock-lights.json) mounts a battery beneath a stock strut cube,
places all ten lights on a panel above it and launches the assembly. It checks each part ID before operating the
corresponding power consumer.

* Each marker draws its rated power while all eight beams stay off.
* With every fixture on, each consumer draws the [listed wattage](../README.md#choose-a-light)
  and all eight beams are active. The twin bar and long white strip each have two beams.
* All four pivoting heads travel from 10° down through level to 30° up.
* Switching everything off returns each reading to zero and deactivates every beam.

Inspect the screenshots for floating mounts, white or missing materials, or optics that glow with the
switch off. A module reporting active cannot tell you whether the projected light hits the right spot.

# With pre-game

```sh
harness/ksa-agent --mod pre-game,rover-lights --instance rl-pg launch --build --profile high
harness/ksa-agent --mod pre-game,rover-lights --instance rl-pg run rover-lights
harness/ksa-agent --mod pre-game,rover-lights --instance rl-pg stop
```

[rover-lights](../tests/game/scenarios/rover-lights.json) uses pre-game's Dune Runner and proving grounds.
It checks placement, switching, power and aiming under load. Compare the fixed-camera `beams-off`,
`flood`, `twin` and `spot` views for the width and direction of each beam. The scenario also captures
the markers and switches between daytime and night.

[catman-lights](../tests/game/scenarios/catman-lights.json) uses the same combined mod setup. It mounts all four
branded tilting fixtures on a powered stock panel, launches at Jazzy Rover Proving Grounds and captures their
housing plates in daylight, both as a group and individually. The Release run on KSA 2026.12.7.6067 passed all
48 steps. All five printed plates were legible in the captured closeups. The parts and archive checks confirmed
the original triangle count and texture allocation budget.

# Without a loader

For a direct test, start KSA without StarMap in a clean test profile containing Core and the unpacked
`rover-lights` folder. Enable the mod, check the log for content errors and confirm all ten parts appear
under **Lights**. Mount one of each type on a powered vehicle. Use **Light Switch** and **Actuate**
on a tilting part, then save and reopen the craft to confirm the parts and controls still work.

# Verification

On 2026-12-17, `stock-lights` passed all 227 steps with the optimized texture sizes. The ten lights drew
61.4 W together. `rover-lights` passed all 222 steps with pre-game. Both runs used KSA 2026.12.7.6067
on Windows and the harness's StarMap bridge.

A separate direct launch used an isolated Windows `USERPROFILE` with only Core and the extracted Release
ZIP enabled. The test profile's `[console]` section used `onLoad = [ "mods", "textures", "textures summarize", "exit" ]`.
KSA loaded all eight texture maps, completed initialization without content errors and exited normally.
This launch checked native loading only. Placement and switching used the harness.
