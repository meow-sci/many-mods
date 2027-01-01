---
type: Performance
description: CPU and GPU profiling, orbital benchmarks, code review and geometry and texture audit for Carbon Nite Nite.
---
# Profiling Carbon Nite Nite

The arm has a dedicated 256² BC7 diffuse, 256² BC5 normal and 128² BC7 ORM chain. Together they use 154,238 bytes of KTX2 payload and about 192 KiB of block data before driver padding. These replace the old arm UV lookups in CNN_Finish. The three sweeps still total 1,380 triangles at full extension. No arm geometry runs at rest. The camera snap seeds the stock controller only on accepted actions. The GUI checks wake eligibility while the controls are visible. The idle host allocation test excludes open windows and transition work.

## Collecting a sample

In flight, open **View → Profiler**. The main-thread rows begin with `CarbonNiteNite.`. When the profiler is closed the shared helper skips recording. Use the recording flags to distinguish live measurements from old history. Let at least 330 frames pass after a scene change to replace the rolling history. With the isolated game harness running, query a snapshot with

```powershell
harness\ksa-agent.cmd --mod carbon-nite-nite call cryo.profiler
```

| Output | Meaning |
|---|---|
| cpu | Mod main-thread zones, last and average ms per frame, whole-frame mean, retained frames and average managed bytes per frame |
| sharedCpu | KSA shadow bounds and run assembly across the scene |
| gpu | Native GPU timestamp zones across the scene. Passes may be nested. Read frameAverage once. |
| submissions | Most recent recorded frame's lit cells, guide lines, arm sweeps and procedural triangles. A null frame means no recent submissions were recorded. |
| registered, error, recordingMainThread, recordingGpu | Registration, faults and capture flags. History can remain after closing the window. |

**Cycle** includes animation stepping and stock boarding. **Power** covers a payment attempt. **Stasis** covers updates to the occupant's condition epochs. **Pose** covers the once-per-tree animation hook. **Passenger** includes creating and rendering the temporary suit. **Submissions** includes panel culling and writes, plus the nested **Arm** and **Cone** rows. **Controls** measures per-tube UI. Timings exclude work on other threads and code outside these zones, including some stock filtering and the surrounding menu. CPU averages include frames where a zone never ran. The profiler command creates JSON only on request. Avoid polling during a timed block.

KSA owns the indirect part, glass, spline, shadow and light draws. The mod never opens a GPU zone around CPU list writes or splits the game's batches. Use a matched cabin control for GPU comparisons. On build 6121 the main color path uses PBRMaterial. VehicleInstancing and Spline can read zero even during retrieval. The vessel pre-passes, local shadow atlas, glass and sun cascades are useful alongside PBRMaterial. Do not sum overlapping passes. A dot adds two triangles. One 40-sample shaft adds 780 triangles and the two 16-sample fingers add 300 each.

## After optimization and shell revision

The following rerun used the same hardware, settings, fixtures and sampling procedure as the baseline below. All timings are milliseconds per frame. GPU passes cover the entire scene.

| Scene | Frame mean | Mod submissions CPU | Lighting GPU | Local shadow atlas GPU |
|---|---:|---:|---:|---:|
| Cabin control | 4.225–4.278 | 0 | 0.0589–0.0632 | 0.0139–0.0141 |
| One vacant | 4.301–4.349 | 0.0015–0.0016 | 0.0576–0.0622 | 0.0139–0.0140 |
| One frozen | 4.288–4.305 | 0.0015–0.0017 | 0.0638–0.0688 | 0.0171–0.0178 |
| 16 vacant | 2.894–2.897 | 0.0075–0.0079 | 0.0652–0.0671 | 0.0229–0.0238 |
| 8 of 16 frozen | 2.951–2.971 | 0.0085–0.0102 | 0.1265–0.1294 | 0.0674–0.0690 |
| 15 of 16 frozen | 2.980–2.989 | 0.0084–0.0085 | 0.1390–0.1399 | 0.0715–0.0730 |
| Same rack at 250 m | 2.644 | 0.0011 | 0.0699 | 0.0272 |

Compare within each camera setup. The close lighting pass remains similar to baseline. At 250 m all 15 sleepers used the far geometry and no rail lights. The same shared pass fell from 0.1420 to 0.0699. The shadow atlas fell from 0.0715 to 0.0272. The rack held 10,000× at both endpoints, with 17,592 simulated seconds in 1.774 player seconds. Charge stayed at 18,500 J and demand, deprivation and dose stayed zero. These short observations cannot guarantee zero performance impact on other vessels.

Warmed mod zones in these steady samples recorded 0 B/frame. Boarding and initial character construction still allocate. Temporary characters now release on control loss, transition, transfer and disposal. The arm and cone cull by reach, the panel shares candidates and battery snapshots within the draw, and click-time checks remain live. Crew filtering skips redundant seat reads and missing roster searches. The normal animation and display hot paths reuse their state.

The main and pose emission maps use BC4 at 1024 and 512. Both packed material maps use 1024. Diffuse and BC5 normal maps retain 2048. Estimated compressed GPU payload with mips fell from 42.67 to 24.83 MiB, excluding driver overhead. The install archive is about 21.62 MiB. The six cover pieces removed 264 triangles. Native attached counts before display, arm and avatar are 2,918 vacant, 7,914 sealed nearby and 4,130 sealed at distance. The authoring pipeline also streams channels and reuses buffers.

## Baseline before optimization, 2026-12-31

KSA 2026.12.16.6121, StarMap 0.5.4, GeForce RTX 5090 with driver 621.47, native 1920×1080 with 4× MSAA, high screen-space shadows and local shadow slots, six 4096 sun cascades, VSync off. Native profiler open. The studio harness ran 390 uncapped frames per sample, retaining about 299 CPU and 300 GPU frames. The control used the same mod loaded and the same cryo-cabin XML with the cryotube PartRef removed. All photographs and benchmarks use orbital scenes at 410 km. The harness `profiler` scenario covers the one-tube case. See [test instructions](game-tests.md).

### One chamber

Medians across three windows per state at 8.4 m, 25.5° field of view, local solar time 13.45. Frame interval and p95 come from bridge.frameTimes. Pass and GPU frame columns are medians of the profiler's rolling means. Units are milliseconds.

| Cabin | Frame interval mean | p95 | GPU frame | Opaque vessel pre-pass | Glass | Light passes |
|---|---:|---:|---:|---:|---:|---:|
| No pod | 4.231 | 5.135 | 4.213 | 0.0393 | 0.0081 | 0.0618 |
| Empty | 4.304 | 5.250 | 4.299 | 0.0635 | 0.0232 | 0.0573 |
| Frozen | 4.301 | 5.251 | 4.298 | 0.0578 | 0.0242 | 0.0665 |

The whole GPU frame rose by about 0.09 ms with one pod in this view. Changes in occlusion, native UI, clocks and scene content all contribute. These paired scene measurements cannot isolate an exact cost for the mod or establish a performance guarantee on other hardware.

The empty CPU zones averaged 0.0006 ms for pose, 0.0004 for passenger and 0.0014 for submissions. Frozen medians were 0.0009, 0.0004 and 0.0015 ms respectively, plus 0.0001 for stasis. All recorded warmed steady CPU zones returned 0 B/frame. With the cone enabled its nested CPU row measured 0.0022 ms for 200 lines. Retrieval reached three sweeps and 2,340 triangles. During the first pull the passenger row averaged about 1,309 B/frame and the arm row 29 B/frame over the mixed history. These include startup and stock work. Profile repeated activations separately before attributing recurring allocations.

### Scaling test

A synthetic 4×4 rack attached 16 copies to one cabin with 1.91 m vertical and 1.45 m lateral pitch. This stress fixture bypasses ordinary editor placement. At 22 m, 25.5° field of view and −4° elevation the background differs from the single-pod scene. Compare only within the rack. Two warmed windows per near condition, with ranges below. All 15 available crew were captured through the EVA path. One vacant spot remained.

| Occupied | Lit dots | Mod submissions CPU ms | Shared CPU shadow runs ms | Shared GPU light passes ms | GPU local shadow atlas ms |
|---|---:|---:|---:|---:|---:|
| 0 | 1,440 | 0.0087–0.0093 | 0.0037–0.0054 | 0.0754–0.0773 | 0.0276–0.0287 |
| 8 | 1,475 | 0.0103–0.0109 | 0.0205–0.0208 | 0.1312–0.1330 | 0.0680–0.0700 |
| 15 | 1,532 | 0.0089–0.0097 | 0.0265–0.0269 | 0.1352–0.1409 | 0.0729–0.0754 |
| 15 at 250 m | 0 | 0.0011 | 0.0265 | 0.1420 | 0.0715 |

The placards culled correctly at distance. The cost of lighting persisted. The 15-sleeper steady-state CPU rows measured 0 B/frame. During a separate 650-frame sample at 250 m, the selected warp stayed at 10,000×. About 18,135 simulated seconds elapsed in 1.828 player seconds. The 15 occupants remained protected, with zero active demand, no added dose or deprivation, and charge held at 18,500 J. This short sample does not establish zero warp overhead. The control does not measure the global cost of having the mod loaded.

## Original runtime review and rationale

Two independent reviews covered the runtime and asset pipeline at e24bae6f. Measurements above use the instrumented build. The review also found missing NUL termination in dynamic ImGui byte labels and an unplaced dot counted in both geometry checks. Those are corrected in this build.

1. **Prioritize distant lights.** Each lit chamber submits two soft-shadow spots (CarbonNiteNite.xml and Animation.cs). At 13 chambers, 26 requests exceed the High setting's 25 local shadow slots even before other vessel lights. Lower settings allow 4, 9 or 16. KSA's PartModelShadowCull tests scene instances against accepted lights. Compare full lighting with a projected-size cutoff and hysteresis at distance. Preserve both rail lights nearby. Verify side views, orbit at night, and other vessel lights sharing the atlas.
2. **Remove hidden geometry from submission if justified.** Animation.cs shrinks hidden pieces to 0.001 scale. PartTreeRenderData and PartModel still emit their indices. Sun shadow cascades can replay these draws. First try omitting the imprint and frost or substituting a tiny shared placeholder on visibility changes. Membership changes can rebuild the entire vessel batch. Compare idle and transition CPU costs, editor selection and mixed-pose rendering before adopting.
3. **Check temporary avatar lifetime.** Switch control away after boarding and before phase 0.80. KSA's Vehicle only renders seated crew on the controlled vessel. Animation.cs releases the avatar from that callback or on disposal, so the suit can survive while the vessel is out of view. Verify with repeated swaps and a live instance count. Consider releasing on the main-thread phase transition, cancellation and successful transfer. This is a source-level risk, unmeasured here.
4. **Profile open menus separately.** Mod.cs and Capture.cs rescan EVA candidates per vacant tube, then check live claims, hatches and connected batteries. Reuse candidates once per panel and consider using the EVA's native hash. Revalidate the target and full payment at click time. The first pull includes stock boarding and a vehicle physics rebuild. Compare warm captures and simultaneous target claims before replacing the small moving set with an index.
5. **Keep global crew hooks small.** Simulation.cs filters hashes in stock seat loops. Awake seats can be checked twice, missing roster entries can produce a linear scan, and wake transfer retries stock seat and habitat lookups. Profile mixed crews and large stations before changing the filters. Preserve the epoch updates that prevent deprivation and recovery while asleep. The empty moving set returns immediately and no continuous electricity loop runs.
6. **Retain the display cache and current arm unless a scene warrants changes.** Visible dots share one batch and write 84 bytes per cell to the instance and dent streams every frame. VACANT writes 7,560 bytes per pod. Local shadow casting is off for dots, though sun cascades can repeat the shared draw. The guide submits 200 lines per enabled pod. Arm samples use stack buffers. Test fewer finger samples and cull only against the whole reach envelope if concurrent captures become costly. Consider caching the material lookup. The profiler itself adds timing overhead when open.

## Original asset audit

The shipped GLB is 875,420 bytes, with 18 meshes, 18,091 vertices and 23,496 triangles. Four alternative 3,808-triangle imprints and one two-triangle dot are unplaced prototypes. Each tube places **8,262 triangles** across 12 opaque pieces and one six-triangle pane, before display, arm and temporary character. No degenerate geometry, zero-area UVs, out-of-range UVs, reversed face/normal pairs or materially non-unit normals were found.

| Pose | Intended triangles | Hidden triangles still submitted | Hidden share |
|---|---:|---:|---:|
| Vacant | 3,164 | 5,098 | 61.7% |
| Awake | 3,276 | 4,986 | 60.3% |
| Frozen | 8,172 | 90 | 1.1% |

The 3,808-triangle relief and 1,088 triangles of frost account for 96% of the vacant hidden count. The hull costs 2,974 triangles, the door 140 and the lamp assembly 112. Pixel coverage and GPU cost depend on the pass and viewing angle. An 18×29 relief trial would reduce each mesh to 952 triangles but had 14–16 mm 95th-percentile reconstruction error and up to 56 mm peak error. Retain the near mesh. Rebuild residual normals for any distant version.

**Textures dominate package size.** Eight 2048² UASTC/Zstd KTX2s with ten mip levels accounted for about 98.8% of the audited archive. They use 30.07 MiB on disk and about 42.67 MiB in full BC5/BC7 blocks shared across all pods. A 1024 vessel cap reduces bound blocks to about 10.67 MiB. The game still decodes the full files before applying the cap. These figures exclude allocation padding, host copies and staging. The two atlases have 96.75% and 98.25% UV coverage, so repacking has little upside.

| Proposed experiment | KTX2 payload | GPU blocks at full setting | Verification |
|---|---:|---:|---|
| Current eight 2K maps | 30.07 MiB | 42.67 MiB | Shipped files and format math |
| BC4 for both emissives at 2K | 30.07 MiB | 37.33 MiB | Offline libktx transcode succeeded |
| BC4 base emissive 1024 and pose emissive 512, both ORM 1024 | ~21.38 MiB | ~24.83 MiB | Projection from existing mips |

Both emissive masters are grayscale and KSA's mesh and ray-tracing paths read red. Offline high-quality BC4 RMS errors were 0.42 and 0.21 on a 0–255 scale. First test sidecar family 4 and update art/encode.py to preserve it. Then downsample runtime outputs while retaining source artwork. Check placard color, frost, night lamps, far mips and highlights on worn paint before approving smaller maps. Preserve the BC5 red/alpha normal packing and all ORM channels. Avoid reducing pose diffuse or normals first. The pose atlas already halves vertical detail relative to the input studies. Narrow island gutters can bleed in small mips. Preserve the arm's atlas patch coordinates.

Offline scripts in art/finish.py, poses.py and encode.py keep multiple large arrays. Use scoped float32 intermediates and reusable encoding buffers if authoring memory becomes a bottleneck. They do not run in the game. The later implementation and measurements are recorded above.
