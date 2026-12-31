---
type: Verification
description: Local native assembly tests, harness scenarios and visual checks for the cryotube.
---
# Local checks

From the root run `dotnet run --project mods/carbon-nite-nite/tests/HostChecks.csproj -c Release`. Compilation uses the pinned DLLs. KSA's reflection scanner needs the remaining runtime dependencies from a matching game installation at KSA_GAME_DIR or the default Windows location. The isolated process creates a native seat and module tree with unrendered subparts, one roster kitten, a wearer and a vehicle identity. It tests the real XML readers, state writer, crew and forecast counts, EVA and transfer guards, pose changes, stale assignments, the inclusive 10 m boundary, invalid positions and a simulated year between health timestamps. This does not launch the game or run a full vehicle solver.

Run `python mods/carbon-nite-nite/tests/check.py --source-only` for the authored inputs and omit the flag after export to check GLB and KTX2. Run art/inspect_library.py in Blender to check UVs, normals, file paths and triangles.

# Game scenarios

Use a fresh isolated harness instance. Run `harness/ksa-agent --mod carbon-nite-nite run NAME --check` for validation. After export run the harness with `launch --build` and run each scenario without the check flag.

- **editor** places the cryotube on a stock tank and checks the radial connection.
- **cycle** spawns cryo-cabin, sends a kitten on EVA, retrieves them, verifies the EVA lock, demand and dose, captures boarding, foil and frost and checks demand after waking.
- **range** uses the default Earth launch pad coordinates. It tests rejection from behind, captures the right-click menu, moves the target out of reach before contact and then retrieves it from roughly 9 m. Start with no other EVA kittens in the system.
- **save** saves CarbonFlight, wakes the passenger, reloads the flight, checks identity and protection, and wakes the passenger again.

Commands use the controlled vessel. `cryo.state` reports readiness, tube occupants, progress, active demand, exposure, deprivation and EVA status. `cryo.eva` queues a free test kitten through the chamber hatch. `cryo.popup` requests the native right-click menu. `cryo.sleep` optionally takes an EVA name. `cryo.wake` reverses the cycle. Both actions accept a zero-based index and default to the first tube.

## Known issues and verification status

KSA 2026.12.16.6121 on Windows. Release build, stage validation, asset checks, host checks and the four live scenarios passed. The harness verified an aligned hatch, original occupant after reload, zero sleeping demand, unchanged exposure during the cycle and restored demand after wake. The selector and extended arm are visible in the range screenshots. A separate ImGui pointer check opened Details, expanded the dropdown, selected the EVA at 9.1 m and clicked Enter stasis. The selected identity matched the protected occupant. KSA blocks screenshots in the editor, so use the returned attachment data. Test multiple units on a rotating craft and verify high-warp consumption in a mixed crew before release. The Blender preview approximates the game glass and omits point-light simulation.
