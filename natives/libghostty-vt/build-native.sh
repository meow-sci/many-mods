#!/usr/bin/env bash
# Cross-compiles libghostty-vt for every RID the repository ships, from one host, into <out>/<rid>/.
#
#   bash natives/libghostty-vt/build-native.sh [--out DIR] [--zip FILE]
#
# Builds the official release named in libghostty-vt.env: the release source tarball plus its dependency
# tarball (an offline `zig build --system` build), both checked against the pinned SHA-256. Needs curl,
# tar and the Zig version pinned there on PATH (or ZIG=/path/to/zig); --zip also needs zip.
#
# This is the producer (README.md): .github/workflows/libghostty-vt.yml runs it on Linux and publishes
# --zip as the release NATIVES_RELEASE, which consumers download through LibGhosttyVt.props. Nobody needs
# it to build a mod. Run it locally only to try a bump before publishing, then build against the result:
#   dotnet build mods/purrtty/purrTTY.slnx -c Release -p:LibGhosttyVtDir=<out>
#
# --out defaults to artifacts/libghostty-vt-build/natives. Environment: ZIG (zig binary),
# LIBGHOSTTY_VT_CACHE (download/build scratch, default artifacts/libghostty-vt-build).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$here/../.." && pwd)"
# shellcheck source=libghostty-vt.env
. "$here/libghostty-vt.env"

cache="${LIBGHOSTTY_VT_CACHE:-$repo_root/artifacts/libghostty-vt-build}"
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

version="$LIBGHOSTTY_VT_VERSION"
zig="${ZIG:-zig}"
base_url="https://release.files.ghostty.org/libghostty-vt/$version"

# RID | zig target | built file (relative to the install prefix) | file name consumers ship.
# Baseline CPU: a host-tuned build is not portable; simdutf/highway still dispatch to AVX2 etc. at runtime.
# Linux targets glibc 2.31 (Ubuntu 20.04 / Debian 11); Zig links its own libc++, so glibc is the only
# runtime dependency. Windows uses the gnu ABI, as the official Windows zips do.
targets=(
  "linux-x64|x86_64-linux-gnu.2.31|lib/libghostty-vt.so.$version|libghostty-vt.so"
  "osx-arm64|aarch64-macos|lib/libghostty-vt.$version.dylib|libghostty-vt.dylib"
  "win-x64|x86_64-windows-gnu|bin/ghostty-vt.dll|ghostty-vt.dll"
)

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

# Provenance, shipped inside the zip.
cat >"$native/VERSION" <<EOV
$NATIVES_RELEASE
libghostty-vt $version (libghostty-vt-$version.tar.gz sha256 $LIBGHOSTTY_VT_SHA256)
zig $("$zig" version), targets: $(for t in "${targets[@]}"; do IFS='|' read -r rid target _ _ <<<"$t"; printf '%s=%s ' "$rid" "$target"; done)
EOV
rm -rf "$work"
echo "libghostty-vt $version built into $native:"
for t in "${targets[@]}"; do
  IFS='|' read -r rid _ _ name <<<"$t"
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
