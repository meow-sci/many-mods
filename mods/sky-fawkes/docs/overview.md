---
type: Mod Overview
title: sky-fawkes overview
description: What sky-fawkes does, its projects and assemblies, what it ships, where its checks live and how to run them from the repository root, and its in-game test hooks.
tags: [sky-fawkes, overview, reentry, plasma, vfx]
resource: ../SkyFawkes.csproj
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What it does

Atmospheric-entry plasma for KSA vessels: a glowing shock layer, a trail, streamers and sparks torn off the hull and a
hot hull, driven by the atmosphere the vessel flies through. It is volumetric and lives on the GPU: each glowing craft
has a box of cells in which compute shaders solve the gas flow round its parts, and every view marches through it. Mod id
`sky-fawkes`; assembly and namespace `SkyFawkes`; Harmony prefixes and postfixes into the game's frame, light and
draw paths, custom Vulkan shaders, a settings window in the game's console style under Mods > Sky Fawkes. The specification is
[DESIGN.md](DESIGN.md).

# Projects

| Project | Role |
|---|---|
| `SkyFawkes.csproj` | Entry project (`IsKsaMod`, `ModId` `sky-fawkes`): `src/**`, `Assets/**` as payload, harness SDK attribute compiled in |
| `tests/core/SkyFawkes.CoreChecks.csproj` | Game-free checks: compiles `src/Core` without game references |

`SkyFawkes.slnx` holds both. `src/Core` is plain .NET (no KSA, Brutal, StarMap or Harmony) so the checks can compile
it.

# Payload

`artifacts/stage/sky-fawkes/`: `SkyFawkes.dll`, `SkyFawkes.deps.json`, `mod.toml`, `LICENSE` (the repository's)
and `Assets/` (`sky-fawkes.xml`, the shader stages `Shaders/*.comp|vert|frag` and the shared GLSL in
`Shaders/Content/SkyFawkes/`). Exactly the layout the stand-alone repository shipped.

# Checks (from the repository root)

```sh
dotnet build mods/sky-fawkes/SkyFawkes.slnx -c Release
python3 mods/sky-fawkes/tools/validate.py --source --stage artifacts/stage/sky-fawkes    # CI
dotnet run -c Release --no-build --project mods/sky-fawkes/tests/core/SkyFawkes.CoreChecks.csproj   # CI
dotnet run --file mods/sky-fawkes/tools/inspect_host.cs -- "$KSA_DLL_DIR/KSA.dll" \
  artifacts/stage/sky-fawkes/SkyFawkes.dll --project mods/sky-fawkes/SkyFawkes.csproj    # CI: hook targets
python3 mods/sky-fawkes/tools/check_shaders.py      # compiles with the installed game's shaderc; not in CI
mods/sky-fawkes/tools/check_all.sh                  # all of the above plus scenario format checks
```

Every game touchpoint, with where to look when the game changes, is in the repository's upgrade corpus,
[docs/upgrade-ksa/mods/sky-fawkes.md](../../../docs/upgrade-ksa/mods/sky-fawkes.md); its upgrade history has the
last upgrade (6121). The one before has a review of its own, [ksa-6067-compatibility.md](ksa-6067-compatibility.md).

The CI workflow is `.github/workflows/sky-fawkes.yml`; releases follow the repository's
[release process](../../../docs/releases.md) (tags `sky-fawkes-2.N.0`).

# In the game

Through the repository harness: layer `mods/sky-fawkes/ksa-agent.json`, scenarios and test vehicles in
`tests/game/`, bridge commands `skyfawkes.state`, `skyfawkes.settings`, `skyfawkes.animate`, `skyfawkes.gas`. See
[Testing sky-fawkes in the game](game-tests.md).
