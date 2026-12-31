---
type: Validation Guide
title: Testing Magic Legs
description: Independent solver checks, the bridge commands, the 15.7 t test vehicle and acceptance scenarios.
---

# Checks

Run from the worktree root with the pinned assemblies beside the repository.

```sh
dotnet build mods/magic-legs/MagicLegs.slnx -c Release
dotnet run -c Release --project mods/magic-legs/tests/MagicLegs.Tests --no-build
python tools/release/validate-stage.py artifacts/stage/magic-legs --mod-id magic-legs --project mods/magic-legs/MagicLegs.csproj
harness/ksa-agent --mod magic-legs launch --build
for s in menu smoke suspension hud soft-landing hard-landing timewarp; do harness/ksa-agent --mod magic-legs run $s; done
harness/ksa-agent --mod magic-legs stop
```

On Windows use `harness\ksa-agent.cmd`. Each scenario also accepts `--check` without the game. Use the harness's isolated instance. Leave PartContactLoadDebug off around debris, as described in [the original drop notes](tuning.md).

# Solver checks

The game-free project compiles the shipped physics source. It compares 12,000 cold and repeated impulse roots to a 32-iteration reference and checks zero managed allocations for 256 warm steps with 16 legs and live trim changes. See the [profiling guide](performance.md) for the instrumented build. It exercises damping direction, relief, scale, contact loss, oblique impulse and friction, rotational velocity, different gravity, step convergence and overload. It also checks independent limits, relinking, valve force selection and signed tilt. Its two-support pitch fixture places the centre 1 m from one foot and 3 m from the other. It verifies a 3:1 static reaction ratio, balanced weight and more stroke on the heavy side.

# Bridge and live scenarios

The harness layer deploys the 31-part stock `leg-lander` with four deployed legs. `legs.state` returns readiness, first error, tuning, window state, drawn frames and the controlled vessel's deployed legs. The HUD reports viewport-local hit points, layout, tilt and selection. A trim of -1 means linked. Effective values include all parent limits. Travel, shown travel and peak are in unscaled metres. Loads are in newtons. Steps count only load-bearing steps. `legs.window` takes optional `open`, `reset`, `springKN` and `crashMPa`. Wait for a joined frame after a change. The bridge uses the same settings request as the console.

| Scenario | Evidence |
|---|---|
| menu | Click through the actual Mods menu, disable and re-enable Suspension HUD and open Settings. |
| hud | Drag all four master and leg meters. Check independent direction limits and actual sag. Relink one value and verify both row resets and Reset all. |
| smoke | The StarMap hooks load, all four stock parts resolve to 65 MPa, and all four are registered. |
| suspension | An oblique landing settles. All four pistons move, the console draws, increasing the spring scale reduces visible sag, the game's template resolves to 55 MPa, and reset restores defaults. |
| soft-landing | Initial vertical speeds of 2 and 3 m/s at three lunar sites plus an engine-braked descent. All parts must remain and surface speed must fall below 0.5 m/s. |
| hard-landing | Two drops per site from 15 m at an initial 8 m/s downward. Each site must show part loss. |
| timewarp | The four-leg Luna craft goes on rails within eight simulated seconds. Request 1000×, check that all four load counters stay fixed, change spring force, check the new sag and second sleep, then launch under thrust. |

For the warp rate divide the change in `simTime` by the change in `playerTime` in the logged sample after one second of warmup. The selected speed alone cannot show a physics bottleneck. The regression checks rails and step counts so it also works on slower hosts.

The drop scenarios use accelerated time for the long waits. The timed braking burn uses normal speed. In the HUD screenshot, check that **COMPRESSION** sits above the travel percentages and every force reading includes **kN**. Check the screenshots and log for stale transforms and worker exceptions. For a new KSA build also check a retract/deploy cycle and a save reloaded on sloping ground.

# Live measurements

On Windows, KSA 2026.12.16.6121, StarMap 0.5.4, low profile. A 15,687 kg lunar test craft with initial ENU velocity (0.45, -0.12, -2) m/s kept all 31 parts. Peak strokes were 213, 162, 177 and 236 mm. Settled travel ranged from 122 to 134 mm at 26 kN and from 55 to 61 mm after increasing the force scale to 65 kN. These figures are one run, not universal thresholds. All seven soft landings kept all parts and reported zero surface speed to the bridge's precision. All six scenarios passed. Each first hard hit left 25 of 31 parts. A pointer click on the spring slider changed the setting from 26 to 53.86 kN and Restore defaults returned it to 26. Publish display loads after workers join, as reading the accumulator during its per-step reset could show a transient zero.

On the same lunar fixture the HUD test left one leg near 100% and raised the spring master to 200%. After settling the first leg compressed about 114 mm and the opposite one 52 mm. In a separate pointer test with all masters at 100%, softening springs 2 and 3 to 77% and 40% brought tilt from 0.91° to 0.08° after five seconds and about 0.20° later. These values depend on terrain and foot placement.

## Time warp on Luna

Windows, KSA 6121, StarMap 0.5.4, low profile. Drop `leg-lander` upright from 3.2 m at 2 m/s down with damage enabled. Sample `vehicle.info` and `legs.state` after 4, 8 and 20 simulated seconds at 4×. Request 1000× and sample four times a real second apart. The table gives the measured multiplier from the first to last warp sample. All landings retained 31 parts. The control used stock rigid feet with the same 65 MPa XML and no Magic Legs DLL.

| Luna latitude, longitude (degrees) | Before (6043b912) | XML only | With settling | Extra steps per leg during warp, before → after |
|---|---:|---:|---:|---:|
| 0.60763, 23.26298 | 228.6× | 986.2× | 987.3× | 44,425 → 0 |
| 0.69201, 23.33601 | 224.3× | 987.1× | 987.3× | 44,661 → 0 |
| 0.49864, 23.72649 | 214.1× | 986.2× | 987.0× | 43,330 → 0 |

The original solver stayed off rails at every sample despite zero displayed surface speed. The control was on rails by 8 s. With [settling](suspension.md#settling-and-time-warp), all three were on rails by 4 s and stayed there. In the separate `timewarp` test, changing the spring force from 26 to 65 kN after warp reduced compression from about 13 to 6 cm. The craft settled again and climbed at 10.33 m/s after two seconds of thrust. All seven `soft-landing` cases also reported `Landed` on rails. The six hard hits each lost parts.

## Terrain contacts with all three mods

Run in the default isolated harness from the repository root. The rover pack pulls in Rovers Core. Start a fresh game for `vehicle-marks`. Its pad counter includes all craft. Running it immediately after `hard-landing` left both `magic-legs-test` and `soil-test` on Luna and counted eight pads.

```sh
harness/ksa-agent --mod magic-legs,one-small-step,ooo-rovers launch --build --profile high
harness/ksa-agent --mod magic-legs run vehicle-marks
harness/ksa-agent --mod magic-legs run rover-exclusion
harness/ksa-agent --mod ooo-rovers-core run tire-tracks
harness/ksa-agent --mod one-small-step run save
python -B mods/magic-legs/tests/game/vehicle-gallery.py
harness/ksa-agent --mod magic-legs stop
```

The live vehicle scenario also works with Magic Legs alone. Check that four loaded pads settle without stamping again, a tipped hull gouges the ground and a low-grip slide produces linked marks with zero drops. In `rover-exclusion`, MoonBuggy should leave only tire tracks while driving and cut a vehicle mark when inverted. It replaces the previous scenario's `soil-test` vehicle so the dropped lander cannot contaminate the global counters. For a mixed craft, repeat the `vehicle-marks` drop with a four-leg lander carrying a rover core and wheels. Deploy the legs fully and verify four pad marks and zero tire strips, then retract the legs and drive on the tires. Clear both histories after settling to isolate rolling contacts. With all three active, compare `marks.state`, `steps.state` and `rover.tireTracks`. Each should report `privateCore=true` and a different mod directory for `core`.

On build 6121, the local six-wheel `lander rover 1a` test used a separate copy with its four LandingLegAnimation goal and current times at 4.95833 seconds. A drop from 5 m at 1.2 m/s down near 0.60763°, 23.26298° on Luna produced four pad prints and no tire strips. At grip 0.06, a 3.5 m drop with ENU velocity [0, 2.4, -1.1] produced four prints and linked scrapes with zero dropped contacts. The original with legs stowed drove for six seconds at a 1.5 m/s target after settling and left only tire tracks. Use `rover.place` for the driving check. A hard drop onto the wheels can also put the hull into the soil.

The gallery uses the disposable one-small-step-test slot created by the save scenario. It temporarily replaces only the Magic Legs sidecar, then restores it and reloads the slot. Inspect `.harness/vehicle-gallery.png` for the 18 impact patterns and `.harness/joined-scrapes.png` for three runs of 14 unequal segments. The middle run should stay straight with individual lines cut by irregular patches of crumbled soil. Check for visible joints or uniformly spaced breaks. These are controlled in-game comparisons. Use the scenario screenshots to assess actual contacts.

Check `.harness/lunar-impacts.png` and `.harness/lunar-scrapes.png` at the same 50° field of view, 7 m above the marks and 6 m back. These use about 54% and 59% of full force. Verify a dark recessed bed, a raised lip that catches light on one side and continuous scrapes with no rectangular seams. Two pads flank the wide scrape view for scale. Compare with the live slide-wide shot from vehicle-marks at 8 m up and 7 m back. Use `marks.inspect` with `height` and `offset` in metres for other angles.
