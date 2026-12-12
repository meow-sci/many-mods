---
type: Design
title: The part
description: Axes, names and pivots shared with the art, size against weight, buoyancy, colliders, connector, control, antenna and power numbers, lights and the icon.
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
The weight is not: the real telescope is a thousand tonnes above its tower. 30 t is what KSA's default rocket (about
560 t, 10.3 MN at lift-off) still lifts at a thrust to weight ratio of 1.8. Drag is the
real limit: that rocket, holding its attitude, levels off at 45 m/s and runs out of boosters 2 km up. The game breaks any craft this wide at 5 g.

`CustomMass` puts the 30 t on the azimuth axis at X 16.2 m with the inertia of the real shape
(`tools/mass-model.py`). It does not move when the dish turns, so turning pushes nothing. `CrashTolerance` is
3 MPa of contact pressure, like the game's big drives.

# Buoyancy

The game takes a craft's displaced volume from its bounding box: the cylinder inside it, along X. For this part that is
some 170,000 cubic metres, and 200 t of air lift 30 t off the pad: the first dish ever spawned floated away at 27 m/s.
`src/Game/BuoyancyHook.cs` corrects it for craft with a dish: the game's estimate for the other parts plus 1,700 cubic
metres for the dish (the tower building is most of it). Drag is the game's own, from its surface flow.

# Colliders

Convex hulls only (the game has no concave ones): one or a few per piece and a ring of wedges for the bowl, so there is
an inside to be in. A hull missing from the XML is a piece you fly through, so `tools/check-stage.py` compares both
lists.

# Connector and category

One connector, `Bottom`, at the tower's foot and 13.2 m wide like it. It stacks on the ordinary top and bottom
connectors whatever their size. There is no surface attachment. The editor category **The Dish** is the mod's own; it
allows root parts, so it is not greyed on an empty craft.

# Control

`<Control />` with a probe core's avionics and shielding: the telescope's control room is in its tower, so the part is
an uncrewed command point. It obeys the comms rules like any probe, and it is its own antenna.

# Antenna and power

| | Value | Why |
|---|---|---|
| Range power | 250,000,000 km | A stock ground station's. A link reaches the root of the two ends' product: 1.67 AU to a station or another dish, 5 million km to a large probe core |
| Relay load | 20 kW | A deep space transmitter; drawn only while another craft's next hop is this one |
| Battery | 120 kWh | Six hours of relaying. Stock batteries hold up to 30 kJ and stock panels make up to 200 W, so a smaller one would be flat in an orbit |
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
