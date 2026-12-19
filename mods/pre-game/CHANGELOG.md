# Changelog

Stable releases of `pre-game`, generated from Conventional Commits (see AGENTS.md).

## 1.35.0 (2026-12-19)

Changes since [`pre-game-1.32.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.32.0...pre-game-1.35.0).

### Features

- **zoomies:** improve standalone rover controls and editor workflow (52430d3)

## 1.32.0 (2026-12-19)

Changes since [`pre-game-1.29.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.29.0...pre-game-1.32.0).

### Features

- **zoomies:** consolidate rover settings and ready-made designs (05e1c79)
- **zoomies:** share cart running gear with standalone vehicles (0d1ec1a)

### Fixes

- **zoomies:** support surface attachment on shared cart meshes (816658f)

## 1.29.0 (2026-12-19)

Changes since [`pre-game-1.26.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.26.0...pre-game-1.29.0).

No user-facing changes; rebuilt from the current sources.

## 1.26.0 (2026-12-19)

Changes since [`pre-game-1.23.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.23.0...pre-game-1.26.0).

### Fixes

- allow rocket ignition throughout platform travel (be49059)

## 1.23.0 (2026-12-19)

Changes since [`pre-game-1.22.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.22.0...pre-game-1.23.0).

### Fixes

- **zoomies,pre-game:** namespace rover XML and asset identifiers under Zoomies (918b382)

## 1.22.0 (2026-12-19)

Changes since [`pre-game-1.18.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.18.0...pre-game-1.22.0).

### Fixes

- keep observatory night lights reliable across cameras (23bd9e3)
- remove duplicate plaza cart bay colliders (a6d74ae)
- align engine test scorch decals with exhaust (c8bc85f)
- eliminate overlapping launch pad ramp statics (3e3b17e)
- refine launch complex HUD scaling and map spacing (30de5a5)
- correct interior surfaces, lighting and plaza seal clearance (d8c657b)

## 1.18.0 (2026-12-18)

Changes since [`pre-game-1.10.0`](https://github.com/meow-sci/many-mods/compare/pre-game-1.10.0...pre-game-1.18.0).

### Breaking changes

- **pre-game,zoomies,moar-lights:** split rover simulation and light parts into independent mods (4422c20)

### Features

- add Catman rover development exhibits to Science Center (4f171dd)
- add more varied rocks to Jazzy proving grounds (aebb675)
- expand Jazzy with varied rock fields and stunt ramps (2794978)
- display Pre Game while preserving the mod id (d52b4f3)
- add Daishi's locomotive tribute (75400f3)
- **zoomies:** refine aid panel and add J/L spin shortcuts (9d744cd)
- launch vessels onto the crawler wherever it stands (98c4cbc)
- toggle the quick vessel switch column from the HUD (d26b340)
- park one of each golf cart livery in the plaza (7e30732)
- clarify cart boarding and charging on the site map (6a6be77)
- report actual site actions and dish tracking (c1244d1)
- remember complex HUD layout and add a player guide (43dd32b)
- add contextual kitten controls (d28ba3c)
- choose designs and launch sites from the complex HUD (1c1e628)
- coordinate site and rover camera layouts (1bace0f)
- integrate Quick Vessel Switch into the launch complex (2141cfa)
- navigate the launch complex and teleport kittens (35f0d73)
- explain rover forces and wheel settings (81da40f)
- toggle Car and Sticky modes from the rover HUD (1bdd7a8)
- curve PSSPS lettering around Mission Control dome (cdaef85)
- add Daishi grease-pencil rover tributes (17b5685)
- add catman equipment nameplates around the complex (b06b2cb)
- name the launch site Jazzy Rover Proving Grounds (032d01f)
- give Jazzy's gateway stock gold foil lettering (c6e2b18)
- fit backlit Simon's Shed letters to the VAB dome (a00b427)
- refine memorial lettering and dome placement (8aae803)
- add Simon's Shed and Jazzy Proving Grounds signs (909c41d)
- show the launch complex button by default and add Dish controls (4f4b1e9)
- add a launch complex map and site cameras (fc08e11)
- widen dome glazing and open the mission control view (f0c9056)
- **rover-lights:** package ten optimized native LED fixtures (eb6dbf8)
- distinguish wheel drive mode from ground contact (48eb8bc)
- refine telemetry steering controls and layout (3991a04)
- add rover camera footer navigation (c290f76)
- inspect rover wheels and suspension in live HUD cameras (6c770e4)
- give the launch complex its PSSPS compass seal and signs (01ab7a0)
- add hold-to-crab rover HUD controls (88edc91)
- show rover hotkeys from the driving HUD (cb3a2bf)
- add per-wheel controls and car throttle (fe933d0)
- add live rover telemetry (288be9b)
- refine the rover reset controls (d4c50bf)
- make rover controls more responsive (7cde2e0)
- expand proving grounds and vehicle controls (6e60aa4)
- add live rover physics tuning (4269649)
- recover and reset stuck rovers (5fc69bb)
- launch rovers at the proving grounds (0182963)
- add the McDEANS plaza sardine stand (e465983)
- remove vessels from the quick switch list (43c066f)
- add live render diagnostics for the launch complex (7f6a3e1)
- follow a vessel by clicking its name (5ef4cb9)
- rebuild golf carts and add quick vessel switching (8ce6b0e)

### Fixes

- show manually launched golf carts with cart map markers (9aa60d0)
- keep complex HUD launcher and destination pickers reachable (ff867d1)
- **zoomies:** release tire track renderer before Vulkan shutdown (974a569)
- use the current epoch for queued platform launches (182f320)
- resolve shared art helper after mod split (72517b7)
- keep the crawler and carried vessel aligned during time compression (97e2e8e)
- keep the build location hint within the popup (a26287d)
- theme complex HUD popup controls consistently (0dc9d07)
- keep the Shed ignition advisory readable (bfde249)
- preserve parked carts and confirm fleet returns (7dd0694)
- fit both rocket design choices above the build footer (a3add07)
- keep kitten controls clear of native interaction prompts (6afc6d3)
- reopen cameras in their preferred free layout slot (9781047)
- keep build chooser actions visible at small resolutions (f750215)
- align stair and bench textures (b70f7e2)
- use actual craft mass in rover editor setup (5a53322)
- refine rover camera and crab control spacing (e624d13)
- use launch-safe bundled vessel names (b6984be)
- clear and orient the atrium floor emblem (b62c4ae)
- keep rover collider updates out of physics workers (de94a5d)
- restore plaza cart liveries in older saves (074a67e)
- stabilize parked wheels and obstacle contacts (f9bd627)

### Performance

- reduce rover and launch complex HUD allocations (bce1883)
- reduce wheel solver work and checkpoint memory (b12982e)
- trim hidden site geometry and reduce texture memory (1daf6b8)
- reduce measured launch complex rendering work (559f842)
- cull launch complex shadows per cascade (e5a8c61)
- reuse launch complex meshes and textures (42a44e7)

## 1.10.0 (2026-12-16)

First release of this mod from the many-mods repository.

### Features

- kittens in the golf carts are seen from outside, in helmets (a05865a)
- the launch complex downloads and draws lighter: 60 % fewer texture pixels, 13 % fewer triangles (8facdd1)
- new ground and floor surfaces and finer room details at the launch complex (32e7ee3)
- the rover seats sit low on small brackets instead of tall legs (75c5e15)
- kittens leave and board the rover seats in the tests without Wing Walker (272c549)
- the Moon Buggy and the Dune Runner come with their own seats and no longer need Wing Walker (08416ee)
- two open rover seats of its own, a tube and webbing Rover Seat and a Rover Bucket Seat with a harness (8d18b34)
- seats on any part marked PreGameSeat show their kittens in helmets on every craft and in the editor, without Wing Walker (72529f7)
- soft wheels are seen flattening where they touch the ground (da31e21)
- the crews of the Moon Buggy and the Dune Runner sit side by side without touching (28d10f7)
- the rover HUD and window say why a rover will not drive (9205124)
- one switch turns the whole launch complex off and on (8f7f33d)
- golf carts wait in their bays round the launch complex: walk up, press the board key or pick Drive, and drive them like a rover (e6c62c7)
- rover window gains steering modes, driving aids, range and tipping angle (8b27389)
- seven ready-made rovers, every wheel driven (d2a029e)
- a rover window, ready-made rovers and saved settings (89c5a5f)
- rover settings are kept in your saves, and other parts of the mod can ask about rovers (10d8ded)
- set each motor's top speed and how fast it speeds up (785f249)
- the VAB glows from inside at night: floor floods wash its white steel walls from the foot, cooler lamps carry the light up to the crown, and the shop floor gets a soft even level; Astronaut Hall's mast lamps and the VAB's work lamps no longer burn out (371a0b0)
- wheels, motors and suspensions are described in part XML, so anyone can add their own (a97d808)
- the launch complex is saved with your game (the platform with its craft, rolling or not, and the dish), other mods can add buildings and clickable things with data alone, and walls hide what is behind them from right clicks (e4b74a2)
- the rover proving grounds get their hills, dips and whoops, and the proving grounds and engine test site are now loaded with the mod (85dfa5d)
- rovers that lose wheels drive on with the ones they have left, without a jolt (872601c)
- several rovers drive at once, stop all rovers from the Mods menu, collision debug views (1d520f4)
- the launch complex's night lights are softer and warmer, the pad floods no longer burn out, and by day the site spends nothing on them (cb31c98)
- the vehicle editor builds inside the launch complex's VAB, in the site's daylight, and a Vertical / Horizontal switch in the editor's toolbar lays new parts down for rovers (3122784)
- the launch complex lights up at night: street lamps along every road, plaza lamps, lit entrances, uplit bubbles, VAB floods, rail lamps and a floodlit pad (1e73865)
- the launch complex's floors, walls, steel, rails and glass show light wear (c6ea5ba)
- drive rovers with the keys and the HUD, see their wheels and suspension move (d23c14a)
- rover metal and paint show a little grime, tarnish and fine scratches (56b5950)
- right-click menus and walk-up hints on the platform, rail console, design station, dish and carts; the window gains Platform and Dish sections; the dish aims by two sliders, stows and tracks your craft (a71c6be)
- launches at the VAB and LC-1 stand the rocket on the platform, asking first when it is occupied, and a kitten can open the vehicle editor and gets control back afterwards (eefb5c8)
- the launch platform rolls between the VAB and the pad at any time warp, carrying the rocket upright and the kittens on its deck, and refuses or stops for running engines and anything on the rail (625d720)
- launch complex lights pick the brightest at the camera, fade instead of popping, and stay off by day (2c23ce2)
- rover proving grounds: boulder garden, chicane, skills lane, hill climb, workshop tent, timing gantry and fence (5f53d4c)
- the VAB's machinery, cranes and rocket hardware get their painted, lightly worn finish, and its gallery stairs meet the gallery flush (7d7523b)
- rovers stand, roll and climb boulders in the game (96d029b)
- rovers drive at a set speed that the motors hold uphill, downhill and through turns (4aaaa44)
- test rovers, rigs and the vacuum chamber in the Science Center show use, while the flight hardware in the clean room carries only faint handling marks (4096c48)
- Astronaut Hall launch suits get rounded limbs, folds, harness, hoses and cat-eared helmets; crew portraits, crew pictures, posters, murals, station numbers and a mission clock on the walls; see-through water in the tank; cable trays, ducts, racks, trolleys and dive gear in the training hall; warmer, brighter rooms at night (5df76dc)
- launch complex tiling surfaces show light everyday wear: handling smudges, fine scratches, settled dust, faint rust runs on steel, small oil drops and scuffs on floors, never the same large stain twice (037058a)
- launch complex leaves can be cut out of their cards, in view, in depth and in their shadows (cd36bea)
- the ground station's control hut shows rain splash along its walls and its equipment cabinet a handled door (a7598dc)
- live oaks of loose leafy twigs with sky showing through and moss hanging in strands, palms with eighteen split fans, airy shrubs, and lighter trees along the forest edge (b954ae3)
- the engine testing site: a 28 m vertical stand with its flame bucket, spillway and pond, a horizontal stand with thrust block, cradle and blast wall, a row of three test cells with blast doors, an earth-covered control bunker to walk into, propellant tanks behind berms, pipe racks, burn pond and flare, cameras, beacons, fence, gate and sign (79319b5)
- rover proving grounds ground: hills, banked turns, whoops, a hill-climb lane, craters, as a terrain height map (ec95ee9)
- launch complex roads with kerbs, junction mouths, centre lines, cart symbols, zebra crossings, drains and sign posts; spurs to the proving grounds and the engine test site; a ringed plaza with the emblem, flags and the Whisker 0 rocket; charging posts and P signs at every parking row; tree groups and a forest edge (e982da7)
- the VAB comes alive inside: a gallery round the launch platform with gates, stairs and the design station; four pairs of work decks on arched brackets with telescoping bridges, lamps and tool cabinets; lift masts and stair towers; two bridge cranes on a ring girder with a hook and lifting beam; two rocket stages on cradles, an engine on its dolly, fairing halves, a payload in its clean tent; the foreman's glass office, racking, a forklift, a tug, scaffolds and gas bottles; painted, worn and stained floors (6937c34)
- Mission Control's atrium becomes a garden: planted islands with oak benches, a live oak and tall palms past the deck's edge, a living wall, ivy on the ribs and the stair, a basin with stones, paths, an exhibition, a kiosk and a second lounge; a cube farm of 56 desks with lockers, a library, a phone booth and a nap corner; eight mission patches; navy carpet, back rooms, the flight director's office and soft lamps upstairs (92963e6)
- the launch complex's flattened ground grows to 640 m around the larger site, clear of trees out to 430 m (71d9dd5)
- golf carts look used: dusty wheel arches and sills, a scuffed floor mat, a steering wheel worn shiny and seats polished by paws (c09d20f)
- kittens stand and walk on the launch complex, visit any of its places from a new window, and stand on landed craft (41a415b)
- truer launch complex surfaces: the pad deck without repeating scorch, dark spalled and sooted firebrick with uneven joints, formwork panels, tie holes, trowel marks and hairline cracks in the concrete, rails without a repeating stain, greyed asphalt, finer carpet and an even lawn (49eeded)
- Science Center with a clean room where rovers and a probe are being built, open labs, a rover test yard and a visitor corner (2cd1124)
- the Parkes telescope stands at the launch complex's ground station, turret and bowl ready to turn, with its fenced yard, control hut, cable trench and gate sign (94e2d9b)
- Astronaut Hall crews hang their mission patches on the corps wall, bunk rooms get reading chairs, wardrobes and laundry, the common room a table-tennis table and a reading corner, medical a second bed and a stretcher, and the training hall a marked walkway and brighter night lights (cfbf0f4)
- real lettering and the emblem on the locomotives and the launch platform, piping and cable loops under its deck, a deck worn without repeats (e4b6fca)
- golf carts for kittens in white, blue and orange, with a rear-facing bench, Meow Space Center canopy, windscreen, lamps and number plate, and their body, wheel and axle as parts for driving (7f14394)
- drive, steer and brake rovers over test courses (9ca916e)
- the Astronaut Hall gets its training hall and crew quarters: a turning centrifuge in its pit, the buoyancy tank with portholes and a sunken capsule, a capsule simulator on six legs, the gimbal trainer, a climbing tower with a cat tree's manners, gym, suit-up room, medical corner, bunk rooms, kitchen, the long table, the common room and the wall of the astronaut corps (20e8e7f)
- live oaks with Spanish moss, cabbage palms, shrubs, monstera, palmetto and fern for the launch complex's beds, and kitten-size bollards, path lamps, benches, bike racks, charging posts, bins and flag poles (fa08ea7)
- Mission Control's screen banks hang out over the atrium so every seat on the left sees the VAB through the glass, and the pad stays clear from every seat (70a90ab)
- Mission Control's interior: the atrium with its grand reception desk, lounge, coffee bar, planting beds, hanging probe and capsule; the cube farm and meeting rooms; the sweeping stair; the floating second floor on arched white steel ribs; the control room's curved console tiers, viewing seats, screen banks and gallery to the VAB (32e0864)
- rover metal reads as metal in sunlight, whites no longer blow out, sharper big parts (28eaa97)
- rover wheels steer around one turning centre and a traction aid keeps them from spinning out (3c54b80)
- brighter floodlights along the railway and less soot on the launch platform's deck (6dd3953)
- real surfaces for the launch complex: board-marked and polished concrete, the scorched pad, firebrick, pavers, asphalt, terrazzo, carpet tiles, painted steel, grating, hazard stripes, oak slats, ceiling panels, red test sand, ballast, rails, glass and lawn (79fb95d)
- the launch platform, its two switcher locomotives and the double track to the pad, modelled and textured (11fae79)
- the launch complex's shared pictures: mission control screens, the Meow Space Center emblem, safety signs, room and direction plates, office and workshop props, and plants (baf63f5)
- office furniture for the launch complex: control consoles with three screens, task chairs, cubicles, theatre seats, sofas, tables, stools, filing cabinets and desk things (1470cdb)
- the bubbles open onto wide curved steps with cart ramps, glass doors and a canopy, beds and benches line their plinths, and the VAB wears a deep portal, warning lights and the Meow Space Center emblem and lettering (a3e3122)
- floors of many pieces feel like one, and wheels find rock contacts faster (0616a55)
- rovers climb kerbs, stairs and rocks and never pass through a boulder at any speed (b55c5f1)
- the bubbles get the Spheres' bone-white frame of rounded pentagon cells inside flat net-glass panes, crown rings, ring beams and a clear glass wall to the VAB (5c8012e)
- launch pad LC-1 with its flame trench, steel deflector, service tower and swing arms, lightning towers, water tower, propellant farm, ramp, bunker and sign (35a8161)
- rovers with working suspension over rough ground (37d973b)
- the bubbles' glass panes are drawn with their grey bars, gaskets and steel node stars (8d088fc)
- rovers sense the ground and boulders around their wheels in every physics step (2b66468)
- the launch complex lights its rooms, gallery and paths, brighter as night falls (1e102e0)
- launch complex buildings, pad and trees cast shadows in the sun (8619c42)
- rovers read the ground around them from the game's own terrain heights (f0faff8)
- launch complex screens and lamps glow, and its glass reflects like glass; stock pads look exactly as before (ad11c52)
- Spring Wheel modelled and textured after the shape-memory spring tyre (ce3cfe4)
- the launch complex is drawn: its buildings, pad and props appear on the site, culled by view and distance (813c851)
- Mesh Wheel modelled and textured after the Lunar Roving Vehicle's woven wire wheel (b9b7c8b)
- wheels that feel boulders from every side (b533b1e)
- the launch complex site on Earth: two launch pads, ground flattened at one height, trees kept off (bbd224e)
- Dune Frame modelled as a welded desert-racer tube frame with a lamp-bar roll hoop, floor pan, battery tray and skid plate (a0b68b9)
- camera mast modelled after the Mars rovers' remote-sensing masts (7ed7458)
- rocker-bogies modelled after Curiosity, Perseverance and Spirit (6581c25)
- launch complex system with its site frame and ground survey; site chosen near Cape Canaveral (f659be6)
- Rover Frame L modelled after the Lunar Roving Vehicle's truss frame, with beaded floors, foot rests and an open battery bay (23a9963)
- Rover Body M modelled as a white riveted electronics box with pivot pads, harnesses, vents and the differential bar (aa859ce)
- wishbone corners modelled after the Moon buggy and desert race trucks (ba981bf)
- launch complex core: layout, rail path, platform and dish motion, bays, scene file, culling and pointing (158a64e)
- Rover Body S modelled as a gold-blanketed electronics box under a carbon deck with an insert grid (2c53e5c)
- rover batteries as white sealed packs with ribs, booted terminals, cables and handles (eaeffe1)
- sharper core textures, with no texels spent on faces nobody sees (c00da74)
- wheels that press, grip and dig in soil (52749f6)
- Scout Wheel modelled and textured after Spirit and Opportunity's (2a694b6)
- four hub motors modelled after real rover and road drives (ead1bde)
- rover cores modelled as rugged avionics boxes with a raised arrow, FWD mark and lit nose (67a50e1)
- Fine-Tread Wheel modelled and textured after Perseverance's (aaaa96a)
- rover wheels, motors, suspensions and bodies as parts (53c41be)
- Chevron Wheel with a bright machined hub, believable wear and grousers that catch the light (a3f9d8e)
- judge rover models in bright daylight with a sky to reflect (b3d3b9c)
- the Chevron Wheel, modelled and textured after Curiosity's (4669b6d)
- block-out models of every rover part at true size (52f3e76)
- start the pre-game mod with its systems and contracts (1f3022f)

### Fixes

- the VAB's walls keep their shading at night instead of glaring at the foot (7163b8b)
- the pad tower is lit for anyone looking across the field at night, and the Astronaut Hall no longer glares (5a530eb)
- softer lamps at the launch complex: no more white blobs, lit steps, brighter rooms and dusk (dc3f996)
- the blue golf cart is blue when you drive it (3b77777)
- rovers no longer hang on rocks on their wheel hubs with the wheels in the air (4d18905)
- a wheel pressed deep into a rock is pushed out the shortest way (78c8c08)
- small rovers pull away on Earth without their wheels chattering and spinning (1f9a5a1)
- a rover told to drive is taken off rails again instead of standing still (4732576)
- a rover driving when the game was saved drives on after loading (a507178)
- parked rovers and golf carts on Earth come to rest, so time compression runs at full speed (c08d436)
- parked rovers and golf carts on Earth come to rest, so time compression runs at full speed (d310668)
- the vehicle editor stands in a well lit VAB, and kittens that fall through the ground are put back (946f315)
- seated kittens weigh on the rover, and a loaded rover drives again (4c633da)
- parked golf carts survive time compression and are never doubled (8af5472)
- a rover's weight follows its crew and cargo (dd855ea)
- steadier rover HUD and readouts, no battery drain from parked rovers (a21643a)
- carts and kittens no longer catch on a lip at the head of the pad ramp (1f13a27)
- rovers pull away gently by default, at each motor's own speed change (9548622)
- a craft carrying a rover keeps its own keys, and saved rover settings are never lost (1f4b654)
- a rover that loses a part goes on smoothly with what it has left (6bf58b6)
- the launch complex's buildings show in the vehicle editor instead of drawing black, and the build direction stays set for the whole session (26448ff)
- the rover HUD starts beside the navball instead of over it, and rovers left standing go on rails (a25d4c5)
- a rover that gave up stays off after losing a part until you switch it on again with T (bfefe04)
- a braked rover parks after a second instead of seeming to tremble (dcbd334)
- the Dune Runner's suspension arms stay on their ball joints over the whole travel (5990365)
- rovers pull away on the Moon without spinning their wheels, and the big ones get going faster (c9695f1)
- heavy rovers no longer bounce off their wheel rims when the game runs slowly (c89dc86)
- wheels pressed onto rock edges no longer jolt sideways, and a wheel stuck in a rock leaves by its shortest way out (ceb262a)
- rovers plough through loose rocks at desert speed, and tyres bottom out on their rims against rocks (53ea1bd)
- wheels against round boulders give the same contact every time, found faster (729e52a)
- wheels meeting a kerb edge or a rock no longer jolt at the moment they touch (ba36bcb)
- the set speed waits a quarter second at zero, no step longer (c7a27e7)
- rover tyres bottom out on their rims instead of folding flat in hard landings (6d3beee)
- kittens walk from the plaza onto Mission Control's and the Science Center's entrance ramps and from the road onto the pad ramp without a step; palms in the atrium keep their fans clear of the gallery (87ccb9b)
- rocks thrown at a rover are met on first touch, failed steps leave no ruts and push nothing (c37509e)
- wheels touching and pressing into rocks get steadier contacts at a fraction of the cost (ca67a01)
- Mission Control's palms keep their crowns clear of the deck and gallery walks; smooth river stones in the basin (462a2b0)
- the rover lab's driver holds the course line and the rover checks give the right reasons (9f09d79)
- hard landings no longer bury rover wheels deep in soft soil (a04303d)
- the rover lab turns rovers as the game does and checks the shipped motors (91c4ff4)
- rovers parked on a slope stay put instead of bouncing and creeping downhill (bbdba27)
- rover motors stay within their power, parked rovers let go when steered, ride height works (804d388)
- wheels keep their hold on a rock when its contact slides, splits in two or merges (334c799)
- loose boulders a rover clips on the corner turn away, and fast or spinning rocks are met in time (3650705)
- wheels pressed hard into kerbs and plates are pushed out smoothly, the way they came (f420467)
- braked wheels across earth and mars slopes no longer creep by rounding (cdccf29)
- tumbling rovers keep their spin through the game's own physics step (d446573)
- stencilled lettering on the launch complex machines shows up and reads the right way round, and black rubber gathers grey dust instead of brown grime (c2c6e44)
- a wheel pressed deep into old ruts no longer stops the physics of every vehicle nearby (968c8af)
- launch complex scripts find their own bake and preview before the rover art's (c5adb3e)
- rover ground stays true on slopes far from where the map began, and craft above ground cost almost nothing (57a6cf5)
- launch complex indoor pieces on atlas cells split without losing their faces (24e5c94)
- Mesh Wheel straps follow the round tread, so no light square shows where two arms cross (144df65)
- atlas cells and named surfaces keep their faces when the mesh gains its layers (84a10ae)
- wheels hold on slopes without creeping and stop rocking back on their own bow wave (c247feb)
- VAB portal and walls keep out of the opening; kitten walks and craft clearance pass (3a9d811)
- soil shears plastically, so wheels settle instead of swinging on it (ab74725)
- rover parts match their finished models: new joints, full colliders for the open frames, glowing core lamps and clearer editor icons (73e6680)
- wheels climb out of the pits they dig and feel no seams in their ruts (bcf7fd0)
- rover suspensions carry their moving mass where it moves; cores, batteries and the camera mast also fit on nodes (2e609d2)
- parts baked from several pieces no longer smear colour into each other's texels (36167a0)
- keep systems apart in every way and never let the clock freeze (2358dfa)

### Performance

- a far smaller download and less video memory: every texture is compressed (16e748b)
- wheel soil contact costs a fifth less, and wheels in the air cost almost nothing (6684e90)
- rover wheels remember where they last met each boulder and floor tile (4f1ca2c)
