---
type: Release Process
title: Releases
description: Tag scheme, channels, retention and the per-mod release pipeline for every mod released from many-mods.
tags: [releases, borea, github]
resource: ../.github/workflows/_mod-release.yml
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Releases

Every top-level mod releases independently from this one repository.

## Tags and channels

| Push to | Release | Tag |
|---|---|---|
| `main` | stable | `<release-tag-prefix>MAJOR.RUN.0` |
| any other branch | prerelease (beta) | `<release-tag-prefix>MAJOR.RUN.0-beta` |
| pull request, tag ref | none (build and validate only) | |

Borea registers each mod against its tag prefix, which defaults to `<mod-id>-`. A mod workflow can set
`release-tag-prefix` including the trailing dash, with the same `release_tag_prefix` in `mod-listings/mods.json`.
Prefixes must not overlap because Borea discovers releases by prefix. The package folder, ZIP name and workflow ID stay tied to the mod ID.
`MAJOR` is
`mods/<mod-id>/release-major.txt`, edited by hand. `RUN` is the run number of the mod's own workflow,
`.github/workflows/<mod-id>.yml`, so each mod counts its builds separately and gaps are normal. Keep each
workflow's file name: renaming it restarts its counter. Mods that had releases in their own repository
moved to major `2` here, so no version looks like a downgrade.

No release is marked GitHub "Latest" (that badge is per repository, not per mod). Release descriptions
and each mod's CHANGELOG.md come from Conventional Commits; see [Commits and changelogs](commits-and-changelogs.md).

After publishing, cleanup keeps the newest 10 stable and 5 beta releases of that mod (all its beta
branches share one pool) and deletes older ones with their tags. Only published, non-draft tags of the
exact `<release-tag-prefix>MAJOR.RUN.0[-beta]` form are ever touched; a mod with a custom prefix also counts
releases under its original `<mod-id>-` prefix in the same pool. Other mods' releases and hand-named releases are left alone.

Native build inputs are released here too, under their own tags: `libghostty-vt-<version>` (a zip of the
libghostty-vt libraries for every platform, built by `.github/workflows/libghostty-vt.yml`, see
[natives/libghostty-vt/README.md](../natives/libghostty-vt/README.md)) and `fontstack-ft<freetype>-hb<harfbuzz>`
(one FreeType + HarfBuzz library per platform, built by `.github/workflows/fontstack.yml`, see
[natives/fontstack/README.md](../natives/fontstack/README.md)). They are not mods, are never cleaned
up, and a published one is never replaced; mods download and checksum them at build time.

## Listings

A release reaches Borea by itself once the mod is listed there. What the listing and the forum post say comes from
`mod-listings/`; which releases need an update there is in [Mod listings](mod-listings.md#keeping-it-current).

## What triggers a mod's workflow

Changes under `mods/<mod-id>/` (except its `docs/`), the shared build layer (`build/`, root
`Directory.*` files, `NuGet.Config`, `global.json`, `LICENSE`), `tools/release/`, any `shared/` module the
mod compiles in, and the workflow files themselves. A change to one mod does not build or release the
others. A change to the shared build layer builds every mod, which is the point of a KSA upgrade.

## Pipeline

`.github/workflows/_mod-release.yml`, called by each mod's workflow:

1. Check out the repository and `meow-sci/ksa-game-assemblies` at the commit in
   `build/ksa-game-assemblies.env` (needs the `KSA_GAME_ASSEMBLIES_PAT` secret: read-only Contents access
   to that repository).
2. Self-check the release tooling (`tools/release/test_release_tools.py`).
3. Compute metadata, stamp `<Version>` and `mod.toml` together (CI checkout only; never committed).
4. `dotnet build mods/<id>/<Name>.slnx -c Release`. The build alone assembles
   `artifacts/stage/<id>/` and `artifacts/dist/<id>-<version>.zip` (+ `.sha256`); see
   `build/ModDistribution.targets`.
5. `tools/release/validate-stage.py`, then the mod's own checks, then
   `tools/release/check-release-archive.py` (ZIP equals stage byte for byte; checksum matches).
6. Generate release notes from the mod's commits since its previous release.
7. Publish, append the section to the mod's CHANGELOG.md (stable only), and prune, in separate jobs
   with `contents: write`.

## Local verification

```sh
python3 tools/release/test_release_tools.py
dotnet build mods/<id>/<Name>.slnx -c Release
python3 tools/release/validate-stage.py artifacts/stage/<id> --mod-id <id> --project mods/<id>/<Entry>.csproj
python3 tools/release/check-release-archive.py artifacts/stage/<id> artifacts/dist/<id>-<version>.zip
```
