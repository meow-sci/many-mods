---
type: Guide
description: Author the NCC-1701 and reproduce the isolated KSA lighting previews.
---
# Model and assembly

The NASM restored filming miniature establishes the markings, workshop photos establish the materials and the fan plans establish main stations. The folder is named enterprise-a, but the photos say NCC-1701. The photographed support wires, display base and mounting fixtures are deliberately absent. Overall length is 288.646 m and primary hull diameter is 127.102 m. A small height difference from the plans reflects the housings and lights.

Engineering is the root. The dorsal carries the primary hull and impulse deck. The deflector and both arms connect to engineering. Each arm carries its own nacelle. The collector and cowl models are shared. The design uses 15 unique models and 17 tagged instances across 9 parts. Source coordinates use +Y forward and +Z up. Vehicle positions share the root frame and map to (z,x,y).

## Finishes and lighting

The bridge shares the center of the saucer atlas. Its curved sides use distance along the surface to keep the gray paint variation at the same scale. Painted panels have irregular pigment density and roughness. Exposed metal also has fine grain, rubbed edges, scattered scuffs and a tangent-space normal map. The grain follows the longest edge of rolled stock and wraps around turned rings. Four 4096 × 4096 maps supply base color, normals, packed occlusion/roughness/metalness and emission.

The engine drawings informed the collar spacing, three lower housings, mirrored inboard grilles, radiators, cooling rails and fluted aft cowls. Each collector has an axial light and five outer lights in individual sockets. The studio shader mixes a frosted shell with refraction. Navigation lamps and the ribbed amber bridge panel use separate inner lights and coated glass. The opaque Beam preview uses the projected light pattern and surface highlights. Its red-channel emission approximation cannot reproduce colored transmission through glass.

## Iterating

Run from the many-mods root. The working masters are the 4K PNG maps and Library.blend. Edit the library for mesh changes and update the corresponding local review copy. Enterprise.blend is a self-contained review snapshot. The nine smaller Blender files link to Library.blend and are authoritative for export. To reconstruct the procedural baseline in a scratch copy, run livery.py with Pillow and Arial Bold installed, then run ship.py in a fresh Blender session and save a copy of the assembled scene as Enterprise.blend. Running the generators again replaces manual edits. assemble.py rebuilds linked assemblies, source XML and the prebuilt from layout.json. Run verify.py after assembly edits.

```sh
blender -b --factory-startup --python-exit-code 1 -P mods/trek-wars/art/verify.py
blender -b --factory-startup --python-exit-code 1 -P tools/modeling/showcase.py -- mods/trek-wars/art/showcase.json --output artifacts/showcase/trek-wars --size 2400 1380 --samples 32 --views sweep dorsal aft
blender -b --factory-startup --python-exit-code 1 -P tools/modeling/showcase.py -- mods/trek-wars/art/details.json --output artifacts/showcase/trek-wars-details
blender -b --factory-startup --python-exit-code 1 -P tools/modeling/showcase.py -- mods/trek-wars/art/engines.json --output artifacts/showcase/trek-wars-engines --size 1240 760 --samples 14
blender -b --factory-startup --python-exit-code 1 -P mods/trek-wars/art/closeups.py -- tools/modeling artifacts/showcase/trek-wars-close
blender -b --factory-startup --python-exit-code 1 mods/trek-wars/art/Enterprise.blend -P mods/trek-wars/art/glass_review.py -- artifacts/showcase/trek-wars-glass
```

The shared ksa profile uses direct sunlight, GGX, contact occlusion, bloom and Hable display conversion. Its emission approximation reads the red channel as intensity. It omits planet bounce, game shadows, texture compression and real reflections. The studio comparison uses Cycles and the inspection lights with closer framing and adjusted exposure. F12 renders the assembled ship in the inspection rig.

## Known issues and next pass

This is a static art pass. Cabins, propulsion and control systems have no gameplay implementation. Proposed masses, box-based inertia and simplified convex hulls need later physical validation. The hull pennants are symmetrical where the real miniature had wiring. The six lights in each collector are stationary. Inspect the neck plating, ventral windows, aft cowls and lamp intensity in the component renders before native export.

After approval, encode the four maps for Vessel use with the appropriate KTX2 sidecars, run the shared part exporter on art/TrekWars.source.xml to produce assets/TrekWars.xml and both GLBs, and check the prebuilt using the game harness. The vehicle is a separate save. The mod has no code to register it in a custom menu.
