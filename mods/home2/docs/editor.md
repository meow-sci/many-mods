---
type: Design
title: The editor's room
description: How the vehicle editor's room, its lamps and the camera's reach grow with a craft too large for them, what limits the light, and what happens beside the launch complex.
tags: [editor, camera, lights, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-25T03:20:00Z }
status: stable
---

The game's editor is a box 300 m wide with six lamps 130 m from the craft, and its camera backs off 100 m. The drum is 700 m long. `src/Game/EditorRoom.cs`
measures the craft every frame (the farthest corner of its parts' boxes from the editor's origin) and, when that is over 100 m, replaces the numbers in
the game's own methods by those of `src/Math/EditorSpace.cs`:

| | The game's | A craft reaching `r` | The drum, 476 m |
|---|---|---|---|
| Room, half its width | 150 m | 4 `r` | 1,903 m |
| Camera's farthest | 100 m | 3.2 `r` | 1,523 m |
| Camera moved along the craft | ±50 m | ±0.75 `r` | ±357 m |
| Lamps, range | 130 m, 380 m | 1.9 `r`, 5.25 `r` | 904 m, 2,498 m |

The free camera's limits and speed and a notch of the wheel grow the same way. When a craft becomes that large the camera is set 2.8 `r` off, because it stands at
30 m for a new craft: inside the spine. When the craft is small again, everything is the game's.

It is for any large craft, not only the drum. The patches have a Harmony id of their own (`meow.sci.home2.editor`). If the editor changes and one of the numbers is not found, all of them are
taken off, the log says `home2: the editor keeps the game's room`, and the rest of the mod works.

# Light

The game's light pass drops a lamp where the cosine of its light on a surface, over the distance squared, is below 1e-7, before its strength counts. That is 3 km
straight on and much less aslant, so lamps that only stand farther off and shine stronger leave black blocks on the walls. In a large room the game's six lamps light the craft and
fade before the wall behind it, and each wall has four lamps of its own that stand just clear of the craft with their backs to it. The far corners stay darker.

# Beside other mods

* Harmony runs a transpiler again whenever another mod patches the same method. What a transpiler of ours replaces is therefore kept per method, never in one variable.
* Out of Options' launch complex shows its assembly hall round the craft. The hall is 150 m high, so for a larger craft it steps aside and leaves this room
  ([integration](../../ooo-launch-complex/docs/complex/integration.md)).

# Check

Scenario `editor-room`, command `home2.editor`. The game takes no screenshots in the editor; pictures come from the game's window.
