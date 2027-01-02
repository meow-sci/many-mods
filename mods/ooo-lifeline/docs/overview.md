---
type: Concept
description: How stock KSA surface parts, EVA controls, BEPU constraints and spline draws fit together.
---
# Out of Lifeline

## Hardware

The Blender library is in metres. In Blender the rail runs along X, with its axis 92 mm out along negative Y. The shared exporter maps this to KSA Y and negative Z. Keep the 34 mm diameter, 92 mm offset, bar collider and clip clearance synchronized. The Tethers category has four 60-triangle bars with two instances of the same 232-triangle bracket and a 1,944-triangle spool. Each part has one shared placard instance, mass and a ToSurface connector. Each bar uses a narrow box and each bracket uses the same eight-vertex tapered convex shape from the host-only collision GLB. The spool uses one 222 × 392 × 223 mm box. The carabiners are procedural draws, so they need no rigid bodies or trigger volumes. The 512² atlas combines weathered paint and steel from Clamps with a periodic off-white gathered weave. The shared placard uses separate 256² maps. All maps ship as mipmapped KTX2.

Backpack submits one fitting per visible EVA within 48 m before PartModelRenderer.UpdateRenderData. The 107.8 mm square plate is a single 56 mm deep red casting. The face sits 9.8 mm aft of its assembly datum and the other 46.2 mm extend inward to overlap the moving backpack. The fixed ring centre at assembly coordinates (−0.3744, 0, −0.32) m supplies the clip, cable and physics offset for either direction. Gather includes the stock EVA capsule for both source and destination contacts. Recheck the plate pose, clip orientation and capsule together after any stock avatar change.

From this mod folder, run `art/finish.py` with Pillow and NumPy, then Blender 5.3 in background with `art/model.py`. Review `art/showcase.json` with the repository showcase tool and the ksa profile. Run Blender with `art/export.py` and run `art/encode.py` with the Blender install directory as its argument. These generators use the repository mesh writer and Blender's libktx. Check the names and bounds before changing the XML or clip transforms.

## Selection and ownership

Stock Part.ShowContextMenu draws both the popup and the details window. The postfix adds a single button for an EVA within the configured initial reach of the rail centre (25 m by default), measured from the suit harness. The shared Mods window can also start on a local craft. A weak PartTree cache tracks rails and spools across changes to States and part count. Diagrams project assembly bounds, with separate callouts for coincident centres. One source vehicle owns each directed entry. Duplicate vessel edges in either order are refused. Unclip removes exactly the chosen entry. EVA throws add a clip up to four per suit, without duplicating an edge.

Lifelines.InitialReach is the shared limit for new connections. The Tuning panel saves whole metres from 1 to 50 in hud.json. Existing layouts without this field load 25 m. Reset tuning restores 25 m and resetting HUD placement preserves the chosen reach. The menu, map and world picker use Nearby. Both discovery and Throw apply the same inclusive check to the straight distance between the two hardware endpoints. Hull and sight prefilters include a metre of clearance for the offset viewpoint. The reel and existing lines are independent of the initial reach.

Quick Connect uses the same picker state. It projects through the main camera, then filters the destination rails with a finite line segment from the EVA face or starting rail. The camera does not determine visibility through hulls. The label is one convex pentagon. Alternate orientations and a second ring resolve overlaps. One small window per tag captures clicks, with a budget of 24. The full map uses the inverse vessel orientation to place the EVA on the same plane as the rail callouts. Placement, scale, shortcut visibility and initial reach use shared ModData at `<instance>/.mods/ooo-lifeline/hud.json`. This is common to all saves in that instance. A missing file starts with defaults.

A spool is a source only. Both pickers and Throw check sight from the outlet to a rail on another vessel or an EVA. Incoming lines count towards the suit limit. After selection, the old line releases its constraint and Rewind draws a shrinking copy of its curve in the spool frame. There is only one reservation per spool. Launch measures the current route again without repeating the range or sight gate. The recast can exceed 50 m and the spool pays out for further separation at latch.

## Native game saves

StarMapBeforeMain registers OutOfOptionsLifeline with XmlHelper for PartInstance.Components. CelestialSystem.SerializeSave writes one record per line on the source vehicle root in universe.xml. It stores the destination vehicle ID, both save-local part IDs, both slide positions, paid and requested length, launch progress, slack and the pending throw flag. Vehicle blueprints have no live links.

CelestialSystem.DeserializeSave takes those records out before stock module replay and rebinds them after the vehicles exist. Check part identities and endpoint roles before restoring, then seed the cable from the endpoints. A saved connection may already exceed the initial reach. The old cable velocities and temporary rewind geometry are discarded. The HUD closes on a universe load.

## Simulation and drawing

Universe.ExecuteNextVehicleSolvers publishes a compact snapshot before workers run. UI changes take effect on the next dispatch. Before VehicleUpdateTask.MergeBubbles builds contact groups, join the two physics bubbles of each latched pair with the same parent. Without this, long links can draw after loading while the bodies never enter the same solver. The worker hooks keep both bodies awake, request contact simulation in freefall, and install two native DistanceLimit constraints around each ConstraintSim.Simulate call. The first is compliant and adjustable. The second catches excess stretch at another 0.18 m. Each uses both local offsets relative to the current centre of mass. The solver distributes linear and angular impulses alongside stock contacts. The finalizer removes the handles before pooling or staging. This is the normal path, including all speeds below 600×.

At 600× and above, Coast.cs can replace a constrained substep with KSA's own free integration for one quiet, isolated pair. That pair may have several lines. When the line could tighten or wraps around a hull, a common rotation preserves their relative pose around the integrated centre of mass. Returning to normal speed automatically restores the native solver. See [warp measurements](game-tests.md#orbital-warp).

The sleeve has 24 segments, a fixed 90 Hz Verlet step and eight alternating constraint passes. Work is capped after stalls. A straight line is analytic under tension. Deployment follows an arc with a fading coil. KSA's LedButtonDown cue marks launch and latch. The Universe.UpdateRenderData postfix submits the sleeve, curved clip spine and sprung gate before descriptor updates. It culls other views and distant lines, reduces distant tessellation and uses stack buffers. The line and anchors use KSA's shared spline and PBR passes.

View → Profiler records Lifeline.Step, Search, Map, Sweeps, Contacts and Sight. The bridge reports these and scene-wide GPU times. Step covers the main-thread snapshot and sleeve simulation. Contacts is nested in Step and Sight in Map. Native solver work remains in KSA's worker timings. Do not attribute a whole GPU pass to this mod.
