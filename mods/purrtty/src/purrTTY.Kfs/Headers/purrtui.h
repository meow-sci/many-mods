#pragma once
/* <purrtui.h> - small terminal-UI helpers for kFS programs on an in-game PTY.
   Shipped by the purrTTY mod next to <purrtty.h>; plain kC, no services of its own.

   One file of a project includes it as is and gets the definitions. In a project of
   several .c files, every other file that includes it defines PURRTUI_DECLARE_ONLY
   first (#define PURRTUI_DECLARE_ONLY), or the helpers are defined twice.

   Output (nothing returned: a PTY that went away shows in x_pty_poll as X_POLLHUP):
   tui_lit(fd, "text") writes a string literal (its length is taken from the literal, so
   the terminating NUL is never sent; tui_try_lit is the same but returns x_pty_write's
   result); tui_u32 writes a number; tui_goto moves the cursor (1-based row and column);
   tui_sgr sets a graphic rendition (0 reset, 1 bold, 2 dim, 7 inverse, 30-37 / 90-97
   foreground, 40-47 / 100-107 background); tui_repeat writes one byte n times; tui_str
   a NUL-terminated string of at most 255 bytes.

   Input: feed every byte read from stdin to tui_feed. It returns TUI_NONE while a
   sequence is incomplete, else the event it completed, with its details in the parser:
     TUI_KEY         p.key: the byte (13 Enter, 32 Space, 27 Escape...) or TUI_K_UP...;
                     p.mods: TUI_MOD_ALT for ESC + key, else the xterm modifier bits
     TUI_MOUSE_DOWN  p.button 1 left, 2 middle, 3 right, 4/5 wheel up/down; p.row, p.col
     TUI_MOUSE_UP    (1-based cells, SGR mouse mode 1006)
     TUI_MOUSE_MOVE  p.button 0 when no button is held (mode 1003), else the held one
     TUI_RESIZE      p.rows, p.cols (in-band resize reports, mode 2048)
     TUI_VIEW        p.view: the view tag the next input comes from (mode 7700)
     TUI_FOCUS       p.focused 1 or 0 (focus events, mode 1004)
   A lone Escape cannot be told from the start of a sequence until the next byte: call
   tui_flush after the bytes of one read; it returns TUI_KEY (p.key 27) for a pending
   Escape, else TUI_NONE.

   Turn the modes on by writing them, for example
     tui_lit(1u, "\x1b[?1049h\x1b[?25l\x1b[?1000h\x1b[?1006h\x1b[?2048h");
   (alternate screen, hidden cursor, mouse clicks, SGR mouse, resize reports). */
#include <purrtty.h>

#define TUI_NONE        0u
#define TUI_KEY         1u
#define TUI_MOUSE_DOWN  2u
#define TUI_MOUSE_UP    3u
#define TUI_MOUSE_MOVE  4u
#define TUI_RESIZE      5u
#define TUI_VIEW        6u
#define TUI_FOCUS       7u

#define TUI_K_UP        0x101u
#define TUI_K_DOWN      0x102u
#define TUI_K_RIGHT     0x103u
#define TUI_K_LEFT      0x104u
#define TUI_K_HOME      0x105u
#define TUI_K_END       0x106u
#define TUI_K_INSERT    0x107u
#define TUI_K_DELETE    0x108u
#define TUI_K_PAGE_UP   0x109u
#define TUI_K_PAGE_DOWN 0x10Au

#define TUI_MOD_SHIFT   1u
#define TUI_MOD_ALT     2u
#define TUI_MOD_CTRL    4u

#define TUI_S_GROUND  0u
#define TUI_S_ESC     1u
#define TUI_S_CSI     2u
#define TUI_S_SS3     3u
#define TUI_S_APC     4u
#define TUI_S_APC_ESC 5u
#define TUI_PARAMS    6u
#define TUI_APC_MAX   24u

/* Writes a string literal: tui_lit(1u, "\x1b[2J"). */
#define tui_lit(fd, s) ((void)x_pty_write((fd), (s), (uint32_t)sizeof(s) - 1u))
/* The same, returning x_pty_write's result (bytes written, or -X_ENOTTY...). */
#define tui_try_lit(fd, s) x_pty_write((fd), (s), (uint32_t)sizeof(s) - 1u)

typedef struct {
    uint32_t state;
    uint32_t params[6];
    uint32_t count;       /* parameters started (0: none yet) */
    uint32_t marker;      /* '<', '?' or '=' after the CSI, else 0 */
    uint32_t apc_len;
    uint8_t  apc[24];
    uint32_t key;
    uint32_t mods;
    uint32_t button;
    uint32_t row;
    uint32_t col;
    uint32_t rows;
    uint32_t cols;
    uint32_t view;
    uint32_t focused;
} tui_parser;

void tui_init(tui_parser *p);
void tui_u32(uint32_t fd, uint32_t v);
void tui_goto(uint32_t fd, uint32_t row, uint32_t col);
void tui_sgr(uint32_t fd, uint32_t code);
void tui_repeat(uint32_t fd, uint32_t b, uint32_t n);
void tui_str(uint32_t fd, const char *s);
uint32_t tui_feed(tui_parser *p, uint32_t b);
uint32_t tui_flush(tui_parser *p);

#ifndef PURRTUI_DECLARE_ONLY

/* Resets a parser (a global one starts zeroed: no call needed). */
void tui_init(tui_parser *p)
{
    p->state = TUI_S_GROUND;
    p->count = 0u;
    p->marker = 0u;
    p->apc_len = 0u;
}

/* Writes v in decimal into out[at..]; returns the index after it. */
uint32_t tui__digits(uint8_t *out, uint32_t at, uint32_t v)
{
    uint8_t rev[10];
    uint32_t n = 0u;
    for (uint32_t i = 0u; i < 10u; i++) {
        rev[i] = (uint8_t)(48u + v % 10u);
        v = v / 10u;
        n = i + 1u;
        if (v == 0u) break;
    }
    for (uint32_t j = 0u; j < 10u; j++) {
        if (j >= n) break;
        out[at + j] = rev[n - 1u - j];
    }
    return at + n;
}

/* Writes v in decimal. */
void tui_u32(uint32_t fd, uint32_t v)
{
    uint8_t buf[12];
    uint32_t n = tui__digits(buf, 0u, v);
    (void)x_pty_write(fd, buf, n);
}

/* Moves the cursor to row, col (1-based). */
void tui_goto(uint32_t fd, uint32_t row, uint32_t col)
{
    uint8_t buf[28];
    buf[0] = 27u;
    buf[1] = 91u;
    uint32_t n = tui__digits(buf, 2u, row);
    buf[n] = 59u;
    n = tui__digits(buf, n + 1u, col);
    buf[n] = 72u;
    (void)x_pty_write(fd, buf, n + 1u);
}

/* Sets one graphic rendition: ESC [ code m. */
void tui_sgr(uint32_t fd, uint32_t code)
{
    uint8_t buf[16];
    buf[0] = 27u;
    buf[1] = 91u;
    uint32_t n = tui__digits(buf, 2u, code);
    buf[n] = 109u;
    (void)x_pty_write(fd, buf, n + 1u);
}

/* Writes byte b n times (at most 128). */
void tui_repeat(uint32_t fd, uint32_t b, uint32_t n)
{
    uint8_t buf[128];
    if (n > 128u) n = 128u;
    for (uint32_t i = 0u; i < 128u; i++) {
        if (i >= n) break;
        buf[i] = (uint8_t)b;
    }
    (void)x_pty_write(fd, buf, n);
}

/* Writes a NUL-terminated string (at most 255 bytes of it). */
void tui_str(uint32_t fd, const char *s)
{
    uint32_t n = 0u;
    for (uint32_t i = 0u; i < 255u; i++) {
        if (s[i] == 0) break;
        n = i + 1u;
    }
    (void)x_pty_write(fd, s, n);
}

/* The key of a CSI or SS3 final byte (with its first parameter for "~" keys), or 0. */
uint32_t tui__key(uint32_t final, uint32_t first)
{
    switch (final) {
    case 65u: return TUI_K_UP;
    case 66u: return TUI_K_DOWN;
    case 67u: return TUI_K_RIGHT;
    case 68u: return TUI_K_LEFT;
    case 72u: return TUI_K_HOME;
    case 70u: return TUI_K_END;
    case 126u:
        switch (first) {
        case 1u: return TUI_K_HOME;
        case 2u: return TUI_K_INSERT;
        case 3u: return TUI_K_DELETE;
        case 4u: return TUI_K_END;
        case 5u: return TUI_K_PAGE_UP;
        case 6u: return TUI_K_PAGE_DOWN;
        case 7u: return TUI_K_HOME;
        case 8u: return TUI_K_END;
        default: return 0u;
        }
    default: return 0u;
    }
}

uint32_t tui__csi(tui_parser *p, uint32_t final)
{
    if (p->marker == 60u && (final == 77u || final == 109u) && p->count >= 3u) {
        uint32_t cb = p->params[0];
        p->col = p->params[1];
        p->row = p->params[2];
        p->mods = (cb >> 2u) & 7u;
        if ((cb & 64u) != 0u) {
            p->button = 4u + (cb & 1u);
            return final == 77u ? TUI_MOUSE_DOWN : TUI_NONE;
        }
        if (final == 109u) {
            p->button = (cb & 3u) + 1u;
            return TUI_MOUSE_UP;
        }
        if ((cb & 32u) != 0u) {
            p->button = (cb & 3u) == 3u ? 0u : (cb & 3u) + 1u;
            return TUI_MOUSE_MOVE;
        }
        p->button = (cb & 3u) + 1u;
        return TUI_MOUSE_DOWN;
    }
    if (p->marker != 0u) return TUI_NONE;
    if (final == 116u && p->params[0] == 48u && p->count >= 3u) {
        p->rows = p->params[1];
        p->cols = p->params[2];
        return TUI_RESIZE;
    }
    if (final == 73u || final == 79u) {
        p->focused = final == 73u ? 1u : 0u;
        return TUI_FOCUS;
    }
    uint32_t key = tui__key(final, p->params[0]);
    if (key == 0u) return TUI_NONE;
    p->key = key;
    p->mods = p->count >= 2u && p->params[1] > 1u ? p->params[1] - 1u : 0u;
    return TUI_KEY;
}

/* The APC "purr;view=N" the PTY puts before input from another view. */
uint32_t tui__apc(tui_parser *p)
{
    const char *prefix = "purr;view=";
    if (p->apc_len <= 10u) return TUI_NONE;
    for (uint32_t i = 0u; i < 10u; i++) {
        if ((uint32_t)p->apc[i] != (uint32_t)(uint8_t)prefix[i]) return TUI_NONE;
    }
    uint32_t v = 0u;
    for (uint32_t j = 10u; j < 24u; j++) {
        if (j >= p->apc_len) break;
        uint32_t d = (uint32_t)p->apc[j];
        if (d < 48u || d > 57u) return TUI_NONE;
        v = v * 10u + (d - 48u);
    }
    p->view = v;
    return TUI_VIEW;
}

/* Feeds one input byte; returns the event it completed, or TUI_NONE. */
uint32_t tui_feed(tui_parser *p, uint32_t b)
{
    b = b & 255u;
    switch (p->state) {
    case TUI_S_ESC:
        if (b == 91u) {
            p->state = TUI_S_CSI;
            p->count = 0u;
            p->marker = 0u;
            for (uint32_t i = 0u; i < TUI_PARAMS; i++) p->params[i] = 0u;
            return TUI_NONE;
        }
        if (b == 79u) { p->state = TUI_S_SS3; return TUI_NONE; }
        if (b == 95u) { p->state = TUI_S_APC; p->apc_len = 0u; return TUI_NONE; }
        p->state = TUI_S_GROUND;
        p->key = b;
        p->mods = TUI_MOD_ALT;
        return TUI_KEY;
    case TUI_S_SS3:
        p->state = TUI_S_GROUND;
        p->key = tui__key(b, 0u);
        p->mods = 0u;
        return p->key != 0u ? TUI_KEY : TUI_NONE;
    case TUI_S_CSI:
        if (b >= 48u && b <= 57u) {
            if (p->count == 0u) p->count = 1u;
            uint32_t at = p->count - 1u;
            p->params[at] = p->params[at] * 10u + (b - 48u);
            return TUI_NONE;
        }
        if (b == 59u) {
            if (p->count == 0u) p->count = 1u;
            if (p->count < TUI_PARAMS) p->count = p->count + 1u;
            return TUI_NONE;
        }
        if (b == 60u || b == 61u || b == 62u || b == 63u) { p->marker = b; return TUI_NONE; }
        if (b >= 64u && b <= 126u) { p->state = TUI_S_GROUND; return tui__csi(p, b); }
        if (b == 27u) { p->state = TUI_S_ESC; return TUI_NONE; }
        return TUI_NONE;
    case TUI_S_APC:
        if (b == 27u) { p->state = TUI_S_APC_ESC; return TUI_NONE; }
        if (b == 7u) { p->state = TUI_S_GROUND; return tui__apc(p); }
        if (p->apc_len < TUI_APC_MAX) {
            p->apc[p->apc_len] = (uint8_t)b;
            p->apc_len = p->apc_len + 1u;
        }
        return TUI_NONE;
    case TUI_S_APC_ESC:
        p->state = TUI_S_GROUND;
        return b == 92u ? tui__apc(p) : TUI_NONE;
    default:
        if (b == 27u) { p->state = TUI_S_ESC; return TUI_NONE; }
        p->key = b;
        p->mods = 0u;
        return TUI_KEY;
    }
}

/* After the bytes of one read: a pending lone Escape becomes TUI_KEY 27. */
uint32_t tui_flush(tui_parser *p)
{
    if (p->state != TUI_S_ESC) return TUI_NONE;
    p->state = TUI_S_GROUND;
    p->key = 27u;
    p->mods = 0u;
    return TUI_KEY;
}

#endif /* PURRTUI_DECLARE_ONLY */
