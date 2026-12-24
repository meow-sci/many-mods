---
type: Touchpoint Map
title: purrtty game touchpoints
description: purrTTY gates KSA's keyboard and mouse dispatch while a terminal has focus, draws terminal grids into KSA's ImGui pass and into the scene's offscreen colour+depth after translucency or before gizmos, captures the game console and ships a Flat Terminal part; its riskiest seam is the in-world scene draw (pass order, attachment formats, viewport types).
tags: [ksa, upgrade, purrtty, input, ui, imgui, renderer, parts, content, lifecycle, profiler]
resource: ../../../mods/purrtty/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:20:00Z }
status: stable
---

# Summary

purrTTY is an in-game terminal emulator (libghostty-vt engine, TerminalKit text renderer). It touches the game
in five places: ten Harmony patches (three required input gates, seven optional), the KSA ImGui backend (grid
draws in an ImGui draw-list callback that reads the backend's published `RenderState`), the scene renderer (in-world
panels recorded into a viewport's offscreen colour+depth in a dynamic-rendering scope of their own), game state
reads (vehicles, parts, camera, cursor ray, tone mapping, profiler) and content (the Flat Terminal part, its
`purrTTY_Screen_SubPart` contract and a status-light patch). Every patch is applied independently and a failure is
logged and swallowed (`purrTTY: REQUIRED|optional Harmony patch '<Type>' failed to apply`), so a drifted target
goes inert, it does not crash. An in-world draw exception is logged once and disables the in-world feature
(`purrTTY in-world quad draw failed`). Silent failure modes are render semantics the compiler cannot see: pass
order, attachment formats or sample counts, a new viewport type that runs the hooked pass, and input dispatch
order. The single riskiest seam is `RenderTranslucencyPassPatch.RecordPanels` (offscreen target formats, tracked
barrier state, and which viewports run `RenderTranslucencyPass` / `GizmoPass.Run`).

The emulator, PTY layer, TerminalKit text pipeline and native libs (libghostty-vt, fontstack) are pinned
independently and do not move with KSA. Tests (`dotnet test`) exercise that half; they touch almost none of the
game coupling.

# Fast path

```sh
# from the repository root (Windows: python, not python3)
dotnet build mods/purrtty/purrTTY.slnx -c Release                 # also stages artifacts/stage/purrTTY
dotnet test  mods/purrtty/purrTTY.slnx -c Release --no-build      # 553 tests, quiet; 16 Unix-only skips on Windows
python tools/release/validate-stage.py artifacts/stage/purrTTY --mod-id purrTTY --project mods/purrtty/purrTTY.GameMod.csproj

# which binaries moved (purrTTY references KSA, Planet.*, Brutal.*; a byte-identical Brutal.ImGui means the
# ImGui bindings, ConsoleWindow.Print and GlfwKeyEvent did not move)
for f in ../ksa-game-assemblies_prev/current/dll/*.dll; do b=$(basename $f); cmp -s $f ../ksa-game-assemblies/current/dll/$b || echo "changed $b"; done

# the coupled game files
for f in Program GameSettings SuperMeshRenderSystem GizmoPass PartTreeRenderData ViewportType ViewportEx Camera \
         Part Vehicle PartTree Cursor ImGuiBackendVulkanImpl ImGuiHelper IGameViewportLifecycle Profiler CpuProfiler \
         PowerConsumer MeshAtlasFileReference UiCoverageMaskSystem; do
  cmp -s ../ksa-game-assemblies_prev/current/decomp/KSA/$f.cs ../ksa-game-assemblies/current/decomp/KSA/$f.cs || echo "changed $f"; done
cmp -s ../ksa-game-assemblies_prev/current/decomp/KSA.Rendering/RenderTarget.cs ../ksa-game-assemblies/current/decomp/KSA.Rendering/RenderTarget.cs || echo "changed RenderTarget"
rg -n "RenderTranslucencyPass\(|GizmoPass\.Run\(|ViewportType\.|new Renderer\(" ../ksa-game-assemblies/current/decomp/KSA/Program.cs
```

**Offline Harmony probe** (catches target, overload and argument-name drift the compiler cannot): a throwaway
`net10.0` console app outside the repository with `Lib.Harmony` 2.4.2 registers an
`AssemblyLoadContext.Default.Resolving` probe (mod `bin/Release/net10.0`, then `ksa-game-assemblies/current/dll`)
*before* any method that mentions KSA types is JIT-compiled (keep that body in a `NoInlining` method), loads
`purrTTY.GameMod.dll`, reads `Patcher.s_requiredPatches` + `s_optionalPatches` by reflection and runs
`harmony.CreateClassProcessor(type).Patch()` on each, exactly as `Patcher.ApplyPatch` does. Report targets with
`harmony.GetPatchedMethods()` + `Harmony.GetPatchInfo` (`Patch()` returns the replacement methods, whose
`DeclaringType` is null). Expect 10 classes, 0 failed, 10 distinct targets. `KSA.dll` is IL-only but flagged x64:
on an arm64 host copy the dll folder to scratch and set the copy's COFF `Machine` to `0xAA64` (never touch the
snapshot).

Reading the diff: diff from the last build purrTTY was validated on (this map's `verified_build`), not
whatever the `_prev` folder holds, and never conclude "nothing moved" from a short `commits[]` (the 5402
snapshot listed only rev 5401 after a 5348 baseline). A decomp hunk inside a byte-identical DLL is decompiler or
host noise (5901: `LogLevel` casts in `ConsoleWindow.cs`); naming-only hunks can flood a real diff (5949: rev
5904 made `SetDebugName` a runtime call, so dozens of renderers gained labels). Diff the members a row names.

Severity when a row breaks: **critical** for the required keyboard gates (`Patch01`, `Patch03`) or a reordered
key chain (every player's typing leaks); **high** for the in-world render rows and the ImGui `RenderState`
(panels vanish, misdraw or raise validation errors); **medium** for `Patch04` (only player-bound mouse
buttons leak; no default binds one), the optional patches and content ids (a feature degrades, the mod stays
usable); **low** for build references and the null-tolerant `KeySuper` probe.

```sh
# in game (one game at a time)
harness/ksa-agent --mod purrtty launch --build
harness/ksa-agent --mod purrtty run smoke
harness/ksa-agent --mod purrtty run terminal      # ~10 s
harness/ksa-agent --mod purrtty run world         # ~15 s, the in-world scene draw
harness/ksa-agent --mod purrtty run kitty         # ~2 min, window + in-world images, GPU memory returns to zero
harness/ksa-agent --mod purrtty run profiler      # ~30 s
harness/ksa-agent logs                            # grep: "Harmony patch", "in-world", "Validation"
```

# Touchpoints

## Input (keyboard and mouse gates)

KSA's key chain (`Program.OnKey`, 6067): `GameSettings.OnKeyAll` -> `Popup.OnKeyAll` ->
`(ConsoleWindow.IsOpen || !KfsTextBoxWidget.IsTyping)` (new in 5972) -> `ConsoleWindow.OnKey` ->
`!ConsoleWindow.IsOpen` -> `PartPicking.OnKey` (5901) -> `!WantCaptureKeyboard` -> private `DispatchKeyEvent`.
Mouse: `Program.OnMouseButton` -> `Popup.OnMouseAll` -> ImGui `WantCaptureMouse` -> `PartPicking.OnMouseButton`
-> (`Input.MouseBound(button)`) `DispatchKeyEvent(new GlfwKeyEvent(...))`, bypassing `OnKey` and `OnKeyAll`.
Release-arm toggles (`ToggleFps`, `ToggleUi`, ...) fire on `Release` inside `DispatchKeyEvent`.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/purrTTY.GameMod/Patcher.cs:Patch01.Prefix1` (required) | `Program.OnKey(GlfwWindow, GlfwKey, int, GlfwKeyAction, GlfwModifier)` prefix, binds args by name; held-key model `s_gameHeldKeys` (forward a release only for a press the game saw) | harmony-prefix | `KSA/Program.cs` (`OnKey`, `DispatchKeyEvent` switch arms) | patch-install; silent-inert (typing leaks into game controls, toggles leak on release) | high |
| `src/purrTTY.GameMod/Patcher.cs:Patch03_HotkeyGuard` (required) | `GameSettings.OnKeyAll(GlfwKeyEvent)` prefix, `ref bool __result = true` while `ImGui.GetIO().WantTextInput` or an in-world panel has focus; exempts an open `Program.ConsoleWindow` (null-guarded) | harmony-prefix | `KSA/GameSettings.cs` (`OnKeyAll` overloads and return contract), `KSA/Program.cs` (`OnKey` order) | patch-install; silent-inert (typing in mod text fields fires hotkeys) | high |
| `src/purrTTY.GameMod/Patcher.cs:Patch04_MouseBindingGate` (required) | private `Program.DispatchKeyEvent(in GlfwKeyEvent)` by string name, taken by value; `GlfwKeyEvent.IsMouse/Button/Action`; `__result = false` = not handled so `OnMouseButton` falls through; swallowed-press model `s_swallowedButtons` | reflection-string | `KSA/Program.cs` (`DispatchKeyEvent`, `OnMouseButton`), `RenderCore.Input/GlfwKeyEvent.cs` (KSA.dll) | patch-install; silent-inert (player-bound mouse buttons fire game actions) | high |
| `src/purrTTY.GameMod/Patcher.cs:Patch01.TerminalOwnsKeyboard` | Any new caller of `DispatchKeyEvent` or new action dispatcher that bypasses `OnKey` (how mouse bindings arrived in 5482) | lifecycle | `rg -n "DispatchKeyEvent\(\|Input\.Matches\(" KSA/` | silent-inert | high |
| `src/purrTTY.GameMod/ToggleHotkeyBinding.cs:MatchesPress` | `ImGui.IsKeyPressed(repeat:false)` gated by `io.WantTextInput` (covers the kFS editor, an ImGui `InputTextMultiline`) | imgui | `KSA.Kfs/KfsTextBoxWidget.cs` | silent-inert | low |
| `src/purrTTY.GameMod/ToggleHotkeyBinding.cs:KeySuperProperty` | `typeof(ImGuiIOPtr).GetProperty("KeySuper")`, null-tolerant | reflection-string | `Brutal.ImGuiApi/ImGuiIOPtr` (Brutal.ImGui.dll) | silent-inert (Super modifier ignored) | high |
| `src/purrTTY.Display/Ghostty/TerminalWindow.Input.cs`, `TerminalInputEncoder` | ImGui IO: character queue, key states, `KeyCtrl`/`KeySuper` swap on macOS (`ConfigMacOSXBehaviors`), `WantTextInput` | imgui | `Brutal.ImGuiApi/` | silent-inert (wrong characters sent to the shell) | low |

## UI (menu, ImGui backend, console)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/purrTTY.GameMod/Patcher.cs:InstallMenu` (optional) | `Program.DrawProgramMenusHook()` postfix via `shared/ModsMenu` (`ModsMenu.Install(harmony, "purrTTY", TerminalMenus.DrawMenuContent)`): Mods > purrTTY inside StarMap's Mods menu, always (no ModMenu probe, no top-level menu); the headers, `ImGuiHelper.BeginMenu` and `SetMenuBarInUse` live in the module, rows in `shared.md` | harmony-postfix | `KSA/Program.cs` (`DrawMenuBar`, hook call site), `shared/ModsMenu/ModsMenu.cs` | patch-install; silent-inert (no menu; the hotkey still works) | medium |
| `src/purrTTY.GameMod/TerminalMenus.cs` | `ImGuiHelper.BeginMenu` for the New Tab / New Window / Window / WSL2 submenus (pins popup to the bar's viewport, caps height) | typed-call | `KSA/ImGuiHelper.cs` | compile | low |
| `src/purrTTY.GameMod/UI/ConsoleDialog.cs`, `UI/ConsoleForms.cs`, `UI/ThemeDialog.cs`, `Layouts/UI/LayoutManagerUI.cs`, `InWorld/UI/InWorldManagerUI*.cs` | Dialogs in the game's console style: `ConsoleStyle.BeginWindow` (with and without a context tag; ImGui names `##purrTTY.Theme`, `##purrTTY.Layouts`, `##purrTTY.InWorld`, `##purrTTY.InWorld.Configure.<n>`, `##purrTTY.ScreenTerminal`; signatures MSC-PTH, MSC-PLY, MSC-PIW, MSC-PCF, MSC-PSC; size and condition from `shared/ConsoleUi` `ConsoleWindowFit`), `BeginBody`/`EndBody`, `PushWidgetStyle`/`PopWidgetStyle`, footer, `ConsoleWidgets.Segmented` tabs, `BeginComboControl` with an `ImGui.InputText` filter inside the popup (`ConsoleForms.FilterCombo`); control points from `ConsoleUi.LastControl` and `GetMainViewport().Pos` for `purrtty.dialogs` | imgui | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs`, `shared/ConsoleUi` rows in `shared.md` | compile; wrong-draw | low |
| `src/purrTTY.GameMod/TerminalMod.cs:RenderToggleHotkeyModal` | Toggle Hot Key modal: `ConsoleStyle.BeginModal("purrtty-hotkey", ..., "MSC-PHK", size)` every frame with a size from `ConsoleStyle.TitlebarHeight` + `FooterHeight` + the body measured last frame, `ImGui.CloseCurrentPopup` + `EndModal`, `FooterRightAlign` + `ConsoleWidgets.ButtonWidth`, `ConsoleWidgets.RegionHeader` | imgui | `KSA/ConsoleStyle.cs` (`BeginModal`, `EndModal`, metrics) | compile; wrong-draw (clipped or scrolling modal) | low |
| `src/purrTTY.GameMod/Patches/ConsoleWindowPrintPatch.cs` (optional) | `ConsoleWindow.Print(ReadOnlySpan<char>, ImColor8, int)` postfix, explicit overload array (Brutal sink; older Brutal used `Print(string, uint, int, ConsoleLineType)`); every string/char console print must funnel through it | harmony-postfix | `Brutal.ImGuiApi.Abstractions/ConsoleWindow.cs` (Brutal.ImGui.Abstractions.dll) | patch-install; silent-inert (Game Console shell shows no output) | high |
| `src/purrTTY.CustomShells/GameConsoleShell.cs` | `Program.ConsoleWindow` (null early) and `Program.TerminalInterface.Execute(string)` (`=> ConsoleWindow.Terminal`) | typed-call | `KSA/Program.cs`, `Brutal.ImGuiApi.Abstractions/TerminalInterface.cs` | silent-inert | medium |
| `src/purrTTY.Display/Rendering/TerminalGpu.cs:ResolveKsaImGui`, `libs/TerminalKit/src/TerminalKit.Brutal/ImGuiGridBridge.cs` | `ImGui.GetPlatformIO().Renderer_RenderState` cast to `ImGuiBackendVulkanImpl.RenderState*` (`CommandBuffer`, `ColorFormat`, `DepthFormat`, `Pipeline`, `PipelineLayout`, `SampleCount`, `ClipOffset`, `ClipScale`, `FramebufferSize`); valid only during `RenderDrawData`; the backend re-runs `SetupRenderState` after each callback | struct-layout | `KSA/ImGuiBackendVulkanImpl.cs` (`RenderState`, `RenderDrawData`) | crash; wrong-draw | high |
| same | KSA's UI scope: `Program.RenderGame` opens a colour-only `BeginRendering` over the swapchain or `HdrUiImageView` for `ImGuiBackend.Vulkan.RenderDrawData`; `RenderState.DepthFormat` is left `Undefined`; grid pipelines are built per `GridDrawTarget(ColorFormat, DepthFormat, Samples, Screen)` with no stencil | pipeline-format | `KSA/Program.cs` (UI scope after `RenderFinalComposite`), `KSA/ImGuiBackendVulkanImpl.cs` | validation-error if the UI scope gains depth/stencil | high |
| `libs/TerminalKit/src/TerminalKit.Brutal/ImageTextureStore.cs`, `src/purrTTY.Display/Rendering/TerminalGpu.cs` | Kitty image textures: own `VkImage`/view/VMA, uploads recorded on `Renderer.Graphics`; `Renderer.Device/Allocator/MaxFramesInFlight/FrameCount` | typed-call | `Brutal.VulkanApi.Abstractions/Renderer*`, `KSA/Program.cs` (`GetRenderer`) | compile; wrong-draw | low |
| `UiCoverageMaskSystem` (no purrTTY code) | KSA stamps opaque UI into the scene depth to skip world shading behind it; draw commands with `UserCallback != 0` (purrTTY's grid) are not stamped, so the world behind a terminal window still renders (needed for window transparency) | lifecycle | `KSA/UiCoverageMaskSystem.cs` (`RecordMaskGeneration`, `UserCallback` test) | wrong-draw (holes behind transparent windows) | medium |

## Renderer (in-world panels)

Draw path: `RecordPanels` barriers the viewport's `OffscreenTarget.ColorAttachment`/`DepthAttachment` (the MSAA
images when multisampled) with `ImageBarrierInfo.Presets.ColorAttachmentReadWrite` /
`DepthStencilAttachmentReadWrite` (tracked `RenderImage` state; the declared state must include the writes, gotcha
32), opens `BeginRendering` with one colour and a depth attachment (`LoadOp.Load`, `StoreOp.Store`, no stencil
attachment), updates the scene output LUT (`KsaSceneOutput`) and calls `InWorldTerminalManager.RecordDrawAll` with
`colorImage.Format`, `depthImage.Format`, `offscreenTarget.Samples`. TerminalKit caches one pipeline per
`GridDrawTarget` (`VkPipelineRenderingCreateInfo`: 1 colour, depth = the target's, stencil `Undefined`;
premultiplied blend `One, OneMinusSrcAlpha`; reverse-Z `GreaterOrEqual`, no depth write).

Main flight pass order (6067, `Program.RenderGame`): pre-passes and deferred `PbrMaterialRenderer` -> opaque
`RenderMainPass` -> ocean -> atmosphere/clouds (compute, rederive colour from depth) -> volumetric exhausts ->
transparency MSAA resolve -> `PartModelGlass` -> **`RenderTranslucencyPass`** -> translucent particles -> resolve ->
underwater -> sun bloom -> overall bloom -> `PartSelectedRenderer` -> `SingleToMultisamplePass` -> orbit lines ->
**`GizmoPass.Run`** -> resolve -> grid / radiation belts / comms reach -> gauges -> final composite.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/purrTTY.GameMod/InWorld/Patches/GizmoPassPatch.cs` (optional) | `GizmoPass.Run(CommandBuffer, IViewport, int)` prefix, main viewport only (`ViewportEx.IsMain`): panels draw after bloom, depth still bound. Withdrawn when a foreign `bool` prefix on `GizmoPass.Run` exists (`HasForeignSkippingPrefix`, `AccessTools.Method(typeof(GizmoPass), "Run")`; the macOS port's `OverlaySkip`) | harmony-prefix | `KSA/GizmoPass.cs`, `KSA/Program.cs` (`RenderGame`, `RenderEditor`, secondary-viewport render; order around `GizmoPass.Run`) | patch-install; wrong-draw (bloomed or missing panels) | high |
| `src/purrTTY.GameMod/InWorld/Patches/RenderTranslucencyPassPatch.cs:Postfix` (optional) | `SuperMeshRenderSystem.RenderTranslucencyPass(IViewport, CommandBuffer, bool useCustomRenderPass)` postfix, binds by name; runs only when `useCustomRenderPass`; skips main when `GizmoPassPatch.Applied`; skips `ViewportType.ReflectionProbe` (6067) | harmony-postfix | `KSA/SuperMeshRenderSystem.cs`, `KSA/Program.cs` (all three callers) | patch-install; wrong-draw | high |
| `RenderTranslucencyPassPatch.cs:Postfix` | Which viewports run the hooked passes: `ViewportType` `Main`, `Secondary` (kitten cams), `PartThumbnail`, `CharacterPortrait`, `ReflectionProbe` (6067, six 128x128 cube faces when Settings > Graphics > "Cubemap Reflections (Experimental)" is on). Panels use the **main** camera's MVP in every viewport (an accepted limitation for kitten cams), so a new viewport type that renders the scene must be reviewed | lifecycle | `KSA/ViewportType.cs`, `KSA/ViewportEx.cs`, `KSA/Program.cs` (`AddViewport`, secondary-viewport render function) | wrong-draw (ghost panels in reflections / portraits) | high |
| `RenderTranslucencyPassPatch.cs:RecordPanels` | The translucency scope is still one colour attachment plus depth (6067 adds stencil only in KSA's own scope). The g-buffer and pre-pass MRT targets (`OpaquePrePassData`/`TranslucentPrePassData`, 6006-6035) never reach it; if the main offscreen target or this pass ever becomes MRT, the single-colour pipeline no longer matches | pipeline-format | `KSA/SuperMeshRenderSystem.cs` (`RenderTranslucencyPass` `ColorAttachmentCount`), `KSA.Rendering/MultiRenderTarget.cs`, `KSA/PrePassRenderer.cs` | validation-error | high |
| (no purrTTY code) | Sun dimming by transparencies (5948): KSA's cloud, ring, exhaust and static-object shaders multiply into a 64x64 sun-transmittance buffer in the global set that sun bloom reads; panels use their own pipeline layout and do not take part, so a terminal in front of the sun does not dim it (the scene colour has had no alpha since 5801) | shader-anchor | `Content/Core/Shaders/Common/SunTransmittance.glsl` | wrong-draw (accepted: panels do not dim the sun) | low |
| `RenderTranslucencyPassPatch.cs:RecordPanels` | `IViewport.OffscreenTarget` (`KSA.Rendering.RenderTarget`): `ColorAttachment`, `DepthAttachment`, `Samples`, `.Format` of each; main depth is `Renderer.DepthFormat` = `D32SFloatS8UInt` since 6067 (was `D32SFloat`), stencil = g-buffer material id. The scope attaches depth only; the pipeline declares stencil `Undefined`, which is valid only while no stencil attachment is bound | pipeline-format | `KSA.Rendering/RenderTarget.cs`, `KSA.Rendering/RenderImage.cs` (view aspect: stencil stripped), `KSA/Program.cs` (`new Renderer(..., VkFormat.D32SFloatS8UInt, ...)`) | validation-error | high |
| `RenderTranslucencyPassPatch.cs:RecordPanels` | `commandBuffer.PipelineBarrier2(RenderImage, ImageBarrierInfo.Presets.ColorAttachmentReadWrite / DepthStencilAttachmentReadWrite)`: tracked state, same entry states as KSA's own translucency scope; the next consumer (MSAA resolve, bloom, `SingleToMultisamplePass`) takes its source scope from it | pipeline-format | `KSA.Rendering/RenderImage.cs` (`CreateBarrier`), `KSA.Rendering/ImageBarrierInfo.cs`, `KSA/CommandBufferEx.cs` | validation-error (hazard) | high |
| `src/purrTTY.GameMod/InWorld/InWorldTerminalInstance.cs:RecordDraw` | `Program.SetViewport(CommandBuffer)` (viewport/scissor of `RenderedViewport`) | typed-call | `KSA/Program.cs` (`SetViewport`) | wrong-draw | medium |
| `src/purrTTY.GameMod/InWorld/Display/InWorldQuad.cs:TryComputeMvp` | `Program.GetMainCamera()`, `Camera.MVP.projection/viewProjection`, `Camera.VPInv.view`; row-vector `model * viewProjection`, reverse-Z projection | typed-call | `KSA/Camera.cs` (`UpdateViewMatrices`), `Brutal.Numerics` | wrong-draw (mislocated/mirrored panels) | medium |
| `src/purrTTY.GameMod/InWorld/Display/KsaSceneOutput.cs` | `Program.TonemapData` (`CompositeData.TonemapperIndex/TonemapExposure/TonemapGamma`), `HdrOutput.Active/ScenePaperWhiteNits/UiBrightnessNits/PeakNits` (`Render/HdrOutput.cs`); `purrTTY.Display/Rendering/SceneToneCurve.cs` ports the curves | shader-anchor | `Content/Core/Shaders/PostProcess/Tonemapping/Tonemapping.glsl`, `HableTonemapping.glsl`, `KSA/CompositeData.cs`, `Render/HdrOutput.cs`, `KSA/Program.cs` (`TonemapData`, `RenderFinalComposite`) | wrong-draw (washed-out or oversaturated panels) | high |
| `src/purrTTY.Display/Ghostty/InWorldTerminalRenderer.cs`, `libs/TerminalKit/src/TerminalKit.Brutal/GridShaders.cs` | Own GLSL compiled at runtime with `Brutal.ShaderC`; includes no game shader and reads no game UBO or descriptor set | shader-include | none in `Content/` | wrong-draw (only if a KSA change reaches TerminalKit's own pipeline inputs) | low |
| `src/purrTTY.GameMod/InWorld/InWorldTerminalManager.cs` | `Program.GetRenderer()?.Device.WaitIdle()` only on explicit recreate paths; teardown never touches the device at shutdown (gotchas 25/26) | lifecycle | `KSA/Program.cs` (`Dispose`, `SwapSystem`) | crash | medium |

## Vehicles and parts (in-world anchors)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/purrTTY.GameMod/InWorld/VehicleLookup.cs` | `Universe.CurrentSystem?.All.UnsafeAsList().OfType<Vehicle>()`, `Program.ControlledVehicle`, `Vehicle.Id`, `Vehicle.Parts.Parts`, `Part.SubParts`, `Part.Id`; identity follow (gotcha 31): KSA must move the same `Part` instance on decouple/dock (`PartTree.Split`, `TransferPartSubtreeTo`). Since 5939 `Part.Disconnect` batches detaches in a try/finally within one call (a transferred part may sit in the old tree until it closes; safe because purrTTY reads only from frame callbacks). `Program.SwapSystem` (5916, from `OnFrame`) destroys every vehicle and recreates `Universe.CurrentSystem`; anchors re-resolve from ids as after a save load | typed-call | `KSA/CelestialSystem.cs` (`All`), `KSA/PartTree.cs`, `KSA/Part.cs` (`Disconnect`) | silent-inert (panel stops following) | medium |
| `src/purrTTY.GameMod/InWorld/Display/InWorldQuad.cs` | `Vehicle.GetMatrixAsmb2Ego(camera)`, `Vehicle.Asmb2Ego`, `Part.PositionEgo(in double4x4)`, `Part.Asmb2Ego(doubleQuat)`, sub-part `ScaleTotal` (screen fit, excludes part scale otherwise) | typed-call | `KSA/Vehicle.cs`, `KSA/Part.cs` | wrong-draw | medium |
| `src/purrTTY.GameMod/InWorld/InWorldTerminalManager.cs` (picking) | `Cursor.GetEgoRay(Program.MainViewport)` (logical `Camera.ScreenSize`; no second DPI correction), `Ray.RaycastMollerTrumbore` | typed-call | `KSA/Cursor.cs`, `KSA/Ray.cs`, `KSA/Camera.cs` (`ScreenToEgoRay`) | silent-inert (clicks miss panels) | medium |
| `src/purrTTY.GameMod/InWorld/TerminalScreen.cs` | Sub-part template id `purrTTY_Screen_SubPart` (`Part.Template.Id`), `Placement(Part, PartIndex, Screen)`, `ScaleTotal` X/Y = panel metres | content-id | `KSA/Part.cs`, `parts/flat-terminal/FlatTerminal.xml` | silent-inert | medium |
| `src/purrTTY.GameMod/Patches/StatusLightPatch.cs` (optional) | private static `PartTreeRenderData.ComputeOwnerDynamicState(Part inFullPart, ref readonly DynamicStateOwner, ..., out int outStateBitFlags, out uint outEmissiveColor, out float outWetness)` postfix by string, binds `inFullPart`/`outStateBitFlags`/`outEmissiveColor` by name; state bit 64 = no emissive, 128 = tint emissive with packed RGB | reflection-string | `KSA/PartTreeRenderData.cs` | patch-install; silent-inert (dark light) | high |
| same | Shader contract of those bits: g-buffer pre-pass `Content/Core/Shaders/Mesh/MeshNormalIndirect.frag` (`PrePassIndirectFrag`, deferred since 6067) and forward `Mesh/MeshIndirect.frag` read bits 6/7 and `inEmissiveColor` | shader-anchor | `Content/Core/Shaders/Mesh/MeshNormalIndirect.frag`, `MeshIndirect.frag`, `Content/Core/DefaultAssets.xml` | wrong-draw | high |
| `src/purrTTY.GameMod/InWorld/UI/InWorldManagerUI*.cs`, `AgentCommands.cs` | Vehicle/part pickers (same reads as above), harness bridge reads | typed-call | `KSA/Vehicle.cs`, `KSA/Part.cs` | compile | low |

## Content (Flat Terminal part)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `parts/flat-terminal/FlatTerminal.xml` (staged as `FlatTerminal.xml`, `mod.toml` `assets`) | `EditorTagDef`, `MeshAtlas` (GLB mesh names `purrTTY_FlatTerminal_{Bezel,Bezel_VM,Marker,Screen,StatusLight}`; since 6043 names starting `_Col` are skipped by render atlases), `Texture Category="Vessel"`, `PbrMaterial` (`Diffuse`, `Normal`, `AoRoughMetal`, `Emissive`) | xml-schema | `KSA/MeshAtlasFileReference.cs`, `KSA/TextureReference.cs`, `KSA/PbrMaterialReference.cs`, stock `Content/Core/*.xml` | silent-inert (part missing from the editor) | medium |
| same | `SubPart` + `PartModel Key` (process-wide cached keys; one per mesh/material pair), `RayTracing`, `MeshView`; `Part` with `Variants`, `SubParts` (ordered keys `Bezel`/`Screen`/`Marker`/`StatusLight`; append only, saved craft), `Connectors` (`ToSurface`), `InertMasses/CustomMass`, `Collider/Box`, `PowerConsumer PowerSwitch HasStatusLight Consumed W`; `Parent` + `Modify="Extend"/"Patch"` | xml-schema | `KSA/PartTemplate.cs`, `KSA/SubPartTemplate.cs`, `KSA/ColliderModule.cs`, `KSA/PowerConsumer.cs` (template fields), `KSA/ModuleList.cs` | silent-inert (part missing); save-format | medium |
| `tests/game/vehicles/flat-terminals-1/` | Harness test craft (saved on 5949, `meta.toml` version) loaded by `ksa-agent.json` `vehicles`; the portrait terminal is switched off by `PowerConsumerData Mode="Off"` (`Active` is only the last power draw, and `On` is never written: a save without `Mode` loads switched on) | content-id | `KSA/VehicleSaveData.cs`, `KSA/UncompressedVehicleSave.cs` | save-format | medium |

## Lifecycle and profiler

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/purrTTY.GameMod/TerminalMod.cs` | `[StarMapMod]`, `[StarMapImmediateLoad]`, `[StarMapAllModsLoaded]` (applies patches, `InitializeTerminal`; renderer live from here), `[StarMapAfterGui]` (postfix on `Program.OnDrawUiViewports`, skipped while UI hidden), `[StarMapAfterOnFrame]` (fallback tick), `[StarMapUnload]` (unpatch, stop shells, `TerminalGpu.Shutdown(freeGpu:false)`) | lifecycle | StarMap `ModsLoader.cs`/`RuntimeMod.cs`, `KSA/Program.cs` (`OnFrame` order) | silent-inert | medium |
| `src/purrTTY.GameMod/InWorld/Patches/InWorldInputPatch.cs` (optional) | private `Program.OnDrawUiConsole(double)` postfix by string: called every frame after the UI, before `ImGui.Render`, whatever `DrawUI` is | reflection-string | `KSA/Program.cs` (`OnFrame`: `OnDrawUiFrame` -> `OnDrawUiViewports` -> `OnDrawUiConsole` -> `ImGui.Render`) | patch-install; silent-inert (panels not clickable with UI hidden) | high |
| `src/purrTTY.GameMod/Patches/PostRenderPatch.cs` (optional) | private `Program.PostRender(double)` postfix by string: frame upkeep (`TickFrame`) inside the profiler's frame, also with UI hidden | reflection-string | `KSA/Program.cs` (`PostRender`) | patch-install; silent-inert (falls back to `AfterOnFrame`, unprofiled) | high |
| `mod.toml` | `[StarMap] ExportedAssemblies = ["purrTTY.CustomShellContract", "purrTTY.Logging"]` (published ABI for gatOS); `assets = ["FlatTerminal.xml"]` | lifecycle | StarMap ALC import/export, `KSA/Mod.cs` | silent-inert | medium |
| `src/purrTTY.Terminal/Pty/Process/UnixPtySpawner.cs`, `src/purrTTY.Terminal/Pty/Process/ConPtyPipeManager.cs` | Exits that skip `[StarMapUnload]`: `SaveSystemRestart.RestartInto` (`Process.Start` + `Environment.Exit(0)`, 5916), `ConfirmMods`, `Loading`, `SelectSystem`; shells end only via pty hangup, so the Unix master is close-on-exec and ConPTY pipes are non-inheritable (gotcha 16) | lifecycle | `rg -n "Environment.Exit\|Process.Start(" KSA/` | silent-inert (orphaned shells keep running after exit) | medium |
| `src/purrTTY.GameMod/TerminalMod.cs:SetProductionConfigPath` | `Constants.DocumentsFolderPath` (StarMap patches its getter for `-InstancePath`) as the root of `.purrTTY/` (themes, settings, window geometry, layouts) | typed-call | `KSA/Constants.cs`, `repos/starmap` `DocumentsPathOverride` | compile; silent-wrong (harness runs write the player's real config) | low |
| `src/purrTTY.Display/Diagnostics/GameProfiler.cs`, `AgentCommands.cs` | `Profiler.GetOrRegisterTag`, `Profiler.MainThread` (`CpuProfiler`: `IsActive`, `Begin/End`, `Frames`, `LastCompleteFrameIndex`, `CurrentFrameIndex`), `Profiler.Gpu` (`GpuProfiler.Begin(tag, cb)/End(cb)`), `ProfilerFrame`/`Sample`, `ProfilerWindowBase.TicksToMs` | typed-call | `KSA/Profiler.cs`, `KSA/CpuProfiler.cs`, `KSA/GpuProfiler.cs` | silent-inert (rows missing) | low |

## Build references

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `purrTTY.GameMod.csproj`, `src/*/*.csproj`, `libs/TerminalKit/src/TerminalKit.Brutal/*.csproj`, test projects | `HostAssembly`: `KSA`, `Planet.Core`, `Planet.Render.Core`, `Brutal.{Core,Logging,Numerics,Collections,Strings,Memory,Interop,Glfw,Render.Common,ShaderC}`, `Brutal.ImGui{,.Abstractions,.Extensions}`, `Brutal.Vulkan{,.Abstractions,.Vma}`; test projects copy the explicit Brutal family for their runtime (a glob silently misses renamed DLLs) | native | `ksa-game-assemblies/current/dll/` | compile; crash (test runtime cannot load a renamed DLL) | low |

# Watch signals

Open this map when the changelog or diff shows any of:

* Changelog words: render pass, deferred, g-buffer, depth format, stencil, MSAA, translucency, bloom, gizmo,
  viewport, reflection probe, secondary camera, tone mapping, exposure, HDR, keyboard shortcuts, key binding, input,
  mouse binding, text input, console, menu bar, ImGui, profiler, status light, emissive, part model, mesh atlas,
  restart, system switch.
* Changed files: `KSA/Program.cs` (`OnKey`, `DispatchKeyEvent`, `OnMouseButton`, `DrawMenuBar`, `OnFrame`,
  `RenderGame`, `RenderEditor`, the secondary-viewport render, `PostRender`, `OnDrawUiConsole`, `new Renderer(`),
  `KSA/GameSettings.cs` (`OnKeyAll`), `KSA/SuperMeshRenderSystem.cs` (`RenderTranslucencyPass`), `KSA/GizmoPass.cs`,
  `KSA/ViewportType.cs`, `KSA/ViewportEx.cs`, `KSA.Rendering/RenderTarget.cs`, `KSA.Rendering/RenderImage.cs`,
  `KSA.Rendering/ImageBarrierInfo.cs`, `KSA/ImGuiBackendVulkanImpl.cs`, `KSA/PartTreeRenderData.cs`, `KSA/Camera.cs`,
  `KSA/Cursor.cs`, `KSA/Part.cs`, `KSA/PartTree.cs`, `KSA/Vehicle.cs`, `KSA/Profiler.cs`, `KSA/UiCoverageMaskSystem.cs`.
* Any of `Brutal.ImGui*.dll`, `Brutal.Glfw.dll`, `Brutal.Vulkan*.dll` not byte-identical.
* Shaders: `Content/Core/Shaders/PostProcess/Tonemapping/*.glsl`, `Mesh/MeshNormalIndirect.frag`,
  `Mesh/MeshIndirect.frag` (state bits 6/7).
* Changes limited to orbital mechanics, terrain, clutter, atmosphere or mission planning need no deep inspection
  here (the panels draw after atmosphere/ocean whatever those passes do, as long as the order holds).

# In-game acceptance

* Log after load: no `purrTTY: REQUIRED Harmony patch` or `optional Harmony patch ... failed to apply` lines; no
  `in-world panels draw before bloom` line unless another mod prefixes `GizmoPass.Run`; no
  `purrTTY in-world quad draw failed`; no Vulkan validation errors (`VUID-vkCmdDraw-dynamicRenderingUnusedAttachments`,
  `VUID-VkRenderingInfo`, sync hazards) while a panel is visible.
* `run terminal`: an OS shell and a Game Console open, both screens read back (console capture works).
* `run world`: billboard panel visible head-on, at 55 degrees, 25 m away and depth-tested behind the vessel; text
  crisp, colours equal the theme (tone-map inverse), no bloom smear in flight.
* `run kitty`: images in a window and on a panel; GPU memory returns to zero.
* By hand: with a terminal focused, typing letters, F-keys and `|` does nothing in the game (no UI toggles, no
  console); Shift+F7 (Mission Planner, 6067) does not open; releasing a key held before focusing still stops the
  control; clicking a player-bound mouse button over the game does not fire its action.
* By hand: Settings > Graphics > "Cubemap Reflections (Experimental)" on (`vesselCubemapReflections = true` in the
  harness instance's `settings.toml` before launch; set it back after), a panel near the vessel: the panel still
  draws and the log stays clean. The vessel's diffuse paint shows reflections too weakly for a screenshot to show
  ghost panels either way (6067: an A/B with the skip removed was not distinguishable), so the skip itself
  rests on the code path.
* By hand: `vehicle.spawn save=flat-terminals-1`: the switched-off portrait terminal shows a red status light, the
  other two green; Create In-Game Terminal (`reflect.call path=purrTTY.GameMod.TerminalMod.Current._inWorld
  method=OpenScreenTerminalCreator`, then the button) lists 3 screens and puts a shell on the chosen one.

# Upgrade history

* **2026.12.16.6121** (from 6067): no code change. Brutal DLLs are byte-identical, the frame gained a screen space shadow pass after
  the pre-pass and nothing near `RenderTranslucencyPass` or `GizmoPass.Run`, and the new yellow part highlight uses state bits 0 and 11, clear of
  the status light's 6 and 7. Verified: Release build, tests (537 passed, 16 Unix-only skips), stage validation; in game on Windows 11 smoke, terminal,
  world, kitty, profiler, dialogs and kittybrowser, log clean; a depth-tested panel behind `flat-terminals-1` is hidden by the craft, its status lights are green
  and, switched off, red. Not run: htop (not installed on that PC), key isolation by hand, cubemap reflections.
* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md)): compiled unchanged.
  One silent break fixed: rev 6016's vessel reflection probes (experimental, off by default) render six `ViewportType.ReflectionProbe`
  viewports through `RenderTranslucencyPass`, so panels (main-camera MVP) would have drawn into vessel
  reflections; the postfix now skips that viewport type. Re-verified as compatible: main depth is now
  `D32SFloatS8UInt` (rev 6035; the panel scope binds depth only and the pipeline declares no stencil, valid), deferred
  `PbrMaterialRenderer` runs before the opaque pass so panels are unaffected, pass order around
  `RenderTranslucencyPass` and `GizmoPass.Run` unchanged, `OnKey` gained the kFS typing gate after `OnKeyAll`
  (our prefixes run first), `DispatchKeyEvent` gained `ToggleMissionPlanner` (press arm, gated), status-light bits
  now read by the g-buffer pre-pass `MeshNormalIndirect.frag`, `ComputeOwnerDynamicState` unchanged, no `_Col`
  mesh names in the Flat Terminal GLB, Brutal DLLs byte-identical, no new process exits. Rev 6040 (star depth at +infinity, was ~19.5 m) stops stars from cutting pixels out of depth-tested panels farther than that. Verified: Release build
  0 warnings, tests (553: 537 passed, 16 Unix-only skips, 0 failed; one earlier run hit a transient file lock in `TerminalKit.Text.Tests`), offline Harmony probe 10/10 against 6067, stage
  validation. In game (Windows 11, 1920x1080, profile `low`): smoke 12/12, terminal 29/29, world 37/37, kitty
  112/112, profiler 69/69, log clean; `flat-terminals-1` loads, status lights red/green in the deferred path,
  a screen terminal attaches to a Flat Terminal; with cubemap reflections on the game ran clean, but ghosts
  could not be shown either way (see In-game acceptance). The fixture's portrait terminal gained
  `Mode="Off"`, since `Active="false"` never loaded it switched off. Mod record: `mods/purrtty/docs/ksa-6067-compatibility.md`.
* **2026.11.25.5949** (from 5901): close-on-exec Unix pty master so a KSA self-restart (rev 5916,
  `SaveSystemRestart.RestartInto`) does not orphan shells; everything else compatible. Offline probe 6/6 on
  macOS arm64. `mods/purrtty/docs/ksa-5949-compatibility.md`.
* **2026.11.16.5901** (from 5801): off-screen ImGui backend moved to dynamic rendering (rev 5816, since deleted
  with the TerminalKit renderer); menus moved to `ImGuiHelper.BeginMenu` (rev 5808).
  `mods/purrtty/docs/ksa-5901-compatibility.md`.
* **2026.11.10.5801** (from 5554): `VertexInput` became `IDisposable`, `SimpleVkTexture.ImageView` renamed
  `VkImageView`, scene colour `B10G11R11UfloatPack32`; the offline patch-probe method was introduced.
  `mods/purrtty/docs/ksa-5801-compatibility.md`.
