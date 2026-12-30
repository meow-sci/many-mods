---
type: Checklist
title: Adding a mod
description: Steps for a new top-level mod or a submod lifted out of another mod, so it builds, releases and is documented like the rest.
tags: [mods, checklist]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Checklist

1. Pick the mod id: lower-case kebab-case; it is the folder name, installed folder and `ModId`. The release tag prefix
   defaults to `<id>-`. If that overlaps another listing prefix, select a unique `release-tag-prefix` in the workflow.
   Changing it later breaks Borea's registration and existing installs. `mod.toml` uses this as its default name;
   see the [distribution contract](distribution-contract.md) for an explicit friendly name.
2. Create `mods/<id>/` with the files in [Repository layout](repository-layout.md): `<Name>.slnx`, entry
   `.csproj` per the [distribution contract](distribution-contract.md), `mod.toml`, `release-major.txt`
   (`1` for a brand-new mod), `README.md`, `AGENTS.md`, and `docs/` as an OKF bundle with
   `index.md`, `log.md` and an `overview.md` concept.
   A mod with no code sets `ModAssetOnly` ([asset-only mods](distribution-contract.md#asset-only-mods));
   see `mods/ooo-electrics/` for an example. Steps about host references, bridge commands and `harness/sdk/**` do
   not apply to it, since it has no assembly to hold them.
3. Use `HostAssembly`, `UseStarMapApi`, `UseHarmony`; no package versions in the project. Import any
   [shared code](shared-code.md) modules rather than copying them.
4. Add every project to `ManyMods.slnx` (in a solution folder named after the mod) and to the mod's own
   `.slnx`.
5. Add `.github/workflows/<id>.yml` from an existing mod's workflow ([CI workflows](ci-workflows.md)), with
   its game-free checks.
6. Add a `mods/<id>/ksa-agent.json` so the [game test harness](test-harness.md) can deploy and launch it, then
   give the mod scripted in-game coverage from the start: `<prefix>.*` bridge commands (a `<prefix>.state` plus one
   per feature action), one scenario per feature area in `mods/<id>/tests/game/scenarios/`, `'harness/sdk/**'`
   in the workflow's trigger paths, and `mods/<id>/docs/game-tests.md` listing every command and scenario and
   what it proves ([how](test-harness.md#scripted-coverage)).
7. Write the mod's game touchpoint map, `docs/upgrade-ksa/mods/<id>.md`, from the
   [touchpoint map format](upgrade-ksa/touchpoint-map-format.md), and list it in
   [the upgrade corpus index](upgrade-ksa/index.md) and [game subsystems](upgrade-ksa/game-subsystems.md).
8. `dotnet build mods/<id>/<Name>.slnx -c Release`, validate the stage
   ([Releases](releases.md)), run the checks, and run every scenario in the game.
9. Add a row for the mod to the root `README.md` table (link to its README, one sentence on what it does).
10. Add the mod to `mod-listings/mods.json` (its generator fails on a missing mod) and its media to
    `mods/<id>/docs/media/`, then run the generator, and again after the first stable release:
    [Mod listings](mod-listings.md#keeping-it-current).
11. Commit as `feat(<id>): ...`. Ask Alex to post the forum thread and open the Borea PR from `links.md`.

# Lifting a submod out of a mod

Remove references to the extracted feature from the parent mod's projects, payload, menus, settings and saves.
Check [private load contexts and exported contracts](shared-code.md) for libraries both mods still need.
Verify the parent builds and runs independently. Document installation and settings migration in the new
mod's README. Mark the change breaking in the parent's commit (`feat(<parent>)!: move <submod> into its own mod`).
