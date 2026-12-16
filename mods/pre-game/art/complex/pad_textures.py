"""Paints the launch pad's own atlases, procedurally (numpy, no photograph pixels):

  Complex_Pad_{Diffuse,Normal,ORM,Emissive}.png        8 x 8 cells of 256 px, the surfaces of pad_util.SURF
  Complex_PadDecals_{Diffuse,Normal,ORM,Alpha}.png     the overlay rectangles of pad_util.DECALS

    <blender>/5.3/python/bin/python.exe pad_textures.py [--size 2048]

Deflector plates: dark mill-scale steel, rust blooms, bolt holes along the top, heat tint and soot on the plates the
flame strikes. Painted steel: worn edges, grime, speckle. Insulated tanks: white with frost and meltwater stains. Lamp
lenses glow after dusk (Emissive alpha 0); nothing glows by day. Overlays: scorch fans, wall and floor soot fading east,
stains, drips, a patch, oil, painted ring, digits, hazard and walkway lines, tyre tracks, 'LC-1', spalled brick."""
import math
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout  # noqa: E402
import pad_util as U  # noqa: E402

C = 256                                                # cell size of the Pad atlas


# -- small tools ------------------------------------------------------------------------------------------------------------
def hexc(h):
    return np.array([int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)


def noise(h, w, scale, rng):
    """Smooth value noise in [0, 1], features about `scale` px."""
    gh, gw = int(h / scale) + 3, int(w / scale) + 3
    g = rng.random((gh, gw)).astype(np.float32)
    y = np.arange(h, dtype=np.float32) / scale
    x = np.arange(w, dtype=np.float32) / scale
    iy, ix = y.astype(int), x.astype(int)
    fy, fx = y - iy, x - ix
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    a = g[iy][:, ix]
    b = g[iy][:, ix + 1]
    c = g[iy + 1][:, ix]
    d = g[iy + 1][:, ix + 1]
    top = a + (b - a) * fx[None, :]
    bot = c + (d - c) * fx[None, :]
    return top + (bot - top) * fy[:, None]


def fbm(h, w, scale, rng, octaves=4, gain=.5):
    out, amp, tot = np.zeros((h, w), np.float32), 1.0, 0.0
    for k in range(octaves):
        out += amp * noise(h, w, max(1.0, scale / 2 ** k), rng)
        tot += amp
        amp *= gain
    return out / tot


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def write_png(path, arr):
    """arr: h x w x (3 or 4) floats 0..1, row 0 at the top."""
    a = (np.clip(arr, 0, 1) * 255 + .5).astype(np.uint8)
    h, w, c = a.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, w * c)], axis=1).tobytes()

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    colour = 6 if c == 4 else 2
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, colour, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))
    print('WROTE', path.name, f'{w}x{h}', flush=True)


def normals(height, strength):
    gx = np.roll(height, -1, 1) - np.roll(height, 1, 1)
    gy = np.roll(height, 1, 0) - np.roll(height, -1, 0)          # rows run down, v runs up
    n = np.stack([-gx * strength, -gy * strength, np.ones_like(height)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * .5 + .5


def edge_mask(h, w, width):
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    d = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y))
    return 1 - smooth(0, width, d)


# -- one cell ---------------------------------------------------------------------------------------------------------------
class Cell:
    def __init__(self, base, rough=.6, metal=0.0):
        self.col = np.ones((C, C, 3), np.float32) * hexc(base)
        self.h = np.zeros((C, C), np.float32)
        self.rough = np.full((C, C), rough, np.float32)
        self.metal = np.full((C, C), metal, np.float32)
        self.ao = np.ones((C, C), np.float32)
        self.emit = np.zeros((C, C, 4), np.float32)

    def mix(self, colour, amount, rough=None, metal=None):
        a = np.clip(amount, 0, 1)[..., None]
        col = colour if isinstance(colour, np.ndarray) and colour.ndim == 3 else hexc(colour) if isinstance(colour, str) else colour
        self.col = self.col * (1 - a) + col * a
        if rough is not None:
            self.rough = self.rough * (1 - a[..., 0]) + rough * a[..., 0]
        if metal is not None:
            self.metal = self.metal * (1 - a[..., 0]) + metal * a[..., 0]


def painted(base, rng, grime='#5a554c', wear=.25, rough=.55, metal=.05, under='#6b6c6a'):
    c = Cell(base, rough, metal)
    m = fbm(C, C, 90, rng)
    c.col *= (.92 + .16 * m)[..., None]
    c.mix(grime, smooth(.55, .85, fbm(C, C, 60, rng)) * .35, rough=.75)
    streak = fbm(C // 8, C, 30, rng, 3)
    streak = np.repeat(streak, 8, axis=0)
    c.mix(grime, smooth(.6, .9, streak) * .22)
    chip = smooth(1 - wear * .25 - 1e-3, 1, fbm(C, C, 14, rng, 3)) * edge_mask(C, C, 26)
    c.mix(under, chip, rough=.5, metal=.5)
    spk = rng.random((C, C)) > .996
    c.mix(grime, spk.astype(np.float32) * .5)
    c.h += fbm(C, C, 10, rng, 2) * .3 - chip * .5
    return c


def plate(k, rng):
    """Deflector plate variant k: 0-7 rusty, 8-15 mixed, 16-23 burnt by the flame."""
    c = Cell('#5f5851', .55, .6)
    scale = fbm(C, C, 70, rng)
    c.col *= (.85 + .3 * scale)[..., None]
    c.mix('#3a3836', smooth(.5, .8, fbm(C, C, 25, rng)) * .5)
    rust_amt = (.85 if k < 8 else .6 if k < 16 else .15) + rng.uniform(-.1, .1)
    if rng.random() < .12 and k < 16:
        rust_amt = 1.4                                    # a few plates nearly all orange, as in the photographs
    rust = smooth(1 - rust_amt * .6, 1.05 - rust_amt * .3, fbm(C, C, 34, rng, 5))
    rcol = np.stack([np.full((C, C), x) for x in hexc('#8b4c22')], -1) * (.75 + .5 * fbm(C, C, 12, rng, 3))[..., None]
    c.mix(rcol, rust * .95, rough=.9, metal=.05)
    c.mix('#b3672a', smooth(.75, .95, fbm(C, C, 8, rng, 2)) * rust * .6)
    # drips from the cleats along the bottom edge
    y, x = np.mgrid[0:C, 0:C].astype(np.float32)
    drip = smooth(.6, 1, np.repeat(noise(1, C, 6, rng), C, 0)) * smooth(C * .55, C, y)
    c.mix('#9a5524', drip * .55 * (k < 16), rough=.9, metal=.05)
    if k >= 16:                                           # heat tint and soot
        tint = fbm(C, C, 50, rng)
        blue = np.stack([.2 + .06 * tint, .2 + .05 * tint, .24 + .1 * tint], -1)
        c.mix(blue, smooth(.35, .75, fbm(C, C, 45, rng)) * .45, rough=.45, metal=.7)
        c.mix('#1a1613', smooth(.3, .75, fbm(C, C, 30, rng)) * .75, rough=.8, metal=.2)
        c.mix('#4a3f3a', smooth(.72, .9, fbm(C, C, 20, rng)) * .35)
        c.mix('#7a4424', smooth(.8, .95, fbm(C, C, 14, rng)) * .4, rough=.9, metal=.05)
    # edges darker and a little beaten, bolt holes along the top and one side
    c.ao *= 1 - edge_mask(C, C, 10) * .45
    for cx in np.linspace(24, C - 24, 6):
        for cy in (14,):
            d = np.hypot(x - cx, y - cy)
            hole = smooth(6, 4, d)
            ring = smooth(9, 6.5, d) - hole
            c.mix('#0d0c0b', hole)
            c.mix('#9b9690', ring * .35, rough=.4, metal=.8)
            c.h -= hole * 2
    scratch = (np.abs(np.sin((x * .7 + y * .2) * .3 + fbm(C, C, 40, rng) * 30)) > .995).astype(np.float32)
    c.mix('#8f8a84', scratch * .4 * (k < 16), rough=.35, metal=.9)
    c.h += fbm(C, C, 6, rng, 3) * .8 + rust * .6
    return c


def frost(rng):
    c = Cell('#ecebe6', .8, 0)
    c.col *= (.94 + .08 * fbm(C, C, 80, rng))[..., None]
    y, x = np.mgrid[0:C, 0:C].astype(np.float32)
    runs = np.repeat(fbm(1, C, 5, rng, 2), C, 0)
    c.mix('#b9b4a5', smooth(.62, .85, runs) * smooth(.2, 1, fbm(C, C, 40, rng)) * .55)
    c.mix('#d6e2ea', smooth(.6, .8, fbm(C, C, 30, rng)) * .6, rough=.95)        # frost bloom, bluish
    c.mix('#8d8577', smooth(.8, .95, fbm(C, C, 18, rng)) * .3)
    c.h += fbm(C, C, 8, rng, 3) * .6
    return c


def hazard(rng):
    c = Cell('#d8a520', .6, 0)
    y, x = np.mgrid[0:C, 0:C].astype(np.float32)
    band = ((x + y) / (C / 2)) % 1 < .5
    c.mix('#1a1a1a', band.astype(np.float32))
    c.mix('#6b665c', smooth(.65, .9, fbm(C, C, 20, rng)) * .45, rough=.8)
    return c


def lamp(colour, glow, rng, rows=3):
    c = Cell(colour, .15, 0)
    y, x = np.mgrid[0:C, 0:C].astype(np.float32)
    grid = ((x % (C / 4) < 4) | (y % (C / rows) < 4)).astype(np.float32)
    rim = edge_mask(C, C, 18)
    c.mix('#2b2b2b', np.maximum(grid * .7, rim), rough=.5, metal=.5)
    e = hexc(glow) * (1 - np.maximum(grid, rim))[..., None]
    c.emit[..., :3] = e
    c.emit[..., 3] = 0.0                                  # after dusk only
    return c


def stripes_u(colours, rng):
    c = Cell(colours[0], .8, 0)
    y, x = np.mgrid[0:C, 0:C].astype(np.float32)
    k = (x / (C / len(colours))).astype(int) % len(colours)
    for i, col in enumerate(colours):
        c.mix(col, (k == i).astype(np.float32))
    c.mix('#5c564c', smooth(.6, .85, fbm(C, C, 30, rng)) * .3)
    return c


def build_pad(rng):
    cells = {}
    first, count = U.SURF['Plate'][:2]
    for k in range(count):
        cells[first + k] = plate(k, rng)
    S = U.SURF
    cells[S['WhitePaint'][0]] = painted('#e6e4dd', rng, wear=.2)
    cells[S['WhitePaint'][0] + 1] = painted('#dcdad2', rng, wear=.35, grime='#6a6255')
    cells[S['GreyPaint'][0]] = painted('#878c91', rng, wear=.3, rough=.55, metal=.15)
    g = painted('#a6aaa7', rng, wear=0, rough=.42, metal=.75, grime='#6f706c')
    g.mix('#c6c9c6', smooth(.55, .75, fbm(C, C, 6, rng, 2)) * .4)              # spangle
    cells[S['Galvanised'][0]] = g
    cells[S['YellowPaint'][0]] = painted('#d6a21c', rng, wear=.45, grime='#4f4636')
    cells[S['OrangePaint'][0]] = painted('#cf5a26', rng, wear=.35)
    cells[S['RedPaint'][0]] = painted('#a0251f', rng, wear=.3)
    r = Cell('#1f1f20', .9, 0)
    r.mix('#3a3936', smooth(.5, .9, fbm(C, C, 40, rng)) * .5)
    cells[S['Rubber'][0]] = r
    cells[S['Frost'][0]] = frost(rng)
    cells[S['Frost'][0] + 1] = frost(rng)
    rs = Cell('#6a3f22', .85, .1)
    rs.mix('#3f2a1c', smooth(.4, .8, fbm(C, C, 30, rng)) * .7)
    rs.mix('#a4612c', smooth(.7, .9, fbm(C, C, 10, rng)) * .5)
    rs.h += fbm(C, C, 6, rng) * .8
    cells[S['RustSteel'][0]] = rs
    st = Cell('#b8bbbd', .28, .95)
    st.col *= (.92 + .1 * np.repeat(noise(1, C, 2, rng), C, 0))[..., None]
    st.mix('#7d7a73', smooth(.6, .9, fbm(C, C, 50, rng)) * .3, rough=.5)
    cells[S['Stainless'][0]] = st
    cells[S['DarkSteel'][0]] = painted('#3d4043', rng, wear=.3, rough=.55, metal=.45, grime='#262422', under='#77736b')
    ch = Cell('#7b7e7f', .5, .7)
    y, x = np.mgrid[0:C, 0:C].astype(np.float32)
    lug = ((np.abs(((x + y) % 32) - 16) < 3) & (np.abs(((x - y) % 32) - 16) < 10)).astype(np.float32)
    ch.h += lug * 2
    ch.mix('#a7a9a8', lug * .5, rough=.35)
    ch.mix('#4d4943', smooth(.5, .85, fbm(C, C, 40, rng)) * .55, rough=.8, metal=.3)
    ch.mix('#7a4c2a', smooth(.75, .92, fbm(C, C, 20, rng)) * .4, rough=.9, metal=.1)
    cells[S['Chequer'][0]] = ch
    cells[S['SignWhite'][0]] = painted('#f0efea', rng, wear=.05)
    cells[S['SignBlue'][0]] = painted('#1e4f8f', rng, wear=.1)
    cells[S['Lamp'][0]] = lamp('#f3e7c8', '#ffe2a8', rng)
    cells[S['RedLamp'][0]] = lamp('#b3201a', '#ff2a10', rng, rows=1)
    gl = Cell('#151b21', .05, .2)
    gl.mix('#4c5a66', smooth(.2, 1, 1 - np.mgrid[0:C, 0:C][0] / C) * .35)
    gl.mix('#6a6458', smooth(.7, .9, fbm(C, C, 30, rng)) * .25, rough=.4)
    cells[S['Glass'][0]] = gl
    cells[S['Hazard'][0]] = hazard(rng)
    lv = Cell('#5b5f63', .55, .4)
    slat = (np.mgrid[0:C, 0:C][0] % 24) / 24
    lv.col *= (.45 + .7 * smooth(0, .6, slat))[..., None]
    lv.h += slat * 3
    cells[S['Louvre'][0]] = lv
    cells[S['Windsock'][0]] = stripes_u(['#e2551f', '#efede6', '#e2551f', '#efede6', '#e2551f'], rng)
    so = Cell('#2a2420', .75, .25)
    so.mix('#14110f', smooth(.3, .8, fbm(C, C, 40, rng)) * .8)
    so.mix('#5a4a3a', smooth(.75, .9, fbm(C, C, 12, rng)) * .3)
    cells[S['Soot'][0]] = so
    co = Cell('#b4b0a7', .88, 0)
    co.col *= (.88 + .2 * fbm(C, C, 50, rng))[..., None]
    co.mix('#6f6a60', smooth(.6, .9, fbm(C, C, 25, rng)) * .3)
    co.h += fbm(C, C, 4, rng, 2) * .6
    cells[S['Concrete'][0]] = co
    cells[S['BlueSteel'][0]] = painted('#2f5e8c', rng, wear=.3)
    cells[S['Cable'][0]] = painted('#2b2b2c', rng, wear=0, rough=.6, metal=.4)

    N = U.GRID * C
    D = np.full((N, N, 3), .5, np.float32)
    H = np.zeros((N, N), np.float32)
    ORM = np.zeros((N, N, 3), np.float32)
    ORM[..., 0], ORM[..., 1] = 1, .6
    E = np.zeros((N, N, 4), np.float32)
    for i, c in cells.items():
        col, row = i % U.GRID, i // U.GRID
        ys, xs = slice(row * C, (row + 1) * C), slice(col * C, (col + 1) * C)
        D[ys, xs] = np.clip(c.col * c.ao[..., None], 0, 1)
        H[ys, xs] = c.h
        ORM[ys, xs, 0], ORM[ys, xs, 1], ORM[ys, xs, 2] = c.ao, np.clip(c.rough, .03, 1), np.clip(c.metal, 0, 1)
        E[ys, xs] = c.emit
    return D, normals(H, .35), ORM, E


# -- overlays -----------------------------------------------------------------------------------------------------------------
GLYPHS = {
    'L': [[(0, 1), (0, 0), (.55, 0)]],
    'C': [[(.6 * .5 + .5 * .55 * math.cos(a), .5 + .5 * math.sin(a)) for a in np.linspace(math.radians(50), math.radians(310), 12)]],
    '-': [[(.08, .45), (.48, .45)]],
    '1': [[(.1, .78), (.32, 1), (.32, 0)], [(.08, 0), (.56, 0)]],
    '2': [[(.04, .78), (.14, .95), (.3, 1), (.46, .95), (.55, .78), (.5, .6), (0, 0), (.58, 0)]],
    '3': [[(.04, .9), (.2, 1), (.4, 1), (.55, .88), (.55, .68), (.4, .53), (.18, .53)],
          [(.4, .53), (.57, .38), (.57, .15), (.4, 0), (.18, 0), (.02, .1)]],
    '4': [[(.44, 0), (.44, 1), (0, .3), (.6, .3)]],
}


def strokes(text, h, w, stroke, pad=.12):
    """Mask of text drawn in strokes, fitted to h x w (height of the letters about 1 - 2 pad of h)."""
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    size = h * (1 - 2 * pad)
    adv = .82 * size
    total = adv * len(text) - (adv - .6 * size)
    x0 = (w - total) / 2
    dmin = np.full((h, w), 1e9, np.float32)
    for k, ch in enumerate(text):
        for line in GLYPHS[ch]:
            pts = [(x0 + k * adv + px * size, h - (pad * h + py * size)) for px, py in line]
            for (ax, ay), (bx, by) in zip(pts, pts[1:]):
                dx, dy = bx - ax, by - ay
                L2 = dx * dx + dy * dy
                t = np.clip(((x - ax) * dx + (y - ay) * dy) / L2, 0, 1)
                d = np.hypot(x - (ax + t * dx), y - (ay + t * dy))
                dmin = np.minimum(dmin, d)
    return smooth(stroke + 1.5, stroke - 1.0, dmin)


def build_decals(rng, S=U.DECAL_SIZE):
    D = np.zeros((S, S, 3), np.float32)
    A = np.zeros((S, S), np.float32)
    ORM = np.zeros((S, S, 3), np.float32)
    ORM[..., 0], ORM[..., 1] = 1, .9

    def put(name, col, alpha, rough):
        x, y, w, h = U.DECALS[name]
        D[y:y + h, x:x + w] = np.clip(col, 0, 1)
        A[y:y + h, x:x + w] = np.clip(alpha, 0, 1)
        ORM[y:y + h, x:x + w, 1] = rough

    def grid(name):
        x, y, w, h = U.DECALS[name]
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        return w, h, xx / w, 1 - yy / h                   # u, v in 0..1, v up

    def colour(hexs, w, h, vary=.15):
        return np.ones((h, w, 3), np.float32) * hexc(hexs) * (1 - vary + 2 * vary * fbm(h, w, 60, rng))[..., None]

    # scorch fan: from the middle of the bottom edge
    w, h, u, v = grid('ScorchFan')
    du, dv = (u - .5) * 1.3, v
    r = np.hypot(du, dv)
    ang = np.arctan2(du, dv + 1e-6)
    streak = noise(1, 2048, 9, rng)[0]
    st = streak[np.clip(((ang + math.pi / 2) / math.pi * 2047).astype(int), 0, 2047)]
    a = (1 - smooth(.15, 1.0, r)) * (.55 + .45 * st) * smooth(1.25, .4, np.abs(ang)) * (.7 + .3 * fbm(h, w, 40, rng))
    a = np.clip(a * 1.25, 0, .95)
    col = colour('#1e1813', w, h) * (1 + .8 * smooth(.3, 1, r))[..., None]
    put('ScorchFan', col, a, .95)
    # soot on the trench walls: dark at u = 0, fading east, streaked down
    for name in ('SootWall', 'SootFloor'):
        w, h, u, v = grid(name)
        streaks = np.repeat(fbm(1, w, 6, rng, 3), h, 0) if name == 'SootWall' else fbm(h, w, 30, rng)
        blot = fbm(h, w, 50, rng)
        a = (1 - smooth(0, 1, u)) ** 1.4 * (.45 + .55 * streaks) * (.6 + .4 * blot)
        if name == 'SootWall':
            a *= .65 + .35 * smooth(1, .2, v)
        a = np.clip(a * 1.5, 0, .97)
        put(name, colour('#15110e', w, h, .25), a * smooth(1, .97, u) * smooth(0, .02, v) * smooth(1, .98, v), .95)
    # stains
    w, h, u, v = grid('Stain0')
    rr = np.hypot(u - .5, v - .5) * 2
    a = smooth(.45, .65, fbm(h, w, 70, rng, 5) * (1.25 - rr)) * .5
    put('Stain0', colour('#3d362d', w, h, .2), a, .9)
    w, h, u, v = grid('Stain1')
    runs = np.repeat(fbm(1, w, 7, rng, 3), h, 0)
    length = np.repeat(noise(1, w, 12, rng), h, 0)
    a = smooth(.55, .8, runs) * smooth(1 - length * .9, 1, v) * smooth(.0, .1, u) * smooth(1, .9, u) * .75
    put('Stain1', colour('#7a4524', w, h, .2), a, .85)
    w, h, u, v = grid('Patch')
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v)) + (fbm(h, w, 20, rng) - .5) * .05
    a = smooth(.04, .06, edge) * .88
    col = colour('#aca69b', w, h, .1)
    col *= (1 - .35 * smooth(.08, .04, edge) * smooth(.03, .05, edge))[..., None]
    put('Patch', col, np.maximum(a, smooth(.035, .045, edge) * .6), .85)
    w, h, u, v = grid('Oil')
    rr = np.hypot(u - .5, (v - .5) * 1.3) * 2
    a = smooth(.5, .7, fbm(h, w, 50, rng, 4) * (1.3 - rr)) * .55
    put('Oil', colour('#16130f', w, h, .1), a, .3)
    # painted ring and digits (yellow), worn
    w, h, u, v = grid('Ring')
    rr = np.hypot(u - .5, v - .5)
    wear = smooth(.25, .55, fbm(h, w, 12, rng, 3))
    a = smooth(.465, .455, rr) * smooth(.405, .415, rr) * wear * .9
    put('Ring', colour('#d9a91f', w, h, .08), a, .6)
    for d in '1234':
        w, h, u, v = grid(f'Digit{d}')
        a = strokes(d, h, w, h * .055) * smooth(.2, .5, fbm(h, w, 10, rng, 3)) * .9
        put(f'Digit{d}', colour('#d9a91f', w, h, .08), a, .6)
    # lines
    w, h, u, v = grid('HazardLine')
    xx = u * w
    band = (((xx + v * h) / (h * 1.0)) % 1) < .5
    col = np.where(band[..., None], hexc('#1c1c1c'), hexc('#d9a91f')).astype(np.float32)
    a = smooth(.0, .06, v) * smooth(1, .94, v) * smooth(.2, .5, fbm(h, w, 14, rng, 3)) * .92
    put('HazardLine', col, a, .6)
    for name, hx in (('WhiteLine', '#eeece5'), ('YellowLine', '#d9a91f')):
        w, h, u, v = grid(name)
        a = smooth(.08, .2, v) * smooth(.92, .8, v) * smooth(.15, .45, fbm(h, w, 12, rng, 3)) * .9
        put(name, colour(hx, w, h, .05), a, .6)
    w, h, u, v = grid('Tyres')
    tread = np.repeat(noise(1, w, 3, rng), h, 0)
    a = (smooth(.12, .2, v) * smooth(.4, .32, v) + smooth(.6, .68, v) * smooth(.88, .8, v)) * (.25 + .25 * tread) * smooth(.2, .7, fbm(h, w, 40, rng))
    put('Tyres', colour('#1b1a19', w, h, .1), a, .8)
    w, h, u, v = grid('LC1')
    a = strokes('LC-1', h, w, h * .06) * smooth(.15, .45, fbm(h, w, 10, rng, 3)) * .9
    put('LC1', colour('#efede6', w, h, .05), a, .6)
    # spalled firebrick: some bricks gone dark, chipped edges
    w, h, u, v = grid('Spall')
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    bh, bw = 12.0, 26.0
    row = (yy // bh).astype(int)
    col_ = ((xx + (row % 2) * bw / 2) // bw).astype(int)
    pick = rng.random((row.max() + 2, col_.max() + 2))
    hit = pick[row, col_] < .35
    fade = np.hypot(u - .5, v - .5) * 2
    a = (hit * .85 + .25) * smooth(1, .55, fade) * (.6 + .4 * fbm(h, w, 8, rng))
    put('Spall', colour('#1d1712', w, h, .3), a, .95)

    N = np.zeros((S, S, 3), np.float32)
    N[..., 2] = 1
    return D, N * .5 + .5, ORM, np.repeat(A[..., None], 3, -1)


def main():
    rng = np.random.default_rng(39)
    T = layout.TEXTURES
    D, Nm, ORM, E = build_pad(rng)
    write_png(T / 'Complex_Pad_Diffuse.png', D)
    write_png(T / 'Complex_Pad_Normal.png', Nm)
    write_png(T / 'Complex_Pad_ORM.png', ORM)
    write_png(T / 'Complex_Pad_Emissive.png', E)
    D, Nm, ORM, A = build_decals(rng)
    write_png(T / 'Complex_PadDecals_Diffuse.png', D)
    write_png(T / 'Complex_PadDecals_Normal.png', Nm)
    write_png(T / 'Complex_PadDecals_ORM.png', ORM)
    write_png(T / 'Complex_PadDecals_Alpha.png', A)


if __name__ == '__main__':
    main()
