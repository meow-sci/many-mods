---
type: Mod Overview
title: Wing Walker overview
description: What Wing Walker does, its project map, payload, how it starts up under StarMap, the Beverage Cooler part, its console-style info window, its editor category and part icons, and how to build and check it from the repository root.
tags: [overview, wing-walker]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What it does

Adds two native surface-mounted crew parts, **External Seat** (a weathered rainbow beach chair) and **Standing
Mount** (leather boot straps). Kittens are assigned with KSA's own crew controls or board in flight; KSA saves
everything (part, seat, crew, life support). It also ships the **Beverage
Cooler**, an asset-only supplies locker ([its page](beverage-cooler.md)). Player documentation: [../README.md](../README.md); patch details:
[../lib/README.md](../lib/README.md).

Until the move into many-mods it was a submod of unscience. It is now a standalone mod (mod id `wing-walker`,
release major `1`); the part IDs keep their historical `Unscience_WingWalker_*` names so existing craft load. The Beverage Cooler
followed on 2026-12-11 the same way (`Unscience_Cooler_*`).

# Projects

| Project | Role |
|---|---|
| `WingWalker.csproj` | Entry assembly `MeowSci.WingWalker` (`src/Mod.cs`, `src/Patcher.cs`, `src/Ui/InfoWindow.cs`, and `src/Game/AgentCommands.cs`: the `wingwalker.*` harness commands, compiled in through `harness/sdk/AgentHooks.props`); owns the payload (`IsKsaMod`) |
| `lib/WingWalker.Lib.csproj` | `MeowSci.WingWalkerLib.dll`: the Harmony patches (`WingWalkerPatches*.cs`: the standing posture and stats over the repository's `shared/ExternalCrew/`, which draws and helmets the crew and releases them in the editor, and which OutOfOptions' rover seats use too), `ExternalCrewParts`, the info window's content and footer (`WingWalkerSubmod`, drawn with the game's `ConsoleStyle`/`ConsoleWidgets`), the counters the harness reads (`WingWalkerStats`); also compiles `ISubmod` and `HotkeyGuard` from the repository's `shared/KsaAbstractions/` |
| `tests/WingWalker.Tests` | Game-free Harmony fixture against KSA stubs (links the lib sources and `shared/ExternalCrew/`); runs in CI |
| `tests/WingWalker.NativeTests` | Loads the real `KSA.dll` and checks `WingWalker.xml` and `BeverageCooler.xml` with the native content pipeline; local only (needs game-shipped dependencies, see its README) |
| `assets/` | `WingWalker.xml`, `BeverageCooler.xml`, `Meshes/`, `Animations/`, `Textures/` (shipped) and `Art/` (Blender sources and scripts, not shipped) |
| `tools/` | `check-stage.py` (payload inventory), `check-chair-assets.py`, `check-cooler-assets.py` + `check-cooler-surfaces.py` (art budgets), `glb_helpers.py` |

# Startup (StarMap 0.5+)

`Mod` is constructed by StarMap with `IModMenuService` injected. `[StarMapAllModsLoaded]` initializes the panel,
applies `HotkeyGuard` and `WingWalkerPatches` under the Harmony id `MeowSci.WingWalker` (a failure rolls back and
is logged) and adds the **Mods > Wing Walker: Info** item. `[StarMapBeforeGui]` ticks the submod,
`[StarMapAfterGui]` draws the info window when open, `[StarMapUnload]` removes the menu item and every patch.
This replaces unscience's registration (toolbox section on F11, patch group "wing-walker").

# Info window

`src/Ui/InfoWindow.cs` draws the window in the game's console style, the look Spacecat Spiff and Influenced share:
the public `KSA.ConsoleStyle` shell (`BeginWindow` with the `MSC-WWK` signature and close X, `BeginBody` +
`PushWidgetStyle`, `BeginFooter`) around `WingWalkerSubmod.RenderContent`, which writes three sections (Parts, Crew,
Supplies) with `ConsoleWidgets.RegionHeader` and `BeginRow`/`ValueText` rows. The footer shows the patch error with
the warning mark, else "Ready". The window is centred on first open and drawn only while the interface is shown.

# Editor category and part icons

Every part, the cooler included, carries only the mod's own `EditorTagDef Id="Wing Walker"` (no `Capsules`), so the editor lists it in a
**Wing Walker** category and nowhere else. The tag sets `FaceSnapBlacklist` because the `Capsules` tag used to: a
grabbed mount attaches to surfaces and does not face-snap. Like RCS or Lights, the category is greyed on an empty
craft (`VehicleEditor.CategoryHasRootPart`; a mount's `ToSurface` connector never allows it as the root anyway).

The editor's part icon (`ThumbnailCreator.AddPart`) builds one `ThumbnailPart` per sub-part and keeps only the
**last** `PartModel` of each, so every sub-part draws at most one model: the chair cloth (`Chair`) and its gold frame
(`ChairFrame`, appended after the five legacy slots) are separate sub-parts. Saves apply sub-part module data by
position and build the sub-part list from the template, so older five-slot craft load unchanged and gain the frame
slot. `ThumbnailRotation` (X=-1.5708, Y=-0.9599, Z=1.5708: spin 35 degrees about the part's up axis, then turn its
-Z up onto the icon's +X up) stands the seat upright and three-quarters on. Standing Mount sets its own
(X=-1.5708, Y=-0.7854, Z=1.1345: 45 degrees about its up axis, then tipped 25 degrees toward eye level, the last Z
term being that tilt) so the two boot straps read as open loops.

The cooler follows the same rule: shell, trim and foil are a sub-part each (trim and foil shared by both finishes,
appended after the three original slots). Two things are there for its icon alone:

* **Metal.** The icon has one light and no reflections (`ThumbnailMesh.frag`), so the steel shell and the gold foil came
  out almost black. Their sub-parts end with a `...Icon` copy of the model in a non-metal material. The icon draws it
  because it is last; the game never draws it on a craft because its `RayTracing` is `ShadowProxy`.
* **Open lid.** Closed, it reads as any red box. The lid's three visible pieces rest 70 degrees open in the XML, which
  only the icon shows: creating the part poses them from `LidAnimation` (`KeyframeAnimationModule.CreateComponents`), so a
  placed cooler starts shut. Its `ThumbnailRotation` is X=-1.5708, Y=-0.8378, Z=1.7453: spun 42 degrees and seen from
  10 degrees higher than the seat.

To choose an icon angle, append copies of the `Part` (no `Variants`) with different `ThumbnailRotation`s to the deployed
XML in the harness instance and launch once: the editor shows them side by side.

# Payload

`artifacts/stage/wing-walker/`: `mod.toml` (`assets = [ "WingWalker.xml", "BeverageCooler.xml" ]`), `LICENSE`, `MeowSci.WingWalker.dll`
and `.deps.json`, `MeowSci.WingWalkerLib.dll`, `WingWalker.xml`, `BeverageCooler.xml`,
`Meshes/WingWalker_{BeachChair,StandingMount}.glb`, `Meshes/BeverageCooler.glb`, `Animations/BeverageCooler_Lid.glb`,
six `Textures/WingWalker_*.png` and nine `Textures/BeverageCooler_*.png`.

# Build and check

From the repository root:

```sh
dotnet build mods/wing-walker/WingWalker.slnx -c Release
dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.Tests/WingWalker.Tests.csproj
python3 mods/wing-walker/tools/check-stage.py artifacts/stage/wing-walker
```

CI runs the same (`.github/workflows/wing-walker.yml`). In-game acceptance uses the repository's harness
([../../../docs/test-harness.md](../../../docs/test-harness.md)) with `mods/wing-walker/ksa-agent.json`: the
scenarios, test designs and `wingwalker.*` commands are in [game-tests.md](game-tests.md).
