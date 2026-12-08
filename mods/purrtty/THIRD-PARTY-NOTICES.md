# Third-Party Notices

purrTTY incorporates the third-party components below. Full license texts ship in the
`third-party-licenses/` folder of the mod distribution (and live at the same path in this repo).

## Ghostty.Vt (libghostty-vt-dotnet)

- **Path in repo:** `vendor/Ghostty.Vt/`
- **Upstream:** https://github.com/deblasis/libghostty-vt-dotnet
- **License:** MIT (see `vendor/Ghostty.Vt/LICENSE`)
- **Description:** Managed .NET bindings for libghostty-vt. Vendored and extended by purrtty.

## libghostty-vt (Ghostty)

- **Shipped as:** `libghostty-vt.so`, `libghostty-vt.dylib`, `ghostty-vt.dll`
- **Upstream:** https://github.com/ghostty-org/ghostty (https://lib.ghostty.org/vt/)
- **License:** MIT — see `third-party-licenses/LICENSE.ghostty`.
- **Description:** The native VT engine, version 1.0.2. Built unmodified from the official
  libghostty-vt release for osx-arm64, win-x64 and linux-x64 by the many-mods repository
  (`natives/libghostty-vt/`).

### Statically linked into the native library

Per the release's `deps/libghostty-vt-third-party.json`, the libghostty-vt binaries statically link:

- **Highway** — https://github.com/google/highway — Apache-2.0 (alternatively BSD-3-Clause);
  see `third-party-licenses/LICENSE.highway` and `LICENSE.highway-BSD3`.
- **simdutf** — https://github.com/simdutf/simdutf — MIT (alternatively Apache-2.0);
  see `third-party-licenses/LICENSE.simdutf`.
- **uucode** — https://github.com/jacobsandlund/uucode — MIT, with Unicode data under Unicode-3.0;
  see `third-party-licenses/LICENSE.uucode` and `LICENSE.unicode`.
- **Wuffs** — https://github.com/google/wuffs — MIT (alternatively Apache-2.0);
  see `third-party-licenses/LICENSE.wuffs`.
- **translate-c** — https://github.com/ziglang/translate-c — MIT; see `third-party-licenses/LICENSE.translate-c`.

## fontstack (FreeType + HarfBuzz)

- **Shipped as:** `libfontstack.so`, `libfontstack.dylib`, `fontstack.dll`
- **Built by:** the many-mods repository (`natives/fontstack/`), from unmodified upstream releases plus a
  small C shim, for osx-arm64, win-x64 and linux-x64.
- **Description:** Font loading, glyph rasterization (FreeType), text shaping, colour glyph painting and
  GPU glyph encoding (HarfBuzz, including hb-raster and hb-gpu) for the terminal text renderer.
- **Statically linked, with their license texts in `third-party-licenses/fontstack/`:**
  - **FreeType** 2.15.0 - https://freetype.org - FreeType License (FTL), `FreeType-FTL.txt`
    (and `FreeType-LICENSE.txt`, `FreeType-bdf-README.txt`, `FreeType-pcf-README.txt`).
    Portions of this software are copyright © The FreeType Project (www.freetype.org). All rights reserved.
  - **HarfBuzz** 15.2.0 - https://harfbuzz.github.io - "Old MIT" license, `HarfBuzz-COPYING.txt`
    (and `HarfBuzz-ms-use-COPYING.txt`).
  - **libpng** 1.6.59 - http://www.libpng.org - PNG Reference Library License version 2, `libpng-LICENSE.txt`.
  - **zlib** 1.4 - https://zlib.net - zlib License, `zlib-LICENSE.txt`.

## ConPTY (Windows Terminal)

- **Shipped as:** `conpty.dll`, `OpenConsole.exe` (win-x64)
- **Upstream:** https://github.com/microsoft/terminal, from the `Microsoft.Windows.Console.ConPTY` NuGet package
- **License:** MIT - see `third-party-licenses/LICENSE.conpty`.
- **Description:** The pseudoconsole Windows Terminal uses, unmodified. purrTTY runs Windows shells on it
  because it passes kitty graphics, sixel and terminal queries through, which the system's ConPTY does not.

## Ghostty sprite font (ported)

- **Path in repo:** `libs/TerminalKit/src/TerminalKit.Text/Sprites/`
- **Upstream:** https://github.com/ghostty-org/ghostty (`src/font/sprite/draw/`)
- **License:** MIT - see `third-party-licenses/LICENSE.ghostty`.
- **Description:** Box drawing, block elements, Braille, Powerline, branch and legacy computing glyphs
  drawn as geometry, ported to C# from Ghostty's sprite face.

## Noto Color Emoji (bundled fallback font, `TerminalFonts/Fallback/`)

- **Shipped as:** `TerminalFonts/Fallback/Noto-COLRv1.iamttf` (upstream `fonts/Noto-COLRv1.ttf`, renamed so
  the game does not load it as a UI font)
- **Upstream:** https://github.com/googlefonts/noto-emoji
- **License:** SIL Open Font License 1.1 - see `third-party-licenses/LICENSE.font_NotoColorEmoji`.

## Tomlyn

- **Shipped as:** `Tomlyn.dll`
- **Upstream:** https://github.com/xoofx/Tomlyn
- **License:** BSD-2-Clause — see `third-party-licenses/LICENSE.tomlyn`.
- **Description:** TOML parser/writer used for theme and configuration files.

## Microsoft.Extensions.Logging.Abstractions

- **Shipped as:** `Microsoft.Extensions.Logging.Abstractions.dll`
- **Upstream:** https://github.com/dotnet/runtime
- **License:** MIT — see `third-party-licenses/LICENSE.dotnet`.

## ModMenu.Attributes

- **Shipped as:** `ModMenu.Attributes.dll`
- **Upstream:** https://github.com/MrJeranimo/ModMenu
- **License:** MIT — see `third-party-licenses/LICENSE.modmenu`.
- **Description:** Attribute contract for registering menus with the ModMenu
  companion mod (used when ModMenu is installed; purrTTY falls back to its own
  menu hook otherwise).

## Lib.Harmony

- **Upstream:** https://github.com/pardeike/Harmony
- **License:** MIT — see `third-party-licenses/LICENSE.harmony`.
- **Description:** Runtime patching library. Compiled against; `0Harmony.dll` itself is
  supplied by the StarMap mod loader and is not shipped in this distribution.

## Nerd Fonts (bundled terminal fonts, `TerminalFonts/`)

- **Upstream:** https://www.nerdfonts.com/ (https://github.com/ryanoasis/nerd-fonts)
- **License:** see `third-party-licenses/LICENSE.nerdfonts` (Nerd Fonts patching/assets) plus
  the per-family licenses below.

| Family | License file |
|---|---|
| Departure Mono | `LICENSE.font_DepartureMono` |
| Hack | `LICENSE.font_Hack` |
| JetBrains Mono | `LICENSE.font_JetBrainsMono` |
| ProFont | `LICENSE.font_ProFont` |
| Proggy Clean | `LICENSE.font_ProggyClean` |
| ShareTech Mono | `LICENSE.font_ShareTechMono` |
| Space Mono | `LICENSE.font_SpaceMono` |

## iTerm2-Color-Schemes (bundled themes, `TerminalThemes/`)

- **Upstream:** https://github.com/mbadolato/iTerm2-Color-Schemes
- **License:** MIT — see `third-party-licenses/LICENSE.iterm2-color-schemes`.
- **Description:** The bundled color schemes are derived from this collection
  (alacritty-format TOML).
