# Out of Alignment Rovers

Read [repository instructions](../../AGENTS.md), [brand convention](../../docs/ooo-branding.md), and [the asset documentation](docs/index.md).

- Commit scope: `ooo-rovers`. This is an asset-only package. Use the [public XML contract](../ooo-rovers-core/docs/contracts.md) and avoid special treatment in the core code.
- Keep part meshes, pivots, dimensions and XML consistent. Run `python tools/check-parts.py --write-json` from this mod folder after editing physics metadata, then build Release and run the stage check.
- Preserve art sources, names, UVs, normals and efficient models. The [art guide](docs/rovers/art.md) explains the pipeline.
- Ready-made designs use `OutOfOptionsPrebuilt` declarations and native saved craft folders. Keep IDs unique and space-free.
