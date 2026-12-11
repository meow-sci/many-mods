---
type: Validation Guide
title: Testing unscience in the game
description: The harness layer, the unscience.* bridge commands and what the smoke, menu, panels, paint, render-filter, blinky-signal, free-fallin, thug-life, hot-pursuit, pebbles and cooler scenarios check, with the 6067 acceptance item each covers and what is still not scriptable.
tags: [testing, harness, scenarios, ksa-agent, validation, ksa-6067]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-11T22:00:00Z }
status: draft
---

# Status

Written and checked offline on 2026-12-11 (`ksa-agent --mod unscience run <scenario> --check` passes for all
eleven; Release build, game-free suites, stage and dist checks green). `menu` was added the same day with the move
of the Unscience menu into StarMap's Mods menu. **None has run in the game yet**: expected ranges
(`patchedMethods`, counters) and camera poses are first guesses to pin on the first live run, which is also the
in-game verification of the KSA 2026.12.7.6067 upgrade.

# Harness layer

`ksa-agent.json` deploys the mod, the test design in `tests/game/vehicles/` and `tests/game/pngs/` into the
instance's `.unscience/pngs` (the shared PNG library Free Fallin and Graffiti pick from).
`simple-capsule-1` is the stock medium capsule with a half-height tank, heat shield and parachute bay (the same
design sky-fawkes and influenced use); it has no crew, no engines and no probe core. `unscience-canopy-test.png`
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
| `unscience.window` | `visible`, `showAll`, `expand`, `collapse`, `clearErrors` | F11, View > Show/Hide All, Expand, Collapse; returns `unscience.state`. |
| `unscience.filter` | `reset` | The shared part render filter: `installed`, `operational`, `faulted`, `owners`, and since the reset `composes`, `hiddenParts` (part predicates: Blinky, Its So Shiny), `hiddenModels` (model predicates: capsule glass), `selectionRemaps`. |
| `unscience.paint` | `enable`, `blend`, `all`, `allColor`, `paintVehicle`, `vehicle`, `clear` | Vehicle Paint: `active`, `enableError`, `lastError`, `patches`/`requiredPatches`, `compileCount`, `compiled` per target file, `mainViewCompiled` (`MeshNormalIndirect.frag`), `forwardCompiled` (`MeshIndirect.frag`), `requiredTargetsCompiled`, `blend`, `all`, `allColor`, `paintedNow`, `paintedParts`, `paintedTypes`, `bitShift`. |
| `unscience.blinky` | `vehicle`, `grid`, `build`, `cols`, `rows`, `pattern`, `off`, `destroy`, `renderPixels` | Blinky grids (`vehicle`, `name`, `cols`, `rows`, `ownedParts`, `lit`), the vehicle's `authority`, `noSignalHold`, `signal`, `requireSignal`, `ignited`, `throttle`, `ignitions` and `ignitionsHeldWithoutSignal`, and `filter`. |
| `unscience.shiny` | `vehicle`, `grid`, `build`, `cols`, `rows`, `color`, `intensity`, `pattern`, `off`, `destroy`, `renderParts` | Its So Shiny grids and `filter`. |
| `unscience.capsuleGlass` | `enabled` | `enabled`, `available`, `ivaForceRenderInstalled`, `ivaForceRenderEffective`, `filter`. |
| `unscience.freeFallin` | `mode`, `texture`, `tint`, `restore`, `deploy`, `vehicle` | The panel's `message`, `shadersAvailable`, `shaderError`, `compiled` (`skinnedVertex`, `modelPbr`, `modelNormal`), `applied`, `mode`, `texture`, `canopiesSeen`, `chutes` (states), `pngs`. `deploy` calls the game's `Parachute.Deploy` on every chute of the vehicle. |
| `unscience.thugLife` | `vehicle`, `wear`, `clear` | `error`, `ready`, `gpuReady`, `lastError`, `pairs` (`vehicle`, `part`, `visible`, `sliding`, `position`), `draws`, `probeSkips`, `targetMismatches`. A kitten gets the animated preset; any other vehicle a pair on its root part. |
| `unscience.doh` | `vehicle`, `count`, `name`, `offset` | `spawned` (`success`, `error`, `warning`, `kittens`, `first`) and every live `kittens` id. Spawned designs have no crew, so the kitten scenarios get their kitten here. |
| `unscience.hotPursuit` | `mount`, `vehicle`, `point`, `normal`, `rotation`, `translation`, `camera`, `width`, `height`, `remove`, `removeAll` | `error`, `main` (main viewport size), `cameras` (`id`, `vehicle`, `part`, `requested`, `fitted` by `ViewportEx.FitWithin`, `size`, `pending`, `resizePending`, `open`, `visible`, `status`). |
| `unscience.pebbles` | `body`, `mesh`, `targets`, `apply`, `restore` | `status`, `faults`, `bodies`, `meshes`, `someMeshes`, `live` (`body`, `status`, `types`, `materials`, `sourceColorMaterials`, `vertices`), `sourceColorKeys`, `sourceColorCompiles`. |
| `unscience.cooler` | `vehicle` | `templates` (both variants: `maxMeals`, `passesSurfaceAttachments`) and `live` cooler habitats (`vehicle`, `part`, `maxMeals`, `fullLoadMeals`, `fullLoadCanisters`). |

Counters (`ignitions`, `draws`, `probeSkips`, `sourceColorKeys`, compiled files) count since game start; the filter's
reset with `unscience.filter {"reset": true}`.

# Scenarios

| Scenario | 6067 acceptance item | What it proves | Time |
| --- | --- | --- | --- |
| `smoke` | Log: PartRenderFilter, nothing incompatible | The shared smoke plus suite readiness: 31 submods, 37/37 Harmony groups (a transpiler that finds the build incompatible throws and fails its group), at least 30 patched game methods, the filter's three owners, Vehicle Paint's four seams, Thug Life ready, no Update errors. | < 5 s |
| `menu` | Mods > Unscience in StarMap's Mods menu | The suite's postfix on the hook; with the bridge pointer at the reported rects, Mods opens, Unscience opens, Toolbox opens the window, Don't Stifle Me's submenu opens, Toolbox again closes the window. No real mouse over the game window. | ~20 s |
| `panels` | Cheap smoke for every submod | Every submod's panel rendered (window open, Show All, Expand) and no exception in any Update, panel or floating window. | ~10 s |
| `paint` | Vehicle Paint main view + camera window | Paint seams, `MeshNormalIndirect.frag` (deferred main view) and `MeshIndirect.frag` (camera window) compiled with the snippet, parts painted, bit shift 14; pictures stock, painted main view, painted Hot Pursuit window, Paint All in Tint, stock after Disable. | ~40 s |
| `render-filter` | Render filter: Blinky, Its So Shiny, capsule glass | 6067 `Compose*` filter hides Blinky pixel meshes (and nothing with Render Pixel Parts), Its So Shiny's unlit half of a checkerboard (and nothing all lit), the capsule's two window models; grids build, light and destroy. | ~40 s |
| `blinky-signal` | Blinky no-signal hold | With Require Signal on and the controlled probe out of signal, a lit grid holds its ignition back and the vehicle stays unignited. **Needs a precondition** (below). | ~15 s |
| `free-fallin` | Free Fallin canopy | Full Canopy applied with the test PNG, the canopy seen drawing, `ModelNormal.frag` (deferred, the 6067 fix), `ModelPbr.frag` and the skinned vertex shader compiled; pictures main view and a camera window. | ~40 s |
| `thug-life` | Thug Life | Animated pair on a DOH kitten and a pair on the capsule drawn with no target mismatch; pictures face and UI. | ~20 s |
| `hot-pursuit` | Hot Pursuit feed fit | In a 1280 x 720 window a 2048 x 2048 feed is fitted inside the main viewport, square; 2048 x 1024 fitted; 480 x 270 untouched; the game survives. | ~20 s |
| `pebbles` | Pebbles colour clutter | A stock mesh with the source-colour material replaces Earth's clutter: live record with source-colour materials, Pebbles' own shader key used and compiled, no faults; Restore removes it. | ~30 s |
| `cooler` | Cooler 12 meals | Both variants' template MaxMeals 12; a live cooler's full load of 12 meals when one is in the scene (optional steps). | < 2 s |

Iron Man's gauge scenario moved with Iron Man to Spacecat Spiff (`mods/spacecat-spiff/tests/game/`).

# Not scriptable yet, and why

* **Blinky no-signal hold** needs an uncrewed probe-core vessel out of signal (a probe core on the far side of Luna,
  Require Signal on, the default loss rule AttitudeOnly). No test design has a probe core: a launched design has no
  crew, and the medium capsule without crew and without a probe core has no control at all (authority None, which
  Blinky ignites as before). Hand-writing a probe design's `vehicle.xml` (subpart lists, tank and battery data) is
  not safe offline; build one in the editor during the live run, save it as `unscience-probe-1` in
  `tests/game/vehicles/`, then add `vehicle.spawn` and `vehicle.place {"body": "Luna", ...}` steps before the
  precondition check.
* **Cooler at full load in a vessel**: same reason (no design carries a cooler); the template check runs, the live
  checks are optional until a `unscience-cooler-1` design exists.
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
