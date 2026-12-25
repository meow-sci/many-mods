---
type: Design Document
title: The window
description: The HOME2 window tab by tab, how it reads and changes the game without touching the simulation, and how a test presses its buttons.
tags: [ui, imgui, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-25T04:00:00Z }
status: stable
---

**Mods > HOME2**, in the game's console style through [shared/ConsoleUi](../../../shared/ConsoleUi/README.md) (signature `MSC-HOM`). The drum
is big enough that trying anything by hand means a long flight first, so the quickest thing in the window is putting something
somewhere: what, where, **Spawn**.

![Balls popped up from the floor in the turning drum, with Show paths on](media/screen6.webp)

![The Balance tab after the weights have taken out a load of 600 t, one of them in its tube behind the kitten](media/screen3.webp)

# Tabs

| Tab | Section | What it does |
|---|---|---|
| Inside | No drum yet | One button that launches a drum with the defaults (800 km round the home body, 2 rpm) |
| | Spawn | **What** and **Where** from `assets/home2-spawn.json`, **Angle** round the drum, **Motion**. **Spawn and control** also takes the camera and the controls there. **Set of balls beside the kitten**. For the [ship that starts docked](docking-end.md#a-ship-that-starts-docked) **End** takes the place of **Where**, and a taken hub flashes a warning |
| | Pop up | Pushes the selected body, what is near the kitten, or everything off the floor to a height, with a sideways speed along the drum. **Show paths** draws where they flew. Warns when what would go up can break or die at the speed it [comes down with](physics.md#pop-up) |
| | Camera | Level with the floor or deck, or turning with what you control: the game's Surface and Chase views, [made to fit the drum](physics.md#the-camera-and-the-floor) |
| | In and around the drum | Everything in the drum's bubble with its state, the g it feels and its speed against the drum. Look at, Control, Delete, Unpark all |
| Docks | Docking sleds | **End**: A or B, one choice for this tab, the Elevators tab and the ship that starts docked. The end from outside with its spokes, turntable and sleds, numbered. For each sled where it is and a button for every place it [can reach now](docking-end.md#sleds-and-turntable); clicking it and then the place in the plan does the same. In red what a sled stopped for. **New sled here** on a free place, **Stop** |
| Elevators | Elevators | **End**, as in Docks. For each cabin, by the name on its walls: where it is, who is on board, and **Drum**, **Hub**, **Hold** (again: goes on) and **Stop** |
| Lights | Day and night | The hour here; the light bar as day and night, always on or off; how many degrees are lit, how long a day lasts, how bright it is, and dawn, noon, dusk or midnight here at once; the [safety lights](lights.md#safety-lights) |
| | Searchlights | Everything in the drum with a tick for the [searchlight](searchlights.md) that follows it |
| | Disco | Every searchlight that follows nothing [wanders in changing colours](searchlights.md#disco): how many, how fast, how far to the sides, how long from one colour to the next, and **Shuffle** for another show |
| Drum | New drum | Body, altitude, spin. Says so when the height is too low for the spin and what it will use instead |
| | This drum | Spin, floor gravity and speed, wobble. Look at, Control, Delete (press twice) |
| | Change the spin | At once or over some simulated seconds, up to 7.5 rpm |
| | Both spins | In red over the recommended spin: why, and [what can happen](physics.md#changing-the-spin). It stops nobody |
| | Point the axis | What it follows, how far is left and how long that takes. **Normal, as launched**, **Antinormal**, **Hold in ECL**: against the stars as it points now, **Let go**. They set the drum's own [flight computer](physics.md#pointing-the-axis), and what the navball sets there counts as well |
| Balance | Counterweights | **Balance the drum** on or off, what is attached, how far the centre of mass and the drum's own axis are off, and how far the ends [wobble](physics.md#wobble). Warns when weights are at the ends of their cables |
| | Where they are | Each weight on its rod as a bar; its tooltip has the limits and where it is going |
| | Try a load | A mass on the floor that is only a number, to see the weights at work |
| Warp | Time warp | Asked for, reached over the last second, and what holds it back. For a second after a change it says "Speeding up" or "Slowing down": the game raises its pace a frame at a time, and an average over that looked like a hold (68 to 78% of 1,000x with 13 things parked, 100% a second later) |
| | Things in the drum | How many are parked, settling, loose |
| | Debug (folded) | Solver steps, faults, the three switches and the four thresholds of [parking](physics.md#parking) |

**Motion** only applies off the floor. *With the drum* is at rest for someone in the drum, and drifts out from there; the hint works out
when it hits the floor and how fast. *Floating* does not turn with the drum. It drifts all the same, slowly, and reaches the floor after [a quarter to half an hour](physics.md#measured).

A taken place moves the new body along the axis to the next free one. A body that breaks, or a mod that is not installed, is an
error text in the section whose button was pressed; what went well is in the footer for eight seconds.

# How it is built

* `Home2Window*.cs` draw. They read `StatusFeed.Now`, an immutable snapshot, and call `WindowActions`.
* `StatusFeed.Sample` runs at the simulation point once a drawn frame, and only while the window is open. It makes new texts four times a second.
* `WindowActions` queues every button to `SimPoint` by vehicle id, since a vehicle may be gone by then. The outcome comes back as
  `WindowActions.Last`.
* The window takes the height of what it shows (`ConsoleWindowFit`), and asks for a new one when a tab, a notice, an error
  or the debug fold changes that. The hint under **Motion** always has room for two lines and the list for seven rows, so buttons do
  not move away under the pointer.

# In a test

`home2.window` opens the window, sets its pickers and returns the place of every control for `ui.pointer`, plus the last
outcome. It presses nothing. Call it, wait three frames, call it again, then move and click: the `window` scenario does that for the
main buttons. `scrollTo` brings a control into view first. The ids are the third argument in the window's code, such as `h2Spawn`.
