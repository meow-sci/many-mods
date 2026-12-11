---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: Source audit of Wobbly Windows against KSA 2026.12.7.6067 (from 2026.11.25.5949) - no code fix needed, reference build moved, offline checks passed, all eight harness scenarios pass in game on Windows.
tags: [compatibility, ksa-upgrade, imgui, rendering]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:30:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review (December 11, 2026)

**Outcome: no code changes. Only `Compatibility.ReferenceGameBuild` moved to `2026.12.7.6067`. The reviewed
source contracts required no draw-data, hook-timing, menu or input changes.** The game touchpoints and the
upgrade checklist now live in the repository's KSA upgrade corpus:
[docs/upgrade-ksa/mods/wobbly-windows.md](../../../docs/upgrade-ksa/mods/wobbly-windows.md) (it replaces the
former standalone repository's `upgrade-ksa` skill).

The baseline is KSA `2026.11.25.5949`, assemblies revision `618c2a1370df423099e297b20382aa419a4b04d3`, which
agrees with the previous `ReferenceGameBuild`, [releases.md](releases.md) and the
[November 25 review](implementation-research.md#ksa-202611255949-compatibility-review-november-25-2026).
The target is KSA `2026.12.7.6067`, assemblies revision `c3f09274b83a03083d9faa7f4354efc13794267b` (the
`KSA_ASSEMBLIES_REF` in `build/ksa-game-assemblies.env`). Its `version.json` records `fromRevision: 5949` and
`toRevision: 6067`, so the changelog is contiguous with the baseline.

Byte-identical host DLLs: `Brutal.ImGui`, `Brutal.ImGui.Abstractions`, `Brutal.ImGui.Extensions`,
`Brutal.ImPlot`, `Brutal.Core`, `Brutal.Numerics`, `Brutal.Memory`, `Brutal.Strings`, `Brutal.Glfw`,
`Brutal.Vulkan`, `Brutal.Vulkan.Abstractions` and `Brutal.Render.Common`. The context, window, hook, IO,
draw-list, draw-data, command, vertex and `ImVector` bindings are therefore unchanged. Only `KSA`,
`Planet.Core` and `Planet.Render.Core` differ among the referenced assemblies. The native ImGui library is not
part of the snapshot. The identical managed binding is the only offline evidence that the native library did
not change.

| Upstream contract and mod coupling | Review result |
| --- | --- |
| `Program.PrepareImGui(double)`, `Program.DrawProgramMenusHook()`, `ImGuiBackend.Shutdown()`, `GameSettings.OnKeyAll(GlfwKeyEvent)` / the four `Mod` patches | `PrepareImGui`, `DrawProgramMenusHook` and `OnKeyAll` bodies are textually identical; `ImGuiBackend.cs` is unchanged and `OnKeyAll` is still the only overload. The shutdown call site (`ImGuiBackend.Shutdown()` after `ImPlot.DestroyContext`) is unchanged. |
| Key dispatch / `GuardTextInput` | `Program.OnKey` now inserts `(ConsoleWindow.IsOpen \|\| !KfsTextBoxWidget.IsTyping)` after `GameSettings.OnKeyAll` and `Popup.OnKeyAll` (rev 5972, kFS editor typing). `OnKeyAll` is still evaluated first, so the prefix still runs before every other key consumer and its `true` result still short-circuits dispatch. The new gate covers only the kFS editor and is a subset of the mod's broader `WantTextInput` guard. The two do not conflict. |
| `OnFrame` order / frame lifetime | Order is unchanged: `PrepareImGui` -> `OnDrawUiFrame` -> `OnDrawUiViewports` (StarMap `AfterGui`) -> `OnDrawUiThreadSafe` -> `OnDrawUiConsole` -> `ImGui.Render()` -> world update -> `Render` -> `PostRender`. The only `OnFrame` change is mission-planner job scheduling before `ImGui.Render()`. `PostRender` adds no UI consumer. |
| Draw-data consumers and contexts | `GetDrawData`, `RenderDrawData`, `ImGui.Render`, `ImGui.NewFrame`, `AddContextHook`, `AddCallback` and `CreateContext`/`SetCurrentContext` call sites are the same set in the same files (`Program`, `Loading`, `SelectSystem`, `ConfirmMods`, `UiCoverageMaskSystem`, `ImGuiBackendVulkanImpl`, `GaugeCanvas`, `ImGauge`). The new vessel reflection probe and viewport update-frequency work (rev 6016) adds KSA render viewports, not ImGui contexts or windows. |
| `ImGuiBackendVulkanImpl`, `Program.RenderGame` / visible geometry | `ImGuiBackendVulkanImpl.cs` and `ImGuiBackendGlfwImpl.cs` are unchanged. `RenderDrawData` still runs over the swapchain (or HDR UI image) after the final composite in `RenderGame` and `RenderEditor`. Upload, 16-bit indices, offsets, texture binding, callbacks and framebuffer-scale scissoring are unchanged. |
| `UiCoverageMaskSystem` / mask parity | `RecordMaskGeneration`, `UploadDrawData` and `ReplayDrawData` are unchanged and still run at the start of `RenderGame`, after `RenderPost` publication. The depth stamp now has an opaque and a translucent pipeline: `RecordDepthStamp(commandBuffer, isOpaque)` is called in both the opaque pre-pass and the new translucent pre-pass. The opaque pre-pass now renders straight into the main offscreen depth (D32S8, revs 5983-6035), and the old pre-pass to main depth copy is gone. Both stamps still sample the mask generated from the published lists, so parity is preserved. A mask mismatch would now also cull translucent vessel parts behind the UI, so a hole would show the same way as before. |
| `ConsoleStyle`, `ImGuiWindow` / eligibility (revs 5968, 6053) | `BeginWindowCore` gained a KSA-owned collapse (`ConsoleCollapse`, opted in by `ImGuiWindow._canCollapse`, only `KfsEditorWindow` today). A collapsed window keeps ImGui's `Collapsed` false and is height-constrained to the title bar with `NoResize`. The size jump resets the spring and the strip stays eligible like any small window. Rev 6053 clamps windows to the work area before `Begin` (`SetNextWindowPos(Always)` when off screen) and sets a max-size constraint, ending the grow-every-frame size churn that reset the spring every frame on windows such as Celestial Info. Title-bar buttons now use `ItemAdd`/`ButtonBehavior`; hitboxes are not the mod's concern. Flags and the 2 px main-viewport margin rule are unaffected. |
| New windows | Mission Planner and Destination Browser are `KSA.ImGuiWindow` subclasses (themed `ConsoleStyle` windows, eligible as before). The editor's Engineering window calls `ConsoleStyle.BeginWindow` with `NoMove \| NoResize`, so `Eligible` excludes it. The new Comms menus (`CommsRulesUi`) use `ImGuiHelper.BeginMenu`. None adds a custom draw callback or a coverage occluder. `GaugeCanvas` changes are context-visibility filters on components and occluders, and callback-blocked gauge families remain excluded. `CommsNetwork.AddOccluder` is a private comms helper, not UI coverage. |
| Menu bar / `WobbleRuntime.DrawMenu` | `ImGuiHelper.cs` is unchanged and all host menus still use `ImGuiHelper.BeginMenu`. `IGameViewportLifecycle` only gained `FitToMain()`, and `SetMenuBarInUse` is unchanged. The `DrawProgramMenusHook()` call site is still inside the main menu bar before `EndMenuBar`. |
| StarMap, references and distribution | StarMap hook targets (`ModLibrary.LoadAll`, `Mod.LoadSettings`, `Program.OnDrawUiFrame`/`OnDrawUiViewports`/`OnFrame`, `DrawProgramMenusHook`) exist with the same signatures. `ModLibrary.cs`/`Mod.cs` diffs are a new comms-rules collection and log line numbers. No assembly moved or split, and the `HostAssembly` set is unchanged. |

Validation host: Windows 11 x64, .NET SDK `10.0.404`, from the repository root against the sibling
`../ksa-game-assemblies/current/dll` (the checks output's `KSA.dll` is byte-identical to the 6067 snapshot):

- `dotnet build mods/wobbly-windows/WobblyWindows.slnx -c Release --no-incremental -p:RestoreLockedMode=true`:
  passed, zero warnings and errors.
- `dotnet run -c Release --no-build --project mods/wobbly-windows/tests/WobblyWindows.Checks.csproj`: all 13
  check groups passed. Native ImGui and KSA were not launched.
- `python tools/release/validate-stage.py artifacts/stage/wobbly-windows --mod-id wobbly-windows --project mods/wobbly-windows/WobblyWindows.csproj`:
  passed. The stage holds exactly `LICENSE`, `README.md`, `WobblyWindows.deps.json`, `WobblyWindows.dll` and `mod.toml`.
- `python tools/release/check-release-archive.py artifacts/stage/wobbly-windows artifacts/dist/wobbly-windows-0.1.0.zip`: passed.

**In game (harness, Windows, 2026-12-11).** `run smoke` passed 12/12. The log shows the mod loaded, using the
host BRUTAL.ImGui 1.92.2, and attached; the Mods menu entry and the Settings window open; a window drags; the
world shows no coverage-mask holes around windows; the game stopped cleanly with no validation or exception
lines. This proves patch installation, the native internal ABI and live callback timing on 6067. The wobble
deformation itself was not caught in a screenshot, and these build-specific checks were not run in that
hand pass (the scripted run below covers them):

* Diagnostics' **Identity output check** with a vessel in view: the new translucent pre-pass stamp must not
  cut holes in translucent parts around windows.
* Drag the new Mission Planner and Destinations windows and Celestial Info (rev 6053 fix); the editor's
  Engineering window is `NoMove` and must stay still.
* Collapse and expand the kFS editor window while it wobbles.
* Type in the kFS editor and in an ordinary UI text field: no game hotkeys fire, and `|` still opens the
  console when no field is focused.

**In game, scripted (harness, Windows, 2026-12-11).** All eight scenarios in `tests/game/scenarios/` passed
from a fresh launch ([game-tests.md](game-tests.md) has the numbers). These cover the build-specific checks
above:

* `identity`: Identity output publishes copies with no fallback, and the coverage mask is built from them.
  Pictures with it on and off differ only in console text. Holes cannot be seen in a screenshot, because the
  game turns the mask off for captures, so `coverageMask.builtFromPublished` is the proof. Translucent parts
  were not separately inspected on screen.
* `themed-windows`: Mission Planner (peak 54.9 px), Destinations (5.77 px; it fills the viewport less 16 px,
  so it stays eligible only within about 14 px) and the vehicle's Celestial Info window (44.88 px). The vehicle
  window's size is stable frame to frame, so the 6053 fix holds, and all three settle.
* `collapse`: the kFS editor wobbles expanded (41.68 px), collapses to a 42 px strip that still wobbles in
  small steps (5.04 px), and expands back to its exact height, with no fault.
* `typing`: the guard consumes keys in an ordinary UI text field (the Destinations registry Filter) and passes
  them while the console is open and typing. A real hotkey and `|` are still checked by hand.
* `drag`: the wobble itself, proven by numbers (peak 52.8 px at the default feel, exact settle) and by the
  mid-drag picture.

No mod change was needed. The live run changed only scenario placements (several 6067 windows open at the
viewport height less 32 px) and one setup step (releasing the bridge's button first).
