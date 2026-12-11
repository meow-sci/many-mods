---
type: Validation Guide
title: Testing Wobbly Windows in the game
description: The wobble.* bridge commands and what the smoke, drag, controls, identity, menu, themed-windows, collapse and typing scenarios check, including what a screenshot cannot show.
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
| `wobble.state` | `resetCounters` | `loaded`, `attached` (main ImGui context hooked), `patches` (`PrepareImGui`, `DrawProgramMenusHook`, `Shutdown`, `OnKeyAll`: asked of Harmony now), `allPatched`, `faulted`, `fault`, `mode` (`waiting`, `ready`, `disabled`, `idle`, `wobbling`, `identity`, `fallback`), `status` (the Diagnostics text), `referenceGameBuild`, settings (`enabled`, `strength`, `frequency`, `damping`, `excludedWindows`, `identityOutput`, `settingsWindow`), last frame (`activeWindows`, `trackedWindows`, `eligibleWindows`, `outputLists`, `outputVertices`, `processingMs`, `published`), `peakOffset`, `counters` (`framesProcessed`, `framesPublished`, `framesWobbling`, `framesIdentity`, `framesFallback`, `guardCalls`, `guardConsumed`, `menuDraws`), `menu` (`drawn`, `open`, `header`, and while open `enabledItem`, `settingsItem` centres) and `coverageMask` (`setting`, `activeThisFrame`, `builtFromPublished`). |
| `wobble.windows` | | Every root window seen last frame, as `wobble.window` describes it. |
| `wobble.window` | `name`, `dx`, `dy`, `mark`, `resetPeak`, `placeX`, `placeY`, `exclude` | One window by part of its ImGui name: `id`, `name`, `eligible`, `blocked`, `excluded`, `dragging`, `active`, `offset` (largest displacement now, px), `peak` (largest since `resetPeak`), `pos`, `size`, `grab` (a title-bar point), `center`, `step1`..`step4` (a drag from `grab` by `dx`, `dy`, default 160, 80) and `moved` since `mark`. `placeX`/`placeY` move the window on the next frame; `exclude` edits the saved exclusion list as the settings window does. |
| `wobble.settings` | `enabled`, `strength`, `frequency`, `damping`, `identityOutput`, `window`, `reset`, `save` | Changes settings as the menu and settings window do (saved half a second later), then returns `wobble.state`. `identityOutput` is the Diagnostics check box and is not saved. |
| `wobble.keyguard` | | Sends a release of the unbound key F25 through the patched `GameSettings.OnKeyAll` (the first step of the game's key dispatch) and returns `wantTextInput`, `consoleOpen`, `guardExpected`, `guardRan`, `guardConsumed`, `consumed`. |

Window names: this mod's settings window is `WobblyWindows.Settings`. KSA's `ImGuiWindow` subclasses are named
`##<full type name>_<n>` (`VehicleMissionPlannerWindow`, `DestinationBrowserWindow`, `KfsEditorWindow`). Celestial
and vehicle info windows are `##<id>Celestial`.

**A screenshot cannot show coverage-mask holes.** The game turns `UiCoverageMaskSystem` off for every frame of a
screenshot capture (`ActiveThisFrame` requires `!IsScreenshotCaptureActive`), `ui: true` included. Mask parity is
proven by `coverageMask.builtFromPublished` instead: in the last rendered frame the mod had published its lists
and the mask was active, so `RecordMaskGeneration` read them. Mask parity can only be seen on the screen or in a
video recording (`ksa-agent video record`, OBS).

# Scenarios

The expected ranges were set from the code, not yet from a live run (the game was not available when they were
written). Adjust them from the first run's report, with margin.

| Scenario | Takes | Proves |
| --- | --- | --- |
| `smoke` | ~2 s | The shared smoke steps, plus: the mod attached, all four Harmony patches installed (asked of Harmony), no fault, `referenceGameBuild` 2026.12.7.6067, frames processed, the menu drawn in the menu bar. |
| `drag` | ~25 s | Opens the settings window at (240, 40) and drags its title bar in four steps with the button held. Mid-drag: `dragging`, `peak` over 2 px, mode `wobbling`, lists substituted, `published` and `coverageMask.builtFromPublished`; picture `mid-drag`. After release and 3 s: not active, offset under 0.1 px, moved over 20 px, mode `idle`, nothing published, no fallback. Then Subtle (0.55, 4 Hz, 0.7) and Playful (1.5, 2.7 Hz, 0.36) drags. Works at the low profile's 960x540. |
| `controls` | ~30 s | Effect disabled: a drag moves the window but nothing is published and the peak stays 0. Excluded window: not eligible, no wobble, then included again. Screen edge (x = 0): not eligible. Paused (`time.set 0`): a drag still wobbles (UI clock). |
| `identity` | ~5 s | Identity output check with the vessel in view and the simulation paused: mode `identity`, lists copied, frames published, no fallback, the mask built from the published lists. Pictures `identity-off-before`, `identity-on` and `identity-off-after` should match: `harness/ksa-agent image diff <a> <b>`. |
| `menu` | ~15 s | Works the Wobbly Windows menu with the pointer at the header and item centres the mod reports: the menu opens; Settings opens and closes the settings window; Enabled turns the effect off (mode `disabled`) and on. |
| `themed-windows` | ~40 s | At 1280x720: the Mission Planner (5969), the Destinations window (6047) and the controlled vehicle's info window (an `AlwaysAutoResize` celestial window, size stable over 10 frames per the 6053 fix) are each opened by the game's own call, eligible, wobble when dragged (picture mid-drag) and settle. Restores 960x540. |
| `collapse` | ~30 s | At 1280x720, the kFS editor (the one window with KSA's own collapse, 5968): wobbles expanded, collapses on a title double-click (height at most 80 px, no fault), the collapsed strip drags without a fault, expands back to its exact height and wobbles again. |
| `typing` | ~10 s | The text-input guard: with no text field active it runs and passes keys on; with the console open it passes them on (console path kept); with the kFS editor's text box clicked into it consumes them (optional steps, since the click target is the editor's centre). |

# Not scriptable yet

* **Mask holes on screen.** No screenshot can show them (above). Use a video recording or a person.
* **A non-console text field other than the kFS editor.** The bridge cannot hold a modifier key, so it cannot
  ctrl-click a slider into text input. The settings window's sliders cannot be typed into from a scenario.
* **UI scale and DPI changes, docking, popups and tooltips over a wobbling window, and shutdown.** `game.quit`
  ends the run. Check the log after `ksa-agent stop` for `Shutdown cleanup failed` (it must be absent).
* **Visual quality of the deformation** (bezels, children, tables) is judged from the mid-drag pictures. Nothing
  measures it.
