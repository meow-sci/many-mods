---
type: Test Guide
title: Testing HOME2 in the game
description: The harness layer, the home2.* bridge commands and what each scenario proves.
tags: [testing, harness, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

How the harness works: [docs/test-harness.md](../../../docs/test-harness.md). This mod's layer is [../ksa-agent.json](../ksa-agent.json).

```sh
harness/ksa-agent --mod home2 launch --build
harness/ksa-agent --mod home2 run <scenario>
```

# Bridge commands

| Command | What it does |
|---|---|
| `home2.state` | Startup error, how often each patch ran, faults, settings, warp, and per drum its spin, axis, ports and rails |
| `home2.launch` | A turning drum into orbit; takes control of it |
| `home2.places`, `home2.spawn` | What can be put where, and putting it there |
| `home2.spin` | A new spin, at once or over some seconds |
| `home2.approach`, `home2.undock` | A ship in front of one of the hub's ports, closing in; and letting it go |
| `home2.inside`, `home2.bodies` | One body, or all, in the drum's frame: phase, slip, height, g, distance moved since a mark |
| `home2.trace` | A body's motion every frame for some seconds |
| `home2.measureWarp` | Sets a time warp and measures what is reached, with the solver's own account of its steps |
| `home2.park`, `home2.unpark` | Switches and thresholds of parking; letting go |
| `home2.balls`, `home2.popUp`, `home2.flights`, `home2.rolling` | The balls, throwing things up, flown against predicted, rolling resistance |
| `home2.window` | Opens the window, sets its pickers, returns where its controls are ([the window](window.md#in-a-test)) |

# Scenarios

`warp-matrix` and `spin-on-rails` want a fresh launch of the game: they leave its clock weeks to centuries on.

| Scenario | Proves | About |
|---|---|---|
| `spin-on-rails` | The drum alone spins steadily about its axis at any warp | 80 s |
| `corotate-g` | The game's own solver carries a probe and a kitten and they feel `omega^2 r`; parking off | 25 s |
| `free-fall-chord` | A body let go halfway up flies straight and meets the floor when theory says | 15 s |
| `warp-matrix` | The table in [Measured](physics.md#measured) | 160 s |
| `many-parked` | Twelve bodies park, hold back no warp, and are where they were after centuries | 40 s |
| `unpark-no-kick` | Letting go pushes nothing | 20 s |
| `threat-unpark` | A parked body wakes before another hits it, also inside one long step at 1,000x | 25 s |
| `unpark-triggers` | Thrusters, removal, and the drum's own removal let bodies go | 30 s |
| `walk` | A kitten walks, stays upright, stops and parks | 20 s |
| `spawn-places` | Everything can be put everywhere in the list | 10 s |
| `save-load` | Parked bodies and the spin survive a save | 20 s |
| `window` | The window's main buttons, pressed with a pointer | 40 s |
| `spin-change`, `dock-outside`, `dock-inside`, `docked-thrusters`, `fly-in`, `balls`, `pop-up` | See the gap below | 20 to 70 s each |

| `rover-stand` | Scout, Surveyor and Moon Buggy, empty and with two kittens, stand on their wheels and park; compare `stance` with `rover-stance-earth` | 20 s |
| `rover-stance-earth` | The same on the launch pad, 7 m off its middle, and no step counted as aloft; needs no drum | 30 s |
| `rover-drive-axis`, `rover-brake`, `rover-turn` | 50 m along the drum; stopping from the set speed; full steering and turning on the spot | 65, 25, 30 s |
| `rover-lap` | A quarter lap with the spin and one against it, heavier and lighter by the formula | 180 s |
| `rover-park-warp` | An hour at 1,000x parked, waking on a drive command without a kick | 35 s |
| `rover-keys` | W wakes a parked Moon Buggy with a driver | 25 s |
| `rover-pop` | Landing on the wheels from 1 m (Scout) and 3 m | 20 s |

The `rover-*` scenarios and the shot list `rovers` (each rover close up on its wheels, one driving) need `--mod home2,ooo-rovers`. Kittens lost with a removed rover do not come back: after about ten runs with a crew,
launch the game afresh ("no free kitten on the roster").

> **Gap, to be filled in by whoever finishes the tests:** results of the last row.

The rover step of `spawn-places` is optional: it passes only with Out of Alignment Rovers installed.

# Without the game

`tests/Home2.Math.Tests` compiles `src/Math` alone and checks the drum frame, rest test, wall distance, inertia against the
dimensions file, spin plan, pop-up flight and rolling. `tools/gen_drum.py check` checks the generated files. Both run in CI.
