---
type: Concept
description: How the tower is fitted, anchored, staged and saved.
---
# Placement and layout

Clamps_HoldDown uses the stock Fuel Port's radial ToSurface orientation. A zero-force Decoupler on SurfaceMount makes the part available to normal sequencing and symmetric placement. Only the head supplies a MeshView. The tower has no physical collider that can hit the departing rocket.

Tower fits 64 reusable HD_Bay instances between the hydraulic head, elbow and foot. The nominal bay is 1.25 m long. Tall builds share a longer pitch between the boom and mast. Spare instances are parked at tiny scale inside the shoe. The boom starts on the projected surface normal. The solver tries bearings up to 75° either way to avoid nearby parts at head height. Each mast stands beyond the projected vehicle bounds plus its own extra offset. In flight the foot samples KSA terrain and the stock launch-pad surface at the mast. Editor preview uses the low end of the design. KSA's spawn bounds account for collision hulls and mesh extents.

# Hold and release

The hold fixes the vehicle's assembly origin and attitude in planet-fixed coordinates. A physics worker projects the solver state back onto that pose after each constrained substep, after fuel consumption and during unconstrained integration. It copies the corrected pose and velocity to Bepu. The COM offset changes as propellant drains. The engine systems, sequencing, fuel and control inputs remain live. Each separated clamp withdraws its arm. The new tower vessel retains its inactivity timer so KSA can mark it landed. Once on rails it no longer needs a free-step position correction. Only an explicit height edit moves a held rocket. Staging the tallest clamp alone does not lower it.

# State

StarMap BeforeMain registers ClampsHoldDown on PartTemplate and ClampsHoldDownData on PartInstance. HoldDown uses ModuleStateful with two floats in KSA's state list. A typical saved row is `<ClampsHoldDownData InstanceOf="HoldDown" LocalInstanceId="686" Gap="5.5" Horizontal="1.5" />`. The module key and XML names must remain stable. The two controls share the same setter and native editor history. Each editor tree compares part IDs and bounds once per render frame so moving a part invalidates the route even when the part count stays the same. Unchanged towers skip routing and fitting. Runtime anchor poses and rendering caches are temporary. No companion save files are needed.

# Asset pipeline

Blender MCP executed art/model.py in a clean Blender 5.3 process to create Library.blend. Three 2K procedural maps drive the metal, seam dirt, scratch normals, and chipped red paint. For regeneration use NumPy and Pillow to run art/finish.py first, then art/encode.py with the Blender installation directory as argument. Regenerate the library only when intentionally replacing it. Review art/showcase.json with tools/modeling/showcase.py. Run art/export.py with Blender in background mode to write the shared exporter geometry and ordered part template, then run tests/check.py. The release packages only native runtime assets.

# Known limits

- A clamp inside a fully obstructed bay can have no clear straight bearing. The solver falls back to the radial line. Move it to an exposed surface. A future solver could route a second bend. Neighboring clamps do not reserve space against one another.
- Terrain is sampled at the center of each horizontal foot. On steep slopes or at a platform edge, part of a plate may float or clip. Use an even pad or adjust reach. Other mods' custom platforms may require a separate height query.
- The constraint models a rigid hold with no load limit. Released towers are separate KSA vessels. Reloading a detached tower can recompute its automatic reach without the original rocket's bounds. Attached design and flight settings use the native module data.
