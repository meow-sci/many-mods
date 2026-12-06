---
type: CI Guide
title: CI workflows
description: One GitHub Actions workflow per mod with path filters, the shared reusable release workflow, and repository-wide checks.
tags: [github-actions, ci]
resource: ../.github/workflows/
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Workflows

| File | Runs on | Does |
|---|---|---|
| `<mod-id>.yml` | pushes and PRs touching that mod's inputs, manual dispatch | calls `_mod-release.yml` for one mod; may add mod-only jobs (purrtty's native build and 3-OS test matrix) |
| `_mod-release.yml` | `workflow_call` only | build (Release), validate, mod checks, release notes, publish, changelog commit, prune |
| `harness.yml` | `harness/**`, `mods/*/ksa-agent.json`, `mods/*/tests/game/scenarios/**`, root build files | builds the harness in Release, runs its checks, loads every mod layer and format-checks every scenario; never releases |
| `commits.yml` | PRs to main | every commit subject is a Conventional Commit |

# Isolation by paths

A mod's workflow lists only the paths that feed its payload:

```yaml
paths: &mod-paths
  - 'mods/<id>/**'
  - '!mods/<id>/docs/**'
  - '!mods/<id>/CHANGELOG.md'
  - 'shared/<Module>/**'          # each shared module it imports
  - 'build/**'
  - 'tools/release/**'
  - 'Directory.Build.props'
  - 'Directory.Build.targets'
  - 'Directory.Packages.props'
  - 'NuGet.Config'
  - 'global.json'
  - 'LICENSE'
  - '.github/workflows/<id>.yml'
  - '.github/workflows/_mod-release.yml'
```

Exclusions must follow the include they narrow. Changing the shared build layer builds every mod; that is
intended. Keep the workflow file name stable: its run number is the mod's version counter
([Releases](releases.md)).

# Calling the reusable workflow

```yaml
jobs:
  release:
    uses: ./.github/workflows/_mod-release.yml
    permissions:
      contents: write
    with:
      mod-id: sky-fawkes
      title: Sky Fawkes
      solution: mods/sky-fawkes/SkyFawkes.slnx
      project: mods/sky-fawkes/SkyFawkes.csproj
      # mod-name: purrTTY            # only when the installed folder differs from mod-id
      checks: |
        dotnet run -c Release --no-build --project mods/sky-fawkes/tests/core/SkyFawkes.CoreChecks.csproj
    secrets:
      KSA_GAME_ASSEMBLIES_PAT: ${{ secrets.KSA_GAME_ASSEMBLIES_PAT }}
```

`checks` runs after the Release build with `KSA_DLL_DIR` set; use `--no-build` so nothing rebuilds in Debug.

`pre-build-artifact` (with `pre-build-artifact-path`) downloads an artifact that an earlier job of the
calling run uploaded, into that path, before the build. purrtty uses it for its natives: its `native` job
cross-builds libghostty-vt for every platform once on Linux, and both its test matrix and the release build
consume that one artifact instead of building natives per runner.

# Secrets and permissions

`KSA_GAME_ASSEMBLIES_PAT` (repository secret) reads the private `meow-sci/ksa-game-assemblies`. Build jobs are
read-only; publish, changelog and prune jobs get `contents: write`. Fork pull requests skip the build because
they cannot read the private assemblies.

# Concurrency

A push that touches shared inputs (`build/`, `tools/release/`, root props) releases every mod at once, so
several changelog jobs push to `main` together. Concurrency groups are per mod (`changelog-main-<id>`,
`release-cleanup-<id>-<channel>`), never repository-wide: GitHub keeps only one *pending* run per group and
cancels the rest, which once dropped a mod's CHANGELOG commit. The changelog job instead refetches `main`,
regenerates and retries its push until it lands.
