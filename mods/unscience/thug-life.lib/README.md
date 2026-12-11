# Thug Life library

The Thug Life submod: `ThugLifeSubmod` (the panel, the **animate thug** button) and its `thug-life` save
participant. The sunglasses renderer, slide and kitten pose are source-shared from
[`shared/ThugLife`](../../../shared/ThugLife/README.md) through `ThugLife.props` (internal types in
`MeowSci.ThugLife`, visible to `MeowSci.Unscience` and the `thug-life` host through `InternalsVisibleTo`); the
compatibility notes below describe that code, which lived here until 2026-12-11.

## KSA 6067 compatibility

KSA 6016 renders up to six reflection-probe viewports from inside the followed vessel and leaves that vessel out;
`RenderMainPass` runs per viewport, so the sunglasses were drawn into the vessel's own reflections. The quad now
skips a `ReflectionProbe` viewport whose camera follows the anchored vehicle. Separately (pre-existing), the
pipeline bakes the sample count and depth format and was not rebuilt when MSAA changed: the renderer records
`OffscreenTarget.Samples`/`DepthFormat` when it builds and, on a mismatch with the rendered viewport's target,
stops drawing and logs once (sunglasses stay hidden until KSA restarts). Main depth is D32S8 since 6035; the
pipeline already takes the target's formats through `SetupGraphicsPipeline`. Verified offline (Release build,
game-free suites); in-game acceptance pending. See
[pixel-grids-and-render](../docs/scope/pixel-grids-and-render.md#ksa-5949--6067-verification-2026-12-11).

## KSA 5801 compatibility

Temporary ShaderStages and VertexInput allocations are now explicitly disposed. Stages borrow stock shader modules, which remain owned by KSA. The pipeline already derives R11G11B10/sample compatibility from OffscreenTarget; UnlitMesh shaders and saved quad recipes are unchanged. Native quad/HDR rendering remains pending. See [upgrade evidence](../docs/plans/KSA_5801_UPGRADE.md).

## Scene saves

Unscience native-save integration remembers all anchored sunglasses quads, exact part/subpart
addresses, local offsets/rotation, dimensions and visibility. Load removes old anchors, reuses
shared rendering resources, and reconstructs quads on the native-restored parts. A running entrance
slide is saved at its current position and remains stopped after load; it is not triggered again.
Missing anchors or renderer allocation failures appear in Saves status.

## KSA 5438 compatibility

The quad index binding uses KSA 5438’s renamed UInt16 enum member. UnlitMesh shaders and the RenderMainPass hook are unchanged; native quad rendering remains an in-game acceptance check.
