# README.md management

Do not update the README.md when feature and bugfix work is done in this mod.

README.md is user-facing documentation for this mod and will be maintained manually.

# GitHub Actions management

The purr2d2 workflow only builds releases if files which impact the built mod (or the checks that gate it)
change.

When the mod is modified in a way where the inputs which should trigger a mod release change (for example a
new folder outside `mods/purr2d2/` or `shared/RuntimeBootstrap/` that feeds the payload), or a new check is
added, update `.github/workflows/purr2d2.yml` at the repository root to match: its `paths` filter and its
`checks:` block.

# Build and checks

From the repository root: `dotnet build mods/purr2d2/Purr2D2.slnx -c Release` writes
`artifacts/stage/purr2d2/` and `artifacts/dist/purr2d2-<version>.zip`. The payload is declared only by
`ModContent` items in `Purr2D2.csproj`; there are no packaging scripts. Mod checks live in `tools/` and
`tests/`; see `docs/releases.md` for the commands.
