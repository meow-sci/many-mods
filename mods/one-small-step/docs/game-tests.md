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

The console suite checks the selector over 100,000 draws, repeat suppression, group bounds through ring wraps, dirty slot propagation, overlap wear, jump detection and paired retention, legacy and corrupt saves, future versions and steady-state allocations.

## Isolated game

Use the default harness instance with the stock Rocket. Save, landing, tumble and mars write the disposable slots `one-small-step-test`, `one-small-step-landing`, `one-small-step-tumble` and `one-small-step-mars`. The capacity test also writes `one-small-step-capacity`. The Python fixtures temporarily s’s footprint file and restore the original in a finally block. Keep the KSA window visible and the stock profiler closed when starting each measurement.

```powershell
harness/ksa-agent.cmd --mod one-small-step setup --profile high
harness/ksa-agent.cmd --mod one-small-step launch --profile high
harness/ksa-agent.cmd --mod one-small-step run walk
harness/ksa-agent.cmd --mod one-small-step run slow
harness/ksa-agent.cmd --mod one-small-step run landing
harness/ksa-agent.cmd --mod one-small-step run tumble
harness/ksa-agent.cmd --mod one-small-step run save
harness/ksa-agent.cmd --mod one-small-step run profile
python -B mods/one-small-step/tests/game/crossings.py
python -B mods/one-small-step/tests/game/soles.py
python -B mods/one-small-step/tests/game/soles.py --landing
python -B mods/one-small-step/tests/game/soles.py --impacts
python -B mods/one-small-step/tests/game/soles.py --soft-impacts
python -B mods/one-small-step/tests/game/zoom.py
python -B mods/one-small-step/tests/game/capacity.py
harness/ksa-agent.cmd --mod one-small-step run mars
python -B mods/one-small-step/tests/game/soles.py --mars --soft-impacts
python -B mods/one-small-step/tests/game/soles.py --mars --impacts
python -B mods/one-small-step/tests/game/soles.py --mars
python -B mods/one-small-step/tests/game/soles.py --mars --landing
harness/ksa-agent.cmd --mod one-small-step stop
```

- **Walk** checks both feet, idle counts, rendering and a 90% full-print setting. Inspect the trail at walking distance and a single print up close. The lit lip should break up along the perimeter and the inner shadow should follow the sun.
- **Slow** walks out and back, stops, jumps and sprints. The test recorded 0.41 m/s on the outward walk and 3.25 m/s on the sprint. The count stayed constant while stopped and during the sampled airborne interval.
- **Landing** jumps from rest on Luna immediately after clearing the per-kitten state. This checks the first airborne pose without a prior grounded sample. It checks zero prints through flight, two on touchdown, two after save/load and zero after shrinking to one slot. The slow scenario also checks that walking away never emits a second pair. Offline tests cover a tumble, bad alignment and unrelated flight.
- **Tumble** drops the kitten inverted at low speed, back first, sliding and face first on Luna. Check the [impact captures](media/tumble.webp) for separate helmet, torso and limb hollows, a tapered scrape, and two paws beside the visor. Each first impact must create one mark and no landing pair. Check the slide promptly because the 8 m/s skid can launch the kitten again. The other drops include a longer recovery check. The camera selects the first retained impact even if a recovery step follows. The scenario reloads the faceplant and verifies the tile and draw count. The host test also checks the saved mirror bit and wear.
- **Soles** arranges the [walking IDs on Luna](media/screen2.webp) in reading order. Compare the two rows with the [side-lit proof](media/soles.png). Use `--landing` for the [landing pair](media/landing.webp) from the eleventh cell. Check both galleries for stronger lit edges and deeper shadows while preserving distinct ribs, worn patches and the mirrored left sole.
- **Impact wear** uses `soles.py --impacts` to load [all 18 tiles](media/impact-wear.webp) in a version 4 test save. Each column shows the same layout and force with three different wear patterns. The host suite checks all 12 possible rolls per contact type, verifies that the masks differ and reloads their saved tiles and overlap wear.
- **Soft impacts** repeats the gallery at force 96/255 instead of 240/255 and mirrors the stationary marks. In `.harness/soft-impacts.png`, look for distinct body hollows, paw pads beside each visor and sunlit edges on the drag grooves. Compare with `.harness/impact-wear.png` for deeper hard hits.
- **Zoom** compares a controlled line of 37 full bootprints at 4, 9 and 16 m from above and 6 m at a shallower angle. Use `--before` for the reference build and reuse the same saved slot for the comparison. Add `--mars` after running the mars scenario. Check `.harness/zoom-*.png` for a readable trail at 6–9 m, natural fading at 16 m and no dark outline or extra width. Compare the walk scenario for a live trail with variable wear.
- **Mars** saves three walking prints at 09:00 local solar time. Use the same slot across builds. Compare the `.harness/mars-*.png` galleries for distinct visor dents, paw pads and grooves among the rocks, then check the walking and landing treads on the same ground.
- **Save** keeps three prints, clears memory, reloads, shrinks to two and disables tracking at zero.
- **Crossings** uses the real saved ground plane with synthetic rotations of 25° and 90°, plus stacks of three and six treads. Inspect `.harness/cross-*.png` for surviving older ribs outside the intersection and a readable newest tread inside it.
- **Profile and capacity** use the built-in CPU and GPU profiler. Starting at the 2,048 default, the capacity test changes only the save limit to 8,196 and verifies the memory limit follows. It saves the synthetic grid in game, clears memory and reloads all 8,196 prints. It puts them in view at 50 m, then moves the camera to 250 m and back. It asserts that the upload counter remains unchanged and that contiguous visible groups merge into one draw.

## Results with resident instances

Averages in milliseconds from the original 8,192-limit movement and capacity scenarios on this machine, after warm-up. The profiler reported 299 CPU frames and 300 GPU frames per window.

| Scene | OneSmallStep.Sample CPU | OneSmallStep.Draw CPU | One Small Step GPU |
| --- | ---: | ---: | ---: |
| Moving EVA | 0.0018 | 0.0075 | 0.0067 |
| 14 submitted prints | 0.0009 | 0.0067 | 0.0067 |
| 8,192 visible | 0.0011 | 0.0165 | 0.0345 |
| 8,192 retained, none visible | 0.0010 | 0.0009 | 0 |

The original 8,192-print benchmark averaged 0.4540 ms CPU and 0.0515 ms GPU. The optimized draw includes nested Cull, Upload and Submit scopes that averaged 0.0079, 0.0004 and 0.0069 ms. Repeated runs varied with load. The 8,192-instance grid required one draw and no additional instance uploads during measurement.

With the tumble textures installed, a repeat with 8,196 bootprints visible averaged 0.0133 ms CPU for Draw and 0.0434 ms GPU. With those marks out of range Draw averaged 0.0013 ms CPU and skipped GPU work. The walking test averaged 0.0019 ms for Sample. The host allocation loop also exercises a mixture of walking and tumble marks.

All measured CPU scopes reported 0 allocated bytes per frame. These numbers exclude initialization, save I/O, resizing, test command serialization and the settings window. Results vary with hardware, screen coverage and game load.

## Save size

Version 2 uses 14 bytes plus 50 bytes and the UTF-8 body ID per print before gzip. Versions 3 and 4 add two bytes per tumble and leave the boot record size unchanged. The reproducible synthetic Luna walk in the console suite used 110,606 bytes for 2,048 records and compressed to 101,353 bytes. Other routes vary. The in-game counters at the same limit reported 279,296 bytes of managed array payload and 327,680 bytes of mapped instances for two frames, excluding array headers, textures and pipeline resources.

## Harness commands

Use `harness/ksa-agent.cmd --mod one-small-step call` followed by one of these commands.

- `steps.state` reports counters, the last tumble texture ID and base layout and terrain-relative inward and lateral speeds in m/s, settings, locomotion, save status, faults and profiler windows.
- `steps.eva` finds an EVA kitten or starts an EVA from the stock Rocket. Wait for the spawn before querying again.
- `steps.settings` accepts session overrides for `retain`, `save`, `fullPercent`, `window` and `clear`.
- `steps.testSpeed speed=0.45` temporarily changes the game's walking speed. Omit the argument to restore the original tuning.
- `steps.inspect back=1 fov=7` points the free camera at the second newest print. Zero selects the newest. Use `oldest=true` to frame the first retained mark. Add `through=9` to centre an overhead view between the selected mark and the tenth newest. Use `steps.inspect landing=true fov=11` to centre the latest landing pair.

## Coexistence

Run the [three-mod checks](../../magic-legs/docs/game-tests.md#terrain-contacts-with-all-three-mods) and repeat walk, landing, tumble and save with Magic Legs loaded. Check that EVA contacts produce only One Small Step prints. Check steps.state for a private library under this mod's own directory.
