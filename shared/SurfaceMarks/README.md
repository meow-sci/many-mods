# Terrain imprint renderer

Import `SurfaceMarks.props` after host references and reference the [game-free project](../../libs/SurfaceMarks/README.md).
Provide the local Style constants and lookup. Each consumer gets its own patch owner, profiler rows,
save hooks, draw buffers and atlas. The shared layer uses ProjectedDecals for the resolve hook and
linear texture cache. Its shader reads depth and terrain stencil before bloom.

Only One Small Step and Magic Legs need this renderer. The rover shader instead samples continuous tire
phase and wheel-specific slip. Keep all three consumers in the private library build triggers.
