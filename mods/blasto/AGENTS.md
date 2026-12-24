# Blasto: agent notes

Read the root `AGENTS.md` first. Then `docs/index.md` (this mod's bundle).

- Build: `dotnet build mods/blasto/Blasto.slnx -c Release` (stage `artifacts/stage/blasto/`).
- Checks (also in `.github/workflows/blasto.yml`): `dotnet run -c Release --project mods/blasto/tests/Blasto.Tests.csproj`;
  `dotnet run --file mods/blasto/tools/inspect_host.cs -- <KSA.dll> artifacts/stage/blasto/Blasto.dll`;
  `bash mods/blasto/tools/validate-shaders.sh` (needs glslc, spirv-val; glslangValidator optional).
- The mod id is `blasto` everywhere: installed folder, `ModId`, `mod.toml` name, ZIP and release tags. `Blasto` is the
  display name (release title, menus, Borea `name`) and the assembly name (`Blasto.dll`, `EntryAssembly`).
- The terrain renderer swaps native `PlanetRenderer` pipelines and recompiles the stock terrain shaders. After a KSA
  upgrade, a passing build proves little: run `inspect_host.cs` and `validate-shaders.sh`, and work through
  the touchpoint map `docs/upgrade-ksa/mods/blasto.md` (repository root), which replaces the standalone repository's
  `upgrade-ksa` skill; then `docs/INTEGRATION.md`. The map's upgrade history holds
  the review of each build (before 6121: `docs/ksa-*-compatibility.md`).
- No glslc on Windows: see that map's Fast path for compiling the shader transforms with the game's own shaderc.
- In game: `harness/ksa-agent --mod blasto launch --build`, then `run smoke` and the scenarios in
  `tests/game/scenarios/` (`reflections` needs `--profile blasto-reflections`); `docs/game-tests.md`. A player-facing
  change extends the scenario that proves it and, when a picture cannot show it, `blasto.state` (`src/Mod.Agent.cs`).
  Window buttons go through `Mod` methods shared with the `blasto.*` commands; keep them shared.
