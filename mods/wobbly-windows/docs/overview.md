---
type: Mod Overview
title: Wobbly Windows overview
description: What Wobbly Windows does, its console-style settings window, its project map, payload and how to build and check it from the repository root.
tags: [overview, wobbly-windows]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What it does

Floating KSA windows wobble like jelly while dragged and settle on release: a CPU spring simulation deforms
the live ImGui draw geometry before the game's own renderer draws it. Native mouse hitboxes are unchanged.
Design and trade-offs: [Implementation research](implementation-research.md).

# The settings window

Mods > Wobbly Windows > Settings opens the settings window, drawn in the game's **console style** like the other
meow sci mods' windows: the public `KSA.ConsoleStyle` shell (title strip with the `MSC-WOB` signature and close X,
a body that scrolls, a footer) and `KSA.ConsoleWidgets` inside. A `Segmented` strip switches three tabs:

* **WOBBLE**: the Wobble ON/OFF toggle (the menu's Enabled), a muted note about hitboxes, then **Feel**: a SUBTLE /
  CLASSIC / PLAYFUL strip that lights the preset the current values match (none once fine-tuned), the Strength,
  Responsiveness and Settling sliders (drag-only, one shared value column), and Reset Preferences.
* **WINDOWS**: one ON/OFF row per window that can wobble or has been excluded. Rows show the visible part of the
  ImGui name (`Core/WindowNames.Label`: `Label###id` shows `Label`; an id-only `##id`, what console windows use,
  shows the id).
* **DIAGNOSTICS**: the fault (if any), readouts (reference game build, status, active windows, output vertices,
  CPU time) and the Identity Output toggle (not saved).

The footer shows "Saving..." for the half second before settings are written, or a warning when saving failed or
the effect stopped. Things to know: `ConsoleStyle.BeginWindow` forces `NoSavedSettings` and clamps the window
inside the game window, so it keeps its place for the session only; the window passes `NoScrollbar |
NoScrollWithMouse` so `FooterWarning`'s footer-high `Dummy` cannot give the shell a second scrollbar; it is an
ordinary root window (its body is a child), so it wobbles like the game's own console windows. Its UI points for
the harness are in `settingsUi` ([Testing Wobbly Windows in the game](game-tests.md)).

# Projects

| Project | Role |
|---|---|
| `WobblyWindows.csproj` | Entry assembly `WobblyWindows`, mod id `wobbly-windows`; sources in `src/` (Core, Rendering, Runtime) |
| `tests/WobblyWindows.Checks.csproj` | Game-free checks: compiles `src/` plus `tests/Checks.cs` into one executable with host DLLs copied |

# Payload

`WobblyWindows.dll`, `WobblyWindows.deps.json`, `mod.toml`, `LICENSE`, `README.md`. Player settings are
written to `settings.json` in the mod folder at runtime.

# Build and check

```sh
dotnet build mods/wobbly-windows/WobblyWindows.slnx -c Release
dotnet run -c Release --no-build --project mods/wobbly-windows/tests/WobblyWindows.Checks.csproj
```

The checks do not launch KSA; in-game acceptance uses the repository's game test harness
([../../../docs/test-harness.md](../../../docs/test-harness.md)) with `mods/wobbly-windows/ksa-agent.json`, the
`wobble.*` bridge commands and the scenarios in `tests/game/scenarios/` ([game-tests.md](game-tests.md)).
