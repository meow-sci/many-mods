---
type: Test Guide
title: Testing ooo-launch-complex in the game
description: How to build and verify ooo-launch-complex in Release, run its headless and KSA checks, and use its bridge commands, scenarios and shot lists.
tags: [testing, harness, ooo-launch-complex]
generated: { by: codex, at: 2026-12-16T22:43:18Z }
status: stable
---

# Running the checks

From the repository root use the [pinned game assemblies](../../../build/ksa-game-assemblies.env).
The [ooo-launch-complex workflow](../../../.github/workflows/ooo-launch-complex.yml) checks its own Release package.
The rover core and official asset pack are required dependencies; the [core test guide](../../ooo-rovers-core/docs/game-tests.md) covers the standalone rover suites.
The harness supplies carts and test craft. On a fresh instance the core registers all nine official rovers before KSA scans Vehicles.
Run `rover-native-launch-sites` at the default interface scale with the stock Sol body list. It opens the
stock launch menu for MoonBuggy, clicks Luna and Mars without reselecting Location, and launches at
Apollo11 and Viking1. It also checks an explicit Apollo12 selection and the original Earth site.
The launch check passed 69 steps on KSA 6121.

Check `shared-provider-catalogue` and `ready-made-launch-names` without seeding a second copy of the official designs.

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet build mods/ooo-rovers/OutOfAlignmentRovers.slnx -c Release
dotnet build mods/ooo-launch-complex/OutOfOptions.LaunchComplex.slnx -c Release
dotnet run -c Release --no-build --project mods/ooo-launch-complex/tests/OutOfOptions.LaunchComplex.Architecture.Tests
dotnet run -c Release --no-build --project mods/ooo-launch-complex/tests/OutOfOptions.LaunchComplex.Complex.Core.Tests
python mods/ooo-launch-complex/tools/check-stage.py artifacts/stage/ooo-launch-complex
```

## Current art validation

The 2026-12-20 OWW review built all three affected packages in Release with zero compiler warnings or errors.
The rover core game and physics suites passed 106/106 and 152/152, and the launch complex architecture and
core suites passed 8/8 and 55/55. All three stage inventory checks and the 27-part rover asset check passed.
The harness validated all 66 launch-complex scenarios (8,120 steps) and 27 shot lists (443 pictures) using
`--check` offline. After centering the reception plaque, the complex Release build and stage checker passed
again. The final stage contains 391 files and 100,837,045 bytes. Its 64,496,069-byte ZIP contains matching
file paths and bytes. The targeted Admin art checker passed with zero problems.

The art checker compared the main baseline (`bc092d90`) and the branding worktree using the same six
available collider cache files for Admin, crew, engines, grounds, pad and shells (5,565 colliders). Nine
unchanged module caches were absent in the fresh worktree. All mesh budgets and available collider, pad-ramp,
plaza-cart-bay and craft clearance checks passed. Both versions passed five walks and reported the same three
walk failures, with identical coordinates and distances, on the VAB floor and gallery and Science Center
approaches. This limited comparison found no branding-related walk regression. A full art walk check still
needs all module collider caches.

## Run in KSA

The owner approved the One Way Works Spaceport branding after 57 successful native 1920 × 1080 captures
covering reception and plaza, the wayfinding totem, dome at different times of day, VAB, facilities, railway
and all three cart liveries. The game exited normally.

Follow the [harness guide](../../../harness/docs/HARNESS.md). Use a dedicated instance with the rover core, official part pack and launch complex. The harness layers supply test craft and complex fixtures. For a clean integration run with all four product packages, use `--config mods/ooo-launch-complex/ksa-agent.integration.json`; this excludes the intentionally broken complex test fixtures.

```sh
dotnet build harness/Harness.slnx -c Release
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex launch --build
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex run shared-provider-catalogue
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex run complex-visit
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex run complex-site
harness/ksa-agent --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex stop
```

On Windows use `harness\ksa-agent.cmd`. Format-check any scenario with `run <name> --check`.
2026-12-19 package-split validation used a clean four-package instance. The provider catalogue found seven rover and three cart designs from native asset declarations, all ten design launch names succeeded, and the complete complex build workflow passed 241 steps. The occupied golf cart course passed 104 steps: it reversed 9.126 m out of the plaza bay, travelled 83.538 m over the pad ramp with zero solver fallbacks, completed the full-speed turn, preserved all three carts over save/load and 1000x time compression, and returned the driven cart to its bay. The same catalogue passed with electrics absent. In isolated negative starts, StarMap rejected the complex when the core was absent, and the complex reported its required official rover asset pack when `ooo-rovers` was absent. The workflow now establishes its plaza fleet precondition explicitly and advances simulated frames after the native editor launch so its parking assertion remains meaningful on slow-rendering systems.

Each run prints a report path and saves screenshots alongside the observations and assertions. The combined
[Out of Power Systems game tests](../../ooo-electrics/docs/game-tests.md) additionally install Out of Power Systems.

The `complex-polish` shot list captures the kitchenette sink, astronaut corps photo wall, unobstructed plaza seal
and upstairs lighting in the game. The Blender checks passed with zero geometry, clearance or walk problems.
The eight native day/night views confirm a clear seal, separated sink and photo-wall surfaces, and controlled upstairs
light pools without the large bloom patches.

The `complex-hud-4k` scenario runs with a 3840-wide framebuffer (2108 pixels high on the decorated
Windows test window). The action buttons grew from 121 × 29 px to 145.2 × 34.8 px and then held that size
while the map increased from 342 × 250 px to 615.6 × 450 px. Filters remained 52 px apart. The 4K run
passed 58 steps. The regular HUD test passed 367 steps, Quick Switch passed 173, and both the placement (110)
and restart/persistence (60) scenarios passed on KSA 2026.12.7.6067.

## KSA 2026.12.16.6121 (2026-12-24)

75 of the 77 scenarios pass, some only when run again alone or in a new game (`complex-save`, `complex-road-joints`, `complex-hud-quick-switch`,
`complex-hud-4k`). Offline: build, architecture and core checks (58 of 58), stage check (391 files).

* Shadows: the 22 pictures of the cascade list are right, and shadows stay in place when the map size changes (`complex-shadow-resize`: 4096, 512, 1024, 4096).
  Shadows of cables and struts were not looked at separately.
* `complex-trench-smoke` passed all 421 steps and `complex-trench-smoke-editor` 98, with the prepare list before each. The first runs ended the game
  at the 4K pictures: [the game loses texture slots](complex/known-issues.md#texture-slots). The scenario now takes its pictures at scale 1.
* Scenarios brought up to date, none for the game version: `complex-hud` expects the proving grounds as the first place to build a rover and, since the panel
  starts at the right (2026-12-20), that it moves flush to the right edge when Quick Switch opens (370 steps). `rover-editor-four` and
  `rover-editor-catalogue` click one row lower in the parts grid; the catalogue passes (429). `shared-provider-catalogue` expects 27 patched methods.
* Still red: `rover-editor-four` (`spawnBottom` -0.28, limit -0.25) and `rover-editor-six` (5 of 6 wheels touching after braking), both in the
  [open issues](complex/known-issues.md#function-and-proof).
* `complex-walk-full` passed all 75 steps (1057 s) with no other game running. Beside other games the kitten stops, because the game drops held keys
  when its window loses the focus.

## Verification history

### Render hook compatibility

On KSA 2026.12.7.6067 with StarMap 0.5.4, the Borea release 1.20.0 could show the three carts and kitten over bare grass when purr2d2 was enabled. The installed package contained the complete 1,434-piece scene. A controlled reproduction compiled `Program.UpdateRenderingResources(int)` with an earlier Harmony prefix, before the spaceport patched the tiny `Universe.UpdateRenderData` forwarder. The scene and carts loaded, but after 40 frames the site renderer had executed zero times. The top-down capture matched the reported failure. Purr2D2 2.51.0 patches the same frame caller for its saber lights. A normal combined launch can still work when the spaceport hook is installed before the caller's compilation.

The fixed site submission wraps the native call in the caller's IL and retains the native call before the site's submission and subsequent static-object upload. The test-only `complex-early-render-probe` installs the earlier caller prefix at `StarMapBeforeMain` and is excluded from the published spaceport payload. Run the scenario with that layer to force the formerly broken ordering:

```sh
harness/ksa-agent --config mods/ooo-launch-complex/ksa-agent.render-compatibility.json --instance complex-render-compatibility launch --build
harness/ksa-agent --config mods/ooo-launch-complex/ksa-agent.render-compatibility.json --instance complex-render-compatibility run complex-render-hook-order
harness/ksa-agent --instance complex-render-compatibility stop
```

The 31-step flight/draw-toggle checks passed with the fixed spaceport and early probe alone, and again with the actual installed purr2d2 2.51.0 package enabled. The expanded 43-step scenario then passed with all three in the same game and the Borea graphics configuration at 1280 × 720. The overview submitted 1,205 visible pieces and 120 props, with zero missing objects, and the draw toggle stopped submissions until re-enabled. The VAB editor test submitted 141 pieces, 160 lights and six shadow cascades with no render problem. All games exited normally. The paired native images in `.harness/out/render-hook-order-broken.png` and `.harness/out/complex-render-hook-order-20261221-173645/18-plaza-top-down.png` show the missing and restored plaza respectively.

### Flame trench smoke

Use a dedicated instance and the clean integration configuration. The test fixture is a stock large probe core,
three Size E solid segments, and a native Size E SRB thrust assembly. It has five parts and 183,679 kg of APCP
propellant. Settle the site's solar clock before spawning the rocket. Spawning while solar warp is still running
can damage the craft and invalidate the launch. The scenario verifies both the intact craft and propellant consumption.

```sh
harness/ksa-agent --config mods/ooo-launch-complex/ksa-agent.integration.json --instance trench-smoke setup
harness/ksa-agent --config mods/ooo-launch-complex/ksa-agent.integration.json --instance trench-smoke launch --build --profile low
harness/ksa-agent --instance trench-smoke shots mods/ooo-launch-complex/tests/game/shots/complex-trench-smoke-prepare.json
harness/ksa-agent --mod ooo-launch-complex --instance trench-smoke run complex-trench-smoke
harness/ksa-agent --instance trench-smoke stop
```

The preparation shot list sets the local solar hour to 12.5, waits for the warp to finish and records the framebuffer,
VSync and native plume-trail setting. The scenario uses a fixed site camera, two 200-frame uncapped windows with 170-frame
GPU and main-thread profiler samples, and 1920 × 1080 native captures from a 960 × 540 framebuffer using `scale: 2`
and 25 warm frames. The warmup lets the game's shadows settle after the enlarged render targets are created.
The exact same paused scene is measured with the smoke setting both on and off. `complex.gpu` also reports the native
volumetric trail, trail pre-processing, trail raymarching, screenspace particle and particle-update passes.

In the exploratory comparison on the pinned game build, the particle outlet cloud used nine live exit puffs at five seconds.
It cost approximately 0.18 ms on the GPU (median) and 0.21 ms at P95 at 960 × 540. The native merged trail alternative
made a continuous cloud using 49 live segments, with 22 merges and 38 segments selected for the view. Its paired tail
GPU frames were 3.554 and 3.557 ms median on, 3.155 and 3.162 ms off. P95 was 3.974–3.985 ms on and 3.581–3.598 ms off.
The pictures show a substantial continuous cloud spreading from the trench mouth. The native stock rocket plume remains
visible. The valid baseline and both matched comparator launches kept all five parts intact. The two comparator runs
each passed 80 steps.

The first larger native-only channel and outlet implementation passed all 248 steps (88 assertions) in 75.75 s in the isolated
instance. At local solar hour 12.495, the five-part SRB consumed 3,104 kg of APCP and climbed to 31.1 m radar altitude
at the active observation. The early observation had two channel segments, no outlet segments and a 23.4 m front.
The active observation had 13 channel and 23 outlet segments, with 28 selected and appended to the native renderer.
After the source cut off, 49 outlet segments remained, 39 were appended and the native maintenance recorded 78 merges.
The cloud was still present with 37 outlet segments around ten seconds after ignition. The natural expiry check observed
zero segments around 35 seconds. The tail retained all 49 segments while opening an auxiliary LC-1 viewport and temporarily
moving the primary camera away. This checks retention across camera changes. The auxiliary screenshot does not establish
that the outlet cloud was visible in that small viewport.

The settings popup placed its gold enabled button at (567.4, 422.2) in the 960 × 540 window. Actual pointer clicks disabled
the effect during a second burn and enabled it again. The private segment and appended counts both went to zero immediately.
During another second of simulation with the setting off, the second rocket remained intact and its propellant fell to
179,357 kg, with no new private paths or loops, CPU samples, allocations or maintenance work. A real firing at stock
CCSFS LC-39A had five intact parts and 180,182 kg of propellant remaining, with zero source strength or segments at LC-1.

In the exact same paused second-launch scene at 960 × 540, the following were the two uncapped sampling windows:

| Time (ms) | Smoke on median / P95 | Smoke off median / P95 |
|---|---|---|
| Whole GPU A | 3.632 / 4.072 | 3.527 / 3.971 |
| Whole GPU B | 3.642 / 4.034 | 3.531 / 3.962 |
| Main CPU A | 3.651 / 4.111 | 3.541 / 4.071 |
| Main CPU B | 3.666 / 4.105 | 3.559 / 3.929 |

The synthetic smoke added about 0.11 ms to the median GPU frame in this held view. The stock rocket's native trail
remained enabled throughout. The separate source sampler's steady active CPU median/P95 was 0.0005/0.0071 ms, and the
private native trail work measured 0.0072/0.0298 ms active and 0.0092/0.0446 ms for the tail. The early cold-start trail
sample reached 1.8616 ms P95 and the first active sample was 0.1951 ms P95. Dynamic native segment creation and maintenance
allocated 1.71 MB cumulatively over both pad launches and 366 maintenance calls. Paused active, tail and toggle samples
added zero private trail allocation across 820, 818 and 818 calls. The first paused source sample gained 6,416 bytes and
the later paused source windows gained zero. Both source and trail allocation counters were stable while disabled.
These frame timings are for the actual 960 × 540 framebuffer, since the Windows desktop clamped larger windows.
The 1920 × 1080 pictures use the native scaled capture path and represent visual validation at that size.

The ignored run artifacts are under `.harness/out/complex-trench-smoke-20261221-051834/`, including `report.json` and
`76-active-east.png`, `78-active-wide.png`, `99-tail-wide.png`, `124-ten-second-cloud-wide.png`, `170-setting-on.png` and
`177-setting-off.png`. The game quit normally with exit code zero. No second game instance was run concurrently.

The follow-up extended the captured exhaust to a larger slant distance, retained native residual smoke in the trench and
stretched the outlet cloud farther east. It passed all 326 scenario steps (131 assertions) in 106.73 s. At approximately
five seconds, the actual five-part SRB still supplied the site with a source strength of 1.75, climbing to 120.3 m radar
altitude. There were 8 fast and 28 residual channel segments and 79 outlet segments, with 98 appended to the near view.
The seeded outlet reached 72 m beyond the mouth. At ten seconds the rocket was at 459.5 m and the site source was zero,
with 17 residual channel and 118 outlet segments. At fifteen seconds 118 outlet segments remained. The 50-second
expiry check measured no segments, outlet extent or tail. The four wide camera samples appended 30, 80, 90 and 84 native
segments at approximately two, five, ten and fifteen seconds. The 5-second cloud visibly connects to the filled trench
from the exact wider camera that previously showed only an isolated puff.

The full-cloud performance measurements at 960 × 540 were:

| Time (ms) | Smoke on median / P95 | Smoke off median / P95 |
|---|---|---|
| Held whole GPU A | 4.187 / 4.680 | 3.299 / 3.750 |
| Held whole GPU B | 4.188 / 4.770 | 3.289 / 3.707 |
| Held main CPU A | 4.223 / 4.757 | 3.356 / 3.717 |
| Held main CPU B | 4.185 / 4.878 | 3.336 / 3.766 |
| Dynamic whole GPU | 4.185 / 4.610 | 3.298 / 3.706 |
| Dynamic main CPU | 4.220 / 4.673 | 3.396 / 3.717 |

The held on/off numbers compare the exact same paused launch frame. The dynamic windows measure adjacent intervals of
120 uncapped frames during the second solid burn around five seconds. The native private trail work added 3.129 ms over
127 simulation frames during the active dynamic interval (0.025 ms/frame), with a 0.0149 ms median and 0.1078 ms P95.
The native trail maintenance and segment creation allocated 44,536 bytes during those 0.568 simulation seconds, and
3.40 MB cumulatively over both pad launches and 565 maintenance calls. Same-camera paused measurements added zero managed
allocations. While disabled, the smoke counters, CPU samples, allocations, extent and maintenance counts remained fixed.
The 5-second wide camera's whole GPU median/P95 was 3.338/3.776 ms. The held near-view GPU delta of about 0.89 ms was higher
than the earlier smaller cloud's delta. Both the actual settings clicks and the off-site firing checks passed again.

The ignored run artifacts are under `.harness/out/complex-trench-smoke-20261221-053059/`, including `report.json`, the exact
comparison `113-five-second-wide.png`, `121-five-second-reference-wide.png`, `124-five-second-mouth-close.png`,
`159-ten-second-reference-wide.png` and `170-fifteen-second-reference-wide.png`. The game quit with exit code zero.

A candidate with reduced overlap and more aggressive native merge and LOD limits also passed 326/326 steps.
The five-second store had 71 segments rather than 115, with 61 appended in the near camera. The filled trench and broad
outlet cloud were still visible. The private dynamic CPU work fell from 3.129 to 2.052 ms over 127 simulation frames,
and native dynamic allocation fell from 44,536 to 40,120 bytes over eleven maintenance calls. Total allocation fell from
3.40 to 2.65 MB over the run. However, the held whole GPU median delta was 1.13–1.23 ms, compared with the earlier 0.89 ms,
and the dynamic adjacent-window delta was 0.99 ms compared with 0.89 ms. The native trail GPU pass was modestly shorter,
but the optimization did not reduce total measured GPU frame time. The ignored run is recorded at
`.harness/out/complex-trench-smoke-20261221-053637/report.json`, with a matched visual comparison at
`.harness/persistent-optimized-five-second-comparison.png`. The game quit normally.

The stock-like connected trail implementation passed all 421 steps (179 assertions, no skipped checks) in 135.59 s.
The actual Size E solid rocket selected `DefaultPlumeTrail`. Both the source profile and the live private native
segments held the stock template's 420 s lifetime, 400 m expansion radius and density multiplier of 1. At five seconds
the intact five-part craft was at 119.3 m radar altitude, with 175,703 kg propellant remaining. One linked private path
had completed its first circle, with 249.5 m traveled past the outlet and a 95.86 m maximum downstream centerline reach.
It used 28 native segments, 21 of which the near camera appended, and 12 adjacent segment merges had already occurred.
The wide screenshots show the entire exposed trench leading into one continuous elongated cloud.

The earlier short-lived channel and outlet layers were removed. The stock and private native stores retained their trails
after the real rocket was destroyed at about 15 seconds, with source strength already zero. Forward advances at 8× simulation
speed exercised the game's native segment ageing rather than assigning an independent expiry. The stock count came from
the game's own `_plumeTrailSegmentsManager._store.SegmentCount` via the read-only harness reflection command.

| Approximate simulation seconds after ignition | Private segments | Stock segments |
|---|---:|---:|
| 15, after craft removal | 20 | 57 |
| 30 | 12 | 17 |
| 60 | 8 | 14 |
| 120 | 5 | 14 |
| 180 | 5 | 13 |
| 210 | 4 | 9 |
| 240 | 0 | 0 |
| 450 | 0 | 0 |

The stock 420 s nominal lifetime remained on the live private vertices through the 210-second observation. Both trails
then naturally expired in the same measured 210–240 s interval because KSA's native wind advection advances fade age.
The private chain did not use a separate short lifetime. At 30, 60 and 120 seconds, distant native captures visibly show
both the rocket's lingering stock trail and the site's horizontal cloud. The auxiliary viewport and distant camera tests
verified that the private segments stayed resident across view changes. Volumetric trail visibility in the small auxiliary
pad viewport itself remains unproven.

At 960 × 540, the stock-like single chain had the following performance at the representative five-second burn:

| Time (ms) | Smoke on median / P95 | Smoke off median / P95 |
|---|---|---|
| Held whole GPU A | 3.359 / 3.797 | 3.297 / 3.709 |
| Held whole GPU B | 3.374 / 3.783 | 3.299 / 3.706 |
| Held main CPU A | 3.380 / 3.857 | 3.302 / 3.785 |
| Held main CPU B | 3.373 / 3.807 | 3.322 / 3.728 |
| Dynamic whole GPU | 3.457 / 3.993 | 3.261 / 3.696 |
| Dynamic main CPU | 3.509 / 4.014 | 3.322 / 3.904 |

The paused exact-frame GPU cost was 0.062–0.075 ms median and 0.077–0.088 ms P95. The adjacent live burn windows of
120 frames measured a 0.196 ms median and 0.297 ms P95 GPU difference. The five-second wide camera's whole GPU
median/P95 was 3.495/3.900 ms. During the active dynamic interval the private trail measured 0.009/0.0392 ms median/P95,
1.121 ms cumulative CPU work over 127 simulation frames, and 30,552 bytes of native allocations over nine maintenance
calls. The entire accelerated lifetime test allocated 6.48 MB over 1,877 native maintenance calls, including both pad
launches. Same-camera paused measurements added zero source or private trail allocations. The settings button remained
reachable at 960 × 540. Actual pointer clicks disabled and re-enabled the effect during a second intact solid launch.
Disabling cleared all private geometry but left the stock native segment count exactly seven before and after the click.
No private CPU, allocation, path, loop or maintenance counters changed while disabled and the stock-site solid firing
produced 13 native stock segments with zero synthetic site segments.

The ignored final report and screenshots are under `.harness/out/complex-trench-smoke-20261221-054749/`, including
`report.json`, `129-five-second-wide.png`, `137-five-second-reference-wide.png`, `222-thirty-second-stock-smoke.png`,
`236-sixty-second-stock-smoke.png`, `250-one-hundred-twenty-second-stock-smoke.png` and `256-three-minute-stock-smoke.png`.
The game exited normally with code zero.

The focused `complex-trench-smoke-editor` scenario subsequently passed all 98 steps (44 assertions) on the editor-retention
patch. Opening the same-world real vehicle editor during a paused active burn kept all 27 private native segments and the
stock store's eight segments. Site source strength went to zero, no new private path or loop was created and the editor
submitted no synthetic segments. Returning to flight retained all 27 segments and appended 20 again. Turning the effect off
cleared it immediately. A second real solid launch created 26 private segments before loading a saved clean world. After
the world load, source strength and private stored/appended counts were all zero, the preference remained enabled and no
fault was reported. Run `complex-trench-smoke-prepare` first, then `complex-trench-smoke-editor`. The ignored report is
`.harness/out/complex-trench-smoke-editor-20261221-055431/report.json`.

The requested flight progression was captured in the same editor-retention build after restoring the clean world. The
actual Size E SRB was staged with the simulation paused, then advanced to each absolute target from zero through 20 seconds.
All 21 native PNGs are 1920 × 1080, the largest timing error was 0.0159 s, and the simulated clock remained paused while
each image was rendered. The fixed south-east camera at `(450, -390, 220)` m looked at `(130, 0, 160)` m with a 65° FOV.
It kept the spaceport and developing ground cloud visible throughout the sequence. The rocket itself climbed above the
fixed view at the 11-second image. At the final capture (20.0003 s) the five-part rocket was intact at 1,989.9 m radar altitude
and climbing at 218.03 m/s, with 150,299.2 kg of propellant remaining, 18 private segments and 140 native stock segments.
The ignored folder `.harness/out/trench-stock-flight-20261221-005539/` contains `00s.png` through `20s.png`, a contact
sheet and the measured `flight-sequence.json` manifest. Its sibling ZIP contains all 21 original pictures and both index
files. The game exited normally with code zero.

The original Parkes courtyard view submitted two of its three night fixtures. The corrected `complex-dish-night` scenario
passed 68/68 steps with the controlled cart's charge confirmed at zero. It checks all three in the main camera and independent Parkes and Mission Control viewports, including an additional viewport
leased to another owner. Each main and site view submitted zero with the manual switch off and three when enabled at night.
The aviation beacon moved from (-85, -192, 58.65) to (-60.96, -192, 49.90) m with the dish at altitude 50° and azimuth 90°.
The day transition submitted zero lights while the manual switch remained enabled. The per-view lighting cap remains 160.
The existing `complex-dish` menu, lighting, slew, stow and tracking regression passed 149/149, after closing the right-click menu
before the harness clock change. The final combined build also passed `complex-cart-ramp` (156/156), `complex-carts` (103/103),
and the three native `complex-engine-scorch` pictures show the corrected exhaust directions.

The plaza cart bay support check found 384 duplicate-solid samples beneath parked carts. Removing the completely hidden asphalt
slab passed all 1,488 support samples, eight kitten walks and 1,215,558 craft clearance points. The geometry has 12 fewer triangles
and one fewer collider. `complex-cart-uncrewed-reverse` passed 410/410 steps before and after the correction, with native destruction
enabled and zero crew mass. All three liveries reversed using S with KSA's debug authority override, including three Polaris departures
and returns with both neighbours parked. All 13 parts survived each drive without solver faults, fallbacks or recovery. The original
reported breakup did not recur in the baseline test.

The engine-test scorch UV check identified all seven fans as misaligned on the original asset. After correcting the fan atlas
direction and spillway height, all seven origins and axes passed, together with the normal mesh, collision, walk and craft clearance
checks. The exported engine-test geometry remains at 30,944 triangles, and the collision GLB is byte-identical.

The pad ramp art regression found 314 sample points with missing or overlapping support colliders and 24 points with multiple
coplanar or missing visible driving surfaces in the original assets. Rebuilding the ramp and upper landing as one solid with
matching deck and bank openings passed all 1,480 collision samples and 740 visible surface samples, the eight kitten walks and
1,215,558 craft clearance points. The pad mesh has 44 fewer triangles. Native `complex-cart-ramp` passed all 156 steps: three
full-speed ascents (centre and both sides) each gained 8.02 m, the slow crest ascent gained 1.743 m and the reverse descent rose
only 0.006 m above its starting position. Every drive kept all 13 parts intact with zero fully airborne time, solver failures,
fallbacks, throws, native recoveries and rejected native handoffs. Peak tilt was 9.99°. The native pictures show the flush seam.
The reported intermittent high launch did not recur in the four original straight ascents, so the exact trigger remains unproven.
The existing full `complex-carts` regression also passed 103/103 steps, including the ramp at unrestricted throttle, the full-speed
loop-road turn, save/load, 1000x parked carts, returning the fleet and charging.

The Daishi locomotive tribute passed the Release build, eight architecture and 55 complex-core checks, stage validation,
the Railway art check and all ten `complex-daishi` pictures in a fresh high-profile installation. The rolling image
recorded a platform distance of 143.24 m, heading 4.0246° and the `Rolling` state. At LC-1 the mark remained on the
same hood door, with both control doors unmarked. The night shots showed the naturally dark, unlit pencil mark.
The owner approved the native game views. The art audit found only one door face changed to five coplanar quads,
unchanged collision GLB and material XML, and no changed pixels outside the two atlas rectangles. `complex-rollout-warp`
passed all 91 required steps, with zero physical offsets at both destinations, displayed offsets below 3 × 10⁻¹⁴ m,
zero heading error, and 162 outbound and 52 return secondary-viewport samples.
The regular `complex-rollout` passed all 113 steps in the same instance. A kitten walked on the moving deck at 8 m,
the loaded platform arrived at LC-1 with zero craft offsets, the moving rail obstruction stopped it at 306.1282 m,
and the engine ignition test braked the train and released the craft. It returned to the VAB empty after the craft was lost.

On 2026-12-18 the split Release build succeeded with zero warnings and errors. The 53 complex-core checks and eight
architecture checks passed, including the consumer's imported assembly ownership checks. The stage and release
archive validated independently of OutOfOptions' package.
After the platform render-pose correction the complex-core suite passed 54 checks, including the new game-free
deck-relative transform test.

The away-platform launch update passed 55 complex-core checks, eight architecture checks, the Release build and stage validation.
The live `complex-launch-on-away-platform` passed all 199 required steps (one optional closed-editor preflight).
The editor and native saved-launch menu placed the Rocket at the actual deck distance, including stationary 102.14 m and
stopped outbound/inbound 153.19 m and 116.07 m. At observation the centre was within 0.4 mm of the deck centreline,
the lowest point within 0.1 mm of the deck, and the heading error within 0.0001°. Reloading preserved the deck distance,
with 0.2 mm centre offsets and 0.0002° heading error. A deck rider's feet stayed at 8 m.
Cancellation and changed occupancy kept the prior craft intact, an oversize colliding fuel-tank offset was refused while
the editor stayed open, and ignition reached 150 m altitude from the stopped crawler. A Dune Runner launched onto the
deck at LC-1 using the VAB selection had four wheel contacts, zero faults and zero fallbacks after settling. The native
teleport of another Rocket to the VAB reached site x = −340.005 m and left the occupied crawler at its 341.2035 m pad distance.
The inherited `complex-build-workflow` exact marker counts were corrected to the current three-cart plaza fleet and four
rover markers after launch. The full 230-step workflow and all 62 steps of `complex-proving-launch` passed on the same build.
`complex-launch` passed 116 required steps and `complex-launch-outside-vab` 61/61. The 69 required platform-edit steps
kept the added engine 2 cm clear of the deck. The 91 required `complex-rollout-warp` steps kept physical offsets at zero,
with maximum displayed offsets of 2.87 × 10⁻¹⁴ m outbound and 1.71 × 10⁻¹⁴ m returning, zero heading error, and 60 and 19
secondary viewport samples respectively.
The 113 regular rollout steps passed with the held craft and rider, both rail obstruction methods, ignition braking and an empty return.
On 19 December, the revised launch checks verified 150 m radar altitude from rolling and stopped crawler positions. The moving crawler continued from about 77 m to 118 m after ignition. The 84-step launch scenario also started a roll with an engine already lit. The 102-step rollout and the 19-step held-craft loss sequence passed with zero platform failures.
All 68 required `complex-save` steps passed, saving while rolling at 66.34 m, continuing from that distance after reloading with the
Rocket held and the dish still aimed, and reaching LC-1.

The unpaused saved-menu regression `complex-launch-menu-live` passed all 47 required steps on the corrected Release build.
At 1x, the queued marker's epoch preceded actual creation by 0.03333245 s. The recalculated orbit's epoch matched the applied
simulation time exactly. The deck stayed at 102.2101 m, with zero recorded horizontal offset and heading error and a
0.1 mm bottom offset. The 45 required geometry checks also passed on the previous DLL before the epoch assertions were added.

On the pinned game build (Windows, StarMap 0.5.4), the integrated `ooo-launch-complex,ooo-rovers-core` `perf` instance passed
`shared-provider-catalogue` (38 required steps), `ready-made-launch-names` (43 required steps), `complex-carts`
(103/103) and `complex-cart-obstacles` (103/103). The two catalogue tests verified all ten ready-made designs and
reported only the optional editor-exit cleanup when no editor was open. The carts crossed the rail beds and stairs.
For `pg-complex-carts`, check the rover provider's `OutOfOptionsRoverState` entries on vehicle roots in
`universe.xml` and the independent `launchComplex` section in `ooo-launch-complex.json`.

In the same combined installation, `complex-editor` passed 133 required steps, `complex-rollout` 113/113,
`complex-save` 67 required steps, `rover-wheel-controls` 91/91 and `rover-telemetry` 126/126. The optional
cleanup steps that found an already-closed editor or stale vehicle ID did not affect those results.

A fresh `ooo-rovers-core,ooo-launch-complex` instance also passed `shared-provider-catalogue` (38 required steps). It loaded
all ten design names in the reversed manifest order. With an explicit cart reset, `quick-vessel-switch` passed 230/230.
The shared camera layout passed 107/107. With cart and rover cleanup before launch, the proving grounds fleet passed
105 required steps with one optional editor-exit cleanup, driving all three rovers together with eleven carts present.

The render-focused `complex-rollout-warp` then passed all 91 required steps on the fixed build, and repeated
on the final build alongside a 113/113 regular `complex-rollout` regression. The test followed
a kitten, switched to a fixed camera and enabled a secondary site viewport. It crossed the curved rail and reached both
destinations at 100x and 1000x. Before the correction the rendered deck separation peaked at 0.243 m while moving
and 1.662 m on the final moving frame. In the final run the maximum displayed offsets were 4.85 × 10⁻¹⁴ m
outbound and 2.44 × 10⁻¹⁴ m returning (floating-point roundoff), heading error was 0°, 58 outbound and 19 return
samples came from secondary views, and the physical offsets were all zero at both arrivals.

The three-cart plaza update passed the 54 complex-core and eight architecture checks, stage validation and the grounds
art check (23,828 triangles, all eight walks and craft clearance). In a fresh combined installation, the plaza capture
showed the three liveries in order, each landed with 0.081 m bay offset and 0.035° tilt. `complex-carts` passed 103/103
including save/load and 1000x, `complex-cart-obstacles` 87/87, `complex-site-feedback` 97/97, `quick-vessel-switch`
232/232, `complex-switch` 30/30, `complex-dish` 144/144 and the fresh `complex-hud` 351/351. `proving-fleet` and `shared-provider-catalogue`
passed all 105 and 38 required steps, respectively, with only the optional already-closed editor cleanup. A separate
29-step check loaded a copy of the previous eleven-cart save and verified that all eleven vessels remained after Return,
including every saved cart from the six other parking areas.

The optional Quick Vessel Switch column passed the Release build, all 54 core and eight architecture checks and stage validation.
On build 2026.12.7.6067, `complex-hud-quick-switch` passed 173/173 on the final combined stage and `quick-vessel-switch` passed 275/275. At standard scale the HUD narrowed from 670 to 360 px while the map stayed at 342×250 px and the action buttons at 121×29 px. At enlarged scale the HUD narrowed from 759 to 449 px with the same map and action sizes across the toggle. The map corner stayed at (184, 237) in both modes and scales. Hiding the column with its filter open released its input and both brackets continued cycling. The separate Mods window shared the list throughout. The general HUD regression passed 367/367 after the anchor fix, with a reachable launcher after restoring the wide panel. The placement scenario passed 110/110 and the full game restart passed 60/60 on the combined stage, including saved hidden visibility and layout reset.

The historical results below are from the original combined package, before the separation.

## Proving grounds stress drives

The expanded Jazzy course has 370 boulders across ten hillside strips and the existing garden. The 140 new ones have
deeply embedded rock caps, low broad slabs, a few steep roll-over wedges and eight harder avoidance obstacles, with at
least 2.12 m between visible enclosing footprints. After regenerating the
proving module, run `tests/game/proving-layout-check.py` with Blender's bundled Python. It checks the approved placement
counts, each exported transform, clearance from the tracks and flood masts, crowding, the five shared mesh budgets,
and the exact 14 intended colliders per stunt lane. `proving-points.py` regenerates source height sample coordinates.
The layout check also requires all four 9 m side passages to be free of other scenery and their four-metre driving
envelopes to have gradients below 0.07. After launching the `perf` instance, run `python mods/ooo-launch-complex/tests/game/proving-bypass.py`
to drive through each side passage, turn outside the perimeter, line up and enter the concrete run-up under native rover
controls. The script writes a report, command trace and pictures outside the opening and on the driveway.
With `--obstacles` the same script approaches a large boulder and an upright outcrop, confirms that native obstacle
sensing finds the solid hulls ahead, and steers around each while keeping the running wheels clear.
Its `--game` mode predicts the exact R16 sample with KSA's float32 site-position rounding. The original ideal-height
samples retain their 0.05 m limit, and all new strip and ramp samples compare to the game's predicted height within
0.001 m. On steep slopes the finite position cells can shift the height relative to the ideal terrain function.

In a Release instance with `ooo-rovers-core,ooo-launch-complex`, run `complex-proving` for all terrain and short collision rays,
`complex-proving-bands` for native rover traverses completely over a selected rock and clear drives at every strip,
`complex-proving-driveovers` for Hauler and Scout traverses over embedded profiles,
`complex-proving-density-driveovers` for four new additions representing the denser mix,
`complex-proving-gaps` for Hauler and Scout drives and steering through representative gaps, and
`complex-proving-stunts` for Dune Runner and Hauler on both actual east–west stunt approaches. Each design launches
through the Jazzy editor site. The test places it on the level run-up at 13 m/s, drives through the ramp, checks solid
contact, flight duration, travel, touch-down, braking, intact parts, solver counters and a second drive after landing.
The mixed-rock revision drove Dune Runner completely across a selected cap on all ten strips, covering 5.22–8.68 m
per traversal with 39–137 solid wheel-contact steps, zero fallbacks or native recoveries and intact parts.
The initial uphill summit route stalled before reaching its slab, so the tested summit crossing follows a gentler,
near-level shoulder. Hauler and Scout completed six additional full traversals and six clear gap drives. All contact
drives started and finished with the wheels off the rock, with a positive solid contact count during the traverse.
Both difficult obstacle detours sensed the intended convex compound child in the rover's native gather, matched it to
the site ray, stopped safely, steered clear and passed without wheel contacts or faults. The route around the broad
boulder covered 15.98 m, and the one around the tall outcrop covered 13.99 m. Final art review captured 31 daylight
views, four actual twilight views at solar elevation −1.14 to −1.15 degrees, and six stunt frames with both mirrored
take-offs, mid-flight poses and actual wheel contact on touchdown. The original 230 garden placements and distance
bands match the earlier export exactly.
The 140-rock revision preserves those 108 approved strip placements and adds 32 planted profiles. The same ten
Dune Runner crossings and clear approaches passed again, with 5.209–8.681 m travel and 40–136 solid wheel-contact
steps per crossing. The six unchanged Hauler and Scout crossings also passed with 3.782–7.940 m travel and 56–135
wheel-contact steps. All completed with wheels off the target rocks, intact parts and zero solver faults or fallbacks.
The six Hauler and Scout gap traversals passed with 4.634–5.875 m travel, including the south-rise steering leg,
zero wheel-on-rock steps and no loss of parts.
Four additional crossings in `complex-proving-density-driveovers` tested the new 3.05 m slab, 2.85 m broad
embedded shoulder, 1.96 m rounded rock and 0.84 m small stone. Dune Runner and Scout completed 4.046–7.693 m
per crossing with 62–123 solid wheel-contact steps, intact parts and zero solver fallbacks or recoveries.
The four Dune Runner and Hauler stunt runs passed again (51.559–52.198 m drive, 12.671–12.973 m/s peak speed)
with ramp contact, airborne travel, touchdown, brake and post-landing drive. Scout also passed both eased concrete
entry approaches.
The cart gate drive and the three-rover fleet also passed in the same Release session. The repeated difficult
obstacle drives covered 16.082 m and 14.001 m respectively, again sensing the matching compound hull, successfully
stopping and passing around it with zero solid wheel contacts, no fallbacks and all parts intact.
The occupied-spawn Hauler regression's calculated `spawnBottom` bound misses its existing −0.250 m limit in both
the same-runtime original-art baseline (−0.259 m) and the final-art run (−0.258 m). Both craft landed upright at
the same site coordinates. The original test assertion is retained. In a separate follow-through diagnostic, all
17 remaining checks passed for the same landed craft in each version, including six wheels touching, 21 parts,
8.935 m and 8.924 m driven, respectively, and no fallbacks. The nearest new rock centre is 52.709 m from the spawn.
Re-run `complex-proving-launch`, `complex-proving-hauler`, `complex-jazzy-gate`, `proving-fleet` and
`complex-cart-obstacles` for the original course, launch and site workflows. Capture `shots complex-proving-redesign --sheet`
for all ten strips, both ramps and dusk lighting, then `shots complex-proving-stunt-action --sheet` for the actual jumps.

For a before/after render comparison use `shots complex-proving-perf --sheet` in both versions with the same `perf`
profile and runtime. Retain both uncapped frame windows, GPU samples, draw counts and model attribution for the gate,
overview, garden and both ramp cameras. For rover timings compare solo, pair, trio, contact and parked runs with the
three plaza carts and the same cameras, physics configuration and frame caps.

### Matched mixed-rock performance

On 18 December, the original proving module and the initial 108-rock mixed-field revision ran in the same dedicated Release
instance at 1920 × 1080 with the `perf` profile, tire marks disabled and identical frozen runtime assemblies. Only
the proving render/collision files, textures, static XML and proving scene entries were substituted for the baseline.
The original module has 38,290 unique triangles and 381 collision shapes. The initial mixed-field revision has 38,014 unique triangles
and 511 shapes, with 159,700 versus 111,824 rock triangles across instances before culling. Two uncapped 220-frame
windows were averaged at each of the same five camera positions.

| Camera | Wall median / p95 ms, original → final | GPU median / p95 ms, original → final | Proving visible instances | Proving visible triangles | Proving draw batches |
|---|---:|---:|---:|---:|---:|
| Gate | 3.474 / 4.216 → 3.436 / 4.162 | 3.454 / 4.146 → 3.426 / 4.090 | 328 → 422 | 133,076 → 173,610 | 42 → 44 |
| Overview | 3.570 / 4.277 → 3.567 / 4.244 | 3.570 / 4.199 → 3.558 / 4.226 | 107 → 213 | 62,182 → 107,130 | 42 → 46 |
| Garden | 3.764 / 4.525 → 3.757 / 4.470 | 3.788 / 4.505 → 3.747 / 4.397 | 315 → 415 | 130,430 → 173,524 | 23 → 25 |
| West stunt lane | 3.929 / 4.671 → 3.873 / 4.676 | 3.908 / 4.579 → 3.881 / 4.564 | 263 → 330 | 111,132 → 138,466 | 44 → 48 |
| East stunt lane | 3.928 / 4.596 → 3.860 / 4.582 | 3.923 / 4.541 → 3.844 / 4.546 | 292 → 371 | 134,020 → 167,398 | 45 → 49 |

The largest increase in the static opaque median was 0.022 ms at the west ramp. The five native stress cases
kept the same garden camera and all three plaza carts. The solver and step values below take the highest value
among active drivers in each run; obstacle gather mean/peak are measured in microseconds per sensed step.

| Native stress case | Frame median / p95 ms, original → final | Solver mean µs | Driver step p95 µs | Obstacle gather mean / peak µs |
|---|---:|---:|---:|---:|
| Solo | 3.89 / 4.64 → 3.93 / 4.70 | 116.97 → 128.98 | 164.8 → 172.0 | 1.46 / 22.7 → 1.77 / 11.7 |
| Pair | 3.97 / 4.70 → 4.02 / 4.73 | 125.64 → 125.69 | 167.8 → 165.1 | 4.34 / 102.8 → 4.70 / 26.4 |
| Trio | 4.06 / 4.76 → 4.12 / 4.85 | 114.88 → 119.33 | 160.4 → 161.9 | 4.28 / 28.0 → 4.42 / 16.4 |
| Contact | 3.99 / 4.66 → 4.02 / 4.71 | 85.28 → 82.11 | 142.0 → 142.1 | 4.50 / 29.7 → 4.50 / 41.5 |
| Parked target | 3.99 / 4.69 → 4.01 / 4.74 | 92.90 → 86.10 | 155.3 → 152.5 | 4.41 / 24.6 → 4.89 / 31.4 |

All ten baseline and final stress runs passed with intact parts, no solver fallbacks or native recoveries, and
zero rejected manifolds or contacts. The solo solver mean increased by 12 µs, and the largest measured frame
p95 change was 0.09 ms for the trio. The full native contacts and clear traversals above passed independently.

### Denser 140-rock field performance

The same five camera windows and trio stress case were repeated after adding 32 rocks to the approved 108-rock strip
layout. Both Release sessions used the same eight runtime assembly hashes, 1920 × 1080 `perf` profile, tire marks
disabled, the same noon cameras and the three plaza carts. Only the proving collision GLB, static XML and merged
scene placements changed. The render meshes and texture files matched byte for byte. The 140-rock module still has
38,014 unique render triangles, with 543 collision shapes and 173,954 rock triangles across all instances before culling.

| Camera | Wall median / p95 ms, 108 → 140 | GPU median / p95 ms, 108 → 140 | Visible instances | Visible triangles | Draw batches in both |
|---|---:|---:|---:|---:|---:|
| Gate | 3.399 / 4.229 → 3.412 / 4.194 | 3.412 / 4.117 → 3.439 / 4.100 | 422 → 449 | 173,610 → 185,546 | 44 |
| Overview | 3.524 / 4.312 → 3.593 / 4.353 | 3.524 / 4.209 → 3.628 / 4.251 | 213 → 245 | 107,130 → 121,384 | 46 |
| Garden | 3.753 / 4.545 → 3.757 / 4.438 | 3.760 / 4.390 → 3.769 / 4.365 | 415 → 444 | 173,524 → 186,398 | 25 |
| West stunt lane | 3.827 / 4.660 → 3.869 / 4.582 | 3.862 / 4.528 → 3.880 / 4.537 | 330 → 350 | 138,466 → 147,388 | 48 |
| East stunt lane | 3.857 / 4.665 → 3.870 / 4.561 | 3.858 / 4.473 → 3.873 / 4.574 | 371 → 392 | 167,398 → 176,766 | 49 |

Across the five views, the largest measured increase was 0.069 ms for the wall median, 0.041 ms for wall p95
and 0.0025 ms for the static opaque GPU median. Draw batches remained identical at every camera.
The trio stress frame median / p95 changed from 4.17 / 4.91 ms to 4.19 / 4.92 ms, with the largest active-driver
solver mean changing from 122.54 to 123.65 µs and step p95 from 166.8 to 171.7 µs. The largest obstacle gather
mean changed from 4.520 to 4.572 µs and the observed maximum from 92.0 to 113.1 µs. All drivers covered 38–42 m
with identical part counts, zero fallbacks or native recoveries and zero rejected manifolds or contacts in both runs.

Build Release and the harness as above. From the repository root, set up the dedicated instance once. Each Python
invocation deploys the current stage, starts KSA with the `perf` profile and stops it after one scenario.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-rover-stress setup
python mods/ooo-launch-complex/tests/game/proving-stress.py solo --cycles 8
python mods/ooo-launch-complex/tests/game/proving-stress.py pair --cycles 4 --native-trace --contact-trace
python mods/ooo-launch-complex/tests/game/proving-stress.py trio
python mods/ooo-launch-complex/tests/game/proving-stress.py convoy --cycles 30 --native-trace --contact-trace
python mods/ooo-launch-complex/tests/game/proving-stress.py contact --cycles 30 --native-trace --contact-trace
python mods/ooo-launch-complex/tests/game/proving-stress.py parked --cycles 2 --push 0.32 --native-trace --contact-trace
```

Each rover launches from the editor at **Jazzy Rover Proving Grounds**. The script checks its spawn
and moves it to its test lane before launching the next. It keeps the three plaza carts and leaves part damage enabled.
The drivers start together. Repeating a cycle keeps each rover where the previous cycle ended, so heading and
position can drift. The script measures travel and time moving together to catch a stalled drive.
For the three approach cases, `--push` sets Hauler's forward throttle. It defaults to 0.09.

| Case | Drive |
|---|---|
| `solo`, `restart`, `plank` | Hauler on the north straight's bumps, short starts and reversals on the same slope, or Plank on the straight |
| `pair`, `trio` | Moon Buggy crosses the inner spur's buried slab while Hauler drives the bumps. The third driver takes Dune Runner up the west climb. |
| `alternates`, `scout-slab` | Tank Crawler on the slab, Scout on the bumps and Surveyor on the hill. The second diagnostic puts Scout on the slab where its small wheels can stop against the rock. |
| `convoy` | All three drive forward and reverse side by side near the launch apron. |
| `contact` | Moon Buggy and Hauler approach an idle Dune Runner from opposite sides, brake and reverse. Thirty cycles command 255 game seconds. |
| `parked`, `pinched` | Wait for Dune Runner to go on rails. Hauler approaches while Moon Buggy either passes 5 m to one side or pushes from the opposite side. Check that the target wakes, resumes solving and moves at least 10 cm horizontally. |
| `impact` | Three faster, parallel passes through the boulder field and track markers. This destructive diagnostic reports part loss as a failure. |

The output under `.harness/out/proving-*/` includes the exact scenario, report, game and stdout logs, process status
and `summary.json`. The runner reports scenario success separately from a clean run with no guard rejections.
Use `--check` to validate a generated scenario offline, `--no-deploy` to repeat on a staged instance, or
`--no-collide` to isolate the complex's static colliders. The latter disables the slab check for this control.

For timing, leave both trace flags off and run one game at a time. The drive uncaps the bridge and records
wall-clock frame intervals. `allStepMicrosMean` uses every rover sensing and solve attempt during the drive.
`allSolveMicrosMean` excludes sensing. `sampledStepMicrosP95` and `sampledSubstepsMean` use the latest distinct
published step each frame. The global hook mean covers all bubbles, including parked and unrelated vehicles.
For a failure, inspect the first log error, `saved.native.tail` and `saved.contacts.tail` in the report. The latter
shows whether malformed contacts preceded the native solve. The first vehicle in a shared readback can be a bystander.

For `contact`, `parked`, `pinched` and `convoy` the runner also requires at least 0.1 s per cycle with **every driver moving
in the same bubble**. It bounds this time from below by adding the duration of simultaneous movement to the time
in one bubble, then subtracting the drive duration. When the bubble stays together, this measures the overlap exactly.

### Stress results on 2026-12-17

On KSA `2026.12.7.6067` the earlier build at `6e60aa4` with diagnostics paused on the contact drive after 17.42 s.
The last trace before Bepu solved had 296 invalid contact points across 74 pairs while body motion was still finite.
The shared convoy also paused after 36.30 s. On the updated Release build, the following drives ran with both
traces enabled. The eleven carts remained on rails with zero additional rover solves. No rover lost parts, fell
back to stock physics, entered native recovery or rejected a contact, cached impulse or handoff.

| Case | Cycles | Drive (s) | All moving (s) | Same bubble (s) | Driver distance (m) | Manifolds checked |
|---|---:|---:|---:|---:|---|---:|
| Hauler | 8 | 102.423 | 84.166 | — | 316.389 | 516 |
| Pair | 4 | 59.979 | 37.509 | 0 | 154.458, 160.487 | 58 |
| Trio | 1 | 16.121 | 8.644 | 0 | 38.335, 40.361, 41.746 | 15 |
| Convoy | 8 | 75.831 | 15.488 | 75.831 | 51.743, 49.346, 57.819 | 87 |
| Convoy, final Release | 30 | 282.656 | 57.630 | 282.656 | 194.015, 192.560, 216.696 | 345 |
| Contact | 30 | 255.808 | 98.338 | 255.808 | 52.763, 76.632 | 13,731 |
| Tank Crawler, Scout, Surveyor | 1 | 22.026 | 10.885 | 0 | 39.250, 28.273, 28.752 | 139 |
| Plank | 1 | 22.019 | 19.424 | — | 30.513 | 1 |
| Parked, Hauler at 0.32 throttle | 2 | 17.086 | 5.235 | 17.086 | 9.960, 6.164 | 716 |

With `parked --cycles 2 --push 0.32`, Dune Runner started on rails, woke for 925 solves and moved 0.192 m.
Hauler and Moon Buggy each completed 1,556 solves. The final Release repeat moved Dune Runner 0.209 m and checked
649 convex and 59 nonconvex manifolds. Both runs passed without a fallback or guard rejection.

Both low-throttle parking diagnostics missed the 0.1 m displacement check over two cycles at `--push 0.09`.
The opposing pushes in `pinched` woke Dune Runner for 723 solves and moved it 0.011 m. The one-sided push in
`parked` woke it for 618 solves and moved it 0.046 m. The guard checked 901 and 422 manifolds respectively
and rejected none.

For timing, one uncapped `trio` replay per build ran in isolation with native and contact traces off. Both runs
lasted about 16 s. The course sampled positions every 0.25 s before and 0.2 s after. Distances differed by less
than 0.1 m per rover. These single runs show comparable costs and cannot establish a speedup.

| Metric | Earlier | Updated |
|---|---:|---:|
| Frame interval, median / p95 (ms) | 11.57 / 15.01 | 11.64 / 15.37 |
| Mean rover hook (µs) | 144.74 | 142.29 |
| Hook calls / bytes allocated | 3,990 / 1,224 | 3,903 / 1,224 |
| Mean step, Moon Buggy / Hauler / Dune Runner (µs) | 149.85 / 156.65 / 107.28 | 149.43 / 159.64 / 111.64 |
| Sampled p95 step in the same order (µs) | 205.7 / 200.5 / 140.3 | 208.7 / 198.3 / 142.8 |

The headless suites passed all 248 checks, including 133 wheel physics tests. The six-wheel headless benchmark
measured 121.3 µs per step before the changes and 118.0 µs afterwards against the existing 60 µs goal.

## Validation on 2026-12-16

Main commit `eb5940a`, Windows, .NET SDK 10.0.404, pinned KSA `2026.12.7.6067` and StarMap `0.5.4`. The game
used the `low` harness profile in the dedicated `ooo-launch-complex-codex` instance. The checked-in CLI and scenarios ran as written.
Twelve of the 14 selected in-game scenarios passed all required steps.

* `ManyMods.slnx` and `OutOfOptions.LaunchComplex.slnx` built in Release with zero warnings and errors. On this Windows runner,
  `-m:1 --disable-build-servers` let the solution builds complete.
* Architecture passed 12/12, launch-complex core 41/41 and rover adapter 61/61. The payload and parts checks passed.
* Rover physics reported 123/125 passed and two deep-contact faults in this baseline. See the [subsequent contact verification](../../ooo-rovers-core/docs/rovers/physics.md#contact-verification).
* The shared harness passed 603 checks. All 42 ooo-launch-complex scenarios and 12 shot lists passed format validation.

| In-game scenarios | Result |
|---|---|
| `smoke`, `drive` | Passed startup and clock hold/release. Driving checked the key actions, HUD, cruise, braking and parking. |
| `parts`, `sample-wheel` | Passed loading the representative rover designs and driving on a wheel from the asset-only fixture. |
| `ridge` | Passed with a 22.53 m/s takeoff, 6.084 s airborne and zero faults or fallbacks. See [R6](../../ooo-rovers-core/docs/rovers/known-issues.md#r6-the-ridge-jump-sometimes-takes-off-below-20-ms) for earlier runs. |
| `moon7` | The Scout stopped at a rock after 36.192 m (minimum 50 m). All six wheels drove with zero faults or fallbacks. The scenario stopped before the other six rovers. [R13](../../ooo-rovers-core/docs/rovers/known-issues.md#r13-the-scout-stopped-at-a-rock-in-the-moon-distance-check) |
| `crew` | The Moon Buggy's centre of mass moved 5.37 cm on boarding against the 5 cm limit used at the time. [R4](../../ooo-rovers-core/docs/rovers/known-issues.md#r4-the-parked-moon-buggy-can-move-more-than-5-cm-during-a-crew-change) |
| `complex-visit`, `complex-site`, `complex-proving` | Passed visits, pad placement and clutter zones. The flattened ground was within 3.39 cm of its target and the 40 proving-ground samples were within 2.63 cm of their reference heights. |
| `complex-carts`, `complex-switch` | Passed cart boarding, driving, return and save/load, and the complex's off/on cycle. |
| `complex-rollout` | Passed all 113 steps. The platform carried the rocket and a walking kitten along the 341.2 m rail, handled an obstruction and running engines, and kept rolling empty after the rocket was destroyed. |
| `complex-launch` | Passed the VAB editor and handoff checks, LC-1 launches with the platform at the VAB and while rolling, and liftoff from the pad to 1 km. |

## Launch complex polish

The Windows Release verification used KSA `2026.12.7.6067`, StarMap `0.5.4` and the isolated `ooo-launch-complex-complex-polish`
instance. All 128 rover physics checks, 61 rover adapter checks, 41 complex-core checks and 12 architecture checks passed.

| Scenario | Result |
|---|---|
| `drive`, `functions` | Measured 0.532 s and 0.530 s at zero in each direction. The actual gauge Brake click set zero and W resumed driving. |
| `complex-editor` | 133 required steps passed. Moving the low engine and changing the horizontal bounds left the VAB deck origin at assembly X −28 m. |
| `complex-platform-edit` | LC-1 deck at 8.000 m, the edited underside at 8.020 m, and the craft reached 33.6 m radar altitude under thrust with its 25 parts intact. |
| `complex-admin-lights`, `complex-admin-polish` | All 37 moving-camera steps passed. Four daylight and seven night views showed stable stair and couch surfaces, softer pools and subdued gallery reflections. |
| `complex-cart-obstacles` | All 100 steps passed with the tuned cart physics. Hunter crossed both rail beds. Polaris reached the grand staircase's upper landing. Neither course used a solver fallback. |
| `complex-carts`, `complex-rollout` | All 103 fleet steps and 113 rollout steps passed. The cart reached Z 8.347 m up the pad ramp, peaked at 7.8° tilt in a full-speed turn, and the 11 carts passed save/load, 1000x and return. The revised rail colliders also allowed the loaded platform to complete its 341.204 m rollout. |
| `quick-vessel-switch` | All 116 steps passed. Added an EVA kitten and two carts using the actual dropdown and keyboard filter. Both brackets wrapped and skipped unchecked vessels. A destroyed cart disappeared, an empty enabled selection held focus, and disabling matched stock cycling. The StarMap menu entry was clicked separately. |

## Launch complex asset pass

The Release stage passed the payload and part checks. Architecture passed 12/12, complex core 41/41 and the rover adapter 61/61.
The Blender checks passed the mesh, collider, walk and craft-clearance tests. The 82 scene collider placements, collision GLBs and
collider XML definitions match the baseline. All linked textures resolved in the twelve saved Blender models.

With KSA `2026.12.7.6067` and StarMap `0.5.4`, `complex-asset-perf` captured all eleven matched daylight views and the GPU pass
timings. Eight additional matched night views covered glass, screens and interior fittings. Run the same shot list on the baseline
commit `efbcd02` and the optimized build on the same GPU. Start each sweep from a fresh launch.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-complex-assets launch --profile perf --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-complex-assets shots complex-asset-perf --sheet
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-complex-assets stop
```

The [integration guide](complex/integration.md#drawing) records the camera sweep results and the [art guide](complex/art.md)
records the geometry and texture budgets.

| In-game scenario | Result |
|---|---|
| `complex-site`, `complex-visit` | All 59 site and 64 visit steps passed. Terrain and clutter checks passed, and the visiting kitten stood on the expected floors. |
| `complex-cart-obstacles` | All 100 steps passed. Hunter crossed both rail beds. Polaris reached the upper landing of the grand staircase, 14 m above the start. Both drives had zero solver fallbacks. |
| `complex-walk` | All 44 steps passed before and after the asset pass. Real input crossed the route joints in the buildings and on the way to the pad. |

## Plaza parking and the McDEANS stand

On KSA `2026.12.7.6067`, the `plaza-bay-order` picture shows Hunter, Polaris and Banjo starting from the parking sign.
`complex-cart-obstacles` passed all 103 steps, including
the three bay positions and both obstacle drives with zero solver fallbacks. The six `complex-mcdeans` pictures cover
the placement, all six tins, and the sign in daylight and at night. `complex-visit` passed all 64 steps with the stand installed.

## Rover controls and HUD

On KSA `2026.12.7.6067`, `drive` passed all 219 steps. Holding A through mouse-down on the HUD brake and pressing W
while ImGui owned the keyboard produced full left steering and a 1.366 m/s command. Releasing both under Shift
cleared the held keys. The brake click set zero, and W and D immediately selected 1.70 m/s and full right steering.
With the force column, the driving HUD measured 397 × 151 pixels. It sat beside the navball at 1920 × 1080 and
above it at 1280 × 720.
`rover-hud-vehicle-reset` passed all 73 steps, including a directional drop with both sliders adjusted, and drove the
buggy after it settled. `rover-hud-reset-solver-off` passed all 33 steps, including **Same** while paused.
`functions` passed all 261 steps, including the neutral dwell in both directions, dragging the HUD, switching power,
and continuing to drive after part loss.

`rover-telemetry` clicks **TELEM** on a Moon Buggy on Earth, verifies measured wheel torque, tread speed, load and
forward force, and checks both lamps stay off on a normal drive. It then checks that closing telemetry leaves the main
force readout available and that the Hauler opens with six wheel cards and a taller layout. It drags the telemetry
window by its dotted handle and closes it through the driving HUD. A paused drop captures red wheel markers and labels
in the regular view and the expanded SETTINGS panel. The scenario also checks that hovering a wheel in the diagram,
its torque card or its settings links the same wheel, on both four- and six-wheel vehicles.

`rover-wheel-controls` turns steering off in KSA's wheel menu, re-enables it from SETTINGS, and reads it back through
the paired motor menu. It also exercises shared drive modes and torque caps. The two scenarios capture all three
drive-mode background colors with grounded and airborne numerals. `rover-telemetry` also toggles a wheel in the
second row of the six-wheel SETTINGS view and captures the diagram with steering arcs and the contact count below.
`rover-wheel-editor` clicks the editor part controls, uses undo and redo, and spawns a copy of the saved design.
`rover-wheel-configurations` drives front, rear and all-wheel steering, measures mixed drive, coast, lock and capped
torque on four- and six-wheel rovers, and reloads the wheel settings from a save. `rover-hud-scale` drags both HUD
resize grips and checks that the controls still work at the changed scales.
`rover-hud-drive-mode` clicks the HUD's mode button in both directions, captures Sticky and Car with the driving HUD,
checks it at an enlarged scale and changes the same mode in the Rover window. The 84-step KSA run passed with the
same 397 × 151 pixel default HUD as before, and the button worked at 128.8% scale.
`rover-car-controls` uses the in-game Sticky/Car selector, holds and releases W and S, steers while coasting, stops
with the brake, and reloads the throttle setting and individual wheel modes.
On KSA 6121, `rover-hotkeys` passed 71 steps including the new HUD settings cog and `rover-hud-drive-mode`
passed 102 including resized and coasting readouts.

`rover-hotkeys` opens the guide from the driving HUD, takes a screenshot, drives with it open, checks the shortcut
to the Rover settings window, and closes the guide through its own button and the HUD toggle.
`rover-crab-assist` holds the left and right claw buttons, verifies alignment and creep, and measures forward and
sideways motion. It checks that W cannot change the command during the hold and that release or a hidden HUD ends
the maneuver. It tries a disabled steering actuator, a Freespin wheel, and a Locked wheel, and checks the displayed
reasons for unavailable steering and locked wheels.
On KSA `2026.12.7.6067`, it passed 109 steps on the four-wheel MoonBuggy and six-wheel Hauler. It verified that
re-enabling steering during the same hold does not restart a cancelled maneuver.

`rover-cameras` starts with the four shared secondary camera slots free. It opens the camera picker and both columns of the
picker with the pointer, fills the pool and checks the fixed-size error line. It drives the MoonBuggy with two
cameras open, drags the image, closes and reopens the feed, then drags the resize grip and title bar. A test owner
reclaims one viewport and keeps it when hiding the HUD closes the rover's other camera. At 960×540 the Scout
has six wheel and two rocker-bogie toggles. Reset and switching vehicles must return all slots. The scenario
restores the original window size. Inspect the wheel and spring in `wheel-and-suspension-in-motion` and the
three-wheel linkage in `scout-rocker`. Headless `InspectionTests` check the seven designs and rotated core frames.
The footer test clicks both chevrons and verifies that cycling preserves the window size, position and viewport slot.
The Release run on KSA `2026.12.7.6067` passed 204 steps at 1920×1080 and 960×540. The four occupied slots
survived a fifth request, the popup stayed 391×220, and a drag changed only one camera's yaw and pitch.

Release verification on KSA `2026.12.7.6067` passed all six scenarios covering the wheel menus, editor, mixed
configurations, HUD resizing, Car controls and telemetry. The stock drive, motor settings and HUD reset scenarios
also passed. A fresh `proving-fleet` run drove the three rovers together with all eleven carts present.

## Direct rover launch

`ready-made-launch-names` launches all six renamed designs from the stock save list with the suggested name.
It checks the chosen design and the launched vessel ID for each.

On KSA `2026.12.7.6067`, `complex-site` passed all 60 steps with the new landmark. `complex-proving-launch` passed
all 48 steps in an instance whose stock vehicle-save directory started empty. Dune Runner loaded from the mod,
landed on all four wheels at the proving grounds, and drove away with zero solver fallbacks. The VAB rocket stayed
on the crawler. KSA's refreshed stock save list picked up the design after its folder was copied to the instance's
`Vehicles/` folder.

After the landmark was renamed to **Jazzy Rover Proving Grounds**, the `perf` Release run passed all 60
`complex-site` steps and 61 `complex-proving-launch` steps. The rover landed at site coordinates
(-258.001, -286.006) with a lower bound 0.066 m above the ground.

## Per-cascade shadow culling

Launch in the `perf` profile and run `shots complex-shadow-cascades --sheet`. The shot list alternates between the site-wide
and per-cascade modes at the same eleven camera views. It captures each pair with KSA paused and records two windows of 180
native GPU times and two windows of 220 uncapped frame times per mode. `drawing.shadows` records the tested and skipped batches and
instances across cascades, and the filter's CPU time. The run restores per-cascade culling and releases the camera and clock.
The [integration guide](complex/integration.md#drawing) records the timing and screenshot comparison on KSA `2026.12.7.6067`.

On KSA 2026.12.16.6121 (2026-12-24, `high` profile) all 22 pictures showed the site's shadows, each pair alike, without speckle or
stripes. `complex-shadow-resize` kept every shadow in place from 4096 to 512, 1024 and back, also with a stock rocket on LC-1, and
the same view without our pass lost them. The counters under `drawing` follow the last view drawn: they read 0 while the controlled craft is in orbit,
so run `complex.visit` first when you need them (1,199 shadow-only pieces at the plaza).

With per-cascade culling enabled, `complex-rollout`, `complex-editor` and `complex-dish` passed all 113, 133 and 114 required steps.
The editor's optional cleanup call found the editor already closed. The Release build, 114 headless architecture, complex-core and
rover-adapter checks, and the staged payload check also passed.

## Launch complex hotspot survey

Run each shot list from a fresh launch in the same `perf` instance and on the same GPU. Keep the game interface
enabled so [Render Diagnostics](complex/render-diagnostics.md) can sample. KSA saves the scene pictures without the
HUD. Both builds need the `complex.renderDiagnostics` details option. To reproduce the original baseline on
`de94a5d`, bring over only the updated `complex/game/AgentCommands.RenderDiagnostics.cs` and the shot lists and
report script from this change. After building and staging the baseline, run the following from the repository root.
Repeat with the candidate and change the output folder from `hotspots-before` to `hotspots-after`.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-art-opt launch --profile perf --deploy
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-art-opt shots complex-hotspots --out .harness/out/hotspots-before --sheet
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core,ooo-launch-complex --instance ooo-launch-complex-art-opt stop
python mods/ooo-launch-complex/tests/game/complex-hotspots.py .harness/out/hotspots-before
```

Compare the two captures with
`python mods/ooo-launch-complex/tests/game/complex-hotspots.py .harness/out/hotspots-before .harness/out/hotspots-after --images`.
The optional image comparison uses FFmpeg to calculate structural similarity (SSIM) for each pair. Inspect the actual
pictures for missing shadows, broken silhouettes and lost detail. The script checks the profiler windows, missing
objects and per-zone and per-model triangle sums. It ranks the highest average submission counts and orders the
cameras by baseline GPU time. Each camera contributes equally. Wall and GPU figures use the mean of two window
medians per camera. P95 figures average the two window P95 values. Blended time comes from the HUD's shorter
sample and includes stock decals and water.

Use `complex-hotspot-closeups` with the same procedure for lower sun and near views. For a single-build comparison
run `shots complex-hotspot-layers --sheet --out .harness/out/hotspots-cost`, then
`python mods/ooo-launch-complex/tests/game/complex-hotspots.py .harness/out/hotspots-cost --images`.
Compare `no-ray` between `reference` and `restored` with per-cascade
culling still on. Check equal camera triangle totals and compare screenshots for unwanted shadow loss. Compare
`no-shadows`, `no-lights` and `no-site` to the full draws. In `no-site` the renderer is skipped, so use
`drawing.frames` after the counter reset to verify zero site draws. The terrain, site decal and KSA rendering stay
active. Removing buildings can expose more background, so this comparison only estimates the net frame cost.

### Matched art variants

The 2026-12-17 baseline used `de94a5d` with the diagnostics export. Both measured variants used the same
renderer. The first used integrated chair glides, simplified shrubs and a segmented fence with smooth normals.
The second restored the separate glides, the shrub core and the fence's hard edges. The combined version uses
the first variant's chairs and shrubs with the second variant's fence normals. The two complete sweeps below
measure the individual variants.

| Mean over 35 day and six night cameras | Baseline | First variant | Second variant |
|---|---:|---:|---:|
| Camera triangles | 378,102 | 356,598 | 357,745 |
| Offscreen triangles | 301,604 | 43,806 | 43,806 |
| Cascaded shadow triangles | 640,824 | 493,619 | 497,178 |
| Static model batches | 1,154 | 666 | 666 |
| Referenced image allocations, MiB | 344.09 | 235.09 | 235.09 |
| Uncapped frame, ms | 3.7701 | 3.6987 | 3.6963 |
| GPU frame, ms | 3.7627 | 3.6959 | 3.6961 |
| GPU frame P95, ms | 4.1376 | 4.0606 | 4.0609 |
| Static opaque, ms | 0.3297 | 0.3098 | 0.3101 |
| Cascaded shadows, ms | 0.1424 | 0.1317 | 0.1318 |

The VAB work deck submitted 694,925 camera triangles at baseline. Both variants removed over 115,000 of
those triangles. The camera beside the control chairs produced 1,084,394 shadow triangles at baseline and
fewer than 666,000 in either variant. The 20 additional views at 16.2 h averaged 4.1724 ms of GPU time at
baseline, 4.1270 ms in the first variant and 4.1431 ms in the second. Images at low sun showed different cloud
cover even at equal solar hours, so use the noon comparisons for fine differences in foliage, chair feet and
fence highlights.

The combined build passed an 11-view midday check. Five views had matched timing data at baseline
(`day-plaza`, `day-atrium`, `day-mission-control`, `work-deck` and `dish`). Their mean GPU time went from
3.8403 to 3.7760 ms, camera triangles from 528,606 to 493,142 and shadow triangles from 769,493 to 603,053.
The six other cameras used the close-up list's shrubs, palms, chairs, two fence views and near boulder field
at solar hour 12.5. The fence retained its hard highlights and shadow. The shrub core and integrated chair
feet were discernible up close. No profiler samples were dropped and no static objects were missing.

### Whole-complex export audit

The [export audit](complex/art.md#whole-complex-export-audit) compared `f0c9056` with the internal cap, boulder
index and texture changes in the 1920×1080 `perf` profile. Both ran `complex-hotspots` and `complex-hotspot-closeups`
on KSA `2026.12.7.6067`, StarMap `0.5.4`.

| Mean per camera | 41 site views before | After | 20 close-ups before | After |
|---|---:|---:|---:|---:|
| Camera triangles | 349,252 | 348,062 | 255,346 | 253,744 |
| Cascaded shadow triangles | 494,195 | 493,473 | 496,945 | 495,081 |
| Static model batches | 667.88 | 667.88 | 575.50 | 575.50 |
| Referenced image allocations, MiB | 235.09 | 229.97 | 198.54 | 193.58 |
| GPU frame, ms | 3.484 | 3.413 | 3.434 | 3.390 |

The 23 cameras referencing all four changed maps saved 6.67 MiB of measured image allocations. The timings show
the result of one matched sweep for each build. Median screenshot SSIM was 0.999453 for the site views and
0.999482 for the late close-ups. Inspect the silhouettes and shadows at the rail platform, pad and proving
grounds and the finishes around the centrifuge and cranes. Separate matched close views covered the tire walls,
start line and slalom post. No new missing meshes or visible seams appeared. The site passed the full Blender mesh,
collider, eight walking route and rocket clearance checks, and `complex-visit` passed 72 of 72 steps.

### What the held views showed

The 2026-12-17 test on KSA `2026.12.7.6067`, StarMap `0.5.4`, used the 1920×1080 `perf` profile. The five camera
positions were Mission Control, reception, VAB work deck, VAB floor and Parkes. This measurement used the first
optimized art build, before the subsequent visual corrections. Camera submissions stayed at 443,246 triangles
on average with the offscreen ray test enabled and disabled. The test reduced mean offscreen triangles from
246,062 to 32,439 and cascaded shadow triangles from 755,622 to 613,111. Mean GPU time fell from 3.8651 to
3.8257 ms using the average of the two surrounding full draws. Four views scored 1.000000 SSIM to six decimals.
The VAB work deck scored 0.999886, comparable to the unchanged-camera repeat at 0.999867. Differences above
eight RGB levels on that deck were confined to the horizon.

The final full draws in that test averaged 3.8255 ms GPU time. The corresponding means were 3.6772 ms with
site shadows off, 3.7352 ms with site lights off and 3.3645 ms with site drawing off. These measurements
overlap. The biggest net difference was at Mission Control, 3.983 to 3.353 ms with the site hidden. The
0.461 ms average difference includes shading, geometry and lighting. Only part of it is available to mesh work.
The site submission loop averaged 0.1467 ms of CPU time without the offscreen ray test and 0.1260 ms with it,
using the surrounding reference windows. This excludes diagnostic collection frames and does not measure the
entire game thread.

## Launch Complex HUD and viewpoint cameras

Run `complex-hud` and `complex-cameras` in separate fresh `perf` launches. The first uses pointer clicks and
drags for the launcher, map resize, named kitten spawn and control, grouped teleport with the same EVA identity,
platform rollout and return, VAB build directions, and rover, cart and spacecraft switching. It checks visibility
filters, the occupied platform and the advisory to roll clear of the Shed. The screenshots `map-standard` and
`map-large` hold the same scene. In the earlier 1920×1080 run,
the map grew from 342×250 to 538×393 px and the Spawn Kitten button measured 168×29 px in both. The test
also checks the camera follows the rover or cart selected and clears a recovered rover's marker.

The camera scenario opens four live windows with the picker, checks the shared limit, drags and resizes a view,
and cycles through all eight presets in the same slot. It tests closing and reclaiming a window while preserving
main control. The final image shows Mission Control and Parkes at night with independent light histories.

`shared-camera-layout` opens site and rover feeds together, checks the common free-slot count and avoids overlapping
default windows. It moves a feed manually, arranges all owned feeds, resets their default sizes, and verifies that the
camera slot ownership and main controlled vessel remain intact.

## Player interface review (2026-12-18)

The interface review used an isolated `ooo-launch-complex-ux-review` instance with KSA 2026.12.7.6067 and StarMap 0.5.4.
The Release build passed without warnings. The headless suites passed 16 architecture, 53 complex core, 73 rover
adapter and 143 physics checks (zero known physics faults). Staged payload and part checks also passed.

The following successful live runs cover the new workflows and existing behavior. Each group lists the scenario and
number of passed steps; every listed run had zero failures and zero skipped steps. Captures and reports are under
`.harness/out/` and the scenarios are repeatable in the harness.

| Workflow | Successful game scenarios |
|---|---|
| Map and vessel switching | `complex-hud` 351, `quick-vessel-switch` 229, `complex-hud-quick-switch` 121 |
| Build and launch | `complex-build-workflow` 229, `complex-build-compact` 84, `complex-launch-outside-vab` 59 |
| Kittens and navigation | `complex-kitten-hud` 151, `complex-visit` 72 |
| Rover instruments and controls | `rover-hotkeys` 45, `rover-telemetry` 126, `rover-crab-assist` 111, `rover-wheel-controls` 91, `rover-hud-vehicle-reset` 73, `rover-hud-scale` 85, `rover-hud-drive-mode` 84 |
| Camera layout and ownership | `rover-cameras` 214, `shared-camera-layout` 107, `complex-cameras` 216 |
| Site actions | `complex-hud-dish` 119, `complex-site-feedback` 86, `complex-carts` 103 |
| Layout and restart | `complex-hud-placement` 98, `complex-hud-placement-restart` 55 |
| Startup | `smoke` 43 |

The fleet return regression exposed a parked cart that broke apart when every cart was teleported immediately. The fix
preserves native input ordering, leaves aligned parked carts alone and confirms returned-cart identities and arrival.
The final feedback scenario found 11 intact carts, one moved, one recreated, eight already parked, one in use and zero
failures. The original cart scenario also passed. The build chooser fixes keep its footer reachable at 540p and 720p.
The placement/restart scenario confirmed the actual saved positions and map scale across a full process restart and the
reset action. Its fixture closes the stock Rocket Physics inspector by visiting a kitten and turning debug views off.
The themed build popup uses the existing HUD's amber primary control and neutral secondary controls, including the
checkbox, selected rows and scrollbar. `complex-build-workflow` and `complex-build-compact` capture the rover and rocket
chooser at standard and compact sizes.

## Wheel and HUD performance review

At the end of the matched five-rover `perf` runs on KSA v2026.12.7.6067, the mean of the five solver times fell
from 87.08 to 81.00 µs. Managed allocations attributed to the main-thread rover frame fell from 111,136 to 72,480
bytes over the 600-frame window. The worker hooks allocated zero bytes during both windows. Mean full-frame
time was 2.203 and 2.212 ms. See the [wheel solver review](../../ooo-rovers-core/docs/rovers/physics.md) for the isolated construction,
operation-count and bit-for-bit replay checks.

For HUD timings, a local Harmony probe sampled elapsed draw time and managed bytes allocated on the draw thread.
The game was paused after a six-wheel Hauler settled at the proving grounds. Each window was warmed for 100 frames
and sampled for about 300. The expanded map drew the Hauler and 11 golf carts with one marker center differing
by 0.001 px between runs, consistent with the tiny difference in the Hauler's settled position.

| Draw scope | Mean B/frame before → after | Median µs before → after |
|---|---:|---:|
| Driving HUD while parked | 139.1 → 0 | 34.2 → 29.6 |
| Driving HUD with TELEM and LIMITS open while moving | 193.7 → 21.0 | 62.3 → 59.3 |
| TELEM with LIMITS while moving (included in the row above) | 21.0 → 21.0 | 35.3 → 34.5 |
| Site Controls | 8,896 → 1,752 | 82.1 → 76.1 |
| Dish panel | 456 → 368 | 32.7 → 33.4 |

When parked, TELEM and LIMITS allocated zero in both builds. During the live drive the revised HUD's 95th-percentile
allocation was zero and the remaining samples came from the nested telemetry draw. Site Controls and Dish still
use shared console controls that format slider text and create button IDs.

The expanded map averaged 80.87 and 80.91 µs across the first three samples, with zero managed allocation in both
builds. The isolated marker search took 42–47% less CPU time on the recorded 12-marker layout.

Use a dedicated Harmony prefix per nested draw when measuring allocation. In the original instrumented HUD pair,
`MethodBase __originalMethod` in the TELEM prefix added 96 B per call to the enclosing driving HUD. An isolated
reproduction on .NET 10.0.14 with Harmony 2.4.2 attributed all 96 bytes to that prefix parameter. The probe
is local to the test and is excluded from the Release distribution.

Fourteen scenarios passed 1,691 steps with the Release build. This covers the three-rover proving-ground drive,
four- and six-wheel settings, cart rails and stairs, telemetry and scaling, reset, crab assist, hotkeys, both camera
pickers and the Launch Complex map and Dish controls. The optional `editor.exit` preflight in `perf` found the
editor already closed in both versions.

## Stair and bench texture alignment

Run `shots complex-uv --sheet` on a fresh `perf` launch. The list pauses at solar hour 12.5 and takes matched
views from the top, middle and bottom of the Mission Control grand staircase, then the south VAB stair and
two oak seating areas. The boards should follow the tread nosings and bench edges. The grating should sit
square to the VAB steps. All six matched views passed visual review on KSA v2026.12.7.6067. A comparison of
747 meshes across the three exports found nine UV edits. Triangle positions, normals, colliders and culling
groups matched, with 24 additional split vertices at the capsule seat seams. The full art check passed.

## Mission Control observation bay

Run `shots complex-mission-dome --sheet --out .harness/out/dome-before` after a fresh `perf` launch with an
empty platform. Repeat after the redesign in `dome-after` and compare with
`python mods/ooo-launch-complex/tests/game/complex-hotspots.py .harness/out/dome-before .harness/out/dome-after`.
The [hotspot survey](#launch-complex-hotspot-survey) explains the frame samples. The shot list parks a stock Rocket
on LC-1, pauses at solar hour 12.5 and takes 13 views. Check the three viewing-tier positions, front deck and
flight director's console for a clear pad and tower. Use `rocket-detail` to check for a seam across the vehicle.
Check the exterior, Science Center, Astronaut Hall and VAB views for gaps and abrupt changes in panel size.
The list releases the camera, removes the test rocket and returns the empty platform to the VAB.

The [Blender check](complex/art.md#judging) uses the five deck positions at 1 m eye height. It casts rays to
one-metre grids across the 26 × 112 m launch envelope and the 10 × 84 m service tower. The first 100 m of each
ray cover the dome and room without counting equipment at the pad itself. A ray must cross glass and miss opaque
objects and NetGlass texels with alpha at least 0.5. The wider 124-position survey separately checks pad and
rocket sightlines from every console and theatre seat and reports obstructions on the side gallery and VAB routes.

The original bay blocked 5,837 of 19,930 sampled rays. The steel ribs accounted for 4,227, the pendant
supports for 172 and painted bars for another 1,438. All 19,930 crossed clear glass after the redesign.
In the wider survey the seven blocked pad or rocket views from the console and theatre rows cleared. The
remaining 33 obstructions were unchanged, with 12 from the side gallery toward LC-1 and 21 toward the VAB.
The [glazing measurements](complex/art.md#dome-glazing) cover all four buildings. The Admin and Shells
collision meshes matched the originals byte for byte, and all 83 scene collider groups were identical.

On KSA `2026.12.7.6067` with StarMap `0.5.4`, `complex-visit` passed all 72 steps. The visitor stood at
14.60 m on the upper deck. The 1920 × 1080 views showed the full stock Rocket and the service tower
between the two screen banks. Mean camera submissions over 13 views fell from 386,550 to 375,251
triangles with unchanged texture memory.

## Render Diagnostics and vessel labels

`complex-render-diagnostics` passed 73 KSA steps. The run verified GPU timing and live geometry in Mission Control, matching
shadow totals and detailed rows by zone and model, a real click on Capture, reversible layer suppression, orbit and free-flight capture, and a
short EVA walk with the HUD open. Closing the HUD released the profiler. `quick-vessel-switch` passed 129 steps with real clicks
on an unchecked vessel name while bracket filtering was on and while it was off.

# Bridge commands

The rover commands are listed in [OutOfOptions](../../ooo-rovers-core/docs/game-tests.md#bridge-commands).

| Command | What it does |
|---|---|
| `ooo-launch-complex.state` | Reports the launch complex startup state, problem, whether OutOfOptions connected and whether its clock service is offered. |
| `complex.gpu` | Native Vulkan timestamp samples from KSA's GPU profiler. `active` controls sampling, and `frames` selects how many completed frames to summarize. Returns the full GPU frame, static opaque color pass, cascaded shadows, and dropped sample counts. |
| `complex.renderDiagnostics` | Opens the diagnostics window or HUD, snapshots live timings and geometry, and drives held-view render comparisons for the harness. Set `details` true to return the full `details.Zones` and `details.Models` rows, with camera, offscreen and shadow loads and batch counts. |
| `ooo-launch-complex.quickSwitch` | Quick Vessel Switch state, listed vessels, checked count, paused state, current bindings and UI control positions. `surface: hud` or `surface: window` selects the traced controls. `open` shows or hides the standalone window. `key` sends `left` or `right` bracket to KSA's native key handler. |
| `complex.state` | The launch complex: running, rail length, the scene (counts, or why there is none), the site on the loaded world (latitude, longitude, height of the paths over the mean radius) or why there is none, the platform and the contract's status |
| `complex.survey` | Earth's ground for the complex. `latitude`, `longitude` (the pad), `radius` (350), `step` (25), `seaSearch` (6000): the flat disc around the layout's `flatten.centre` from the pad (range, slope, plane residuals), the decal's disc, the sea, biomes, the nearest stock pads and the site rule. `south`, `north`, `west`, `east`, `spacing` (500), `step` (50), `top` (10): every candidate pad in an area from one height grid, best first (Cape Canaveral at 25 m and 100 m spacing: 1.6 M samples, 3 s) |
| `complex.zones` | Ground clutter exclusion zones on Earth: the fill installed and following the camera, uploads so far, the pads competing, the six chosen (pad, radius) and what every ecotype's clutter data holds (null with clutter off). `rival` `first` or `last` patches a stand-in for another mod's fill (KSA-AndoyaSpaceport's kind) before or after ours for that one read. `ok` sums it up |
| `complex.ground` | The flattened ground in the site frame: terrain z every `step` (5) metres over the decal's flat core against `terrainZ` (the proving grounds' hill decal left out: `provingSkipped`), the worst point, and how far the layout and scene reach from `flatten.centre` against the flat core |
| `complex.options` | The launch complex's drawing switches include `draw`, `shader`, `shadows`, `lights` and `cascadeCulling`. With cascade culling on, `rayCulling` controls the offscreen caster test independently. `resetCounters` restarts site-renderer timing and allocation totals. The reply includes scene submission, shadow culling and failure counters, also available under `complex.state` `drawing`. |
| `complex.sun` | Local solar time at the site (12: sun on the meridian) and the sun's height there; `hours` runs the clock to that solar time, fast and slowing as it nears, then puts the speed back; `running` false when there (a shot list settles on it). `warp` (3000) the fastest speed used |
| `complex.camera` | Holds the main camera at `pos` [x, y, z] in the site frame looking at `at`, or at scene place `place` at eye height along its yaw; `fov` in degrees; `release` true gives the camera back. For fixed views that follow the layout |
| `complex.visit` | Sends the visiting kitten to a scene place (`place`) or, for tests, to `at` [x, y, zFloor] facing `yaw` degrees: the controlled or last visiting EVA kitten at the site is moved; only when there is none a free roster kitten comes out. Returns the result line, the visitor and the roster |
| `complex.where` | A vehicle (default the controlled one) in site metres: `pos`, `feet` (z minus the standing kitten's 0.404 m), `spawnBottom` (craft spawn bounds above the site origin), speed, situation, each body axis dotted with up (`axesUp`; a standing kitten has z near -1), locomotion `mode`, tilt, every EVA kitten |
| `complex.walk` | `onPlatform`: waypoints in the platform's axes, riding with it. Walks the controlled kitten through `route` [[x, y, zFloor], ...] by real input (forward key, camera behind it looking at the next waypoint), `sprint`; without `route` the state: `running`, `outcome` (`arrived`, `stuck at ...`, `fell under the floor ...`), each waypoint reached, the deepest dip under the floor hints, a trace with `trace` |
| `complex.ray` | A ray straight down from `x`, `y`, `z` (`length` 40) through the simulations of the site's body: every hit with its distance, ours (`h` the static, `child` the collider), the game's ground or a body. Only what is in a simulation now, so near a body. `oursOnly: true` probes only installed site statics in the contact pass's cached physics origin. |
| `complex.platform` | The platform's state: `at` (vab, pad, between), `state`, `distance`, `speed`, `target`, `craft`, `onDeck`, `held`, `craftSituation`, `craftOffset` [along, across, up, tilt, turn] (metres and degrees off where it was taken on), `offRails`, `riders`, `drawnDistance`, `collidersAt`, `message`, `failures`, `problem`. `onDeckPose` is the standing vehicle's mass-centre offset, lowest point above the deck and body +Y heading relative to the deck [along, across, bottom, heading]. `deckPose` gives the precise site centre and heading, `deckLocation` gives latitude, longitude and height over the planet's mean radius, and `deckEdge` gives a deck corner point in site coordinates for rider tests. `at` `vab` or `pad` puts it there at once (a jump: refused while something is on it) `measureRender: true` resets the render-pass diagnostics. `drawnCraftOffset` reports the displayed offset; `maximumRenderOffset`, `maximumRenderTurn`, `secondaryRenderSamples`, `renderedDistance` and `worstRenderDistance` report actual viewport samples. |
| `complex.roll` | `to` `pad`, `vab` or `stop`: as the window's buttons; `ok`, `message`, `obstacle` |
| `complex.editor` | `open` (the controlled kitten opens the vehicle editor), `location` (initial entry from the game's launch list, defaults to the VAB), `launch` (the editor's launch through `LaunchCheck.Run`), `confirm` (confirms open confirmation popups), `switch` (control to the craft launched last). Returns `open`, `location`, `opener`, `controlled`, `launched`, `lastLaunch` |
| `complex.launchMenu` | `open` opens the native saved-vehicle menu, `save` selects a saved design, `id` sets its name, `location` defaults to the VAB, and `launch` invokes the native launch action through `LaunchCheck.Run`. Answer its popups in `complex.editor` or close with `ui.popups`. The queued platform launch reports `queuedMarkerAge` and `creationEpochError` in seconds. |
| `complex.menu` | Without parameters: `open` menu, `hint`, `hintId`, `lastPick`, `blockedAt`. `locate` an interactable's screen point (`screen` [x, y], for `ui.pointer`), `open` or `close` a menu; `pick` an id: what a right click at its centre picks now (`picked`: the id, "nothing" or "hidden by a wall") |
| `complex.vab` | The editor in the VAB: `room`, `everywhere`, `horizontal` set the options, `spawn` a part id as the parts list does, `distance` the orbit camera's metres. Returns `active`, `problem`, `anchor`/`deck`, camera clamps and `cameraInside`, `horizontal`/`turned`, each part's asmb +X axis (`parts`, `held`), `bounds`, and `endZ`/`endX` screen points for `ui.pointer` |
| `complex.heights` | `points` [[name, x, y, h], ...]: the game's height above the flat ground (`SiteFrame.TerrainHeight`) against `h`; `maxError`, `worst`, `rms`, each row |
| `complex.saved` | The saved section as it would be written now (`state`), what the last save or load did (`last`), hooks `installed`/`problem`, other mods' scene files (`extensions`, `added`, `skipped`) |
| `complex.carts` | The golf carts: per cart `id`, `colour`, `placed`, `home`, `vehicle`, `pos`, `offBay`, `speed`, `seated`, `controlled`, `charge`, `axesUp`, `tiltDeg`, `situation`, actual root body and seat geometry; counts `vehicles`, `placed`, `stoodUp`, `switchedOn`, `charged`, `held`, `doublesRemoved`. `do`: `return`, `board`/`leave` (`cart`), `move` (`cart`, `at`, `yaw` degrees, a test jump), `reset` (removes them all and forgets they were made) |
| `complex.dish` | Aim with `altitude` and `azimuth` in degrees. Accepts `stow`, `track`, and `lights`. Returns current and target angles, motion, tracking, and the count of dish lights submitted. |
| `complex.physics` | Collision: installed, colliders, missing objects, simulations and statics now, counts (`syncs`, `added`, `removed`, `failures`, kitten-on-vehicle contacts); `collide`, `kittensOnVehicles` switch those; `measure` times the contact passes per frame from now on; `debug` lists each simulation's bodies and statics |
| `complex.window` | Opens or closes Site Controls (`open`) |
| `complex.hud` | Invokes the launcher's Mods menu toggle or reads the launcher, scale and real ImGui control centres for pointer tests |
| `complex.cameras` | Reports the site's secondary views, their shared capacity, ownership, render state and window controls |
| `complex.walk.joints` | `hops` [[[x, y, z], ...], ...] starts the joint walk inside the game (kittens made and moved at the simulation's safe point); without: `running`, `done`, `hopsDone`, `hops`, `seconds`, `worstDip`, `failed`, `failures` [[hop, x, y, z, what], ...]; `stop` ends it |

`complex.*` loads with the system after the first bridge scan; call `bridge.rescan` once after launch.

# Scenarios

These scenarios use the combined harness layer. Standalone cases are [listed by OutOfOptions](../../ooo-rovers-core/docs/game-tests.md#scenarios).

| Scenario | Proves |
|---|---|
| `complex-rollout-warp` | The loaded platform travels at 100x and 1000x. Samples every rendered viewport, including a secondary site view, for deck-relative craft position and heading through curved rail, camera changes and the final moving step, separately from the physical arrival. |
| `shared-provider-catalogue` | Both packages start through StarMap with one rover hook owner, one clock pacer and exactly twelve ready-made design names (nine rovers and three carts). |
| `complex-site` | The site: all three landmarks among Earth's pads, including Jazzy Rover Proving Grounds, the ground at `terrainZ` within 0.1 m (worst point logged), the clutter zones ours with and without a rival fill, the far stock pad Mahia LC-1A getting its zone back when the camera is there; at noon with the camera outdoors no light of the site sent or even ranked; pictures of the clearing. Run it with profiles `low` and `high` (clutter on) and with clutter off (a local profile setting `graphics.groundClutter` false); the game's clutter collisions are off by default (`simulation.groundClutterCollisions`) |
| `complex-visit` | One visiting kitten at every scene place: made once from a free roster kitten, then moved; upright (`axesUp` z under -0.98), centre of mass 0.40 m over each floor (plaza, reception, Mission Control at 14.6, VAB gallery at 8, VAB floor, Science Center, Astronaut Hall, the LC-1 deck, the ground station), one EVA kitten in all. Checks for missing objects from the upper deck and captures Mission Control, the observation bay and the window. Run it right after launch. |
| `complex-hud` | Drag and click the launcher, hide the switch column, resize the map HUD, spawn two kittens at separate places and click a map marker to take control. Roll the platform both ways, open the two build modes, select a rover and cart from their markers, and verify marker cleanup on recovery. Restore the column. Run on a fresh `perf` launch. |
| `complex-hud-quick-switch` | Use the real header button to hide the switch column. Pin live EVA, seated crew's host, rover, cart and spacecraft from map markers while hidden. Verify duplicate prevention, switch column scaling with the controls up to their size cap, stable map position and map/action size when toggling at either scale, and pruning on destruction. |
| `complex-hud-reachability` | Click and drag the saved launcher into the panel's old position, verify the launcher still collapses the focused panel, open and leave the native editor without obstructing it, then spawn eight kittens through the HUD including Engine Stand 3 at the bottom of the restored destination list. The final review reproduced the former launcher failure, then passed all 334 required steps including 80 assertions with the fixes. |
| `complex-build-workflow` | Choose a blank or ready-made design, build horizontally at Jazzy and vertically at LC-1, verify setup/forward guidance, cancellation and occupied launch checks; take control of the actual launched vehicle with and without a local EVA opener. |
| `complex-build-compact` | At 960×540 and 1280×720, scroll the build catalogue and click its fixed Open Editor and Cancel controls. Restore the original window size after the checks. |
| `complex-kitten-hud` | Real-click the contextual kitten panel and hotkey guide. Check absent or full boarding targets, board and exit a cart, exit the named occupant of a multiseat rover while retaining its other crew, and verify map coexistence, destruction and editor/UI visibility. |
| `complex-hud-placement`, `complex-hud-placement-restart` | Open and dismiss the complex guide, drag launcher and panel, resize the map, hide the switch column and verify saved placement. Fully restart KSA with the same isolated instance and profile, then run the restart scenario to check normalized placement, hidden-column persistence and reset. |
| `complex-hud-dish` | Verify the launcher starts visible and folded, open **Dish** from the map and click both angle sliders, Track, Stow and Lights. Verify target name, actual tracking state and wrong-body feedback. Check that the menu toggle still hides and shows the launcher. |
| `complex-dish-fence` | Sprint through the four ground station fence openings and verify that every crossing completes without a collision or fall. The corresponding shot collection inspects the paving and access points. |
| `complex-site-feedback` | Exercise live cart return outcomes over two requests (moved, recreated, busy and already parked), refusal and latest action feedback, and the advanced site options fold with diagnostic access. |
| `complex-cameras` | Open and cycle live secondary views, verify slot ownership and resize/close controls, and confirm that the main camera and controlled vessel stay put. |
| `complex-walk` | The fast walk, about 95 s: `complex.walk.joints` runs 28 hops inside the game, one across each joint of the full walk's routes (a change of floor height: ramp and stair ends, steps; joints within 2 m are one hop), from 1 m before to 1.5 m past, by real input; a hop ends on arrival or after 2 s without headway. Hops come from `tests/game/walk-joints.py` (run it after a route changes). Known failure: the last hop on the pad stair, stuck at (12.0, -47.3). |
| `complex-walk-full` | For releases only (about 20 minutes, 1056 s of sleeps). A kitten walks the eight routes of `art/complex/check.py` (`tests/game/complex/routes.json`, written by `dump_routes.py` with Blender's Python) by real input, each ending `arrived` and never more than 0.35 m under the floor hints. The four stops measured on 2026-12-16 (both ramp feet, the VAB stair head, the gallery balustrade) are fixed in the models and the route. About 20 minutes |
| `complex-rollout` | The platform with the default Rocket rolls to the pad (a kitten walks on the rolling deck, then 1000x), stops at the pad with the craft 0 m and 0 degrees off; a kitten on the rail refuses a roll; a kitten put on the rail ahead stops it; the rocket destroyed while rolling leaves it rolling empty. Pictures from Mission Control and at the pad. About 6 minutes |
| `complex-launch-outside-vab` | Roll the stock Rocket clear of the VAB and ignite before LC-1. Verify flight above 150 m from the rolling and stationary crawler, continued platform travel on ignition while rolling, and an empty deck after both launches. |
| `complex-launch-on-away-platform` | Launch a saved Rocket from the editor and native launch menu onto the actual deck on the curve. Cancel recovery, change occupancy while a confirmation is open, and verify clearance and heading in both directions of travel and at the pad. Check oversize refusal, save/reload and ignition from the deck between the stops. Start in a fresh instance. |
| `complex-launch-menu-live` | Keep simulation time running while the native menu queues and creates a Rocket on the stopped crawler on the curve. Check the elapsed queue time, exact creation epoch, deck position, heading, bottom clearance and unchanged rail distance. |
| `complex-trench-smoke` | Run `complex-trench-smoke-prepare` first. Launch a real five-part Size E SRB at LC-1. Check channel and outlet smoke, native segment limits, continuing clouds, natural expiry, an off-mid-burn setting click, disabled profiler counters and a real solid launch at the stock site. Record matched native profiling and pictures. |
| `complex-trench-smoke-editor` | Run `complex-trench-smoke-prepare` first. Open and leave the same-world editor while a native 420-second trail lives, check that emission and editor-view submission stop without clearing the trail, and verify both the setting and a saved-world load clear existing private geometry. |
| `complex-launch` | The kitten opens the editor at the VAB, launches the Rocket onto the platform and gets control back; a second launch asks (platform occupied) and recovers the first; leaving without a launch returns control; LC-1 launches with the platform in the VAB and while rolling put it at the pad first; a rolled-out rocket flies off it to 1 km. About 5 minutes |
| `complex-carts` | From no carts: a kitten at the plaza makes exactly three carts in their plaza bays. The board key at admin-0's door boards the cart and powers it on. Drive backwards out of the bay and up the pad ramp, run a full-lock turn at full speed, and exit standing. Save and load keep three carts, then exercise 1000x, Return and charging. |
| `complex-cart-ramp` | An occupied cart crosses the LC-1 ramp crest and landing on the centreline, near both edges and at crawling speed, then reverses down the ramp. Check peak altitude, tilt, airborne duration, final surface height, intact parts and absence of physics recoveries. Capture the crest and deck join. |
| `complex-cart-uncrewed-reverse` | Keep native damage enabled. Check empty Polaris's normal control lockout, then use the game's debug control override and real S input to back each empty cart out of its original bay, stopping and returning it each time. Repeat Polaris twice more, checking vehicle integrity and native contact traces. |
| `complex-dish` | Opens the Parkes menu by right click, checks night fixture submission with Lights on and off, slews to altitude 50° and azimuth 90°, stows, and tracks a rocket at LC-1. |
| `complex-dish-night` | With the controlled cart's battery depleted, verify three night fixtures in main, site and unrelated auxiliary camera conditions. Verify manual off/on, the beacon's moving position and the automatic day transition. |
| `complex-editor` | The editor opened from the VAB floor stands in the VAB (camera kept inside when pulled out to 100 m), with a fixed room origin while the assembly bounds change. With the option off the stock room appears. Horizontal lays the first tank and a held tank along north, a rover core stays as built, and a horizontal launch stands on its side at deck height. Pictures of a rocket and a rover in the VAB |
| `complex-platform-edit` | Roll a capsule and tank on the platform to LC-1, close the stock editor without changes, then reopen it and attach an engine with the editor snap. Measure the new underside at deck clearance and light the engine in flight. |
| `complex-cart-obstacles` | Check the models and world positions in the three plaza bays, then drive fleet carts across both running rails and up the grand staircase. Measures progress, upright angle and whether the wheel solver used fallback steps. |
| `complex-cart-gallery` | Verify all three fleet carts have a 10 m/s cruise cap. Board Hunter, place it on the raised VAB-side gallery, drive 12 m at 2 m/s across the slab seams and stop. Check full part count, tilt, progress, absence of fallback and native recovery. The original cart broke apart immediately after placement; the revised deck and elevated contact-step request completed the drive with all 13 parts intact. |
| `complex-cart-surface-snap` | With the integration config including `ooo-electrics`, create Hunter in the native editor and face-snap real LED markers to its side and nose and spotlights to its bonnet and roof. Verify parent, snap kind and mount coordinates on the body surfaces. |
| `complex-cart-suspension-snap` | Load Hunter in the native editor, remove both rear running-gear groups, and stack steering-capable front corners, motors and wheels onto the two vacant sockets. Check the final part tree, connector orientation, and the 480.8 mm wheel-centre offsets. |
| `quick-vessel-switch` | Use the dropdown and its keyboard filter to add fleet carts and a test rover outside the list. Follow an unchecked vessel by clicking its name with the shortcut toggle on and off. Exercise both native bracket shortcuts, live removal, and stock behavior when disabled. Hide the HUD column with its picker filter focused, cycle while hidden, open the separate Mods window, and restore the shared list. |
| `complex-render-diagnostics` | Check live KSA timings and submitted scene work, click Capture, compare hidden layers, switch between orbit and free-flight capture, and verify the HUD and cleanup. |
| `complex-admin-lights` | Move the camera between the Admin interior and outside after dark. Check light counts on the first frame and after fades in each direction. |
| `complex-proving` | Compares the original terrain samples within 5 cm and all 32 new R16 prediction samples within 1 mm, probes new and clear static geometry, and captures the course. |
| `complex-proving-bands` | Drives both a clear approach and completely over a representative embedded rock in each of the ten strips with a native Dune Runner launched from Jazzy. Checks real wheel contact, final wheel clearance, travel, intact parts, solver faults and fallbacks. |
| `complex-proving-driveovers` | Drives Hauler and Scout fully over selected flat and rounded embedded caps and records contact and subsequent wheel clearance. |
| `complex-proving-density-driveovers` | Drives Dune Runner and Scout fully across four additional flat, broad, low rounded and small rounded stones in the 140-rock strip layout, preserving parts and ending with the wheels clear. |
| `complex-proving-gaps` | Drives Hauler and Scout through wider rock gaps on the south rise and north and east crests and gently steers beyond the south rise opening. Checks wheel clearance and intact parts. |
| `complex-proving-entry` | Drives small-wheeled Scout from the terrain across both eased runway entrances. |
| `complex-proving-stunts` | Drives Dune Runner and Hauler from both run-ups through the ramp into actual flight, landing, braking and a second drive. |
| `complex-proving-launch` | Launches a Dune Runner at Jazzy Rover Proving Grounds with the crawler occupied, drives 6 m from the spawn and crosses an embedded boulder on the inner spur. Checks wheel contact with the rock. |
| `complex-jazzy-gate` | Board a golf cart, drive the final stretch of the cart spur under the gateway and verify that the passenger reaches the other side upright and without a physics fallback. |
| `complex-proving-hauler` | Blocks an editor launch onto an existing Plank and keeps it intact. After the Plank is moved, launches Hauler and checks six loaded wheels, all 21 parts and an 8 m drive. |
| `proving-fleet` | One simultaneous Moon Buggy, Hauler and Dune Runner drive on the slab, bumps and climb with all three plaza carts present. See [Proving grounds stress drives](#proving-grounds-stress-drives) for repetitions and contact tests. |
| `complex-save` | Fixtures `tests/game/mods/complex-testmod` and `-broken` (deployed by `ksa-agent.json`): one file added, two skipped by name; the hut's sign opens by action from outside and is hidden by its wall from inside; saved with the Rocket rolling out and the dish aimed, loaded after moving both: platform rolling from its distance with the rocket held, dish where it was, arrives at the pad |
| `complex-switch` | The whole complex off and on: no site, no unused carts, then three carts in their plaza bays again. |
| `rover-physics-tuning` | Click all three live tuning sliders and verify their values reach a Moon Buggy on Earth. Drive a turn, switch to the Moon profile, close and reopen the window, then reset Earth and verify the solver defaults. |
| `ready-made-launch-names` | Launch the six renamed bundled designs using the default name from each save. |
| `rover-cameras` | Open rover cameras from the HUD and test the image, footer view cycling, drag, resize, shared capacity and lease cleanup. |
| `rover-car-controls` | Verify Sticky holds speed, Car coasts when W/S are released and still steers and brakes, and custom modes survive saving. |
| `rover-crab-assist` | Hold the mirrored HUD buttons for controlled diagonal creep, verify that ordinary driving is suspended, and cancel on release, loss of the HUD, or loss of steering. |
| `rover-editor-catalogue` | Use the low profile at 1920×1080 with interface scale 100, HUD scale 50 and default key bindings. Start with an empty editor. Pick 13 parts in the catalogue and use the mouse to snap three stock truss cubes, four hub motors, four spring wheels, a battery and a core together. Name and launch TrussBug, then use W, S and the HUD brake. |
| `rover-editor-four` | At 1920x1080 with 50% HUD scale, pick a Wishbone Corner from the catalogue. Build a 16-part four-wheel rover with a stock spotlight in the empty editor, launch it at the proving grounds, accelerate, turn and brake. |
| `rover-editor-six` | Start in Build New Vehicle with zero parts. Build a six-wheel rover on a stock strut cube, launch at the proving grounds and drive with W, D and the HUD brake. |
| `rover-hotkeys` | Open the rover control and status guide from the driving HUD, keep driving with it open, open Rover settings, and close the guide from both controls. |
| `rover-hud-drive-mode` | Click the upper power button and the lower Sticky/Car mode button in both directions, verify their respective positions and scale, and photograph both drive modes and coasting. |
| `rover-hud-scale` | Resize both rover HUDs by mouse drag, verify TELEM still expands, and restore the original scale by right-click. |
| `rover-native-recovery-fallback` | Test build with RECOVERY_TEST. Keep injecting bad readbacks, confirm KSA pauses and offers rover recovery, then resume in the same session. |
| `rover-native-shared-recovery` | Test build with RECOVERY_TEST. Bad stock and rover readbacks in a shared bubble pause the game and leave both vessels intact after the popup is confirmed. |
| `rover-telemetry` | Open TELEM, measure wheel torque and ground push, hover the matching wheel in its diagram, tile and SETTINGS, and close TELEM. |
| `rover-wheel-configurations` | Drive front, rear and all-wheel steering configurations, mix drive modes and torque caps on four and six wheels, and reload custom settings. |
| `rover-wheel-controls` | Use the stock wheel and motor context menus and the TELEM SETTINGS panel to edit the same physical wheel. |
| `rover-wheel-editor` | Change one wheel through the editor's part window, undo and redo both a switch and a slider, then fly a saved copy. |
| `shared-camera-layout` | Use the real site and rover pickers, verify their shared slot and layout counts, manually resize and overlap feeds, arrange from the rover picker and reset from the site picker. |

# Shot lists

| List | Shows |
|---|---|
| `complex-survey` | The launch complex's site candidates: a Surveyor rover at the centre of each candidate's flat disc, from kitten height to the north and south and from 1.4 km. Look for the ground cover (it was pine forest on grass) and the light |
| `complex` | The launch complex's fixed views, kept until the project ends: from the air (south-east, pad side), plaza toward Mission Control, the VAB door, reception, Mission Control toward the pad, the gallery over the platform, Science Center, Astronaut Hall, pad and trench, dish, at 12.5 h local solar time; the whole site at dusk (17.2 h) and night (21 h). Cameras by site coordinates or scene places (`complex.camera`), time by `complex.sun`, so they follow the layout. Look for glass that reads as glass, shadows under the frames, lit rooms at dusk |
| `complex-night` | The site by night (integration.md, "Lights"): lights sent and frame time at noon outdoors and in reception with lights on and off, the plaza and the site at dusk (17 h), then at 21 h the plaza at outdoor gains 0.3 to 2.4 and the reception steps at indoor gains 0.3 and 1.2 (defaults 0.6), frame time on the plaza on and off, the road to the pad, the pad with a rocket, the VAB door, the reception steps, the site from 400 m and 1.5 km. Look for warm pools that just touch, no burnt-out spots, faces readable, dark fields |
| `complex-art` | The art pass views (art.md, "Judging"): by day (12.5 h) the site from the air, plaza, carts in their bays, VAB floor, atrium, Mission Control, Science Center, Astronaut Hall, crew quarters, pad from above and on its deck, railway, engine site and asphalt up close; at dusk (17.6 h) plaza, atrium, VAB and site; at night (21 h) the VAB floor, crown and door, Mission Control's steps and back, atrium, control room, Astronaut Hall outside and in, Science Center, carts, the pad from across the field and the site from 400 m (36 shots, about 4 minutes). Look for surfaces that do not repeat or shimmer, light wear, lamps without white blobs, rooms readable at dusk |
| `complex-branding` | Check the atrium from the entrance and close up. The official navy/porcelain/brass FAREWELL seal reads upright and the three brass orbits pass behind it. Check the raised rectangular reception panel and centered plaque, wordmark totem header and simplified direction plaques, the unbroken plaza seal and its clear circular surround, VAB lettering, OWW LC-1, engine site and crew hall with the [facility signs](complex/design.md#facility-signs). `complex-visit` checks the OWW console signature. |
| `complex-memorial` | Check the ivory Simon’s Shed lettering with its individual navy backings and night lighting from the front and an angle, the stacked OWW / SPACEPORT lettering on the dome's left shoulder in context and close up, and the Jazzy gateway's raised gold foil letters (including the wrinkle normals and ivory outline) in matched daylight and night views. Check the ROVER PROVING GROUNDS subtitle and ivory post accents from player height. Review the Shed road plate, Jazzy junction plate and course map. `complex-proving-launch` checks the renamed native launch site and its placement. |
| `complex-oww-dome` | Nine matched captures of the curved Mission Control OWW / SPACEPORT sign, with matched row widths and the last W's ascending arrow, from the plaza, face-on and oblique, at 09:30, 17:12 and 22:00 local solar time. |
| `complex-jazzy-lighting` | Matched views of the whole gateway and the foil letters at local solar times 07:42, 10:30, 14:00, 17:00 and 22:00. The native foil highlights change with sun direction and the letter outlines illuminate in darkness. |
| `complex-catman` | Matched close and contextual views of the seven approved equipment locations, including the two crane hoists, crawler cabinet and locomotive, Science Center machinery, proving-ground clock and workshop, centrifuge and Mission Control equipment. The crawler is photographed at the VAB and LC-1, with the same plates following its pose. |
| `complex-roverlab` | Thirteen Science Center views from the entrance, in front of the open stands and at both workbenches. List ooo-launch-complex before OutOfOptions and check for zero missing objects. Inspect the wheel tread and spokes, suspension links and spring, both core sizes and the sign in morning, afternoon and night lighting. All 13 native 1920 × 1080 views and three culling diagnostics passed with zero missing objects. The original OutOfOptions display models drew 58,156, 42,996 and zero triangles at approximately 6, 20 and 31 m, with zero shadow submissions. All eight walks and the craft clearance check passed with the original 7,498 colliders. |
| `complex-daishi` | VAB detail, kitten-height and locomotive context of the 300 mm pencil tribute on the Admin-facing side of locomotive 02. The opposite engine and inward-facing door are controls. The empty platform rolls live through the curve and arrives at LC-1, with the distance and deck pose recorded for each view. LC-1 detail and context are repeated at night. |
| `complex-admin-polish` | Matched daylight and night views of the grand staircase landings, lounge sofas, office cubicles, Mission Control seating and the viewing gallery. Nearby viewpoints exercise the surfaces as the camera moves. |
| `complex-mission-dome` | [Observation bay and glazing](#mission-control-observation-bay) from five deck positions, a close look at LC-1, the original pad camera, plaza, VAB, Science Center, Astronaut Hall and all four shells from the air. |
| `complex-asset-perf` | Matched visual and performance samples at 11 fixed views. Launch with `--profile perf`. Pauses at solar hour 12.5 and records two 220-frame uncapped windows and two 180-frame GPU samples at each view. Then releases the camera and restores 1x. |
| `complex-hotspots` | [Hotspot survey](#launch-complex-hotspot-survey) of 35 day and six night views, with two 220-frame uncapped windows, two 180-frame GPU samples and detailed static submissions per camera. Covers Mission Control from entry to gallery, plaza and carts, VAB, railway, pad, dish, proving grounds, engines, labs and crew areas. |
| `complex-hotspot-closeups` | Same measurements at 20 views at 16.2 h. Check foliage, parked carts, seats and desks, the platform, fence, boulders, Parkes truss and long shadows. |
| `complex-hotspot-layers` | Five held midday views. Compare offscreen caster filtering, shadows, lights and the total site rendering contribution with bracketed full draws. |
| `complex-shadow-cascades` | Compares site-wide and per-cascade shadow culling at eleven midday and late-afternoon views. Captures matched images, native GPU timing, frame timing and submitted caster counts in the `perf` profile. |
| `complex-shadow-resize` | The site's sun shadows at the cascade map sizes 4096, 512, 1024 and back, from the plaza, the air and beside LC-1: they stay in place and only get softer. Since KSA 2026.12.16.6121 the game resizes the map in place. Use the `high` profile. |
| `complex-mcdeans` | Shows the McDEANS stand in the plaza, the six stock packages in the recessed well, and matched daytime and nighttime views of the marquee. |
| `complex-cart-liveries` | The plaza row from the parking sign side, then the three carts posed in the plaza at 14.3 h. Check the bay order, names, race numbers, OWW sidewall and FAREWELL seal hub, tread, front springs, rear lamps and the seated kitten's helmet and feet. |
| `complex-uv` | Daylight views along the grand stair nosings, VAB grating and oak bench edges. |
| `complex-vab-night` | The VAB and the domes by night (docs/complex/integration.md, "Lights"): at 21 h the VAB floor (frame time with lights on and off), the gallery, the crown from the floor, the VAB from inside Mission Control's glass, Mission Control's steps, the VAB door from outside, Astronaut Hall from outside, the pad from across the field, the site from 400 m and the VAB from 1 km. Look for the egg's white steel washed from its foot and fading toward the crown, no burnt-out lamps, the egg reading as a lantern from afar. |

# In the editor

The following scenarios start with an empty editor, add one part at a time, launch the new assembly at the Earth proving
grounds, and drive and brake it. They check wheel contacts and rover physics faults in flight, steering on the suspended
builds, and reversing on the direct-mounted build.

| Scenario | Assembly | Editor interaction |
|---|---|---|
| [`rover-editor-four`](../tests/game/scenarios/rover-editor-four.json) | Mod chassis, four wishbone corners, hub motors and wheels, plus a stock spotlight | Catalogue click and native snap placement assisted by `editor.place` |
| [`rover-editor-six`](../tests/game/scenarios/rover-editor-six.json) | Stock structural strut cube, paired rocker-bogies and six driven Chevron wheels | Native snap placement assisted by `editor.place` |
| [`rover-editor-catalogue`](../tests/game/scenarios/rover-editor-catalogue.json) | Stock truss cubes with direct-mounted hub motors and four Spring wheels | Catalogue and canvas mouse events, editor rotation keys, and the editor launch button |

On 2026-12-17, all 130 four-wheel, 127 six-wheel, and 428 catalogue scenario steps passed in KSA. The suspended builds
traveled 10.2 m and 8.1 m. TrussBug traveled 14.8 m forward and 14.9 m in reverse. All three stopped with every wheel in contact.

`editor.place` supplies the camera and cursor position for KSA's snap preview, then accepts that preview through the
editor's drop action. The catalogue scenario sends mouse and key events through the game, including the editor's camera
controls. Use the viewport size and HUD scale in each scenario description so the catalogue clicks land on the correct icons.
Pass the scenario name to `ksa-agent run` with both OutOfOptions and ooo-launch-complex and a prepared instance, as in [Run in KSA](#run-in-ksa).
For a windowed `low` session, use `call window.set width=1920 height=1080` before the catalogue run.

`complex-editor` covers the VAB room and OutOfOptions' `window` covers loading the ready-made rovers. The broader manual catalogue
check on 2026-12-15 found icons for every rover part family and checked attachment to the mod chassis and stock tank, panel
and strut parts.

Things to know for the next one:

* The game can stop with `Collection was modified` in `SequencePerformanceList.Compute` (seen twice on 2026-12-16, opening the
  editor on a craft just after `vehicle.spawn`). It is the game's own: a worker walks the craft's parts while the main thread
  opens the editor (`Program.cs`, `_sequencePerformanceJob`); none of our code is in the stack. Launch again and run the rest.
* The VAB in the editor (`complex-editor`) is pictured the same way; `ksa-agent` shots are refused there. It always shows night, lit by
  the hall's lamps (`VabRoom.PutSunUnderFloor`), so the hour at the site does not matter.
* Two things that ruined whole runs: a second game on the PC, and `complex.sun` still running its fast time when the next scenario
  begins (now any `time.set` ends it, and `running` says so). `ksa-agent.json` holds the idle rate at 30 frames a second, because a
  sleeping step otherwise drops to 4 and physics with it.
* The game takes no pictures in the editor; grab the window with Win32 `PrintWindow` (flag 3) from a DPI-aware process, or
  the picture comes out at a quarter size.
* The editor camera ignores `camera.orbit`; set `KSA.Program.MainViewport.GetCamera().Following.OrbitView.DistancePower`
  (metres for a 1 m target) and `.Elevation` (radians) with `reflect.set`.
* Picking a part is a press and a release over its icon; it then follows the pointer and a press and release over a part
  attaches it. The first part of an empty craft needs one more press and release before it lets go of the pointer; a press
  over the picker while a part is held drops it in the bin.
* A chassis has only node connectors, so it attaches to nodes (a tank's end) and not to faces.

With all three mods installed, `cart-surface-attach` passed all 21 steps: a Out of Power Systems button can attach on each
cart roof through its existing PhysicsCollider. The shared-gear transfer also passed all 103 `complex-carts` steps.
