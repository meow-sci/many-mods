---
type: Design
title: Parts, nodes and tuning
description: The four kitten nodes, the foot rocket and tummy tank made from stock meshes, the TWR and burn-time table per body, why the kitten flies stably and which knobs change it.
tags: [design, parts, tuning, physics, spacecat-spiff]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T17:00:00Z }
status: stable
---

# Frame

Body-local frame of an EVA kitten (the `KittenBackPackPart` root): feet at the origin, **-Z up** (towards the head),
+X forward, +Y right. A connector points out along its own +X; mating turns the other part's connector half a turn
about Z, as the editor's stack snap does. Skeleton heights used: toes -0.022, ankle -0.082 (Y +-0.108), hip -0.189,
chest -0.431, neck -0.496, top of head about -1.06.

# Nodes (`SpiffLayout.Anchors`, saved by index: append only)

| Node | Position (m) | Points | Radius | Default part |
|---|---|---|---|---|
| Neck | (0, 0, -0.50) | up (-Z), into the head | 0.05 | none (room for a second hidden tank) |
| Torso | (0.02, 0, -0.33) | back (-X), towards the spine | 0.08 | tummy tank |
| LeftFoot | (0, -0.108, -0.06) | down (+Z) | 0.05 | foot rocket |
| RightFoot | (0, +0.108, -0.06) | down (+Z) | 0.05 | foot rocket |

All carry `BulkFluid`. Nodes are saved by index, so a later version only ever appends ([saves](saves.md)).

# Parts (`assets/SpacecatSpiff.xml`, editor tag "Spacecat Spiff")

**Foot rocket** `SpacecatSpiff_Prefab_FootRocket`: the VTR-10's compact vacuum bell (CorePropulsionA mesh,
material and convex collider) as the subpart `SpacecatSpiff_Subpart_FootBell`, placed at 6 % scale so it is about
5 cm long and hides in the heel. A pressure-fed MMH/NTO rocket (mixture 1.6, 50 bar, area ratio 4,
`MinimumThrottle` 0.2) with an authored exit diameter of 0.74 m, which the 6 % subpart scale makes 0.0444 m:
**2953 N at sea level, 3110 N in vacuum** at part scale 1 (Isp 266 / 280 s; computed with the game's rocket model,
see `SpiffLayout.EngineThrust*`). Gimbal +-4 degrees on both axes at 40 deg/s. Fed from its `Top` connector; 1.5 kg.
Plume `EngineACompact`, stock engine sound, and a smoke trail of its own, `SpacecatSpiffTrail`: the stock SRB
trail (`DefaultPlumeTrail`: white, density 1, 400 m end radius, 420 s) scaled to a kitten, 10 m end radius (about
20 m across) and 180 s. The game emits a trail only while the nozzle fires, so it follows throttle and shutdown.
Seen in game on 6067 (2026-12-11, Earth, harness profile `low`): a dense white column under a climbing kitten that
stays narrow (about kitten width near the feet, widening slowly), still standing after shutdown; 30 fps held, no log
lines.

**Tummy tank** `SpacecatSpiff_Prefab_TummyTank`: a spherical aluminium (2014) tank, outer radius 0.21 m, 4 mm wall,
`RoleAffinity` Engine, centred on its `Mount` connector: about **42 kg MMH/NTO** and a 6 kg shell. The game fills it
with the mix of the nearest consumer (the rockets). Its picture is the stock quarter-WA radial tank at half size
(7.5 cm radius), well inside the chest; the physical sphere is bigger than the picture so the fuel fits. Small
sphere collider (6 cm). The MMU's own propellant has `RoleAffinity` Thruster and feeds only the backpack RCS.

**Engine size per body**: `SpiffFitting` scales the rocket parts (thrust goes with scale squared) so full throttle
gives TWR 3 on the parent body's surface, `s = sqrt(3 m g / (2 T))`, clamped to [0.3, 1.25] (sea-level thrust where
the body has an atmosphere, vacuum thrust otherwise). `spiff.tune engineScale` overrides it for testing.

# TWR table

`python3 tools/twr.py` (kitten with a full MMU 170 kg, fitted 221 kg; Isp from the rocket model):

| Body | g (m/s^2) | Engine scale | TWR full | TWR min | Hover throttle | Full burn (s) | Hover burn (s) |
|---|---|---|---|---|---|---|---|
| Earth | 9.81 | 1.05 | 3.01 | 0.60 | 0.33 | 17 | 51 |
| Luna | 1.62 | 0.42 | 3.01 | 0.60 | 0.33 | 107 | 323 |
| Mars | 3.71 | 0.65 | 3.01 | 0.60 | 0.33 | 45 | 134 |
| Mercury | 3.70 | 0.63 | 3.01 | 0.60 | 0.33 | 47 | 142 |
| Ceres-sized | 0.28 | 0.30 | 9.03 | 1.81 | below min (0.11) | 207 | 1871 |

Vacuum delta-v with a full tank: about 580 m/s. Tuned for **Earth (9.81 m/s^2, sea level)**; on every body with
g above about 0.9 m/s^2 the throttle runs from TWR 0.6 to 3. These are computed numbers: `spiff.state` reports
the real mass, thrust and TWR, and `transmogrify.json` checks them in game.

# Why it flies stably

* **Balance.** Estimated centre of mass about Z -0.39 (kitten about -0.42, tank at -0.33), thrust from the heels at
  about Z 0: the thrust line is about 0.38 m below the centre of mass and passes through it when the gimbals are
  centred, so throttle alone makes no torque. Two rockets at Y +-0.108 are symmetric. `spiff.state` reports
  `centerOfMass`, `centerOfThrust` and `comAboveThrust`.
* **Thrust from below does not stabilise by itself** (the "pendulum rocket" fallacy): a tilted kitten keeps
  tilting unless something makes torque. Stability is active: the gimbals. The flight computer reports thrust
  vector control authority of about 3.4 / 8.6 / 10.2 rad/s^2 (roll / pitch / yaw axes) at full thrust, far more
  than the MMU RCS (about 2 / 3.9 / 1.7), so KSA assigns all three axes to the gimbals (thrust vector control wins
  an axis at 0.1 x RCS authority). Gimbals count only if their engine was active when the flight computer last
  read the vehicle configuration, so Ignite and Engines off re-read it.
* **Damping comes from the assist**: the flight computer stays in Auto and tracks Up (default) or holds the rate;
  see [stability assist](design-ux.md#stability-assist). The gimbal angle sets the authority and the stick feel.
* **Air slows an enabled kitten down but does not turn it** (`SpiffAeroPatches`). In stock aerodynamics the drag acts
  on the helmet, well above the tank and the centre of mass, so a climbing kitten is an arrow flying feathers first.
  That torque grows with the square of the speed and the gimbals' does not. With it, RATE (which only damps rotation)
  swung 60 deg in 3.5 s and 176 deg in 5.2 s at 45 % throttle, and Upright lost the kitten at about 100 m/s at full
  throttle. Holding the angle with the flight computer instead was tried and was not enough: a W tap at speed still
  flipped the kitten with the gimbals at their stop. The drag force stays stock. The cost: the air's spin damping goes
  too, so in Manual with the engines off a spin does not fade; in Auto the backpack jets stop it. Wings or fins added
  to the kitten do not steer it either.
* Gimbals count only while their engine is active; with the engines off there is RCS only.

# Tuning knobs

| Knob | Where | Effect |
|---|---|---|
| Gimbal `MaxAngleY/Z`, `MaxSlewRate` | XML, foot rocket | stick sensitivity and authority; smaller is gentler, too small and the assist cannot hold against a gust |
| `TargetMaxTwr`, `MinimumThrottle` | `SpiffLayout` + XML | throttle range (keep XML and code equal; `check-stage.py` checks) |
| Tank `OuterRadius` | XML | fuel and mass; update `SpiffFitting.FittedMassKg` and re-run `twr.py` |
| Exit diameter, `MaxPressure` | XML | thrust per scale; recompute `EngineThrust*` (and `check-stage.py`'s 0.0444 m) |
| `MinEngineScale`/`MaxEngineScale` | `SpiffLayout` | bodies where TWR 3 is still reachable; bell size |
| Node positions | `SpiffLayout.Anchors` | foot Z sets the lever arm and hides the bells; torso X/Z hides the tank and moves the centre of mass |
| Assist | window / `spiff.assist` | Hold, Upright or Off |
| Flight computer gains | stock Autopilot Settings (vessel HUD) | rate-hold response |

# Measured in game (KSA 6067, spiff-pod at the launch site)

`spiff.state` (`telemetry`, `parts`, `nozzles`, `tanks`, `flightComputer`) and `tests/game/scenarios/flight.json`:

| Quantity | Earth | Luna |
|---|---|---|
| Fitted mass, full | 212.8 kg (EVA kitten 160.9 kg) | 209.8 kg |
| Engine scale | 1.0305 | 0.4085 |
| Max thrust (model) | 6272 N | 1038 N |
| TWR full / minimum (20 % throttle) | 3.0 / 0.60 (measured thrust 6241 N and 989 N: 3.03 / 0.48 at 210 kg) | 3.04 / 0.61 |
| Hover throttle | 0.33 full, 0.30 at 190 kg (`propellantKg` counts the MMU's 98 kg, which only feeds RCS) | 0.33 |
| Centre of mass / thrust (Z) | -0.392 / +0.035 (thrust line 0.43 m below) | same |
| Upright hover | tilt 0.5 deg, rates under 0.2 deg/s | tilt 0.7 deg, rates under 0.01 deg/s, drift 0.04 m/s |
| W or A tapped 0.67 s (Upright) | about 26 deg at 44 to 51 deg/s peak; under 3.3 deg and 1.3 deg/s 3 s later | 7 to 8 deg at 14 deg/s; back in 1.2 s |
| W held 2 s (Upright) | 85 deg at 136 deg/s peak, 16.5 m/s sideways; back under 2 deg in 6 s | - |
| Ignition from a 14 to 27 deg lean | upright within about 1 s (peak 45 to 99 deg/s) | upright within 1 s |
| RATE (Hold), full throttle climb to about 115 m/s | 0.02 deg drift in 3 s; after a W tap to 29 deg, 0.02 deg in 3 s | - |
| RATE, engines off (backpack jets) | 0.02 to 0.3 deg drift in 2 s | - |
| RATE in orbit after using the jetpack | - | under 0.1 deg drift, no spin |
| Upright, full throttle climb | tilt under 0.5 deg to 114 m/s | - |

Gimbal stays at +-4 deg: Upright recovers from a 2 s full stick input, and a larger angle would only make the
stick touchier.
