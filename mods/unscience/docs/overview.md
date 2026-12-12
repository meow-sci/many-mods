---
type: Mod Overview
title: unscience overview
description: What unscience is, its project map (entry, submod adapters, libraries, tests, tools), payload, and how to build and check it from the repository root.
tags: [overview, unscience, submods]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What it is

unscience is one released mod (mod id `unscience`, entry assembly `MeowSci.Unscience`) that bundles a suite of
playful *submods*. In game, **F11** (or **Mods > Unscience > Toolbox** in StarMap's Mods menu) opens the Unscience
Toolbox, a console-style window: a searchable list of features, one page per submod (`ISubmod`). Unscience has exactly one entry in the Mods menu, and
submods with menu entries of their own appear as submenus below it (**Mods > Unscience > Don't Stifle Me**); no
submod draws a menu-bar menu of its own. Feature-by-feature player documentation: [../README.md](../README.md) and
[../unscience/README.md](../unscience/README.md); a discovery guide to every project:
[REPOSITORY_INDEX.md](REPOSITORY_INDEX.md).

Wing Walker used to be a submod; since the move into many-mods it is the separate mod
[`mods/wing-walker`](../../wing-walker/README.md) and nothing of it remains here. Iron Man likewise moved out
into its own mod, Spacecat Spiff ([`mods/spacecat-spiff`](../../spacecat-spiff/)).

# Project map

Each submod keeps three parts (the structure is intentional; do not merge them):

- **adapter** `<name>/`: a thin standalone StarMap host (`Mod.cs`, `Patcher.cs`, `mod.toml`) for developing one
  submod alone. Built by the solution, never shipped.
- **library** `<name>.lib/`: the feature itself (`MeowSci.<Name>Lib.dll`). The entry project references it, so its
  DLL ships in the unscience payload.
- **tests** `<name>.tests/`: game-free executables that link the library's source files against stubs.

The entry project is `Unscience.csproj` (sources in [`unscience/`](../unscience/README.md): `Mod.cs` registers
every submod, `Patcher.cs` applies every patch group in isolation, `UnscienceSaves.cs`/`UnscienceState.cs` own the
scene-save sidecar and toolbox state). Solution: `Unscience.slnx`.

| Submod | Adapter | Library (shipped DLL) | Tests | Shipped |
|---|---|---|---|---|
| blinky | [`blinky/`](../blinky/README.md) | [`blinky.lib/`](../blinky.lib/README.md) `MeowSci.BlinkyLib.dll` | - | yes |
| bloomin-onion | [`bloomin-onion/`](../bloomin-onion/README.md) | [`bloomin-onion.lib/`](../bloomin-onion.lib/README.md) `MeowSci.BloominOnionLib.dll` | - | yes |
| byo-music | [`byo-music/`](../byo-music/README.md) | [`byo-music.lib/`](../byo-music.lib/README.md) `MeowSci.ByoMusicLib.dll` | [`byo-music.tests/`](../byo-music.tests/README.md) | yes |
| camera-controller-override | [`camera-controller-override/`](../camera-controller-override/README.md) | [`camera-controller-override.lib/`](../camera-controller-override.lib/README.md) `MeowSci.CameraControllerOverrideLib.dll` | - | yes |
| dent-wizard | [`dent-wizard/`](../dent-wizard/README.md) | [`dent-wizard.lib/`](../dent-wizard.lib/README.md) `MeowSci.DentWizardLib.dll` | [`dent-wizard.tests/`](../dent-wizard.tests/README.md) | yes |
| doh | [`doh/`](../doh/README.md) | [`doh.lib/`](../doh.lib/README.md) `MeowSci.DohLib.dll` | [`doh.tests/`](../doh.tests/README.md) | yes |
| dont-stifle-me | [`dont-stifle-me/`](../dont-stifle-me/README.md) | [`dont-stifle-me.lib/`](../dont-stifle-me.lib/README.md) `MeowSci.DontStifleMeLib.dll` | - | yes |
| eternal-flame | [`eternal-flame/`](../eternal-flame/README.md) | [`eternal-flame.lib/`](../eternal-flame.lib/README.md) `MeowSci.EternalFlameLib.dll` | - | yes |
| fixme-mod-name | [`fixme-mod-name/`](../fixme-mod-name/README.md) | `fixme-mod-name.lib/` `MeowSci.FixmeModNameLib.dll` | - | no (template) |
| free-fallin | [`free-fallin/`](../free-fallin/README.md) | [`free-fallin.lib/`](../free-fallin.lib/README.md) `MeowSci.FreeFallinLib.dll` | - | yes |
| garrys-torch | [`garrys-torch/`](../garrys-torch/README.md) | [`garrys-torch.lib/`](../garrys-torch.lib/README.md) `MeowSci.GarrysTorchLib.dll` | [`garrys-torch.tests/`](../garrys-torch.tests/README.md) | yes |
| glass | [`glass/`](../glass/README.md) | [`glass.lib/`](../glass.lib/README.md) `MeowSci.GlassLib.dll` | - | yes |
| godzilla | [`godzilla/`](../godzilla/README.md) | [`godzilla.lib/`](../godzilla.lib/README.md) `MeowSci.GodzillaLib.dll` | [`godzilla.tests/`](../godzilla.tests/README.md) | yes |
| graffiti | [`graffiti/`](../graffiti/README.md) | [`graffiti.lib/`](../graffiti.lib/README.md) `MeowSci.GraffitiLib.dll` | - | yes |
| hot-pursuit | [`hot-pursuit/`](../hot-pursuit/README.md) | [`hot-pursuit.lib/`](../hot-pursuit.lib/README.md) `MeowSci.HotPursuitLib.dll` | - | yes |
| humble-arteest | [`humble-arteest/`](../humble-arteest/README.md) | [`humble-arteest.lib/`](../humble-arteest.lib/README.md) `MeowSci.HumbleArteestLib.dll` | - | yes |
| i-feel-seen | [`i-feel-seen/`](../i-feel-seen/README.md) | [`i-feel-seen.lib/`](../i-feel-seen.lib/README.md) `MeowSci.IFeelSeenLib.dll` | - | yes |
| its-so-shiny | [`its-so-shiny/`](../its-so-shiny/README.md) | [`its-so-shiny.lib/`](../its-so-shiny.lib/README.md) `MeowSci.ItsSoShinyLib.dll` | - | yes |
| kitchen-sink | [`kitchen-sink/`](../kitchen-sink/README.md) | [`kitchen-sink.lib/`](../kitchen-sink.lib/README.md) `MeowSci.KitchenSinkLib.dll` | [`kitchen-sink.tests/`](../kitchen-sink.tests/README.md) | yes |
| kitten-animations | [`kitten-animations/`](../kitten-animations/README.md) | [`kitten-animations.lib/`](../kitten-animations.lib/README.md) `MeowSci.KittenAnimationsLib.dll` | [`kitten-animations.tests/`](../kitten-animations.tests/README.md) | yes |
| kiwis-marbles | [`kiwis-marbles/`](../kiwis-marbles/README.md) | [`kiwis-marbles.lib/`](../kiwis-marbles.lib/README.md) `MeowSci.KiwisMarblesLib.dll` | - | yes |
| pebbles | - | [`pebbles.lib/`](../pebbles.lib/README.md) `MeowSci.PebblesLib.dll` | [`pebbles.tests/`](../pebbles.tests/README.md) | yes |
| pyro | [`pyro/`](../pyro/README.md) | [`pyro.lib/`](../pyro.lib/README.md) `MeowSci.PyroLib.dll` | [`pyro.tests/`](../pyro.tests/README.md) | yes |
| rocky-mcrock-face | [`rocky-mcrock-face/`](../rocky-mcrock-face/README.md) | [`rocky-mcrock-face.lib/`](../rocky-mcrock-face.lib/README.md) `MeowSci.RockyMcRockFaceLib.dll` | - | yes |
| save-yourself | [`save-yourself/`](../save-yourself/README.md) | [`save-yourself.lib/`](../save-yourself.lib/README.md) `MeowSci.SaveYourselfLib.dll` | [`save-yourself.tests/`](../save-yourself.tests/README.md) | yes |
| skittles | [`skittles/`](../skittles/README.md) | [`skittles.lib/`](../skittles.lib/README.md) `MeowSci.SkittlesLib.dll` | - | yes |
| sphinx | [`sphinx/`](../sphinx/README.md) | [`sphinx.lib/`](../sphinx.lib/README.md) `MeowSci.SphinxLib.dll` | [`sphinx.tests/`](../sphinx.tests/README.md) | yes |
| the-tick | [`the-tick/`](../the-tick/README.md) | [`the-tick.lib/`](../the-tick.lib/README.md) `MeowSci.TheTickLib.dll` | [`the-tick.tests/`](../the-tick.tests/README.md) | yes |
| thug-life | [`thug-life/`](../thug-life/README.md) | [`thug-life.lib/`](../thug-life.lib/README.md) `MeowSci.ThugLifeLib.dll` | - | yes |
| war-paint | [`war-paint/`](../war-paint/README.md) | [`war-paint.lib/`](../war-paint.lib/README.md) `MeowSci.WarPaintLib.dll` | [`war-paint.tests/`](../war-paint.tests/README.md) | yes |
| you-didnt-see-anything | [`you-didnt-see-anything/`](../you-didnt-see-anything/README.md) | [`you-didnt-see-anything.lib/`](../you-didnt-see-anything.lib/README.md) `MeowSci.YouDidntSeeAnythingLib.dll` | [`you-didnt-see-anything.tests/`](../you-didnt-see-anything.tests/README.md), [`you-didnt-see-anything.patch-tests/`](../you-didnt-see-anything.patch-tests/README.md) | yes |
| zippo | [`zippo/`](../zippo/README.md) | [`zippo.lib/`](../zippo.lib/README.md) `MeowSci.ZippoLib.dll` | - | yes |

Other projects and folders:

| Path | Role |
|---|---|
| [`ksa-abstractions.lib/`](../ksa-abstractions.lib/README.md) | `MeowSci.KsaAbstractions.dll`, shared by every submod library: providers, persistence/scene saves, render filters, frame hooks. `ISubmod`, `HotkeyGuard` come from the repository's `shared/KsaAbstractions/`, the console-style controls from `shared/ConsoleUi/`; `Ui/` holds the page frame, pickers and dialogs every panel uses. |
| [`beverage-cooler/`](../beverage-cooler/README.md) | Asset-only part (XML, GLB, PNG; Blender sources in `Art/`, not shipped); no assembly. |
| [`beverage-cooler.native-tests/`](../beverage-cooler.native-tests/README.md) | Native KSA content checks for the cooler (local only: needs game-shipped dependencies). |
| `saves.tests/`, `camera-saves.tests/`, `world-saves.tests/`, `ksa-upgrade.tests/` | Cross-feature game-free suites: scene saves, KSA upgrade regressions. |
| [`tests/runtime-bootstrap/`](../tests/runtime-bootstrap/README.md) + `tools/check_runtime_bootstrap.py` | Regressions for the repository's `shared/RuntimeBootstrap` networking preload compiled into `MeowSci.Unscience`. |
| `tools/` | `check-dist.py` (payload inventory), `check-cooler-assets.py` / `check-cooler-surfaces.py` (art budgets), `run-game-free-tests.sh`. |
| [`fixme-mod-name/`](../fixme-mod-name/README.md), `fixme-mod-name.lib/`, `mkmod.ts` | Template submod; `bun run mkmod.ts <kebab-name> <PascalName>` (run in `mods/unscience/`) copies it. Add the new library to `Unscience.csproj` and the projects to `Unscience.slnx` and the repository's `ManyMods.slnx`. |
| [`jplrepo/`](../jplrepo/README.md) | Experimental standalone host; built by the solution, not shipped. |
| [`decomp/`](../decomp/README.md), `dotnet-tools.json` | Bun + ilspycmd helper for decompiling game assemblies (the pinned decompilation is in `ksa-game-assemblies/current/decomp`). |
| `third-party-licenses/` | Harmony and Tomlyn licenses, shipped. |

# Payload

`artifacts/stage/unscience/`: `mod.toml` (`assets = [ "BeverageCooler.xml" ]`), `LICENSE`, `MeowSci.Unscience.dll`
and `.deps.json`, 31 submod libraries `MeowSci.*Lib.dll` plus `MeowSci.KsaAbstractions.dll`, `Tomlyn.dll`,
`BeverageCooler.xml`, `Meshes/BeverageCooler.glb`, `Animations/BeverageCooler_Lid.glb`, nine
`Textures/BeverageCooler_*.png`, `third-party-licenses/LICENSE.{harmony,tomlyn}`. `tools/check-dist.py` enforces it.
Player data lives outside the mod folder (`Documents/My Games/Kitten Space Agency/.unscience/` and the
`unscience.json` scene-save sidecar beside each native save).

# Build and check

From the repository root:

```sh
dotnet build mods/unscience/Unscience.slnx -c Release
python3 mods/unscience/tools/check-dist.py artifacts/stage/unscience
python3 mods/unscience/tools/check_runtime_bootstrap.py --entry-assembly mods/unscience/bin/Release/net10.0/MeowSci.Unscience.dll
bash mods/unscience/tools/run-game-free-tests.sh
```

CI runs the same three checks (`.github/workflows/unscience.yml`). In-game acceptance uses the repository's harness
([../../../docs/test-harness.md](../../../docs/test-harness.md)) with `mods/unscience/ksa-agent.json`, the
`unscience.*` bridge commands in `unscience/AgentCommands*.cs` and the scenarios in `tests/game/scenarios/`
([game-tests](game-tests.md)).
