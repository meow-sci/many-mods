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
  `linux-x64`, flat beside the DLL: libghostty-vt and fontstack (FreeType + HarfBuzz, for the text
  renderer). They are not in git: the build downloads them from the repository's releases pinned in
  `natives/libghostty-vt/LibGhosttyVt.props` and `natives/fontstack/FontStack.props`. The payload is declared in `purrTTY.GameMod.csproj`. When a payload
  item changes, keep `THIRD-PARTY-NOTICES.md` and `third-party-licenses/` in sync.
- **Tests stay quiet and never use fixed sleeps.** Run them from the repository root with
  `dotnet test mods/purrtty/purrTTY.slnx -c Release`. CI also runs them on Windows and Linux. See
  [`docs/build-and-test.md`](docs/build-and-test.md).
- **Check in-game changes with the harness.** `harness/ksa-agent --mod purrtty launch --build`, then
  `run terminal` opens an OS shell and a Game Console and reads both screens back. See
  [`docs/game-tests.md`](docs/game-tests.md).
- **Warnings are errors** (except CS1591; see `Directory.Build.props` here). The vendored `Ghostty.Vt` relaxes
  this for its third-party-derived sources.
- **libghostty-vt comes from an official release, unpatched.** It is built and published by
  `natives/libghostty-vt/` (see its README for a bump). Read `vendor/Ghostty.Vt/README.md` before bumping it or
  touching the binding.
- **Terminal text is TerminalKit, not ImGui.** The grid is drawn by `libs/TerminalKit` (a standalone
  library: keep purrTTY and KSA types out of it); terminal fonts are not in the ImGui atlas. Read
  [`docs/text-renderer.md`](docs/text-renderer.md) before touching rendering.
- **Part assets keep their ids.** The Flat Terminal (`parts/flat-terminal/`) is in players' saved craft:
  keep its part, sub-part and module ids, the ordered `Bezel`/`Screen`/`Marker`/`StatusLight` keys
  (append new ones at the end) and the
  `purrTTY_Screen_SubPart` contract (`InWorld/TerminalScreen.cs`) stable. Rebuild its art from
  `parts/flat-terminal/Art/` (README there), never by hand-editing the GLB.
- **Update the docs in the same change.** A change to project structure, the seam, the binding surface,
  rendering, commands or feature status updates `docs/architecture.md`, `docs/code-navigation.md`,
  `docs/text-renderer.md`, `docs/gotchas.md` and `docs/how-to.md` as needed (TerminalKit itself is
  documented in `libs/TerminalKit/README.md`).
- **Keep the game touchpoint map current.** Every Harmony patch, game render pass or format, input hook,
  content id and lifecycle hook purrTTY uses has a row in
  [`docs/upgrade-ksa/mods/purrtty.md`](../../docs/upgrade-ksa/mods/purrtty.md); a change that moves one
  updates its row in the same commit. A KSA upgrade starts from that map (it replaces the standalone
  repository's `upgrade-ksa` skill) and ends with a `docs/ksa-<build>-compatibility.md` review here.
