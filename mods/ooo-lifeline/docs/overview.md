---
type: Concept
description: How stock KSA surface parts, EVA controls, BEPU constraints and spline draws fit together.
---
# Out of Lifeline

## Hardware

The Blender library is in metres. In Blender the rail runs along X, with its axis 92 mm out along negative Y. The shared exporter maps this to KSA Y and negative Z. Keep the 34 mm diameter, 92 mm offset, bar collider and clip clearance synchronized. Every length has a separate 524-triangle mesh, two pairs of ferrules, a single box collider, mass and a ToSurface connector. The release uses one 512² atlas with two weathered paint swatches and steel from Clamps plus a periodic off-white gathered weave. Only KTX2 mips and the mesh atlas ship.

From this mod folder, run `art/finish.py` with Pillow and NumPy, then Blender 5.3 in background with `art/model.py`. Review `art/showcase.json` with the repository showcase tool and the ksa profile. Run Blender with `art/export.py` and run `art/encode.py` with the Blender install directory as its argument. These generators use the repository mesh writer and Blender's libktx. Check the names and bounds before changing the XML or clip transforms.

## Selection and ownership

Stock Part.ShowContextMenu draws both the popup and the details window. The postfix adds a single button for an EVA within the configured initial reach of the rail centre (25 m by default), measured from the suit harness. The shared Mods window can also start on a local craft. A weak PartTree cache tracks rails across changes to States and part count. Diagrams project assembly bounds, with separate callouts for coincident centres. One source vehicle owns each directed entry. Duplicate vessel edges in either order are refused. Unclip removes exactly the chosen entry. EVA throws add a clip up to four per suit, without duplicating an edge.

Lifelines.InitialReach is the shared limit for new connections. The Tuning panel saves whole metres from 1 to 50 in hud.json. Existing layouts without this field load 25 m. Reset tuning restores 25 m and resetting HUD placement preserves the chosen reach. The menu, map and world picker use Nearby. Both discovery and Throw apply the same inclusive check to the straight distance between the source harness or rail centre and the target rail centre. Hull and sight prefilters include a metre of clearance for the offset viewpoint. The reel and existing lines are independent of the initial reach.

Quick Connect uses the same picker state. It projects through the main camera, then filters the destination rails with a finite line segment from the EVA face or starting rail. The camera does not determine visibility through hulls. The label is one convex pentagon. Alternate orientations and a second ring resolve overlaps. One small window per tag captures clicks, with a budget of 24. The full map uses the inverse vessel orientation to place the EVA on the same plane as the rail callouts. Placement, scale, shortcut visibility and initial reach use shared ModData at `<instance>/.mods/ooo-lifeline/hud.json`. This is common to all saves in that instance. A missing file starts with defaults.

## Simulation and drawing

Universe.ExecuteNextVehicleSolvers publishes a compact snapshot before workers run. UI changes take effect on the next dispatch. The worker hooks keep both bodies awake, request contact simulation in freefall, and install two native DistanceLimit constraints around each ConstraintSim.Simulate call. The first is compliant and adjustable. The second catches excess stretch at another 0.18 m. Each uses both local offsets relative to the current centre of mass. The solver distributes linear and angular impulses alongside stock contacts. The finalizer removes the handles before pooling or staging. No vehicle is repositioned directly.

The sleeve has 24 segments, a fixed 90 Hz Verlet step and eight alternating constraint passes. Work is capped after stalls. A straight line is analytic under tension. Deployment follows an arc with a fading coil. KSA's LedButtonDown cue marks launch and latch. The Universe.UpdateRenderData postfix submits the sleeve, curved clip spine and sprung gate before descriptor updates. It culls other views and distant lines, reduces distant tessellation and uses stack buffers. The line and anchors use KSA's shared spline and PBR passes.

View → Profiler records Lifeline.Step, Search, Map, Sweeps, Contacts and Sight. The bridge reports these and scene-wide GPU times. Step covers the main-thread snapshot and sleeve simulation. Contacts is nested in Step and Sight in Map. Native solver work remains in KSA's worker timings. Do not attribute a whole GPU pass to this mod.
