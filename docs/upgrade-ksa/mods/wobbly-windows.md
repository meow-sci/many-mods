---
type: Touchpoint Map
title: wobbly-windows game touchpoints
description: Wobbly Windows rewrites the main ImGui context's final draw data every frame through native context hooks and four Harmony patches; its riskiest seams are borrowed native draw-data lifetime and parity between the visible UI renderer and the UI coverage mask.
tags: [ksa, upgrade, wobbly-windows, ui, imgui, input, renderer, lifecycle]
resource: ../../../mods/wobbly-windows/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:30:00Z }
status: stable
---

# Summary

Wobbly Windows deforms the live geometry of floating KSA ImGui windows on the CPU. A `RenderPost` context
hook on the main ImGui context builds replacement draw lists after `ImGui.Render()` and substitutes them into
the borrowed `ImDrawData` header; the game's `UiCoverageMaskSystem` and visible `ImGuiBackendVulkanImpl`
renderer then consume that same geometry, and `NewFramePre` restores the original header before ImGui reuses
it. A missing Harmony target fails closed (`Initialization failed:` and the mod unpatches itself); a runtime
fault fails closed with `Effect disabled:` and restores the original draw data. Silent failure modes are a
native layout or ownership change in BRUTAL ImGui (memory corruption or a crash), a new draw-data consumer
that reads the frame before `RenderPost` or after restoration (wrong draw), and a coverage mask that stops
reading the published data (a rectangular hole in the world behind a wobbling window). The single riskiest
seam is `DrawPublication`: borrowed `ImDrawData` header and `CmdLists` vector lifetime across the frame.

The mod has no shaders, no Vulkan objects, no content ids, no reflection field walks, no XML and no save data
(only `settings.json` in its own folder). Renderer changes matter only when they move or change a UI
consumer.

# Fast path

```sh
# from the repository root
dotnet build mods/wobbly-windows/WobblyWindows.slnx -c Release
dotnet run -c Release --no-build --project mods/wobbly-windows/tests/WobblyWindows.Checks.csproj
python tools/release/validate-stage.py artifacts/stage/wobbly-windows --mod-id wobbly-windows --project mods/wobbly-windows/WobblyWindows.csproj
python tools/release/check-release-archive.py artifacts/stage/wobbly-windows artifacts/dist/wobbly-windows-0.1.0.zip

# what changed in the coupled host code (a byte-identical Brutal.ImGui means every ImGui binding is unchanged)
for d in Brutal.ImGui Brutal.ImGui.Abstractions Brutal.Core Brutal.Numerics Brutal.Memory; do
  cmp ../ksa-game-assemblies_prev/current/dll/$d.dll ../ksa-game-assemblies/current/dll/$d.dll && echo "same $d"; done
for f in Program ImGuiBackend ImGuiBackendVulkanImpl ImGuiBackendGlfwImpl ImGuiHelper UiCoverageMaskSystem \
         GameSettings ConsoleStyle ImGuiWindow IGameViewportLifecycle GaugeCanvas ModLibrary; do
  cmp -s ../ksa-game-assemblies_prev/current/decomp/KSA/$f.cs ../ksa-game-assemblies/current/decomp/KSA/$f.cs || echo "changed $f"; done
rg -n 'GetDrawData\(|RenderDrawData\(|AddContextHook\(|ImGui\.Render\(\)|ImGui\.NewFrame\(\)|AddCallback\(|AddOccluder\(' \
   ../ksa-game-assemblies/current/decomp/KSA   # compare call sites with the previous tree

# in game (one game at a time; nobody touches the mouse over the game window)
harness/ksa-agent --mod wobbly-windows launch --build
for s in smoke settings-window drag controls identity menu themed-windows collapse typing; do
  harness/ksa-agent --mod wobbly-windows run $s; done
harness/ksa-agent image diff <identity-off-before.png> <identity-on.png>   # identity pictures must match
harness/ksa-agent logs   # look for [wobbly-windows] lines
```

The checks (14 groups in `tests/Checks.cs`) cover binding headers, publication restore, motion, clipping and
attributes, thin themed triangles, shared-warp coverage, 16-bit segmentation, malformed data, budgets, folds,
warm-path allocations and the exclusion list's window labels. They load the managed BRUTAL bindings but launch neither native ImGui nor KSA, so
they cannot prove patch installation, native internal ABI, live hook timing or GPU mask parity.

# Touchpoints

## Lifecycle (StarMap and Harmony entry points)

All four patches are applied in `AllModsLoaded` through `AccessTools.Method`; a missing or unpatchable target
throws into the initialization catch, which disposes the runtime and unpatches the mod. There are no
optional patches, so losing the menu or input hook disables wobble entirely.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs:AllModsLoaded` | `Program.PrepareImGui(double)` (private, by string with `[typeof(double)]`) prefix -> `PrepareFrame` | reflection-string | `KSA/Program.cs` (`PrepareImGui`, `OnFrame`) | patch-install | high |
| `src/Mod.cs:AllModsLoaded` | `Program.DrawProgramMenusHook()` postfix via `shared/ModsMenu` (`ModsMenu.Install`, mod's Harmony id) -> `Menu` (empty public method called inside each menu bar; StarMap's `ModMenu` prefixes it with the Mods menu this submenu merges into; rows in `shared.md`) | harmony-postfix | `KSA/Program.cs` (menu bar drawing, `DrawProgramMenusHook` call site) | patch-install | medium |
| `src/Mod.cs:AllModsLoaded` | `ImGuiBackend.Shutdown()` prefix -> `BeforeBackendShutdown` (save settings, restore draw data, remove hooks before native teardown) | harmony-prefix | `KSA/ImGuiBackend.cs`, `KSA/Program.cs` (dispose order around `ImGuiBackend.Shutdown`) | crash | medium |
| `src/Mod.cs:AllModsLoaded`, `GuardTextInput` | `GameSettings.OnKeyAll(GlfwKeyEvent)` prefix, resolved by name with no argument filter, `ref bool __result` | harmony-prefix | `KSA/GameSettings.cs` (overloads, return contract), `KSA/Program.cs` key dispatch (`OnKey`) | patch-install | high |
| `src/Mod.cs:ImmediateLoad` | `[StarMapImmediateLoad]` with `KSA.Mod.DirectoryPath` (settings folder) | lifecycle | `KSA/Mod.cs` (`LoadSettings`), StarMap `RuntimeMod.cs` | silent-inert | low |
| `src/Mod.cs:AllModsLoaded` | `[StarMapAllModsLoaded]` (StarMap postfix on `ModLibrary.LoadAll`) | lifecycle | `KSA/ModLibrary.cs`, `KSA/Program.cs` boot sequence | silent-inert | low |
| `src/Mod.cs:AfterGui` | `[StarMapAfterGui]` (StarMap postfix on private `Program.OnDrawUiViewports(double)`); must run between `PrepareImGui` and `ImGui.Render()` | lifecycle | `KSA/Program.cs` (`OnFrame` order: `PrepareImGui` -> `OnDrawUiFrame` -> `OnDrawUiViewports` -> `ImGui.Render`) | silent-inert | medium |
| `src/Mod.cs:Unload` | `[StarMapUnload]` (restore, remove hooks, unpatch) | lifecycle | StarMap `ModsLoader.cs` | crash | low |

## UI (ImGui context hooks and frame lifetime)

Frame contract: `PrepareImGui` prefix captures the main context -> `NewFramePre` restores the previous
borrowed header -> game and StarMap UI submission -> `ImGui.Render` finalizes draw data -> `RenderPost`
builds and publishes replacement lists once per frame (`FrameCount` guard) -> `UiCoverageMaskSystem` and the
visible renderer consume them -> `PostRender` / platform windows finish -> next `NewFramePre` restores the
original header before reuse. Hooks reject foreign contexts; re-check `Detach`, `Fail` and `Dispose`
together with context switching and shutdown timing.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Runtime/WobbleRuntime.cs:PrepareMainFrame` | `ImGui.GetCurrentContext()` must be the main context when `PrepareImGui` runs (attaching to an offscreen context is wrong); first-call `Compatibility.Validate` | imgui | `KSA/Program.cs` (`PrepareImGui`: `ImGuiBackend.NewFrame`, `ImGui.NewFrame`), every `SetCurrentContext`/`CreateContext` site | wrong-draw | medium |
| `src/Runtime/WobbleRuntime.cs:PrepareMainFrame`, `Detach` | `ImGui.Internal.AddContextHook` / `RemoveContextHook`, `ImGuiContextHook`, `ImGuiContextHookCallback` (native callback signature, delegate rooted until detach), `ImGuiContextHookType.NewFramePre/RenderPost/Shutdown` | native | `Brutal.ImGuiApi/ImGui.cs`, `Brutal.ImGuiApi.Internal/ImGuiContextHook*.cs`, `Brutal.ImGuiApi.Internal/PInvoke.cs` | crash | high |
| `src/Runtime/WobbleRuntime.cs:Render` | `ImGui.GetDrawData()` read in `RenderPost`; consumers: `UiCoverageMaskSystem.RecordMaskGeneration` and `ImGuiBackendVulkanImpl.RenderDrawData` in `Program.RenderGame` / `RenderEditor`; `Loading`, `SelectSystem`, `ConfirmMods` run their own frames | lifecycle | `KSA/Program.cs` (`OnFrame`, `RenderGame`, `RenderEditor`, `PostRender`), `KSA/UiCoverageMaskSystem.cs`, `KSA/ImGuiBackendVulkanImpl.cs` | wrong-draw | high |
| `src/Runtime/WobbleRuntime.cs:Render`, `Eligible` | `ImGuiContext.Windows`, `FrameCount`, `MovingWindow`, `IO.MousePos`, `IO.DeltaTime`; `ImGuiWindow.Active`, `LastFrameActive`, `ID`, `Name`, `Pos`, `Size`, `RootWindow`, `ParentWindow`, `DrawList`, `ViewportId`, `Flags`, `Hidden`, `Collapsed`, `DockIsActive`, `DockNodeAsHost` | struct-layout | `Brutal.ImGuiApi/ImGuiContext.cs`, `Brutal.ImGuiApi.Internal/ImGuiWindow.cs` (BRUTAL internal bindings over the native struct) | crash | high |
| `src/Runtime/WobbleRuntime.cs:Eligible` | Excluded `ImGuiWindowFlags`: `NoMove`, `NoMouseInputs`, `ChildWindow`, `Popup`, `Modal`, `Tooltip`, `ChildMenu`, `DockNodeHost`; main-viewport bounds with a 2 px margin; any command with `UserCallback != 0` blocks the family; shared draw-list owners and foreign viewports block | imgui | `KSA/ConsoleStyle.cs` (`BeginWindowCore` flags, screen clamping, collapse), `KSA/ImGuiWindow.cs`, `KSA/GaugeCanvas.cs` and `KSA/ImGauge.cs` (`AddCallback`) | wrong-draw | medium |
| `src/Runtime/WobbleRuntime.Ui.cs:DrawMenuEntries` | `ImGui.MenuItem` entries of Mods > Wobbly Windows; the headers (`ImGuiHelper.BeginMenu`) and `IGameViewportLifecycle.SetMenuBarInUse(true)` are drawn by `shared/ModsMenu` | imgui | `shared/ModsMenu/ModsMenu.cs`; `docs/upgrade-ksa/mods/shared.md` (ModsMenu rows) | silent-inert | low |
| `src/Runtime/WobbleRuntime.Ui.cs:DrawSettings` | Settings window in the game's console style: `ConsoleStyle.BeginWindow` (id `WobblyWindows.Settings`, so its ImGui name is `##WobblyWindows.Settings`; pins to the main viewport, clamps to the screen, forces `NoSavedSettings`; passed `NoScrollbar \| NoScrollWithMouse`), `BeginBody`/`EndBody`, `PushWidgetStyle`/`PopWidgetStyle`, `BeginFooter`/`FooterStatus`/`FooterWarning`/`EndFooter`, `EndWindow`, `CurrentLayout` (close X rect), `TextMuted`, `Danger`, `ContentPaddingPx`, `FrameHeightPx`, `CloseButtonSizePx`, `TitlebarHorizontalPaddingPx`, `ContentAvailWidth`; `ConsoleWidgets.Segmented` (tabs, presets), `BeginRow`/`EndRow`, `Checkbox`, `SliderFloat` (with widest value text), `Button`, `Readout`, `RegionHeader`, `ItemTooltip`, `ButtonHeight` | typed-call | `KSA/ConsoleStyle.cs` (`BeginWindowCore`, `DrawCloseButton` position, `BeginBody`, footer), `KSA/ConsoleWidgets.cs`, `KSA/ConsoleLayout.cs` | compile | medium |
| `src/Mod.cs:GuardTextInput` | `Program.ConsoleWindow?.IsOpen`, `ImGui.GetIO().WantTextInput`: consume hotkeys while any UI text editor is active, keep the normal console path | typed-call | `KSA/Program.cs` (`OnKey` dispatch order: `GameSettings.OnKeyAll` -> `Popup.OnKeyAll` -> kFS typing gate -> `ConsoleWindow.OnKey`), `Brutal.ImGuiApi.Abstractions/ConsoleWindow.cs` (`IsOpen`) | silent-inert | medium |

## UI (native draw-data ownership)

BRUTAL owns native resolution and the managed/native pairing; version strings are diagnostic and the
reference build is not a runtime whitelist. Do not restore historical hash checks, hard-coded native library
loading, or a native `DebugCheckVersionAndDataLayout` probe (it may assert and cannot certify internal
window/context structures).

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/NativeBuffer.cs:View`, `src/Runtime/Compatibility.cs:ValidateBindings` | `ImVector<T>` header built by the mod as `int Size, int Capacity, T* Data` for `ImDrawVert`, `ushort`, `ImDrawCmd`, `ImDrawListPtr`; 64-bit only | struct-layout | `Brutal.ImGuiApi/ImVector.cs` | crash | high |
| `src/Rendering/OwnedDrawList.cs` | Zeroed native `ImDrawList` with only `VtxBuffer`, `IdxBuffer`, `CmdBuffer`, `Flags` filled; no native draw-list method may ever run on it. New reads by any consumer (write pointers, callback storage, shared data, splitter) make it unsafe | struct-layout | `Brutal.ImGuiApi/ImDrawList.cs`, `KSA/ImGuiBackendVulkanImpl.cs` (`RenderDrawData`), `KSA/UiCoverageMaskSystem.cs` (`UploadDrawData`, `ReplayDrawData`) | crash | high |
| `src/Rendering/DrawPublication.cs` | Borrows `ImDrawData*`: swaps `CmdLists`, `CmdListsCount`, `TotalVtxCount`, `TotalIdxCount`; restore-before-free on next frame, failure, detach and shutdown; never clears, frees or resizes a borrowed vector through its original header | native | `Brutal.ImGuiApi/ImDrawData.cs`, `Brutal.ImGuiApi/ImDrawListPtr.cs` | crash | high |
| `src/Rendering/GeometryProcessor.cs:Build`, `ClipVertex` | Triangle-only commands, `ushort` indices, additive `IdxOffset`/`VtxOffset`, `ImDrawVert` `pos`/`uv`/`col` (low byte = R), command-local 16-bit chunks, logical-space `ClipRect`/`DisplayPos`/`DisplaySize`, copied texture reference | struct-layout | `Brutal.ImGuiApi/ImDrawVert.cs`, `Brutal.ImGuiApi/ImDrawCmd.cs`, `KSA/ImGuiBackendVulkanImpl.cs` (index type, scissor scaling) | wrong-draw | high |
| `src/Runtime/Compatibility.cs:ValidateRenderer` | `ImGuiBackendFlags.RendererHasVtxOffset` required (fails closed otherwise); `FramebufferScale` drives tessellation and must match renderer scissor scaling | imgui | `KSA/ImGuiBackendVulkanImpl.cs`, `Brutal.ImGuiApi/ImGuiBackendFlags.cs` | silent-inert | medium |

## Renderer (UI consumers only)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/DrawPublication.cs` (published geometry) | `UiCoverageMaskSystem.RecordMaskGeneration` reads `GetDrawData()` (`TotalVtxCount`, `DisplaySize`, `FramebufferScale`, every list) at the start of `RenderGame`; `RecordDepthStamp` stamps the mask into the opaque pre-pass (main offscreen depth since 6035) and, since 6067, the translucent pre-pass. A mask built from different geometry than the visible UI leaves a hole in the world | pipeline-format | `KSA/UiCoverageMaskSystem.cs`, `KSA/PrePassRenderer.cs`, `KSA/Program.cs` (`RenderGame`) | wrong-draw | high |
| `src/Rendering/DrawPublication.cs` (published geometry) | `ImGuiBackendVulkanImpl.RenderDrawData(CommandBuffer)` over the swapchain / HDR UI image after the final composite; dynamic rendering, `RenderState.ColorFormat`/`DepthFormat` plumbing is irrelevant unless it moves the UI draw or changes what it reads | pipeline-format | `KSA/ImGuiBackendVulkanImpl.cs`, `KSA/Program.cs` (`RenderGame`, `RenderEditor`) | wrong-draw | medium |
| `src/Runtime/WobbleRuntime.cs:Render` (callback blocking) | `GaugeCanvas` (custom `AddCallback` plus explicit `UiCoverageMaskSystem.AddOccluder` rectangles) and `ImGauge` callbacks: such window families are excluded. A new explicit coverage registration on an otherwise ordinary window needs the same review | imgui | `KSA/GaugeCanvas.cs`, `KSA/ImGauge.cs`, `KSA/UiCoverageMaskSystem.cs:AddOccluder` | wrong-draw | medium |

## Harness (bridge commands and scenarios)

Test-only touchpoints: the `wobble.*` commands (`src/Runtime/AgentCommands.cs`, `WobbleRuntime.Agent.cs`, listed
in `mods/wobbly-windows/docs/game-tests.md`) run at the bridge's simulation point, before `PrepareImGui`, so
outside the ImGui frame. A break here fails a scenario, never a player's game, except the counters, which sit on
the per-frame path and must stay allocation-free.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `WobblyWindows.csproj`, `tests/WobblyWindows.Checks.csproj` | `harness/sdk/AgentHooks.props` (source-shared `[AgentCommand]`, no payload change) | typed-call | `harness/sdk/` | compile | low |
| `src/Mod.cs:PatchStatus` | `Harmony.GetPatchInfo(method).Owners` for the four patched methods (`wobble.state.patches`) | typed-call | Harmony API | silent-inert | low |
| `src/Runtime/AgentCommands.cs:KeyGuard` | Direct call of `GameSettings.OnKeyAll(new GlfwKeyEvent(Program.GetWindow(), GlfwKeyAction.Release, GlfwKey.F25, default))`, F25 assumed unbound | typed-call | `KSA/GameSettings.cs` (`OnKeyAll`, default bindings), `RenderCore.Input` / `Brutal.Glfw` (`GlfwKeyEvent`) | silent-inert | low |
| `src/Runtime/WobbleRuntime.Agent.cs:AgentState` | `Program.Instance.UiCoverageMask.ActiveThisFrame` (false during any screenshot capture), `GameSettings.UiPixelCulling()` | typed-call | `KSA/UiCoverageMaskSystem.cs` (`RecordMaskGeneration`), `KSA/Program.cs` (`IsScreenshotCaptureActive`) | silent-inert | medium |
| `src/Runtime/WobbleRuntime.Agent.cs:ApplyAgentPlacement` | `ImGui.Internal.SetWindowPos(ImGuiWindowPtr, float2, ImGuiCond.Always)` from `AfterGui` (inside the frame) | imgui | `Brutal.ImGuiApi.Internal/` | compile | low |
| `src/Runtime/WobbleRuntime.Ui.cs:DrawSettings` (`Strip`, `Track`), `WobbleRuntime.Agent.cs:SettingsUi` | `settingsUi.items` centres: each `Segmented` segment computed as an equal share of `ConsoleStyle.ContentAvailWidth()` by `FrameHeightPx` from the cursor before the call (the game's own split); `ImGui.GetItemRectMin/Max` after `ConsoleWidgets.Checkbox` (its last item is the toggle's invisible button) and `Button`; the close X from `CurrentLayout` title strip less `TitlebarHorizontalPaddingPx` and `CloseButtonSizePx` | imgui | `KSA/ConsoleWidgets.cs` (`Segmented`, `Checkbox`), `KSA/ConsoleStyle.cs` (`BeginWindowCore` close button) | silent-inert | low |
| `src/Runtime/WobbleRuntime.Ui.cs:DrawMenuEntries` (`IsMainMenuBar`, `ItemRect`), `WobbleRuntime.Agent.cs:AgentState` | `ImGui.GetItemRectMin/Max` after each `MenuItem` (main bar only, `ModsMenu.OpenFrame`); the Mods and Wobbly Windows header rects from `ModsMenu.ModsHeader`/`ModHeader`; `ImGui.GetMainViewport().Pos` as the `ui.pointer` origin | imgui | `KSA/ImGuiHelper.cs` (`BeginMenu`) | silent-inert | low |
| `tests/game/scenarios/themed-windows.json` | `reflect.call KSA.VehicleMissionPlannerWindow.Open/Close`, `KSA.DestinationBrowserWindow.Toggle` and `reflect.get ...IsOpen`, `KSA.Program.ControlledVehicle.OpenWindow/ToggleWindow`; window names `VehicleMissionPlannerWindow`, `DestinationBrowserWindow`, `<vehicle id>Celestial`. Sizes assumed: Destinations fills the viewport less 16 px; the vehicle info window is held at the viewport height less 32 px (both placed at y 16) | reflection-string | `KSA/VehicleMissionPlannerWindow.cs`, `KSA/DestinationBrowserWindow.cs`, `KSA/Astronomical.cs` (`DrawCelestialWindow`, `OpenWindow`), `KSA/ConsoleStyle.cs` (`ConstrainNextWindowToScreen`), `KSA/ImGuiWindow.cs` (window naming) | silent-inert | medium |
| `tests/game/scenarios/collapse.json` | `reflect.call KSA.Kfs.KfsIntegration.ShowEditor/ToggleEditor`; window name `KfsEditorWindow`, held at the viewport height less 32 px; title double-click collapses (`ConsoleCollapse`) to a 42 px strip | reflection-string | `KSA.Kfs/KfsIntegration.cs`, `KSA.Kfs/KfsEditorWindow.cs`, `KSA/ConsoleStyle.cs` (`BeginWindowCore` collapse) | silent-inert | medium |
| `tests/game/scenarios/typing.json` | `reflect.call KSA.Program.ConsoleWindow.Show/Hide`; `reflect.set/get KSA.DestinationRegistryWindow.ShowWindow` and `_filter`, window name `Destinations`, its Filter box at (138, 77) from the window's corner at default interface scale | reflection-string | `Brutal.ImGuiApi.Abstractions/ConsoleWindow.cs`, `KSA/DestinationRegistryWindow.cs` (`Draw`, `DrawRegistry`), `KSA/Program.cs` | silent-inert | low |
| every scenario (setup) | `reflect.set KSA.GameSettings.Current.Interface.AutoHideMenuBar false`, `KSA.GameSettings.Current.Graphics.UiPixelCulling true` | reflection-string | `KSA/GameSettings.cs` | silent-inert | low |

## Build references

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `WobblyWindows.csproj`, `tests/WobblyWindows.Checks.csproj` | `HostAssembly`: `KSA`, `Brutal.Core`, `Brutal.Numerics`, `Brutal.Memory`, `Brutal.Strings`, `Brutal.ImGui`, `Brutal.ImGui.Abstractions`, `Brutal.Glfw`, `Brutal.Vulkan`, `Brutal.Vulkan.Abstractions`, `Brutal.Render.Common`, `Planet.Core`, `Planet.Render.Core`; `UseStarMapApi`, `UseHarmony` (compile-only) | typed-call | `current/dll/` (assembly splits or moves) | compile | low |

# Watch signals

Open this map when the changelog or diff shows any of:

* `Brutal.ImGui*.dll` not byte-identical (ImGui upgrade, binding regeneration, internal struct changes). This
  is the single most important signal; the native library is not in the snapshot, so a managed change is the
  only offline evidence of a native change.
* Changelog words: ImGui, UI, window, menu, menu bar, docking, viewport (ImGui or camera windows), font,
  interface scale, DPI, HDR, present, swapchain, console, keyboard shortcuts, text input, UI pixel culling,
  coverage mask, pre-pass (because the coverage stamp lives there), shutdown.
* Changed files: `KSA/Program.cs` (`PrepareImGui`, `OnFrame`, `RenderGame`, `RenderEditor`, `PostRender`,
  key dispatch), `KSA/ImGuiBackend*.cs`, `KSA/UiCoverageMaskSystem.cs`, `KSA/PrePassRenderer.cs`,
  `KSA/ConsoleStyle.cs`, `KSA/ImGuiWindow.cs`, `KSA/ImGuiHelper.cs`, `KSA/GameSettings.cs` (`OnKeyAll`),
  `KSA/IGameViewportLifecycle.cs`, `KSA/GaugeCanvas.cs`, `KSA/ImGauge.cs`, anything under
  `Brutal.ImGuiApi*/`.
* New call sites of `GetDrawData`, `RenderDrawData`, `AddContextHook`, `ImGui.Render`, `ImGui.NewFrame`,
  `CreateContext`/`SetCurrentContext`, `AddCallback`, `AddOccluder`.
* Changes limited to vehicles, orbital physics, terrain or world shaders need no deep inspection here.

# In-game acceptance

Every item names the scenario in `mods/wobbly-windows/tests/game/scenarios/` that covers it
([game-tests.md](../../../mods/wobbly-windows/docs/game-tests.md)); items marked *by hand* are not scriptable yet.

* **smoke**: attached, all four patches installed, no fault, reference build, menu drawn. Log (`ksa-agent logs`):
  `[wobbly-windows] Loaded.`, then `Attached to the main ImGui context. Native mouse hitboxes are
  unchanged.` and `Using host BRUTAL.ImGui / Dear ImGui <version> ...`. No `Initialization failed:` or
  `Effect disabled:`; no Vulkan validation errors.
* **menu**: Mods > Wobbly Windows (in StarMap's Mods menu) opens and stays on the bar's viewport; Settings opens and
  closes the settings window; Enabled turns the effect off and on. The reference build
  (`Reference game build: 2026.12.7.6067` in Diagnostics) is asserted by **smoke**.
* **identity**: the **Identity output check** in Diagnostics publishes identity copies with no fallback, and the
  coverage mask is built from them (`coverageMask.builtFromPublished`). Its pictures, taken with the vessel in
  view, must match under `ksa-agent image diff` (`identity-on` against `identity-off-after`). A screenshot turns the mask off, so world holes behind windows
  can only be seen on screen (*by hand*) or in a video.
* **settings-window**: the console-style settings window draws (`settingsUi.frames`), is eligible and not
  blocked, and its controls work through clicks at the centres the mod reports: SUBTLE preset, the Wobble toggle
  (mode `disabled` and back), the WINDOWS and DIAGNOSTICS tabs, Identity Output, Reset Preferences (PLAYFUL) and
  the title strip's X. Its pictures (one per tab) are the check on the console look.
* **drag**: the settings window (a console-style window since 2026-12-11) wobbles while dragged (`peak` over 2 px, mode `wobbling`, mask built from the
  published lists) and settles exactly where it was dropped, at the default (Playful), Subtle and Classic feel.
* **themed-windows**: Mission Planner, Destinations and the vehicle's Celestial Info window (`AlwaysAutoResize`,
  with its size stable per the 6053 fix) are eligible, wobble and settle, and no fallback is counted. The
  editor's Engineering window is `NoMove` and excluded by code. Flight Plan, Resources and Ground Track, and the
  look of bezels, children and tables in the mid-drag pictures, are checked *by hand*.
* **collapse**: the kFS editor (KSA's own collapse, not ImGui's) wobbles expanded, collapses and expands on a
  title double-click with its exact height restored and no fault, and the collapsed 42 px strip wobbles when
  dragged in steps under 0.6 x its height. ImGui's
  `Collapsed` stays false, so the size jump resets the spring. Collapsing *during* a wobble is checked *by hand*.
* **controls**: effect off (nothing published), per-window exclusion, the screen edge (not eligible), and pause
  (still wobbles). *By hand*: resize, close and reopen during a wobble, docking, popups and tooltips, UI scale
  changes, gauges and other callback windows staying still.
* **typing**: the patched `OnKeyAll` passes keys through at rest and with the console open and typing, and
  consumes them while an ordinary UI text field (the Destinations registry's Filter) is active; typed text
  reaches the field. `ui.keys` feeds ImGui only, so a hotkey that did not fire and `|` opening the console are
  checked *by hand*.
* After the scenarios, `ksa-agent stop` (`game.quit`), then `logs`: quitting gives no crash, no
  `Shutdown cleanup failed` and no stale-pointer error at `ImGuiBackend.Shutdown`.

# Upgrade history

* **2026.12.16.6121** (from 2026.12.7.6067, [build record](../builds/2026.12.16.6121.md)): no break, no code fix; only
  `ReferenceGameBuild` and `smoke` moved. `Brutal.ImGui*` byte-identical; `ImGuiBackend*`, `ImGuiHelper`, `ImGuiWindow`,
  `UiCoverageMaskSystem`, `PrePassRenderer` and `IGameViewportLifecycle` unchanged; `PrepareImGui`,
  `DrawProgramMenusHook`, `OnKeyAll` and the draw-data consumers unchanged. `GaugeCanvas` only changed how it matches
  contexts (6073), the Mission Planner gained a Comms line and the vehicle window rows inside its closed Comms node.
  Verified on Windows: Release build, the game-free checks, stage validation, and all nine scenarios at the `low`
  profile (smoke 35, settings-window 102, drag 134, controls 138, identity 44, menu 98, themed-windows 153, collapse
  150, typing 56 steps). Identity on against off differs less (0.37% of pixels) than two pictures with it off (0.62%:
  the HUD and the Earth move). Log clean: host Dear ImGui 1.92.2, attached, no error or exception lines.
* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md)): no break, no code
  fix. `Brutal.ImGui*`, `ImGuiBackend*`, `ImGuiHelper` byte-identical or unchanged; `PrepareImGui`,
  `DrawProgramMenusHook`, `OnKeyAll` bodies unchanged; draw-data consumer set unchanged. Semantic changes
  reviewed: key dispatch gained a kFS typing gate after `OnKeyAll` (5972); `ConsoleStyle.BeginWindowCore`
  gained KSA-owned collapse (`ConsoleCollapse`, 5968) and pre-`Begin` screen clamping with a size constraint
  (6053, which stops the grow-every-frame size churn that used to reset the spring every frame); coverage
  depth stamp split into opaque and translucent pre-pass pipelines with the opaque pre-pass now on the main
  D32S8 depth (5983-6035); `IGameViewportLifecycle.FitToMain` added. Moved `ReferenceGameBuild` to 6067.
  Verified: Release build, 13 check groups, stage and archive validation. In game (harness, Windows): smoke
  12/12, `Loaded` / host BRUTAL.ImGui 1.92.2 / `Attached` in the log, menu and Settings window open, window
  drag works, no coverage-mask holes. Then all eight harness scenarios passed from a fresh launch (785 steps:
  smoke 35, drag 134, controls 138, identity 44, menu 77, themed-windows 153, collapse 150, typing 56), with
  `drag`, `controls` and `menu` passing again at 960x540. Measured wobble peaks: settings window 52.8 px at
  the default feel, Mission Planner 54.9, Destinations 5.77 (it can move only ~14 px while eligible), vehicle
  info 44.88, kFS editor 41.68 expanded and 5.04 collapsed. All settle to 0 with no fallback frame. Identity
  output pictures match apart from console text. The log is clean through quit. The mid-drag pictures show the
  deformation.
* **2026.11.25.5949** (from 5901): no code changes; coverage stamp pipeline `Greater` compare and two blend
  attachments; star-system swap does not touch the ImGui context. Verified build and checks on macOS ARM64.
* **2026.11.16.5901** (from 5801): mechanical fix: the top-level menu moved to `ImGuiHelper.BeginMenu`; host UI
  and mask moved to Vulkan dynamic rendering with no draw-data contract change.
* **2026.11.10.5801** (from 5707): compatibility metadata only. Older history: `mods/wobbly-windows/docs/implementation-research.md`.
