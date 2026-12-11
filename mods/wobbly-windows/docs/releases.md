---
type: Release Notes
title: Wobbly Windows release maintenance
description: How Wobbly Windows releases from many-mods, its current compatibility target and local verification commands.
tags: [releases, compatibility]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# Release maintenance

Wobbly Windows follows the repository-wide release process in
[docs/releases.md](../../../docs/releases.md): `main` publishes `wobbly-windows-MAJOR.RUN.0`, other
branches publish `wobbly-windows-MAJOR.RUN.0-beta`, using `release-major.txt` (now `2`) and the run number
of `.github/workflows/wobbly-windows.yml`. The KSA build is pinned for every mod in
`build/ksa-game-assemblies.env`; move it only with a compatibility review.

Current compatibility target: KSA 2026.12.7.6067 (assemblies
`c3f09274b83a03083d9faa7f4354efc13794267b`), reviewed on December 11, 2026 against the previous target
KSA 2026.11.25.5949 (`618c2a1370df423099e297b20382aa419a4b04d3`). No mod code changes were required;
only `Compatibility.ReferenceGameBuild` moved. The Release build, all 13 game-free check groups and the
stage and archive validation passed on Windows x64; in-game acceptance remains pending on all supported
platforms. See [the compatibility review](ksa-6067-compatibility.md) for the source audit and validation
limits, and [the touchpoint map](../../../docs/upgrade-ksa/mods/wobbly-windows.md) for the next upgrade. The
pin records the reviewed snapshot, not in-game certification.

The shared Release build owns staging, ZIP creation and hashing. CI validates the staged folder
(identity, versions, no host assemblies), runs the game-free checks, then compares the release ZIP
byte-for-byte with the stage and verifies its checksum. No game assemblies are distributed. These checks
do not launch KSA or replace the in-game acceptance described in the README.

Local verification from the repository root (.NET 10; no GitHub writes):

```sh
dotnet build mods/wobbly-windows/WobblyWindows.slnx -c Release
python3 tools/release/validate-stage.py artifacts/stage/wobbly-windows --mod-id wobbly-windows --project mods/wobbly-windows/WobblyWindows.csproj
python3 tools/release/check-release-archive.py artifacts/stage/wobbly-windows artifacts/dist/wobbly-windows-0.1.0.zip
dotnet run -c Release --project mods/wobbly-windows/tests/WobblyWindows.Checks.csproj
```

When updating an installed mod, back up `settings.json`, remove the old
`wobbly-windows/` folder, extract the new folder, restore the saved settings,
and restart KSA.
