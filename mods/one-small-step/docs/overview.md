---
type: Architecture
description: How a paw meets the ground, how marks age and how the renderer projects them.
---
# From animation to terrain

The main viewport's KittenEva.UpdateRenderData postfix reads the current left and right ankle and toe pose. The tracks are independent per renderable in a weak table. Plant thresholds in Foot use the stock walk, run and lunar variants. A trailing ankle rearms that leg. Movement below the stock idle threshold, jumping, rails, ladders, water and missing terrain contact are excluded. A 12 cm same-foot dead band rejects jitter.

Only a new plant samples the terrain. The assembly midpoint, centre-of-mass offset and rotations put the sole in celestial body-fixed coordinates. Three height queries locate the surface and its local slope. A large mismatch with the boot height rejects elevated platforms. Do not read solver terrain buffers here. KSA only populates its terrain mirror during debug rendering.

## Retention and wear

The count-limited ring uses one body ID, a double centre, two unit vectors and a signed one-based texture number per mark. Random selection chooses a class before excluding the previous texture. The sign mirrors the left sole. Settings live under `Constants.DocumentsFolderPath/one-small-step/settings.json`.

Overlaps hashes body-fixed positions to find earlier steps within 28 cm. A rotated lookup in the incoming sole's coverage mask reduces the older tread's contrast in an 8 by 8 grid, two bits per sample. The renderer interpolates this grid. No per-pixel search through the trail is needed. Replaying the same insertion order reconstructs wear after loading or shrinking the ring.

The gzip sidecar stores a version, count, length-prefixed UTF-8 body IDs and geometry in chronological order. A new ring becomes visible only after the entire file validates. Missing bodies are skipped. Stock Write replaces the directory, so its prefix preserves a bounded future-version sidecar and the success postfix restores it or atomically replaces the current file. Applying another save clears the old world first.

## Rendering

Run `node tools/soles.mjs` from the mod directory to bake the linear RGBA atlas, contact masks and proof sheet. Channels encode two signed normal components, signed elevation and opacity. The one-time upload and shader compilation happen on the first visible mark. The main viewport pass samples resolved depth, checks terrain stencil, reconstructs the surface and shifts the apparent tread floor with the viewing angle and samples toward the sun at three distances for soft shadows from the lip and ribs. The multiplier acts on existing terrain lighting. Coarse mips skip the extra samples. It leaves scene depth and alpha unchanged. A single indexed instanced draw uses mapped frame buffers. The nearby list is rebuilt on inserts, resize, world changes or 8 m of camera travel. Each frame only nearby marks need individual frustum tests.

## Known limitations

A plant must be present in a rendered animation pose. Very high warp, very low frame rate or animation distance culling can skip steps. Compare pose timing in KittenRenderable against Foot thresholds after an animation update. The stock terrain height and visual mesh can disagree on extreme slopes or modified terrain. Inspect surface height and stencil if a tread clips. The overlap grid deliberately softens narrow intersections. Depth is simulated and prints do not change collisions.
