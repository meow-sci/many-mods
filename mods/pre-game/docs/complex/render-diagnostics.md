---
type: Guide
title: Launch complex render diagnostics
description: Use the in-game frame meter, mesh counts and held-view comparisons to find costly views in the launch complex.
tags: [pre-game, launch-complex, rendering, profiling]
status: maintained
---

# Render Diagnostics

Open **Mods > Render Diagnostics** while visiting the complex. **Show live HUD** opens a compact display that leaves walking and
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

## Compare the same view

1. Choose **Capture this view** in orbit or free-flight view. It holds the camera pose and pauses simulation so the sun and scene stay still.
2. After the baseline appears, hide glass, site shadows, site lights, or a submitted zone. Toggle one item at a time when attributing a change.
   A hidden zone suppresses its static geometry. The separate light switch controls the complex's lights. Colliders stay active.
3. Read the median deltas when the new samples settle. **Copy report** copies timings, capture coordinates, triangle totals, textures,
   and the largest model contributors. **Release view** restores the camera and the prior clock speed.

The overlay samples timing and draw lists about four times a second. It derives main CPU and GPU times from KSA's profiler histories.
The site CPU figure excludes frames on which the diagnostic collects draw details. The GPU pass readings cover the game's renderer,
so compare the same camera and graphics settings when deciding whether an asset change helped.

The [harness scenario](../game-tests.md) exercises live sampling, the capture and comparison controls, and restoration on close.
