---
type: Validation Guide
title: "Purr2D2 checks and release specifics"
description: "Which checks gate a Purr2D2 release, how to run them from the repository root, and what is specific to Purr2D2's releases and updates."
tags: [validation, release, ci, checks]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

# Release specifics

Tags, channels, retention, version stamping and the pipeline are repository-wide: see
[Releases](../../../docs/releases.md) and [Distribution contract](../../../docs/distribution-contract.md).
Purr2D2 releases are tagged `purr2d2-MAJOR.RUN.0` (betas `...-beta`) from the run number of
`.github/workflows/purr2d2.yml`, with `release-major.txt` = `2`. Releases from the old standalone repository
were tagged `v1.N.0` / `v1.N.0-beta`; major `2` keeps the new versions ahead of them although the run
counter restarted.

The payload is `Purr2D2.dll`, `Purr2D2.deps.json`, `mod.toml`, `LICENSE` and the `Assets/` tree (manifests,
models, textures, audio, shaders), declared as `ModContent` in `Purr2D2.csproj`. The runtime bootstrap is
compiled from `shared/RuntimeBootstrap/`, so changes there also trigger a Purr2D2 build.

# Checks

`.github/workflows/purr2d2.yml` (`checks:`) is the authoritative CI list. It runs against the pinned KSA DLLs
and `Content` ($KSA_DLL_DIR) and needs `glslangValidator` (Vulkan SDK locally, `glslang-tools` in CI).
Locally the tools find the KSA snapshot at `../ksa-game-assemblies/current` beside the repository unless
`KSA_DLL_DIR` is set. From the repository root:

```sh
dotnet build mods/purr2d2/Purr2D2.slnx -c Release --nologo -v quiet
python3 tools/release/validate-stage.py artifacts/stage/purr2d2 --mod-id purr2d2 --project mods/purr2d2/Purr2D2.csproj
python3 tools/release/check-release-archive.py artifacts/stage/purr2d2 artifacts/dist/purr2d2-0.2.0.zip
python3 mods/purr2d2/tools/validate.py --run-tests --stage artifacts/stage/purr2d2
python3 mods/purr2d2/tools/check_runtime_bootstrap.py --entry-assembly mods/purr2d2/bin/Release/net10.0/Purr2D2.dll
python3 mods/purr2d2/tools/check_fragment_templates.py --content-only
python3 mods/purr2d2/tools/check_fragment_templates.py
python3 mods/purr2d2/tools/check_force_host.py
dotnet run --file mods/purr2d2/tools/inspect_host.cs -- ../ksa-game-assemblies/current/dll/KSA.dll mods/purr2d2/bin/Release/net10.0/Purr2D2.dll
```

| Check | What it covers |
|---|---|
| `tools/validate.py --run-tests` | Source/stage asset and manifest validation, saber shader compile/link and ABI, ~50 isolated managed suites generated from `src/` + `tests/` |
| `check_runtime_bootstrap.py` | 19 load-context cases built from the shared bootstrap; the built entry module calls it |
| `check_slices.py` | The slicer on exact shapes, damaged meshes, old saved fragments and the KSACars models ([what it checks](research-slicing.md#tests)) |
| `check_fragment_templates.py`, `check_force_host.py`, `check_mesh_growth_host.py`, `check_cape_cloth.py` | Production code against the real managed KSA types and IL |
| `check_cape_assets.py`, `check_wood_cut_assets.py`, `check_clutter_tint.py` | Generated asset integrity; native clutter shader patches compile |
| [`inspect_host.cs`](host-validation.md) | Hook signatures, private members and render order from PE metadata |
| `check_manual_contact_runtime.py` | Swings: random ones through random parts against a slow, dense oracle, crossings at 10 to 500 fps, strokes, pieces that appear later, and the queue of things to cut |
| `tests/*/` projects in `Purr2D2.slnx` | Slice timeline and diagnostics checks |

Checks that need data the KSA snapshot lacks stay local:

```sh
python3 mods/purr2d2/tools/check_slice_warmup.py --dependency-dir "$HOME/.nuget/packages/mathnet.numerics/5.0.0/lib/net6.0"
python3 mods/purr2d2/tools/check_slices.py --rounds 40 /path/to/Content/Core # every part, tree and rock of the game
```

Generated check projects and fixtures go to the ignored `mods/purr2d2/artifacts/checks/`; they pin their own
test-only package versions (see `mods/purr2d2/Directory.Build.props`). None of these checks launch KSA or
replace the native acceptance in [Acceptance record](ACCEPTANCE.md).

# Updating an installed mod

Back up `settings.json` and `Generated/`, remove the old `purr2d2/` folder, extract the new folder, restore
that saved content and restart KSA. This removes obsolete shipped files while keeping preferences and
generated slice data.
