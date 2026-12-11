---
type: Mod Overview
title: Influenced overview
description: What Influenced does, its project map, data files, how it hooks the game (decal pass, frame, keys, mouse, launch, vehicle editor) and how to build and check it.
tags: [overview, influenced, decals, branding]
generated: { by: claude-code/opus-5.5, at: 2026-12-08T18:20:36Z }
status: stable
---

# What it does

Players create brands (folders of PNG and GIF logos) and stick logos on vessels: by hand in place mode, with a live
preview that follows the mouse, or automatically on every launch at one of three amounts (tasteful, tacky,
influencer). Player documentation: [../README.md](../README.md). Mod id `influenced`, release major `1`, entry
assembly `MeowSci.Influenced`.

# Projects

| Path | What it is |
| --- | --- |
| `Influenced.csproj` | the mod (all of `src/`), staged to `artifacts/stage/influenced` |
| `src/Core/` | game-free: `LogoShape` (aspect to horizontal/vertical/square, PNG and GIF headers, the image extensions), `AutoBrandPlanner` (how many logos where, tasteful and tacky), `HullCoverage` (`InfluencerPlanner`, logo boxes on hull samples), `PlacementPose` (place-mode keys), `InfluencedSettings`, `BrandStore` (brand folders), `BuiltInBrands` (shipped brands, installed once) |
| `src/Game/` | `InfluencedRuntime` (owns everything), `BrandingLayer` (placed logos: resolve, compose, draw, save; `BrandingLayer.Editor.cs` the editor's craft and designs), `BrandTarget` (a vessel or the editor's craft), `PlacedLogo`/`PlacedLogoFile`, `PlacementMode`, `AutoBrander` + `LaunchHooks`, `HullSampler` (rays at the hull), `DesignHooks` (design save and load), `InputHooks`, `FrameHook`, `VesselGeometry`, `AgentCommands` |
| `src/Ui/` | `MainWindow` (a partial class per tab: Brands, Vessel, Settings), `ThumbnailCache` (ImGui logo thumbnails), `OsFolder` (opens a folder in the OS file browser) |
| `brands/RocketWerkz/` | the built-in brand's PNGs, shipped as `brands/` in the mod folder (`ModContent` in the project) |
| `tests/Influenced.Tests` | game-free checks of `src/Core` and `SharedFileLibrary`; run in CI |
| `tests/game/` | harness scenarios, test vehicles and test logos ([game tests](game-tests.md)) |
| `tools/make-test-logos.py` | writes the test logos (standard library only) |

Shared source: `shared/GameProfiler` (rows in the game's profiler), `shared/ProjectedDecals` (decal pass, texture cache with background BC7 builds, animation atlases, part raycasts, decal framing),
`shared/MediaLibrary` (per-brand file catalog and the import browser), `shared/KsaAbstractions` (`HotkeyGuard`,
`SubmodUI`). See [shared code](../../../docs/shared-code.md).

# Data

`Constants.DocumentsFolderPath/influenced/` (the game's user-data folder, which StarMap's `-InstancePath` moves):
`settings.json`, `brands/<brand>/*.png` and `*.gif` with `brand.json` (chosen shapes), `brands/.trash`,
`cache/images/` (built logo images, below). Placed logos are not in
the mod's folder: they belong to a game save, written as `influenced.json` (`{"Version": 1, "Logos": [...]}`,
`PlacedLogoFile`) into the save's folder (`saves/<save>/`, beside Unscience's `unscience.json`) when the game
writes that save, and read back when it loads (`SaveHooks`). A new game or a save without the file has none. A
saved design's logos are written the same way into its own folder (`Vehicles/<design>/influenced.json`). Both store
the brand and logo file name, not an image path, so a save or a shared craft folder works where the same brand
exists; an image is looked up in the brand, else expected at `brands/<brand>/<file>` (shown missing until it is
there). No old file layouts are read: Influenced has no released players yet.
Writes are atomic (temp file, then replace).

Built-in brands: the mod folder's `brands/<name>/` (beside the DLL) holds brands shipped with the mod, today
RocketWerkz (56 PNGs, at most 1024 px on the long edge: 1024 x 341 and 1024 x 1024). At start `BuiltInBrands.Install` copies each one not yet named
in `settings.json`'s `InstalledBuiltInBrands` into the player's `brands/` (assembled in a hidden
`.installing-<name>` folder, then moved into place) and records it, so it arrives once, for new players and on an
update alike, and nothing protects it: a rename, a changed logo or a delete is never undone. A player brand
already called that is left alone and counts as installed. A new brand shipped later arrives the same way.
A logo is anchored to the sub-part its ray hit, in that sub-part's own frame. That frame carries the part's scale
(flexo-1i has sub-parts scaled 11.8 x 2.2 x 2.2), so logos are composed with
`DecalFrame.TryComposeOnScaledSurface`, which builds them in ego at their size in metres. A logo that spans
several parts or meshes paints them all, whatever their orientation, and stays with its anchor sub-part.
Placed logos are keyed by vessel id and part address
(`TreeChildren` indices, then `SubParts` indices) with the part's template id as a check, inside the game save
they belong to.

# How it hooks the game

* **Drawing**: `DecalPassHook` (shared) is a postfix on `RenderTarget.ResolveAttachments` in the main viewport, at
  the resolve before the sun bloom, so the glare lies over logos as over the hull. It draws each live logo as a projected decal: a box on the part, reconstructing positions from depth and painting
  the surface the box covers. A flip is a negative UV scale, never a mirrored box. The shader paints only surfaces
  facing the camera and the decal, so deep boxes do not reach the far wall. A logo placed by hand wraps round a
  curved hull (`PlacedLogo.Wrapped`, `WrapCentre`, `WrapAxis` in the part's frame, saved in `influenced.json`;
  `DecalFrame.TryWrap`). Place mode measures the curve under the cursor every frame (`TryMeasureCurve`): rays
  cast in along the normal straight in and a quarter of the logo to either side give a circle across the
  vessel's up axis, at the point's height and a fifth of the logo above and below; the middle radius wins, so a
  visor or fin in one level does not bend the logo. A hull flatter than four logo sizes, concave, or with the
  normal along the axis stays flat. **R** (`PlacementKey.ToggleWrap`, `InfluencedSettings.WrapAroundHull`)
  switches it. Logos the brander places are flat. Logos are lit as the game lights a
  part (sun through the atmosphere, cloud, ground and vessel shadows, lamps, sky light, SSAO); see
  `shared/ProjectedDecals/README.md`.
* **Game saves**: `SaveHooks`, four postfixes that only act when the original ran (so they sit beside Unscience's
  deferred loads): `UncompressedSave.Write` on success writes `influenced.json` into the save folder (the game
  replaced the whole folder first); `Universe.CreateSystem` and `Universe.DeserializeSave` drop the old world's
  logos; the private `UncompressedSave.ApplyLoaded` (also reached when a load waits for a star-system switch)
  reads the save's logos once its world is in place. Logos are never written outside a game save.
* **Per frame**: `FrameHook`, a postfix on `Program.OnFrameViewports`, runs after the new ImGui frame and the cursor update. It runs thumbnails, launches waiting to be branded, the place-mode preview and click, and `BrandingLayer.Update` (re-find parts, compose against the camera, cull past 50 km). StarMap's `BeforeGui` cannot be used because it stops while the interface is hidden.
* **Profiler**: `InfluencedProfiler` adds rows to the game's own profiler (View > Profiler), recorded only while
  that window is open: `Influenced.Frame` (the per-frame update) with `Influenced.Logos` inside it (following parts
  and composing every logo), `Influenced.Window` (the UI) and `Influenced.Draw` (recording the decal pass) on the
  main thread, and `Influenced Logos` on the GPU (the decal pass). `influenced.state` reports them under
  `gameProfiler`. With 48 logos on the small capsule (2026-12-09, AlexPC): about 0.03 ms of CPU a frame for the
  logos, 0.01 ms to record the draws and 0.07 ms of GPU, against a 2.4 ms main thread and 6 ms GPU frame.
  Re-measured 2026-12-09 after smooth lighting and the editor work, 300 frames each with the profiler open:
  flexo-1i at Influencer (53 logos) 0.05 ms CPU for the logos, 0.008 ms recording, 0.09 to 0.11 ms GPU of a 4.8 ms
  GPU frame; the editor's capsule (48 logos) 0.022 ms CPU and 0.08 ms GPU; the window 0.05 to 0.07 ms on a tab.
  All 0 bytes a frame once settled (opening the window fills its caches).
* **Video memory and loading**: logo images are built off the game thread (`DecalTextureCache.UseBuiltImages`,
  `DecalImageBuilder`): stb decodes the file (every frame of a GIF, through `stbi_load_gif_from_memory`, which
  `Brutal.StbApi` does not wrap), the frames go into one atlas (`DecalAtlas`), the mip chain is built on the CPU
  (alpha-weighted, so transparent black does not darken edges; a GPU blit cannot write BC7), and the game's own
  `Ktx` library encodes UASTC and transcodes to BC7, zstd-deflated in a KTX2 file. BC7 is a quarter of RGBA8: about
  1.4 MB with mips for a 1024 x 1024 logo. The result is cached in `cache/images/<key>.ktx2` with a `.json` frame
  layout beside it; the key hashes the path, size, write time, size limit and `DecalImageBuilder.Version` (bump it
  when the output changes), and entries unused for 30 days go when the cache opens. Until a build is done the logo
  is `Loading` (retried every 4 frames) and not drawn; afterwards the upload is one `TextureLoader.LoadFromMemory`
  of the KTX2. The image keeps the size the player made it, within the card's `MaxImageDimension2D`; an animation's
  atlas is at most 8192 px a side, its frames shrunk (alpha-weighted box filter) until they fit, and a single frame
  is never shrunk below the card's limit. Loaded once however many logos use it, freed when none does. Measured
2026-12-09 on AlexPC with a cold cache: branding with RocketWerkz built 55 logos (1024 x 341 and 1024 x 1024) in
30 to 277 ms each (median 158 ms; they build side by side, each encode using a quarter of the cores), and the 60
cached images took 3.2 MB on disk. The 12-frame test spinner is a 600 x 800 atlas. Thumbnails on the Brands tab are
  still made at 256 px. An image wider or taller than the graphics card allows (`MaxImageDimension2D`, 32768 px
  on AlexPC) is refused before decoding: its logos are not drawn and the reason is logged (checked 2026-12-09 with
  a 33000 x 64 PNG; a 17000 x 64 one loaded and drew). Past that limit Vulkan's behaviour is undefined.
* **Animated GIFs**: one bindless slot per animation (the game's table has 1024 for everything): its frames sit in
  a grid as near square as their shape allows, each with a 4 px gutter of its own edge pixels and cells aligned to
  4 px (BC7 blocks), so the first mips do not bleed one frame into the next. Each frame a logo picks its frame from
  the frame end times (`DecalAtlas.FrameAt`, a binary search, no allocation) on one real-time clock (not game
  time: a paused game still plays them) and draws that cell through `DecalDraw.UvRect`. Delays of 10 ms or less
  play at 100 ms, as browsers do. `PlacedLogo.Animate` and `AnimationSpeed` (0.1x to 4x) are per logo, saved in
  `influenced.json` and in designs; the Vessel tab's Edit tries them as `PreviewAnimate` / `PreviewSpeed`, renewed
  each frame the tab draws (`PreviewUntilFrame`), so closing the window drops an unconfirmed preview. A single-frame
  GIF is a still image (no Edit). In place mode `PlacementMode` resolves the image every frame, hull or not, so a
  new one starts building as soon as its thumbnail is clicked; while it is `Loading` the key panel adds a blank
  line and "Loading." to "Loading. . ." (one more dot every 400 ms, three cached strings, the panel sized for the
  longest), a failed or missing image says "This image could not be loaded", and a click places nothing until the
  image is `Ready` (a blind click would place a logo the player never saw). Thumbnails show a GIF's first frame (`DecalTextureCache.UploadImage`).
* **Allocations**: frame after frame nothing allocates managed memory: the logos, the draw recording and the window
  on every tab measure 0 bytes a frame (`allocBytesPerFrame` in `gameProfiler`, checked by the `game-profiler`
  scenario). The Statistics tab's Alloc column is a **total over the ~300 frames it keeps**, not a per-frame
  figure; the "100 KB" once seen under `Influenced.Logos` was a single save of the logo file, which now writes
  with a reused `Utf8JsonWriter` and buffer instead of building entry objects and a string (and only when the game
  saves). Keep the
  per-frame paths free of: LINQ and lambdas that capture, `foreach` over an `IReadOnlyList` (boxes the
  enumerator; index it), `$"..."` strings (format into a `stackalloc` span) and interpolation with a format
  (`TryWrite($"{x:0.00}")` allocates 24 bytes; use `TryFormat`, see `MainWindow.ValueText`); cache labels that
  never change (`MainWindow.ButtonText`). The window's first frames fill those caches once.
* **Keys**: a prefix on `GameSettings.OnKeyAll` takes W/A/S/D/Q/E/Esc presses while placing (releases pass, so
  flight keys held before are released); skipped while an ImGui text field has focus.
* **Mouse**: a prefix on the internal `PartPicking.OnMouseButton` consumes left clicks while placing, so the click
  places a logo instead of picking a part. ImGui still sees the click; place mode reads it there. The release of
  that press is consumed too, though placing ended on the press: the vehicle editor picks a part up on the
  release, which took the part off the craft and the new logo with it (Alex, 2026-12-10). Harness clicks went only
  to ImGui and never showed it; `ui.pointer`'s `game` sends them through the game's callbacks.
* **Launch**: a postfix on `InputEvents.CreateVehicleData.Apply` (launch menu, no template) and a prefix and postfix on `VehicleEditor.Dispose` (launching from the editor). Either one, with Auto apply on, brands the new vessel three frames later, unless it launched wearing its design's logos. Decoupling never counts as a launch. The harness's `vehicle.spawn` goes through the launch-menu path.
* **Vehicle editor**: see [Branding in the vehicle editor](vehicle-editor.md). In short: `DecalPassHook.DrawInEditor`
  lets the pass run in editor frames; `BrandTarget` is a vessel or the editor's craft (`EditingSpace`), and
  auto placement, removal and the Vessel tab work on either; editor logos are keyed by the editor's own part id
  (`EditorPartIds`), so they follow parts through undo, redo, moves and turns, and are removed when their part
  is deleted, taken off the craft, rescaled or rearranged inside. `DesignHooks` postfixes
  `UncompressedVehicleSave.FromRootPart` (save: write the logos) and `UncompressedVehicleSave.Load` (tag the new
  tree with its design). The `CreateVehicleData.Apply` postfix gives a vessel launched from a tagged tree the
  design's logos; the `VehicleEditor.Dispose` postfix hands editor logos to the vessel that owns each part.

# The window

`MainWindow` follows the mockup Alex drew (2026-12-09): three tabs, no explanatory text. Since 2026-12-09 it is
drawn in the game's **console style**, the public `KSA.ConsoleStyle` (window shell: title strip with the
`MSC-INF` signature and close X, body, footer; `PushWidgetStyle` themes plain ImGui widgets) and `KSA.ConsoleWidgets`
(rows with a third-width label column, combos, sliders, ON/OFF toggles, buttons, region headers, readouts,
`Segmented`) that Settings, Transfer Planning, Resources and the Kitten Roster use. The tabs are a `Segmented` strip,
as the Kitten Roster's are. The footer shows the last result, or an error with the warning mark. Things to know:

* `ConsoleStyle` keeps its layout and "body open" state in statics shared by every console window, so the dialogs
  (`ConsoleStyle.BeginModal`, which opens its popup itself every frame it is called) are drawn only after the
  window has ended, from a `Dialog` field, never inside the window's body.
* `BeginWindow` forces `NoSavedSettings` and keeps the window inside the game window: the window keeps its place
  for the session but not across restarts, like the game's own.
* `ConsoleWidgets.Checkbox` and the buttons still take clicks when greyed by `ConsoleStyle.PushDisabled` (it only
  lowers alpha), so disabled controls use `ImGui.BeginDisabled`.
* `ConsoleWidgets.TextLine` writes its text back only on Enter (the same trap as below), so the name field is a
  plain `InputText` over `ConsoleWidgets.InputWell`.
* The Brands tab's logo pane fills the window down to the footer and scrolls inside; its minimum is eight font
  heights (128 px at the default font). Until 2026-12-09 the minimum was two previews tall, so big previews
  pushed the pane past the window's bottom. **Import Image...** opens the shared `LibraryFileBrowser` in the
  console style (`ConsoleSignature = "MSC-INF"`).
* Sections are spaced by `SectionGap` (the console style's content padding): under the tabs, above every region
  header and Thumb Size, and between "Logos on Vessel" and its table, as Alex asked (2026-12-09).
* Console sliders are drag-only; every slider reserves the same value column (`WidestValue`) so the tracks line
  up. Logo Size moves on a log scale (5 cm to 100 m). One brand selection serves
every tab and is `InfluencedSettings.CurrentBrand`, saved when it changes, so it is also the brand auto apply uses.
Create and Rename are modal dialogs (Enter or Confirm confirms, Esc cancels, a refused name shows its reason and keeps the
field focused); Delete asks in a modal too. Opening the Vessel tab (or the window on it) selects the controlled
vessel; Apply, Remove Auto and Remove All act on the selected vessel. In the vehicle editor the tab shows "Craft"
and the design's name (or "Unsaved craft") instead of the vessel picker, and its buttons and list act on the
editor's craft. Clicking a thumbnail there starts place mode on the craft being built
([Branding in the vehicle editor](vehicle-editor.md)).

The Vessel tab's logo list (asked for 2026-12-09) is a table of `Selectable` rows spanning both columns (with
`AllowOverlap`, so the yellow `ConsoleWidgets.PrimaryButton` X in the second column still takes its click), the text
set in from the table edge by a cursor offset. The row under the pointer (`ImGui.Internal.TableGetHoveredRow`)
sets `BrandingLayer.HighlightNext` to its logo's id; each layer update takes it and clears it (so a window that
stops drawing stops the highlight) and gives that logo's draw a 25 % red `DecalDraw.Tint`, mixed in the decal
shader on a screen-range copy of the lit colour so it still shows on a sunlit white. Clicking a row (in flight or
in the editor) calls `PlacementMode.BeginReplace`: the logo is `Hidden` (not drawn), place mode starts from its own size, turn and
flips (a size change then does not become the next new logo's size), one click moves it there with
`PlacedLogo.MoveTo` whatever "keep placing" says, and Esc unhides it where it was. `MoveTo` changes only where
the logo sits, so an auto logo stays auto (Remove Auto still takes it, as Alex asked). Removing that logo, loading
another world or `influenced.clear` ends re-placing.

The list is numbered and is the draw order (asked for 2026-12-10): a later logo draws over an earlier one where they
overlap, and the order is what the game save (or the craft's design) stores. Dragging a row moves it
(`BrandingLayer.MoveNextTo`, one row a frame toward the table's hovered row, which tiles the rows without gaps so the
row settles there). Three details make the drag work: the row's ImGui ID is `###row` under the logo's id, not its
label, which holds the changing number (a label-hashed ID ends the drag after the first move); the clipper always
includes the dragged row (an active item that is not drawn for a frame loses the drag); and letting go is not taken as
a click that places the logo again. Held past the top or bottom of the list (the cell's clip rectangle is the visible
part), the row runs to that edge, then moves on 10 rows a second with the list scrolling a row under it. The dragged
row is drawn selected so it stays marked with the mouse off it.

While placing, a panel beside the cursor (ImGui foreground draw list, translucent black, flipped to stay on screen)
lists `PlacementPose.KeyHints`, the same list the Settings tab shows, and "Esc to cancel". It names no file, size or
angle, by Alex's request (2026-12-09).

BRUTAL's `ImGui.InputText` updates `ImInputString.Length` only on a true return, and with `EnterReturnsTrue` that
is Enter alone, so the name dialog calls `_dialogName.EvaluateLength()` every frame. Without it a clicked Confirm
read an empty name (fixed 2026-12-09; war-paint and purrTTY guard the same way).

**Thumb Size** is a console slider (no typing), shown in pixels and stored as
`InfluencedSettings.ThumbnailScale` in text heights (3 to 14, default 6), saved when the drag ends. A cell is as wide
as its preview or its longest label ("Horizontal"), whichever is wider. Previews are uploaded at most 256 px on
their longer side, so the largest size is slightly upscaled.

The logo previews are a fixed-row grid in a bordered child under an `ImGuiListClipper`, so only rows in view are
laid out and only they call `ThumbnailCache.Get`. The cache uploads at most three images a frame, rechecks a
file's timestamp every 120 frames (not every frame), and frees an image no preview asked for in 1800 frames. A
brand of 120 logos keeps about 33 on the GPU (the window scenario checks at most 40). Panes fill the window's body to its
bottom edge (measured after the tab strip). Sizes are in font heights, so they follow the game's interface scale.

# Auto placement

Tasteful and tacky plan on the vessel's bounding cylinder (`AutoBrandPlanner`); influencer plans on the hull itself
(`InfluencerPlanner`, below). Both are deterministic for a seed, and `AutoBrander` passes a fresh random seed on every
apply, so re-branding a vessel gives a new layout. It also passes `recent`: the brand's logos the vessel wears
from its last auto-brand (matched by file name). Tasteful picks its logo outside `recent` (best-fitting shape
first, ties at random) and tacky starts its shuffled cycle with logos outside it, so a re-brand changes
logos whenever the brand has others. The plan decides the count, axial position, azimuth (0 faces the camera),
size, roll and flips:

| Shape | Lays out as |
| --- | --- |
| horizontal | width along the long axis (roll 90) |
| vertical | height along the long axis |
| square | upright, taking its "up" from the vessel's up (`+X` of the vessel frame), not from its long axis |

A vessel counts as large at 12 m or more, or 15 parts or more. `AutoBrander` measures the vessel
(`ComputeSpawnBoundingBoxAsmb`) and casts from outside the hull toward the long axis at each planned spot. It
nudges along the axis on a miss, then sizes the logo again against the hull radius found there. The bounding
box overstates the girth of vessels with side boosters or trusses, and `FitToHull` keeps oversized logos to a
couple of hull widths. Logos smaller than 0.2 m (a strut hit) are dropped.

## Influencer: covering the hull

Spreading logos over the bounding cylinder lands most of them on the core and leaves side boosters bare (the zimple
rocket, a core with two radial solid boosters, measured 69% covered on average over seeds 1 to 5, one booster's
lower half as low as 0.3%). Influencer works from the hull instead:

1. `HullSampler.Scan` casts a grid of parallel rays perpendicular to the long axis from 8 directions round it (6,000
   rays at most; the spacing grows on a big craft), with the identity matrix so hits are in the craft's assembly
   frame. In each grid row, a run of neighbouring hits on the same whole part with no jump in depth is one body
   as that view saw it (the core, a booster); half the run's width is the body's radius, and a sample's centrality
   is how far it is from the run's middle. Runs under 0.2 m radius (pipes, struts) are left out.
2. `InfluencerPlanner.Plan` (game-free) picks a bare sample at random (uniform, so bodies get logos in proportion to
   their bare area, preferring centrality 0.6 or less), sizes a random logo to the body under it (1.6 to 2.6 body
   radii across, its shape deciding the rest, up to 60 degrees of roll, sometimes mirrored, depth two radii), shrinks
   it to stay between the hull's ends along the axis (so nothing spills onto the launch pad), and marks the samples
   its box paints. It counts only the middle 80% of a logo where the hull faces it by 0.4 (margins are often
   transparent and edges fade on the curve). It stops at 97% of the samples or 128 logos (10 at least).
3. `AutoBrander` lays each logo exactly where its sample's ray met the hull, then `BrandingLayer.ReplaceAuto`
   swaps the old auto logos for the new ones and frees unused images once, so a re-brand does not re-upload images
   both layouts use.

On zimple this covers 96% (90% solid) with 128 logos, every booster part 91% or more; planning takes about 0.2 s
(the scan is most of it) and the logos cost 0.05 ms CPU and 0.1 ms GPU a frame. `influenced.coverage` measures any
craft the same way with 12 views and 24,000 rays. Box coverage counts a logo's transparent pixels as covered.

# Build and check

```sh
dotnet build mods/influenced/Influenced.slnx -c Release
dotnet run -c Release --project mods/influenced/tests/Influenced.Tests
python3 tools/release/validate-stage.py artifacts/stage/influenced --mod-id influenced --project mods/influenced/Influenced.csproj
```

The stage holds `MeowSci.Influenced.dll`, its `deps.json`, `mod.toml` and `LICENSE`: no game, StarMap or Harmony DLL.
