---
type: Performance Report
title: "Slice performance measurements and preparation"
description: "Where a slice and the physics of its pieces spend their time, how to measure it (profiler rows, purr2d2.perf, purr2d2.frames), what the 2026-12-12 work saved, and the JIT warmup and export changes."
tags: [performance, slicing, jit]
---

# Slice performance measurements and preparation

## Where the time goes (2026-12-12)

Time from the request to fragments that are ready to swap in, on AlexPC with KSA 2026.12.7.6067 (profile `high`), old
code against the rework, in ms. Each figure is a handful of cuts, not a statistic.

| Cut | Before | After |
|---|---:|---:|
| Gemini tank LF3W3HA, clicked, first of a session | 2,518 | 375-617 |
| Same, later cuts | 968-1,033 | 118-219 |
| Service module SetA2DoubleA, later cuts | 3,610 | 250-502 |
| Medium capsule | 2,264-2,319 | 185-401 |
| Tank, swung, first of a session, until the pieces appear | 2,459 | 459 |
| Same, later cuts | 1,101 | 218-338 |
| Swung recuts of fragments, until the pieces appear | 867-1,226 | 100-335 |

The "After" column is the first rework of that day, which kept the old geometry rules. The slicer was then written anew
(see [arbitrary slicing](research-slicing.md)). With it, and with a clicked cut landing when the blade passes through the part
(profile `low`, clicked cuts of the pod's tank and service module, ms after the click):

| | Old swing | Now |
|---|---:|---:|
| Result ready, first cut of a session | 270-600 | about 500 |
| Result ready, later cuts | 270-600 | 130-235 |
| Pieces appear | 1,340-1,360 | 430-545 |

The wait that is left is the stroke itself: the blade needs 0.31 s to the clicked point, and the swap takes two frames
after it. Whole cars (up to 44,000 triangles in one part) take the same time. Offline, the calculation of a part
of the installed game takes 3 ms in the median, and about 20 ms for a whole car.

What made the difference:

- **No refusals, so no retries.** One plane, one pass. The old slicer audited closedness several times for each of up to 25
  candidate planes. The new one makes every surface enclose something once, and everything after that cannot fail.
- **Indices, not points.** Positions are welded once into indices. Untouched triangles are copied without arithmetic.
- **Both fragments and independent bodies in parallel** (`SliceWork`), with results placed by index so that the output does not
  depend on timing.
- **Linear collision hull**: the outermost points in about 500 directions instead of a hull of all vertices.
- **One vertex block per surface** for the hash, the GPU upload and the GLB, which is written straight to bytes.
- **Whole buffers.** Capture copies native buffers as they are, for at most 2 ms a frame; the worker does the rest.
- **Upload pacing.** Fragments upload together, up to 4 MiB a frame without waiting for the last fence, and cheap
  registration steps share a frame up to 2 ms instead of taking one each.
- **`SliceWorkerWarmup`** cuts a made-up part in the background at startup, so the first cut does not wait for the mesh
  code to be compiled. It writes, registers and uploads nothing, and no cut waits for it.
- **The search under the pointer** (when the game has no hover result) tests triangles in mesh coordinates and skips
  meshes the ray misses, for at most 2 ms a frame. It needs one or two frames; beside a car it needed about 25.

## Stutter after a cut (2026-12-12)

The long frames around a cut are not slicing and not garbage collection. The main thread waits for the game's vehicle
solver: each piece is a whole vehicle, and several costs are per vehicle and one after the other.

Frame times in ms on AlexPC, profile `low`, 60 frames a second at most. The pile is one save with 35 pieces beside the
launch pad, tossed about the same way for each variant, three rounds each:

| Pile of 35 tumbling pieces | Mean | Waiting for the solver | 99 % | Longest |
|---|---:|---:|---:|---:|
| Before | 52.8 | 46.2 | 87.0 | 95.6 |
| Only the launch pad change | 30.4 | 21.1 | 65.1 | 72.8 |
| Only simple drag | 41.9 | 39.2 | 70.3 | 78.6 |
| Both | 19.5 | 10.7 | 37.6 | 41.7 |

Pieces at rest cost next to nothing either way.

- **Simple drag for pieces** (`PieceAerodynamics`). The game builds a panel mesh for each vehicle and follows the air over
  it in each physics step. Pieces get none, and the game then uses its own drag formula. They still slow down and stop
  spinning, but their shape gives no lift and no torque.
- **A limit for that formula's spin brake** (`SpinDamping`). The game works it out for a whole step without a limit. For a
  thin, light piece one step braked more than the piece turned, so the spin reversed and grew until the game destroyed the
  piece. What is more than enough to stop the spin is taken back. The panel forces had pieces that flew apart the same way.
  The limit came after the measurements in this section; all 35 pieces were there at the end of every round.
- **The launch pad's copies** (`LaunchPadColliders`). Each vehicle near a pad has its own copy of the pad, and the game
  placed every copy again several times a step. A copy that has not moved is left alone. The outcome is the same.

| Clicked cut of the tank, longest frame | Before | Now |
|---|---:|---:|
| First of a session | 72-88 | 30 |
| Later | 34 | 23-26 |

These are two to four cuts each. The last row's "Before" is without the second change below.

- **Physics code for hulls compiled at startup** (`HullCollisionMethods`). Pieces are usually the first convex hulls of a
  session, and the frame in which they appeared waited while the game's collision code for them was compiled.
- **No wait for the cut vessel's panel mesh** (`PieceAerodynamics.DoNotWait`). What is left of the vessel needs a new one,
  and the physics waited for it. Until it is ready, a few frames later, the vessel has the simple drag.

**Garbage.** In `swing-contact` the mod allocates about 380 MB instead of 600, without the test command's own, and 28
instead of 33 MB in `slice-part`. The mesh goes to the game's loader in the arrays it was written to; the GLB file is put
together only for a save. Working arrays of the search tree and of the surfaces are borrowed. The collections did not
get shorter: 130 ms in total over 170 s against 125, the longest 4.6 against 3.8.

What is left in the pile is Bepu's own solving, terrain and the real vessels' air.

## Measuring it

- **`purr2d2.frames`** (harness) records every frame between two calls, with the wait for the vehicle solver, collections
  and allocations. Compare variants on the same save: the number of pieces differs from run to run and decides the result.
- With the displays off, Windows shows about 13 frames a second while vsync is on. Set `KSA.GameSettings.Current.Vsync` to
  false and call `Program.Instance.RebuildRenderer(false)` first. `swing-contact` fails at that speed, because its scripted
  swings then take longer than it waits.
- **View > Profiler** has the mod's rows while it is open. Main thread: `Purr2D2.Update` (the settled update) with
  `Purr2D2.Slicing` (and in it `SliceCapture`, `SliceUpload`, `SliceCommit`), `Purr2D2.Force` and `Purr2D2.Capes`;
  `Purr2D2.Frame`, `Purr2D2.Overlay`, `Purr2D2.Window`, `Purr2D2.Draw`. GPU: `Purr2D2 Effects`, `Purr2D2 Water Blades`.
  The worker has no row: the game profiles the main thread and the GPU. With the window closed a zone is one flag test.
- **`purr2d2.perf`** (harness) returns the last 32 cuts with the ms and frames from the request to each step, the cost
  of every kind of upload step, and the profiler rows. The steps are always recorded.
- A warm tank cut adds about 7 ms to the main thread in total, spread over its frames. A lit saber with nothing to cut
  costs 0.003 ms and 72 bytes a frame in `Purr2D2.Slicing`. The profiler keeps about 300 frames, so an average read soon
  after a cut still contains it.

The rest of this document describes the earlier work on the first slice's compilation and its diagnostics.

The first slice after launch can pay for compiling replacement, native splitting,
motion and destruction code. The existing `Validation` phase starts before the
call to `TryReplace`, so its time includes that method's first compilation as well
as validation and rollback setup. It is not a measurement of validation alone.

A cold intact-tank sample from October 2026 had 21 owner parts and 10 isolation boundaries.
Its isolation and swap passes took 13.20 ms and 9.23 ms on separate frames, with
17.07 ms of main-thread compilation recorded across those passes. The following
vehicle-solver waits reached 21.24 ms and 43.62 ms. No collections or GC pauses
were recorded in those windows. These observations motivate deeper compilation
preparation and worker-side measurements; they do not establish whether the
remaining waits are worker compilation, physics work or scheduling delay.

## Targeted compilation preparation

Purr2D2 prepares selected slicing methods in the background after its patches are
installed. The selection follows bounded call paths from the native transaction,
including splitting, vehicle configuration, motion and source disposal, rather
than stopping at the outer methods. This compiles code without calling the game
methods or creating vehicles. Slice preparation can continue concurrently; native
isolation waits until the preparation attempt finishes. Failure falls back to
ordinary runtime compilation. Cancellation and unload never wait for the
background thread.

Preparing a method does not recursively prepare every callee. The mod reads IL
call sites with their closed generic type and method arguments, then prepares the
selected bodies explicitly. It follows only allowed native, mod, math and
collection types. Explicit phase roots take priority over deeper callees. Type
initializers, native imports, open generic definitions and abstract methods are
excluded. A changed or unsupported target is reported without stopping the
remaining selection.

The collision code for hulls is a second selection with the same limits, made after the first one is complete.

Selection is capped at four call edges, 1,800 bodies and 768 KiB of IL. Preparation
has an eight-second soft budget checked between bodies; one in-progress runtime
compilation cannot be interrupted. The startup `prepared` count means successful
preparation requests, not newly compiled methods: generic sharing or existing
runtime code may satisfy a request without compilation.

Virtual implementations that cannot be resolved from those call sites,
unselected generic instantiations, engine initialization, native work and later
runtime recompilation can still contribute to a first slice. Preparation does
not remove the underlying vehicle work.

The final source and fragment validation remains in place. A physics step runs
between isolation and replacement, so the swap must still reject stale state.

## Export and persisted identities

A fragment's ID is a hash of exactly what is exported: the vertex block of each surface at float precision, its material,
where each body starts, the hull, the mass and the inertia, under a format version. The same block is then uploaded and
packed into the GLB that the game's loader reads from memory, so nothing is computed twice and a cut waits for no disk.
Pieces reach the disk only [with a save](saved-pieces.md).

## Reading the diagnostics

The original preparation/isolation/swap summary remains compact. Each operation
also records its source template, owner part count, source parts including
internal attachments, and external isolation boundary count. Expanded summaries
wait until both the operation's frame and its next three frame intervals have
completed. Overlapping isolation/swap windows finish before either is formatted.

Native phases retain wall time, main-thread JIT time/method/IL-byte counts,
main-thread allocations, global GC collection counts and global pause duration.
Frame windows cover `PrepareFrame` entry to the next entry, and the hook tail
covers settled-hook return to the next entry. Separate measurements wrap the
existing vehicle-solver wait, derived-data flush, resource flush, and vehicle
preparation/ground-clutter/solver dispatch. They do not add a physics wait or
enable the game's global profiler.

Telemetry uses bounded storage and drops excess operations rather than growing
without limit. A missing interval baseline is labeled partial; unavailable
counters or missing segments are reported explicitly. Cancellation stops unused
sampling while allowing pending windows to finish. World changes clear pending
windows. Idle hooks do not allocate.

### Physics worker measurements

The worker report is attached to the interval that dispatched the physics job.
Its result is collected after the game's existing wait in the next frame,
including the last interval of an operation window. The frame's original
`vehicle wait` field still describes the wait performed in that frame, so it
normally belongs to the previous interval's dispatched job.

Each report separates dispatch-to-`Run` delay, elapsed `Run` time, and their
overlap with the following native wait. Dispatch-to-`Run` is not pure scheduler
latency: it also includes any work or compilation before the instrumented entry.
The after-`Run` tail includes scheduler completion and wake-up overhead.

Root stages cover bubble trimming, orphan assignment, merging, preparation,
contact-island construction, the joined island batch, clearance updates,
reassignment, splitting and result publication. These are intervals between
markers; they include loop and profiler overhead between those native calls.
Selected child scopes add detail for bubble stepping, per-vehicle terrain
updates, origin changes, collision detection, constraint simulation and Bepu
workers belonging to the vehicle worker pool.

Counters are sampled on the thread doing the work. Nested child scopes split
their intervals so helper-thread JIT totals do not count nested work twice.
Children executed by the root thread are labeled as detail already included in
the root total. Wall durations overlap across threads and include waits; do not
sum them to infer frame duration. Uncovered helper code and compilation needed
to enter or leave a callback are excluded, so the measured JIT total is scoped
coverage, not a process-wide total.

Worker records are allocated only during active operation windows, with fixed
arrays and no retained game objects. Workers accumulate counters; formatting
runs later on the main thread. Reset invalidates records without reusing storage
that an old worker may still access. Optional worker hooks install as a separate
group and report unavailability if the host no longer matches; their removal is
part of both unload and initialization-failure cleanup.

## Comparing runs

Use the same intact stock part, vessel connections and scene for cold and warm
comparisons. A later cut on a detached fragment may have no connections to split;
near-zero isolation on that cut does not measure warmed splitting of the
original vessel.

1. Launch the game and record the compilation-preparation result.
2. Cut the selected stock part and retain the warmup result, preparation,
   isolation, swap and delayed frame-window diagnostics, including worker data.
3. Repeat on an equivalent intact vessel in the same session, then test a recut
   of a generated fragment separately.
4. Repeat across fresh launches. Compare both the isolation frame and swap frame,
   along with the following three frames and their vehicle-solver waits.

Per-thread JIT counters report compilation on the sampled thread. Allocation
counts likewise cover that thread, whereas GC counts and pause durations are
process-wide and can reflect background-worker activity. Overlapping phase and
frame samples must not be added together. A frame interval includes pacing and
other work outside the native slice transaction; it is not GPU execution time.

These managed checks do not establish native game frame-time improvements.
Native acceptance must also cover cancellation between isolation and swap,
pause/resume, occupied neighboring branches, repeated cuts, and loading saves
containing both old and newly generated fragments.

## Managed verification (2026-10-23)

Release compilation passes with zero warnings/errors. Full managed regression
checks, current-game metadata/IL inspection, native XML decoding of old/new
fragment identities, staged payload, ZIP content and checksum checks pass. The
frame-hook test decodes the actual current `PrepareFrame` IL and checks the four
replacement call stacks, unchanged remaining instructions/labels, rejection of
changed seams, and propagation of native exceptions. The worker test verifies
ten ordered stage markers and fifteen child targets, then installs, prepares,
reinstalls and removes all seventeen real engine hooks. A separate production
DLL probe also verifies cleanup preserves another Harmony owner's patch. These
checks do not execute native physics or start the game.

The expanded warmup probe resolves 121 roots to 1,210 selected managed bodies
(93,600 IL bytes), including 485 closed generic bodies. All preparation requests
succeeded without reaching a budget; the ARM64 probe's background pass took
60.2 ms. In separate fresh processes, 24 representative preparation calls across
replacement, splitting, configuration, collider/terrain disposal, motion and
diagnostic helpers required zero additional compiled methods or IL bytes after
warmup. Cancellation before start and during preparation also passes. Only
ignored pure-IL test copies have their PE machine fields adapted for ARM64.
Hashes of all 38 original host DLLs remain unchanged. These compilation checks
do not establish in-game latency or later tiered-compilation behavior.

Reproduce from the repository root:

```sh
dotnet build mods/purr2d2/Purr2D2.slnx -c Release
python3 mods/purr2d2/tools/validate.py --run-tests --stage artifacts/stage/purr2d2
python3 mods/purr2d2/tools/check_fragment_templates.py
python3 mods/purr2d2/tools/check_slice_warmup.py
python3 mods/purr2d2/tools/check_slices.py --time "<installed>/Content/Core"
```

The warmup probe uses the built production mod and the configured game snapshot;
it does not execute simulation methods or measure in-game frame duration.
If that snapshot omits a host dependency, use the repeatable `--dependency-dir`
option with a directory containing the matching assembly. The verification above
supplied MathNet.Numerics 5.0.0 from the local NuGet cache:

```sh
python3 mods/purr2d2/tools/check_slice_warmup.py --dependency-dir "$HOME/.nuget/packages/mathnet.numerics/5.0.0/lib/net6.0"
```

This dependency is used only by the probe and is not copied into the mod package.
