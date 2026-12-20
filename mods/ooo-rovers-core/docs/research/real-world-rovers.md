---
type: Research
title: Real-world rovers, wheels, suspension, motors and soils
description: Sourced dimensions, masses, geometry, finishes, motor data and soil parameters for modelling and simulating realistic rover parts.
tags: [research, rover, wheel, suspension, motor, terramechanics, reference, ooo-rovers-core]
generated: { by: claude-code, at: 2026-12-15T23:30:00Z }
status: stable
---

# How to read this page

- Every number links to its source. Units are SI; imperial sources were converted by us.
- **[E]** is our estimate, not a published value.
- **[M]** is our measurement, from a NASA 3D model or a reference photo. Good to about 2 percent for models and 5 percent
  for photos.
- Pictures are in [art/reference](../../../ooo-rovers/art/reference/SOURCES.md).
- Section 7 lists the places where sources disagree and what we could not find.

# 1. Rovers compared

## 1.1 Vehicle

| Rover | Mass, kg | Wheels | Wheelbase x track, m | Clearance, m | Top speed | Obstacle | Tilt | Power |
|---|---|---|---|---|---|---|---|---|
| Apollo LRV | 210 empty, 490 payload ([NSSDC][nssdc]); 689 gross in the simulation data ([UMD][umdlrv]) | 4 | 2.29 ([TR R-401][r401]) x 1.83 ([Sourcebook][lsb]) | 0.356 loaded, 0.432 empty ([TR R-401][r401]) | 9 to 13 km/h normal ([TR R-401][r401]); design 16 ([X-64623][x64623]) | step 0.30 m, crevasse 0.70 m ([TR R-401][r401]) | static stability about 50 deg roll, 55 pitch ([UMD][umdlrv]); climbs 19 to 23 deg ([Sourcebook][lsb]) | 2 AgZn batteries, 36 V, 64 kg, 240 A h together ([X-64623][x64623]) |
| Sojourner | 10.5 to 11.5 ([Rankin][rankin]) | 6 | body 0.68 x 0.48 ([ICES][ices]) | 0.17 ([ICES][ices]) | about 1 cm/s ([ICES][ices]) | about 1 wheel diameter [E] | 45 deg ([ICES][ices]) | solar and battery |
| Spirit, Opportunity (MER) | 185 ([Rankin][rankin]) | 6 | 1.25 x 1.0, "roughly" ([Biesiadecki][biesi]) | 0.30; 0.60 to the solar panel ([Biesiadecki][biesi]) | 5 cm/s; 3.75 commanded ([Biesiadecki][biesi]) | 0.25 m ([Lindemann][lind]) | 45 deg static ([Biesiadecki][biesi]) | 140 W solar ([Lindemann][lind]) |
| Curiosity (MSL) | 899 ([Rankin][rankin]) | 6 | 2.26 x 2.12, middle wheels 2.38 [M] | 0.60 ([Wikipedia][wikicur]) | 4.2 cm/s ([JPL mobility][trend]) | about 0.65 m ([Wikipedia][wikicur]) | 50 deg design, 30 deg flight limit ([Wikipedia][wikicur], [JPL mobility][trend]) | about 110 W radioisotope plus battery |
| Perseverance (M2020) | 1,025 ([NASA][m2020]) | 6 | 2.26 x 2.13, middle wheels 2.37 [M] | about 0.60 [E] | 4.2 cm/s, 152 m/h ([NASA][m2020]) | 0.40 m ([NASA][m2020]) | 45 deg design, 30 deg limit ([NASA][m2020]) | 110 W radioisotope; under 200 W to drive ([NASA][m2020]) |
| VIPER | 450 ([PSJ 2025][viper]) | 4 | about 1.0 x 1.3 ([PSJ 2025][viper]) | adjustable, 0.36 m suspension stroke ([PSJ 2025][viper]) | 20 cm/s; 10 prospecting ([PSJ 2025][viper]) | 0.2 to 0.3 m [E] | 15 deg slope at 40 percent slip or less ([PSJ 2025][viper]) | solar and battery |
| Lunokhod 1 | 756 ([Sourcebook][lsb]) | 8 | 1.7 x 1.0 ([Sourcebook][lsb]) | not found | 1 to 2 km/h [E] | not found | not found | solar and battery |
| Space Exploration Vehicle (SEV) | 3,000 plus 1,000 payload ([NASA][sev]) | 12, in 6 pairs | 3.96 long, 4.48 overall ([NASA][sev]) | active height | 10 km/h ([NASA][sev]) | not found | not found | battery |
| Artemis LTV, requirement | payload 800 crewed (550 crew, 250 cargo), 1,600 uncrewed ([Jatan][ltv]) | 4 or 6 | not set | not set | 15 km/h, one early bidder (Aviation Week, not re-checked) | not found | 20 deg slopes ([Jatan][ltv]) | battery and solar, 20 km per charge, survives a 150 h night ([Jatan][ltv]) |
| Trophy truck, 6100 class | 2,270 to 2,450 ([Mason][mason]) | 4 | 3.18 x 2.34 ([Mason][mason]) | about 0.45 [E] | over 200 km/h [E] | travel 0.61 front, 0.74 rear ([Mason][mason]) | n/a | V8 |
| NASA HERC student rover | under 59 earns full points; over 95 earns none (handbook) | 4 usual | width 1.52 max (handbook) | 0.305 to the pilot's lowest limb (handbook) | about 24 km/h best ([NASA][herc]) | boulders 0.08 to 0.30 m, butte 1.52 m high at 20 deg (handbook) | safe at 30 deg all ways (handbook) | two people |

"Handbook" is NASA's HERC 2026 handbook, the PDF the owner supplied (no link here). Its remote-controlled class is
27 kg at most and 8 km/h at most. Its course is a good ready-made **test track**: pea gravel 0.15 m deep, beach sand 0.15 to
0.20 m deep as fake regolith, crevasses 0.10 to 0.18 m deep and 25 to 100 mm wide, craters 0.61 m across and 0.20 m high, a ravine
0.61 m deep and 2.4 m wide, and a 20 deg side slope 6.4 m long.

Crew size matters for proportions: LRV seats are side by side over the axle midpoint, weight split 48.4 front to 51.6 rear
([UMD][umdlrv]).

## 1.2 Wheels

| Wheel | Diameter x width, mm | Mass, kg | Skin, mm | Grousers | Material |
|---|---|---|---|---|---|
| LRV | 818 x 229 ([UMD][umdlrv]) | 5.4 bare ([TR R-401][r401]); 10.9 with drive ([UMD][umdlrv]) | mesh of about 0.8 mm wire ([NASA][wheelsnasa]) | flat chevron straps, 50 percent cover ([TR R-401][r401]) | zinc-coated steel wire, titanium straps and bump stop, aluminium hub ([TR R-401][r401]) |
| Sojourner | 130 to 140 x 60 to 79 ([Lindemann][lind], [Rankin][rankin]) | 0.2 to 0.3 [E] | 0.2 ([Rankin][rankin]) | 34 rows of cleats ([Rankin][rankin]) | stainless steel |
| MER | 262 centre, 232 at the edge x 160 ([Lindemann][lind]) | about 1 [E] | 3.25 ([Rankin][rankin]) | 25 straight ([Rankin][rankin]), 4 to 6 mm high [E] | one piece of aluminium, foam-filled spokes ([SpaceNews][foam]) |
| Curiosity | 500 x 400 ([Rankin][rankin]) | 3 to 4 [E] | 0.75 ([Rankin][rankin]) | 19 chevrons ([Rankin][rankin]) plus 8 straight bars [M]; 7.5 mm high ([JPL][tread]) | machined aluminium, black; 6 titanium flexures ([Rankin][rankin]) |
| Perseverance | 526 x 336 ([JPL][pwheel], [Rankin][rankin]) | 6 to 7 [E] | 1.65 ([Rankin][rankin]) | 48, gently curved ([NASA][m2020]); about 10 mm high [M] | machined aluminium, titanium spokes ([JPL][pwheel]) |
| VIPER | 500 to the grouser tip x 200 ([PSJ 2025][viper]) | 3 to 5 [E] | about 1 [E] | 24, crowned, 26 mm high ([PSJ 2025][viper]) | sheet aluminium, stainless steel spokes ([PSJ 2025][viper]) |
| Lunokhod | 510 x 200 ([Sourcebook][lsb]) | not found | rigid rim with mesh ([Sourcebook][lsb]) | cleats | steel and mesh |
| Spring tire for Mars | 550 to 565 x 158 to 168 ([NTRS][smatire]) | not found | coil mesh | none, or bolted straps | nickel-titanium wire |
| SEV | about 990 x 300 ([NASA][sev], text garbled) | not found | rubber tyre on the demonstrator | tread | rubber on the demonstrator |
| JPL ERNEST test rover | 340 x 130 ([ERNEST][ernest]) | not found | stiffness 20 kN/m, damping 20 kg/s ([ERNEST][ernest]) | yes | flexible |
| Trophy truck | about 1,000 ([Mason][mason]) x 320 [E] | 45 to 55 with rim [E] | n/a | knobs 10 to 15 mm [E] | rubber |

Mass estimates come from skin area x thickness x 2,800 kg/m3, plus grousers, hub and spokes. Curiosity's skin alone is 1.3 kg and
Perseverance's 2.6 kg.

**Ground pressure** (load over a nominal contact patch): Sojourner 1.6 kPa, MER 6.3, Curiosity 6.6 ([Lindemann][lind]); LRV 3.0,
Lunokhod 3.0 ([UMD mobility][umdmob]). Design rule: under about 3 kPa on the Moon, under about 7 kPa on Mars.

**Grouser spacing rule**: on a 114 mm wheel at 20 percent slip, pull stops improving past 24 grousers of 13 mm, 29 of 10 mm or 42 of
6 mm ([Skonieczny][skon]). Taller grousers need fewer of them.

## 1.3 Drive, steering and suspension

| Rover | Drive motor and gear | Wheel torque and speed | Steering | Suspension |
|---|---|---|---|---|
| LRV | 36 V brushed DC, 0.25 hp (186 W), 80:1 harmonic drive, one per wheel ([NSSDC][nssdc]); motor 2.7 kg, gear 0.7 kg ([X-64623][x64623]) | 5.8 N m at 116 rpm cruise; 20 at 60; 52 at 25; 106 peak near stall ([X-64623][x64623]) | Ackermann front and rear, outer 22 deg, inner 53 deg, 5.5 s lock to lock, 3.05 m radius ([TR R-401][r401]); 0.1 hp motors ([NSSDC][nssdc]) | double wishbone, torsion bars, one damper ([TR R-401][r401]) |
| MER | brushed, Maxon RE25 class (trade press, not re-checked) | supplies up to 333 N at the rim ([Lindemann 2005][mersusp]) | 4 corner wheels; turns in place at 2.1 deg/s ([Biesiadecki][biesi]) | rocker-bogie, internal differential ([Lindemann 2005][mersusp]) |
| Curiosity | brushless DC, 4-stage planetary 1024:1, brake, encoder ([JPL mobility][trend]) | up to 1,000 N m at 10 A; limited to about 5 A in use; 0.168 rad/s ([JPL mobility][trend]) | same actuator on 4 corners | rocker-bogie, external beam |
| VIPER | brushless DC, 3-stage planetary ([PSJ 2025][viper]) | not found | all 4 wheels, +/-50 deg, harmonic drive ([PSJ 2025][viper]) | active four-bar, 360 mm stroke, torque sensor +/-297 N m ([PSJ 2025][viper]) |
| SEV | electric | not found | 360 deg on every module ([NASA][sev]) | active ([NASA][sev]) |

LRV system efficiency peaks near 56 percent, and speed falls from 11.3 to about 7.5 km/h between level ground and a 12 deg slope
([UMD][umdlrv]). Energy use on the Moon was 35 to 56 W h/km ([Sourcebook][lsb]).

# 2. Suspension geometry

## 2.1 Rocker-bogie

Measured from NASA's [3D models][n3d]. The drawing
[perseverance-suspension-drawing.jpg](../../art/reference/rocker-bogie/perseverance-suspension-drawing.jpg) shows every point.
F, M and R are the front, middle and rear wheel centres, D the rocker (differential) pivot, B the bogie pivot. x runs aft from F,
z up from the axle plane, on flat ground.

| Quantity [M] | Curiosity, m | Perseverance, m | Ratio to wheelbase |
|---|---|---|---|
| Wheelbase F to R | 2.257 | 2.260 | 1 |
| F to M, M to R | 1.182, 1.075 | 1.185, 1.075 | 0.524, 0.476 |
| D position x, z | 0.879, 0.642 | 0.881, 0.661 | 0.389, 0.284 |
| B position x, z | 1.633, 0.400 | 1.632, 0.401 | 0.723, 0.177 |
| Straight length D to F | 1.089 | 1.101 | 0.483 |
| Straight length D to B | 0.792 | 0.794 | 0.351 |
| Straight length B to M | 0.603 | 0.601 | 0.267 |
| Straight length B to R | 0.741 | 0.744 | 0.328 |
| Track, corner and middle wheels | 2.12, 2.38 | 2.125, 2.37 | 0.94, 1.05 |
| Tube diameter | about 0.09 to 0.10 | about 0.09 to 0.10 | 0.042 |

How it is built:

- **The long rocker leg points forward** and carries one wheel. The short leg points aft and carries the bogie with two wheels.
- The visible tubes do **not** run along the straight lines. The front tube slopes down gently from D to a steering housing above the
  wheel; the wheel hangs below on a strut. The middle wheel has no steering and its tube runs straight down to the hub.
- **Steering modules** at four corners: a vertical actuator cylinder, a flat ring housing, then a gooseneck strut that curves
  inboard and down to the hub. The steering axis passes through the wheel centre.
- The **middle wheels sit about 0.12 m further out** per side than the corner wheels, so they clear the bogie.
- **External differential**: a beam across the deck, about 1.26 m between link pins, 1.32 m overall, pivoted at the centre about 0.36 m
  aft of D and 0.29 m above it. Each rocker hub has a crank arm 0.24 to 0.27 m tall. A rod of about 0.36 to 0.40 m joins crank and beam.
  One rocker goes nose up as the other goes nose down, and the body takes the mean angle.
- **Internal differential** (MER): the same function inside the body, so only the two output shafts show. MER's rocker arms are
  tapered titanium box beams welded from two channels, 1 mm wall, 30 x 30 mm at the base; the deployment actuator is 80 mm across and
  100 mm long; wheels sit 12 cm outboard of the arm ([Lindemann 2005][mersusp]).

Angles for limits: the largest seen on Curiosity were 21.3 deg at the bogie, 9.4 deg at the differential, and about 25 deg of tilt, with a
30 deg tilt limit ([JPL mobility][trend]). Suggested hard stops for a part: bogie +/-45 deg, rocker +/-25 deg **[E]**.

No springs or dampers: the only compliance is in the wheel flexures and tubes. Use stiff joints with friction, not a soft spring.

## 2.2 LRV double wishbone

| Item | Value |
|---|---|
| Layout | two parallel triangular arms per wheel, wide at the chassis and meeting at the drive unit ([TR R-401][r401]) |
| Springs | upper and lower torsion bars along the chassis at the arm roots ([UMD][umdlrv]) |
| Damper | one telescopic unit from chassis to the outer end of the upper arm; force goes with speed squared ([TR R-401][r401]) |
| Wheel rate | 2,450 N/m (14 lb/in) over 0 to 229 mm of travel; 87.6 kN/m beyond ([UMD][umdlrv]) |
| Damping | 828 N s2/m2, velocity squared ([UMD][umdlrv]) |
| Sideways rate | 744 kN/m ([UMD][umdlrv]) |
| Unsprung mass | 10.9 kg per corner; wheel inertia 2.98 kg m2 ([UMD][umdlrv]) |
| Wheel radial stiffness | 5.84 kN/m to 38 mm, 9.92 to 76 mm, then 106.5 kN/m on the bump stop ([UMD][umdlrv]) |
| Wheel damping | 36.5 N s/m ([UMD][umdlrv]) |
| Stowage | arms rotate 135 deg so the wheels fold over the deck ([TR R-401][r401]) |

Photo measurements **[M]** from
[lrv-suspension-inboard-museum.jpg](../../art/reference/lrv-suspension/lrv-suspension-inboard-museum.jpg): the arm root is about 0.9 wheel
diameters wide, arm tubes are about 4 percent of the wheel diameter (30 to 35 mm), the damper body about 8 percent (65 mm). A thin
pivot bar joins the two roots.

Natural frequency check: 2,450 N/m under about 160 kg per corner is 0.62 Hz. That is very soft; a static lunar corner load of
260 N deflects it 0.11 m. The same springs on Earth would need about 0.64 m, far past the 0.229 m
of travel, so springs tuned for the Moon bottom out on Earth.

## 2.3 Long-travel off-road

- **Front, double A-arm**: 610 mm of wheel travel on a 2.34 m track ([Mason][mason]). Lower arm length about 0.35 to 0.40 of the track per
  side, upper arm 0.75 to 0.85 of the lower, arms level at 45 percent of travel **[E]**.
- **Shocks**: front 2.5 in coil-over plus 3.5 in bypass; rear 2.5 in coil-over, 4.0 in bypass and 2.5 in bump stop ([Mason][mason]). Model both
  side by side: a coil-over with one or two stacked springs, and a bare tube with small external bypass pipes.
- **Rear, 4-link with live axle**: 737 mm of travel ([Mason][mason]). Lower links about 0.4 of the wheelbase **[E]**.
- **Trailing arm**: one boxed arm per side, pivot ahead of the wheel, length 0.25 to 0.35 of the wheelbase, shock mounted at 0.6 to 0.8 of the arm
  length **[E]**. Shock travel is then 0.6 to 0.8 of wheel travel. See
  [vw-twin-trailing-arm-axle.jpg](../../art/reference/long-travel/vw-twin-trailing-arm-axle.jpg) for the older twin-arm form with
  transverse torsion tubes.
- **Ride frequency** 1.0 to 1.5 Hz, damping ratio 0.3 in bump and 0.6 in rebound, droop 40 percent of travel **[E]**.

## 2.4 VIPER active four-bar

Each corner has three motors: drive, steer and suspension. The suspension actuator swings a four-bar with a 360 mm stroke, so the
wheel stays upright as the body lifts ([PSJ 2025][viper]).

# 3. Wheel construction

R is the radius to the grouser tip.

## 3.1 LRV wire mesh

- Torus of hand-woven zinc-coated spring steel wire, about 0.8 mm ([NASA][wheelsnasa]). Model as an open diamond weave with an opacity map; cell size about
  3 to 5 mm **[E]**. Wires are crimped where they cross.
- **Tread**: flat titanium straps with round ends, riveted through the mesh in a chevron, covering half the surface
  ([TR R-401][r401]). The V points along the centre line. One rivet and washer at each end and one in the middle.
- **Inner frame (bump stop)**: 648 mm across ([UMD][umdlrv]), 0.79 R. It has 20 hoops per side **[M]**, each a flat band arching from the rim
  to the ring.
- **Rim and disc**: bare spun aluminium, 0.57 R **[M]**, two rows of small rivets at the rim. White hub cap, about 0.14 R, with 8
  fasteners. Flight unit 1 has a pale band with black tape across the disc.
- Loaded shape: the mesh flattens about 45 mm under nominal load ([NASA TM-2009-215798][wheelhist]); the bump stop touches at 83 mm, 600 N
  ([UMD][umdlrv]).
- **Fender**: glossy amber-brown fibreglass with rolled beads and dome rivets, sometimes painted white on top.

## 3.2 Curiosity

- Thin aluminium cylinder, slightly crowned, with a turned-in vertical lip at each edge. A stiffening ring sits inside, two thirds of the width from
  the inboard edge ([Rankin][rankin]).
- **Angular layout [M]**, from [curiosity-wheel-mockup-side.jpg](../../art/reference/curiosity-wheel/curiosity-wheel-mockup-side.jpg):
  24 pitches of 15 deg. 19 chevrons fill 285 deg. The rest is the odometry zone with 8 straight bars in four pitches.
- **Chevron**: four oblique bars zigzag across the width, 7.5 mm high ([JPL][tread]), 1.5 to 2 mm thick at the top with a fillet **[E]**. Short bars are broken, not one
  line: see the tread photo.
- **Odometry holes**: three rows, 25 deg apart **[M]**, each between two straight bars. Read across the width they spell J `.---`,
  P `.--.`, L `.-..`. A square hole is a dot, and a hole about twice as long is a dash. Four holes per row, corners rounded.
- **Spokes**: 6 titanium flexures **[M]**, each a flat band that leaves the hub, curls through almost a half circle, then runs along the
  stiffening ring to the next spoke. Hub plate 0.34 R, 12 socket-head bolts for the spokes and 6 for the drive.

## 3.3 Perseverance

- Larger and narrower, skin twice as thick, 48 grousers with a shallow S curve: each crosses the width almost straight, with a sideways
  shift of about one pitch **[E]**. Crown drops about 1.5 percent of R at the edges **[M]**.
- 6 curved titanium spokes, wider than Curiosity's, brushed finish. Hub plate 0.36 to 0.38 R with radial milled pockets and 6
  centre bolts **[M]**. No Morse holes.
- NASA's printable 5 inch wheel has 42 grousers, not 48, and a grouser height of 3.8 percent of R **[M]**. Use 48.

## 3.4 MER

- Strongly crowned drum, black, with 25 thin straight bars ([Rankin][rankin]).
- Outboard face: bright machined aluminium with **8 spiral flexures [M]** cut from the same billet. Amber-orange Solimide foam fills the
  gaps and keeps stones out ([SpaceNews][foam]). Hub plate has 12 round holes **[M]** and a centre cap.

## 3.5 VIPER

- Two sheet-metal rims with rows of punched lightening holes, joined by 24 bent plates that form skin and grousers.
- Thin round steel spokes in crossed pairs, ending in small clevises at a hub of about 0.25 R **[M]**. Test units are gold-tone or bare aluminium.

## 3.6 Spring tire

- Several hundred coiled wires, each threaded through its neighbours to make a torus ([NASA][wheelsnasa]). In a photo it looks like dense chain mail
  in rows across the tread. Coil diameter about 8 to 12 mm, wire 1 to 2 mm **[E]**.
- Steel stretches 0.3 percent before it bends for good; nickel-titanium recovers from about 10 percent ([ASME][asme]), so the tire can fold to the rim and
  return.
- Rim is machined aluminium with ribs, 0.68 R **[M]**. Colour: nickel-titanium is bronze-brown to dark grey, steel is light grey.

## 3.7 PBR starting values

All **[E]**, set by eye from the reference photos. Albedo is linear-light sRGB hex; check under the game's light.

| Surface | Albedo | Metalness | Roughness | Notes |
|---|---|---|---|---|
| Black anodised aluminium (Mars wheels) | `#1C1C1E` | 0.3 | 0.45 | dielectric-like film; edges rub to bare metal |
| Bare machined aluminium | `#C9CACC` | 1.0 | 0.30 | fine turning lines, anisotropic if possible |
| Worn skin, sol 4963 | `#6F6C6A` | 0.8 | 0.50 | peened speckle, bright grouser tips |
| Brushed titanium spokes | `#A29C94` | 1.0 | 0.38 | slightly warm |
| Zinc-coated wire mesh | `#9A9C9E` | 1.0 | 0.45 | darker in the cavities |
| Nickel-titanium coil | `#5E5247` | 0.9 | 0.45 | bronze oxide |
| Amber Solimide foam | `#B5622A` | 0 | 0.95 | matte, fine pores |
| Fibreglass fender | `#8E4A1C` | 0 | 0.30 | weave just visible |
| White thermal paint | `#E6E4DC` | 0 | 0.70 | goes grey with dust |
| Kapton film, gold foil | `#C98A2B` | 0.8 | 0.20 | crinkled normal map |
| Amber cable wrap | `#B9812F` | 0.1 | 0.50 | white ties every 50 to 80 mm |
| Lunar dust | `#6B6863` | 0 | 1.0 | covers the lower half first |
| Mars dust | `#A9744A` | 0 | 1.0 | thin film, thick in corners |

**Wear order**: grouser tips go bright first, then scratches along the rolling direction, then dents between grousers, then tears that start at a
chevron corner. Three broken grousers mean about 60 percent of the wheel's life is gone ([JPL][tread]).

# 4. Motors, gears and fittings

| Unit | Torque | Power | Mass | Size |
|---|---|---|---|---|
| LRV drive, at the wheel | 106 N m peak ([X-64623][x64623]) | 186 W ([NSSDC][nssdc]) | 3.4 kg motor and gear ([X-64623][x64623]) | can about 130 x 300 mm [E] |
| Curiosity wheel or steering actuator | 1,000 N m ([JPL mobility][trend]) | about 170 W at most: 1,000 N m x 0.168 rad/s | 8 to 10 [E] | about 150 x 250 mm [E] |
| MWM 196 scooter and cart motor | 255 N m ([MWM][mwm]) | not recorded | about 24 ([MWM][mwm]) | 298 mm ([MWM][mwm]) |
| DeepDrive RM1250 | 1,250 N m ([DeepDrive][dd]) | 80 kW | 25 | not recorded |
| DeepDrive RM1500 | 1,500 N m ([DeepDrive][dd]) | 150 kW | 32 | 458 mm |
| DeepDrive IW2500 | 2,500 N m ([DeepDrive][dd]) | 220 kW | 34 | 432 mm |
| Elaphe, in a pickup | not recorded | 81 kW ([IEEE][ieee]) | about 39 ([IEEE][ieee]) | fits an 18 in rim [E] |

**Pull against weight** is the figure to keep realistic:

| Vehicle | Peak pull, all wheels | Weight where used | Ratio |
|---|---|---|---|
| LRV | 4 x 106 N m / 0.41 m = 1.03 kN | 689 kg on the Moon, 1.12 kN | 0.93 |
| Curiosity | 6 x 1,000 / 0.25 = 24 kN | 899 kg on Mars, 3.34 kN | 7.2 |
| One DeepDrive RM1250 per wheel on a 2 t truck | 4 x 1,250 / 0.45 = 11.1 kN | 19.6 kN on Earth | 0.57 |

Loose soil returns only 0.2 to 0.5 of the weight (section 6), so at low speed the soil limits all three, not the motor. Mars actuators are strong and
very slow; LRV motors are weak and quick.

**How they look**

- **LRV**: white-painted cylinder through the suspension upright, motor inboard, harmonic drive and cable-worked drum brake in the hub. Sealed, filled with dry
  nitrogen ([X-64623][x64623]). Two round military connectors with knurled rings and a braided flex conduit.
- **Harmonic drive**: three parts, a thin toothed cup, an oval bearing and a toothed ring. For a hub, a flat disc or short can about 0.2 to 0.3 R
  wide with a ring of small bolts **[E]**.
- **Mars actuators**: dark or bare metal stepped cylinder, narrower at the motor end, with flange bolts every 20 to 30 deg **[E]**. The cable is a
  flat amber bundle tied to the tube, with a service loop at each joint.
- **Earth in-wheel motor**: wide flat can that fills 0.6 to 0.8 of the rim, cast fins, two or three thick orange high-voltage cables **[E]**.
- **MLI blankets**: crinkled gold or silver film, taped edges, small round buttons or lacing every 100 to 150 mm **[E]**. Used on bodies and boxes, not
  on moving wheel parts. Silver foil on Perseverance's wheels in some photos is a shipping cover.
- **Fasteners**: small socket-head bolts (M4 to M6), close together, with red or white witness marks **[E]**.

# 5. Soil parameters

Pressure and sinkage: `p = (kc/b + kphi) z^n`, b the smaller contact side. Shear: `tau = (c + sigma tan phi)(1 - e^(-j/K))`.
kc is in N/m^(n+1), kphi in N/m^(n+2).

## 5.1 Recommended table

| Soil | n | kc | kphi | c, Pa | phi, deg | K, m | Density, kg/m3 | Source |
|---|---|---|---|---|---|---|---|---|
| Lunar regolith | 1.0 | 1,400 | 820,000 | 170 | 35 | 0.018 | 1,500 at 0 to 15 cm; 1,740 at 30 to 60 | [Sourcebook][lsb] |
| Mars drift, soft | 0.8 | 6,800 | 210,000 | 500 [E] | 30 | 0.025 [E] | 1,200 [E] | [UMD][umdterra]; phi from [Sullivan][sull] |
| Mars sandy loam | 1.0 | 28,000 | 7,600,000 | 1,000 [E] | 33 | 0.025 [E] | 1,400 [E] | [UMD][umdterra]; phi from [Sullivan][sull] |
| Mars simulant M90 | 1.3 | 572,100 | 4,915,300 | 2,000 | 35 | 0.0254 | 1,520 | [ERNEST][ernest] |
| Earth dry sand | 1.1 | 990 | 1,528,430 | 1,040 | 28 | 0.015 [E] | 1,600 | [UMD][umdterra] |
| Earth dry sand, second set | 1.9 | 10,300 | 5,309,400 | 1,200 | 33.3 | 0.015 | 1,600 | [ERNEST][ernest] |
| Sandy loam | 0.7 | 5,270 | 1,515,040 | 1,720 | 29 | 0.025 [E] | 1,500 [E] | [UMD][umdterra] |
| Clayey loam, firm field | 0.73 | 41,600 | 2,471,000 | 6,100 | 26.6 | 0.010 [E] | 1,600 [E] | [UMD][umdterra] |
| Lean clay, firm | 0.2 | 16,430 | 1,724,690 | 68,950 | 20 | 0.006 [E] | 1,800 [E] | [UMD][umdterra] |
| Compacted surface | 1.0 | 1,000,000 | 10,000,000 | 50,000 [E] | 35 [E] | 0.005 [E] | 2,000 [E] | [arXiv 2510.12169][arxsoil], authors' estimate |
| Loose snow | 1.6 | 4,370 | 196,720 | 1,030 | 19.7 | 0.04 [E] | 250 [E] | [UMD][umdterra] |

More sets, such as heavy clay, LETE sand and Swedish snow, are in the [UMD slides][umdterra].

**Lunar strength rises with depth** ([Sourcebook][lsb]), so a wheel that digs in meets firmer ground:

| Depth | Cohesion, kPa | Friction angle, deg |
|---|---|---|
| 0 to 15 cm | 0.52 | 42 |
| 0 to 30 cm | 0.90 | 46 |
| 30 to 60 cm | 3.0 | 54 |

The friction angle of 35 deg in the recommended row is the trafficability value; 42 deg is the geotechnical one. Mars trenches give 30 to 37 deg and 0 to 2 kPa
([Sullivan][sull]). Simulant GRC-1 is 1,760 kg/m3, 38.4 deg and no cohesion ([arXiv 2507.05643][grc1]).

## 5.2 Wheel equations

For a rigid wheel of load W, diameter D and width b ([Sourcebook][lsb], [UMD][umdterra]):

```text
z   = [ 3W / ((3-n)(kc + b kphi) sqrt(D)) ] ^ (2/(2n+1))     sinkage
L   = sqrt(D z - z^2)                                        contact length
H   = (b L c + W tan phi) [1 - K/(s L) (1 - e^(-s L/K))]     thrust at slip s
Rc  = (kc + b kphi) z^(n+1) / (n+1)                          compaction resistance
DP  = H - Rc                                                 drawbar pull
```

Three traps:

1. On firm soil z tends to zero, so L and the thrust also tend to zero. Real tyres have a contact patch. Set a floor on L, or use plain friction with
   mu 0.6 to 0.8 **[E]**.
2. These equations fit wheels over about 0.5 m. Below that they give too little pull, and leave out grouser thrust.
3. A flexible wheel has a longer patch. The LRV measured Rc/W was 0.016 ([Sourcebook][lsb]); the rigid formula gives 0.11 with the same soil.

Our evaluation of those equations, for unit tests (values computed by us, no grousers):

| Case | Soil | z, mm | Rc/W | DP/W at slip 0.1, 0.2, 0.3, 0.5 |
|---|---|---|---|---|
| LRV wheel 818 x 229 mm, 279 N | Lunar, recommended | 18.2 | 0.112 | 0.08, 0.21, 0.30, 0.40 |
| LRV wheel, 279 N | Lunar, c 520 Pa and phi 42 deg | 18.2 | 0.112 | 0.15, 0.32, 0.43, 0.57 |
| Curiosity wheel 500 x 400 mm, 556 N | Mars drift | 32.9 | 0.194 | -0.06, 0.03, 0.10, 0.20 |
| Curiosity wheel, 556 N | Earth dry sand | 20.7 | 0.153 | 0.01, 0.12, 0.19, 0.28 |

# 6. Validation targets

**Pull over weight against slip, LRV wheel in lunar simulant LSS1, 254 N load**, read by us from a figure in the [WES report][wes]:

| Slip | 0 | 0.05 | 0.10 | 0.20 | 0.30 | 0.50 | 0.75 |
|---|---|---|---|---|---|---|---|
| DP/W | -0.1 | 0.1 | 0.2 | 0.33 | 0.40 | 0.45 | 0.55 |

Torque over (W r) was about 0.35 at 20 percent slip and 0.45 at 50. Pull rises fast up to 15 to 25 percent slip, then flattens.

**Tread choice, same soil, 20 percent slip** ([NASA TM-2009-215798][wheelhist]):

| Tread | None | 50 % chevron | 75 % chevron | Full rubber | Rubber with grousers |
|---|---|---|---|---|---|
| DP/W | 0.22 | 0.33 | 0.21 | 0.02 | 0.11 |

**Slip against slope, VIPER-type wheel (24 grousers of 25 mm) in GRC-1 simulant**, read by us from a figure in [arXiv 2507.05643][grc1]:

| Slope, deg | 0 | 5 | 10 | 15 | 20 | 25 |
|---|---|---|---|---|---|---|
| Slip | 0.03 | 0.05 | 0.13 | 0.43 | 0.75 | 0.88 |

**Single checks**

| Check | Expected |
|---|---|
| LRV on level mare | 2 to 3 percent slip ([Sourcebook][lsb]) |
| LRV on a 25 deg slope | 60 percent slip on average ([NASA TM-2009-215798][wheelhist]) |
| LRV sinkage | 1.5 cm front, 2.4 cm in the rear track, by calculation ([UMD][umdterra]) |
| LRV hard turn | skids above 5 km/h, does not tip ([TR R-401][r401]) |
| Curiosity on loose sand | moderate slip at 10 deg, digs in at 17 deg ([Heverly][hev]) |
| Curiosity on firm ground | 22 deg on smooth bedrock, up to 28 deg on some cohesive soil ([Heverly][hev]) |
| ERNEST rover, dry sand | DP/W 0.20 to 0.25 at 0.3 to 0.5 slip ([ERNEST][ernest]) |
| LRV wheel under load | 280 N gives 44 mm; bump stop at 83 mm and 600 N; 2.67 kN gives 105 mm ([UMD][umdlrv]) |

A rule for players: in loose soil 15 deg is comfortable, 20 deg is hard, and 25 deg is the end.

# 7. Conflicts and gaps

- **Curiosity grousers**: JPL's wheel paper says 19 chevrons; NASA's press pages say 24. The mock-up shows why: 24 pitches of 15 deg, of which 19 carry
  chevrons and the rest is the odometry zone.
- **MER wheel width**: 16 cm ([Lindemann][lind]) or 21.5 cm ([Rankin][rankin]). Photos support 16 to 17 cm. Use 16.
- **LRV payload and mass**: 210, 218 and 227 kg empty, and 689 to 726 kg loaded, depending on source and mission. Use 210 and 700.
- **LRV peak torque**: 106 N m in both sources, at 3 rpm in one ([X-64623][x64623]) and near 30 rpm in the other ([UMD][umdlrv]). Take the lower speed as the safe value.
- **Soils**: published friction angles and moduli for "the same" soil differ by a factor of two or more. Tune to section 6, not to the table.
- **Not found**: published wheel mass for any Mars rover, Perseverance grouser height, VIPER wheel torque, shear modulus K for most Earth soils, and
  measured values for a compacted dirt road.

[nssdc]: https://nssdc.gsfc.nasa.gov/planetary/lunar/apollo_lrv.html
[umdlrv]: https://spacecraft.ssl.umd.edu/academics/788XF24/788XF24L06.LRVx.pdf
[umdterra]: https://spacecraft.ssl.umd.edu/academics/788XF24/788XF24L07.terramechanics1.pdf
[umdmob]: https://spacecraft.ssl.umd.edu/academics/788XF24/788XF24L09.lunar_mobilityx.pdf
[r401]: https://ntrs.nasa.gov/citations/19730008090
[x64623]: https://ntrs.nasa.gov/citations/19720004516
[wheelhist]: https://ntrs.nasa.gov/citations/20100000019
[wes]: https://ntrs.nasa.gov/citations/19720021195
[lsb]: https://www.lpi.usra.edu/publications/books/lunar_sourcebook/pdf/Chapter09.pdf
[rankin]: https://www-robotics.jpl.nasa.gov/media/documents/fmwi-rankin-2022-0225-final.pdf
[trend]: https://www-robotics.jpl.nasa.gov/media/documents/2020-mobility-trending.pdf
[ices]: https://www-robotics.jpl.nasa.gov/media/documents/ICESpaper.pdf
[biesi]: https://www-robotics.jpl.nasa.gov/media/documents/biesiadecki_driving05.pdf
[lind]: https://kiss.caltech.edu/workshops/xTerra/presentations1/lindemann.pdf
[mersusp]: https://ntrs.nasa.gov/citations/20040084284
[foam]: https://spacenews.com/?p=38389
[wikicur]: https://en.wikipedia.org/wiki/Curiosity_(rover)
[m2020]: https://science.nasa.gov/mission/mars-2020-perseverance/rover-components/
[pwheel]: https://www.jpl.nasa.gov/news/nasas-perseverance-mars-rover-gets-its-wheels-and-air-brakes/
[tread]: https://www.jpl.nasa.gov/news/breaks-observed-in-rover-wheel-treads/
[viper]: https://aschepelmann.github.io/papers/PSJ2025.pdf
[sev]: https://www.nasa.gov/wp-content/uploads/2015/08/464826main_sev_factsheet_508.pdf
[ltv]: https://jatan.space/what-we-know-about-artemis-ltv/
[mason]: https://masonmotorsports.com/6100-spec-truck/
[herc]: https://www.nasa.gov/centers-and-facilities/marshall/anatomy-of-a-rover-the-mechanics-of-a-winning-student-vehicle-design/
[wheelsnasa]: https://www3.nasa.gov/specials/wheels
[smatire]: https://ntrs.nasa.gov/citations/20230009408
[asme]: https://asme.org/Topics-Resources/Content/NASAs-Alien-Tire
[ernest]: https://arxiv.org/pdf/2606.06790
[skon]: https://publications.ri.cmu.edu/storage/publications/pub_files/2012/10/SkoniecznyIROS2012.pdf
[n3d]: https://github.com/nasa/NASA-3D-Resources
[mwm]: https://www.mwmotors.cz/
[dd]: https://www.deepdrive.tech/
[ieee]: https://spectrum.ieee.org/hub-motor
[sull]: https://doi.org/10.1029/2010JE003625
[grc1]: https://arxiv.org/pdf/2507.05643
[hev]: https://doi.org/10.1002/rob.21481
[arxsoil]: https://arxiv.org/pdf/2510.12169
