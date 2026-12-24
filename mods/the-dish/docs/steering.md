---
type: Design
title: Steering
description: What a dish points at, the modes, the limit, the motors, the flight stow rule, when poses and colliders are refreshed, the editor, and what a save keeps.
tags: [steering, comms, saves, the-dish]
generated: { by: claude-code, at: 2026-12-11T23:00:00Z }
status: stable
---

# Angles

The zenith angle tips the boresight from part +X toward part -Z (a turn about part +Y); the azimuth then turns it about
part +X. The mount takes any azimuth, the shortest way round, and zenith angles from 0 to 60 degrees: Parkes cannot look
lower than 30 degrees above its horizon.

# Modes

| Mode | Points at |
|---|---|
| Track (default) | The signal, below |
| Stow | The zenith, keeping its azimuth |
| Manual | The azimuth and zenith angle the player set; choosing it starts from where the dish is |

A tracking dish looks at the first of these it can:

1. The next hop of its vessel's route home, within the limit.
2. The craft it relays for that stands highest, within the limit.
3. The next hop home below the limit: as near as the mount goes, in its direction. The window says so.
4. Nothing: it waits where it is. A station within 2 km is the pad it stands on, not a target.

The range stays the game's, the same in every direction: pointing is for show.

# Where the player sets it

On the part, as a stock deployable does: its right-click menu and its details window show Track, Stow and Manual (with
the azimuth and zenith sliders) right after "Control From Here", where stock Deploy and Retract are drawn, in the
game's own two columns so that they line up with the Power Switch. The Mods window has the same controls for any dish,
plus the link and the speed option; its rows are the same in every mode, so nothing jumps. Both call the same two
methods of `DishController`, and neither asks for signal or power. The stock deployables' own buttons do ask for signal since KSA 2026.12.16.6121: on a craft with no able crew
and no signal the game refuses them.

# Flight stow

Whatever its mode, a dish goes to the zenith while its craft is under power in an atmosphere (thrust over 1 m/s2 times
the mass, so thrusters do not count) or the dynamic pressure is over 100 Pa. It is released in space, on the ground with
the engines off, or after ten seconds under 50 Pa.

# Motors

Both axes have a top speed and a soft start and stop, on simulation time. Quick: 4 degrees a second round, 3 tilting, 3 s
to speed. Real Parkes speed, for every dish: 24 and 10 degrees a minute. A step longer than a second (time warp) is
covered at top speed, so a dish is where it would be at any warp; paused, it stands still.

# Every frame

`DishController.Update` runs on the main thread before the vehicle solvers start, also with the interface hidden. It
finds dishes through each vessel's antenna list, so several vessels and several dishes on one need no bookkeeping, and
allocates nothing. Dishes over 100 km from the camera are run but not posed.

`Dish.ApplyPose` sets the positions and rotations of the five moving sub-parts from the template's pose (the game's
"Safe" one), never from the last one. Colliders and bounds follow once a second while turning and once when it ends.

The game parks a craft at rest and wakes it only for its own animated parts. A craft lying in the bowl would hang in
the air when the dish tips, so once the colliders have turned 0.1 degrees every craft within reach is woken, and the
dish's with it. A dish alone stays parked.

# Editor

Opening the vehicle editor puts every dish at the zenith, the pose the editor measures and saves. Back in flight they
turn again.

# Saves

`the-dish.json` in a game save's folder keeps the speed option and, per vessel id and number of the dish on it, the
mode and the manual angles. Where a dish points follows from those: after a load it is there at once. Without the file
every dish tracks.
