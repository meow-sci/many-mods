# Terrain imprint renderer

Import `SurfaceMarks.props` after host references and reference the [game-free project](../../libs/SurfaceMarks/README.md).
Provide the local Style constants and lookup. Each consumer gets its own patch owner, profiler rows,
save hooks, draw buffers and atlas. The shared layer uses ProjectedDecals for the resolve hook and
linear texture cache. Its shader reads depth and terrain stencil before bloom.

EyeLow.w enables stronger relief for One Small Step on every body and for Magic Legs on Luna.
The vertex shader applies it to absolute tile IDs 12 and up, including mirrored impacts.
Walking and landing soles use a fixed 1.15 relief multiplier on every body. As the ribs blur, the shader preserves some bed shadow. Distant soles and impacts use opposing
height samples along the sunlight direction to recover the slope lost to mip filtering.
Check the [vehicle gallery](../../mods/magic-legs/docs/game-tests.md#terrain-contacts-with-all-three-mods)
and the [Luna and Mars EVA galleries](../../mods/one-small-step/docs/game-tests.md#isolated-game)
when changing this path.

Only One Small Step and Magic Legs need this renderer. The rover shader instead samples continuous tire
phase and wheel-specific slip. Blasto applies exhaust directly in the terrain material. All four
consumers track `libs/SurfaceMarks/**` in their workflows.
