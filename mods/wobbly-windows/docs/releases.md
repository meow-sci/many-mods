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

The November 25, 2026 compatibility review compared this snapshot with
`8d2ad13693adc15005e2f110c42fa6575f70fd40` (KSA 2026.11.16.5901).
No mod code changes were required; only the compatibility metadata and this pin
moved. Release compilation and all 13 game-free check groups passed against the
target DLLs on macOS ARM64; in-game acceptance remains pending on all supported
platforms. See
[the compatibility review](implementation-research.md#ksa-202611255949-compatibility-review-november-25-2026)
for the source audit and validation limits. The pin records the reviewed
snapshot, not in-game certification.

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
