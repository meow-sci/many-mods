---
type: Build Guide
title: Build system
description: The root MSBuild layer every project inherits - KSA reference resolution, host references, central package versions and solutions.
tags: [msbuild, dotnet, slnx, nuget]
resource: ../Directory.Build.props
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Commands

```sh
dotnet build ManyMods.slnx -c Release                 # everything
dotnet build mods/<id>/<Name>.slnx -c Release         # one mod (what its CI builds)
```

CI always builds Release. Debug is for local work only.

# Layers

| File | Role |
|---|---|
| `Directory.Build.props` | `net10.0`, C# 13, nullable, implicit usings, deterministic; `RepoRoot`; `KSAFolder` resolution; central package management on |
| `Directory.Build.targets` | Imports `build/KsaHost.targets` and `build/ModDistribution.targets`; pins the SDK-implicit ILLink package |
| `build/KsaHost.targets` | `HostAssembly` items become non-copying references; `UseStarMapApi` / `UseHarmony` add compile-only packages |
| `build/ModDistribution.targets` | The [distribution contract](distribution-contract.md) |
| `Directory.Packages.props` | Every NuGet version, once |
| `NuGet.Config` | nuget.org only, so local restores match CI |
| `global.json` | .NET 10 SDK, 10.0.400 or a later 10.0 feature band (CI installs the newest 10.0 SDK) |
| `Local.Build.props` | Untracked, optional, machine-specific overrides (e.g. `KSAFolder`) |

A folder may add its own `Directory.Build.props` / `.targets`; it must import the root one first with
`$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))`, otherwise the
root layer silently disappears for that folder.

# KSA reference assemblies

`KSAFolder` resolves, first match wins: `-p:KSAFolder` or `Local.Build.props`; `KSA_DLL_DIR`;
`../ksa-game-assemblies/current/dll` beside the repository. There is deliberately no fallback to an
installed game: mods compile against a pinned snapshot ([KSA upgrade corpus](upgrade-ksa/index.md)).

Declare what a project compiles against:

```xml
<PropertyGroup>
  <UseStarMapApi>true</UseStarMapApi>
  <UseHarmony>true</UseHarmony>
</PropertyGroup>
<ItemGroup>
  <HostAssembly Include="KSA;Brutal.Core;Brutal.ImGui" />
</ItemGroup>
```

A missing DLL fails with one clear error. Test executables that must load game types set
`HostAssemblyPrivate=true`. Game, StarMap and Harmony assemblies are never shipped.

# Packages

Versions live only in `Directory.Packages.props`; a `PackageReference` carries no `Version`. A project that
truly needs another version uses `VersionOverride` with a comment saying why. Projects may lock restores
with `RestorePackagesWithLockFile`; commit the generated `packages.lock.json`.

The SDK adds `Microsoft.NET.ILLink.Tasks` on its own to projects with trim or AOT analysis (`IsAotCompatible`,
`IsTrimmable`, ...), at a version that depends on the installed SDK, which would make lock files differ between
machines. `Directory.Build.targets` pins it to `ILLinkTasksVersion` from `Directory.Packages.props`; move that
when moving to a newer .NET 10 patch.

# Solutions

`ManyMods.slnx` lists every project, grouped in solution folders by mod, `shared` and `harness`. Each mod's
own `.slnx` lists that mod's projects plus any repository projects it builds against. Adding a project means
adding it to both.
