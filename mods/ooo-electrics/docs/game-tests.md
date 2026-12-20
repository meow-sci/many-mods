---
type: Validation Guide
title: Testing Out of Power Systems
description: Exercise the thirteen parts on stock assemblies and compare beams on a Dune Runner with OutOfOptions and ooo-launch-complex installed.
tags: [ooo-electrics, harness, testing]
resource: ../tests/game/scenarios/
generated: { by: codex, at: 2026-12-17T18:21:00Z }
status: stable
---

# Standalone parts

The current thirteen-part revision passed all 547 steps (238 expectations) in `stock-lights`, all 161 steps
(65 expectations) in `marker-colors` and all 16 steps in `marker-night` on KSA 2026.12.7.6067 in an
isolated `low` graphics profile. The captures showed all five distinct round colors in daylight and at night,
warm-white projected beams and clearance through the aiming travel.

On 2026-12-20, the shared prototype export passed all 467 steps (198 expectations) in `stock-lights` and all
16 steps in `marker-night` on KSA 2026.12.7.6067 with StarMap 0.5.4 and the `low` graphics profile.
The isolated installation contained the stock game, harness bridge and Out of Power Systems. Both twin projector
children retained their positions and full aiming travel. Screenshots showed the distinct amber and red marker
glow switching correctly and the twin optics rotating together. The game log contained no warnings, errors or
fatal messages, and the instance exited normally with code zero.

The 2026-12-19 package-rename verification passed all 341 `stock-lights` steps, including every fixture, switching and full-circle actuation, and all 16 `marker-night` steps with only `ooo-electrics` installed beside the stock game and harness bridge. The `electrics-surface-attach` scenario also passed on the six rover part families both with and without the launch complex installed.

The earlier 2026-12-19 `stock-lights` run passed all 317 steps. It verified the four rotating heads at their factory aim, each quarter turn, the full 360° endpoint and interpolated level aim, plus all ten fixtures’ power and light switches.

Run the [package checks](overview.md#build-and-check) first. [ksa-agent.json](../ksa-agent.json)
deploys the Release stage. The [harness](../../../docs/test-harness.md) uses StarMap for its own bridge.
The mod adds no bridge commands. On Windows use `harness\ksa-agent.cmd` in place of `harness/ksa-agent`.

```sh
harness/ksa-agent --mod ooo-electrics --instance rl-stock launch --build
harness/ksa-agent --mod ooo-electrics --instance rl-stock run stock-lights
harness/ksa-agent --mod ooo-electrics --instance rl-stock run marker-night
harness/ksa-agent --mod ooo-electrics --instance rl-stock run marker-colors
harness/ksa-agent --mod ooo-electrics --instance rl-stock stop
```

[stock-lights](../tests/game/scenarios/stock-lights.json) mounts a battery beneath a stock strut cube,
places the original ten light templates on a panel above it and launches the assembly. It checks each part ID before operating the
corresponding power consumer.

* Each marker draws its rated power and its colored point light is active while all eight white beams stay off.
* With every fixture on, each consumer draws the [listed wattage](../README.md#choose-a-light)
  and all eight beams and four colored marker lights are active. The twin bar and long white strip each have two beams.
  All eight spot beams report the 2700 K RGB values.
* All four actuators travel a complete revolution from the 10° down factory angle. The twin bridge and both
  shared-model projector children are checked at each quadrant, both endpoints and level forward. Their 168 mm
  spacing and common pivot remain fixed. Every actuator uses the same two bracket and pivot templates.
* Switching everything off returns each reading to zero and deactivates every beam.

Inspect the screenshots for floating mounts, white or missing materials, or optics that glow with the
switch off. A module reporting active cannot tell you whether the projected light hits the right spot.

The [marker-colors](../tests/game/scenarios/marker-colors.json) scenario mounts all five round markers on a stock
panel. The 161 steps check each template ID, RGB value, individual 0.6 W consumer, switch isolation and active
point light. It captures the amber, red, green, blue and warm-white lenses in daylight and at night.

# With OutOfOptions and ooo-launch-complex

```sh
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg launch --build --profile high
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg run ooo-electrics
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg stop
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-catman launch --build --profile high
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-catman run catman-lights
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-catman stop
```

[ooo-electrics](../tests/game/scenarios/ooo-electrics.json) uses OutOfOptions' Dune Runner and ooo-launch-complex's proving grounds.
It checks placement, switching, power and aiming under load. Compare the fixed-camera `beams-off`,
`flood`, `twin` and `spot` views for the width and direction of each beam. The scenario also captures
the markers and switches between daytime and night.

[catman-lights](../tests/game/scenarios/catman-lights.json) uses the same combined mod setup. It mounts all four
branded tilting fixtures on a powered stock panel, launches at Jazzy Rover Proving Grounds and captures their
housing plates in daylight, both as a group and individually. Inspect all five prints for the lowercase catman
wordmark, the **all the W** lettering and the yellow final stroke of the W. The Release run on KSA
2026.12.7.6067 passed all 48 steps. The parts and archive checks confirmed the original triangle count and
texture allocation budget.

# Without a loader

For a direct test, start KSA without StarMap in a clean test profile containing Core and the unpacked
`ooo-electrics` folder. Enable the mod, check the log for content errors and confirm all thirteen parts appear
under **Lights**. Mount one of each type on a powered vehicle. Use **Light Switch** and **Actuate**
on a tilting part, then save and reopen the craft to confirm the parts and controls still work.

# Verification

The current thirteen-part revision passed the deterministic Blender 5.3.1 export and asset checks for 39
native files. The [bracket clearance check](../tools/check-bracket-clearance.py), also run by
`art/make.ps1 -Stage check`, verified that each shared bracket and pin sits symmetrically on its partner,
each pin engages the actual housing, and the continuous rotation clears the feet and mounting plane.
The minimum confirmed margins are 2.61 mm for the projector fixtures and 27.08 mm for the flood bars.
The shared meshes have 7,096 unique visible triangles and 14,720 placed triangles, with 7,165,184
bytes of BC5/BC7 texture blocks across 16 KTX2 files. The Release stage and archive validation passed
with 41 files and a ZIP size of 1,001,583 bytes.
A separate loader-free launch enabled Core and Out of Power Systems only, loaded all 16 KTX2
maps with their expected BC5/BC7 formats, completed initialization and exited with code zero. The
only reported error was the known master-server DNS failure after initialization.

The 2026-12-20 shared model export passed the Blender 5.3.1 full regeneration and deterministic export check. The
texture encoder reused all eight PNG fingerprints and existing KTX2 payloads. The native asset check verified
all ten fixtures, closed meshes, UV bounds, 10,800 unique visible triangles and 13,764 placed triangles, and
6,990,464 texture block bytes. The Release stage contained 25 files including the manifest and license.
Archive validation and the standalone harness run both passed. An independent KSA run without StarMap enabled
only Core and the Release ZIP in an isolated user profile. All eight KTX2 textures loaded in the expected
BC5/BC7 formats, initialization completed, and the game exited with code zero. The known DNS error reaching
the master server was logged after initialization. The run reported no content errors.

On 2026-12-18, the revised Catman artwork was projected onto all five 50 × 18 mm plates in the existing
diffuse atlases. The source PNG comparison confirmed that no texels outside the five original plate UV bounds
changed. Both diffuse masters were re-encoded. The mesh and UV check, Release build, package validation and
archive checksum passed. All ten parts retained 13,764 visible triangles and 6,990,464 texture block bytes.
The combined `catman-lights` scenario passed all 48 steps on KSA 2026.12.7.6067 in the `high` graphics profile.
Its group and individual in-game captures showed the five new prints and the integrated lightning stroke.
The standalone `stock-lights` scenario passed all 227 steps in a fresh `low` profile, including placement,
switching, consumer power and aiming. Both instances stopped normally.

On 2026-12-18, the renamed package built in Release with zero warnings and errors. The stage contains 43 files,
including the manifest and license. All ten parts, 13,764 visible triangles and 6,990,464 texture block bytes match
the prior build. The part check, archive checksum and comparison with the installed stage passed. The read-only
art check verified all ten exported meshes and both UV atlases.

The standalone `stock-lights` scenario passed all 227 steps on KSA 2026.12.7.6067 (StarMap 0.5.4 for the harness bridge).
The same 227 steps passed in a fresh `ooo-rovers-core,ooo-electrics` instance, exercising the native light parts alongside
OutOfOptions' rover provider without ooo-launch-complex installed.
With all three packages enabled, `ooo-electrics` passed all 222 steps in the `high` graphics profile. The fixed night
captures showed a broad flood, separate twin headlight cones, a focused spot, and darkness with the beams off.
The fresh all-three `catman-lights` run passed all 48 steps in the same profile. The daylight closeups show the five
service plates legibly on the four fixtures.
The native-only profile loaded exactly Core and Out of Power Systems from the checked ZIP, reported all eight KTX2 maps,
instantiated Sol, completed initialization and exited with code zero. The KSA log recorded a DNS error reaching its
master server after initialization; there were no content errors. This run verifies native loading and the harness
run verifies placement, power, aiming and switching.

On 2026-12-17, before the package rename, `stock-lights` passed all 227 steps with the optimized texture
sizes. The ten lights drew 61.4 W together. The combined rover scenario passed all 222 steps with ooo-launch-complex.
Both runs used KSA 2026.12.7.6067 on Windows and the harness's StarMap bridge.

A separate direct launch used an isolated Windows `USERPROFILE` with only Core and the extracted Release
ZIP enabled. The test profile's `[console]` section used `onLoad = [ "mods", "textures", "textures summarize", "exit" ]`.
KSA loaded all eight texture maps, completed initialization without content errors and exited normally.
This launch checked native loading only. Placement and switching used the harness.

`electrics-surface-attach` passed 65 required steps with the enlarged colored LED button in the combined installation.
The 341-step standalone fixture test also checked the larger colored markers, native point emitters and full aiming travel.
The night comparison retained the softer point intensities (0.25 for buttons and 0.45 for strips).
The consolidated `ooo-electrics` run passed 222/222 steps using the enlarged strips, the final softened glow and the
full-travel animation on the Dune Runner.
