---
type: Validation Guide
title: Testing Blasto in the game
description: How Blasto is tested in the running game through the repository harness - its layer and reflection-probe profile, its blasto.* bridge commands, its nine scenarios and what each proves, and what is still checked by eye or not scripted.
tags: [blasto, testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-11T18:00:00Z }
status: stable
---

# The harness for Blasto

Blasto's harness layer is `mods/blasto/ksa-agent.json`. It builds `Blasto.slnx` in Release, deploys
`artifacts/stage/blasto`, and adds the launch profile `blasto-reflections`: the base `low` profile with
`graphics.vesselCubemapReflections` on. The game creates its six reflection-probe viewports only at start, so this
profile is the only way to test them. No test designs or saves are installed. The scenarios fly the startup
"Rocket", stand it on Luna or Mars with `vehicle.land` and make their own saves.

```sh
harness/ksa-agent --mod blasto launch --build                  # low profile: every scenario but reflections
harness/ksa-agent --mod blasto run smoke
harness/ksa-agent --mod blasto run test-mark                   # ... exhaust, rebuild, tuning, saves, window
harness/ksa-agent stop
harness/ksa-agent --mod blasto launch --build --profile blasto-reflections
harness/ksa-agent --mod blasto run reflections
harness/ksa-agent stop
```

How to use the harness is in [HARNESS.md](../../../harness/docs/HARNESS.md); the commands that run inside the game
are in [BRIDGE.md](../../../harness/docs/BRIDGE.md). Run commands from the repository root. From Git Bash on
Windows, use `cmd //c "harness\ksa-agent.cmd --mod blasto ..."`. `run <name> --check` validates a scenario without a
game.

# Rules

- Wait inside the game (a scenario's `sleep`, `bridge.wait`), never in the shell.
- Blasto queues its actions to the next simulation apply, after the physics workers join. That covers the test mark,
  "Clear marks" and exhaust samples. Call, wait about a second, then read `blasto.state`, and keep the simulation
  running (`time.set speed=1`; every scenario's prelude does this).
- The original Luna scenarios start the same way (the relief comparison clears both sites before landing):
  - release the bridge's pointer button (`ui.pointer down=false`; a failed run can leave it held), release any
    hold, turn on `vehicle.protect`, and stand the Rocket at 5 N 100 E (the sun is about 50 degrees up
    on the startup clock);
  - clear the marks, then reset the tuning with effects and dust on, the highlight off and the window closed;
  - check that the renderer is ready with one pipeline set and no failures.

  So the scenarios run in any order, any number of times.
- `blasto.state` is the evidence, and a picture is for what state cannot show: how the mark looks, flicker, terrain
  holes. When a change adds something a picture cannot show, add it to `blasto.state` (`src/Mod.Agent.cs`).
- `renderer.unboundSwaps` is the Render seam's signal. It counts terrain renders that ran with Blasto's pipelines
  and set but never reached the one patched `BindDescriptorSets` (`TerrainBlastRenderer.ReplaceForwardBinding`). It
  is 0 while the seam holds. Renders that Blasto leaves stock are not swapped, so they do not count: effects off, no
  nearby body, distant rendering.
- The ranges in the scenarios come from the first in-game run, with margin. They catch a change; they do not define
  correct behaviour.

# Bridge commands

`src/Harness/AgentCommands.cs` holds thin wrappers. The logic is in `src/Mod.Agent.cs`, and the window actions call the
same methods as the controls, including `PlaceTestMark`, `RequestClearMarks`, `ResetTuning`, `TryApplyTuning`. The
attribute comes from `harness/sdk/AgentHooks.props`: it is compiled in, adds nothing to the payload, and the
commands never run without the harness.

| Command | What it does |
| --- | --- |
| `blasto.state` | Reports everything below. A failed initialization reports `running: false` and the message instead of an error. |
| `blasto.settings` | Applies any of the thirteen settings, as the window's controls do. Invalid values are refused and the old settings kept. `reset` is the window's Reset Tuning. `highlight` and `window` last only for the session. Returns `blasto.state`. |
| `blasto.testMark` | The "Place test mark below vehicle" button. `highlight=false` turns the highlight back off at once. |
| `blasto.inspect` | Frame the newest retained site on the controlled vehicle's body using the free camera. Aim at `along` and `side` metres along its saved U/V axes. Move back `behind` metres along U, rise `height` metres (up to 5 km) and use `fov` degrees. Returns the site id and profile. Move the ship clear before shooting. |
| `blasto.clear` | The confirmed "Clear marks" button. |
| `blasto.rebuild` | `Program.ScheduleRendererRebuild`, the rebuild a graphics-settings change triggers. Returns `expectBuildsAtLeast` for the next state. |
| `blasto.window` | `visible`; `tab` (`effects`, `tuning` or `diagnostics`); `diagnostics` (same as `tab: diagnostics`); `fit` (the whole window inside the game window); `scrollTo` (a recorded control: opens its tab and scrolls it into view). |
| `blasto.diagnostics` | The "Copy diagnostics" report as text. `log=true` also writes it to the game log. The clipboard is not touched. |

What `blasto.state` reports:

- **Mod:** `running`, the message, the version, the settings, and `menu` (StarMap's Mods > Blasto entry:
  `registered`, `label`, and `clicks`, the times it toggled the window).
- **SurfaceMarks** reports its assembly path in `core`. The smoke test checks `privateCore` to confirm it
  loaded in Blasto's own context. For a joint check, launch with
  `--mod blasto,one-small-step,magic-legs,ooo-rovers-core` and compare `blasto.state`, `steps.state`,
  `marks.state` and `rover.tireTracks`. Each should report a different mod folder and `privateCore=true`.
- **Store and marks:** the store's counts; `marksByBody`; up to 32 marks with body, profile, radius, exposure, seed,
  strength, rounded `centerCcf` (compared exactly to prove a mark did not move) and `distanceToVehicle`.
- **Renderer:**
  - status, `ready`, `pipelines`, `builds`, `failures`;
  - `renderCalls`, `swappedRenders`, `privateBinds`, `unboundSwaps`;
  - `mainView`, and every view that drew, with its game `ViewportType`;
  - `probeViews` and `probeViewsWithMarks`, counting reflection-probe views.
- **Simulation:** the capture, surface, deposit and error counters, the last surface result, the test placement
  status, and dust (`active`, `emitted`, `failed`).
- **Saves:** the persistence status.
- **Game switches Blasto depends on:** reflection probes, terrain tessellation, particles, wireframe.
- **Window controls:** `ui`, with the centre of each recorded control in window pixels and whether it is visible
  (`Diagnostics` is the DIAGNOSTICS tab segment).
  The controls are `Enable`, `Dust`, `ResetTuning`, `Diagnostics`, `Highlight`,
  `PlaceTestMark`, `CopyDiagnostics`, `ClearMarks`, `ClearConfirm` and `ClearCancel`.

# Scenarios

All are in `tests/game/scenarios/`. Times are from the run of 2026-12-11 (Windows, 1920x1080), without launch.

| Scenario | Proves | Pictures | Time |
| --- | --- | --- | --- |
| `smoke` | The shared smoke steps, plus: Blasto initialized; one private pipeline set, built with no failures; `unboundSwaps` 0; 14 view slots (KSA 6016+); no simulation errors; a save status. Runs anywhere. | start | <1 s |
| `test-mark` | The test mark lands under the vehicle (20 m, exposure 3) with the highlight on. With the highlight off the main view binds the mark at 60 m (20 m x size 3). The mark keeps its exact `centerCcf` and id after the vehicle is stood 76 m away, and the main view stays bound. The diagnostics report and clear also work. | highlight, mark from above, two low frames 3 frames apart (flicker), after the move | 17 s |
| `relief` | Stand the ship at 5 N 100 E on Luna and 18 N 77 E on Mars. Place a mark, move the ship clear, check the renderer and profile, then compare full material, zero darkness and zero visibility from one viewpoint. The camera returns to Orbit. | 95 m, 250 m, 500 m and 1.25 km overhead, bare pairs at both higher views, scour, relief, bare and grains on each body | varies |
| `exhaust` | A real burn: the Rocket is held upright 40 m above Luna with its main engines at 25 % throttle for 5 s. Nozzle samples are captured, the probe hits the terrain, exposure builds at least one Luna mark under the vehicle, dust bursts start, and there are no errors. After shutdown and landing, the mark keeps its id and exposure. | burn, after, then wide, 250 m, scour and detail views with the ship clear for overlapping plume inspection | varies |
| `rebuild` | Two renderer rebuilds each raise `builds` with no failures and keep the mark bound. Terrain tessellation off and on (`GameSettings.Current.Graphics.TerrainTessellation`) and the wireframe view (`PlanetRenderer.Wireframe`) keep every swapped render on the patched bind. | after each rebuild, tessellation off/on, wireframe | 21 s |
| `tuning` | Size 1 draws the mark at 20 m without changing the stored 20 m; visibility 0 is applied. Effects off leaves the main view stock ("Effects disabled"); on binds the mark again. An invalid size is refused with its `tuningError` and the settings kept; that call fails on purpose and is `optional`, so the report counts one failed step while the run passes. Reset restores defaults and keeps the switches. | size 1, size 3, visibility 0, effects off | 13 s |
| `saves` | Mark plus size 4 / darkness 2: "Saved 1 blast marks." After clearing, a bare save: "Saved 0 blast marks." Loading the first restores the same mark (id, seed and anchor) and settings, bound in the main view. Loading the bare one leaves no marks and default settings. Leaves `blasto-test-marked` and `blasto-test-bare` in the test instance; the next run overwrites them. | restored | 16 s |
| `reflections` | Needs `--profile blasto-reflections`; otherwise it fails its first check. Probes are active; all six reflection-probe views (slots 8-13, beyond the eight of KSA 5949) draw and bind the mark; the main view too; a rebuild keeps all six. | probes, after the rebuild | 11 s |
| `window` | Mods > Blasto in StarMap's Mods menu opens the window (clicked at fixed points read from a 1920x1080 picture, because StarMap draws that menu and Blasto cannot record it). The rest is clicked by the harness pointer at the recorded points. Place Test Mark Below Vehicle (DIAGNOSTICS tab) places the mark and turns the highlight on. The Highlight Marks toggle turns it off. Reset Tuning (TUNING tab) restores a changed size. Clear Marks... then Clear Marks (EFFECTS tab) removes the mark. Mods > Blasto again closes the window. The pictures are the check on the console look. | the Mods menu, the EFFECTS and TUNING tabs, window with highlight, window with mark | 19 s |

# Not scripted, and why

- **Vulkan validation layers.** The harness does not turn them on, so a scenario cannot catch a validation message
  that never reaches stdout. `harness/ksa-agent logs` shows the `[Blasto]` lines and errors after a run. Turning
  the layers on is a harness feature (a profile `launch.env`), not a Blasto one.
- **How a mark looks:** feathering, streaks, no swimming, native shadows on and around it at low sun, terrain
  without holes. The pictures are read by eye. The harness has `image diff`, but no scenario step compares two
  pictures, so the flicker pair in `test-mark` is also read by eye.
- **Earth soil, shoreline and water profiles.** A diagnostic mark at 24 S 69 W returned Soil on 6121. Repeat the Luna section of `relief` with Earth, moving 0.0008 degrees north for the pictures. Real burns at the shoreline and over water still need a site and a run.
- **Loading a save from another star system** (`SwapSystem`, "New scene; blast marks cleared."). The bridge has no
  new-game or system-switch command, and making such a save needs the main menu.
- **Malformed sidecar and unknown schema.** This needs a broken `blasto.json` in a save folder. A test save under
  `tests/game/saves` with a deliberately invalid sidecar would do it through the layer's `content`. Not added yet.
- **Frame-time cost at 1, 16 and 64 sites.** `bridge.frameTimes` could measure it, but there is no command that
  places many marks. A `count` on `blasto.testMark` would be the next addition.

# With EarthStream

EarthStream is a third-party mod, so this is a recipe and not a scenario. Add its unpacked release folder to `mods` in
the git-ignored `harness/ksa-agent.local.json` (`"id": "EarthStream"`, `"build": ["cmd", "/c", "exit", "0"]`,
`"stage": "<folder>"`; that list replaces the layer's, so name blasto too) and give it a private `cacheRoot` in its
`mod.local.toml`. After launch, `blasto.state` must show `renderer.shadersFromOtherMods` = `["PlanetFrag"]` and no
failures. Hold a vehicle over Los Angeles by day and London by night and take each picture with `blasto.settings`
`enabled` true and false: they must look the same. A test mark on open ground must show on the imagery.

# Overhead comparisons

Use the 60° field of view in `relief`. Compare each 500 m and 1.25 km shot to its matching bare frame. The script checks the camera range and main view binding even at 1.25 km. Look for the darker core inside an uneven brighter area on Luna and a broader darkening around the grooves on Mars. Check the 250 m view in `exhaust` for the combined effect of real engine marks. Use `launch --deploy` after building separately so the harness refreshes its private DLL.

# History

- 2026-12-29, soil relief on 6121. For the second light angle, repeat `relief` at longitudes −7 on Luna and 120 on Mars, keeping both the placement and the move at that longitude. These are different sites. Under low sunlight look for stair steps on the diagonal streaks. Compare the close engine views in `exhaust` for excessive contrast where plumes overlap. The amount of overlap depends on the burn. At 5 N 137 E the lunar site was in deep terrain shadow at startup, making it unsuitable for comparison.

- 2026-12-24, KSA 2026.12.16.6121, Windows: every scenario on Windows, 8 of 8: on `low` smoke 27 steps, test-mark 74, exhaust 58, rebuild 86, tuning 70, saves 65, window 115; on `blasto-reflections` smoke 27 and reflections 51. The log has no shader, hook or renderer error, and the pictures of marks, exhaust, rebuild and reflections were looked at. By hand, marks on Luna under a low sun (4 and 12 degrees) darken with the ground and leave no holes.
- 2026-12-22, marks added to other mods' terrain shaders (KSA 2026.12.7.6067, Windows). With EarthStream 0.1.2: imagery
  and city lights stay with Blasto on (they vanished before), a test mark draws on the imagery, rebuild 86/86. Alone:
  smoke 27/27, test-mark 74/74, exhaust 58/58, rebuild 86/86, tuning 70 checks (plus the refused call), saves 65/65,
  window 115/115, reflections 51/51.
- 2026-12-11, console-style window (KSA 2026.12.7.6067, Windows, 1920x1080, `low`): window 115/115 (two new
  tab pictures), tuning 70 checks plus the refused call. The footer messages were shortened to fit it
  (`Test mark placed, highlight on.`, `Tuning rejected: <reason>`), and the scenarios expect the new texts.
- 2026-12-11, last live run (KSA 2026.12.7.6067, Windows, 1920x1080): every scenario passed. On the `low` profile:
  smoke 27/27, test-mark 74/74, exhaust 58/58, rebuild 86/86, tuning 70 checks (plus the refused call), saves
  65/65, window 108/108. On `blasto-reflections`: reflections 51/51 (six probe views bound with the mark, also
  after a rebuild) and smoke 27/27. Both logs had the three `[Blasto]` init lines and no error lines. The
  guessed expectations held: engine ignition with `vehicle.engine` on the startup Rocket, `unboundSwaps` 0, six
  probe views, the recorded pointer points and the message texts. Changes from that run: each scenario first
  releases the bridge pointer, tuning asserts the refusal through `tuningError`, and window opens and closes
  the window through Mods > Blasto after the menu moved into StarMap's Mods menu.
- 2026-12-11: commands and scenarios added on KSA 2026.12.7.6067, validated offline (`--check`). The checks they
  encode were done by hand in game the same day ([ksa-6067-compatibility.md](ksa-6067-compatibility.md)).
