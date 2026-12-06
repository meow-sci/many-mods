# TerminalKit

A reusable terminal grid renderer for apps on the BRUTAL engine (Kitten Space Agency is one). Game-agnostic:
nothing here references KSA; the host supplies the device, the command buffer and the frame.

| Project | What | Depends on |
| --- | --- | --- |
| `TerminalKit.Model` | Frame types (`TerminalFrame`, `FrameRow`, `FrameCell`, colours, images) | nothing |
| `TerminalKit.Text` | Pure CPU text engine: FreeType/HarfBuzz (native `fontstack`), fallback, sprite glyphs, the app-wide glyph stores (`GlyphAtlas` R8 and RGBA8, `GpuGlyphStore` hb-gpu blobs) and per-terminal `GridGeometry` (48-byte `GridInstance` quads, backgrounds first) | Model, `fontstack` |
| `TerminalKit.Brutal` | GPU half on BRUTAL Vulkan: runtime-compiled shaders, pipelines, host-visible mirrors of the glyph stores, per-grid instance buffers, the draw call and an ImGui bridge | Text, BRUTAL assemblies |

## Wiring TerminalKit.Brutal

```csharp
// Once, on the render thread, after the device exists (KSA: Renderer.Device / Renderer.Allocator).
var renderer = new TerminalGridRenderer(device, vmaAllocator, maskAtlas, colorAtlas, glyphStore,
    new TerminalGridRendererOptions { FramesInFlight = 2 });
var grid = renderer.CreateGrid();                 // one per terminal; Dispose() with the terminal

// Every frame, before any draw (idempotent per frameNumber, so several hooks may call it).
renderer.BeginFrame(frameNumber);                 // KSA: Renderer.FrameCount
// ... update terminals: build GridGeometry (may add glyphs to the shared stores) ...

// Screen, inside an ImGui window (UI code):
ImGuiGridBridge.Attach(renderer);                 // once
ImGuiGridBridge.ContextResolver = ReadBackendState;   // once (see below), or BeginRender/EndRender
ImGuiGridBridge.AddGrid(ImGui.GetWindowDrawList(), grid, geometry, originInDisplayCoords);

// World, inside the host's scene dynamic-rendering scope (host sets viewport/scissor first):
var target = new GridDrawTarget(colorFormat, depthFormat, samples, GridTargetKind.WorldDepthTested);
renderer.Draw(commandBuffer, target, grid, geometry, gridToClip, clipRect, brightness: 4f);
```

**ImGui context.** BRUTAL ImGui backends do not pass the command buffer to draw callbacks. Either open a
scope around the backend's render call (`BeginRender(...)` / `EndRender()`, e.g. a Harmony prefix and
postfix), or set `ContextResolver`. In KSA, `ImGuiBackendVulkanImpl.RenderDrawData` publishes its
`RenderState` through `ImGui.GetPlatformIO().Renderer_RenderState` during callbacks, so the resolver is:
cast it to `ImGuiBackendVulkanImpl.RenderState*`, return false if null, else `CommandBuffer`, `ColorFormat`,
`DepthFormat`, `SampleCount`, `DisplayPos = ClipOffset`, `FramebufferScale = ClipScale`,
`DisplaySize = FramebufferSize / ClipScale`. That works for every viewport and backend instance. Build
screen geometry at framebuffer resolution (font size times the framebuffer scale) and keep `scale` 1:
grid pixels land on whole framebuffer pixels and atlas sampling is exact.

**Transforms** are row-vector (`v * M`), grid pixels (origin top-left, y down) to clip space.
**Colour:** instances carry sRGB RGBA8; screen targets get gamma colour (hardware-encoded `_SRGB`
attachments get linear), world targets linear premultiplied times `brightness`; `LinearCorrect` instances
use Ghostty's linear-corrected alpha against their `Bg`.

## Frame and threading rules

* Render thread only, everything: building grids, `BeginFrame`, `Sync`, `Draw`, ImGui callbacks.
* `BeginFrame` once per frame before any draw. When frame N begins, frames up to N - `FramesInFlight` must
  have completed on the GPU; per-grid buffers ring over `FramesInFlight + 1` slots.
* A grid's instances are copied at most once per frame (first draw). Do not rebuild a geometry between its
  draws in one frame; a mid-frame rebuild shows next frame.
* The glyph stores are append-only between clears, so their mirrors update in place with no GPU wait;
  growth or a clear makes a new buffer and descriptor set, the old ones freed `FramesInFlight + 1` frames
  later. One `TerminalGridRenderer` per set of stores (it owns their dirty ranges).
* Zero managed allocations per frame in steady state; buffers and sets are created only on growth.
* `Dispose()` needs a live, idle device. At process shutdown, after the host destroyed the device, do not
  dispose (an access violation in the driver cannot be caught).

## GPU layout

* Set 0 (fragment): binding 0 R8 atlas `uint[]` (byte `x&3` of word `(y*W+x)>>2`), binding 1 RGBA8 atlas
  `uint[]` (one texel per word, R in the low byte), binding 2 hb-gpu store `uvec2[]` (RGBA16I texels).
* Set 1 (vertex): binding 0 `GridInstance[]` (48 bytes, std430), read by `gl_InstanceIndex`; six vertices
  per quad from `gl_VertexIndex`, `Draw(6, count)`.
* Push constants (112 bytes, both stages): `mat4 transform; vec4 clip; vec4 params (x brightness);
  uvec4 info (x mode: 1 linear output, 2 bilinear; y R8 width; z RGBA width)`.
* hb-gpu GLSL (HarfBuzz's `hb-gpu-fragment`, `-draw-fragment`, `-paint-fragment`) comes from
  `fs_gpu_shader` at runtime and is included textually, its `isamplerBuffer` atlas declaration replaced by
  the storage buffer and an `hb_gpu_fetch` that unpacks a `uvec2` to `ivec4`.
* Buffers are allocated through VMA directly (`HOST_ACCESS_SEQUENTIAL_WRITE | MAPPED`, prefer device-local):
  persistently mapped, host-visible, device-local where the GPU allows (ReBAR, unified memory).
