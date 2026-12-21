---
type: Guide
title: Launch complex render diagnostics
description: Use the in-game frame meter, mesh counts and held-view comparisons to find costly views in the launch complex.
tags: [ooo-launch-complex, launch-complex, rendering, profiling]
status: maintained
---

# Render Diagnostics

Open **Site Controls > Advanced settings > Render Diagnostics** while visiting the complex. **Show live HUD** opens a compact display that leaves walking and
camera input available. Close the main window to walk with just the HUD. Reopen the menu item to change or hide it.

| Reading | What it measures |
|---|---|
| Frame interval | Elapsed time between game interface frames, including waits and the frame cap. The plot shows the most recent intervals. |
| Main CPU and whole GPU | KSA's completed CPU and Vulkan timestamp frames. Median is the typical recent frame. P95 shows the slower end. |
| Opaque, blended, shadows, clutter and depth pre-pass | KSA GPU pass durations, including stock rendering. The blended timer also covers static decals and water. Passes can overlap or nest. |
| Camera triangles and batches | The complex's static triangle-list indices divided by three, counted per submitted model instance. A batch is an indirect command for a shared model. |
| Offscreen casters and cascade triangles | Extra geometry submitted outside the camera frustum, plus actual shadow triangles submitted across cascades after culling. A triangle can appear in several cascades. |
| Textures | Unique allocated images referenced by the submitted static draws. These are allocation sizes, including the loaded mip chain. Texture traffic and cache misses require GPU tooling. |

Rank by **zone** to find the busiest area or by **model** to identify an individual asset. Either table can rank by shadow triangles.
Hover a row name to see how many static batches it references. A batch shared by several zones appears in each of those zones.
Submission counts include geometry that the GPU may clip or depth-test away, so compare pass times before using a count to decide
which model to change. Counts describe the complex's static renderer. Carts, craft, KSA terrain, and the rest of the game also run in
the whole-frame timings.

KSA writes one indexed indirect command per submitted model key with an instance count, then submits the commands
together for each render bucket. Reusing a key shares the mesh and command. Every visible instance still processes its
vertices, and shadow cascades can process it again. A large triangle count on a compact prop can therefore suggest
shorter ranges or a cheaper mesh, while a large offscreen count can point to overly broad piece or shadow bounds.
Texture allocation totals describe memory pressure. The timings show whether a change also affects the GPU pass.

## Compare the same view

1. Choose **Capture this view** in orbit or free-flight view. It holds the camera pose and pauses simulation so the sun and scene stay still.
2. After the baseline appears, hide glass, site shadows, site lights, or a submitted zone. Toggle one item at a time when attributing a change.
   A hidden zone suppresses its static geometry. The separate light switch controls the complex's lights. Colliders stay active.
3. Read the median deltas when the new samples settle. **Copy report** copies timings, capture coordinates, triangle totals, textures,
   and the largest model contributors. **Release view** restores the camera and the prior clock speed.

The overlay samples timing and draw lists about four times a second. It derives main CPU and GPU times from KSA's profiler histories.
The site CPU figure excludes frames on which the diagnostic collects draw details. The GPU pass readings cover the game's renderer,
so compare the same camera and graphics settings when deciding whether an asset change helped.

The [hotspot survey](../game-tests.md#launch-complex-hotspot-survey) repeats fixed camera positions during the day and at
night and records model and zone rows, paired views, and held-camera layer timings. The harness also exercises live
sampling, the capture and comparison controls, and restoration on close.

## Further optimization candidates

Turning off the complex's static drawing and lights in five held views saved a mean 0.46 ms on a 3.83 ms GPU frame.
The remaining frame still rendered stock terrain and clutter. The test estimates net scene cost on this profile,
including changes in occlusion behind buildings. It gives the scale of the gains available from art alone.

| Candidate | Visible change | Measured cost or estimated reduction |
|---|---|---|
| Cull individual shadow instances within high-repeat model keys | None expected if the individual bounds conservatively cover each caster. Keep the shared mesh and submit a narrower range only when it saves enough work. | Reconstructed the 2048-pixel stock cascade projections from 40 held views. Trimming approximately seven partial batches and skipping seven empty ones per view could remove about 89,000 shadow triangles per view. This is a submission estimate. The extra CPU and draw-command cost needs a same-build timing comparison. |
| Add a distance LOD for parked carts and the crawler | Fine tread blocks, the exposed springs, ladder rungs and small fittings would simplify at distance. Up-close models, livery names and principal silhouettes would stay. | A cart LOD with 60% fewer triangles would skip about 27,000 camera triangles from Mission Control if all five shown carts qualified. Halving the platform mesh would skip up to 12,000 triangles in the camera pass and about 49,000 across cascades on the VAB floor. The timing gain remains unmeasured. |
| Reduce the dome glass shading at distance | Distant panes would lose some of their reflections and fine surface marks. Keep the glass tint and structural net. | At the Admin entrance and in Mission Control, suppressing all glass cut the blended pass by about 0.20 ms. A simpler glass shader would retain some of that cost. |
