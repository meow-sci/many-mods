# Overview

purrTTY is an in-game terminal emulator mod for Kitten Space Agency (KSA).

# (Likely) FAQ

## What does it do?

It runs real shell sessions inside an in-game terminal window — ConPTY shells on Windows,
POSIX-pty shells on Linux/macOS, plus a cross-platform in-game Game Console shell — and
renders them with the ImGui framework KSA provides. Toggle it with the configured hotkey
(default F12); multiple windows and tabs, themes, and fonts are configurable from
**Mods > purrTTY** in the game's menu bar (StarMap's Mods menu).

## What powers the terminal emulation?

purrTTY does not implement its own VT emulator. All terminal emulation is delegated to
[libghostty-vt](https://github.com/ghostty-org/ghostty) — the standalone, conformance-tested
VT engine from Ghostty — via a vendored .NET binding (`vendor/Ghostty.Vt/`). Native libraries for win-x64, linux-x64,
and osx-arm64, built from the official libghostty-vt release, are bundled, so one mod zip runs on
all three platforms. See [docs/architecture.md](docs/architecture.md) for the architecture (ImGui frontend ⟷ renderer-neutral seam ⟷
headless backend) and `THIRD-PARTY-NOTICES.md` for licensing.

## Installing over an old version?

Delete the old `purrTTY/` folder from your mods directory first — unzipping over an existing
install leaves files from the previous version behind.

# Building

purrTTY lives in the [many-mods](../../AGENTS.md) monorepo under `mods/purrtty/`. From the
repository root:

```bash
dotnet build mods/purrtty/purrTTY.slnx -c Release            # every project + the installable mod
dotnet test mods/purrtty/purrTTY.slnx -c Release --nologo -v quiet
```

The Release build alone produces the complete, platform-agnostic mod folder at
`artifacts/stage/purrTTY/` and `artifacts/dist/purrTTY-<version>.zip` (all three native
libghostty-vt builds included; the first build downloads them from this repository's releases). Copy `artifacts/stage/purrTTY/` into your KSA mods folder to try it.
See [docs/build-and-test.md](docs/build-and-test.md).

# Releases

`.github/workflows/purrtty.yml` runs the tests on Linux, Windows and macOS, then builds and
publishes through the shared release workflow: stable `purrtty-2.<run number>.0` releases from
`main` and `purrtty-2.<run number>.0-beta` prereleases from other branches (major from
`release-major.txt`; the run number is that workflow's own counter). The release asset is
`purrTTY-<version>.zip`, holding the `purrTTY/` folder; the version matches the packaged
`mod.toml`. The newest 10 stable and 5 beta purrTTY releases are kept. Pull requests build and
test only. Releases up to `v1.86.0` were published from the former meow-sci/purrtty repository.

# Fonts

Fonts come from https://www.nerdfonts.com/

# Themes

Themes come from https://github.com/mbadolato/iTerm2-Color-Schemes

purrTTY is using the alacritty TOML formatted theme files

