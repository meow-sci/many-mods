/*
 * Smoke test for a built fontstack library (natives/fontstack/README.md).
 *
 *   smoke <path to libfontstack.dylib|.so|fontstack.dll> <font.ttf> [<colour emoji font> <out.ppm>]
 *
 * Loads the library at run time, the way the managed binding does, and calls a little of each layer:
 * FreeType and HarfBuzz directly (as opaque handles, so this needs none of their headers), hb-gpu, and
 * the fs_* shim with its blittable structs (declared here as the C# binding declares them, which also
 * checks their layout). With a colour font it paints U+1F600 through hb-raster and writes it, composited
 * on white, to a PPM. Exits non-zero on the first failure.
 *
 * Build with the host toolchain, e.g. `zig cc -O1 -o smoke natives/fontstack/smoke/smoke.c` (Linux: add
 * -ldl for glibc < 2.34). .github/workflows/fontstack.yml runs it against the Linux build.
 */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifdef _WIN32
#include <windows.h>
#define OPEN(p) ((void *) LoadLibraryA(p))
#define SYM(h, n) ((void *) GetProcAddress((HMODULE) (h), n))
#else
#include <dlfcn.h>
#define OPEN(p) dlopen(p, RTLD_NOW | RTLD_LOCAL)
#define SYM(h, n) dlsym(h, n)
#endif

/* fs_* value types: keep in sync with shim/fontstack.c. */
typedef struct { float ascender, descender, height, max_advance, cell_advance, underline_position,
  underline_thickness, strikeout_position, strikeout_thickness, cap_height, x_height; } fs_size_metrics;
typedef struct { int32_t width, height, pitch, left, top, format; float advance; int32_t reserved;
  const uint8_t *buffer; } fs_bitmap;
typedef struct { uint32_t glyph, cluster; float x_advance, x_offset, y_offset; } fs_glyph_pos;
typedef struct { const uint8_t *data; int32_t length, empty; float x_bearing, y_bearing, width, height; } fs_gpu_blob;
typedef struct { int32_t x_bearing, y_bearing, width, height; } hb_glyph_extents_t;

static void *lib;
static int failures;

static void *need(const char *name)
{
  void *p = SYM(lib, name);
  if (!p) { fprintf(stderr, "FAIL missing export %s\n", name); exit(1); }
  return p;
}
#define FN(ret, name, args) ret (*name) args = (ret (*) args) need(#name)

static void check(int ok, const char *what)
{
  printf("%s %s\n", ok ? "ok  " : "FAIL", what);
  if (!ok) failures++;
}

static uint8_t *read_file(const char *path, long *len)
{
  FILE *f = fopen(path, "rb");
  if (!f) { fprintf(stderr, "FAIL cannot open %s\n", path); exit(1); }
  fseek(f, 0, SEEK_END);
  *len = ftell(f);
  fseek(f, 0, SEEK_SET);
  uint8_t *data = (uint8_t *) malloc((size_t) *len);
  if (fread(data, 1, (size_t) *len, f) != (size_t) *len) { fprintf(stderr, "FAIL read %s\n", path); exit(1); }
  fclose(f);
  return data;
}

int main(int argc, char **argv)
{
  if (argc < 3) { fprintf(stderr, "usage: smoke <library> <font> [<colour font> <out.ppm>]\n"); return 2; }
  lib = OPEN(argv[1]);
  if (!lib) { fprintf(stderr, "FAIL cannot load %s\n", argv[1]); return 1; }
  long font_len = 0;
  uint8_t *font = read_file(argv[2], &font_len);

  /* --- FreeType and HarfBuzz directly ------------------------------------------------------------ */
  FN(const char *, hb_version_string, (void));
  FN(int, FT_Init_FreeType, (void **));
  FN(void, FT_Library_Version, (void *, int *, int *, int *));
  FN(int, FT_New_Memory_Face, (void *, const uint8_t *, long, long, void **));
  FN(int, FT_Set_Pixel_Sizes, (void *, unsigned, unsigned));
  FN(unsigned, FT_Get_Char_Index, (void *, unsigned long));
  FN(int, FT_Load_Glyph, (void *, unsigned, int32_t));
  FN(void *, hb_ft_font_create_referenced, (void *));
  FN(void *, hb_buffer_create, (void));
  FN(void, hb_buffer_add_utf8, (void *, const char *, int, unsigned, int));
  FN(void, hb_buffer_guess_segment_properties, (void *));
  FN(void, hb_shape, (void *, void *, const void *, unsigned));
  FN(unsigned, hb_buffer_get_length, (void *));
  FN(void *, hb_gpu_draw_create_or_fail, (void));
  FN(void, hb_gpu_draw_glyph, (void *, void *, uint32_t));
  FN(void *, hb_gpu_draw_encode, (void *, hb_glyph_extents_t *));
  FN(unsigned, hb_blob_get_length, (void *));
  FN(const char *, hb_gpu_shader_source, (int, int));

  printf("hb_version_string = %s\n", hb_version_string());
  void *ft = NULL, *face = NULL;
  check(FT_Init_FreeType(&ft) == 0, "FT_Init_FreeType");
  int ma = 0, mi = 0, pa = 0;
  FT_Library_Version(ft, &ma, &mi, &pa);
  printf("FreeType %d.%d.%d\n", ma, mi, pa);
  check(FT_New_Memory_Face(ft, font, font_len, 0, &face) == 0, "FT_New_Memory_Face");
  check(FT_Set_Pixel_Sizes(face, 0, 16) == 0, "FT_Set_Pixel_Sizes 16px");
  unsigned gid_a = FT_Get_Char_Index(face, 'A');
  printf("FT_Get_Char_Index('A') = %u\n", gid_a);
  check(gid_a != 0, "glyph for 'A'");
  check(FT_Load_Glyph(face, gid_a, 1 << 2 /* FT_LOAD_RENDER */) == 0, "FT_Load_Glyph + render");

  void *hbfont = hb_ft_font_create_referenced(face);
  void *buf = hb_buffer_create();
  hb_buffer_add_utf8(buf, "a->b", -1, 0, -1);
  hb_buffer_guess_segment_properties(buf);
  hb_shape(hbfont, buf, NULL, 0);
  printf("hb_shape(\"a->b\") via hb-ft: %u glyphs\n", hb_buffer_get_length(buf));
  check(hb_buffer_get_length(buf) > 0, "hb_shape");

  void *draw = hb_gpu_draw_create_or_fail();
  check(draw != NULL, "hb_gpu_draw_create_or_fail");
  hb_glyph_extents_t ext = {0, 0, 0, 0};
  hb_gpu_draw_glyph(draw, hbfont, gid_a);
  void *blob = hb_gpu_draw_encode(draw, &ext);
  printf("hb_gpu_draw_encode('A'): %u bytes, extents %d,%d %dx%d\n", hb_blob_get_length(blob),
         ext.x_bearing, ext.y_bearing, ext.width, ext.height);
  check(hb_blob_get_length(blob) > 0, "hb_gpu_draw_encode");
  const char *frag = hb_gpu_shader_source(1 /* FRAGMENT */, 1 /* GLSL */);
  printf("hb_gpu_shader_source(FRAGMENT, GLSL): %zu chars\n", frag ? strlen(frag) : 0);
  check(frag && strlen(frag) > 0, "hb_gpu_shader_source");

  /* --- The fs_* shim ----------------------------------------------------------------------------- */
  FN(const char *, fs_version, (void));
  FN(int32_t, fs_freetype_version, (void));
  FN(void *, fs_ctx_create, (void));
  FN(void, fs_ctx_destroy, (void *));
  FN(void *, fs_face_open, (void *, const uint8_t *, int32_t, int32_t));
  FN(void, fs_face_close, (void *));
  FN(uint32_t, fs_face_glyph, (void *, uint32_t));
  FN(int32_t, fs_size_metrics_get, (void *, float, int32_t, fs_size_metrics *));
  FN(int32_t, fs_render, (void *, float, uint32_t, int32_t, fs_bitmap *));
  FN(int32_t, fs_shape, (void *, float, const uint32_t *, int32_t, int32_t, fs_glyph_pos *, int32_t));
  FN(void *, fs_gpu_create, (void));
  FN(void, fs_gpu_destroy, (void *));
  FN(int32_t, fs_gpu_encode_glyph, (void *, void *, uint32_t, int32_t, int32_t, fs_gpu_blob *));
  FN(const char *, fs_gpu_shader, (int32_t));

  printf("fs_version = %s, fs_freetype_version = %d\n", fs_version(), fs_freetype_version());
  void *ctx = fs_ctx_create();
  check(ctx != NULL, "fs_ctx_create");
  void *fface = fs_face_open(ctx, font, (int32_t) font_len, 0);
  check(fface != NULL, "fs_face_open");
  if (!fface) return 1;

  fs_size_metrics m;
  check(fs_size_metrics_get(fface, 16.f, 0, &m) == 1, "fs_size_metrics_get 16px");
  printf("  ascender %.2f descender %.2f height %.2f cell_advance %.2f underline %.2f/%.2f\n",
         m.ascender, m.descender, m.height, m.cell_advance, m.underline_position, m.underline_thickness);

  fs_bitmap bm;
  uint32_t ga = fs_face_glyph(fface, 'A');
  check(fs_render(fface, 16.f, ga, 0, &bm) == 1 && bm.width > 0 && bm.height > 0 && bm.buffer, "fs_render 'A' 16px");
  printf("  'A' glyph %u: %dx%d left %d top %d pitch %d format %d advance %.2f\n",
         ga, bm.width, bm.height, bm.left, bm.top, bm.pitch, bm.format, bm.advance);
  for (int y = 0; y < bm.height; y++)
  {
    printf("    ");
    for (int x = 0; x < bm.width; x++) putchar(" .:-=+*#%@"[bm.buffer[y * bm.pitch + x] * 9 / 255]);
    putchar('\n');
  }

  uint32_t text[] = { 'a', '-', '>', 'b' };
  fs_glyph_pos pos[16];
  int32_t n = fs_shape(fface, 16.f, text, 4, 0, pos, 16);
  printf("fs_shape(\"a->b\"): %d glyphs:", n);
  for (int32_t i = 0; i < n; i++) printf(" [g%u c%u adv %.2f]", pos[i].glyph, pos[i].cluster, pos[i].x_advance);
  printf("\n");
  check(n > 0, "fs_shape");

  void *gpu = fs_gpu_create();
  check(gpu != NULL, "fs_gpu_create");
  fs_gpu_blob gb;
  int32_t r = fs_gpu_encode_glyph(gpu, fface, ga, 0, 0, &gb);
  printf("fs_gpu_encode_glyph('A'): %d, %d bytes, bearing %.0f,%.0f size %.0fx%.0f\n",
         r, gb.length, gb.x_bearing, gb.y_bearing, gb.width, gb.height);
  check(r == 1 && gb.length > 0, "fs_gpu_encode_glyph");
  const char *s0 = fs_gpu_shader(0);
  printf("fs_gpu_shader(0): %zu chars\n", s0 ? strlen(s0) : 0);
  check(s0 && strlen(s0) > 0, "fs_gpu_shader(0)");

  /* --- Colour glyph through hb-raster ------------------------------------------------------------ */
  if (argc >= 5)
  {
    long clen = 0;
    uint8_t *cfont = read_file(argv[3], &clen);
    void *cface = fs_face_open(ctx, cfont, (int32_t) clen, 0);
    check(cface != NULL, "fs_face_open colour font");
    uint32_t g = cface ? fs_face_glyph(cface, 0x1F600) : 0;
    fs_bitmap cb;
    int ok = g && fs_render(cface, 64.f, g, 16 /* FS_RENDER_COLOR */, &cb) == 1;
    check(ok && cb.format == 1 && cb.width > 0, "fs_render U+1F600 colour 64px");
    if (ok)
    {
      printf("  U+1F600 glyph %u: %dx%d left %d top %d format %d advance %.2f\n",
             g, cb.width, cb.height, cb.left, cb.top, cb.format, cb.advance);
      FILE *f = fopen(argv[4], "wb");
      fprintf(f, "P6\n%d %d\n255\n", cb.width, cb.height);
      for (int y = 0; y < cb.height; y++)
        for (int x = 0; x < cb.width; x++)
        {
          const uint8_t *p = cb.buffer + y * cb.pitch + x * 4; /* premultiplied BGRA, over white */
          uint8_t rgb[3] = { (uint8_t) (p[2] + 255 - p[3]), (uint8_t) (p[1] + 255 - p[3]), (uint8_t) (p[0] + 255 - p[3]) };
          fwrite(rgb, 1, 3, f);
        }
      fclose(f);
      printf("  wrote %s\n", argv[4]);
    }
    if (cface) fs_face_close(cface);
    free(cfont);
  }

  fs_gpu_destroy(gpu);
  fs_face_close(fface);
  fs_ctx_destroy(ctx);
  if (failures) printf("%d FAILED\n", failures); else printf("all ok\n");
  return failures ? 1 : 0;
}
