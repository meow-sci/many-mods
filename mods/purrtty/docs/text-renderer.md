---
type: Design
title: "Text renderer (TerminalKit grid, FreeType + HarfBuzz)"
description: "How purrTTY draws terminal text and kitty images with TerminalKit: layers, per-frame data flow for windows and in-world panels, font resolution order, sprite glyphs and their alpha model, atlases and their growth, kitty image textures (uploads, budget, eviction), DPI, zero-allocation rules, threading and GPU memory."
tags: [rendering, vulkan, fonts, freetype, harfbuzz, hb-gpu, sprites, kitty, images, in-world, performance, terminalkit]
resource: ../../../libs/TerminalKit/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T20:20:00Z }
---

# Text renderer

ImGui keeps the windows, focus, keyboard, clipboard, menus and settings, and still draws the window
chrome. It does **not** draw terminal text or kitty images, and terminal fonts are **not** in the ImGui
font atlas. The grid (backgrounds, selection, glyphs, decorations, cursor, kitty images) is drawn by
[TerminalKit](../../../libs/TerminalKit/README.md), a standalone library under `libs/` with no purrTTY or
KSA dependency:

* **Screen** (2D windows): an `ImDrawList` user callback inside the terminal's ImGui window, so the grid
  sits in the window's draw order and is clipped by its clip rect.
* **World** (in-world panels): drawn straight into the scene (main view from `GizmoPassPatch`, after
  bloom; other viewports from `RenderTranslucencyPassPatch`), with glyph outlines evaluated per pixel by
  hb-gpu and colours mapped through the inverse of KSA's tone mapping (gotcha 42). There is no off-screen texture and no second ImGui pass.

libghostty-vt stays the emulator, and the seam is unchanged: `TerminalFrame` out, `ITerminalSurface` in.
The frame types now live in `TerminalKit.Model` (moved out of `purrTTY.Terminal`).

## Layers

```
TerminalKit.Model    TerminalFrame / FrameRow / FrameCell / RgbaColor / cursor / images.
                     FrameRow.Version: per-row content version; FrameRow.NewVersion() is the one
                     process-wide source (GhosttyTerminalSurface sets it on every row it rewrites).
TerminalKit.Text     Pure CPU, unit-tested (tests/TerminalKit.Text.Tests), no GPU/ImGui/KSA types.
  Native/            LibraryImport over the fs_* shim of natives/fontstack (FreeType 2.15.0, HarfBuzz
                     15.2.0 with hb-raster and hb-gpu); FontStackResolver loads the RID's library
                     beside the DLL (module initializer, KSA's mod ALC does not probe reliably).
  Fonts/             FontLibrary (families, fallbacks, faces), FontSet (one family at one pixel size:
                     resolution + CellMetrics), SystemFontFallback (background search), EmojiPresentation.
  Shaping/           ShapeCache: HarfBuzz shaping of ligature words and multi-codepoint clusters.
  Sprites/           SpriteFont: C# port of Ghostty's sprite face as vector paths; CoverageRasterizer.
  Atlas/             GlyphAtlas (R8 mask, RGBA8 colour), ScreenGlyphCache (one per FontSet).
  Gpu/               GpuGlyphStore (hb-gpu blobs), WorldGlyphCache (outlines, COLR paint, sprite paths).
  Grid/              GridBuilder: TerminalFrame -> GridGeometry (48-byte GridInstance quads, GridRun draw calls).
  Images/            ImagePixels (premultiply, box downscale), ImageResidency<T> (texture policy: budget,
                     eviction, resend requests; unit-tested against a fake backend).
  TextEngine         One per app: library, both atlases, hb-gpu store, world cache, shaper, FontSet pool.
TerminalKit.Brutal   Vulkan on BRUTAL: TerminalGridRenderer (shaders, pipelines, Draw), TerminalGpuResources
                     (GPU mirrors of the three stores), GridGpuHandle (per-grid instance buffers, its
                     terminal's images), ImageTextureStore (kitty image textures and uploads),
                     GridDrawTarget, ImGuiGridBridge (the draw-list callback).
purrTTY.Display/Rendering
  TerminalText       purrTTY's one TextEngine (lazy; null + one error log if the natives fail to load).
  TerminalGpu        purrTTY's one TerminalGridRenderer on KSA's device; BeginFrame per KSA FrameCount;
                     the ImGui context resolver.
  TerminalGridView   One terminal's GridBuilder + GridGpuHandle; status-message frames; hands the frame's
                     kitty images to the GPU and asks the surface to resend lost ones.
  ImColors           RgbaColor -> ImGui ABGR u32 for chrome and overlays.
```

## Per-frame data flow

**2D window** (`TerminalWindow.Render`, render thread):

1. `UpdateFontMetrics(Settings.FontSize)` builds `FontSetOptions` at font size times the framebuffer
   scale of the window's viewport (`TerminalText.Options`: rounded to 0.25 px, at least 4 px). It runs
   before `ImGui.Begin`, so the scale is the one `TrackViewportScale` read after the previous frame's
   `Begin` (`io.DisplayFramebufferScale` on the first frame): a window dragged to a monitor with another
   scale is re-rasterized one frame later.
   The cell size comes from the `FontSet`'s metrics without rasterizing anything; ImGui layout, the
   cols/rows count, mouse mapping and the grid snap use the logical cell = pixel cell / scale.
2. `session.Surface.BuildFrame()` produces the `TerminalFrame` (the active tab decodes kitty images;
   background tabs set `DecodeKittyImages = false`).
3. `TerminalGridView.Build(surface, frame, options, style)` first hands the frame's kitty images to the
   GPU (`GridGpuHandle.UpdateImages`, see [Kitty images](#kitty-images)), then runs
   `GridBuilder.Build(frame, options, style)` (`GridStyle`: foreground and cell-background opacity,
   selection colour, cursor blink phase, focus). The blink phase and focus only change the cursor,
   which is built apart from the rows, so a blink rebuilds no row.
4. `TerminalGridView.AddToDrawList` calls `TerminalGpu.BeginFrame()` and `ImGuiGridBridge.AddGrid`, which
   stores the request in a 256-slot ring and adds a callback whose user data is the slot and a sequence
   number (no allocation; a request overwritten before replay is skipped, never drawn wrong).
5. When KSA's `ImGuiBackendVulkanImpl.RenderDrawData` replays the draw list, the callback reads the
   backend's published `ImGui.GetPlatformIO().Renderer_RenderState` (command buffer, colour/depth
   format, samples, clip offset/scale, framebuffer size; `TerminalGpu.ResolveKsaImGui`), sets viewport
   and scissor from the ImGui clip rect, snaps the origin to a whole framebuffer pixel and calls
   `TerminalGridRenderer.Draw` with a `Screen` target. KSA's backend re-applies its own state after
   every callback, so nothing is restored and no Harmony patch is needed.

**In-world panel**:

1. Every game frame `TerminalMod.TickFrame` (from `PostRenderPatch`, else `OnAfterFrame`; gotcha 41) calls
   `InWorldTerminalManager.OnFrame(dt)`, which calls each live instance's `Frame`. That hook also runs
   while the game UI is hidden (F2), when `OnAfterGui` does not run (gotcha 41); `OnAfterGui` keeps only
   the manager UI, and focus and input run in `InWorldInputPatch`, also with the UI hidden. It runs at the end of the frame, which has already rendered,
   so the scene pass draws what this tick built one frame later. `InWorldTerminalInstance.Frame` calls
   `InWorldTerminalRenderer.Tick(record.Cols, record.Rows)`: it
   resizes the session when cols/rows changed (a resize is only this record change: no GPU rebuild, no
   `WaitIdle`), sets the mouse geometry, builds the frame (kitty images decoded, as in a window), and
   builds a `World` grid at the configured font size (no DPI scale: outlines scale continuously, the pixel size
   only sets proportions). Style: `FillBackground` with `FillOpacity = BackgroundOpacity`, cell
   backgrounds at `CellBackgroundOpacity`, text at `ForegroundOpacity`, `LinearCorrect`, and
   `FillPaddingX/Y` from the panel fit so the fill covers the bars beside a letterboxed grid. The grid's
   cols x rows come from the record only; `PanelFit.Compute(gridW, gridH, panelW, panelH)` (purrTTY.Display
   `Rendering/`) keeps the font's proportions on the panel (`InWorldTerminalRenderer.Fit`), centred,
   so the panel's size never resizes the shell. Before the
   shell has started (or when it failed) `BuildStatus` shows the message as a word-wrapped grid.
2. `GizmoPassPatch` (prefix, main viewport; after bloom in flight) or `RenderTranslucencyPassPatch`
   (postfix, secondary viewports, or the main one if the gizmo patch failed) calls
   `RenderTranslucencyPassPatch.RecordPanels`: it refreshes the scene output LUT
   (`KsaSceneOutput.Update`, gotcha 42), opens its own dynamic-rendering scope over the scene colour and
   depth (gotcha 32) and calls `RecordDrawAll(colorFormat, depthFormat, samples)`.
3. `InWorldTerminalInstance.RecordDraw` gets the quad's MVP from `InWorldQuad.TryComputeMvp`, maps grid
   pixels onto the fitted part of the quad's local square, `Scale(sx/W, -sy/H, 1) * Translate(-sx/2,
   sy/2, 0) * mvp` with `sx, sy` from `Fit` (row vectors; grid (0,0) is the grid's top-left corner;
   `ProcessMouse` maps `TryRaycast`'s panel UV through `Fit.TryPanelToGrid`, a bar is off-grid), calls
   `Program.SetViewport` and draws with `GridTargetKind.WorldDepthTested` (reverse-Z `GreaterOrEqual`, no
   depth write) or `WorldOnTop` (always-on-top billboards). It passes `record.Brightness` (default
   `InWorldTerminalRecord.DefaultBrightness = 1`) through `InWorldTerminalRenderer.RecordDraw(cb, target,
   gridToClip, brightness)` and `TerminalGridView.RecordWorld(..., brightness)` to
   `TerminalGridRenderer.Draw`, which puts it in the push constants' `params.x`; with the scene output
   LUT set, the fragment shader multiplies the display-linear colour by it and maps the result through
   the LUT to the scene value KSA's tone mapping shows as that colour (gotcha 42). Screen draws use 1.

**Inside `GridBuilder.Build`**: get the pooled `FontSet` + `ScreenGlyphCache` for the options;
`FontSet.Poll()` (drops resolutions when a fallback face joined or system lookups answered);
`ScreenGlyphCache.Sync()` / `WorldGlyphCache.Sync()` (drop entries of a cleared store). A row is rebuilt
only when its `Version`, selection range or cursor column differ from its cache, or a global key changed
(font set and its version, the three store generations, the whole `GridStyle`, cols, default colours).
Then the cursor (a separate tail list), the kitty image quads (rebuilt only when the placements, cell
size, grid size or opacity change; a re-scanned but equal placement array costs one compare) and, if
anything changed, `Assemble` concatenates the fill, images under the backgrounds, every row's
backgrounds, images under the text, every row's foregrounds, the cursor tail and images over the text
into `GridGeometry`, splits that into `GridRun`s (one per image stretch) and bumps its `Version`. Backgrounds are merged runs of equal non-default colour; ligature words are runs of printable
ASCII cells of one bold/italic style, never including the cursor cell, shaped only when they contain
punctuation and the face has ligatures.

**Inside `TerminalGridRenderer.Draw`**: `TerminalGpuResources.Sync()` copies dirty atlas rows / store
texels into the mirrors (or makes new mirrors on growth or a clear); `GridGpuHandle.Prepare` copies the
instances into this frame's slot only on the first draw of the frame and only if `GridGeometry.Version`
changed (the slot keeps the runs that match its copy); then pipeline (cached per `GridDrawTarget`),
descriptor sets (set 2: a 1x1 placeholder texture), 112-byte push constants and `Draw(6, count)`; a grid
with images draws run by run instead, binding each image's texture as set 2 (an image without a texture
yet is skipped). Pending image uploads are submitted first.

## Kitty images

Kitty graphics images are quads of the grid (`GridInstanceKind.Image`), sampled from one texture per
image, on screen and in the world alike.

* **Placement to quad** (`GridBuilder`): the placement's rendered size is `PixelWidth x PixelHeight` in
  the terminal's cell pixels (`CellPixelWidth/Height`, the cell size the engine resolved it against),
  scaled to the font's cell size, so an image placed without `c=`/`r=` keeps its natural size instead of
  stretching over its last cell. The kitty `X=`/`Y=` in-cell offset (`OffsetX/OffsetY`, cell pixels) shifts
  the quad the same way. The source crop is normalised by `ImageWidth/ImageHeight`. Quads are
  clipped to the grid with the crop clipped to match (an image scrolled half off the top). Kitty's z
  splits them into three layers: z < -1073741824 under the cell backgrounds, z < 0 under the text, the
  rest over it; within a layer by z, stable. Opacity = `ForegroundOpacity`.
* **Textures** (`ImageTextureStore`): premultiplied RGBA8, device-local, full mip chain, sampled with
  `textureGrad` (derivatives taken in uniform control flow) through a linear, clamp-to-edge,
  anisotropic (8x in purrTTY) sampler, so a panel far away or at an angle stays clean. The Color-kind
  linear conversion and the world brightness apply as for emoji. Images larger than 2048 px are halved
  until they fit (box filter over premultiplied pixels).
* **Uploads never wait**: `ImagePixels.WritePremultiplied` writes straight into a pooled host staging
  buffer; the copy to mip 0, the blits down the chain and the barrier to shader reads are recorded into
  a command buffer of KSA's graphics queue (`TerminalGridRendererOptions.UploadQueue = Renderer.Graphics`)
  and submitted without a fence before the next grid draw or frame start, i.e. before the frame that
  samples them. The first barrier (from fragment-shader reads) orders an in-place update after earlier
  frames' reads. Command buffers, staging buffers and released textures go through the retire queue;
  staging buffers (64 MB) and released textures (32 MB) are pooled for reuse and trimmed after ~10 s idle.
* **Residency** (`ImageResidency<ImageTexture>`, renderer-wide, keyed by grid and image id, since ids are
  per terminal): a new id gets a texture; the same id with new pixels is re-uploaded in place when the
  size matches (a video stream reuses one texture and one staging buffer); the same content hash (an
  image scrolled back into view) uploads nothing. Pixel buffers are dropped right after upload.
  Placed images count as used every build; an image nobody drew or placed for 300 frames (deleted,
  scrolled away, hidden) is freed, and whenever the total would pass the budget (default 96 MB,
  Window menu "Kitty image memory") the least recently drawn images not drawn in the last two frames go
  first. Images on screen are never evicted.
* **Resend**: when a placed image has no texture (evicted while its window was hidden, a window that
  switched tabs, a failed upload), `UpdateImages` returns true and `TerminalGridView` calls
  `ITerminalSurface.ResendImages()`, which clears the surface's content hashes so the next scan decodes
  every visible image again; at most once per 120 frames per grid. A grid fed a different terminal's
  frame (tab switch) frees the previous terminal's textures first.
* **Teardown**: disposing a `GridGpuHandle` (window closed, in-world panel removed) frees its textures.
  A kitty delete that frees the image's data (`a=d` with an upper-case target such as `d=I`, `d=A`)
  reaches the GPU as `TerminalFrame.DroppedImageIds` and frees the texture in the same frame, so an
  app streaming frames under fresh ids holds one or two textures, not the budget. A delete that keeps
  the data (`d=i`, `d=a`) only removes the placement; that texture ages out after 300 frames.
* **Measured** (harness `kitty` scenario, macOS arm64): 1200 frames of a new 512x512 image every
  frame end at working set -0.1 MB, GC heap +0.5 MB, device memory +0, with zero textures, staging
  and pooled bytes left once the images are cleared.

## Font resolution order

`FontSet.ResolveUncached`, after Ghostty:

1. **Sprite font** for covered codepoints (single codepoints only, not clusters).
2. **Emoji presentation** (FE0F, ZWJ/keycap sequences, skin tones, flags, default-emoji codepoints): a
   bundled colour fallback that covers it, then a system colour face. With neither, it continues as text.
3. The family's **style face** (bold/italic slot), then its **Regular** face with synthetic bold/italic
   (FreeType embolden/oblique on screen, HarfBuzz synthetic bold/slant in hb-gpu).
4. **Bundled fallbacks**, monochrome first, then colour ones. purrTTY registers JetBrainsMono Nerd Font
   Mono, then `TerminalFonts/Fallback/Noto-COLRv1.iamttf` (`TerminalText.Create`).
5. **System fonts** (`SystemFontFallback`): queued once per codepoint and answered by a background thread
   with its own FreeType context, which indexes the platform font folders (curated list first). While it
   is pending the cell draws blank; the answer bumps `ResultVersion`, `Poll` drops the cache and rows
   rebuild. A found face joins the fallback list.
6. The primary face's **.notdef** box.

Clusters resolve to the first face that has every non-joiner codepoint. Bundled families come from
`PurrTTYFontManager`'s registry; the first registered family is the default.

## Glyph sources

| | Screen | World |
| --- | --- | --- |
| Text | FreeType at the exact pixel size, light hinting (default), grayscale AA, into the R8 atlas; nearest sampling | hb-gpu outline (font units, any scale and angle), `Outline` instance; synthetic bold/slant are baked into the blob by HarfBuzz (`GpuStyle`), so the shader adds nothing |
| Colour (emoji) | hb-raster paint (COLR, or CBDT/sbix via libpng) into the RGBA8 atlas, re-rendered smaller if it overflows the cell span, centred | hb-gpu COLR paint program fitted into the span (`Paint`); a bitmap-only colour font falls back to the RGBA8 atlas entry, sampled bilinearly |
| Sprites | `SpriteFont.Rasterize`, pixel-snapped, into the R8 atlas | `SpriteFont` paths through hb-gpu's path API, one `Outline` instance per layer |

## Sprite glyphs and their alpha model

`SpriteFont` covers box drawing, block elements, some geometric shapes, Braille, Powerline, branch
drawing and Symbols for Legacy Computing (plus Supplement), with Ghostty's ranges and geometry. A glyph is
one or more **layers**, each with an alpha: the shades (U+2591-2593 and the legacy medium shades) are solid
geometry at 0x40/0x80/0xC0, and U+1FB91, U+1FB92, U+1FB94 are two layers (medium shade + solid half).

* **Screen**: metrics are pixel-snapped (`SpriteMetrics.ForCell(..., pixelSnap: true)`, light line =
  ceil of the underline thickness, heavy = 2x). `ScreenGlyphCache.GetSprite` rasterizes into a scratch
  buffer with a margin of `SpriteFont.MaxOverhang` (0.25 cell) on every side, because diagonals, rounded
  corners and Powerline separators draw slightly past the cell, then trims to the inked rows and columns
  and stores the result with its offset. `Rasterize` bakes the layer alphas into the coverage (layer 0
  replaces, later layers take the max), exactly like Ghostty's atlas.
* **World**: `WorldGlyphCache.GetSprite` draws in continuous coordinates (`pixelSnap: false`, cell size
  in pixels) and feeds the path to hb-gpu in units of sprite pixels x 16 (y up), with
  `round(pixelSize x 16)` as the blob's units per em. Every shape is scaled by `(w + 1) / w`,
  `(h + 1) / h` about the cell centre, i.e. grown by 0.5 px per side, so neighbouring cells overlap
  instead of leaving an anti-aliased seam. Each layer is a separate instance whose colour alpha is
  multiplied by `SpriteFont.LayerAlpha`; the pen is the cell's bottom-left at scale 1/16.

## Atlases and growth

* `GlyphAtlas`: fixed width, height doubling up to a maximum, skyline (bottom-left) packing with a
  1-texel padding; positions never move. Mask (R8) 1024 x 256 -> 4096; colour (RGBA8) 512 x 256 -> 2048.
  `GpuGlyphStore`: 8-byte texels, 64 Ki -> 2 Mi texels, capacity doubling. These are `TextEngineOptions`
  defaults.
* All three are append-only between clears, so the GPU mirrors update in place with no GPU wait. A
  height/capacity change or a clear makes a new mirror buffer and descriptor set; the old ones are
  retired.
* Full at the maximum: the cache that failed `Clear()`s the store (bumping its `Generation`) and retries
  the glyph. Every cache keyed on the old generation drops its entries on its next `Sync`.
* `GridBuilder` puts the generations in its global key and runs its row loop at most twice: if a store's
  generation changed during the first pass, rows built earlier point at stale positions, so it syncs and
  rebuilds everything once more against the fresh store.
* Glyphs are shared: one atlas pair and one hb-gpu store for every terminal; one `FontSet` and screen
  cache per (family, pixel size, options), so terminals at the same size rasterize each glyph once; hb-gpu
  blobs are size-independent.

## DPI

Screen grids are built in framebuffer pixels (font size x framebuffer scale) and drawn with scale 1 and a
pixel-snapped origin, so each atlas texel lands on one framebuffer pixel and nearest sampling is exact. A
scale other than 1 (`ImGuiGridBridge.AddGrid(scale:)`) switches the atlases to bilinear. purrTTY reads
the scale from the window's viewport (`ImGuiViewport.FramebufferScale`); the callback maps with the replaying viewport's own
`ClipScale`. World grids ignore DPI.

## Zero-allocation rules

Steady state allocates nothing per frame: an unchanged frame costs one key compare per row and leaves
`GridGeometry.Version` alone. Per-row `InstanceList`s, `GridGeometry`, codepoint scratch, shape-cache
arenas and glyph caches keep their arrays and grow by doubling; cache keys are packed integers or
value-type records; the fs_* API is blittable `LibraryImport`; the ImGui resolver delegate is cached in
a static (a method group converted per call would allocate); bridge requests live in a preallocated
ring. Allocation happens only on growth, new glyphs/shapes, font changes, a status message change and
system-font answers. Keep it that way: no LINQ, closures, boxing or per-frame strings on these paths.

## Threading

Render thread only (KSA's main thread, which also builds ImGui and records the scene): `TextEngine`,
`GridBuilder`, `BeginFrame`, `Draw`, the ImGui callbacks. The exceptions are `SystemFontFallback`'s
worker (its own FreeType context; results cross through concurrent dictionaries) and
`FrameRow.NewVersion()` (interlocked). `TerminalGridRenderer.BeginFrame(Renderer.FrameCount)` is
idempotent per frame, so the window and the in-world path both call it before queuing or recording.

## GPU memory

* Every buffer is a VMA storage buffer, `HOST_ACCESS_SEQUENTIAL_WRITE | MAPPED`,
  `AUTO_PREFER_DEVICE`, host-visible: persistently mapped, device-local where the GPU allows
  (ReBAR, unified memory), never host-cached. BRUTAL's `IBufferAllocator` is bypassed because its
  host-visible mapping picks host-cached memory. The glyph atlases are `uint[]` storage buffers that the
  fragment shader indexes directly (bilinear filtering, where used, is done in the shader). The only
  images are kitty image textures (device-local, see [Kitty images](#kitty-images)), their host staging
  buffers (`AUTO_PREFER_HOST`) and one sampler.
* Per grid: one instance buffer and descriptor set per frame slot (`FramesInFlight + 1`, KSA's
  `MaxFramesInFlight` + 1), power-of-two capacity, at least 256 instances (12 KB).
* Nothing waits on the device in steady state or on teardown: replaced or disposed buffers and sets are
  retired and freed `FramesInFlight + 1` frames later (`BeginFrame`). Closing an in-world terminal or a
  window just disposes its `GridGpuHandle`.
* Shutdown: the mod unloads after KSA destroyed the device, so `TerminalMod` calls
  `TerminalGpu.Shutdown(freeGpu: false)` (drops the renderer without touching Vulkan) and
  `TerminalText.Shutdown()` (CPU only). See gotcha 26.
* Shaders are GLSL compiled at runtime with BRUTAL's shaderc once per process; the hb-gpu GLSL comes from
  `fs_gpu_shader`. Without it, `HbGpuAvailable` is false and outline/paint instances (all world text)
  draw nothing; the log says so at startup.

## Known gaps

* Kitty Unicode-placeholder (virtual) placements are not drawn.
* A decoded image is a fresh managed array per changed frame (`DecodeImage`), so a video stream allocates
  on the large object heap at its frame rate until GC; the GPU side reuses everything.
* Glyphs of a trimmed font set stay in the shared atlases until an atlas fills and restarts its
  generation. `TerminalMod.TickFrame` calls `TerminalText.TrimUnused()` (`TrimFontSets(3600)`), which
  drops sets unused for about a minute; a window hidden longer than that (game UI off) gets a new set and
  re-rasterizes when it is shown again.
