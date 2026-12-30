---
type: Validation Guide
title: Magic Legs performance
description: Reproduce the optional CPU, managed allocation and shared GPU measurements for idle flight, touchdown and loaded suspension.
---

# Magic Legs performance

## Measurements

KSA 2026.12.16.6121, StarMap 0.5.4, Windows, isolated low profile, 960×540. The reference was commit `54b93419` with the same measurement hooks. Both runs used the stock 31-part, 15.7 t lunar fixture with four legs. These are paired local measurements. Timing depends on the host, scene, camera, UI scale, frame pacing and JIT warm-up.

| Work measured | Before | After |
|---|---:|---:|
| Idle HUD hook without deployed legs, median | 2.9 µs | 0.7 µs |
| Loaded HUD, median / p95 | 87.1 / 111.2 µs | 51.1 / 74.2 µs |
| Map within HUD, median | 45.1 µs | 9.1 µs |
| Loaded physics prefix, median / p95 | 39.8 / 56.3 µs | 33.3 / 44.7 µs |
| Four repeated drops, range of per-step medians | 33.5–33.8 µs | 26.2–26.4 µs |
| Four repeated drops, range of per-step p95s | 49.9–61.7 µs | 38.2–42.7 µs |
| HUD and joined update, managed bytes per loaded frame | 112 + 48 | 0 + 0 |
| Settings window open, managed bytes per frame | 1,848 | 0 |
| HUD command entries / frame | 43 | 3 |
| HUD vertices / frame, rounded | 4,816 | 3,824 |

The loaded window covered 137 HUD frames and 310 baseline or 306 optimized physics prefixes. The settings sample covered 67 frames. Physics step and reporting hooks were already free of steady-state managed allocations. These figures exclude native memory, driver work, other threads, profiler setup and JSON serialization. Changes to the global settings record, loading craft, deployment, growth of reusable buffers and layout saves can still allocate. For example, in each repeated drop the prefix allocated 520 bytes in total for the fresh rig and its arrays, up from 408 bytes. The joined update allocated 144 bytes per repeated drop. In a separate game-free check, 256 warm steps with 16 legs and changing limits allocated zero managed bytes.

KSA draws all ImGui in one Vulkan UI pass. Its median GPU time was 109.7 µs before and 111.1 µs after during loaded flight. This measures the entire UI. The runs do not demonstrate a GPU timing improvement. The command and vertex counts are from the two Magic Legs draw lists before backend merging, excluding popups, hover leaders and the separate settings window. Values close to the ends of the meters may still require a clip change.

## What changed

* A weak deployment list supports allocation-free joined updates. Active per-leg factors are value types. Each physics step recomputes the geometry and body response. It searches nearby statics once per pad and tests the nine sample points against the resulting shapes. A bounded implicit solve avoids unnecessary force evaluations.
* HUD text uses the game's UTF-8 formatting path. The map filters stock legs before looking them up, projects each box once and skips tiny outlines. Most fills use rounded geometry within the existing clip region. The console formats live values in temporary spans.
* Idle hooks return early when no deployed legs are registered. The HUD and console retain their interaction, visibility and permission checks.

## Reproduce from the repository root

Use a fresh harness instance. The opt-in flag adds `tests/Perf.cs` and timing scopes only to the instrumented build. It does not change the distribution workflow. Run the normal build again before packaging.

```powershell
$env:MagicLegsProfile = 'true'
try {
    harness\ksa-agent.cmd --mod magic-legs launch --build
    harness\ksa-agent.cmd --mod magic-legs run mods/magic-legs/tests/profile.json
} finally {
    harness\ksa-agent.cmd --mod magic-legs stop
    Remove-Item Env:\MagicLegsProfile
}
dotnet build mods/magic-legs/MagicLegs.slnx -c Release --no-incremental
dotnet run -c Release --project mods/magic-legs/tests/MagicLegs.Tests --no-build
```

Inspect the scenario report under `.harness/out`. Each saved sample includes call count, total managed bytes and mean, median and p95 time in microseconds. Divide HUD commands and vertices by the number of visible HUD frames. `Before` includes `Probe`, `Stop` and `Solve`. `Detect` may also call `Probe`. Avoid summing nested measurements. The first touchdown can include JIT work. Compare the four repeated drops separately.

For a custom sample, call `legs.profile start=true`, perform the action and call `legs.profile start=false`. The instrumented build brackets the main-thread HUD, Settings and joined update with named CPU profiler zones. Worker scopes use local timestamps and per-thread GC counters. The GPU probe reads the latest complete KSA UI zone and restores the previous profiler switch when the sample ends. Each phase retains up to 8,192 samples.
