# purrTTY (mods/purrtty)

The in-game terminal emulator for KSA. Read the repository's root [`AGENTS.md`](../../AGENTS.md) first. Then
read [`docs/index.md`](docs/index.md), which is this mod's knowledge bundle. Its entry point is
[`docs/overview.md`](docs/overview.md), and its design is in [`docs/architecture.md`](docs/architecture.md).

## Mod rules

- **Keep the installed id `purrTTY`.** The mixed-case `purrTTY` is the installed folder, `ModId` and
  `mod.toml` name. Other mods import `purrTTY.CustomShellContract` and `purrTTY.Logging` from it
  (`ExportedAssemblies`). Do not rename it, and do not change those two assemblies' public surface without
  care. The release tag prefix is `purrtty`.
- **The emulator is libghostty-vt.** Never re-test VT behavior or reintroduce a bespoke emulator. Docs must
  not describe the deleted emulator as current.
- **Keep the backend/frontend seam.** No ImGui, Vulkan or KSA types cross the `purrTTY.Terminal` ↔
  `purrTTY.Display` seam (`TerminalFrame` out, `ITerminalSurface` in).
- **Ship all three native libs.** Every build stages the native libs for `osx-arm64`, `win-x64` and
  `linux-x64`, flat beside the DLL. They are not in git: `bash mods/purrtty/vendor/Ghostty.Vt/build-native.sh`
  cross-builds all three from one host (Zig needed), and CI does the same once on Linux. The payload is declared in `purrTTY.GameMod.csproj`. When a payload
  item changes, keep `THIRD-PARTY-NOTICES.md` and `third-party-licenses/` in sync.
- **Tests stay quiet and never use fixed sleeps.** Run them from the repository root with
  `dotnet test mods/purrtty/purrTTY.slnx -c Release`. CI also runs them on Windows and Linux. See
  [`docs/build-and-test.md`](docs/build-and-test.md).
- **Check in-game changes with the harness.** `harness/ksa-agent --mod purrtty launch --build`, then
  `run terminal` opens an OS shell and a Game Console and reads both screens back. See
  [`docs/game-tests.md`](docs/game-tests.md).
- **Warnings are errors** (except CS1591; see `Directory.Build.props` here). The vendored `Ghostty.Vt` relaxes
  this for its third-party-derived sources.
- **libghostty-vt comes from an official release, unpatched.** The version, tarball SHA-256s and Zig version
  live only in `vendor/Ghostty.Vt/libghostty-vt.env`. Read `vendor/Ghostty.Vt/README.md` ("Upgrading
  libghostty-vt") before bumping it or touching the binding.
- **Update the docs in the same change.** A change to project structure, the seam, the binding surface,
  commands or feature status updates `docs/architecture.md`, `docs/code-navigation.md`, `docs/gotchas.md`
  and `docs/how-to.md` as needed.
