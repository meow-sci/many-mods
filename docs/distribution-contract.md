---
type: Build Contract
title: Distribution contract
description: How a Release build alone produces each mod's complete installable folder, ZIP and checksum, with no packaging scripts.
tags: [distribution, msbuild, packaging]
resource: ../build/ModDistribution.targets
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Contract

`dotnet build -c Release` of a mod's entry project, with nothing else run, produces:

```text
artifacts/stage/<ModId>/                 the complete installable mod folder
artifacts/dist/<ModId>-<Version>.zip     <ModId>/... inside
artifacts/dist/<ModId>-<Version>.zip.sha256
```

No Python, shell or `Exec` step assembles the payload. Scripts only validate it and publish it.

# Entry project

```xml
<PropertyGroup>
  <IsKsaMod>true</IsKsaMod>
  <ModId>sky-fawkes</ModId>      <!-- installed folder name = mod.toml name -->
  <Version>0.1.0</Version>        <!-- = mod.toml version; CI stamps both -->
</PropertyGroup>
<ItemGroup>
  <ModContent Include="Assets/**/*.xml" ModPath="Assets/%(RecursiveDir)%(Filename)%(Extension)" />
</ItemGroup>
```

The payload is: the entry assembly; its `.deps.json`; `mod.toml`; `LICENSE` (the mod's own if it has one,
otherwise the repository's); every DLL of the project's `ProjectReference` graph (owned libraries); and every
`ModContent` item at its `ModPath` (default: its file name). Third-party runtime DLLs and native libraries
are listed as `ModContent`.

The build fails when a payload input is missing, when `mod.toml`'s name or version disagrees with the
project, or when a host assembly (KSA, Brutal.\*, Planet.\*, StarMap\*, 0Harmony) would be shipped.
`BuildModDistribution=false` skips staging (for check or test variants of an entry project).

# Validation

CI runs `tools/release/validate-stage.py` (identity, versions, entry DLL, no host assemblies) and
`tools/release/check-release-archive.py` (ZIP equals the stage byte for byte; checksum matches). A mod may
add stricter checks of its own (exact inventory, shader validation) in its workflow's `checks`.
