"""Paint home2's textures: assets/Textures/{Hull,Floor,Farm,Structure}_{Diffuse,Normal,ORM}.png, 2048 px, tiling in U,
and Structure_Emissive.png: the hub's small windows (the game reads one grey channel). Nothing on the floor glows: the road
lights are painted unlit, and RoadLight_* and TubeLight_* are the small sheets of the lit copies that the code lays over them.

    blender --background --factory-startup --python-exit-code 1 --python art/textures.py

Only numpy is needed (Blender's own Python has it). Patterns are drawn in metres; sheets.py holds the layout. Paint is
worn, never clean: grime along the seams, streaks, chipped edges and traffic marks, mostly in the roughness channel.
"""
import json
import math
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
D = json.loads((HERE.parent / 'assets' / 'home2-dims.json').read_text())
LIGHT = D['roadLights']['sizeM']                    # side of a road light
PITCH = D['roadLights']['rows'][0]['spacingM']      # the road band has a light every PITCH metres, the first half a pitch in
SIDE = D['roadLights']['rows'][0]['sideM']           # from the road's centre line to the middle of a light
assert abs(SIDE + LIGHT / 2 - sheets.HALF_FACET) < 1e-9, 'the lights reach to the edge of the road'
assert all(r.get('spacingM', PITCH) == PITCH for r in D['roadLights']['rows']) and (sheets.SHEETS['Floor'][0] / PITCH).is_integer(), \
    'the lights along a road must fit the 20 m tile'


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

    def __init__(self, sheet, name, seed, square=None):
        if square:                                                      # a sheet of its own: `square` pixels for `name` metres
            self.tile = self.high = name
            self.steepest, self.top = .12, 0
            self.u, self.v = np.meshgrid((np.arange(square) + .5) / square * name, (np.arange(square) + .5) / square * name)
            self.pixel = name / square, name / square
        else:
            self.tile, _ = sheets.SHEETS[sheet]
            self.steepest = .12 if sheet in ('Floor', 'Farm') else .35
            first, last, self.high = sheets.rows(sheet)[name]
            self.top, bottom = int(round(first)) - sheets.GUTTER, int(round(last)) + sheets.GUTTER
            rows = np.arange(self.top, bottom) + .5
            self.u, self.v = np.meshgrid((np.arange(N) + .5) / N * self.tile, (rows - first) / (last - first) * self.high)
            self.pixel = self.tile / N, self.high / (last - first)
        self.u, self.v = self.u.astype(np.float32), self.v.astype(np.float32)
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


def road_light(b, x, y, lit=False):
    """A square light flush in the floor, its middle at x = y = 0: a dark pane with conductor lines in a bolted metal frame, the
    look of the panels that used to light the drum. Lit, the pane is white and glows. Everything under it is painted over."""
    half, bar = LIGHT / 2, .085
    d = np.maximum(np.abs(x), np.abs(y))
    body = 1 - smooth(half - .008, half + .008, d)
    pane = 1 - smooth(half - bar - .008, half - bar + .008, d)
    frame = body - pane
    b.height = b.height * (1 - body) + frame * .006 - pane * .004
    b.ao = b.ao * (1 - body) + body * (1 - .35 * (1 - smooth(0, .05, half - bar - d)) * pane)
    b.paint(body, '#6f777c', .46, .6)
    b.shade(1 - .22 * frame * smooth(.45, .7, b.fbm(5, 5, 11)))                    # grime on the frame
    b.shade(1 - .5 * (1 - smooth(.004, .012, np.abs(d - half))))                    # the gap round it
    corner = np.hypot(np.abs(x) - half + bar / 2, np.abs(y) - half + bar / 2)
    b.height += (1 - smooth(.016, .026, corner)) * .004
    b.shade(1 - .3 * (1 - smooth(.014, .03, corner)) * smooth(.012, .02, corner))
    cell = (LIGHT - 2 * bar) / 5
    lines = np.minimum(np.abs(x - np.round(x / cell) * cell), np.abs(y - np.round(y / cell) * cell))
    wire = (1 - smooth(.004, .013, lines)) * pane
    dust = smooth(.35, .8, b.fbm(2.5, 2.5, 13))
    scuff = smooth(.60, .74, b.fbm(1.2, 9, 97, 2)) * pane                           # tyres and boots leave marks on the pane
    if lit:
        b.paint(pane, '#f4f1e6', .40, 0)
        b.paint(wire * .35, '#b9b6aa')
        b.shade(1 - .08 * dust * pane)
        b.glow = pane * (.97 - .10 * wire - .10 * dust - .06 * scuff) * smooth(0, .07, half - bar - d)
    else:
        b.paint(pane, '#101a2b', .24, 0)
        b.paint(pane * .55 * smooth(.3, .7, b.fbm(.9, .9, 15)), '#1c2e49')
        b.paint(wire * .55, '#4a5a6f', .36, .3)
        b.paint(pane * dust * .16, '#8a8578')
        b.rough += pane * (dust * .26 + scuff * .2)
        b.shade(1 + .5 * scuff)


def floor_road(b):
    """Half a concrete road: v = 0 is the centre line, the far 1.1 m is a walkway behind a kerb line, with the row of lights in it up to the edge."""
    walk = smooth(3.74, 3.78, b.v)
    lane = 1 - walk
    b.color[:] = rgb('#a9a69b')
    b.rough[:] = .88
    # Poured in 5 m slabs: each its own tone, cloudy from the trowel, with fine aggregate.
    slab = np.floor(b.u / 5) % 4
    b.shade(1 + (hashed(slab, np.zeros_like(slab), b.seed * 31 + 5) - .5) * .11 * lane)
    b.paint(smooth(.35, .75, b.fbm(.3, .3, 3)) * .40, '#b6b1a2')
    b.paint(smooth(.45, .80, b.fbm(.9, .9, 7)) * .28, '#98968d')
    b.paint(walk, '#c5c1b4', .85)
    b.shade(1 + (b.fbm(16, 16, 91, 2) - .5) * .16)
    b.shade(1 - .10 * smooth(.66, .74, b.fbm(30, 30, 93, 2)))
    b.height += (b.fbm(24, 2.5, 95, 2) - .5) * .0016                                # brushed across the road
    # Sawn joints, filled dark; the kerb line; the walkway's own slabs.
    joint = np.abs(b.u - np.round(b.u / 5) * 5)
    cut = (1 - smooth(.010, .022, joint)) * lane
    b.height -= cut * .005
    b.ao *= 1 - .4 * cut
    b.paint(cut * .75, '#3b3a36', .9)
    b.shade(1 - .10 * (1 - smooth(0, .35, joint)) * lane * smooth(.3, .7, b.fbm(2, 2, 43)))     # dirt and damp along the joints
    side = np.abs(b.v - 3.76)
    b.height -= (1 - smooth(.03, .06, side)) * .012
    b.paint((1 - smooth(.03, .06, side)) * .8, '#2c2b28', .9)
    paver = np.abs(b.u - np.round(b.u / 1.25) * 1.25)
    b.height -= (1 - smooth(.008, .022, paver)) * .005 * walk
    b.shade(1 - .30 * (1 - smooth(.008, .024, paver)) * walk)
    b.shade(1 + (hashed(np.floor(b.u / 1.25) % 16, np.zeros_like(b.u), b.seed * 31 + 9) - .5) * .07 * walk)
    # Cracks sealed with tar, a few patches of newer concrete.
    wander = b.fbm(.25, .3, 51, 3)
    crack = (1 - smooth(.0015, .0045, np.abs(wander - .5))) * smooth(.52, .62, b.fbm(.15, .2, 53, 2)) * lane
    b.paint(crack * .8, '#2f2e2b', .7)
    b.height -= crack * .002
    px, py = np.floor(b.u / 2.5) % 8, np.floor(b.v / 1.88)
    patch = (hashed(px, py, b.seed * 31 + 13) > .86) * lane
    edge = np.minimum(np.abs(b.u - np.round(b.u / 2.5) * 2.5), np.abs(b.v - np.round(b.v / 1.88) * 1.88))
    b.shade(1 + patch * (.07 - .22 * (1 - smooth(.008, .02, edge))))
    # Traffic: rubber and drips where the wheels run, the paint half worn away.
    track = stripe(b.v, 1.9, .65, .45)
    b.shade(1 - .13 * track * smooth(.25, .7, b.fbm(.2, 2, 61)))
    b.rough -= track * .07
    drip = smooth(.70, .80, b.fbm(1.6, 1.6, 63)) * stripe(b.v, 1.9, .35, .3)
    b.shade(1 - .28 * drip)
    b.rough -= drip * .15
    skid = smooth(.80, .86, b.fbm(.18, 5, 65, 2)) * track
    b.shade(1 - .25 * skid)
    worn = smooth(.30, .50, b.fbm(3, 3, 41))
    along = np.abs(b.u % PITCH - PITCH / 2)                                           # 0 at a light, PITCH / 2 between two
    dash = smooth(LIGHT / 2 + .40, LIGHT / 2 + .43, along)
    b.paint(stripe(b.v, 0, .075) * dash * worn, '#d2a52a', .62)
    b.paint(stripe(b.v, 3.50, .06) * worn, '#ebe7d9', .62)
    b.paint(stripe(b.v, 4.72, .07) * worn, '#c99a24', .62)
    # Grime, streaks along the road, stains a kitten can see.
    b.shade(1 - .11 * smooth(.45, .80, b.fbm(.35, .35, 23)))
    b.shade(1 - .10 * smooth(.52, .82, b.fbm(.12, 3.5, 55)))
    stain = smooth(.56, .76, b.fbm(1.3, 1.3, 83))
    b.shade(1 - .09 * stain)
    b.rough += stain * .05 + (b.fbm(5, 5, 11) - .5) * .12
    b.height += (b.fbm(.8, .8, 105, 3) - .5) * .010
    road_light(b, (b.u % PITCH) - PITCH / 2, b.v - SIDE)


# ---- farmland: the three strips between the land. Rows run along the drum and are the same after a flip across the band. ----

def earth(b, color='#59442f'):
    """Tilled soil: clods, drier and damper patches, small stones."""
    b.color[:] = rgb(color)
    b.rough[:] = .94
    clod = b.fbm(7, 7, 3, 3)
    b.shade(.80 + .40 * clod)
    b.height += (clod - .5) * .012
    b.paint(smooth(.50, .80, b.fbm(.5, .5, 5)) * .35, '#73593f')
    b.shade(1 - .18 * smooth(.55, .80, b.fbm(.9, .9, 7)))
    stone = smooth(.87, .91, b.fbm(15, 15, 9, 2))
    b.paint(stone * .8, '#a39a88', .8)
    b.height += stone * .004


def rows_of(b, count):
    """(metres from the middle of the nearest row, its number, the pitch) for `count` rows across the band."""
    pitch = b.high / count
    row = np.floor(b.v / pitch)
    return b.v - (row + .5) * pitch, row, pitch


def plants(b, row, spacing, salt):
    """Plants `spacing` apart along each row, shifted from row to row: (metres along from the nearest one, its number, a random number each)."""
    count = round(b.tile / spacing)
    x = b.u + hashed(row, np.zeros_like(row), b.seed * 31 + salt) * spacing
    index = np.floor(x / spacing)
    return x - (index + .5) * spacing, index % count, hashed(index % count, row, b.seed * 31 + salt + 1)


def bare(b, salt, amount):
    """Where a crop has failed: irregular patches, a few to a field."""
    return smooth(1 - amount, 1 - amount + .06, b.fbm(.45, .45, salt, 3))


def farm_soil(b):
    """Ploughed and sown: furrows, seedlings on the ridges."""
    earth(b)
    d, row, pitch = rows_of(b, 12)
    ridge = np.cos(d / pitch * 2 * np.pi)
    b.height += ridge * .010
    b.shade(1 + .13 * ridge)
    b.shade(1 - .12 * smooth(.5, .8, b.fbm(.3, 2.5, 21)))                          # damp runs along the furrows
    along, index, pick = plants(b, row, .2, 31)
    r = np.hypot(along * (1 + .4 * (pick - .5)), d)
    sprout = (1 - smooth(.022 + .02 * pick, .04 + .025 * pick, r)) * (pick > .22) * (1 - bare(b, 35, .18))
    b.paint(sprout, '#86ad4c', .8)
    b.paint(sprout * (pick > .7) * .6, '#a9c466')
    b.height += sprout * .004


def farm_wheat(b):
    """Ripe grain in close rows, patchy, with places where it lies flat."""
    d, row, pitch = rows_of(b, 20)
    b.color[:] = rgb('#bd9d49')
    b.rough[:] = .92
    between = smooth(.25, .5, np.abs(d) / pitch + (b.fbm(9, 9, 3, 2) - .5) * .25)
    b.paint(between * .75, '#84692f')
    b.height += (1 - between) * .008
    ears = b.fbm(26, 40, 5, 2)
    b.paint(smooth(.52, .78, ears) * (1 - between) * .7, '#dcc272')
    b.shade(1 - .25 * smooth(.62, .80, b.fbm(40, 14, 7, 2)) * between)
    b.paint(smooth(.50, .78, b.fbm(.35, .35, 9, 3)) * .32, '#a8a352')              # not ripe everywhere
    b.shade(1 + (b.fbm(1.5, 1.5, 11) - .5) * .12)
    flat = smooth(.68, .76, b.fbm(.3, .3, 13, 3))                                   # laid flat by a rover or a kitten
    b.paint(flat * .55, '#c9b068')
    b.height -= flat * .006
    b.shade(1 - .20 * flat * smooth(.4, .7, b.fbm(3, 14, 15)))
    gone = bare(b, 17, .10)
    b.paint(gone * .85, '#6b5238', .94)
    b.height += (b.fbm(6, 6, 19, 2) - .5) * .006


def farm_greens(b):
    """Heads of cabbage and lettuce on bare soil, a drip line beside every row."""
    earth(b, '#54402d')
    d, row, pitch = rows_of(b, 8)
    pipe = np.abs(np.abs(d) - pitch / 2)                                            # between two rows, and on both edges of the band
    b.paint(1 - smooth(.010, .020, pipe), '#1d1d1c', .5)
    b.height += (1 - smooth(.008, .022, pipe)) * .006
    b.shade(1 - .22 * (1 - smooth(.02, .16, pipe)) * smooth(.3, .6, b.fbm(1.5, 1.5, 21)))     # damp soil along the drip lines
    along, index, pick = plants(b, row, .5, 31)
    kind = hashed(index, row, b.seed * 31 + 41)
    size = .15 + .08 * pick
    angle = np.arctan2(d, along)
    r = np.hypot(along, d) / (size * (1 + .12 * np.cos(angle * 6 + pick * 40)))
    head = (1 - smooth(.85, 1.05, r)) * (kind > .05) * (1 - bare(b, 35, .12))
    b.shade(1 - .30 * (1 - smooth(1.0, 1.6, r)) * (1 - head))                      # shade under the leaves
    red = (kind > .93)[..., None]                                                   # a few red cabbages
    leaf = rgb('#4f8240') * (1 - red) + rgb('#6b3f69') * red
    b.paint(head, leaf * (.88 + .24 * pick)[..., None], .78)
    b.paint(head * (1 - smooth(.25, .6, r)) * .7, '#9cc069')
    vein = np.abs(np.sin(angle * 6 + pick * 40)) * smooth(.3, .9, r)
    b.shade(1 - .22 * head * (1 - smooth(.10, .35, vein)))
    b.height += head * (1 - np.minimum(r, 1) ** 2 * .7) * .020
    b.rough -= head * .10


def farm_maize(b):
    """A tall leafy crop that has closed over its rows."""
    d, row, pitch = rows_of(b, 6)
    b.color[:] = rgb('#42662f')
    b.rough[:] = .84
    gap = smooth(.36, .50, np.abs(d) / pitch + (b.fbm(4, 4, 3, 2) - .5) * .22)
    b.paint(gap * .7, '#2a3a1f')
    b.paint(gap * smooth(.55, .75, b.fbm(5, 5, 5)) * .6, '#4a3a29', .93)            # soil shows through
    blade = np.maximum(smooth(.46, .74, b.fbm(2.5, 11, 7, 3)), smooth(.46, .74, b.fbm(11, 2.5, 9, 3)))     # leaves lie along and across
    b.paint(blade * (1 - gap) * .55, '#55803a')
    b.shade(1 - .26 * smooth(.50, .80, b.fbm(7, 7, 11, 3)) * (1 - gap))
    along, index, pick = plants(b, row, .25, 31)
    tassel = (1 - smooth(.03, .06, np.hypot(along, d + (pick - .5) * .1))) * (pick > .3)
    b.paint(tassel * .85, '#c2b673', .8)
    b.paint(smooth(.48, .78, b.fbm(.4, .4, 13, 3)) * .25, '#6d8a3a')                # yellowing patches
    b.height += (1 - gap) * .014 + blade * .005 + tassel * .004
    gone = bare(b, 17, .08)
    b.paint(gone * .85, '#4d3c2a', .94)
    b.height -= gone * .010


def farm_lavender(b):
    """Rows of flowering bushes on dry gravelly soil."""
    earth(b, '#8a7a61')
    d, row, pitch = rows_of(b, 5)
    along, index, pick = plants(b, row, .625, 31)
    wide = .25 + .07 * pick + .05 * np.cos(along / .625 * 2 * np.pi)                  # one bush after another
    edge = np.abs(d) + (b.fbm(5, 5, 3, 2) - .5) * .10
    bush = (1 - smooth(wide - .04, wide + .04, edge)) * (1 - bare(b, 35, .10))
    b.shade(1 - .25 * (1 - smooth(wide, wide + .22, edge)) * (1 - bush))
    b.paint(bush, '#5c7150', .86)
    flower = smooth(.34, .52, b.fbm(22, 22, 5, 2)) * (1 - .5 * smooth(wide * .5, wide, edge))
    pale = smooth(.3, .7, b.fbm(1.2, 1.2, 11))[..., None]
    tone = rgb('#7a61a8') * (1 - pale) + rgb('#9580c4') * pale
    b.paint(bush * flower * .92, tone)
    b.shade(1 - .22 * bush * smooth(.6, .8, b.fbm(9, 9, 7)))
    b.height += bush * (.020 - .012 * np.minimum(edge / wide, 1.2) ** 2)
    weed = smooth(.80, .86, b.fbm(3, 3, 9, 2)) * (1 - bush)
    b.paint(weed * .8, '#6f8a46', .88)


def farm_ditch(b):
    """Between fields: grass on both sides of an irrigation channel in concrete, a sluice every 10 m."""
    b.color[:] = rgb('#6a8643')
    b.rough[:] = .92
    b.paint(smooth(.40, .70, b.fbm(.8, .8, 3)) * .6, '#809a50')
    b.paint(smooth(.50, .78, b.fbm(.5, .5, 5)) * .5, '#587438')
    b.paint(smooth(.66, .80, b.fbm(.35, .35, 7, 3)) * .5, '#8a8552')                # dry or trodden
    blade = b.fbm(24, 24, 9, 2)
    b.shade(.82 + .36 * blade)
    b.height += (blade - .5) * .008 + (b.fbm(1.5, 1.5, 11) - .5) * .012
    clover = smooth(.85, .90, b.fbm(10, 10, 13, 2))
    b.paint(clover * .8, '#e6e2c8', .8)
    off = np.abs(b.v - b.high / 2)
    lip, water = 1 - smooth(.60, .62, off), 1 - smooth(.40, .42, off)
    b.paint(lip, '#b1aea2', .84, 0)
    b.height = b.height * (1 - lip) + lip * .012
    joint = np.abs(b.u - np.round(b.u / 2.5) * 2.5)
    b.shade(1 - .35 * (1 - smooth(.008, .022, joint)) * (lip - water))
    b.shade(1 - .16 * (lip - water) * smooth(.4, .7, b.fbm(4, 4, 15)))
    b.shade(1 - .25 * (1 - smooth(.0, .10, np.abs(off - .62))) * (1 - lip))        # grass grows dark against the concrete
    b.paint(water, '#27454b', .22, 0)
    b.paint(water * smooth(.25, .42, off + (b.fbm(3, 3, 17) - .5) * .12) * .7, '#3d5a3c', .4)       # algae along the walls
    b.height = b.height * (1 - water) - water * .012 + water * (b.fbm(2, 9, 19, 2) - .5) * .003
    b.ao *= 1 - .30 * water * smooth(.25, .42, off)
    gate = (1 - smooth(.035, .05, np.abs(b.u % 10 - 5))) * (1 - smooth(.50, .52, off))
    b.paint(gate, '#727a7f', .5, .6)
    b.height += gate * .02
    post = (1 - smooth(.07, .09, np.abs(b.u % 10 - 5))) * stripe(off, .52, .06)
    b.paint(post, '#c8961f', .6, .2)
    b.height += post * .012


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


def structure_lamps(b):
    """A dark strip along a tube with a dark lens every 2 m, red only when it is lit: the row of lamps that shows where a weight is."""
    b.color[:] = rgb('#3d4042')
    b.rough[:] = .58
    b.metal[:] = .3
    step = b.tile / sheets.TUBE_LAMPS_PER_TILE
    x, y = b.u % step - step / 2, b.v - b.high / 2
    edge = np.abs(np.abs(y) - b.high / 2 + .035)
    b.paint(1 - smooth(.010, .020, edge), '#8f9391', .5, .5)
    lamp = D['tubeLights']
    long, wide = lamp['sizeM'][0] * step / lamp['spacingM'] / 2, lamp['sizeM'][1] / 2      # the model fits one spacing to a step
    d = np.hypot(np.maximum(np.abs(x) - long + .05, 0), np.maximum(np.abs(y) - wide + .05, 0)) - .05
    bezel = 1 - smooth(.022, .032, d)
    lens = 1 - smooth(-.006, .004, d)
    b.height += bezel * .010 - lens * .004
    b.paint(bezel, '#a2a5a3', .42, .7)
    b.paint(lens, '#1d1314', .22, 0)
    b.paint(lens * (.5 + .5 * np.cos(x * 2 * np.pi / .035)) * .45, '#2e1e1e')      # the ribs of the glass
    near = np.minimum(np.abs(d - .03), np.abs(np.abs(y) - b.high / 2))
    b.wear(near + .02, chips=.4, grime=.6, streak=.5)
    b.rough = np.where(d < -.004, .22 + .12 * b.fbm(6, 6, 77), b.rough)


def structure_cable(b):
    """A dark steel rope: its strands run slanted and close round the band's height, so it wraps a tube without a seam."""
    b.color[:] = rgb('#2b2d2f')
    b.rough[:] = .5
    b.metal[:] = .7
    strand = (b.u * 2 + b.v / b.high) * 6 % 1
    b.height += np.sin(strand * np.pi) * .02
    b.paint(1 - smooth(0, .25, np.minimum(strand, 1 - strand)), '#0e0f10', .8, .3)
    b.paint(smooth(.55, .75, b.fbm(.5, 2, 201)) * .5, '#5a4636', .7, .3)        # old grease and a little rust
    b.wear(np.minimum(strand, 1 - strand) + .03, chips=.3, grime=.5, streak=.2)


def structure_lens(b):
    """The glass of a searchlight, one for every metre: a ribbed lens in a bolted ring, lit."""
    b.color[:] = rgb('#3a3d40')
    b.rough[:] = .5
    b.metal[:] = .5
    x, y = b.u % 1 - .5, b.v - b.high / 2
    r, a = np.hypot(x, y), np.arctan2(y, x)
    glass = 1 - smooth(.375, .385, r)
    ring = stripe(r, .425, .04)
    b.height += ring * .012 - glass * .006 + glass * np.cos(r * 2 * np.pi / .05) * .002
    b.paint(ring, '#9a9d9b', .42, .8)
    step = np.pi / 6
    bolt = np.hypot(r - .425, r * ((a + step / 2) % step - step / 2))
    b.paint(1 - smooth(.012, .018, bolt), '#55585a', .45, .8)
    b.height += (1 - smooth(.012, .018, bolt)) * .008
    b.paint(glass, '#f3efe2', .12, 0)
    b.paint(glass * smooth(.2, .38, r) * .35, '#b9c3c9')                   # the reflector shows darker towards the rim
    b.wear(np.abs(r - .385) + .02, chips=.4, grime=.5, streak=.3)
    b.rough = np.where(r < .38, .12 + .1 * b.fbm(4, 4, 77), b.rough)
    b.glow = glass * (1 - .45 * smooth(.1, .38, r)) * (.9 + .1 * np.cos(r * 2 * np.pi / .05))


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


def structure_digits(b):
    """The cabins' number plates, 1 to 8: dark plates 1 m wide and 2 m high with a stencilled white digit, lying on their sides: a
    digit's top is towards lower U, its left side at the band's top."""
    k = np.clip(np.floor(b.u / 2), 0, sheets.DIGITS - 1)
    y, x = b.u - 2 * k, b.v
    b.color[:] = rgb('#2c3134')
    b.rough[:] = .62
    b.metal[:] = .15
    edge = np.minimum(np.minimum(x, 1 - x), np.minimum(y, 2 - y))
    worn = smooth(.22, .42, b.fbm(3, 3, 41))
    b.paint(stripe(edge, .075, .022) * (.65 + .35 * worn), '#e3dfd0', .6, 0)
    segments = {'A': (.28, .36, .72, .36), 'B': (.72, .36, .72, 1.), 'C': (.72, 1., .72, 1.64), 'D': (.28, 1.64, .72, 1.64),
                'E': (.28, 1., .28, 1.64), 'F': (.28, .36, .28, 1.), 'G': (.28, 1., .72, 1.)}
    near = np.full_like(b.u, 9.)
    for i, lit in enumerate(('BC', 'ABGED', 'ABGCD', 'FGBC', 'AFGCD', 'AFGECD', 'ABC', 'ABCDEFG')):
        bars = [segments[name] for name in lit]
        if i == 0:                                                      # a one stands in the middle, with a flag and a foot
            bars = [(.5, .36, .5, 1.64), (.3, .36, .5, .36), (.3, 1.64, .7, 1.64)]
        for x0, y0, x1, y1 in bars:
            # A bar with square ends that just reach its neighbours, so the corners are cut.
            cx, cy, hx, hy = (x0 + x1) / 2, (y0 + y1) / 2, abs(x1 - x0) / 2, abs(y1 - y0) / 2
            reach = np.maximum(np.abs(x - cx) - max(hx - .05, 0), np.abs(y - cy) - max(hy - .05, 0))
            near = np.where(k == i, np.minimum(near, reach), near)
    bridge = np.minimum(np.abs(y - .68), np.abs(y - 1.32)) > .022      # the stencil's bridges, across the upright bars
    b.paint((1 - smooth(.088, .100, near)) * bridge * (.7 + .3 * worn), '#e3dfd0', .6, 0)
    b.wear(edge, chips=.3, grime=.6, streak=.3)


# The warning sign's letters as strokes in a box 1 wide and 1 high, y down.
GLYPHS = {
    'U': [(0, 0, 0, 1), (0, 1, 1, 1), (1, 1, 1, 0)],
    'S': [(1, 0, 0, 0), (0, 0, 0, .5), (0, .5, 1, .5), (1, .5, 1, 1), (1, 1, 0, 1)],
    'E': [(1, 0, 0, 0), (0, 0, 0, 1), (0, 1, 1, 1), (0, .5, .8, .5)],
    'G': [(1, 0, 0, 0), (0, 0, 0, 1), (0, 1, 1, 1), (1, 1, 1, .5), (1, .5, .5, .5)],
    'R': [(0, 1, 0, 0), (0, 0, 1, 0), (1, 0, 1, .5), (1, .5, 0, .5), (.45, .5, 1, 1)],
    'A': [(0, 1, .5, 0), (.5, 0, 1, 1), (.2, .62, .8, .62)],
    'B': [(0, 0, 0, 1), (0, 0, .85, 0), (.85, 0, .85, .5), (0, .5, 1, .5), (1, .5, 1, 1), (1, 1, 0, 1)],
    'H': [(0, 0, 0, 1), (1, 0, 1, 1), (0, .5, 1, .5)],
    'N': [(0, 1, 0, 0), (0, 0, 1, 1), (1, 1, 1, 0)],
    'D': [(0, 0, 0, 1), (0, 0, .65, 0), (.65, 0, 1, .3), (1, .3, 1, .7), (1, .7, .65, 1), (.65, 1, 0, 1)],
    'L': [(0, 0, 0, 1), (0, 1, 1, 1)],
}


def to_segment(x, y, x0, y0, x1, y1):
    dx, dy = x1 - x0, y1 - y0
    t = np.clip(((x - x0) * dx + (y - y0) * dy) / (dx * dx + dy * dy), 0, 1)
    return np.hypot(x - x0 - t * dx, y - y0 - t * dy)


def structure_sign(b):
    """The first SIGN_U metres: the cabins' safety sign, yellow with a black border, a warning triangle and USE GRAB HANDLES in two
    lines, painted in the sign's own metres (the model stretches it back to SIGN). The rest: matt black plate, the inside of a shade."""
    wide, high = sheets.SIGN
    x, y = b.u / sheets.SIGN_U * wide, b.v / b.high * high
    sign = b.u < sheets.SIGN_U
    b.color[:] = rgb('#d7a316')
    b.rough[:] = .55
    b.metal[:] = .05
    edge = np.minimum(np.minimum(x, wide - x), np.minimum(y, high - y))
    ink = stripe(edge, .034, .011, .004)
    # The triangle with its exclamation mark.
    corners = [(.31, .085), (.555, .515), (.065, .515)]
    inside = np.full_like(x, 9.)
    for (x0, y0), (x1, y1) in zip(corners, corners[1:] + corners[:1]):
        long = math.hypot(x1 - x0, y1 - y0)
        inside = np.minimum(inside, ((x - x0) * -(y1 - y0) + (y - y0) * (x1 - x0)) / long)
    ink = np.maximum(ink, smooth(-.004, .004, inside) * (1 - smooth(.036, .044, inside)))
    ink = np.maximum(ink, 1 - smooth(.020, .028, np.minimum(to_segment(x, y, .31, .24, .31, .375), np.hypot(x - .31, y - .445) - .006)))
    # Two lines of stencil letters.
    box, tall, step, half = .105, .19, .152, .021
    near = np.full_like(x, 9.)
    for line, top in (('USE GRAB', .09), ('HANDLES', .32)):
        long = sum(step if c != ' ' else .09 for c in line) - (step - box)
        left = 1.215 - long / 2
        for c in line:
            for x0, y0, x1, y1 in GLYPHS.get(c, ()):
                near = np.minimum(near, to_segment(x, y, left + x0 * box, top + y0 * tall, left + x1 * box, top + y1 * tall))
            left += step if c != ' ' else .09
    ink = np.maximum(ink, 1 - smooth(half - .004, half + .004, near))
    worn = smooth(.20, .40, b.fbm(3, 3, 41))
    b.paint(ink * (.72 + .28 * worn), '#161615', .62, 0)
    b.height += stripe(edge, .0, .008, .004) * -.004
    b.wear(edge * 3 + .02, chips=.45, grime=.6, streak=.45)
    # The shades' insides.
    dark = Band.__new__(Band)
    dark.__dict__.update(b.__dict__)
    dark.color, dark.rough, dark.metal = np.zeros_like(b.color), np.full_like(b.u, .88), np.full_like(b.u, .1)
    dark.height, dark.ao = np.zeros_like(b.u), np.ones_like(b.u)
    dark.color[:] = rgb('#1c1d1e')
    seam = dark.plates(1.5, b.high, 0, 5, .02, .004, .05)
    dark.wear(seam, metal_color='#6a6c6b', chips=.35, grime=.5, streak=.6)
    dust = smooth(.45, .8, dark.fbm(.6, 1.5, 61))
    dark.paint(dust * .25, '#4a463f', .9, 0)
    for name in ('color', 'rough', 'metal', 'height', 'ao'):
        mask = sign[..., None] if name == 'color' else sign
        setattr(b, name, np.where(mask, getattr(b, name), getattr(dark, name)))


# ---- the names: the ends' letters, the sleds' and the cabins' plates ----

# Stencil letters and digits as strokes in a box 1 wide and 1 high, y down: square, with cut corners, so that they stay readable when a
# plate is drawn tall and narrow along a spoke.
LABEL_GLYPHS = {
    'A': [(0, 1, 0, .3), (0, .3, .3, 0), (.3, 0, .7, 0), (.7, 0, 1, .3), (1, .3, 1, 1), (0, .6, 1, .6)],
    'B': [(0, 0, 0, 1), (0, 0, .75, 0), (.75, 0, 1, .15), (1, .15, 1, .38), (1, .38, .8, .5), (0, .5, .8, .5), (.8, .5, 1, .62), (1, .62, 1, .85),
          (1, .85, .75, 1), (.75, 1, 0, 1)],
    'S': [(1, .14, .82, 0), (.82, 0, .18, 0), (.18, 0, 0, .14), (0, .14, 0, .38), (0, .38, .18, .5), (.18, .5, .82, .5), (.82, .5, 1, .62),
          (1, .62, 1, .86), (1, .86, .82, 1), (.82, 1, .18, 1), (.18, 1, 0, .86)],
    'L': GLYPHS['L'], 'E': GLYPHS['E'], 'D': GLYPHS['D'],
    '1': [(.5, 0, .5, 1), (.12, .2, .5, 0), (.12, 1, .88, 1)],
    '2': [(0, 0, 1, 0), (1, 0, 1, .5), (1, .5, 0, .5), (0, .5, 0, 1), (0, 1, 1, 1)],
    '3': [(0, 0, 1, 0), (1, 0, 1, 1), (.25, .5, 1, .5), (0, 1, 1, 1)],
    '4': [(0, 0, 0, .5), (0, .5, 1, .5), (1, 0, 1, 1)],
    '5': [(1, 0, 0, 0), (0, 0, 0, .5), (0, .5, 1, .5), (1, .5, 1, 1), (1, 1, 0, 1)],
    '6': [(1, 0, 0, 0), (0, 0, 0, 1), (0, .5, 1, .5), (1, .5, 1, 1), (1, 1, 0, 1)],
    '7': [(0, 0, 1, 0), (1, 0, .4, 1)],
    '8': [(0, 0, 1, 0), (1, 0, 1, 1), (1, 1, 0, 1), (0, 1, 0, 0), (0, .5, 1, .5)],
}


class Cell(Band):
    """One plate of the Labels sheet: wide x high metres on px_wide x px_high pixels, the gutter outside the plate's own metres."""

    def __init__(self, wide, high, px_wide, px_high, seed):
        g = sheets.GUTTER
        self.pixel = wide / (px_wide - 2 * g), high / (px_high - 2 * g)
        self.wide, self.tall = wide, high
        self.tile, self.high, self.steepest, self.top = wide + 2 * g * self.pixel[0], high, .35, 0
        u, v = np.meshgrid((np.arange(px_wide) + .5 - g) * self.pixel[0], (np.arange(px_high) + .5 - g) * self.pixel[1])
        self.u, self.v, self.seed = u.astype(np.float32), v.astype(np.float32), seed
        self.height, self.color = np.zeros_like(self.u), np.zeros((*self.u.shape, 3), np.float32)
        self.rough, self.metal, self.ao, self.glow = np.full_like(self.u, .6), np.zeros_like(self.u), np.ones_like(self.u), np.zeros_like(self.u)

    def edge(self):
        return np.maximum(np.minimum(np.minimum(self.u, self.wide - self.u), np.minimum(self.v, self.tall - self.v)), 0)

    def text(self, text, box, tall, step, space, half, bridge):
        """Stencilled text in the plate's middle: 1 inside the strokes. box, tall: a glyph's size; step: from one to the next; space: a
        blank's width; half: half a stroke's width; bridge: half the width of the stencil's two bridges across the upright strokes."""
        long = sum(space if c == ' ' else step for c in text) - (step - box)
        left, top = (self.wide - long) / 2, (self.tall - tall) / 2
        near = np.full_like(self.u, 9.)
        for c in text:
            for x0, y0, x1, y1 in LABEL_GLYPHS.get(c, ()):
                near = np.minimum(near, to_segment(self.u, self.v, left + x0 * box, top + y0 * tall, left + x1 * box, top + y1 * tall))
            left += space if c == ' ' else step
        soft = .6 * min(self.pixel)
        open_ = np.minimum(np.abs(self.v - top - .33 * tall), np.abs(self.v - top - .8 * tall)) > bridge
        return (1 - smooth(half - soft, half + soft, near)) * open_


def label_end(b, letter):
    """An end's letter: off-white on dark plates, the paint thin and streaked."""
    b.color[:] = rgb('#2a2f33')
    b.rough[:] = .64
    b.metal[:] = .12
    seam = b.plates(b.wide / 4, b.tall / 4, 0, 3, .09, .008, .09)
    edge = b.edge()
    worn = smooth(.30, .62, b.fbm(.16, .16, 41))                        # where the paint has held
    run = smooth(.45, .85, b.fbm(.7, .05, 43))                          # streaks along the spoke
    thin = np.clip(.60 + .40 * worn - .20 * run, 0, 1) * (.55 + .45 * smooth(.03, .14, seam))
    ink = np.maximum(b.text(letter, 13.5, 17.0, 13.5, 0, 1.6, .3), stripe(edge, 1.3, .38, .08))
    b.paint(ink * thin, '#e6e2d3', .58, 0)
    b.glow = ink * thin * .65                                           # the far end from the sun is black without it
    b.height += ink * thin * .004
    b.wear(seam, chips=.8, grime=.9, streak=.8)
    b.shade(1 - .16 * smooth(.4, .8, b.fbm(.12, .09, 47)))             # broad stains, seen from a ship
    b.shade(1 - .25 * (1 - smooth(0, .5, edge)))


def label_plate(b, text, sled):
    """A sled's plate (hazard yellow, black) or a cabin's (dark, off-white): a border line and stencilled text, chipped and grimy."""
    b.color[:] = rgb('#c8961f' if sled else '#2c3134')
    b.rough[:] = .60
    b.metal[:] = .05 if sled else .15
    edge = b.edge()
    worn = smooth(.22, .42, b.fbm(3, 3, 41))
    ink = b.text(text, .36, .92, .47, .30, .058, .028) if sled else b.text(text, .29, 1.25, .51, 0, .043, .024)
    ink = np.maximum(ink, stripe(edge, .09 if sled else .075, .024))
    b.paint(ink * (.68 + .32 * worn), '#1a1a19' if sled else '#e3dfd0', .62, 0)
    if not sled:
        b.glow = ink * (.68 + .32 * worn) * .25
    b.height += stripe(edge, 0, .012, .006) * -.004
    for at in ((.05, .05), (b.wide - .05, .05), (.05, b.tall - .05), (b.wide - .05, b.tall - .05)):       # a hex head in each corner
        d = np.hypot(b.u - at[0], b.v - at[1])
        head = 1 - smooth(.016, .026, d)
        b.height += head * .006
        b.shade(1 - .25 * head)
    b.wear(edge * 2 + .02, chips=.7 if sled else .4, grime=.7, streak=.5)
    if sled:                                                            # boots and wheels
        b.shade(1 - .22 * smooth(.5, .8, b.fbm(.9, 2.2, 53)))


def labels():
    """The Labels sheet: (diffuse, normal, ORM, emissive)."""
    n = sheets.LABEL_SIZE
    maps = [np.zeros((n, n, 3), np.float32) for _ in range(4)]
    for seed, (name, kind) in enumerate(sheets.label_names(), 131):
        left, top, wide, high = sheets.label_cell(name)
        cell = Cell(*sheets.LABEL_METRES[kind], wide, high, seed)
        if kind == 'end':
            label_end(cell, name)
        else:
            label_plate(cell, name, kind == 'sled')
        for target, layer in zip(maps, cell.finish()):
            target[top:top + high, left:left + wide] = layer
    return maps


SEEDS = {'Floor': 1, 'Hull': 6, 'Structure': 11, 'Farm': 21}        # of each sheet's first band: a new band leaves the others as they were


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    chosen = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else list(sheets.SHEETS)      # sheets to paint; all by default
    for sheet, (_, bands) in sheets.SHEETS.items():
        if sheet not in chosen:
            continue
        maps = [np.zeros((N, N, 3), np.float32) for _ in range(4)]
        for seed, (name, _) in enumerate(bands, SEEDS[sheet]):
            band = Band(sheet, name, seed)
            globals()[f'{sheet.lower()}_{name}'](band)
            for target, layer in zip(maps, band.finish()):
                part = target[band.top:band.top + layer.shape[0]]
                part[:] = layer[:part.shape[0]]
        for kind, image in zip(('Diffuse', 'Normal', 'ORM', 'Emissive'), maps):
            path = OUT / f'{sheet}_{kind}.png'
            if kind == 'Emissive' and not image.any():
                path.unlink(missing_ok=True)
                continue
            write_png(path, image)
            print('TEXTURE', path.name, path.stat().st_size // 1024, 'KB', flush=True)
    if sheets.LABELS in chosen or len(chosen) == len(sheets.SHEETS):
        for kind, image in zip(('Diffuse', 'Normal', 'ORM', 'Emissive'), labels()):
            write_png(OUT / f'{sheets.LABELS}_{kind}.png', image)
            print('TEXTURE', f'{sheets.LABELS}_{kind}.png', flush=True)
    for sheet, (colour, glow) in sheets.FLAT_SHEETS.items():
        # Lamp glass: ribbed and a little dirty, lit all over but weakly: the game's glow is always white, so the
        # colour has to come from the paint.
        y, x = np.mgrid[0:64, 0:64].astype(np.float32) / 64
        dirt = .85 + .15 * noise(x, y, 77, 1)[..., None]
        rib = .5 + .5 * np.cos(x * 2 * np.pi * 8)[..., None]
        flat = np.ones((64, 64, 3), np.float32)
        for kind, image in (('Diffuse', flat * rgb(colour) * dirt), ('Normal', flat * np.array([.5, .5, 1], np.float32)),
                            ('ORM', flat * np.array([1, .35, 0], np.float32)), ('Emissive', flat * dirt * (glow + glow / 2.6 * rib))):
            write_png(OUT / f'{sheet}_{kind}.png', image)
    # One lit road light: what road_light paints into the road, with the pane on.
    band = Band(None, LIGHT, 41, square=128)
    band.color[:] = rgb('#6f777c')
    road_light(band, band.u - LIGHT / 2, band.v - LIGHT / 2, lit=True)
    for kind, image in zip(('Diffuse', 'Normal', 'ORM', 'Emissive'), band.finish()):
        write_png(OUT / f'{sheets.LIGHT_SHEET}_{kind}.png', image)


if __name__ == '__main__':
    main()
