---
type: Design
title: Rover physics design
description: How the rover simulation works - soil, wheels, boulders, suspension, drivetrain, the implicit solver, its equations, numbers, limits, performance budget and the checks that prove it.
tags: [rovers, physics, terramechanics, suspension, solver]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: draft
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
[parts.md](parts.md). `Up` is against gravity.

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

# Soil

## Pressure against depth

Bekker-Wong: `p(z) = (k_c / b + k_phi) * z^n`, `b` the smaller side of the contact patch (wheel width or chord length;
use the width). Wheels also give: the carcass is a spring in series. For a tread element with total overlap `d` (how far
the undeformed wheel lies inside the undisturbed ground), split `d = z + t`, `p_soil(z) = p_carcass(t)`, with
`p_carcass(t) = k_t * t`, `k_t = RadialStiffness / (b * L_ref)`, `L_ref = 0.5 * R`. Solved once per wheel and soil into a
**64-entry table** over `d` in `[0, 0.6 R]`, squared spacing, returning `p` and `dp/dd`, plus the soil share `z(d)`.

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
a rut's depth and the start of its reloading line. So a short contact on firm ground is resolved as finely as a deep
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
3. Leading or trailing: sign of the angle times `RollSide` (state in [-1, 1], moved toward the direction the hub travels
   along the tread by `distance travelled / (0.25 * contact length)`; it follows the hub's travel, not the wheel's spin,
   so a wheel spinning on the spot keeps it, and it keeps its value at rest). Blend loading and unloading pressure by it.
4. Memory: the soil under this slice may already be pressed (own earlier pass, a wheel in front). With remembered
   overlap `D_mem` from the rut field and `d < D_mem`, use the unloading curve from `D_mem`; beyond it, the loading curve.
   The trailing side unloads from the larger of `D_mem` and the slice's own deepest overlap, rounded over 2 mm where
   they cross so that `Kn` does not jump.
5. Normal stress acts along `-dir` (toward the hub) in the wheel's plane. Along the axle the rim has no face, so there the
   soil pushes as its own surface does: each element adds `p * dot(g, axle)` along the axle. (Without it a wheel sliding
   sideways onto rising ground was lifted by a force that took no work from its motion.) Shear stress along the tread
   and across it:
   `tau = (c * min(1, p / 100 Pa) + p * tan(phi)) * (1 - exp(-|j| / K))` against the local slip, with
   `j = (1 + |RollSide| * (2 xi - 1)) * B`, `xi` the fraction of the contact passed (0 at entry, 1 at exit), `B` the
   wheel's shear state (below). Rolling, that is `2 * xi * B`; standing, `B` everywhere. Cohesion acts only where the
   soil still presses on the tread, so a lifting edge does not hold the wheel down.
6. Add force, torque about the hub, and the stiffness `dp/dd * area`.

Elements give one resultant per wheel: force, centre of pressure, torque about the hub, normal stiffness `Kn`, shear
stiffness `G = |F_shear| / |B|` (the secant; at `B = 0` its limit along the tread), contact length, mean pressure,
deepest overlap, sinkage (`z` of the deepest element plus the pit's depth under the hub). With `dt = 0` the call
evaluates without moving any state, for the solver's trial evaluations. A non-finite velocity or spin gives a bad answer
for that call only: the state is reset rather than keeping NaN.

## Shear state (works at rest and at speed)

`B` is a 2D displacement (along, across) per wheel, the mean shear of the patch. With slip velocity `u` (contact point of
the tread over ground, along and across) and rolling speed `vr = |s| * R`:

`dB/dt = u - B * 2 * vr / L` while the slip adds to `B`, with `L` at least `0.05 R`, solved implicitly, `|B|` limited to
`10 K`. (At `6 K` the limit was reached from 75 % slip on `luna` and pull stopped rising, against the measured LRV
curve.) `B` is forgotten when the wheel leaves the ground.

Steady rolling gives `B = slip * L / 2`, the Janosi-Hanamoto mean. Standing still it holds the rover on a slope until the
soil's strength is reached. Nothing divides by speed.

Soil shears plastically, so `B` is not a lossless spring (a lossless one swung a wheel knocked sideways for over 20 s and,
with the strength changing under it, gave back more work than it took). In terms of the mobilised share
`m = 1 - exp(-|B| / K)`, with `s` the slip along `B` in units of `K`, each step solved exactly:

* Loading fresh soil (slip adds to `B`): Janosi's curve, `dm/ds = 1 - m`, as above.
* Unloading (slip against `B`): `dm/ds = -(1.5 + m)`. This is Dahl's friction law, whose loading curve is Janosi's, with
  1.5 in place of 1: at 1 a wheel knocked sideways at 1 m/s on firm ground still swung at 23 mm/s after 2 s, at 1.5 it
  is at rest (1 mm/s). Past zero, `B` loads the other way by only the slip that is left.
* Reloading after an unloading (Masing's rule): the unloading curve turned end for end, back to where the unloading
  began (`TurnShare`, from `ReverseShare`), then on along Janosi's curve. The loop closes, so a swing under a steady load
  does not walk the wheel downhill; its area is the work the soil takes. Small loops take little (about the swing
  cubed), so a small swing left over from settling dies slowly.
* Strength the soil was sheared at (`ShearState.Strength`): slip that loads `B` adds its share of force at the present
  strength (tread, plus grousers along, plus bulldozing across, weighted by `B`'s direction), rolling brings in fresh
  soil at the rate `B` relaxes, and the force never uses more strength than that. So strength gained while `B` stands
  (pressed harder, sunk deeper, more soil to bulldoze) carries no shear until the soil is sheared again; strength lost
  acts at once. Cutting `B` back whenever the strength grew, the first way tried, walked a braked wheel down a 15
  degree slope by 4 to 6 mm/s: every bounce of the hub raised the strength, cut `B`, and the wheel slid to load it
  again.

## Grousers, sides, digging

* Grousers: with height `h_g` and `n_g` of them in contact, add to the tread's shear limit
  `n_g * b * (0.5 * rho * g * h_g^2 * N_phi + 2 * c * h_g * sqrt(N_phi)) `, `N_phi = tan^2(45deg + phi/2)`, with
  `n_g = contact length / grouser spacing`, times 0.6 when spacing is below `2 h_g` (they share soil); shear radius is
  `R + 0.5 h_g`.
* Sideways bulldozing: the sunk side of the wheel pushes soil:
  `F = L * (0.5 * rho * g * z^2 * N_phi + 2 * c * z * sqrt(N_phi)) * (1 - exp(-|B_across| / K))`, against the side motion.
* Slip sinkage: pressure is multiplied by `1 - SlipSinkage * min(1, |B_turn| / (4K))`, `B_turn` the largest shear of the
  present loop (`B` itself on fresh soil): soil pushed aside does not come back when `B` eases, and a pressure that
  followed every swing of `B` fed the swing.
* Digging: a pit in the ground, deepest (`Dig`, metres) at `PitCentre` on the rut map and `Dig * (1 - q)^2` around it,
  `q` the squared distance over `R^2`, so it has a smooth wall and no rim. `Dig` grows by
  `0.01 * (|u| - 0.2 * max(vr, ground speed))` per second, scaled by `p / (p + 20 kPa)`, up to `0.3 R`. (At `0.04` pull
  fell above 75 % slip, against the measured LRV curve.) A new pit starts under the hub; digging deepens it where it
  is. The pit stays put, its walls slope the ground normal, so leaving it means climbing out like out of any hollow, in
  every direction, and it is forgotten only once no element can reach it (hub farther than `2 R + 0.36 b` from its
  centre), which costs and gains nothing. Deepening only lowers the ground. (A pit that moved with the wheel and faded
  with the distance travelled lifted the wheel for free.) A wheel can bog down; backing out or easing off frees it on
  level ground.

## Rut field

A fixed hash of 8192 cells of 0.12 m per rover, keyed by ground cell, holding the largest overlap; when full, the
new cell takes its home slot. Cells are on a map that stays put from step to step: `GroundPatch.MapOrigin` says where
the patch's origin lies on it. Each slice reads the cell where its tread enters new soil and, while rolling with
`dt > 0`, presses its deepest overlap into the cell where its tread leaves, only when the two are different cells. The
read is blended over a quarter of a cell across each border (half and half on the border), so force and `Kn` have no
step where cells meet; the cell the slice leaves counts as unpressed, so a wheel never reads soil it pressed itself.
Known simplification: cells are wider than a narrow wheel's slices, so a side slice can read the deeper overlap its
centre slice pressed; the rut is then a little softer at the wheel's edges than it should be. It also feeds the visible
tracks.

## Soils

Constants, one per body, invented where no measurement fits; measured sets and targets are in the
[research page](../research/real-world-rovers.md), sections 5 and 6. Tune to the measured pull curves, not to a table. Angles in degrees here.
`luna` stands for the lunar soil simulant the LRV wheel and VIPER's wheel were measured in, not for undisturbed lunar
regolith (whose `phi` is higher, 35 to 50 degrees): the pull curves are what a rover feels, so do not raise `phi` back
without measured pull to tune to. It is tuned to the LRV wheel's measured pull against slip and VIPER's slip on slopes (Checks): `phi` 35 to 29,
`K` 0.018 to 0.035 m and `k_phi` 820 000 to 250 000 brought pull at 10 % slip from 0.48 to 0.23 and VIPER on 15 degrees
from 11 % to 36 % slip, with LRV sinkage 20 mm and rolling resistance 3.7 %. `earth`'s `K` went from 0.022 to 0.010 m,
the top of the firm soils' range, so a short contact on firm ground grips (Scout 0.33 to 0.56 at 20 % slip).

| Id | Bodies | n | k_c (N/m^(n+1)) | k_phi (N/m^(n+2)) | c (Pa) | phi | K (m) | rho (kg/m3) | Rebound | SlipSinkage | Source |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `luna` | Luna and every unlisted airless body | 1.0 | 1 400 | 250 000 | 170 | 29 | 0.035 | 1 600 | 0.05 | 0.35 | LRV soil model, tuned to measured pull |
| `mars` | Mars | 1.1 | 6 000 | 1 500 000 | 600 | 33 | 0.016 | 1 500 | 0.06 | 0.30 | between simulant and lander estimates |
| `earth` | Earth and every unlisted body with air | 0.75 | 12 000 | 2 600 000 | 4 000 | 31 | 0.010 | 1 750 | 0.12 | 0.12 | firm dirt |
| `hard` | launch pads, buildings | rigid contact, see Obstacles | | | | | | | | | concrete, steel |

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
* Broad phase once per step over the volume swept in the step, per wheel, at most 24 obstacles per rover and 4 contacts per
  wheel (the deepest are kept).
* Narrow phase every substep (`Obstacles/WheelContact.Find`): GJK distance between the inner cylinder and the shape's
  core. Closer than `m`: contact, depth `m - distance`, normal along the closest points, pointing toward the wheel.
  * Everything is measured in the shape's axes with the hub at the origin. Spheres and capsules are a point and a segment
    grown by their radius. A box is first cut down to a cube of a few wheel sizes around the hub, so a floor of 400 m
    is as exact in float as a pebble. Shape conventions follow Bepu: box `HalfSize` = half extents, capsule and cylinder
    `X` = radius and `Y` = half length along local Y; hull and triangle vertices are in local axes.
  * GJK stops on a relative gap of 1e-5 or no progress, at most 32 iterations. Its direction is only as good as the
    square root of that gap, so the closest points are then polished: the inner cylinder's point nearest the shape point,
    then the shape's exact point nearest that (a hull on the face, edge or vertex the search ended on), a few rounds.
    On a large face the point is dropped straight onto the face's plane, because barycentric weights lose digits there.
  * If the inner cylinder itself is inside the shape's core (only after a teleport or a missed step), the push-out is
    finite and points out of the shape: a box by separating axes on the whole box, a triangle along its normal on the
    hub's side, others along EPA's direction (the line from the shape's centre if that fails), with the depth measured
    exactly along that direction. Depth there is how far the wheel must move to be clear. Limit the push-out speed to 2 m/s.
  * `Triangle` is the game's terrain mesh: thin and two-sided.
* First touch (`WheelContact.FirstTouch`): conservative advancement with the GJK lower bound along the motion, to 0.1 mm.
  A shape the tread already touches at the start counts only when the inner cylinder would reach it, one the inner
  cylinder already overlaps not at all: contact forces push those apart.
* Normal force: `k = WheelDef.RadialStiffness`, damping ratio 0.25 against the wheel's mass, never pulling.
* Grip: the same kind of shear state as soil, one per contact (matched between substeps by obstacle id), stiffness
  `N * mu / 0.004 m`, limit `mu * N`, `mu = WheelDef.RockGrip` (0.55 to 0.8, grousers catching edges included).
* **Floors, roads, ramps and pads are driving ground like any other**, with or without terrain somewhere below. A wheel standing flat on a
  face touches along a line, so one closest point is not enough: it would jump from one end of the tread to the other. When the axle lies
  within 10 degrees of the face, the contact is split into two, near both ends of the width and only where the shape really is, and they share
  the load by depth. The scheme, chosen so every step is continuous in the pose:
  * The line of the inner cylinder nearest the shape is probed at both ends. Each probe's nearest shape point marks where
    the part of the width over the shape ends (`s0`, `s1` along the axle); a wheel half over an edge gets its marks on the
    shape only.
  * The depths at the marks, linear in between, give a centre of pressure (the centroid of that trapezoid).
  * From 5 to 10 degrees of tilt the centre slides (smoothstep) to the single closest point, which lies at one mark there,
    so at 10 degrees one contact carries everything and nothing jumps when the split ends.
  * The whole depth `D` is split between the two marks in proportion, `D (1 - t)` and `D t`, so the two act at the centre
    of pressure and `k` times their sum is the force of one contact. A force law that is not linear in depth must use the
    whole `D` and the share, not each part's depth. Hits come ordered along the axle, the end toward `-axle` first;
    shear states can be matched by obstacle id and that order.
  * Seams between neighbouring floor pieces are not merged yet: two coplanar boxes both touching a wheel each give their
    own contacts, which double the load where both reach under the tread. The contact forces must merge contacts of
    one wheel that share a plane (or the adapter must pass one floor) before the seam check below can hold.
* When there are more shapes than places, the nearest to the wheels are kept.
* Soil and rocks add up: a wheel can press into dirt and against a boulder at once. Elements of the soil contact that lie
  inside an obstacle are not skipped; they carry what they carry.
* The opposite impulse is summed per obstacle and returned. The adapter pushes loose boulders with it and reports hits on
  fixed ones so the game can knock them loose by its own rule.

# Suspension forces

Per coordinate: spring `-k (q - q_free)` (preload by `q_free`), separate bump and rebound damping, progressive end stops
over the last 15 % of travel (`k_stop`, damping ratio 0.6), dry friction `F_f * tanh(qd / 0.05)`, optional anti-roll spring
between two coordinates. Rocker-bogie: friction and stops only.

# Drivetrain

* Motor at wheel `i`: torque demand `T` limited by the stall torque, by power `P_max / |s|`, by no-load speed
  (linear fall over the last 15 %), and by what the battery can give. Electrical power
  `P_e = T * s / eff + r_loss * T^2`; braking with the motor returns `0.6` of its power.
* Brake: torque limit, as an implicit damper that holds at rest (angle spring up to the limit).
* Rolling loss: `-Crr * N * R * tanh(s / 0.3)`, plus bearing drag.
* Steering: angles follow targets at a limited rate. Targets come from one turning centre for all wheels (Ackermann for any
  layout). Modes: front and rear opposite, front only, crab (all the same way), turn on the spot (steering corners
  tangent to the circle, or left against right when nothing steers).
* Driver aids, each can be switched off: traction limit (hold slip under about 0.35), steering limit by speed (sideways
  acceleration at most 0.7 of what tips the rover, from its track and centre height), downhill hold.

# The implicit step

Unknown `y = [v, w, qd, s]`, dimension up to 6 + 8 + 10. Forces are linearised around the current state: springs and
contacts by stiffness `K`, dampers, shear states, brakes by damping `C` (all symmetric positive). One substep `h`:

`(M + h C + h^2 K) y' = M y + h (F0 + C y)`

* Contact normal: `Kn`, damping `Cn`. Shear: from the implicit shear state, `C = h G / (1 + h * 2 vr / L)`,
  `G = |F_shear| / |B|` (secant), constant part `-G B / (1 + h * 2 vr / L)`.
* External acceleration (gravity, thrust, drag: what the game will add during its own step) is part of `F0`.
* Solve by dense Cholesky on stack memory. If a pivot is not positive, add `1e-3 * trace / n` to the diagonal and retry
  once; then fall back to the explicit forces without stiffness and flag it.
* Afterwards: `q += h qd`, clamp to limits, spin angle, chassis pose, shear states, `Dig`.
* Contact forces are evaluated again with `y'` for the report and the obstacle impulses.

**Substeps** per 1/60 s: `N = clamp(ceil(v_max * dt / (0.12 * R_min)), 4, 12)`, `v_max` the fastest wheel hub or tread speed
relative to anything it could touch; 2 when every wheel is clear of everything for the whole step. At 12 substeps and
`R = 0.45 m`, that is 38 m/s; above it the swept broad phase still finds every obstacle, and a hub that would pass through
a shape in one substep is stopped at first touch (conservative advancement with the GJK distance).

**Handing over:** `body velocity := y' - (what the game adds in its step)`. The pose is left to the game. The difference in
position from averaging is below `a dt^2 / 2`, 1.4 mm at 1 g.

Non-finite numbers anywhere: discard the step, leave the body alone, reset shear states, count it; after 10 in a row the
rover is switched off with a message.

# State that persists

`q, qd`, spin speed and angle, steering angles, shear states, `RollSide`, `Dig`, rut field. Saved with the game: `q`,
steering angles, distance driven and settings. The rest settles within a second.

# Checks (headless)

Every line is a test in `tests/PreGame.Rovers.Physics.Tests`. Tolerances are part of the design.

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
| Parked on a 15 degree slope, 60 s, brakes on | creeps less than 5 mm |
| One wheel (175 kg) coasting 20 s on every soil, out of an 80 mm pit and on flat ground, forward, backward, slowly and sideways | kinetic + spin + potential + elastic energy (the work the soil gives back lifting the hub) never rises by more than 0.5 J |
| One wheel knocked sideways at 1 m/s on flat `earth` | at rest within 2 s (sideways speed below 10 mm/s) |
| One LRV wheel braked on a 15 degree slope of `luna`, 60 s | mean place moves less than 0.1 mm; with the load shaking 5 % at 10 Hz, creep below 1 mm/s |
| Rolling over rut cells | force and `Kn` continuous: a tenth of a 0.5 mm step changes them by about a tenth as much |
| Wheel with grousers against one without | more pull at the same slip on `luna` |
| Second pass in the same rut | at least 25 % less resistance than the first |
| Wheel spun on the spot | digs in, at most 0.3 R; free again after reversing |
| Step of 0.5 R at 1 m/s, driven, corner suspension | the rover is on top afterwards |
| Rocker-bogie over a rock of one wheel diameter at 0.3 m/s, `mars` | all six wheels pass, chassis pitch below 25 degrees, half of what the rocker sees |
| Step of 2.5 R | stops, does not climb, does not pass through |
| Boulder hit off-centre at 10 m/s | finite, deflected, energy not increased, impulse on the boulder equal and opposite |
| LRV, Scout and Dune Runner on a flat box floor, driving and turning | stand level, load even across the tread within 10 %, no jitter (vertical speed under 1 mm/s at rest) |
| Floor of 2 m boxes side by side at 10 m/s | chassis vertical acceleration stays below 0.05 g at the seams |
| Ramp box of 15 degrees, kerb of 0.12 m, stair of 0.10 m steps | driven up and down by every ready-made rover whose wheels are larger |
| Loose boulder of 5 kg hit by a 700 kg rover | boulder moves away, rover barely slows |
| Any convex shape against a brute force closest point search | distance within 1 mm over 10 000 random poses; normal within 1 degree where deeper than 5 mm |
| Wheel flat on a face, rolling, tilting through 10 degrees, crossing an edge | two contacts sharing the depth evenly when level; force and moment continuous (a tenth of a step changes them by at most a third as much) |
| Inner cylinder deep inside any shape | finite push-out out of the shape; moving by the depth clears it |
| Wheel at 5 to 60 m/s against a 0.3 m rock | contact found every time, for 1 000 random offsets |
| Free flight, all wheels spinning, 5 s | linear momentum within 0.1 %, angular within 1 % |
| Full throttle in the air | chassis pitches nose up, by the spin momentum gained |
| Drop from 2 m (Dune, Moon) | lands, settles within 3 s, suspension within limits |
| Rocker-bogie on level ground | with the centre of mass where parts.md says, every wheel carries 1/6 of the weight within 25 %; with one wheel raised 0.1 m within 40 % |
| Corner suspension natural frequency and damping | within 10 % of the calculated value |
| Motor at stall, at no load, at power limit | torque and electrical power as defined |
| 2, 4, 8, 12 substeps | same end position within 5 % over a 10 s drive over bumps |
| Same input twice | bit-identical |
| Benchmark | budget above, 0 bytes allocated; `TreadContact.Evaluate` target 1.2 microseconds per call on AlexPC, the test fails above 2.5 (best of 6 rounds) |
| Obstacle benchmark | `WheelContact.Find` on a hull of 32 vertices, touching: target 1.5 microseconds per call on AlexPC, the test fails above 3 (best of 8 rounds) |
