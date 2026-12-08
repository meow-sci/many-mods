---
type: Validation Guide
title: Testing Influenced in the game
description: The harness layer, bridge commands, test logos and vehicles, and what the branding scenario checks.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-08T18:20:36Z }
status: stable
---

# Harness layer

`mods/influenced/ksa-agent.json` builds `Influenced.slnx`, deploys `artifacts/stage/influenced`, copies
`tests/game/logos` to `<instance>/influenced-test-logos` and installs `tests/game/vehicles` (`simple-capsule-1`,
small; `flexo-1i`, large; both copied from sky-fawkes).

```sh
harness/ksa-agent --mod influenced launch --build
harness/ksa-agent --mod influenced run branding
harness/ksa-agent stop
```

(On Windows: `cmd /c "harness\ksa-agent.cmd --mod influenced ..."`.)

# Bridge commands (`src/Game/AgentCommands.cs`)

| Command | Does |
| --- | --- |
| `influenced.state` | data folder, settings, brands and logos (`logoCount`), place mode (`placingActive`, logo, pose, hovered vessel), every placed logo (`placedCount`, `liveCount`), last auto-brand message, renderer error |
| `influenced.setup` | creates a brand and copies a folder of PNGs into it (a relative `pngDir` is under the game's user-data folder); sets current brand, auto apply, level, size, window |
| `influenced.brand` | auto-brands the controlled vessel now (`level`, `brand`) |
| `influenced.clear` | removes the logos of one vessel or of all |
| `influenced.place` | starts place mode with a logo, as clicking its thumbnail does |
| `influenced.key` | sends a key press and release through `GameSettings.OnKeyAll`, so the real key hook answers (`ui.keys` only reaches ImGui) |

`ui.pointer` moves ImGui's pointer, and the game copies it into `Cursor` every frame, so it aims place mode's
ray. Its `click` places the logo.

# Test logos

`tools/make-test-logos.py` writes a wide pink banner, a tall blue tower and a square yellow badge. Each has an
up arrow and a white stripe on its left edge, so a picture shows which way a logo is turned and whether it is
mirrored. Oversized logos show their middle, which here is the white arrow: on the influencer level a large
vessel looks pale with these logos, not with real ones.

# The branding scenario

`tests/game/scenarios/branding.json` flies each vessel at 2.5 km, 120 m/s, in daylight and held still. It checks
and photographs these, side and far side:

* the capsule at tasteful (exactly 1 logo, live), not tasteful (more) and influencer (14 or more);
* place mode: hovering the capsule, A twice (roll 30), W (flip top to bottom) and E (bigger) through the key hook,
  with the key swallowed; a click places one non-automatic logo and ends place mode; Esc cancels;
* flexo-1i at tasteful (exactly 2) and influencer;
* Auto apply on (not tasteful) followed by a launch: the new vessel is branded.

Last run 2026-12-08 on build 5949 (Windows, AlexPC): 95 of 95 steps passed.

Not covered: launching from the vessel editor (the `VehicleEditor.Dispose` path), the window's buttons (it is
hidden in the run), and a save/reload round trip of `placed-logos.json` across a game restart.
