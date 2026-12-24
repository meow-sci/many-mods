---
type: Validation Guide
title: Testing Out of Power Systems
description: Exercise the fifteen parts on stock assemblies and compare beams on a Dune Runner with OutOfOptions and ooo-launch-complex installed.
tags: [ooo-electrics, harness, testing]
resource: ../tests/game/scenarios/
generated: { by: codex, at: 2026-12-17T18:21:00Z }
status: stable
---

# Standalone parts

Run the [package checks](overview.md#build-and-check) first. [ksa-agent.json](../ksa-agent.json)
deploys the Release stage. The [harness](../../../docs/test-harness.md) uses StarMap for its own bridge.
The mod adds no bridge commands. On Windows use `harness\ksa-agent.cmd` in place of `harness/ksa-agent`.

```sh
harness/ksa-agent --mod ooo-electrics --instance rl-stock setup
harness/ksa-agent --mod ooo-electrics --instance rl-stock launch --build
harness/ksa-agent --mod ooo-electrics --instance rl-stock run modular-lights
harness/ksa-agent --mod ooo-electrics --instance rl-stock run stock-lights
harness/ksa-agent --mod ooo-electrics --instance rl-stock run marker-night
harness/ksa-agent --mod ooo-electrics --instance rl-stock stop
harness/ksa-agent --mod ooo-electrics --instance rl-colors setup
harness/ksa-agent --mod ooo-electrics --instance rl-colors launch
harness/ksa-agent --mod ooo-electrics --instance rl-colors run marker-colors
harness/ksa-agent --mod ooo-electrics --instance rl-colors stop
```

[stock-lights](../tests/game/scenarios/stock-lights.json) places all five 250 mm marker strip colors
and all five round marker colors in separate rows on a powered stock panel. It checks native part
and shared subpart IDs, the ten fixed hex-head bolt scales, point-light type, range, intensity, RGB
and emitter ownership. Each strip switches independently, both marker families switch as a group,
and every consumer returns to zero when off. [marker-night](../tests/game/scenarios/marker-night.json)
follows on the same fixture and captures each five-color family in isolation in darkness.

[modular-lights](../tests/game/scenarios/modular-lights.json) mounts the five aimable variants on
separate rows of a powered stock panel and verifies every part's native FaceSnap attachment, one
connected tree, five consumers and actuators, the shared template identities of every front head,
cooling cassette, spacer, bracket, pin and all 72 bolts, and 21 native projectors. It checks every projector's 2700 K
RGB value and owner. The switch of each complete assembly activates only its own beams and consumes
7 W per head. Every moving subpart retains its expected position and rotates with the hinge at home,
quarter, half, three-quarter, full travel and interpolated level. For all 42 moving hex-head bolts
it evaluates the rotated pivot and head-face normal throughout the sweep. The 30 stationary
foot and pivot bolts retain their fixed positions and directions. For every head and aim position,
reflection evaluates the actual native light template and animated parent quaternions to verify the
projected direction in part space, including the 6° outward splay of the outermost heads.

The stock and marker-night scenarios are generated from the explicit expected fixture layouts and state assertions in
[generate-stock-scenarios.py](../tests/game/generate-stock-scenarios.py). Run that script after editing
the layouts or test coverage, then validate the generated JSON using `ksa-agent --mod ooo-electrics run <scenario> --check`.

Inspect the screenshots for floating mounts, missing materials, damaged or occluded optics and the
correct emissive behavior. Each modular variant is switched on individually because the forward
lighting pass allows only eight selected lights. The active native modules and calculated directions
prove the functional assembly, while the screenshots show the actual rendered result.

[marker-colors](../tests/game/scenarios/marker-colors.json) mounts the five round marker variants on a
stock panel. Its 161 steps check each template ID, RGB value, 0.6 W consumer, switch isolation and
active point light in daylight and at night. Use a fresh instance for its ten-hour time advance.

# With OutOfOptions and ooo-launch-complex

```sh
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg setup --profile high
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg launch --build --profile high
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg run ooo-electrics
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-pg stop
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-placards setup --profile high
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-placards launch --profile high
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-placards run oops-placards
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex,ooo-electrics --instance rl-placards stop
```

[ooo-electrics](../tests/game/scenarios/ooo-electrics.json) uses OutOfOptions' Dune Runner and ooo-launch-complex's proving grounds.
It mounts four 250 mm amber/red marker strips (1 W each), a six-head bar, a twin bar and two single spots. It checks
placement, switching, consumption and aiming under load. Compare the fixed-camera `beams-off`,
`six-head`, `twin` and `spot` views for the direction of each isolated fixture.

[oops-placards](../tests/game/scenarios/oops-placards.json) uses the same combined mod setup. It mounts all five
modular fixture sizes in separate rows on a powered stock panel, launches at Jazzy Rover Proving Grounds,
and captures each shared OOPS R03.3 housing placard in direct daylight. Inspect the weathered paint, chipping, lightning bolt and infinity mark.

# Without a loader

For a direct test, start KSA without StarMap in a clean test profile containing Core and the unpacked
`ooo-electrics` folder. Enable the mod, check the log for content errors and confirm all fifteen parts appear
under **Lights**. Mount each type on a powered vehicle. Use **Light Switch** and **Actuate** on a tilting part,
then save and reopen the craft to confirm the parts and controls still work.

# Verification

**KSA 2026.12.16.6121 (2026-12-24):** all seven scenarios passed: `stock-lights` 773 steps, `modular-lights` 11173, `ooo-electrics` 232,
`marker-colors`, `marker-night` 125, `oops-placards` 53 and `electrics-surface-attach` 65. `ooo-electrics` reads the lamp heads at new sub-part
indices, because the placards of 2026-12-20 come first in the part. `electrics-surface-attach` failed once right after `oops-placards` and
passed alone.

The current fifteen-part design adds five common 250 mm marker strip colors, a solid shared hex-head
fastener, locally weathered directly mating projector castings, a unified straight-taper bracket and a one-piece marker strip housing. Blender 5.3.1 deterministic export, actual continuous hinge-clearance
checks and the native asset/texture contracts passed. Every tilting fixture clears the mount and bracket
feet by at least 5.18 mm. The 58-file Release stage and archive checks passed. It contains 2,184 unique
render triangles, 36,800 placed render triangles, and 7,339,776 BC5/BC7 texture-block bytes. The measured
blueprints (all seven sheets) regenerated byte-identically. Compared with the preceding design, the new strip housing mesh and projector casing UVs changed. The casing's
exclusive 144 × 144 px atlas patch adds surface wear in the diffuse, normal and ORM maps. The pixel audit
confirmed zero changed pixels outside that patch. Projector triangle positions and normals compare exactly. Native
XML, animation clips, picking and collision meshes and the other render mesh payloads compare byte-identically.

All seven updated scenario files passed the offline harness schema check. The `stock-lights`
scenario now has 773 steps (346 expectations), `marker-night` 125 steps (41 expectations), and
`modular-lights` 7,855 steps (5,721 expectations).
After owner approval, the consolidated branch passed all 9,199 live scenario steps on KSA 2026.12.7.6067
with StarMap 0.5.4 and the `high` graphics profile, including the full modular sweep (7,855), stock lights
(773), marker night (125), marker colors (161), Dune Runner with the complex (232) and Catman artwork (53).
Every run completed with zero failed or skipped steps. The combined instance exited normally. Direct
loader-free game acceptance remains a separate check.

## Previous art iterations

The 2026-12-20 clean-face and plain-spacer revision passed all 7,855 steps (5,721 expectations)
in `modular-lights` on KSA 2026.12.7.6067 with StarMap 0.5.4 and the `low` graphics profile.
Every moving projector, cassette, spacer and plate bolt reached the five native aim keys and the
interpolated level angle. Every beam reported the expected direction and each bar's independent
switch and rated power passed. The isolated instance stopped normally with code zero and logged no
warnings or errors. Scenario waits require 90 game frames at each commanded angle so slow rendering
cannot leave the animation partly retracted during a pose assertion.

That export's asset checks verified 14 fixtures, 3,200 unique render triangles, 33,080 placed render
triangles, 7,165,184 BC5/BC7 texture-block bytes and a 42-file Release stage with an exact archive
checksum. All five assemblies clear the stationary bracket feet and mounting plane through the
continuous revolution by at least 7.91 mm, including actual rear fin defects and moving plate bolts.

The clean-face and plain-spacer revisions preserve all nine fixed-light native Part and SubPart
definitions, their 17 referenced render/picking/collision mesh payloads and every encoded texture
file byte for byte against the tested shared socket-bolt build. The native stock and marker test
results covered those nine parts at that revision. The five strip marker variants replace the earlier strip geometry and lighting configurations in the current design.

The optional Dune Runner and Catman scenario JSON validated offline during that iteration. Their live runs and direct loader-free launch were deferred for continued art iteration.

On 2026-12-20 the shared socket-bolt revision passed all 12,391 steps (9,081 expectations) in
`modular-lights`, all 316 steps (153 expectations) in `stock-lights` and all 16 steps in
`marker-night` on KSA 2026.12.7.6067 with StarMap 0.5.4 for the harness bridge. The isolated
instance stopped normally with exit code zero and logged no warnings or errors. The subsequent
single-foot bracket mesh retains byte-identical native XML and all five animation GLBs. A fresh
instance passed a 1,769-step geometry smoke scenario (1,035 expectations) on that mesh,
including native mounting of all five modular sizes, isolated switching and representative
head rotation at every quadrant, endpoint and level. The same instance then passed all
161 steps (65 expectations) in `marker-colors`, including its ten-hour time advance. That revision's asset check confirmed
3,352 unique render triangles, 41,664 placed render triangles on 14
fixtures, 7,165,184 BC5/BC7 texture-block bytes, a 42-file Release stage and exact archive checksum.
All five assemblies clear their bracket feet and mounting plane throughout the continuous 360°
sweep by at least 2.72 mm, including the actual rear fin defects and all moving socket bolts.

On 2026-12-20, the first modular family revision passed the deterministic Blender 5.3.1 export,
asset checks for all fourteen parts, continuous sweep clearance, Release stage and archive checks.
On KSA 2026.12.7.6067, with StarMap 0.5.4 for the harness bridge, `stock-lights` passed all 268 steps
(121 expectations), `marker-night` passed all 16 steps, and `modular-lights` passed all 4,442 steps
(3,201 expectations), including all 21 evaluated native beam directions at each aim position. The
combined instance's `marker-colors` run passed the first 129 steps before its second 10-hour time
advance timed out. Its clean-instance rerun passed as recorded above.

## Previous revisions

The thirteen-part revision passed all 547 steps (238 expectations) in `stock-lights`, all 161 steps
(65 expectations) in `marker-colors` and all 16 steps in `marker-night` on KSA 2026.12.7.6067 in an
isolated `low` graphics profile. It passed deterministic export and Release stage checks, and a
separate loader-free launch loaded all 16 BC5/BC7 textures and completed initialization.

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

## Approved OOPS housing finish and placard (2026-12-20)

The final standalone Release package passed on KSA 2026.12.7.6067 and StarMap 0.5.4 using the high profile. `modular-lights` passed 11,173 steps, including attachment, individual light controls and the full native sweep with the rear-facing placards and all 21 sets of shared fasteners. `stock-lights` passed 773 steps and `marker-night` passed 125 steps. The five round and five strip colors visibly emit their expected light in the nighttime images. The studio captured the approved housing finish under isolated direct sun, Earth low sun and orbital light, and Luna and Mars surface conditions. The full sweep geometry checker verified at least 5.18 mm clearance from the mounting plane and feet for every fixture. The approved SVG/PNG master regenerates all three placard texture maps byte-for-byte.

The subsequent warning-stripe and casing-grime revision passed the shared asset exporter check, the complete bracket sweep and all 15 fixture asset checks. Native KSA studio captured the front and rear of all five projector sizes from the re-encoded KTX2 maps, plus both approved rover-core revisions. The twelve captures completed without errors; their color, wear and stripe placement were reviewed before packaging.

## APG-inspired cooling fins

The approved graphite-gray nine-fin cassette passed the deterministic native exporter check, all 15 fixture asset checks and the full bracket sweep (minimum 5.18 mm clearance). The Release build and staged package validation passed. Native KSA 2026.12.7.6067 studio rendered the front and rear of all five lamp sizes from the exported GLB and KTX2 maps, along with both rover cores using their matching tapered fins. All twelve captures succeeded and the isolated studio exited normally.
