---
type: Part Reference
title: Out of Power Systems parts
description: Dimensions, surface mounting, electrical loads and native beam control for the thirteen rover light templates.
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
| LightAmber | Rover LED Marker (Amber) | 68 × 500 × 40 | 320 | 2 | 0.42 m point glow |
| LightRed | Rover LED Marker (Red) | 68 × 500 × 40 | 320 | 2 | 0.42 m point glow |
| LightStripS | Rover LED Strip (120 mm) | 16 × 120 × 13 | 32 | 2 | 2.5 m, 35° / 65° |
| LightStripL | Rover LED Strip (400 mm) | 16 × 400 × 13 | 105 | 6 | Two at 3 m, 35° / 65° |
| LightFloodS | Rover LED Flood Bar (250 mm) | 99 × 246 × 58 | 400 | 10 | 7 m, 28° / 55° |
| LightFlood | Rover LED Flood Bar | 99 × 446 × 58 | 680 | 20 | 10 m, 28° / 55° |
| LightTwin | Rover LED Twin Headlight Bar | 117 × 284 × 84 | 850 | 14 | Two at 20 m, 8° / 18° |
| LightPod | Rover LED Spotlight | 117 × 116 × 84 | 320 | 7 | 25 m, 5° / 12° |

# Mounting

Part space uses +X up, +Y across and +Z forward. The surface connector `Mount` and stack connector
`Node` share the origin. Markers, buttons and white strips mount flush on their −Z back face.
The four tilting lights sit on feet with a −X mounting face. Use a clear, flat panel. A stock strut
cube snaps at the surface of its collider, below the raised trim. That trim can cover an entire
13 mm strip. The [stock test](game-tests.md) uses a square structural panel above the cube.

Each tilting fixture stands on two independent shared brackets and matching pins. It uses a fixed
collision-only `Base` guard hull to protect the central housing while the optics rotate. The brackets
and moving `Head` have their own editor picking meshes, as do the twin's moving bridge and two
linked projector placements. All five round markers share a Body picking mesh and hull. Leave free
space in front of the lens and above the swept head. The hinge on every tilting lamp sits 72 mm
above the deck.

# Switching and aiming

Each part uses one native `PowerConsumer` with `LightSwitch` enabled. The table gives watts for the
complete part when on. All thirteen together draw 66 W. Each marker switches one short-range colored point light
with its emissive mask. White strips project a fixed wash. The 400 mm strip places a light
100 mm either side of centre. The twin spaces its projectors 168 mm apart and aims each 6° outwards.
The virtual sources sit 4 mm in front of the lenses. Bright nearby floodlights can suppress a beam
on terrain because KSA selects a limited number of lights for the terrain shader.
All white spot beams, including both strips, and the warm-white round marker's point light
uses the 2700 K RGB value (1, 0.417266, 0.100008) in native XML.

The native **Actuate** slider drives a two-second `KeyframeAnimationModule`. It starts 10° down,
sweeps 360° through upward, backward and downward aim, and ends at the original angle. Level forward is about 2.8% of travel. The twin's two emitters are on the moving bridge,
with the shared projector meshes at the same lateral offsets. The other rotating fixtures own their beam on Head.
The [Blender assemblies](art.md#editing-reusable-models) define the Hinge and its named children
so KSA binds each subpart by key. The animation supplies both the rotation around +Y and the pivot translation.

# Checking changes

Keep [the native source XML](../art/Parts.source.xml), [dimensions](../art/dims.json) and
[asset checks](../tools/check-parts.py) in sync. The [Blender clearance check](../tools/check-bracket-clearance.py)
verifies the complete rotation about the hinge and the pins' direct housing contact. Run `./make.ps1`
from the art directory after editing
the prototypes, placements, animation or native metadata. Follow the [build checks](overview.md#build-and-check)
and [game tests](game-tests.md).
