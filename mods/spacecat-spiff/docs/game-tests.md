---
type: Test Plan
title: Testing Spacecat Spiff in the game
description: The harness layer, the spiff.* bridge commands and what each scenario proves, the game-free test projects, and what is not scriptable.
tags: [testing, harness, scenarios, spacecat-spiff]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T17:00:00Z }
status: stable
---

# Setup

`ksa-agent.json` selects the mod (`--mod spacecat-spiff`), adds `tests/game/vehicles` (`spiff-pod`: the small
capsule with two empty seats; no crew in the file, because removing a crewed vessel kills its kittens) and turns on
vessel cubemap reflections (needed by `render`). How to launch and run: [../AGENTS.md](../AGENTS.md#harness-hooks-and-scenarios)
and the repository's [harness docs](../../../harness/docs/adopting.md).

# Bridge commands (`src/Game/AgentCommands.cs`)

| Command | What it does |
|---|---|
| `spiff.state` | Startup and patch readiness, parts loaded, window (visible, hint, button centres for `ui.pointer`), status, pending, assist, button enablement and hints, and the target kitten: configured, enabled, fitted, nodes (name, position, direction, part, scale), flight-computer mode, gauges (`GaugeCanvas.IsVisibleIn` for EVA and Vehicle), equipment draws and reflection-probe skips, and telemetry (mass, centre of mass and thrust, comAboveThrust, inertia, engines, scale, live and max thrust, gravity, TWR min/max, hover throttle, fuel, throttle, body rates and their max, tilt, gimbal angle, radar altitude; live thrust counts the foot rockets only), plus diagnostics: `parts` (Spiff part positions, axes, scales, bounds), `nozzles` (foot-rocket nozzle rest and live location and direction, thrust fraction), `tanks` (volume, mix, consumers, kg) `thugLife` (on, wearer, sliding on/off, position in the backpack's frame, renderer ready and GPU ready, last error, pairs, draws, reflection-probe skips, render-target mismatches) and `flightComputer` (control system per axis, gimbal count, attitude and rate errors, TVC and RCS authority, steer angles). |
| `spiff.window` | Shows or hides the window, as the Mods menu item does. |
| `spiff.eva` | Test kitten: seats a free roster kitten if no seat is crewed and sends it out of the hatch (`EVADoor.PerformEvaForSeat`); the game then flies it. |
| `spiff.transmogrify` | The Transmogrify button (refused with the window's hint when disabled). |
| `spiff.load-editor` | The Transmogrify in Editor button. |
| `spiff.undo` | The Back to EVA button. |
| `spiff.engines` | Ignite / Engines off. |
| `spiff.assist` | Off, Hold or Upright. |
| `spiff.flight-computer` | Presses a navball flight-computer button (`type`, `value`; `VehicleReferenceFrame` `EnuBody` is RATE in the surface frame, `FlightComputerAttitudeTrackTarget` `Up` is UP). |
| `spiff.mark-nose` | Remembers where the nose points over the local horizon; `kitten.noseDriftDeg` is the angle from there since. |
| `spiff.thugLife` | The Thug Life toggle (`on`, default true) for the flown EVA kitten. |
| `spiff.mode` | Low level: mode on/off without fitting or stripping parts. |
| `spiff.tune` | Forces the engine scale of the next fitting (tuning only). |

Stock bridge commands used: `vehicle.spawn`/`control`/`protect`/`engine` (ignite, throttle)/`input` (W/A as
`Forward`/`Left`), `camera.orbit`, `ui.set`, `editor.state`/`exit`, `game.save`/`load`, `game.state`, `bridge.mods`.

# Scenarios (`tests/game/scenarios/`)

Every scenario that needs a free-standing kitten first jumps it off the hatch ladder (`vehicle.input TranslateUp`,
3 frames): the stock EVA puts it on the ladder, and the buttons refuse there ("Let go of the ladder first.").

| Scenario | Proves | Time |
|---|---|---|
| `smoke` | In flight, all mods loaded, Spacecat Spiff started, every patch group and the frame hook installed on this build, both parts loaded. | < 2 s |
| `buttons` | Window opens; with a vessel flown both buttons are disabled with "Go on EVA with a kitten to use these."; with the kitten on the hatch ladder they are disabled with "Let go of the ladder first." (optional: the stock EVA does not always leave it on the ladder); off the ladder they are enabled, no hint, no Back to EVA yet. Pictures of both. | ~10 s |
| `transmogrify` | In-place transmogrify: four nodes in order, tank on Torso, rockets on both feet, engines armed, mode on, vessel gauges (6067), engine scale 1.0-1.1 on Earth (1.03 measured), TWR ~3 full / ~0.6 min, centre of mass above the thrust line. Pictures side, below, close. | ~15 s |
| `flight` | The owner's goal: climb at 60 % (Upright by default: tilt < 10, rates < 20), hover at 37 % (tilt and rates < 5), a W tap tilts it > 3 deg without tumbling (rates < 90 deg/s) and released it stands back up (tilt and rates < 10 within 3 s), same for A; Hold stops a W tap (rates < 20 deg/s, tilt < 45); Upright again (tilt and rates < 5), throttle down, engines off (foot-rocket thrust < 1 N). Logs telemetry at each stage. | ~50 s |
| `rate-hold` | The owner's ascent: at full throttle UP, then RATE (drift < 1 deg in 3 s), a W tap pitches it > 5 deg and it stays there (< 1 deg in 3 s), UP at about 100 m/s (tilt < 3), engines off and RATE on the backpack jets; then Luna orbit: jetpack first, Transmogrify, RATE does not spin. Fails with 176 deg drift without `SpiffAeroPatches`. | ~55 s |
| `load-editor` | Transmogrify in Editor fits the parts and opens the editor on the kitten; buttons say "Leave the editor first."; leaving the editor enters Spacecat Spiff mode with engines armed. | ~15 s |
| `undo` | Back to EVA strips parts and nodes, EVA gauges return, buttons enabled again; a second Transmogrify works. | ~15 s |
| `saves` | Save, undo, load: nodes, parts and Spacecat Spiff mode come back (engines disarmed). | ~20 s |
| `thug-life` | Thug Life on: sliding on, then at rest at (0.251, 0, -0.761), GPU ready, drawn, no render-target mismatch; still on after Transmogrify; off: sliding off, then no pair left. Pictures mid-slide in and out, at rest (front) and in Spacecat Spiff mode. | ~20 s |
| `render` | Pictures with the window before/after, front/side/below and firing at minimum throttle, to check the tank is invisible and the bells barely show; equipment draws counted (6016 probe skip logged). | ~15 s |

Status on KSA 2026.12.16.6121 (2026-12-24): all ten pass in the game on Earth, and real key events (W, A, Up, X, Z through
`Program.OnKey`) fly the kitten.

Status on KSA 2026.12.7.6067 (2026-12-12): all ten pass in the game on Earth; 2026-12-11: `thug-life` also passes with unscience loaded alongside (`--mod spacecat-spiff,unscience`), and each mod's copy draws its own pair on the same kitten. Luna was spot-checked by hand
(spawn with `body: Luna`): engine scale 0.41, TWR 0.61-3.04, Upright hover and recovery
([measurements](parts-and-tuning.md#measured-in-game-ksa-6067-spiff-pod-at-the-launch-site)). Mods > Spacecat Spiff
was opened with `ui.pointer`. The harness cannot take a picture while the vehicle editor is open
(`capture.screenshot` refuses), so `load-editor` has none of the editor itself.

# Game-free tests

| Project | Covers |
|---|---|
| `tests/SpacecatSpiff.Tests` | Nodes and their saves ([saves](saves.md)), with real Harmony on a fake KSA. |
| `tests/SpacecatSpiff.ModeTests` | `SpiffController` queued enable/disable, snapshots, per-kitten isolation, guards, pruning, editor teardown. |
| `tests/SpacecatSpiff.FlightTests` | Flight, render, flight-computer, control-frame, navball, editor-orientation, RCS-cache, teleport and air-torque patches with real Harmony; flight-settings save shape. |
| `tests/SpacecatSpiff.UpgradeChecks` | Metadata-only checks of the exact KSA seams against the pinned KSA.dll (WARN and pass when it is missing). |

# Not scriptable (check by hand)

* How the flight *feels* with real key presses (the harness taps inputs per frame), and the window's look at
  different UI scales.
* Moving or swapping the parts with the mouse in the editor (the harness cannot drag parts).
* Collisions and landing impacts at speed; G-load failure.
* Quitting after Thug Life was used: run `thug-life`, `ksa-agent stop`, then look in
  `.harness/runs/<instance>.stdout.log`: `0xC0000005` must not be in it.
