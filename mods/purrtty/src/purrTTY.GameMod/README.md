# purrTTY.GameMod

The final mod assembly for purrTTY — a terminal emulator mod for Kitten Space
Agency. This project wires the terminal into the game: StarMap lifecycle hooks,
Harmony patches (input gating, console capture), the Mods > purrTTY menu
(shared/ModsMenu, inside StarMap's Mods menu), and the bundled themes/fonts.

Terminal emulation itself is delegated to **libghostty-vt** via the vendored
`Ghostty.Vt` binding; the mod runs on Windows, macOS, and Linux (ConPTY /
POSIX-pty shells respectively, plus the in-game Game Console shell everywhere).

See the mod root (`mods/purrtty/`) for the authoritative docs:

- [`README.md`](../../README.md) — project overview, features, installation
- [`AGENTS.md`](../../AGENTS.md) — mod rules; [`docs/index.md`](../../docs/index.md) — the
  knowledge bundle (overview, architecture, build/test, gotchas)

## Build & deploy

The project file is `mods/purrtty/purrTTY.GameMod.csproj`. From the repository root:

```bash
dotnet build mods/purrtty/purrTTY.slnx -c Release   # stages artifacts/stage/purrTTY/ + the ZIP
```

The staged `purrTTY/` folder bundles the managed assemblies, the native libghostty-vt for all
three supported platforms, and the `TerminalThemes/` + `TerminalFonts/` assets. Copy it into the
KSA mods directory (delete the old `purrTTY/` folder first).

Launch KSA and toggle the terminal with the configured hotkey (default **F12**).
