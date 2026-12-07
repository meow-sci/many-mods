# TerminalKit

A reusable terminal grid renderer for apps on the BRUTAL engine (Kitten Space Agency is one). Game-agnostic:
nothing here references KSA; the host supplies the device, the command buffer and the frame.

| Project | What | Depends on |
| --- | --- | --- |
| `TerminalKit.Model` | Frame types (`TerminalFrame`, `FrameRow`, `FrameCell`, colours, images); `FrameRow.Version` with the process-wide `FrameRow.NewVersion()` | nothing |
| `TerminalKit.Text` | Pure CPU text engine: one `TextEngine` per app (FreeType/HarfBuzz through the native `fontstack`, fallback chain, sprite glyphs, the app-wide glyph stores `GlyphAtlas` R8 and RGBA8 and `GpuGlyphStore` hb-gpu blobs) and one `GridBuilder` per terminal producing its `GridGeometry` (48-byte `GridInstance` quads, backgrounds first, kitty image quads in three z layers, split into `GridRun`s); `Images/`: `ImagePixels` (premultiply, downscale) and `ImageResidency<T>`, the GPU-free image texture policy (budget, eviction, resend requests) | Model, `fontstack` |
| `TerminalKit.Brutal` | GPU half on BRUTAL Vulkan: runtime-compiled shaders, pipelines, host-visible mirrors of the glyph stores, per-grid instance buffers, image textures (`ImageTextureStore`), the draw call and an ImGui bridge | Text, BRUTAL assemblies |

Build and test: `dotnet test libs/TerminalKit/TerminalKit.slnx -c Release` (`tests/TerminalKit.Text.Tests`;
no GPU needed). The `fontstack` natives come from the release pinned in `natives/fontstack/FontStack.props`:
`TerminalKit.Text` downloads them on its first build and carries all three platforms in its output; a host's
distribution stages `@(FontStackNative)` flat beside the DLLs and ships `@(FontStackLicense)`. The sprite
glyphs are ported from Ghostty (MIT): a host ships Ghostty's license with them.

## Wiring TerminalKit.Text

```csharp
// Once, on the render thread.
var engine = new TextEngine();                    // TextEngineOptions: atlas/store sizes, SystemFallback
engine.Library.RegisterFamily("Hack", regular, bold, italic, boldItalic);   // first family = default
engine.Library.AddFallback(symbolsFont);          // searched in order, before system fonts
engine.Library.AddFallback(colourEmojiFont);

// Per terminal and surface (Screen: atlas bitmaps; World: hb-gpu outlines).
var builder = new GridBuilder(engine, GridSurface.Screen);

// Every frame. Returns true when GridGeometry changed (its Version moved).
var fonts = new FontSetOptions { Family = "Hack", PixelSize = pointSize * framebufferScale };  // cache it
var style = new GridStyle { ForegroundOpacity = 1f, BackgroundOpacity = 1f, CursorBlinkOn = blinkOn, Focused = focused };
builder.Build(frame, fonts, style);
GridGeometry geometry = builder.Geometry;         // builder.Fonts.Metrics: cell size for layout
```

* **Frame writers** set `row.Version = FrameRow.NewVersion()` on every row they rewrite (cells, selection or
  flags). A row is rebuilt only when its version, selection range or the cursor column on it changed, or a
  global input did (font set, a store's generation, `GridStyle`, columns, default colours).
* `GridStyle`: `ForegroundOpacity` (text, decorations, cursor), `BackgroundOpacity` (cell backgrounds),
  `FillBackground` + `FillOpacity` (one default-background quad under the whole grid, for panels with no
  window behind; its alpha is `FillOpacity`), `SelectionColor`, `CursorBlinkOn`, `Focused` (unfocused =
  steady hollow box), `LinearCorrect` (Ghostty's linear-corrected text alpha; use it for linear / world
  targets), `Ligatures` (the one ligature switch). A style change rebuilds every row, except
  `CursorBlinkOn` and `Focused`: they only change the cursor, which is built apart from the rows.
* `FontSetOptions` are pooled by value in the engine (one `FontSet` and screen glyph cache each); call
  `TextEngine.TrimFontSets(unusedFrames)` once per frame to drop sets no grid has built with for that
  many calls (after a font-size or DPI change).
* System fallback runs a background thread; a cell waiting for it draws blank until the answer arrives,
  then rebuilds automatically.

## Wiring TerminalKit.Brutal

```csharp
// Once, on the render thread, after the device exists (KSA: Renderer.Device / Renderer.Allocator).
var renderer = new TerminalGridRenderer(device, vmaAllocator, maskAtlas, colorAtlas, glyphStore,
    new TerminalGridRendererOptions
    {
        FramesInFlight = 2,
        UploadQueue = graphicsQueue,              // required: image uploads are submitted here (KSA: Renderer.Graphics)
        MaxAnisotropy = 8f,                       // image sampler; 1 = off
        Images = new ImageResidencyOptions { BudgetBytes = 96L << 20 },   // optional; settable at run time
    });
var grid = renderer.CreateGrid();                 // one per terminal; Dispose() with the terminal (frees its images)

// Every frame, before any draw (idempotent per frameNumber, so several hooks may call it).
renderer.BeginFrame(frameNumber);                 // KSA: Renderer.FrameCount
// ... update terminals: hand each frame's images to its grid, then build GridGeometry ...
if (grid.UpdateImages(frame))                     // uploads frame.NewImages, frees frame.DroppedImageIds
    terminal.ResendImages();                      // a placed image has no texture: decode it again
builder.Build(frame, fonts, style);

// Screen, inside an ImGui window (UI code):
ImGuiGridBridge.Attach(renderer);                 // once
ImGuiGridBridge.ContextResolver = ReadBackendState;   // once (see below), or BeginRender/EndRender
ImGuiGridBridge.AddGrid(ImGui.GetWindowDrawList(), grid, geometry, originInDisplayCoords);

// World, inside the host's scene dynamic-rendering scope (host sets viewport/scissor first):
var target = new GridDrawTarget(colorFormat, depthFormat, samples, GridTargetKind.WorldDepthTested);
renderer.Resources.SetSceneOutputLut(inverseToneCurve);  // optional: whenever the host's tone mapping changes
renderer.Draw(commandBuffer, target, grid, geometry, gridToClip, clipRect, brightness: 1f);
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

**Measuring.** `ImGuiGridBridge.DrawObserver` (an `IGridDrawObserver`) is called around every grid draw the
bridge records, inside the draw callback with the command buffer being recorded: `BeforeDraw` returns a
token, `AfterDraw` gets it back (also when recording threw). A host opens its profiler zones there (CPU
time, GPU timestamps); purrTTY puts the windows' grids into KSA's profiler this way. It must not allocate.

**Transforms** are row-vector (`v * M`), grid pixels (origin top-left, y down) to clip space.
**Colour:** instances carry sRGB RGBA8; screen targets get gamma colour (hardware-encoded `_SRGB`
attachments get linear), world targets linear premultiplied. On a world target with a **scene output LUT**
(`TerminalGpuResources.SetSceneOutputLut`) each channel's display-linear value times `brightness` is
mapped through it to the scene value the host's post-processing (exposure, tone mapping) displays as
that colour, so a panel shows its authored colours; entry `i` of `n` stands for display value
`(i/(n-1))^2`, interpolated per channel. Without one, world colours are the linear value times
`brightness`. `LinearCorrect` instances use Ghostty's linear-corrected alpha against their `Bg` (with the
LUT: the alpha whose scene-space blend displays the luminance of a gamma-space blend).
**Outline anti-aliasing** uses hb-gpu's Slug coverage with the pixel footprint along each em axis
taken as the length of that axis's screen gradient (`tk_draw`), not `fwidth`, which overstates it (up
to 2x) on rotated or obliquely viewed panels and blurs them. **Letterboxing:** `GridStyle.FillPaddingX/Y`
extend the default-background fill past the grid (unclipped) to cover bars beside a fitted grid.

## Frame and threading rules

* Render thread only, everything: building grids, `BeginFrame`, `Sync`, `Draw`, ImGui callbacks (the one
  exception is the system font search's own worker thread).
* `BeginFrame` once per frame before any draw. When frame N begins, frames up to N - `FramesInFlight` must
  have completed on the GPU; per-grid buffers ring over `FramesInFlight + 1` slots.
* A grid's instances are copied at most once per frame (first draw). Do not rebuild a geometry between its
  draws in one frame; a mid-frame rebuild shows next frame.
* The glyph stores are append-only between clears, so their mirrors update in place with no GPU wait;
  growth or a clear makes a new buffer and descriptor set, the old ones freed `FramesInFlight + 1` frames
  later. One `TerminalGridRenderer` per set of stores (it owns their dirty ranges).
* Zero managed allocations per frame in steady state; buffers and sets are created only on growth.
* **Images.** `TerminalFrame.NewImages` (RGBA8, straight alpha, with a `ContentHash`) are uploaded when a
  grid takes the frame (`UpdateImages`), their pixel arrays dropped. Uploads never wait: they are recorded
  into a command buffer of `UploadQueue` and submitted (no fence) before the next draw or frame start, which
  must therefore be the queue the grid is drawn on, or one ordered before it. Textures are keyed by grid and
  image id; one an app placed or drew stays resident, one unused for `EvictAfterFrames` is freed, the least
  recently drawn go first over `BudgetBytes`, and on-screen images are never evicted. A placed image with no
  texture makes `UpdateImages` return true (rate-limited): the host must send its pixels again. A frame
  object from a different terminal frees the grid's previous images. Staging buffers and released
  textures are pooled (64 MB and 32 MB caps) and trimmed after 600 idle frames.
* `Dispose()` needs a live, idle device. At process shutdown, after the host destroyed the device, do not
  dispose (an access violation in the driver cannot be caught).

## GPU layout

* Set 0 (fragment): binding 0 R8 atlas `uint[]` (byte `x&3` of word `(y*W+x)>>2`), binding 1 RGBA8 atlas
  `uint[]` (one texel per word, R in the low byte), binding 2 hb-gpu store `uvec2[]` (RGBA16I texels),
  binding 3 scene output LUT `float[]` (a 16-byte placeholder when none is set; a change makes a new
  buffer and set, like a store's growth).
* Set 1 (vertex): binding 0 `GridInstance[]` (48 bytes, std430), read by `gl_InstanceIndex`; six vertices
  per quad from `gl_VertexIndex`, `Draw(6, count)`; with images, one `Draw(6, n, 0, first)` per `GridRun`.
* Set 2 (fragment): binding 0 `sampler2D`, the run's image texture (premultiplied RGBA8, full mip chain,
  linear/clamp/anisotropic, sampled with `textureGrad`), or a 1x1 placeholder for runs without one.
* Push constants (112 bytes, both stages): `mat4 transform; vec4 clip; vec4 params (x brightness);
  uvec4 info (x mode: 1 linear output, 2 bilinear, 4 scene output LUT; y R8 width; z RGBA width; w LUT
  entries)`.
* hb-gpu GLSL (HarfBuzz's `hb-gpu-fragment`, `-draw-fragment`, `-paint-fragment`) comes from
  `fs_gpu_shader` at runtime and is included textually, its `isamplerBuffer` atlas declaration replaced by
  the storage buffer and an `hb_gpu_fetch` that unpacks a `uvec2` to `ivec4`.
* Buffers are allocated through VMA directly (`HOST_ACCESS_SEQUENTIAL_WRITE | MAPPED`, prefer device-local):
  persistently mapped, host-visible, device-local where the GPU allows (ReBAR, unified memory).
