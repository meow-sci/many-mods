---
type: Test Guide
title: Testing The Dish in the game
description: The harness layer, the thedish.* bridge commands, the test craft and what each scenario proves.
tags: [testing, harness, the-dish]
generated: { by: claude-code, at: 2026-12-11T23:00:00Z }
status: stable
---

How the harness works: [docs/test-harness.md](../../../docs/test-harness.md). This mod's layer is
[../ksa-agent.json](../ksa-agent.json).

```sh
harness/ksa-agent --mod the-dish launch --build
for s in smoke steering pair bowl comms launch flyer editor small profiler beauty; do harness/ksa-agent --mod the-dish run $s; done
python3 mods/the-dish/tools/fly-to-orbit.py .harness/instances/the-dish   # ten minutes of flight, from the pad
```

# Bridge commands

| Command | What it does |
|---|---|
| `thedish.state` | Startup, patches, the window and the part's controls (with control centres for `ui.pointer`), and per dish the mode, angles, target, link, battery and the drawn boresight and pivots read back through the game's matrices |
| `thedish.point` | Manual mode at an azimuth and zenith angle; `snap` jumps there |
| `thedish.mode` | Track, Stow or Manual; `real` for the speed option |
| `thedish.window` | Shows or hides the window |
| `thedish.profiler` | The mod's rows in the game's profiler |

# Test craft

`tools/make-test-vehicles.py` writes them: `dish-alone` (the part as root), `dish-pair` (two, foot to foot), `dish-on-rocket` (the game's default
Rocket with the dish for a nose), `parkes-flyer` (the full-size part with a stock engine plate, six engines and three solar panels), `small-alone` and `small-on-rocket` (the same two with the 2 m part) and
`relay-probe` (a stock large probe core).

# Scenarios

| Scenario | Proves |
|---|---|
| `smoke` | The mod and part load, the patches are in, a dish stands still on the pad and is linked, the window draws |
| `steering` | Manual pointing, the azimuth's zero, the pivot, the limit, the short way round, both speeds, time warp, the controls in the part's own window worked by pointer, stow, save and load, the zenith pose in the editor |
| `pair` | Two dishes on one craft, the second half size and upside down: own modes, own frames, own saves |
| `bowl` | The colliders turn too: a probe dropped in the bowl rests on it and follows when it tips |
| `comms` | Range, the pad station as no target, tracking a station from 36,000 km, leaning to the limit, relaying for a probe behind Luna and the 20 kW it costs |
| `launch` | The default rocket lifts the dish, which stows itself from ignition |
| `flyer` | The full-size part with only engines and solar panels added: its tank fills, it has control with nothing unlocked, climbs straight for a minute on its autopilot, and a panel charges the battery in orbit. The panel's Deploy button is clicked where the game opens a part's window, top left |
| `editor` | The window's "Make a Orbital Parkes in Editor" button by pointer: from flight it opens the editor on the whole craft, pressed there again it adds one and replaces nothing, and the craft launches with full tanks, control and both sequences |
| `small` | The 2 m part does the same: 2 m wide, 120 kg, its own displaced volume, its own range, the same battery, scaled pivots, the controls on the part, a save, relaying, its lights, and a ride on the default rocket, stowed |
| `profiler` | No managed allocation in the frame update while turning |
| `beauty` | Nothing: pictures. Edit the `thedish.point` and `camera.orbit` before a shot to recompose it |

# Not scripted

Stacking by hand and the category's icons in the editor (the game takes no screenshots there; look, or grab the window;
`ui.pointer` can hover, pick up and drop a part: the 2 m one was stacked on the capsule that way on 6067),
the Mods menu entry (clicked by hand on 6067). The flying Parkes was also built by pointer on 6067: taken from
**Capsules**, the quad plate snapped on its foot (its nodes end up inside the tower unless it is turned over), four LR91
Sea on the nodes, one moved with the translate tool without losing its fuel, three solar panels stuck on the wall,
launched from the editor.

`tools/fly-to-orbit.py` is a program, not a scenario, because it steers by what it reads. It launches from the editor
because that fills the tank with a slightly different mix than `vehicle.spawn` (1,437 t against 1,428 t), and it leaves
its craft in orbit.

# Status

KSA 2026.12.16.6121, 2026-12-24: `smoke steering pair bowl comms launch flyer editor small profiler` all pass, with no change to the mod.
`fly-to-orbit.py`: 164 x 473 km after 609 s with 16.0 t left to burn, 4.50 g at most. `beauty` was not run. `flyer` clicks a stock
Deploy button on a craft with no crew, which the game refuses without signal since this build: if its battery stays flat, look at the signal first.

KSA 2026.12.7.6067, 2026-12-12: all pass with the real art (8.2 MB glb, 16 textures), the 2 m part and the flying
Parkes. `fly-to-orbit.py`, launched from the editor: 164 x 496 km after 608 s with 15.9 t left to burn, 4.52 g at most. On an RTX 5090 at 2560x1440 the
dish adds 0.25 to 0.4 ms of GPU time to a 6.3 to 7.1 ms frame. It adds about 1 s to a 10 s load, 0.55 s of it in the
game's asset loading (three launches each way, from the game's log).
