---
type: Design Document
title: Day, night and the lights in the floor
description: The light bar on the axis with a day of its own, the road lights that go on when something moves by, and the red lamps that show where a counterweight is.
tags: [lights, rendering, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T21:30:00Z }
status: stable
---

The [searchlights](searchlights.md) have their own page.

# The light bar

Half of the spine shines, and that half turns slowly round the axis, so day and night go round the floor. `src/Math/DayCycle.cs` has the time: one day lasts 20 minutes of
simulated time unless the window says otherwise, and goes by its own clock, not by the drum's spin nor the sun outside. The hour differs with the angle round
the drum; the window shows the one under the body in control.

* **What is seen** is 26 half tubes that glow, turned in steps of a tenth of a degree (`Fittings.ShowStrips`).
* **What lights the floor** is a row of ten spot lights a view (`Daylight.Submit`). A point's light falls with the square of the distance, and from the bar itself it would
  burn out what flies past before it lit the floor. So they stand 100 m behind the bar, on the night side, and cast no shadows.
* Sunlight from outside does not come in: the hull is closed, and shades itself with `RayTracing`.
* Length of day and brightness are not saved.

# Road lights

There are thousands of square lights in the roads, all painted unlit. Only a lit one is a mesh, one of 64 (`litRoadLights`), put over the painted one with a small point light above it.

* A light goes on when something moves within 2 m of its side, and off 10 s after the last movement (`MotionLights`). Movement is 5 cm from where the body
  moved last; less is it settling on its legs.
* `RoadLightMap` finds the lights near a body in cells of 10 m, and a body that has not moved is not looked up. When more than 64 are due, those seen last are lit.

`lights`: a kitten that appears lights one, 13 s of standing still puts it out, and walking lights the ones it passes.

# Red lamps on the tubes

A row of lamps, 5 m apart, runs along the four tubes of the lengthwise [counterweights](physics.md#counterweights). The five nearest to the weight are red and follow it
(`TubeLightRow.Nearest`); at the end of the row they are the last five. The game's own glow is white only and lights nothing, so the red comes from a point light over each lamp.
