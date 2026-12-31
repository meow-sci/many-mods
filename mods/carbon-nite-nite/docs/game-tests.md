---
type: Verification
description: Local native assembly tests, harness scenarios and visual checks for the cryotube.
---
# Local checks

From the root run `dotnet run --project mods/carbon-nite-nite/tests/HostChecks.csproj -c Release`. Compilation uses the pinned DLLs. KSA's reflection scanner needs the remaining runtime dependencies from a matching game installation at KSA_GAME_DIR or the default Windows location. The isolated process creates a native seat and module tree with unrendered subparts, one roster kitten, a wearer and a vehicle identity. It tests the real XML readers, state writer, crew and forecast counts, EVA and transfer guards, pose changes, stale assignments and a simulated year between health timestamps. This does not launch the game or run a full vehicle solver.

Run `python mods/carbon-nite-nite/tests/check.py --source-only` for the authored inputs and omit the flag after export to check GLB and KTX2. Run art/inspect_library.py in Blender to check UVs, normals, file paths and triangles.

# Game scenarios

Use a fresh isolated harness instance. Run `harness/ksa-agent --mod carbon-nite-nite run NAME --check` for validation. After export run the harness with `launch --build` and run each scenario without the check flag.

- **editor** places the cryotube on a stock tank and checks the radial connection.
- **cycle** spawns cryo-cabin, assigns a kitten, verifies the EVA lock, demand and dose, captures boarding, foil and frost and checks demand after waking.
- **save** saves CarbonFlight, wakes the passenger, reloads the flight, checks identity and protection, and wakes the passenger again.

Commands use the controlled vessel. `cryo.state` reports readiness, tube occupants, progress, active demand, exposure, deprivation and EVA status. `cryo.crew` assigns one available kitten to an empty cabin seat for the test. `cryo.sleep` optionally takes a name. `cryo.wake` reverses the cycle. Both actions accept a zero-based index and default to the first tube.

## Known issues and verification status

KSA 2026.12.16.6121 on Windows. Release code, host checks, Blender source checks and offline scenario validation passed. The first live run loaded the approved model, cycled the seat and confirmed radial attachment. KSA blocks screenshots in the editor, so test placement with the returned attachment data. The actual glass shader, avatar fit, interior lighting, control loss with every pilot asleep, and stock pressure-collar routing still need confirmation in game. Check multiple units and an occupied return seat. At high warp verify unchanged cabin stores with all kittens frozen and normal draw for an awake crewmate. The Blender preview approximates the game glass and omits point-light simulation.
