---
type: Design
title: The launch complex
description: The architecture of the site - what stands where, how big, how it connects, what a player does there, and the interiors room by room.
tags: [launch-complex, design, architecture, ooo-launch-complex]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: stable
---

# Idea

One Way Works Spaceport is a place a kitten can walk through, from the reception desk to the flame trench. Four glass bubbles in the manner of
Seattle's Amazon Spheres overlap and join inside; the last is a 150 m egg, the assembly building (VAB), with an
opening a rocket rolls out of upright. A railway after Cape Canaveral's Integrate-Transfer-Launch complex carries the
rocket on its platform to the pad, and it launches from that platform. Alex's own layout is
`art/reference/complex/alex-layout-mockup-2.png` (the first one beside it lacked the two areas in the south); ours follows it, with the pad farther away.

All sizes live in [`layout.json`](../../complex/game/Content/layout.json), drawn by `art/complex/plan.py` into
`art/complex/site-plan.svg`. Site frame: metres, x east, y north, z up, origin on the ground under the pad's centre. **Kittens
are 1.15 m tall** (the game's capsule), so furniture is 0.65 of human size, doors are 1.8 m or more, risers 0.12 m.
Structures keep real size: the rockets are real size.

Repeated fittings, furniture and structural assemblies share render models and material maps. Broad curves keep smooth shading,
with hard edges on steel flanges and flat normals on the faceted glazing. The placement of floors, stairs and rail beds follows the
site layout and its collision geometry. See the [art guide](art.md) for authoring and render budgets.

# Playing from the launch complex HUD

The floating site button is visible at startup. **Mods → Launch Complex** toggles it. Drag it to where you
want it and click it to open or collapse the HUD. Drag the HUD's lower corner to grow the map and its labels. The action buttons grow
up to 120% of their standard size as the map grows. The filter icons remain at their standard size once the HUD reaches its normal scale. Both positions and the map scale are remembered across game restarts. The circular **i** button opens
a compact guide to arrival, native walking and boarding bindings, map controls, Quick Switch, building, the platform, cameras and Dish.
The guide offers Reset layout, also available in the Mods menu, and highlights its button until first opened. The line map is north-up and follows the site plan. A kitten outline switches
control and brings the main camera to that kitten
or the vehicle it is riding in. Car outlines do the same for rovers, an open-canopy outline identifies golf
carts, and a rocket identifies local conventional craft, including uncrewed craft. Click the icon/count at the
top of the map to show or hide each kind; the controlled actor's name stays visible. Hover a facility label to
see its full name and available actions, or hover a cart to see its occupied seats, charge and bay/parking status.
Markers in a busy parking bay spread out with short leaders to their actual positions.

**Spawn Kitten** lets you choose a named free kitten from the roster and then a destination grouped by facility.
The kittens already there stay available on the map. **Teleport** moves the currently controlled EVA kitten on the complex's celestial body
to those same destinations and is disabled while controlling a vehicle. **Build Rover** and **Build Rocket** open a compact
chooser for a blank craft, a native saved design or a ready-made rover. Rovers default to Jazzy Rover Proving Grounds and rockets default to VAB (Simon’s Shed), which targets the actual platform wherever it stands. LC-1
is available for both choices and Jazzy Rover Proving Grounds is available for rovers. Other game locations can be selected
inside the native editor. The editor opens horizontally for rovers and vertically for rockets; the rover setup window
can be opened with its forward direction arrow. After a launch, **Last Launched** offers direct control of that craft
until it is destroyed or the world changes, and returning to a local kitten after launch works as before. The platform controls show the
craft standing on the deck and let you take control, send the crawler to the VAB or LC-1, or brake it in place.
While the occupied deck overlaps Simon’s Shed, its readout advises rolling clear before launch.

**Dish** opens the Parkes controls beside the map. Aim by altitude and azimuth, choose **Stow** or **Track**,
or switch the observatory's night lights. **Cameras** opens individual live views of the complex. The previous and next chevrons step through the presets
from inside each window while you keep control of your vessel. **Site Controls** opens the console for the dish,
returning golf carts to their bays, moving a visitor and changing site options.

# Added to what was asked

* **Astronaut Hall**, a fourth bubble west of Mission Control, because the mockup has no place for the astronaut corps.
* Service tower, deluge water tower, four lightning towers, propellant spheres, floodlights, plaza, planters, signs.
* A railway gallery at platform height in the VAB, so kittens can step onto the platform there as at the pad.

# Levels

| z (m) | What |
|---|---|
| -0.15 | terrain, flattened by a decal |
| 0 | paths, plaza, roads |
| 0.6 | floors of all bubbles, top of rail; five steps of 0.12 m, and a ramp beside each flight for carts |
| 8.0 | platform deck, top of the pad, VAB gallery: one level, 0.3 m gaps |
| 14.6, 15.5, 16.4 | the three tiers of mission control |

# Bubbles

Frame, read off the photographs of Seattle (`amazon-spheres/`), in **two layers**:

* **Structure** uses white painted steel that looks like stretched bone. Conway's *gyro* turns the geodesic triangles
  into rounded pentagons. The arms swell into forks where the cells meet.
* **Glazing** sits 0.4 m outside the steel at the corners. The four domes share [large triangular panes](art.md#dome-glazing)
  with light grey bars and steel stars at the joints. Smaller panes follow the curves around openings. Each pane is flat
  and reflects a different piece of sky. Keep those separate face normals.

A concrete plinth ring with a bench and shrubs against it; entrances are low arches cut into the net with a white rim. Where two bubbles meet, an arched steel rib follows the
true intersection curve. Below 5 m it holds a wall with wide doorways; between VAB and Mission Control clear glass
above that, up to 49 m; the others stay open above the doorways.

| Bubble | Plan | Height | Faces |
|---|---|---|---|
| VAB | egg, 72 m at the floor, 80 m at its widest | 150 m | 8 degrees north of east, along the rail |
| Mission Control | sphere of 50 m radius, 97 m across the floor | 64 m | exactly the pad (14.75 degrees) |
| Science Center | sphere of 36 m radius | 45 m | east |
| Astronaut Hall | sphere of 32 m radius | 40 m | south |

# VAB

* **Opening** 30 m wide, 124 m high, a parabolic arch in a deep white steel portal, always open, stacked door leaves parked
  inside its head. Craft up to 112 m tall and 26 m wide pass.
* Rails flush with the floor, platform parked in the middle, gallery at deck height on three sides with stairs, hand rails.
* Work decks: pairs of grey steel shelves on the side walls at 24, 44, 64, 84 m, drawn back clear of the craft. Two bridge
  cranes under the crown. Tool cribs, rocket stages on cradles, an engine on a stand, scaffold, hazard lines, flags.
* **Design station** beside the south gallery stair, a desk with a big screen: here a kitten opens the vehicle editor.

# Mission Control

Enter from the east over the wide curved steps.

**McDEANS** stands on the outdoor plaza between the Mission Control approach and the cart bays. Its open back faces the
plaza, and the service side angles toward the entrance and carts. An overhead yellow and black marquee sits above the
stainless counter. Two weathered arrow boards on a post read QUALITY and SARDINES.

* **Atrium**: open to the crown. Terrazzo with an inlaid ring, a grand curved reception desk beneath the official rectangular One Way Works Spaceport
  sign, an inlaid FAREWELL floor seal, lounge groups, planter islands as in the Spheres, a probe model hanging from the steel, signs to each bubble.
* **Offices**: under the second floor at the back: a cube farm of about 36 cubicles in rows that follow the curve, two glass meeting rooms,
  coffee corner, copier, and the corridor through to the Astronaut Hall.
* **Stair**: on the left from the entrance, 4 m wide, along the dome's curve, up 14 m, with one landing half way.
* **Second floor**: a kidney-shaped deck that touches the dome nowhere, floating on seven arched box-section steel ribs springing
  from the ground floor; glass balustrades. Three tiers: two curved rows of computer consoles with chairs, then the
  viewing tier with a rail and theatre seats. All face the pad over the atrium with an unobstructed view.
* **Observation bay** above the entrance, facing LC-1. Three cells join into a single seven-sided opening in the white
  steel. A narrow border of framed triangles surrounds glass panels that meet edge to edge across the launch view.
  From the upper deck the pad, rocket and service tower are in view between the forks. The reception light sits on two
  arms above the emblem wall, clear of this sightline.
* **VAB gallery**: an arm of the deck along the north side to the glass wall: the craft on its platform stands 60 m away.

# Science Center

Clean room in the middle, a glass box 22 x 16 m under a small gantry crane with three builds in progress: a rover
on stands without wheels, a nearly finished rover, an open probe bus with a folded solar wing. Around it workbenches and
tool chests, an instrument lab with racks and fume hoods, a vacuum chamber, a test yard of red sand and rocks with a rover
wheel rig, a lecture corner, samples in show cases.

On the left as you enter, the Catman development benches overlook the test yard. Three open plinths present a
Chevron wheel, a long-travel suspension corner and a rover core. The wheel bench has a Scout wheel laid on its side
with a socket set and driver. The other bench has test leads running from a power supply to a tiny core. The exhibit
is scenery. The entrance, airlock and route to Mission Control keep their original walk surfaces.

# Astronaut Hall

Training below: centrifuge with a 7 m arm that turns, a round pool with a sunken module mock-up, capsule simulator, treadmills
and bikes, suit-up row with six suits. A half-moon upper floor: bunks, lockers, kitchen and long table, sofas,
a wall of crew portraits (paintings of ours, no real people).

# Railway and platform

Two standard-gauge tracks 14 m apart on one slab, as at the ITL, 345 m from the VAB to the pad in one gentle arc. The
**platform** is a steel table 24 x 22 m, deck at 8 m, on two rows of bogies over the two tracks, so it stands astride the flame
deflector. The flame hole in the middle is covered by a heavy open grate, so a craft of any size stands on it. 2 m/s, three minutes to
the pad; time compression works. Two small diesel locomotives sit side by side at the west end. A single 300 mm
`Daishi was here` tribute is drawn on locomotive 02's exterior service door, facing Admin when in the VAB.
It is discoverable from the trackside at kitten height and travels with the crawler.

# Pad

A concrete disc of 48 m radius, 8 m above the paths, with grass banks, the platform bay entering from the west to just past the
centre, and a cart ramp from the south. The **flame trench** runs east from the bay between 8 m walls, lined with firebrick;
a steel wedge deflector in the bay turns the flame into it. It lies at path level, so no hole in the terrain is needed. Service tower north of
the bay with stairs and swing arms held clear of the craft; scorched concrete, rails, nozzles, boxes, cable trays, blast-proof cameras.

Solid-motor exhaust entering the opening feeds one connected native plume trail down the deflector, east through the trench and into a horizontal loop beyond the outlet. Its native volumetric segments are anchored to the planet and use the firing motor's native trail template (normally 420 simulated seconds and a 400 m expansion radius), with the game's usual merging, wind and fade. The `FLAME TRENCH SMOKE` toggle in the spaceport Settings popup is enabled by default and remembers the player's choice. See the [effect design](../plans/flame-trench-smoke.md).

The southern cart ramp and its level asphalt landing form one solid. The landing ends on a straight, flush join with the deck.
The deck and grass banks have matching openings for the ramp so their surfaces and collision bodies do not overlap at the crest.

# Ground station

Right-click the full-size 64 m Parkes dish for Altitude, Azimuth, Stow, Track, and Lights. Altitude measures up from the
local horizon and the dish moves between 30° and 90°. Azimuth increases clockwise from north. The Lights switch controls
the observatory's night fixtures.
The observatory lights use the complex's independent night-light system. The red aviation beacon follows the telescope as it aims.
The ground station's perimeter fence has four open access points. The west entrance clears the entire paved approach, and the north, east and south openings lead directly to the surrounding terrain.

# Carts and paths

Asphalt paths 6 m wide after the mockup, kerbs level with the lawn where carts cross, 6 m street lamps on alternating sides with warm pools that just touch, the bubbles uplit from their rib feet, the far fields dark. Twenty-six marked parking bays with charging posts at the plaza, the Science
Center, the pad, the dish, the Astronaut Hall, the proving grounds and the engine test site. The three Astronaut Hall bays open toward the path, with chargers behind the bays on the grass and a roughly 0.30 m grass strip separating the parking apron from the road kerb. The plaza pavers continue out to the Mission Control and Science entrance aprons without the previous triangular grass cutouts. Three carts start at the plaza,
from left to right Hunter (Gulf-inspired blue and orange), Polaris (Martini-inspired stripes) and Banjo (Pink Pig-inspired pink
with dark dashed markings). The Plaza visit point is five metres behind the middle bay, facing the carts. Each cart has one centered seat on a
bench, an open front under the roof, lifted suspension, and round off-road tires. The kittenaut's name is on the left side.

# Rover proving grounds

South-west of the domes, 260 by 190 m, joined to the loop road by a spur. **The hills are real terrain**: a second decal with our own height map, so rover
wheels, soil, carts, kittens and craft need nothing special. Tracks after Alex's drawing (`layout.json` `proving`):

* **Main loop**: banked turns (8 to 15 degrees), two crests, a dip, a straight with whoops (a row of 0.3 m waves), a chicane between tyre stacks.
* **Link** climbs over the original 5 m hill on the marked climb.
* **Inner spur** runs through the original field of 230 solid boulders and ends at the summit flag. Five rock shapes span
  0.18–4.6 m. Four of the largest sit partly underground with low tops a rover can climb. The running lane has room to bypass them.
* **Outer spur**: skills lane: step blocks of 0.1, 0.2 and 0.3 m, a side slope, a see-saw-like ramp (fixed), slalom posts, a stop box.
* The southwest hill rises about 9 m with a steeper southwest face and gentler approaches on the other sides. The southeast
  impact crater has a 31 m raised rim, a depression about 3.6 m below grade, and a lower entry on the northwest rim.
* Ten strips of 140 additional rocks span roughly 40% of the hills' and crater's nominal footprints. Small partly buried rounded rocks form approachable
  shoulders, and broad rounded rocks and slabs offer progressively longer and more difficult roll-overs. Three
  steeper wedges, four large boulders and four upright outcrops provide sparse avoidance challenges. At least 2.12 m
  separates visible cap envelopes, with wider openings for drivers to weave between stones. The original 230 garden
  rocks, running lanes, hill-climb lane,
  original embedded rock ramps and the northwestern crater entry remain accessible.
* Two mirrored stunt lanes are aligned east–west at site y = -350.5 m. Each has a 22 m level run-up, a 12 m ramp rising
  smoothly to 2 m over the level apron, and an open landing corridor inside a 24 m wide fence opening. The two 9 m
  side passages let drivers travel outside the fence and line up for the ramp's outside run-up. The concrete ramps
  use one convex collider per metre and their lips have a 1:3 tangent. The eastern flood mast stands clear of the landing.
* At the gate: a workshop tent with two bays and a jack, a timing gantry with a clock, a small stand for spectators, a sign with the map, flood lights.
* The **Jazzy Rover Proving Grounds** launch location sets craft just above level ground between the workshop
  and the start of the course. Move any craft out of the launch area before launching another.

# Engine testing site

South, 230 by 170 m, at the end of its own spur. **Scenery only**; firing engines is a later feature, so each stand has a named place (`engine-stand-1` to `-3`) where it can attach.

* A vertical stand: concrete tower of 28 m with a steel head frame, a bell nozzle in it, flame bucket and spillway, water pipes.
* A horizontal stand: thrust block, rails, an engine on its cradle, a scorched blast wall and a berm behind.
* A small-engine cell row: three open concrete bays with blast doors.
* An earth-covered control bunker with periscopes and slit windows, instrumentation huts, propellant and water tanks behind berms, pipe racks, camera posts, burn pond, warning lights, fences.

Scorch fans follow the actual exhaust paths south out of the vertical stand spillway and small-engine cells, and east from the
horizontal nozzle toward the blast wall. The spillway's soot lies on the raised concrete surface.

# Building in the VAB

When building a new craft, the VAB surrounds the game's editor and the craft floats above a fixed virtual deck. Attaching or
removing parts leaves the room where it is. The VAB uses steady lamp light and opens from either the design station or the
game's menu. A switch brings back the stock room, which is also used for in-place edits of existing craft.

A toggle in the editor's toolbar, **VERTICAL / HORIZONTAL**, sets how a new part lies in the hand: upright as the game does it, or lying along the craft's forward direction (+Z), for
rovers. Up stays up, so a rover launches the right way round; parts made for rovers already lie right and are left alone. Snapping to a connector still decides when there is one.

# Facility signs

**One Way Works Spaceport** is the official facility name, abbreviated **OWW**. The approved full
logo combines the rocket and flame in the first W, the ascending arrow in the final W and the
monochrome Out of Options infinity emblem below the lettering. The official circular departure
seal uses the approved navy, porcelain and brass FAREWELL design. The same identity appears on
facility signs, reception, console signatures, wayfinding, vehicle markings and equipment. In the
atrium the FAREWELL seal faces the entrance and covers the middle of each brass orbit. All three
arcs continue behind the seal. Reception's high rectangular official sign has the centered RECEPTION plaque beneath it. The Admin wayfinding
totems use the OWW wordmark above the direction plates, with centered text and arrows. Plaza paving bands stop at
the circular seal's dark stone surround.

The raised **OWW / SPACEPORT** sign on the curved left shoulder of the Mission Control dome has two
17 m rows. The upper row preserves the final W's ascending arrow and uses a plain first W without
the rocket motif. See the [approved logo and seal artwork](../../../../branding/meowsci/one-way-works/README.md)
and the [brand convention](../../../../docs/ooo-branding.md). The owner approved the revised artwork after
the native game appearance checks.

**Simon’s Shed** is the unofficial name of the vehicle assembly building. Two rows of raised ivory letters on separate
oversized navy steel letter outlines mark the façade to the left of the portal. Each assembly follows the curve of the egg,
with short mounts connecting to the underlying frame. Concealed lights between the front letters and their backings
give the sign a subtle glow after dusk. The official seal sits to the right of the portal. The apron road sign pairs the nickname with
“Vehicle Assembly.” Pedestrian directions use the nickname.

**Jazzy Proving Grounds** is named on the cart-loop direction plate and the course map. A navy steel gateway with
raised gold-foil JAZZY letters on ivory steel outlines, a ROVER PROVING GROUNDS subtitle and matching ivory pillar
accents marks the cart entrance from the loop. The gateway spans the road before the parking and map area.

The contractor **catman** appears on small industrial maker plates. The approved equipment is charging posts,
the VAB crane hoist gearboxes, electrical cabinets and locomotives of the crawler, the Science Center vacuum
pump and glove box, the timing clock and workshop equipment at Jazzy Rover Proving Grounds, the fixed
centrifuge drive, and selected Mission Control monitors and the office printer. The logo repeats the subdued
ivory-on-charcoal service plates of the Rover Lights parts.

# What the player does

The game's native launch menus show **Jazzy Rover Proving Grounds** for the rover site and the original Meow Space Center
keys for the two platform stops. The mod's launch-location labels are **Simon’s Shed** for the VAB and **OWW LC-1**
for the pad. The rover launch coordinates and footprint remain the same.

| Wish | How |
|---|---|
| Visit | Mods menu, "ooo-launch-complex: Launch complex", or the ready-made button: puts a kitten of the roster at a chosen spot and gives control |
| Build | In the VAB: "Open the vehicle editor" (key or right click at the design station, button in the window). The editor opens with the VAB around the craft |
| Launch onto the platform | Location **Meow Space Center VAB** in the editor's launch panel or the game's launch menu. The craft stands on the platform wherever it is along the railway, with the game's own checks and crew. The platform stops in place if rolling. Leaving the editor by the launch button returns control to the kitten who opened it; a button switches to the craft |
| Roll out, roll back | Window, or right click on the platform or the console in mission control |
| Lift off | Once the entire platform clears the VAB, take control of the rocket and ignite as usual. Use Stop to launch from a stationary deck, or ignite while rolling and let the crawler brake automatically. LC-1 arrival is optional. |
| Launch directly at LC-1 | Location **Meow Space Center LC-1**: bring the empty platform to the pad before placing the craft there |
| Launch a rover directly | Choose **Jazzy Rover Proving Grounds** under Earth in the editor's launch panel |
| Drive | Walk to a parked cart, press the game's Board key, drive |
| Point the dish | Right click on it |

Platform rules: one craft at a time. It does not move while engines run or a craft overhangs the opening's clearance: the window
says why and offers the pad directly. When a second craft is launched to an occupied platform the player
chooses after the game's launch confirmations whether to recover the one standing there or cancel. The craft and clearance are checked again before any recovery and launch creation.
When an in-place edit adds a part below the parked craft's previous underside, the craft lifts enough to clear the platform deck.
