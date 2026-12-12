---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What changed in KSA from 5949 to 6067 that touches sky-fawkes (atmosphere moved to Celestial, D32S8 main depth, deferred shading, reflection-probe viewports, the game's new aero voxelizer), how it was fixed, and what was verified offline and in game.
tags: [sky-fawkes, ksa-upgrade, compatibility, rendering]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T14:30:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review

> This is the review of the mesh renderer, which the volumetric one has since replaced ([DESIGN.md](DESIGN.md) 6). What
> it says of the game still holds; the mod's render pass, pipelines and hook count are now different.

- Run in game on: **KSA 2026.12.7.6067** (below, "In game on 6067"); before that, 2026.11.25.5949 (DESIGN 9.1).
- Target: **KSA 2026.12.7.6067** (`ksa-game-assemblies/current`, game revisions 5950-6067), diffed against the
  5949 snapshot in `ksa-game-assemblies_prev`.
- The game touchpoint map, which every upgrade starts from, is
  [docs/upgrade-ksa/mods/sky-fawkes.md](../../../docs/upgrade-ksa/mods/sky-fawkes.md).

## Compile break

| sky-fawkes code | Change in the game | Fix |
| --- | --- | --- |
| `ReentryRuntime.Gas.cs` `WithAtmosphere(Astronomical)` called `Astronomical.GetPhysicalAtmosphere()` | 6000 moved atmosphere, ocean and cloud data from `Astronomical` to `Celestial`; `IParentBody.GetPhysicalAtmosphere()` stays, and `Barycenter` and `StellarBody` answer null. | `(body as IParentBody)?.GetPhysicalAtmosphere()`. Vehicles, also in `CelestialSystem.All`, are not `IParentBody` and have none, as before. The gas-body list and resolution (DESIGN 5.3) are unchanged for stock content: the atmosphere data in `Astronomicals.xml` did not change. |

`FlightSampler` already read the atmosphere through `Vehicle.Parent` (`IParentBody`) and needed no change.

## Silent break found by review (compiled, but wrong at run time)

### The main depth is D32S8 and its `ImageView` is depth-only (6035)

6035 changed the main offscreen depth from `D32SFloat` to `D32SFloatS8UInt` (the stencil now holds the deferred
material id, 6035/6009) and made `RenderImage` create its default view (`ImageView`) of a depth+stencil image
with the depth aspect only, for sampling. In 5949 the depth had no stencil, so the plasma's own rendering scope
(`PlasmaRenderer.RecordView`, used by every stock caller since they pass `useCustomRenderPass: true`) bound no
stencil attachment. On 6067 `HasStencil` is true and the scope binds the depth attachment as the stencil
attachment as well; with `ImageView` that is a depth-only view where a stencil aspect is expected.

Fix: the scope binds `RenderImage.GetRenderView()` for both colour and depth, the full-aspect view of mip 0 that
the game's own `RenderTarget.BeginRendering` uses for every scene attachment. (The stock translucency pass still
binds `ImageView` for depth and stencil; the mod follows the `RenderTarget` path.) The pipelines need nothing:
`RenderTarget.SetupGraphicsPipeline` already reports `StencilFormat` = the depth format when the image has stencil,
and the pipelines are keyed by the target's formats, so they are rebuilt for D32S8 on their own. The depth state
(`ReverseZDepthStencil.DepthTestNoWrite`) leaves the stencil test off, so the material ids are untouched (Load and
Store keep them).

## Verified unchanged

- **Hooks.** All nine targets keep their signatures and argument names (`tools/inspect_host.cs`: 26 PASS):
  `ModLibrary.LoadAll`, `Program.DrawProgramMenusHook`, `Program.OnFrameEditor(double dtPlayer)` (still called from
  `OnFrame` every frame), `Program.UpdateRenderingResources(int)` (only change: vehicles excluded from a reflection
  probe skip `UpdateRenderData`), `PartModelGlass.Shared.WriteCommandsColor` (file byte-identical),
  `SuperMeshRenderSystem.RenderTranslucencyPass`, `Program.OnGameLoaded`, `Program.Dispose`,
  `SaveSystemRestart.RestartInto` (byte-identical).
- **Render order.** `Program.RenderGame` still runs, after the atmosphere composite: volumetric exhausts,
  `ApplyTransparenciesMsaaIfEnabled`, the window glass, ray-traced translucent glass in IVA, the translucency pass,
  translucent particles, `ResolveAttachments(inResolveDepth: false)`. Secondary views (`RenderViewport`) still end
  with the translucency pass and `ResolveAttachments`. The depth is back in `DepthStencilAttachmentReadWrite`
  before the translucency pass in both.
- **Deferred shading (6041/6042/6051) and the pre-pass split (5983-6006).** Opaque meshes now go to a g-buffer
  and are lit in `PbrMaterialRenderer` inside the main scene scope; the depth buffer is still the main
  offscreen depth (the opaque pre-pass writes it directly since 5983), so the plasma's depth test sees the whole
  opaque scene as before. `PbrMaterial.frag` includes `Lighting/PunctualLighting.glsl`, so the plasma's point
  lights still light deferred meshes. Stars now write depth at +infinity (6040) instead of about 19.5 m, so they no
  longer cut single pixels out of plasma further away than that.
- **Viewports (6016, 6021).** New `ViewportType.ReflectionProbe` views (vessel cubemap reflections; up to 14
  viewports) run the translucency pass too; `IsPlasmaView` takes only `Main` and `Secondary`, so they get no
  plasma, no pipelines and no lights (vehicle reflections do not show the glow). A camera window bigger than the
  game window now renders at a fitted size; the mod keys pipelines by format, never by extent.
- **The game's own aero effects (6005, 6034).** `AerodynamicEffectsRenderer` is new: it voxelizes vehicles near a
  camera on the GPU and draws only a debug view (Show Voxels, off by default). It draws no re-entry effect, so
  nothing clashes yet. It is the place to watch.
- **Atmosphere and gas.** `PhysicalAtmosphere.cs`, `AtmosphericMixture.cs`, `EquilibriumGasTable.cs`,
  `PhysicsEnvironment.cs` are byte-identical; `Vehicle` members read by `FlightSampler` are unchanged (line
  numbers in its remarks updated).
- **Aero mesh.** `AeroMesh`, `AeroVertices`, `AeroMeshTriangulation`, `Aerodynamics` are byte-identical;
  `AeroMeshSource`/`AeroShapeSetBuilder` were refactored without changing what is built; `AeroAssembly` throws on a
  shape set without size (caught in the build job). `aero_host` builds the four stand-in vehicles as before.
- **Lights.** `ILightSystem`, `Light`, `LightModule` byte-identical; `ClusteredLightSystem` only grew to 14
  viewports.
- **Profiler.** `CpuProfiler.Begin/End` now test only whether the frame was started (6007, turning it off clears
  that); the mod still checks `IsActive` before `Begin` and always ends what it began, so its zones stay balanced.
  `GpuProfiler` byte-identical.
- **Shaders.** The mod's GLSL includes nothing of the game's and uses push constants only, so the changes to
  `Global.glsl` (6056 `inverseViewProjection`), `Lighting.glsl`, `SceneDepthTest.glsl` and the new `GBuffer.glsl`
  cannot reach it. `ShaderReference.cs` changed only in a log line.
- **Scenario reflection paths.** `KSA.ProfilerUi.ToggleWindow`/`IsWindowOpen` (byte-identical),
  `KSA.Program.MainViewport.IvaController.LastFollowing`, `KSA.GameSettings.Current.Interface.AutoHideMenuBar`
  all still exist. The top-level menus of the flight menu bar are unchanged (a new "Vessel Reflections" submenu is
  inside a debug menu), so `mods-menu.json`'s pointer positions should still hold.

## Tooling

`tools/aero_host.py` failed on this machine against both 5949 and 6067 with `Microsoft.Extensions.Logging.Abstractions`
not found: `KSA.dll` logs through `Microsoft.Extensions.Logging` from the ASP.NET Core shared framework, which the
game ships and the DLL snapshot leaves out. The generated host project now references `Microsoft.AspNetCore.App`
(and treats the resulting package-version notice MSB3277 as a message). With it, 124 checks pass.

## Verified (offline)

- `dotnet build mods/sky-fawkes/SkyFawkes.slnx -c Release`: 0 warnings, 0 errors.
- `tests/core`: 926 passed. `tools/inspect_host.cs`: 26 passed. `tools/aero_host.py`: 124 passed.
- `tools/validate.py --source --stage`: 21 passed; `tools/release/validate-stage.py` and
  `check-release-archive.py`: pass. All 16 scenarios pass `ksa-agent run --check`.
- Not run: `tools/check_shaders.py` compilation (no Vulkan SDK on the machine; its 29 other checks pass and no
  shader changed).

## In game on 6067

The harness against the installed 6067 (StarMap 0.5.4), one game at a time, 2026-12-11.

- **`low` profile** (1920x1080, antialiasing off): `smoke` 15/15, `entry-conditions` 42/42, `iva` 66/66,
  `hook-cost` 50/50, `game-profiler` 44/44, `gas-body` 145/145, `mods-menu` 108/108 after the fix below.
- **`high` profile** (the game's default graphics, antialiasing `MultisampleX2`) with
  `graphics.vesselCubemapReflections = true` (read back true in game): `entry-conditions` 42/42, `iva` 66/66.
- **Pictures**, the same on both profiles: the launcher at 80, 60 and 45 km shows sheath, wake, streamers and
  sparks, and nothing at 20 km and 600 m/s. With the plasma off and the hull still hot, only the hull's leading
  rims glow, so the skin is depth-tested against the hull on the D32S8 depth. The capsule from outside has
  4 draws, none before the glass; from its seat 4 of 4 are before the glass, the plasma fills the window, and with
  the window lights on the cabin is lit pink from 2 windows (nearest 0.579 m).
- **Numbers**: frame hook 0.0018 ms idle and 0.0111 ms glowing, render hooks 0.0108 ms, 0 bytes allocated over
  601 frames each; profiler rows frame 0.01, lights 0.001, draw 0.0098 ms of a 2.9 ms main-thread frame, GPU
  0.163 ms of a 4.4 ms GPU frame. `gas-body`: all 11 bodies with an atmosphere give gas from the game's
  equilibrium table (Neptune's is not drawn at that state; the scenario expects that).
- **Game log**, both launches: `[sky-fawkes] Ready.`, no `sky-fawkes needs`, no `[sky-fawkes] ... failed`, no
  Vulkan, validation or pipeline error (only the usual swapchain rebuild on a window change).
- **Not the mod's**: on `high` a row of dark blocks shows on the clouds near the horizon at 60 and 45 km; it is
  there with the effect switched off too.
- **`mods-menu` fix** (`tests/game/scenarios/mods-menu.json`). The auto-hide part failed twice at
  `top.menu.barShown` (the bar did not come back with the pointer at the top). `Program.DrawMenuBar` hides an
  auto-hidden bar while `ImGui.GetMousePos().Y > ImGui.GetTextLineHeightWithSpacing()`, and with multi-viewport
  on that position is in desktop coordinates. The harness opens the window at desktop (60, 60), client area at
  y 72, so no pointer inside the window can reveal it; with the pointer at desktop y 4 or 12 the game's own
  `_isMenuBarVisible` turned true. The code is the same in 5949, so this was never a 6067 change. The scenario
  now saves `window.get`, moves the window to desktop y = 0 for the auto-hide part and puts it back at the end.

Not checked in game: IVA ray tracing (`high-rt`); terrain or another vehicle passing in front of the plasma;
whether the deferred-lit hull takes the plasma's point lights on its own (the hull is under the sheath in every
picture); a camera window (View > Add Camera) and the reflection probe; the game's aero voxelization debug view
alongside the plasma; shader compilation with the Vulkan SDK (the deployed shaders compiled and ran in game).
