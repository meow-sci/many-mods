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

`Sight` samples the cursor in the flight viewport and ignores captured input. `Placement` intersects the camera ray with terrain inside the range sphere, then bisects the first sampled height sign change. The resulting upright frame faces the shooter. Its sill sits 35 mm above terrain to accommodate terrain mesh error. A successful shot replaces one frame, switches charge and invalidates old movement samples.

`Projector` binds an animation processor to the current character. `ProjectorPose` solves the arm from measured rig lengths and puts the grip at the finger roots, with a wrist turn and finger curl. The mesh is authored in metres with its origin at the emitter. The rig uses centimetres. Stowing removes the processor and restores the previous MMU attachment flag.

# One body, two views

Both frames use body-fixed CCF metres. A half turn about local up maps the incoming direction into the exit frame, preserving handedness. `Crossing` finds the earliest front-to-back intersection of the centre-of-mass segment with a finite opening. The remaining step maps through the exit, with a minimum 4 cm outward clearance. It never sweeps the discontinuity between the gates.

`Traversal` commits motion after vehicle results have been applied and before the next worker dispatch. It synchronizes the orbit, kinematics, locomotion targets and followed orbit camera. Gravity and contacts continue to act on subsequent steps. No second physics body, force loop or invulnerability period is created.

`GateViews` leases two secondary viewports and maps the eye and camera axes through each pair. `GatePass` samples their resolved images in the main opaque pass with reverse-Z depth. The chase camera sees only the mist from the back. `GateEcho` submits an extra, transformed pose when a kitten straddles a visible exit. It borrows the current skin and mesh handles for drawing only. Foreground surfaces occlude the gate and the gate hides the part behind it. The fallback draws a screen-space marker or live image without a second pose.

## Rendering the rim

The image shader feathers the remote view into an ellipse with radii 0.61 and 0.885 m. The iris and the walk-through region deliberately differ at the corners. Neither the crossing math nor the mapped camera transform depends on the texture.

The main pass writes depth for both remote images first. It then draws the mist with depth testing and no depth writes. Both pipelines blend premultiplied RGB and preserve destination alpha. The mist pass requires no texture descriptor, so even a first shot has depth-tested effects with the HUD off.

Seven intersecting strips sweep a soft density profile around an elliptical tube. Noise moving in opposite directions on the two rings breaks up the core. Each gate emits 112 smoke puffs and 208 sparks as camera-facing quads distributed in three dimensions. The vertex shader derives their positions from instance ID and elapsed real time. There are no persistent particle objects. The rings animate with simulation time paused.

The pair, active charge and equipped state belong to the current control session. KSA owns the kitten's resulting motion and normal save data. No renderer or animation objects are serialized.
