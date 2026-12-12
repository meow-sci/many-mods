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
for s in smoke steering pair bowl comms launch small profiler beauty; do harness/ksa-agent --mod the-dish run $s; done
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
Rocket with the dish for a nose), `small-alone` and `small-on-rocket` (the same two with the 2 m part) and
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
| `small` | The 2 m part does the same: 2 m wide, 120 kg, its own displaced volume, its own range, the same battery, scaled pivots, the controls on the part, a save, relaying, its lights, and a ride on the default rocket, stowed |
| `profiler` | No managed allocation in the frame update while turning |
| `beauty` | Nothing: pictures. Edit the `thedish.point` and `camera.orbit` before a shot to recompose it |

# Not scripted

Stacking by hand and the category's icons in the editor (the game takes no screenshots there; look, or grab the window;
`ui.pointer` can hover, pick up and drop a part: the 2 m one was stacked on the capsule that way on 6067),
the Mods menu entry (clicked by hand on 6067) and a whole ascent (flown once on 6067 with the attitude hold on Up: 2 km).

# Status

KSA 2026.12.7.6067, 2026-12-12: all pass with the real art (8.2 MB glb, 16 textures) and the 2 m part. On an RTX 5090 at 2560x1440 the
dish adds 0.25 to 0.4 ms of GPU time to a 6.3 to 7.1 ms frame. It adds about 1 s to a 10 s load, 0.55 s of it in the
game's asset loading (three launches each way, from the game's log).
