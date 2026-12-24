---
type: Compatibility Review
title: "KSA 6121 upgrade: impact, fixes and acceptance"
description: "Upgraded the suite from 2026.12.7.6067 to 2026.12.16.6121: Blinky's comms guard follows the new NoSignal authority, Pebbles keeps the impostor data of Earth's far trees and the game's new clutter limits, graffiti takes the new screen space shadows; all thirteen harness scenarios pass, and an Earth forest and graffiti were checked by hand in the game."
tags: [unscience, ksa-upgrade, ksa, upgrade, compatibility]
---

# KSA 6121 upgrade: impact, fixes and acceptance

Upgraded from **2026.12.7.6067** to **2026.12.16.6121** (revisions 6068-6117, adjacent builds). Touchpoint map:
[`docs/upgrade-ksa/mods/unscience.md`](../../../docs/upgrade-ksa/mods/unscience.md).

## Fixes

| Feature | What changed in the game | Fix |
|---|---|---|
| Blinky (`BlinkyGridManager.cs`, `AgentCommands.Render.cs`) | **Compile (6109).** `ControlAuthority.AttitudeOnly` and `UploadedBurnsOnly` became `NoSignal`; `HoldWithoutSignal` still shuts the engines down on every update | The guard reads `Authority == ControlAuthority.NoSignal`. No change for the player |
| Pebbles (`ClutterGraph.cs`) | **Silent wrong draw (6076-6093).** Earth's far trees are impostor strips; the material's `Impostor` selects their pipelines and GPU data. Pebbles rebuilds every material of the planet and dropped it, so far trees would draw as flat strips after any Apply | The rebuilt material keeps the stock material's `Impostor` (not for source-colour materials) |
| Pebbles (`RecipeValidation.cs`, `ClutterAuthoring.cs`) | **Limits.** Clutter objects may have 1-8 LODs (was exactly five) and a type at most 32 variants (`8 * variants <= 256`; was 51) | Same limits; a replacement keeps each target's own LOD count |
| Graffiti (`shared/ProjectedDecals`) | **Render (6101-6105).** Stock surfaces take the darker of cascade and screen space shadow | Decals do the same |

Checked by reading with no change needed: the render filter, Vehicle Paint, Free Fallin, Thug Life, Hot Pursuit, Sphinx,
rings, Pyro, You Didn't See Anything (`GaugeCanvas.IsVisibleInAll` is now `IsVisibleIn(contexts, match)`; not patched), and
every shapes-lock user (6115). The game's new command delay and refusal act only inside its own scopes, so no unscience
action is refused or delayed by them.

## What players may notice

* Earth clutter recipes saved on 6067 that include trees are refused with "changed since capture; recapture its stock
  recipe", because the game's tree meshes changed. Capture them again.

## Validation

| Check | Result |
|---|---|
| `dotnet build mods/unscience/Unscience.slnx -c Release` | 0 warnings, 0 errors |
| `tools/run-game-free-tests.sh` (19 suites), stage, distribution and bootstrap checks | Pass |
| Negative control: `ksa-upgrade.tests` against the 6067 DLLs | Every earlier check passes; `Ksa6121Checks` fails at its first check, as intended |
| Harness scenarios (Windows, `low` profile, 2026-12-24) | **13/13 pass**, 888 steps. `dropdowns` and `pages` needed a scenario fix first: the game's new rock meshes give more matches for "rock" than the limit allowed, and `pages` relied on the mesh `dropdowns` had picked |
| Pebbles by hand (`high`, forest at 45 N 122.6 W) | Grass replaced by boxes: the trees look the same from 45 m, 400 m and 2 km before Apply, after Apply and after Restore; no faults |
| Graffiti by hand (`high`) | One decal on a capsule in broken tree shade, one on grass and one on sand across the capsule's shadow: lit in the sun, dark in the shadow, and the shadow edges run on from the surface into the decal |
| Logs | No exception, shader or patch failure line; 37/37 patch groups |

The kitten's visor in the `thug-life` picture is darker than on 6067. In full sun, without sunglasses, the visor is clear and
the face lit, so this is the light at the launch pad and not the glasses.

Not run: Linux and macOS, the raytraced shaders, MSAA changes, and the manual items below. That far trees break without the
`Impostor` fix was read from the source and not reproduced in the game.

Still open from 6067: Blinky behind a decoupler after a reload (RISK-A), scene saves on a system switch (RISK-C), old
saves with uncrewed probes (RISK-D), and the other manual items in the touchpoint map.
