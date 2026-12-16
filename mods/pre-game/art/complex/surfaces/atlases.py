"""The shared atlases of the launch complex, drawn cell by cell (materials.CELLS): Props, Screens, Signs, Foliage.

    blender --background --factory-startup --python surfaces/atlases.py -- [Props Screens Signs Foliage] [--out DIR]
            [--scale 0.5]

Every cell is a function of a Cell context: `c.col` is a draw.Canvas for the colour (sRGB, alpha = coverage for the
Foliage cut-outs), and `c.h`, `c.rough`, `c.metal`, `c.glow` are Canvases whose red channel is height (m, scaled by
HSCALE), roughness, metal and glow (0..1, multiplies the colour into the Emissive map). Each cell is drawn GUTTER px larger
on every side and pasted gutter first, then all cores on top, so mips bleed only into a cell's own content.

Material cells (metres set) are drawn at their real density: c.ppm pixels per metre. Picture cells fill their rect.
Emissive alpha follows the cell's glow ('always' 1, 'night' 0); the Signs and Screens glow always.

Nothing here comes from a photograph, a real logo or a real person: the emblem, names and pictures are our own.
"""
import argparse
import math
import sys
from pathlib import Path

import bpy  # noqa: F401  (text needs Blender)
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import common as C  # noqa: E402
import draw  # noqa: E402
from common import materials  # noqa: E402

G = materials.GUTTER
HSCALE = .01          # height canvases: red 1.0 = 1 cm

NAVY, CYAN, AMBER, GREEN, RED, WHITE = '#0e2238', '#5fd3ff', '#ffb53d', '#57e08a', '#ff5a4a', '#e8f1f8'
SCREEN_BG, PANEL = '#07111c', '#0f2236'


class Cell:
    def __init__(self, atlas, name, w, h, scale=1.0):
        self.atlas, self.name = atlas, name
        self.cell = materials.CELLS[atlas][name]
        self.w, self.h = w + 2 * G, h + 2 * G          # the canvas, gutter included
        self.x0, self.y0 = G, G                        # the core starts here
        self.cw, self.ch = w, h
        self.scale = scale
        self.ppm = w / self.cell.metres if self.cell.metres else None
        self.col = draw.Canvas(self.w, self.h, '#808080')
        self.hgt = draw.Canvas(self.w, self.h, (.5, .5, .5, 1))
        self.rough = draw.Canvas(self.w, self.h, (.6, .6, .6, 1))
        self.metal = draw.Canvas(self.w, self.h, (0, 0, 0, 1))
        self.glow = draw.Canvas(self.w, self.h, (0, 0, 0, 1))
        self.u, self.v = np.meshgrid((np.arange(self.w) + .5) / self.w, (np.arange(self.h) + .5)[::-1] / self.h)
        self.seed = sum(ord(ch) * (i + 1) for i, ch in enumerate(name))

    # sizes in the core's own units: fraction of the core width / height -> canvas pixels
    def X(self, f):
        return self.x0 + f * self.cw

    def Y(self, f):
        return self.y0 + f * self.ch

    def S(self, f):
        return f * min(self.cw, self.ch)

    def noise(self, size_px, octaves=4, seed=0):
        """Non-tiling fractal noise over the canvas, features of about size_px."""
        n = max(self.w, self.h) / size_px
        return C.fbm(self.u * self.w / max(self.w, self.h), self.v * self.h / max(self.w, self.h), n, octaves,
                     self.seed + seed)

    def grain(self, seed=0, blur=0):
        r = np.random.default_rng(self.seed + seed).random((self.h, self.w)).astype(np.float32)
        return C.blur(r, blur, wrap=False) if blur else r

    def paint_map(self, canvas, value, mask=None):
        """Set a scalar map (array or float) over the cell, through an optional mask."""
        a = np.broadcast_to(np.asarray(value, np.float32), (self.h, self.w))
        m = np.ones((self.h, self.w), np.float32) if mask is None else mask
        canvas.img[..., 0] = canvas.img[..., 0] * (1 - m) + a * m

    def tone(self, colour, amount, noise):
        self.col.img[..., :3] = C.tint(self.col.img[..., :3], noise, amount)


# -- generic material cells ------------------------------------------------------------------------------------------------------------
def surface(c, colour, rough, metal=0., mottle=.05, grain=.03, bump=.0002):
    c.col.fill(colour)
    c.tone(colour, mottle, c.noise(c.w / 3, 4))
    c.tone(colour, grain, c.grain(1, 1))
    c.paint_map(c.rough, rough + (c.noise(c.w / 6, 3, 2) - .5) * .08)
    c.paint_map(c.metal, metal)
    c.paint_map(c.hgt, .5 + (c.grain(3, 1) - .5) * bump / HSCALE)


def wood(c, colour, dark, ring_px=None, rough=.5):
    surface(c, colour, rough, mottle=.06)
    ring_px = ring_px or c.ppm * .012
    warp = c.noise(c.w / 2, 3, 5)
    rings = np.sin((c.v * c.h / ring_px + warp * 6 + c.noise(c.w / 8, 3, 6) * 2) * math.tau) * .5 + .5
    fibre = C.fbm(c.u * 1, c.v * 1, (max(1, int(c.w / 3)), max(1, int(c.h / 120))), 3, c.seed)
    c.col.img[..., :3] = C.mix(c.col.img[..., :3], dark, C.smooth(.55, .95, rings) * .35 + fibre * .1)
    c.paint_map(c.hgt, .5 + (rings - .5) * .02 + (fibre - .5) * .02)


def fabric(c, colour, pitch_px=3.0, contrast=.25, rough=.92):
    surface(c, colour, rough, mottle=.04)
    xs, ys = np.meshgrid(np.arange(c.w), np.arange(c.h))
    wa = np.sin(xs / pitch_px * math.pi) ** 2
    wb = np.sin(ys / pitch_px * math.pi) ** 2
    check = ((np.floor(xs / pitch_px) + np.floor(ys / pitch_px)) % 2).astype(np.float32)
    weave = np.where(check > 0, wa, wb)
    c.tone(colour, contrast, weave)
    c.paint_map(c.hgt, .5 + (weave - .5) * .05)


def plastic(c, colour, rough=.45):
    surface(c, colour, rough, mottle=.03, grain=.015)
    c.paint_map(c.hgt, .5 + (c.noise(6, 2, 9) - .5) * .01)


def painted_metal(c, colour, rough=.45):
    surface(c, colour, rough, mottle=.04)
    peel = c.noise(5, 3, 11)
    c.paint_map(c.hgt, .5 + (peel - .5) * .01)
    chips = C.smooth(.82, .9, c.noise(c.w / 12, 4, 12)) * C.smooth(.6, .8, c.grain(13, 2))
    c.col.img[..., :3] = C.mix(c.col.img[..., :3], '#9ea1a3', chips)
    c.paint_map(c.metal, 1.0, chips)


def brushed(c, colour, rough=.3):
    surface(c, colour, rough, metal=1., mottle=.03, grain=0)
    lines = C.fbm(c.u, c.v, (max(1, c.w // 64), c.h), 2, c.seed)
    c.tone(colour, .12, lines)
    c.paint_map(c.rough, rough + (lines - .5) * .1)


def plate(c, colour, rough=.5, inset=.04):
    """A flat panel with a frame shadow (labels, plates)."""
    c.col.fill(colour)
    c.col.rect(c.X(inset), c.Y(inset), c.cw * (1 - 2 * inset), c.ch * (1 - 2 * inset), colour, r=c.S(.04))
    c.paint_map(c.rough, rough)


# -- Props -----------------------------------------------------------------------------------------------------------------------------
def p_text_lines(c, x, y, w, rows, pitch, colour, seed=0, width=1.5):
    rng = np.random.default_rng(c.seed + seed)
    for i in range(rows):
        lw = w * rng.uniform(.55, 1.0) if (i + 1) % 6 else w * rng.uniform(.2, .5)
        c.col.line([(x, y + i * pitch), (x + lw, y + i * pitch)], width, colour)


PROPS = {
    'Oak': lambda c: wood(c, '#a77c50', '#7a5532'),
    'DarkWood': lambda c: wood(c, '#4b3222', '#2c1d14'),
    'Plywood': lambda c: wood(c, '#c4a57a', '#9a7b52', ring_px=c.ppm * .03, rough=.7),
    'WhitePlastic': lambda c: plastic(c, '#d3d2cd'),
    'GreyPlastic': lambda c: plastic(c, '#80838a'),
    'BlackPlastic': lambda c: plastic(c, '#1f2023', .5),
    'BeigePlastic': lambda c: plastic(c, '#bcb29c'),
    'Laminate': lambda c: plastic(c, '#b9b8b2', .4),
    'FabricBlue': lambda c: fabric(c, '#2f4f78'),
    'FabricGrey': lambda c: fabric(c, '#6f7378', 2.5, .15),
    'FabricRed': lambda c: fabric(c, '#8c2a2a'),
    'FabricGreen': lambda c: fabric(c, '#71806a'),
    'FabricMustard': lambda c: fabric(c, '#b8902e'),
    'FabricCharcoal': lambda c: fabric(c, '#2e3033', 4, .4),
    'Leather': lambda c: surface(c, '#1d1b1a', .55, mottle=.08, grain=.06, bump=.0008),
    'Cardboard': lambda c: cardboard(c),
    'Corkboard': lambda c: cork(c),
    'BrushedSteel': lambda c: brushed(c, '#a9abad'),
    'BrushedAluminium': lambda c: brushed(c, '#bfc2c5', .35),
    'PaintedWhiteMetal': lambda c: painted_metal(c, '#cfcfca'),
    'PaintedGreyMetal': lambda c: painted_metal(c, '#7b8086'),
    'PaintedBlueMetal': lambda c: painted_metal(c, '#22406a', .4),
    'PaintedGreenMetal': lambda c: painted_metal(c, '#4a6650'),
    'Chrome': lambda c: surface(c, '#d4d6d8', .08, 1., mottle=.02, grain=0),
    'Brass': lambda c: brushed(c, '#b39853', .35),
    'SafetyYellow': lambda c: painted_metal(c, '#cfa21f', .5),
    'SafetyRed': lambda c: painted_metal(c, '#a3201d', .4),
    'SafetyOrange': lambda c: plastic(c, '#d75a1c', .5),
    'SafetyBlue': lambda c: painted_metal(c, '#1f4f9a', .45),
    'HazardBands': lambda c: hazard(c),
    'Rubber': lambda c: surface(c, '#212123', .85, mottle=.05, grain=.04, bump=.0003),
    'RubberTread': lambda c: tread(c),
    'Ceramic': lambda c: surface(c, '#dcdbd6', .15, mottle=.02, grain=.01),
    'Terracotta': lambda c: surface(c, '#a85d3b', .8, mottle=.1, grain=.05, bump=.0004),
    'Soil': lambda c: soil(c),
    'PropConcrete': lambda c: surface(c, '#9b978f', .85, mottle=.1, grain=.08, bump=.0006),
    'AcousticFoam': lambda c: foam(c),
    'SuitWhite': lambda c: fabric(c, '#d6d6d1', 3.5, .12, .85),
    'SuitOrange': lambda c: fabric(c, '#d2601f', 3.5, .15, .85),
    'NetMesh': lambda c: netmesh(c),
    'Mattress': lambda c: mattress(c),
    'Towel': lambda c: fabric(c, '#e2e0da', 1.6, .3, .98),
    'CarpetEdge': lambda c: carpet_edge(c),
}


def cardboard(c):
    surface(c, '#a8835a', .85, mottle=.06)
    flutes = np.sin(c.u * c.w / 6 * math.tau) * .5 + .5
    c.tone('#a8835a', .06, flutes)
    c.col.rect(c.X(.0), c.Y(.42), c.cw, c.ch * .16, '#c2a77a', opacity=.85)          # tape
    c.paint_map(c.rough, .4, C.smooth(.41, .42, 1 - c.v) * C.smooth(.59, .58, 1 - c.v))


def cork(c):
    surface(c, '#a77c52', .9, mottle=.1, grain=.25, bump=.0008)
    rng = np.random.default_rng(c.seed)
    for i in range(6):
        x, y = c.X(rng.uniform(.05, .65)), c.Y(rng.uniform(.05, .65))
        col = ['#f0e7a0', '#e8e8e2', '#b9d8f0', '#f2b8c8'][i % 4]
        c.col.rect(x, y, c.S(.28), c.S(.3), col)
        p_text_lines(c, x + c.S(.03), y + c.S(.06), c.S(.2), 6, c.S(.035), '#5b5b6b', i)
        c.col.circle(x + c.S(.14), y + c.S(.025), c.S(.018), '#c03030')


def hazard(c):
    c.col.fill('#cfa21f')
    k = c.ppm * .25
    for i in range(-12, 24):
        x = c.x0 + i * k
        c.col.polygon([(x, c.h), (x + k / 2, c.h), (x + k / 2 + c.h, 0), (x + c.h, 0)], '#1d1d1c')
    c.tone('#cfa21f', .05, c.noise(c.w / 4))
    c.paint_map(c.rough, .55)


def tread(c):
    surface(c, '#1e1e20', .85)
    k = c.ppm * .04
    for i in range(int(c.h / k) + 2):
        y = i * k
        for j in range(3):
            x = c.x0 + j * c.cw / 3 + (i % 2) * c.cw / 6
            c.col.rect(x, y, c.cw / 3 * .8, k * .6, '#2c2c2f')
            c.hgt.rect(x, y, c.cw / 3 * .8, k * .6, (.9, .9, .9, 1))


def soil(c):
    surface(c, '#3e2d22', .95, mottle=.12, grain=.2, bump=.002)
    rng = np.random.default_rng(c.seed)
    for _ in range(140):
        x, y, r = rng.uniform(0, c.w), rng.uniform(0, c.h), rng.uniform(2, 9) * c.scale
        c.col.circle(x, y, r, ['#6b4a30', '#7a5a3a', '#5a4030', '#8a7a6a'][rng.integers(4)])


def foam(c):
    surface(c, '#4a4c50', .95)
    k = c.ppm * .05
    xs, ys = np.meshgrid(np.arange(c.w), np.arange(c.h))
    py = 1 - np.maximum(np.abs((xs / k) % 1 - .5), np.abs((ys / k) % 1 - .5)) * 2
    c.tone('#4a4c50', .4, py)
    c.paint_map(c.hgt, .5 + py * .3)


def netmesh(c):
    c.col.fill('#0d0d0e')
    k = c.ppm * .02
    xs, ys = np.meshgrid(np.arange(c.w), np.arange(c.h))
    strand = np.maximum(C.smooth(.2, .1, np.abs(((xs + ys) / k) % 1 - .5)), C.smooth(.2, .1, np.abs(((xs - ys) / k) % 1 - .5)))
    c.col.img[..., :3] = C.mix(c.col.img[..., :3], '#2a2b2e', strand)
    c.paint_map(c.hgt, .5 + strand * .2 - (1 - strand) * .2)
    c.paint_map(c.rough, .8)


def mattress(c):
    fabric(c, '#3c5a86', 2.5, .12)
    k = c.ppm * .12
    xs, ys = np.meshgrid(np.arange(c.w), np.arange(c.h))
    quilt = np.maximum(np.abs(((xs + ys) / k) % 1 - .5), np.abs(((xs - ys) / k) % 1 - .5))
    c.tone('#3c5a86', .25, quilt * 2)
    c.paint_map(c.hgt, .5 + quilt * .4)


def carpet_edge(c):
    fabric(c, '#4c5763', 1.5, .3, .95)
    c.col.rect(0, c.Y(.88), c.w, c.h, '#262c33')                 # bound edge along v = 0 (the bottom)
    c.paint_map(c.hgt, .45, C.smooth(.12, .1, c.v))


def paper(c, colour='#e4e2da'):
    c.col.fill(colour)
    c.tone(colour, .02, c.noise(c.w / 3))
    c.paint_map(c.rough, .9)


def printed(c):
    paper(c)
    m = c.S(.08)
    c.col.text('MEOW SPACE CENTER', c.X(.08), c.Y(.1), c.S(.05), '#1d3a66', font='bold')
    c.col.line([(c.X(.08), c.Y(.13)), (c.X(.92), c.Y(.13))], 2 * c.scale, '#1d3a66')
    c.col.text('Flight Readiness Review', c.X(.08), c.Y(.2), c.S(.055), '#222222', font='bold')
    p_text_lines(c, c.X(.08), c.Y(.26), c.cw * .84, 9, c.S(.03), '#55555a', 1, 2 * c.scale)
    c.col.rect(c.X(.08), c.Y(.56), c.cw * .5, c.ch * .28, '#f4f4f0', width=2 * c.scale)
    pts = [(c.X(.1 + .46 * i / 20), c.Y(.8 - .2 * (1 - math.exp(-i / 6)) - .02 * math.sin(i))) for i in range(21)]
    c.col.line(pts, 2.5 * c.scale, '#c0392b')
    p_text_lines(c, c.X(.62), c.Y(.58), c.cw * .3, 8, c.S(.03), '#55555a', 2, 2 * c.scale)
    p_text_lines(c, c.X(.08), c.Y(.9), c.cw * .84, 2, c.S(.03), '#55555a', 3, 2 * c.scale)
    _ = m


def sticky(c):
    c.col.fill('#d9d6cc')
    for i, (col, x, y, a) in enumerate((('#f4e46c', .04, .04, -3), ('#f4a6c0', .52, .06, 4), ('#9fe39a', .06, .53, 2), ('#8cc8f0', .54, .52, -5))):
        q = c.S(.44)
        cx, cy = c.X(x) + q / 2, c.Y(y) + q / 2
        ang = math.radians(a)
        pts = [(cx + px * math.cos(ang) - py * math.sin(ang), cy + px * math.sin(ang) + py * math.cos(ang))
               for px, py in ((-q / 2, -q / 2), (q / 2, -q / 2), (q / 2, q / 2), (-q / 2, q / 2))]
        c.col.polygon(pts, col)
        words = [['GO!', 'T-3d'], ['call', 'dish'], ['fish', 'lunch'], ['MECO', '8:42']][i]
        for k, wtxt in enumerate(words):
            c.col.text(wtxt, cx, cy - q * .1 + k * q * .3, q * .26, '#2a2a40', align='center', angle=-a)


def books(c):
    c.col.fill('#2b2622')
    rng = np.random.default_rng(c.seed)
    x = c.x0
    cols = ['#7a2b2b', '#24496e', '#2f5a3a', '#c9a64a', '#3a3a3e', '#d8d4c8', '#6a3d6e', '#b85a2a']
    while x < c.x0 + c.cw:
        w = c.S(rng.uniform(.04, .1))
        top = c.Y(rng.uniform(0, .2))
        col = cols[rng.integers(len(cols))]
        c.col.rect(x, top, w - 1, c.y0 + c.ch - top, col)
        c.col.rect(x + w * .15, top + c.S(.1), w * .7, c.S(.05), '#e8e0c8', opacity=.8)
        c.col.rect(x, top + c.S(.03), w - 1, c.S(.015), '#d4b85a', opacity=.7)
        c.hgt.rect(x + w - 2, top, 2, c.ch, (.2, .2, .2, 1))
        x += w


def photo_frame(c):
    c.col.fill('#2b211a')
    c.col.rect(c.X(.08), c.Y(.08), c.cw * .84, c.ch * .84, '#f2efe6')
    c.col.rect(c.X(.15), c.Y(.15), c.cw * .7, c.ch * .7, '#3d6fa8')
    c.col.gradient(c.X(.15), c.Y(.15), c.cw * .7, c.ch * .35, '#86b6e8', '#3d6fa8')
    kitten(c.col, c.X(.5), c.Y(.62), c.S(.22), '#c98c4e', helmet=True)
    c.paint_map(c.rough, .2, C.smooth(.84, .86, 1 - np.abs(c.u - .5) * 2) * C.smooth(.84, .86, 1 - np.abs(c.v - .5) * 2))


def whiteboard(c):
    c.col.fill('#b8bbbe')
    c.col.rect(c.X(.03), c.Y(.03), c.cw * .94, c.ch * .94, '#e9ecea')
    c.col.circle(c.X(.32), c.Y(.5), c.S(.08), '#2a6bd1', width=3 * c.scale)
    pts = [(c.X(.3) + c.S(.24) * math.cos(a), c.Y(.5) + c.S(.16) * math.sin(a)) for a in np.linspace(0, math.tau, 60)]
    c.col.line(pts, 2.5 * c.scale, '#c0392b')
    c.col.text('Hohmann?', c.X(.12), c.Y(.18), c.S(.07), '#c0392b')
    for i, s in enumerate(['1. fuel the rover', '2. check the dish', '3. snacks', '4. LAUNCH']):
        c.col.text(s, c.X(.6), c.Y(.3 + i * .12), c.S(.055), '#1c3a7a')
    c.col.text('dv = 3.2 km/s', c.X(.12), c.Y(.85), c.S(.06), '#2a6bd1')


def screen_off(c):
    c.col.fill('#0c0e11')
    c.col.gradient(c.x0, c.y0, c.cw, c.ch, '#20262d', '#0a0c0f', opacity=.8)
    c.paint_map(c.rough, .08)


def keyboard(c):
    c.col.fill('#1e1f22')
    kw, kh = c.cw * .92 / 13, c.ch * .8 / 5
    letters = 'QWERTYUIOPASDFGHJKLZXCVBNM'
    for r in range(5):
        n = 13 - (r % 2) if r < 4 else 1
        for k in range(n):
            w = kw * (7 if r == 4 else 1)
            x = c.X(.04) + (r % 2) * kw / 2 + k * kw + (kw * 3 if r == 4 else 0)
            y = c.Y(.1) + r * kh
            c.col.rect(x + 2, y + 2, w - 4, kh - 4, '#33353a', r=c.S(.012))
            c.col.rect(x + 3, y + 3, w - 6, kh * .55, '#3c3f45', r=c.S(.012))
            c.hgt.rect(x + 2, y + 2, w - 4, kh - 4, (.9, .9, .9, 1), r=c.S(.012))
            if 0 < r < 4:
                c.col.text(letters[((r - 1) * 9 + k) % 26], x + w * .3, y + kh * .5, kh * .3, '#a9adb3')
    c.paint_map(c.rough, .55)


def control_panel(c):
    c.col.fill('#5c6268')
    c.tone('#5c6268', .05, c.noise(c.w / 3))
    rng = np.random.default_rng(c.seed)
    for i in range(4):
        for j in range(6):
            x, y = c.X(.06 + j * .155), c.Y(.08 + i * .22)
            kind = (i + j) % 4
            if kind == 0:
                col = ['#e04030', '#40c060', '#f0c030', '#3090e0'][rng.integers(4)]
                c.col.circle(x + c.S(.05), y + c.S(.05), c.S(.045), '#202224')
                c.col.circle(x + c.S(.05), y + c.S(.05), c.S(.034), col)
                c.glow.circle(x + c.S(.05), y + c.S(.05), c.S(.034), (.8, .8, .8, 1))
            elif kind == 1:
                c.col.rect(x, y, c.S(.1), c.S(.1), '#2a2c2f', r=c.S(.01))
                c.col.rect(x + c.S(.035), y + c.S(.01), c.S(.03), c.S(.06), '#c9ccd0', r=c.S(.01))
            elif kind == 2:
                c.col.rect(x, y + c.S(.02), c.S(.12), c.S(.05), '#101214')
                c.col.text(f'{rng.integers(100, 999)}', x + c.S(.01), y + c.S(.06), c.S(.04), '#ff8a3a', font='mono')
                c.glow.rect(x, y + c.S(.02), c.S(.12), c.S(.05), (.9, .9, .9, 1))
            else:
                c.col.circle(x + c.S(.05), y + c.S(.05), c.S(.04), '#202224')
                c.col.line([(x + c.S(.05), y + c.S(.05)), (x + c.S(.08), y + c.S(.02))], 2 * c.scale, '#e8e8e8')
            c.col.text(['PUMP', 'VALVE', 'ARM', 'HOLD', 'GO', 'SAFE'][(i * 6 + j) % 6], x, y + c.S(.15), c.S(.03), '#e8e8e2')
    c.paint_map(c.rough, .45)


def buttons(c):
    c.col.fill('#26282c')
    cols = ['#36d16a', '#e7c240', '#e0533f', '#4aa8ff', '#d8dde3']
    rng = np.random.default_rng(c.seed)
    for i in range(6):
        for j in range(6):
            x, y = c.X(.04 + j * .16), c.Y(.04 + i * .16)
            col = cols[rng.integers(len(cols))]
            on = rng.random() > .3
            c.col.rect(x, y, c.S(.13), c.S(.13), col if on else '#3a3d42', r=c.S(.015))
            if on:
                c.glow.rect(x, y, c.S(.13), c.S(.13), (.9, .9, .9, 1), r=c.S(.015))
            c.col.text(['ARM', 'SEQ', 'ABT', 'PWR', 'COM', 'TLM'][(i + j) % 6], x + c.S(.065), y + c.S(.08), c.S(.035),
                       '#15171a', align='center', font='bold')
    c.paint_map(c.rough, .3)


def vents(c):
    c.col.fill('#4c5157')
    for i in range(14):
        y = c.Y(.04 + i * .068)
        c.col.rect(c.X(.04), y, c.cw * .92, c.ch * .04, '#111315', r=c.S(.01))
        c.hgt.rect(c.X(.04), y, c.cw * .92, c.ch * .04, (.1, .1, .1, 1), r=c.S(.01))
    c.paint_map(c.rough, .55)


def labels(c):
    c.col.fill('#8a8d90')
    for i, (txt, bg, fg) in enumerate((('PWR', '#1f1f1f', '#f0f0f0'), ('DATA', '#1e4e8a', '#f0f0f0'), ('COOL', '#e8e8e2', '#1f1f1f'),
                                       ('LOX', '#2a7a3a', '#f0f0f0'))):
        y = c.Y(.04 + i * .24)
        c.col.rect(c.X(.04), y, c.cw * .92, c.ch * .2, bg, r=c.S(.02))
        c.col.text(txt, c.X(.5), y + c.ch * .15, c.ch * .13, fg, font='bold', align='center')
        c.col.circle(c.X(.08), y + c.ch * .1, c.S(.015), '#9a9a9a')
        c.col.circle(c.X(.92), y + c.ch * .1, c.S(.015), '#9a9a9a')
    c.paint_map(c.rough, .4)


def gauges(c):
    c.col.fill('#3d4247')
    for i, val in enumerate((.3, .62, .81)):
        cx, cy, r = c.X(.18 + i * .32), c.Y(.32), c.S(.13)
        c.col.circle(cx, cy, r, '#dedcd5')
        c.col.circle(cx, cy, r, '#111111', width=3 * c.scale)
        for k in range(11):
            a = math.radians(225 - k * 27)
            c.col.line([(cx + r * .8 * math.cos(a), cy - r * .8 * math.sin(a)), (cx + r * .92 * math.cos(a), cy - r * .92 * math.sin(a))],
                       1.5 * c.scale, '#111111')
        c.col.arc(cx, cy, r * .86, 225 - 270, 225 - 270 * .8, '#d03030', 3 * c.scale)
        a = math.radians(225 - val * 270)
        c.col.line([(cx, cy), (cx + r * .75 * math.cos(a), cy - r * .75 * math.sin(a))], 2.5 * c.scale, '#c02020')
        c.col.circle(cx, cy, r * .08, '#111111')
        c.col.text(['PSI', 'TEMP', 'AMPS'][i], cx, cy + r * .5, r * .25, '#222222', align='center')
    c.col.rect(c.X(.08), c.Y(.66), c.cw * .84, c.ch * .12, '#111315')
    c.col.rect(c.X(.09), c.Y(.68), c.cw * .55, c.ch * .08, '#46d16a')
    c.glow.rect(c.X(.09), c.Y(.68), c.cw * .55, c.ch * .08, (.7, .7, .7, 1))
    c.paint_map(c.rough, .35)


def cables(c):
    c.col.fill('#141414')
    cols = ['#202020', '#2a2a2a', '#c03030', '#2a5ea8', '#d8c040', '#1a1a1a', '#e0e0e0', '#2e8a3e', '#202020', '#5a5a5a']
    n = 14
    for i in range(n):
        y = c.Y((i + .5) / n)
        r = c.ch / n * .55
        col = cols[i % len(cols)]
        c.col.rect(0, y - r, c.w, 2 * r, col)
        c.col.rect(0, y - r * .5, c.w, r * .35, '#ffffff', opacity=.12)
        yy = np.abs((np.arange(c.h) + .5) - y)
        prof = np.sqrt(np.clip(1 - (yy / r) ** 2, 0, 1))
        c.hgt.img[..., 0] = np.maximum(c.hgt.img[..., 0], (.2 + .6 * prof)[:, None] * (yy < r)[:, None])
    c.paint_map(c.rough, .55)


def connectors(c):
    c.col.fill('#2a2d31')
    for i in range(5):
        for j in range(8):
            x, y = c.X(.06 + j * .115), c.Y(.08 + i * .18)
            c.col.rect(x, y, c.S(.08), c.S(.1), '#a6a9ad', r=c.S(.01))
            c.col.rect(x + c.S(.015), y + c.S(.02), c.S(.05), c.S(.04), '#111214')
            c.hgt.rect(x + c.S(.015), y + c.S(.02), c.S(.05), c.S(.04), (.1, .1, .1, 1))
            if (i * 8 + j) % 3:
                c.col.rect(x + c.S(.02), y + c.S(.045), c.S(.04), c.S(.1), ['#2a5ea8', '#d8c040', '#c03030', '#e0e0e0'][(i + j) % 4])
            c.col.text(f'{i * 8 + j + 1:02d}', x, y + c.S(.15), c.S(.03), '#d8d8d8', font='mono')
    c.paint_map(c.rough, .4)


def mug_print(c):
    c.col.fill('#e6e4de')
    emblem(c.col, c.X(.5), c.Y(.45), c.S(.3))
    c.col.text('WORLD\'S BEST FLIGHT DIRECTOR', c.X(.5), c.Y(.9), c.S(.05), '#1d3a66', font='bold', align='center')
    c.paint_map(c.rough, .15)


def warning_stickers(c):
    c.col.fill('#8a8d90')
    q = c.S(.46)
    for i, (x, y) in enumerate(((.02, .02), (.52, .02), (.02, .52), (.52, .52))):
        X, Y = c.X(x), c.Y(y)
        if i == 0:
            triangle_sign(c.col, X + q / 2, Y + q * .55, q * .9, '!')
        elif i == 1:
            triangle_sign(c.col, X + q / 2, Y + q * .55, q * .9, 'HOT')
        elif i == 2:
            triangle_sign(c.col, X + q / 2, Y + q * .55, q * .9, None)
            bolt(c.col, X + q / 2, Y + q * .6, q * .35)
        else:
            c.col.rect(X, Y, q, q, '#e8e6dc', r=q * .05)
            c.col.text('NO', X + q / 2, Y + q * .45, q * .3, '#b02020', font='bold', align='center')
            c.col.text('STEP', X + q / 2, Y + q * .8, q * .3, '#b02020', font='bold', align='center')
    c.paint_map(c.rough, .4)


def lamp_glow(c):
    # half strength: at full the lenses bloomed into white discs at night, seen from afar (the light itself is the lamp's)
    c.col.fill('#f2eee4')
    c.tone('#f2eee4', .03, c.noise(c.w / 2))
    c.paint_map(c.glow, .45)
    c.paint_map(c.rough, .3)


def suit_details(c):
    fabric(c, '#d6d6d1', 3.5, .12, .85)
    emblem(c.col, c.X(.25), c.Y(.25), c.S(.2))
    c.col.circle(c.X(.72), c.Y(.25), c.S(.2), '#2a4a7a')
    c.col.circle(c.X(.72), c.Y(.25), c.S(.2), '#d8b040', width=4 * c.scale)
    c.col.text('MSC-1', c.X(.72), c.Y(.29), c.S(.09), '#f0f0f0', font='bold', align='center')
    c.col.rect(c.X(.08), c.Y(.56), c.cw * .5, c.ch * .1, '#2a4a7a')
    c.col.text('WHISKERS', c.X(.33), c.Y(.64), c.ch * .07, '#f0f0f0', font='bold', align='center')
    c.col.rect(c.X(.75), c.Y(.5), c.cw * .04, c.ch * .48, '#8a8a8a')
    for k in range(20):
        c.col.rect(c.X(.745), c.Y(.5 + k * .024), c.cw * .05, c.ch * .01, '#5a5a5a')


def visor(c):
    c.col.fill('#b68a30')
    c.col.gradient(c.x0, c.y0, c.cw, c.ch, '#e8c870', '#6a4a10')
    c.col.circle(c.X(.35), c.Y(.3), c.S(.12), '#fff6d8', opacity=.6)
    c.paint_map(c.rough, .05)
    c.paint_map(c.metal, 1.0)


def emblem_patch(c):
    c.col.fill('#2a3a5a')
    emblem(c.col, c.X(.5), c.Y(.5), c.S(.46))
    fabric_edge = np.hypot(c.u - .5, c.v - .5)
    c.paint_map(c.rough, .8)
    c.paint_map(c.hgt, .5 + C.smooth(.43, .47, fabric_edge) * C.smooth(.5, .47, fabric_edge) * .3)


PROPS.update({'Paper': paper, 'PrintedPaper': printed, 'StickyNotes': sticky, 'BookSpines': books, 'PhotoFrame': photo_frame,
              'Whiteboard': whiteboard, 'ScreenOff': screen_off, 'Keyboard': keyboard, 'ControlPanel': control_panel,
              'Buttons': buttons, 'Vents': vents, 'Labels': labels, 'Gauges': gauges, 'Cables': cables, 'Connectors': connectors,
              'MugPrint': mug_print, 'WarningStickers': warning_stickers, 'LampGlow': lamp_glow, 'SuitDetails': suit_details,
              'Visor': visor, 'EmblemPatch': emblem_patch})


# -- shared pictures: the emblem, a kitten, sign shapes ------------------------------------------------------------------------------------
def kitten(cv, cx, cy, r, colour, helmet=False, eyes='#1a1a1a'):
    """A kitten's head: round face, two ears, eyes, nose; optionally in a helmet bubble."""
    if helmet:
        cv.circle(cx, cy, r * 1.55, '#d8e8f8', opacity=.35)
        cv.circle(cx, cy, r * 1.55, '#e8eef4', width=r * .12)
    for s in (-1, 1):
        cv.polygon([(cx + s * r * .95, cy - r * .2), (cx + s * r * .8, cy - r * 1.25), (cx + s * r * .2, cy - r * .8)], colour)
        cv.polygon([(cx + s * r * .78, cy - r * .35), (cx + s * r * .72, cy - r * 1.0), (cx + s * r * .35, cy - r * .75)], '#f0a8a0')
    cv.circle(cx, cy, r, colour)
    for s in (-1, 1):
        cv.circle(cx + s * r * .38, cy - r * .1, r * .16, eyes)
        cv.circle(cx + s * r * .34, cy - r * .16, r * .05, '#ffffff')
        for k in (-1, 0, 1):
            cv.line([(cx + s * r * .3, cy + r * .28 + k * r * .07), (cx + s * r * 1.15, cy + r * .2 + k * r * .16)], max(1, r * .03), '#3a2a20')
    cv.polygon([(cx - r * .12, cy + r * .15), (cx + r * .12, cy + r * .15), (cx, cy + r * .3)], '#e07a7a')


def rocket(cv, cx, cy, h, body='#e8e8e2', fin='#c0392b', flame=True):
    w = h * .22
    if flame:
        cv.polygon([(cx - w * .35, cy + h * .45), (cx + w * .35, cy + h * .45), (cx, cy + h * .85)], '#ffb53d')
        cv.polygon([(cx - w * .2, cy + h * .45), (cx + w * .2, cy + h * .45), (cx, cy + h * .7)], '#fff0b0')
    cv.polygon([(cx - w / 2, cy + h * .45), (cx - w / 2, cy - h * .2), (cx, cy - h * .5), (cx + w / 2, cy - h * .2), (cx + w / 2, cy + h * .45)], body)
    for s in (-1, 1):
        cv.polygon([(cx + s * w / 2, cy + h * .15), (cx + s * w * 1.1, cy + h * .5), (cx + s * w / 2, cy + h * .45)], fin)
    cv.circle(cx, cy - h * .05, w * .22, '#2a5ea8')
    cv.circle(cx, cy - h * .05, w * .22, '#c9ccd0', width=w * .06)


def emblem(cv, cx, cy, r):
    """The Meow Space Center emblem: navy disc, gold ring with the name, an orbit, a rocket and a kitten's head."""
    cv.circle(cx, cy, r, '#14284a')
    cv.circle(cx, cy, r * .98, '#d8b040', width=r * .04)
    cv.circle(cx, cy, r * .72, '#d8b040', width=r * .025)
    cv.circle(cx, cy, r * .71, '#1d3a66')
    if r > 40:
        cv.text_arc('MEOW SPACE CENTER', cx, cy, r * .78, 90, r * .17, '#f2e6c0', font='bold', spacing=.06)
        for a in (200, 340):
            star(cv, cx + r * .84 * math.cos(math.radians(a)), cy - r * .84 * math.sin(math.radians(a)), r * .06, '#f2e6c0')
        cv.text_arc('AD ASTRA PER FELES', cx, cy, r * .78 - r * .14, 270, r * .095, '#f2e6c0', font='sans', spacing=.04, inside=True)
    pts = [(cx + r * .62 * math.cos(a), cy - r * .22 * math.sin(a) + r * .05) for a in np.linspace(0, math.tau, 90)]
    rot = math.radians(-20)
    pts = [(cx + (x - cx) * math.cos(rot) - (y - cy) * math.sin(rot), cy + (x - cx) * math.sin(rot) + (y - cy) * math.cos(rot)) for x, y in pts]
    cv.line(pts, max(1.5, r * .025), '#8fc8ff')
    rocket(cv, cx + r * .22, cy - r * .05, r * .62)
    kitten(cv, cx - r * .2, cy + r * .2, r * .22, '#e0a050')
    for k, (sx, sy) in enumerate(((-.4, -.4), (.45, -.45), (-.5, .05), (.42, .12), (-.1, -.55))):
        star(cv, cx + r * sx, cy + r * sy, r * (.03 + .01 * (k % 2)), '#ffffff')


def star(cv, cx, cy, r, colour):
    pts = []
    for k in range(10):
        a = math.pi / 2 + k * math.pi / 5
        rr = r if k % 2 == 0 else r * .42
        pts.append((cx + rr * math.cos(a), cy - rr * math.sin(a)))
    cv.polygon(pts, colour)


def triangle_sign(cv, cx, cy, size, text):
    h = size * .87
    pts = [(cx, cy - h * .62), (cx + size / 2, cy + h * .38), (cx - size / 2, cy + h * .38)]
    cv.polygon(pts, '#151515')
    inner = [(cx, cy - h * .45), (cx + size * .38, cy + h * .3), (cx - size * .38, cy + h * .3)]
    cv.polygon(inner, '#f2c418')
    if text:
        cv.text(text, cx, cy + h * .22, size * (.35 if len(text) < 2 else .17), '#151515', font='bold', align='center')


def bolt(cv, cx, cy, s):
    cv.polygon([(cx + s * .1, cy - s * .6), (cx - s * .3, cy + s * .05), (cx - s * .02, cy + s * .05), (cx - s * .15, cy + s * .6),
                (cx + s * .3, cy - s * .1), (cx + s * .02, cy - s * .1)], '#151515')


# -- Screens -----------------------------------------------------------------------------------------------------------------------------
def screen_base(c, title, colour=CYAN):
    c.col.fill(SCREEN_BG)
    c.col.gradient(c.x0, c.y0, c.cw, c.ch, '#0b1a2a', '#050b12')
    c.col.rect(c.x0, c.y0, c.cw, c.ch * .1, PANEL)
    c.col.text(title, c.X(.02), c.Y(.075), c.ch * .06, colour, font='bold')
    c.col.text('MSC', c.X(.98), c.Y(.075), c.ch * .06, '#7f97ad', font='bold', align='right')
    c.paint_map(c.glow, 1.0)
    c.paint_map(c.rough, .15)


def frame(c, x, y, w, h, label=None):
    c.col.rect(c.X(x), c.Y(y), c.cw * w, c.ch * h, '#0d1d2e')
    c.col.rect(c.X(x), c.Y(y), c.cw * w, c.ch * h, '#21466a', width=1.5 * c.scale)
    if label:
        c.col.text(label, c.X(x + .01), c.Y(y + .055), c.ch * .045, '#7fb6d8')


def plot(c, x, y, w, h, fn, colour, n=80, grid=True, width=2.0):
    if grid:
        for k in range(1, 4):
            c.col.line([(c.X(x), c.Y(y + h * k / 4)), (c.X(x + w), c.Y(y + h * k / 4))], 1 * c.scale, '#163252')
            c.col.line([(c.X(x + w * k / 4), c.Y(y)), (c.X(x + w * k / 4), c.Y(y + h))], 1 * c.scale, '#163252')
    pts = [(c.X(x + w * i / n), c.Y(y + h * (1 - fn(i / n)))) for i in range(n + 1)]
    c.col.line(pts, width * c.scale, colour)


def readout(c, x, y, label, value, colour=WHITE, size=.07):
    c.col.text(label, c.X(x), c.Y(y), c.ch * size * .55, '#6f8ea8')
    c.col.text(value, c.X(x), c.Y(y + size * 1.05), c.ch * size, colour, font='mono')


def s_telemetry(c):
    screen_base(c, 'ASCENT TELEMETRY')
    frame(c, .02, .14, .62, .4, 'ALTITUDE km')
    plot(c, .03, .2, .6, .32, lambda t: t ** 1.6, CYAN)
    frame(c, .02, .57, .62, .4, 'VELOCITY m/s')
    plot(c, .03, .63, .6, .32, lambda t: t ** 2.1 + .03 * math.sin(t * 30) * t, AMBER)
    for i, (k, v, col) in enumerate((('MET', 'T+00:02:41', WHITE), ('ALT', '68.4 km', CYAN), ('VEL', '2 214 m/s', AMBER),
                                     ('Q', '12.1 kPa', WHITE), ('THR', '98 %', GREEN))):
        readout(c, .67, .16 + i * .165, k, v, col)


def s_orbit(c):
    screen_base(c, 'ORBIT')
    cx, cy = c.X(.42), c.Y(.56)
    c.col.circle(cx, cy, c.S(.16), '#1d5aa0')
    c.col.circle(cx - c.S(.03), cy - c.S(.03), c.S(.12), '#2f7d4a', opacity=.6)
    c.col.circle(cx, cy, c.S(.16), '#9fd0ff', width=2 * c.scale)
    pts = [(cx + c.S(.36) * math.cos(a) + c.S(.1), cy + c.S(.22) * math.sin(a)) for a in np.linspace(0, math.tau, 120)]
    c.col.line(pts, 2 * c.scale, CYAN, closed=True)
    c.col.circle(pts[20][0], pts[20][1], c.S(.015), AMBER)
    c.col.text('Ap 412 km', c.X(.8), c.Y(.5), c.ch * .05, WHITE)
    c.col.text('Pe 198 km', c.X(.06), c.Y(.5), c.ch * .05, WHITE)
    for i, (k, v) in enumerate((('INC', '28.5 deg'), ('PER', '91 min 12 s'), ('ECC', '0.016'))):
        readout(c, .72 if i else .72, .16 + i * .1 if False else .78 + 0 * i, '', '') if False else None
        c.col.text(f'{k}  {v}', c.X(.04), c.Y(.18 + i * .07), c.ch * .05, '#a9c7e0', font='mono')


def s_countdown(c):
    screen_base(c, 'COUNTDOWN', AMBER)
    c.col.text('T-00:09:12', c.X(.5), c.Y(.55), c.ch * .3, WHITE, font='mono', align='center')
    for i, (k, col) in enumerate((('HOLD', '#2a3a4a'), ('GO', GREEN), ('RANGE', GREEN), ('WX', GREEN), ('PAD', AMBER))):
        x = c.X(.08 + i * .18)
        c.col.rect(x, c.Y(.72), c.cw * .14, c.ch * .16, col, r=c.S(.02))
        c.col.text(k, x + c.cw * .07, c.Y(.83), c.ch * .07, '#08121c' if k != 'HOLD' else '#6f8ea8', font='bold', align='center',
                   max_width=c.cw * .12)
    c.col.text('NEXT: TERMINAL COUNT  T-00:04:00', c.X(.5), c.Y(.22), c.ch * .055, '#7fb6d8', align='center')


def s_weather(c):
    screen_base(c, 'WEATHER')
    frame(c, .02, .14, .56, .83)
    rng = np.random.default_rng(c.seed)
    coast = [(c.X(.02 + .56 * t), c.Y(.4 + .25 * math.sin(t * 5) * .3 + .3 * t)) for t in np.linspace(0, 1, 30)]
    c.col.polygon(coast + [(c.X(.58), c.Y(.97)), (c.X(.02), c.Y(.97))], '#1f3a2a')
    for _ in range(9):
        x, y, r = c.X(rng.uniform(.06, .5)), c.Y(rng.uniform(.2, .9)), c.S(rng.uniform(.03, .09))
        c.col.circle(x, y, r, '#2e8a3e', opacity=.6)
        c.col.circle(x, y, r * .5, '#e7c240', opacity=.6)
    c.col.circle(c.X(.36), c.Y(.62), c.S(.015), '#ffffff')
    for i, (k, v) in enumerate((('WIND', '12 kt 090'), ('GUST', '18 kt'), ('CLOUD', 'SCT 3500'), ('TEMP', '27 C'), ('LIGHTNING', 'NONE 20 km'))):
        readout(c, .62, .16 + i * .165, k, v, GREEN if k == 'LIGHTNING' else WHITE, .065)


def s_console(c):
    c.col.fill('#050a06')
    c.paint_map(c.glow, 1.0)
    rng = np.random.default_rng(c.seed)
    words = ['PAD', 'LOX', 'FLOW', 'NOMINAL', 'VALVE', 'OPEN', 'CLOSED', 'PRESS', 'OK', 'GO', 'TLM', 'SYNC', 'DISH', 'LOCK',
             'BUS-A', 'BUS-B', '28.1V', 'TANK', 'VENT', 'ARM', 'SAFE']
    for i in range(17):
        t = f'{9 + i // 6:02d}:{(i * 7) % 60:02d}:{(i * 13) % 60:02d}  ' + ' '.join(rng.choice(words, rng.integers(3, 7)))
        c.col.text(t, c.X(.02), c.Y(.07 + i * .055), c.ch * .042, '#57e08a' if i % 7 else AMBER, font='mono')
    c.col.rect(c.X(.02), c.Y(.97), c.cw * .02, c.ch * .02, '#57e08a')


def s_pad_camera(c):
    c.col.fill('#7fa8d0')
    c.col.gradient(c.x0, c.y0, c.cw, c.ch * .7, '#5f8fc0', '#c9d8e4')
    c.col.rect(c.x0, c.Y(.7), c.cw, c.ch * .3, '#6a7a55')
    c.col.rect(c.X(.2), c.Y(.66), c.cw * .6, c.ch * .08, '#9a968c')
    tower = (.62, .2, .07, .48)
    c.col.rect(c.X(tower[0]), c.Y(tower[1]), c.cw * tower[2], c.ch * tower[3], '#7d3a2a')
    for k in range(9):
        c.col.line([(c.X(tower[0]), c.Y(tower[1] + k * .05)), (c.X(tower[0] + tower[2]), c.Y(tower[1] + k * .05 + .05))], 1 * c.scale, '#3a1a10')
    rocket(c.col, c.X(.5), c.Y(.42), c.ch * .5, flame=False)
    for x in (.12, .88):
        c.col.rect(c.X(x), c.Y(.05), c.cw * .01, c.ch * .62, '#8a8a8a')
    c.col.text('CAM 07  PAD LC-1', c.X(.03), c.Y(.07), c.ch * .05, '#ffffff', font='mono')
    c.col.text('REC', c.X(.9), c.Y(.07), c.ch * .05, '#ff4040', font='bold')
    c.col.circle(c.X(.88), c.Y(.055), c.S(.012), '#ff4040')
    c.paint_map(c.glow, 1.0)


def s_medical(c):
    screen_base(c, 'CREW HEALTH  -  WHISKERS', GREEN)
    hr = lambda t: .5 + .45 * math.exp(-((t * 7 % 1) - .3) ** 2 * 300) - .1 * math.exp(-((t * 7 % 1) - .36) ** 2 * 600)
    frame(c, .02, .14, .66, .26, 'ECG')
    plot(c, .03, .17, .64, .22, hr, GREEN, n=300, grid=False)
    frame(c, .02, .43, .66, .26, 'RESP')
    plot(c, .03, .46, .64, .22, lambda t: .5 + .35 * math.sin(t * 18), CYAN, grid=False)
    frame(c, .02, .72, .66, .25, 'TEMP C')
    plot(c, .03, .75, .64, .2, lambda t: .5 + .05 * math.sin(t * 4), AMBER, grid=False)
    readout(c, .72, .18, 'HEART', '182 bpm', GREEN, .1)
    readout(c, .72, .45, 'BREATH', '28 /min', CYAN, .1)
    readout(c, .72, .73, 'TEMP', '38.6', AMBER, .1)


def s_idle(c):
    c.col.fill('#0b1a30')
    c.col.gradient(c.x0, c.y0, c.cw, c.ch, '#13284a', '#060d18')
    emblem(c.col, c.X(.5), c.Y(.46), c.S(.36))
    c.col.text('MEOW SPACE CENTER', c.X(.5), c.Y(.95), c.ch * .065, '#c9d6e4', font='bold', align='center')
    c.paint_map(c.glow, 1.0)


def s_ground_track(c):
    screen_base(c, 'GROUND TRACK')
    frame(c, .02, .13, .96, .84)
    rng = np.random.default_rng(c.seed + 1)
    for _ in range(7):
        x, y = rng.uniform(.06, .9), rng.uniform(.25, .85)
        pts = [(c.X(x + .08 * math.cos(a) * rng.uniform(.6, 1.4)), c.Y(y + .1 * math.sin(a) * rng.uniform(.6, 1.4))) for a in np.linspace(0, math.tau, 14)[:-1]]
        c.col.polygon(pts, '#1f4a33')
    for k in range(1, 6):
        c.col.line([(c.X(.02), c.Y(.13 + .84 * k / 6)), (c.X(.98), c.Y(.13 + .84 * k / 6))], 1 * c.scale, '#163252')
    for ph in (0, .35):
        pts = [(c.X(.02 + .96 * t), c.Y(.55 - .3 * math.sin((t + ph) * math.tau * 1.5))) for t in np.linspace(0, 1, 160)]
        c.col.line(pts, 2 * c.scale, AMBER if ph else CYAN)
    c.col.circle(c.X(.3), c.Y(.55 - .3 * math.sin(.3 * math.tau * 1.5)), c.S(.02), WHITE)


def s_propellant(c):
    screen_base(c, 'PROPELLANT LOADING')
    for i, (name, lvl, col) in enumerate((('LOX', .82, CYAN), ('RP-1', .97, AMBER), ('LH2', .45, '#b0a0ff'), ('He', .66, WHITE))):
        x = c.X(.06 + i * .17)
        c.col.rect(x, c.Y(.18), c.cw * .1, c.ch * .62, '#0d1d2e', r=c.S(.04))
        c.col.rect(x, c.Y(.18 + .62 * (1 - lvl)), c.cw * .1, c.ch * .62 * lvl, col, r=c.S(.04), opacity=.85)
        c.col.rect(x, c.Y(.18), c.cw * .1, c.ch * .62, '#3a6a9a', r=c.S(.04), width=1.5 * c.scale)
        c.col.text(name, x + c.cw * .05, c.Y(.88), c.ch * .06, WHITE, font='bold', align='center')
        c.col.text(f'{int(lvl * 100)} %', x + c.cw * .05, c.Y(.96), c.ch * .05, col, font='mono', align='center')
    for i, (k, on) in enumerate((('FILL', True), ('TOPPING', True), ('VENT', False), ('DRAIN', False), ('PRESS', True))):
        y = c.Y(.2 + i * .14)
        c.col.circle(c.X(.78), y, c.S(.025), GREEN if on else '#3a4a5a')
        c.col.text(k, c.X(.82), y + c.ch * .02, c.ch * .055, WHITE)


def s_comms(c):
    screen_base(c, 'GROUND STATION LINK')
    frame(c, .02, .14, .5, .83, 'SIGNAL dB')
    rng = np.random.default_rng(c.seed)
    for k in range(24):
        hgt = .2 + .6 * (1 - abs(k - 12) / 14) + rng.uniform(-.05, .05)
        c.col.rect(c.X(.04 + k * .019), c.Y(.95 - .7 * hgt), c.cw * .014, c.ch * .7 * hgt, GREEN if k % 5 else AMBER)
    cx, cy, r = c.X(.76), c.Y(.5), c.S(.3)
    c.col.circle(cx, cy, r, '#21466a', width=1.5 * c.scale)
    c.col.circle(cx, cy, r * .5, '#21466a', width=1 * c.scale)
    c.col.line([(cx - r, cy), (cx + r, cy)], 1 * c.scale, '#21466a')
    c.col.line([(cx, cy - r), (cx, cy + r)], 1 * c.scale, '#21466a')
    c.col.circle(cx + r * .4, cy - r * .3, c.S(.02), AMBER)
    c.col.text('AZ 112.4  EL 41.7', cx, c.Y(.95), c.ch * .05, WHITE, font='mono', align='center')
    c.col.text('LOCK', c.X(.62), c.Y(.2), c.ch * .07, GREEN, font='bold')


def s_trajectory(c):
    screen_base(c, 'TRAJECTORY')
    frame(c, .02, .14, .96, .83, 'ALTITUDE / DOWNRANGE')
    plot(c, .04, .18, .92, .76, lambda t: math.sin(t * math.pi / 2) ** .7, '#3a6a9a', width=6)
    plot(c, .04, .18, .92 * .55, .76, lambda t: math.sin(t * .55 * math.pi / 2) ** .7, AMBER, grid=False, n=44)
    end = (c.X(.04 + .92 * .55), c.Y(.18 + .76 * (1 - math.sin(.55 * math.pi / 2) ** .7)))
    c.col.circle(end[0], end[1], c.S(.018), WHITE)
    c.col.text('NOMINAL', c.X(.8), c.Y(.9), c.ch * .06, GREEN, font='bold')


def s_gonogo(c):
    screen_base(c, 'GO / NO-GO POLL')
    for i, st in enumerate(['FLIGHT', 'BOOSTER', 'RETRO', 'FIDO', 'GUIDANCE', 'SURGEON', 'CAPCOM', 'EECOM', 'GNC', 'TELMU',
                            'RANGE', 'WEATHER']):
        x, y = c.X(.04 + (i % 2) * .48), c.Y(.16 + (i // 2) * .135)
        go = st != 'WEATHER'
        c.col.rect(x, y, c.cw * .44, c.ch * .11, '#0d1d2e', r=c.S(.01))
        c.col.text(st, x + c.cw * .02, y + c.ch * .08, c.ch * .06, WHITE)
        c.col.rect(x + c.cw * .32, y + c.ch * .015, c.cw * .1, c.ch * .08, GREEN if go else AMBER, r=c.S(.01))
        c.col.text('GO' if go else 'HOLD', x + c.cw * .37, y + c.ch * .08, c.ch * .055, '#06101a', font='bold', align='center')


def s_vab_camera(c):
    c.col.fill('#3a3d40')
    c.col.gradient(c.x0, c.y0, c.cw, c.ch, '#55595d', '#2a2c2e')
    for x in (.1, .9):
        c.col.rect(c.X(x - .05), c.Y(.1), c.cw * .1, c.ch * .9, '#6a6e72')
        for k in range(5):
            c.col.rect(c.X(x - .1 if x < .5 else x - 0), c.Y(.2 + k * .16), c.cw * .1, c.ch * .03, '#9a9ea2')
    c.col.rect(c.X(.25), c.Y(.8), c.cw * .5, c.ch * .08, '#7a7e82')
    c.col.rect(c.X(.43), c.Y(.18), c.cw * .14, c.ch * .62, '#e0ded8')
    c.col.rect(c.X(.43), c.Y(.4), c.cw * .14, c.ch * .03, '#1a1a1a')
    c.col.text('MSC', c.X(.5), c.Y(.33), c.ch * .05, '#1d3a66', font='bold', align='center')
    c.col.text('CAM 02  VAB HIGH BAY', c.X(.03), c.Y(.07), c.ch * .05, '#ffffff', font='mono')
    c.paint_map(c.glow, 1.0)


def s_cad(c):
    c.col.fill('#0d1520')
    c.paint_map(c.glow, 1.0)
    for k in range(0, 25):
        c.col.line([(c.X(k / 24), c.y0), (c.X(k / 24), c.Y(1))], 1 * c.scale, '#132235')
        c.col.line([(c.x0, c.Y(k / 15)), (c.X(1), c.Y(k / 15))], 1 * c.scale, '#132235')
    for ox, oy, s in ((.05, .15, 1), (.55, .15, 1), (.3, .58, .9)):
        X, Y = c.X(ox), c.Y(oy)
        w, h = c.cw * .38 * s, c.ch * .3 * s
        c.col.rect(X, Y, w, h * .5, '#8fd0ff', width=1.5 * c.scale)
        for k in range(3):
            c.col.circle(X + w * (.15 + k * .35), Y + h * .75, h * .22, '#8fd0ff', width=1.5 * c.scale)
        c.col.line([(X + w * .1, Y + h * .5), (X + w * .5, Y + h * .65), (X + w * .9, Y + h * .5)], 1.5 * c.scale, '#ffd080')
        c.col.line([(X + w * .7, Y), (X + w * .75, Y - h * .3)], 1.5 * c.scale, '#8fd0ff')
    c.col.text('ROVER MK2  rev C', c.X(.03), c.Y(.06), c.ch * .05, '#8fd0ff', font='mono')


def s_spectrum(c):
    screen_base(c, 'SPECTROMETER')
    frame(c, .02, .14, .96, .83, 'COUNTS / ENERGY keV')
    f = lambda t: .1 + .05 * math.sin(t * 40) * .2 + sum(a * math.exp(-((t - m) / .012) ** 2) for a, m in ((.7, .21), (.45, .38), (.85, .52), (.3, .66), (.5, .8)))
    plot(c, .03, .2, .94, .74, lambda t: min(.98, f(t)), GREEN, n=400)
    for m, el in ((.21, 'Fe'), (.38, 'Si'), (.52, 'Ca'), (.8, 'Ti')):
        c.col.text(el, c.X(.03 + .94 * m) + c.cw * .02, c.Y(.28), c.ch * .05, AMBER)


def s_clocks(c):
    screen_base(c, 'CLOCKS')
    for i, (k, v, col) in enumerate((('UTC', '14:32:07', WHITE), ('MET', '00:02:41', AMBER), ('LOCAL', '09:32:07', CYAN))):
        c.col.text(k, c.X(.05), c.Y(.3 + i * .27), c.ch * .07, '#7f97ad')
        c.col.text(v, c.X(.95), c.Y(.34 + i * .27), c.ch * .2, col, font='mono', align='right')


def s_manifest(c):
    screen_base(c, 'LAUNCH MANIFEST')
    rows = [('MSC-1', 'ROVER PATHFINDER', 'LC-1', 'GO'), ('MSC-2', 'COMSAT KIT-1', 'LC-1', 'NET'), ('MSC-3', 'CREW TEST', 'VAB', 'TBD'),
            ('MSC-4', 'DISH CALIBRATION', '-', 'DONE'), ('MSC-5', 'MOON PROBE', 'LC-1', 'TBD'), ('MSC-6', 'ORBITAL CATNIP', 'LC-1', 'TBD')]
    for k, hdr in enumerate(('FLIGHT', 'PAYLOAD', 'PAD', 'STATUS')):
        c.col.text(hdr, c.X((.03, .2, .66, .8)[k]), c.Y(.2), c.ch * .05, '#7f97ad', font='bold')
    for i, r in enumerate(rows):
        y = c.Y(.3 + i * .115)
        if i % 2 == 0:
            c.col.rect(c.X(.02), y - c.ch * .07, c.cw * .96, c.ch * .1, '#0d1d2e')
        for k, v in enumerate(r):
            col = {'GO': GREEN, 'DONE': '#7f97ad', 'NET': AMBER}.get(v, WHITE)
            c.col.text(v, c.X((.03, .2, .66, .8)[k]), y, c.ch * .055, col, font='mono' if k != 1 else 'sans')


def s_power(c):
    screen_base(c, 'SITE POWER')
    for i, (k, x) in enumerate((('BUS A', .2), ('BUS B', .55))):
        c.col.line([(c.X(x - .12), c.Y(.3)), (c.X(x + .12), c.Y(.3))], 4 * c.scale, GREEN)
        c.col.text(k, c.X(x), c.Y(.24), c.ch * .055, WHITE, align='center')
        for j in range(4):
            xx = c.X(x - .1 + j * .067)
            c.col.line([(xx, c.Y(.3)), (xx, c.Y(.6))], 2 * c.scale, GREEN if (i + j) % 3 else AMBER)
            c.col.rect(xx - c.S(.03), c.Y(.6), c.S(.06), c.S(.06), '#21466a')
    for i, (k, v) in enumerate((('VAB', '1.2 MW'), ('PAD', '0.8 MW'), ('MC', '0.3 MW'), ('DISH', '0.1 MW'))):
        readout(c, .78, .18 + i * .2, k, v, WHITE, .06)


def s_crew_feed(c):
    c.col.fill('#1e2a36')
    c.col.gradient(c.x0, c.y0, c.cw, c.ch, '#2e3e4e', '#121a22')
    c.col.rect(c.X(.05), c.Y(.15), c.cw * .9, c.ch * .2, '#3a4a5a')
    for k in range(8):
        c.col.circle(c.X(.1 + k * .11), c.Y(.25), c.S(.02), ['#40c060', '#e04030', '#f0c030'][k % 3])
    kitten(c.col, c.X(.5), c.Y(.62), c.S(.2), '#a8a8a8', helmet=True, eyes='#2a6a2a')
    c.col.text('CABIN CAM  CDR', c.X(.03), c.Y(.07), c.ch * .05, '#ffffff', font='mono')
    c.paint_map(c.glow, 1.0)


def s_radar(c):
    screen_base(c, 'RANGE RADAR', GREEN)
    cx, cy, r = c.X(.4), c.Y(.56), c.S(.4)
    for k in range(1, 5):
        c.col.circle(cx, cy, r * k / 4, '#1a4a2a', width=1.2 * c.scale)
    for a in range(0, 360, 30):
        c.col.line([(cx, cy), (cx + r * math.cos(math.radians(a)), cy - r * math.sin(math.radians(a)))], 1 * c.scale, '#1a4a2a')
    for k in range(30):
        a = math.radians(40 + k)
        c.col.line([(cx, cy), (cx + r * math.cos(a), cy - r * math.sin(a))], 2 * c.scale, GREEN, opacity=(k / 30) ** 2 * .6)
    c.col.circle(cx + r * .5 * math.cos(math.radians(60)), cy - r * .5 * math.sin(math.radians(60)), c.S(.015), AMBER)
    readout(c, .78, .2, 'RANGE', '41.2 km', GREEN)
    readout(c, .78, .45, 'BEARING', '060', GREEN)


def s_code(c):
    c.col.fill('#14171c')
    c.paint_map(c.glow, 1.0)
    rng = np.random.default_rng(c.seed)
    cols = ['#c678dd', '#61afef', '#98c379', '#e5c07b', '#abb2bf', '#56b6c2']
    for i in range(17):
        c.col.text(f'{i + 1:3d}', c.X(.01), c.Y(.06 + i * .055), c.ch * .04, '#4b5263', font='mono')
        x = c.X(.08) + c.cw * .03 * rng.integers(0, 4)
        for _ in range(rng.integers(1, 5)):
            w = c.cw * rng.uniform(.05, .18)
            c.col.rect(x, c.Y(.06 + i * .055) - c.ch * .03, w, c.ch * .03, cols[rng.integers(len(cols))], opacity=.9)
            x += w + c.cw * .015


def s_checklist(c):
    screen_base(c, 'CHECKLIST  -  TERMINAL COUNT')
    items = ['Range clear', 'Pad evacuated', 'Tanks pressurised', 'Flight computer armed', 'Crew strapped in', 'Snacks secured',
             'Dish locked on', 'Platform clamps released']
    for i, s in enumerate(items):
        y = c.Y(.2 + i * .1)
        done = i < 6
        c.col.rect(c.X(.04), y - c.ch * .05, c.S(.06), c.S(.06), GREEN if done else '#2a3a4a', r=c.S(.01))
        if done:
            c.col.line([(c.X(.045), y - c.ch * .02), (c.X(.06), y), (c.X(.09), y - c.ch * .06)], 2.5 * c.scale, '#06101a')
        c.col.text(s, c.X(.14), y, c.ch * .06, WHITE if done else '#7f97ad')


def s_dark(c):
    c.col.fill('#050c16')
    c.paint_map(c.glow, 1.0)
    c.paint_map(c.rough, .1)


def ticker(text, colour=AMBER):
    def f(c):
        c.col.fill('#06080a')
        c.col.text(text, c.X(.02), c.Y(.72), c.ch * .55, colour, font='mono', max_width=c.cw * .96)
        c.paint_map(c.glow, 1.0)
    return f


SCREENS = {'LaunchTelemetry': s_telemetry, 'OrbitMap': s_orbit, 'Countdown': s_countdown, 'Weather': s_weather,
           'TextConsole': s_console, 'PadCamera': s_pad_camera, 'KittenMedical': s_medical, 'IdleLogo': s_idle,
           'GroundTrack': s_ground_track, 'Propellant': s_propellant, 'CommsLink': s_comms, 'Trajectory': s_trajectory,
           'GoNoGo': s_gonogo, 'VabCamera': s_vab_camera, 'CadRover': s_cad, 'Spectrum': s_spectrum, 'Clocks': s_clocks,
           'Manifest': s_manifest, 'PowerGrid': s_power, 'CrewFeed': s_crew_feed, 'Radar': s_radar, 'CodeEditor': s_code,
           'Checklist': s_checklist, 'ScreenDark': s_dark,
           'TickerGo': ticker('MEOW SPACE CENTER  -  ALL STATIONS GO  -  T-00:09:12'),
           'TickerWeather': ticker('WX GO  WIND 12 KT 090  WINDOW 14:40 - 15:10 UTC', GREEN),
           'TickerStatus': ticker('PLATFORM AT PAD  CLAMPS ON  LOX 82 %  RP-1 97 %', CYAN),
           'TickerWelcome': ticker('WELCOME TO MEOW SPACE CENTER  -  PLEASE KEEP PAWS INSIDE', WHITE)}


# -- Signs -----------------------------------------------------------------------------------------------------------------------------
def sign_plate(text):
    left, right = text.startswith('< '), text.endswith(' >')
    body = text.strip('<> ')

    def f(c):
        c.col.fill('#1b3a5e')
        c.col.rect(c.X(.01), c.Y(.06), c.cw * .98, c.ch * .88, '#1f4470', r=c.S(.08))
        c.col.rect(c.X(.012), c.Y(.08), c.cw * .976, c.ch * .84, '#e9eef2', r=c.S(.08), width=2 * c.scale)
        x0, x1 = c.X(.05), c.X(.95)
        if left:
            arrow(c.col, c.X(.065), c.Y(.5), c.ch * .42, -1)
            x0 = c.X(.13)
        if right:
            arrow(c.col, c.X(.935), c.Y(.5), c.ch * .42, 1)
            x1 = c.X(.87)
        c.col.text(body, (x0 + x1) / 2, c.Y(.68), c.ch * .5, '#f2f5f8', font='bold', align='center', max_width=x1 - x0)
        c.paint_map(c.glow, .55)
        c.paint_map(c.rough, .35)
    return f


def arrow(cv, cx, cy, s, d):
    cv.polygon([(cx + d * s * .5, cy), (cx, cy - s * .45), (cx, cy - s * .18), (cx - d * s * .5, cy - s * .18),
                (cx - d * s * .5, cy + s * .18), (cx, cy + s * .18), (cx, cy + s * .45)], '#f2c418')


def sq_exit(c):
    c.col.fill('#127a3a')
    c.col.rect(c.X(.06), c.Y(.06), c.cw * .88, c.ch * .88, '#f0f4f0', r=c.S(.04), width=3 * c.scale)
    c.col.text('EXIT', c.X(.5), c.Y(.85), c.ch * .2, '#f0f4f0', font='bold', align='center')
    k = c.S(.1)
    x, y = c.X(.42), c.Y(.42)
    c.col.circle(x + k * .3, y - k * 1.6, k * .45, '#f0f4f0')
    for s in (-1, 1):
        c.col.polygon([(x + k * .3 + s * k * .4, y - k * 1.9), (x + k * .3 + s * k * .3, y - k * 2.4), (x + k * .3 + s * k * .05, y - k * 2.0)], '#f0f4f0')
    c.col.line([(x, y - k), (x - k * .3, y + k * .4)], k * .45, '#f0f4f0')
    c.col.line([(x - k * .3, y + k * .4), (x - k * 1.1, y + k * 1.4)], k * .3, '#f0f4f0')
    c.col.line([(x - k * .3, y + k * .4), (x + k * .5, y + k * 1.2), (x + k * .4, y + k * 1.9)], k * .3, '#f0f4f0')
    c.col.line([(x, y - k * .6), (x + k * .9, y - k * .1)], k * .25, '#f0f4f0')
    c.col.line([(x, y - k * .6), (x - k * .8, y - k * .9)], k * .25, '#f0f4f0')
    c.col.line([(x - k * .6, y + k * .5), (x - k * 1.5, y + k * .9)], k * .2, '#f0f4f0')        # the tail
    arrow(c.col, c.X(.78), c.Y(.3), c.S(.2), 1)
    c.paint_map(c.glow, .9)


def sq_danger(c):
    c.col.fill('#e8e6e0')
    c.col.rect(c.X(.05), c.Y(.08), c.cw * .9, c.ch * .32, '#151515')
    c.col.rect(c.X(.1), c.Y(.12), c.cw * .8, c.ch * .24, '#c4161c', r=c.S(.1))
    c.col.text('DANGER', c.X(.5), c.Y(.31), c.ch * .17, '#ffffff', font='bold', align='center')
    c.col.text('HAZARDOUS', c.X(.5), c.Y(.6), c.ch * .12, '#151515', font='bold', align='center')
    c.col.text('AREA', c.X(.5), c.Y(.76), c.ch * .12, '#151515', font='bold', align='center')
    c.col.text('KITTENS KEEP OUT', c.X(.5), c.Y(.9), c.ch * .07, '#151515', align='center')


def round_sign(colour, draw_fn, label):
    def f(c):
        c.col.fill('#e8e6e0')
        c.col.circle(c.X(.5), c.Y(.42), c.S(.34), colour)
        draw_fn(c, c.X(.5), c.Y(.42), c.S(.34))
        c.col.text(label, c.X(.5), c.Y(.92), c.ch * .1, '#151515', font='bold', align='center', max_width=c.cw * .9)
    return f


def _hardhat(c, x, y, r):
    c.col.polygon([(x + r * .6 * math.cos(a), y + r * .1 - r * .55 * math.sin(a)) for a in np.linspace(0, math.pi, 30)], '#ffffff')
    c.col.rect(x - r * .75, y + r * .08, r * 1.5, r * .14, '#ffffff', r=r * .05)


def _ears(c, x, y, r):
    c.col.arc(x, y + r * .1, r * .5, 20, 160, '#ffffff', r * .12)
    for s in (-1, 1):
        c.col.rect(x + s * r * .5 - r * .15, y, r * .3, r * .45, '#ffffff', r=r * .1)


def _extinguisher(c, x, y, r):
    c.col.rect(x - r * .22, y - r * .4, r * .44, r * 1.0, '#ffffff', r=r * .15)
    c.col.rect(x - r * .08, y - r * .6, r * .16, r * .22, '#ffffff')
    c.col.line([(x, y - r * .55), (x + r * .45, y - r * .3), (x + r * .5, y + r * .2)], r * .08, '#ffffff')


def sq_extinguisher(c):
    c.col.fill('#c4161c')
    _extinguisher(c, c.X(.5), c.Y(.45), c.S(.5))
    c.col.text('FIRE EXTINGUISHER', c.X(.5), c.Y(.92), c.ch * .08, '#ffffff', font='bold', align='center', max_width=c.cw * .9)


def sq_first_aid(c):
    c.col.fill('#127a3a')
    c.col.rect(c.X(.38), c.Y(.15), c.cw * .24, c.ch * .62, '#ffffff')
    c.col.rect(c.X(.19), c.Y(.34), c.cw * .62, c.ch * .24, '#ffffff')
    c.col.text('FIRST AID', c.X(.5), c.Y(.93), c.ch * .1, '#ffffff', font='bold', align='center')


def sq_parking(c):
    c.col.fill('#1f4f9a')
    c.col.rect(c.X(.06), c.Y(.06), c.cw * .88, c.ch * .88, '#ffffff', r=c.S(.06), width=4 * c.scale)
    c.col.text('P', c.X(.5), c.Y(.66), c.ch * .55, '#ffffff', font='bold', align='center')
    c.col.text('CARTS', c.X(.5), c.Y(.86), c.ch * .11, '#ffffff', font='bold', align='center')


def sq_no_step(c):
    c.col.fill('#9a9da0')
    c.col.text('NO', c.X(.5), c.Y(.45), c.ch * .3, '#1a1a1a', font='bold', align='center')
    c.col.text('STEP', c.X(.5), c.Y(.8), c.ch * .3, '#1a1a1a', font='bold', align='center')
    c.paint_map(c.glow, 0.0)


def sq_cryo(c):
    c.col.fill('#e8e6e0')
    triangle_sign(c.col, c.X(.5), c.Y(.47), c.S(.85), None)
    x, y, r = c.X(.5), c.Y(.55), c.S(.16)
    for k in range(3):
        a = k * math.pi / 3
        c.col.line([(x - r * math.cos(a), y - r * math.sin(a)), (x + r * math.cos(a), y + r * math.sin(a))], r * .12, '#151515')
    c.col.text('CRYOGENIC', c.X(.5), c.Y(.94), c.ch * .08, '#151515', font='bold', align='center')


def sq_floor(c):
    c.col.fill('#1f4470')
    c.col.text('1', c.X(.5), c.Y(.8), c.ch * .7, '#f2f5f8', font='mono', align='center')
    c.col.text('LEVEL', c.X(.5), c.Y(.2), c.ch * .1, '#f2c418', font='bold', align='center')


def sq_blank(c):
    brushed(c, '#a9adb1', .35)


def sq_high_voltage(c):
    c.col.fill('#e8e6e0')
    triangle_sign(c.col, c.X(.5), c.Y(.47), c.S(.85), None)
    bolt(c.col, c.X(.5), c.Y(.53), c.S(.32))
    c.col.text('HIGH VOLTAGE', c.X(.5), c.Y(.94), c.ch * .08, '#151515', font='bold', align='center')


def g_emblem(c):
    c.col.fill('#0e1a2c')
    emblem(c.col, c.X(.5), c.Y(.5), c.S(.48))
    c.paint_map(c.glow, .7)
    c.paint_map(c.rough, .35)


def g_wordmark(c):
    c.col.fill('#14284a')
    emblem(c.col, c.X(.11), c.Y(.5), c.S(.42))
    c.col.text('MEOW SPACE CENTER', c.X(.6), c.Y(.62), c.ch * .36, '#f2f5f8', font='bold', align='center', max_width=c.cw * .74)
    c.col.rect(c.X(.24), c.Y(.74), c.cw * .72, c.ch * .03, '#d8b040')
    c.col.text('AD ASTRA PER FELES', c.X(.6), c.Y(.9), c.ch * .11, '#d8b040', align='center')
    c.paint_map(c.glow, .7)


SIGNS = {'Emblem': g_emblem, 'Wordmark': g_wordmark, 'Exit': sq_exit, 'Danger': sq_danger, 'HighVoltage': sq_high_voltage,
         'HardHat': round_sign('#1f4f9a', _hardhat, 'HARD HAT'), 'HearingProtection': round_sign('#1f4f9a', _ears, 'EAR DEFENDERS'),
         'FireExtinguisher': sq_extinguisher, 'FirstAid': sq_first_aid, 'Parking': sq_parking, 'NoStep': sq_no_step,
         'Cryogenic': sq_cryo, 'FloorOne': sq_floor, 'BlankPlate': sq_blank}


def _sign_lookup(name):
    if name in SIGNS:
        return SIGNS[name]
    return sign_plate(materials.CELLS['Signs'][name].note)


# -- Foliage -----------------------------------------------------------------------------------------------------------------------------
def leaf_poly(cx, cy, length, width, angle, n=14, tip=1.0):
    """A leaf outline from base (cx, cy) along angle (degrees, y up), length and half width in px."""
    a = math.radians(angle)
    d, s = (math.cos(a), -math.sin(a)), (math.sin(a), math.cos(a))
    pts = []
    for side in (1, -1):
        rng_ = range(n + 1) if side == 1 else range(n, -1, -1)
        for i in rng_:
            t = i / n
            w = width * math.sin(math.pi * t ** (.8 * tip)) * (1 - .2 * t)
            pts.append((cx + d[0] * length * t + s[0] * w * side, cy + d[1] * length * t + s[1] * w * side))
    return pts


def foliage_base(c):
    c.col.img[...] = 0
    c.col.img[..., :3] = C.hexc('#3e5a2a')          # colour under the cut-out edges
    c.paint_map(c.rough, .55)


def _shade(hexcol, k):
    r, g, b = (int(hexcol[i:i + 2], 16) for i in (1, 3, 5))
    f = (lambda x: min(255, int(x + (255 - x) * k))) if k > 0 else (lambda x: max(0, int(x * (1 + k))))
    return '#%02x%02x%02x' % (f(r), f(g), f(b))


def leaf(c, x, y, L, W, a, col, vein=True, tip=1.0, n=14):
    """One leaf with light from one side: the far half a little lighter, the base darker, a pale midrib, a dark rim."""
    poly = leaf_poly(x, y, L, W, a, n=n, tip=tip)
    c.col.polygon(poly, _shade(col, -.25 if L > 40 else -.1))  # rim
    inner = leaf_poly(x, y, L * .98, W * (.85 if L > 40 else .7), a, n=n, tip=tip)
    c.col.polygon(inner, col)
    half = inner[:len(inner) // 2 + 1]
    c.col.polygon(half + [(x, y)], _shade(col, .18), opacity=.7)
    ar = math.radians(a)
    c.col.polygon(leaf_poly(x, y, L * .35, W * .7, a, n=8), _shade(col, -.18), opacity=.5)
    if vein and L > 12:
        c.col.line([(x, y), (x + L * .9 * math.cos(ar), y - L * .9 * math.sin(ar))], max(1, W * .07), '#b4c884', opacity=.55)
    c.hgt.polygon(poly, (.7, .7, .7, 1))


def leaves(c, shapes, colours, vein=True):
    rng = np.random.default_rng(c.seed)
    for (x, y, L, W, a) in shapes:
        leaf(c, x, y, L, W, a, colours[rng.integers(len(colours))], vein)


def twig(c, rng, x0, y0, ang, length, n_leaves, leaf_len, leaf_w, colours, width, vein=True, curl=0.0, spread=(35, 60)):
    """A stem from (x0, y0) along ang (degrees, y up) with leaves alternating along it, the last at the tip."""
    pts, a = [(x0, y0)], math.radians(ang)
    for i in range(1, 13):
        a += math.radians(curl) + rng.normal(0, .06)
        x, y = pts[-1]
        pts.append((x + length / 12 * math.cos(a), y - length / 12 * math.sin(a)))
    c.col.line(pts, width, '#5a4630')
    for k in range(n_leaves):
        t = .25 + .75 * k / max(1, n_leaves - 1)
        i = min(11, int(t * 12))
        (x, y), (x2, y2) = pts[i], pts[i + 1]
        sa = math.degrees(math.atan2(-(y2 - y), x2 - x))
        side = 1 if k % 2 else -1
        la = sa + side * rng.uniform(*spread) if k < n_leaves - 1 else sa
        s_ = rng.uniform(.8, 1.15) * (1 - .25 * abs(t - .6))
        leaf(c, x, y, leaf_len * s_, leaf_w * s_, la, colours[rng.integers(len(colours))], vein)
    return pts


def f_palm(c):
    """Cabbage palm fan: leaflets split at their tips, folded (two tones), a few broken and hanging."""
    foliage_base(c)
    rng = np.random.default_rng(c.seed)
    cx, cy = c.X(.5), c.Y(.95)
    for k in range(-11, 12):
        a = 90 + k * 7.2 + rng.normal(0, 1.2)
        L = c.S(.86) * (1 - abs(k) * .035) * rng.uniform(.9, 1.0)
        col = '#4f7a33' if k % 2 else '#5d8a3a'
        c.col.polygon(leaf_poly(cx, cy, L, c.S(.02), a, tip=.6), _shade(col, -.2))
        c.col.polygon(leaf_poly(cx, cy, L * .98, c.S(.011), a + .6, tip=.6), _shade(col, .12))
        ar = math.radians(a)
        tx, ty = cx + L * .7 * math.cos(ar), cy - L * .7 * math.sin(ar)
        for s_ in (-1, 1):                                           # split tips
            c.col.polygon(leaf_poly(tx, ty, L * .32, c.S(.008), a + s_ * 9, tip=.5), col)
    c.col.circle(cx, cy, c.S(.04), '#6a5a3a')


def f_broad(c):
    """A shrub twig: three stems, 15 glossy leaves."""
    foliage_base(c)
    rng = np.random.default_rng(c.seed)
    cols = ['#2f5a24', '#3d6b2c', '#4b7a34', '#285020']
    for ang, ln, n in ((70, .75, 6), (105, .7, 5), (40, .6, 4)):
        twig(c, rng, c.X(.42), c.Y(.97), ang, c.S(ln), n, c.S(.2), c.S(.075), cols, c.S(.008))


def f_oak(c):
    """A live oak twig: a forked branchlet with five sprigs of 14 to 18 small leathery leaves, gaps between them."""
    foliage_base(c)
    rng = np.random.default_rng(c.seed)
    cols = ['#2a4220', '#34502a', '#3f5c2e', '#4a6a36', '#3a5428']
    base = (c.X(.5), c.Y(.98))
    for ang, ln in ((92, .95), (58, .8), (124, .8), (28, .55), (154, .55)):
        a = math.radians(ang)
        mid = (base[0] + c.S(ln) * .25 * math.cos(a), base[1] - c.S(ln) * .25 * math.sin(a))
        c.col.line([base, mid], c.S(.012), '#4a3a2a')
        twig(c, rng, mid[0], mid[1], ang + rng.normal(0, 8), c.S(ln) * .72, rng.integers(12, 17), c.S(.075), c.S(.03), cols,
             c.S(.005), vein=False, curl=rng.normal(0, 1.5), spread=(55, 85))


def f_spanish_moss(c):
    """Spanish moss: grey-green strands hanging from the top edge in a loose curtain, longest in the middle."""
    c.col.img[...] = 0
    c.col.img[..., :3] = C.hexc('#7d8670')
    c.paint_map(c.rough, .85)
    rng = np.random.default_rng(c.seed)
    for _ in range(70):
        x = c.X(rng.uniform(.08, .92))
        L = c.S(rng.uniform(.35, .9)) * (1 - .5 * abs((x - c.X(.5)) / c.S(.5)))
        ph, amp = rng.uniform(0, 6), c.S(rng.uniform(.01, .035))
        drift = c.S(.03) * rng.normal()
        pts = [(x + amp * math.sin(ph + t * 9) + drift * t, c.Y(.01) + L * t) for t in np.linspace(0, 1, 18)]
        c.col.line(pts, max(1.2, c.S(rng.uniform(.002, .005))), ['#8a9278', '#9aa088', '#737c64', '#a4a890'][rng.integers(4)])
        for t in np.linspace(.2, .9, 4):                             # little side curls
            i = int(t * 17)
            x2, y2 = pts[i]
            c.col.line([(x2, y2), (x2 + c.S(.03) * rng.choice((-1, 1)), y2 + c.S(.04))], 1.2, '#8a9278')


def f_pine(c):
    foliage_base(c)
    cx, cy = c.X(.5), c.Y(.98)
    c.col.line([(cx, cy), (cx, c.Y(.1))], c.S(.02), '#5a4630')
    rng = np.random.default_rng(c.seed)
    for _ in range(420):
        t = rng.uniform(.05, .95)
        y = c.Y(.1) + (cy - c.Y(.1)) * t
        a = math.radians(rng.uniform(20, 160))
        L = c.S(rng.uniform(.12, .3)) * (1 - .4 * abs(t - .5))
        c.col.line([(cx, y), (cx + L * math.cos(a) * rng.choice((-1, 1)), y - L * math.sin(a) * .6)], max(1, c.S(.004)),
                   ['#3c5a2c', '#4a6a34', '#2e4a24'][rng.integers(3)])


def f_fern(c):
    foliage_base(c)
    x0, y0 = c.X(.15), c.Y(.92)
    pts = [(x0 + c.S(.75) * t, y0 - c.S(.85) * t + c.S(.12) * math.sin(t * 3)) for t in np.linspace(0, 1, 30)]
    c.col.line(pts, c.S(.008), '#4a6a2a')
    for i in range(1, 29):
        (x, y), (x2, y2) = pts[i], pts[i + 1]
        a = math.degrees(math.atan2(-(y2 - y), x2 - x))
        L = c.S(.22) * (1 - i / 30) ** .6
        for s in (-1, 1):
            leaf(c, x, y, L, L * .14, a + s * 70, '#4f7f30' if i % 2 else '#5c8a38', vein=False, n=8)


def f_monstera(c):
    foliage_base(c)
    cx, cy = c.X(.5), c.Y(.92)
    c.col.polygon(leaf_poly(cx, cy, c.S(.85), c.S(.36), 90, n=24, tip=.8), '#24502a')
    holes = draw.Canvas(c.w, c.h)
    for k in range(1, 7):
        t = k / 7.5
        y = cy - c.S(.85) * t
        reach = c.S(.36) * math.sin(math.pi * t ** .8) * (1 - .2 * t)
        for s in (-1, 1):
            holes.polygon(leaf_poly(cx + s * reach * 1.1, y - c.S(.01), reach * .75, c.S(.018), 90 + s * 80, n=6), '#ffffff')
        if 1 < k < 6:
            for s in (-1, 1):
                holes.circle(cx + s * reach * .2, y - c.S(.04), c.S(.022), '#ffffff')
    c.col.img[..., 3] *= 1 - holes.img[..., 3]
    c.col.line([(cx, cy), (cx, cy - c.S(.8))], c.S(.01), '#8aa860')


def f_ivy(c):
    foliage_base(c)
    pts = [(c.X(.5 + .08 * math.sin(t * 9)), c.Y(.02 + .96 * t)) for t in np.linspace(0, 1, 40)]
    c.col.line(pts, c.S(.008), '#4a5a2a')
    rng = np.random.default_rng(c.seed)
    for i, (x, y) in enumerate(pts[::2]):
        a = rng.uniform(200, 340) if i % 2 else rng.uniform(-160, -20)
        leaf(c, x, y, c.S(.16), c.S(.07), a, ['#3c6a2a', '#4e7a34', '#5c8a3e'][i % 3], tip=1.2)


def f_grass(c):
    foliage_base(c)
    rng = np.random.default_rng(c.seed)
    for _ in range(90):
        x = c.X(rng.uniform(.1, .9))
        h = c.S(rng.uniform(.4, .95))
        lean = rng.uniform(-.3, .3)
        c.col.polygon([(x - c.S(.008), c.Y(1)), (x + c.S(.008), c.Y(1)), (x + lean * h, c.Y(1) - h)],
                      ['#5a7a34', '#6a8a3c', '#4a6a2c', '#8a8a4a'][rng.integers(4)])


def f_flowers(c):
    foliage_base(c)
    f_broad(c)
    rng = np.random.default_rng(c.seed + 5)
    for _ in range(40):
        x, y, r = c.X(rng.uniform(.1, .9)), c.Y(rng.uniform(.1, .9)), c.S(rng.uniform(.02, .04))
        col = ['#d83a3a', '#f0c030', '#f4f0e8', '#d86ab0'][rng.integers(4)]
        for k in range(5):
            a = k * math.tau / 5
            c.col.circle(x + r * math.cos(a), y + r * math.sin(a), r * .6, col)
        c.col.circle(x, y, r * .4, '#f0d040')


def f_boxwood(c):
    foliage_base(c)
    rng = np.random.default_rng(c.seed)
    c.col.circle(c.X(.5), c.Y(.5), c.S(.45), '#2a4220')
    shapes = [(c.X(.5) + c.S(.45) * math.sqrt(r) * math.cos(a), c.Y(.5) + c.S(.45) * math.sqrt(r) * math.sin(a), c.S(.05), c.S(.02), rng.uniform(0, 360))
              for r, a in zip(rng.random(500), rng.uniform(0, math.tau, 500))]
    leaves(c, shapes, ['#2e4a24', '#3c5a2c', '#4a6a34'], vein=False)


def f_bromeliad(c):
    foliage_base(c)
    cx, cy = c.X(.5), c.Y(.55)
    for k in range(14):
        a = k * 360 / 14
        c.col.polygon(leaf_poly(cx, cy, c.S(.45), c.S(.06), a, tip=.7), '#3e6a30' if k % 2 else '#4c7a38')
    for k in range(7):
        c.col.polygon(leaf_poly(cx, cy, c.S(.18), c.S(.05), k * 360 / 7 + 20), '#c8283a')


def f_bark(c):
    surface(c, '#5a4a3c', .9, mottle=.1)
    ridges = C.fbm(c.u, c.v, (max(1, int(c.w / 40)), max(1, int(c.h / 160))), 4, c.seed)
    c.tone('#5a4a3c', .35, ridges)
    c.col.img[..., 3] = 1
    c.paint_map(c.hgt, .5 + (ridges - .5) * .8)


def f_palm_trunk(c):
    surface(c, '#7a6a55', .9, mottle=.1)
    scars = np.sin(c.v * c.h / (c.ppm * .12) * math.tau) * .5 + .5
    c.tone('#7a6a55', .3, scars)
    c.col.img[..., 3] = 1
    c.paint_map(c.hgt, .5 + scars * .4)


def f_moss(c):
    surface(c, '#3f5a2a', .95, mottle=.15, grain=.2, bump=.002)
    c.col.img[..., 3] = 1


def f_hedge(c):
    f_boxwood(c)
    under = draw.Canvas(c.w, c.h, '#24381c')
    a = c.col.img[..., 3:]
    c.col.img[..., :3] = c.col.img[..., :3] * a + under.img[..., :3] * (1 - a)
    c.col.img[..., 3] = 1


FOLIAGE = {'PalmFrond': f_palm, 'BroadLeaves': f_broad, 'OakLeaves': f_oak, 'PineNeedles': f_pine, 'Fern': f_fern,
           'Monstera': f_monstera, 'Ivy': f_ivy, 'GrassTuft': f_grass, 'Flowers': f_flowers, 'Boxwood': f_boxwood,
           'Bromeliad': f_bromeliad, 'SpanishMoss': f_spanish_moss, 'Bark': f_bark, 'PalmTrunk': f_palm_trunk, 'Moss': f_moss, 'Hedge': f_hedge}


# -- assembly ----------------------------------------------------------------------------------------------------------------------------
DRAWERS = {'Props': PROPS, 'Screens': SCREENS, 'Signs': None, 'Foliage': FOLIAGE}


def fallback(c):
    surface(c, '#808080', .6)
    c.col.text(c.name, c.X(.5), c.Y(.5), c.ch * .1, '#202020', align='center', max_width=c.cw * .9)


def build(atlas, scale=1.0):
    size = int(materials.TABLE[atlas][1] * scale)
    maps = {k: np.zeros((size, size, n), np.float32) for k, n in (('col', 4), ('h', 1), ('rough', 1), ('metal', 1), ('glow', 1))}
    maps['h'][...] = .5
    maps['rough'][...] = .6
    cores = []
    for name, cell in materials.CELLS[atlas].items():
        u0, v0, u1, v1 = cell.rect
        x0, y0 = int(round(u0 * size)), int(round((1 - v1) * size))
        w, h = int(round((u1 - u0) * size)), int(round((v1 - v0) * size))
        c = Cell(atlas, name, w, h, scale)
        fn = _sign_lookup(name) if atlas == 'Signs' else DRAWERS[atlas].get(name, fallback)
        fn(c)
        layers = dict(col=c.col.img, h=c.hgt.img[..., :1], rough=c.rough.img[..., :1], metal=c.metal.img[..., :1], glow=c.glow.img[..., :1])
        # the gutter goes in first, everywhere it fits
        xa, ya, xb, yb = max(x0 - G, 0), max(y0 - G, 0), min(x0 + w + G, size), min(y0 + h + G, size)
        for k, a in layers.items():
            maps[k][ya:yb, xa:xb] = a[ya - (y0 - G):yb - (y0 - G), xa - (x0 - G):xb - (x0 - G)]
        cores.append((x0, y0, w, h, layers))
        print('CELL', atlas, name, flush=True)
    for x0, y0, w, h, layers in cores:
        for k, a in layers.items():
            maps[k][y0:y0 + h, x0:x0 + w] = a[G:G + h, G:G + w]
    return maps, size


def finish(atlas, maps, size, out_dir):
    col = maps['col'][..., :3]
    alpha = maps['col'][..., 3]
    hgt = (maps['h'][..., 0] - .5) * HSCALE
    normal = C.normal_from_height(hgt, .002, wrap=False)          # about 2 mm a texel in the cells
    ao = C.cavity(hgt, 3, wrap=False)
    out = dict(Diffuse=col, Normal=normal, ORM=C.orm(ao, maps['rough'][..., 0], maps['metal'][..., 0]))
    if 'Emissive' in materials.maps(atlas):
        glow = maps['glow'][..., 0]
        emis = col * glow[..., None]
        ea = np.ones((size, size), np.float32)
        for name, cell in materials.CELLS[atlas].items():
            if cell.glow == 'night':
                u0, v0, u1, v1 = cell.rect
                ea[int(round((1 - v1) * size)):int(round((1 - v0) * size)), int(round(u0 * size)):int(round(u1 * size))] = 0
        out['Emissive'] = np.concatenate([emis, ea[..., None]], -1)
    if 'Alpha' in materials.maps(atlas):
        a = alpha.copy()
        for name, cell in materials.CELLS[atlas].items():
            if name in ('Bark', 'PalmTrunk', 'Moss', 'Hedge'):
                u0, v0, u1, v1 = cell.rect
                a[int(round((1 - v1) * size)):int(round((1 - v0) * size)), int(round(u0 * size)):int(round(u1 * size))] = 1
        out['Alpha'] = a
        # colour under transparent texels: grow the leaves' colour outward so mips do not pull in black
        out['Diffuse'] = bleed(col, a > .5)
    for which, img in out.items():
        path = Path(out_dir) / f'{materials.tex_name(atlas, which)}.png'
        C.write_png(path, img)
        print('WROTE', path.name, flush=True)


def bleed(col, mask, steps=12):
    m = mask.copy()
    col = col.copy()
    for _ in range(steps):
        acc = np.zeros_like(col)
        cnt = np.zeros(m.shape, np.float32)
        for sh in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            mm = np.roll(m, sh, (0, 1))
            acc += np.roll(col, sh, (0, 1)) * mm[..., None]
            cnt += mm
        grow = ~m & (cnt > 0)
        col[grow] = acc[grow] / cnt[grow][:, None]
        m |= grow
    col[~m] = col[m].mean(0) if m.any() else col[~m]
    return col


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('atlases', nargs='*')
    a.add_argument('--out', default='')
    a.add_argument('--scale', type=float, default=1.0)
    a = a.parse_args(argv)
    out = Path(a.out).resolve() if a.out else C.TEXTURES
    for atlas in a.atlases or materials.SHARED_ATLASES:
        maps, size = build(atlas, a.scale)
        finish(atlas, maps, size, out)


main()
