---
type: Test guide
title: Foldpaw in-game checks
description: Serial game tests for aiming, holding, linked views, crossing, movement and teardown.
---

# Run

Use the standard high profile at 1280 × 720. The pointer checks depend on that resolution. From the repository root run each command after the previous one finishes, with no other KSA harness running.

```sh
harness/ksa-agent --mod foldpaw launch --profile high --build
harness/ksa-agent --mod foldpaw run controls
harness/ksa-agent --mod foldpaw run pair
harness/ksa-agent --mod foldpaw run mist
harness/ksa-agent --mod foldpaw run split
harness/ksa-agent --mod foldpaw run walk
harness/ksa-agent --mod foldpaw run jump
harness/ksa-agent --mod foldpaw run traversal
harness/ksa-agent --mod foldpaw stop
```

The scripts use the isolated startup Rocket, leave the kitten on EVA for reuse and stow the device. No save is required. All seven passed on Windows, KSA 2026.12.16.6121, StarMap 0.5.4, 2026-12-24. The first physics-only proof also crossed on Earth. The final round trip ran on Mars, now explicit in the fixture.

| Scenario | Evidence |
|---|---|
| controls | ImGui P, two game-routed pointer clicks, pink then yellow, O clears, P stows. Inspect HUD and scene captures. |
| pair | Both camera slots, native pipeline, held model and next charge. Overlap rejection, replacement, reset and release. |
| mist | A pulsing first shot with no camera slot, then two shots from a fixed camera while simulation time is paused. Compare drift-a and drift-b for smoke and spark movement. Check edge for visible depth. |
| split | Pause just before handoff, check for mapped draw calls before any physical crossing, then advance past the plane. Look at both screenshots for occlusion. A local rock can obscure one gate. |
| walk | Native TranslateForward through a right-angle pair, speed preservation and a −90° orbit turn. |
| jump | Native TranslateForward and TranslateUp, arrival above ground with the expected speed. |
| traversal | Two directed impulses, exactly one crossing each way, speed change below 0.00001 m/s. Uses simulation time to avoid frame-rate dependence. |

# Bridge commands

- `foldpaw.kitten` requests EVA or selects an existing EVA. Call again after a few frames to obtain the ID.
- `foldpaw.equip enabled=true|false` and `foldpaw.clear` use the keyboard actions' methods.
- `foldpaw.fire east=2 north=0` selects a terrain point in local metres and uses the normal placement and shot logic. The controls scenario also exercises ray picking.
- `foldpaw.launch pink=true speed=5 up=1.1` injects a single CCF velocity in m/s toward a placed gate. It never calls the crossing detector.
- `foldpaw.state` reports equip and gate flags, charge, distances, speed, terrain clearance, hand draw, leased views, pipeline readiness, mapped draw count, last crossing and faults.

Managed checks cover transforms, aperture misses, reverse entry, overshoot, arm reach and alignment. They cannot verify skinning, terrain interaction or visual clipping. Check extreme camera angles, other mods competing for camera slots and unusual suit cosmetics manually.
