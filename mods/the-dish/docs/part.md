---
type: Design
title: The part
description: Axes, names and pivots shared with the art, size against weight, the tank and flying on it, the 2 m part, buoyancy, colliders, connector, control, antenna and power numbers, lights and the icon.
tags: [part, xml, art, physics, comms, the-dish]
generated: { by: claude-code, at: 2026-12-11T23:00:00Z }
status: stable
---

# Axes, names and pivots

Part +X is up the stack, part Y is the elevation axis. The modelling file is Z up, so authoring (x, y, z) is part
(X = z, Y = x, Z = y). The template pose points at the zenith and every sub-part rotation is the identity.

| Sub-part (in this order) | Origin, part X | Moves with | Material |
|---|---|---|---|
| `Tower` | 0 m, the centre of its base | nothing | `Tower` |
| `Turret` | 10.95 m, the azimuth axis at the ring track | azimuth | `Machinery` |
| `Hub` | 21.4 m, where the elevation axis crosses the azimuth axis | elevation, then azimuth | `Machinery` |
| `Reflector` | 21.4 m | elevation, then azimuth | `Reflector` |
| `BackStructure` | 21.4 m | elevation, then azimuth | `Steel` |
| `FocusCabin` | 21.4 m | elevation, then azimuth | `Cabin` |

The code reads the pivot from `Hub`'s template position, so new heights only change the XML. Ids are
`TheDish_Subpart_<X>`, meshes `TheDish_<X>` and `TheDish_<X>_VM` (a light copy for picking and bounds) in
`TheDish.glb`, hulls `_ColMesh_TheDish_<X>_<n>` in `TheDish_Collision.glb` (host only), textures
`<Material>_{Diffuse,Normal,ORM}.png`.

# Size and weight

The size is the real one: 64 m across, the lowest point of the bowl 27.4 m up, the focus cabin's roof at about 56 m.
The weight is not: the real telescope is a thousand tonnes above its tower. 20 t is what reaches orbit on the part's own
tank with a margin a person can fly: at 30 t much the same flight fell 0.4 km/s short. Drag is the real limit (some
5,200 square metres of it, times the dynamic pressure): KSA's default rocket, holding its attitude, levels off at
45 m/s under the dish and runs out of boosters 2 km up. The game breaks any craft this wide at 5 g.

The game adds the tank's walls to a part's mass by itself, 8.8 t here. `CustomMass` is the other 11.2 t, placed so that
both together are 20 t on the azimuth axis at X 16.2 m with the inertia of the real shape (`tools/mass-model.py`). It does not move when the dish turns, so turning pushes nothing. `CrashTolerance` is
3 MPa of contact pressure, like the game's big drives.

# The tank, and flying on it

Only the full-size part has the `Tower` tank: a `ConicalTank` as large as the tower's inside, 10.45 m long. Core writes
its tanks down at twice the radius they are drawn with ("true geometric radius" in `CoreFuelTankAGameData.xml`), so a
stock tank holds four times its shape. This one follows that: 4,334 cubic metres, 1,428 t of hydrolox. At its true
radius it held 359 t and burned almost a quarter of them on the first kilometre.

What is in the tank is the game's choice, as on stock tanks: the engines that reach it decide, and it is empty without
any. They reach it through the `Bottom` connector's `BulkFluid`, the stock engine plates' connectors and their own. On
the default rocket nothing does, and the tank stays empty.

The flight that works (`tools/fly-to-orbit.py`, test craft `parkes-flyer`, which the window's button **Make a Orbital
Parkes in Editor** opens) adds nothing but engines and solar panels:

* `CoreStructuralA_Prefab_EnginePlate1WDouble3WA`, turned upside down in the editor so that its engine nodes look down,
  with four LR91 Sea in the first sequence and two LR91 Vac in the second, spread under the tower. Moving an engine with
  the translate tool keeps its connection, so it keeps its fuel.
* Straight up to 25 km, some 70 m/s low down, where drag equals weight; then over, at full throttle from 45 km.
* The Sea engines off at 125 t. The game throttles a craft back to 90% of its 5 g, but not below an engine's lowest
  throttle: four LR91 Sea at 20% pass 5 g at 105 t, and the craft breaks up. So four Sea alone do not make orbit.
* Throttled LR91s burn less hydrogen than the full-throttle mix the game fills for: some 8 t of it stay behind.

# The 2 m part

`TheDish_Prefab_ParkesTelescopeSmall`, **Parkes (2m)**, is the same telescope for practical craft. The widest point
of the model is the rim at 64.66 m across its corners, so the scale is 2 / 64.66 = 0.03093; it stands 1.82 m tall. It
places the same sub-parts with that `<Scale>` (the game's own boosters and panels scale sub-parts this way), so it
adds no mesh, texture or hull, and drawing, hulls, bounds and the pivots the code reads all follow. What the game does
not scale is written out:

| | Full size | 2 m | Why |
|---|---|---|---|
| Sub-part places, centre of mass | | times 0.03093 | They are in the part's metres |
| Mass | 20 t | 120 kg | A large probe core's, whose avionics it has |
| Inertia per kg | 137, 222, 222 | 0.131, 0.213, 0.213 | Times the scale squared (`tools/mass-model.py`) |
| Connector | 13.2 m | 0.41 m | The tower's foot |
| Beacons | range 14 m, intensity 90 | 0.433 m, 0.0861 | A light's range and intensity ignore scale; intensity goes with distance squared. The one reason for a second cabin sub-part, `FocusCabinSmall`, made of the same meshes |

Everything in `<Components>` but the antenna's range and the tank, which only the big one has, is the same on purpose: a
battery in scale would relay for under a second. `tools/check-stage.py` holds the two together: sub-parts, one scale,
components, the range ratio, and 2 m across.

It costs the GPU as many triangles as the big one (205,000).

# Buoyancy

The game takes a craft's displaced volume from its bounding box: the cylinder inside it, along X. For this part that is
some 170,000 cubic metres, and 200 t of air lift an empty one off the pad: the first dish ever spawned floated away at 27 m/s.
`src/Game/BuoyancyHook.cs` corrects it for craft with a dish: the game's estimate for the other parts plus 1,700 cubic
metres times the cube of its size for each dish (the tower building is most of it; 0.05 for the 2 m part). Drag is the game's own, from its surface flow.

# Colliders

Convex hulls only (the game has no concave ones): one or a few per piece and a ring of wedges for the bowl, so there is
an inside to be in. A hull missing from the XML is a piece you fly through, so `tools/check-stage.py` compares both
lists.

# Connector and category

One connector, `Bottom`, at the tower's foot and 13.2 m wide like it. It stacks on the ordinary top and bottom
connectors whatever their size. The full-size one's passes fuel (`BulkFluid`). The editor category **The Dish** is the
mod's own; it allows root parts, so it is not greyed on an empty craft.

The full-size part is also in the stock **Capsules** category. The game lets parts be stuck on a surface by the target's
category (`FaceSnapTargetWhitelist`), and that one allows it: without the tag no solar panel goes on the tower. The dish
itself sticks to no surface.

# Control

`<Control />` with a probe core's avionics and shielding: the telescope's control room is in its tower, so the part is
an uncrewed command point. It obeys the comms rules like any probe, and it is its own antenna.

# Antenna and power

| | Value | Why |
|---|---|---|
| Range power, full size | 4,000,000,000 km | A link reaches the root of the two ends' product, so four times the 2 m part's range takes 16 times its power: 6.68 AU to a station or the 2 m part, 26.7 AU to another full-size one, 20 million km to a large probe core |
| Range power, 2 m | 250,000,000 km | A stock ground station's: 1.67 AU to a station or another 2 m part, 5 million km to a large probe core |
| Relay load | 20 kW | A deep space transmitter; drawn only while another craft's next hop is this one |
| Battery | 120 kWh | Six hours of relaying. Stock batteries hold up to 30 kJ and a medium tracking solar panel made 377 W, so a smaller one would be flat in an orbit. Ten times the largest round one would be 300 kJ, 15 seconds of relaying |
| Housekeeping | 12 W | A large probe core's, with a power switch (no status light: the game would tint the lit windows with it) |
| Lights | 20 W | On the part's light switch, off by default |

The game counts only a craft's strongest antenna, at the craft's position, and the same in every direction.

# Lights and icon

The lit windows and lamps are `Tower_Emissive.png`. The game adds an emissive map at full strength while the part's light
switch is on, by day too, and reads only its red channel, so lit windows are white. The switch turns them and the beacons
on together; it starts off, because windows that glow at noon look wrong.

Two red point lights on the cabin's roof tilt with it. Intensity 90 (stock lamps have 2 to 10 at arm's length) is what
shows as a beacon from 100 m. The game draws icons with part +X up from 25 degrees above;
`ThumbnailRotation` only adds a small spin. Each sub-part has one `PartModel`, since an icon keeps only the last.
