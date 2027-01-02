# Update log

## 2027-01-01

* Documented the [instance data convention](shared-code.md#mod-level-data) for new mod-level storage and protected existing persistence paths.

* Added [OBS capture with game audio](obs-capture.md) for Windows recordings and release media.

## 2026-12-30
* Corrected [private assembly resolution](shared-code.md) and documented release triggers for shared projects.

## 2026-12-29
* Updated the asset-only example after Magic Legs gained a StarMap entry.

* Added [RadialMenu](../shared/RadialMenu/README.md) to the [shared modules](shared-code.md).

## 2026-12-28

* Added [VehicleRegistrar](shared-code.md#modules) and its first consumer, [Trek Wars](../mods/trek-wars/docs/index.md).
* Added [Dance Party](../mods/dance-party/docs/index.md) and its [KSA touchpoints](upgrade-ksa/mods/dance-party.md). The Blender workflow now targets this standalone mod.

## 2026-12-26

* Added the [EVA Action workflow](../tools/kitten-eva/README.md) and its Blender round-trip check.
* Added [Stargato](../mods/stargato/docs/index.md) with package ID `stargato` and its [KSA touchpoint map](upgrade-ksa/mods/stargato.md).

## 2026-12-24
* Added [Foldpaw](../mods/foldpaw/docs/index.md) and its [KSA touchpoint map](upgrade-ksa/mods/foldpaw.md).
* **Add**: the mod [home2](../mods/home2/docs/index.md), with its [touchpoint map](upgrade-ksa/mods/home2.md); [Shared code](shared-code.md) lists it as a consumer of `shared/ConsoleUi`.

## 2026-12-20

* Default visual part reviews to the approximate [KSA lighting profile in Blender](part-modeling.md#showcase-renders), including perspective framing, direct sunlight and the native Hable display response. Keep native asset export and game render validation after visual approval.

## 2026-12-19
* Preserved the four approved [One Way Works Spaceport logos](../branding/meowsci/one-way-works/README.md) as transparent and presentation artwork in the Meow Sci brand directory.
* Added [shared Blender part authoring](part-modeling.md), including reusable collection libraries, linked assemblies, native asset generation and validation.
* Added the [Out of Options brand convention](ooo-branding.md) and separated the rover core and official asset pack.

## 2026-12-18
* Added [shared branding originals](../branding/README.md), starting with the Catman electrical-part marks and their reusable vector and raster sources.
* Documented the single-owner StarMap provider contract in [shared code](shared-code.md) and the [distribution contract](distribution-contract.md). Updated the [upgrade corpus](upgrade-ksa/index.md) for the split.

## 2026-12-16
* **Update**: [Agent maintenance duties](agent-maintenance.md) says where open faults and postponed work are written down and what an entry needs; ooo-launch-complex is the first mod with such lists for each system.
* **Add**: `shared/ExternalCrew` (helmeted crew in open seats, lifted out of Wing Walker for ooo-launch-complex's rover seats): [Shared code](shared-code.md) lists it, [shared touchpoints](upgrade-ksa/mods/shared.md) gain its rows, [wing-walker](upgrade-ksa/mods/wing-walker.md) and [ooo-launch-complex](upgrade-ksa/mods/ooo-launch-complex.md) touchpoints point at it; both workflows list `shared/ExternalCrew/**` (ooo-launch-complex's also `shared/ConsoleUi/**`, which it already compiled in).

## 2026-12-13
* **Update**: [Game test harness](test-harness.md) adds shot lists (sets of pictures taken in one command); [CI workflows](ci-workflows.md): the `harness` workflow checks their format.

## 2026-12-12
* **Update**: [Shared code](shared-code.md), [game subsystems](upgrade-ksa/game-subsystems.md), [shared touchpoints](upgrade-ksa/mods/shared.md) and [purr2d2 touchpoints](upgrade-ksa/mods/purr2d2.md) list purr2d2 as a consumer of `shared/GameProfiler`.

## 2026-12-11
* **Update**: [Distribution contract](distribution-contract.md) and [Adding a mod](adding-a-mod.md) describe asset-only mods (`ModAssetOnly`, no `[StarMap]` table, no DLL in the payload), first used by magic-legs.
* **Update**: [Shared code](shared-code.md) lists The Dish as a consumer of `shared/ConsoleUi` and `shared/GameProfiler`.
* **Update**: The Beverage Cooler moved from unscience to wing-walker: its touchpoints are now in [wing-walker touchpoints](upgrade-ksa/mods/wing-walker.md), and [game subsystems](upgrade-ksa/game-subsystems.md) names the new owner.
* **Update**: [Shared code](shared-code.md): `shared/ConsoleUi` gains filterable dropdowns, folding sections, vector and slider rows, modal dialogs and a harness trace, and unscience uses it; [shared touchpoints](upgrade-ksa/mods/shared.md) and [unscience touchpoints](upgrade-ksa/mods/unscience.md) have the new rows.
* **Update**: [Shared code](shared-code.md) lists the new `shared/ConsoleUi` module (console-style window helpers for blasto, purrtty and sky-fawkes).
* **Update**: [Shared code](shared-code.md) lists the new `shared/ThugLife` module (the Thug Life sunglasses renderer, slide and kitten preset, lifted out of unscience's Thug Life submod), used by unscience.
* **Update**: [Shared code](shared-code.md) lists the new `shared/ModsMenu` module (a mod's submenu inside StarMap's Mods menu), used by purr2d2, purrtty, sky-fawkes and wobbly-windows; no mod draws a top-level menu or integrates the retired ModMenu companion mod any more.
* **Update**: [Game test harness](test-harness.md) gains the scripted-coverage how-to (bridge commands, scenarios, game-tests index, upkeep); [Adding a mod](adding-a-mod.md) requires it from the start.
* **Create**: [KSA upgrade corpus](upgrade-ksa/index.md), a nested bundle with the upgrade procedure, per-mod and per-shared-module game touchpoint maps (lifted from each mod's former `upgrade-ksa` skill and audited against KSA 2026.12.7.6067), a game-subsystem cross-index and per-build upgrade records.
* **Deprecate**: [KSA game upgrades](ksa-upgrades.md), superseded by the corpus.
* **Update**: [Agent maintenance duties](agent-maintenance.md) and [Adding a mod](adding-a-mod.md): every change keeps its touchpoint map current; a new mod gets one.

## 2026-12-10
* **Update**: [Shared code](shared-code.md) lists the new `shared/IvaCamera` module (the IVA free camera, lifted out of unscience's Kitchen Sink), used by unscience and floaty-mcfloatface.

## 2026-12-09
* **Update**: [Shared code](shared-code.md) lists `shared/IvaRendering` (unscience's `IvaForceRender`, moved out of `ksa-abstractions.lib`, and the new per-vehicle `VehicleInteriorRender`), used by unscience and the new floaty-mcfloatface mod.
* **Update**: [Shared code](shared-code.md) lists the new `shared/GameProfiler` module (a mod's rows in the game's profiler), first used by influenced.

## 2026-12-08
* **Update**: [Shared code](shared-code.md) lists two new modules lifted out of unscience for influenced: `shared/ProjectedDecals` (graffiti's decal pass) and `shared/MediaLibrary` (the file catalog and browser); `shared/KsaAbstractions` gains influenced as a consumer.
* **Update**: [Build system](build-system.md) and [Repository layout](repository-layout.md): `global.json` asks for SDK 10.0.400 or later, and the SDK-implicit `Microsoft.NET.ILLink.Tasks` is pinned through `ILLinkTasksVersion` so lock files match on every machine.

## 2026-12-06
* **Update**: [Shared code](shared-code.md) and [Repository layout](repository-layout.md) describe `libs/`, standalone libraries (today `libs/TerminalKit`, the terminal text engine and Vulkan grid renderer) that one mod ships as its own DLLs; [Commits and changelogs](commits-and-changelogs.md) gives them a commit scope (`terminalkit`).
* **Update**: [Releases](releases.md) and [CI workflows](ci-workflows.md) describe the `fontstack` natives (FreeType + HarfBuzz) and their release workflow.
* **Update**: [Repository layout](repository-layout.md), [Releases](releases.md) and [CI workflows](ci-workflows.md) describe `natives/` and the `libghostty-vt` release workflow.
* **Create**: Bundle created while combining blasto, purr2d2, purrtty, sky-fawkes, unscience, wing-walker and wobbly-windows into one repository.
