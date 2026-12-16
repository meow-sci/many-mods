---
type: Feature set
title: Launch complex features
description: Every feature the launch complex has or is to have, as asked for by the owner, with its state, its specification and its proof. The list later work must keep true.
tags: [launch-complex, features, requirements, pre-game]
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
| S7 | Good models at a low cost: triangle budgets, shared meshes for small things, curves by normal maps | asked | built | art budgets, `check.py` |
| S8 | Realistic textures at the level of the Parkes telescope, made from reference photographs (never from their pixels) | asked | on hold (detail pass) | art |
| S9 | Light wear and grime everywhere, never clinically clean, never overdone | asked | in work | art "Wear" |
| S10 | The stock launch sites stay exactly as they are | ours | works | LC-39A picture difference |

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
| R8 | Kittens can walk on and in everything | asked | works; the way reception, stair, Mission Control gets stuck | `complex-visit`, `complex-walk` |
| R9 | Kittens can also stand and walk on landed craft | asked | works | integration "Collision" |

# Railway, platform, launching

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| L1 | Railway after Cape Canaveral's ITL, from inside the VAB to the pad | asked | built | design "Railway and platform" |
| L2 | A platform on rails carries the rocket upright from the VAB to the pad and stays under it at launch | asked | works | `complex-rollout`, `complex-launch` |
| L3 | Platform deck level with the pad's concrete top | asked | built | design "Levels" |
| L4 | Pad with flame trench (no engine smoke in it yet, accepted) | asked | built | design "Pad" |
| L5 | "Launch from VAB": the craft is put on the platform inside the VAB, really there | asked | works | `complex-launch` |
| L6 | Roll out, stop and roll back by right click on the platform, at the console in Mission Control, or in the window from anywhere; about three minutes, faster under time compression | ours, explained to the owner 2026-12-16 | works | `complex-rollout` |
| L7 | The platform refuses or brakes while engines run or something blocks the rail, and says why | ours | works (engines lit while rolling: brakes and lets the craft go) | `complex-rollout` |
| L8 | Launching straight from the pad stays possible (location LC-1) | ours | works | `complex-launch` |
| L9 | Kittens ride and walk on the rolling platform | ours | works | `complex-rollout` |

# Building craft

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| E1 | Going to the VAB opens the game's own vehicle editor seamlessly; leaving it returns to the kitten | asked (return: ours) | works | `complex-launch` |
| E2 | The editor's camera and craft are inside our VAB instead of the stock box in space | asked | in work: the VAB stands round the craft and the camera stays inside, but in the editor its lighting is wrong (a grey veil by day, dark at night). Found 2026-12-16: the veil is the sun's glare and lens flare (the editing space is 10 solar radii from the sun; a prefix on `Program.ShowFlareFlag` returning false takes it away), and under it the hall is black: even a constant grey written by `StaticObject.frag` comes out black, so something after the static pass darkens it (not the shader's light terms); with the sun placed at a fixed 55 degrees the whole frame went black. Not fixed | `complex-editor`, integration "Launch and editor" |
| E3 | A toggle button in the editor switches between building upright and building lying down, for rovers | asked | works (kept for the session and the save, not per design) | `complex-editor` |

# Things to use

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| U1 | Golf carts parked round the site that kittens get in and drive like rovers, and that just work | asked | built: `complex-carts` 2026-12-16 (11 carts made once, board key, 24.8 km/h top, pad ramp to 8.3 m, full-lock turn tilt 8.4 deg, out standing, save and load, 1000x with none thrown over, Return and charge). Open: the blue cart is white | integration "Carts" |
| U2 | The Parkes telescope as a ground station: scenery, not a part; right click turns its two axes, no power needed | asked | works (no daylight picture yet) | design "Ground station", `complex-dish` |
| U3 | A window that puts a kitten at any place on the site | ours | works | `complex-visit` |
| U4 | Rover proving grounds: little hills, boulders, banked turns, whoops, skills lane | asked | works: hills from our height map within 2.6 cm at 40 points | `complex-proving` |
| U5 | Engine testing site: bunkers and stands to look at; real engine testing comes later | asked | built | design "Engine testing site" |

# Light

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| N1 | Light poles softly light the roads, paths, steps, entrances and buildings, placed as in the real world | asked | works | shot list `complex-night` |
| N2 | Lights on the launch tower light the pad | asked | works | same |
| N3 | No lamp costs CPU or GPU time by day when it is not needed: outdoor lamps off, indoor lamps only where the camera is | asked | works: 0 lamps outdoors at noon, no measurable cost | `complex-night`; `complex-site` at noon not run yet |
| N4 | Rooms are lit and screens glow at night | ours | built; some rooms harsh, some dark | `complex-night` |
| N5 | The inside of the VAB is lit at night: floor lights shine up its walls, fading toward the top, so the rocket does not stand in a black hole | asked | built, not yet seen in the game: 17 floor floods, 8 frame lamps at 62 m, 4 fills (art.md "Night lighting") | shot list `complex-vab-night` |

# Rules for all of it

| No. | Feature | By | State | Where, proof |
|---|---|---|---|---|
| A1 | Code brings behaviour, data brings things: asset-only mods add parts, carts and pieces of site that just work | asked | works for pieces of site: a data-only mod adds a hut (XML, one mesh, one scene file); broken files are skipped by name | `complex-save`, integration "Extending with data" |
| A2 | The whole complex can be switched off and leaves the game as it was | ours | in work: window switches for drawing, collision, kittens on craft and the editor room | integration "Failure" |
| A3 | Saves with craft on the platform or kittens in the rooms load again, also without the mod as far as the game allows | ours | works for the platform with its craft and the dish; kittens in rooms are the game's own | `complex-save` |
| A4 | Mindful of speed: about 1 ms a frame with everything on (RTX 5090), no allocations per frame | asked (numbers: ours) | works for drawing | integration "Drawing" |
