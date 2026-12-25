---
type: Design Document
title: Day, night and the lights in the floor
description: The light bar on the axis with a day of its own, the road lights that go on when something moves by or as safety lights in the dark, the lamps on the pillars at the ends, and the red lamps that show where a counterweight is.
tags: [lights, rendering, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T21:30:00Z }
status: stable
---

The [searchlights](searchlights.md) have their own page.

# The light bar

Part of the spine shines, half of it unless the window says otherwise, and that part turns slowly round the axis, so day and night go round the floor. `src/Math/DayCycle.cs` has the time: one day lasts 20
minutes of simulated time by default, and goes by its own clock, not by the drum's spin nor the sun outside. The hour differs with the angle round
the drum; the window shows the one under the body in control.

* **Modes** (`Daylight.Mode`): day and night, with a lit part of 0 to 360 degrees; always on, which is all of the circle without a cycle, as bright as **Illumination** says; and off.
* **What is seen** is 36 slices of 10 degrees that glow, each as long as the spine. They are spread evenly over the lit part and lie over each other where that is small, turned in steps of a
  tenth of a degree (`Fittings.ShowStrips`, `SunStrip.SliceAt`). Off, they are in the hull.
* **What lights the floor** is a row of ten spot lights a view, two rows side by side for more than half the circle, and 20 in a row for less than a quarter, whose narrow beams reach less far along the drum
  (`LampRow`, `Daylight.Submit`). A point's light falls with the square of the distance, and from the bar itself it would
  burn out what flies past before it lit the floor. So they stand 100 m behind the bar, on the other side of the axis, and cast no shadows.
* Sunlight from outside does not come in: the hull is closed, and shades itself with `RayTracing`.
* None of this is saved.

# Road lights

Every road has two rows of square lights, one along each side, up to its edge: some 10,000, all painted unlit. Two lights are always opposite each other
and go on and off together (`RoadLightPair`). Only a lit one is a mesh, one of 128 (`litRoadLights`), put over the painted one with a small point light above it.

* A pair goes on when something moves and its middle is within 10 m of the road's centre between the two, and off 10 s after the last movement (`MotionLights`). Movement is 5 cm from where the body
  moved last; less is it settling on its legs.
* `RoadLightMap` finds the pairs near a body in cells of 10 m, and a body that has not moved is not looked up. When more than 64 pairs are due, those seen last are lit.

`lights`: a kitten that appears lights some, 13 s of standing still puts it out, and walking lights the ones it passes.

# Safety lights

With **Safety lights** ticked, half of the road lights, every second one on alternating sides, shine wherever the bar leaves it darker than half its light at noon (`Daylight.IsDark`). They are 24 meshes, one for
each 15 degrees round the drum (`Home2_SafetyLights00` to `23`), that are in their place or 2 m down in the hull (`Fittings.ShowSafetyLights`). The nearest 32 within 45 m of the camera also have a point light;
further off the glow of the lights themselves is all there is to see. Another group of lights can ask `Daylight.IsDark` the same way.

# Pillars at the ends

Over the end of each spoke a beam stands out 12 m from the rim, at both ends, with a lamp on either side aimed at the middle of the hub (`EndLamps`). The light is submitted only for the
end that the camera is outside of.

They light the spoke and the hub and nothing in the drum. The light stands in the lamp and casts shadows, and round the lamp is a **shade**: a hood 3 m long with a plate across it that has an opening in the outline
of the spoke and the hub, as the lamp sees them (`shade` in `tools/blender_drum.py`). The game's shadow map of the light has that opening, so the light ends at the edges of the spoke. Two things make it work:
the map begins 0.4 m from the lamp (`EndNearM`; the game's own figure, a hundredth of the range, is beyond the shade), and the cone fades from the hub outwards, or the spoke near the lamp would be burnt out.
With the game's shadows for lights set very low there are only four maps; lamps that get none shine past their shade.

# Red lamps on the tubes

A row of lamps, 2 m apart and 1.6 m long, runs along the four tubes of the lengthwise [counterweights](physics.md#counterweights). The five nearest to the weight are red, side by side, and follow it; nothing else marks its place
(`TubeLightRow.Nearest`); at the end of the row they are the last five. The game's own glow is white only and lights nothing, so the red comes from a point light over each lamp.
