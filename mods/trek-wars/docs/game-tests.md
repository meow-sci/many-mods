---
type: Test plan
description: Verify the prebuilt and compare the collector lamps with and without sunlight.
---
# Tests

Run the [Blender rebuild](overview.md#build-from-blender), then repeat it with `--check` to verify the checked-in files. They validate four packed maps, the two collector placements, six light components per collector, UVs, triangle area, normals, hull volumes, assembly links, subpart IDs and connectors. Build in Release and check the stage before launching.

## Registration

From the repository root with the harness built, run the following checks.

```sh
dotnet build mods/trek-wars/TrekWars.slnx -c Release
python mods/trek-wars/tests/game/registration.py
```

The script checks that deployment left a fresh instance’s `Vehicles` folder empty. Five launches cover initial installation, a whitespace-only XML change in the last one-byte block and an obsolete launch ID, an unchanged template with older timestamps, missing XML, and a moved copy with the same ID. The test pads only the isolated instance’s bundled XML to span three 64 KiB blocks and one final byte. Each launch reads the native list without refreshing, verifies file contents and launches the twelve-part ship on Earth. The stopped instance and logs remain available for inspection.

Keep `vehicles` out of `ksa-agent.json`. Harness seeding would bypass the startup check and mask failures to update templates.

## Prebuilt

Use a dedicated game instance. Run the shots after smoke, which spawns the vehicle used by the camera sequence. The shots hold the vehicle at 105 km over Luna and include local midnight. Stop the instance afterward.

```sh
harness/ksa-agent --instance twglow --mod trek-wars setup
harness/ksa-agent --instance twglow --mod trek-wars launch --profile high --build
harness/ksa-agent --instance twglow --mod trek-wars run smoke
harness/ksa-agent --instance twglow --mod trek-wars shots mods/trek-wars/tests/game/shots/collectors.json --out .harness/out/collectors
harness/ksa-agent --instance twglow --mod trek-wars stop
```

Verify twelve parts and a warm glow on both domes. This checks rendering and assembly. It does not establish stable flight or landing behavior.

## Earth flight

The local test adds one command to a temporary AgentBridge build. It calls the native part menu and flight computer APIs and reads telemetry. The distributed ZIP excludes the adapter. Run from the repository root in PowerShell on the KSA test machine with the twglow instance configured and stopped. This replaces the TWtest vehicle in that instance and leaves the flight paused for inspection until stop.

```powershell
$test = (Resolve-Path mods/trek-wars/tests/game/flight).Path
dotnet build mods/trek-wars/TrekWars.slnx -c Release
dotnet build harness/src/AgentBridge/AgentBridge.csproj -c Release "-p:CustomAfterMicrosoftCommonTargets=$test/Probe.targets"
dotnet harness/artifacts/bin/ksa-agent.dll --instance twglow --mod trek-wars launch --deploy --profile high
python "$test/orbit.py" --landing
python "$test/orbit.py" --crew
dotnet harness/artifacts/bin/ksa-agent.dll --instance twglow --mod trek-wars stop
dotnet build harness/src/AgentBridge/AgentBridge.csproj -c Release -t:Rebuild
```

Check `.harness/out/enterprise` for the raw JSON lines, touchdown and four flight screenshots. The landing run waits on the pad, climbs at partial power, coasts and uses a throttle feedback loop to land. It requires a stationary vehicle with twelve parts at the original pad height. This loop belongs to the test pilot and does not add autopilot code to the mod. The test spawns the actual save at GSC ELA-4, checks the part picker at both domes, stages and flies with the game's RCS and automatic attitude control. It never sets an orbit, orientation or velocity, bypasses signal rules or enables protection. The vehicle body X axis is deck-up, so the vertical component of noseEnu must stay above 0.999 from liftoff to cutoff. The bridge stays selected from before ignition through orbital maneuvers. The test requires a body +Y helm with Roll Up. With `--crew`, the probe uses the launch menu’s FillSeats function on the spawned ship before takeoff. Each sample must show four distinct occupants, an able command crew, full control without a radio link and no supply shortage. The test requires a bound Earth orbit clear of the atmosphere, a retrograde lock and powered trim followed by a prograde lock. Check the images for seven short plumes at lift and none at forward thrust. The Luna lighting scenario above is separate and uses a held pose.

### Reference flight on KSA 2026.12.16.6121

The 2026-12-28 test used the seven-jet vehicle at GSC ELA-4 with normal control and load rules. All 1,364 orbital test samples had four crew, full onboard control, no supply shortages and 12 parts. These are observations from one run. Use the script's checks when timing varies between machines.

| Event | Measured result |
| --- | --- |
| Settled launch | 10 seconds on the pad before ignition |
| Vertical climb | 0.45° maximum deck tilt rounded up, 77.7 kPa peak dynamic pressure |
| Forward burn | 0.135° maximum error against Ahead, 4.50 g peak load |
| Cutoff | 358.5 × 391.2 km Earth orbit, inertial speed 7,693.60 m/s |
| Retrograde | 0.334° pointing error before a three-second 5% trim, speed decreased by 6.91 m/s |
| Prograde | 0.721° pointing error after settling, final orbit 346.2 × 379.5 km |
| Separate pad test | Flew an uncrewed VTOL hop with the bridge selected and returned to rest with 12 parts |

Perform the final turns at 1×. In a 3× rehearsal the prograde turn was still 0.75° off after 35 seconds. The measured orbit also shifts slightly during a full reversal. Check the live apsides before trimming. The landing test covers a local hop. A full atmospheric return has not been verified.

## Reflector

Use the studio profile without a mod layer. Run the following with the studio instance active. Look for a narrow gold highlight, sparse shallow creases near the glint and independent machined rings. The surface view should reflect the sky and terrain. Inspect the bronze hub and brass shaft for moving highlights, with continuous grain across the hub face. The nickel sleeve should remain neutral. Include the Secondary mesh when checking the wide engineering collar behind the well. View from 73° azimuth and 13° elevation with the sun at 45° azimuth and 32° elevation. Both bands should reflect the surroundings in dark bronze. Check the hub up close for faint concentric machining without foil ridges. Check that the nacelle retainers still have their own satin finish.

```sh
python harness/studio/part_scene.py mods/trek-wars/assets/TrekWars.xml TW1701_Deflector --out .harness/deflector.json
harness/ksa-agent --instance studio call studio.load path=.harness/deflector.json
harness/ksa-agent --instance studio call studio.view preset=earth-orbit azimuth=27 elevation=-11 sunAzimuth=-8 sunElevation=16 distance=44 fov=30
harness/ksa-agent --instance studio call studio.view preset=earth-surface azimuth=-26 elevation=2 sunAzimuth=48 sunElevation=27 distance=51 fov=30
```

## Isolated light check

Use the [studio profile](../../../harness/docs/studio.md) without a mod layer. The complete ship has 757,520 distinct vertices, above the default studio limit. Use the nacelle subset to inspect both engines with the standard bridge. The full review used 32 MiB of vertex space per bank in a temporary bridge build. The packaged vehicle uses the normal game renderer.

```sh
python mods/trek-wars/art/collector_studio.py mods/trek-wars/assets .harness/collectors.json --nacelles
harness/ksa-agent --instance studio call studio.load path=.harness/collectors.json
harness/ksa-agent --instance studio shots mods/trek-wars/art/collector-check.json --out .harness/out/collector-study
```

Compare b01 and b02. Their camera is fixed and direct sunlight goes from full to zero. The two domes should show six distinct warm cores with a dimmer red surround. Compare n01 and n07 for eclipses. The red channel of the unmodified RGB map gave white domes. Tinting the light without reducing the white mask gave a pink cast. The dedicated mask keeps the cast off the surrounding diffuser.
