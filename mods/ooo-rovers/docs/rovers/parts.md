---
type: Contract
title: Rover part catalogue
description: Every rover part with its axes, pivots, connectors, sub-parts, size, mass and physics numbers; the shared contract of art, XML and simulation.
tags: [rovers, parts, catalogue, xml]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

# Rules

* Metres, kilograms, radians. Part axes: **+X up, +Y away from the rover's middle (outboard), +Z forward** (seats excepted: see "Seats"). Left-hand
  parts are mirrored: outboard is -Y. Chassis: +Y right.
* A craft is built with +X up, as the game stands craft on the ground and pads.
* **A rover is built from parts, on any body.** Suspensions, motors, wheels, batteries and the core attach to anything: our
  chassis, stock tanks, panels, struts, another mod's parts. Nothing in the simulation asks what the body is; it takes mass
  and inertia from the game and the wheels' places from the craft. Our chassis are plain structure with no special role.
* **The rover core makes a craft a rover**: it sets forward (+Z) and up (+X), drives the motors and steering, and gives control. Both
  directions are marked on it. The way the body, a tank or the stack axis points does not matter. With several cores the one picked in
  the window counts, else the first in the part list.
* Without a core, wheels and suspensions still carry, bounce and roll freely; they cannot be driven, steered or braked, and the window
  says that a core is missing.
* The editor copies parts by turning them about the stack axis; it cannot mirror. So corner suspensions, motors and wheels
  look right turned by 180 degrees (same front and back), and rocker-bogies come as Left and Right.
* Everything that moves is a sub-part whose origin is its pivot. Each sub-part draws one model with one material (the
  part icon keeps only the last). Ids, order and connector keys are final once released.
* Connector normals: `Rotation Z = +1.5708` faces +Y, `-1.5708` faces -Y, `3.1416` faces -X, none faces +X.
* The game seats a held part on another part in two ways, and one connector cannot do both: a `ToSurface` connector sits on
  any face of a part that takes surface mounts (stock tanks, panels, struts, capsules, our chassis) and never on a node; a plain
  connector joins nodes and never sits on a face. So parts that should go both ways carry both: wheels and motors a
  `Surface` connector beside their stack one; suspensions, cores, batteries and the mast a `Node` beside their surface
  connector, listed last, all at the same place and facing.
* Colliders: simple closed shapes on fixed sub-parts only. **Wheels have no collider of their own size**: a small hub
  cylinder (0.35 R) keeps kittens and wrecks out; it moves with the drawn wheel ([integration.md](../../../ooo-rovers-core/docs/rovers/integration.md), "Looks"),
  so it stays inside the wheel, clear of anything the wheel rolls over. The simulation does the rest.
* Physics numbers are part XML: one `OutOfOptions*` element in the part's `<Components>` ([making-parts.md](../../../ooo-rovers-core/docs/rovers/making-parts.md) lists every
  attribute, unit and default), read from every loaded part of every mod. Nothing in one part stops the others: a part missing a
  required attribute, a part id met twice and a part with any number outside its range is skipped and logged with its mod. Ranges: wheel radius 0.02 to 3 m, width 0.01 to 2 m, mass 0.05 to 5 000 kg, crown drop up to half the radius,
  spin inertia above 0 and at most mass x radius^2, radial stiffness 100 to 1e8 N/m, stop travel up to the radius, stop stiffness up
  to 1e9 N/m, 0 to 1 000 grousers of at most 0.1 m, rock grip 0 to 2, rolling resistance 0 to 0.5, centre within 2 m; motor stall
  torque 0.01 to 1e5 N m, peak power 0.1 W to 10 MW, no-load speed 0.1 to 1 000 rad/s, efficiency 0.05 to 1, brake up to 1e6 N m,
  copper loss up to 100 W/Nm2, mass 0.01 to 5 000 kg, length up to 5 m; corner mass 0.1 to 5 000 kg with the moving mass at most
  that, travel 0.001 to 2 m each way, wheel rate 1 to 1e7 N/m (max not below min), damping ratios 0 to 3, steering limit at most
  90 degrees and rate at most 20 rad/s; rocker-bogie masses 0.01 to 5 000 kg (base from 0), rocker and bogie limits above 0 and
  at most 90 degrees, side `left` or `right`, wheelbase up to 10 m; every point within 10 m of the part's origin, pivot axes not
  zero; cores, batteries and bodies 0.01 to 1e5 kg and at most 50 m a side.
* Editor category: `Rovers` (`EditorTagDef`, `FaceSnapBlacklist`, `FaceSnapTargetWhitelist`, root allowed because of the chassis).
* Icons (`ThumbnailRotation`, XYZ radians): wheels and motors -0.61 about X, seen from outboard, ahead and above;
  corners -1.13 (from ahead, both wishbones); rocker-bogies -0.52 (Right) and -2.62 (Left), from outboard; cores and
  batteries (-0.96, 0, 0.35) and bodies (-0.87, 0, 0.52), from above, ahead and to the side; the mast -0.87, upright.
* Numbers below live in `assets/OutOfOptionsRovers.xml` (the `OutOfOptions*` elements; mass, connectors and hulls are the game's own XML).
  `tools/check-parts.py --write-json` writes them to `assets/Content/rover-parts.json` for the lab and the physics tests, and
  `tools/check-parts.py` compares both with this page's tables and with the meshes.

# Building a rover in the editor

1. Start with **Build New Vehicle**. Place a rover body or a stock root part that accepts surface mounts, such as a
   structural strut cube, panel or tank. Every supplied rover part also accepts stock surface-mounted accessories, using its existing picking geometry (or the chassis collision hull).
2. Add a rover core with its forward arrow pointing toward the intended nose, and fit a battery. Use **Mods > Out of Alignment Rovers**
   to check the core direction, number of driven wheels, and any setup warnings.
3. Attach corner suspensions to the sides of the body. The mounting face points toward the body and each hub points
   outboard. Snap a hub motor's inner connector to the suspension hub and a wheel to the motor's outer connector.
   An unpowered wheel can attach directly to a suspension hub. Hub motors can also mount directly to the body.
4. Name the vehicle without spaces. Choose a stock launch location in the editor's launch controls.
   With ooo-launch-complex enabled, Earth also has **Jazzy Rover Proving Grounds**. After launch, let the rover
   settle before testing **W**, **A/D**, and **Space**. The provider includes the virtual wheel treads in the stock
   launch clearance calculation so the smaller hub collision meshes do not set the starting height.

# Names

Part `OutOfOptions_Rover_<Name>`, sub-part and render mesh `OutOfOptions_Rover_<Name>_<Sub>`, picking mesh `OutOfOptions_Rover_<Name>_<Sub>_VM`,
hull `_ColMesh_OutOfOptions_Rover_<Name>_<n>`, material and textures `OutOfOptions_Rover_<Set>` (`_Diffuse`, `_Normal`, `_ORM`).

# Wheels

Origin on the mounting face, connectors `Hub` and `Surface` (`ToSurface`, for a bare wheel on a body) there facing -Y. The
wheel centre is `Centre` along +Y (the hub motor sits inside the wheel). Sub-part 0 `Wheel` turns about +Y at the centre; a
second one `Inner` turns with it where listed. The diameter is the skin's; grousers stand on it.

| Name | Shown as | Modelled on | Diameter | Width | Centre Y | Mass | Radial stiffness (N/m) | Grousers (number x height) | Rock grip | Inner |
|---|---|---|---|---|---|---|---|---|---|---|
| `WheelScout` | Scout Wheel (0.26 m) | Spirit and Opportunity: strongly crowned black drum, 8 spiral flexures cut from the same billet, amber foam between them, straight bars | 0.262 (0.232 at the edges) | 0.16 | -0.02 | 1.0 | 60 000 | 25 x 0.005 | 0.65 | no |
| `WheelChevron` | Chevron Wheel (0.5 m) | Curiosity: thin aluminium skin, 24 pitches of 15 degrees (19 chevrons, then 8 straight bars around three rows of marker holes), 6 titanium flexures | 0.50 | 0.40 | -0.05 | 4 | 120 000 | 24 x 0.0075 | 0.70 | `Inner` (titanium spokes and hub) |
| `WheelFineTread` | Fine-Tread Wheel (0.53 m) | Perseverance: narrower, thicker skin, 48 gently curved grousers, 6 wider titanium spokes | 0.526 | 0.336 | -0.04 | 7 | 180 000 | 48 x 0.010 | 0.75 | `Inner` |
| `WheelMesh` | Mesh Wheel (0.82 m) | Lunar Roving Vehicle: woven zinc-coated wire, titanium chevron straps over half of it, spun aluminium hub, titanium inner stop | 0.818 | 0.23 | -0.02 | 5.4 | 6 800 (then 106 500 past 0.083 m, the inner stop) | 64 x 0.002 | 0.60 | `Inner` (hub and stop) |
| `WheelSpring` | Spring Wheel (0.9 m) | superelastic nickel-titanium spring tyre | 0.90 | 0.32 | -0.03 | 15 | 45 000 (then 250 000 past 0.11 m) | 72 x 0.003 | 0.80 | `Inner` (rim) |
| `WheelEarthBaja` | Earth Baja Wheel (1.24 m) | airless off-road wheel: rubber tread band on polyurethane spokes over a cast rim ([baja-trucks.md](baja-trucks.md)) | 1.24 | 0.50 | 0.04 | 55 | 60 000 (then 850 000 past 0.16 m) | 80 x 0.022 | 1.10 | `Inner` (rim, hub and brake disc) |
| `WheelMarsBaja` | Mars Baja Wheel (1.4 m) | spring wheel of superelastic nickel-titanium with shallow bars | 1.40 | 0.70 | 0.04 | 32 | 10 000 (then 250 000 past 0.20 m) | 60 x 0.035 | 1.30 | `Inner` (rim and hub) |

Derived numbers, in the XML beside the ones above:

* **Spin inertia** = 0.7 x mass x R² (most of a rover wheel's mass is in its skin and grousers; a thin hoop would be 1.0, a
  solid disc 0.5).
* **Crown drop**, how much smaller the radius is 0.36 of the width from the middle (`WheelSpec`): the Scout's drum is 0.015 m
  smaller at its edges (0.262 against 0.232), so 0.015 x (0.36 / 0.5)² = 0.0078 on a parabolic crown. The others are nearly
  flat: 0.002 Chevron, 0.004 Fine-Tread, 0.010 Mesh, 0.015 Spring, judged from the photographs.
* **Rolling resistance** (bearings and tread flexing): 0.01 for the rigid skins (Scout, Chevron, Fine-Tread), 0.02 for the
  wire mesh and the spring tyre.

| Name | Spin inertia (kg m²) | Crown drop | Rolling resistance |
|---|---|---|---|
| `WheelScout` | 0.012 | 0.0078 | 0.01 |
| `WheelChevron` | 0.175 | 0.002 | 0.01 |
| `WheelFineTread` | 0.3389 | 0.004 | 0.01 |
| `WheelMesh` | 0.6323 | 0.010 | 0.02 |
| `WheelSpring` | 2.1263 | 0.015 | 0.02 |
| `WheelEarthBaja` | 14.7994 | 0.015 | 0.025 |
| `WheelMarsBaja` | 10.976 | 0.015 | 0.018 |

# Cores

Origin at the mounting face, connectors `Mount` (facing -X, `ToSurface`) and `Node` (the same, for a strut end or a chassis
node, listed last) there, connector `Top`. One sub-part `Body`, no moving
sub-part. A core is not a craft's root: the game takes no part with a surface connector as the root (`IsAllowedAsRootPart`), so a
craft starts from a chassis or any stock part and the core goes on it. Each holds `Control` (works without crew, like a probe core),
`Avionics`, a small `Antenna` (`Link`: 1 000 km and 5 W relaying for the tiny one, 100 000 km and 10 W for the other; under the
game's default comms rules an uncrewed craft with no link keeps only attitude control), a small battery to keep itself awake
(`KeepAwake`), and a standing draw (`Housekeeping`, with a switch). A centered arrow in relief and a lit nose show the way. The nose glows through the
material's `Emissive` map, but the game takes only that map's red channel as a mask and colours it itself as a status light, by the part's battery charge or its power state
(`PartTreeRenderData.ComputeOwnerDynamicState`). In the game the lamp reads green (seen blue on one craft), not the amber
of the renders.

| Name | Shown as | Size X x Y x Z | Mass | Battery | Draw | For |
|---|---|---|---|---|---|---|
| `CoreS` | Rover Core Tiny | 0.10 x 0.15 x 0.20 | 1.5 | 0.1 MJ | 4 W | small robots |
| `CoreM` | Rover Core | 0.10 x 0.30 x 0.40 | 9 | 0.5 MJ | 20 W | everything larger, crewed ones too |

# Batteries

Origin at the mounting face, connectors `Mount` (facing -X, `ToSurface`), `Top` and `Node` (as `Mount`, for nodes; listed
last). Physical subpart `Body` followed by shared render-only hardware, fins, cable, grab handle, mounting skirt, status
indicators and placard. The energy is a
`Battery` named `Cells`. Stock batteries hold a few kJ, seconds of driving.

| Name | Shown as | Size X x Y x Z | Mass | Energy |
|---|---|---|---|---|
| `BatteryS` | Rover Battery S | 0.08 x 0.14 x 0.20 | 3 | 1.6 MJ |
| `BatteryM` | Rover Battery M | 0.16 x 0.30 x 0.40 | 17 | 9 MJ |
| `BatteryL` | Rover Battery L | 0.24 x 0.45 x 0.60 | 58 | 31 MJ |

# Hub motors

Origin on the inner face. Connectors `Inner` (at 0, facing -Y), `Outer` (at `Length`, facing +Y) and `Surface` (at 0,
facing -Y, `ToSurface`, for a motor straight on a body). Sub-parts `Stator` (steers and bounces, does not spin) and `Rotor`
(the output flange, spins). `PowerConsumer Key="Drive"` with `Consumed` at the peak power: the editor's power figure shows it,
and it is drawn only while the rover asks for power (`docs/rovers/integration.md`, "Power").

| Name | Shown as | Diameter | Length | Mass | Stall torque (Nm) | Peak power (W) | No-load speed (rad/s) | Efficiency | Brake (Nm) | Loss (W/Nm2) |
|---|---|---|---|---|---|---|---|---|---|---|
| `MotorS` | Hub Motor S | 0.10 | 0.12 | 1.2 | 10 | 40 | 12 | 0.70 | 20 | 0.35 |
| `MotorM` | Hub Motor M | 0.19 | 0.20 | 7 | 250 | 400 | 8 | 0.75 | 500 | 0.004 |
| `MotorL` | Hub Motor L | 0.24 | 0.16 | 9 | 160 | 3 000 | 45 | 0.80 | 400 | 0.012 |
| `MotorXL` | Hub Motor XL | 0.30 | 0.22 | 24 | 900 | 22 000 | 90 | 0.88 | 1 800 | 0.002 |
| `MotorEarthBaja` | Hub Motor Earth Baja | 0.46 | 0.25 | 55 | 2 500 | 75 000 | 65 | 0.91 | 4 500 | 0.00055 |
| `MotorMarsBaja` | Hub Motor Mars Baja | 0.36 | 0.20 | 32 | 1 200 | 40 000 | 44 | 0.90 | 2 200 | 0.002 |

A wheel without a motor rolls freely and has no brake.

Tuned on the lab's courses: Motor S has 10 N m (a small geared hub motor; with 6 N m a Scout wheel pushed 46 N, less
than the 56 N share of its weight on Mars it must lift up a rock's face, 10 N m gives 77 N) and Motor L 3 kW up to 45 rad/s (about 18 m/s on the Mesh wheel, so the Moon Buggy
and Tank Crawler reach the 15 m/s the fun courses ask for; 1.5 kW and 14 rad/s held them under 6 m/s).

# Suspensions

They fit flat and round surfaces and structural connectors of any part. A motor, or a bare wheel, can also sit straight on a body: no
suspension, only the wheel's own give. Origin on the mounting face, connectors `Mount` (facing the chassis, `ToSurface`) and `Node`
(the same place and facing, for structural connectors) there, listed last. Hub connectors face outboard.

Steering, for both kinds: the hub and the wheel on it turn about an axis along X (`SteerAxis` in the XML) through a
steering pivot: a corner's kingpin, the upright's pivot (`steerPivot`); for a rocker-bogie's front and rear forks, the wheel
centre (`steerPivotFront`, `steerPivotRear`; the forks' sub-part pivots lie on that line).

## Corner suspensions (springs and dampers, steerable)

One coordinate: the swing of a virtual arm about the Z axis through `Pivot`; the upright stays upright. Connector `Hub`.
Sub-parts in order: `Base` (bracket, fixed), `UpperArm`, `LowerArm` (hinged on the bracket), `Upright` (moves, steers),
`SpringUpper`, `SpringLower` (damper body and rod, aimed at each other), `Coil` (stretched between them), `TieRod`.

| Name | Shown as | Modelled on | Hub at rest (X, Y) | Pivot (X, Y) | Travel up / down | Wheel rate range (N/m) | Damping ratio bump / rebound | Mass | Steering |
|---|---|---|---|---|---|---|---|---|---|
| `CornerL` | Wishbone Corner L | LRV: upper and lower arms, torsion bars, one damper | -0.16, 0.42 | 0.00, -0.25 | 0.13 / 0.15 | 2 000 to 16 000 | 0.30 / 0.50 | 11 | 32 degrees, 60 degrees/s |
| `CornerXL` | Long-Travel Corner XL | desert race truck and HERC rovers: long arms, coil-over with reservoir | -0.28, 0.62 | -0.1233, 0.0928 | 0.28 / 0.28 | 4 000 to 60 000 | 0.35 / 0.60 | 34 | 30 degrees, 90 degrees/s |
| `CornerEarthBaja` | Baja Corner Earth | trophy truck front corner: box-section arms, coil-over beside a bypass damper | -0.33, 1.01 | -0.14, 0.13 | 0.40 / 0.34 | 12 000 to 100 000 | 0.55 / 0.68 | 110 | 35 degrees, 100 degrees/s |
| `CornerMarsBaja` | Baja Corner Mars | the same layout in titanium and aluminium, white fender on the upright | -0.30, 1.06 | -0.065, 0.10 | 0.36 / 0.32 | 2 500 to 35 000 | 0.50 / 0.65 | 50 | 35 degrees, 100 degrees/s |

Each corner carries two masses, in this order in the XML: the fixed pieces and what moves with the wheel (`massMoving`,
`massCentreMoving`). The arms count half each way (one end on the bracket, one on the upright); the upright and the lower
damper count whole; the bracket, upper damper, coil and tie rod are fixed. To redo the moving centre by hand, take the
joint points of the part in `art/dims.json` (`points`, `hub`) and place each moving piece:

* each arm's half at the middle of its hinge and its ball joint (`upperHinge`..`upperBall`, `lowerHinge`..`lowerBall`);
* the upright at the mean of `upperBall`, `lowerBall` and `hub`;
* the lower damper a quarter of the way from `springBottom` towards `springTop`.

`massCentreMoving` is the mass-weighted mean of those four places. For `CornerL`: upper arm half 0.7 kg at
(0.0693, 0.205, 0), lower arm half 1.0 kg at (-0.2278, 0.205, 0), upright 3.4 kg at (-0.1277, 0.3667, 0), lower damper
0.4 kg at (-0.1705, 0.2067, 0); 5.5 kg in all at (-0.1239, 0.3051, 0). For `CornerXL`: 2.0 kg at (0.1184, 0.31, 0), 3.0 kg
at (-0.2576, 0.31, 0), 12 kg at (-0.1813, 0.5533, 0), 2.0 kg at (-0.1875, 0.2815, 0); 19 kg at (-0.1625, 0.4607, 0). The
fixed pieces go the same way: the bracket at the middle of the base box, the arms' other halves as above, the upper damper
a quarter of the way from `springTop`, the coil at the middle of the spring line, the tie rod at the middle of
`tieInner`..`tieOuter`. Each mass's inertia (per kg) is the spread of its pieces about its centre plus 0.0005 m²
for the pieces' own size. `tools/check-parts.py` redoes these sums from `art/dims.json` and this table.

For the looks only, the catalogue gives each corner its tie rod's outer end on the upright, `tieOuter` (part frame, m, from
`art/dims.json`): `CornerL` (-0.1, 0.34, 0.14), `CornerXL` (-0.14, 0.52, 0.18). The arms are drawn turned about their hinge
until they point at the upright's ball joint (where the arm's line meets the steering pivot's height). The virtual arm
stands for the drawn pair, so its pivot lies on the same line, at the arms' hinge height: `CornerXL`'s was 0.77 m long from
below the arms, which let an arm stand 4.5 cm off its ball joint at full bump; on its own line at 0.55 m from the hub the
worst is under 3 cm (PoseTests), and every lab course of the Dune Runner passes as before.

| Name | Base | UpperArm | LowerArm | Upright | SpringUpper | SpringLower | Coil | TieRod | Moving |
|---|---|---|---|---|---|---|---|---|---|
| `CornerL` | 2.6 | 1.4 | 2.0 | 3.4 | 0.6 | 0.4 | 0.4 | 0.2 | 5.5 |
| `CornerXL` | 7.0 | 4.0 | 6.0 | 12.0 | 1.5 | 2.0 | 1.0 | 0.5 | 19 |
| `CornerEarthBaja` | 24 | 9 | 20 | 22 | 12 | 6 | 14 | 3 | 42.5 |
| `CornerMarsBaja` | 8 | 4.5 | 7.5 | 14 | 5 | 3 | 6 | 2 | 23 |

The spring is set to the load: rate and preload such that at the craft's weight where it stands the arm rests at the drawn
position, within the range. Ride height moves it by up to a third of the travel.

## Rocker-bogies (no springs; a left and a right one on the same craft share a differential)

Partners are the left and right one of the same size whose pivots mirror each other best across the core's middle plane (within
0.25 m along and up), on whatever parts they hang. Connectors `HubFront`, `HubMiddle`, `HubRear`. The front and rear wheels steer (up to 90 degrees in, for turning on the
spot), 45 degrees/s. Sub-parts in order: `Base` (pivot housing), `Rocker` (pivot at the origin's `PivotY`), `Bogie`, `SteerFront`,
`SteerRear` (forks, turn about X above their wheel). Wheel centres lie `Hub X` below the rocker pivot.

| Name | Shown as | Modelled on | Pivot Y | Front (X, Z) | Bogie pivot (X, Z) | Middle (X, Z) | Rear (X, Z) | Hub face Y | Limits rocker / bogie | Mass (rocker + bogie + base) |
|---|---|---|---|---|---|---|---|---|---|---|
| `RockerBogieSLeft`, `RockerBogieSRight` | Rocker-Bogie S | Spirit and Opportunity | 0.05 | -0.355, 0.486 | -0.133, -0.418 | -0.355, -0.169 | -0.355, -0.764 | 0.17, middle 0.21 | 25 / 40 degrees | 2.6 + 1.6 + 0.8 |
| `RockerBogieMLeft`, `RockerBogieMRight` | Rocker-Bogie M | Curiosity and Perseverance: titanium tubes | 0.10 | -0.642, 0.880 | -0.240, -0.754 | -0.642, -0.304 | -0.642, -1.380 | 0.40, middle 0.52 | 25 / 45 degrees | 21 + 13 + 6 |

Proportions are those measured on Curiosity and Perseverance (wheelbase 2.26 m; the small one is the same at Spirit's 1.25 m). The wheels share
the weight best with the craft's centre of mass 0.12 wheelbases behind the rocker pivot: 0.27 m for M, 0.15 m for S. The setup panel says how
far off it is.

Three masses, in this order in the XML: base (pivot housing, fixed), rocker, bogie. The rocker's sits at the middle of its pivot,
the front hub and the bogie pivot, the bogie's at the middle of its pivot and its two hubs, both at the beams' height
(`massCentreRocker`, `massCentreBogie`; mirrored on the left).

# Chassis

Optional bodies: structure only, no battery, no control. Origin at the middle of the body. One sub-part `Body`. Connectors `Top` (+X),
`Bottom` (-X), `Front` (+Z), `Rear` (-Z). Sides are flat for surface mounting: each chassis is a surface target
(`FaceSnapTarget` tag, `FaceSnapMode="PhysicsCollider"`, so parts sit on its hull's flat faces).

| Name | Shown as | Size X x Y x Z | Mass | Notes |
|---|---|---|---|---|
| `ChassisS` | Rover Body S | 0.20 x 0.46 x 0.70 | 18 | gold foil box under a composite deck with bolt grid |
| `ChassisM` | Rover Body M | 0.42 x 1.10 x 1.80 | 165 | white-painted electronics box, deck with harnesses, handles, vents; differential bar on the deck |
| `ChassisL` | Rover Frame L | 0.16 x 1.00 x 3.10 | 76 | aluminium tube frame, beaded floor panels, open bay for batteries in front, foot rests |
| `ChassisDune` | Dune Frame | 0.35 x 1.20 x 3.40, roll hoop to 1.35 | 135 | welded tube space frame, floor for two seats, skid plate, roll hoop, lamp bar |

# Truck frames

The frames of the two Baja trucks ([baja-trucks.md](baja-trucks.md)): a welded tube cage for two kittens, open decks and
nothing else. No battery, control or drive of their own, so a craft can start from one. Origin in the middle of the frame at the
height of the suspension pads. One sub-part `Body`. Surface targets like the chassis: stock and mod parts sit on any floor, deck,
plate or cage tube, which are its collision hulls. Every part of the ready-made truck sits on a named node, so one that was taken
off snaps back where it was:

* `Bottom` under the belly plate, facing down.
* Equipment nodes on top of the decks, facing up, for anything with a stack connector (tanks, science, struts, a stock panel's
  middle). `BodyEarthBaja`: `TrayFront`, `TrayRear`, `FloorLeft`, `FloorMiddle`, `FloorRight` (ahead of the seats), `DeckLeft`, `DeckRight`
  (behind them). `BodyMarsBaja`: `Tray1`, `Tray2`, `Tray3` between the front hood tubes and `Deck1`, `Deck2`, `Deck3` on the rear deck, both counted
  from the cab outwards.
* `Core`, and for the batteries `BatteryFront`, `BatteryRear` (Earth, in line behind the core, turned a quarter) or `BatteryLeft`,
  `BatteryRight` (Mars, either side of it).
* `SeatLeft`, `SeatRight` for two `SeatBucket`s 0.92 m apart, which clears two helmets.
* `CornerFrontLeft`, `CornerFrontRight`, `CornerRearLeft`, `CornerRearRight`: the suspension pads, facing outboard, for the `Node` of a corner.
* `Lamp1` to `Lamp6`: lamp tabs. Earth: `Lamp1`, `Lamp2`, `Lamp3`, `Lamp4` on the roof bar, `Lamp5`, `Lamp6` in the nose. Mars: `Lamp1`, `Lamp2` in the nose,
  `Lamp3`, `Lamp4`, `Lamp5`, `Lamp6` on the roof bar.
* A steel lip at each end takes the game's structural panels by their edges, as panels take each other: `FrontEdge` and `RearEdge` are
  1 m long, `FrontEdgeLeft`, `FrontEdgeRight`, `RearEdgeLeft` and `RearEdgeRight` are its two halves. The game joins only edges of equal length (`Flags`
  `Edge`, the connector's scale is the length) and offers only a held panel's outermost edges, so the 1 m edge takes a 1 x 1 m panel and
  the halves the 0.5 m ends of two 2 x 0.5 m panels side by side.
* Each side is one straight lip of 2 m, level with the deck: `LeftEdge` and `RightEdge` are the whole 2 m, `LeftEdgeFront`, `LeftEdgeRear`,
  `RightEdgeFront` and `RightEdgeRear` its 1 m halves, `LeftEdge1`, `LeftEdge2`, `LeftEdge3`, `LeftEdge4` and `RightEdge1`, `RightEdge2`,
  `RightEdge3`, `RightEdge4` its 0.5 m quarters, counted from the front. So a side takes a 2 x 2, 2 x 1 or 2 x 0.5 m panel along its whole length, or shorter ones in a row.
* An edge runs along its connector's Y, so Y has to lie along the lip: a side edge also turns 90 degrees about X (`Rotation` X 1.5708). Without that
  turn the edges stand upright, overlap wrongly, and the editor offers a panel's short end instead of its long side. `check-parts.py` checks it.

| Name | Shown as | Size X x Y x Z | Mass | Lip | Side lip | Notes |
|---|---|---|---|---|---|---|
| `BodyEarthBaja` | Baja Frame Earth | 1.5354 x 2.0342 x 5.6 | 800 | 1.0 | 2.0 | steel tube cage, folded aluminium trays front and rear, belly plate |
| `BodyMarsBaja` | Baja Frame Mars | 1.5455 x 2.1144 x 5.4 | 620 | 1.0 | 2.0 | titanium cage on aluminium longerons, long flat rear deck |

The masses are the frames' own: mesh area times the wall (steel 2.4 mm, titanium and aluminium 11 kg/m²), and the brackets, wiring
and welds the models leave out. The centre lies 0.15 m (Earth) and 0.17 m (Mars) below the pads.

# Lamps

Single rally driving lamps for any rover, alone, in pairs as headlights or in a row as a bar. Origin under the foot, connectors `Mount`
(facing -X, `ToSurface`) and `Node` (the same, for a frame's lamp tab), beam along +Z. Sub-parts `Bracket` and `Head`. **Light Switch** turns the
beam, the glow (`Emissive` map) and the power draw on together; **Actuate** tilts the head: level at 0, down to the lowest angle in
the first part of the slider, then up to the highest (`Animations/OutOfOptions_Rover_RallyLamp*.glb`, written by `art/export.py` from
`tiltDeg` in `art/dims.json`). Also listed in the editor's stock Lights category.

| Name | Shown as | Diameter | Mass | Power (W) | Beam (half angles, range) | Tilt |
|---|---|---|---|---|---|---|
| `RallyLampL` | Rally Lamp L | 0.246 | 2.7 | 60 | 4 / 10 degrees, 120 m: long and narrow | -16 to 40 degrees |
| `RallyLampS` | Rally Lamp S | 0.196 | 1.6 | 40 | 10 / 22 degrees, 60 m: the near ground and the sides | -9 to 28 degrees |

# Extras

| Name | Shown as | Size | Mass | Notes |
|---|---|---|---|---|
| `Mast` | Camera Mast | 1.05 high | 8 | sub-parts `Base` (the tube) and `Head` (stereo camera head, turns about X); connector `Bottom` (facing -X, `ToSurface`), surface mount, and `Node` as `Bottom` for nodes |

# Seats

Open seats for kittens, so crewed rovers need no other mod. Both are in **Wing Walker's External Seat axes** (`Unscience_WingWalker_Seated`:
+X forward, -Z up, the exception to the axes above) with its eye point (`IVASeat` `CrewSeat` at 0.01404, 0.00495, -0.44326), and they
stay inside its chair (0.66 m wide at most, X -0.30 to 0.33, nothing above Z -0.455). They have no legs: a kitten sits on the pan with
its short legs out in front, so the pan is on brackets 6 cm above the deck and the surface mount is 0.142 m below the origin, 0.24 m
higher than Wing Walker's. Sub-parts `Seat` (the model) and `Door` (no model: an `EVADoor` for `CrewSeat` at 0.40, 0, -0.49, where
kittens leave and board, 0.63 m above the deck as Wing Walker's). Connector `Mount` (facing
+Z, down, `ToSurface`) and `Node` as `Mount`. Each carries `<OutOfOptionsSeat Key="OpenSeat" />`, so its kittens sit in helmets on every
craft and in the editor ([making-parts.md](../../../ooo-rovers-core/docs/rovers/making-parts.md)), and, as Wing Walker's, `Control`, a `Habitat` of four meals and small
oxygen and water tanks. Colliders are three boxes (pan, back, brackets or rails), which are also the picking mesh. Mass from the model's
surface ([art.md](art.md)). Icon turn as Wing Walker's (-1.5708, -0.9599, 1.5708): upright, three-quarters on.

| Name | Shown as | Size | Mass | Notes |
|---|---|---|---|---|
| `Seat` | Rover Seat | 0.60 x 0.50, 0.47 high | 7 | after the Lunar Roving Vehicle's: folding frame of bare aluminium tube, crossed nylon webbing, four small bolted brackets, lap belt |
| `SeatBucket` | Rover Bucket Seat | 0.57 x 0.56, 0.59 high | 14 | after off-road suspension seats: dark tube hoop, black mesh cloth laced to it with bolsters, head pad, orange five-point harness, two flat rails bolted down |
# Launch complex carts

OutOfOptions owns the four reusable cart parts: `OutOfOptions_Rover_Cart_CornerFront`, `OutOfOptions_Rover_Cart_CornerRear`, `OutOfOptions_Rover_Cart_Motor` and `OutOfOptions_Rover_Cart_Wheel` in `assets/OutOfOptionsCartGear.xml`. Pre Game owns the three cart bodies and parked props. The shared atlas and six mechanical meshes are shipped only by OutOfOptions.
Both suspension corners have a `ChassisMount` stack plug at the existing mounting origin, in addition to the legacy surface `Mount`. The launch-complex chassis sockets accept either corner. A front corner can replace a fixed rear corner to provide steering while using the original motor and wheel connections.
The hub motor extends 70.8 mm from its inner connector to its outer connector, widening the cart's track by 50.8 mm per wheel relative to the earlier design.
See [cart parts](../../../ooo-launch-complex/art/complex/cart_parts.md) for their models and joint pivots.

# Ready-made rovers

Choose **File > Launch Existing Vehicle** to launch these examples or open them in the stock editor.
`MoonBuggy` and `DuneRunner` keep all four motors powered. Only the front wheels steer by default.
Each rear wheel has a saved `OutOfOptionsWheelSettings` with `Steering="false"`. Its actuator remains available.
The two buggies start with **TRAC 1** and **STEER 1** through `OutOfOptionsRoverDefaults` on the core.
The other seven designs use the core defaults of **TRAC 2** and **STEER 2**.

| Design | Build | Mass about |
|---|---|---|
| `Scout` (small, robotic) | `ChassisS`, `CoreS`, `BatteryS`, 2 rocker-bogies S, 6 `MotorS`, 6 `WheelScout`, 2 small solar panels, 4 small stock radial batteries | 90 kg |
| `Surveyor` (medium, robotic) | `ChassisM`, `CoreM`, `BatteryM`, 2 rocker-bogies M, 6 `MotorM`, 6 `WheelFineTread`, mast, 4 small solar panels, a medium stock radial battery | 430 kg |
| `Hauler` (large, robotic) | `ChassisL`, `CoreM`, `BatteryL`, 6 `CornerL`, 6 `MotorL`, 6 `WheelMesh` | 330 kg |
| `MoonBuggy` (large, two kittens) | `ChassisL`, `CoreM`, `BatteryL`, a stock 2 x 0.5 m plate, 2 `Seat`s on it, 4 `CornerL`, 4 `MotorL`, 4 `WheelMesh` | 250 kg and crew |
| `DuneRunner` (large, fast, two kittens) | `ChassisDune`, `CoreM`, 2 `BatteryL`, a stock 2 x 0.5 m plate across the upper side rails, 2 `SeatBucket`s on it, 4 `CornerXL`, 4 `MotorXL`, 4 `WheelSpring` | 570 kg and crew |
| `TankCrawler` (custom body) | a stock 1 m fuel tank lying down, a stock 1 m strut node cube stacked on each end, `CoreM`, `BatteryM`, 4 `CornerL` low on the cubes' sides, 4 `MotorL`, 4 `WheelMesh`; nothing else of ours (stock panels attach by their edges only, so none) | as built |
| `EarthBaja` (fast, two kittens) | `BodyEarthBaja`, `CoreM`, 2 `BatteryL`, 2 `SeatBucket`s, 4 `CornerEarthBaja`, 4 `MotorEarthBaja`, 4 `WheelEarthBaja`, 4 `RallyLampL` on the roof, 2 `RallyLampS` in the nose | 1 850 kg and crew |
| `MarsBaja` (fast, two kittens) | `BodyMarsBaja`, `CoreM`, 2 `BatteryL`, 2 `SeatBucket`s, 4 `CornerMarsBaja`, 4 `MotorMarsBaja`, 4 `WheelMarsBaja`, 2 `RallyLampL` in the nose, 4 `RallyLampS` on the roof | 1 240 kg and crew |
| `Plank` (custom body) | one stock panel, `CoreS`, `BatteryS`, 4 `MotorS` and 4 `WheelScout` straight on the panel | as built |

The crewed ones carry our own seats and need no other mod.

`tools/make-ready-made.py` writes them into `assets/Vehicles/`. The stock radial batteries and panels of the Scout and
Surveyor are the payload that brings them to the table's mass (the lab's payload box). The test craft `pg-on-tank`
drives three of its four wheels by design: its fourth is a bare `WheelScout` on the tank's skin with no motor, to test
an undriven wheel; the scan is right.

The lab builds each of them from these parts (`rovers/lab/ReadyMade.cs`, kittens 100 kg each, seats as their parts (7 and 14 kg); mass the
parts do not reach is one stock payload box) and drives them over every course in `rovers/lab/Courses`; each course file
holds the verdict each rover gets ([testing](../../../ooo-rovers-core/docs/rovers/testing.md)). All pass all courses except: the Scout and the Plank stop at
the boulders of `rocks-big` (their 0.13 m wheels cannot climb a 0.5 m boulder), the Plank stops on `slope25`, the Moon
Buggy and the Tank Crawler flip end over end flat out (12 m/s) over `ridge-sharp`, and nothing climbs `slope45`, which is past what any soil holds. Each course file says why
for every rover that does not pass.
