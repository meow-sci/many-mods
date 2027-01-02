---
type: Architecture Decision
title: Shared code
description: Source-shared modules, private libraries per load context and intentionally exported StarMap provider contracts.
tags: [shared, libs, architecture, assemblies]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Choosing a sharing model

StarMap 0.5.4 creates a separate `ModAssemblyLoadContext` for each entry assembly. Two independently
installed mods can each ship a private copy of a library with the same assembly name. They may even run
different versions. The copies have separate static state and type identities.

Check [RuntimeMod.TryCreateMod](https://github.com/StarMapLoader/StarMap/blob/0.5.4/StarMap.Core/ModRepository/RuntimeMod.cs)
and [ModAssemblyLoadContext.Load](https://github.com/StarMapLoader/StarMap/blob/0.5.4/StarMap.Core/ModRepository/ModAssemblyLoadContext.cs)
on a loader upgrade. The resolution order matters.

1. A matching simple name already loaded in the default context wins, followed by the game context.
2. StarMap asks the game context to load the assembly.
3. An explicit import from a declared mod dependency resolves through the provider.
4. The mod's own `AssemblyDependencyResolver` uses the entry assembly and its dependency manifest to
   resolve a private path. The mod context loads that file.

Use a distinctive private name and keep host, loader and exported contract assemblies out of that payload.
To verify isolation, compare `Assembly.Location` and `AssemblyLoadContext.GetLoadContext(assembly)`
for each loaded copy with all consumers active. Matching versions alone cannot give private types a common identity.
For shared objects or a mod service, use the provider contract below.

## Source modules

Use a `shared/<Module>/*.props` import for code that compiles directly into the consuming assembly,
for example a renderer using host references and per-mod Harmony hooks.

```xml
<Import Project="$(RepoRoot)shared/RuntimeBootstrap/RuntimeBootstrap.props" />
```

Shared types should be `internal` so they never leak across mod boundaries.

## Mod-level data

For new settings, imports and other mod-level data shared across saves, use the active KSA instance's
`.mods/<mod-id>/` directory. Use the package ID, including its hyphens. Keep existing storage paths
and formats unchanged unless the user explicitly requests a change. This convention does not move
vehicle or save-specific state into global settings.

Import `$(RepoRoot)shared/ModData/ModData.props` in the consuming mod and watch both
`shared/ModData/**` and `shared/MediaLibrary/**` in its release workflow. With `using MeowSci.ModData`,
follow the pattern in [Dance Party](../mods/dance-party/src/Mod.cs).

```csharp
var data = ModDataDirectory.Open(KSA.Constants.DocumentsFolderPath, modId);
var settingsPath = data.FilePath("settings.json");
```

The helper creates directories on demand. Use its [directory and library APIs](../shared/ModData/README.md)
for nested folders and media. Verify isolation under the harness instance and persistence across restart.

## StarMap provider contracts

When one mod intentionally depends on another at runtime, a public contract can cross that boundary in a single
provider-owned assembly. The provider lists it in StarMap's `ExportedAssemblies` and registers the service through
`IModServiceRegistry`. Consumers declare the provider in `[[StarMap.ModDependencies]]`, name the contract in
`ImportedAssemblies` and reference its project for compilation with `Private="false"`. The provider alone ships
its contract DLL. Keep the consumer's workflow dependent on the contract source directory, so contract changes
rebuild dependents without coupling their releases to unrelated provider changes. See the
[OutOfOptions provider contract](../mods/ooo-rovers-core/docs/contracts.md).

Within one mod, owned libraries as separate DLLs are fine (unscience ships its submod libraries); they are
private to that mod's folder.

# Standalone libraries (`libs/`)

Each consumer references the project locally, includes it in its solution and ships the private DLL
with its own dependency manifest. Include `libs/<Library>/**` in every consuming workflow, including
transitive consumers. A shared change then triggers their builds together. Versions and installation
times remain independent. Check each ZIP and test both standalone and joint loading.

* `libs/SurfaceMarks` supplies game-free ownership, placement variation, spatial indexing and mark storage. Blasto, Magic Legs,
  One Small Step and Out of Options Rovers Core each ship `MeowSci.SurfaceMarks.dll` privately.
* `libs/TerminalKit` - terminal grid renderer for BRUTAL apps: frame model, text engine (FreeType and
  HarfBuzz through `natives/fontstack`, sprite glyphs, atlases, hb-gpu) and the Vulkan renderer. Shipped by
  purrtty, whose workflow lists `libs/TerminalKit/**` in its trigger paths.

A change to a library rebuilds the mods that ship it. Commit scope: the library's name in lower case
(`feat(terminalkit): ...`); use the mod id as well when players of that mod should see it.

# Modules

Each module documents itself in `shared/<Module>/README.md`. Current modules:

* [VehicleRegistrar](../shared/VehicleRegistrar/README.md) - synchronizes bundled vehicle templates before KSA scans the instance. Trek Wars compiles the shared sources into its own private library. Out of Options Rovers Core imports the source directly to register vehicles from enabled asset packs.
* `shared/RuntimeBootstrap` - startup networking assembly preload and its diagnostic report (purr2d2, unscience); regression check `mods/purr2d2/tools/check_runtime_bootstrap.py`.
* `shared/KsaAbstractions` - submod contracts (`ISubmod`, `SubmodUI`, `HotkeyGuard`) used by unscience's submods, wing-walker and influenced.
* `shared/SurfaceMarks` supplies the projected imprint renderer and lifecycle for Magic Legs and One Small Step.
* `shared/ProjectedDecals` - the projected (deferred) decal pass, its PNG texture cache, decal framing and part raycasts (unscience's graffiti, influenced; OutOfOptions compiles just the pass hook for its instanced tire marks).
* `shared/GameProfiler` - a mod's own rows in KSA's in-game profiler, main thread and GPU (influenced, purr2d2, stargato, the-dish and OutOfOptions; purrtty and sky-fawkes still carry older copies).
* `shared/IvaRendering` - drawing IVA interiors from outside: `IvaForceRender` for every vehicle (unscience's Kitchen Sink switch, public in `MeowSci.KsaAbstractions.dll`), `VehicleInteriorRender` for chosen vehicles only (floaty-mcfloatface, which also offers the every-vehicle switch).
* `shared/IvaCamera` - the IVA free camera (`IvaCameraUnlock`, `UnlockedIvaController`), lifted out of unscience's Kitchen Sink for floaty-mcfloatface; each consumer supplies its vehicle lookup, and Kitchen Sink adds its save participant.
* `shared/ModsMenu` - a mod's submenu inside StarMap's Mods menu (`Mods > <Mod> > entries`) for mods with several menu entries (purr2d2, purrtty, sky-fawkes, wobbly-windows); one-action mods use StarMap's `IModMenuService.AddModMenuItem` instead. No mod draws a top-level menu of its own.
* `shared/ThugLife` - the Thug Life sunglasses: pattern texture, quad renderer, render manager and its `RenderMainPass` postfix, the ease-out slide, the kitten pose and an on/off toggle that slides a pair in from and out to off-screen; lifted out of unscience's Thug Life submod (which keeps its panel and save participant); Spacecat Spiff uses the toggle for its Thug Life button. Internal types, one manager and Harmony id per consumer.
* `shared/ConsoleUi` - helpers for windows in the game's console style (`KSA.ConsoleStyle` shell, `KSA.ConsoleWidgets` rows): sections with generous gaps, ON/OFF, slider, drag-well, combo, colour and wide text/picker rows, buttons, filterable dropdowns, folding sections and modal dialogs (blasto, dance-party, home2, purrtty, sky-fawkes, the-dish, unscience; older windows keep local copies of the same helpers).
* `shared/ExternalCrew` - helmeted native crew in seats open to space: drawn on craft the player does not control and in the editor, the head hidden in the own view, released when the seat is picked up or copied in the editor; lifted out of Wing Walker (which keeps its standing posture and stats through the hooks) for OutOfOptions' rover seats (parts with `OutOfOptionsSeat`). Internal types, one copy and Harmony id per consumer; each consumer passes which seats are its own.
* [`shared/RadialMenu`](../shared/RadialMenu/README.md) - generic BRUTAL ImGui wheel, hit testing, nested pages and pointer interactions (Conductor and Dance Party). The standalone project supports direct references in tools and tests. Mods import its sources.
* `shared/ModData` - instance directories under `.mods/<mod-id>/`, file paths, scans and media libraries (Dance Party). The standalone project supports tools and tests. Mods import its sources as described in the [module README](../shared/ModData/README.md).
* `shared/MediaLibrary` - the copy-on-import file catalog and ImGui file browser (unscience's PNG/GLB/sound libraries, influenced's brand folders, dance-party's audio library). Public types: unscience uses them across its own assemblies.

When adding a module, list it here.

# Changing a shared module

A change to `shared/<Module>/` rebuilds and re-releases every mod that imports it: list that path in each
consumer's workflow trigger paths ([CI workflows](ci-workflows.md)). Use a commit scope naming the module
(`fix(shared): ...`) or, when the change matters to players of specific mods, those mods.
