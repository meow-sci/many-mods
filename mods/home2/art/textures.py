"""Paint home2's textures: assets/Textures/{Hull,Floor,Structure}_{Diffuse,Normal,ORM}.png, 2048 px, tiling in U,
and {Floor,Structure}_Emissive.png: the lit window strips and the hub's small windows (the game reads one grey channel).

    blender --background --factory-startup --python-exit-code 1 --python art/textures.py

Only numpy is needed (Blender's own Python has it). Patterns are drawn in metres; sheets.py holds the layout. Paint is
worn, never clean: grime along the seams, streaks, chipped edges and traffic marks, mostly in the roughness channel.
"""
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import sheets  # noqa: E402

OUT = HERE.parent / 'assets' / 'Textures'
N = sheets.SIZE


# ---- helpers (the noise, normal and PNG routines follow mods/the-dish/art/surface/common.py) ----

def rgb(code):
    return np.array([int(code[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def hashed(a, b, seed):
    h = (a.astype(np.int64) * 374761393 + b.astype(np.int64) * 668265263 + seed * 974634777) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF).astype(np.float32) / 65535


def noise(x, y, seed, period):
    """Value noise on a unit lattice that wraps in x after `period` cells."""
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - xi, y - yi
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    a = hashed(xi % period, yi, seed) * (1 - fx) + hashed((xi + 1) % period, yi, seed) * fx
    b = hashed(xi % period, yi + 1, seed) * (1 - fx) + hashed((xi + 1) % period, yi + 1, seed) * fx
    return a * (1 - fy) + b * fy


def write_png(path, image):
    data = (np.clip(image, 0, 1) * 255 + .5).astype(np.uint8)
    h, w, c = data.shape
    sub = data.copy()
    sub[:, 1:] = data[:, 1:] - data[:, :-1]
    raw = np.empty((h, w * c + 1), np.uint8)
    raw[:, 0] = 1
    raw[:, 1:] = sub.reshape(h, -1)

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) +
                     chunk(b'IDAT', zlib.compress(raw.tobytes(), 9)) + chunk(b'IEND', b''))


class Band:
    """One strip of a sheet: coordinates in metres plus the layers being painted."""

    def __init__(self, sheet, name, seed):
        self.tile, _ = sheets.SHEETS[sheet]
        self.steepest = .12 if sheet == 'Floor' else .35
        first, last, self.high = sheets.rows(sheet)[name]
        self.top, bottom = int(round(first)) - sheets.GUTTER, int(round(last)) + sheets.GUTTER
        rows = np.arange(self.top, bottom) + .5
        self.u, self.v = np.meshgrid((np.arange(N) + .5) / N * self.tile, (rows - first) / (last - first) * self.high)
        self.u, self.v = self.u.astype(np.float32), self.v.astype(np.float32)
        self.pixel = self.tile / N, self.high / (last - first)
        self.seed = seed
        self.height = np.zeros_like(self.u)
        self.color = np.zeros((*self.u.shape, 3), np.float32)
        self.rough = np.full_like(self.u, .6)
        self.metal = np.zeros_like(self.u)
        self.ao = np.ones_like(self.u)
        self.glow = np.zeros_like(self.u)

    def fbm(self, per_m_u, per_m_v, salt=0, octaves=4):
        """Noise with the given cells per metre; cells along U are rounded so the tile wraps."""
        period = max(1, round(per_m_u * self.tile))
        total, weight, amp = 0, 0, 1.
        for o in range(octaves):
            k = 1 << o
            total = total + amp * noise(self.u / self.tile * period * k, self.v * per_m_v * k, self.seed * 100 + salt + o * 17,
                                        period * k)
            weight += amp
            amp *= .55
        return total / weight

    def paint(self, mask, color=None, rough=None, metal=None):
        mask = np.clip(mask, 0, 1)
        if color is not None:
            m = mask[..., None]
            self.color = self.color * (1 - m) + (rgb(color) if isinstance(color, str) else color) * m
        if rough is not None:
            self.rough = self.rough * (1 - mask) + rough * mask
        if metal is not None:
            self.metal = self.metal * (1 - mask) + metal * mask

    def shade(self, factor):
        self.color = self.color * np.asarray(factor)[..., None]

    def plates(self, wide, high, stagger=0., salt=0, seam=.03, depth=.006, tone=.10):
        """Rectangular plates: grooves, a different tone and gloss per plate. Returns the distance to the nearest seam."""
        row = np.floor(self.v / high + 1e-4)
        x = self.u + row * stagger * wide
        col = np.floor(x / wide)
        count = round(self.tile / wide)
        dx = np.abs(x - np.round(x / wide) * wide)
        dy = np.abs(self.v - np.round(self.v / high) * high)
        near = np.minimum(dx, dy)
        pick = hashed(col % count, row, self.seed * 31 + salt)
        self.shade(1 + (pick - .5) * 2 * tone)
        self.rough += (hashed(col % count, row, self.seed * 31 + salt + 7) - .5) * .16
        groove = 1 - smooth(seam * .35, seam, near)
        self.height -= groove * depth
        self.height += (hashed(col % count, row, self.seed * 31 + salt + 3) - .5) * .003
        self.ao *= 1 - .45 * groove
        self.paint(groove * .62, '#2b2a26', .85, 0)
        reach = .10 * min(wide, high)
        self.shade(1 - .13 * (1 - smooth(0, reach, near)))         # dirt gathers along the seams
        return near

    def bolts(self, near_u, near_v, pitch, inset, radius=.028):
        """Bolt heads `inset` from the edges of a near_u x near_v grid, `pitch` apart."""
        def edge(a, size):
            return np.abs(np.abs(a - np.round(a / size) * size) - inset)

        def along(a):
            return np.abs(a - (np.floor(a / pitch) + .5) * pitch)
        d = np.minimum(np.hypot(edge(self.v, near_v), along(self.u)), np.hypot(edge(self.u, near_u), along(self.v)))
        head = 1 - smooth(radius * .7, radius * 1.25, d)
        self.height += head * .008
        self.ao *= 1 - .3 * (1 - smooth(radius, radius * 2.4, d)) * (1 - head)
        self.shade(1 - .10 * head)

    def tread(self, mask, pitch=.125):
        """Raised diamond bars of tread plate where mask is 1."""
        a, b = self.u / pitch, self.v / pitch
        flip = (np.floor(a) + np.floor(b)) % 2
        x, y = a % 1 - .5, b % 1 - .5
        bar = np.where(flip > 0, np.abs(x + y) * 2.4 + np.abs(x - y) * .75, np.abs(x - y) * 2.4 + np.abs(x + y) * .75)
        bump = (1 - smooth(.32, .62, bar)) * mask
        self.height += bump * .004
        self.rough -= bump * .10
        self.shade(1 + bump * .10)

    def wear(self, near, metal_color='#8d8f8e', chips=.5, grime=.5, streak=.5):
        """Edge chips, broad grime, streaks along U and fine speckle."""
        fine, broad = self.fbm(5, 5, 11), self.fbm(.35, .35, 23)
        chip = smooth(.012, .03, near) * (1 - smooth(.03, .09, near)) * smooth(.64 - .10 * chips, .74 - .08 * chips, fine)
        chip = np.maximum(chip, smooth(.79, .84, self.fbm(2.2, 2.2, 37)) * chips * .8)
        self.paint(chip * .8, metal_color, .42, .55)
        dirt = smooth(.45, .80, broad) * grime
        self.shade(1 - .22 * dirt)
        self.rough += dirt * .14 + (fine - .5) * .22
        run = smooth(.52, .82, self.fbm(.12, 3.5, 51)) * streak
        self.shade(1 - .16 * run)
        self.rough += run * .12
        rub = smooth(.62, .85, self.fbm(1.1, .4, 71, 3))            # polished patches
        self.rough -= rub * .16
        self.shade(1 + (self.fbm(12, 12, 91, 2) - .5) * .20)
        stain = smooth(.54, .76, self.fbm(1.3, 1.3, 83)) * grime        # spills and scuffs a kitten can see
        self.shade(1 - .20 * stain)
        self.rough += stain * .10
        scratch = smooth(.70, .78, self.fbm(.5, 26, 97, 2)) * smooth(.5, .62, self.fbm(.8, .8, 99, 2))
        self.shade(1 + .16 * scratch)
        self.rough -= scratch * .10
        self.height += (self.fbm(.8, .8, 105, 3) - .5) * .018           # plates are never quite flat

    def finish(self):
        h = np.pad(self.height, ((1, 1), (0, 0)), mode='edge')
        h = np.concatenate([h[:, -1:], h, h[:, :1]], 1)
        dx = (h[1:-1, 2:] - h[1:-1, :-2]) / (2 * self.pixel[0])
        dy = (h[:-2, 1:-1] - h[2:, 1:-1]) / (2 * self.pixel[1])
        # The game draws a pixel black when its normal points away from the eye, and a floor is mostly seen at a flat angle:
        # keep the slopes gentle there.
        gentle = 1 / np.sqrt(1 + (dx * dx + dy * dy) / self.steepest ** 2)
        dx, dy = dx * gentle, dy * gentle
        normal = np.stack([-dx, -dy, np.ones_like(dx)], -1)
        normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
        orm = np.stack([self.ao, np.clip(self.rough, .12, .97), np.clip(self.metal, 0, 1)], -1)
        return self.color, normal * .5 + .5, orm, np.repeat(np.clip(self.glow, 0, 1)[..., None], 3, -1)


def stripe(x, centre, half, soft=.012):
    return 1 - smooth(half - soft, half + soft, np.abs(x - centre))


# ---- floor: seen from a kitten's eyes and from kilometres away ----
# Rough throughout: at the flat angle a kitten sees it from, anything glossier turns into a white haze under the window lights.

def land(b, base, second):
    b.color[:] = rgb(base)
    b.rough[:] = .88
    b.paint(smooth(.40, .66, b.fbm(.6, .6, 3)) * .55, second)
    near = b.plates(2.5, 2.444, 0, 5, .035, .008, .09)
    b.plates(1.25, 1.222, 0, 9, .014, .003, .045)
    b.bolts(2.5, 2.444, .42, .09)
    b.tread(smooth(.05, .16, near) * .55)
    # Tie-down sockets in the middle of every plate.
    d = np.hypot((b.u - 1.25 + .3) % 2.5 - 1.25, (b.v + .3) % 2.444 - 1.222)
    b.paint(1 - smooth(.075, .09, d), '#3a3c3b', .5, .7)
    b.height -= (1 - smooth(.05, .08, d)) * .012
    b.wear(near, chips=.55, grime=.8, streak=.35)


def floor_green(b):
    land(b, '#66774f', '#7a8658')


def floor_tan(b):
    land(b, '#a08860', '#8d7a5a')


def floor_deck(b):
    b.color[:] = rgb('#7f827d')
    b.rough[:] = .82
    near = b.plates(5, 4.888, 0, 5, .04, .010, .06)
    near = np.minimum(near, b.plates(2.5, 1.222, .5, 9, .02, .004, .06))
    b.bolts(5, 4.888, .5, .12, .035)
    b.tread(smooth(.05, .16, near))
    b.wear(near, chips=.8, grime=.9, streak=.5)


def floor_road(b):
    """Half a road: v = 0 is the centre line, the far 1.1 m is a walkway behind a kerb line."""
    walk = smooth(3.74, 3.78, b.v)
    b.color[:] = rgb('#4b4d4e')
    b.rough[:] = .90
    b.paint(walk, '#a3a198', .84)
    near = b.plates(5, 4.888, 0, 5, .035, .008, .05)
    side = np.abs(b.v - 3.76)
    b.height -= (1 - smooth(.03, .06, side)) * .012
    b.paint((1 - smooth(.03, .06, side)) * .8, '#1d1d1b', .9)
    slab = np.abs(b.u - np.round(b.u / 1.25) * 1.25)
    b.height -= (1 - smooth(.008, .022, slab)) * .005 * walk
    b.shade(1 - .35 * (1 - smooth(.008, .024, slab)) * walk)
    b.tread(walk * smooth(.03, .1, slab))
    # Tyre tracks polish two lanes; paint lines are half worn away.
    b.rough -= stripe(b.v, 1.9, .55, .4) * .16
    b.shade(1 - .16 * stripe(b.v, 1.9, .5, .4) * smooth(.3, .7, b.fbm(.2, 2, 61)))
    worn = smooth(.30, .48, b.fbm(3, 3, 41))
    b.paint(stripe(b.v, 0, .09) * (((b.u + 1) % 5) < 3) * worn, '#d8d3bf', .6)
    b.paint(stripe(b.v, 3.55, .06) * worn, '#d8d3bf', .6)
    b.paint(stripe(b.v, 4.72, .07) * worn, '#c99a24', .6)
    b.wear(near, chips=.3, grime=.8, streak=.6)


def glass(b, wide, high, frame, tint, second, bar, cell):
    """Dark panes in a metal grid; each pane has its own tint and faint conductor lines."""
    dx = np.abs(b.u - np.round(b.u / wide) * wide)
    dy = np.abs(b.v - np.round(b.v / high) * high)
    near = np.minimum(dx, dy)
    col, row = np.floor(b.u / wide) % round(b.tile / wide), np.floor(b.v / high + 1e-4)
    pick = hashed(col, row, b.seed)
    b.color[:] = rgb(tint)
    b.paint(pick * .9, second)
    b.rough[:] = .20 + .10 * hashed(col, row, b.seed + 5)
    lines = np.minimum(np.abs(b.u - np.round(b.u / cell) * cell), np.abs(b.v - np.round(b.v / cell) * cell))
    b.paint((1 - smooth(.004, .014, lines)) * .5, '#46566b', .35, .3)
    dust = smooth(.35, .8, b.fbm(.5, .5, 13))
    b.rough += dust * .26
    b.paint(dust * .10, '#8a8578')
    b.paint((1 - smooth(frame, frame + .35, near)) * .22, '#77705f', .6)
    metal = 1 - smooth(frame - .008, frame + .008, near)
    b.paint(metal, bar, .48, .55)
    b.height += metal * .025
    b.ao *= 1 - .35 * (1 - smooth(frame, frame + .10, near)) * (1 - metal)
    joint = np.maximum(dx, dy)
    b.height -= metal * (1 - smooth(.006, .02, np.abs(joint - frame * 1.6))) * .006
    fine = b.fbm(5, 5, 11)
    b.rough += (fine - .5) * .14
    b.shade(1 - .25 * metal * smooth(.45, .7, fine))
    return near


WINDOW_GLOW = .80


def floor_window(b):
    glass(b, 2.5, 2.444, .085, '#0c1626', '#1a2c47', '#6d757b', .6)
    d = np.minimum(np.abs(b.v), np.abs(b.v - b.high))
    b.paint(1 - smooth(.15, .165, d), '#82898d', .5, .5)            # heavier bar on every half facet
    b.bolts(5, b.high, .45, .07, .022)
    # Daylight behind the panes: each its own strength, dimmer under dust and beside the bars, none on the metal.
    dx, dy = np.abs(b.u - np.round(b.u / 2.5) * 2.5), np.abs(b.v - np.round(b.v / 2.444) * 2.444)
    pane = hashed(np.floor(b.u / 2.5) % 8, np.floor(b.v / 2.444 + 1e-4), 77)
    lines = np.minimum(np.abs(b.u - np.round(b.u / .6) * .6), np.abs(b.v - np.round(b.v / .6) * .6))
    b.glow = (WINDOW_GLOW * (.86 + .14 * pane) * (1 - .22 * smooth(.40, .8, b.fbm(.5, .5, 13))) * (1 - .10 * (1 - smooth(.004, .014, lines)))
              * smooth(.095, .30, np.minimum(dx, dy)) * smooth(.16, .30, d))


# ---- hull: seen from outside ----

def hull_plate(b, base, second, sizes, stagger):
    b.color[:] = rgb(base)
    b.rough[:] = .56
    b.metal[:] = .30
    b.paint(smooth(.42, .7, b.fbm(.4, .4, 3)) * .4, second)
    near = b.plates(*sizes, stagger, 5, .045, .012, .10)
    near = np.minimum(near, b.plates(1.25, sizes[1], 0, 9, .016, .003, .035))
    b.bolts(sizes[0], sizes[1], .3125, .10, .03)
    # Small access covers on some plates.
    col, row = np.floor(b.u / 2.5), np.floor(b.v / 2.5)
    lid = hashed(col % 8, row, b.seed * 7) > .72
    d = np.maximum(np.abs(b.u % 2.5 - 1.85), np.abs(b.v % 2.5 - .75)) - .32
    b.height += lid * (1 - smooth(-.02, .0, d)) * .015
    b.paint(lid * stripe(d, 0, .018) * .8, '#2a2b2b', .8)
    b.shade(1 + lid * (d < 0) * .08)
    b.wear(near, chips=.6, grime=.9, streak=.9)
    pit = smooth(.84, .88, b.fbm(9, 9, 131, 2))                     # micrometeoroid pitting
    b.paint(pit * .5, '#55585a', .75)


def hull_light(b):
    hull_plate(b, '#9da4a8', '#8d959a', (5, 2.5), .5)


def hull_dark(b):
    hull_plate(b, '#7d868c', '#8f8d85', (2.5, 2.5), 0)


def hull_window(b):
    glass(b, 5, 2.5, .16, '#0a1424', '#17294a', '#59626a', .625)
    b.bolts(5, 2.5, .625, .08, .035)


def hull_rib(b):
    b.color[:] = rgb('#c9c9c2')
    b.rough[:] = .55
    near = b.plates(5, 2.5, 0, 5, .05, .012, .06)
    b.bolts(5, 1.25, .5, .16, .05)
    b.wear(near, chips=.8, grime=.8, streak=.7)


def hull_longeron(b):
    b.color[:] = rgb('#b9622c')
    b.rough[:] = .60
    near = b.plates(5, 2.5, 0, 5, .05, .012, .08)
    b.bolts(5, 2.5, .5, .16, .05)
    b.wear(near, chips=.9, grime=.9, streak=.8)


# ---- structure: spokes, hub, ring and lip ----

WHITE = '#cbc8bc'


def structure_plate(b):
    b.color[:] = rgb(WHITE)
    b.rough[:] = .58
    b.metal[:] = .1
    near = b.plates(2, 2, .5, 5, .025, .006, .06)
    near = np.minimum(near, b.plates(1, 1, 0, 9, .010, .002, .035))
    b.bolts(2, 2, .25, .06, .016)
    b.wear(near, chips=.6, grime=.7, streak=.7)


def structure_hazard(b):
    b.color[:] = rgb('#c8961f')
    b.rough[:] = .60
    b.paint(np.clip((np.abs((b.u + b.v) % 1 - .5) - .25) * 60 + .5, 0, 1), '#1c1c1b', .66)
    near = b.plates(2, 1, 0, 5, .02, .005, .04)
    b.wear(near, chips=1, grime=.7, streak=.4)


def structure_truss(b):
    b.color[:] = rgb('#b4b5ae')
    b.rough[:] = .55
    b.metal[:] = .2
    near = b.plates(4, 2, 0, 5, .03, .008, .05)
    b.bolts(4, 1, .2, .09, .018)
    b.wear(near, chips=1, grime=.8, streak=.9)
    rust = smooth(.62, .82, b.fbm(.8, 1.6, 141)) * smooth(.4, .6, b.fbm(4, 4, 143))
    b.paint(rust * .35, '#7c4a2c', .82, 0)


def structure_tread(b):
    b.color[:] = rgb('#55585a')
    b.rough[:] = .62
    b.metal[:] = .35
    near = b.plates(2, 2, 0, 5, .025, .006, .08)
    b.bolts(2, 2, .25, .06, .016)
    b.tread(smooth(.09, .14, near), .1)
    b.wear(near, chips=.7, grime=.7, streak=.3)


def structure_accent(b):
    b.color[:] = rgb('#c4592a')
    b.rough[:] = .56
    near = b.plates(2, 1, 0, 5, .02, .005, .06)
    b.bolts(2, 1, .25, .06, .016)
    b.wear(near, chips=.9, grime=.7, streak=.6)


def structure_ports(b):
    """White plates with a row of small dark windows, 1 m apart: the scale cue on the hub's side."""
    b.color[:] = rgb('#bdbbb1')
    b.rough[:] = .58
    near = b.plates(2, 2, 0, 5, .025, .006, .06)
    x, y = np.abs(b.u % 1 - .5), np.abs(b.v - .9)
    d = np.hypot(np.maximum(x - .12, 0), np.maximum(y - .22, 0)) - .10
    b.height += (1 - smooth(.05, .07, d)) * .012 - (1 - smooth(-.01, .01, d)) * .02
    b.paint(1 - smooth(.05, .065, d), '#6d7275', .45, .6)
    b.paint(1 - smooth(-.008, .008, d), '#0c1420', .16, 0)
    b.wear(np.minimum(near, np.abs(d) + .02), chips=.4, grime=.7, streak=.6)
    b.rough = np.where(d < 0, .18 + .15 * b.fbm(2, 2, 77), b.rough)
    lit = .25 + .55 * hashed(np.floor(b.u), np.zeros_like(b.u), 91)        # some rooms are brighter than others
    b.glow = (1 - smooth(-.03, -.01, d)) * lit


def structure_decal(b):
    """Four 4 m squares: pad quadrant (centre at its corner), hatch, vent, equipment cover."""
    structure_plate(b)
    k = np.floor(b.u / 4)
    x, y = b.u - 4 * k, b.v
    # Pad quadrant: a machined seat for the docking port, bolt circle, alignment marks, orange limit ring.
    r, a = np.hypot(x, y), np.arctan2(y, x)
    pad = k == 0
    b.height = np.where(pad, 0, b.height)
    b.ao = np.where(pad, 1, b.ao)
    b.paint(pad * 1., '#8f9391', .50, .35)
    seat = pad * (1 - smooth(1.24, 1.26, r))
    b.paint(seat, '#a9acaa', .34, .8)
    b.height += pad * (np.sin(r * 160) * .0004 * (r < 1.24) - .010 * stripe(r, 1.28, .035))
    b.paint(pad * stripe(r, 1.28, .035) * .8, '#1c1c1b', .85, 0)
    step = np.pi / 12
    bolt = np.hypot(r - 1.10, r * ((a + step / 2) % step - step / 2))
    b.height += pad * (1 - smooth(.03, .05, bolt)) * .012
    b.paint(pad * (1 - smooth(.04, .055, bolt)), '#4c4f50', .45, .8)
    worn = smooth(.28, .46, b.fbm(3, 3, 41))
    b.paint(pad * stripe(r, 1.62, .07) * worn, '#e3dfd0', .6, 0)
    axis = np.minimum(x, y)
    b.paint(pad * (axis < .09) * (r > 1.9) * (r < 3.2) * worn, '#e3dfd0', .6, 0)
    b.paint(pad * (np.abs(x - y) < .05) * (r > 2.3) * (r < 2.9) * worn, '#e3dfd0', .6, 0)
    b.paint(pad * stripe(r, 3.62, .16) * worn, '#c4592a', .6, 0)
    ring = pad * stripe(r, 3.35, .014)
    b.height -= ring * .006
    b.paint(ring * .7, '#1c1c1b', .85, 0)
    # Hatch: a rounded door in a bolted frame with a handwheel and a hazard border.
    hatch = k == 1
    d = np.hypot(np.maximum(np.abs(x - 2) - .75, 0), np.maximum(np.abs(y - 2) - 1.05, 0)) - .35
    border = hatch * stripe(d, .33, .13)
    b.paint(border, '#c8961f', .6, 0)
    b.paint(border * (((x + y) * 2.5) % 1 < .5), '#1c1c1b', .66, 0)
    b.paint(hatch * (1 - smooth(.10, .11, d)), '#6f7577', .5, .4)
    b.height += hatch * ((1 - smooth(.09, .11, d)) * .02 - stripe(d, 0, .025) * .03)
    b.paint(hatch * (1 - smooth(-.03, -.01, d)), '#a34a24', .56, .05)
    b.paint(hatch * stripe(d, 0, .022), '#141413', .9, 0)
    wheel = np.hypot(x - 2, y - 2)
    wheel_mask = hatch * np.maximum(stripe(wheel, .34, .03), (wheel < .34) * (np.minimum(np.abs(x - 2), np.abs(y - 2)) < .02))
    b.height += wheel_mask * .025
    b.paint(wheel_mask, '#c9c9c4', .4, .7)
    # Vent: louvres in a frame.
    vent = (k == 2) * (np.maximum(np.abs(x - 2), np.abs(y - 2)) < 1.7)
    slat = (y / .2) % 1
    b.height += vent * (slat * .035 - .02)
    b.paint(vent * 1., '#5c6163', .5, .5)
    b.paint(vent * (slat < .28), '#121212', .9, 0)
    # Equipment cover: four lids with latches.
    lid = (k == 3) * 1.
    ex, ey = np.abs((x - .2) % 1.8 - .9), np.abs((y - .2) % 1.8 - .9)
    e = np.maximum(ex, ey) - .78
    b.height += lid * (1 - smooth(-.02, .01, e)) * .02
    b.paint(lid * (1 - smooth(-.01, .01, e)), '#8c948f', .52, .2)
    b.paint(lid * stripe(e, 0, .018), '#1c1c1b', .85, 0)
    latch = lid * (np.abs(ex - .55) < .07) * (np.abs(ey - .69) < .04)
    b.paint(latch, '#c8961f', .5, .1)
    b.height += latch * .015
    b.wear(np.where(pad, 9, np.minimum(np.abs(d), 9)), chips=.35, grime=.7, streak=.2)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    seed = 1
    for sheet, (_, bands) in sheets.SHEETS.items():
        maps = [np.zeros((N, N, 3), np.float32) for _ in range(4)]
        for name, _ in bands:
            band = Band(sheet, name, seed)
            globals()[f'{sheet.lower()}_{name}'](band)
            seed += 1
            for target, layer in zip(maps, band.finish()):
                part = target[band.top:band.top + layer.shape[0]]
                part[:] = layer[:part.shape[0]]
        for kind, image in zip(('Diffuse', 'Normal', 'ORM', 'Emissive'), maps):
            if kind == 'Emissive' and not image.any():
                continue
            path = OUT / f'{sheet}_{kind}.png'
            write_png(path, image)
            print('TEXTURE', path.name, path.stat().st_size // 1024, 'KB', flush=True)
    for sheet, colour in sheets.FLAT_SHEETS.items():
        # Lamp glass: ribbed and a little dirty, lit all over but weakly: the game's glow is always white, so the
        # colour has to come from the paint.
        y, x = np.mgrid[0:64, 0:64].astype(np.float32) / 64
        dirt = .85 + .15 * noise(x, y, 77, 1)[..., None]
        rib = .5 + .5 * np.cos(x * 2 * np.pi * 8)[..., None]
        flat = np.ones((64, 64, 3), np.float32)
        for kind, image in (('Diffuse', flat * rgb(colour) * dirt), ('Normal', flat * np.array([.5, .5, 1], np.float32)),
                            ('ORM', flat * np.array([1, .35, 0], np.float32)), ('Emissive', flat * dirt * (.26 + .1 * rib))):
            write_png(OUT / f'{sheet}_{kind}.png', image)


if __name__ == '__main__':
    main()
