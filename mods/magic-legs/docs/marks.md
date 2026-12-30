---
type: Architecture
description: Contact selection, continuous scrapes, material baking and independent mark history.
---
# Terrain contact marks

Magic Legs works alone. The [headless library](../../../libs/SurfaceMarks/README.md) assigns EVA contacts to kittens. For other contacts, check the full part that owns the collider for an `OutOfOptionsWheel` template component, including third-party wheel packs. Only that part belongs to the tire system. A leg, hull or payload can still mark soil on the same craft, regardless of which control point is active. Both loaded shoes and rigid subparts use `Part.FullPart` before reduction and filtering. No assembly lookup, vehicle scan or registration order participates.

## Sampling

A prefix on ConstraintSim.Simulate opens a per-bubble pass before the shock solve. PartContactLoad.Report supplies penetrating hull and stock foot contacts with a static terrain collider. Transform its body-local point and normal by the Bepu pose. Include angular velocity at the contact arm. The support solver separately contributes the centre of a loaded shoe projected onto the plane of the winning tip or rim sample. That sample wins over the rigid stop. Other colliders reduce to the deepest hit per full part. No additional ray casts are necessary.

After the step, add the double-precision bubble origin in the body-fixed frame. A weak per-part history filters jitter and stationary wake-ups. A gap over 180 ms rearms the contact. Continuous movement of at least 18 cm emits a scrape at the midpoint of actual tangent travel. Steps over 1.36 m start a fresh mark to avoid bridging teleports. Speed into the surface, sliding speed and available pad load control visual relief. These are visual estimates. They never feed back into the force solve.

Workers stage at most 512 new impressions per joined update. Universe.ApplyVehicleSolvers drains them into a 2,048-slot trail. The separate `magic-legs-marks.bin.gz` file uses MLM1 version 1. EVA prints and wheel tracks have independent retention, wear and save files. Unloading a mod removes its renderer.

## Relief

Run `node tools/vehicles.mjs` here from the Magic Legs mod directory. Commit Contacts.png, VehicleMasks.cs and the [side-lit proof](media/vehicle-marks.png) together. The 768 by 3072 linear atlas contains 36 square 256-pixel cells. Red and green store slope, blue holds signed height and alpha stores coverage. Ground colour comes from the scene. Sun-facing slopes, horizon samples and parallax change with the lighting and camera.

On Luna, Magic Legs scales the rendered relief by `1.48 * sqrt(force / 255)` so a gentle touchdown still displaces visible soil. At close range this affects parallax, slope and self-shadow. As the smaller grooves filter away, the shader compares the sunward and opposite sides of the depression and darkens the recessed bed. The renderer selects this response from the visible body and mark owner. Existing marks pick it up when loaded. The contact solver, archive and terrain mesh are unchanged.

| IDs | Use |
| --- | --- |
| 30-35 | Circular shoe beds with a central impression and displaced rim |
| 36-41 | Blunt and edge-first impacts with broken shoulders |
| 42-47 | Initial sliding impacts with a pushed bank at the leading end |
| 48-59 | Joined scrapes in three widths with four surfaces each |
| 60-65 | Six further medium-width variations with fractured cuts and soil filling individual grooves |

A continuous pass fixes the groove cross-section and alternates compatible textures. Body-fixed coordinates vary the abrasion. The medium profile keeps a common groove alignment across all ten tiles. Loose grains break up individual cuts, which vary in depth and taper independently. These details are baked into the atlas and require no extra draw calls. Neighbouring segments extend 84 mm beyond each sampled end. Complementary fades cover the 168 mm overlap even on unequal segments. Wear skips only a matching adjoining end. A later crossing still scuffs the older mark.
