---
type: Architecture
description: How a paw meets the ground, how marks age and how the renderer projects them.
---
# From animation to terrain

The main viewport's KittenEva.UpdateRenderData postfix reads the current left and right ankle and toe pose. The tracks are independent per renderable in a weak table. Plant thresholds in Foot use the stock walk, run and lunar variants. A trailing ankle rearms that leg. Movement below the stock idle threshold, jumping, rails, ladders, water and missing terrain contact are excluded. A 12 cm same-foot dead band rejects jitter.

JumpFired or a change in JumpFiredTime arms a jump. On the first pose after a reset, a positive JumpFiredTime equal to LiftoffTime identifies an actual jump already in progress. The detector requires an Airborne or Mmu interval before the next grounded terrain contact. Tumbling, water, rails, ladders or a body change cancel it. The alignment test uses the game's FeetDownTiltDeg. Both boot midpoints must pass the terrain test. A landing uses the animated stance with at least 19 cm between lateral centres and body-forward heading because the toes may still be pitching. The two marks are 18% larger than the walking sole.

While airborne without terrain contact, each kitten stores its last surface-relative velocity in body-fixed coordinates. Entering Tumbling on terrain cancels the jump and consumes the sample once. The velocity into the local slope controls depth, and the tangent controls the direction and length of a scrape. A slide needs over 1.15 m/s along the ground and more than 32% of the speed into the ground. For slower tangential motion, a FaceDownAlignment above 0.50 and absolute UprightAlignment below 0.80 give a visor dent with two pawprints. The contact centre shifts 14 cm towards the helmet. Other falls leave separated helmet, torso and limb depressions. One uniform roll at impact picks one of two layouts and one of three wear patterns with equal probability. The same roll also picks a mirror direction for stationary impacts. The whole pattern occupies one instance. A bounce that returns to Airborne or Mmu can produce another mark on the next impact. Drift below both 0.20 m/s into the soil and 0.55 m/s along it leaves no mark.

This estimates contact from the published pose and speed. KSA can skip a brief airborne or tumbling phase between rendered poses. There is no per-limb collision query, force measurement or continuous drag simulation.

Only a new plant or a landing samples the terrain. The assembly midpoint, centre-of-mass offset and rotations put the sole in celestial body-fixed coordinates. Three height queries locate the surface and its local slope. A large mismatch with the boot height rejects elevated platforms. Do not read solver terrain buffers here. KSA only populates its terrain mirror during debug rendering.

## Retention and wear

Both limits default to 2,048 and can reach 8,196. Raising the save limit in the console grows the in-memory history if necessary. Reducing memory also caps the save limit. The count-limited ring uses one body ID, a double centre, two unit vectors and a signed one-based texture number per mark. Random selection chooses a class before excluding the previous texture. The sign mirrors the left sole. Settings live under `Constants.DocumentsFolderPath/one-small-step/settings.json`.

Overlaps hashes body-fixed positions to find earlier marks. Boot pairs use a 32 cm search radius. Larger impacts use their scaled bounds up to a shared search limit of 1.66 m. A rotated lookup in the incoming sole's coverage mask reduces the older tread's contrast in an 8 by 8 grid, two bits per sample. The renderer interpolates this grid. No per-pixel search through the trail is needed. Replaying the same insertion order reconstructs wear after loading or shrinking the ring.

Version 2 reserves signed IDs -11 and +11 for each left/right landing pair. Ring eviction, resize and save selection drop the older pair together if only one would survive. The reader also accepts v1 walking records and rejects incomplete or reversed pairs. Walking IDs remain 1 through 10, so earlier trails use the new textures.

Version 3 introduced positive IDs 12–13 for body impacts, 14–15 for faceplants and 16–17 for scrapes. IDs 18–23 and 24–29 repeat those six layouts with erosion in different places. Trails with these extended IDs use version 4 at the same record size. Trails with only the original impacts still write version 3. The two extra bytes per tumble store strength and slide extent. For stationary impacts the high bit of the unused slide byte mirrors both the projection and its wear mask. Older v3 marks use the revised artwork at their saved centres. Boot-only trails still write version 2.

The gzip sidecar stores a version, count, length-prefixed UTF-8 body IDs and geometry in chronological order. A new ring becomes visible only after the entire file validates. Missing bodies are skipped. Stock Write replaces the directory, so its prefix preserves a bounded future-version sidecar and the success postfix restores it or atomically replaces the current file. Applying another save clears the old world first.

## Rendering

Run `node tools/soles.mjs` from the mod directory to bake the linear RGBA atlas, coverage masks and proof sheets. The walking preview has five columns. The shader atlas has six, with landing in cell 11 and [18 impact textures](media/scuffs.png) in cells 12–29. The first set retains the original textures. The other two use different grain seeds and irregular local patches that soften both height and coverage before baking the normals and overlap masks. Channels encode normal XY, signed elevation and opacity. The full-tread group (1, 2, 8 and 10) varies depth with small localized wear on 2 and 8. IDs 3, 5, 6 and 7 use seeded wear at the forefoot, outer edge, heel and toe edge. The generator measures the hidden fraction across the sole, including soft edges. IDs 4 and 9 lose one quarter and one third respectively.

Groups contain up to 64 consecutive physical slots from one body and within 16 m of their first point. Each frame tests a bounding sphere per group, merging consecutive accepted ranges. The shader handles per-instance distance fade and clipping. The harness reports submitted instances, including any conservative overdraw. If no groups are within 104 m, the CPU skips scanning again until the camera travels 8 m, the body changes or the trail changes.

Each flight frame has an 80-byte-per-slot mapped instance buffer. Three spare vector components carry relief strength and the two projection dimensions. New, overwritten or newly worn marks set dirty bits. Sync merges changes into each frame's pending bits, writes only the available buffer and clears its bits. When a renderer is recreated it seeds all current slots. Each frame pushes the camera position, atlas index and body rotation. Positions are split into high and residual parts. Subtracting these separately in the vertex shader preserves precision on large bodies.

The pass checks the terrain stencil, reconstructs the surface from resolved depth and shifts the apparent tread floor with the viewing angle. Three samples toward the sun soften shadows from the lip and ribs. When the ribs become small, filtered bed height preserves some of their lost shadow. This term fades out for close views and excludes the raised rim. The shader multiplies existing terrain lighting and leaves scene depth and alpha unchanged.

On every body, the vertex shader uses the absolute atlas ID to distinguish tumbles (12–29) from walking and landing soles (1–11). PrintRenderer uploads a fixed relief multiplier of 1.15 for both feet, including landing pairs. This scales the baked height and slopes without changing the footprint or wear mask. For impacts, including mirrored ones, visual strength is 1.48 times the square root of normalized impact force, so even soft falls leave a visible depression. The shader darkens the bed and uses opposing height samples along the sun direction to keep the lit wall visible as fine detail fades. Saved force, mark dimensions and wear stay unchanged.

## Known limitations

A plant must be present in a rendered animation pose. Very high warp, very low frame rate or animation distance culling can skip steps. Compare pose timing in KittenRenderable against Foot thresholds after an animation update. The stock terrain height and visual mesh can disagree on extreme slopes or modified terrain. Inspect surface height and stencil if a tread clips. The overlap grid deliberately softens narrow intersections. Depth is simulated and prints do not change collisions.

## Shared terrain code

The EVA detector, sole atlas and settings live here. The [private library](../../../libs/SurfaceMarks/README.md) holds the trail, wear grid and archive codec. The [renderer](../../../shared/SurfaceMarks/README.md) compiles into the mod library and owns the save hooks, profiling and drawing. One Small Step still reads versions 1–4 of one-small-step.bin.gz. Clearing, wearing or evicting a print only affects this layer. Magic Legs skips kittens and keeps its own file.
