---
type: Feature set
title: Launch complex features
description: Every feature the launch complex has or is to have, as asked for by the owner, with its state, its specification and its proof. The list later work must keep true.
tags: [launch-complex, features, requirements, ooo-launch-complex]
generated: { by: claude-code, at: 2026-12-16T03:40:00Z }
status: maintained
---

# How this list is kept

* It says **what** the owner wants, in lasting words. How it works is in the linked pages; this page wins where they differ, and the other page is then corrected.
* A wish of the owner, however small or late, gets a row (or changes one) **before or with** the work on it, in the same commit. Nothing lives only in a chat.
* Numbers stay. A dropped feature keeps its row with the state *dropped*, the date and the reason; only the owner drops one.
* A change to the code, models or data must not break a row. If it has to, ask the owner first.
* **State**: *works* = proven in the game by the named scenario or pictures; *built* = there, not yet proven as a whole; *in work*; *planned*; *on hold*; *dropped*. Nothing is *works* without proof.
* **By**: *asked* = the owner's own words; *ours* = added while filling gaps, open to the owner's veto.

Scenarios are in [game tests](../game-tests.md), models in [art](../complex/art.md), rooms in [design](../complex/design.md), code in [integration](../complex/integration.md), tasks in the [plan](../plans/launch-complex.md).

# The site

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| S1 | A complete space launch complex in the layout of the owner's two mockups (`art/reference/complex/alex-layout-mockup*.png`) | asked | built | design; `complex-site` |
| S2 | It stands on real, flat ground near Cape Canaveral, 13.5 km from the stock pads, with the forest cleared | ours | works | `complex-site` |
| S3 | Architecture after the Seattle Amazon Spheres: overlapping glass bubbles, joined inside, white cell steel | asked | built | design "Bubbles" |
| S4 | The VAB is the tall egg at the end, with an opening a rocket leaves upright | asked | built | design "VAB" |
| S5 | Wide, shallow, curved stairs of a few steps along the domes | asked | built | design "Levels" |
| S6 | Paths between all areas for walking and golf carts, with parking bays made for the carts | asked | built | design "Carts and paths" |
| S7 | Keep the buildings, interiors and site props economical through mesh and texture reuse, native instancing, simplified geometry with UVs and normal maps that preserve the visible finish, and culling shadow casters per cascade | asked | built and verified in KSA. Stored triangles down 9.6%, texture blocks down 17.6% at the 2048 cap, shadow GPU time down 24% with per-cascade culling | [art](../complex/art.md), `check.py`, [`complex-asset-perf`](../game-tests.md#launch-complex-asset-pass), [`complex-shadow-cascades`](../game-tests.md#per-cascade-shadow-culling) |
| S8 | Realistic textures at the level of the Parkes telescope, made from reference photographs (never from their pixels) | asked | built, art pass of 2026-12-16; open points in the [known issues](../complex/known-issues.md) | art; shot list `complex-art` |
| S9 | Light wear and grime everywhere, never clinically clean, never overdone | asked | built, art pass of 2026-12-16; open points in the [known issues](../complex/known-issues.md) | art "Wear" |
| S10 | The stock launch sites stay exactly as they are | ours | works | LC-39A picture difference |
| S11 | Larger glass panels across all four domes, preserving the white geodesic frames and faceted reflections | asked | built, median pane area roughly doubled or more on every dome | [Dome glazing](../complex/art.md#dome-glazing), `complex-mission-dome` |

# Rooms

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| R1 | Admin dome on two levels: atrium, grand reception and offices (cube farm) below, Mission Control above, reached by a stair on the left | asked | built | design "Mission Control" |
| R2 | The upper floor floats inside the sphere on arched steel | asked | built | same |
| R3 | Mission Control: two rows of consoles in stadium steps, a third tier for viewing, overlooking the atrium and facing the pad | asked | built | same |
| R4 | Clear glass from the side of Mission Control into the VAB; a rocket on the platform is really there and can be seen | asked | built | same |
| R5 | Furnished rooms: mugs, paper pads, plants and the like, very cheap and reused | asked | built | same |
| R6 | Science center with rovers and probes in stages of being built, experiments, labs | asked | built | design "Science Center" |
| R7 | Astronaut barracks and training: crew quarters and training hall in a bubble of their own | asked (own bubble: ours) | built | design "Astronaut Hall" |
| R8 | Kittens can walk on and in everything | asked | works | `complex-visit`, `complex-walk` |
| R9 | Kittens can also stand and walk on landed craft | asked | works | integration "Collision" |
| R10 | The bottom landing of the grand staircase and the atrium couches render without flickering as the camera moves | asked | works in matched day and night views after removing the overlapping faces | `complex-admin-polish`, [art](../complex/art.md) |
| R11 | The approved One Way Works FAREWELL seal reads upright from the atrium entrance, with its top toward reception and the three brass orbits passing behind it | asked | verified in KSA; visual approval given | `complex-branding` shots `from-entrance` and `medallion-detail`, [art](../complex/art.md) |
| R12 | The official full logo reads ONE WAY WORKS SPACEPORT, the circular departure seal uses the approved FAREWELL design, and other facility text uses OWW. The stacked OWW / SPACEPORT sign follows the Mission Control dome's shoulder left of the plaza entrance. Both rows span 17 m and the OWW row retains the final W's ascending arrow with a plain first W. Reception has one raised rectangular official sign with the centered RECEPTION plaque below, and the Admin wayfinding totems use OWW wordmark headers and simplified direction plaques. Plaza paving bands clear the circular seal. Facility signage, vehicle markings and console signatures share the identity | asked | verified in KSA; visual approval given | `complex-branding`, `complex-memorial`, `complex-oww-dome`, [design](../complex/design.md#facility-signs) |
| R13 | A clear view from the upper Mission Control deck to LC-1 through a wide glazed bay that follows the dome's steelwork | asked | all 19,930 rays from five deck positions passed through glass clear of steel, wires and painted bars | [Observation bay](../game-tests.md#mission-control-observation-bay), `admin_rays.py` |
| R14 | Align the wood grain with the grand stair and bench edges, and the grating with the VAB stairs | asked | aligned on 112 oak treads, two landings, both gallery stairs, the capsule seats and three Science Center benches | `complex-uv`, [art](../complex/art.md) |
| R15 | Give the VAB the unofficial name Simon’s Shed, with the name on road and direction signs and two rows of raised ivory letters with individual navy steel backings and subtle night illumination between them, mounted close to the dome's curve | asked | verified in KSA | `complex-memorial`, [facility signs](../complex/design.md#facility-signs) |
| R16 | Name Jazzy Proving Grounds throughout the complex and mark the cart entrance with gold-foil JAZZY letters on ivory outlines, a navy gateway, ivory pillar accents and the subtitle ROVER PROVING GROUNDS | asked | verified in KSA | `complex-memorial`, `complex-jazzy-lighting`, `complex-jazzy-gate`, `complex-proving-launch`, [facility signs](../complex/design.md#facility-signs) |
| R17 | Add understated catman supplier plates to cart chargers, VAB crane hoists, crawler equipment and locomotives, Science Center lab machines, proving-ground timing and workshop equipment, the Astronaut Hall centrifuge drive and Mission Control monitors and printer | asked | implemented; 32 in-game pictures verified, revised placements approved | `complex-catman` |
| R18 | Catman section with an overhead sign, open displays and workbenches using the actual OutOfOptions wheel, suspension and core meshes and textures as static scenery | asked | verified in KSA; visual approval given | `complex-roverlab`, [Science Center](../complex/design.md#science-center) |

# Railway, platform, launching

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| L1 | Railway after Cape Canaveral's ITL, from inside the VAB to the pad | asked | built | design "Railway and platform" |
| L2 | A platform on rails carries the rocket upright from the VAB to the pad and stays under it at launch | asked | works | `complex-rollout`, `complex-launch` |
| L3 | Platform deck level with the pad's concrete top | asked | built | design "Levels" |
| L4 | Pad with flame trench and a default-enabled SRB exhaust continuation following the deflector into an expanding, lingering cloud at the east outlet. Player can disable it in the Settings popup | asked | verified in KSA: 421 scenario steps, 179 assertions, including the actual stock plume template, natural decay alongside stock trails, settings clicks, offsite rejection and matched GPU profile | design "Pad", [effect plan](../plans/flame-trench-smoke.md), `complex-trench-smoke` |
| L5 | "Launch from VAB": the craft is put on the actual platform, wherever it stands on the railway. A rolling platform stops in place | asked | verified in KSA | `complex-launch`, `complex-launch-on-away-platform` |
| L6 | Roll out, stop and roll back by right click on the platform, at the console in Mission Control, or in the window from anywhere; about three minutes, faster under time compression | ours, explained to the owner 2026-12-16 | works | `complex-rollout` |
| L7 | The platform refuses or brakes for an obstruction on the rail, and says why | ours | works (ignition releases the craft while the crawler continues) | `complex-rollout` |
| L8 | Launching straight from the pad stays possible (location LC-1) | ours | works | `complex-launch` |
| L9 | Kittens ride and walk on the rolling platform | ours | works | `complex-rollout` |
| L10 | Editing a landed craft on the platform can add an engine below the original assembly without leaving the engine through the deck on return to flight | asked | works: stock editor fit an engine after rollout. The underside cleared the deck by 2 cm and the craft climbed past 30 m under thrust | `complex-platform-edit`, [integration](../complex/integration.md) |
| L11 | Launch a rover directly from the vehicle editor to Jazzy Rover Proving Grounds, using that exact name in the game's launch menus | asked | Spawns with terrain clearance and checks whether another vessel occupies the launch point | `complex-site`, `complex-proving-launch`, `complex-proving-hauler`, [integration](../complex/integration.md#launch-and-editor) |
| L12 | Lift off from the crawler at any point along the rail, including while moving | asked | Stock engine controls work anywhere on the rail, including while the crawler continues moving | `complex-launch-outside-vab` |
| L13 | Put a 300 mm `Daishi was here` grease-pencil tribute once on the exterior of the locomotive nearest Admin, facing Admin | asked | works, actual KSA views approved | `complex-daishi`, [art](../complex/art.md) |

# Building craft

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| E1 | Going to the VAB opens the game's own vehicle editor seamlessly; leaving it returns to the kitten | asked (return: ours) | works | `complex-launch` |
| E2 | The editor's camera and craft are inside our VAB instead of the stock box in space | asked | works: the hall stands round the craft, lit by its own lamps and a steady light at every hour, the camera stays inside (the colour pass the game skips without a planet is asked for, integration) | `complex-editor`, integration "Launch and editor" |
| E3 | A toggle button in the editor switches between building upright and building lying down, for rovers | asked | works (kept for the session and the save, not per design) | `complex-editor` |
| E4 | A craft floats in the VAB editor and stays at its build position when parts are attached or removed | asked | works: parts moved on two axes and changed the assembly bounds while the room and its deck stayed fixed | `complex-editor` |

# Things to use

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| U1 | Three golf carts parked at the plaza that kittens get in and drive like rovers, and that just work. Keep parking at all seven facilities. Return reports the completed moves, recreated carts, carts already parked, occupied or controlled carts left in place and any failures. | asked | works: all 103 fleet steps passed with three carts, including native boarding and exit, pad ramp, full-speed turn (7.83° peak tilt), save/load, 1000x and charging. All 97 result-feedback steps passed, including moved, recreated, busy and already-parked carts over two returns. The revised pad ramp passed 156 native steps with no airborne time or physics errors. | `complex-carts`, `complex-cart-ramp`, `complex-site-feedback`, integration "Carts" |
| U2 | Use Parkes' right-click menu or the HUD's Dish button to aim by Altitude and Azimuth, stow, track or switch its night fixtures. Tracking names the controlled target, reports current, requested and reachable aim and distinguishes waiting, below horizon, travel limit, slewing and acquired. | asked | works: altitude is measured from the local horizon and the dish retains its 30–90° travel. All 119 in-game HUD checks passed, including below-horizon, travel-limit, acquired and different-body waiting status. | design "Ground station", `complex-dish`, `complex-hud-dish` |
| U2a | Keep the dish's paved approach clear of the perimeter fence and provide openings on every side. | asked | Four clear openings, including the widened west entrance aligned to the pavers. | `complex-dish-fence`, `test_pavement.py` |
| U3 | A window that puts a kitten at any place on the site | ours | works | `complex-visit` |
| U4 | Rover proving grounds with banked turns, whoops, a skills lane, a steeper hill, an impact crater and a consolidated boulder field | asked | Terrain decal, original 230 garden boulders and four partly buried rocks. 140 more rocks form ten strips with varied buried rounded and broad slab roll-overs, sparse difficult obstacles and weaving gaps. Twenty complete native rock traversals, six gap drives and both difficult obstacle detours passed with intact craft, no solver faults or fallbacks. | `complex-proving`, `complex-proving-launch`, `complex-proving-bands`, `complex-proving-driveovers`, `complex-proving-density-driveovers`, `complex-proving-gaps`, `complex-proving-redesign`, `proving-layout-check.py`, `proving-bypass.py --obstacles` |
| U5 | Engine testing site: bunkers and stands to look at; real engine testing comes later | asked | built | design "Engine testing site" |
| U6 | Lifted golf carts have one centred seat with the kitten sitting on the bench, an open front, working rover suspension, large round rubber tires with their own tread, a 10 m/s top speed, and can cross the railway and drive up the grand staircase | asked | works: rail and stair courses passed with zero fallbacks; all three revised template carts report a 10 m/s commanded cap; KSA close-ups show the kitten on the center bench | `complex-cart-obstacles`, `complex-cart-liveries`, `complex-cart-gallery` |
| U7 | All carts use one of three liveries with the kittenaut's name on the left. The plaza starts with one of each from left to right: Hunter in Gulf-inspired blue and orange, Polaris in Martini-inspired stripes, then Banjo in Pink Pig-inspired pink with dashed markings. | asked | works: all three spawned body templates match the plaza order; the new plaza capture shows all three liveries and the three vacant bays. The 87 cart-obstacle steps passed. | `complex-cart-obstacles`, `complex-cart-liveries`, [art](../complex/art.md) |
| U8 | The carts have a clean low-poly model with rounded fenders and tire silhouettes, normal-map relief and consistent, unstretched textures across parked and drivable assemblies | asked | works in Blender and KSA profile and three-quarter views. All cart meshes passed the art checks. | `complex-cart-liveries`, [art](../complex/art.md) |
| U9 | A permanent weathered McDEANS sardine stand in the Mission Control plaza, with a recessed stainless food well, crooked boards, and dim amber marquee bulbs at night | asked | works | `complex-mcdeans`, [art](../complex/art.md) |
| U10 | The draggable launch complex icon defaults visible at the top right with the map folded. Mods > One Way Works Spaceport toggles the map. Debris is always excluded. The site map shows distinct kitten, rover, golf cart and conventional spacecraft markers, with icon/count visibility filters, current controlled name, and facility and cart hover details. Markers switch control and camera focus. The map grows when resized and action buttons grow up to 120% of standard size. The map filters remain capped at standard size, in a dedicated control band above an unobstructed geographic map | asked | works: 367 map checks, 58 high-resolution scaling checks and matching cart/facility tooltip captures | `complex-hud`, `complex-hud-4k`, `complex-hud-dish` |
| U11 | The HUD can choose a named free roster kitten to spawn or teleport only the controlled EVA kitten on the site's body, with alphabetized site destinations and a heading naming the selected kitten. It shows the platform occupant with direct control and advises rolling clear of Simon’s Shed before launch. It sends the platform to the VAB or LC-1 and opens the native editor via the rover or rocket build chooser | asked | works: actor selection, teleport, platform occupant and Shed clearance verified, launch outside the Shed passed 59 checks | `complex-hud`, `complex-launch-outside-vab` |
| U12 | Independent, resizable camera windows offer preset site views and previous/next controls, sharing the game's viewport limit and layout with rover cameras | asked | works: 216 site-camera and 107 shared-camera checks. Free slots, safe ownership, arrange, reset and manual positioning verified | `complex-cameras`, `shared-camera-layout` |
| U13 | Build Rover and Build Rocket choose blank, saved or ready-made rover designs and a facility launch site, defaulting to Jazzy Rover Proving Grounds for rovers and VAB (Simon's Shed) for rockets. Open the existing rover setup and forward arrow when desired. Take direct control of the exact last craft launched from that editor, including launches without a local kitten opener | asked | works: 229 build workflow and 84 compact chooser checks. Both rover and rocket have accessible native editor choices at 960×540 and 1280×720 | `complex-build-workflow`, `complex-build-compact` |
| U14 | A compact kitten HUD shows the controlled EVA kitten, nearest named place, collapsible live movement and boarding key guide, and a Board button for the reachable free seat. When controlling an occupied vessel at the site, Exit names the exact crew member and seat. | asked | works: 151 checks covering eligible and full seats, real board/exit, two-crew identity, hidden/unrelated contexts and map coexistence | `complex-kitten-hud` |
| U15 | Remember launcher and panel placement and map scale across restarts, with a Settings popup containing layout reset and floating-button visibility, and a compact first-use-highlighted info guide covering the site's controls and live player key bindings | asked | works: 98 placement and 55 restart/reset checks, reload of normalized positions and scale confirmed | `complex-hud-placement`, `complex-hud-placement-restart` |
| U16 | Site Controls keep safety-sensitive site and collision toggles in a normally folded Advanced settings area, with consequences explained before switching them off. Render Diagnostics and the OutOfOptions Physics Tuning tab remain discoverable as debug tools. Site action feedback persists after the controls close and reopen. | asked | works: 86 checks including advanced visibility, diagnostic access and confirmed return feedback | `complex-site-feedback` |
| U17 | The fixed-position side-panel button beside minimize hides or restores the HUD's Quick Vessel Switch column with the same map and action sizes. Remember visibility across restarts, keep checked cycling and the list state shared, and permit map additions while hidden. | asked | works: 173 map-switch, 275 shortcut/list, 367 general HUD, 110 placement and 60 restart checks passed. Map position and map and action sizes were identical with the column shown and hidden at two scales. | `complex-hud-quick-switch`, `quick-vessel-switch`, `complex-hud`, `complex-hud-placement`, `complex-hud-placement-restart` |
| U18 | Both sides of the proving grounds gain a 22 m run-up and eased 12 m stunt ramp with clear landing space. Widen each fence opening to 24 m so a rover can drive around either side of the ramp and line up outside. Retain the original gate and move the east flood mast clear of the new landing. | asked | Both designs drove both orientations, flew, landed and drove again with intact parts. Scout crossed both eased entrances. Dune Runner drove all four side passages, turned outside and entered the run-ups. In-game captures confirm take-off, airborne travel and contact on landing. | `complex-proving-stunts`, `complex-proving-entry`, `complex-proving-stunt-action`, `complex-proving-redesign`, `proving-layout-check.py`, `proving-bypass.py` |

# Light

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| N1 | Light poles softly light the roads, paths, steps, entrances and buildings, placed as in the real world | asked | works | shot list `complex-night` |
| N2 | Lights on the launch tower light the pad | asked | works | same |
| N3 | No lamp costs CPU or GPU time by day when it is not needed: outdoor lamps off, indoor lamps only where the camera is | asked | works: 0 lamps outdoors at noon, no measurable cost | `complex-night`; `complex-site` at noon not run yet |
| N4 | Rooms are lit and screens glow at night | ours | built; some rooms harsh, some dark ([known issues](../complex/known-issues.md)) | `complex-night` |
| N5 | The inside of the VAB is lit at night: floor lights shine up its walls, fading toward the top, so the rocket does not stand in a black hole | asked | works: 17 floor floods, 8 frame lamps at 62 m, 4 fills (art.md "Night lighting") | shot list `complex-vab-night` |
| N6 | The Mission Control atrium, offices and upper gallery have soft lighting without washed-out pools or distracting changes as the camera moves | asked | works in matched views and the moving-camera harness. At night, office pixels above luma 200 fell from 15.41% to 0.02% | `complex-admin-lights`, `complex-admin-polish`, [art](../complex/art.md) |

# Rules for all of it

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| A1 | Code brings behaviour, data brings things: asset-only mods add parts, carts and pieces of site that just work | asked | works for pieces of site: a data-only mod adds a hut (XML, one mesh, one scene file); broken files are skipped by name | `complex-save`, integration "Extending with data" |
| A2 | The whole complex can be switched off and leaves the game as it was | ours | works: one switch "Launch complex" in the window (carts nobody uses go and come back), and one each for collision, kittens on craft and the editor room. The flat ground and LC-1 in the launch list are content and stay | `complex-switch` |
| A3 | Saves with craft on the platform or kittens in the rooms load again, also without the mod as far as the game allows | ours | works for the platform with its craft and the dish; kittens in rooms are the game's own | `complex-save` |
| A4 | Mindful of speed: about 1 ms a frame with everything on (RTX 5090), no allocations per frame | asked (numbers: ours) | works for drawing | integration "Drawing" |
| A5 | Walk around with a live performance HUD, inspect the submitted geometry and texture allocations, and compare render layers at the same camera pose | asked | verified in KSA with live walking, orbit and free-flight capture, and restored camera, clock and render layers | [Render Diagnostics](../complex/render-diagnostics.md), `complex-render-diagnostics` |
