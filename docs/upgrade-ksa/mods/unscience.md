---
type: Touchpoint Map
title: unscience game touchpoints
description: Condensed per-submod index of where the 31 bundled unscience features meet KSA (Harmony targets, string reflection, IL anchors, GLSL text edits, render passes, state bits, content ids), linking to the mod's scope/ area files for row-level detail; the riskiest surfaces are the shared part render filter, Vehicle Paint's shader edits and state-bit encoding, and the ~40 exact-name lookups no compiler checks.
tags: [ksa, upgrade, unscience, renderer, shaders, parts, vehicles, celestials, clutter, iva, camera, ui, input, lifecycle, saves, content]
resource: ../../../mods/unscience/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-24T15:45:00Z }
status: stable
---

# Summary

unscience ships one StarMap mod (`MeowSci.Unscience`) that loads 31 feature libraries through one Harmony
instance; there is no firewall, so every library binds KSA types, private members and shader text directly.
Most failures are **loud at patch install** (a missing exact-signature target throws, the submod's patches roll
back and the unscience window shows the error), but the expensive ones are **silent**: a shader anchor that still
matches but is no longer the pass that reaches the screen (6067 deferred shading), a free state bit the game
starts using, a reflection walk that misses a moved field, or a semantic gate that changes when a hook runs.
The single riskiest seam is `ksa-abstractions.lib/PartRenderFilter` on `PartTreeRenderData.Compose*`: one
exact overload array feeds blinky, its-so-shiny, kitchen-sink capsule glass and three standalone adapters.

Row-level detail (game line numbers, per-build history) lives in the mod's bundle, which this map indexes:
[`FULL_SCOPE.md`](../../../mods/unscience/docs/scope/FULL_SCOPE.md) (entry point),
[`game-integration-surface.md`](../../../mods/unscience/docs/scope/game-integration-surface.md) (master table by
game type; section 4 string watchlist; section 5 shaders and assets) and the area files linked per section below.
The latest compatibility review is
[`ksa-6121-compatibility.md`](../../../mods/unscience/docs/ksa-6121-compatibility.md).

Iron Man moved to Spacecat Spiff: its touchpoints are in [spacecat-spiff.md](spacecat-spiff.md).

# Fast path

```sh
# from the repository root
dotnet build mods/unscience/Unscience.slnx -c Release                 # 0 warnings is the bar (TreatWarningsAsErrors)
bash mods/unscience/tools/run-game-free-tests.sh                      # 22 managed suites incl. ksa-upgrade.tests
dotnet run -c Release --no-build --project mods/unscience/ksa-upgrade.tests/ksa-upgrade.tests.csproj   # real-DLL KsaNNNNChecks
KSA_DLL_DIR=../ksa-game-assemblies_prev/current/dll \
  dotnet run -c Release --no-build --project mods/unscience/ksa-upgrade.tests/ksa-upgrade.tests.csproj # negative control: newest checks must fail
python tools/release/validate-stage.py artifacts/stage/unscience --mod-id unscience --project mods/unscience/Unscience.csproj
python mods/unscience/tools/check-dist.py artifacts/stage/unscience
python mods/unscience/tools/check_runtime_bootstrap.py

# what moved under the hottest seams (OLD vs NEW)
for f in KSA/PartTreeRenderData.cs KSA/PartModelRenderer.cs KSA/PartModel.cs KSA/GaugeCanvas.cs \
         KSA/ClutterEcotypeRenderData.cs KSA/GroundClutterRenderer.cs KSA/ClutterEcotypePhysicalData.cs \
         KSA/SuperMeshRenderSystem.cs KSA/KittenRenderable.cs KSA/Camera.cs KSA/Vehicle.cs KSA/Program.cs; do
  cmp -s ../ksa-game-assemblies_prev/current/decomp/$f ../ksa-game-assemblies/current/decomp/$f || echo "changed $f"; done
git diff --no-index --stat ../ksa-game-assemblies_prev/current/Content/Core/Shaders/Mesh ../ksa-game-assemblies/current/Content/Core/Shaders/Mesh
```

In game (scenarios in `mods/unscience/tests/game/scenarios/`, reference in
[game-tests](../../../mods/unscience/docs/game-tests.md)):

```sh
harness/ksa-agent --mod unscience launch --build
harness/ksa-agent --mod unscience run smoke      # suite readiness: 31 submods, 37/37 patch groups, seams
for s in menu panels dropdowns pages paint render-filter free-fallin thug-life hot-pursuit pebbles; do
  harness/ksa-agent --mod unscience run $s; done
harness/ksa-agent logs                           # no "incompatible", "rolled back", "render target changed"
```

then the manual checks left in *In-game acceptance*. Open the unscience window (**F11**): a submod whose patches
rolled back shows its error there and in the log.

# Procedure notes (from the former unscience `upgrade-ksa` skill)

* **Build is the alarm, not the verdict.** Every compile error is a moved member some submod binds; a green build
  clears only typed bindings. A wall of `CS0246` on `KSA`/`Brutal` means a bad `KSA_DLL_DIR` (trailing separator),
  not a game rewrite. `TreatWarningsAsErrors` makes a Brutal nullability change a hard break in plain UI code
  (precedent: rev 4729 `ImString.AppendFormatted`); classify that as toolchain drift.
* **Each `version.json` covers only its own revision window.** If the recorded baseline (top of `FULL_SCOPE.md`) is
  older than OLD, the gap is in no file on disk: lean on source and Content diffs, and say so.
* **Work the string watchlist first, then render/shader couplings, then compile breaks, then semantic drift, then
  content ids, then cosmetic rows.** Silent classes first.
* **Exact overload arrays and argument names.** A new optional trailing parameter makes an
  `AccessTools.Method(type, name, new[] {...})` return null with `nameof` and the build green (5939 serializer,
  6016 `Compose*`). Harmony binds `__0`-free injected arguments by parameter name; pin names with the probe's
  `ParameterNames`.
* **A member can keep its name and lose its meaning.** 6067 `GaugeCanvas.IsContextVisible` kept its name but its
  body moved into `IsVisibleInAll` (`IsVisibleIn` since 6073); 6041/6042 `MeshIndirect.frag` kept its anchors but stopped reaching the main
  view. Diff bodies of every hooked member, and callers/order of every lifecycle hook (5916 `SaveSystemSwap`).
* **Ownership moves break reflection walks** (5919 `GroundClutterGpuResources`): when a walked type is
  refactored, recheck the walk's type list.
* **Content-driven gates** (5903 planet mesh structure): check what a new native gate keys on.
* **Fixtures mirror the old game shape.** Update the fixture and add a real-DLL `ksa-upgrade.tests/KsaNNNNChecks.cs`
  (metadata via `kitchen-sink.tests/KsaAssemblyProbe*`: `Fields`, `CallsOf`, `MethodsCalling`, `Constructors`,
  `ParameterTypes`, `ParameterNames`, `ReturnTypes`) pinning every seam a fix depends on, and prove it with the
  negative control against OLD. Older `KsaNNNNChecks` pin current shapes: update a moved seam, don't delete it.
* **Known-broken baseline:** carry forward from the latest compatibility review and `docs/ISSUES.md`; never
  re-file a pre-existing bug as caused by the new build. Humble Arteest's "immediate white vessel on Enable" stays
  open and is not attributed to any single hop.
* **Decomp can lag the DLL**: if a lookup misses in game while the decomp shows the member, the DLL wins.
* **Lockstep docs:** a touchpoint change updates its row here, the owning `scope/` area file, the master index
  (sections 3-6), `FULL_SCOPE.md` status and, when behaviour is user-visible, `REPOSITORY_INDEX.md` and the
  library README, in the same commit (see `mods/unscience/AGENTS.md`).
* **Game-free surface** (only toolchain churn reaches it): Tomlyn persistence (skittles themes, garrys-torch
  presets), pure ImGui layout/math, and the StarMap/Harmony loader ABI. StarMap patches `Program.OnDrawUiFrame` /
  `OnFrame` for the suite; if the game moves those, the symptom is StarMap loading nothing, not an unscience error.

# Chokepoints (one break, many submods)

| Chokepoint | Breaks |
|---|---|
| `GameSettings.OnKeyAll` via `HotkeyGuard` ([shared map](shared.md)) | text-input protection for every submod and standalone host |
| `PartTreeRenderData.Compose` / `ComposeDynamic` / `ComposeGlass` via `PartRenderFilter` | blinky, its-so-shiny, kitchen-sink capsule glass; standalone blinky/kitchen-sink hosts lose HotkeyGuard, G-load and IVA camera after it |
| `Universe.ExecuteNextVehicleSolvers` prefix | eternal-flame, kiwis-marbles (+ hot-pursuit, garrys-torch timing via `JobSystems.VehicleSolver.Wait()`) |
| `Program.PrepareFrame` transpiler (`PhysicsFrameHook`, seven ordered `Universe` seams) | scene saves, garrys-torch, dent-wizard, godzilla |
| `ShaderModuleUtils.FromFile` prefixes (text edit by file name) | humble-arteest Vehicle Paint, free-fallin |
| `Universe.CurrentSystem` -> `CelestialSystem.All` (`VehicleProvider` / `CelestialProvider`) | nearly every submod UI |
| `NativeSaveHooks` on `UncompressedSave` / `SaveSystemSwap` / `Program.SwapSystem` | every save participant (`unscience.json` sidecar) |

# Touchpoints

`Mod code` paths are relative to `mods/unscience/`. Game paths are under `ksa-game-assemblies/current/`.

## Lifecycle, loader and saves ([00-architecture](../../../mods/unscience/docs/scope/00-architecture-and-abstractions.md), [saves](../../../mods/unscience/docs/scope/saves.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `unscience/Mod.cs`, `Patcher.cs` | StarMap.API lifecycle attributes; one consolidated Harmony instance | lifecycle | `repos/starmap`, `KSA/Program.cs` | silent-inert | medium |
| `unscience/UnscienceMenu.cs` (patch group `mods-menu`) | `Program.DrawProgramMenusHook()` postfix via `shared/ModsMenu` (`ModsMenu.Install` on the suite's Harmony id; compiled into the host assembly only, the one owner of its static state): Mods > Unscience > Toolbox (window, as F11), then one submenu per submod implementing `ksa-abstractions.lib/IModsMenuEntries.cs` in submod order (today Don't Stifle Me); merges into StarMap's Mods menu (rows in [shared](shared.md)) | harmony-postfix | `KSA/Program.cs` (`DrawMenuBar`, the `DrawProgramMenusHook()` call site), `KSA/ImGuiHelper.cs` (`BeginMenu` for the submod submenus) | patch-install | medium |
| `dont-stifle-me/Patcher.cs`, `jplrepo/Patcher.cs` (development hosts, not shipped) | the same postfix through their own `shared/ModsMenu` copy: Mods > Don't Stifle Me, Mods > JPL Repo (jplrepo's former `Program.DrawMenuBar` transpiler on its `SetCursorPosY` anchor and cursor-restoring hook prefix are gone) | harmony-postfix | `KSA/Program.cs` | patch-install | low |
| `unscience/GameShutdownPatches.cs` | `Program.Dispose` (declared) prefix | harmony-prefix | `KSA/Program.cs` | patch-install | low |
| `ksa-abstractions.lib/HiddenUiFrameHook.cs` | private `Program.OnDrawUiConsole` (every frame after `if (DrawUI)`, before `ImGui.Render`) | reflection-string | `KSA/Program.cs` | silent-inert | high |
| `ksa-abstractions.lib/PhysicsFrameHook.cs:Transpile` | private `Program.PrepareFrame(double,double)`: seven ordered `Universe` call seams; `GetStepAndDispatch` | transpiler | `KSA/Program.cs`, `KSA/Universe.cs` | patch-install | high |
| `ksa-abstractions.lib/Persistence/NativeSaveHooks.cs` | `UncompressedSave.Load` / `ApplyLoaded` / `Make`; `SaveSystemSwap.RequestLoad(string saveName, string savedSystemId, Action apply)` (argument names bound); `Program.SwapSystem` prefix (runs before `StreamingUploader.CancelAndDrain` since 6037); `GameSaves.UniverseSerializer`, `VehicleSaves.VehicleSerializer`, `VehicleSaveData.Create` | harmony-prefix | `KSA/UncompressedSave.cs`, `KSA/SaveSystemSwap.cs`, `KSA/Program.cs`, `KSA/GameSaves.cs` | save-format | high |
| `ksa-abstractions.lib` providers | `Universe.CurrentSystem`, `CelestialSystem.All`, `LookupCollection.UnsafeAsList()` | typed-call | `KSA/Universe.cs`, `KSA/CelestialSystem.cs` | compile | medium |
| `ksa-abstractions.lib` (IvaRendering, KsaAbstractions, MediaLibrary sources) | see [shared map](shared.md) | - | - | - | - |
| `ksa-abstractions.lib/KsaPaths.cs` | `Constants.DocumentsFolderPath` (static property; StarMap patches its getter for `-InstancePath`) as the root of `.unscience` (window state, presets, PNG library, Pebbles meshes) and of Skittles' `skittles/` (themes, config) | typed-call | `KSA/Constants.cs`, `repos/starmap` `DocumentsPathOverride` | compile | low |
| `save-yourself.lib` via `ksa-abstractions.lib/GameSaveProvider.cs` | `SaveName.TryAccept`, `UncompressedSave.Make` (no patches) | typed-call | `KSA/SaveName.cs`, `KSA/UncompressedSave.cs` | compile | low |

## Test harness bridge ([game-tests](../../../mods/unscience/docs/game-tests.md))

The `unscience.*` commands only run under the harness; a break here fails a scenario, never a player's game, but
an upgrade must keep them compiling and reading the right member.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `unscience/AgentCommands*.cs` | `[AgentCommand]` bridge (`harness/sdk/AgentHooks.props`, compiled in, nothing shipped); 14 commands, panel internals through `InternalsVisibleTo` | lifecycle | `harness/` | silent-inert | low |
| `AgentCommands.Render.cs` (`unscience.blinky`) | `Vehicle.Authority` (`ControlAuthority.NoSignal`, 6109), `Vehicle.Signal.Status`, `Universe.Rules.RequireSignal` | typed-call | `KSA/Vehicle.cs`, `KSA/GameRules.cs` | compile | low |
| `AgentCommands.Render.cs` (`unscience.freeFallin`) | `Parachute.Deploy()`, `Parachute.State` via `vehicle.Parts.Modules.Get<Parachute>()` | typed-call | `KSA/Parachute.cs` | compile | low |
| `AgentCommands.World.cs` (`unscience.hotPursuit`) | `ViewportRegistry.MainViewport.Size` (the limit `FitWithin` is checked against); `shown`: `ImGui.Internal.FindWindowByName(IGameViewport.Name).ContentRegionRect` | typed-call | `KSA/ViewportRegistry.cs`, `KSA/GameViewport.cs` | compile | low |
| `AgentCommands.Menu.cs` (`unscience.menu`) | `ModsMenu` state (`Installed`, `Hook`, `HeaderFrame`, `ModsHeader`, `ModHeader`, `OpenFrame`) plus `UnscienceMenu`'s Toolbox and submenu rects; `Harmony.GetPatchInfo(Program.DrawProgramMenusHook)` postfix owners; `ImGui.GetMainViewport().Pos` as the `ui.pointer` origin | imgui | `shared/ModsMenu/ModsMenu.cs`, `KSA/Program.cs` | silent-inert | low |
| `AgentCommands.Ui.cs` (`unscience.ui`) | `ImGui.GetMainViewport().Pos`/`Size` as the `ui.pointer` origin and the bounds a popup must stay in, over `shared/ConsoleUi/ConsoleTrace.cs` | imgui | `Brutal.ImGuiApi/` | compile | low |

## Renderer: part instances, state bits, viewports ([pixel-grids-and-render](../../../mods/unscience/docs/scope/pixel-grids-and-render.md), [character-and-materials](../../../mods/unscience/docs/scope/character-and-materials.md), [camera](../../../mods/unscience/docs/scope/camera.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `ksa-abstractions.lib/PartRenderFilter.cs` | `PartTreeRenderData.Compose(ref readonly double4x4, bool inIsEditedVehicle, bool inReceivesReflectionProbe, IViewport inViewport, int inFrameIndex)`, `ComposeDynamic`, `ComposeGlass` (same 5 params since 6016) prefix/postfix by exact overload array; `inViewport` bound by name | reflection-string | `KSA/PartTreeRenderData.cs` | patch-install | high |
| `ksa-abstractions.lib/PartRenderFilter.Batches.cs` | private `_batches`, `_dynamicBatches`, `_glassBatches`; nested `Batch` / `DynamicBatch` / `GlassBatch` (`Model`, `Parts`, `Count`); `PartModel.ViewportData` / `PartModelDynamic.ViewportData` `InstanceList` and `SelectedInstances` (5955, remapped after compaction) | reflection-string | `KSA/PartTreeRenderData.cs`, `KSA/PartModel.cs`, `KSA/PartModelDynamic.cs` | wrong-draw | high |
| `humble-arteest.lib/VehiclePaintPatches.cs` | private `PartTreeRenderData.WriteState(Batch,int,Part)` / `WriteDynamicState(DynamicBatch,int,PartModelDynamicModule)` postfixes; `Batch.StateBitFlags`; `PartTreeRenderData.EnsureBuilt` prefix | reflection-string | `KSA/PartTreeRenderData.cs` | silent-inert | high |
| `humble-arteest.lib/VehiclePaint.cs:PaintBitShift` | `PartTreeRenderData.StateBit` (game uses bits 0..13; `RECEIVES_REFLECTION_PROBE` = 8192 since 6016); paint occupies bits 14..31 | struct-layout | `KSA/PartTreeRenderData.cs` (`StateBit`, `GetSharedBitFlags`) | wrong-draw | high |
| `humble-arteest.lib/EngineEmissivePatches.cs` | `PartModelDynamic.AddInstance(..., PerInstanceDent, ...)` prefix; `PartModelDynamic.PerInstanceData` | harmony-prefix | `KSA/PartModelDynamic.cs` | patch-install | medium |
| `i-feel-seen.lib/IFeelSeenPatches.cs` | `Vehicle.GetWorldMatrix`, `Vehicle.UpdateRenderData` by string | reflection-string | `KSA/Vehicle.cs` | silent-inert | high |
| `godzilla.lib/VisualScalePatches.cs` | `Vehicle.UpdateRenderData` transpiler (one `Vehicle.IsLargeEnoughToRender(Camera)` call); `Vehicle.IsLargeEnoughToRender` | transpiler | `KSA/Vehicle.cs` | patch-install | high |
| `unscience/Patcher.cs` (thug-life group) | `SuperMeshRenderSystem.RenderMainPass` postfix and Thug Life's quad pipeline, camera and kitten pose are `shared/ThugLife` (unscience's tag `thug-life`); `thug-life.lib` keeps the panel and its `thug-life` save participant (`SavedPartReference`, `VehicleProvider`) | harmony-postfix | [shared map](shared.md) | wrong-draw | high |
| `kitchen-sink.lib` capsule glass | `ComposeGlass` filtering (through `PartRenderFilter`); exact static-model selection | typed-call | `KSA/PartTreeRenderData.cs`, `KSA/PartModelGlass.cs` | wrong-draw | medium |
| `war-paint.lib/KittenVisorPatches.cs` | `KittenRenderable.UpdateRenderData` transpiler: `ldfld VisorMesh; ldloc; call Draw(ViewHandle)`; `CharacterAvatar.Helmet.VisorMesh` | transpiler | `KSA/KittenRenderable.cs`, `KSA/CharacterAvatar.cs` | patch-install | high |
| `war-paint.lib/Materials/*` (DOH / Humble Kitten Color migrate) | `Program.MaterialSystem` / `SuperMeshRenderSystem` / `CharacterRenderSystem`; `GpuObjectSystem.{BigBuffer, DeviceCtx, CreateObject}`; `AssetManager.{AssetMap, GetOrLoad}`; `GpuObjectAssetRef.Handle`; `MaterialData.AlbedoColor` at offset 16, stride 80 | struct-layout | `KSA/GpuMaterialSystem.cs`, `KSA/MaterialData.cs`, `Content/Core/Shaders/Common/MaterialSet.glsl` | wrong-draw | high |
| `doh.lib` materials | `GpuObjectSystem.BigBufferAllocator` (protected) -> `FreeListIndexPool.Capacity`; `GpuMaterialSystem(..., 512, ...)` capacity in `Program.cs` | reflection-string | `KSA/GpuObjectSystem.cs`, `KSA/Program.cs` | silent-inert | high |
| `hot-pursuit.lib/HotPursuitPatches.cs`, `HotPursuitSubmod*.cs` | `FixedController.OnFrame(IViewport, double)` prefix; public secondary-viewport leasing (four of 14 `ViewportRegistry` slots; six are reflection probes since 6016); `ViewportEx.FitWithin(int2,int2)` against `ViewportRegistry.MainViewport.Size` (6021); `HotPursuitSubmod.Window.cs` sizes the stock feed window (`ImGui.Internal.FindWindowByName(viewport.Name)`, `ContentRegionRect`, `ImGui.SetWindowSize`) because 6067's `GameViewport.DrawImGui` draws the picture at the window's content size (`DisplaySize`) and `RequestResize` refuses with resizing off | harmony-prefix | `KSA/FixedController.cs`, `KSA/ViewportRegistry.cs`, `KSA/ViewportEx.cs`, `KSA/GameViewport.cs` | wrong-draw | medium |
| `glass.lib/GlassPatches.cs` | `Camera._fovRadians` (private field), `Camera.ChangeFieldOfView`, `Camera.UpdateProjection` by string | reflection-string | `KSA/Camera.cs` | silent-inert | high |
| `camera-controller-override.lib/CameraControllerOverridePatches.cs` | `OrbitController.OnFrame`, `FlyController.OnFrame` by string; reads public `Controller.Camera` | reflection-string | `RenderCore.Input.Controllers/*`, `KSA/OrbitController.cs` | silent-inert | high |
| `sphinx.lib/SphinxPatches.cs` | `StaticObjectRenderer.UpdateRenderData`, `WriteCommandsPrePass` (4-attachment g-buffer pre-pass), `"WriteCommandsColor"` (forward `StaticObject.frag`, final colour) postfixes | reflection-string | `KSA/StaticObjectRenderer.cs`, `KSA/StaticObjectModel.cs` | wrong-draw | high |
| `pyro.lib/PyroPatches.cs` | `Vehicle.AddVolumetricExhaustInstances` postfix, `VolumetricExhaustRenderer.AddInstance` final prefix; `ModLibrary.AllExhaustTemplates` (internal static) | reflection-string | `KSA/Vehicle.cs`, `KSA/VolumetricExhaustRenderer.cs`, `KSA/ModLibrary.cs` | silent-inert | high |
| `graffiti.lib/GraffitiPatches.cs` | `RenderTarget.ResolveAttachments` postfix; returns unless `inResolveDepth`; decal pass itself is `shared/ProjectedDecals` | harmony-postfix | `KSA.Rendering/RenderTarget.cs`, [shared map](shared.md) | wrong-draw | high |

## Shaders ([game-integration-surface section 5](../../../mods/unscience/docs/scope/game-integration-surface.md), [parachutes](../../../mods/unscience/docs/scope/parachutes.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `humble-arteest.lib/VehiclePaintShaders.cs`, `VehiclePaintShaderSource.cs` | `ShaderModuleUtils.FromFile` prefix, matched by file name: `MeshNormalIndirect.frag` (`PrePassIndirectFrag`, main view since 6041/6042, required), `MeshIndirect.frag` (`MeshIndirectFrag`, secondary views/portraits/probes, required), `MeshIndirectRaytraced.frag` (optional); anchor first `vec3 sampledColor = gammaToLinear(...)`; needs `inStateFlags` varying, `gammaToLinear` | shader-anchor | `Content/Core/Shaders/Mesh/*.frag`, `Content/Core/DefaultAssets.xml`, `RenderCore/ShaderModuleUtils.cs` | silent-inert | high |
| `humble-arteest.lib` paint compile | `ShaderReference.{Shader, <Shader>k__BackingField, DoLoad, ModPath, LocalPath}`; `RenderCore.ShaderModuleUtils.FromFile` (cross-assembly private names) | reflection-string | `KSA/ShaderReference.cs`, `RenderCore/ShaderModuleUtils.cs` | silent-inert | high |
| `humble-arteest.lib` Engine Emissive | `#ifdef ENABLE_TEMPERATURE` LUT in `MeshIndirect.frag` and `MeshNormalIndirect.frag` (read-only) | shader-anchor | `Content/Core/Shaders/Mesh/` | wrong-draw | medium |
| `free-fallin.lib/CanopyProjectionShaders.cs`, `CanopyShaderSource.cs` | `FromFile` and `Utils.SetShaderFromMod` prefixes: `Model.vert`, `Model_Skinned.vert`, `ModelPbr.frag` (secondary views), `ModelNormal.frag` (`ModelNormalFrag`, main-view pre-pass since 6042); anchors `layout (location = 2) in flat ivec4 inInstanceID;` and the `GetMaterialData(...)` call; adds location 3; marker in `Material.extraData.w` | shader-anchor | `Content/Core/Shaders/Mesh/Model*.{vert,frag}`, `Common/{TextureSet,MaterialSet}.glsl` | silent-inert | high |
| `free-fallin.lib/FreeFallinPatches.cs`, `CanopyGpuAssets.cs` | `ChuteRenderable.Draw` prefix; `ChuteRenderable._renderable` -> protected `AnimatedRenderable.MaterialIndices`; `AssetManager.AssetMap`; `ParachuteCanopyGlb`, `ParachuteCanopy_Material_CheckerLongOrange` | reflection-string | `KSA/ChuteRenderable.cs`, `KSA/AnimatedRenderable.cs`, `Content/Core/ParachuteAssets.xml` | silent-inert | high |
| `thug-life.lib` | `UnlitMeshVert` / `UnlitMeshFrag` (via `shared/ThugLife`) | content-id | [shared map](shared.md) | crash | medium |
| `pebbles.lib/Runtime/ClutterHooks.cs:CompileColor` | `ShaderReference.CompileVariantWithCustomOptions` prefix (priority First): edits `ClutterSolidFrag` at `diffuseSample.rgb *= (groundColor / averageLuminosity);` | shader-anchor | `Content/Core/Shaders/Clutter/*`, `KSA/ShaderReference.cs` | silent-inert | high |
| `graffiti.lib` | `GridFrag` include root, `Common/*.glsl` headers (via `shared/ProjectedDecals`) | shader-include | [shared map](shared.md) | silent-inert | high |

## Ground clutter ([ground-clutter](../../../mods/unscience/docs/scope/ground-clutter.md), [GLB materials](../../../mods/unscience/docs/scope/ground-clutter-glb-materials.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `pebbles.lib/Runtime/ClutterResources.cs:Build` | `ClutterEcotypePhysicalData(Renderer, PlanetRenderer, Celestial, ClutterEcotypeReference, SimpleVkMeshAtlas, float[], double, GroundClutterPlacementData, ClutterSparseTextures)`; borrows `GroundClutterRenderer.PlanetSparseTextures[body.Hash]` (5973-5977, renderer-owned) | typed-call | `KSA/ClutterEcotypePhysicalData.cs`, `KSA/ClutterSparseTextures.cs`, `KSA/GroundClutterRenderer.cs` | compile | medium |
| `pebbles.lib/Runtime/ClutterHooks.cs:ShaderKeys` | private `ClutterEcotypeRenderData.SetCachedShader`: exactly one `newobj GroundClutterRenderer.ShaderKey(string, PipelineFlags, bool, bool)` replaced so source-colour variants get key id `Pebbles/SourceColor/ClutterSolidFrag` (6033 cache: `TryGetShader` / `AddShader` / `ClearShaderCache`) | transpiler | `KSA/ClutterEcotypeRenderData.cs`, `KSA/GroundClutterRenderer.cs` | patch-install | high |
| `pebbles.lib/Runtime/ClutterHooks.cs` | `GroundClutterRenderer.{RebuildFrameResources, Dispose, GetMaterialIndex, MaterialBuffer, SerializeSave}`; `ClutterEcotypeRenderData.RebuildFrameResources`; `Universe.ExecuteNextClothSolvers` prefix (not reached under unscience on 6067, most likely inlined into the recompiled `Program.PrepareFrame`), so pending transactions also commit from `PhysicsFrameHook.BeforePhysics` | harmony-prefix | `KSA/GroundClutterRenderer.cs`, `KSA/ClutterEcotypeRenderData.cs`, `KSA/Universe.cs` | patch-install | medium |
| `pebbles.lib/Runtime/ClutterController.cs` | `PlanetRenderer._groundClutterRendererCreated`, `_planetClutterMaxBoundingRadius`; `Universe._vehicleUpdateTask`; `Celestial`/`Astronomical` `bodyTemplate`; `object.MemberwiseClone` | reflection-string | `KSA/PlanetRenderer.cs`, `KSA/Universe.cs`, `KSA/Celestial.cs` | silent-inert | high |
| `pebbles.lib/Runtime/ClutterGraph.cs` | `GroundClutterLodReference.BuildMaterialIndirection` | reflection-string | `KSA/GroundClutterLodReference.cs` | silent-inert | high |
| `pebbles.lib/Runtime/ClutterGraph.cs:Material` | Rebuilds each `GroundClutterMaterialReference` field by field, including `Impostor` (6076-6093: `IsImpostor` selects the pipelines, `ToGpuMaterial` fills the GPU fields). **A new field on that class must be copied here** | typed-call | `KSA/GroundClutterMaterialReference.cs`, `KSA/ClutterEcotypeRenderData.cs` (`CreatePipelinesFromMaterials`) | wrong-draw | high |
| `pebbles.lib/Models/RecipeValidation.cs`, `ClutterAuthoring.cs` | Mirrors the 1-8 LODs of `ClutterObjectTemplate.OnDataLoad` / `GroundClutterRenderer.LOD_COUNT` and `LOD_COUNT * variants <= 256` | native | `KSA/ClutterObjectTemplate.cs`, `KSA/GroundClutterRenderer.cs` | silent-inert | medium |
| `pebbles.lib` retirement | Field walk over seven native types incl. `GroundClutterGpuResources` (mapped memory before buffers), `GroundClutterTerrainData.CurvatureBuffer`; `ClutterSparseTextures` deliberately not walked | reflection-string | `KSA/GroundClutterGpuResources.cs`, `KSA/GroundClutterTerrainData.cs` | crash | high |
| `pebbles.lib/Assets/ClutterAssets.cs` | `ModLibrary.AllMeshes`, `ModLibrary.AllFiles` | reflection-string | `KSA/ModLibrary.cs` | silent-inert | high |
| `pebbles.lib` residency | `GroundClutterRenderer.HasViewportSlot`, `ResolveViewportSlot`, `ClutterEcotypeRenderData.ReleaseViewport(int)` | typed-call | `KSA/GroundClutterRenderer.cs` | crash | medium |
| `pebbles.lib` snap policy | Mirrors `GroundClutterGpuResources.BuildFrameResources` / `CreateRayQueriesGenerateWrites`, `PlanetMeshLibrary.GetEcotypeRangeMeters`, `CubeMesh.Generate` (5903 gate) | native | `KSA/GroundClutterGpuResources.cs`, `KSA/PlanetMeshLibrary.cs` | silent-inert | medium |

## Celestials, terrain, rings and lights ([celestial-and-lights](../../../mods/unscience/docs/scope/celestial-and-lights.md), [rings](../../../mods/unscience/docs/scope/rings.md), [statics](../../../mods/unscience/docs/scope/statics.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `kiwis-marbles.lib/KiwisMarblesPatches.cs` | `Universe.ExecuteNextVehicleSolvers` prefix; `Celestial.SetOrbit`, `UpdatePerFrameData`, `IParentBody.Children` (a `CopyOnWriteList` since 6036; `CelestialWeldEngine.Reparent` writes it); `IOrbiter` CCI reads | harmony-prefix | `KSA/Universe.cs`, `KSA/Celestial.cs`, `KSA/IParentBody.cs` | wrong-draw | medium |
| `zippo.lib/LightController.cs` | `"KSA.LightModule+TemplateData"`, `PartTemplate.Components`, `TemplateData.Intensity` -> `FloatReference.Value`, `ColorRgbReference.{R,G,B,OnDataLoad}`; `KeyframeAnimationModule.TimeGoal` | reflection-string | `KSA/LightModule.cs`, `KSA/ColorRgbReference.cs` | silent-inert | high |
| `rocky-mcrock-face.lib`, `bloomin-onion.lib` | `PlanetaryRingsReference` tree, `Program.RebuildRenderer()`; `Program._planetTransparenciesRenderer` -> `PlanetTransparenciesRenderer.{_ringsRenderer, _ringRendererCreated, _anyRings}`; `MeshReference.<HostPrimitives>k__BackingField`; `TextureReference.<TextureAsset>k__BackingField`; `StaticCelestial._distantRenderer` -> `DistantSphereRenderer._material` (`DistantSphereMaterialData` ring fields); `ModLibrary.{AllMeshes, AllFiles, AllGltfs}` | reflection-string | `KSA/PlanetTransparenciesRenderer.cs`, `KSA/DistantSphereRenderer.cs`, `KSA/MeshReference.cs`, `KSA/PlanetaryRings*.cs` | silent-inert | high |
| `godzilla.lib`, `sphinx.lib`, `dent-wizard.lib`, `doh.lib` | `Celestial` terrain queries now forwarded to `CelestialTerrain` (5999/6000), atmosphere on `Celestial` | typed-call | `KSA/Celestial.cs`, `KSA/CelestialTerrain.cs` | compile | low |
| `sphinx.lib/SphinxPhysicsPatches.cs` | internal `NarrowPhaseCallbacks.AllowContactGeneration(int, CollidableReference, CollidableReference, ref float)` / `Sim`; transpiler needs one `BepuHandles.IsGroundSurface` call | transpiler | `KSA/NarrowPhaseCallbacks.cs`, `KSA/BepuHandles.cs` | patch-install | high |

## Vehicles, parts, editor and content ([vehicle-physics](../../../mods/unscience/docs/scope/vehicle-physics.md), [part-editor-and-robotics](../../../mods/unscience/docs/scope/part-editor-and-robotics.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `eternal-flame` (in `unscience/`) | `Universe.ExecuteNextVehicleSolvers` prefix; `Vehicle.RefillConsumables`; `Battery.Refill(ref BatteryState)` | harmony-prefix | `KSA/Universe.cs`, `KSA/Vehicle.cs`, `KSA/Battery.cs` | silent-inert | medium |
| `garrys-torch.lib/KittenScalePatches.cs`, `WeldCollisionPatches.cs` | private `KittenRenderable.ModelToBodyMatrix` postfix; `CharacterAvatar.Core.Scale` (value-type field); `ConstraintSim.Simulate` / `DetectCollisions`; `Vehicle.Teleport` | reflection-string | `KSA/KittenRenderable.cs`, `KSA/CharacterAvatar.cs`, `KSA/ConstraintSim.cs` | silent-inert | high |
| `godzilla.lib/ColliderScalePatches.cs` | private `Vehicle.UpdateCollisionGeometry()` prefix/finalizer; `ColliderModule.SetScale`, `ColliderModule.PositionVehicleAsmb` | reflection-string | `KSA/Vehicle.cs`, `KSA/ColliderModule.cs` | silent-inert | high |
| `the-tick.lib/TheTickPatches.cs` | `Part.CrashTolerancePascals` getter prefix; private static `PhysicsBubble.DetectStructuralFailure(VehicleUpdateState, SimStep)` prefix/postfix | reflection-string | `KSA/Part.cs`, `KSA/PhysicsBubble.cs` | silent-inert | high |
| `kitchen-sink.lib/GLoadProtectionPatches.cs` | same `DetectStructuralFailure`: one `StructuralLoad.GLoadFraction` getter and one `DetectKittenImpact(VehicleUpdateState, SimStep)` call | transpiler | `KSA/PhysicsBubble.cs`, `KSA/StructuralLoad.cs` | patch-install | high |
| `blinky.lib`, `its-so-shiny.lib` | `PartTree.CreateFromNewPartTree`, `Connection.Connect`, `RocketCore.FeedConnectors` (engine `_connector3` `BulkFluid` + `FeedsFrom`), `EngineController.SetIsActive`, `Vehicle.SetEnum(VehicleEngine.MainIgnite)` gated on `Vehicle.Authority` (6054); `ResourceGroupList` stage groups (6022 splits at decouplers) | typed-call | `KSA/PartTree.cs`, `KSA/RocketCore.cs`, `KSA/Vehicle.cs`, `KSA/ResourceGroupList.cs`, `Content/Core/CorePropulsionAGameData.xml` | silent-inert | medium |
| `dont-stifle-me.lib/DontStifleMeMenu.cs` | `ImGui.MenuItem` entries of Mods > Unscience > Don't Stifle Me (Enabled, Snap scaling, jpl said no clamps); headers drawn by the host / `shared/ModsMenu` | imgui | `Brutal.ImGuiApi/ImGui.cs` | compile | low |
| `dont-stifle-me.lib/EditorScalePatches.cs`, `EditorValueLimitPatches.cs` | `VehicleEditor.ScaleBoundsFor` / `UpdateSelectedScale` / `UpdateScaleGizmo` / `QuantizeScale` / `ForEachPartWithSymmetry` / `DrawParachuteSection`; `Parachute.SetDiameter` | reflection-string | `KSA/VehicleEditor.cs`, `KSA/Parachute.cs` | patch-install | high |
| `doh.lib/Placement/PlacementInputPatches.cs` | `Program.OnMouseButton`, `Program.OnKey` prefixes (main viewport) | harmony-prefix | `KSA/Program.cs` | patch-install | medium |
| `doh.lib/Spawning/KittenSpawner.Catalog.cs` | `ModLibrary.AllParts` / `AllCharacters` + `SerializedCollection.{GetList, Find}`; `"KittenBackPackPart"`; reaction `"MMH_NTO"` (legacy `"MMH_NTO_1.6"`); `KittenEva` ctor; `IParentBody.Children` (CopyOnWriteList) | reflection-string | `KSA/ModLibrary.cs`, `Content/Core/Reactions.xml` | silent-inert | high |
| `kitten-animations.lib/BlenderClip.cs`, `tools/kitten-eva/` | `IAnimation.Sample`, `Skeleton.BoneNames`, `GetBoneInfo`, `DefaultLocalPose`, `TransformTRS.Lerp`, `KittenRenderable.GroundAnimPlaybackRate`, `root` and `MMU_Root`, `Head_M` / `Chest_M` sockets, ear mask, MMU retract and material slots | typed + content-id | `KSA/KittenRenderable.cs`, `KSA/CharacterAvatar.cs`, `KSA/BoneAnimRuntime.cs`, `RenderCore.Animation/Skeleton.cs`, `Content/Core/CharacterAssets.xml` | skipped clip or incorrect pose | high |
| `kitten-animations.lib/KittenAnimationPatches.cs`, `KittenAnimationDriver.cs`, `KittenAnimationsSubmod.Targets.cs` | `AnimatedRenderable.Draw` prefix skips only the embedded dancer's `CharacterAvatar.Attachments.Mmu.MmuMesh` | typed + Harmony | `KSA/KittenRenderable.cs`, `KSA/CharacterAvatar.cs`, `KSA/AnimatedRenderable.cs` | pack intersects rear hand or stays hidden | medium |
| `kitten-animations.lib/KittenAnimationPatches.cs` | `AnimatedRenderable.UpdateAnimation` prefix; 17 private `KittenRenderable` animation fields; `_cat*ExpressionAnim`; `CatExpressionAnim._expressionPose`; `SetAnimation` / `PlayAnimation(..., bool loop = true)` | reflection-string | `KSA/KittenRenderable.cs`, `KSA/AnimatedRenderable.cs`, `KSA/CatExpressionAnim.cs` | silent-inert | high |
| `blinky.lib` presets | `CorePropulsionA_Prefab_EngineA2..A6` (`A1` is gone) | content-id | `Content/Core/CorePropulsionAGameData.xml` | crash | low |
| `its-so-shiny.lib` | `LightPart` template | content-id | `Content/Core/PartAssets.xml` | crash | low |
| `pyro.lib/PlumeTemplates.cs` | exhaust templates `EngineALarge`, `EngineAMed`, `EngineACompact`, `EngineAAuxiliary`, `RCS`, `MmuRcsVac`, found in `ModLibrary.AllExhaustTemplates` (not with `ModLibrary.TryGet<T>`, whose fixed type list lacks them) | content-id | `Content/Core/ExhaustAssets.xml`, `KSA/ModLibrary.cs` (`TryGet`) | silent-inert | medium |

## UI and input ([ui-customization](../../../mods/unscience/docs/scope/ui-customization.md), [audio](../../../mods/unscience/docs/scope/audio.md))

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `you-didnt-see-anything.lib/HiddenUiVisibilityPatches.cs` | `Program.{DrawMenuBar, OnDrawUi, OnDrawUiFinal, OnDrawUiThreadSafe, OnFrame, PrepareImGui}` (transpilers on `Program.DrawUI` reads), `GaugeCanvas` draw prefixes, `Universe` overlay; ImGui window `"##crewClock"`; new 6067 non-gauge windows (Mission Planner, Destinations, Comms) are not hidden | transpiler | `KSA/Program.cs`, `KSA/GaugeCanvas.cs`, `KSA/CrewClock.cs` | silent-inert | high |
| `you-didnt-see-anything.lib/Purr2D2UiPatches.cs` | optional purr2d2 types by name (`Purr2D2.Runtime.GameHooks`, `SaberRuntime`, ...) | reflection-string | `mods/purr2d2` | silent-inert | medium |
| `unscience/ToolboxWindow.cs`, `ksa-abstractions.lib/Ui/SubmodWindow.cs` | `ConsoleStyle.BeginWindow(id, title, signature, ref open, size, flags, sizeCond)` (size and place kept by the mod: the shell ignores ImGui's settings file), `BeginBody`, `BeginFooter`, `FooterStatus`, `FooterWarning`; `ConsoleWidgets.NavRail`, `NavRailWidth`, `NavRailItemHeight` (draws its own divider; a near-zero `dividerHeight` hides it) | typed-call | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs` (`NavRail`) | compile; wrong-draw (rail or divider off) | medium |
| `unscience/ToolboxWindow.cs` (`ListButton`, `Signature`) | a mod-drawn button in the shell's title strip, which has no slot for one: `ConsoleStyle.CurrentLayout.TitlebarPos/TitlebarSize`, `CloseButtonSizePx`, `TitlebarHorizontalPaddingPx`, `TitlebarSignatureGapPx`, `PushSignatureFont`; leading blanks in the signature keep the shell's text clear of it | typed-call | `KSA/ConsoleStyle.cs` (`BeginWindowCore`, `DrawTitlebarText`, `DrawCloseButton`) | compile; wrong-draw (button over the title, or not clickable) | medium |
| every submod's page | the console rows, dropdowns and dialogs of `shared/ConsoleUi` ([shared map](shared.md)) | imgui | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs` | compile; wrong-draw | medium |
| `ksa-abstractions.lib/Ui/SubmodPage.cs` | `ImGui.Internal.ErrorRecoveryStoreState`/`ErrorRecoveryTryToRecoverState`, `ImGuiIO.ConfigErrorRecoveryEnableAssert`/`EnableTooltip` (a page that throws leaves the window whole) | imgui | `Brutal.ImGuiApi/` | compile | low |
| `skittles.lib` | `ImGui.GetStyle()` (every `ImGuiCol` and size, by `ThemeEditor.cs`), read and written outside console windows, which push their own style | imgui | `Brutal.ImGuiApi/`, `KSA/ConsoleStyle.cs` | compile; silent-inert (the more of the game that uses the console style, the less a theme shows) | low |
| `kitchen-sink.lib` IVA camera | see IvaCamera in the [shared map](shared.md) | - | - | - | - |
| `byo-music.lib` | `ModLibrary.Get<MusicPlayList>`, FMOD channel ids | typed-call | `KSA/ModLibrary.cs`, `KSA/Audio*` | silent-inert | low |

# String-reflection watchlist (full; not compile-checked)

Re-verify every name on every build before anything else (`rg -n '<name>' ../ksa-game-assemblies/current/decomp`
and the same in `_prev` to tell new misses from old). `Ksa*Checks` in `ksa-upgrade.tests` pin most of them.

* Exact overload arrays: `PartTreeRenderData.Compose` / `ComposeDynamic` / `ComposeGlass` (5 params @6067);
  `PhysicsBubble.DetectStructuralFailure(VehicleUpdateState, SimStep)`;
  `NarrowPhaseCallbacks.AllowContactGeneration(int, CollidableReference, CollidableReference, ref float)`;
  `Program.PrepareFrame(double, double)`.
* Argument names Harmony binds: `SaveSystemSwap.RequestLoad(saveName, savedSystemId, apply)`;
  `Compose*` `inViewport`; `RenderTarget.ResolveAttachments(inCmdBuffer, inResolveDepth)`.
* IL anchors: `ClutterEcotypeRenderData.SetCachedShader`
  (one `ShaderKey` ctor); `DetectStructuralFailure` (one `GLoadFraction`, one `DetectKittenImpact`);
  `KittenRenderable.UpdateRenderData` visor (`ldfld VisorMesh; ldloc; call Draw(ViewHandle)`);
  `Vehicle.UpdateRenderData` (one `IsLargeEnoughToRender(Camera)`); `AllowContactGeneration` (one
  `IsGroundSurface`); `Program.PrepareFrame` (seven ordered `Universe` calls); YDSA `Program.DrawUI` reads.
* Private members by name: `PartTreeRenderData._batches` / `_dynamicBatches` / `_glassBatches`, nested
  `Batch` / `DynamicBatch` / `GlassBatch` (`Model`, `Parts`, `Count`, `StateBitFlags`), `WriteState`,
  `WriteDynamicState`; `Camera._fovRadians`; `Camera.ChangeFieldOfView` / `UpdateProjection`;
  `Vehicle.GetWorldMatrix` / `UpdateRenderData` / `UpdateCollisionGeometry`; `OrbitController.OnFrame` /
  `FlyController.OnFrame`; `Program.OnDrawUiConsole`, `PrepareFrame`,
  `DrawMenuBar`, `OnDrawUi*`, `PrepareImGui`; `StaticObjectRenderer.WriteCommandsColor`;
  `KittenRenderable.ModelToBodyMatrix`, `_characterAvatar`, the 17 animation fields, `_cat*Anim`;
  `CharacterAvatar.Core` -> `CharacterCore.Scale`; `CatExpressionAnim._expressionPose`;
  `ChuteRenderable._renderable` -> `AnimatedRenderable.MaterialIndices`;
  `"KSA.LightModule+TemplateData"` (`Intensity`, `ColorRgb`); `ModLibrary.{AllParts, AllCharacters,
  AllMeshes, AllFiles, AllGltfs, AllExhaustTemplates}`; `SerializedCollection.{GetList, Find}`;
  `GpuObjectSystem.BigBufferAllocator` -> `FreeListIndexPool.Capacity`; `Program.{MaterialSystem,
  SuperMeshRenderSystem, CharacterRenderSystem}`, `GpuObjectSystem.{BigBuffer, DeviceCtx, CreateObject}`,
  `AssetManager.{AssetMap, GetOrLoad}`, `GpuObjectAssetRef.Handle`, `BindlessHandle`;
  `ShaderReference.{Shader, <Shader>k__BackingField, DoLoad, ModPath, LocalPath}`;
  `MeshReference.<HostPrimitives>k__BackingField`; `TextureReference.<TextureAsset>k__BackingField`;
  `Program._planetTransparenciesRenderer`, `PlanetTransparenciesRenderer.{_ringsRenderer,
  _ringRendererCreated, _anyRings}`; `StaticCelestial._distantRenderer`, `DistantSphereRenderer._material`;
  `PlanetRenderer._groundClutterRendererCreated`, `_planetClutterMaxBoundingRadius`;
  `Universe._vehicleUpdateTask`; `bodyTemplate`; `GroundClutterLodReference.BuildMaterialIndirection`;
  Pebbles' retirement walk types; `VehicleEditor.{ScaleBoundsFor, UpdateSelectedScale, UpdateScaleGizmo,
  QuantizeScale, ForEachPartWithSymmetry, DrawParachuteSection}`; `RenderCore.ShaderModuleUtils.FromFile`; ImGui id `"##crewClock"`.

# Watch signals

Open this map when the changelog or diff shows any of:

* Renderer: deferred, pre-pass, g-buffer, reflection probe, cubemap, viewport, camera window, MSAA, depth format,
  stencil, selection/highlight, part instancing, state bits. Changed `KSA/PartTreeRenderData.cs`,
  `PartModelRenderer.cs`, `PartModel*.cs`, `SuperMeshRenderSystem.cs`, `StaticObjectRenderer.cs`,
  `KittenRenderable.cs`, `Program.cs` (`RenderGame`, `RenderViewport`, `ExcludedFromViewport`),
  `KSA.Rendering/RenderTarget.cs`, `VesselReflectionProbe.cs`, `ViewportRegistry.cs`, `ViewportEx.cs`.
* Shaders: anything in `Content/Core/Shaders/Mesh/` (`MeshNormalIndirect.frag`, `MeshIndirect*.frag`,
  `Model*.vert/.frag`, `UnlitMesh.*`), `Common/{Shared,MaterialSet,TextureSet}.glsl`, clutter shaders,
  `DefaultAssets.xml` shader ids; `ShaderReference` / `ShaderModuleUtils`.
* Clutter: ground clutter, ecotype, sparse texture, shader cache, collider lookahead; `KSA/*Clutter*.cs`.
* Celestials: terrain, atmosphere, orbit, children lists, rings, distant sphere.
* Vehicles and parts: control authority, signal, comms, resource groups, decouplers, crash tolerance, structural
  failure, teleport, part constructor, serializer, connectors, editor scale, habitat, meals, supplies.
* UI: gauges, gauge visibility, HUD, hide UI (F2), new windows, menu bar; `KSA/GaugeCanvas.cs`, `GaugeComponent.cs`.
* Saves: save/load, system switch, streaming uploader, `UncompressedSave`, `SaveSystemSwap`.
* Kittens: animations, expressions, avatar scale, visor, EVA.

# In-game acceptance

Scripted (scenario in `mods/unscience/tests/game/scenarios/`; all pass in the game on 6121, 2026-12-24):

* Log: `PartRenderFilter` applied, nothing incompatible, nothing rolled back →
  `smoke` (37/37 patch groups, filter owners, paint seams, Thug Life ready), then `ksa-agent logs`
  for the log lines themselves; every submod's page and Update without an exception → `panels`; the look of every page → `pages` (pictures);
  the filterable dropdowns → `dropdowns`.
* Render filter: Blinky grid and Its So Shiny pixels hide/show; Kitchen Sink capsule glass exterior windows →
  `render-filter`.
* Vehicle Paint: painted parts in the main view and a camera window; unpainted parts not darkened after Disable →
  `paint` (pictures; with cubemap reflections on, look at `stock-again`).
* Free Fallin: Full Canopy projection in the main view and in a camera window → `free-fallin`.
* Thug Life: sunglasses in the main view and the UI, no render-target mismatch → `thug-life`.
* Hot Pursuit: a 2048 px feed in a smaller game window fits, keeps its aspect, is shown unstretched (window
  content equals the feed), no crash → `hot-pursuit`.
* Pebbles: source-colour clutter live with its own shader key, Restore removes it → `pebbles`.
* Mods > Unscience in StarMap's Mods menu: Toolbox opens and closes the window, the Don't Stifle Me submenu opens →
  `menu` (written 2026-12-11 with the Mods-menu move).
* Blinky: with Require Signal on and no signal the grid stays dark (no flicker) → `blinky-signal` (the
  `unscience-probe-1` test design over Luna's far side).

Manual (not scriptable yet; why in [game-tests](../../../mods/unscience/docs/game-tests.md)):

* Editor selection outlines land on the right parts with some parts hidden.
* Vehicle Paint in a crew portrait; Engine Emissive glow.
* Thug Life not reflected in the wearer's hull and
  toggling MSAA hides the glasses with one log line instead of a validation error.
* Pebbles on Earth: replace Grass at a forest (45 N, 122.6 W) and compare the trees near and far before Apply, after Apply
  and after Restore (done on 6121).
* Graffiti: a decal across a shadow edge, on the ground and on a hull (done on 6121; arm it, then `ui.pointer` with
  `game: true` and the interface visible).
* Pebbles replace, retire and reload on two planets; system switch.
* Blinky grid behind a decoupler still fed after save/reload (RISK-A).
* Saves: save, load, star-system switch with every participant (RISK-C); an old save with uncrewed probes (RISK-D).
* You Didn't See Anything: F2 with Mission Planner, Destinations and Comms windows open.

# Upgrade history

* **2026.12.16.6121** (from 2026.12.7.6067, [build record](../builds/2026.12.16.6121.md),
  [review](../../../mods/unscience/docs/ksa-6121-compatibility.md)): one compile break (6109 `ControlAuthority.NoSignal`,
  Blinky's comms guard and its bridge command). Silent break fixed: Pebbles dropped the new
  `GroundClutterMaterialReference.Impostor` when it rebuilt a planet's materials (far trees). Clutter limits follow the
  game: 1-8 LODs, 32 variants. Graffiti takes screen space shadows through [shared](shared.md). Verified: Release build,
  19 managed suites, `Ksa6121Checks` with negative control, stage/dist/bootstrap checks; in game (2026-12-24, Windows) all
  thirteen scenarios, 888 steps, plus Pebbles at an Earth forest and three graffiti decals by hand. The other manual items
  above are still open.
* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md),
  [review](../../../mods/unscience/docs/ksa-6067-compatibility.md)): one compile break (Pebbles
  `ClutterEcotypePhysicalData` gained `ClutterSparseTextures`). Silent breaks fixed: `PartRenderFilter`'s exact
  `Compose*` array (6016 reflection-probe bool) plus selection remap (5955); Vehicle Paint bit collision with
  `RECEIVES_REFLECTION_PROBE` (shift 14) and the deferred main view (`MeshNormalIndirect.frag`); Free Fallin
  `ModelNormal.frag`; Pebbles shader-cache key (6033); reflection-probe skip in Thug Life; Thug Life
  target-format guard; Hot Pursuit `FitWithin` (6021); Beverage Cooler `MaxMeals` (5991; the part is [wing-walker](wing-walker.md)'s since 2026-12-11); Blinky comms authority (6054). Verified: Release build, 22 managed
  suites, `Ksa6067Checks` with negative control, cooler native tests, stage/dist/bootstrap checks. In game
  (2026-12-11): all eleven harness scenarios pass; the run found and fixed Hot Pursuit's stretched feed (6067
  `DrawImGui` draws at the window's content size), Pebbles never committing (cloth-solver prefix not reached;
  commits from `PhysicsFrameHook.BeforePhysics`) and War Paint's startup ERROR (boot order, not 6067). The manual
  items above are still open.
* **2026.11.25.5949** (from 5901): scene saves across 5916 system switches,
  Pebbles 5919 GPU resource moves. [Review](../../../mods/unscience/docs/plans/KSA_5949_UPGRADE.md).
* **5901**: YDSA Crew Clock, Pebbles viewport slots.
  [Review](../../../mods/unscience/docs/plans/KSA_5901_UPGRADE.md).
* **5801**: paint flags, clutter material bindings.
  [Review](../../../mods/unscience/docs/plans/KSA_5801_UPGRADE.md).
* **5707**, **5638**: see [5707](../../../mods/unscience/docs/plans/KSA_5707_UPGRADE.md),
  [5638](../../../mods/unscience/docs/plans/KSA_5638_UPGRADE.md); older builds in the mod's `docs/plans/`.
