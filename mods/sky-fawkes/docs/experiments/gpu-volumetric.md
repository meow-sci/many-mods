---
type: Research
title: "GPU-only volumetric re-entry plasma: experiment and verdict"
description: "The spike that the renderer grew out of - what it proved, what it cost, how it compared with the mesh renderer it replaced, and the pictures of the rewrite's progress."
tags: [research, experiment, gpu, compute, volumetric, voxelizer, ksa-2026.12.7.6067]
status: historical
---

# GPU-only volumetric re-entry plasma

> **What became of it.** The whole effect was then rewritten this way, without the hybrid recommended below, and the mesh
> renderer is gone: [DESIGN.md](../DESIGN.md) describes what there is now. This page is kept as the record of the
> spike. "Today's plasma" in it is the old mesh renderer, and the files, `skyfawkes.gpu` and the costs it names are the
> spike's. Pictures of the rewrite's progress are in `gpu-volumetric/progress/`.

**Question.** KSA's developer will probably make re-entry plasma entirely on the GPU and volumetric, like the clouds
and trails. Can Sky Fawkes do that too, even as a rewrite?

**Answer: yes.** The spike on branch `experiment/sky-fawkes-gpu-voxel` does it from a mod, in the game, with public
KSA types and no reflection. It gives a real bow shock, sheath and wake for any craft, with no CPU mesh. It costs
about 1.15 ms more GPU time a frame than no plasma, on an RTX 5090 at 1920x1080. The recommendation is a **hybrid**:
replace the renderer near the craft, keep the entry physics, lights, sparks and settings, and keep today's renderer
as the low-cost fallback.

![The capsule in free flight at about 52 km, 128-cell box](gpu-volumetric/capsule-free-flight.jpg)

## What the spike does

Off unless the `skyfawkes.gpu` test command switches it on. All of it is in `src/Experiment/`,
`src/Runtime/ReentryRuntime.Experiment.cs`, `Assets/Shaders/GpuFlow*.comp` and `GpuPlasma.vert/.frag`.

| Stage | Where in the frame | What |
|---|---|---|
| Gather | postfix on `AerodynamicEffectsRenderer.GatherVoxelSources` | our own `AeroVoxelVolume` collects the craft's part meshes |
| Voxelize | postfix on `AerodynamicEffectsRenderer.Voxelize` | our own `AeroVoxelizer`; runs only when parts move by a quarter cell |
| Mask | same command buffer | voxel open fractions sampled into a box aligned with the airflow |
| Solve | same | 6 steps a frame of the compressible Euler equations (finite volume, HLLE, MUSCL-minmod), N x N x 2N cells |
| Field | same | temperature, density and afterglow into an RGBA16F 3D texture |
| Raymarch | postfix on `SuperMeshRenderSystem.RenderTranslucencyPass` | fragment march of the box to the scene's depth, coloured with today's `ShockRadiance` / `WakeRadiance` |

The state is in normalised units (free-stream density, flight speed, cells), so it survives a change of speed,
altitude and attitude. Nothing is read back to the CPU except optional statistics.

Two things made the solver work:

- **The time step is fixed without a readback.** Steady flow keeps the free stream's total enthalpy, which bounds
  speed and temperature everywhere. Each cell is held to that bound. Without it, thin cells behind the craft diverged
  and filled the box within seconds.
- **Mach is clamped to 8.** Above that the shape of a hypersonic flow barely changes; the brightness and colour still
  come from the entry model at the real speed.

## Does it look right?

![Temperature (left) and density (right) through the middle of the box, flexo-1i](gpu-volumetric/flexo-temperature-density-slices.jpg)

The slices show a detached bow shock, second shocks where the hull widens, expansion behind the shoulders and a hot,
thin wake. Peak density for the capsule is 5.6 to 5.9 times the free stream; a Mach 8 normal shock gives 5.57, and
the gas compresses slightly more up to the stagnation point. Craft with crossing shocks reach 8 to 11.

![Capsule at 0 and 30 degrees: today's plasma, GPU plasma, density slice](gpu-volumetric/capsule-classic-gpu-density.jpg)

![flexo-1i at 0, 45 and 90 degrees: today's plasma (left), GPU plasma (right)](gpu-volumetric/flexo-classic-vs-gpu.jpg)

**Better than today's effect**

- The glow stands off the hull and wraps the whole craft as one shock, instead of lighting each windward patch.
- Parts in another part's shadow stay out of the flow. Wakes merge and bend with attitude by themselves.
- A sudden turn plays out as a real transient: the old wake is blown out while the new shock forms, in about a second.
- No mesh bake (162 ms for flexo-1i, 137 ms for the 4310-part station, on a worker) and no bake delay after a change.

![A sudden 60 degree turn, from just after the jump to several seconds later](gpu-volumetric/flexo-sudden-60-degree-turn.jpg)

**Worse than today's effect**

- The tail ends with the box (two box widths behind the nose); today's reaches much further.
- Streaks are advected noise, not turbulence. At these grid sizes the solver is too smooth to shed eddies.
- No debris sparks or streamers, and the nose is overexposed. Only a few minutes went into the look.
- Detail smaller than about two flow cells (0.7 m each on flexo-1i, 1.7 m voxels on the station) is lost.
- Only the controlled craft and only the main view.

![The 4310-part station: today's plasma (left), GPU plasma (right)](gpu-volumetric/station-4310-parts.jpg)

## A bug this found in today's effect

![flexo-1i voxelized from part meshes (top) and colliders (bottom) at 48, 96 and 128 cells](gpu-volumetric/flexo-voxels-partmeshes-vs-colliders.jpg)

flexo-1i's **colliders contain large discs that are not there on the visible craft**, and today's plasma glows on
them in empty space. KSA turns a part's scale into one number, its largest axis, for every collider
(`KSA/ScaleFactors.cs`). flexo-1i has six `CoreStructuralA_Prefab_BridgingAdapter3W2W` scaled up to 11.77 along and
about 2.2 across, so their colliders come out up to 11.77 times wider instead of about 2.2. That
those adapters are the discs is inferred from the code and the scales; no single part was isolated in game.

Sky Fawkes reads `AeroMesh`, which KSA builds from colliders (`KSA.Aero/AeroMeshSource.cs`), so it inherits them. The
game's own voxelizer also uses colliders by default. **Voxelize part meshes, not colliders**: seen from the flow at
45 degrees, part meshes give 836 m2 and colliders 2250 m2.

| Frontal area, m2 | Voxels (part meshes, 96) | Today's `FlowFootprint` |
|---|---|---|
| Capsule, 0 / 30 degrees | 5.00 / 5.26 | 4.71 / 4.18 |
| flexo-1i, 0 / 90 degrees | 325 / 1025 | 1310 / 1273 |
| Station, 0 / 60 degrees | 1025 / 2130 | 1944 / 2995 |

The two are not the same measure (ours is a silhouette, `FlowFootprint` sums panels weighted by how exposed they are), so only the large gaps
mean anything.

## What it costs

RTX 5090, 1920x1080, KSA 2026.12.7.6067, KSA's own GPU profiler averaged over 300 frames. Two other game instances
were running on the same GPU, so treat differences below about 0.05 ms as noise.

| Pass | GPU ms | Notes |
|---|---|---|
| Voxelize, part meshes 48 / 96 / 128 | 0.23 / 0.27 / 0.31 | flexo-1i, 2336 meshes, **forced every frame** |
| Voxelize, colliders 48 / 96 / 128 | 0.14 / 0.27 / 0.36 | 1810 shapes, forced every frame |
| Voxelize, capsule / station at 96 | 0.26 / 1.36 | 56 / 25884 meshes, forced every frame; normally 0 |
| Solve, 6 steps, N = 64 / 96 / 128 / 160 | 0.23 / 0.76 / 1.74 / 3.52 | grows with the cube of N |
| Solve, 2 steps, N = 128 | 0.57 | |
| Mask and field, N = 96 | 0.04 to 0.06 | |
| Raymarch, stride 1 / 2 | 0.41 / 0.22 far, 0.57 / 0.30 near | full resolution; up to 0.89 for the capsule filling the view |
| Today's plasma | 0.12 far, 0.35 near, 0.69 close | grows as the craft fills the view; the raymarch does not |

| Whole GPU frame, flexo-1i, low profile | ms (two runs) |
|---|---|
| No plasma | 2.79, 2.87 |
| Today's plasma | 2.94, 2.94 |
| GPU plasma, N = 96, 6 steps | 3.94, 3.99 |

- **CPU:** 0.02 to 0.06 ms to record. Gathering is 0.02 ms for the capsule, 0.27 ms for flexo-1i and **2.8 to 3.1 ms
  for the station, every frame**, because `AeroVoxelVolume.Gather` collects every mesh again before
  it compares them with the last set.
- **Memory** (worked out from the buffer sizes, not measured): the solver state is 113 MB at N = 96, 268 MB at 128 and
  524 MB at 160. An `AeroVoxelizer` always allocates 16 craft slots, about 134 MB of fractions at 128 cells.
- **Slower cards were not tested.** A card with a fifth to a sixth of the throughput would spend roughly 6 ms on the
  default settings. That is too much for a default, and is why the plan below keeps a fallback.

## What was verified in game

Ran without an error or a log warning: the capsule, flexo-1i and the station; pitches from 0 to 90 degrees; night, day
and dusk; anti-aliasing off and 2x MSAA; the low and high profiles; the camera inside the box; a 30 second free
descent from 64 to 53 km. Wherever the
solver's statistics were read after the fix (the cost runs, the capsule and the station), it had repaired no cells.

**Not verified:** AMD and Intel GPUs, Vulkan validation layers, cabin view, secondary views, several craft at once,
staging or break-up in flight, other bodies, window resizing, and behaviour over long sessions.

![Daylight, high profile, 2x MSAA: today's plasma (left), GPU plasma (right)](gpu-volumetric/flexo-daylight-msaa2x.jpg)

## Blockers and risks

None of these stops the work; they are what it has to handle.

- **API access:** everything needed is public. The game's own volumes and voxelizer are private fields, so we run our
  own. That costs the memory above and a second gather.
- **Descriptor sets:** `AeroVoxelizer.DescriptorSet` is replaced when its buffers grow. Fetch it every frame; never
  cache it.
- **Timing:** the voxelizer runs outside every render pass before the first viewport, and leaves its buffers ready for
  compute. It never runs in the vehicle editor, so an editor preview needs a path of its own.
- **Pass injection:** no compute may run inside `AerodynamicEffectsRenderer.Render`. Drawing after translucency works,
  with and without MSAA, but plasma then always covers plumes and ignores clouds, and it must add atmospheric haze by
  itself when seen from afar.
- **Blending with the game's volumetrics:** the proper place is beside `VolumetricExhaustRenderer.Render`, writing
  through the game's `CompositeTransparencies`. That was read in the source, not tried. The main colour has no alpha
  and there is no general deep buffer, so exact sorting against clouds is not available.
- **Shader layout:** binding 8 and the fraction packing are internal to a system still being written. A KSA update can
  move them without a compile error. The touchpoint row says where to look.
- **Offline checks:** `check_shaders.py` does not check compute push constants against C# yet.

## Recommended architecture

A hybrid, in this order. Efforts are rough guesses for focused work, not measured.

1. **Fix the phantom discs first** (a day or two). Build today's hull from part meshes, or drop colliders of unevenly
   scaled parts. It helps every player now and does not depend on the rest.
2. **GPU near field** (two to three weeks). This spike, hardened: half-float state (half the memory), half-resolution
   raymarch with a depth-aware upscale, fewer steps when nothing changes, a gather only when the part tree or an
   animation changes, all nearby craft within a budget, cabin and secondary views, settings and scenarios.
3. **Keep from today's mod:** the entry model (`src/Core`), colours, radiance, lights, hull glow, sparks, streamers,
   settings UI. Start today's wake where the box ends, so the long tail stays.
4. **Fallback:** today's renderer for slow GPUs and for craft past the budget.
5. **Then look:** turbulence (noise driven by the flow's velocity and shear, or vorticity confinement), exposure,
   composition with plumes and clouds.

A **full rewrite** (no mesh, no fallback, far wake also volumetric) is perhaps six to eight weeks. It buys little over
the hybrid: the far wake is wide and empty, which is where a voxel box is worst value, and low-end players lose the
effect.

## When the game ships its own

`AeroVoxelizeFractions.comp` stores per-face openings and cites a paper on conservative interface methods for
compressible flow (Hu, Khoo, Adams and Huang, 2006). That is the input of a cut-cell flow solver. So the game is
probably heading for **the same design as this spike**: voxels, a compressible solver, a volumetric march. This is an
inference from the shader, not something the developer has said.

| Piece | When the game has its own |
|---|---|
| Our voxelizer instance, mask and solver | redundant: sample the game's field instead, and free the memory and time |
| Raymarch, colours, streaks | redundant if its look is good; otherwise the part worth keeping |
| Entry model for any atmosphere, sparks, streamers, lights, hull glow, settings | still of use on top |
| Hooks on `AerodynamicEffectsRenderer` | most likely to break, as that class will change most |
| Both effects at once | double plasma: detect the game's effect and default ours to off |

So keep the solver behind a small interface that hands a 3D texture and a transform to the raymarch. Then the game's
field can replace ours without touching the rest.

**Is it worth it?** Yes for the hybrid, if months are likely to pass before the game's version: it looks clearly
better, and the time also goes into understanding the system the game is building. No for a full rewrite, because the
part it would add is the part the game is most likely to replace.

## Running it

From the repository root, with a harness instance running and a craft placed at entry:

```sh
harness/ksa-agent --mod sky-fawkes call skyfawkes.gpu enabled=true profile=true
harness/ksa-agent --mod sky-fawkes call skyfawkes.gpu view=Density        # Plasma, Temperature, Density
harness/ksa-agent --mod sky-fawkes call skyfawkes.gpu voxels=true plasma=false source=Colliders
harness/ksa-agent --mod sky-fawkes call skyfawkes.gpu flowCells=128 steps=6 statistics=true
```
