#!/usr/bin/env bash
# Checks the exported symbols of a build-native.sh output folder (README.md):
#
#   bash natives/fontstack/smoke/check-exports.sh <out dir>
#
# Every library must export the FreeType and HarfBuzz functions the binding relies on (the list below)
# and every FS_API function of shim/fontstack.c, and nothing outside the public prefixes FT_, FTC_, TT_,
# hb_ and fs_: libpng, zlib and the static libc++ stay internal. Uses llvm-objdump when it finds one
# (reads all three formats), else GNU objdump (ELF and PE only: the Mach-O check is then skipped, with
# a note). Exits non-zero on any failure.
set -euo pipefail

out="${1:?usage: check-exports.sh <build-native.sh out dir>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

required=(
  FT_Init_FreeType FT_New_Memory_Face FT_Set_Pixel_Sizes FT_Load_Glyph FT_Render_Glyph FT_Get_Char_Index
  FT_Outline_Render FT_Done_Face
  hb_version_string hb_blob_create hb_face_create hb_font_create hb_ft_font_create_referenced hb_shape
  hb_buffer_create hb_font_get_nominal_glyph hb_ot_color_has_paint hb_ot_color_has_png
  hb_draw_move_to hb_draw_line_to hb_draw_quadratic_to hb_draw_cubic_to hb_draw_close_path
  hb_gpu_draw_create_or_fail hb_gpu_draw_glyph hb_gpu_draw_encode hb_gpu_draw_get_funcs
  hb_gpu_paint_create_or_fail hb_gpu_paint_encode
  hb_gpu_shader_source hb_gpu_draw_shader_source hb_gpu_paint_shader_source
  hb_raster_draw_create_or_fail hb_raster_paint_create_or_fail hb_raster_image_get_buffer
)
while IFS= read -r f; do required+=("$f"); done < <(
  grep -oE '^FS_API [^(]*\(' "$here/../shim/fontstack.c" | grep -oE 'fs_[a-z0-9_]+\($' | tr -d '(')

# llvm-objdump on PATH, a versioned one (llvm-objdump-18), Ubuntu's /usr/lib/llvm-*/bin, then Xcode's.
objdump_tool=""
for t in llvm-objdump $(compgen -c llvm-objdump- 2>/dev/null | sort -rV) $(ls -d /usr/lib/llvm-*/bin/llvm-objdump 2>/dev/null | sort -rV); do
  if command -v "$t" >/dev/null 2>&1; then objdump_tool="$t"; break; fi
done
if [[ -z "$objdump_tool" ]] && command -v xcrun >/dev/null 2>&1; then objdump_tool="$(xcrun -f llvm-objdump 2>/dev/null || true)"; fi
llvm=1
if [[ -z "$objdump_tool" ]]; then objdump_tool=objdump; llvm=0; fi

exports() { # file -> one exported (defined, global) symbol per line, without the Mach-O underscore
  case "$1" in
    *.dll)
      if [[ $llvm == 1 ]]; then
        "$objdump_tool" -p "$1" | sed -n '/Export Table/,/^$/p' | awk 'NF >= 3 && $1 ~ /^[0-9]+$/ { print $NF }'
      else # GNU objdump: "[   0] +base[   1] 0000 FT_Init_FreeType" lines
        "$objdump_tool" -p "$1" | sed -n '/\[Ordinal\/Name Pointer\] Table/,/^$/p' | awk '/^[[:space:]]*\[/ { print $NF }'
      fi ;;
    *.dylib) "$objdump_tool" --macho --exports-trie "$1" | awk 'NF >= 2 && $2 ~ /^_/ { sub(/^_/, "", $2); print $2 }' ;;
    *) "$objdump_tool" -T "$1" | awk '$0 !~ /\*UND\*/ && $2 ~ /g/ { print $NF }' | sed 's/@.*//' ;;
  esac
}

failed=0
for lib in "$out/linux-x64/libfontstack.so" "$out/osx-arm64/libfontstack.dylib" "$out/win-x64/fontstack.dll"; do
  if [[ ! -f "$lib" ]]; then echo "FAIL $lib: missing"; failed=1; continue; fi
  if [[ "$lib" == *.dylib && $llvm == 0 ]]; then echo "skip $lib: no llvm-objdump for Mach-O"; continue; fi
  syms="$(exports "$lib" | grep -v '^$' | LC_ALL=C sort -u)"
  missing=() extra=()
  for s in "${required[@]}"; do grep -qx "$s" <<<"$syms" || missing+=("$s"); done
  # __dso_handle and _mh_dylib_header are the linker's own, in every Mach-O dylib.
  while IFS= read -r s; do [[ -n "$s" ]] && extra+=("$s"); done < <(
    grep -vE '^(FT_|FTC_|TT_|hb_|fs_)' <<<"$syms" | { [[ "$lib" == *.dylib ]] && grep -vxE '_?_dso_handle|_?mh_dylib_header' || cat; } || true)
  count="$(wc -l <<<"$syms" | tr -d ' ')"
  if [[ ${#missing[@]} -gt 0 || ${#extra[@]} -gt 0 ]]; then
    echo "FAIL $lib: $count exports; missing: ${missing[*]-}; unexpected: ${extra[*]-}"
    failed=1
  else
    echo "ok   $lib: $count exports, all ${#required[@]} required present ($(grep -c '^fs_' <<<"$syms") fs_*), none outside FT_/FTC_/TT_/hb_/fs_"
  fi
done
exit $failed
