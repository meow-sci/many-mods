# Shared projected decals (source)

Images painted onto whatever the camera sees (vessel hulls, terrain, buildings) by a deferred decal pass: one
unit cube per decal, drawn after the scene's depth is resolved, that reconstructs each pixel's position from
depth and samples the image where that position falls inside the cube. Compiled into each consumer as source.

| File | What it is |
| --- | --- |
| `DecalDraw.cs` | one decal for one frame: decal-to-ego matrix and its inverse (or, wrapped, the hull cylinder's frame and `DecalWrap`), bindless texture id, alpha, brightness, UV scale (negative mirrors), the part of the image to draw (`UvRect`, zero = all of it) and a tint laid over it (`Tint`, w = amount, 0 = none) |
| `DecalFrame.cs` | composes a `DecalDraw` from a surface point, normal, "up" hint, roll and size in a parent frame (a part, a body); `TryWrap` lays it round a cylinder instead; `TryCircleThroughOrigin` fits a hull's cross-section |
| `DecalRenderer.cs` | the Vulkan pipeline and unit-cube buffers; `RecordPass` draws a span of `DecalDraw`s |
| `DecalShaders.cs` | the GLSL, compiled at run time with the game's shader includes |
| `DecalTextureCache.cs` | image upload and bindless registration by file path, with a retire queue; `UploadImage` for one-off textures (UI thumbnails; a GIF's first frame). By default a PNG is decoded on the main thread, downscaled to `maxDimension` (2048 by default; `NativeSize` keeps it as it is). `UseBuiltImages(cacheDirectory)` switches to background builds: `Resolve` answers `Loading` until the image is built (or read from the disk cache), and `AtlasOf` gives an animation's frame layout (Influenced uses this) |
| `DecalImageBuilder.cs` | off the game thread: decode with stb (every GIF frame, `stbi_load_gif_from_memory`), lay frames out in an atlas, build alpha-weighted mips on the CPU, encode UASTC with the game's `Ktx` library and transcode to BC7 (a quarter of RGBA8); `DecalImageDiskCache` keeps the KTX2 and its layout per file version (bump `DecalImageBuilder.Version` when the output changes), pruning entries unused for 30 days |
| `DecalAtlas.cs` | game-free: where each animation frame sits (4 px edge-extended gutters, 4-px-aligned cells, shrunk to fit a size limit), its `UvRect`, GIF delay normalisation (10 ms or less plays at 100) and the allocation-free frame lookup by time; unit-tested in Influenced's tests |
| `DecalPassHook.cs` | the Harmony postfix on `RenderTarget.ResolveAttachments` that calls the consumer's recorder in the main viewport, at the resolve before the sun bloom; not in the vehicle editor unless the consumer sets `DrawInEditor` (Influenced does, for decals on the editor's craft). Graffiti does not use it (below) |
| `PartRaycast.cs` | the closest part (sub-part) a ray hits, on one vessel, any vessel, or any span of parts in a given frame (the editor's craft), and a part's lookup by instance id |

Consumers import `ProjectedDecals.props` **after** their own `HostAssembly` items (it adds the game assemblies it
needs, skipping those already listed):

- `mods/unscience/graffiti.lib` (graffiti: decals anywhere, placed with the mouse)
- `mods/influenced` (brand logos on vessels)

OutOfOptions links only `DecalPassHook.cs` for its separate batched tire-track pass, so it uses the same flight resolve and
main-viewport filtering without importing the per-decal renderer, textures or part raycasts.

The types are `internal` (namespace `MeowSci.ProjectedDecals`); each consumer passes a tag (`"graffiti"`,
`"influenced"`) that names its shader modules, GPU buffers and log lines. Each mod patches
`RenderTarget.ResolveAttachments` under its own Harmony id, so with both installed both passes run, each drawing its
own decals. Influenced uses `DecalPassHook`; graffiti has its own postfix (`GraffitiPatches`) that records only at
the resolve **with** depth: in flight the final one, after the blooms, orbit lines and gizmos and just before
`GridPass`, so the sun's glare does not lie over graffiti as it does over Influenced's logos.

Rules the pass relies on, worth keeping when changing it:

* A flip is a negative `UvScale`, never a mirrored box: a negative determinant would turn the cube inside out for
  the front-face culling the pass uses.
* The surface normal is the game's own: the g-buffer's normal target
  (`PrePassRenderer.OpaquePrePassData.NormalTextureForSampling`, the single-sample resolve of the opaque
  pre-pass's first own target: A2R10G10B10, ego space, the mesh's interpolated normal with its normal map,
  packed as (1 + n) / 2 by `EncodeNormal`, cleared to 0.5 so an empty pixel decodes to zero), bound beside the
  depth in set 1. That is what the deferred pass (`PbrMaterial.frag`) lights parts with, so a decal shades like
  the hull under it, smooth across a curved part and with its panel detail. Screen-space derivatives of the
  reconstructed position are the fallback where the buffer holds its clear value; they are flat per triangle, so
  lighting with them showed a curved hull's facets. Since KSA 2026.12.7 (6006/6035, the pre-pass became the
  g-buffer pass) `NormalTextureForSampling` is a cheap property and `OpaquePrePassData.Target` is gone; the
  renderer reads the image every frame and never keeps it, because a resize (`PrePassRenderer.Rebuild`)
  replaces it. Either normal is turned to face the
  camera; a pixel is painted only where it faces the decal's +z (within the shader's `NormalCutoff`). A box deeper than the
  hull therefore paints only the side it was put on, not the far wall behind it.
* A part's (or sub-part's) matrix carries its `Scale`, often non-uniform (stretched tanks) and possibly
  mirrored. Compose a decal on a part with `DecalFrame.TryComposeOnScaledSurface`: it takes the point, the normal
  (inverse transpose) and the up hint to ego and builds the decal there, so its size stays in metres and its
  corners square. `TryComposeOnSurface` with a part matrix lets the part's scale stretch and skew the decal.
* A decal spans neighbouring parts and meshes freely: it paints whatever depth falls in its box, whatever the
  other meshes' orientation, and only fades surfaces turned more than about 78 degrees from it.
* A flat decal cannot reach round a curved hull: projected along one normal, a hull turned edge-on to it gets
  nothing, and a ring of flat panels shows that as a clean cut at a seam (Influenced's face on a 12-sided robot
  head, 2026-12-10). `DecalFrame.TryWrap` lays the decal round a cylinder instead (a point on its axis and the
  axis, in ego): `EgoToDecal` then leads to the cylinder's frame in radius units (axis +y, the anchor at +z = 1),
  the shader unrolls each pixel to (angle from the anchor, height), turns and scales that onto the image with
  `DecalWrap.Sheet`, keeps pixels within `DecalWrap.Thickness` radii of the cylinder, and judges facing against
  the way out of the cylinder at that pixel. The image keeps its size in metres along the curve, its turn
  relative to the axis and its flips; past all the way round it is cut. `DecalToEgo` stays the flat box (for
  measuring).
* Reverse-Z: depth 0 is the far plane and the cleared background, which is never painted. Since KSA 6040 the
  stars are drawn at infinity too (depth 0), so they are never painted either.
* The depth is the main `OffscreenTarget.DepthImage`, `D32SFloatS8UInt` since KSA 2026.12.7 (the opaque pre-pass
  renders straight into it and keeps the material id in stencil). Its default `ImageView` is depth-only
  (`RenderImage` strips the stencil aspect from the view; a combined view cannot be sampled), and the
  `DepthSampledReadF` barrier leaves it in `DepthStencilReadOnlyOptimal` (only a stencil-less image is normalised to
  `DepthReadOnlyOptimal`). The descriptor names the layout from `HasStencil` so it always matches.
* The pass runs before the sun bloom and the overall bloom, which add the sun's glare into the scene colour. In
  flight `Program.RenderGame` resolves twice, colour-only (`inResolveDepth: false`) after the translucent passes
  and before underwater composition and the blooms, then with depth after the blooms, orbit lines and gizmos;
  the pass uses the first. The depth is already resolved there, because every scene pass resolves its
  multisampled depth into `DepthImage` as its rendering ends. The editor (`RenderEditor`) resolves once, with
  depth, before its blooms. Until 2026-12-09 the pass used the later flight resolve, so a decal painted its
  unbloomed colour over the glare: with the sun beside or behind a vessel every logo stood out of the glow the
  hull sat in. After a KSA upgrade, check that the colour-only resolve still comes before `_sunbloomRenderer`;
  `mods/influenced/tests/game/scenarios/backlit.json` photographs it.
* A decal is lit the way KSA lights a vessel part (the deferred `Content/Core/Shaders/PbrMaterial.frag` since KSA
  2026.12.7, `Mesh/MeshIndirect.frag` before), as a matte
  print (metallic 0, roughness 0.7): the sun times `global.lighting.occlusionColor` (its transmittance through
  the atmosphere, zero once it has set) and the screen cloud shadows, shadowed by the darker of the cascaded shadow
  maps and the screen space shadows (since KSA 2026.12.16; none in the editor or with the setting off), and by
  celestial shadows; planet shine; the clustered lights' screen-space pre-pass; the sky's ambient light
  (`getPBRLightingAmbient`) with SSAO. The pipeline therefore binds, besides the global set (0), the depth
  sampler (1) and the bindless table (2), the game's CSM set (3, with its dynamic offset), light-system set (4)
  and SSAO set (5), and sets the CSM filter specialization constant (id 10) from the game's setting, as
  `PbrMaterialRenderer` does. The deferred pass reads its sun shadow from the shadow pre-pass
  (`PbrMaterialShadowPrePass.frag`: `min(CSM, screen space shadow)` times screen cloud shadows times celestial shadow); the decal computes the
  same product inline, because the editor does not run that pre-pass and forward-lit buildings are not in it. It
  defines `FRAGMENT_SHADER`, as stock fragment shaders do, so the cascades take their dither from the pixel.
  Differences that remain: the deferred pass multiplies the material's AO into SSAO and draws part highlights,
  the decal does neither. Until 2026-12-09 decals took the raw sun colour with a small constant ambient, so
  after sunset or in shadow they glowed far brighter than the hull. When a KSA upgrade changes the part
  lighting, follow it here; `mods/influenced/tests/game/scenarios/lighting.json` photographs noon, sunset, dusk
  and night to compare.

* The push constants fill the 128 bytes Vulkan guarantees: the ego → decal (or cylinder) matrix as three columns
  (48), the box the cube is stretched over in that frame (`boxMin`/`boxMax`, 32; `boxMin.w` = the wrap's
  thickness, 0 = flat), the wrap's sheet matrix (16), `uint` texture id, alpha, brightness, the tint packed as
  RGBA8 (`uint`), and the image mapping as `uvMul`/`uvAdd` (flip and `UvRect` folded together on the CPU). The
  decal → ego matrix is not sent: the vertex shader inverts the ego → decal one in float for the cube's
  corners, where millimetres do not matter, while every pixel is tested against the matrix inverted in double
  on the CPU. Anything more goes in a buffer, not the push block; `NormalCutoff` lives in the shader for that
  reason.
* The tint is mixed on a copy of the lit colour compressed to the screen's range and gamma (`ShownWhite`), not
  on the HDR value: a sunlit white is many times what the tonemap shows as white, so a plain 25 % mix left it
  white. Unscience never sets a tint.

Changes here rebuild both mods (both workflows watch `shared/ProjectedDecals/**`).
