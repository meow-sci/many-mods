---
type: Verification
description: Local native assembly tests, harness scenarios and visual checks for the cryotube.
---
# Local checks

From the root run `dotnet run --project mods/carbon-nite-nite/tests/HostChecks.csproj -c Release`. Compilation uses the pinned DLLs. KSA's reflection scanner needs the remaining runtime dependencies from a matching game installation at KSA_GAME_DIR or the default Windows location. The isolated process creates a native seat and module tree with unrendered subparts, one roster kitten, a wearer and a vehicle identity. It tests the real XML readers, state writer, crew and forecast counts, EVA and transfer guards, pose changes, stale assignments, the inclusive 15 m boundary and curved guide, invalid positions and a simulated year between health timestamps. This does not launch the game or run a full vehicle solver.

HostChecks also verifies the 155° hinge angle and clearance at arm extension, contact and docking. It checks the font, scrolling, flicker, scan and pulse. With tiered compilation disabled for this isolated executable, it warms up and measures 10,000 iterations per state using GC.GetAllocatedBytesForCurrentThread. It covers idle animation, pose, habitat count, crew tick, readout, layout and writing instances into a reused buffer. On build 6121 both VACANT (90 dots) and TestKitten (137 dots) measured zero managed bytes. This excludes first-use allocations, the surrounding game renderer and GUI, and GPU time.

Run `python mods/carbon-nite-nite/tests/check.py --source-only` for the authored inputs and omit the flag after export to check GLB and KTX2. Run art/inspect_library.py in Blender to check UVs, normals, file paths and triangles.

# Game scenarios

Use a fresh isolated harness instance. Run `harness/ksa-agent --mod carbon-nite-nite run NAME --check` for validation. After export run the harness with `launch --build` and run each scenario without the check flag.

- **editor** attaches the original rear collar to a stock tank, builds a cross of tubes using all four lateral and vertical nodes, then extends one arm to clear the tank and mates two backs. The harness requires a native Stack preview on the specified pair and zero loose groups. The host checks validate the node normals and indices. The asset check compares the snap planes to the exported hull bounds.
- **cycle** spawns cryo-cabin, sends a kitten on EVA, retrieves them, verifies the EVA lock, demand and dose, captures boarding, foil and frost and checks demand after waking.
- **range** uses the default Earth launch pad coordinates. It tests rejection from behind, captures the right-click menu and the cone on and off, moves the target beyond 15 m before contact and then retrieves it from roughly 14.7 m. Start with no other EVA kittens in the system.
- **warp** places the test cabin at 410 km, measures the empty pod at 10,000×, returns it to the initial orbit, retrieves an EVA kitten and repeats with the frozen pod. The test checks the speed at both ends, crew demand, continued stasis, dose and all four supply timers. Inspect the saved Start and End clock pairs to compare simulated seconds per player second. Start in a fresh system with no pending warp stops.
- **save** saves CarbonFlight, wakes the passenger, reloads the flight, checks identity, protection and cone visibility, and wakes the passenger again.

Commands use the controlled vessel. `cryo.cone` toggles the outline. `cryo.state` reports readiness, cone visibility, tube occupants, progress, active demand, exposure, deprivation and EVA status. `cryo.eva` queues a free test kitten through the chamber hatch. `cryo.popup` requests the native right-click menu. `cryo.sleep` optionally takes an EVA name. `cryo.wake` reverses the cycle. Both actions accept a zero-based index and default to the first tube.

## Known issues and verification status

KSA 2026.12.16.6121 on Windows. Release build, stage validation, asset checks, host checks and all five live scenarios passed. The harness verified an aligned hatch, original occupant after reload, zero sleeping demand, unchanged exposure during the cycle and restored demand after wake. In a separate control run, a copy of the same uncrewed cabin with the cryotube removed averaged 9,973×. Empty and frozen samples averaged within 0.1% of the control. These short runs used the studio profile with the mod loaded in all cases and no active time warp stops. They test clock progression on one vessel. They do not bound frame costs for large arrays of pods. The range screenshots show the selector, guide and extended arm. On the pad, parts of the guide extend under the ground. To see the entire guide, pause and place the vehicle above the terrain. In the details window, click Show capture cone and then Hide capture cone. Verify that showCone changes and the occupant stays frozen. A separate ImGui pointer check opened Details, expanded the dropdown, selected the EVA at 9.1 m and clicked Enter stasis. The selected identity matched the protected occupant. KSA blocks screenshots in the editor, so use the returned attachment data. Test multiple units on a rotating craft and verify high-warp consumption in a mixed crew before release. The Blender preview approximates the game glass and omits point-light simulation.
