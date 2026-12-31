---
type: Implementation
description: How the native cryotube binds a crew member to a pressure collar, pauses exposure and animates the chamber.
---
# Building

The glass faces −Z. The original PressureCollar at index 0 remains the only ToSurface connector. The Back stack node shares that position and normal (+Z) through AlignedGroups. Top and Bottom sit at ±0.949 m on X. Left and Right sit at ±0.7125 m on Y, clearing the coolant fittings. All four are 0.50 m forward of the rear plane. Opposing pairs mate with their windows facing the same way. Keep the connector order stable because vehicle XML stores indices.

# Crew and persistence

The package ID is `carbon-nite-nite`. The Out of Options pressure collar mounts radially to a cabin. Only its surface joint can override a habitat's surface restriction. Other disconnected habitats and blocked connectors retain their rules. An EVA-only approach uses a stationary EVADoor aligned to CNN_Berth. A kitten already seated by stock crew assignment must go on EVA first. On wake, Vehicle.MoveCrew tries empty cabin seats until a transfer succeeds. If none is reachable, the berth remains occupied and awake.

The part template contains an OutOfOptionsCryotube keyed Cryostasis with a seven-second cycle. Both native override maps include the nested Template and SaveData types. ModuleList.CreateModules installs a ModuleStateful and StateUpdater commits state. The stock IVASeatData owns crew assignment. OutOfOptionsCryotubeData stores the matching sleeper name. Mismatched or empty seats never get protection. Protection starts at contact and ends after the reverse animation. A save made while the arm reaches leaves the kitten on EVA. Saving after contact or while waking restores the fully protected pose. No sidecars or external roster.

# EVA retrieval

The part popup and details window share the same ImGui selector as the Mods panel. The transient selection is per tube. Inspect measures the suit waist relative to the glass in the chamber's rotated frame. The front is local −Z. With forward distance d > 0, the allowed offsets in metres are ±(0.85 + 0.65d) vertically and ±(0.55 + 0.65d) laterally. The straight-line limit is 15 m inclusive. No obstacle raycast or collision simulation is performed for the arm.

**Show capture cone** toggles a cyan wireframe for that chamber. The native OutOfOptionsCryotubeData ShowCone attribute defaults to false when absent. The same local glass position, flare and reach drive both the test and the outline. Each edge ends where it meets the 15 m sphere. Two guide arcs cross at the farthest point. The renderer caches the lines in metres, compensates for part scale and draws them through Program.GizmosRenderer in the main flight view. Physical objects and terrain can hide the lines.

InputEvents.ApplyInputEvents advances the sequence after stock input. During extension, check the original EVA, its eligibility, the hatch and the berth each frame. Only one tube can claim a given EVA. At 20% call KittenEva.BoardVehicle for stock suit recovery, crew assignment, camera and control. The seated avatar then interpolates from the captured waist pose to the centre of the opening before settling inside. The arm follows the same waist transform. PartTree.UpdateRenderData uses SplineCurve.BuildSamples and SplineRenderer.AddTube as in FuelLinkList, with our own material atlas and two curling fingers. It creates no fuel link.

# Simulation

The Harmony transpiler substitutes a seat lookup only in the five methods listed in [the upgrade map](../../../docs/upgrade-ksa/mods/carbon-nite-nite.md). This preserves other crew, EVA suit wearers, fuel stores and seat capacity. The outer vehicle statistics loop skips a sleeping passenger, including pilot credit. Settle existing radiation decay and supply recovery once. Advance the two health timestamps while frozen to avoid both passive recovery and catch-up damage. Reset stale radiation forecasts. Native mission elapsed time continues. KSA 6121 has no separate biological age counter.

# Model and cycle

Blender uses metres with the mount at Y=0 and glass facing −Y. The shell measures 1.425 m across the fittings, 1.898 m tall and 1.042 m deep. The design allows for an approximately 0.81 m helmet. The 165 kg shell has a fixed box collider. The moving door needs clear space but carries no separate collider. The pressure system draws no power.

The hull, door, pane, lamps, roller, two foil surfaces and four frost strips share a 2048² atlas with diffuse, normal, packed occlusion/roughness/metallic and emissive maps. The raised kitten is a 35 × 57 grid sampled from the same height field that supplies the detail normals. The kitten looks left across a twisting torso. The high paw on the right reaches roughly 7 cm closer to the pane than the low paw. Independent crease fields radiate from the paws, boots, head and hip. All kittens share the same relief. The equipment plate uses the approved D8 artwork and the rover plate proportions.

The animation advances in player seconds. PartTreeRenderData.EnsureBuilt poses the subparts before batching. IVASeat.UpdateSeatedRenderable uses the roster character in a standing pose on the controlled vessel. The game keeps its usual portrait. The pane and frame pivot together, then the helmet retracts, the roller descends, the sheet draws back into relief and four frost bands spread in from the window seal. A local point light supplements the emissive strips.

# Authoring

Run from the repository root. The original production environment uses Blender 5.3 and Python 3.12 with NumPy, Pillow, Arial Bold and Consolas Bold. The Python scripts in art regenerate the masters. The Blender scripts run with background, factory startup and Python exit code 1.

1. Run art/finish.py in Python, then art/model.py and art/inspect_library.py in Blender. The model script rebuilds Library.blend from scratch.
2. Run art/review.py in Blender with arguments `-- mods/carbon-nite-nite/art/showcase.json --output artifacts/showcase/carbon`. The wrapper approximates transmission because the default showcase shader treats glass as opaque.
3. After design approval, run art/export.py in Blender and art/encode.py in Python with the Blender install directory as its argument. This writes one GLB, four UASTC KTX2 textures and their metadata.
4. Build Release, validate the stage and run the [game tests](game-tests.md).
