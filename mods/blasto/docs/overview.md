---
type: Mod Overview
title: Blasto overview
description: What Blasto does, its project and tool map, payload, checks and harness hooks; read this first.
tags: [blasto]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# Blasto

Persistent rocket-exhaust blast marks on terrain and landing dust for KSA. One StarMap mod, one shipping DLL
(`Blasto.dll`). Player-facing behaviour and tuning are in the [README](../README.md).

- Mod id: `blasto`, for the release tags (`blasto-1.N.0`), installed folder, `ModId`, `mod.toml` name and ZIP. The
  display name is Blasto; the assembly stays `Blasto.dll`.
- Payload: `Blasto.dll`, `Blasto.deps.json`, `mod.toml`, `LICENSE` (Blasto's own MIT licence).
- Projects: `Blasto.csproj` is the entry (the only shipped assembly, sources in `src/`: `Core`, `Persistence`,
  `Simulation`, `Effects`, `Rendering`, `Harness`); `tests/Blasto.Tests.csproj` is a game-free console check program that links
  only the portable sources. No libraries.
- Tools: `tools/inspect_host.cs` (KSA host contract from KSA.dll metadata/IL) and `tools/validate-shaders.sh`
  (Blasto's shader transforms compiled, validated and linked against the game's terrain shaders).
- Checks, from the repository root after `dotnet build mods/blasto/Blasto.slnx -c Release` (all run in CI,
  `.github/workflows/blasto.yml`):

  ```sh
  dotnet run -c Release --no-build --project mods/blasto/tests/Blasto.Tests.csproj
  dotnet run --file mods/blasto/tools/inspect_host.cs -- ../ksa-game-assemblies/current/dll/KSA.dll artifacts/stage/blasto/Blasto.dll
  bash mods/blasto/tools/validate-shaders.sh   # needs glslc, spirv-val; glslangValidator optional
  ```
- In-game harness: `ksa-agent.json` registers the mod (`id` `blasto`) and the `blasto-reflections` profile;
  `blasto.*` bridge commands (`src/Harness/AgentCommands.cs`, logic in `src/Mod.Agent.cs`) and nine scenarios in
  `tests/game/scenarios/` cover the test mark, soil relief, exhaust and dust, rebuilds, tuning, saves, reflection probes and the
  window: [Testing Blasto in the game](game-tests.md). The wider acceptance list is in [Validation](VALIDATION.md).
  Repository-wide build, release and harness rules: [../../../docs/index.md](../../../docs/index.md).
- Upgrading KSA: follow the touchpoint map [docs/upgrade-ksa/mods/blasto.md](../../../docs/upgrade-ksa/mods/blasto.md)
  (fast path, every game touchpoint, watch signals, acceptance); its upgrade history
  holds the reviews from 6121 on, the one before is [ksa-6067-compatibility.md](ksa-6067-compatibility.md). A passing build proves little: the terrain pipeline
  seams do not fail compilation.
