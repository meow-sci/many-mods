# many-mods: agent constitution

This repository holds every meow sci mod for Kitten Space Agency (KSA). Each top-level mod in `mods/<mod-id>/`
builds, releases (tags `<release-tag-prefix>MAJOR.RUN.0`, listed in the Borea mod manager by prefix) and documents itself
independently, on one shared build layer. The game changes often, so the repository is organised to make
a KSA upgrade one pin and one build, and to let any agent pick up work from the repository alone.

Read this file first, then only what the task needs: the root knowledge bundle `docs/index.md` for
repository-wide work, a mod's `mods/<id>/AGENTS.md` and `mods/<id>/docs/index.md` for mod work.

## Articles

1. **Compile against the pinned snapshot only.** Game DLLs come from the `ksa-game-assemblies` checkout beside
   this repository (`../ksa-game-assemblies/current/dll`) or `KSA_DLL_DIR`, pinned for CI in
   `build/ksa-game-assemblies.env`. Never build against an installed game. Decompiled game sources are in
   `../ksa-game-assemblies/current/decomp`.
2. **One build layer.** Projects inherit `Directory.Build.props/.targets`; declare game references as
   `HostAssembly`, loader references with `UseStarMapApi` / `UseHarmony`; package versions live only in
   `Directory.Packages.props`. `net10.0`, `.slnx` solutions. Every project is in `ManyMods.slnx` and in its
   mod's `.slnx`. → `docs/build-system.md`
3. **The Release build is the distribution.** `dotnet build -c Release` alone produces
   `artifacts/stage/<mod>/` and `artifacts/dist/<mod>-<version>.zip` through `build/ModDistribution.targets`.
   No packaging scripts; host assemblies never ship. CI builds Release only. → `docs/distribution-contract.md`
4. **Mods stay independent.** Keep each mod's workflow trigger paths exact for its own inputs and declared dependencies.
   Share private DLLs from `libs/` or source from `shared/`. StarMap gives each mod its own assembly load context.
   Add each shared project directory to every consumer's workflow. For shared type identity, a provider exports a contract
   that it alone ships; consumers import it and depend on its contract sources for builds. A mod's internals never
   leak into the root docs (except its game touchpoint map in `docs/upgrade-ksa/mods/`, see article 10), and
   repository-wide facts never get copied into a mod. → `docs/shared-code.md`,
   `docs/ci-workflows.md`
5. **Conventional Commits, always.** `type(scope): summary`, scope = mod id(s) or `shared`/`harness`/`release`/
   `repo`; `!` or `BREAKING CHANGE:` when players must act. Commit at each logical step. Subjects become the
   player-facing changelog and release notes, so write them for players. Never edit a `CHANGELOG.md` by hand.
   → `docs/commits-and-changelogs.md`
6. **Docs and instructions move with the code.** Every change updates the concepts it makes stale, in the same
   commit, in the right bundle (root `docs/` for the repository, `mods/<id>/docs/` for one mod). When you
   learn something the next agent would have to rediscover, write it down; when an instruction is wrong, fix
   it. Faults you find or leave open go into the mod's known issues, with how to see them, what was tried and the
   next step. Keep this file short and push detail into bundle concepts. → `docs/agent-maintenance.md`
7. **Knowledge bundles follow OKF v0.2.** Every `docs/` folder is a bundle: `index.md` (root declares
   `okf_version: "0.2"`) lists each concept with its description; `log.md` records structural changes
   newest-first; every concept has frontmatter with `type` and `description`.
8. **Verify, then say exactly what was verified.** Build what you touched in Release and run its checks.
   In-game behaviour needs the harness (`harness/`, `docs/test-harness.md`) and a local game; if you could not
   run it, say so. Every mod keeps scripted scenarios for its features, and a feature change updates them.
   → `docs/agent-maintenance.md`
9. **Ask before outward actions.** Pushing, publishing releases, changing repository settings or secrets, and
   registering mods in Borea need the owner's go-ahead. Pushing any branch publishes beta releases.
10. **Every change keeps the KSA upgrade corpus current.** `docs/upgrade-ksa/` maps, per mod and per `shared/`
    module, every place the code meets the game (Harmony patches, reflection, typed calls, shaders, render
    passes and formats, content ids, lifecycle hooks) and where in the game to look when it changes. A
    feature, fix, refactor or removal that adds, changes or drops a touchpoint updates its row in
    `docs/upgrade-ksa/mods/<id>.md` in the same commit; a KSA upgrade follows
    `docs/upgrade-ksa/procedure.md` and ends with a `docs/upgrade-ksa/builds/<build>.md` record.
    Always document game customizations in both the mod's docs and its upgrade map, even when an existing
    hook changes behavior without gaining a new symbol. Record the stock path, the exact change and its scope,
    the game symbols or assets involved, and how to verify the changed and unaffected paths on the next build.
    A diff that moves a touchpoint without its row is incomplete. → `docs/upgrade-ksa/maintenance.md`
11. **Every mod's listing stays current.** `mod-listings/mods.json` describes each mod for Borea and the forum.
    A new mod, or a change to what a mod does, its name, tags, loader or media, updates its entry in the same
    change; never edit the files `mod-listings/generate.ts` writes. Run the generator after such a change, and
    after a stable release that follows a KSA upgrade. → `docs/mod-listings.md`

12. **Use the instance data directory for new mod-level storage.** Open
    `ModDataDirectory.Open(KSA.Constants.DocumentsFolderPath, "<mod-id>")` from `shared/ModData` for
    `<instance>/.mods/<mod-id>/`. Leave existing persistence unchanged unless the user explicitly asks
    to change it. Keep per-save and vehicle data in their own scope. See [shared code](docs/shared-code.md#mod-level-data).

## Brand canon

The fictional affiliated mod family belongs to Out of Options (OoO). Follow the [brand convention](docs/ooo-branding.md) for package IDs, subsidiary names, UI labels and public XML prefixes.

## Part art iteration

Use the shared Blender showcase's default `ksa` profile for quick part design reviews. Iterate on the authored Blender library and texture masters first, with contact sheets for the user's approval. Export and use the native KSA render harness after the visual design has been approved. See [the modeling workflow](docs/part-modeling.md#showcase-renders) and [showcase options](tools/modeling/showcase.md).

## Quick reference

```sh
dotnet build ManyMods.slnx -c Release                          # everything
dotnet build mods/<id>/<Name>.slnx -c Release                  # one mod
python3 tools/release/test_release_tools.py                    # release tooling self-checks
python3 tools/release/validate-stage.py artifacts/stage/<mod> --mod-id <mod> --project mods/<id>/<Entry>.csproj
python3 tools/release/changelog.py notes --mod-id <id> --version 2.99.0   # preview release notes
node mod-listings/generate.ts                                  # Borea listings, forum posts and PR links
```

Tasks: add a mod → `docs/adding-a-mod.md`; upgrade KSA → `docs/upgrade-ksa/index.md`; releases →
`docs/releases.md`; Borea and forum listings → `docs/mod-listings.md`; layout → `docs/repository-layout.md`.
