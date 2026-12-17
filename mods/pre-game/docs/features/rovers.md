---
type: Requirements
title: Rover feature set
description: Everything rovers must do, as the owner asked for it, with its state, where it is specified and what proves it.
tags: [rovers, features, requirements, pre-game]
generated: { by: claude-code, at: 2026-12-16T03:40:00Z }
status: stable
---

This page is the defined feature set. Code, tests and other pages may change; what a row promises may not, unless the owner says so.

# Keeping it

* A new or changed wish of the owner gets its row here in the same commit that first acts on it, also when it came up in passing. The
  newest wish wins: change the row and note it under "Changed wishes".
* Before changing rover code, read the rows it touches. A change that breaks one is a defect, whatever the tests say.
* State: **planned**; **partly** (what is missing is named); **built** only when the proof named in the row has passed. Set it back when
  the proof fails.
* Rows say what the player gets. How it works belongs in the linked page. Ids are never reused.

# Physics

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| P1 | Wheels press into soil and grip by terramechanics: sinkage, slip, ruts, load. Never sliding as on ice | partly. Parked Surveyor and Hauler wheels stay within 25% of Bekker sinkage for ten simulated minutes. The Surveyor measures 15.7–18.5 mm on the 4.3° lunar test slope. Energy, traction and rut checks pass. The in-game `stand` run still varies in load balance and sinkage ([R14](../rovers/known-issues.md#r14-the-in-game-stand-check-still-misses-load-sinkage-and-timing-limits)). | [physics](../rovers/physics.md) | headless suite; `stand`, `roll` |
| P2 | Wheels meet the real collision shapes of terrain and boulders from every side and roll over them as momentum, suspension and wheel size allow | built. In `boulder` all three stand-ins contacted real Moon boulders with no fallback. The deep-contact checks pass their original limits. The worst difference from the shortest exit direction is 0.099 mm in the 200-rock sweep. | [physics](../rovers/physics.md), [integration](../rovers/integration.md) | headless suite; `boulder` |
| P3 | No collision is ever missed, at any driving speed | partly: `moon7` 2026-12-16: all seven ready-made rovers 50 to 67 m on the Moon at up to 7.3 m/s in an earlier run. On main `eb5940a` the Scout stopped at a rock after 36.2 m with no fallback or fault ([R13](../rovers/known-issues.md#r13-the-scout-stopped-at-a-rock-in-the-moon-distance-check)). `ridge` landing from a 6.4 s flight, `planets` Dune Runner at 19 m/s on Earth: no fallback, no fault; `boulderfield` Surveyor and Moon Buggy over a boulder (4 and 26 steps with a wheel on rock), no fallback. Open speed coverage in [R9](../rovers/known-issues.md#not-proven-yet). | [physics](../rovers/physics.md) | headless suite; final runs on the Moon and Mars |
| P4 | Very cheap: typical six-wheel step 60 us, worst 250 us, nothing allocated per step | partly: in the game (`perf` 2026-12-16, vsync off, 1920x1080, low graphics) frame time 2.17 ms with no rover, 2.61 ms with five driving (+0.44 ms); step 53 to 113 us mean per rover, solver 44 to 99 us; our step hooks allocate nothing per step (3960 B once in 600 frames), the main-thread frame 19 KB per 600 frames. all five rovers step (680 steps each in the window); a driven rover the game had put on rails is now taken off rails again (4732576) | [physics](../rovers/physics.md) | benchmarks; `performance` |
| P5 | One soil for each body, invented where unknown; one kind of dirt for all of Earth | built | [physics](../rovers/physics.md) | headless suite |
| P6 | Flight, landing and tipping follow mass, centre of mass and spin: big rovers can jump ridges at silly speeds | partly: `ridge` 2026-12-16: the Dune Runner leaves a Moon ridge (rise 3.2 m, drop 11.2 m) at 20.65 m/s, flies 6.4 s, lands, tilts up to 50 deg and comes to rest on its wheels by physics, no fallback, no fault (picture `dune-runner-after-the-jump`); the first try hit a boulder on the run-up at 25 m/s and stopped from 24.5 to 10.8 m/s, also physics | [physics](../rovers/physics.md) | `ridge-jump` course; `ridge` |
| P7 | Each wheel type behaves by its own numbers: woven mesh soft, machined wheels rigid | built | [parts](../rovers/parts.md) | headless suite |
| P8 | A damaged rover keeps working with the undamaged wheels, motors and suspensions it has left, with physics that fit what remains | partly: a rebuilt rig takes over the old one's wheel spin, steering, soil and travel, matched by the game's part ids (PartLossTests, 2026-12-16); in the game a Hauler stand-in loses a wheel (`damaged`: 4 to 3 wheels, 10.2 m in 5 s), a motor (`functions`: 5 of 5 driven, 2.27 m in 3 s; switched off it stays off) and a corner (4 wheels, 1.22 m in 3 s), no fallbacks. A broken-off piece driving on is not shown ([R8](../rovers/known-issues.md)) | [integration](../rovers/integration.md) | headless removal of each part; lost wheel, lost motor and crash scenarios |
| P9 | Rovers hit each other and other craft as solid bodies and can lose parts (seen and approved by the owner, 2026-12-16) | partly: `collide` 2026-12-16: at 7.6 to 20 m/s the rammer's wheels climb the other rover and nothing breaks; at 25 m/s parts break (Parked 18 to 7 parts, the rammer in 4 pieces), at 30 m/s both shatter; no fallbacks. A piece with core and wheels driving on is not yet shown (P8) | [integration](../rovers/integration.md) | `collide` |
| P10 | Keep the session usable when the native physics solver returns an invalid state in a rover's physics group | automatic checkpoint recovery for an isolated rover and a pause for a shared group | injected managed readback faults | [integration](../rovers/integration.md#native-physics-recovery), `rover-native-recovery`, `rover-native-recovery-fallback`, `rover-native-shared-recovery` |
| P11 | Reset a stuck rover from its HUD | resets the wheel solver and reseats the rover from a half-metre lift | in-game pointer checks while driving and while paused with the solver suspended | [integration](../rovers/integration.md#hud-while-a-rover-is-controlled-on-or-near-the-ground), `rover-hud-vehicle-reset`, `rover-hud-reset-solver-off` |

# Building

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| B1 | Rovers are built from separate parts: cores, chassis, suspensions, motors, wheels, batteries, mast | built | [parts](../rovers/parts.md) | editor pictures |
| B2 | A rover core, tiny and regular, makes a craft a rover and sets its forward direction | built: the core takes the keys in the game (`drive`, 2026-12-16); a craft without one does not | [parts](../rovers/parts.md) | `stand`; driving scenarios |
| B3 | Cores, motors, suspensions and wheels work on any body, also of stock tanks, panels and struts | built: the Plank (stock panel) and Tank Crawler (stock tank) rolled 50 m and climbed a boulder in the game (`roll`, `boulder`, 2026-12-16) | [parts](../rovers/parts.md) | Plank in `roll` |
| B4 | Small, medium and large, from small robots to large crewed rovers; crew sit in our own seats (D15) or Wing Walker's beach chairs | partly: seven ready-made rovers from 13 kg (Plank) to 587 kg (Dune Runner); the Moon Buggy and Dune Runner seat two kittens, 50 kg each (`crew` 2026-12-16, picture `moon-buggy-crewed`); no large crewed rover beyond those | [parts](../rovers/parts.md) | each ready-made rover driven |
| B5 | Ready-made rovers to load in the editor | built: all seven (Scout, Surveyor, Hauler, Moon Buggy, Dune Runner, Tank Crawler, Plank) load from the rover window with every wheel driven (`window`, `moon7` 2026-12-16: 6/6 or 4/4 driven, masses 13 to 587 kg); none needs another mod since D15 | [integration](../rovers/integration.md) | `editor` |
| B6 | Models after real NASA rover wheels and suspensions; photographs, their credits and the .blend files stay in the mod | built | [art](../rovers/art.md) | `art/check.py` |
| B7 | Metal and paint are a little worn: grime, scratches, imperfection, not overdone | partly: baked, not judged in the game | [art](../rovers/art.md) | fidelity pass |
| B8 | Parts are data: every property (mass is the part's own) is in part XML, and asset-only mods by others just work | built: `sample-wheel` 2026-12-16 (an asset-only wheel with four attributes drives a 6-wheel rover 1.12 m/s, picture `sample-wheel-rover-driving`), ArchitectureTests, check-parts (every number the same as the last JSON); a non-finite number in part XML refuses that part only (ReviewTests). The lab and physics tests still read a JSON written from the XML | [contracts](../contracts.md) | sample wheel mod; architecture test |

# Driving

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| D1 | Crewed and uncrewed rovers drive from the keyboard: WASD, with Q, E, H, J, N, I, K, L and others for the rest | partly: every key through the game's actions in the game: WASD, Q/E, H/N, X, Space, T, Shift (`drive`), J/L 1.32 rad/s on the spot and I/K ride height -1 to 1 (`functions`); crewed Moon Buggy and Dune Runner drive from the keyboard (`crew`: 3.86 m in 4 s with 100 kg of kittens). A rover carried by a rocket leaves the rocket its keys on the pad, in flight and in orbit (`carried`) | [integration](../rovers/integration.md) "Keys" | driving scenarios |
| D2 | W and S turn the motor speed up and down; released, the rover keeps driving at that speed | built: `drive` 2026-12-16 (W ramps to 1.53 m/s in 3 s, kept 1.7 with no key, rover at 1.49 m/s) | [integration](../rovers/integration.md) "Keys" | headless suite; driving scenarios |
| D3 | Holding W or S through zero waits 500 ms before changing direction | built. The `functions` scenario measured 0.532 s and 0.530 s in the two directions with frame scheduling. | [integration](../rovers/integration.md) "Keys" | headless suite; `functions` |
| D10 | Pulling away with W grips instead of spinning the wheels; Shift gives full power and lets them spin | partly: the motors' `SpeedChange` defaults (S 0.25, M, L, XL 0.5 m/s per second) from the lab's slip-from-rest runs; Tank Crawler after 8 s of W on the Moon 3.62 m/s in the game against 3.65 in the lab (`moon7`); headless `Pulling_away_with_W_does_not_spin_the_wheels` passes; Shift not run in the game ([R10](../rovers/known-issues.md)) | [physics](../rovers/physics.md) "Drivetrain" | headless: slip from rest on every soil |
| D11 | Each motor has two settings of the player, in the editor and while driving: its maximum speed, up to what the part can do, and how fast W and S change the speed per second. Saved with craft and game | built: `motor-settings` 2026-12-16 (max 2 m/s and 0.5 m/s2: set speed 1.04 after 2 s, 2 at 5 s; lowered to 1, 1.49 a second later; game save/load and a design saved in the editor bring back 1.5 m/s and 0.7); MotorSettingsTests; in the rover window in flight and, for all motors, in the editor (`window`). The defaults are each motor's `SpeedChange`; the 4 s rule is gone | [integration](../rovers/integration.md) "Motor settings" | settings and save tests; driving scenarios |
| D12 | Several rovers drive at the same time: one with a set speed keeps driving when the player controls another vehicle | built: `multi` 2026-12-16 (0.5 and 1 m/s kept within 2 % with control on another rover and on a non-rover craft; control to Earth: the far rover keeps its bubble and drives on) | [integration](../rovers/integration.md) "Keys" | two rovers, control switched between them |
| D4 | A HUD while driving: motor speed, turn radius and steering, lamps for brake, slip, wheels off the ground and charge | built: `drive` 2026-12-16 (fixed size checked in every state, picture `hud-default-place`) | [integration](../rovers/integration.md) "HUD" | HUD scenario |
| D5 | The speed is a vertical bar that fills, and can be clicked and dragged | built: `drive` 2026-12-16 (click at top 1.7, wheel 1.2, right click 0) | [integration](../rovers/integration.md) "HUD" | HUD scenario |
| D7 | The HUD has a fixed size and fixed places for every text and lamp: nothing moves or flickers when values change | partly: a fixed line under the lamps for why the rover does not drive, sized for the longest reason (size test) | [integration](../rovers/integration.md) "HUD" | size test; HUD scenario |
| D13 | The HUD and the rover window say why the keys do nothing: no power, no signal (an uncrewed rover out of comms range has attitude control only, the game's rule), no crew able to drive, switched off, wheels off the ground | built: order of reasons unit-tested (`HudTests`); `signal` 2026-12-16 (uncrewed Surveyor on the far side of the Moon: AttitudeOnly, HUD "NO SIGNAL", picture `hud-no-signal`) | [integration](../rovers/integration.md) "HUD" | `HudTests`; `signal` |
| D14 | Two kittens on the Moon Buggy or the Dune Runner do not clip into each other; a plate that widens the seating and seats over the sides are fine | built (2026-12-16): the seats stand 0.92 m apart (were 0.58) on a stock 2 x 0.5 m plate across the frame, on the Dune Frame across the upper side rails | `tools/make-ready-made.py` (`two_seats`) | scenario `crew` (pictures), lab courses |
| D15 | "i want to model new rover seats that dont require wing walker to be present as well so the player has built-in options. they can be simple mesh chairs similar to wing walker but styled like rover seats" | built (2026-12-16): Rover Seat (after the Lunar Roving Vehicle's: aluminium tube, nylon webbing, lap belt; 7 kg) and Rover Bucket Seat (mesh cloth, harness; 14 kg), marked `PreGameSeat` so their kittens show in helmets; on the Moon Buggy and the Dune Runner. Both rovers carry and drive with two kittens. A Moon Buggy wheel hub can move more than 5 cm during a crew change ([R4](../rovers/known-issues.md#r4-the-parked-moon-buggy-can-move-more-than-5-cm-during-a-crew-change)). | [parts](../rovers/parts.md) "Seats", [art](../rovers/art.md), [making-parts](../rovers/making-parts.md) `PreGameSeat` | scenarios `crew`, `open-seats` with `--mod pre-game` |
| D16 | "you can make these chairs SIGNIFICANTLY shorter by making the legs be very very short, just like a little bracket for mounting" (kittens have stubby legs and sit on the flat part) | built (2026-12-16): both seats on brackets, the pan 6 cm above the deck (was 30) | [parts](../rovers/parts.md) "Seats" | `art/check.py`; scenario `crew` (pictures) |
| D6 | Wheels, arms, springs and steering are seen moving | partly: 32 sub-parts posed every step (`drive`), Hauler steering pictured; arms meet their ball joints within 3 cm over the whole travel (PoseTests); coil and tie rod aim, not stretch | [integration](../rovers/integration.md) "Looks" | `rovers` shot list |
| D17 | Clicking the brake control on the rover gauge sets the commanded speed to zero | built. The in-game pointer check clears the set speed and W resumes driving. | [integration](../rovers/integration.md) "HUD" | `drive` |
| D9 | The HUD can be dragged anywhere, keeps its place, and starts where it does not cover the rover | built: default on the bottom edge right of the navball, or on top of it where the screen is too narrow (`drive` 2026-12-16 at 1920x1080 and 1280x720, pictures `hud-default-place`, `hud-default-place-1280x720`); dragged in the game (`functions`: grip from 563,860 to 396,660) and kept (HudTests) | [integration](../rovers/integration.md) "HUD" | settings test; HUD scenario |
| D8 | Soft wheels (mesh, spring) are seen flattening on the ground and over rocks, if it costs next to nothing | built (2026-12-16) with the game's part dents, on by default: no measurable cost; barely visible at Moon weight, and at Earth weight the hub flattens a little too, which the owner accepted; off with `rover.softWheels` or the game's deformation setting | plan Task 9c | `shots/soft-wheels.json`, `scenarios/soft-wheels-perf.json` |

# Time compression

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| T1 | A rover that is off, parked or unused leaves time compression alone at every speed | partly: `parking` 2026-12-16 (with the body put to sleep, d310668): on rails 1.03 to 1.09 s after standing on the Moon, Mars and Earth, flat and on 2 to 3 m over 20 m slopes; a parked rover on Earth leaves 1000x alone (996x against 996.5x for a plain craft) and on the Moon (`warp`: 992.8x against 992.2x); a push from a second rover wakes it (moved 3.7 m, simulated again); `carried`: never held on a rocket. W wakes a parked rover at once (Moon: off rails three frames after W). The pushed Earth rover refused the keys because the game gives it no control there: no signal (authority AttitudeOnly, signal Lost), as for any probe. 10 000x and more is stopped by the game's own probe-power alert in these tests | [integration](../rovers/integration.md) | parking and orbit scenarios |
| T2 | A rover in use slows the clock only as far and as long as its physics needs; the chosen speed stays and comes back | built: `drive` 2026-12-16 (100x chosen: 9.99x measured with W, back to 85.7x when parked) | [integration](../rovers/integration.md), [contracts](../contracts.md) | driving at high compression |
| T3 | Rovers can be switched on and off | built: `drive` 2026-12-16 (T off: set speed 0, keys dead, clock free; T on again) | [integration](../rovers/integration.md) | driving scenarios |

# Lasting

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| L1 | All of it is a stopgap that can be taken out when the game has its own, behind clear interfaces | partly: kept behind the game adapter (`rovers/game`) and the game-free physics (`rovers/physics`, ArchitectureTests 12/12); the game's own rules are used, not changed (parking rail rule, crew mass added on our side only); judged in the final review | [contracts](../contracts.md), [rovers](../systems/rovers.md) | architecture tests |

# Changed wishes

* 2026-12-16: a rover stopped when the player took another vehicle (our choice, not a wish); now it drives on (D12).
* 2026-12-16: W and S were throttle while held; now they set a speed that stays (D2).
* 2026-12-16: the wait at zero was 400 ms into reverse only; now 250 ms both ways (D3).
* The W/S wait at zero is now 500 ms in both directions. The gauge brake sets speed to zero on click (D3 and D17).
* 2026-12-16: crew sat in Wing Walker's beach chairs; now the mod has rover seats of its own (B4, D15, D16).
* 2026-12-16: part numbers were a JSON file of the mod; now part XML (B8).
