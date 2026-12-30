---
type: Design
title: Rover physics design
description: How the rover simulation works - soil, wheels, boulders, suspension, drivetrain, the implicit solver, its equations, numbers, limits, performance budget and the checks that prove it.
tags: [rovers, physics, terramechanics, suspension, solver]
generated: { by: codex, at: 2026-12-17T22:15:52Z }
status: stable
---

# Goals

* A wheel is a volume with a width, a tread and some give. It presses into soil, digs, slips and climbs. It is never a
  ray pointing down and never a line on a plane.
* Boulders are met where the wheel touches them, from any side, with the force and direction that follow from momentum,
  size, suspension and grip. A wheel rolls over what it physically can and stops at or bounces off what it cannot.
* A rover in the air behaves as its masses dictate: spinning wheels react on the body, suspension droops, it lands on
  whichever wheel comes first.
* No collision is missed. Steps are short enough for the speed and never grow under time compression; the clock slows
  instead, and only while a rover drives.
* Cost: at most **60 microseconds per 1/60 s step for a six-wheel rover** (4 substeps, level soil, 2 boulders near) on
  AlexPC in Release, no allocations. Hard ceiling 250 microseconds at 12 substeps.

# Why a solver of our own

KSA simulates a vehicle as one rigid body in a Bepu simulation, with contact steps of 1/60 s, 8 velocity iterations,
1 substep and one friction value. Extra Bepu bodies per wheel would get no gravity and no terrain contact from the
game's callbacks, only Coulomb friction, too few steps for stiff wheels, and would fight the game's pooling and origin
shifts. So the rover is solved just before each Bepu step, in short substeps, and its result is handed to the game as
the body's velocity. The game keeps gravity, thrust, drag, chassis collisions, structure limits and orbit.

# Frames and units

SI, radians, `float` with `System.Numerics`. The rover frame comes from the rover core, not from the body. The solver works in the game's physics frame (axes of the body-fixed frame
of the planet, origin shifted near the vehicle) with every position taken **relative to the chassis reference point**
(the game's centre of mass of the whole vehicle) at the start of the step, so numbers stay small.

Rover frame: +X up, +Y right, +Z forward (right-handed: forward x up = right), matching the part axes in
[parts.md](../../../ooo-rovers/docs/rovers/parts.md). `Up` is against gravity.

## Editor scale

For a uniform instance scale `s` (the native editor's 0.5–2 range), OutOfOptions treats each part as a geometrically similar
component of the same material. Physical dimensions, wheel hub offsets and suspension pivots, travel and wheel-rate
limits scale by `s`. Moving masses scale by `s³`, consistent with KSA inert mass, and wheel spin inertia by `s⁵`.
Tread radial and stop stiffness scale by `s`, so the deflection at equal strain follows the elastic geometry. Grouser
height, crown and stop travel scale by `s`; the grouser count, friction coefficients, steering angles and damping ratios
stay the same. The suspension solver recomputes preload and damping for the actual weight and geometry.

A motor retains its rated RPM and efficiency. Stall torque, brake torque and peak mechanical power scale by `s³`
(constant torque density), and its copper-loss coefficient scales by `1/s³` to preserve the relative loss at rated torque.
The driver's per-motor overdrive limits use those scaled ratings. A larger wheel at the same RPM has a larger unloaded
tread speed and less tractive force per unit of motor torque. The motor's separate driver speed-change setting is in m/s².
Each wheel, suspension and motor can be scaled independently.

# The vehicle as a small mechanism

The chassis has 6 unknowns: `v` (velocity of the reference point) and `w` (angular velocity). Suspension adds `n_q`
coordinates `q`, each wheel adds its spin `s`. All suspension types are the same thing: **a tree of hinges**.

* "Chassis" here means everything that does not move on a suspension, whatever parts it is made of.
* Joint `j`: parent joint or chassis, pivot and axis (rover frame, at rest), coordinate index and a factor, so
  `angle_j = factor_j * q[coord_j]`. Link mass and its centre.
* Wheel `i`: hangs on a joint or the chassis, hub position and axle (at rest), optional steering about the up axis through its kingpin, and
  `KeepsCamber` (double wishbone: the wheel stays upright while the arm swings).

| Suspension | Joints | Coordinates |
|---|---|---|
| Corner (double wishbone, as one long virtual swing arm about a fore-aft axis) | 1 per wheel | 1 per wheel, spring and damper |
| Rocker-bogie pair | rocker L, bogie L, rocker R, bogie R | `beta` (rocker L = +1, rocker R = -1: the differential), `gamma_L`, `gamma_R`; no springs, small friction, hard stops |
| One rocker-bogie side alone (no partner) | rocker, bogie | `beta` locked at 0, `gamma` |
| Wheel without suspension | none | none |

Velocity of a point `p` carried by joint `j`: `v + w x r_p + sum over ancestors k (factor_k * qd[coord_k]) * (a_k x (p - P_k))`.
That gives each wheel contact a Jacobian row block `Jc` over `[v, w, q, s]`; the spin part is `s * (a_axle x (p - hub))`.

## Mass matrix

`M(q) = sum_bodies Jb^T m_b Jb + rotary terms`, bodies being the sprung chassis (total mass and inertia from the game
minus the wheels, motors and links at their rest place), each link and each wheel with its motor. Wheel spin inertia is
on the diagonal of its own unknown and coupled to `w` along the axle (the spin unknown is relative to the hub), so
angular momentum is right. If subtraction leaves the sprung part below 15 % of the total mass or a non-positive inertia,
clamp to 15 % and scale the rest, and flag it in the report.

Bias terms: gyroscopic torque of the chassis and of the spinning wheels, and the centripetal and Coriolis acceleration of
links and wheels.

As built (`Rig/Kinematics.cs`): a coordinate grows in bump (the wheel moves up). Links get a small inertia of their own
(`0.0005 m` about every axis), wheels their polar spin inertia and half of it across; every coordinate row gets an
armature of `1e-4` so a massless joint still has a positive pivot. A double wishbone wheel moves without turning with its
arm: its mount joint gives it only the translation `a x (S - P)` of its kingpin. Up to 16 joints, 12 coordinates,
12 wheels, chains 4 deep; anything the rig cannot use is dropped or held with a warning, never thrown.

# Soil

## Pressure against depth

Bekker-Wong: `p(z) = (k_c / b + k_phi) * z^n`, `b` the smaller side of the contact patch (wheel width or chord length;
use the width). Wheels also give: the carcass is a spring in series. For a tread element with total overlap `d` (how far
the undeformed wheel lies inside the undisturbed ground), split `d = z + t`, `p_soil(z) = p_carcass(t)`, with
`p_carcass(t) = k_t * t`, `k_t = RadialStiffness / (b * L_ref)`, `L_ref = 0.5 * R`. Solved once per wheel and soil into a
**64-entry table** over `d` in `[0, 0.6 R]`, squared spacing, returning `p` and `dp/dd`, plus the soil share `z(d)`; past
it a tail of even spacing (the head's last) reaches to `3 D_dense`, and past that the pressure goes on straight.

Dense layer: real regolith packs dense within 10 to 30 cm, so below the soil's dense depth `D_dense` (`DenseDepth`, one
soil constant, 0.12 m on every soil) Bekker's pressure is multiplied by `exp(((z - D_dense) / (D_dense / 2))^2)`: equal
value and slope at `D_dense`, 55 times at `2 D_dense`, thousands at `2.5 D_dense`. Down to 0.9 `D_dense` the table is the
one it was without it, to the bit (the last cubic below `D_dense` reaches a point past it). Plain Bekker let a hard landing sink the hubs up to 1.4 m into `luna`; with the layer the
soil takes a 30 m/s landing within 25 cm on every soil (Checks). What is left of a hard landing's depth is the tread's
own give: the carcass and its inner stop are springs without end, so on rigid ground a quarter of a rover at 30 m/s
drove the hub 0.8 to 1.5 radii down (0.4 to 0.6 at 10 m/s) until the rim below.

Tread give (`WheelGive`, shared with the solver's rock contacts through `WheelGive.Force` and `WheelGive.Energy`): the
radial spring, past `StopTravel` the stop's (at least the radial one), then a rim derived from the wheel, not a part value:
`StopTravel + 0.3 R` with a stop (`RimPastStop`), `0.2 R` without (`RimSolid`; 0.12 R touched the Scout's give on firm
earth, where its element pressure reaches 0.1 R). From 0.6 of the way from the stop (or nothing) to the rim the
stiffness rises as `exp(u^2)` to 30 times the last spring at the rim (`RimStiffening`) and stays there; the force is its
integral. Before that the plain springs bit for bit; unloading runs along the same curve. 100 times cost failed steps
and a 50 t craft blew up at 1/60 s; 30 is the stiffest that stayed sane in all but one check (below). On rigid ground
the lab wheels' landings at 30 m/s now stop 0.3 to 0.6 R down. Rovers landing at 30 m/s still put a hub below the
surface by up to 0.23 m (Dune Runner on `luna`): the soil under it, 25 cm sunk into the dense layer, is that depth.
The long-step overload check uses a finer minimum resolution for contact, as described under Substeps below.

Unloading: after the largest overlap `D` an element on the trailing side falls to zero over `e = t(D) + Rebound * z(D)`.
Soil does not spring back, the wheel does: the tread gives back its deflection `t(D) * share`, `share = 1 - (D - d) / e`,
along its own spring, `p = p_carcass(t(D) * share)`. Below the inner stop that is the straight line
`p = p(D) * max(0, 1 - (D - d) / e)`; above it the stop's stiff part unloads first. (A straight line from above the stop
lies over the loading curve, and a towed wheel then gained energy.) This difference between the leading and trailing
half is what makes driving in soft ground cost energy.

## Tread elements

For each wheel: 3 slices across the width (at -0.36, 0, +0.36 of it, weights 0.3, 0.4, 0.3, side slices on radius
`R - CrownDrop`) and 13 fixed nodes, 13 degrees apart from -78 to +78 degrees around the direction from the hub to the
ground (minus the local ground normal with its axle part removed). Between two nodes the ground is a straight line and
the tread an arc, so the overlap is a concave parabola (the chord's line plus the arc's bulge `r (1 - cos 6.5 deg)`):
its wet part has exact ends, which gives the contact edges and the deepest point. Pressure and shear are integrated with
two Gauss points on each piece of each wet run, the run cut where the pressure law has a kink: at the deepest point,
where the trailing tread leaves the soil, where the tread meets or leaves its inner stop (loading and unloading), and at
a rut's depth and the start of its reloading line. Unloading cuts remain at zero unloading share so a small change in the
share cannot move the quadrature points or jump the load at a fixed pose. A short contact on firm ground is resolved as finely as a deep
one, a contact anywhere in the fan (a ramp ahead) is found, force is continuous in the hub's position, and `Kn` is its
true derivative. (A span fitted to the deepest overlap with 13 equal steps, as first planned, moved its points with
depth: the force had small steps and the stiffness did not match the force.) Two points rather than three are for speed
(a third fewer points per call); between kinks the integrand is smooth, two points are exact up to cubics, and every
check value stays within 1 % of the three-point result (pull, sinkage, stiffness past the stop, VIPER's slips).
Nodes certainly clear of the highest ground within `R + 0.36 b` of the hub (so the side slices of a steered wheel see a
step beside it), with neighbours that are too, are not looked up; the arc next to such a node counts as dry, because
the value kept there is a vertical bound, not a depth along the normal, and must not be mixed with one. For each
integration point:

1. Point `p = hub + r_s * dir + y_s * axle`; ground height `h` and normal `g` at that place (see Ground).
2. Overlap along the normal `d = (h - height(p)) * dot(g, Up)`; skip if `d <= 0`.
3. Leading or trailing: the tread behind the deepest point and the tread ahead of it each have a share on the unloading
   line (`UnloadBehind`, `UnloadAhead`, 0 to 1), and the pressure is blended from loading to unloading by it. They follow
   the hub's travel along the tread, not the wheel's spin, so a wheel spinning on the spot keeps them, and they keep
   their value at rest. The side the hub moves away from rises to 1 within `0.1` contact lengths of travel; the side it
   moves onto falls to 0 over a whole contact length (soil the tread pressed before). Signed hub travel behind and ahead
   is accumulated in local contact lengths and clamped to 0–1.5. Each side's travel caps the rise of its unloading share at
   ten times that travel. A reversal subtracts from the previously trailing side's travel, so rocking at rest cannot
   drive both shares to 1. The travel and shares survive brief loss of contact. Rolling forward gives behind 1, ahead 0.
   Only unloading is quick, so turning back never presses soil harder than it was: with one value from -1 to 1
   moved over a quarter contact, the side turning back to loading pushed a wheel at rest back the way it came, and a
   wheel rocking in its pit took up to 2.7 J from the turns.
4. Memory: the soil under this slice may already be pressed (own earlier pass, a wheel in front). With remembered
   overlap `D_mem` from the rut field and `d < D_mem`, use the unloading curve from `D_mem`; beyond it, the loading curve.
   The trailing side unloads from the larger of `D_mem` and the slice's own deepest overlap, rounded over 2 mm where
   they cross so that `Kn` does not jump.
5. Normal stress acts along `-dir` (toward the hub) in the wheel's plane. Along the axle the rim has no face, so there the
   soil pushes as its own surface does: each element adds `p * dot(g, axle)` along the axle. (Without it a wheel sliding
   sideways onto rising ground was lifted by a force that took no work from its motion.) Shear strength of the element
   `s = (c * min(1, p / 100 Pa) + p * tan(phi)) * dA`; it carries the wheel's share of its strength (Shear state,
   below) along its own tangent and along the axle. Cohesion acts only where the soil still presses on the tread, so a
   lifting edge does not hold the wheel down.
6. Add force, torque about the hub, and the stiffness `dp/dd * area`.

Elements give one resultant per wheel: force, centre of pressure, torque about the hub, normal stiffness `Kn`, the
shear's tangent stiffness `G` and damping `D` (along, across: a step of `h` sees `d F_shear / d u = -(G h + D)`),
contact length, mean pressure, deepest overlap, sinkage (`z` of the deepest element plus the pit's depth under the
hub). With `dt = 0` the call
evaluates without moving any state, for the solver's trial evaluations. A non-finite velocity or spin gives a bad answer
for that call only: the state is reset rather than keeping NaN.

## Shear state (works at rest and at speed)

Soil holds shear as hardening plasticity on Janosi's curve. Per wheel: the held shear force `T` (along, across, N), the
yield share `Y` (0 to 1) and the elastic stiffness `k` (along, across, N/m). Per call:

* Strength now `S`: along, the sum of the elements' `s` plus the grousers; across, the same without grousers plus the
  bulldozing limit.
* Slip `u` (along, across): the elements' slip velocities weighted as their force is, so that `-T . u` is exactly the
  power the wheel and hub lose to shear.
* `k` follows `2 S / K` at the rate `1 / 0.5 s + 2 vr / L` (`vr = |s| R`, `L` the contact length, at least `0.05 R`),
  implicitly. When `k` rises `T` stays (new soil is unstressed); when it falls `T` falls with it, so the stored `T^2 / 2k`
  only falls. On fresh contact nothing is held and `k` starts at its target.
* Elastic trial `T' = T + k u dt`, share `m = |(T'_along / S_along, T'_across / S_across)|`. Within `Y` it is held.
  Beyond, `m_new = 1 - (1 - Y) exp(-(m - Y) / 2)`, `T'` is scaled to it and `Y = m_new`. The 2 undoes the doubled
  stiffness, so fresh soil loads along Janosi's curve with `K`; unloading and small swings are twice as stiff. (With
  `k = S / K` a wheel knocked sideways on `earth` still swung at 0.2 m/s after 2 s.) A load that shakes hardens `Y` until
  its largest moment is held, so it does not walk. A share within `1e-6` of `Y` counts as held: a force resting on the
  yield surface comes back that close every step from float rounding alone, and treating that as yield made a braked
  wheel across a slope on `earth` or `mars` creep about half a nanometre a step.
* Rolling renews the soil: `T` and `Y` are divided by `1 + 2 vr dt / L`. Steady rolling gives Janosi's mean over the
  patch.
* Damping `D = k * 0.1 s * exp(-(|u|^2 + vr^2) / (0.05 m/s)^2)` adds `D u`, limited so the total stays within `S`; not
  stored. It acts only at rest: rolling or slipping fades it, so it never shows in pull against slip.
* The force is `-share * strength`, `share = (T + D u) / S` per axis: each element carries `share * s` along its tangent
  and along the axle, grousers and bulldozing their own part.
* Off the ground, or after bad input, `T`, `Y` and `k` are forgotten.

The slip `T` does not take (`|T' - T| / k` per axis, metres) digs (below). Nothing divides by speed. (Before: a shear
displacement `B` with Dahl unloading, Masing reloading and a remembered strength; it ratcheted under a steady load or
pumped a swing, and cost an `exp` per integration point.)

## Grousers, sides, digging

* Grousers: with height `h_g` and `n_g` of them in contact, add to the tread's shear limit
  `n_g * b * (0.5 * rho * g * h_g^2 * N_phi + 2 * c * h_g * sqrt(N_phi)) `, `N_phi = tan^2(45deg + phi/2)`, with
  `n_g = contact length / grouser spacing`, times 0.6 when spacing is below `2 h_g` (they share soil); shear radius is
  `R + 0.5 h_g`.
* Sideways bulldozing: the sunk side of the wheel adds to the strength across
  `L * (0.5 * rho * g * z^2 * N_phi + 2 * c * z * sqrt(N_phi))`, carried at the shear's share across.
* Digging: a pit in the ground, deepest (`Dig`, metres) at `PitCentre` on the rut map and `Dig * (1 - q)^2` around it,
  `q` the squared distance over `R^2`, so it has a smooth wall and no rim. `Dig` grows by `DigRate` times the slip the
  soil did not hold (metres, from the shear step), scaled by `p / (p + 20 kPa)`, up to `0.3 R`; held slip digs nothing,
  so there is no dead band. Pressure does not depend on slip: soil thrown out lowers the ground instead. A new pit
  starts under the hub; digging deepens it where it
  is. The pit stays put, its walls slope the ground normal, so leaving it means climbing out like out of any hollow, in
  every direction, and it is forgotten only once no element can reach it (hub farther than `2 R + 0.36 b` from its
  centre), which costs and gains nothing. Deepening only lowers the ground. (A pit that moved with the wheel and faded
  with the distance travelled lifted the wheel for free.) A wheel can bog down; backing out or easing off frees it on
  level ground.

## Rut field

A fixed hash of 8192 cells of 0.12 m per rover, keyed by ground cell, holding the largest overlap; when full, the
new cell takes its home slot. Cells are on a map that stays put from step to step: `GroundPatch.MapOrigin` says where
the patch's origin lies on it. Each slice reads the cell where its tread enters new soil and, while rolling with
`dt > 0`, presses its deepest overlap into the cell where its tread leaves when the two are different cells and the unload
shares select a single direction (`abs(behind - ahead) >= 0.5`). A wheel rocking between directions cannot stamp both edges. The
read is blended over a quarter of a cell across each border (half and half on the border), so force and `Kn` have no
step where cells meet; the cell the slice leaves counts as unpressed, so a wheel never reads soil it pressed itself.
Which edge enters follows the unload shares smoothly: `behind - ahead` of 0.5 or more reads the front edge only, -0.5 or
less the back edge only, and between them both edges are mixed (at rest after rolling the shares are near even). The
rut also fades in with `behind + ahead` up to 0.1, from nothing on fresh soil. Reading whichever edge the sign of
`behind - ahead` chose let a parked wheel that rocked by a hair read its front and back cells in turn: its load jumped
by a third every few steps, and a braked Scout or Surveyor on a slope bounced at 5 Hz and crept up to 124 mm a minute.
`Mark()` and `Undo()` journal the presses of one step (in fixed buffers) so that a failed solver step is undone whole.
Known simplification: cells are wider than a narrow wheel's slices, so a side slice can read the deeper overlap its
centre slice pressed; the rut is then a little softer at the wheel's edges than it should be. It also feeds the visible
tracks.

## Known simplifications

* The unloading line of each side starts at the slice's present deepest overlap, not at how deep each bit of soil was
  pressed (only the rut field remembers that). On level ground that is exact. In a pit the deepest point moves across
  the tread as the wheel rocks, so the pressure is not quite the slope of one stored energy: a wheel rocking in its
  pit shows a bump in energy in the middle of a swing that the next half swing takes back: at most 2.4 J where the swing
  exchanges over 100 J (a 0.1 m drop into the pit on `mars`), 0.73 J while the kinetic energy swings by only 6.5 J
  when it rocks slowly on `luna` (0.54 J on `mars`). The energy check's limit on that bump (the larger of 1 J and 3 % of
  the energy the swing exchanges, never above 3 J) is only a guard against it growing. The physical check is that the
  lowest energy of each swing never rises from one swing to the next (worst +4 mJ), so it gains nothing over time.
  Two pit motions bump by more than that guard and are left out of the check: sliding locked through the 80 mm pit,
  worst 3.1 J on `earth`; their lowest energy still never rises from swing to swing. Per-point memory would remove the
  bump and is not built.

## Soils

Constants, one per body, invented where no measurement fits; measured sets and targets are in the
[research page](../research/real-world-rovers.md), sections 5 and 6. Tune to the measured pull curves, not to a table. Angles in degrees here.
`luna` stands for the lunar soil simulant the LRV wheel and VIPER's wheel were measured in, not for undisturbed lunar
regolith (whose `phi` is 35 to 50 degrees): the pull curves are what a rover feels, so tune `phi` and `K` together to
measured pull. It is tuned to the LRV wheel's measured pull against slip and VIPER's slip on slopes (Checks). First
`phi` 35 to 29, `K` 0.018 to 0.035 m and `k_phi` 820 000 to 250 000 brought pull at 10 % slip from 0.48 to 0.23. With
the plastic shear state, `phi` 29 left VIPER sliding down 20 degrees; `phi` back to 35 with `K` 0.035 to 0.050 m gives
LRV pull 0.21, 0.32, 0.39, 0.48 at 10, 20, 30, 50 % slip and VIPER 20 %, 37 %, 66 % slip on 10, 15, 20 degrees, with
LRV sinkage 20 mm and rolling resistance 3.8 %. `earth`'s `K` went from 0.022 to 0.010 m,
the top of the firm soils' range, so a short contact on firm ground grips (Scout 0.33 to 0.56 at 20 % slip).

| Id | Bodies | n | k_c (N/m^(n+1)) | k_phi (N/m^(n+2)) | c (Pa) | phi | K (m) | rho (kg/m3) | Rebound | DigRate | DenseDepth (m) | Source |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `luna` | Luna and every unlisted airless body | 1.0 | 1 400 | 250 000 | 170 | 35 | 0.050 | 1 600 | 0.05 | 0.01 | 0.12 | LRV soil model, tuned to measured pull |
| `mars` | Mars | 1.1 | 6 000 | 1 500 000 | 600 | 33 | 0.016 | 1 500 | 0.06 | 0.01 | 0.12 | between simulant and lander estimates |
| `earth` | Earth and every unlisted body with air | 0.75 | 12 000 | 2 600 000 | 4 000 | 31 | 0.010 | 1 750 | 0.12 | 0.01 | 0.12 | firm dirt |
| `hard` | launch pads, buildings | rigid contact, see Obstacles | | | | | | | | | | concrete, steel |

## Cornering on soil

Lateral grip multiplies the strength across the tread, including the resistance of soil pushed aside. Response
multiplies the lateral stiffness target in `ShearStep`. The long shear length on Luna needs the largest correction
to develop useful side force before rolling replaces the soil in the contact patch. On Luna the multiplier ramps
linearly from 1 on a locked wheel to its full value at 0.5 m/s of tread travel in either direction. Earth and Mars
use a constant response. Both factors act through the existing shear state and combined force limit. The pull and
slope calibrations above use the original longitudinal strength and shear length.

| Preset | Lateral grip | Response | Assisted cornering budget in local gravity |
|---|---:|---:|---:|
| `earth` | 1.20 | 1.40 | 0.75 |
| `mars` | 1.25 | 1.50 | 0.60 |
| `luna` | 1.40 | 3.00 | 0.50 |

These are driving adjustments chosen from full turns and steering release on level ground. The budget sets a
steering demand. Actual lateral acceleration depends on the wheels, load and drive or brake force. The body preset
also limits assisted steering across patches of hard ground, avoiding a jump in commanded steer at an edge. On a
rigid contact the solver still uses the wheel's `RockGrip` and the collider's grip for available friction.

## Live terrain tuning

**Grip at speed** is shared by all terrain profiles. Once per solver step, take the magnitude of the chassis
forward and sideways velocity in m/s. Wheel spin, suspension travel and vertical velocity do not enter this speed.
Divide that speed by `sqrt(max(1, gravity / 1.62))` to compare turns at equal speed squared over gravity.
For this scaled speed `v`, set `t = clamp((v - 1) / 5, 0, 1)` and `boost = 1 + (setting - 1) × t² × (3 - 2t)`.
The player sets 50% to 200% of a 5× full-speed multiplier, so `setting = 5 × percentage / 100`.
At 100%, lunar handling stays unchanged through 1 m/s, reaches three times the lateral stiffness target
at 3.5 m/s and five times at 6 m/s. Full boost arrives around 9 m/s on Mars and 15 m/s on Earth.
The lab retains a 1× reference for comparisons.

The strength multiplier is `min(1.5, 1 + (boost - 1) / 4)`. Multiply the response by `boost / strength multiplier`
so the combined stiffness target scales by exactly `boost`. This makes grip build early in a slide. Scaling
peak force by the full boost tipped the Moon Buggy over in the unassisted 12 m/s turn. The cap applies only
to the speed contribution. Terrain settings still multiply it. Motor torque and braking are unchanged.

The steering aid uses this extra grip for tighter turns at medium speeds. Its base cornering budget is the
soil preset times local gravity in m/s². For budgets below 3 m/s², `DriverAids.CorneringBudget` adds up to
the same amount again, stopping at 3 m/s². Higher base budgets (including Earth) keep their existing value.
The fractional increase is `min((boost - 1) / 2, 1) / (max(1, speed / 6)² + (sideSpeed / 0.35)²)` using
actual planar and lateral speeds in m/s. This lets the rover initiate a turn, then eases off as it starts
sliding. A fixed doubling cost the Dune Runner too much speed on Luna. At 1x the original steering cap applies.

The **Physics Tuning** tab in the OutOfOptions window edits the Earth, Moon or Mars terrain preset while the game runs.
**Lateral grip** scales the strength across the tread from 0.50 to 1.50 times the shipped value. Lateral and longitudinal shear
still share the same elliptical limit. **Grip response** scales the stiffness target across the tread from 0.50 to 2.00.
The solver follows that target through the existing shear state. Straight-line tread strength, vertical pressure,
and the friction of solid colliders keep their shipped values.

**Steering at speed** scales the curvature cap from 25% to 150% when the steering aid is enabled. The
full-assist target respects the rollover cap even above 100%. At low speed
the aid continues to leave the wheel alone. The defaults are 1.00 times grip, 1.00 times response and 100% steering.
The headless tuning checks measure the lateral force and curvature with the settings changed and restored.

# Ground

The adapter fills one `GroundPatch` per rover and step: a square grid of heights (spacing 0.5 m, up to 24 x 24) over the
rover's footprint plus the distance it can move, on a local plane with `Up`. Heights are interpolated bilinearly, normals
come from the same cell. The solver never asks the game for anything.

# Obstacles

Everything solid near a wheel that is not terrain: boulders lying still or pushed loose, pads, other vehicles. The adapter
passes convex shapes: sphere, capsule, box, cylinder, convex hull (vertices), triangle, with pose, velocity and a mass
(infinite for fixed ones).

* Wheel shape: a cylinder of radius `R - m` and half width `b/2 - m` grown by a ball of radius `m = min(0.25 R, 0.45 b)`:
  a rounded tread.
* Broad phase once per step over the volume swept in the step, per wheel, at most 24 obstacles per rover and 8 contacts per
  wheel (see below for which are kept).
* Narrow phase every substep (`Obstacles/WheelContact.Find`): GJK distance between the inner cylinder and the shape's
  core. Closer than `m`: contact, depth `m - distance`, normal along the closest points, pointing toward the wheel.
  * Everything is measured in the shape's axes with the hub at the origin. Spheres and capsules are a point and a segment
    grown by their radius. A box is first cut down to a cube of a few wheel sizes around the hub, so a floor of 400 m
    is as exact in float as a pebble. Shape conventions follow Bepu: box `HalfSize` = half extents, capsule and cylinder
    `X` = radius and `Y` = half length along local Y; hull and triangle vertices are in local axes.
  * GJK stops on a relative gap of 1e-5 or no progress, at most 32 iterations. Its direction is only as good as the
    square root of that gap, so the closest points are then found exactly on the feature the shape point lies on: a
    point's nearest cylinder point; along a straight edge (a capsule's core, a box, hull or triangle edge, a cylinder's
    side), the bisected slope of the distance; on a flat face, the cylinder's farthest point toward it (under the tread
    the tread's line, bisected over where the shape is; facing a side, the cap's disc); on a cylinder's rim, the slope
    around the circle. A hull's feature is found from its vertices, not from where the search ended: those standing
    highest toward the wheel whose line to the top one is level within 1 % (the search's direction error is far
    smaller), and the nearest of every point, segment and triangle among them (at most 4). That pair is the hull's
    nearest only if no vertex stands above the plane through it; near the cores' touch the search's direction can be
    too rough for the start to hold the feature, so a vertex standing above is swapped in for one the pair does not use
    and the pair found again (at most 4 times). The edge search falls back to halving where a secant step rounds onto
    an end of its bracket, and the gap is taken as the point's distance outside the cylinder rather than the difference
    of two points a hair apart. (Before, the start set or a stalled edge search could miss the feature and the normal
    turned by up to 3 degrees for one 10 um step.) On a large face points are dropped straight onto its plane, because
    barycentric weights lose digits there.
  * Each wheel keeps a `WheelContactMemory` with eight slots, one per obstacle id. The remembered direction can
    prove a shape is out of reach with one support test. Pairs that might touch start from the centre line, so the
    same pose gives the same normal and contact point with or without memory. The thin-plate rule below can keep
    the entry side during a continuous crossing.
  * Overlapping cores and cores possibly closer than 20 um use one rule on both sides of touching. The search's lower
    bound selects that band. For cores within 5 mm, the same rule also applies if the gap along the polished normal
    differs from the measured core distance by more than 0.1 mm. This catches errors in the direction obtained by
    subtracting nearly coincident points. Farther apart, the polished closest points give the normal. The
    clearance along a direction `n` is `n . (S_shape(n) + r n - S_wheel(-n))`; least over all directions it is minus the
    distance when apart and the depth of overlap when not. The inner cylinder is grown by a 5 mm ball, which lowers every
    clearance alike, so the least is in the same direction and the cores overlap. EPA, seeded from the current
    pose's distance search, expands the cores' difference until its nearest face is within 1 um of the true clearance (a
    point the polytope cannot take marks that face with its exact clearance instead of ending the search; at most 128
    points). Its clearance is then within 1 um of the least, but on a flat least its direction can be off by degrees,
    so it is sharpened: the least clearance lies along a direction a pair of features makes, and those are measured
    exactly (in double) and the least taken: a face's normal, an edge across the axle, a vertex straight away from the
    axle, the axle itself, and the closest points with the wheel lifted clear to a 20 um gap along the way out (for
    curved shapes). Every direction's clearance is at least the least, so the pick is never deeper than the polytope's;
    a feature's direction as good to 10 nm replaces the polytope's rough one. (Taking the lifted closest points alone,
    as before, read the direction of the wrong feature near an edge: up to 2.5 mm too deep on rocks and 26 mm in the
    warm start check, and a warm and a cold search, with different polytopes, disagreed.) Depth is the clearance
    measured exactly along it (on a box cut
    down to the cube, checked against the whole box so the wheel never leaves through a cut face). Deeper than 5 mm the
    direction is settled on the sphere (a pattern search, then along the ridges square to the axle, a round shape's
    axis and the edge between a polytope's two highest corners), since there the force's place hangs from it by the
    wheel's whole reach. The least way out wins whatever the memory says: the former rule that kept a remembered way
    out in a hull or box up to 5 % and 2 mm deeper made warm searches up to 34 mm deeper than the least. The force acts at the shape's point
    nearest the wheel's lowest one. Depth there is how far the wheel must move to be clear. Limit the push-out speed to
    2 m/s.
  * A plate thinner than the wheel (a triangle, or a box whose least half extent is below the inner radius) can be
    pressed past its middle; there the remembered direction says which side the wheel came from, and the push-out only
    looks that way. The memory decides only when all three hold: the hub is past the plate's middle plane from the
    remembered side, the least way out goes through the plate (within 45 degrees of its far face's normal, not over an
    edge), and the last sample for that shape was consecutive. The solver knows whether it advanced the pose itself
    between pieces of the same host step. At a host-step boundary, it instead checks whether the hub is within 1 cm
    (`WheelContactMemory.Step`) of its previous position or the end of its predicted sweep, in the moving plate's frame.
    A skipped sample or a host pose jump outside those bounds leaves the decision to the least clearance.
  * A sphere's core is its centre, a point: it is measured against the inner cylinder in closed form (nearest of side,
    caps and rim; inside, the nearer way out through side or caps), with no search and no memory.
  * `Triangle` is the game's terrain mesh: thin and two-sided.
* First touch (`WheelContact.FirstTouch`): conservative advancement with the GJK lower bound along the motion, to 0.1 mm.
  A shape the tread already touches at the start counts only when the inner cylinder would reach it, one the inner
  cylinder already overlaps not at all: contact forces push those apart.
* Normal force: the tread's give (`WheelGive.Force`, shared with the soil: radial spring, inner stop, rim), damping
  ratio 0.25 against the wheel's mass, never pulling. Against a loose rock the rock's mass along the normal at the
  point (`1/m = 1/M + (r x n) . I^-1 (r x n)`) is solved with the wheel's: the row's force and slopes are scaled by
  `1 / (1 + h B / m)`, `B` the row's damping plus `h k`, and the grip rows the same, so light rocks never ring.
* Grip: the same kind of shear state as soil, one per contact, stiffness `N * mu / 0.004 m`, limit `mu * N`,
  `mu = WheelDef.RockGrip` (0.55 to 0.8, grousers catching edges included). Each contact takes on the held force of the
  nearest contact on the same shape in the last substep, measured in the shape's own axes, so the order of hits does not
  matter. A contact that becomes two shares it by depth; one that no new contact chose goes whole to its nearest. The
  sum is scaled by `min(1, k_new / k_from)`, which never stores more energy than came in (split, merge or weaker grip).
* **Floors, roads, ramps and pads are driving ground like any other**, with or without terrain somewhere below. A wheel standing flat on a
  face touches along a line, so one closest point is not enough: it would jump from one end of the tread to the other. When the axle lies
  within 10 degrees of the face, the contact is split into two, near both ends of the width and only where the shape really is, and they share
  the load by depth. The scheme, chosen so every step is continuous in the pose:
  * The line of the inner cylinder nearest the shape is probed at both ends. Each probe's nearest shape point marks where
    the part of the width over the shape ends (`s0`, `s1` along the axle); a wheel half over an edge gets its marks on the
    shape only. On a hull a probe over a face of its top vertices (one nothing stands above) drops straight onto it;
    elsewhere a search finds the point.
  * The depths at the marks, linear in between, give a centre of pressure (the centroid of that trapezoid).
  * From 5 to 10 degrees of tilt the centre slides (smoothstep) to the single closest point, which lies at one mark there,
    so at 10 degrees one contact carries everything and nothing jumps when the split ends.
  * The whole depth `D` is split between the two marks in proportion, `D (1 - t)` and `D t`, so the two act at the centre
    of pressure and `k` times their sum is the force of one contact. A force law that is not linear in depth must use the
    whole `D` and the share, not each part's depth. Hits come ordered along the axle, the end toward `-axle` first;
    shear states can be matched by obstacle id and that order.
  * Pieces of one floor weigh like one floor. Shape j lies in the plane of shape k's contact when j's contact point is
    in that plane and nothing of j rises above it (within 2 mm, fading out by 5 mm): true for a tile's face and for its
    edge buried against the next tile, false for a kerb or a boulder's side. Shapes joined that way (and through each
    other) share the largest one's total depth, each in proportion to its depth over the part of the width it carries
    (plus 2 % so the share never divides by nothing), so a piece being left fades out with its depth and width. An edge
    buried beside a face (k does not lie flush in j's plane, to 50 um over the reach, because j's rounding tilts it)
    takes the face's normal, so seams push nothing sideways; the faces lend the normals they end with, so a buried edge
    never tilts a third piece. A piece touched only at a buried edge or corner whose normal leans away from that floor
    normal carries the floor beside the tread's line, which one floor does not count: its part of the width fades out
    as it leans to 5 degrees, so a tile corner under the tread's shoulder does not take over the load as its own normal
    swings. Every weight fades over millimetres, so forces are continuous across seams
    lengthways, sideways and at corners where four tiles meet. This happens in `Find` over all candidates, before the
    contacts are kept; a corner of four tiles can give 8 contacts, so pass room for 8.
* When there are more contacts than places, shapes are kept by their summed depth, deepest first, each as a unit: a
  wheel standing on a face keeps both its contacts, and where only one place is left the two become one at their centre
  of pressure, so the force and its moment stay the same.
* When there are more shapes than places, the nearest to the wheels are kept.
* Soil and rocks add up: a wheel can press into dirt and against a boulder at once. Elements of the soil contact that lie
  inside an obstacle are not skipped; they carry what they carry.
* The adapter reports hits on fixed boulders so the game can knock them loose by its own rule. For a loose body,
  each convex child keeps its own contact id. The children share a `BodyId`, linear velocity at the centre of mass,
  spin and inverse inertia in world axes. `BodyOffset` runs from the centre of mass to the child's origin.
  At contact point `p`, the arm `r = p - (Position - BodyOffset)` gives point velocity `v + w × r` and inverse mass
  along a direction `n` of `1/m + (r × n) · I^-1 (r × n)`. Every substep sums impulses and moments about the
  centre of mass on the first child, updates the whole body's motion, then turns each child around that centre.
  The solver restores the input poses and velocities before returning one linear and angular impulse per body.
  The adapter applies each pair once. The incoming energy allowance also counts each moving body once.

# Suspension forces

Per coordinate: spring `-k (q - q_free)` (preload by `q_free`), separate bump and rebound damping, progressive end stops
over the last 15 % of travel (`k_stop`, damping ratio 0.6), dry friction `F_f * tanh(qd / 0.05)`. Rocker-bogie: friction
and stops only.

As built: the stop's force grows as `k_stop p^2 / (2 zone)` over the penetration `p` into the last 15 %, so force and
stiffness are continuous; `k_stop` puts the stop at 6 Hz against what the coordinate carries, plus the spring, and its
damper only resists going further in. After a substep `q` is clamped to its limits and the speed outward is dropped. No
anti-roll spring: on soil every ready-made rover slides or spins out long before it leans far in a turn (grip about 0.7
against a half track over centre height above 1), so the courses never needed one.

Built from parts (`Rig/RigBuilder.cs`): the rover frame is the core's (first core found, or the one chosen); each wheel
takes the motor it sits on and the suspension under that, whatever part those sit on; a corner's arm axis is the part's
pivot axis turned into the rover frame and its spring gives a 1.0 Hz ride against the load that corner carries at the
body's gravity (loads shared so that they balance about the centre of mass); rocker-bogies pair across the core's middle
plane within 0.25 m along and up, their friction is 0.0015 x side load x wheelbase, and one alone has its rocker locked.
With no core the wheels roll and spring but have no motor and do not steer. Steering belongs to the suspension: a wheel on
a corner that can steer steers with or without a motor (`Steering.Steers`, used by planning and geometry alike).

# Drivetrain

Each wheel has independent drive mode, torque percentage and steering enable. A wheel in **Freespin**, or in
**Drive** at 0%, contributes no motor drive or regeneration. Its fitted friction brake can still engage.
**Locked** uses a zero-spin constraint. Engaging it transfers the wheel's angular momentum through the rig,
and the wheel holds its angle while the chassis and ground contacts continue to move and slip.

The torque percentage caps the motor's effective stall torque in either direction. Power, spin speed and the
traction aid can reduce the delivered torque further. The speed controller respects the cap in its implicit solve.
Turning geometry and path ratios use the enabled steering actuators. Disabled actuators slew to straight ahead,
and a layout with all actuators disabled can steer differentially through its powered wheels.
Car mode can temporarily coast with the steering actuators active. A coasting command removes motor torque,
regeneration and automatic downhill hold while keeping explicit friction braking and the wheel's spin constraint.

An explicit overdrive setting can raise a motor's rated stall torque up to 5× and its no-load rotation speed up to 3×.
For effective torque ratio `a` and speed ratio `b`, peak power scales by `a * b` and the copper-loss coefficient by
`b / a`. This preserves the proportion of the rated torque and power curves at equivalent fractions of speed and
throttle. Electrical power and regenerated power therefore grow proportionally, and the battery must supply the actual
extra draw. Wheel caps remain 0–100% of effective stall torque. The low-load tip-force share uses effective stall torque
so overdrive cannot evade the traction aid on a small moon. The friction brake stays at its XML rating.

* Motor at wheel `i`: `|T| <= min(stall, P / |s|)` in both directions, `P` the power share the battery gives it; with
  the spin the torque also falls linearly over the last 15 % to no-load speed. Copper loss `r_loss * T^2` may never
  exceed `P` either, so at standstill only the torque `sqrt(P / r_loss)` is there and a share of 0 gives no torque.
  Electrical power `P_e = T * s / eff + r_loss * T^2` driving; braking against the spin returns
  `min(0.6, eff)` of the mechanical power taken, less the copper loss, so what flows back never exceeds `eff` of it.
* Brake: torque limit, as an implicit damper that holds at rest (angle spring up to the limit).
* Rolling loss: `-Crr * N * R * tanh(s / 0.3)`, plus bearing drag.
* Brake as built: an angle spring of full torque at 0.01 rad of windup and a damper of full torque at 0.05 rad/s; past the
  windup the anchor slides, so a braked wheel on a slope holds without creeping. Rolling loss and the motor's power limit
  are linearised like every other force.
* Steering: angles follow targets at a limited rate. Targets come from one turning centre for all wheels (Ackermann for any
  layout). Modes: front and rear opposite, front only, crab (all the same way), turn on the spot (steering corners
  tangent to the circle, or left against right when nothing steers).
* TRAC and STEER each apply a fraction of the full correction. Off leaves the driver's request unchanged.
  For level `n` from 1 to 3 the result is `requested + (limited - requested) × n / 3`. Both start at 2.
  STEER blends the requested and capped curvature before computing the wheel angles or skid path ratios.
  TRAC blends the tread speed target and torque limit separately, after accounting for the motor speed
  and manual wheel caps. Small requests within the limits stay unchanged. HOLD is a separate automatic brake.
  Levels 1 and 2 allow extra slip and can exceed the full rollover cap. The limits below describe level 3.
  In very low gravity the existing slip controller reacts too late to the first full motor torque, and even its 5%
  minimum can exceed the rover's support. With traction assistance, `DriveControl` starts from a nominal torque budget
  of `0.7 M g b R / (h n)` per wheel, with craft mass `M`, gravity `g`, the nearer longitudinal edge of the support
  polygon `b` from the COM, nominal COM height `h`, wheel radius `R` and wheel count `n`. As a fraction of stall torque,
  below the traction controller's 5% minimum this is the initial drive range. From 5% to 10% it continuously returns
  to the usual full range and slip feedback, allowing conventional terrain and obstacle driving. Throttle and set-speed
  requests use the same range. The aid can be disabled for manual airborne wheel reactions. The existing integration
  then uses the resulting motor demand with its other forces. Downhill hold releases for every nonzero set speed,
  including millimetres per second on low-gravity bodies. See [stock terrain-body tests](terrain-bodies.md).
* Ride height (`DriveCommand.RideHeight`, -1 to 1): an offset on every sprung corner's spring rest angle, up to half the
  droop travel (raise) or half the bump travel (lower), moved at a quarter of the travel per second; locked or springless
  coordinates keep theirs. On the Hauler on `luna` -1, 0, 1 give 0.44, 0.50 and 0.58 m.
* Set speed (`DriveCommand.TargetSpeed`, m/s along the rover, NaN for none; the keys W and S of [integration](integration.md)
  ramp it with `SetSpeed.Step` at the rover's speed change (the slowest driven motor's `SpeedChange`, or the player's setting), three times with Shift, 0.25 s at zero before changing direction;
  `SetSpeed.Top` is the slowest driven wheel's no-load speed less the 15 % fall, times its radius). Each driven wheel is
  held to the spin its place in the turn needs, `v r_i / R`, `r_i` its distance from the turning centre times the
  curvature (Ackermann and skid steer alike; crab 1; turning on the spot ignores it). The curvature is the steered one,
  or the rover's measured yaw rate over speed when that is wider (on soil it slides wide, and wheels set to the steered
  path would brake on the inside). `v` is the set speed plus twice the rover's own speed error (at most half the set
  speed and 0.2 m/s more), so the slip a load takes is made up without any sum kept. With the traction limit on, each
  wheel's target is bounded by its ground (`DriverAids.TreadLimit`): the tread at most the rover's speed at its place in
  the turn over `1 - s`, `s` from 0.42 at rest to 0.48 at 3 m/s (on every soil the pull still grows up to 50 % slip; at a
  walking pace the slip ripples by about 0.06, so the margin is wider there), and at least 0.09 m/s faster (0.3 of the
  slip floor), so a wheel starts from rest, climbs and digs itself free. (Before, the target ran ahead with the ramp and
  the share below only fell once the slip was there: W from rest on `luna` spun the Plank over 50 % for 1.75 s and the
  Dune Runner for 2.3 s.) With the limit off (Shift, full power) the wheels may spin. Motor torque follows a speed law,
  `T = K (s_target - s)` with `K` = stall torque over 2 % of the no-load speed, solved implicitly as a damper toward the
  target spin; past the motor's torque, power (both ways), power share and traction-limit share that way, the limit's
  torque, as a damper toward the target whose torque is the limit at the step's start (so a light wheel, a Plank's on
  Earth, is never carried past its target in one step and back the next, a chatter that spun the tread). While the rover is short of its set speed no wheel holds back. Downhill the motors hold it, regenerating as
  above; wheels in the air turn at their target. Set speed 0 stops the rover with the motors and the downhill hold
  parks it; any other set speed lets the hold go.

As built (`Drive/`): `DriveControl` plans each step before the substeps: steering targets from `Steering` (the turning
centre lies across the rover through the mean place of the wheels that do not steer, or the middle of the steered ones'
wheelbase when all steer; the tightest turn is where the first inner wheel reaches its limit, at most 60 degrees), angles
moved toward them at each wheel's rated angular speed multiplied by its steering-rate percentage (independent of driver
aids), and per wheel a throttle in its own spin sense and a brake share. Turn on the spot
aims every steered wheel through the middle of the wheels and drives each along the circle; a rig where nothing steers
drives left against right. Crab turns every steered wheel by the same angle (the smallest limit). The HUD crab assist
uses the velocity projected along this common wheel direction in its speed feedback. The motor's torque and
power are `MotorModel`. Traction limit: a share of the drive torque per wheel that falls at 6 per second per unit of slip
over 0.3 (with a set speed over 0.5, as the spin target holds the slip and the share only catches a wheel the target
cannot hold, over a rock) and comes back at 2 per second below it; slip there is measured against at least 0.3 m/s, so a wheel starting from
rest does not read as all slip. Downhill hold: full brake once there is no throttle, brake or turn and the rover moves
slower than 0.3 m/s, kept until the driver asks for something: throttle, brake, steer, crab or spin (a rover that lurches
while it settles stays parked). The tipping reach of the steering limit is the distance, across the rover through the
centre of mass, to the edge of the wheels' support polygon (convex hull of the hubs seen from above): half the track
for four wheels in a box, half of it for a tricycle with its single wheel on the centre line, 0 when the centre of mass
is outside the polygon or all wheels are on one line (then the limit allows no turn at speed).
At speeds of 0.5 m/s and above, let `tip = 0.70 × tipping acceleration` and use the
[adjusted cornering budget](#live-terrain-tuning). STEER 3 limits absolute curvature to
`min(tip, steeringAtSpeed × min(tip, budget)) / (forward² + sideways²)`.
Both components are in the rover frame. A sideways slide therefore cannot open the steering limit as forward speed
falls. The same limit applies to Ackermann steering and set-speed skid turns. Slow steering, crab and spin retain
their usual travel. For the Moon Buggy on Luna with STEER 3, default terrain tuning and zero sideslip, the minimum
commanded radius is about 12 m at 4 m/s and 51 m at 8 m/s.
In the air throttle and brakes still spin the wheels, and the body turns the other way: full throttle pitches the nose
up, brakes put it back down.

The driving HUD's intervention bits come from the solver's actual command: the steering curve clamp reports only when
it reduces the requested curvature; downhill hold reports when it supplies a friction brake command; and traction
reports when it clips a wheel's target tread speed or reduces the actual torque demand relative to the independent wheel
cap, motor power and spin. A low traction share without an affected command does not light the indicator. The solver
publishes these bits only for a successful step, through `StepReport.ActiveAids`, with no per-step allocation.

# The implicit step

Unknown `y = [v, w, qd, s]`, dimension up to 6 + 8 + 10. Forces are linearised around the current state: springs and
contacts by stiffness `K`, dampers, shear states, brakes by damping `C` (all symmetric positive). One substep `h`:

`(M + h C + h^2 K) y' = M y + h (F0 + C y)`

* Contact normal: `Kn`, damping `Cn`. Shear: along and across, `C = G h + D` from the tread's result (its tangent
  stiffness and damping), constant part the shear force the call returned.
* External acceleration (gravity, thrust, drag: what the game will add during its own step) is part of `F0`.
* Solve by dense Cholesky in reusable arrays. Factorisation and substitution read only the lower triangle. In
  `AddOuter`, each wheel row starts with chassis indices 0 through 5 in order, followed by indices at least 6.
  In those six chassis rows only columns up to the diagonal need updating. Joint indices can be out of order,
  so the remaining rows keep every column. This preserves the operation order in each entry the solve reads.
  Single-entry rows still update their diagonal. If a pivot is nonpositive, add `1e-3 * trace / n` to the diagonal
  and retry once. On a second failure, fall back to the explicit forces without stiffness and flag it.
* Afterwards: `q += h qd`, clamp to limits (the stop's push is internal: every other row keeps its momentum, only the
  stopped link's changes), spin angle, chassis pose, shear states, `Dig`.
* Contact forces for the report and the obstacle impulses are the linearised forces at `y'`: the ones the solve used, so
  rover and boulder get equal and opposite impulses.

As built (`Solve/RoverSolver.cs`): the momentum `p = M y` is carried from substep to substep, its angular part moved with
the reference point (`p_w -= h v' x P`), and the velocity handed back is chosen so that the host's own pose step turns it
back into that momentum (below). The solver evaluates a touching tread once per substep, at the start with `dt = h`,
and linearises from there. This includes the first substep off the ground. Only a wheel already out of contact needs
the preliminary terrain check. It skips evaluation if its hub is more than the radius plus travel plus 2 cm above
the highest ground around it. The solver measures the exact distance to each obstacle within reach of a hub sphere
once per step. It searches that obstacle each substep only if the step's travel could close the gap.
The rock normal force is `k` times the whole depth with its inner stop,
split over the hits by depth; its damper (ratio 0.25 against the wheel's unsprung mass) never pulls; grip is an
elastic-plastic held force per hit, stiff at `mu N / 4 mm`, yielding at `mu N`, and the held force kept is the one the
solve ended with (implicit). Past the inner stop the rim is on the rock: the damper then takes the whole closing speed in
one substep, so no speed drives a hub into a rock. Loose obstacles move and turn inside the step and are put back afterwards.
Host acceleration enters as `M [a, alpha, 0]`.

For the controlled rover shown on the driving HUD, the solver reports the final substep's net wheel force. It
subtracts the linear momentum that the host and hinge bias would produce from the solved linear momentum and
divides by the substep length. This includes the implicit wheel forces in the solve. The main thread projects
that force and gravity onto the driving direction in the contact plane estimated from the loaded wheels.

**Substeps** per 1/60 s: `N = clamp(ceil(v_max * dt / (0.12 * R_min)), 4, 12)`, `v_max` the fastest wheel hub or tread speed
relative to anything it could touch; 2 when every wheel is clear of everything for the whole step. A longer step uses
8 to 12 substeps per game frame for contacting or nearby wheels and 2 for clear wheels, multiplied by `ceil(dt * 60)`
(24 to 36 with contact at 1/20 s). A coarse contact solve can compress the overloaded tread too deeply and reject the
rebound while the host advances the chassis. The Linux 50 t / 1/20 s stress case reached 155.49 m/s with 17 rejected
steps before the finer minimum, and 2.7 m/s with zero rejected steps afterward. When estimated static wheel load exceeds the lowest tread rim-stiffening onset, contacting wheels start at 12 substeps per game frame. Normal loads retain their usual resolution and the maximum is unchanged. If the host mass is smaller than the moving parts, motor effort and contact damping follow the same mass scale as the solver inertia. At 12 substeps and
`R = 0.45 m`, that is 38 m/s; above it the swept broad phase still finds every obstacle, and a substep that would carry a
hub past its first touch of a shape it is not on yet is cut there (conservative advancement with the GJK distance, at
least a tenth of a substep) and the rest of the step follows in further pieces, at most 3 N in all. The motion swept is
the pair's: the wheel's less the shape's at the hub (its speed and spin). A pair is skipped when the wheel already
touches that shape, or when its motion in the piece (plus the shape's spin times its size) is under half the tread's
rounding `m`: then the shape can only enter the rounded skin, where the force starts at zero, never the inner cylinder. The pieces always add
up to `dt`: the game moves the body through the whole step whatever the solver does, so time can never be dropped.
`StepReport.Substeps` counts the pieces.

**Cost as built** (benchmark row of Checks, AlexPC while other work ran, best of 6 rounds): 48 to 80 microseconds per step,
55 with the faster tread evaluation in progress. The tread is about 70 % of it (about 19 calls per step at 1.6 to 2.6
microseconds), the rock search about 10 microseconds, everything else about 15. Evaluating the tread once per two
substeps and carrying its force across by its stiffness halves the cost, but was dropped: soil springs back along a far
steeper line than it gives way, so a braked rover crept 50 mm a minute on a 15 degree slope and a rocker-bogie with one
wheel raised never came to rest.

## Handing the velocity back

The pose is left to the game, so the velocity handed back must be the one that, integrated the way the game integrates
it, starts the next step with the momentum this one ended with. What the game does to a body with no Bepu constraint
(`PoseIntegrator.IntegrateBundlesAfterSubstepping`; KSA's `PoseIntegratorCallbacks` sets
`AngularIntegrationMode.ConserveMomentumWithGyroscopicTorque` and no substeps for unconstrained bodies), in this order,
once per step:

1. `IntegrateVelocity` callback: the disturbances (`ForceBody`, `TorqueBody`, `AccelPhys`) are added, `v += a dt`,
   `w += alpha dt`.
2. `x += v dt`.
3. `q := dq(w dt) q`, the rotation by `|w| dt` about `w` (Bepu's own rational sine and cosine), normalised.
4. At the new pose, the gyroscopic step on the rate, in body axes with the body's inertia `I`:
   `w := w - J^-T dt (I w x w)`, `J = I + dt ([w]x I - [I w]x)`, one Newton step as Bepu takes it.

The next step then builds `p = M(q) [v, w, qd, s]` from the body's new velocity and our coordinates and spins. Handing
back the end pose's own velocity let the game turn the rover from the start pose by the end rate and then change that
rate again: a Hauler tumbling at 4 rad/s lost 34 % of its spin momentum and gained 41 % energy in 2 s. So
`Solve/HostPose.cs` copies steps 3 and 4, and the solver solves for the chassis velocity and rate `x` with

`x = (what the host starts the next step with)`, i.e. `v = v_t` and `Gyro(q1(w), w) = w_t`, where `q1(w)` is the pose
the host reaches and `y_t = M(q1)^-1 p` the state that pose needs for the step's end momentum `p`.

The host's pose is the solver's end pose turned by a small `R` about the reference point, so `M(q1) = T M_end T^T` with
`T` that turn on the chassis rows: one factorisation of `M_end`, then each trial is one back-substitution. Newton on the
six chassis unknowns, Jacobian by forward differences, stops below `1e-7` of the largest speed (two or three iterations).
Coordinates and spins take their rates from `y_t`, so they belong to the momentum too. The angular momentum is kept about
the centre of mass: the host puts the rover off the solver's own end pose by order `dt^2` (moved by `v dt`, turned by
`R`), and that offset times the linear momentum would otherwise appear as spin.

The host must give `RoverSolver.SetMass` the body's own inertia, in rover axes about the reference point: the gyroscopic
step uses it. A body in a Bepu constraint (a chassis resting on something solid) is integrated in the solver's eight
substeps instead, with the gyroscopic step in each; there the contact changes the momentum anyway, and the contract above
is only close.

Result (Checks, "Free flight"): a one-wheeler or a Hauler tumbling at 0.6 to 6 rad/s for 10 s at 1/60 s keeps its spin
momentum about its centre of mass to 0.05 % and its linear momentum to 0.01 %, and never gains energy; the rigid
one-wheeler loses at most 0.3 % (the game's own pose step). A Hauler's links swing against their dampers while it tumbles,
and it settles toward a spin about its largest axis as any body with dampers does (15 to 21 % of its energy at 4 and
6 rad/s).

## Floors that move

`Solve/FloorFrame.cs`, for a rover on the floor of a much heavier turning body (integration.md, "Floors in orbit"). The solver works in a
frame that has, at each instant, the velocity of the floor's material at the rover's centre, `V + W x r`. With `A = W x (W x r)`:

* the solver gets the host's velocities less that of the floor, the acceleration `-A`, `Up` towards the axis, and as gravity what a
  body moving as the rover does is pressed with, so with the spin it is heavier and against it lighter;
* its result gets the floor's velocity back. The two differ by half a step each way, `V + W x r - A last / 2` before and
  `+ A dt / 2` less after, `last` being the step before. The game's steps are uneven (a frame ends with a short one); one length for both left a
  standing rover 0.079 m/s off;
* the floor's shapes stand still in the frame (their spin stays), other bodies keep their velocity less the frame's;
* the push on the floor is taken about the floor's centre of mass, so the drum slows by what a driving rover gains.

Nothing of this runs on a planet. Not modelled: the Coriolis force inside a step (0.4 m/s2 at 1 m/s, seen as 0.4 m of drift in 50 m by the
Moon Buggy), and springs stay preloaded for the parent body's gravity.

Result (`MovingFloorTests`, a 224 m drum at 2 rpm with 144 flat facets, 1/60 s, Scout, Surveyor, Moon Buggy empty and with two): mean
load on the wheels 1.000 of the weight; centre and hubs within 1 mm of the same rover on level ground; creep under 0.4 mm in 2 s; load
driving with and against the spin within 0.001 of `(v_floor +- v)^2 / v_floor^2`; the drum's angular momentum gains what the rover loses, within 0.2 %;
landing from 1 and 3 m as hard as on a planet within 12 %, 7 to 19 g over 0.05 s.

## Failed steps

A step fails, and the whole state is put back as it was before it (tread shear states and grip included), when:
anything is not finite; the end state holds more kinetic energy than twice what it could have (the energy at the start,
the springs', rock contacts' and treads' (`N^2 / 2 k`), a rock overlap or tread compression met in the first substep, the
motors' peak power over the step, and the ground's work against the host's acceleration), plus that of 1 m/s (a finite but absurd solve: 1 kg at 1/20 s once came back at
2e10 m/s); or anything inside the step throws (a contact model's fault must not stop the physics of the bubble; a `try`
costs nothing until it catches). The body's velocity is then handed back unchanged, the step reports `Failed` and counts
it (`RoverState.FailedInRow`). After 10 in a row the adapter switches the rover off with a message.

The solver checks the final velocities after subtracting the host's acceleration and checks both impulses for
every body. If the adapter cannot apply all of them safely, it calls `RejectHandoff` before writing any native
velocity. This rolls back the latest solve once, clears all reactions and counts a failure. The saved state
includes traction, ride height, brake hold, previous tread results and elastic energy at rock contacts.
`RoverState.Checkpoint` copies the suspension, wheel motion, steering, shear, grip, brake anchors and failure count.
The live rut field has its own undo journal. Failure clears the live contact search memory because its sweeps no
longer describe the restored pose. Neither cache needs a duplicate in the checkpoint.

# State that persists

`q, qd`, spin speed and angle, steering angles, shear states (with the unloading shares and the pit), rut field. Saved with the game: `q`,
steering angles, distance driven and settings. The rest settles within a second.

Also per wheel, in `RoverState`: the grip held on each rock hit (up to 8, a wheel where four floor tiles meet) and the
contact search memory (`WheelContactMemory`, where each shape's search starts). A failed step restores everything but the
memories, which are cleared: they only make the search faster.

## Hand-over (parts lost)

When the craft loses parts the host builds a new rig and a new `RoverSolver` for what is left (building may allocate),
then, before its first step, calls

`next.TakeOver(old, wheelFrom, coordFrom)`

`wheelFrom[i]` is the old rig's index of new wheel `i`, `coordFrom[c]` the old index of new coordinate `c`, `-1` for one
that is new (it starts as after `Reset`). The surviving wheels keep their spin and angle, steering (within the new
limit), soil shear state with its unload shares and pit, rock grip, brake anchor, contact search memory, last tread
result and traction share; the surviving coordinates their angle (within the new limits) and rate, and their ride-height
offset; the rut field is taken whole (the host keeps the same ground map); parking and set-speed mode carry over. The
body's pose and velocity are the host's, as every step. `TakeOver` allocates nothing. Locked coordinates start at 0.
The rig copes with what is left: a wheel without a motor rolls freely, wheels on one side only, two wheels, one wheel.
(Started fresh instead, a Hauler at 3 m/s losing one wheel jolted its survivors by 22 N of load and 159 N m of torque in
one step; handed over, 0.1 N and none.)

# Checks (headless)

Every line is a test in `tests/OutOfOptions.Rovers.Physics.Tests`. Tolerances are part of the design.

| Check | Expect |
|---|---|
| LRV wheel (R 0.41, b 0.23, 285 N) on `luna`, standing | sinkage 5 to 30 mm, mean pressure 2 to 8 kPa |
| Curiosity wheel (R 0.25, b 0.40, 556 N) on `mars`, standing | sinkage 2 to 25 mm |
| Vertical force against depth | rises monotonically, continuous, no force without overlap |
| Drawbar pull over load against slip, LRV wheel at 254 N on `luna` (measured in lunar simulant, research page section 6) | 10 %: 0.20, 20 %: 0.33, 30 %: 0.40, 50 %: 0.45, each within 0.10; rising throughout |
| Slip against slope, wheel of VIPER's size with 24 grousers of 25 mm on `luna` (measured in simulant) | 10 degrees 5 to 25 %, 15 degrees 20 to 60 %, 20 degrees 45 to 90 % |
| LRV wheel on a hard floor | 280 N gives 35 to 50 mm of deflection, the inner stop carries from 83 mm |
| Any wheel on `earth` and `hard` at 1 g | never loses grip because the contact got short: pull over load at 20 % slip at least 0.45 |
| Free rolling on level soil | slows down, never gains energy; `luna` LRV loses 1.5 to 12 % of weight as resistance |
| LRV (700 kg, Moon gravity) on slopes | holds and climbs 15 degrees; does not climb 35 degrees; 20 degrees with slip below 60 % |
| Parked wheels sink as Bekker says for their load, on flat `luna`, on a 4.3 degree slope, dropped 2 cm, slid sideways | `Parked_wheels_sink_as_Bekker_says` checks that the Surveyor and Hauler are within 25% of their predicted sinkage at 10 min and limits further settling after 1 min. The Surveyor on the slope sits at 15.7–18.5 mm against 13.3–15.7 mm predicted, compared with up to 42 mm in the original observation. |
| Very small unloading-share changes at a fixed pose | `Tread_pressure_is_continuous_at_zero_unload` checks the Earth pit pose where a share change from 0 to 0.000005 previously shifted the quadrature nodes and changed the load by about 16 N. |
| Every ready-made rover parked on 8 and 15 degree slopes of its home soil (`luna`, the Dune Runner `mars`), brakes on, the minute after 10 s of settling | creeps less than 1 mm: met (2026-12-16: at most 0.01 mm for all of them) |
| One free wheel (175 kg, free spin) for 20 s on every soil, out of an 80 mm pit and on flat ground: coasting forward, backward, slowly, sideways and diagonally, dropped 0.1 m while sliding, steered +-25 degrees at 1 Hz, driven by +-0.6 W R at 1 Hz, locked | energy `E` = kinetic + spin + potential + the work the soil's pressure gives back lifting the hub + held shear `T^2 / 2k` - drive work. Flat: `E` never rises more than 0.5 J above its lowest so far. Pit (Known simplifications), a guard against the known bump growing: a bump above the lowest so far at most the larger of 1 J and 3 % of the energy the swing exchanges (half the variation of kinetic energy over the last 4 s), never above 3 J. Both, the physical check: the lowest `E` of each 4 s window at most 0.1 J above the one before, and `E` at 20 s below `E` at the start; a state step at a fixed place creates less than 0.05 J and moves the vertical pressure force by less than 2 % of the load |
| One wheel knocked sideways at 1 m/s on flat `earth` | at rest within 2 s (sideways speed below 5 mm/s) |
| One LRV wheel braked on a 15 degree slope for 10 minutes: on `luna` facing downhill, diagonally and across (steps of 1 ms); on `earth` and `mars` across, at the solver's steps of 1/240 and 1/720 s | creeps less than 0.1 mm over the last 5 minutes; with the load shaking 5 % at 10 Hz, less than 1 mm a minute after the first |
| Locked LRV wheel sliding on `luna`, load doubled | drag over load within 5 % of a wheel slid at the double load, 0.3 m later |
| Shear derivative | `G h + D` within 10 % of the force's change with the slip over one step, at rest, slow and fast |
| Rolling over rut cells | force and `Kn` continuous: a tenth of a 0.5 mm step changes them by about a tenth as much |
| Wheel at rest in ruts deep ahead and shallow behind (LRV and Scout on `luna`, Curiosity on `mars`) | unload shares leaning the other way by 1e-4, or a rut starting to count, change the force by less than 1 % of the load |
| Rut journal: 3000 presses after `Mark` | `Undo` restores every cell, 0 bytes allocated |
| Tread give, every lab wheel | plain springs bit for bit before the stiffening; past it stiffness the derivative of force within 1 %, no jump over 20 % per 0.2 % of the rim travel, 30 times the last spring past the rim; `Energy` the integral of `Force` within 0.2 % |
| Dense layer, every lab wheel on every soil | pressure, slope and sinkage bit for bit as without it while the soil sinks up to 0.9 `DenseDepth` (overlap up to 0.6 R); a quarter of the wheel's typical rover landing at 10 and 30 m/s sinks the soil less than 2.5 `DenseDepth` (worst 25 cm, WheelMesh on `luna`) |
| Wheel with grousers against one without | more pull at the same slip on `luna` |
| Second pass in the same rut | at least 25 % less resistance than the first |
| Wheel spun on the spot | digs in, at most 0.3 R; free again after reversing |
| Step of 0.5 R at 1 m/s, driven, corner suspension | the rover is on top afterwards |
| Rocker-bogie (Surveyor) over a rock of one wheel diameter at 0.3 m/s, `mars`, the rock 0.2 m ahead of the front wheels | all six wheels pass, chassis pitch below 25 degrees and at most 0.65 of what the rocker sees (measured 9.4 against 19.0 degrees; the rock used to lie inside the front wheel at the start, whose rim threw the rover 30 degrees nose up) |
| Step of 2.5 R | on a slick face (grip 0.3) stops, does not climb; no hub ever inside the block. On a full-grip face a 4WD whose front wheels can lift their load by grip, pressed on by the rear ones, walks up it as rock crawlers do; the chassis meeting the edge is the game's collision |
| Boulder hit off-centre at 10 m/s | finite, deflected, energy not increased, impulse on the boulder equal and opposite |
| LRV, Scout and Dune Runner on a flat box floor, driving and turning | stand level, load even across the tread within 10 %, no jitter (vertical speed under 1 mm/s at rest, 12 s after landing: on a hard floor only the suspension damps the heave) |
| One wheel thrown at a 0.3 m rock at 5 to 60 m/s, 100 throws | its hub never inside the rock, also between step ends |
| Boulder hit off-centre at 10 m/s, in flight | the rover's change of momentum equals the impulse on the boulder, reversed, within 1 % |
| Floor of 2 m boxes side by side at 10 m/s | chassis vertical acceleration stays below 0.05 g at the seams |
| Ramp box of 15 degrees, kerb of 0.12 m, stair of four 0.10 m steps 0.45 m long | driven up and down by every ready-made rover whose wheels are larger and whose motors can lift twice a wheel's share of the weight by grip (stall torque over radius; that leaves out the push the other wheels must give a wheel at a riser). 0.45 m lies off every wheel spacing of the ready-made rovers by at least 0.1 m, so one wheel a side meets a riser at a time |
| The Scout on the same stair with 0.6 m steps | stalls on the first step (under 0.2 m risen): its wheels are 0.595 and 1.25 m apart, about one and two steps, so two wheels a side stand against risers at once and only one, with about 16 N on it, pushes from a flat step |
| Loose boulder of 5 kg hit by a 700 kg rover | boulder moves away, rover barely slows |
| Off-centre child on a spinning 10 kg body, arm 2 m, inertia 0.5 kg m² about X | effective inverse mass 8.1/kg, 3 N s adds 12 rad/s, child follows a quarter turn |
| Hauler strikes a single box or separate faces attached to one rigid body, 5 to 500 kg, 2 to 30 m/s, spin ±0.5 rad/s | one reaction per body, linear impulses agree within 0.2 %, difference in angular impulse divided by linear impulse below 2 mm |
| Adapter rejects the same contact step 10 times, then accepts it | identical retries, no residual impulses, one failure per rejection, count resets on acceptance |
| Any convex shape against a brute force closest point search | distance within 1 mm over 10 000 random poses; normal within 1 degree where deeper than 5 mm |
| Wheel flat on a face, rolling, tilting through 10 degrees, crossing an edge | two contacts sharing the depth evenly when level; force and moment continuous (a tenth of a step changes them by at most a third as much) |
| Inner cylinder deep inside any shape | finite push-out out of the shape; moving by the depth clears it |
| Pressing through the moment the inner cylinder first overlaps: a kerb's edge, a box corner (axle along and across) and a triangle's edge, every wheel | depth changes by under 0.05 mm over 12 um; force and moment continuous (a tenth of a step changes them by at most a third as much) ; stated exception: up to 50 um of force change may stay at the 20 um switch (measured 18.5 um, the Scout on a kerb edge) |
| Rocks near first overlap: 200 seeded hulls of 32 vertices per wheel, each wheel pressed from 3 mm short of core touch to 3 mm past it in 10 um steps, with its memory | held to the truth, a brute-force least way out in double in the test code (`LeastWayOut`: dense directions, every exact feature direction, a search on the sphere and along the ridges square to the axle; ruling of 2026-12-16): at every step the depth found is within 1 mm of the true least depth and its direction a way out no more than 1 mm deeper; the depth-weighted normal sum changes by under 1 mm per step except where it passes between two ways out the truth holds equal within 1 mm (stated exception: one pose per wheel up to 2 mm) |
| Cost near first overlap: 50 rocks per wheel, 0.5 mm either side of core touch, with memory | under 3.5 distance searches (stated exception: the way out's own search and its lift come on top of the first) and 150 hull supports per `Find` on average; measured 2.80 to 3.40 searches (most 6) and 38 to 43 supports |
| Wheel driven down through an 8 mm plate box and a triangle, with its memory | every normal points up, the way it came, also past the plate's middle |
| Fewer places than contacts: a wheel flat on a floor against a deeper rock | the rock's pair first; the floor's pair kept whole or as one at its centre of pressure (same force and moment), never one of the two alone |
| Wheel at 5 to 60 m/s against a 0.3 m rock | contact found every time, for 1 000 random offsets |
| Rig Jacobians (hauler, dune, scout, surveyor, one wheel; random states) | body, column, joint and wheel rows within 1e-3 of central differences |
| Mass matrix, hinge bias | `y^T M y / 2` and `M y` match the bodies' kinetic energy and momentum; the bias is the gradient of the kinetic energy |
| Rig input that cannot be used, or parts heavier than the craft | dropped or held with a warning each, finite steps; the mass clamp warns |
| The solver's copy of the host's pose step against a line-by-line copy of Bepu's, 2000 random poses and rates | the same pose within 1e-6, the same rate within 1e-5 of itself |
| Every ready-made rover on `earth` at 1 g, `mars` and `luna` at their own gravity: full throttle for 5 s, and dropped on flat ground at 5, 10, 20 and 30 m/s | no step throws or fails, finite, nothing leaves a landing faster than it came in. How deep the hubs sink is reported: a Moon Buggy at 30 m/s goes 0.3 m below the surface on `earth`, 1.4 m on `luna` (the soil's matter) |
| Free flight through the host's pose step, 10 s at 1/60 s: one-wheeler, Hauler, Hauler with its wheels spinning, at 0.6, 2, 4 and 6 rad/s | spin momentum about the centre of mass within 0.5 %, linear within 0.05 %; energy never more than 1 % above the start; the rigid one-wheeler loses at most 1 % |
| Full throttle in the air | chassis pitches nose up, by the spin momentum gained |
| Drop from 2 m (Dune, Moon) | lands, settles within 3 s, suspension within limits |
| Rocker-bogie on level ground | with the centre of mass where parts.md says, every wheel carries 1/6 of the weight within 25 %; with one wheel raised 0.1 m within 40 % |
| Corner suspension natural frequency and damping | within 10 % of the calculated value |
| Part catalogue | every part read; each of these refused with a problem and the rest kept: a part listed twice in one file or across files, a null entry or section, a number outside the ranges in [parts](../../../ooo-rovers/docs/rovers/parts.md) (radius -1 and 50 m, spin inertia past `m r^2`, efficiency 1.5, steer limit past 90 degrees), a file that is not JSON, not an object or throws while read, no file at all; a null or unknown part id builds as empty |
| Rig built from parts | the same rig on a foreign body, with corners on stock struts, with the whole craft or only its body turned 90 degrees about any axis; core turned round: wheels mirrored, drives the other way; corners leaning 20 degrees on a round tank stand still and drive; no core: rolls when pushed, its own throttle moves it under 5 cm; a second core can be chosen; rocker-bogies on different parts pair, 0.4 m apart they lock |
| Motors S, M, L, XL at rest | stall torque, or less where copper loss would exceed the power share |
| Motors S, M, L, XL at no-load speed | no torque driving on |
| Motors S, M, L, XL in the power limit | `P / s` driving on, and braking against the spin `-min(stall, P / s)` |
| Motors S, M, L, XL braking | charges at most `eff` of the mechanical power taken, unless the losses eat it |
| Motors S, M, L, XL with no power share | no torque either way |
| Motors S, M, L, XL over spins of -3 to 3 times no-load, demands -1 to 1, shares 0, 0.1, 0.5 and 1 | `|T s|`, the copper loss, and the power returned less `eff` of the mechanical power all stay within the share, to 1e-3 of peak power |
| Steering (Moon Buggy, Hauler, Surveyor) | the turning centre itself where the rule puts it (along: the mean of the pivots that do not steer, or the middle of the steered ones; across: the pivots' mean); every steered wheel within 0.01 degrees of `atan((z - zc) / (y - R))`; at full steer the inner wheel at its limit (at most 60 degrees) |
| A Hauler corner whose motor is unknown, its wheel on the corner | still steers (32 degrees at full steer); with no core nothing steers |
| Support polygon: box, narrower at the back, tricycle, six wheels, all on one line, centre of mass outside, two wheels | tipping reach 0.6, 0.6, 0.3, 0.7, 0, 0, 0 m; the Hauler's is half its track |
| Downhill hold | holds with nothing asked and keeps holding; lets go for throttle, brake, steer, spin, crab, or the aid switched off |
| Ride height -1, 0, 1 (Hauler on `luna`) | body lower, at rest, higher |
| Set speed of half the top, every ready-made rover on level `earth` and `luna`, mean of 7 to 10 s | within 5 % (measured 0.1 to 3.1 %); the solver allocates nothing |
| Same, 10 degrees down on its own body | within 10 % (measured 0.9 to 4.7 % over) |
| 10 m climb of 15 degrees at 30 % power (Hauler, Scout, Dune Runner) | slowed below 95 % on it; on the level after it never more than 5 % over the set speed |
| Moon Buggy at a set speed, full steer for 6 s | Curves no tighter than the steering limit allows. Keeps at least 95% of the speed achieved at full throttle with the same speed limit (7.76 against 7.63 m/s). Stops under 0.02 m/s and parks on hold. |
| `SetSpeed.Step` | 2 s of W reach half of an 8 m/s top; released it stays; never past top; 1 m/s top with Shift falls at 1.5 m/s2, waits 0.25 s at zero, then reverses; from rest it starts at once |
| Top speed on level at full throttle, every ready-made rover with aids off, mean of 9 to 12 s | the motors' torque at the measured spin, as a share of the weight, between the wheel's rolling resistance and 0.25; slip -0.02 to 0.15 (measured 0.02 to 0.17 of the weight, slip -0.008 to 0.13) |
| Ballistic flight over `ridge-jump`'s crest at 15 m/s (Hauler, Moon Buggy, Tank Crawler on `luna`) | in the air the centre of mass falls at g within 1e-3 g and keeps its speed along; the longest flight lasts within 15 % of the time ballistics give for the lowest wheel to come back to its take-off height, with the rover's turning as recorded (1.85 against 1.87 s, 1.00 against 1.07, 1.77 against 1.78) |
| Sliding sideways into a kerb 0.2 m high (Dune Runner on `earth`, Moon Buggy and Hauler on `luna`) | at 0.6 of the rigid tipping speed `v^2 = 2 g (r - a) I / (m a^2)` it stays under 45 degrees, at 1.6 of it it rolls past 75 (measured: tips from about 0.9 to 1.0 of it) |
| Turn on the spot (Surveyor, Scout, Plank) | a whole turn, centre wandering under 0.3 m |
| Moon Buggy, full throttle from rest on `luna` | mean slip from 2 to 8 s under 0.4 with the traction limit, over 0.5 without |
| Hand-over: a Hauler at 3 m/s on `luna` loses its middle left wheel | the survivors' load and motor torque change in that step by at most 3 times their step-to-step change before it, or 2 % of the weight and 0.5 N m (measured 0.1 N, 0 N m) |
| Hand-over: a Hauler coasting at 3 m/s loses one, two or three wheels | for 1.5 s the energy left never rises above the energy before (it falls by the lost wheels' share) |
| A wheel without a motor, wheels on one side only, two wheels, one wheel (Hauler on `luna`, set speed 2 m/s for 6 s) | nothing thrown, no failed step; the free wheel rolls (slip under 0.1) |
| Every ready-made rover pulling away from rest with W's ramp, on `luna`, `mars` and `earth`, traction limit on | at most 0.3 s over 50 % slip after the first 0.2 s (measured at most 0.23 s, Plank on `earth`; was 2.3 s), and after 8 s as fast as before the bound (measured on `luna`: Hauler 5.29 against 4.90, 6.27 with the limit off; Moon Buggy 5.10 against 4.57; Dune Runner 4.06 against 4.01 and 13.38 against 13.36 on `mars`; Tank Crawler 4.95 against 4.57). The rest of the limit-off speed comes from slip past 50 %, where `luna`'s pull still grows |
| Moon Buggy, full steer at 4, 8 and 16.6 m/s on Luna | Mean yaw rate divided by speed over the last 3 s stays below 110% of the curvature limit. The inferred radii are 14, 70 and 793 m against zero-slip minima of 12, 51 and 299 m. The buggy keeps at least 70% of its speed and turns at least 40, 15 and 3 degrees in 6 s. |
| Three seconds of full steering followed by a straight run on each soil | Check direction of travel independently of yaw. The Moon Buggy and Dune Runner must hold forward speed, turn through a minimum angle, and recover to less than 2° sideslip in three seconds (six for the Dune Runner at 6 m/s on Luna). See `Soil_turns_change_course_and_recover_after_release` and the in-game `rover-soil-turns` scenario. |
| Braking from 5 m/s (Moon Buggy on `luna`, Dune Runner on `earth`, Hauler on `luna`) | deceleration over g between 0.9 `tan(phi)` and `tan(phi)` plus the cohesion's share `c b r / W` plus 0.1 (0.78, 0.90, 0.78 measured), straight within 5 degrees |
| Hauler on `luna`, Surveyor on `mars`, 15 degree slope | brakes on, and downhill hold with no input: creeps under 5 mm in 20 s |
| Dune Runner in the air | throttle pitches the nose up, brakes take it back, wheels stop, angular momentum kept |
| Dune Runner landing at 15 m/s yawed 10 and rolled 5 degrees | worst tilt under 45 degrees, upright within 5 after 4 s, still over 5 m/s |
| Driven stupidly (Moon Buggy) | full steer at 12 m/s without aids spins it out (heading past 90 degrees), with the steering limit it turns under 60; flat out over `ridge-sharp` it rolls, at 4 m/s it crosses |
| Courses: every ready-made rover over every course (`rocks-small-setspeed` at a set speed), the driver steering to hold the course line | the verdict written in the course file (`pass`, `stuck`, `off course`, `rolled`), with a physical reason written for every verdict but `pass`; `slope45` stops every rover (best drawbar pull over load 0.84, on `earth`, against the 1.0 it needs); the whole suite in about a minute at most (fails at four times that) |
| Motor at stall, at no load, at power limit | torque and electrical power as defined |
| 2, 4, 8, 12 substeps | same end position within 5 % over a 10 s drive over bumps |
| Same input twice | bit-identical |
| One, three and eight wheels; wheels on the roof and lying flat; no gravity | settle (below 10 mm/s after 5 s) or stay finite, never fail |
| Hauler's parts on a craft of 1 kg, 30 kg and 50 t, at 1/60 and 1/20 s, driving and steering over bumps at 1 g for 10 s | finite, nothing thrown, below 20 m/s (50 t: 25 m/s) and 20 rad/s, at most 1 % of the steps failed (1 kg: 2 of 599); Linux overload at 1/20 s retested at 2.7 m/s and 0.2 rad/s with no failures |
| Dune Runner at 20 and 30 m/s on `mars` into a loose rock of 5, 50 and 500 kg | no failed step; rover and rock momentum add up within 2 % in every step |
| Step given NaN, a throw after movement or rejection by the host | `Failed`, the body keeps its velocity and all eight checkpoint arrays match bit for bit. The failure count advances once. |
| Cholesky factorisation and substitution with NaN above the diagonal | The exact solution is independent of upper entries. |
| Any tread contact: all soils and wheels at 1 g, overlap from none to past the inner stop, slopes along and across, a pit, ruts shallower and deeper than the tread, every mix of unload shares, both ways | never throws, every result and state value finite |
| Tread torque across the axle, tilted and steered, three wheels on `luna` and `earth` | within 5 % of `-dU/dangle`, `U` the work of pressing the wheel in at that angle |
| Hauler coasting 40 s through a bumpy hollow, over a boulder and a floor edge | kinetic + potential + spring + tread `N^2 / 2k` never rises above its running minimum by more than 0.5 % of the drop's potential energy + 2 J |
| Benchmark | budget above, reported, failing only at four times the target of 60 (240 microseconds), as a busy machine reads high; every wheel on its own boulder and every wheel pressed past its rim, 12 pieces, target 250, failing at 1000, with contact queries per step reported; 0 bytes allocated (the lab's `bench` reports it per step); `TreadContact.Evaluate` target 1.0 microseconds per call on an idle AlexPC performance core (0.92 to 0.98 measured, 1.7 on an efficiency core), the test fails above 2.5 (best of 6 rounds, unpinned, so it reads higher while other work runs) |
| Floor of 2 m tiles, two side by side and four at a corner, every wheel steered 0 to 90 degrees across the seams | total depth within 1 % of one floor's at every offset; force and moment continuous |
| Floor beside a 3 cm kerb or a boulder | not merged: the same contacts as each alone |
| Warm start, from a pose 2 cm and 5 degrees away and from another shape under the same id | each search, cold and warm, against the brute-force least way out (`LeastWayOut`, ruling of 2026-12-16): depth within 0.1 mm of the true least depth, direction a way out no more than 0.1 mm deeper; warm and cold apart in direction or place by more than 0.1 mm only on two different ways out (except a thin plate, as the way-out rule calls it, pressed deep with another shape's memory, whose side the memory decides) |
| Wheel or plate moving at 5, 10, 20 and 30 m/s, with 1, 2 and 4 cm plates approached from either face | continuous relative sweeps keep pushing toward the entry face after the hub crosses the middle. A discontinuous jump inside the plate uses the nearer face |
| Obstacle benchmark | `WheelContact.Find` on a hull of 32 vertices, touching, with the wheel's memory one step old: reports cold and warm per call (no target; fails only above 6 microseconds, as a busy machine reads high); skipped on CI |

In the isolated soil benchmark on the same host and with the same obstacle code, the slowest tread case went from
1.908 to 2.095 µs and the typical four-substep rover step went from 97.2 to 106.4 µs. Both stayed within the existing
test limits of 2.5 and 240 µs. These results leave the original 1 and 60 µs performance targets open.

## Solver performance check

On 2026-12-17, a Release comparison with `378ce10` ran all seven lab rovers on all eleven courses. Across
31,559 steps and 140,224 substeps the per-course SHA-256 digests matched for step reports, wheel and suspension
state, contact caches, rut journals and obstacle impulses. A separate instrumented replay matched all
23,501,211 lower-triangle entries passed to 213,252 factorisations bit for bit. Both versions evaluated the
tread 600,313 times. Preliminary terrain checks fell from 694,791 to 142,633 and `AddOuter` matrix updates
from 169,610,840 to 99,250,466.

All 143 headless physics checks passed. A separate rollback probe applied 5,400 deliberate double handoff
rejections, including 1,717 rejected compound pushes. Every following accepted step matched its control run.

For timing, each pair ran the same course with both builds on one logical processor, alternating order after five
warm-up pairs. The median reduction in solver time per step was 7.1% over 136 pairs and 9.3% over 152 pairs with the
build order reversed. The eight cases covered the Hauler on `level`, `rocks-small` and `ridge-jump`, Moon Buggy on
`level`, Dune Runner on `bumps-fast`, Scout on `rocks-big`, Surveyor on `slope15` and Tank Crawler on `rocks-small`.
These are headless solver timings. Whole-frame cost is tracked separately in [R7](known-issues.md#not-proven-yet).

With the rig already built, constructing a Hauler solver allocated 203,872 bytes, down from 371,592. Removing
the unused backup caches saved 167,720 bytes per six-wheel solver and 166,504 per four-wheel solver. The solver
allocated zero bytes per step in these runs. Preparing an unusually large obstacle set can still grow the vertex
buffers before the solve ([R17](known-issues.md#r17-obstacle-vertex-buffers-can-grow-on-a-worker)).

All 143 physics checks passed. With other work running, the six-wheel benchmark measured 98.1 µs for four
substeps and 266.7 and 136.3 µs for the two 12-piece cases. These passed the regression thresholds. The 60 and
250 µs design goals remain open. A separate rollback check across three rovers, three soils and three step lengths
rejected 5,400 trial steps, including 1,717 with a nonzero compound reaction. All 5,400 subsequent accepted
steps matched a control solver that had never seen those trials.

## Contact verification

The 200-rock sweep passes the existing limits for all five wheel types. Its worst depth error is 0.690 mm and the
push-out directions add at most 0.099 mm beyond the shortest exit, down from 1.428 mm. The warm-start check covers
14,047 contacts across six shape classes. The worst error against the reference is 0.0109 mm, and no change in contact
position registers at 0.0001 mm output precision. Both former known-fault entries were removed from the test runner.
The reference search now checks separating hull edges and refines overlapping hull ridges independently of the solver.
