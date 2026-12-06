# Release maintenance

Purr2D2 follows the repository-wide release process in
[docs/releases.md](../../../docs/releases.md): `main` publishes `purr2d2-MAJOR.RUN.0`, every other branch
publishes `purr2d2-MAJOR.RUN.0-beta`, using `release-major.txt` (now `2`) and the run number of
`.github/workflows/purr2d2.yml`. Pushes and manual branch dispatches publish; pull requests and tag refs
build and validate only. Every workflow run consumes a build number, so gaps are normal. Releases from the
old standalone repository were tagged `v1.N.0` / `v1.N.0-beta`; major `2` keeps the new `purr2d2-2.N.0`
versions ahead of them even though the monorepo run counter starts again from 1.

The local development version in `Purr2D2.csproj` and `mod.toml` stays in sync independently; CI stamps
both files without committing them. The KSA build is pinned for every mod in
`build/ksa-game-assemblies.env` (currently KSA 2026.11.25.5949); move it only with a compatibility review.
CI reads the private snapshot with the repository secret `KSA_GAME_ASSEMBLIES_PAT` (read-only Contents
access to `meow-sci/ksa-game-assemblies`). Fork PRs are not built.

The shared Release build owns staging, ZIP creation and hashing: `Purr2D2.csproj` lists the `Assets/`
tree as `ModContent`, and the build writes `artifacts/stage/purr2d2/` and
`artifacts/dist/purr2d2-<version>.zip` at the repository root. The runtime bootstrap is compiled from the
single shared copy in `shared/RuntimeBootstrap/`. CI validates the staged folder, runs the mod checks
below against the pinned KSA DLLs and Content, then compares every ZIP file byte-for-byte with the stage
and verifies its checksum before publishing. Licensed game DLLs remain compile inputs only. This does not
replace the native game acceptance recorded in `ACCEPTANCE.md`.

Reruns preserve an existing release and its assets. After publishing, cleanup keeps the newest 10 stable
`purr2d2-` releases or 5 betas (beta branches share one pool) and deletes older qualifying releases and
their tags; other mods' releases are never touched.

Local verification from the repository root (.NET 10, Vulkan SDK `glslangValidator` on `PATH` or in
`~/VulkanSDK`; no GitHub writes). The checks find the KSA snapshot at `../ksa-game-assemblies/current`
beside the repository unless `KSA_DLL_DIR` is set:

```sh
dotnet build mods/purr2d2/Purr2D2.slnx -c Release --nologo -v quiet
python3 tools/release/validate-stage.py artifacts/stage/purr2d2 --mod-id purr2d2 --project mods/purr2d2/Purr2D2.csproj
python3 tools/release/check-release-archive.py artifacts/stage/purr2d2 artifacts/dist/purr2d2-0.2.0.zip
python3 mods/purr2d2/tools/validate.py --run-tests --stage artifacts/stage/purr2d2
python3 mods/purr2d2/tools/check_runtime_bootstrap.py --entry-assembly mods/purr2d2/bin/Release/net10.0/Purr2D2.dll
python3 mods/purr2d2/tools/check_fragment_templates.py --content-only
python3 mods/purr2d2/tools/check_fragment_templates.py
python3 mods/purr2d2/tools/check_force_host.py
dotnet run --file mods/purr2d2/tools/inspect_host.cs -- ../ksa-game-assemblies/current/dll/KSA.dll mods/purr2d2/bin/Release/net10.0/Purr2D2.dll
```

`.github/workflows/purr2d2.yml` lists the complete CI check set (cape, wood-cut, mesh-growth, clutter,
manual-contact and shader checks plus the test projects in `Purr2D2.slnx`). Checks that need data the
snapshot does not contain stay local:

```sh
python3 mods/purr2d2/tools/check_slice_warmup.py --dependency-dir "$HOME/.nuget/packages/mathnet.numerics/5.0.0/lib/net6.0"
python3 mods/purr2d2/tools/check_stock_slices.py /path/to/Content/Core      # needs the game's mesh GLBs
python3 mods/purr2d2/tools/check_clutter_slices.py /path/to/Content/Core    # needs the game's clutter GLBs
```

Generated check projects and fixtures are written under the ignored `mods/purr2d2/artifacts/checks/`.

When updating an installed mod, back up `settings.json` and `Generated/`, remove
the old `purr2d2/` folder, extract the new folder, restore that saved content,
and restart KSA. This removes obsolete shipped files while retaining preferences
and generated slice data.
