# Shared IVA interior rendering (source)

KSA draws a part model marked `<Internal>true</Internal>` (a pod's cabin, seats and props) only in views that render
interiors: IVA, and the crew portraits. These classes draw interiors from outside too. Both are compiled into each
consumer through `IvaRendering.props`, in the `MeowSci.KsaAbstractions` namespace.

| File | What it does | Used by |
| --- | --- | --- |
| `IvaForceRender.cs` | Every vehicle's interior, all the time: clears `Template.Internal` on every loaded and new internal model, and restores the flags when the last owner lets go. `Enabled` is a user preference, `SetRequired(owner, bool)` a feature's need. | unscience (Kitchen Sink's *Always Render IVA Interiors* and the capsule glass experiment), Floaty McFloatface (its *every vehicle* switch) |
| `VehicleInteriorRender.cs` | Chosen vehicles only: `SetSelector(owner, Func<PartTree, bool>)`. While a chosen vehicle's part tree composes its render data, the internal templates it uses are cleared; a finalizer puts back exactly those flags, so other vehicles drawn in the same frame keep the game's own rule. | Floaty McFloatface (vehicles carrying its pod) |

Both leave `ShadowProxy` models (ray-tracing light blockers) alone, so cabins do not darken. Both run on the main
thread. `VehicleInteriorRender` allocates nothing per frame.

Game seams: `PartModel(PartModelModule.Template)` constructor (postfix), `PartModel.Instances`,
`PartTree.UpdateRenderData` and `PartTree.ComposeRenderData` (prefix and finalizer), `PartTree.Modules`,
`PartModelModule.PartModel.Template.Internal`, read by `PartTreeRenderData.Compose`. Check them on a KSA upgrade.

Other readers of `Template.Internal` see what these classes clear. Since KSA 2026.12.7 (6005) the re-entry
effects' voxeliser skips internal templates when it voxelises part meshes (`AeroVoxelSourceGatherer.GatherPartMeshes`,
only when the "Part Meshes" debug source is picked; the default source is colliders), so in that mode, while
`IvaForceRender` is on, cabin meshes are voxelised with the hull; they sit inside it, so the shape barely changes.
Since KSA 2026.12.16 (6100) a part whose only models are internal is voxelised from its colliders in that mode.
`VehicleInteriorRender` clears its flags only while a tree composes, so the voxeliser never sees them cleared.
Since the same build parts are lit by the deferred pass (`PbrMaterialRenderer`); revealed interiors go through
the g-buffer like any hull part.

In unscience the types are public (kitchen-sink.lib calls `IvaForceRender` across assemblies); in Floaty they are
inside its own assembly. No assembly name is shipped by both mods, so the copies never meet. Each copy keeps its
own state: with both mods installed, either one may clear a flag, and each restores only what it cleared.

A change here rebuilds and re-releases both mods (their workflows list `shared/IvaRendering/**`).
