---
type: Part Reference
title: Out of Power Systems parts
description: Dimensions, surface mounting, electrical loads and native beam control for the fifteen rover light templates.
tags: [ooo-electrics, parts, power, lighting]
resource: ../assets/RoverLights.xml
generated: { by: codex, at: 2026-12-17T18:26:00Z }
status: stable
---

# Part catalogue

KSA lists these parts under **Lights**. Prefix each suffix with `RoverLights_` to get the full
template ID. For example, use `RoverLights_LightPod` in a vehicle design.
Dimensions are height × width × depth in millimetres with the head level. Mass includes the mount.
The last column gives the configured distance cutoff and the inner / outer half angles of each cone.

| Suffix | Editor name | Size (mm) | Mass (g) | Draw (W) | Projected light |
| --- | --- | --- | ---: | ---: | --- |
| LightButtonAmber | Rover LED Button (Amber) | 108 × 108 × 54 | 162 | 0.6 | 0.28 m point glow |
| LightButtonRed | Rover LED Button (Red) | 108 × 108 × 54 | 162 | 0.6 | 0.28 m point glow |
| LightButtonGreen | Rover LED Button (Green) | 108 × 108 × 54 | 162 | 0.6 | 0.28 m point glow |
| LightButtonBlue | Rover LED Button (Blue) | 108 × 108 × 54 | 162 | 0.6 | 0.28 m point glow |
| LightButtonWhite | Rover LED Button (Warm White) | 108 × 108 × 54 | 162 | 0.6 | 0.28 m point glow |
| LightAmber | Rover LED Marker Strip (Amber) | 34 × 250 × 20 | 40 | 1 | 0.35 m point glow |
| LightRed | Rover LED Marker Strip (Red) | 34 × 250 × 20 | 40 | 1 | 0.35 m point glow |
| LightStripGreen | Rover LED Marker Strip (Green) | 34 × 250 × 20 | 40 | 1 | 0.35 m point glow |
| LightStripBlue | Rover LED Marker Strip (Blue) | 34 × 250 × 20 | 40 | 1 | 0.35 m point glow |
| LightStripS | Rover LED Marker Strip (Warm White) | 34 × 250 × 20 | 40 | 1 | 0.35 m point glow |
| LightPod | Rover LED Spotlight | 117 × 125 × 84 | 320 | 7 | 25 m, 5° / 12° |
| LightTwin | Rover LED Twin Headlight Bar | 117 × 250 × 84 | 560 | 14 | Two at 20 m, 8° / 18° |
| LightFloodS | Rover LED Quad Headlight Bar | 117 × 500 × 84 | 1,040 | 28 | Four at 20 m, 8° / 18° |
| LightFlood | Rover LED Six-Head Headlight Bar | 117 × 750 × 84 | 1,520 | 42 | Six at 20 m, 8° / 18° |
| LightBar8 | Rover LED Eight-Head Headlight Bar | 117 × 1,000 × 84 | 2,000 | 56 | Eight at 20 m, 8° / 18° |

The legacy `LightFloodS` and `LightFlood` IDs keep saved vehicle references valid. The new
quad and six-head fixtures occupy more deck width and draw more power. Check clearance around
existing placements and the available electrical supply when upgrading.

The `LightAmber` and `LightRed` IDs retain their colors with a smaller 250 mm housing. `LightStripS`
now identifies the 250 mm warm-white marker strip. It uses a point glow for marking. The former
400 mm `RoverLights_LightStripL` has been removed. Replace it in saved designs before updating.

# Mounting

Part space uses +X up, +Y across and +Z forward. The surface connector `Mount` and stack connector
`Node` share the origin. Marker strips and buttons mount flush on their −Z back face.
The five tilting lights sit on feet with a −X mounting face. Use a clear, flat panel. A stock strut
cube snaps at the surface of its collider, below the raised trim. The [stock test](game-tests.md) uses
a clear square structural panel above the cube.

Each tilting fixture stands on two independent shared brackets and matching pins. It uses a fixed
collision-only `Base` guard hull to protect the central housing while the optics rotate. Each bracket, front projector, cooler and spacer has its own editor picking mesh. The moving heads and rear cooling cassettes share one pair of models across the family. The spacers fill each gap between adjacent heads. The five round markers share a Body picking mesh and hull. The five strip markers share a separate Body picking mesh and hull, two hex-head bolts, and a five-die lens geometry. Leave free
space in front of the lens and above the swept head. The hinge on every tilting lamp sits 72 mm
above the deck.

# Switching and aiming

Each part uses one native `PowerConsumer` with `LightSwitch` enabled. The table gives watts for the
complete part when on. All fifteen together draw 155 W. Each modular part draws 7 W per head (mass = 120 g for the pair of ends + 200 g per head + 40 g per spacer). Each round marker switches one 0.28 m point light with its emissive mask. Each five-die strip switches one 0.35 m point light with its emissive mask. The warm-white markers share the same color as the white projectors. Every projector is 90 × 97 × 84 mm with centres 125 mm apart. Multi-head parts aim their two outermost beams 6° outward and all interior beams parallel to the head direction. The single head uses the narrower, stronger spot. Each bar emitter has intensity 360, compared to 800 for the single spot.
The projector virtual sources sit 4 mm in front of the lenses. Bright nearby floodlights can suppress a beam
on terrain because KSA selects a limited number of lights for the terrain shader.
All white spot beams and the warm-white strip and round marker point lights
use the 2700 K RGB value (1, 0.417266, 0.100008) in native XML.

The native **Actuate** slider drives a two-second `KeyframeAnimationModule`. It starts 10° down,
sweeps 360° through upward, backward and downward aim, and ends at the original angle. Level forward is about 2.8% of travel. Every emitter is on its own moving projector wrapper. All front heads, rear cooling cassettes and intermediate spacers follow the one native hinge, with both service-plate hex-head bolts on each optical module. The brackets, pins, foot/pivot bolts and collision guard are stationary.
The [Blender assemblies](art.md#editing-reusable-models) define the Hinge and its named children
so KSA binds each subpart by key. The animation supplies both the rotation around +Y and the pivot translation.

# Checking changes

Keep [the native source XML](../art/Parts.source.xml), [dimensions](../art/dims.json) and
[asset checks](../tools/check-parts.py) in sync. The [Blender clearance check](../tools/check-bracket-clearance.py)
verifies the complete rotation about the hinge and the pins' direct housing contact. Run `./make.ps1`
from the art directory after editing
the prototypes, placements, animation or native metadata. Follow the [build checks](overview.md#build-and-check)
and [game tests](game-tests.md).
