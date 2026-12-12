---
type: Reference
title: "Implementation map"
description: "Which source folders own which part of Purr2D2 and how one slice transaction flows from selection to native replacement."
tags: [architecture, slicing, source-map]
---

# Purr2D2 implementation map

The current gameplay is a held EVA BFL9K with cosmetic contact sparks, an intentional **SWING** contact cut, and assisted **Select part to slice**. A deliberate SWING press can accept one asynchronous quiet cut at a confirmed rendered surface; idle contact and recovery remain cosmetic. Exposure tracking, ring flight and autopilot remain retired. Current behavior and evidence are in [README](../README.md) and [acceptance](ACCEPTANCE.md).

## Component ownership

| Area | Files | Responsibility |
|---|---|---|
| Controller | `src/Mod.cs`, `src/Runtime/`, `src/Core/` | Lifecycle, queued intentions, blade deployment, one-click slice sequence, UI and settled mutation seam |
| Pose | `src/Pose/` | Scoped right-arm overlay, directed swing and final-paw emitter; retains stock locomotion |
| Rendering | `src/Rendering/` | Native hilt, HDR blade after atmosphere, light spill, bounded contact sparks and durable fragment assets |
| Audio | `src/Audio/` | Supplied activation/idle sounds, owned spatial channels and motion cues |
| Targeting/slicing | `src/Cutting/` | Exact cursor hit selection, source capture, closed bodies from any mesh, cutting and filling |
| Native replacement | `src/Slicing/` | The plane, the calculation of a cut, principal mass/inertia, isolation and native wreckage transaction |
| Validation | `tests/`, `tools/` | Managed geometry/control/contact checks, stock-asset fixtures, host metadata and package validation |

## Slice transaction

1. Equip and ignite; select the cursor's surface hit within twice the deployed blade length of the hilt. The flight-computer target is independent. A second press cancels selection.
2. Immediately animate a 0.62-second stroke while capturing native rendered surfaces in bounded batches. The worker bakes assembly metres, normals, UVs, materials and impact dents, gives open panels a back, and cuts along the one plane of the blade. Any mesh is accepted: see [arbitrary slicing](research-slicing.md).
3. Export durable GLB/XML and upload/register incrementally, preparing native colliders, Parts and detached trees before commit. The blade must be drawn at the clicked point before exactly one ready commit cue is consumed; the arm finishes the stroke by itself.
4. Revalidate source ownership/geometry and isolate the part at the settled simulation seam. Empty its resources, adopt prepared replacements and conserve dry mass and momentum. Delete the source only after successful replacement. Crew aboard does not block slicing; surviving neighboring branches retain their crew assignments.
5. Emit sparks and warm the new cut caps. Preserve generated asset files for native saves; refuse new work when budgets are exhausted rather than evicting another save's geometry.

Cosmetic contact uses a separate read-only, throttled probe. Intentional controlled-kitten SWING drags use a bounded surface-sweep probe with frozen target-local endpoint ribbons/cursors, incremental scene discovery and explicit query expiry. Only triangle confirmation can trigger the shared source-capture/worker/upload/isolation/swap transaction. Manual animation is preserved. The probe refines the earliest contact within the struck mesh, then passes the assembly-space hit and swing-plane normal through capture to the worker. The cut goes along that plane. Ordinary release/recovery and transient solver/render gaps retain accepted work; explicit control/owner/world/pose invalidation cancels safely. The native collider is an enclosing convex hull, so visible holes/recesses are not collision-exact. Functional modules and attached IVA furnishings do not survive as functional components in wreckage.

## Platform boundary

Per-kitten choices now use detached scene profiles and a hash-bound `purr2d2.json` beside native saves. Normal saves capture exact native save/snapshot pairs; passive load observers replace logical profiles only for actual scene transactions, with generation guards for nested operations and quarantine after partial failure. Existing settled updates bind the restored choices to new EVA objects. Boarding, editor visits and disable/re-enable release runtime resources while retaining profiles; successful native-only/direct/new-system scenes use defaults. See [persistence](persistence.md) for the schema, identity checks, compatibility and verification.

One .NET 10 runtime project targets KSA 2026.10.25.5707 (previously 2026.10.19.5638), StarMap.API 0.3.6 and Harmony 2.4.2. Game and loader assemblies remain compile-only and are never packaged. Build, geometry and metadata checks do not certify native graphics, physics spawning or save/load; use the native acceptance checklist before claiming those results.

Manual contact implementation is in `src/Rendering/ManualContactProbe.cs`, `src/Cutting/BladeSweep.cs`, `src/Core/ManualContactGesture.cs` and `src/Runtime/SaberRuntime.ManualContact.cs`. Limits are 64 discovery units, 128 candidate-frame reads and 4,096 triangles per update, 128 retained candidates, 256 primitive reads, 16 subdivisions per ribbon piece, a 0.15-second sample gap and a 0.35-second frozen-query age. Unsupported nonplanar ribbons may split into at most 16 pieces under the same work limits. The 0.5 ms clock is a soft stop checked between bounded units. Fresh rendered motion is sampled at joined handoffs even between solver steps; cut admission still waits for an advancing physics handoff. Discovery prefers potentially nearby meshes, and gesture resets retain discovered sources and immutable cache-copy progress while clearing all motion authorization. Cold/warm native timings and moving-target playtests still require measurement. No synchronous fleet acceleration build is introduced.
