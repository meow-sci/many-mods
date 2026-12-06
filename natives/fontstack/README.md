# fontstack natives

One native library per platform holding [FreeType](https://freetype.org/) and
[HarfBuzz](https://harfbuzz.github.io/) (with hb-ft, the hb-gpu Slug GPU text encoder and its shaders, and
hb-raster), libpng and zlib, plus `shim/fontstack.c`, a small flat C API over them. Built once per set of
upstream versions from the official source tarballs and published as a release of this repository (today
for purrTTY's text renderer). This folder is both ends:

| File | Side | What |
| --- | --- | --- |
| `fontstack.env` | producer | The upstream releases (versions, tarball URLs, SHA-256s), the Zig version, and the release tag to publish (`NATIVES_RELEASE`). |
| `build-native.sh` | producer | Cross-compiles osx-arm64, win-x64 and linux-x64 from one host with Zig, from the upstream tarballs, unmodified, plus the shim. |
| `shim/fontstack.c` | producer | The `fs_*` C API compiled into the library (below). |
| `smoke/smoke.c`, `smoke/check-exports.sh` | producer | Loads a built library and calls each layer; checks every library's exported symbols. |
| `.github/workflows/fontstack.yml` | producer | Runs the script on one Linux runner, checks the exports of all three libraries, smoke-tests the Linux one, and publishes `<NATIVES_RELEASE>.zip` (+ `.sha256`). |
| `FontStack.props` | consumer | The release a build uses (tag + SHA-256); downloads, checks and unpacks it on the first build. |

The zip holds `osx-arm64/libfontstack.dylib`, `win-x64/fontstack.dll`, `linux-x64/libfontstack.so`,
`licenses/` (the upstream license texts) and `VERSION` (the release, every source tarball's SHA-256, the
shim's SHA-256 and the Zig version).

## The shim

FreeType's public structs use C `long`, which is 32-bit on Windows and 64-bit on macOS and Linux, so binding
them from C# means a struct layout per platform, and HarfBuzz's draw and paint APIs work through callbacks
and caller-held state. `shim/fontstack.c` owns those details and exports `fs_*` functions that take only
fixed-width, blittable value types and opaque handles: one set of `LibraryImport`s serves every platform,
and calls allocate nothing on the managed side. It covers contexts and faces, metrics, glyph rendering
(FreeType for outlines and bitmaps, hb-raster for COLR/PNG colour glyphs, returned top-down), shaping, and
hb-gpu encoding of glyphs and free-form paths plus the GLSL shader sources. Its value types are mirrored by
the managed binding and by `smoke/smoke.c`: change all three together. The full FreeType and HarfBuzz C APIs
are exported too, for anything the shim does not cover.

## Using the library in a project

```xml
<PropertyGroup>
  <!-- Only in the one project that carries the library in its output. -->
  <FontStackCopyToOutput>true</FontStackCopyToOutput>
</PropertyGroup>
<Import Project="$(RepoRoot)natives/fontstack/FontStack.props" />
```

That project gets `libfontstack.dylib`, `fontstack.dll` and `libfontstack.so` flat in its output, and so does
every project that references it. A project that stages them itself imports the file without the property
and uses `@(FontStackNative)`, and ships `@(FontStackLicense)` (each with a `Link` of
`licenses/<name>.txt`) with them. A plain `dotnet build` is all anyone needs: the first build downloads the
pinned zip from this repository's releases, checks its SHA-256, and unpacks it into
`artifacts/natives/<release>/`; later builds, offline too, reuse that folder. No Zig, script or token.

Until the first release is published, `FontStackSha256` is the placeholder `PENDING-FIRST-PUBLISH` and every
build must pass a local build instead: `-p:FontStackDir=<build-native.sh --out folder>`.

A mod that uses the library lists `natives/fontstack/FontStack.props` in its workflow's trigger paths, so a
pin change rebuilds it. Its `THIRD-PARTY-NOTICES.md` covers what the library contains (below).

## Upgrading

1. Edit `fontstack.env`: the version, tarball SHA-256 and URLs of each source (where each one's hash or
   signature is checked is listed at the top of the file), the Zig version if it changes, and
   `NATIVES_RELEASE=fontstack-ft<freetype>-hb<harfbuzz>`. A HarfBuzz bump also checks
   `src/harfbuzz-world.cc` still has the GPU, raster and FreeType blocks the script enables, and the shim
   against the new headers.
2. Try it: `bash natives/fontstack/build-native.sh --out /tmp/fontstack`, then
   `bash natives/fontstack/smoke/check-exports.sh /tmp/fontstack`, the smoke test
   (`zig cc -O1 -o /tmp/smoke natives/fontstack/smoke/smoke.c && /tmp/smoke /tmp/fontstack/<rid>/<lib> <font.ttf> [<colour font> <out.ppm>]`),
   and a consumer build with `-p:FontStackDir=/tmp/fontstack` and its tests.
3. Push. `fontstack.yml` builds, checks and, because the tag is new, publishes the release; its notes give the
   two lines for step 4. Any branch may publish: the tag names the inputs, and the build is the same.
4. Set `FontStackRelease` and `FontStackSha256` in `FontStack.props` and commit with the binding changes. That
   rebuilds and releases the consuming mods.

A published tag is never replaced (consumers pin its hash). A rebuild with the same upstream versions but a
changed script, shim or Zig gets a new tag, `fontstack-ft2.15.0-hb15.2.0-r2`. Pushing a change while the tag
already exists builds only, with a warning. These releases are not mods: they are published with
`--latest=false`, and Borea and the mod release cleanup match only `<mod-id>-MAJOR.RUN.0` tags, so they never
see them. The build is reproducible: the same inputs give the same zip, byte for byte.

## Build flags

Fixed in `build-native.sh`. There is no meson, CMake or configure step: every source file is compiled
directly with `zig cc`/`zig c++`, and the configuration headers those build systems would generate are
written by the script (FreeType's `ftoption.h` and Unix `ftconfig.h`, libpng's prebuilt `pnglibconf.h`,
HarfBuzz's `config.h`), so one Linux runner builds all three platforms.

- Targets `aarch64-macos.13.0`, `x86_64-windows-gnu` (MinGW-w64 ABI, as the libghostty-vt natives) and
  `x86_64-linux-gnu.2.31`; `-mcpu=baseline`, `-O2 -DNDEBUG`, stripped, unused sections dropped.
- `-fvisibility=hidden` everywhere; exported are exactly FreeType's `FT_EXPORT` functions (`FT_*`, `FTC_*`,
  and its two `TT_*` debugger hooks), HarfBuzz's `HB_EXTERN` functions (`hb_*`: hb.h, hb-ot.h, hb-ft.h,
  hb-gpu.h, hb-raster.h) and the shim's `fs_*`; on Windows the same set through `dllexport`; on Linux also a
  version script. libpng, zlib and libc++ are internal (`smoke/check-exports.sh` checks this).
- Linux links with `-Bsymbolic` (our calls bind to our own FreeType/HarfBuzz even if the process loaded
  another) and `-z defs`.
- Runtime dependencies are only the OS C library: glibc (`libc.so.6`, `libm.so.6`, symbol versions up to
  2.29); `libSystem`; `KERNEL32.dll` and the Windows 10+ UCRT `api-ms-win-crt-*` DLLs. Zig's libc++ is linked
  statically.
- FreeType: its default module set; `FT_CONFIG_OPTION_USE_PNG` (CBDT/sbix colour bitmaps) and
  `FT_CONFIG_OPTION_SYSTEM_ZLIB` (its gzip module uses our zlib rather than its bundled copy) on; BZip2,
  Brotli, HarfBuzz autohinter integration and HVF off.
- HarfBuzz: the amalgamated `src/harfbuzz-world.cc` with `HB_HAS_FREETYPE`, `HB_HAS_GPU`, `HB_HAS_RASTER` and
  `HAVE_PNG` (hb-raster decodes PNG colour glyphs); C++17, no exceptions, no RTTI, no thread-safe statics, as
  its meson build.
- libpng without its SIMD filter code (one source list for every target; it only decodes the occasional
  colour bitmap glyph); zlib without the gz* file API.

## What is linked, and the licenses

| Component | Version | License | In `licenses/` |
| --- | --- | --- | --- |
| FreeType | 2.15.0 | FreeType License (FTL), chosen from its FTL/GPLv2 dual licence; BDF and PCF drivers X11-style | `FreeType-FTL.txt`, `FreeType-LICENSE.txt`, `FreeType-bdf-README.txt`, `FreeType-pcf-README.txt` |
| HarfBuzz | 15.2.0 | Old MIT; its Universal Shaping Engine tables derive from Microsoft data under MIT | `HarfBuzz-COPYING.txt`, `HarfBuzz-ms-use-COPYING.txt` |
| libpng | 1.6.59 | PNG Reference Library License v2 | `libpng-LICENSE.txt` |
| zlib | 1.4 | zlib License | `zlib-LICENSE.txt` |
| shim | | this repository's MIT license | |

The FTL asks products that use FreeType to credit it in their documentation ("Portions of this software are
copyright © <year> The FreeType Project (https://freetype.org). All rights reserved."): a consuming mod's
`THIRD-PARTY-NOTICES.md` carries that line and ships the `licenses/` files. Zig's libc++/libc++abi (Apache 2.0
with LLVM exception, which needs no notice in binaries) and, on Windows, MinGW-w64 runtime startup code are
also linked in.
