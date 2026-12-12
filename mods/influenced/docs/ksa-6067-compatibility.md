---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What changed in KSA from 5949 to 6067 that affects Influenced (the pre-pass became a g-buffer pass, deferred part lighting, D32S8 depth), the fix in the shared decal pass, and what was verified offline and in the game.
tags: [influenced, ksa-upgrade, compatibility]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review

- Last build Influenced was checked in game on: **KSA 2026.11.25.5949** (branding 104/104, 2026-12-08).
- Target: **KSA 2026.12.7.6067** (`ksa-game-assemblies/current`, revisions 5950-6067), compared with the 5949
  tree in `ksa-game-assemblies_prev`. Game touchpoints: [the Influenced map](../../../docs/upgrade-ksa/mods/influenced.md)
  and the ProjectedDecals rows of [the shared map](../../../docs/upgrade-ksa/mods/shared.md).

## Compile break (in shared/ProjectedDecals)

| Code | Change in the game | Fix |
| --- | --- | --- |
| `DecalRenderer.RecordPass` read `OpaquePrePassData.Target` (a `MultiRenderTarget`) to find the pre-pass normals | 6006/6035 turned the opaque pre-pass into the g-buffer pass: its own targets are normals (A2R10G10B10), PBR and albedo, and it renders into the main depth; `Target` is gone. `PrePassData.NormalTextureForSampling` is now `_colorTargets[0].Output`, a property that allocates nothing (5990) | Read `OpaquePrePassData.NormalTextureForSampling` every frame, never keep it (`PrePassRenderer.Rebuild` replaces it on resize). It holds the same encoding the decal shader already decoded: ego-space `(1 + n) / 2`, cleared to 0.5. The `_normalSource`/`_normalImage` cache is gone |

## Silent changes reviewed

- **Depth (6035).** The main depth is `D32SFloatS8UInt` (the stencil carries the deferred material id).
  `RenderImage.CreateTexture` strips the stencil aspect from the default view, so `DepthImage.ImageView` is
  depth-only and still sampleable; but `DepthSampledReadF` now leaves the image in
  `DepthStencilReadOnlyOptimal`, while the descriptor said `DepthReadOnlyOptimal`. Fixed: the descriptor names
  the layout from `HasStencil` (GridPass still writes the old layout; Vulkan's layout matching may accept it,
  the exact one is certain).
- **Deferred lighting (6042).** Parts are lit by `PbrMaterialRenderer` (`PbrMaterial.frag`) inside the opaque
  scope, before the translucent passes, so the colour the decals draw over is already lit. The decal shader's
  lighting was re-read against it: same sun term (sun colour x occlusion colour), shadow (the deferred pass's
  shadow pre-pass multiplies CSM, screen cloud shadows and celestial shadow; the decal computes the same inline),
  planet shine, clustered lights and sky ambient with SSAO. Remaining differences: the deferred pass multiplies
  material AO into SSAO, has an interior AO tweak and draws part highlights; logos have their own tint. The
  editor runs no shadow pre-pass, so there the hull's shadow and the logos' live CSM shadow may differ.
- **Frame order.** Unchanged: in flight the colour-only `ResolveAttachments(inResolveDepth: false)` still follows
  the translucent passes and precedes underwater, sun bloom and overall bloom; the editor resolves once with depth
  before its blooms. New work before the main viewport (vessel reflection probe, aero voxelisation) does not
  touch the seam.
- **Stars (6040).** Stars are drawn at infinity, depth 0 in reverse-Z, which the decal shader discards: logos can
  no longer paint a star.
- **Shader includes.** `Global.glsl` gained fields (inverse view-projection, shadow pre-pass handle, g-buffer and
  reflection-probe handles), `Lighting.glsl` a 13-argument `getPBRLightingAmbient` (the 12-argument overload
  stays), `TextureSet.glsl` `globalTexturesMS`. The decal shaders compiled against the new includes, both
  ray-query variants, with no warnings.
- **Influenced's own seams.** `VehicleEditor._partIds` (still `EditorPartIds`), `Program.OnFrameViewports(double)`,
  `PartPicking.OnMouseButton`, `GameSettings.OnKeyAll`, `InputEvents.CreateVehicleData.Apply`,
  `VehicleEditor.Dispose` (still called from `Program.OnFrame` when the editor closes), `UncompressedSave.Write`
  and `ApplyLoaded`, `Universe.CreateSystem` and `DeserializeSave`, `UncompressedVehicleSave.FromRootPart` and
  `Load`, `PartTree.ComputeSpawnBoundingBoxAsmb`, `Part.RayCastEgo`: all present with the same shapes.
  `ConsoleStyle.BeginWindowCore` gained a collapse button (only on the new overload) and clamps the window
  before `Begin`, keeping a caller's own size constraints, as the main window sets.
- No version gate: Influenced checks no game build at run time.

## Verified offline

- `dotnet build mods/influenced/Influenced.slnx -c Release`: 1 error before the fix, 0 warnings and 0 errors after.
- `dotnet run -c Release --project mods/influenced/tests/Influenced.Tests`: 22 of 22 checks passed.
- `python tools/release/validate-stage.py artifacts/stage/influenced --mod-id influenced --project mods/influenced/Influenced.csproj`
  and `check-release-archive.py`: passed.
- The decal vertex and fragment GLSL compiled with `Brutal.ShaderC` the way `ShaderModuleUtils.FromString` does,
  against the new `Content/Core/Shaders` (and the old, as a baseline): passed (an ad hoc tool, not in the
  repository).

## Verified in game (Windows, 2026-12-11, KSA 2026.12.7.6067)

`harness/ksa-agent --mod influenced launch --build` (profile `low`: 1920x1080, no MSAA, no SSAO):

| Scenario | Steps passed |
| --- | --- |
| smoke | 12/12 |
| branding | 104/104 |
| lighting | 48/48 |
| backlit | 25/25 |
| editor | 153/153 |
| editor-place | 104/104 |
| scaled-parts | 23/23 |
| saves | 37/37 |
| window | 46/46 |
| game-profiler | 74/74 |

Then `launch --profile high` (the game's default graphics: MSAA x2, SSAO on) with `vesselCubemapReflections = true`
in the instance's `settings.toml` (set back to false afterwards): branding 104/104, lighting 48/48, backlit 25/25,
scaled-parts 23/23, editor 153/153.

What the pictures showed, compared with the 5949 runs of 2026-12-09:

- Logos drawn on the hulls in the deferred main view at every level, on the capsule, Flexo and the launched designs;
  smooth across curved parts and carrying the hull's panel ribs, so the g-buffer normals are bound and decoded right.
  Same with MSAA x2: no fringes at silhouettes.
- Lighting: noon (sunny and shaded side) bright like the hull, sunset, dusk and night dark with it; the same as on 5949.
- Backlit on the Moon: the logos are as dim as the backlit hull and the sun's glare lies over them, as on 5949.
- Depth: every logo sits on its hull (no logo floating off a surface, no shift between MSAA off and on), and no
  logo pixels on sky or stars in any picture.
- Vehicle editor (a `PrintWindow` grab, the game takes no editor screenshots): Tacky logos drawn on the loaded
  craft. The craft was not in shadow there, so the editor shadow difference stays unobserved.
- Logs (`.harness/runs/default.stdout.log` and the game log): only Influenced's normal lines (`logo renderer
  initialized`, auto-brand, design and save lines); no error, exception, `decal pass error` or shader compile
  line in either profile.

Not checked: Vulkan validation (the game runs without validation layers, so a clean log does not prove the depth
layout); MSAA x4 and x8; whether the vessel reflection probe visibly changes a shiny hull next to a logo (decals do
not sample the probe; nothing stood out on the test craft); graffiti, which uses its own hook (unscience lane).
