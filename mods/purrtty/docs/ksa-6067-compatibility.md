---
type: Compatibility Review
title: "KSA 6067 compatibility review"
description: "Per-touchpoint review of purrTTY against KSA 2026.12.7.6067 (deferred shading, D32S8 depth, vessel reflection probes), including the reflection-probe skip for in-world panels."
tags: [ksa, compatibility, 6067]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:20:00Z }
---

# KSA 6067 compatibility review

Reviewed on **2026-12-11** in the many-mods monorepo, using the touchpoint map
[`docs/upgrade-ksa/mods/purrtty.md`](../../../docs/upgrade-ksa/mods/purrtty.md) (which replaces the former
`upgrade-ksa` skill of the standalone repository) and the repository's
[upgrade procedure](../../../docs/upgrade-ksa/procedure.md).

- Last validated baseline: **2026.11.25.5949**, assemblies commit `618c2a1`
  (see [the 5949 review](ksa-5949-compatibility.md)).
- Target: **2026.12.7.6067**, assemblies commit `c3f0927`. Its `fromRevision` (5949) chains to the
  baseline, so the changelog has no gap.
- Three binaries changed: `KSA`, `Planet.Core` and `Planet.Render.Core`. Every `Brutal.*` DLL is
  byte-identical, so `ConsoleWindow.Print`, the ImGui bindings, `GlfwKeyEvent`'s GLFW enums and the Vulkan
  abstractions did not move. No DLL was added or removed.
- The build compiled cleanly against 6067 before any change.

KSA paths below are relative to `current/decomp/` in the assemblies checkout; asset paths are relative to
`current/Content/`. purrTTY paths are relative to `mods/purrtty/`.

### Vessel reflection probes drew panels into reflections — Medium; fixed

- **KSA delta:** rev 6016 adds experimental vessel cubemap reflections, off by default (Settings > Graphics > "Cubemap Reflections (Experimental)", `GameSettings.Graphics.VesselCubemapReflections`).
  - `Program` adds six 128x128 viewports of the new `ViewportType.ReflectionProbe`
    (`KSA/ViewportType.cs`, `KSA/Program.cs` `AddViewport(new int2(128), ViewportType.ReflectionProbe, ...)`).
  - They render through the secondary-viewport path, which calls
    `SuperMeshRenderSystem.RenderTranslucencyPass(RenderedViewport, commandBuffer, useCustomRenderPass: true)`.
- **purrTTY location:** `src/purrTTY.GameMod/InWorld/Patches/RenderTranslucencyPassPatch.cs` (`Postfix`).
- **Coupling kind:** Harmony, render/behavioral.
- **Impact:** with reflections on, every in-world panel was also recorded into each probe face, using the
  main camera's matrices (panels are placed with the main camera in every viewport). Vessels would have
  reflected stretched ghost panels, and each panel cost six extra draws.
- **Change needed:** mechanical, implemented. The postfix returns for `viewport.Is(ViewportType.ReflectionProbe)`.
  Panels are not part of reflections; the main view and kitten cams are unchanged.

### Main depth D32S8 and deferred shading — Low; compatible

- **KSA delta:**
  - `Program` now creates its `Renderer` with `VkFormat.D32SFloatS8UInt` (was `D32SFloat`), which every
    viewport's offscreen depth uses; the stencil carries the g-buffer material id (rev 6035; g-buffer
    6006/6009, deferred meshes 6041/6042).
  - `RenderImage.CreateTexture` strips the stencil aspect from the image's view range (6035).
  - KSA's own translucency scope now attaches the depth view as both depth and stencil.
  - Most meshes are lit by the deferred `PbrMaterialRenderer`, inside the opaque scope before
    `RenderMainPass`.
  - Rev 6040 writes star depth at +infinity instead of about 19.5 m. A depth-tested panel farther than
    that no longer loses the pixels where a star drew.
- **purrTTY location:** `RenderTranslucencyPassPatch.RecordPanels`, `libs/TerminalKit/src/TerminalKit.Brutal/TerminalGridRenderer.cs`
  (`CreatePipeline`).
- **Coupling kind:** render (pipeline format).
- **Impact:** compatible. The panel scope attaches depth only and the grid pipelines declare
  `StencilAttachmentFormat = Undefined`, which is valid while no stencil attachment is bound. The depth format
  is read from the target each frame, so the pipeline cache builds a D32S8 variant. Panels draw after the
  deferred lighting and do not touch the stencil.
- **Change needed:** none. The patch's doc comment now records the rule.

### Render order and injection points — Low; compatible

- **KSA delta:** the flight pass after the opaque scope is unchanged: ocean -> atmosphere/clouds ->
  volumetric exhausts -> MSAA resolve -> `PartModelGlass` -> **`RenderTranslucencyPass`** -> particles ->
  resolve -> underwater -> sun bloom -> bloom -> part outline -> `SingleToMultisamplePass` -> orbit lines ->
  **`GizmoPass.Run`** -> resolve. New passes after it (`RadiationBeltPass`, `CommsReachPass`) overlay the image.
  `GizmoPass.cs` is unchanged; `RenderTranslucencyPass` has the same signature and three callers.
  `UiCoverageMaskSystem` split its depth stamp into opaque and translucent pipelines but still skips draw
  commands with a `UserCallback` (the terminal grid).
- **purrTTY location:** `GizmoPassPatch.cs`, `RenderTranslucencyPassPatch.cs`, `Display/KsaSceneOutput.cs`.
- **Coupling kind:** Harmony, render/behavioral.
- **Impact:** compatible. `Tonemapping.glsl`, `CompositeData`, `HdrOutput` and the tone-mapping settings are
  unchanged, so the scene output LUT (gotcha 42) still inverts KSA's tone mapping.
- **Change needed:** none.

### Input gates, kFS typing gate and menu — Low; compatible

- **KSA delta:**
  - Rev 5972 inserts `(ConsoleWindow.IsOpen || !KfsTextBoxWidget.IsTyping)` into `Program.OnKey`'s chain,
    after `GameSettings.OnKeyAll` and `Popup.OnKeyAll`. `KfsTextBoxWidget.IsTyping` is true while the kFS
    editor's ImGui text box is active.
  - `DispatchKeyEvent` gains `InputAction.ToggleMissionPlanner` (default Shift+F7) on its press arm.
  - `OnMouseButton`, `GameSettings.OnKeyAll`, `DrawProgramMenusHook`, `OnDrawUiConsole`, `PostRender` and
    the frame order are unchanged. `DrawMenuBar` adds Mission Planner, Destinations and comms items;
    `IGameViewportLifecycle` adds `FitToMain`.
- **purrTTY location:** `src/purrTTY.GameMod/Patcher.cs` (`Patch01` to `Patch04`), `ToggleHotkeyBinding.cs`.
- **Coupling kind:** Harmony, input/behavioral.
- **Impact:** compatible. `Patch01` and `Patch03` run before the new gate. The new action is a press-arm
  action, which the press gate already swallows. purrTTY's toggle hotkey checks `WantTextInput`, which the kFS
  editor sets.
- **Change needed:** none.

### Flat Terminal part and status light — Low; compatible

- **KSA delta:**
  - `PartTreeRenderData.ComputeOwnerDynamicState` is unchanged.
  - Deferred shading writes part emissive into the g-buffer in `Shaders/Mesh/MeshNormalIndirect.frag`
    (`PrePassIndirectFrag`), which reads state bits 6 (no emissive) and 7 (tint with `inEmissiveColor`)
    exactly as the forward `MeshIndirect.frag` does.
  - Rev 6043 makes render atlases skip GLB meshes whose names start with `_Col`; the Flat Terminal GLB's
    meshes are all `purrTTY_FlatTerminal_*`.
  - `PowerConsumer` gains a relay switch; `PowerSwitch`, `HasStatusLight` and `Consumed` are unchanged.
    `ColliderModule` adds mesh colliders; the part uses a box.
- **purrTTY location:** `src/purrTTY.GameMod/Patches/StatusLightPatch.cs`, `parts/flat-terminal/FlatTerminal.xml`.
- **Coupling kind:** Harmony, shader contract, content.
- **Impact:** compatible. The patch's comment now names the g-buffer shader.
- **Change needed:** none.

### Vehicles, camera, profiler and lifecycle — Low; compatible

- **KSA delta:**
  - `Part.PositionEgo`/`Asmb2Ego`, `Part.Disconnect`, `Vehicle.GetMatrixAsmb2Ego` and `CelestialSystem.All`
    are unchanged. `PartTree` gains resource transfers and a flush lock.
  - `Camera` moves its view-matrix update into `UpdateViewMatrices`, also called from the constructor; the
    matrices are the same. `Cursor` and `Ray` are unchanged.
  - `Profiler` adds tags; `CpuProfiler.IsActive` now also resets its frame state when switched off.
  - `GameViewport` fits secondary viewports within the main one (`FitToMain`).
  - No new `Process.Start` or `Environment.Exit` sites.
- **purrTTY location:** `InWorld/VehicleLookup.cs`, `InWorld/Display/InWorldQuad.cs`,
  `InWorld/InWorldTerminalManager.cs`, `purrTTY.Display/Diagnostics/GameProfiler.cs`, `TerminalMod.cs`.
- **Coupling kind:** game-state, lifecycle.
- **Impact:** compatible.
- **Change needed:** none.

## Validation and verdict

- `dotnet build mods/purrtty/purrTTY.slnx -c Release --no-incremental` resolved `KSAFolder` to the sibling
  `ksa-game-assemblies/current/dll` at `c3f0927` (no `KSA_DLL_DIR`, no `Local.Build.props`): **0 warnings,
  0 errors**, before and after the change.
- `dotnet test mods/purrtty/purrTTY.slnx -c Release --no-build` on Windows 11: **537 passed, 16 Unix-only
  skips, 0 failed**. One run hit a file lock on a `TerminalKit.Text.Tests` sprite-sheet output (another
  process held the file); that project passed 66/66 on a rerun, and a second full run after the
  change passed with no failures.
- Offline Harmony 2.4.2 probe (method in the touchpoint map's Fast path) against the 6067 DLLs: **all ten
  patch classes applied, to ten distinct targets**.
- `python tools/release/validate-stage.py artifacts/stage/purrTTY --mod-id purrTTY --project mods/purrtty/purrTTY.GameMod.csproj`:
  **PASS** (no host DLLs in the stage).
- **In game** (2026-12-11, Windows 11, harness instance at 1920x1080, profile `low`, KSA v2026.12.7.6067):
  - Scenarios: smoke 12/12, terminal 29/29, world 37/37 (panel depth-tested behind the vessel, no bloom
    smear), kitty 112/112 (GPU image memory back to 0) and profiler 69/69 steps passed.
  - The log had no `Harmony patch ... failed`, `in-world quad draw failed`, `before bloom` or Vulkan
    validation line, also with cubemap reflections on.
  - `flat-terminals-1` loads (8 parts). Its status lights are green when on and red when the portrait
    terminal is saved with `Mode="Off"`, so the light works in the deferred g-buffer path. The fixture
    itself had `Active="false"` only, which loads switched on (as on 5949: `Active` records the last
    power draw and `On` is never written), so it now carries `Mode="Off"`.
  - "Create In-Game Terminal" lists the craft's 3 screens and put a PowerShell session on one.
  - With cubemap reflections on (`vesselCubemapReflections = true` in the instance's `settings.toml`), a
    billboard panel by the rocket drew normally. An A/B launch with the skip removed gave no visible
    difference: the rocket's diffuse paint shows the probe too faintly, and the light changed between
    launches. The skip rests on the code path (six `ReflectionProbe` viewports calling the hooked pass).
- **Not exercised:** typing into the kFS editor and Shift+F7 with a terminal focused (no harness command
  types into the kFS editor), Vulkan validation layers (the harness runs without them), kittybrowser and
  htop.

| Touchpoint | Severity | Change needed |
|---|---|---|
| In-world panels in reflection-probe viewports | Medium | Skip `ViewportType.ReflectionProbe`; done |
| D32S8 main depth, deferred shading | Low; compatible | None (comment) |
| Render order, gizmo and translucency hooks, tone mapping | Low; compatible | None |
| Input gates, kFS typing gate, menu hook | Low; compatible | None |
| Flat Terminal part, status light bits | Low; compatible | None (comment) |
| Vehicles, camera, profiler, lifecycle | Low; compatible | None |

**Overall verdict: one mechanical fix, now implemented; no API changes were required.**
