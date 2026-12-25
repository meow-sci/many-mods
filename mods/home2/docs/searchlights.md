---
type: Design
title: Searchlights
description: Lamps on the drum's axis that light what is picked inside it - which head lights what, the light itself, the disco, and how the beam in dusty air is drawn, with what it costs.
tags: [searchlights, lights, rendering, shaders, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T19:40:00Z }
status: stable
---

Searchlights stand every 50 m along the drum's axis and follow what is asked for: vehicles, kittens, balls. The Lights
tab of [the window](window.md) picks what is lit, and the head on the spine that follows it turns to it. What is lit is not saved.

# Which head lights what

`src/Math/SpotlightHeads.cs` has the places, in one method (`Places`): 13 stations from x -300 to 300, two heads each on opposite sides, 6 m from the
axis, every other station turned by 90 degrees. `SpotlightRota.cs` gives the heads out:

* At most 8 are lit. Who asked first comes first; the others wait and get the next free head.
* A head sees a target that stands at least 10 degrees over the plane between its station's two heads. Of the free ones that do, the nearest takes it.
* A head is kept until its target is less than 5 degrees over that plane, or a free head is nearer by so much that the target is 10 m past the middle between
  two stations. So a target at a boundary does not hop between them.
* A target that leaves the drum (20 m past an end) or is removed frees its head for good. One whose place is not known for a frame keeps it.

# The light

`src/Game/Spotlights.cs` hands the game one spot light per lit head and view, every frame. Its cone makes a circle 7 m wide round a kitten, and up to 30 m round a large
craft (1.4 times its radius). The intensity grows with the square of the distance, so every target is lit alike: `TargetLight` is 11 at the target, where one of
the drum's own lamps gives under 2 on the floor. It casts shadows, one of the 64 shadow maps the game has for lights each.

# Disco

With **Disco** on, every head that follows nothing wanders round the drum and changes its colour (`src/Math/Disco.cs`, `src/Game/DiscoShow.cs`); 26 of them, or as many as the window says, spread along the axis. A
target that is ticked still gets the nearest head, white as ever, and the others go on.

* **Each on its own**: pattern (circle, figure of eight, a swinging line that turns, a rose, a wander that never repeats), way round, pace (once in 6 to 20 s), width, place in it and colours are drawn from a seed
  and the head's number. One seed is one show; **Shuffle** takes another.
* **Colours** go from hue to hue in a few seconds, by way of the hues between, because mixing opposite colours passes grey. Always a strong colour: `OfHue` puts a little white into dark ones like blue.
* **Lights**: circles of 18 m on the floor, wider where a beam comes in at a slant. Only the six nearest to the camera throw shadows; the game has 4 to 25 shadow maps, by the player's setting, and searchlights on
  targets and the lamps at the ends need theirs. In a drum further than 5 km from the camera there is none.
* It goes by simulated time, but at most twice as fast as real time, so time warp makes no strobe. It is not saved.
* A beam's colour is packed into one number of its push constants, 7 bits a part (`Packed`, `Colour` in `Spotlight.glsl`): the block has the 128 bytes that every device takes.

# The beam

`src/Game/SpotlightBeams.cs` adds the lit dust over the picture after the game's translucent meshes, in the main view and in secondary ones. With no head lit nothing is made or
recorded.

* **The cone** is 24 sides without vertex data. Only the faces turned away from the camera are kept, so it is drawn once a pixel, also from inside. `Beam.frag` works
  out where the ray enters and leaves the round beam, stops at the scene's depth, and adds up 14 samples of dust between: soft at the edge, clouds of 6.5 m and 1.7 m that
  drift, weaker as the beam widens. The depth is sampled and not attached, which is why nothing shows where the beam meets the floor.
* **The specks** (`Mote.vert`) are squares of a pixel or a few: 1,200 along every beam, and 4,000 in a box of 18 m round the camera when a beam passes within 9 m of it.
* **Both** throw more light on ahead than back (`Scatter`), so a beam is brightest for a camera that looks into the lamp.
* **The dust** stands in the drum's air and turns with it. It drifts with the simulation, at most three times as fast, and stands still in a pause. All its motion
  repeats after 512 s without a jump.
* `NARROWING` is not physical on purpose: with a true fall-off only the lamp's end of a beam 220 m long would show.

An exception, or a shader that does not compile, ends the beams until a shader is compiled anew (`shader.reload`), counts a fault and is `spotlights.error` in
`home2.state`. The lights go on.

# Measured

GPU time by the game's own profiler (`home2.beamCost`), 960 x 540, RTX 5090, average of 300 frames: 8 beams seen across the drum 0.02 ms, from inside a beam 0.07 ms, of a frame of
2 to 3.3 ms. The specks round the camera and the cone over the whole picture are what the inside costs, so expect it to grow with the resolution. What the lights and their shadows
cost was less than the 0.5 ms by which the frame time wandered between measurements, with other programs on the GPU.
