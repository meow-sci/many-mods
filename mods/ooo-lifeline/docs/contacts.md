---
type: Engineering
description: Cable bending, vehicle contacts, clip travel and measured costs on the pinned KSA build.
---
# Cable contact

## Orbital coasting experiment

At a requested speed of at least 600×, the worker can replace a constrained substep of at least 0.1 seconds with KSA's unconstrained integration. It leaves the normal dispatch, bubble membership, modules, clock, orbit refresh and saves intact. The time-consuming part of a long coast was repeatedly installing two BEPU distance limits per link at 60 Hz. This change avoids entering that loop for eligible substeps.

Only one linked pair is eligible per bubble. Up to two other idle bodies can coast independently after a pairwise clearance test. Check current bounding spheres, relative speed and KSA's tidal acceleration bound against the duration of the substep. Reject contact constraints, control inputs, thrust, atmosphere, a pending orbital transition, active reels, rapid motion or a stretched line. The next substep always rechecks eligibility.

For clear slack, the travel estimate includes the speed of both rotating attachments and a 2 cm reserve. If any line could tighten, its route bends or hull clearance could run out, keep the pair together. Compute their new mass-weighted centre and velocity from the stock free step. Rotate their original relative displacement and both orientations by the same angle using the angular velocity given by the cross product of displacement and relative velocity divided by squared separation. Give each body its share of the corresponding tangential velocity. This preserves all attachment distances together, including offset anchors on differently oriented bodies. It discards radial motion and independent spin. It does not attempt to simulate every oscillation or impact during a long coast.

See [orbital warp tests](game-tests.md#orbital-warp) for timing and recovery checks.

## Current four-line sample

With four EVA clips, the pack fitting, capsule queries and 4,976 spline triangles, the late perf window on KSA 2026.12.16.6121 recorded 299 frames. Step averaged 0.0769 ms, Sweeps 0.0592 ms and Map 0.0350 ms. Those rows sum to 0.1711 ms. All six Lifeline CPU rows reported zero managed bytes per frame. Contacts and Sight are nested. These numbers exclude worker physics, the part renderer and GPU passes. The four occupied clips also suppress target searches. Older measurements below used only a single carabiner per line.

## Design

The sleeve uses a short particle chain. The [position-based dynamics survey](https://animation.rwth-aachen.de/media/papers/2017-EG-CourseNotes.pdf) covers alternating distance and bending constraints. [Müller, Kim and Chentanez](https://matthias-research.github.io/pages/publications/FTLHairFur.pdf) describe one-way strand projection. Both ends of this line move, so it alternates pass direction and uses three-point curvature corrections. The independent BEPU limit keeps the vessel load independent of tessellation. The 90 Hz step is capped at 0.1 s of catch-up. The host motion test's accumulated squared second differences fell from 59.6 to 22.3 at default rigidity.

The game shifts and replaces BEPU compound data while solver workers run. HullIndex caches assembly-space collider poses on the main thread, shares immutable plane sets by template and rebuilds on part state replacement. One slice of the pose list is checked per dispatch. A changed pose refits the bounds from the leaves up. The flat binary tree uses a skip index so an entire non-overlapping subtree costs one bounds test. A whole-vessel rotation only changes the frame used to query the tree.

Each narrow test clips the finite segment against convex half-spaces, following [Fast Ray–Convex Polyhedron Intersection](https://www.sciencedirect.com/science/chapter/edited-volume/abs/pii/B9780080507545500530). This catches thin struts between cable samples. Box and hull faces come from KSA templates. Cylinders use 24 circumscribed sides. Spheres and capsules add tangent rings. See the [BEPU performance guidance](https://docs.bepuphysics.com/PerformanceTips.html) on collision complexity. No per-segment physics bodies, per-frame mesh cooking or GPU readbacks are required.

Quick Connect uses zero skin and skips each endpoint rail. Cable contact uses a 21 mm clearance for the 12 mm radius spline. Slack edges resolve against a separating face twice per simulated step. The correction removes inward velocity. An independent, bounded path search splits an obstructed chord at its entry and exit, lifts it over a side face, then skips redundant corners. At most ten intermediate points survive. Taut samples include each corner. A bend on an endpoint vessel moves the virtual load point to its last contact and subtracts the intervening length from the free span. A transient allowance takes up newly discovered excess detour at reel speed. Direct outward motion still hits the spring. See [known limits](known-issues.md).

The loaded clip approaches the projected outgoing tangent along local Y and stops 62 mm short of either bar end. This leaves clearance for the brackets, ferrules and gate. A slack clip stays where it stopped. The target reel interval is 0.5 to 50 m. A moving target can extend that ceiling for a spool recast. The suit capsule participates in the contact query at either end. Spool targeting skips only the intended suit’s capsule when testing sight to its ring. Payout is 5 m/s and retrieval 1.5 m/s. Four links use eight temporary constraints. Incompatible lengths on diverging vessels can impose extreme loads.

## Sleeve motion and friction

The playtest solver mixed the already advanced left neighbour with the old right neighbour. A 5 m sleeve with pins fixed 3 m apart developed a travelling wave even without a collision or any player input. Use old positions on both sides during prediction and alternate the two bending passes. The scalar path reads the previous point just saved in Verlet history. The SIMD path carries the same point in a register. Rigidity scales both smoothing and bend resistance. Internal damping remains at the loose end of the slider. The endpoint spring and hard stop are unchanged.

An obstacle crossing the straight chord of a loose line no longer resets the entire sleeve onto the shortest path. A loaded line still takes that path. On release from tension the seed radius is limited to 15 mm to break symmetry without spawning a full-sized loop in one tick. The initial deployment still gets the original helix.

For the test with fixed pins, after two seconds of warmup the RMS speed over the last of five measured seconds fell from 15.275 m/s to below 0.001 m/s. The worst last-second RMS sample of 192 stationary ten-second trials was 0.0894 m/s. MotionChecks also covers moving the suit, introducing a hull across the chord, reel payout and release from tension. These are numerical stability checks. The model has no measured EVA line material parameters. [NASA's tether damping discussion](https://ntrs.nasa.gov/citations/19890055975) concerns long orbital tethers and motivates allowing internal dissipation in vacuum.

At each actual penetration, measure slip relative to the hull in the translating rail frame. Subtract common orbital velocity in double precision and include both hull spin and rail glide. For incoming relative displacement remove the normal component. Bound the tangential reduction by 0.32 times the larger of normal approach and up to 2 mm of overlap. Relative slip below 0.45 times that load stops. Separating points keep their velocity. These are gameplay coefficients. The model uses the friction cone principle from [Macklin et al.](https://mmacklin.com/uppfrta_preprint.pdf) in the velocity stored by Verlet history. It does not weld a point to a face. A moving hull can transfer energy to the massless sleeve. Only endpoint constraints transmit loads to BEPU bodies. Friction does not alter native vessel contact materials, attachment forces or the tension spring.

## Recovery at a seam

Moving a whole edge by the greater of its two penetration depths displaced the clear end as well. At adjoining hulls the second contact could also push a shared node back into the first. Keep both face depths, move just the intruding free nodes to the surface plus 2 mm and remove inward velocity from their Verlet history. Recheck affected edges in a bit mask for at most four passes. For opposing normals, check the same solid for a compatible exit face within one edge length or 0.5 m of the original depth, whichever allowance is larger. Pins stay fixed. Clear chains skip this work.

Before recovery, 55 of 100 static box seams still intersected the cable after projection. The 40-ring drawn path intersected 80. HostChecks now exercises 100 box and 100 faceted tank seams, both within one vessel and across two. All cleared the 12 mm test radius in one projection including the 20- and 40-ring paths. This cannot guarantee clearance for every spline or impossible pin arrangement.

## Batching

Prepare the route, slide, reel and native limits in dispatch order. The queue groups two to four independent slack sleeves with the same tick count even when they were attached at different times. Duplicate the first lane for unused SIMD slots and project each real sleeve once per contact pass. A lone sleeve and hosts without hardware acceleration take the scalar path. Both solvers carry the shared corrected point to the next bond and store it once both neighbours have been processed. The last forward correction and the first reverse correction both run at the far pin. The sequence of operations per sleeve, 90 Hz tick, eight passes, native worker constraints and their lifetime stay unchanged.

For each projection, transform 25 points into each hull frame. The flat tree groups four adjacent edges (see [coherent BVH traversal](https://graphics.stanford.edu/~boulos/papers/togbvh.pdf)). Each group keeps the first eight overlapping leaf indices in traversal order only when the entire list fits. This uses about 1.7 KiB of scratch per line for four hulls. Storage grows on first encountering more vessels. No KSA objects are retained in the cache.

As in [LAMMPS neighbour lists](https://docs.lammps.org/Developer_par_neigh.html), 8 cm of extra margin lets a moving query reuse a conservative candidate list. The margin applies solely to discovery. Every projection checks that the current skin-expanded bounds fit, then tests individual edges and ignores the appropriate rail. Refit and replacement both assign a new hull generation. Before resolving any edge, recheck its current bounds because a correction may have pushed it beyond the cached region. Overflow, an escaped edge or a generation mismatch during resolution falls back to ordinary traversal. Route and visibility casts always use the full tree.

## Sweep sampling

For the sleeve and D spine, SleeveSampler evaluates independent samples of the centripetal Catmull–Rom curve in [SIMD lanes](https://learn.microsoft.com/en-us/dotnet/standard/simd). Each span still has 16 intervals. Chord lengths use the same arithmetic, then a serial prefix sum and the same arc targets as KSA. The [double reflection frame](https://i.cs.hku.hk/GraphicsGroup/publications/pdf/Computation%20of%20rotation%20minimizing%20frames.pdf) stays serial too. A collapsed cross product chooses a fresh orthogonal axis if the stock normalization would divide by zero. Two-point gates and unsupported vector widths use SplineCurve.BuildSamples. Draw reuses the last source and destination transforms only within a single viewport pass.

HostChecks compares the seven scalar position and orientation fields against the pinned game for 3,000 seeded curves, including repeated points, zero spans and large offsets. The timing pair covers the four near sleeves and four D curves, excluding gates, draw submission and the GPU. Check this comparison whenever changing KSA pins.

## Physics comparison against 67d2e93d

Run the [paired and exhaustive comparisons](game-tests.md). The test loads the previous batch implementation from Git in a separate namespace. It warms both paths for 200 pairs and alternates timing order for 2,000 pairs. Each real line has its own scene scratch. Values below are median / p95 microseconds per **whole batch** in one local Release run. All measured pairs allocated zero managed bytes after warmup. Scene gathering, native solver work and rendering are outside this test.

| Host workload | 67d2e93d | Cached and grouped |
|---|---:|---:|
| 1 moving line at 60 Hz | 8.0 / 8.2 | 7.0 / 7.2 |
| 2 moving lines at 60 Hz | 12.7 / 17.1 | 7.5 / 11.4 |
| 3 moving lines at 60 Hz | 18.7 / 25.8 | 8.5 / 12.1 |
| 4 moving lines at 60 Hz | 11.4 / 19.2 | 9.8 / 16.9 |
| 4 at 30 Hz without nearby hulls | 7.8 / 12.2 | 7.3 / 11.2 |
| 4 at 30 Hz with 4,096 sparse boxes | 11.2 / 11.3 | 10.7 / 10.8 |
| 4 at 30 Hz with 2 hulls of 12 boxes | 17.7 / 26.9 | 15.1 / 23.3 |
| 4 at 30 Hz with 3 overlapping hulls of 256 boxes | 110.0 / 205.8 | 68.0 / 126.3 |
| 4 at 30 Hz with 5 overlapping hulls of 256 boxes | 243.1 / 569.5 | 117.6 / 277.4 |

The 60 Hz cases use two hulls of 12 boxes and a moving endpoint. The old four-line path already used SIMD. Moving from three to four previously made the isolated solve cheaper. With the new path the cost increases with each added line. In the two densest scenes the contact counts over warmup and measurement remained 205,873 and 219,034. Across 32,000 variable updates the nodes matched the previous revision and exhaustive scalar reference byte for byte. An additional 600 frames with rotations, teleports and replacements matched across 22,510 contacts. PacketChecks also exercises mixed tick counts, cache overflow, a changed hull pose and a correction outside the cached bounds.

### Matched game sessions

Run partial.json on the low profile with the profiler closed initially. The table gives cumulative rolling averages in milliseconds for the main-thread Lifeline.Step row in two fresh games at about 78 ms total frame time. The first window covered 180 or 181 frames. The next two covered the last 299 frames, so those windows include the preceding line count and transitions. The first session at about 3 ms total frame time was excluded because it advanced fewer cable ticks per frame. Do not compare these results directly to the earlier faster sessions below.

| Most recent count | 67d2e93d | Cached and grouped |
|---|---:|---:|
| 2 | 0.1138 | 0.0568 |
| 3 | 0.0971 | 0.0613 |
| 4 | 0.1092 | 0.0706 |

Both sessions ended with 3,736 triangles and similar numbers of native constraint installations (4,444 versus 4,429). The new Step row reported 0, 0.7 and 0.7 bytes per frame across the changing-count windows. Warmed host batches measured zero. The rolling game figures include setup and scheduling noise. Use the paired host tests above for steady per-count comparisons. Neither comparison isolates native worker time.

## Earlier paired measurements (67d2e93d)

HostChecks pairs 2,000 timed batches with alternating execution order after 200 warmups, four lines, three fixed ticks per 30 Hz update. These are isolated median microseconds per batch on the same computer on 2027-01-01. The playtest is e8869d4a. The exhaustive run uses the revised motion and contact code while testing every edge individually. Each column reports a local run and timing noise varies with machine load.

| Scene | Playtest | Revised | Revised with scalar exhaustive tests |
|---|---:|---:|---:|
| No hulls | 29.0 | 7.8 | 30.3 |
| Sparse hull, 4,096 boxes | 33.9 | 11.2 | 35.3 |
| Two hulls, 12 boxes each | 50.0 | 17.7 | 49.1 |
| Three overlapping hulls, 256 boxes each | 156.5 | 139.7 | 161.5 |
| Five overlapping hulls, 256 boxes each | 188.4 | 232.2 | 230.9 |

The revised trajectories intentionally differ from the playtest. In the five-hull stress case the two versions handled 168,546 and 219,034 contacts including warmup. With the same revised physics, testing all edges found exactly the same contacts and node positions as the accelerated path across 32,000 moving updates. The dense case loses the benefit of packet rejection. Switching automatically to individual casts after a busy projection did not reliably improve it. Keep the recovery passes. Compare measured timings again after changing the scene or hardware.

Four sleeves and four D spines went from 40.2 to 16.1 microseconds median in the paired host comparison. All measured host batches reported zero current-thread managed bytes after warmup. These tests exclude native worker solves, scene gathering, GPU and UI work.

## Four-line game profile

Run perf.json on the low profile with the profiler initially closed. These are averaged CPU milliseconds from fresh KSA 2026.12.16.6121 sessions. Each warm window contains 299 frames. The earlier short 0.2673 ms sample is sensitive to warmup and simulation rate.

| Window | Step | Sweeps | Map | Sum |
|---|---:|---:|---:|---:|
| Playtest after 15 s | 0.0608 | 0.0652 | 0.0290 | 0.1550 |
| Revised after 15 s | 0.0391 | 0.0313 | 0.0278 | 0.0982 |
| Playtest after 27 s | 0.0648 | 0.0625 | 0.0302 | 0.1575 |
| Revised after 27 s | 0.0389 | 0.0304 | 0.0277 | 0.0970 |

The same four rear rails were latched and the renderer submitted 3,736 triangles. The last revised window reported zero managed bytes per frame in each row. Final RMS sleeve speeds were below 0.012 m/s for all four lines. The benchmark fills every clip, so it excludes searching for free anchors. Contacts and Sight are nested. Worker physics, the shortcut and shared GPU passes are outside the sum. Timings vary with processor scheduling, warmup and simulation advance. These figures do not establish a frame-rate improvement or isolate the cost of friction.

## Earlier playtest measurements

Run HostChecks in Release, with tiered compilation disabled by the test project. The fixture warms 100 batches, then measures 2,000 per case with Stopwatch and current-thread allocation counters. The sparse synthetic station uses rotated boxes and a central obstacle in the wrapped and slack cases. These timings exclude cold tree construction, native physics and rendering. Times below are microseconds per batch, median / 95th percentile, from a local run on 2027-01-01.

| Solids | Four taut clear | Four wrapped | Four slack | 64 visibility segments |
|---:|---:|---:|---:|---:|
| 1 | 0.30 / 0.40 | 1.50 / 1.60 | 23.40 / 24.00 | 2.60 / 5.40 |
| 64 | 0.50 / 0.60 | 3.80 / 3.90 | 25.10 / 31.20 | 3.90 / 4.00 |
| 1,024 | 0.30 / 0.30 | 2.20 / 2.30 | 26.80 / 32.90 | 4.20 / 4.30 |
| 4,096 | 0.30 / 0.40 | 2.40 / 2.50 | 28.50 / 50.90 | 4.60 / 4.60 |

All measured batches allocated zero managed bytes. The fixed-seed regression checks a 6 mm tilted obstruction, 500 rotated boxes and 500 faceted cylinders. All 1,000 taut crossings and the following 30,000 slack frames cleared the 12 mm test radius. This measures simulated segments, not the interpolated pixels.

During development in KSA 2026.12.16.6121 with the low profile, Quick Connect on eight truss rails showed four, hid four and averaged 0.0356 ms for Map including 0.0229 ms in Sight across 52 frames. On the playtest build a 65-frame capture with four lines to the rear rails averaged 0.1229 ms for Step, including 0.1145 ms in Contacts. Sweeps took 0.0950 ms and the four-line HUD took 0.0494 ms, for a total of 0.2673 ms across those three main-thread rows. The four lines used 3,736 triangles in that view. These rows reported zero managed bytes per frame. Earlier cold runs included about 1 KB of setup in Step. CPU rows do not isolate worker physics. GPU rows remain shared across the scene. Use lifeline.profiler to repeat the measurement.
