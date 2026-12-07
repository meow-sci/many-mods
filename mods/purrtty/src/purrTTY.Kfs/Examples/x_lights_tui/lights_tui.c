/* A light switch you click, on an in-game terminal.

   Draws one big button on the computer's controlling PTY: red OFF while the
   vehicle's lights are off, green ON while any is on. Click it (press and
   release on the button) or press Space or Enter on a focused view to switch
   every light of the vehicle (x_lights_set_all). The state is read back once a
   second, so switching the lights another way (the game's own control, another
   program) turns the button too. The PTY can be shown on several screens and
   windows at once: they all show the same button and any of them can click it.

   Set up, in the game console:
     purr pty new 1 --size 40x12      a terminal for programs, PTY[1]
     purr pty open 1                  show it in a window (or purr pty attach 1
                                      <screen panel>, or Create In-Game Terminal
                                      with Source PTY[1])
     purr kfs tty 1                   PTY[1] is this vehicle's stdin/stdout
     kfs load x_lights_tui/lights_tui.c --vehicle
     kfs start

   Without a controlling PTY the program logs that once and waits for one.
   kfs stop leaves the last picture on the views, with a "no program" badge. */
#include <kfs.h>
#include <purrtty.h>
#include <purrtui.h>

#pragma kfs tick_hz 20
#pragma kfs task ui rate_hz=20

#define BTN_W       20u
#define BTN_H       3u
#define MAX_LIGHTS  64u
#define READ_MAX    64u
#define RECHECK     20u        /* re-read the lights every 20 ticks: 1 s */

tui_parser kb;
uint32_t ready;       /* 1 once the screen was set up on the PTY */
uint32_t warned;      /* 1 once the missing PTY was logged */
uint32_t rows;
uint32_t cols;
uint32_t lit;         /* 1 while any light is on */
uint32_t lights;      /* lights with a switch */
uint32_t dirty;       /* 1 when the screen needs repainting */
uint32_t ticks;
uint32_t pressed;     /* 1 while a press on the button waits for its release */
uint32_t top;         /* the button's first row (1-based) */
uint32_t left;        /* the button's first column (1-based) */

/* Reads the lights: how many have a switch, and whether any of them is on. */
void read_lights(void)
{
    uint32_t count = x_light_count();
    uint32_t on = 0u;
    uint32_t switchable = 0u;
    for (uint32_t i = 0u; i < MAX_LIGHTS; i++) {
        if (i >= count) break;
        if (x_light_geti(i, X_LIGHT_PRESENT) == 0u) continue;
        if (x_light_geti(i, X_LIGHT_HAS_SWITCH) == 0u) continue;
        switchable = switchable + 1u;
        if (x_light_geti(i, X_LIGHT_ON) != 0u) on = 1u;
    }
    if (on != lit || switchable != lights) dirty = 1u;
    lit = on;
    lights = switchable;
}

void layout(void)
{
    top = rows > 8u ? (rows - 7u) / 2u + 1u : 1u;
    left = cols > BTN_W ? (cols - BTN_W) / 2u + 1u : 1u;
}

/* Text centred on a row (len bytes of a literal: the caller passes sizeof - 1). */
void centre(uint32_t row, const char *text, uint32_t len)
{
    uint32_t col = cols > len ? (cols - len) / 2u + 1u : 1u;
    tui_goto(1u, row, col);
    (void)x_pty_write(1u, text, len);
}

void paint(void)
{
    tui_lit(1u, "\x1b[0m\x1b[2J");
    tui_sgr(1u, 1u);
    centre(top, "Vehicle lights", 14u);
    tui_sgr(1u, 0u);

    tui_sgr(1u, lit != 0u ? 42u : 41u);
    tui_sgr(1u, lit != 0u ? 30u : 97u);
    for (uint32_t r = 0u; r < BTN_H; r++) {
        tui_goto(1u, top + 2u + r, left);
        if (r == 1u) {
            tui_repeat(1u, 32u, 8u);
            if (lit != 0u) tui_lit(1u, " ON "); else tui_lit(1u, "OFF ");
            tui_repeat(1u, 32u, BTN_W - 12u);
        } else {
            tui_repeat(1u, 32u, BTN_W);
        }
    }
    tui_sgr(1u, 0u);

    tui_sgr(1u, 2u);
    if (lights == 0u) {
        centre(top + 6u, "no lights with a switch", 23u);
    } else {
        centre(top + 6u, "click or press Space", 20u);
    }
    tui_sgr(1u, 0u);
    dirty = 0u;
}

uint32_t on_button(uint32_t row, uint32_t col)
{
    return row >= top + 2u && row < top + 2u + BTN_H && col >= left && col < left + BTN_W ? 1u : 0u;
}

void toggle(void)
{
    lit = lit != 0u ? 0u : 1u;
    x_lights_set_all(lit);
    kfs_logf("lights_tui: switched the lights %u (1 on, 0 off)", lit);
    dirty = 1u;
}

void handle(uint32_t ev)
{
    if (ev == TUI_KEY) {
        if (kb.key == 32u || kb.key == 13u) toggle();
    } else if (ev == TUI_MOUSE_DOWN) {
        pressed = kb.button == 1u ? on_button(kb.row, kb.col) : 0u;
    } else if (ev == TUI_MOUSE_UP) {
        if (pressed != 0u && kb.button == 1u && on_button(kb.row, kb.col) != 0u) toggle();
        pressed = 0u;
    } else if (ev == TUI_RESIZE) {
        rows = kb.rows;
        cols = kb.cols;
        layout();
        dirty = 1u;
    }
}

void setup(void)
{
    /* Alternate screen, hidden cursor, mouse clicks reported as SGR, size reports. */
    if (tui_try_lit(1u, "\x1b[?1049h\x1b[?25l\x1b[?1000h\x1b[?1006h\x1b[?2048h") < 0) {
        if (warned == 0u) {
            kfs_logf("lights_tui: no controlling PTY (purr kfs tty <n> in the game console)");
            warned = 1u;
        }
        return;
    }
    rows = x_pty_geti(1u, X_PTY_ROWS);
    cols = x_pty_geti(1u, X_PTY_COLS);
    layout();
    read_lights();
    ready = 1u;
    dirty = 1u;
}

void ui(void)
{
    ticks = ticks + 1u;
    if (ready == 0u) {
        if (ticks % RECHECK == 1u) setup();
        return;
    }

    uint32_t events = x_pty_poll(0u);
    if ((events & X_POLLHUP) != 0u) {
        ready = 0u;
        return;
    }
    if ((events & X_POLLWINCH) != 0u) {
        rows = x_pty_geti(1u, X_PTY_ROWS);
        cols = x_pty_geti(1u, X_PTY_COLS);
        layout();
        dirty = 1u;
    }
    if ((events & X_POLLIN) != 0u) {
        uint8_t buf[64];
        int32_t n = x_pty_read(0u, buf, READ_MAX);
        for (uint32_t i = 0u; i < READ_MAX; i++) {
            if ((int32_t)i >= n) break;
            handle(tui_feed(&kb, (uint32_t)buf[i]));
        }
        handle(tui_flush(&kb));
    }

    if (ticks % RECHECK == 0u) read_lights();
    if (dirty != 0u) paint();
}
