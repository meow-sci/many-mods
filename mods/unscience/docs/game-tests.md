---
type: Validation Guide
title: Testing unscience in the game
description: The harness layer, the unscience.* bridge commands and what the smoke, menu, panels, dropdowns, toolbox-list, pages, paint, render-filter, blinky-signal, free-fallin, thug-life, hot-pursuit and pebbles scenarios check, with the 6067 acceptance item each covers, the results of the latest live run on KSA 2026.12.16.6121 and what is still not scriptable.
tags: [testing, harness, scenarios, ksa-agent, validation, ksa-6121]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-24T15:45:00Z }
status: verified
---

# Blender playback

Run `harness/ksa-agent --mod unscience run dance` in a fresh harness instance at 1×.
The scenario uses DOH to spawn an EVA target, takes control and uses `unscience.dance` to play
the embedded Action. It checks the native sample clock at mid-clip and release at the endpoint.
All 27 steps passed on 2026-12-28 in the isolated Windows low-profile instance on KSA
2026.12.16.6121. The clock sampled 0, 1.9547238 and 5 seconds, and the override cleared at
the last check. Review the windmill, floss and rest screenshots for lowered elbows,
glove clearance and the handles parking during the dance and returning after playback.
A second run from the side (azimuth 200°, elevation −7°, distance 2) showed the near
glove going behind the hip, returning to the starting side and then switching roles.
Screenshot timing depends on render latency. Use the Blender Action markers to inspect
the exact counts.
For a mesh check across the full clip, see
[Blender verification](../../../tools/kitten-eva/README.md#verification).

# Status

All thirteen scenarios pass in the game on KSA v2026.12.16.6121 (2026-12-24, Windows, `low` profile, 1920 x 1080), 888
steps; the table below is that run. They first ran on 6067 (2026-12-11), which was
also the in-game verification of that upgrade. It found and fixed three mod defects (Hot Pursuit windows, Pebbles never applying, a spurious War Paint startup
error) and one bridge defect (`unscience.paint`), and pinned the guessed expectations and camera poses.

| Scenario | Steps passed | Live readings |
| --- | --- | --- |
| `smoke` | 26/26 | 31 submods, 37/37 patch groups, 90 game methods patched, no problems; filter owners Blinky, Its So Shiny, capsule glass; Vehicle Paint seams 4/4; Thug Life ready |
| `menu` | 77/77 | Mods > Unscience opens; Toolbox opens and closes the window; Don't Stifle Me's submenu opens |
| `panels` | 20/20 | 31/31 pages rendered by the tour, 0 update and 0 render errors |
| `dropdowns` | 195/195 | every popup inside the screen and as wide as its box; picks by Enter and by mouse taken, Escape and outside clicks keep the choice |
| `toolbox-list` | 88/88 | window 1200 wide with the list, 894 without, 1200 again; 32 choices in the dropdown |
| `pages` | 176/176 | every page and window pictured, 0 errors |
| `paint` | 45/45 | 4 compiles: `MeshNormalIndirect.frag` and `MeshIndirect.frag` true, `MeshIndirectRaytraced.frag` false; 383 parts painted; bit shift 14; magenta in the main view and in a camera window, blue Tint, stock after Disable |
| `render-filter` | 79/79 | Bare capsule 32 composes, nothing hidden; Blinky lit hides 11904 part draws (1 ignition); checkerboard shows 8 of 16 lights, all on 16; capsule glass hides the two window models |
| `blinky-signal` | 30/30 | `unscience-probe-1` over Luna's far side: authority NoSignal, no-signal hold, signal Lost; ignitions held back, vehicle not ignited |
| `free-fallin` | 36/36 | 5 canopies seen; skinned vertex, `ModelPbr`, `ModelNormal` compiled; checker canopies in the main view and in a camera window |
| `thug-life` | 36/36 | 131 draws, 0 probe skips, 0 target mismatches; glasses on the DOH kitten's helmet and on the capsule |
| `hot-pursuit` | 53/53 | Square feed fitted, sized and shown 720 x 720; 2:1 feed 1280 x 640; 480 x 270 shown 1:1 |
| `pebbles` | 27/27 | Grass replaced by a source-colour Box on Earth: 5 types, 207 materials, 5 source-colour materials, 8 shader keys, 4 compiles, no faults; Restore clears it |

Log: no exception from the mod, no Harmony failure ("37/37 groups completed ... 0 failed"), no validation line.
Three lines that look alarming but are not mod faults:
* `war-paint: The kitten material system is not created yet...` (INFO). It was an ERROR before 2026-12-11; see
  [the 6067 compatibility notes](ksa-6067-compatibility.md#live-run-2026-12-11).
* `[unscience] Runtime networking: INCOMPATIBLE`. It is a harness artefact: the agent bridge loads the game folder's
  `System.Net.Sockets` into its own load context, and `RuntimeBootstrap` reports any non-default copy. Unscience
  itself has no networking consumers, and the report only logs. Players do not see it.
* `blinky: WARNING - no pixel can light` in `render-filter`: `simple-capsule-1`'s tank is empty, so the pixels
  ignite (counted) but draw no plume. Filling it in `vehicle.xml` (H2(l)/O2(l) moles) did not load as propellant
  (the vehicle still reports 38.6 kg), so the scenario asserts hidden draws, not plumes.

# Harness layer

`ksa-agent.json` deploys the mod, the test design in `tests/game/vehicles/` and `tests/game/pngs/` into the
instance's `.unscience/pngs` (the shared PNG library Free Fallin and Graffiti pick from).
`simple-capsule-1` is the stock medium capsule with a half-height tank, heat shield and parachute bay (the same
design sky-fawkes and influenced use); it has no crew, no engines and no probe core, and its tank is empty. Its
long axis is the part's +X, with the parachute bay at X 0.93. `unscience-probe-1` is a lone ProbeCoreSmallA
with two radial batteries and a truss foil: an uncrewed vessel with a probe core, which loses control to
`NoSignal` out of signal (the game's default loss rule). `unscience-canopy-test.png`
is a 256 px magenta/cyan checkerboard with a yellow X, so a projected canopy is easy to tell from the stock one.

`KsaPaths.UserDataDir` follows the game's `Constants.DocumentsFolderPath`, which StarMap points at the harness
instance (`-InstancePath`); before 2026-12-11 it read `Documents/My Games/Kitten Space Agency` directly, so harness
runs wrote unscience's window state, presets and libraries into the player's own folder.

Run: `harness/ksa-agent --mod unscience launch --build`, then `harness/ksa-agent --mod unscience run <scenario>`.

# Bridge commands

All live in the shipped entry assembly (`unscience/AgentCommands*.cs`), the one assembly the bridge is sure to have
loaded when it scans; they reach panel internals through `InternalsVisibleTo("MeowSci.Unscience")` in the
free-fallin, thug-life, hot-pursuit, pebbles and doh libraries. Each drives a submod through the call its
panel button makes; where the panel needs a mouse pick (Hot Pursuit placement) the command calls the same mount code
with a part and a normal instead. Without the harness they are never called.

| Command | Params | Result |
| --- | --- | --- |
| `unscience.state` | | `ready` and `problems`; `initialized`, `submodCount`, per submod `name`, `type`, `visible`, `panelsRendered`, `updateErrors`, `renderErrors`, `lastError`; `patches` (`attempted`, `completed`, `failed`, `failures` with errors, `patchedMethods`: game methods carrying a `MeowSci.Unscience` patch); `seams` (`partRenderFilter` installed/operational/owners, `vehiclePaint` patches/required, `thugLife`). |
| `unscience.menu` | | Mods > Unscience (`unscience/UnscienceMenu.cs` over `shared/ModsMenu`): `installed`, `hookPatched` (the suite's postfix still on `Program.DrawProgramMenusHook`), `label`; from the last frame that drew the main menu bar `drawn`, `modsOpen`, `open` and the centres (`ui.pointer` coordinates) `modsHeader`, `header` (the Unscience entry), `toolboxItem`, and `submenus` (`label`, `header`, `open`) in submod order; `windowVisible`. |
| `unscience.window` | `visible`, `page`, `showAll`, `list`, `left`, `tour`, `clearErrors` | F11; opens the page whose feature name starts with `page` (`Toolbox` for its own); lists all or no features; `list` shows or hides the list as the title button does; `left` moves the window; `tour` opens every listed page once, one a frame. Returns `unscience.state` (with `page`, `list`, `width` and `touring`). |
| `unscience.ui` | `find`, `scrollTo`, `off` | What the suite's windows drew (`shared/ConsoleUi/ConsoleTrace.cs`): `controls` by id with the `ui.pointer` position and `visible`; `combos` by id with `preview`, `open`, `filter` (`text`, `active`), `total`, `matches`, `highlight`, `rows`, `popup`, `inside`, `covers`. Recording starts with the first call: call it, wait two frames, call it again. |
| `unscience.filter` | `reset` | The shared part render filter: `installed`, `operational`, `faulted`, `owners`, and since the reset `composes`, `hiddenParts` (part predicates: Blinky, Its So Shiny), `hiddenModels` (model predicates: capsule glass), `selectionRemaps`. |
| `unscience.paint` | `enable`, `blend`, `all`, `allColor`, `paintVehicle`, `vehicle`, `clear` | Vehicle Paint: `active`, `enableError`, `lastError`, `patches`/`requiredPatches`, `compileCount`, `compiled` per target file, `mainViewCompiled` (`MeshNormalIndirect.frag`), `forwardCompiled` (`MeshIndirect.frag`), `requiredTargetsCompiled`, `blend`, `all`, `allColor`, `paintedNow`, `paintedParts`, `paintedTypes`, `bitShift`. |
| `unscience.blinky` | `vehicle`, `grid`, `build`, `cols`, `rows`, `pattern`, `off`, `destroy`, `renderPixels` | Blinky grids (`vehicle`, `name`, `cols`, `rows`, `ownedParts`, `lit`), the vehicle's `authority`, `noSignalHold`, `signal`, `requireSignal`, `ignited`, `throttle`, `ignitions` and `ignitionsHeldWithoutSignal`, and `filter`. |
| `unscience.shiny` | `vehicle`, `grid`, `build`, `cols`, `rows`, `color`, `intensity`, `pattern`, `off`, `destroy`, `renderParts` | Its So Shiny grids and `filter`. |
| `unscience.capsuleGlass` | `enabled` | `enabled`, `available`, `ivaForceRenderInstalled`, `ivaForceRenderEffective`, `filter`. |
| `unscience.freeFallin` | `mode`, `texture`, `tint`, `restore`, `deploy`, `vehicle` | The panel's `message`, `shadersAvailable`, `shaderError`, `compiled` (`skinnedVertex`, `modelPbr`, `modelNormal`), `applied`, `mode`, `texture`, `canopiesSeen`, `chutes` (states), `pngs`. `deploy` calls the game's `Parachute.Deploy` on every chute of the vehicle. |
| `unscience.thugLife` | `vehicle`, `wear`, `clear` | `error`, `ready`, `gpuReady`, `lastError`, `pairs` (`vehicle`, `part`, `visible`, `sliding`, `position`), `draws`, `probeSkips`, `targetMismatches`. A kitten gets the animated preset; any other vehicle a pair on its root part. |
| `unscience.doh` | `vehicle`, `count`, `name`, `offset` | `spawned` (`success`, `error`, `warning`, `kittens`, `first`) and every live `kittens` id. Spawned designs have no crew, so the kitten scenarios get their kitten here. |
| `unscience.hotPursuit` | `mount`, `vehicle`, `point`, `normal`, `rotation`, `translation`, `camera`, `width`, `height`, `remove`, `removeAll` | `error`, `main` (main viewport size), `cameras` (`id`, `vehicle`, `part`, `requested`, `fitted` by `ViewportEx.FitWithin`, `size`, `pending`, `shown` (content size of the camera's stock window, which 6067 draws the picture at), `resizePending`, `open`, `visible`, `status`). |
| `unscience.pebbles` | `body`, `mesh`, `targets`, `apply`, `restore` | `status`, `faults`, `bodies`, `meshes`, `someMeshes`, `live` (`body`, `status`, `types`, `materials`, `sourceColorMaterials`, `vertices`), `sourceColorKeys`, `sourceColorCompiles`. |

Counters (`ignitions`, `draws`, `probeSkips`, `sourceColorKeys`, compiled files) count since game start; the filter's
reset with `unscience.filter {"reset": true}`.

# Scenarios

| Scenario | 6067 acceptance item | What it proves | Time |
| --- | --- | --- | --- |
| `smoke` | Log: PartRenderFilter, nothing incompatible | The shared smoke plus suite readiness: 31 submods, 37/37 Harmony groups (a transpiler that finds the build incompatible throws and fails its group), at least 30 patched game methods, the filter's three owners, Vehicle Paint's four seams, Thug Life ready, no Update errors. | < 5 s |
| `menu` | Mods > Unscience in StarMap's Mods menu | The suite's postfix on the hook; with the bridge pointer at the reported rects, Mods opens, Unscience opens, Toolbox opens the window, Don't Stifle Me's submenu opens, Toolbox again closes the window. No real mouse over the game window. | ~20 s |
| `panels` | Cheap smoke for every submod | `unscience.window {tour}` opens every feature's page once: 31 rendered, no exception in any Update, page or floating window. | ~10 s |
| `dropdowns` | Filterable dropdowns | Works `ConsoleFilterCombo` with the bridge's pointer and keys on four real pickers (Pebbles' mesh, also with the window against the right edge, Rocky's ring band, Garry's Torch vessel and part): the filter has the keyboard when the list opens, the popup is inside the screen and at least as wide as its box, typing narrows it, arrows, Enter, Escape, a click on a row, a click outside and the wheel do what they should. No real mouse over the game window. | ~20 s |
| `toolbox-list` | Hiding the feature list | Works the button in the title strip and the dropdown that replaces the list with the bridge's pointer and keys: the window gets narrower, the dropdown opens inside the screen with every feature and the Toolbox's own page, a word of a topic and Enter open a page, a click opens another, the button brings the list and the old width back. No real mouse over the game window. | ~10 s |
| `pages` | Look of every page | A picture of every feature's page, the tabs behind them, the search, the Collider Workshop and the Skittles editor; no exception in any. Look at the pictures after a change to `shared/ConsoleUi` or a page. | ~40 s |
| `paint` | Vehicle Paint main view + camera window | Paint seams, `MeshNormalIndirect.frag` (deferred main view) and `MeshIndirect.frag` (camera window) compiled with the snippet, parts painted, bit shift 14; pictures stock, painted main view, painted Hot Pursuit window, Paint All in Tint, stock after Disable. | ~40 s |
| `render-filter` | Render filter: Blinky, Its So Shiny, capsule glass | 6067 `Compose*` filter hides Blinky pixel meshes (and nothing with Render Pixel Parts), Its So Shiny's unlit half of a checkerboard (and nothing all lit), the capsule's two window models; grids build, light and destroy. | ~40 s |
| `blinky-signal` | Blinky no-signal hold | Spawns `unscience-probe-1` 30 km over Luna's far side (lat 0, lon 180) with Require Signal on; a lit grid holds its ignition back and the vehicle stays unignited. | ~15 s |
| `free-fallin` | Free Fallin canopy | Full Canopy applied with the test PNG, the canopy seen drawing, `ModelNormal.frag` (deferred, the 6067 fix), `ModelPbr.frag` and the skinned vertex shader compiled; pictures main view and a camera window. | ~40 s |
| `thug-life` | Thug Life | Animated pair on a DOH kitten and a pair on the capsule drawn with no target mismatch; pictures face and UI. | ~20 s |
| `hot-pursuit` | Hot Pursuit feed fit | In a 1280 x 720 window a 2048 x 2048 feed is fitted inside the main viewport, square; 2048 x 1024 fitted; 480 x 270 untouched; each window's content (`shown`) is the feed's size, so the picture is not stretched; the game survives. | ~20 s |
| `pebbles` | Pebbles colour clutter | A stock Box with the source-colour material replaces Earth's Grass (the only Earth ecotype without colliders within the snap-to-mesh reach; Tree, SmallTree and Shrub are refused): live record with source-colour materials, Pebbles' own shader key used and compiled, no faults; Restore removes it. | ~30 s |

Iron Man's gauge scenario moved with Iron Man to Spacecat Spiff (`mods/spacecat-spiff/tests/game/`).
The `cooler` scenario moved with the Beverage Cooler to Wing Walker (`mods/wing-walker/tests/game/`).

# Not scriptable yet, and why

* **Blinky plumes**: `simple-capsule-1` carries no engine propellant, and moles added to its tank's `TankData`
  did not load (see Status); a fuelled design saved from the editor would let `render-filter` show plumes.
* **Thug Life in the wearer's own reflection**: needs the vessel cubemap reflections setting on; `probeSkips` is
  logged, not asserted.
* **Thug Life MSAA toggle** (one log line, no validation error): changing MSAA rebuilds the renderer through the
  graphics settings; no command switches it yet.
* **Editor selection outlines with hidden parts** (`RemapSelected`): needs a selection in the editor, which only a
  mouse pick makes; `selectionRemaps` in `unscience.filter` counts it when done by hand.
* **Pebbles on two planets, reload and system switch**, **scene saves (RISK-C)**, **old save with probes (RISK-D)**,
  **You Didn't See Anything (F2) with the new windows**: manual for now (`docs/upgrade-ksa/mods/unscience.md`,
  "In-game acceptance").
* **Hot Pursuit placement by click**: the harness pointer does not reliably hover world objects; `mount` replaces
  only the pick.
* **Graffiti and Pebbles next to trees**: checked by hand on 6121 (`docs/upgrade-ksa/mods/unscience.md`, manual list).
  Graffiti does take the harness pointer: arm it, move and press with `ui.pointer` (`game: true` on the move), interface visible.

# History

* **2026-12-24, KSA 6121**: all thirteen pass. `dropdowns` allows more matches (the game's new rock meshes give 531 for
  "rock"), and `pages` picks its own Pebbles mesh for the Collider Workshop, so it passes without `dropdowns` before it.
* **2026-12-11, hideable feature list**: new `toolbox-list`. Worked by hand over the bridge: the choice survives a
  restart, a window narrowed to 444 px keeps that width, one at the right edge moves left to fit the list. A dropdown there
  could leave the game window (its list is wider than its box): the list now ends inside it.
* **2026-12-11, console-style Toolbox**: new `dropdowns` and `pages`, `panels` on the page tour; all thirteen passed.
* **2026-12-11, Beverage Cooler**: `cooler` left with the part for Wing Walker; twelve scenarios remain.
  `dropdowns` found a list low in the window leaving the game window (an OS window of its own with ImGui viewports);
  the list is now shortened to fit. Looking through the pages found Pyro refusing every plume (unknown template).
  A scenario may leave the interface hidden: `ui.set {"visible": true}` before working one by hand.
* **2026-12-11, written offline**: all eleven scenarios checked with `--check`; expectations and camera poses
  were first guesses.
* **2026-12-11, first live run on 6067**: all eleven pass. Fixed in the mod: Hot Pursuit windows kept their first
  size and stretched a resized feed; Pebbles never committed an Apply or Restore; War Paint logged a startup ERROR
  for an expected boot order. Fixed in the bridge: `unscience.paint` painted only full parts (`paintedNow` 0).
  Fixed in the scenarios: `panels` counts all submods (31, not 32); `pebbles` targets Grass; `blinky-signal`
  spawns the new `unscience-probe-1` over Luna instead of needing a hand-made precondition; `hot-pursuit` asserts
  `shown`; camera poses for Blinky (30 m), capsule glass (Chase az 120, el -70, where the windows are), the Free
  Fallin camera window (2.5 m past the parachute bay, looking up the axis) and the Thug Life kitten (az 260, its face).
