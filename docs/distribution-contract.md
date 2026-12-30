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
  <ModId>sky-fawkes</ModId>      <!-- installed folder and ZIP id -->
  <Version>0.1.0</Version>        <!-- = mod.toml version; CI stamps both -->
</PropertyGroup>
<ItemGroup>
  <ModContent Include="Assets/**/*.xml" ModPath="Assets/%(RecursiveDir)%(Filename)%(Extension)" />
</ItemGroup>
```

The manifest `name` defaults to `ModId`. A project may explicitly declare one literal `ModDisplayName`
to use a friendly manifest name. Its `mod.toml` must contain that exact name. `ModId` still determines the
stage folder, archive name and folder inside the archive.

The payload is: the entry assembly; its `.deps.json`; `mod.toml`; `LICENSE` (the mod's own if it has one,
otherwise the repository's); every DLL of the project's `ProjectReference` graph (owned libraries); and every
`ModContent` item at its `ModPath` (default: its file name). Third-party runtime DLLs and native libraries
are listed as `ModContent`.

## Asset-only mods

A mod that is only game XML and assets (for example `mods/ooo-electrics/`) has no `[StarMap]` table in `mod.toml`,
so the game loads it without StarMap. It lists its XML in `assets` and sets `<ModAssetOnly>true</ModAssetOnly>`
in its entry project. The project then compiles nothing that ships: the payload is `mod.toml`, `LICENSE` and the
`ModContent` items, and the build fails if any DLL reaches it. Everything else (version stamp, stage, ZIP,
checksum, workflow) is the same as for a code mod, which is why it still has a `.csproj`.

## Failures

The build fails when a payload input is missing, when `mod.toml`'s name or version disagrees with the
project's `ModDisplayName` (default `ModId`) or `Version`, or when a host assembly would be shipped: the loader's (StarMap\*, 0Harmony) or any DLL the pinned
game snapshot itself contains (KSA, Brutal.\*, Planet.\*, Bepu\*, CommunityToolkit.\*, ...), compared by
file name against `$(KSAFolder)`.
`BuildModDistribution=false` skips staging (for check or test variants of an entry project).

# Validation

CI runs `tools/release/validate-stage.py` (identity, versions, entry DLL, or for a mod without a `[StarMap]`
table no DLL at all and every file of its `assets` list, no host assemblies in the folder
or in `.deps.json`, checked against `$KSA_DLL_DIR`) and
`tools/release/check-release-archive.py` (ZIP equals the stage byte for byte; checksum matches). A mod may
add stricter checks of its own (exact inventory, shader validation) in its workflow's `checks`.

## Imported provider assemblies

Multiple mods can ship the same privately referenced library. StarMap resolves each copy in its
own mod context after host assemblies and explicit imports. See [resolution order](shared-code.md).
Add the library directory to every consuming release workflow and verify the DLL in each stage.

A StarMap service provider ships its exported contract assembly with its own payload. A consumer declares the provider
and imports its exported assembly in `mod.toml`. Its contract ProjectReference has `Private="false"`, so the consumer's
Release stage excludes the provider DLL. Validate both payloads separately and test their combined installation.
See [shared code](shared-code.md#starmap-provider-contracts).
