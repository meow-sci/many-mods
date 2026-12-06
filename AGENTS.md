# many-mods

One repository for every meow sci Kitten Space Agency (KSA) mod. Each top-level mod still ships as its own
installable mod and its own GitHub releases, tagged `<mod-id>-MAJOR.RUN.0` (betas `...-beta`) so Borea can
register each mod by tag prefix.

## Layout

```text
ManyMods.slnx                 every project in the repository
Directory.Build.props         shared defaults; KSA reference folder resolution
Directory.Build.targets       imports build/KsaHost.targets and build/ModDistribution.targets
Directory.Packages.props      central NuGet versions (StarMap.API, Lib.Harmony, ...)
NuGet.Config                  nuget.org only
global.json                   .NET 10 SDK
build/
  ksa-game-assemblies.env     the pinned KSA build CI compiles against (one place to upgrade)
  KsaHost.targets             HostAssembly items, UseStarMapApi / UseHarmony switches
  ModDistribution.targets     the single staging + ZIP contract (IsKsaMod / ModId / ModContent)
tools/release/                shared, prefix-aware release scripts and their self-checks
shared/                       source-shared code compiled into each consuming mod (no shared DLLs)
harness/                      ksa-agent game test harness + AgentBridge mod, reusable by every mod
mods/<mod-id>/                one folder per top-level mod: its .slnx, entry .csproj, mod.toml,
                              release-major.txt, sources, assets, tests, docs
.github/workflows/
  _mod-release.yml            reusable build / validate / publish / prune workflow
  <mod-id>.yml                one caller per mod: its trigger paths and its own run counter
```

## Rules

- Compile only against `../ksa-game-assemblies/current/dll` (the checkout beside this repository) or
  `KSA_DLL_DIR`. Never against an installed game.
- Every project targets `net10.0`; solutions are `.slnx`. Build with `dotnet build ManyMods.slnx -c Release`
  or a mod's own `mods/<id>/<Name>.slnx`.
- A mod's entry project sets `IsKsaMod`, `ModId` and `Version`; `mod.toml` `name` equals `ModId` and its
  `version` equals `Version`. A Release build writes `artifacts/stage/<id>/` and
  `artifacts/dist/<id>-<version>.zip` at the repository root. No packaging scripts.
- Host assemblies (KSA, Brutal.*, Planet.*, StarMap, Harmony) are compile-only: declare them as
  `<HostAssembly Include="..."/>` and use `UseStarMapApi` / `UseHarmony`. Package versions come from
  `Directory.Packages.props`.
- Code shared between mods is compiled into each mod as source (`shared/`), never shipped as a common DLL,
  because two mods shipping different builds of one assembly name collide in the game process.
- A mod folder's own `Directory.Build.props`/`.targets`, if it has one, must import the root file first.
- CI builds are always Release. A mod's workflow triggers only on paths that feed its payload.

## Upgrading KSA

1. Update the `ksa-game-assemblies` checkout beside this repository.
2. Change `build/ksa-game-assemblies.env` to the new build and commit sha.
3. `dotnet build ManyMods.slnx -c Release` and fix what breaks; run each mod's checks.
