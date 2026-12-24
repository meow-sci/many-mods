---
type: Validation Guide
title: Testing Wobbly Windows in the game
description: The wobble.* bridge commands, what the smoke, settings-window, drag, controls, identity, menu, themed-windows, collapse and typing scenarios check (all nine passing in game on KSA 2026.12.16.6121 with the console-style settings window), and what a screenshot cannot show.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-11T15:00:00Z }
status: stable
---

# Harness layer

`ksa-agent.json` deploys the mod alone (no test vehicles or saves: the scenarios work on whatever vessel is in
flight). The commands live in `src/Runtime/AgentCommands.cs` and read or drive the runtime through
`src/Runtime/WobbleRuntime.Agent.cs`. They are compiled in with the harness's source-shared `[AgentCommand]`
attribute (`harness/sdk/AgentHooks.props`, imported by `WobblyWindows.csproj` and the checks project), so the
payload is unchanged and players never see them run.

```sh
harness/ksa-agent --mod wobbly-windows launch --build
harness/ksa-agent --mod wobbly-windows run smoke        # then drag, controls, identity, menu, themed-windows, collapse, typing
harness/ksa-agent --mod wobbly-windows run drag --check # offline format check, no game
harness/ksa-agent logs                                  # [wobbly-windows] lines
```

Nobody may move a real mouse over the game window while a scenario drives the bridge's pointer.

# Bridge commands

All coordinates are `ui.pointer` coordinates (pixels from the game window's top-left), already converted from
ImGui's desktop coordinates, so scenarios pass them straight through with `${...}`.

| Command | Params | Result |
| --- | --- | --- |
| `wobble.state` | `resetCounters` | `loaded`, `attached` (main ImGui context hooked), `patches` (`PrepareImGui`, `DrawProgramMenusHook`, `Shutdown`, `OnKeyAll`: asked of Harmony now), `allPatched`, `faulted`, `fault`, `mode` (`waiting`, `ready`, `disabled`, `idle`, `wobbling`, `identity`, `fallback`), `status` (the Diagnostics text), `referenceGameBuild`, settings (`enabled`, `strength`, `frequency`, `damping`, `excludedWindows`, `identityOutput`, `settingsWindow`), `settingsUi` (while the settings window is shown: `frames` drawn since it opened, `tab` (`WOBBLE`, `WINDOWS`, `DIAGNOSTICS`), `preset` (`SUBTLE`, `CLASSIC`, `PLAYFUL`, or null when fine-tuned) and `items`, the centres of the open tab's controls: `tab0`..`tab2`, `preset0`..`preset2`, `enabled`, `reset`, `identity`, `close`), last frame (`activeWindows`, `trackedWindows`, `eligibleWindows`, `outputLists`, `outputVertices`, `processingMs`, `published`), `peakOffset`, `counters` (`framesProcessed`, `framesPublished`, `framesWobbling`, `framesIdentity`, `framesFallback`, `guardCalls`, `guardConsumed`, `menuDraws`), `menu` (Mods > Wobbly Windows, from `shared/ModsMenu`: `drawn`, `modsHeader` (the Mods header in the menu bar), `modsOpen`, while Mods is open `header` (its Wobbly Windows entry), `open`, and while the submenu is open `enabledItem`, `settingsItem` centres) and `coverageMask` (`setting`, `activeThisFrame`, `builtFromPublished`). |
| `wobble.windows` | | Every root window seen last frame, as `wobble.window` describes it. |
| `wobble.window` | `name`, `dx`, `dy`, `mark`, `resetPeak`, `placeX`, `placeY`, `exclude` | One window by part of its ImGui name: `id`, `name`, `eligible`, `blocked`, `excluded`, `dragging`, `active`, `offset` (largest displacement now, px), `peak` (largest since `resetPeak`), `pos`, `size`, `grab` (a title-bar point), `center`, `step1`..`step4` (a drag from `grab` by `dx`, `dy`, default 160, 80) and `moved` since `mark`. `placeX`/`placeY` move the window on the next frame; `exclude` edits the saved exclusion list as the settings window does. |
| `wobble.settings` | `enabled`, `strength`, `frequency`, `damping`, `identityOutput`, `window`, `tab`, `reset`, `save` | Changes settings as the Mods > Wobbly Windows menu and settings window do (saved half a second later), then returns `wobble.state`. `identityOutput` is the Diagnostics tab's Identity Output toggle and is not saved; `tab` opens `wobble`, `windows` or `diagnostics`. |
| `wobble.keyguard` | | Sends a release of the unbound key F25 through the patched `GameSettings.OnKeyAll` (the first step of the game's key dispatch) and returns `wantTextInput`, `consoleOpen`, `guardExpected`, `guardRan`, `guardConsumed`, `consumed`. |

Window names: this mod's settings window is `##WobblyWindows.Settings` (a `ConsoleStyle` window: its name is `##` + its id; find it by `WobblyWindows.Settings`). KSA's `ImGuiWindow` subclasses are named
`##<full type name>_<n>` (`VehicleMissionPlannerWindow`, `DestinationBrowserWindow`, `KfsEditorWindow`). Celestial
and vehicle info windows are `##<id>Celestial`.

**A screenshot cannot show coverage-mask holes.** The game turns `UiCoverageMaskSystem` off for every frame of a
screenshot capture (`ActiveThisFrame` requires `!IsScreenshotCaptureActive`), `ui: true` included. Mask parity is
proven by `coverageMask.builtFromPublished` instead: in the last rendered frame the mod had published its lists
and the mask was active, so `RecordMaskGeneration` read them. Mask parity can only be seen on the screen or in a
video recording (`ksa-agent video record`, OBS).

# Scenarios

Every scenario first releases the bridge's mouse button: a run that fails mid-drag leaves it held, and the next
run's pointer move would otherwise drag whatever window it holds. Windows that a failed run left open can still
trip the next run. `themed-windows` asserts that `DestinationBrowserWindow.Toggle` opened its window, because
Toggle is that window's only opener. Close it by hand (`call reflect.call path=KSA.DestinationBrowserWindow
method=Toggle`) when that assertion fails.

| Scenario | Takes | Proves |
| --- | --- | --- |
| `smoke` | ~2 s | The shared smoke steps, plus: the mod attached, each of the four Harmony patches installed (asked of Harmony), no fault, `referenceGameBuild` 2026.12.16.6121, frames processed, the Mods menu drawn in the menu bar. |
| `settings-window` | ~8 s | The console-style settings window: opened by `wobble.settings` and placed at (200, 30), it draws (`settingsUi.frames` at least 5), opens on WOBBLE showing PLAYFUL (the defaults), is eligible and not blocked. Then, clicking at the centres in `settingsUi.items`: SUBTLE sets 0.55 / 0.7 and the strip shows SUBTLE; the Wobble toggle turns the effect off (mode `disabled`) and on; WINDOWS opens with at least one eligible window; DIAGNOSTICS opens and its Identity Output toggle turns the check on and off; Reset Preferences on WOBBLE restores 1.5 (PLAYFUL); the title strip's X closes the window. Pictures `console-wobble-tab`, `console-wobble-off`, `console-windows-tab`, `console-diagnostics-tab`. |
| `drag` | ~16 s | Opens the settings window at (240, 40) and drags its title bar in four steps with the button held. Mid-drag: `dragging`, `peak` over 2 px, mode `wobbling`, lists substituted, `published` and `coverageMask.builtFromPublished`; picture `mid-drag`. After release and 3 s: not active, offset under 0.1 px, moved over 20 px, mode `idle`, nothing published, no fallback. Then Subtle (0.55, 4 Hz, 0.7) and Classic (1, 3.2 Hz, 0.48) drags; the defaults are Playful's (1.5, 2.7 Hz, 0.36). |
| `controls` | ~13 s | Effect disabled: a drag moves the window but nothing is published and the peak stays 0. Excluded window: not eligible, no wobble, then included again. Screen edge (x = 0): not eligible. Paused (`time.set 0`): a drag still wobbles (UI clock). |
| `identity` | ~3 s | Identity output check with the vessel in view and the simulation paused: mode `identity`, lists copied, frames published, no fallback, the mask built from the published lists. Compare `identity-on` with `identity-off-after` using `harness/ksa-agent image diff`. `identity-off-before` is taken while the camera is still settling after `camera.orbit`, so it differs everywhere. |
| `menu` | ~20 s | Works Mods > Wobbly Windows (inside StarMap's Mods menu) with the pointer at the centres the mod reports: a click on the Mods header opens it, hovering its Wobbly Windows entry for 30 frames opens the submenu; Settings opens and closes the settings window; Enabled turns the effect off (mode `disabled`) and on. |
| `themed-windows` | ~20 s | At 1280x720, each window is opened by the game's own call and checked in turn. The Mission Planner (5969) is placed at (60, 40) and dragged up and right. The Destinations window (6047) fills the viewport less 16 px, so it stays eligible only within about 14 px of where it opens; it gets a 12 px drag and a small wobble (peak at least 0.5 px). The controlled vehicle's info window is an `AlwaysAutoResize` celestial window; its size is stable over 10 frames (the 6053 fix) and held at the viewport height less 32 px, so it is dragged sideways at the top margin. Each wobbles (picture mid-drag) and settles. Restores 960x540. |
| `collapse` | ~20 s | At 1280x720, the kFS editor (the one window with KSA's own collapse, 5968, also held at full height and dragged sideways at y 16): wobbles expanded, collapses on a title double-click (height at most 80 px, no fault), the 42 px collapsed strip wobbles when dragged in 15 px steps, expands back to its exact height and wobbles again. |
| `typing` | ~4 s | The text-input guard: with no text field active it runs and passes keys on. With the console open and typing (`wantTextInput`) it passes them on, so the console path is kept. With the Destinations registry's Filter box clicked into (an ordinary ImGui text field) it consumes them, and typed text reaches the field. The click is at a fixed point, which assumes the default interface scale. |

# Last live run

2026-12-24, Windows 11, KSA 2026.12.16.6121, profile `low`, fresh launch: all nine scenarios passed with the same step
counts as below. The mid-drag pictures of the Mission Planner, Destinations and vehicle windows show the whole window
skewing and no holes behind it.

2026-12-11 (console style), Windows 11, KSA 2026.12.7.6067, profile `low` at 1920x1080, fresh launch: all nine
scenarios passed with the console-style settings window: `smoke` 35/35, `settings-window` 102/102, `controls`
138/138, `drag` 134/134, `identity` 44/44, `menu` 98/98, `collapse` 150/150, `typing` 56/56, `themed-windows`
153/153. The mid-drag pictures show the console shell (bezel, title strip, body, footer) skewing as one piece.

Earlier, 2026-12-11, Windows 11, KSA 2026.12.7.6067, harness profile `low`, after a fresh launch. The table is the full run
before the move into StarMap's Mods menu. After the move, the same day, `smoke` (35/35), `menu` (98/98, through
Mods > Wobbly Windows) and `drag` (134/134) passed again on a fresh launch.

| Scenario | Steps | Key numbers |
| --- | --- | --- |
| `smoke` | 35/35 | 13 windows tracked, menu header at (315, 13) |
| `drag` | 134/134 | Peak 52.8 px (Playful/default), 19.36 (Subtle), 35.2 (Classic); 53 wobbling frames; settles to 0 |
| `controls` | 138/138 | Disabled and excluded: peak 0; paused: peak 52.8 px |
| `identity` | 44/44 | 1 list, 1068 vertices copied in 0.008 ms; `identity-on` against `identity-off-after`: 0.26% of pixels changed, all of it the console's screenshot lines and the camera toast, none in the windows |
| `menu` | 77/77 | |
| `themed-windows` | 153/153 | Peaks: Mission Planner 54.9 px, Destinations 5.77 px, vehicle info 44.88 px |
| `collapse` | 150/150 | Peaks: expanded 41.68 px, collapsed strip 5.04 px, re-expanded 41.68 px |
| `typing` | 56/56 | |

`drag`, `controls` and `menu` were then run again at 960x540 and passed with the same peaks. Frame cost on the
settings window was 0.52 ms for 15,981 vertices. The first drag after a launch measured 10 ms once (JIT warm-up).
The mid-drag pictures show the expected skew of the whole window, bezel and contents together.

The game opened at 1920x1080 although the `low` profile asks for 960x540. The scenarios do not depend on the
size: they place windows themselves and read every coordinate from the mod.

# Not scriptable yet

* **Mask holes on screen.** No screenshot can show them (above). Use a video recording or a person.
* **Game hotkeys while typing.** `ui.keys` feeds ImGui, not the game's key callback, so the scenario proves the
  guard's decision through `OnKeyAll` rather than a hotkey that did not fire. `|` opening the console goes
  through the same callback and is checked by hand.
* **UI scale and DPI changes, docking, popups and tooltips over a wobbling window, collapsing during a wobble,
  and shutdown.** `game.quit` ends the run. Check the log after `ksa-agent stop` for `Shutdown cleanup failed`
  (it must be absent).
* **Visual quality of the deformation** (bezels, children, tables) is judged from the mid-drag pictures. Nothing
  measures it.
