---
type: Guide
title: Gate projection and traversal
description: How the two views and the one physical kitten share the same transform.
---

# Build

From the repository root with the pinned snapshot available, run

```sh
dotnet build mods/foldpaw/Foldpaw.slnx -c Release
dotnet run -c Release --no-build --project mods/foldpaw/tests/core
python mods/foldpaw/tools/projector.py --check
python tools/release/validate-stage.py artifacts/stage/foldpaw --mod-id foldpaw --project mods/foldpaw/Foldpaw.csproj
```

The standard-library Python generator authors the induction coils, housing, grip and five surface maps. The entry assembly includes the bridge attribute. It loads independently of the harness and Purr2D2.

# Projection

`Sight` samples the cursor in the flight viewport. After the opaque and translucent prepasses, `Pick.comp` reads the nearer reverse-Z value at the cursor and four neighbouring pixels. It unprojects the points with the inverse camera matrix. Each resource frame has a separate mapped buffer. `SurfacePick` consumes it on reuse with that frame's camera pose, click and kitten up axis (body −Z). The shorter one-sided differences across the depth image estimate the surface normal. Clearing and stowing cancel outstanding requests. The height-map fallback uses the planet's outer terrain bound. Neither path limits shot distance.

Terrain-like faces near the height map have a 35 mm sill. Mesh gates project the face normal onto the plane perpendicular to the kitten's up axis. A horizontal deck faces the kitten. The support distance along the face normal plus 50 mm keeps the nearest edge clear of tilted planes. For upright obstacles the transfer plane sits half a metre in front of the picture so the wall does not stop the suit first. A wall exit moves the remote eye to the aperture to avoid showing the inside of a hull.

`Projector` binds an animation processor to the current character. `ProjectorPose` solves the arm from measured rig lengths and puts the grip at the finger roots, with a wrist turn and finger curl. The mesh is authored in metres with its origin at the emitter. The rig uses centimetres. Stowing removes the processor and restores the previous MMU attachment flag.

# One body, two views

Both frames use body-fixed CCF metres. A half turn about local up maps the incoming direction into the exit frame, preserving handedness. `Crossing` finds the earliest front-to-back intersection of the centre-of-mass segment with a finite opening. The remaining step maps through the exit, with a minimum 4 cm outward clearance. It never sweeps the discontinuity between the gates.

`Traversal` commits motion after vehicle results have been applied and before the next worker dispatch. It synchronizes the orbit, kinematics, locomotion targets and followed orbit camera. Gravity and contacts continue to act on subsequent steps. No second physics body, force loop or invulnerability period is created.

`GateViews` ranks entrances by visibility and distance, leases available secondary viewports and maps the eye and camera axes through each pair. `GatePass` samples their resolved images in the main opaque pass with reverse-Z depth. The chase camera sees only the mist from the back. `GateEcho` submits an extra, transformed pose when a kitten straddles a visible exit. It borrows the current skin and mesh handles for drawing only. Foreground surfaces occlude the gate and the gate hides the part behind it. The fallback draws a screen-space marker or live image without a second pose.

## Rendering the rim

The size keys update a per-owner multiplier. `Gate.Visual` shifts the drawing center to keep the sill fixed on terrain and decks, or the upper edge fixed under a ceiling. A wall scales about the shot. Both the gate and mist shaders receive scaled radii. The HUD fallback and frustum checks use the same size. The crossing tests and pose transfer always use the original opening.

The image shader feathers the remote view into an ellipse with radii 0.61 and 0.885 m. The iris and the walk-through region deliberately differ at the corners. Neither the crossing math nor the mapped camera transform depends on the texture.

The main pass writes depth for both remote images first. It then draws the mist with depth testing and no depth writes. Both pipelines blend premultiplied RGB and preserve destination alpha. The mist pass requires no texture descriptor, so even a first shot has depth-tested effects with the HUD off.

Seven intersecting strips sweep a soft density profile around an elliptical tube. Noise moving in opposite directions on the two rings breaks up the core. Each gate emits 112 smoke puffs and 208 sparks as camera-facing quads distributed in three dimensions. The vertex shader derives their positions from instance ID and elapsed real time. There are no persistent particle objects. The rings animate with simulation time paused.

## Ownership and saves

Each roster ID owns a planet-fixed pair and a next color. Equipping changes only the hand binding. Every vehicle simulated in a surface bubble can traverse a pair, including EVA kittens. A vehicle crosses as one body when its center enters the aperture. Only kittens use the extra pose and the locomotion servo correction. Rover wheel state and crew remain with the same vehicle. One segment per traveller is checked against all pairs on that body. The earliest intersection wins. Stowing, boarding, changing vehicle control and hiding the HUD leave those gates intact. O clears only the controlled kitten's pair.

`PortalSaves` writes versioned numeric frames beside the native universe after a successful uncompressed save. Replacing the world releases old leases and clears runtime references. Applying a save restores frames and charge by owner and celestial ID. No camera, actor, animation or Vulkan handle is serialized.
