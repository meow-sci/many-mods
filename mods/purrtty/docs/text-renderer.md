---
type: Design
title: "Text renderer (TerminalKit grid, FreeType + HarfBuzz)"
description: "How purrTTY draws terminal text with TerminalKit: layers, per-frame data flow for windows and in-world panels, font resolution order, sprite glyphs and their alpha model, atlases and their growth, DPI, zero-allocation rules, threading and GPU memory."
tags: [rendering, vulkan, fonts, freetype, harfbuzz, hb-gpu, sprites, in-world, performance, terminalkit]
resource: ../../../libs/TerminalKit/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T20:20:00Z }
---

# Text renderer

ImGui keeps the windows, focus, keyboard, clipboard, menus and settings, and still draws the window
chrome and kitty images. It does **not** draw terminal text, and terminal fonts are **not** in the ImGui
font atlas. The grid (backgrounds, selection, glyphs, decorations, cursor) is drawn by
[TerminalKit](../../../libs/TerminalKit/README.md), a standalone library under `libs/` with no purrTTY or
KSA dependency:

* **Screen** (2D windows): an `ImDrawList` user callback inside the terminal's ImGui window, so the grid
  sits in the window's draw order (between the two kitty image layers) and is clipped by its clip rect.
* **World** (in-world panels): drawn straight into the scene from `RenderTranslucencyPassPatch`, with
  glyph outlines evaluated per pixel by hb-gpu. There is no off-screen texture and no second ImGui pass.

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
  Grid/              GridBuilder: TerminalFrame -> GridGeometry (48-byte GridInstance quads).
  TextEngine         One per app: library, both atlases, hb-gpu store, world cache, shaper, FontSet pool.
TerminalKit.Brutal   Vulkan on BRUTAL: TerminalGridRenderer (shaders, pipelines, Draw), TerminalGpuResources
                     (GPU mirrors of the three stores), GridGpuHandle (per-grid instance buffers),
                     GridDrawTarget, ImGuiGridBridge (the draw-list callback).
purrTTY.Display/Rendering
  TerminalText       purrTTY's one TextEngine (lazy; null + one error log if the natives fail to load).
  TerminalGpu        purrTTY's one TerminalGridRenderer on KSA's device; BeginFrame per KSA FrameCount;
                     the ImGui context resolver.
  TerminalGridView   One terminal's GridBuilder + GridGpuHandle; status-message frames.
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
2. `session.Surface.BuildFrame()` produces the `TerminalFrame`.
3. Kitty images with z < 0 are added to the draw list (`KittyImageRenderer`).
4. `TerminalGridView.Build` runs `GridBuilder.Build(frame, options, style)` (`GridStyle`: foreground and
   cell-background opacity, selection colour, cursor blink phase, focus). The blink phase and focus only
   change the cursor, which is built apart from the rows, so a blink rebuilds no row.
5. `TerminalGridView.AddToDrawList` calls `TerminalGpu.BeginFrame()` and `ImGuiGridBridge.AddGrid`, which
   stores the request in a 256-slot ring and adds a callback whose user data is the slot and a sequence
   number (no allocation; a request overwritten before replay is skipped, never drawn wrong).
6. Kitty images with z >= 0 are added after it.
7. When KSA's `ImGuiBackendVulkanImpl.RenderDrawData` replays the draw list, the callback reads the
   backend's published `ImGui.GetPlatformIO().Renderer_RenderState` (command buffer, colour/depth
   format, samples, clip offset/scale, framebuffer size; `TerminalGpu.ResolveKsaImGui`), sets viewport
   and scissor from the ImGui clip rect, snaps the origin to a whole framebuffer pixel and calls
   `TerminalGridRenderer.Draw` with a `Screen` target. KSA's backend re-applies its own state after
   every callback, so nothing is restored and no Harmony patch is needed.

**In-world panel**:

1. Every game frame `TerminalMod.OnAfterFrame` (`[StarMapAfterOnFrame]`) calls
   `InWorldTerminalManager.OnFrame(dt)`, which calls each live instance's `Frame`. That hook also runs
   while the game UI is hidden (F2), when `OnAfterGui` does not run (gotcha 41); `OnAfterGui` keeps only
   the manager UI, focus and input. It is a postfix on `Program.OnFrame`, which has already rendered,
   so the scene pass draws what this tick built one frame later. `InWorldTerminalInstance.Frame` calls
   `InWorldTerminalRenderer.Tick(record.Cols, record.Rows)`: it
   resizes the session when cols/rows changed (a resize is only this record change: no GPU rebuild, no
   `WaitIdle`), sets the mouse geometry, builds the frame with `DecodeKittyImages = false`, and builds a
   `World` grid at the configured font size (no DPI scale: outlines scale continuously, the pixel size
   only sets proportions). Style: `FillBackground` with `FillOpacity = BackgroundOpacity`, cell
   backgrounds at `CellBackgroundOpacity`, text at `ForegroundOpacity`, `LinearCorrect`. Before the
   shell has started (or when it failed) `BuildStatus` shows the message as a word-wrapped grid.
2. `RenderTranslucencyPassPatch` (postfix) opens its own dynamic-rendering scope over the scene colour and
   depth (gotcha 32) and calls `RecordDrawAll(colorFormat, depthFormat, samples)`.
3. `InWorldTerminalInstance.RecordDraw` gets the quad's MVP from `InWorldQuad.TryComputeMvp`, maps grid
   pixels onto the quad's local square, `Scale(1/W, -1/H, 1) * Translate(-0.5, 0.5, 0) * mvp` (row
   vectors; grid (0,0) is the top-left corner, matching `TryRaycast`'s UVs), calls
   `Program.SetViewport` and draws with `GridTargetKind.WorldDepthTested` (reverse-Z `GreaterOrEqual`, no
   depth write) or `WorldOnTop` (always-on-top billboards). It passes `record.Brightness` (default
   `InWorldTerminalRecord.DefaultBrightness = 4`) through `InWorldTerminalRenderer.RecordDraw(cb, target,
   gridToClip, brightness)` and `TerminalGridView.RecordWorld(..., brightness)` to
   `TerminalGridRenderer.Draw`, which puts it in the push constants' `params.x`; the fragment shader
   multiplies the premultiplied colour's `rgb` by it on linear-output targets only (world targets are
   always linear; screen draws use 1). The scene is HDR, so at 1.0 a panel reads grey and see-through
   (gotcha 42).

**Inside `GridBuilder.Build`**: get the pooled `FontSet` + `ScreenGlyphCache` for the options;
`FontSet.Poll()` (drops resolutions when a fallback face joined or system lookups answered);
`ScreenGlyphCache.Sync()` / `WorldGlyphCache.Sync()` (drop entries of a cleared store). A row is rebuilt
only when its `Version`, selection range or cursor column differ from its cache, or a global key changed
(font set and its version, the three store generations, the whole `GridStyle`, cols, default colours).
Then the cursor (a separate tail list) and, if anything changed, `Assemble` concatenates the fill, every
row's backgrounds, every row's foregrounds and the cursor tail into `GridGeometry` and bumps its
`Version`. Backgrounds are merged runs of equal non-default colour; ligature words are runs of printable
ASCII cells of one bold/italic style, never including the cursor cell, shaped only when they contain
punctuation and the face has ligatures.

**Inside `TerminalGridRenderer.Draw`**: `TerminalGpuResources.Sync()` copies dirty atlas rows / store
texels into the mirrors (or makes new mirrors on growth or a clear); `GridGpuHandle.Prepare` copies the
instances into this frame's slot only on the first draw of the frame and only if `GridGeometry.Version`
changed; then pipeline (cached per `GridDrawTarget`), descriptor sets, 112-byte push constants and
`Draw(6, count)`.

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
  host-visible mapping picks host-cached memory. No images, samplers or staging copies: the atlases are
  `uint[]` storage buffers that the fragment shader indexes directly (bilinear filtering, where used,
  is done in the shader).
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

* Kitty images are not drawn on in-world panels (2D windows draw them).
* Glyphs of a trimmed font set stay in the shared atlases until an atlas fills and restarts its
  generation. `TerminalMod.OnAfterFrame` calls `TerminalText.TrimUnused()` (`TrimFontSets(3600)`), which
  drops sets unused for about a minute; a window hidden longer than that (game UI off) gets a new set and
  re-rasterizes when it is shown again.
