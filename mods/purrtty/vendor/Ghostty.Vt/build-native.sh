#!/usr/bin/env bash
# Cross-compiles libghostty-vt for every RID purrTTY ships, from one host, into native/<rid>/.
#
#   bash mods/purrtty/vendor/Ghostty.Vt/build-native.sh
#
# Builds the official release named in libghostty-vt.env: the release source tarball plus its
# dependency tarball (an offline `zig build --system` build), both checked against the pinned SHA-256.
# Needs curl, tar and the Zig version pinned there on PATH (or ZIG=/path/to/zig). CI runs this once on
# Linux (.github/workflows/purrtty.yml); locally run it once after a clone or a pin bump. It does nothing
# when native/ already holds this version's build (native/VERSION); pass --force to rebuild.
#
# Environment: ZIG (zig binary), LIBGHOSTTY_VT_CACHE (download/build scratch, default <mod>/.tmp/libghostty-vt).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
mod_dir="$(cd "$here/../.." && pwd)"
# shellcheck source=libghostty-vt.env
. "$here/libghostty-vt.env"

force=0
[[ "${1:-}" == "--force" ]] && force=1

version="$LIBGHOSTTY_VT_VERSION"
native="$here/native"
stamp="$native/VERSION"
zig="${ZIG:-zig}"
cache="${LIBGHOSTTY_VT_CACHE:-$mod_dir/.tmp/libghostty-vt}"
base_url="https://release.files.ghostty.org/libghostty-vt/$version"

# RID | zig target | built file (relative to the install prefix) | file name shipped beside the DLL.
# Baseline CPU: a host-tuned build is not portable; simdutf/highway still dispatch to AVX2 etc. at runtime.
# Linux targets glibc 2.31 (Ubuntu 20.04 / Debian 11); Zig links its own libc++, so glibc is the only
# runtime dependency. Windows uses the gnu ABI, as the official Windows zips do.
targets=(
  "linux-x64|x86_64-linux-gnu.2.31|lib/libghostty-vt.so.$version|libghostty-vt.so"
  "osx-arm64|aarch64-macos|lib/libghostty-vt.$version.dylib|libghostty-vt.dylib"
  "win-x64|x86_64-windows-gnu|bin/ghostty-vt.dll|ghostty-vt.dll"
)

expected_stamp="libghostty-vt $version zig $ZIG_VERSION"
if [[ $force -eq 0 && -f "$stamp" && "$(cat "$stamp")" == "$expected_stamp" ]]; then
  all=1
  for t in "${targets[@]}"; do
    IFS='|' read -r rid _ _ name <<<"$t"
    [[ -f "$native/$rid/$name" ]] || all=0
  done
  if [[ $all -eq 1 ]]; then
    echo "libghostty-vt $version already built in $native (--force to rebuild)"
    exit 0
  fi
fi

if ! command -v "$zig" >/dev/null 2>&1; then
  echo "error: zig not found. Install Zig $ZIG_VERSION (https://ziglang.org/download/) or set ZIG=/path/to/zig." >&2
  exit 1
fi
have_zig="$("$zig" version)"
if [[ "${have_zig%.*}" != "${ZIG_VERSION%.*}" ]]; then
  echo "error: libghostty-vt $version needs Zig ${ZIG_VERSION%.*}.x (pinned $ZIG_VERSION); found $have_zig." >&2
  exit 1
fi

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1; else shasum -a 256 "$1" | cut -d' ' -f1; fi
}

fetch() { # file expected-sha256
  local file="$1" want="$2" path="$cache/$1"
  if [[ ! -f "$path" || "$(sha256 "$path")" != "$want" ]]; then
    echo "Downloading $base_url/$file"
    curl -fsSL --retry 4 -o "$path.part" "$base_url/$file"
    mv "$path.part" "$path"
  fi
  local got
  got="$(sha256 "$path")"
  if [[ "$got" != "$want" ]]; then
    echo "error: $file SHA-256 is $got, expected $want (libghostty-vt.env)" >&2
    exit 1
  fi
}

mkdir -p "$cache"
fetch "libghostty-vt-$version.tar.gz" "$LIBGHOSTTY_VT_SHA256"
fetch "libghostty-vt-$version-deps.tar.gz" "$LIBGHOSTTY_VT_DEPS_SHA256"

work="$cache/$version"
rm -rf "$work"
mkdir -p "$work"
tar -xzf "$cache/libghostty-vt-$version.tar.gz" -C "$work"
tar -xzf "$cache/libghostty-vt-$version-deps.tar.gz" -C "$work"
src="$work/libghostty-vt-$version"
deps="$work/libghostty-vt-$version-deps"

for t in "${targets[@]}"; do
  IFS='|' read -r rid target built name <<<"$t"
  prefix="$work/out-$rid"
  echo "Building libghostty-vt $version for $rid ($target)"
  # A fresh, empty global cache per build: with Zig 0.17 a cache that holds a package archive can crash
  # an offline --system build (PACKAGING-LIBGHOSTTY.md), and it proves only the deps tarball was used.
  (cd "$src" && ZIG_GLOBAL_CACHE_DIR="$work/zig-cache-$rid" "$zig" build \
    --prefix "$prefix" \
    --system "$deps" \
    -Dtarget="$target" \
    -Doptimize=ReleaseFast \
    -Dcpu=baseline \
    -Dstrip=true)
  mkdir -p "$native/$rid"
  cp -L "$prefix/$built" "$native/$rid/$name"
done

echo "$expected_stamp" >"$stamp"
rm -rf "$work"
echo "libghostty-vt $version built into $native:"
for t in "${targets[@]}"; do
  IFS='|' read -r rid _ _ name <<<"$t"
  echo "  $rid/$name $(wc -c <"$native/$rid/$name" | tr -d ' ') bytes"
done
