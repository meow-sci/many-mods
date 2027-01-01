---
type: Engineering
description: Cable bending, vehicle contacts, clip travel and measured costs on the pinned KSA build.
---
# Cable contact

## Design

The sleeve uses a short particle chain. The [position-based dynamics survey](https://animation.rwth-aachen.de/media/papers/2017-EG-CourseNotes.pdf) covers alternating distance and bending constraints. [Müller, Kim and Chentanez](https://matthias-research.github.io/pages/publications/FTLHairFur.pdf) describe one-way strand projection. Both ends of this line move, so it alternates pass direction and uses three-point curvature corrections. The independent BEPU limit keeps the vessel load independent of tessellation. The 90 Hz step is capped at 0.1 s of catch-up. The host motion test's accumulated squared second differences fell from 25.5 to 19.2 at default rigidity.

The game shifts and replaces BEPU compound data while solver workers run. HullIndex caches assembly-space collider poses on the main thread, shares immutable plane sets by template and rebuilds on part state replacement. One slice of the pose list is checked per dispatch. A changed pose refits the bounds from the leaves up. The flat binary tree uses a skip index so an entire non-overlapping subtree costs one bounds test. A whole-vessel rotation only changes the frame used to query the tree.

Each narrow test clips the finite segment against convex half-spaces, following [Fast Ray–Convex Polyhedron Intersection](https://www.sciencedirect.com/science/chapter/edited-volume/abs/pii/B9780080507545500530). This catches thin struts between cable samples. Box and hull faces come from KSA templates. Cylinders use 24 circumscribed sides. Spheres and capsules add tangent rings. See the [BEPU performance guidance](https://docs.bepuphysics.com/PerformanceTips.html) on collision complexity. No per-segment physics bodies, per-frame mesh cooking or GPU readbacks are required.

Quick Connect uses zero skin and skips each endpoint rail. Cable contact uses a 21 mm clearance for the 12 mm radius spline. Slack edges resolve against a separating face twice per simulated step. The correction removes inward velocity. An independent, bounded path search splits an obstructed chord at its entry and exit, lifts it over a side face, then skips redundant corners. At most ten intermediate points survive. Taut samples include each corner. A bend on an endpoint vessel moves the virtual load point to its last contact and subtracts the intervening length from the free span. A transient allowance takes up newly discovered excess detour at reel speed. Direct outward motion still hits the spring. See [known limits](known-issues.md).

The loaded clip approaches the projected outgoing tangent along local Y and stops 62 mm short of either bar end. This leaves clearance for the brackets, ferrules and gate. A slack clip stays where it stopped. The target reel interval is 0.5 to 50 m. Payout is 5 m/s and retrieval 1.5 m/s. Four links use eight temporary constraints. Incompatible lengths on diverging vessels can impose extreme loads.

## Recovery at a seam

Moving a whole edge by the greater of its two penetration depths displaced the clear end as well. At adjoining hulls the second contact could also push a shared node back into the first. Keep both face depths, move just the intruding free nodes to the surface plus 2 mm and remove inward velocity from their Verlet history. Recheck affected edges in a bit mask for at most four passes. For opposing normals, check the same solid for a compatible exit face within one edge length or 0.5 m of the original depth, whichever allowance is larger. Pins stay fixed. Clear chains skip this work.

Before recovery, 55 of 100 static box seams still intersected the cable after projection. The 40-ring drawn path intersected 80. HostChecks now exercises 100 box and 100 faceted tank seams, both within one vessel and across two. All cleared the 12 mm test radius in one projection including the 20- and 40-ring paths. This cannot guarantee clearance for every spline or impossible pin arrangement.

## Batching

Prepare the route, slide, reel and native limits in dispatch order. A queue groups four independent slack sleeves on the same fixed-step count. Each Vector128 lane solves a different sleeve, preserving the serial order of every bend, bond and collision. Taut lines, partial groups and unsupported hosts use the existing scalar path. Each line retains its own frame scratch. Worker constraints and their lifetime are unchanged.

For each projection, transform 25 points into each candidate hull frame once. Traverse the flat tree with the expanded bounds of four adjacent edges (see [coherent BVH traversal](https://graphics.stanford.edu/~boulos/papers/togbvh.pdf)). At overlapping leaves, mark individual candidate edges. Resolve the union mask in cable order using the original narrow test and recheck the next edge after a hit. No candidate list truncation or temporal reuse across moving frames.

## Sweep sampling

For the sleeve and D spine, SleeveSampler evaluates independent samples of the centripetal Catmull–Rom curve in [SIMD lanes](https://learn.microsoft.com/en-us/dotnet/standard/simd). Each span still has 16 intervals. Chord lengths use the same arithmetic, then a serial prefix sum and the same arc targets as KSA. The [double reflection frame](https://i.cs.hku.hk/GraphicsGroup/publications/pdf/Computation%20of%20rotation%20minimizing%20frames.pdf) stays serial too. A collapsed cross product chooses a fresh orthogonal axis if the stock normalization would divide by zero. Two-point gates and unsupported vector widths use SplineCurve.BuildSamples. Draw reuses the last source and destination transforms only within a single viewport pass.

HostChecks compares the seven scalar position and orientation fields against the pinned game for 3,000 seeded curves, including repeated points, zero spans and large offsets. The timing pair covers the four near sleeves and four D curves, excluding gates, draw submission and the GPU. Check this comparison whenever changing KSA pins.

## Measurements

Run HostChecks in Release, with tiered compilation disabled by the test project. The fixture warms 100 batches, then measures 2,000 per case with Stopwatch and current-thread allocation counters. The sparse synthetic station uses rotated boxes and a central obstacle in the wrapped and slack cases. These timings exclude cold tree construction, native physics and rendering. Times below are microseconds per batch, median / 95th percentile, from a local run on 2027-01-01.

| Solids | Four taut clear | Four wrapped | Four slack | 64 visibility segments |
|---:|---:|---:|---:|---:|
| 1 | 0.30 / 0.40 | 1.50 / 1.60 | 23.40 / 24.00 | 2.60 / 5.40 |
| 64 | 0.50 / 0.60 | 3.80 / 3.90 | 25.10 / 31.20 | 3.90 / 4.00 |
| 1,024 | 0.30 / 0.30 | 2.20 / 2.30 | 26.80 / 32.90 | 4.20 / 4.30 |
| 4,096 | 0.30 / 0.40 | 2.40 / 2.50 | 28.50 / 50.90 | 4.60 / 4.60 |

All measured batches allocated zero managed bytes. The fixed-seed regression checks a 6 mm tilted obstruction, 500 rotated boxes and 500 faceted cylinders. All 1,000 taut crossings and the following 30,000 slack frames cleared the 12 mm test radius. This measures simulated segments, not the interpolated pixels.

During development in KSA 2026.12.16.6121 with the low profile, Quick Connect on eight truss rails showed four, hid four and averaged 0.0356 ms for Map including 0.0229 ms in Sight across 52 frames. On the final build a 65-frame capture with four lines to the rear rails averaged 0.1229 ms for Step, including 0.1145 ms in Contacts. Sweeps took 0.0950 ms and the four-line HUD took 0.0494 ms, for a total of 0.2673 ms across those three main-thread rows. The four submissions used 3,736 triangles in that view. These rows reported zero managed bytes per frame. Earlier cold runs included about 1 KB of setup in Step. CPU rows do not isolate worker physics. GPU rows remain shared across the scene. Use lifeline.profiler to repeat the measurement.
