---
type: Verification
description: Reproduce the offline checks, Luna EVA scenarios, overlap fixtures and profiler captures.
---
# Verification

Tested on Windows with KSA 2026.12.16.6121 and StarMap 0.5.4. Run from the repository root.

## Release and offline checks

```powershell
dotnet build mods/one-small-step/OneSmallStep.slnx -c Release
dotnet run --no-build -c Release --project mods/one-small-step/tests/OneSmallStep.Tests.csproj
python tools/release/validate-stage.py artifacts/stage/one-small-step --mod-id one-small-step --project mods/one-small-step/OneSmallStep.csproj
```

The console suite checks the selector over 100,000 draws, repeated textures, ring retention, overlap wear, bounded save decoding, future versions and steady-state allocations.

## Isolated game

Use the default harness instance with the stock Rocket. The save scenario writes the disposable slot `one-small-step-test`. The Python fixtures temporarily replace its footprint file and restore the original in a finally block. Keep the KSA window visible and the stock profiler closed when starting each measurement.

```powershell
harness/ksa-agent.cmd --mod one-small-step setup --profile high
harness/ksa-agent.cmd --mod one-small-step launch --profile high
harness/ksa-agent.cmd --mod one-small-step run walk
harness/ksa-agent.cmd --mod one-small-step run slow
harness/ksa-agent.cmd --mod one-small-step run save
harness/ksa-agent.cmd --mod one-small-step run profile
python -B mods/one-small-step/tests/game/crossings.py
python -B mods/one-small-step/tests/game/capacity.py
harness/ksa-agent.cmd --mod one-small-step stop
```

- **Walk** checks both feet, idle counts, rendering and a 90% full-print setting. Inspect the trail at walking distance and a single print up close. The lit lip should break up along the perimeter and the inner shadow should follow the sun.
- **Slow** walks out and back, stops, jumps and sprints. The test recorded 0.41 m/s on the outward walk and 4.29 m/s on the sprint. The count stayed constant while stopped and during the sampled airborne interval.
- **Save** keeps three prints, clears memory, reloads, shrinks to two and disables tracking at zero.
- **Crossings** uses the real saved ground plane with synthetic rotations of 25° and 90°, plus stacks of three and six treads. Inspect `.harness/cross-*.png` for surviving older ribs outside the intersection and a readable newest tread inside it.
- **Profile and capacity** use the built-in CPU and GPU profiler. The synthetic grid puts all 8,192 instances in view at 50 m, then moves the camera to 250 m to check culling.

## Results from the relief shader build

Averages in milliseconds from one run on this machine, after warm-up. The profiler reported 299 CPU frames and 300 GPU frames per window.

| Scene | OneSmallStep.Sample CPU | OneSmallStep.Draw CPU | One Small Step GPU |
| --- | ---: | ---: | ---: |
| Moving EVA | 0.0030 | 0.0106 | 0.0073 |
| 19 visible prints | 0.0002 | 0.0114 | 0.0063 |
| 8,192 visible | 0.0002 | 0.4540 | 0.0515 |
| 8,192 retained, none visible | 0.0002 | 0.0013 | 0 |

Both measured CPU scopes reported 0 allocated bytes per frame. These numbers exclude initialization, save I/O, resizing, test command serialization and the settings window. Results vary with hardware, screen coverage and game load.

## Harness commands

Use `harness/ksa-agent.cmd --mod one-small-step call` followed by one of these commands.

- `steps.state` reports counters, settings, locomotion, save status, faults and profiler windows.
- `steps.eva` finds an EVA kitten or starts an EVA from the stock Rocket. Wait for the spawn before querying again.
- `steps.settings` accepts session overrides for `retain`, `save`, `fullPercent`, `window` and `clear`.
- `steps.testSpeed speed=0.45` temporarily changes the game's walking speed. Omit the argument to restore the original tuning.
- `steps.inspect back=1 fov=7` points the free camera at the second newest print. Zero selects the newest.
