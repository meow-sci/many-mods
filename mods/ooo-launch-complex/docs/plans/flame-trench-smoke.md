---
type: Plan
title: Flame trench exhaust and ground cloud
description: Site geometry, stock volumetric plume-trail reuse, lifetime and performance validation for solid motor launches at LC-1.
---

# Flame trench exhaust and ground cloud

## Research and design

The spaceport has one east-facing, firebrick-lined trench. NASA's descriptions of [the sloping flame deflector](https://www.nasa.gov/humans-in-space/launch-pad-39b-flame-trench-nears-completion/) and [the deluge system](https://www.nasa.gov/centers-and-facilities/kennedy/pad-39b-water-flow-test-comes-through-loud-and-clear/) describe exhaust being directed through the trench and water being delivered to the deflector and launch deck. [Ground-cloud observations](https://ntrs.nasa.gov/api/citations/19850002149/downloads/19850002149.pdf#page=192) inform the expanding, turbulent cloud and its gradual rise and drift. The final design uses the rocket's native plume-trail lifetime and expansion settings.

The public [MLM overview](https://github.com/LPATAN1/MLM) was consulted for the general concept of matching pad water and launch timing and the cost of successive launch effects. All implementation and artwork for OWW are independent and based on the pinned KSA interfaces, existing OWW scene and this repository's particle ownership patterns.

KSA's `RocketNozzle.TryResolvePlume` selects the exhaust representation from its reaction. Some APCP solid motors use only the stock volumetric trail; DoubleBase motors can use only the volumetric exhaust. Existing raymarchers clip view rays against opaque scene depth. Stock trail physics has no site-collision or deflection API. The design preserves the game's actual engine exhaust and creates a visually continuous, Earth-fixed flow from the impact point through OWW's deflector and trench. It does not rewrite native trail geometry or shared nozzle assets.

## Coordinate and emission model

Use `SiteFrame` metres east, north and up. `Content/layout.json` and `art/complex/m_pad.py` own the physical dimensions. In the current layout:

| Location | Corresponding geometry |
| --- | --- |
| Platform opening | 10 × 10 m, deck at 8 m |
| Deflector crest | X −5.5 m, Z 5.5 m |
| Arc tangent | X 6 m, Z 0.78 m |
| Bay end | X 12.3 m |
| Trench clear half-width | 4.98 m |
| Trench mouth | X 78 m |

Sample live solid-motor nozzle thrust, exhaust origin and direction at the safe main-thread vehicle join. Project expanding nozzle rays through the opening into the curved deflector, rejecting misses, inactive motors, offsite vehicles and firing far above the pad. Aggregate captured thrust and the impact location, with attenuation as the rising craft leaves the opening. Establish the flow only at the pad rather than along arbitrary runway or platform positions. Use site-fixed positions and local offsets in the celestial body-fixed frame, with state cleared on world replacement.

### Initial prototype targets

The first prototype explored three spatial and temporal stages with individual native particles. The following targets are retained as design history.

| Stage | Visual and motion | Starting emission budget |
| --- | --- | --- |
| Deflector | Small warm lobes following the slope and turning east, overlapping the incident exhaust | 24–36 births/s, 0.12–0.22 s life |
| Trench | Fast pale-gray and white flow confined to the channel, with a delayed leading front and trailing cutoff | 34–46 births/s, 0.55–0.75 s life |
| Outlet | Cool, irregular lobes moving away from the mouth, broadening, lifting and dispersing | 2–4 births/s, 14–22 s life |

Use a few native volumetric emitter handles per pad, sharing the activity of all nozzles. Scope updates and particle ownership to the current Earth site. Use deterministic time-based emission, varied size and lifetime, localized emission and gentle simulated drift; allow the game's native light scattering and occlusion to shade the cloud. Restrict the near detail and overlap, then use distance-based emission reductions. Prefer concise frame work and bounded particle slots over per-engine emitters or custom passes.

KSA 2026.12.7.6067 has a shared emitter pool and per-emitter particle counts reduced by the game's particle quality. Retain per-layer budget and lifespan limits and check availability before allocation. With graphics particles disabled, the local preference disabled, or the site invalid, stop and release only this feature's owned emitters. Under pause, emit no new particles; large time steps must not create accumulated catch-up bursts. Clear the owned handles before game disposal.

Before selecting the outlet implementation, compare the native volumetric particle prototype with a synthetic, site-fixed plume-trail experiment. The trail renderer already manages segmentation and merging, so test whether several independently curved or circular paths can produce a coherent expanding cloud within the native segment budget. Check both visual continuity and cost. Select the approach with the best measured appearance, performance and safe lifetime ownership for the production feature.

The trail experiment can use the public `PlumeTrailEmitterState`, `PlumeSegmentStore`, `PlumeSegmentMaintenance` and `PlumeTrailUploadBuilder` interfaces. Keep the synthetic paths in a private store, close each irregular loop, let native ages, wind drift, merging and level-of-detail selection operate, and append the native packed segments to available space in the existing trail renderer's upload. The private store allows a toggle to clear the OWW cloud immediately. Native merging operates on connected trail junctions; overlapping independent paths still combine in the volumetric density field. Validate native segment and upload limits, and include the trail preprocessing/raymarching GPU passes in the profile.

The native trail trial produced an expanding, coherent outlet cloud, and the individual volumetric particle prototype formed small separated puffs. Linked native trail paths were then used through the channel as well. The first larger-channel candidate used native trails for both stages:

- An 85 m/s delayed source front advances down the 78 m trench. Paths may begin immediately at ignition and are generated at up to five per second while the source is active. The initial tube grows from about 1.9 m at the crest to 3.4 m at the tangent and 5.2 m in the open channel. The channel's expansion limit is about 6.4 m, release speed is 34–46 m/s, and nominal lifetime is under one second.
- Outlet loops have different irregular ellipses and orientations, initial tube radii 5–7.8 m, expansion limits 28–42 m, release speeds 45–64 m/s and 10–19 m/s initial lift. Their nominal lifetimes are 16–22 seconds. The native renderer blends overlaps; the packed heat of the outlet remains zero.
- The shared private store is capped at 160 segments, with space reserved for the channel. Native maintenance runs at a bounded 20 Hz simulation cadence. The private uploader appends only its selected segments after stock trails, leaving room for explosion volumes. The stock particle and trail systems remain in place, and the prototype particle renderer is retired.

The first wide ascent review revealed that the 55 m capture cutoff and sub-second channel lifetime removed the ground flow while the rocket was still near the launch tower. The subsequent revision extends the capture cone to 170 m, retaining full near-field strength up to 25 m and attenuating with the slant distance and actual aperture overlap. Fast paths last 0.75–1.05 s; an additional slower native path layer lasts 9–12 s and retains the filled channel during ascent. The outlet begins at the mouth and grows its elongated, overlapping trail loops toward a 72 m downstream sweep with 26–32 s nominal life. The wider ends of those loops form large turbulent lobes with higher eastward release velocity and lift. The revised cap is 192 private segments, with space reserved to continue the channel during the burn and the same 20 Hz native maintenance ceiling.

### Current connected native trail

At the owner's next review, the preferred design became one continuously sampled native trail from the deflector through the trench and into a broad horizontal loop outside the mouth, with the firing rocket's own plume-trail template. The pinned `DefaultPlumeTrail` has a nominal lifetime of 420 simulation seconds, 400 m end radius, density multiplier 1, and white color. Use the actual firing motor's effective trail where available and the default solid trail otherwise. Native `PlumeTrailSettings` govern merging, expansion and wind. Match the nominal stock lifetime and allow native wind-driven fade age to determine actual persistence. The synthetic release velocity and initial width reflect the redirected gas in the trench. The linked, incremental path limits segment duplication while retaining stock-like expansion and lifetime. Already-born records survive accelerated simulation and camera movement. Large steps may suppress fresh path sampling.

The path continues 32 m east of the mouth before entering a 32 m radius horizontal circle, sampled every 7.5 m at the outlet as the actual intercepted flow arrives. It can repeat the circle during sustained thrust. The existing stock trail renderer draws the connected route with its usual volumetric shading. The private native store caps records at 192 and leaves stock trails and explosions their existing upload capacity.

## Settings and verification

`SETTINGS > FLAME TRENCH SMOKE` is enabled by default and saved as a local preference. Existing settings files without the field use the enabled default. Turning it off stops and clears the effect. Resetting the HUD layout preserves the preference.

- Geometry and lifetime checks cover firing rays through the opening, edge cases, weak and distant feed, eastward arrival, shutdown and bounded state.
- Use a reproducible native SRB launch at LC-1 and test ignition, plume progression, mouth emergence, ascent, decay, disable during launch and decay, and no smoke away from the site. Capture views from the side of the trench, the outlet and above the pad.
- Use identical scenes, weather, camera, graphics and uncapped measurement windows for enabled and disabled measurements. Collect median and P95 whole-frame CPU and GPU durations, the native particle compute and screenspace GPU passes, and direct feature update/spawn timing and allocation counters. Include a close view and a representative distant view; report measurement noise and dropped samples.
- Target zero steady-state managed allocation, at most 0.05 ms median and 0.15 ms P95 feature CPU work, and at most 0.5 ms median and 1 ms P95 additional GPU time at 1920 × 1080 in representative views. Treat those as targets to tune against rather than evidence until the actual profile has run.

## Validation of the first larger-channel candidate

The native-only, larger-channel candidate passed the 248-step `complex-trench-smoke` scenario on KSA 2026.12.7.6067, including real ignition of the stock five-part Size E APCP craft, delayed channel flow and outlet cloud, camera and auxiliary-view changes, natural expiry, the actual Settings toggle at 960 × 540, and an intact SRB launch away from LC-1. The active scene had 36 private segments (13 channel, 23 outlet), the tail had 49 with 78 native merges recorded, and 37 remained at ten seconds. All had expired at approximately 35 seconds. The test confirmed the disabled effect stopped work and did not alter the stock plume.

The desktop permitted a 960 × 540 steady framebuffer for the matched profile. Warmed, scaled 1920 × 1080 captures provide higher-resolution visual evidence. In the same paused firing scene, two 200-frame uncapped windows gave whole GPU medians of 3.632–3.642 ms enabled and 3.527–3.531 ms disabled (approximately +0.11 ms); P95 increased by 0.06–0.11 ms. Direct steady native-trail processing measured 0.0072 ms median and 0.0298 ms P95 while active, and 0.0092/0.0446 ms in the lingering tail. These results meet the representative time targets at the tested resolution. Native segment creation/maintenance allocate during the first emission and advancing simulation (1.71 MB cumulative over two launches); the paired paused samples showed no growth in native allocations, and disabled source/native counters and allocations remained fixed. First-emission CPU samples were higher than the steady values. See the [test guide](../game-tests.md#flame-trench-smoke) for reproduction and comparator results.

## Persistent trench and elongated outlet trial

At the five-second checkpoint of the extended capture and residual-steam revision, the intact SRB reached 120.3 m radar altitude while the trench still received exhaust. There were 8 fast and 28 slow channel segments, 79 outlet segments, and a 72 m outlet extent. The matching wide view revealed a connected ground cloud. At ten seconds the source was zero, with 17 residual channel and 118 outlet segments. All private segments expired by the 50-second checkpoint. The exact held-view additional GPU median was approximately 0.89 ms at 960 × 540; the dynamic firing profile gave a similar delta. Native trail processing remained below 0.11 ms P95 in the measured advancing window. The disabled setting retained zero incremental feature work. This trial passed all 326 scenario steps and 131 assertions. A further LOD and segment reduction produced similar visuals but cost approximately 1.13–1.23 ms of additional GPU median time. These trials were superseded by the connected native trail.

## Connected trail validation

The single-chain candidate passed 421/421 live scenario steps with 179 assertions on the pinned game. At five seconds the actual APCP rocket was intact, feeding one connected path with a completed horizontal circle, a 249.5 m sampled centerline and 95.9 m outlet extent. The private store held 28 records, of which 21 were appended in the near view. The native records confirmed the 420-second lifetime, 400 m end radius and density 1. The source stopped by ten seconds, but its stored plume continued expanding and drifting alongside the rocket trail.

| Simulated age | Ground trail records | Stock rocket trail records |
| --- | ---: | ---: |
| 15 s | 20 | 57 |
| 30 s | 12 | 17 |
| 60 s | 8 | 14 |
| 120 s | 5 | 14 |
| 180 s | 5 | 13 |
| 210 s | 4 | 9 |
| 240 s | 0 | 0 |
| 450 s | 0 | 0 |

The SRB was removed at 15 seconds to end further stock emission. The ground and airborne records naturally decayed under accelerated simulation without clearing either store. Native wind-driven fade shortened actual visibility below the nominal 420 seconds. An actual settings click cleared only the private store, leaving the seven stock records intact, and a separate offsite APCP burn generated 13 stock records and zero private records.

At a physical 960 × 540 framebuffer, the matched, held-camera GPU median increase was 0.062–0.075 ms and P95 increase 0.077–0.088 ms. Adjacent live firing windows measured +0.196 ms median and +0.297 ms P95. Direct private trail work measured 0.009 ms median and 0.0392 ms P95, including the native store maintenance and upload. The advancing window allocated 30,552 bytes across nine maintenance calls. Paused measurement windows allocated zero bytes. The longer accelerated aging scenario accumulated 6.48 MB across 1,877 maintenance calls. The warmed visual captures were scaled to 1920 × 1080. See the [game test guide](../game-tests.md#flame-trench-smoke) for reproduction.
