/*
 * fontstack.c - purrTTY's flat C API over FreeType + HarfBuzz (natives/fontstack/README.md).
 *
 * Why a shim: FreeType's public structs use C `long`, which is 32-bit on Windows and 64-bit on
 * macOS/Linux, so binding them from C# means per-platform struct layouts. HarfBuzz's draw API
 * needs callback state. This file owns those details and exposes only fixed-width, blittable
 * types and opaque handles, so the managed binding (mods/purrtty/src/purrTTY.Text/Native) is one
 * set of LibraryImports for every platform and every call is allocation-free on the managed side.
 *
 * Threading: an fs_ctx and everything created from it belong to one thread at a time. Use one
 * context per thread (purrTTY: one on the render thread, one for background font discovery).
 *
 * Conventions: pixel sizes are floats (fractional sizes allowed). Glyph bitmaps are top-down with
 * a positive pitch. "top" is the distance from the baseline up to the bitmap's first row and
 * "left" the distance from the pen position to its first column, like FreeType's bitmap_top/left.
 * Font-unit values are Y-up.
 */

#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

#include <ft2build.h>
#include FT_FREETYPE_H
#include FT_OUTLINE_H
#include FT_TRUETYPE_TABLES_H
#include FT_SFNT_NAMES_H

#include <hb.h>
#include <hb-ot.h>
#include <hb-ft.h>
#include <hb-gpu.h>
#include <hb-raster.h>

#if defined(_WIN32)
#define FS_API __declspec(dllexport)
#else
#define FS_API __attribute__((visibility("default")))
#endif

#define FS_VERSION "fontstack-shim 1"

/* ---------------------------------------------------------------------------------------------
 * Public value types (mirrored exactly in C#: keep the field order and sizes in sync).
 * ------------------------------------------------------------------------------------------- */

enum {
  FS_FACE_SCALABLE      = 1 << 0,
  FS_FACE_FIXED_PITCH   = 1 << 1,
  FS_FACE_COLOR_LAYERS  = 1 << 2, /* COLRv0 */
  FS_FACE_COLOR_PAINT   = 1 << 3, /* COLRv1 */
  FS_FACE_COLOR_PNG     = 1 << 4, /* CBDT / sbix */
  FS_FACE_COLOR_SVG     = 1 << 5, /* SVG table (not rendered) */
  FS_FACE_BOLD          = 1 << 6,
  FS_FACE_ITALIC        = 1 << 7,
};

typedef struct fs_face_info {
  int32_t units_per_em;
  int32_t ascender;            /* font units, hhea/OS2 as FreeType reports */
  int32_t descender;           /* font units, negative below the baseline */
  int32_t height;              /* font units, line height */
  int32_t underline_position;  /* font units, Y-up (negative: below the baseline) */
  int32_t underline_thickness;
  int32_t strikeout_position;
  int32_t strikeout_thickness;
  int32_t cap_height;
  int32_t x_height;
  int32_t num_glyphs;
  int32_t flags;               /* FS_FACE_* */
} fs_face_info;

typedef struct fs_size_metrics {
  float ascender;              /* pixels above the baseline (rounded by FreeType when hinting) */
  float descender;             /* pixels below the baseline, positive */
  float height;                /* FreeType's line height in pixels */
  float max_advance;
  float cell_advance;          /* advance of '0'/'M' etc.: the widest of a few ASCII glyphs, hinted */
  float underline_position;    /* pixels, Y-up, scaled from font units */
  float underline_thickness;
  float strikeout_position;
  float strikeout_thickness;
  float cap_height;
  float x_height;
} fs_size_metrics;

enum {
  FS_RENDER_HINT_LIGHT  = 1 << 0, /* FT_LOAD_TARGET_LIGHT (vertical-only hinting); default if no other hint flag */
  FS_RENDER_NO_HINTING  = 1 << 1,
  FS_RENDER_BOLD        = 1 << 2, /* synthetic emboldening */
  FS_RENDER_ITALIC      = 1 << 3, /* synthetic oblique */
  FS_RENDER_COLOR       = 1 << 4, /* paint colour glyphs (COLR/CBDT/sbix) when the glyph has them */
  FS_RENDER_HINT_NORMAL = 1 << 5, /* full hinting (FT_LOAD_TARGET_NORMAL) */
};

enum { FS_FORMAT_A8 = 0, FS_FORMAT_BGRA_PREMUL = 1 };

typedef struct fs_bitmap {
  int32_t width;
  int32_t height;
  int32_t pitch;               /* bytes per row, positive (top-down) */
  int32_t left;
  int32_t top;
  int32_t format;              /* FS_FORMAT_* */
  float advance;               /* hinted advance in pixels */
  int32_t reserved;
  const uint8_t *buffer;       /* valid until the next fs_render on this face's context */
} fs_bitmap;

typedef struct fs_glyph_pos {
  uint32_t glyph;
  uint32_t cluster;            /* index of the first input codepoint of this glyph's cluster */
  float x_advance;             /* pixels at the requested size (unhinted) */
  float x_offset;
  float y_offset;
} fs_glyph_pos;

enum { FS_SHAPE_NO_LIGATURES = 1 << 0 };

typedef struct fs_gpu_blob {
  const uint8_t *data;         /* RGBA16I texels (8 bytes each); valid until the next encode */
  int32_t length;              /* bytes */
  int32_t empty;               /* 1 if nothing to draw (no ink), data/length are then 0 */
  float x_bearing;             /* glyph extents in encode units (font units for glyphs), Y-up */
  float y_bearing;
  float width;
  float height;                /* negative, as HarfBuzz reports (y_bearing + height = bottom) */
} fs_gpu_blob;

/* ---------------------------------------------------------------------------------------------
 * Internal objects
 * ------------------------------------------------------------------------------------------- */

typedef struct fs_ctx {
  FT_Library ft;
  uint8_t *scratch;            /* bitmap copy buffer (render results) */
  size_t scratch_cap;
  hb_raster_paint_t *paint;    /* colour glyph rasterizer (lazy) */
  hb_raster_image_t *paint_image; /* last image, recycled on the next call */
  hb_buffer_t *buffer;         /* shaping buffer, reused */
} fs_ctx;

typedef struct fs_face {
  fs_ctx *ctx;
  uint8_t *data;               /* our copy of the font file; FreeType and HarfBuzz both read it */
  size_t length;
  FT_Face ft;
  float ft_size;               /* pixel size FT_Face is currently set to, 0 = unset */
  hb_blob_t *blob;
  hb_face_t *hb_face;
  hb_font_t *unit_font;        /* scale = units_per_em: shaping and hb-gpu outlines */
  hb_font_t *synth_font[4];    /* [style] for hb-gpu: 1 bold, 2 italic, 3 bold italic (lazy) */
  hb_font_t *px_font;          /* scale = pixel size * 64: colour painting */
  float px_font_size;
  int32_t flags;
} fs_face;

typedef struct fs_gpu {
  hb_gpu_draw_t *draw;
  hb_gpu_paint_t *paint;
  hb_blob_t *last;             /* last encoded blob (recycled on the next encode) */
  int last_is_paint;
  hb_draw_state_t st;          /* path state for fs_gpu_path_* */
  float min_x, min_y, max_x, max_y; /* path bounds (encode units) */
  int has_points;
} fs_gpu;

static int ensure_scratch(fs_ctx *ctx, size_t need)
{
  if (ctx->scratch_cap >= need) return 1;
  size_t cap = ctx->scratch_cap ? ctx->scratch_cap : 4096;
  while (cap < need) cap *= 2;
  uint8_t *p = (uint8_t *) realloc(ctx->scratch, cap);
  if (!p) return 0;
  ctx->scratch = p;
  ctx->scratch_cap = cap;
  return 1;
}

/* ---------------------------------------------------------------------------------------------
 * Context
 * ------------------------------------------------------------------------------------------- */

FS_API const char *fs_version(void) { return FS_VERSION; }

FS_API const char *fs_harfbuzz_version(void) { return hb_version_string(); }

FS_API int32_t fs_freetype_version(void)
{
  FT_Int major = 0, minor = 0, patch = 0;
  FT_Library lib;
  if (FT_Init_FreeType(&lib)) return 0;
  FT_Library_Version(lib, &major, &minor, &patch);
  FT_Done_FreeType(lib);
  return (int32_t) (major * 10000 + minor * 100 + patch);
}

FS_API fs_ctx *fs_ctx_create(void)
{
  fs_ctx *ctx = (fs_ctx *) calloc(1, sizeof(fs_ctx));
  if (!ctx) return NULL;
  if (FT_Init_FreeType(&ctx->ft)) { free(ctx); return NULL; }
  ctx->buffer = hb_buffer_create();
  return ctx;
}

FS_API void fs_ctx_destroy(fs_ctx *ctx)
{
  if (!ctx) return;
  if (ctx->paint_image && ctx->paint) hb_raster_paint_recycle_image(ctx->paint, ctx->paint_image);
  else if (ctx->paint_image) hb_raster_image_destroy(ctx->paint_image);
  if (ctx->paint) hb_raster_paint_destroy(ctx->paint);
  if (ctx->buffer) hb_buffer_destroy(ctx->buffer);
  FT_Done_FreeType(ctx->ft);
  free(ctx->scratch);
  free(ctx);
}

/* ---------------------------------------------------------------------------------------------
 * Faces
 * ------------------------------------------------------------------------------------------- */

/* Number of faces in a font file (a .ttc collection has several), 0 if it is not a font. */
FS_API int32_t fs_face_count(fs_ctx *ctx, const uint8_t *data, int32_t length)
{
  if (!ctx || !data || length <= 0) return 0;
  FT_Face f;
  if (FT_New_Memory_Face(ctx->ft, data, length, -1, &f)) return 0;
  int32_t n = (int32_t) f->num_faces;
  FT_Done_Face(f);
  return n;
}

FS_API fs_face *fs_face_open(fs_ctx *ctx, const uint8_t *data, int32_t length, int32_t index)
{
  if (!ctx || !data || length <= 0) return NULL;
  fs_face *face = (fs_face *) calloc(1, sizeof(fs_face));
  if (!face) return NULL;
  face->ctx = ctx;
  face->data = (uint8_t *) malloc((size_t) length);
  if (!face->data) { free(face); return NULL; }
  memcpy(face->data, data, (size_t) length);
  face->length = (size_t) length;

  if (FT_New_Memory_Face(ctx->ft, face->data, (FT_Long) length, index, &face->ft))
  {
    free(face->data);
    free(face);
    return NULL;
  }
  FT_Select_Charmap(face->ft, FT_ENCODING_UNICODE);

  face->blob = hb_blob_create((const char *) face->data, (unsigned) length, HB_MEMORY_MODE_READONLY, NULL, NULL);
  face->hb_face = hb_face_create(face->blob, (unsigned) index);
  face->unit_font = hb_font_create(face->hb_face);
  hb_ot_font_set_funcs(face->unit_font);
  int upem = (int) hb_face_get_upem(face->hb_face);
  hb_font_set_scale(face->unit_font, upem, upem);

  int32_t flags = 0;
  if (FT_IS_SCALABLE(face->ft)) flags |= FS_FACE_SCALABLE;
  if (FT_IS_FIXED_WIDTH(face->ft)) flags |= FS_FACE_FIXED_PITCH;
  if (hb_ot_color_has_layers(face->hb_face)) flags |= FS_FACE_COLOR_LAYERS;
  if (hb_ot_color_has_paint(face->hb_face)) flags |= FS_FACE_COLOR_PAINT;
  if (hb_ot_color_has_png(face->hb_face)) flags |= FS_FACE_COLOR_PNG;
  if (hb_ot_color_has_svg(face->hb_face)) flags |= FS_FACE_COLOR_SVG;
  if (face->ft->style_flags & FT_STYLE_FLAG_BOLD) flags |= FS_FACE_BOLD;
  if (face->ft->style_flags & FT_STYLE_FLAG_ITALIC) flags |= FS_FACE_ITALIC;
  face->flags = flags;
  return face;
}

/* Opens a font file without copying it: FreeType streams it and HarfBuzz maps it. For system
 * fallback fonts, which can be tens of megabytes. Path is UTF-8 (system font paths are ASCII on
 * Windows, where FreeType opens files with the ANSI code page). */
FS_API fs_face *fs_face_open_file(fs_ctx *ctx, const char *path, int32_t index)
{
  if (!ctx || !path) return NULL;
  fs_face *face = (fs_face *) calloc(1, sizeof(fs_face));
  if (!face) return NULL;
  face->ctx = ctx;
  if (FT_New_Face(ctx->ft, path, index, &face->ft)) { free(face); return NULL; }
  FT_Select_Charmap(face->ft, FT_ENCODING_UNICODE);
  face->blob = hb_blob_create_from_file_or_fail(path);
  if (!face->blob) { FT_Done_Face(face->ft); free(face); return NULL; }
  face->hb_face = hb_face_create(face->blob, (unsigned) index);
  face->unit_font = hb_font_create(face->hb_face);
  hb_ot_font_set_funcs(face->unit_font);
  int upem = (int) hb_face_get_upem(face->hb_face);
  hb_font_set_scale(face->unit_font, upem, upem);

  int32_t flags = 0;
  if (FT_IS_SCALABLE(face->ft)) flags |= FS_FACE_SCALABLE;
  if (FT_IS_FIXED_WIDTH(face->ft)) flags |= FS_FACE_FIXED_PITCH;
  if (hb_ot_color_has_layers(face->hb_face)) flags |= FS_FACE_COLOR_LAYERS;
  if (hb_ot_color_has_paint(face->hb_face)) flags |= FS_FACE_COLOR_PAINT;
  if (hb_ot_color_has_png(face->hb_face)) flags |= FS_FACE_COLOR_PNG;
  if (hb_ot_color_has_svg(face->hb_face)) flags |= FS_FACE_COLOR_SVG;
  if (face->ft->style_flags & FT_STYLE_FLAG_BOLD) flags |= FS_FACE_BOLD;
  if (face->ft->style_flags & FT_STYLE_FLAG_ITALIC) flags |= FS_FACE_ITALIC;
  face->flags = flags;
  return face;
}

/* Number of faces in a font file on disk (0 if it is not a font). */
FS_API int32_t fs_file_face_count(fs_ctx *ctx, const char *path)
{
  if (!ctx || !path) return 0;
  FT_Face f;
  if (FT_New_Face(ctx->ft, path, -1, &f)) return 0;
  int32_t n = (int32_t) f->num_faces;
  FT_Done_Face(f);
  return n;
}

/* Whether shaping can change glyphs beyond the nominal mapping (GSUB liga/calt/clig/rlig present),
 * so the renderer can skip HarfBuzz for fonts without ligatures. */
FS_API int32_t fs_face_has_ligatures(fs_face *face)
{
  if (!face) return 0;
  static const hb_tag_t tags[] = { HB_TAG('l','i','g','a'), HB_TAG('c','a','l','t'), HB_TAG('c','l','i','g'), HB_TAG('r','l','i','g') };
  unsigned n = hb_ot_layout_table_get_feature_tags(face->hb_face, HB_OT_TAG_GSUB, 0, NULL, NULL);
  if (n == 0) return 0;
  hb_tag_t buf[256];
  unsigned start = 0;
  while (start < n)
  {
    unsigned count = 256;
    hb_ot_layout_table_get_feature_tags(face->hb_face, HB_OT_TAG_GSUB, start, &count, buf);
    for (unsigned i = 0; i < count; i++)
      for (unsigned t = 0; t < sizeof(tags) / sizeof(tags[0]); t++)
        if (buf[i] == tags[t]) return 1;
    if (count == 0) break;
    start += count;
  }
  return 0;
}

FS_API void fs_face_close(fs_face *face)
{
  if (!face) return;
  for (int i = 0; i < 4; i++) if (face->synth_font[i]) hb_font_destroy(face->synth_font[i]);
  if (face->px_font) hb_font_destroy(face->px_font);
  if (face->unit_font) hb_font_destroy(face->unit_font);
  if (face->hb_face) hb_face_destroy(face->hb_face);
  if (face->blob) hb_blob_destroy(face->blob);
  if (face->ft) FT_Done_Face(face->ft);
  free(face->data);
  free(face);
}

FS_API int32_t fs_face_info_get(fs_face *face, fs_face_info *out)
{
  if (!face || !out) return 0;
  memset(out, 0, sizeof(*out));
  FT_Face f = face->ft;
  out->units_per_em = f->units_per_EM ? f->units_per_EM : (int32_t) hb_face_get_upem(face->hb_face);
  out->ascender = f->ascender;
  out->descender = f->descender;
  out->height = f->height;
  out->underline_position = f->underline_position;
  out->underline_thickness = f->underline_thickness;
  TT_OS2 *os2 = (TT_OS2 *) FT_Get_Sfnt_Table(f, FT_SFNT_OS2);
  if (os2 && os2->version != 0xFFFFu)
  {
    out->strikeout_position = os2->yStrikeoutPosition;
    out->strikeout_thickness = os2->yStrikeoutSize;
    if (os2->version >= 2)
    {
      out->cap_height = os2->sCapHeight;
      out->x_height = os2->sxHeight;
    }
  }
  out->num_glyphs = (int32_t) f->num_glyphs;
  out->flags = face->flags;
  return 1;
}

/* which: 0 family, 1 style, 2 PostScript name. Writes UTF-8 (ASCII for FreeType's names). Returns
 * the full length (may exceed cap; then the copy is truncated). */
FS_API int32_t fs_face_name(fs_face *face, int32_t which, uint8_t *buf, int32_t cap)
{
  if (!face) return 0;
  const char *s = NULL;
  if (which == 0) s = face->ft->family_name;
  else if (which == 1) s = face->ft->style_name;
  else if (which == 2) s = FT_Get_Postscript_Name(face->ft);
  if (!s) return 0;
  int32_t n = (int32_t) strlen(s);
  if (buf && cap > 0) memcpy(buf, s, (size_t) (n < cap ? n : cap));
  return n;
}

FS_API uint32_t fs_face_glyph(fs_face *face, uint32_t codepoint)
{
  if (!face) return 0;
  hb_codepoint_t g = 0;
  if (hb_font_get_nominal_glyph(face->unit_font, codepoint, &g)) return g;
  return (uint32_t) FT_Get_Char_Index(face->ft, codepoint);
}

FS_API uint32_t fs_face_variation_glyph(fs_face *face, uint32_t codepoint, uint32_t selector)
{
  if (!face) return 0;
  hb_codepoint_t g = 0;
  return hb_font_get_variation_glyph(face->unit_font, codepoint, selector, &g) ? g : 0;
}

/* Whether this glyph paints in colour (COLR layers/paint or a PNG bitmap). */
FS_API int32_t fs_face_glyph_is_color(fs_face *face, uint32_t glyph)
{
  if (!face) return 0;
  if ((face->flags & FS_FACE_COLOR_PAINT) && hb_ot_color_glyph_has_paint(face->hb_face, glyph)) return 1;
  if ((face->flags & FS_FACE_COLOR_LAYERS) && hb_ot_color_glyph_get_layers(face->hb_face, glyph, 0, NULL, NULL) > 0) return 1;
  if (face->flags & FS_FACE_COLOR_PNG)
  {
    hb_blob_t *png = hb_ot_color_glyph_reference_png(face->unit_font, glyph);
    int has = hb_blob_get_length(png) > 0;
    hb_blob_destroy(png);
    if (has) return 1;
  }
  return 0;
}

static int set_ft_size(fs_face *face, float px)
{
  if (face->ft_size == px) return 1;
  if (FT_IS_SCALABLE(face->ft))
  {
    if (FT_Set_Char_Size(face->ft, 0, (FT_F26Dot6) lroundf(px * 64.f), 72, 72)) return 0;
  }
  else if (face->ft->num_fixed_sizes > 0)
  {
    /* Bitmap-only font: pick the strike closest to the requested size. */
    int best = 0;
    float bestd = 1e30f;
    for (int i = 0; i < face->ft->num_fixed_sizes; i++)
    {
      float d = fabsf((float) face->ft->available_sizes[i].y_ppem / 64.f - px);
      if (d < bestd) { bestd = d; best = i; }
    }
    if (FT_Select_Size(face->ft, best)) return 0;
  }
  face->ft_size = px;
  return 1;
}

static float hinted_advance(fs_face *face, uint32_t glyph, int32_t load)
{
  if (FT_Load_Glyph(face->ft, glyph, load)) return 0.f;
  return (float) face->ft->glyph->advance.x / 64.f;
}

FS_API int32_t fs_size_metrics_get(fs_face *face, float px, int32_t render_flags, fs_size_metrics *out)
{
  if (!face || !out || px <= 0.f) return 0;
  memset(out, 0, sizeof(*out));
  if (!set_ft_size(face, px)) return 0;
  FT_Size_Metrics *m = &face->ft->size->metrics;
  out->ascender = (float) m->ascender / 64.f;
  out->descender = -(float) m->descender / 64.f;
  out->height = (float) m->height / 64.f;
  out->max_advance = (float) m->max_advance / 64.f;

  int32_t load = FT_LOAD_DEFAULT;
  if (render_flags & FS_RENDER_NO_HINTING) load |= FT_LOAD_NO_HINTING;
  else if (render_flags & FS_RENDER_HINT_NORMAL) load |= FT_LOAD_TARGET_NORMAL;
  else load |= FT_LOAD_TARGET_LIGHT;

  /* The cell advance is the widest of a few representative ASCII glyphs (monospace fonts make
   * them equal; proportional fallbacks never decide the cell). */
  static const uint32_t probe[] = { '0', 'M', 'W', 'm', '@', '_' };
  float adv = 0.f;
  for (size_t i = 0; i < sizeof(probe) / sizeof(probe[0]); i++)
  {
    uint32_t g = fs_face_glyph(face, probe[i]);
    if (!g) continue;
    float a = hinted_advance(face, g, load);
    if (a > adv) adv = a;
  }
  out->cell_advance = adv > 0.f ? adv : out->max_advance;

  float scale = px / (float) (face->ft->units_per_EM ? face->ft->units_per_EM : 1000);
  out->underline_position = (float) face->ft->underline_position * scale;
  out->underline_thickness = (float) face->ft->underline_thickness * scale;
  fs_face_info info;
  fs_face_info_get(face, &info);
  out->strikeout_position = (float) info.strikeout_position * scale;
  out->strikeout_thickness = (float) info.strikeout_thickness * scale;
  out->cap_height = (float) info.cap_height * scale;
  out->x_height = (float) info.x_height * scale;
  return 1;
}

static hb_font_t *px_font(fs_face *face, float px)
{
  if (!face->px_font)
  {
    face->px_font = hb_font_create(face->hb_face);
    hb_ot_font_set_funcs(face->px_font);
  }
  if (face->px_font_size != px)
  {
    int s = (int) lroundf(px * 64.f);
    hb_font_set_scale(face->px_font, s, s);
    face->px_font_size = px;
  }
  return face->px_font;
}

/* Paints a colour glyph with hb-raster into ctx->scratch as top-down premultiplied BGRA. */
static int32_t render_color(fs_face *face, float px, uint32_t glyph, fs_bitmap *out)
{
  fs_ctx *ctx = face->ctx;
  if (!ctx->paint)
  {
    ctx->paint = hb_raster_paint_create_or_fail();
    if (!ctx->paint) return 0;
  }
  if (ctx->paint_image)
  {
    hb_raster_paint_recycle_image(ctx->paint, ctx->paint_image);
    ctx->paint_image = NULL;
  }
  hb_font_t *font = px_font(face, px);
  hb_glyph_extents_t ge;
  if (!hb_font_get_glyph_extents(font, glyph, &ge)) return 0;

  /* Font coordinates are pixels * 64; the scale factor brings them back to pixels. */
  hb_raster_paint_set_scale_factor(ctx->paint, 64.f, 64.f);
  hb_raster_paint_set_transform(ctx->paint, 1.f, 0.f, 0.f, 1.f, 0.f, 0.f);
  if (!hb_raster_paint_set_glyph_extents(ctx->paint, &ge)) return 0;
  hb_raster_paint_set_foreground(ctx->paint, HB_COLOR(0, 0, 0, 255));
  hb_raster_paint_set_palette(ctx->paint, 0);
  if (!hb_raster_paint_glyph_or_fail(ctx->paint, font, glyph)) return 0;
  hb_raster_image_t *img = hb_raster_paint_render(ctx->paint);
  if (!img) return 0;
  ctx->paint_image = img;

  hb_raster_extents_t ext;
  hb_raster_image_get_extents(img, &ext);
  if (ext.width == 0 || ext.height == 0) return 0;
  const uint8_t *src = hb_raster_image_get_buffer(img);
  size_t row = (size_t) ext.width * 4;
  if (!ensure_scratch(ctx, row * ext.height)) return 0;
  /* hb-raster images are Y-up (row 0 is the bottom, at y_origin): flip to top-down. */
  for (unsigned y = 0; y < ext.height; y++)
    memcpy(ctx->scratch + (size_t) y * row, src + (size_t) (ext.height - 1 - y) * ext.stride, row);

  out->width = (int32_t) ext.width;
  out->height = (int32_t) ext.height;
  out->pitch = (int32_t) row;
  out->left = ext.x_origin;
  out->top = ext.y_origin + (int32_t) ext.height;
  out->format = FS_FORMAT_BGRA_PREMUL;
  out->advance = (float) hb_font_get_glyph_h_advance(font, glyph) / 64.f;
  out->buffer = ctx->scratch;
  return 1;
}

/* Renders one glyph at an exact pixel size. Returns 1 with a bitmap (possibly 0x0 for blank glyphs),
 * 0 on failure. The bitmap buffer stays valid until the next render on the same context. */
FS_API int32_t fs_render(fs_face *face, float px, uint32_t glyph, int32_t flags, fs_bitmap *out)
{
  if (!face || !out || px <= 0.f) return 0;
  memset(out, 0, sizeof(*out));

  if ((flags & FS_RENDER_COLOR) && fs_face_glyph_is_color(face, glyph))
  {
    if (render_color(face, px, glyph, out)) return 1;
    /* fall through to the outline */
  }

  if (!set_ft_size(face, px)) return 0;
  int32_t load = FT_LOAD_DEFAULT | FT_LOAD_NO_BITMAP;
  if (!FT_IS_SCALABLE(face->ft)) load = FT_LOAD_DEFAULT;
  if (flags & FS_RENDER_NO_HINTING) load |= FT_LOAD_NO_HINTING;
  else if (flags & FS_RENDER_HINT_NORMAL) load |= FT_LOAD_TARGET_NORMAL;
  else load |= FT_LOAD_TARGET_LIGHT;
  if (FT_Load_Glyph(face->ft, glyph, load)) return 0;

  FT_GlyphSlot slot = face->ft->glyph;
  out->advance = (float) slot->advance.x / 64.f;
  if (slot->format == FT_GLYPH_FORMAT_OUTLINE)
  {
    if (flags & FS_RENDER_BOLD)
    {
      /* Same strength FT_GlyphSlot_Embolden uses: 1/24 em, horizontally only so the glyph keeps its height. */
      FT_Pos strength = FT_MulFix(face->ft->units_per_EM, face->ft->size->metrics.y_scale) / 24;
      FT_Outline_EmboldenXY(&slot->outline, strength, 0);
    }
    if (flags & FS_RENDER_ITALIC)
    {
      FT_Matrix shear = { 0x10000L, 0x0366AL, 0, 0x10000L }; /* ~12 degrees, as FT_GlyphSlot_Oblique */
      FT_Outline_Transform(&slot->outline, &shear);
    }
    FT_Render_Mode mode = (flags & FS_RENDER_HINT_NORMAL) ? FT_RENDER_MODE_NORMAL : FT_RENDER_MODE_LIGHT;
    if (FT_Render_Glyph(slot, mode)) return 0;
  }
  else if (slot->format != FT_GLYPH_FORMAT_BITMAP)
  {
    if (FT_Render_Glyph(slot, FT_RENDER_MODE_NORMAL)) return 0;
  }

  FT_Bitmap *bm = &slot->bitmap;
  int32_t w = (int32_t) bm->width, h = (int32_t) bm->rows;
  out->width = w;
  out->height = h;
  out->left = slot->bitmap_left;
  out->top = slot->bitmap_top;
  out->format = FS_FORMAT_A8;
  out->pitch = w;
  if (w == 0 || h == 0) { out->buffer = NULL; return 1; }

  fs_ctx *ctx = face->ctx;
  if (bm->pixel_mode == FT_PIXEL_MODE_BGRA)
  {
    out->format = FS_FORMAT_BGRA_PREMUL;
    out->pitch = w * 4;
  }
  if (!ensure_scratch(ctx, (size_t) out->pitch * h)) return 0;

  for (int32_t y = 0; y < h; y++)
  {
    const uint8_t *src = bm->pitch >= 0
      ? bm->buffer + (size_t) y * (size_t) bm->pitch
      : bm->buffer + (size_t) (h - 1 - y) * (size_t) (-bm->pitch);
    uint8_t *dst = ctx->scratch + (size_t) y * out->pitch;
    switch (bm->pixel_mode)
    {
      case FT_PIXEL_MODE_GRAY:
        if (bm->num_grays == 256) memcpy(dst, src, (size_t) w);
        else for (int32_t x = 0; x < w; x++) dst[x] = (uint8_t) (src[x] * 255 / (bm->num_grays - 1));
        break;
      case FT_PIXEL_MODE_MONO:
        for (int32_t x = 0; x < w; x++) dst[x] = (src[x >> 3] & (0x80 >> (x & 7))) ? 255 : 0;
        break;
      case FT_PIXEL_MODE_BGRA:
        memcpy(dst, src, (size_t) w * 4);
        break;
      default:
        memset(dst, 0, (size_t) out->pitch);
        break;
    }
  }
  out->buffer = ctx->scratch;
  return 1;
}

/* ---------------------------------------------------------------------------------------------
 * Shaping
 * ------------------------------------------------------------------------------------------- */

/* Shapes `count` codepoints as one run (one style, one face). Clusters are codepoint indices.
 * Returns the glyph count written (at most cap), or -needed if cap is too small. */
FS_API int32_t fs_shape(fs_face *face, float px, const uint32_t *text, int32_t count, int32_t flags,
                        fs_glyph_pos *out, int32_t cap)
{
  if (!face || !text || count <= 0) return 0;
  hb_buffer_t *buf = face->ctx->buffer;
  hb_buffer_clear_contents(buf);
  hb_buffer_add_codepoints(buf, text, count, 0, count);
  hb_buffer_set_direction(buf, HB_DIRECTION_LTR);
  hb_buffer_guess_segment_properties(buf);
  hb_buffer_set_direction(buf, HB_DIRECTION_LTR); /* terminals are cell-ordered LTR */

  hb_feature_t feats[3];
  unsigned nfeats = 0;
  if (flags & FS_SHAPE_NO_LIGATURES)
  {
    feats[nfeats++] = (hb_feature_t) { HB_TAG('l','i','g','a'), 0, 0, (unsigned) -1 };
    feats[nfeats++] = (hb_feature_t) { HB_TAG('c','l','i','g'), 0, 0, (unsigned) -1 };
    feats[nfeats++] = (hb_feature_t) { HB_TAG('c','a','l','t'), 0, 0, (unsigned) -1 };
  }
  hb_shape(face->unit_font, buf, feats, nfeats);

  unsigned n = 0;
  hb_glyph_info_t *info = hb_buffer_get_glyph_infos(buf, &n);
  hb_glyph_position_t *pos = hb_buffer_get_glyph_positions(buf, NULL);
  if ((int32_t) n > cap) return -(int32_t) n;
  float s = px / (float) hb_face_get_upem(face->hb_face);
  for (unsigned i = 0; i < n; i++)
  {
    out[i].glyph = info[i].codepoint;
    out[i].cluster = info[i].cluster;
    out[i].x_advance = (float) pos[i].x_advance * s;
    out[i].x_offset = (float) pos[i].x_offset * s;
    out[i].y_offset = (float) pos[i].y_offset * s;
  }
  return (int32_t) n;
}

/* ---------------------------------------------------------------------------------------------
 * hb-gpu (Slug) encoding for vector rendering in the 3D scene
 * ------------------------------------------------------------------------------------------- */

FS_API fs_gpu *fs_gpu_create(void)
{
  fs_gpu *g = (fs_gpu *) calloc(1, sizeof(fs_gpu));
  if (!g) return NULL;
  g->draw = hb_gpu_draw_create_or_fail();
  g->paint = hb_gpu_paint_create_or_fail();
  if (!g->draw || !g->paint)
  {
    if (g->draw) hb_gpu_draw_destroy(g->draw);
    if (g->paint) hb_gpu_paint_destroy(g->paint);
    free(g);
    return NULL;
  }
  return g;
}

static void gpu_release_last(fs_gpu *g)
{
  if (!g->last) return;
  if (g->last_is_paint) hb_gpu_paint_recycle_blob(g->paint, g->last);
  else hb_gpu_draw_recycle_blob(g->draw, g->last);
  g->last = NULL;
}

FS_API void fs_gpu_destroy(fs_gpu *g)
{
  if (!g) return;
  gpu_release_last(g);
  hb_gpu_draw_destroy(g->draw);
  hb_gpu_paint_destroy(g->paint);
  free(g);
}

static int32_t gpu_finish(fs_gpu *g, hb_blob_t *blob, int is_paint, const hb_glyph_extents_t *ext, fs_gpu_blob *out)
{
  memset(out, 0, sizeof(*out));
  if (!blob) return -1;
  g->last = blob;
  g->last_is_paint = is_paint;
  unsigned len = 0;
  const char *data = hb_blob_get_data(blob, &len);
  out->x_bearing = (float) ext->x_bearing;
  out->y_bearing = (float) ext->y_bearing;
  out->width = (float) ext->width;
  out->height = (float) ext->height;
  if (len == 0) { out->empty = 1; return 0; }
  out->data = (const uint8_t *) data;
  out->length = (int32_t) len;
  return 1;
}

static hb_font_t *styled_unit_font(fs_face *face, int32_t style /* bit0 bold, bit1 italic */)
{
  style &= 3;
  if (style == 0) return face->unit_font;
  if (!face->synth_font[style])
  {
    hb_font_t *f = hb_font_create_sub_font(face->unit_font);
    if (style & 1) hb_font_set_synthetic_bold(f, 0.03f, 0.f, 1); /* in place: advances unchanged */
    if (style & 2) hb_font_set_synthetic_slant(f, 0.2126f);
    face->synth_font[style] = f;
  }
  return face->synth_font[style];
}

/* Encodes a glyph's outline (paint = 0) or its colour paint graph (paint = 1) in font units.
 * style: bit0 synthetic bold, bit1 synthetic italic (outlines only). Returns 1 ok, 0 empty (no
 * ink), -1 failure. The blob data stays valid until the next encode on this fs_gpu. */
FS_API int32_t fs_gpu_encode_glyph(fs_gpu *g, fs_face *face, uint32_t glyph, int32_t paint, int32_t style, fs_gpu_blob *out)
{
  if (!g || !face || !out) return -1;
  gpu_release_last(g);
  hb_glyph_extents_t ext = {0, 0, 0, 0};
  if (paint)
  {
    hb_font_get_glyph_extents(face->unit_font, glyph, &ext);
    hb_gpu_paint_clear(g->paint);
    if (!hb_gpu_paint_glyph_or_fail(g->paint, face->unit_font, glyph)) return -1;
    return gpu_finish(g, hb_gpu_paint_encode(g->paint, &ext), 1, &ext, out);
  }
  hb_font_t *font = styled_unit_font(face, style);
  hb_gpu_draw_clear(g->draw);
  if (!hb_gpu_draw_glyph_or_fail(g->draw, font, glyph))
  {
    memset(out, 0, sizeof(*out));
    out->empty = 1;
    return 0;
  }
  return gpu_finish(g, hb_gpu_draw_encode(g->draw, &ext), 0, &ext, out);
}

/* Free-form paths (sprite glyphs): begin, feed contours in encode units (Y-up), then encode.
 * `units_per_em` is embedded for the shader's pixels-per-em estimate. */
FS_API void fs_gpu_path_begin(fs_gpu *g, int32_t units_per_em)
{
  if (!g) return;
  gpu_release_last(g);
  hb_gpu_draw_clear(g->draw);
  hb_gpu_draw_set_scale(g->draw, units_per_em, units_per_em);
  hb_draw_state_t st = HB_DRAW_STATE_DEFAULT;
  g->st = st;
  g->has_points = 0;
}

static void gpu_bound(fs_gpu *g, float x, float y)
{
  if (!g->has_points) { g->min_x = g->max_x = x; g->min_y = g->max_y = y; g->has_points = 1; return; }
  if (x < g->min_x) g->min_x = x;
  if (x > g->max_x) g->max_x = x;
  if (y < g->min_y) g->min_y = y;
  if (y > g->max_y) g->max_y = y;
}

FS_API void fs_gpu_move_to(fs_gpu *g, float x, float y)
{
  gpu_bound(g, x, y);
  hb_draw_move_to(hb_gpu_draw_get_funcs(g->draw), g->draw, &g->st, x, y);
}

FS_API void fs_gpu_line_to(fs_gpu *g, float x, float y)
{
  gpu_bound(g, x, y);
  hb_draw_line_to(hb_gpu_draw_get_funcs(g->draw), g->draw, &g->st, x, y);
}

FS_API void fs_gpu_quad_to(fs_gpu *g, float cx, float cy, float x, float y)
{
  gpu_bound(g, cx, cy);
  gpu_bound(g, x, y);
  hb_draw_quadratic_to(hb_gpu_draw_get_funcs(g->draw), g->draw, &g->st, cx, cy, x, y);
}

FS_API void fs_gpu_cubic_to(fs_gpu *g, float c1x, float c1y, float c2x, float c2y, float x, float y)
{
  gpu_bound(g, c1x, c1y);
  gpu_bound(g, c2x, c2y);
  gpu_bound(g, x, y);
  hb_draw_cubic_to(hb_gpu_draw_get_funcs(g->draw), g->draw, &g->st, c1x, c1y, c2x, c2y, x, y);
}

FS_API void fs_gpu_close_path(fs_gpu *g)
{
  hb_draw_close_path(hb_gpu_draw_get_funcs(g->draw), g->draw, &g->st);
}

FS_API int32_t fs_gpu_path_encode(fs_gpu *g, fs_gpu_blob *out)
{
  if (!g || !out) return -1;
  hb_glyph_extents_t ext = {0, 0, 0, 0};
  hb_blob_t *blob = hb_gpu_draw_encode(g->draw, &ext);
  if (g->has_points && ext.width == 0 && ext.height == 0)
  {
    ext.x_bearing = (hb_position_t) floorf(g->min_x);
    ext.y_bearing = (hb_position_t) ceilf(g->max_y);
    ext.width = (hb_position_t) ceilf(g->max_x - g->min_x);
    ext.height = -(hb_position_t) ceilf(g->max_y - g->min_y);
  }
  return gpu_finish(g, blob, 0, &ext, out);
}

/* which: 0 shared fragment helpers, 1 draw fragment entry, 2 paint fragment entry, 3 vertex helpers.
 * GLSL. Static strings owned by HarfBuzz. */
FS_API const char *fs_gpu_shader(int32_t which)
{
  switch (which)
  {
    case 0: return hb_gpu_shader_source(HB_GPU_SHADER_STAGE_FRAGMENT, HB_GPU_SHADER_LANG_GLSL);
    case 1: return hb_gpu_draw_shader_source(HB_GPU_SHADER_STAGE_FRAGMENT, HB_GPU_SHADER_LANG_GLSL);
    case 2: return hb_gpu_paint_shader_source(HB_GPU_SHADER_STAGE_FRAGMENT, HB_GPU_SHADER_LANG_GLSL);
    case 3: return hb_gpu_shader_source(HB_GPU_SHADER_STAGE_VERTEX, HB_GPU_SHADER_LANG_GLSL);
    default: return NULL;
  }
}
