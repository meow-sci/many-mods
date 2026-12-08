---
type: Mod Overview
title: purrTTY overview
description: What purrTTY does, how its projects fit together, what it ships, and how to build, test and run it from the repository root.
tags: [purrtty, overview, projects, payload, tests, harness]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

# What it is

purrTTY is an in-game terminal emulator for Kitten Space Agency. It runs real shells (ConPTY on
Windows, POSIX ptys on Linux/macOS) and an in-game Game Console shell. Each shell shows in 2D ImGui
windows or on in-world panels drawn into the 3D scene. All VT emulation is delegated to
**libghostty-vt** through the vendored `Ghostty.Vt` binding. purrTTY owns three layers: an ImGui
frontend (`purrTTY.Display`), a renderer-neutral headless backend (`purrTTY.Terminal`), and the binding.
Terminal text is drawn by the repository's standalone TerminalKit library (FreeType + HarfBuzz, Vulkan):
see [Text renderer](text-renderer.md).
Design: [purrTTY architecture](architecture.md); working rules: [`../AGENTS.md`](../AGENTS.md). File-by-file map:
[Code navigation](code-navigation.md).

# Identity

| | |
|---|---|
| Repository folder / release tag prefix | `mods/purrtty/` / `purrtty-2.N.0` |
| Installed folder, `ModId`, `mod.toml` name | `purrTTY` (mixed case kept for existing installs and for mods that import its contract) |
| Entry assembly | `purrTTY.GameMod` |
| Exported to other mods | `purrTTY.CustomShellContract`, `purrTTY.Logging` (`[StarMap] ExportedAssemblies`) |

# Projects

| Project | Role | Ships |
|---|---|---|
| `purrTTY.GameMod.csproj` (mod root; sources `src/purrTTY.GameMod/`) | **Entry**: StarMap hooks, Harmony patches, menus, in-world quads, layouts, fonts/themes | yes |
| `src/purrTTY.Display` | ImGui frontend (terminal windows, theming, layouts model) | yes |
| `src/purrTTY.Terminal` | Headless backend: surface, sessions, PTY layer | yes |
| `src/purrTTY.CustomShells` | `GameConsoleShell` | yes |
| `src/purrTTY.CustomShellContract` | Public custom-shell ABI (`ICustomShell`, registry) | yes |
| `src/purrTTY.Logging` | Logging adapters | yes |
| `vendor/Ghostty.Vt` | Vendored libghostty-vt binding and the native libs for `osx-arm64`, `win-x64` and `linux-x64` | yes |
| `libs/TerminalKit` (`TerminalKit.Model`, `.Text`, `.Brutal`) | Standalone frame model, text engine and Vulkan grid renderer (repository library, not purrTTY-owned) | yes (as DLLs) |
| `parts/flat-terminal/` | The Flat Terminal part: asset XML, GLB, PBR textures (shipped) and its Blender source (`Art/`, not shipped) | yes (assets) |
| `tests/purrTTY.*.Tests` (4) | NUnit / FsCheck tests | no |
| `userland/`, `tools/` | Bun/TypeScript RPC client and tools; local test/trace scripts | no |

# Payload

The Release build stages `artifacts/stage/purrTTY/`, as described in the repository-wide
[distribution contract](../../../docs/distribution-contract.md). The folder holds:

- every purrTTY DLL plus `Ghostty.Vt.dll` and `TerminalKit.Model.dll`, `TerminalKit.Text.dll`,
  `TerminalKit.Brutal.dll`;
- `Tomlyn`, `ModMenu.Attributes`, `Microsoft.Extensions.Logging.Abstractions` and `StbImageSharp`;
- all three native libs, flat: `libghostty-vt.dylib`, `libghostty-vt.so`, `ghostty-vt.dll`, and the
  fontstack (FreeType + HarfBuzz) builds `libfontstack.dylib`, `libfontstack.so`, `fontstack.dll`;
- the Flat Terminal part: `FlatTerminal.xml` (listed in `mod.toml` `assets`), `Meshes/` and
  `Textures/`, from `parts/flat-terminal/` (its Blender source stays in the repository);
- `TerminalFonts/` (with `TerminalFonts/Fallback/Noto-COLRv1.iamttf`, the colour emoji fallback) and
  `TerminalThemes/`;
- `mod.toml`, `purrTTY.GameMod.deps.json`, `LICENSE`, `THIRD-PARTY-NOTICES.md` and `third-party-licenses/`.

It is declared as `ModContent` and project references in `purrTTY.GameMod.csproj`. One build from
any host OS runs on all three platforms.

# Build and checks (repository root)

```bash
dotnet build mods/purrtty/purrTTY.slnx -c Release
dotnet test mods/purrtty/purrTTY.slnx -c Release --nologo -v quiet
```

CI runs the same tests on Linux, Windows and macOS before releasing. Test rules (quiet, no fixed
sleeps) and native-library rebuilds are in [Build and test](build-and-test.md).

# In-game test harness

`mods/purrtty/ksa-agent.json` adds purrTTY to the shared harness
([Game test harness](../../../docs/test-harness.md)). Run
`ksa-agent --mod purrtty launch --build`, then `ksa-agent --mod purrtty run terminal` (or the shared
`smoke`); see [Testing purrTTY in the game](game-tests.md).
