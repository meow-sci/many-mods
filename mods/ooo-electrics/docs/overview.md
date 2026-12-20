---
type: Mod Overview
title: Out of Power Systems overview
description: How the standalone light parts load in KSA and how to build and validate their distribution.
tags: [ooo-electrics, parts, asset-only]
resource: ../assets/RoverLights.xml
generated: { by: codex, at: 2026-12-17T18:18:00Z }
status: stable
---

# How KSA loads the lights

KSA reads the `assets` list in [mod.toml](../mod.toml) and registers the fifteen parts from
[RoverLights.xml](../assets/RoverLights.xml) under the stock `Lights` tag. They use KSA's own light
switch, power consumption, point-light markers, spot beams and keyframe animation. The [parts guide](parts.md) describes
the wiring and the [player guide](../README.md) lists the controls and power ratings.

[OutOfPowerSystems.csproj](../OutOfPowerSystems.csproj) uses `ModAssetOnly`. The ZIP contains the manifest,
license and XML at the root of `ooo-electrics/`, alongside `Meshes/` (render and collision GLBs),
`Animations/` (aiming clips) and `Textures/` (KTX2 files with their TOML manifests). XML paths resolve
from that installed folder. Keep file names and case in sync with the [art exports](art.md).

The Release build uses the checked-in exports from the [Blender library and assemblies](art.md). It needs no Blender run, game plugin or sibling mod.
The optional [integration test](game-tests.md) runs with OutOfOptions and ooo-launch-complex installed alongside Out of Power Systems.

# Build and check

Run from the repository root. The last command uses the local unstamped version.

```sh
dotnet build mods/ooo-electrics/OutOfPowerSystems.slnx -c Release
python3 tools/release/validate-stage.py artifacts/stage/ooo-electrics --mod-id ooo-electrics --project mods/ooo-electrics/OutOfPowerSystems.csproj
python3 mods/ooo-electrics/tools/check-parts.py artifacts/stage/ooo-electrics
python3 tools/release/check-release-archive.py artifacts/stage/ooo-electrics artifacts/dist/ooo-electrics-0.1.0.zip
```

Follow with [game tests](game-tests.md) after the current design receives approval. The build can verify the package layout, but KSA must load
the models to check attachment, switching and beam direction.

# Asset budget

The first ten-part build used two 1024 × 1024 atlases. The fifteen-part library reuses the modular head, cooling cassette, spacers, hardware and marker geometry and includes small color-specific lens maps.
The figures below count each shared resource once, including all mip levels.

| Measurement | Original ten-part build | Current fifteen-part build |
| --- | ---: | ---: |
| Unique render / picking / collision triangles | 14,324 / 444 / 120 | 2,124 / 132 / 84 |
| KTX2 files on disk | 1,264,911 B | 869,427 B |
| BC5/BC7 texture data | 11,184,768 B | 7,339,776 B |
| Installed payload | 2,129,761 B | 1,117,007 B |
| Release ZIP | 1,516,373 B | 924,558 B |

The two atlases keep 1024 px color and emission maps to preserve the LED dies and lens detail. The
normal and material maps ship at 512 px after comparison against the 1024 px renders. The five color
variants of the round marker share 128 px normal, material and emissive maps, with one 128 px diffuse
map per color. The five strip markers share 256 × 64 px normal, material and emissive maps, with one 256 × 64 px diffuse map per color. Mips continue down to a 4 px short edge. KSA's `textures` command reports BC5 for the normal maps and BC7 for the
others. Count 16 bytes per 4 × 4 block at each level, rounding up at the block boundary. This estimates
the texture payload alone, excluding driver allocations, frame buffers and lighting work.
