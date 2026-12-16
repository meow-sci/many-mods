---
type: Requirements
title: Rover feature set
description: Everything rovers must do, as the owner asked for it, with its state, where it is specified and what proves it.
tags: [rovers, features, requirements, pre-game]
generated: { by: claude-code, at: 2026-12-16T03:40:00Z }
status: draft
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
| P1 | Wheels press into soil and grip by terramechanics: sinkage, slip, ruts, load. Never sliding as on ice | partly: Moon sinkage 3 to 4 cm against about 1 cm expected | [physics](../rovers/physics.md) | headless suite; `stand`, `roll` |
| P2 | Wheels meet the real collision shapes of terrain and boulders from every side and roll over them as momentum, suspension and wheel size allow | partly: in the game (2026-12-16, `boulder`) all three stand-ins put a wheel on a real Moon boulder (15 to 34 hits, Surveyor tilt 3.5 deg) with no fallback; force jumps on some rocks still open headless | [physics](../rovers/physics.md), [integration](../rovers/integration.md) | headless suite; `boulder` |
| P3 | No collision is ever missed, at any driving speed | partly: headless only | [physics](../rovers/physics.md) | headless suite; final runs on the Moon and Mars |
| P4 | Very cheap: typical six-wheel step 60 us, worst 250 us, nothing allocated per step | partly: 75 us headless; in the game 74 to 91 us mean, worst 177 to 321 us (`roll`, `boulder`, 2026-12-16) | [physics](../rovers/physics.md) | benchmarks; `performance` |
| P5 | One soil for each body, invented where unknown; one kind of dirt for all of Earth | built | [physics](../rovers/physics.md) | headless suite |
| P6 | Flight, landing and tipping follow mass, centre of mass and spin: big rovers can jump ridges at silly speeds | partly: headless only | [physics](../rovers/physics.md) | `ridge-jump` course; `dune-jump` |
| P7 | Each wheel type behaves by its own numbers: woven mesh soft, machined wheels rigid | built | [parts](../rovers/parts.md) | headless suite |
| P8 | A damaged rover keeps working with the undamaged wheels, motors and suspensions it has left, with physics that fit what remains | partly: a rebuilt rig takes over the old one's wheel spin, steering, soil and travel, matched by the game's part ids (PartLossTests: three rovers, each wheel, motor and suspension in turn and 200 random sets, 2026-12-16); `damaged` 2026-12-16: a Hauler stand-in loses a wheel in flight (editor), 4 to 3 wheels, drives on 10.2 m in 5 s, no fallbacks | [integration](../rovers/integration.md) | headless removal of each part; lost wheel, lost motor and crash scenarios |
| P9 | Rovers hit each other and other craft as solid bodies and can lose parts (seen and approved by the owner, 2026-12-16) | partly: `collide` 2026-12-16: at 7.6 to 20 m/s the rammer's wheels climb the other rover and nothing breaks; at 25 m/s parts break (Parked 18 to 7 parts, the rammer in 4 pieces), at 30 m/s both shatter; no fallbacks. A piece with core and wheels driving on is not yet shown (P8) | [integration](../rovers/integration.md) | `collide` |

# Building

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| B1 | Rovers are built from separate parts: cores, chassis, suspensions, motors, wheels, batteries, mast | built | [parts](../rovers/parts.md) | editor pictures |
| B2 | A rover core, tiny and regular, makes a craft a rover and sets its forward direction | built: the core takes the keys in the game (`drive`, 2026-12-16); a craft without one does not | [parts](../rovers/parts.md) | `stand`; driving scenarios |
| B3 | Cores, motors, suspensions and wheels work on any body, also of stock tanks, panels and struts | built: the Plank (stock panel) and Tank Crawler (stock tank) rolled 50 m and climbed a boulder in the game (`roll`, `boulder`, 2026-12-16) | [parts](../rovers/parts.md) | Plank in `roll` |
| B4 | Small, medium and large, from small robots to large crewed rovers; crew sit in Wing Walker beach chairs | planned: ready-made craft | [parts](../rovers/parts.md) | each ready-made rover driven |
| B5 | Ready-made rovers to load in the editor | partly: `window` 2026-12-16: Scout, Surveyor, Hauler and Dune Runner load from the rover window and have 4 or 6 driven wheels; they are the part test craft, not yet the lab's ready-made designs (no Moon Buggy, Plank, Tank Crawler) | [integration](../rovers/integration.md) | `editor` |
| B6 | Models after real NASA rover wheels and suspensions; photographs, their credits and the .blend files stay in the mod | built | [art](../rovers/art.md) | `art/check.py` |
| B7 | Metal and paint are a little worn: grime, scratches, imperfection, not overdone | partly: baked, not judged in the game | [art](../rovers/art.md) | fidelity pass |
| B8 | Parts are data: every property (mass is the part's own) is in part XML, and asset-only mods by others just work | built: `sample-wheel` 2026-12-16 (an asset-only wheel with four attributes drives a 6-wheel rover 1.12 m/s, picture `sample-wheel-rover-driving`), ArchitectureTests, check-parts (every number the same as the last JSON). The lab and physics tests still read a JSON written from the XML | [contracts](../contracts.md) | sample wheel mod; architecture test |

# Driving

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| D1 | Crewed and uncrewed rovers drive from the keyboard: WASD, with Q, E, H, J, N, I, K, L and others for the rest | partly: WASD, Q/E, H/N, X, Space, T and Shift proven by `drive` through the game's actions; J/L, I/K and crewed rovers not run | [integration](../rovers/integration.md) "Keys" | driving scenarios |
| D2 | W and S turn the motor speed up and down; released, the rover keeps driving at that speed | built: `drive` 2026-12-16 (W ramps to 1.53 m/s in 3 s, kept 1.7 with no key, rover at 1.49 m/s) | [integration](../rovers/integration.md) "Keys" | headless suite; driving scenarios |
| D3 | Passing zero, either way, waits there 250 ms before the direction changes, so stopping is easy | partly: headless only; not run in the game | [integration](../rovers/integration.md) "Keys" | headless suite |
| D10 | Pulling away with W grips instead of spinning the wheels; Shift gives full power and lets them spin | planned | [physics](../rovers/physics.md) "Drivetrain" | headless: slip from rest on every soil |
| D11 | Each motor has two settings of the player, in the editor and while driving: its maximum speed, up to what the part can do, and how fast W and S change the speed per second. Saved with craft and game | partly: `motor-settings` 2026-12-16 (max 2 m/s and 0.5 m/s2: set speed 1.04 after 2 s, 2 at 5 s; lowered to 1, 1.49 a second later; game save/load and a design saved in the editor bring back 1.5 m/s and 0.7); MotorSettingsTests. In the rover window in flight and, for all motors, in the editor (`window`: put on in the editor, the saved design spawns with 1 m/s and 0.4) | [integration](../rovers/integration.md) "Motor settings" | settings and save tests; driving scenarios |
| D12 | Several rovers drive at the same time: one with a set speed keeps driving when the player controls another vehicle | built: `multi` 2026-12-16 (0.5 and 1 m/s kept within 2 % with control on another rover and on a non-rover craft; control to Earth: the far rover keeps its bubble and drives on) | [integration](../rovers/integration.md) "Keys" | two rovers, control switched between them |
| D4 | A HUD while driving: motor speed, turn radius and steering, lamps for brake, slip, wheels off the ground and charge | built: `drive` 2026-12-16 (fixed size checked in every state, picture `hud-default-place`) | [integration](../rovers/integration.md) "HUD" | HUD scenario |
| D5 | The speed is a vertical bar that fills, and can be clicked and dragged | built: `drive` 2026-12-16 (click at top 1.7, wheel 1.2, right click 0) | [integration](../rovers/integration.md) "HUD" | HUD scenario |
| D7 | The HUD has a fixed size and fixed places for every text and lamp: nothing moves or flickers when values change | planned | [integration](../rovers/integration.md) "HUD" | size test; HUD scenario |
| D6 | Wheels, arms, springs and steering are seen moving | partly: 32 sub-parts posed every step (`drive`), Hauler steering pictured; arms meet their ball joints within 3 cm over the whole travel (PoseTests); coil and tie rod aim, not stretch | [integration](../rovers/integration.md) "Looks" | `rovers` shot list |
| D9 | The HUD can be dragged anywhere, keeps its place, and starts where it does not cover the rover | partly: default on the bottom edge right of the navball, or on top of it where the screen is too narrow; `drive` 2026-12-16 at 1920x1080 (167, 850) and 1280x720 (13, 367), pictures `hud-default-place`, `hud-default-place-1280x720`; a chosen place is kept (HudTests); drag not run in the game | [integration](../rovers/integration.md) "HUD" | settings test; HUD scenario |
| D8 | Soft wheels (mesh, spring) are seen flattening on the ground and over rocks, if it costs next to nothing | planned | plan Task 9c | pictures; frame time with and without |

# Time compression

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| T1 | A rover that is off, parked or unused leaves time compression alone at every speed | partly: `drive` 2026-12-16: parked on rails within 4 s of being left and 100x left alone (97.5x measured); a standing rover no longer seems to tremble (g dt was read as speed). Still red: the game zeroes the motionless time each step, so the rover goes on rails about 3.4 s after it stands still, not 1 s (`rover.state` `motionlessBefore` 0) | [integration](../rovers/integration.md) | parking and orbit scenarios |
| T2 | A rover in use slows the clock only as far and as long as its physics needs; the chosen speed stays and comes back | built: `drive` 2026-12-16 (100x chosen: 9.99x measured with W, back to 85.7x when parked) | [integration](../rovers/integration.md), [contracts](../contracts.md) | driving at high compression |
| T3 | Rovers can be switched on and off | built: `drive` 2026-12-16 (T off: set speed 0, keys dead, clock free; T on again) | [integration](../rovers/integration.md) | driving scenarios |

# Lasting

| Id | Feature | State | Specified in | Proof |
|---|---|---|---|---|
| L1 | All of it is a stopgap that can be taken out when the game has its own, behind clear interfaces | partly: kept so far, judged in the final review | [contracts](../contracts.md), [rovers](../systems/rovers.md) | architecture tests |

# Changed wishes

* 2026-12-16: a rover stopped when the player took another vehicle (our choice, not a wish); now it drives on (D12).
* 2026-12-16: W and S were throttle while held; now they set a speed that stays (D2).
* 2026-12-16: the wait at zero was 400 ms into reverse only; now 250 ms both ways (D3).
* 2026-12-16: part numbers were a JSON file of the mod; now part XML (B8).
