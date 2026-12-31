# Terrain imprint renderer

Import `SurfaceMarks.props` after host references and reference the [game-free project](../../libs/SurfaceMarks/README.md).
Provide the local Style constants and lookup. Each consumer gets its own patch owner, profiler rows,
save hooks, draw buffers and atlas. The shared layer uses ProjectedDecals for the resolve hook and
linear texture cache. Its shader reads depth and terrain stencil before bloom.

EyeLow.w identifies Luna. The vertex shader applies stronger relief to absolute tile IDs 12 and up,
including mirrored EVA impacts and all Magic Legs marks. Walking and landing soles keep their
usual shading on every body. At distance
the shader uses opposing height samples along the sunlight direction to recover the slope
lost to mip filtering. Check the [Luna gallery](../../mods/magic-legs/docs/game-tests.md#terrain-contacts-with-all-three-mods)
and the One Small Step walk scenario together when changing this path.

Only One Small Step and Magic Legs need this renderer. The rover shader instead samples continuous tire
phase and wheel-specific slip. Blasto applies exhaust directly in the terrain material. All four
consumers track `libs/SurfaceMarks/**` in their workflows.
