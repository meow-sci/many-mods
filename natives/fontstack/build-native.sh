#!/usr/bin/env bash
# Cross-compiles the fontstack library (FreeType + HarfBuzz + libpng + zlib + the shim, one shared
# library) for every RID the repository ships, from one host, into <out>/<rid>/.
#
#   bash natives/fontstack/build-native.sh [--out DIR] [--zip FILE]
#
# Builds the official release tarballs named in fontstack.env, each checked against its pinned SHA-256,
# plus shim/fontstack.c from this folder. No meson, CMake or configure: every source file is compiled
# directly with `zig cc` / `zig c++`, and the few configuration headers those build systems would
# generate are written below, so the same script cross-builds all three platforms from macOS or Linux.
# Needs bash, curl, tar (with xz support) and the Zig version pinned there on PATH (or ZIG=/path/to/zig);
# --zip also needs zip.
#
# This is the producer (README.md): .github/workflows/fontstack.yml runs it on Linux and publishes --zip
# as the release NATIVES_RELEASE, which consumers download through FontStack.props. Nobody needs it to
# build a mod. Run it locally only to try a change before publishing, then build against the result:
#   dotnet build mods/purrtty/purrTTY.slnx -c Release -p:FontStackDir=<out>
#
# --out defaults to artifacts/fontstack-build/natives. Environment: ZIG (zig binary), FONTSTACK_CACHE
# (download/build scratch, default artifacts/fontstack-build), FONTSTACK_TARGETS (space-separated RIDs to
# build, default all; for quick local iterations only, the release always builds all three).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$here/../.." && pwd)"
# shellcheck source=fontstack.env
. "$here/fontstack.env"

cache="${FONTSTACK_CACHE:-$repo_root/artifacts/fontstack-build}"
native="$cache/natives"
zip_out=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --out) native="$2"; shift 2 ;;
    --zip) zip_out="$2"; shift 2 ;;
    *) echo "usage: build-native.sh [--out DIR] [--zip FILE]" >&2; exit 2 ;;
  esac
done
mkdir -p "$native"
native="$(cd "$native" && pwd)"
zig="${ZIG:-zig}"

# RID | zig target | file name consumers ship.
# Baseline CPU: a host-tuned build is not portable. macOS 13 is the oldest the dylib loads on (Zig's own
# default is newer; libghostty-vt's dylib is 13.0 too). Linux targets glibc 2.31 (Ubuntu 20.04 / Debian 11);
# Zig links its own libc++ statically everywhere, so the OS C library is the only runtime dependency
# (glibc; libSystem; KERNEL32 + the UCRT api-ms-win-crt-* DLLs that ship with Windows 10+). Windows uses
# the gnu (MinGW-w64) ABI, as the libghostty-vt natives do.
targets=(
  "linux-x64|x86_64-linux-gnu.2.31|libfontstack.so"
  "osx-arm64|aarch64-macos.13.0|libfontstack.dylib"
  "win-x64|x86_64-windows-gnu|fontstack.dll"
)

if ! command -v "$zig" >/dev/null 2>&1; then
  echo "error: zig not found. Install Zig $ZIG_VERSION (https://ziglang.org/download/) or set ZIG=/path/to/zig." >&2
  exit 1
fi
have_zig="$("$zig" version)"
if [[ "${have_zig%.*}" != "${ZIG_VERSION%.*}" ]]; then
  echo "error: fontstack is built with Zig ${ZIG_VERSION%.*}.x (pinned $ZIG_VERSION); found $have_zig." >&2
  exit 1
fi

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1; else shasum -a 256 "$1" | cut -d' ' -f1; fi
}

# Downloads a tarball from the first of its URLs that serves the pinned bytes; a cached copy that already
# matches is reused, so a second run is offline.
fetch() { # file expected-sha256 url...
  local file="$1" want="$2" path="$cache/$1"; shift 2
  local url
  if [[ -f "$path" && "$(sha256 "$path")" == "$want" ]]; then return; fi
  for url in "$@"; do
    echo "Downloading $url"
    if curl -fsSL --retry 4 -o "$path.part" "$url" && [[ "$(sha256 "$path.part")" == "$want" ]]; then
      mv "$path.part" "$path"
      return
    fi
    echo "warning: $url failed or did not match the pinned SHA-256" >&2
  done
  rm -f "$path.part"
  echo "error: no source for $file has SHA-256 $want (fontstack.env)" >&2
  exit 1
}

mkdir -p "$cache"
# shellcheck disable=SC2086 # the URL lists are space-separated on purpose
{
  fetch "freetype-$FREETYPE_VERSION.tar.xz" "$FREETYPE_SHA256" $FREETYPE_URLS
  fetch "harfbuzz-$HARFBUZZ_VERSION.tar.xz" "$HARFBUZZ_SHA256" $HARFBUZZ_URLS
  fetch "libpng-$LIBPNG_VERSION.tar.xz" "$LIBPNG_SHA256" $LIBPNG_URLS
  fetch "zlib-$ZLIB_VERSION.tar.xz" "$ZLIB_SHA256" $ZLIB_URLS
}

# A fresh work tree and a fresh, empty Zig cache every run: nothing from an earlier build (or the
# user's global Zig cache) can leak into the output.
work="$cache/work"
rm -rf "$work"
mkdir -p "$work/src" "$work/gen"
for t in "freetype-$FREETYPE_VERSION" "harfbuzz-$HARFBUZZ_VERSION" "libpng-$LIBPNG_VERSION" "zlib-$ZLIB_VERSION"; do
  tar -xJf "$cache/$t.tar.xz" -C "$work/src"
done
ft="$work/src/freetype-$FREETYPE_VERSION"
hb="$work/src/harfbuzz-$HARFBUZZ_VERSION"
png="$work/src/libpng-$LIBPNG_VERSION"
zlib="$work/src/zlib-$ZLIB_VERSION"
gen="$work/gen"
export ZIG_GLOBAL_CACHE_DIR="$work/zig-global-cache" ZIG_LOCAL_CACHE_DIR="$work/zig-local-cache"

# --- Generated configuration headers --------------------------------------------------------------

# FreeType options: its own ftoption.h with two options switched on, the way FreeType's CMake build
# edits its copy. PNG decodes CBDT/sbix colour bitmaps; SYSTEM_ZLIB makes the gzip module use the zlib
# we build (one zlib in the library, not FreeType's bundled subset too). BZip2, Brotli (WOFF2), HarfBuzz
# (autohinter script coverage) and HVF stay off as upstream ships them.
mkdir -p "$gen/ft/freetype/config"
sed -E \
  -e 's|^/\* +(#define +FT_CONFIG_OPTION_USE_PNG) +\*/|\1|' \
  -e 's|^/\* +(#define +FT_CONFIG_OPTION_SYSTEM_ZLIB) +\*/|\1|' \
  "$ft/include/freetype/config/ftoption.h" >"$gen/ft/freetype/config/ftoption.h"
for opt in FT_CONFIG_OPTION_USE_PNG FT_CONFIG_OPTION_SYSTEM_ZLIB; do
  grep -q "^#define $opt" "$gen/ft/freetype/config/ftoption.h" || { echo "error: could not enable $opt in ftoption.h" >&2; exit 1; }
done
for opt in FT_CONFIG_OPTION_USE_BZIP2 FT_CONFIG_OPTION_USE_BROTLI FT_CONFIG_OPTION_USE_HARFBUZZ FT_CONFIG_OPTION_HVF; do
  if grep -q "^#define $opt" "$gen/ft/freetype/config/ftoption.h"; then echo "error: $opt is on in ftoption.h" >&2; exit 1; fi
done
# On macOS and Linux FreeType's own build uses builds/unix/ftconfig.h.in with these two found, which
# lets builds/unix/ftsystem.c memory-map font files; Windows uses the stock ftconfig.h.
mkdir -p "$gen/ft-posix/freetype/config"
sed -E 's@^#undef +(HAVE_UNISTD_H|HAVE_FCNTL_H)@#define \1 1@' \
  "$ft/builds/unix/ftconfig.h.in" >"$gen/ft-posix/freetype/config/ftconfig.h"

# libpng: the prebuilt default configuration, which is what its CMake and configure builds produce too.
mkdir -p "$gen/png"
cp "$png/scripts/pnglibconf.h.prebuilt" "$gen/png/pnglibconf.h"

# HarfBuzz: config.h stands in for meson's. HB_EXTERN marks every public hb_* function for export (the
# whole build uses -fvisibility=hidden); the HAVE_FT_* functions all exist in the FreeType we build;
# the rest are the platform probes meson would make.
hb_config_common='
#ifdef _WIN32
#define HB_EXTERN __declspec(dllexport) extern
#else
#define HB_EXTERN __attribute__((visibility("default"))) extern
#endif
#define HAVE_FREETYPE 1
#define HAVE_FT_GET_VAR_BLEND_COORDINATES 1
#define HAVE_FT_SET_VAR_BLEND_COORDINATES 1
#define HAVE_FT_DONE_MM_VAR 1
#define HAVE_FT_GET_TRANSFORM 1
#define HAVE_PNG 1
#define HAVE_GPU 1
#define HAVE_RASTER 1
#define HAVE_ATEXIT 1
#define HAVE_STDBOOL_H 1'
hb_config_posix='
#define HAVE_PTHREAD 1
#define HAVE_UNISTD_H 1
#define HAVE_SYS_MMAN_H 1
#define HAVE_MMAP 1
#define HAVE_MPROTECT 1
#define HAVE_SYSCONF 1
#define HAVE_GETPAGESIZE 1
#define HAVE_ISATTY 1
#define HAVE_NEWLOCALE 1
#define HAVE_USELOCALE 1'
mkdir -p "$gen/hb-linux" "$gen/hb-macos" "$gen/hb-windows"
printf '%s\n%s\n#define HAVE_SINCOS 1\n#define HAVE_SINCOSF 1\n' "$hb_config_common" "$hb_config_posix" >"$gen/hb-linux/config.h"
printf '%s\n%s\n#define HAVE_XLOCALE_H 1\n' "$hb_config_common" "$hb_config_posix" >"$gen/hb-macos/config.h"
printf '%s\n' "$hb_config_common" >"$gen/hb-windows/config.h"

# The public prefixes (Linux version script; macOS and Windows export exactly the marked symbols already).
# TT_ is FreeType's two exported bytecode-debugger hooks.
printf '{\n  global: FT_*; FTC_*; TT_*; hb_*; fs_*;\n  local: *;\n};\n' >"$gen/exports.map"

# --- Sources --------------------------------------------------------------------------------------

# FreeType: the module list of its CMakeLists.txt (BASE_SRCS), which matches the default ftmodule.h;
# ftsystem.c and ftdebug.c are chosen per platform below. Modules switched off in ftoption.h (bzip2,
# HVF) compile to (almost) nothing.
ft_srcs=(
  src/autofit/autofit.c src/base/ftbase.c src/base/ftbbox.c src/base/ftbdf.c src/base/ftbitmap.c
  src/base/ftcid.c src/base/ftfstype.c src/base/ftgasp.c src/base/ftglyph.c src/base/ftgxval.c
  src/base/ftinit.c src/base/ftmm.c src/base/ftotval.c src/base/ftpatent.c src/base/ftpfr.c
  src/base/ftstroke.c src/base/ftsynth.c src/base/fttype1.c src/base/ftwinfnt.c src/bdf/bdf.c
  src/bzip2/ftbzip2.c src/cache/ftcache.c src/cff/cff.c src/cid/type1cid.c src/gzip/ftgzip.c
  src/hvf/hvf.c src/lzw/ftlzw.c src/pcf/pcf.c src/pfr/pfr.c src/psaux/psaux.c src/pshinter/pshinter.c
  src/psnames/psnames.c src/raster/raster.c src/sdf/sdf.c src/sfnt/sfnt.c src/smooth/smooth.c
  src/svg/svg.c src/truetype/truetype.c src/type1/type1.c src/type42/type42.c src/winfonts/winfnt.c
)
# libpng: the library sources of its CMakeLists.txt, without the SIMD folders (see png_flags).
png_srcs=(png.c pngerror.c pngget.c pngmem.c pngpread.c pngread.c pngrio.c pngrtran.c pngrutil.c pngset.c
  pngtrans.c pngwio.c pngwrite.c pngwtran.c pngwutil.c)
# zlib: everything but the gz* file API, which nothing here uses.
zlib_srcs=(adler32.c compress.c crc32.c deflate.c infback.c inffast.c inflate.c inftrees.c trees.c uncompr.c zutil.c)

# --- Build ----------------------------------------------------------------------------------------

# Compiles a list of sources (relative to a root) into objects under a folder, one after another.
compile_all() { # driver(cc|c++) root objdir flags-file src...
  local driver="$1" root="$2" objdir="$3" flags_file="$4"; shift 4
  local flags=() line src obj
  while IFS= read -r line; do flags+=("$line"); done <"$flags_file"
  mkdir -p "$objdir"
  for src in "$@"; do
    obj="$objdir/$(echo "$src" | tr '/' '_').o"
    "$zig" "$driver" "${flags[@]}" -c "$root/$src" -o "$obj"
  done
}

# Writes one flag per line (flags contain spaces and quotes, so arrays travel through files).
flags_to() { local f="$1"; shift; printf '%s\n' "$@" >"$f"; }

selected="${FONTSTACK_TARGETS:-}"
built=()
for t in "${targets[@]}"; do
  IFS='|' read -r rid target name <<<"$t"
  if [[ -n "$selected" && " $selected " != *" $rid "* ]]; then continue; fi
  built+=("$t")
  echo "Building fontstack for $rid ($target)"
  b="$work/build-$rid"
  mkdir -p "$b"

  # Common code generation for every object:
  #   -mcpu=baseline          portable code for the architecture (no host tuning)
  #   -O2, -DNDEBUG           release code, asserts off (HarfBuzz's own release builds do the same)
  #   -fno-sanitize=undefined Zig's cc enables UBSan traps in some modes; release builds of these
  #                           libraries never ship it
  #   -fvisibility=hidden     nothing is exported unless marked: FT_EXPORT (FreeType's own macro, which
  #                           gives default visibility to FT2_BUILD_LIBRARY), HB_EXTERN (config.h) and
  #                           FS_API (the shim). libpng, zlib and libc++ stay internal.
  #   -ffunction-sections, -fdata-sections   lets the linker drop unused code (--gc-sections/-dead_strip)
  common=(-target "$target" -mcpu=baseline -O2 -DNDEBUG -g0 -fno-sanitize=undefined
          -fvisibility=hidden -ffunction-sections -fdata-sections)
  case "$target" in
    *windows*)
      os=windows
      ft_sys=(builds/windows/ftsystem.c builds/windows/ftdebug.c)
      ft_os_flags=(-DDLL_EXPORT -D_CRT_SECURE_NO_WARNINGS) # DLL_EXPORT: FT_EXPORT becomes dllexport
      ft_inc=()
      ;;
    *macos*)
      os=macos
      common+=(-fPIC)
      ft_sys=(builds/unix/ftsystem.c src/base/ftdebug.c)
      ft_os_flags=()
      ft_inc=(-I"$gen/ft-posix")
      ;;
    *)
      os=linux
      common+=(-fPIC)
      ft_sys=(builds/unix/ftsystem.c src/base/ftdebug.c)
      ft_os_flags=()
      ft_inc=(-I"$gen/ft-posix")
      ;;
  esac
  # Header search paths: our generated configuration first, so it overrides the stock headers.
  ft_inc+=(-I"$gen/ft" -I"$ft/include")
  png_inc=(-I"$gen/png" -I"$png" -I"$zlib")

  # zlib, libpng: no SIMD paths (libpng would want arm/*.c on aarch64), one source list for every
  # target; they only decode the occasional colour bitmap glyph.
  flags_to "$b/zlib.flags" "${common[@]}" -std=c11
  flags_to "$b/png.flags" "${common[@]}" -std=c11 "${png_inc[@]}" -DPNG_ARM_NEON_OPT=0 -DPNG_INTEL_SSE_OPT=0
  flags_to "$b/ft.flags" "${common[@]}" -std=c11 -DFT2_BUILD_LIBRARY "${ft_os_flags[@]+"${ft_os_flags[@]}"}" \
    "${ft_inc[@]}" "${png_inc[@]}"
  # HarfBuzz: the amalgamated harfbuzz-world.cc with FreeType (hb-ft), GPU (hb-gpu, the Slug encoder
  # and shaders) and raster (hb-raster, with PNG colour glyphs via HAVE_PNG) compiled in. Language flags
  # as its meson build: no exceptions, no RTTI, no thread-safe statics (it does its own locking).
  flags_to "$b/hb.flags" "${common[@]}" -std=c++17 -fno-exceptions -fno-rtti -fno-threadsafe-statics \
    -fvisibility-inlines-hidden -DHAVE_CONFIG_H -DHB_HAS_FREETYPE -DHB_HAS_GPU -DHB_HAS_RASTER \
    -I"$gen/hb-$os" -I"$hb/src" "${ft_inc[@]}" "${png_inc[@]}"
  # The shim sees only the public headers.
  flags_to "$b/shim.flags" "${common[@]}" -std=c11 -I"$hb/src" "${ft_inc[@]}"

  # Four independent compile lanes in parallel (bash 3.2 friendly: no `wait -n`); harfbuzz-world.cc
  # alone is the longest.
  pids=() lanes=()
  compile_all c++ "$hb/src" "$b/obj/hb" "$b/hb.flags" harfbuzz-world.cc >"$b/hb.log" 2>&1 & pids+=($!); lanes+=(hb)
  compile_all cc "$ft" "$b/obj/ft" "$b/ft.flags" "${ft_srcs[@]}" "${ft_sys[@]}" >"$b/ft.log" 2>&1 & pids+=($!); lanes+=(ft)
  { compile_all cc "$png" "$b/obj/png" "$b/png.flags" "${png_srcs[@]}" &&
    compile_all cc "$zlib" "$b/obj/zlib" "$b/zlib.flags" "${zlib_srcs[@]}"; } >"$b/png.log" 2>&1 & pids+=($!); lanes+=(png)
  compile_all cc "$here/shim" "$b/obj/shim" "$b/shim.flags" fontstack.c >"$b/shim.log" 2>&1 & pids+=($!); lanes+=(shim)
  failed=0
  for i in "${!pids[@]}"; do
    if ! wait "${pids[$i]}"; then
      echo "error: compiling ${lanes[$i]} for $rid failed:" >&2
      cat "$b/${lanes[$i]}.log" >&2
      failed=1
    fi
  done
  [[ $failed == 0 ]] || exit 1

  # Link with zig c++, which links Zig's own libc++/libc++abi statically (HarfBuzz is C++). -s strips.
  #   macOS   install name @rpath/<name> (consumers load by full path anyway); -dead_strip drops unused code
  #   Linux   soname; --gc-sections; -z defs fails the link on any unresolved symbol (a shared library
  #           would otherwise defer it to load time); -Bsymbolic binds our own calls to our own FT_*/hb_*
  #           even if the process already loaded another FreeType/HarfBuzz globally; the version script
  #           exports only the public prefixes, whatever a static archive (libc++) marks default
  #   Windows only dllexport-marked symbols are exported; no import library ships
  link=(-target "$target" -mcpu=baseline -O2 -shared -s -fno-sanitize=undefined)
  case "$os" in
    macos) link+=(-Wl,-install_name,@rpath/"$name" -Wl,-dead_strip) ;;
    linux) link+=(-Wl,-soname,"$name" -Wl,--gc-sections -Wl,-z,defs -Wl,-Bsymbolic
                  -Wl,--version-script,"$gen/exports.map" -lm -lpthread) ;;
    windows) link+=(-Wl,--gc-sections) ;;
  esac
  objs=()
  while IFS= read -r o; do objs+=("$o"); done < <(find "$b/obj" -name '*.o' | LC_ALL=C sort)
  mkdir -p "$b/out"
  "$zig" c++ "${link[@]}" -o "$b/out/$name" "${objs[@]}"
  mkdir -p "$native/$rid"
  cp "$b/out/$name" "$native/$rid/$name"
done

# Upstream license texts, shipped inside the zip beside the libraries (README.md, "What is linked").
lic="$native/licenses"
rm -rf "$lic"
mkdir -p "$lic"
cp "$ft/docs/FTL.TXT" "$lic/FreeType-FTL.txt"           # used under the FTL, not the GPLv2
cp "$ft/LICENSE.TXT" "$lic/FreeType-LICENSE.txt"         # the dual-licence notice and its third-party parts
cp "$ft/src/bdf/README" "$lic/FreeType-bdf-README.txt"   # BDF driver: X11-style licence
cp "$ft/src/pcf/README" "$lic/FreeType-pcf-README.txt"   # PCF driver: X11-style licence
cp "$hb/COPYING" "$lic/HarfBuzz-COPYING.txt"
cp "$hb/src/ms-use/COPYING" "$lic/HarfBuzz-ms-use-COPYING.txt" # Microsoft USE tables compiled into the shaper
cp "$png/LICENSE" "$lic/libpng-LICENSE.txt"
cp "$zlib/LICENSE" "$lic/zlib-LICENSE.txt"

# Provenance, shipped inside the zip.
cat >"$native/VERSION" <<EOV
$NATIVES_RELEASE
freetype $FREETYPE_VERSION (freetype-$FREETYPE_VERSION.tar.xz sha256 $FREETYPE_SHA256)
harfbuzz $HARFBUZZ_VERSION (harfbuzz-$HARFBUZZ_VERSION.tar.xz sha256 $HARFBUZZ_SHA256)
libpng $LIBPNG_VERSION (libpng-$LIBPNG_VERSION.tar.xz sha256 $LIBPNG_SHA256)
zlib $ZLIB_VERSION (zlib-$ZLIB_VERSION.tar.xz sha256 $ZLIB_SHA256)
shim natives/fontstack/shim/fontstack.c sha256 $(sha256 "$here/shim/fontstack.c")
zig $("$zig" version), targets: $(for t in "${built[@]}"; do IFS='|' read -r rid target _ <<<"$t"; printf '%s=%s ' "$rid" "$target"; done)
EOV
rm -rf "$work"
echo "fontstack built into $native:"
for t in "${built[@]}"; do
  IFS='|' read -r rid _ name <<<"$t"
  echo "  $rid/$name $(wc -c <"$native/$rid/$name" | tr -d ' ') bytes"
done

if [[ -n "$zip_out" ]]; then
  mkdir -p "$(dirname "$zip_out")"
  zip_out="$(cd "$(dirname "$zip_out")" && pwd)/$(basename "$zip_out")"
  rm -f "$zip_out"
  # Fixed timestamps and order, so the same inputs give the same zip.
  (export TZ=UTC LC_ALL=C; cd "$native" && find . -type f -exec touch -t 202601010000 {} + && \
    find . -type f | sort | sed 's|^\./||' | zip -X -q "$zip_out" -@)
  echo "$zip_out sha256 $(sha256 "$zip_out")"
fi
