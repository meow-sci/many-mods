---
type: Concept
description: How the tower is fitted, anchored, staged and saved.
---
# Placement and layout

Clamps_HoldDown uses the stock Fuel Port's radial ToSurface orientation. A zero-force Decoupler on SurfaceMount makes the part available to normal sequencing and symmetric placement. Only the head supplies a MeshView. The part has no inert mass or collision hull.

Tower fits 64 reusable HD_Bay instances between the hydraulic head, elbow and foot. The nominal bay is 1.25 m long. Tall builds share a longer pitch between the boom and mast. Spare instances are parked at tiny scale inside the foot. The boom starts on the projected surface normal. The solver tries bearings up to 75° either way to avoid nearby parts at head height. Each mast stands beyond the projected vehicle bounds plus its own extra offset. In flight the foot samples KSA terrain and the stock launch-pad surface at the mast. Editor preview uses the low end of the design. KSA's spawn bounds account for collision hulls and mesh extents.

# Hold and release

The hold fixes the vehicle's assembly origin and attitude in planet-fixed coordinates. A physics worker projects the solver state back onto that pose after each constrained substep, after fuel consumption and during unconstrained integration. It copies the corrected pose and velocity to Bepu. The COM offset changes as propellant drains. The engine systems, sequencing, fuel and control inputs remain live. Only an explicit height edit moves a held rocket. Staging the tallest clamp alone does not lower it.

At release, the Decoupler prefix transfers the leaf into its own PartTree, updates the rocket's mass properties and staging, and compensates for any change in center of mass. Only the original rocket has a physics body. KSA's normal split is retained if the clamp carries child parts or is the craft root, to preserve the payload.

The foot stays fixed while the trunnion, truss, elbow and full-length arm turn together around the pin 0.63 m above the deck. The outward swing takes 0.34 times the square root of the mast height in seconds, bounded to 0.65–4 seconds. One small rebound precedes rest at 45°. The motion follows simulation time. Pausing freezes it and warp can skip directly to rest.

![Pin, stop and trunnion before and after release](media/hinge.webp)

# State

StarMap BeforeMain registers ClampsHoldDown on PartTemplate and ClampsHoldDownData on PartInstance. HoldDown uses ModuleStateful with two floats in KSA's state list. A typical saved row is `<ClampsHoldDownData InstanceOf="HoldDown" LocalInstanceId="686" Gap="5.5" Horizontal="1.5" />`. The module key and XML names must remain stable. The two controls share the same setter and native editor history. Each editor tree compares part IDs and bounds once per render frame so moving a part invalidates the route even when the part count stays the same. Unchanged towers skip routing and fitting. Runtime anchor poses and rendering caches are temporary. No companion save files are needed.

Released supports live in native universe XML as ClampsPad entries alongside ground scenery. Each contains the celestial body, release time, site center, foot pose, reach and height. Positions use meters in the planet's rotating frame to preserve precision under KSA's XML rounding. The renderer skips scenery beyond 10 km. Settled towers stop writing transforms.

A new surface launch matches the orbit produced for that launch to an actual vehicle creation. It removes old scenery within 20 m of the same launch center on the same body. This also queues removal of legacy single-clamp vehicles at that site. Existing rockets and their attached clamps are left alone.

# Asset pipeline

Blender MCP executed art/model.py in a clean Blender 5.3 process to create Library.blend. Three 2K procedural maps drive the metal, seam dirt, scratch normals, and chipped red paint. For regeneration use NumPy and Pillow to run art/finish.py first, then art/encode.py with the Blender installation directory as argument. Regenerate the library only when intentionally replacing it. Review art/showcase.json with tools/modeling/showcase.py. Run art/export.py with Blender in background mode to write the shared exporter geometry and ordered part template, then run tests/check.py. The release packages only native runtime assets.

# Known limits

- A clamp inside a fully obstructed bay can have no clear straight bearing. The solver falls back to the radial line. Move it to an exposed surface. A future solver could route a second bend. Neighboring clamps do not reserve space against one another.
- Terrain is sampled at the center of each horizontal foot. On steep slopes or at a platform edge, part of a plate may float or clip. Use an even pad or adjust reach. Other mods' custom platforms may require a separate height query.
- The constraint models a rigid hold with no load limit. The swing is visual. An adjacent structure or tower can overlap the sweep. Mount the clamps as individual leaf parts and leave space outboard.
