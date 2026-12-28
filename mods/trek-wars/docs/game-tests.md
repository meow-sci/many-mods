---
type: Test plan
description: Verify the prebuilt and compare the collector lamps with and without sunlight.
---
# Tests

Run the [Blender rebuild](overview.md#build-from-blender), then repeat it with `--check` to verify the checked-in files. They validate four packed maps, the two collector placements, six light components per collector, UVs, triangle area, normals, hull volumes, assembly links, subpart IDs and connectors. Build in Release and check the stage before launching.

## Prebuilt

Use a dedicated game instance. Run the shots after smoke, which spawns the vehicle used by the camera sequence. The shots hold the vehicle at 105 km over Luna and include local midnight. Stop the instance afterward.

```sh
harness/ksa-agent --instance twglow --mod trek-wars setup
harness/ksa-agent --instance twglow --mod trek-wars launch --profile high --build
harness/ksa-agent --instance twglow --mod trek-wars run smoke
harness/ksa-agent --instance twglow --mod trek-wars shots mods/trek-wars/tests/game/shots/collectors.json --out .harness/out/collectors
harness/ksa-agent --instance twglow --mod trek-wars stop
```

Verify nine parts and a warm glow on both domes. This checks rendering and assembly. It does not establish stable flight or landing behavior.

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
