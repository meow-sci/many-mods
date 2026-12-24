# Shared Thug Life sunglasses (source)

The "thug life" pixel-art sunglasses meme as a cut-out quad anchored to a vehicle part, drawn by its own Vulkan
pipeline inside KSA's main scene pass, plus the tuned pose and slide that drop a pair onto an EVA kitten's face.
Lifted out of unscience's Thug Life submod; compiled into each consumer through `ThugLife.props`, as `internal`
types in the `MeowSci.ThugLife` namespace.

| File | What it is |
| --- | --- |
| `ThugLifeTexturePattern.cs` | The 26x5 ASCII pixel grid (`#` black, `W` glare, `.` cut out). |
| `ThugLifeTextureFactory.cs` | The R8G8B8A8UNorm `SimpleVkTexture` built from the pattern and a nearest-neighbour sampler. |
| `ThugLifeQuadRenderer.cs` | Pipeline (stock `UnlitMeshVert`/`UnlitMeshFrag`, `Program.OffscreenTarget.SetupGraphicsPipeline`, reverse-Z depth test and write, no culling), descriptor set, one small quad per opaque texel; `RecordDraw` with `Program.GetRenderCamera()`, skipping the wearer's own reflection probe and stopping (logged once) if the pass's sample count or depth format no longer matches the pipeline. `TryComputePartEgo` / `ComposeModel`: the part-frame quad matrix. Static `Draws` / `ProbeSkips` / `TargetMismatches` counters. |
| `ThugLifeRenderManager.cs` | The entry list and the GPU resources, built lazily on the first `Add` (never at mod load: `Program.OffscreenTarget` does not exist yet). `Update(dt)` advances slides and removes entries whose slide away has landed. Static `Instance` / `Active` for the postfix. |
| `ThugLifeRenderPatches.cs` | `Apply(harmony)` / `Remove(harmony)`: a postfix on `SuperMeshRenderSystem.RenderMainPass` (runs once per rendered viewport) that calls this copy's manager, and a prefix on `Program.Dispose` that frees this copy's GPU objects while the game still has its Vulkan device. A second `Apply` is a no-op. |
| `ThugLifeEntry.cs` | One pair: vehicle, part, position / rotation (degrees) in the part's frame, width / height in metres, visibility, optional slide. |
| `ThugLifeSlide.cs` | One-shot position animation, ease-out `1 - (1 - t)^2`; `RemovesEntry` for a slide away. |
| `KittenGlassesPreset.cs` | The kitten pose: rest `0.251, 0, -0.761`, unscience's start `0.251, 0, -2`, rotation `-90, 0, 90`, `0.975` x `0.2` m, 1.2 s slide; `Anchor(kitten)` (the root part, the MMU backpack), `CreateEntry`, `OffscreenPoint` (the first point along the slide axis, past unscience's start, where the whole quad is outside a camera's view). |
| `KittenGlassesToggle.cs` | One pair switched on and off: `TurnOn(kitten)` slides it in from off-screen, `TurnOff()` slides it back off-screen (same 1.2 s ease-out) and the manager drops it as it lands; turning on again mid-slide turns it round; `Clear()` removes it at once. |
| `img/thuglife.png` | The reference art the pattern was drawn from. Not compiled in or shipped: the texture is generated from the pattern, so consumers have no asset to embed. |

## Using it

Import the props after the project's own `HostAssembly` items (it adds Brutal.Core, Numerics, Memory, Vulkan,
Vulkan.Abstractions, Vulkan.Vma, Planet.Render.Core and KSA when missing, and turns on unsafe code); the project
needs `UseHarmony`.

```xml
<Import Project="$(RepoRoot)shared/ThugLife/ThugLife.props" />
```

1. Construct one `ThugLifeRenderManager(tag)` (the tag prefixes its log lines and names its GPU objects).
2. `ThugLifeRenderPatches.Apply(harmony)` with the mod's own Harmony instance.
3. Every frame, on the game thread with real (UI) time: `manager.Update(dt)`.
4. Add pairs: `manager.Add(entry)` (false with `LastError` when the renderer cannot come up), or for a kitten a
   `KittenGlassesToggle(manager)`.
5. Unload: `ThugLifeRenderPatches.Remove(harmony)`, then `manager.Dispose()`. When the game quits, StarMap unloads
   mods after the device is gone; the prefix has disposed the manager by then, and this step does nothing.

| Consumer | What it adds |
| --- | --- |
| unscience (`mods/unscience/thug-life.lib`, tag `thug-life`) | `ThugLifeSubmod`: the panel (create form, per-pair tuning, the one-click **animate thug** button, which starts at the preset's fixed `StartPosition`), the `thug-life` save participant, the harness command `unscience.thugLife`. The standalone `thug-life/` development host uses the same library. |
| spacecat-spiff (`src/Game/SpiffThugLife.cs`, tag `spacecat-spiff`) | The window's **Thug Life** toggle: `KittenGlassesToggle` on the flown EVA kitten, slides driven with real time after every frame, cleared on world change and unload, not saved; `spiff.state`.thugLife and `spiff.thugLife` for the harness. |

## Two copies in one game

Each consumer compiles its own copy with its own statics (`Instance`, `Active`, counters, the installed
Harmony), so the copies never share state: each builds its own pipeline, texture and buffers (no shared native
state), and each mod's postfix on `RenderMainPass`, installed under that mod's Harmony id, draws only its own
manager's entries. A kitten given a pair by both mods shows both (drawn in the same place). `Remove` unpatches
only this copy's postfix. If one copy's renderer faults it disables only itself.

## Rules worth keeping

* GPU init stays lazy (first `Add`); see above.
* The MVP uses the camera of the viewport being rendered (`Program.GetRenderCamera()`), not the main camera:
  `RenderMainPass` also runs for the crew portraits and the reflection probes.
* The stock `UnlitMeshFrag` writes alpha 1, so transparency is geometry: transparent texels emit no quad.
* `OffscreenPoint` measures against the main camera when a slide starts; the point is in the part's frame, so it
  rides along with the kitten while the slide plays.
* Entries on a disposed vehicle are skipped when drawing (`KittenGlassesToggle` also drops them).

Game seams: `SuperMeshRenderSystem.RenderMainPass`, `Program.Dispose`, `Program.OffscreenTarget` (`SetupGraphicsPipeline`, `Samples`,
`DepthFormat`), `Program.RenderedViewport` (`ViewportType.ReflectionProbe`, `OffscreenTarget`),
`Program.GetRenderCamera()` / `GetMainCamera()`, `Camera.MVP.viewProjection`, `Camera.EgoToClip`, `Camera.Following`,
`Vehicle.GetMatrixAsmb2Ego`, `Part.PositionEgo`, `Part.Asmb2Ego`, `RenderingPresets.ReverseZDepthStencil`,
`UnlitMeshVert` / `UnlitMeshFrag`, `SimpleVkTexture`, `KittenEva`, `PartTree.Root`. They are mapped in
[`docs/upgrade-ksa/mods/shared.md`](../../docs/upgrade-ksa/mods/shared.md).

A change here rebuilds and re-releases every consumer (their workflows list `shared/ThugLife/**`).
