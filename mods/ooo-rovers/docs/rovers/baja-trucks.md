---
type: design
title: Baja trucks
description: Why the Earth and Mars Baja trucks have the wheels, suspension, motors and frames they have, how players extend them, and how their models are rebuilt.
status: stable
---

The Earth and Mars Baja are the fast two-seat trucks among the ready-made rovers. [parts.md](parts.md) has every number the
game uses; this page has the reasons. Axes are the parts' own: X up, Y outboard, Z forward, metres.

# What they are for

A drive base, not a finished vehicle. Wheels, motors, brakes and suspension are self contained, a core and two batteries run
them, and everything else is room for the player's equipment: open trays and decks with nodes on top, bare deck and tube
surfaces that take surface parts, and a lip at each end and along each side that takes the game's own structural panels. No doors, roof,
hood, bottles, numbers, side steps or ladders (the owner's choice, 2026-12-22). Lamps are separate parts and fit any rover.

# Extending them in the editor

* **Lips.** Hold a panel near the lip and it snaps by its edge. The game offers only a held panel's outermost edges and joins only equal
  lengths: `PanelFA` (1 x 1 m) seats across the whole 1 m lip, `PanelCA` (2 x 0.5 m) seats by its 0.5 m end, two of them side by side, and
  the next panel continues from there. A panel's 2 m side does not fit a 1 m lip, but the lip along each side is 2 m long, level with the
  deck and in one straight line at Y 1.00: it takes a 2 m side whole, or 1 m and 0.5 m edges in a row. The side
  lips have no collision box of their own: contact pressure is force over the touched box's area, and thin strips there seemed to
  make the frame fail more often in the Mars ridge landing (4 of 15 against 1 of 17), which is at the limit of what the truck survives. The panel lies level; the editor's roll keys
  fold it about the edge. With two panels close together, zoom in: the game holds on to the edge it took last until the
  cursor is clearly nearer another one.
* **Nodes.** Seven on the Earth frame, six on the Mars frame, facing up, for anything with a stack connector.
* **Surfaces.** Floors, trays, decks and tubes are collision hulls, which is what the game's surface snap looks for.

The `baja-mounts` scenario of the core does all of this through the stock editor.

# Verified

KSA 2026.12.7.6067, 2026-12-22, Windows, `high` profile. The scenarios `earth-baja-handling`, `mars-baja-handling`, both ridges, `mars-baja-rock`,
`baja-mounts`, `baja-lamps` and `standalone-catalogue` of the core pass with the final models. Earth: 30.2 m/s, tilt 6.4 degrees in the turn,
0.96 s in the air over a natural ridge. Mars: 22.3 m/s, 5.3 degrees, 6.0 s in the air, and over a 0.8 m rock. All 24 parts stay on,
no solver fallbacks. Frame rate on Mars, RTX 5090, vsync off, no crew: Earth Baja 357 a second, Dune Runner 348.

# Wheels

Both are airless: a truck that lands on rocks at speed should not depend on air pressure, and on Mars rubber turns to glass at
night. The Earth wheel is a rubber tread band with a stiff shear belt on polyurethane spokes. The Mars wheel is a spring
wheel of superelastic nickel-titanium with shallow bars; it is wide because the regolith is weak, and soft because the
truck weighs little there. The tread is shallow on both: these are for speed on firm ground, and deep bars shake.

# Why they are long

A prototype on the Dune Runner's 2.96 m wheelbase had a 3.59 m track, wider than it was long. Desert race trucks (Mason, Jimco) have a wheelbase of 3.15 to
3.18 m and an overall width of 2.34 m on 40 inch (1.02 m) tyres. Scaled by tyre size that is about 4.0 m.

The lab solver was run on both trucks with the new wheels for wheelbases of 2.96 to 4.1 m and tracks of 3.0 to 3.59 m
(flat and mildly rough ground, Earth 24 m/s, Mars 18 m/s, full steering, driver aids on). Cornering stayed within
0.04 g for every layout, all wheels stayed on the ground, and body lean was at most 7.1 degrees. A longer wheelbase
turns less under braking: with a small yaw nudge and full brakes the Mars truck spun round at 2.96 m and turned
11 to 14 degrees at 4.1 m. Partial braking on Mars still spins it at every wheelbase, which needs brake balance or
anti-lock, not a different body.

# Layout

| | Earth | Mars |
|---|---|---|
| Mass without crew | 1.85 t | 1.24 t |
| Wheelbase | 3.80 | 4.00 |
| Track, wheel centres | 3.20 | 3.32 |
| Suspension pads on the body, Y | +-0.30 | +-0.36 |
| Pad to motor face (hinge, arm, upright) | 1.01 | 1.06 |
| Motor length | 0.25 | 0.20 |
| Wheel centre outboard of the hub face | 0.04 | 0.04 |
| Belly above ground at ride height | 0.60 | 0.65 |
| Wheel travel, bump and droop | 0.40, 0.34 | 0.36, 0.32 |
| Steering, all four corners | 35 degrees | 35 degrees |

The body is narrow at both axles and wide between them, as on a race truck: long arms need the room, and at full lock
the tyre sweeps in to about Y 0.90 and to about 0.72 m from the axle along Z. The cabin sits between the axles.

# Loads

Counted for 2.4 t and 1.7 t, the weight with a full load of equipment.

| | Earth | Mars |
|---|---|---|
| Static load per wheel | 5.9 kN | 1.6 kN |
| Design landing load per wheel | 26 kN (4.5 x static) | 13 kN (8 x static) |
| Design side load, outer wheel | 11 kN | 3.3 kN |
| Lower arm, along its length | 23 kN | 7.6 kN |
| Shock load at a 0.62 motion ratio | 43 kN | 20 kN |
| Wheel rate for a 1.2 Hz ride | 27 kN/m | 19 kN/m |
| Shock stroke at a 0.62 motion ratio | 0.46 | 0.42 |

First-order hand calculations: arm lengths 0.80 and 0.85, ball joints 0.42 apart, the shock bending the lower arm.

* Earth lower arm: two plain steel tubes of 63.5 x 3.2 mm are not enough (safety factor 0.9 in 4130). It has to be a
  boxed, plated arm, which is what race trucks use.
* Mars lower arm: two titanium tubes of 50.8 x 3 mm hold with a factor of 2.
* A 0.4 to 0.46 m stroke makes the extended shock about 1.0 to 1.2 m long, so its top mount has to stand well above the
  upper arm. Tall shock towers are part of the look and are needed.

# Motors

| | Earth | Mars |
|---|---|---|
| Torque, peak power, no-load speed | 2,500 Nm, 75 kW, 65 rad/s | 1,200 Nm, 40 kW, 44 rad/s |
| Service brake | 4,500 Nm | 2,200 Nm |
| Mass | 55 kg | 32 kg |
| Outer size, diameter x length | 0.46 x 0.25 | 0.36 x 0.20 |
| Heat at peak power | 6.8 kW | 4 kW |
| Brake energy for one full stop, per wheel | 307 kJ | 114 kJ |

* Earth is a direct-drive outer-rotor motor. The Elaphe L1500 gives 1,500 Nm from 0.464 m diameter, 0.142 m length and
  33 kg; the same torque per length gives 2,500 Nm at 0.24 m and 55 kg, which is the prototype's mass. It is liquid
  cooled. The brake is a ring disc of about 0.42 m gripped from inside by a six-piston caliper.
* Mars is a sealed inner-rotor motor with a planetary reduction of about 6:1. Air at 600 Pa carries almost no heat away,
  so cooling fins would do nothing: heat leaves through the upright by a pumped loop to radiators on the body. The brake
  is a sealed multi-disc pack, because an open disc would grind dust. Labyrinth seal at the output, heater for cold starts.

# Frames

800 kg of steel on Earth, 620 kg of titanium and aluminium on Mars. The battery that a first design had in the floor is gone: the
two `BatteryL` on the deck are all there is, so the trucks are lighter than the loads above and have that much to spare for
equipment. The centre of mass lies 0.15 and 0.17 m below the suspension pads.

# Models

The ten parts are built by their own scripts in `art/` and kept as `art/<Name>.blend` (`"kept": true` in `dims.json`): the light mesh
wearing maps baked from a detailed one. The export reads the kept file, and adds the picking meshes and hulls from `dims.json`.

| Part | Script | Data |
|---|---|---|
| `WheelEarthBaja`, `WheelMarsBaja` | `baja_wheels.py` (`wheel_earthbaja.py`, `wheel_marsbaja.py`, `surfaces_baja.py`) | `baja_wheels.json` |
| `Corner*`, `Motor*` | `baja_truck_bake.py` (`baja_truck_earth.py`, `baja_truck_mars.py`, `baja_truck_corner.py`, `baja_truck_kit.py`, `baja_truck_detail.py`, `baja_truck_surfaces.py`) | `baja_trucks.json` |
| `BodyEarthBaja` | `baja_body_earth.py`, `surfaces_baja_body_earth.py` | `baja_body_earth.json` |
| `BodyMarsBaja` | `baja_body_mars.py`, `surfaces_baja_body_mars.py` | `baja_body_mars.json` |
| `RallyLampL`, `RallyLampS` | `rally_lamps.py`, `surfaces_rally_lamps.py` | `rally_lamps.json` |

* Each script's header says how to run it. `baja_trucks.py` and `baja_truck_render.py` put whole trucks together for pictures.
* Bake wheels and corners at 4096, then `ship_masters.py <Set> ...` brings the masters to the size they ship at, with the encoder's own
  filter. A blend file and its maps belong together: the atlas layout changes with every new bake.
* **The game hides back faces, Blender's previews do not.** A face that was left out or turned inside out shows as a hole only in
  the game. The light meshes leave out what nothing can see, so look at every changed part in the game from all sides.
* The lamps' tilt is the clip `Animations/OutOfOptions_Rover_RallyLamp*.glb`. KSA moves a still node by its animated parent: the clip
  animates `Hinge`, the sub-part is its child `Head`. A new part stands at time 0, so level is the first frame.

# Part contract

The parts keep the shape of the existing ones, so the core needs no new code: a corner is
`Base`, `UpperArm`, `LowerArm`, `Upright`, `SpringUpper`, `SpringLower`, `Coil`, `TieRod`; a motor is `Stator` and
`Rotor`; a body is one `Body`. One corner model serves all four places on a truck, turned round for the other side. The
seats, core, batteries and lamps are separate parts on the frame's nodes.
