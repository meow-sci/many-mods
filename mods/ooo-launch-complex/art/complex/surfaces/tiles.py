"""The tiling materials of the launch complex (art.md "Materials"), procedural and seamless, at materials.TABLE's size.

    "<Blender>/5.3/python/bin/python.exe" surfaces/tiles.py [Name ...] [--size 1024] [--out DIR]

Each material is one function of a Tile (u, v in 0..1 over one tile of `metres`, metres per pixel) that returns its
colour (sRGB), height (m), roughness, metal and optionally occlusion and alpha; normals come from the height, occlusion
adds a cavity term from the height. Three scales everywhere: the tile's own large variation (blotches, scorch, wear over
metres), the middle (joints, slabs, bricks, stones, slats with their own tone), the fine (grain, pores, fibres, chips).
Every noise wraps at the tile edge (common.py), so the maps are seamless; random choices are per element (slab, brick,
stone), so a repeat of the tile is hard to see within a few tiles.

Albedo: linear mean of every diffuse between 0.04 and 0.75, whites at most 0.7 (common.albedo_report prints them).
"""
import argparse
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common as C  # noqa: E402
from common import materials  # noqa: E402


class Tile:
    def __init__(self, name, size):
        self.name, self.n = name, size
        self.metres = materials.tile(name)
        self.mpp = self.metres / size
        self.u, self.v = C.grid(size)

    def cells(self, size_m):
        """Lattice cells across the tile for features of about size_m metres (an integer, so it wraps)."""
        return max(1, int(round(self.metres / size_m)))

    def fbm(self, size_m, octaves=5, seed=0, gain=.5):
        """Fractal noise of features about size_m; never fewer than 3 cells a tile, so no blob repeats once per tile."""
        return C.fbm(self.u, self.v, max(3, self.cells(size_m)), octaves, seed, gain)

    def white(self, seed=0, blur=0):
        r = np.random.default_rng(seed).random((self.n, self.n)).astype(np.float32)
        return C.blur(r, blur) if blur else r

    def stones(self, size_m, seed=0, jitter=1.0, warp=0.0):
        """Worley stones of about size_m: (edge distance 0..1-ish, stone id, F1) on the tile, optionally warped."""
        u, v = (C.warp(self.u, self.v, self.cells(size_m * 3), warp, seed + 5) if warp else (self.u, self.v))
        f1, f2, ident = C.worley(u, v, self.cells(size_m), seed, jitter)
        return f2 - f1, ident, f1


def base(t, hexcode):
    return np.broadcast_to(C.hexc(hexcode), (t.n, t.n, 3)).astype(np.float32).copy()


def joints(coord, pitch, width_m, metres):
    """0..1 mask of lines every `pitch` (in tile fraction) of width width_m; coord in 0..1."""
    d = np.abs((coord / pitch + .5) % 1 - .5) * pitch * metres
    return C.smooth(width_m * .5 + metres / 4096, width_m * .5 - metres / 4096, d)


# -- concrete family ------------------------------------------------------------------------------------------------------------------
def concrete(t, colour, seed, pores=1.0, aggregate=.5, large=.10, mid=.06, polish=0.0):
    """Shared concrete: broad blotches, a middle mottle, fine sand grain, aggregate specks and air pores."""
    col = base(t, colour)
    big = t.fbm(1.6, 4, seed)
    mot = t.fbm(.3, 5, seed + 1)
    grain = t.fbm(.003, 2, seed + 2)
    col = C.tint(col, big, large)
    col = C.tint(col, mot, mid)
    col = C.tint(col, grain, .04)
    e, ident, f1 = t.stones(.012, seed + 3, warp=.002)
    speck = (C.smooth(.18, .30, e) * (ident > 1 - aggregate * .4))
    col = C.mix(col, C.to_srgb(C.to_linear(col) * 1.25), speck * .6)
    dark = speck * (ident < .15)
    col = C.mix(col, '#5d5a55', dark * .5)
    pore_m = C.smooth(.10, .06, t.stones(.006, seed + 4)[2]) * (t.fbm(.4, 3, seed + 5) > .55) * pores
    col = C.mix(col, '#3c3a37', pore_m * .7)
    h = (big - .5) * .002 + (mot - .5) * .0008 + (grain - .5) * .0002 + speck * .0002 - pore_m * .0012
    rough = .86 - polish * .3 + (mot - .5) * .08 + pore_m * .1
    return col, h, rough


def Kerb(t):
    col, h, rough = concrete(t, '#b6b1a8', 51, pores=.6, large=.08)
    joint = joints(t.u, .5, .008, t.metres)
    col = C.mix(col, '#4b4844', joint * .8)
    h = h - joint * .006
    dirt = C.smooth(.55, .85, C.fbm(t.u, t.v * 1, (t.cells(.4), t.cells(.05)), 4, 53))
    col = C.mix(col, '#6f6a60', dirt * .3)
    return dict(col=col, h=h, rough=rough + dirt * .05, metal=0)


def Paver(t):
    # 0.6 x 0.3 m slabs, stretcher bond (rows of 0.3 m, every other row shifted 0.3 m), sand joints 5 mm
    m = t.metres
    rows = t.v * m / .3
    ri = np.floor(rows)
    cols = t.u * m / .6 + (ri % 2) * .5
    ci = np.floor(cols)
    fu, fv = (cols - ci) * .6, (rows - ri) * .3
    edge = np.minimum(np.minimum(fu, .6 - fu), np.minimum(fv, .3 - fv))
    joint = C.smooth(.004, .002, edge)
    nr, nc = int(round(m / .3)), int(round(m / .6))
    cid = C.rand(ci % nc, ri % nr, seed=61)
    tone = C.rand(ci % nc, ri % nr, seed=62)
    col, h, rough = concrete(t, '#b5afa4', 63, pores=.4, aggregate=.6, large=.06)
    lin = C.to_linear(col) * (.86 + .22 * cid[..., None])
    lin = np.where((tone > .78)[..., None], lin * np.array([1.02, .97, .9], np.float32), lin)
    col = C.to_srgb(lin)
    col = C.mix(col, '#8b8478', joint * .9)
    chamfer = C.smooth(.008, .0, edge)
    tilt = (C.rand(ci % nc, ri % nr, seed=64) - .5) * .002 * (fu / .6 - .5) + (C.rand(ci % nc, ri % nr, seed=65) - .5) * .002 * (fv / .3 - .5)
    h = h + tilt - chamfer * .003 - joint * .004
    gum = C.smooth(.02, .01, t.stones(.5, 66)[2] * .5) * (t.stones(.5, 66)[1] > .8)
    col = C.mix(col, '#55524d', gum * .7)
    dirt = C.smooth(.55, .8, t.fbm(1.2, 4, 67))
    col = C.mix(col, '#7c7568', dirt * .2)
    return dict(col=col, h=h, rough=rough - .05 + joint * .1, metal=0)


def Asphalt(t):
    """Aged asphalt: a tight mosaic of 6 to 12 mm stones, the light ones worn bare on top, black binder between; across
    the tile, darker patched rectangles of newer binder, wandering sealed cracks (tar snakes, glossy), fine map cracking
    in patches, tyre polish along a band and small oil drips. Structured, so the 5 m repeat hides and nothing shimmers."""
    m = t.metres
    col = base(t, '#5a5b5d')                                   # weathered: the binder has greyed
    big = t.fbm(1.2, 4, 71)
    col = C.tint(col, big, .07)
    col = C.tint(col, t.fbm(.35, 3, 79), .04)
    e, ident, f1 = t.stones(.009, 72, warp=.003)
    stone = C.smooth(.08, .25, e)
    tone = C.rand((ident * 1e6).astype(np.int64), seed=7)
    stone_col = C.mix(base(t, '#7a7772'), '#96928b', (tone > .55).astype(np.float32))
    stone_col = C.mix(stone_col, '#5a5753', (tone < .2).astype(np.float32))
    worn = C.smooth(.35, .65, t.fbm(.4, 4, 74))
    exposed = stone * (.35 + .4 * worn)
    col = C.lerp(col, stone_col, exposed)
    col = C.mix(col, '#363739', (1 - stone) * .22)
    # patches: two or three rectangles of newer, darker binder per tile, edges sealed
    pu, pv = np.floor(t.u * m / 1.25), np.floor(t.v * m / 1.0)
    pid = C.rand(pu % int(round(m / 1.25)), pv % int(round(m / 1.0)), seed=80)
    patch = (pid > .86).astype(np.float32)
    patch = C.blur(patch, 1)
    col = C.mix(col, '#3b3c3e', patch * .55)
    # tar snakes: sealed cracks that wander across the tile, 1 to 2 cm wide, glossy black
    su, sv = C.warp(t.u, t.v, 4, .06, 81)
    sn = C.worley(su, sv, 3, 82)
    snake = C.smooth(.025, .01, sn[1] - sn[0]) * C.smooth(.45, .6, t.fbm(.9, 3, 83))
    col = C.mix(col, '#1f2022', snake * .8)
    # map cracking: cell edges of 0.2 m blocks, in some areas only
    cu, cv = C.warp(t.u, t.v, t.cells(.5), .01, 75)
    ce = C.worley(cu, cv, t.cells(.18), 76)
    crack = C.smooth(.03, .008, ce[1] - ce[0]) * C.smooth(.6, .72, t.fbm(.7, 4, 77)) * (1 - patch)
    col = C.mix(col, '#232425', crack * .6)
    oil = C.smooth(.12, .04, t.stones(.4, 78)[2]) * (t.stones(.4, 78)[1] > .82)
    col = C.mix(col, '#2e2e2f', oil * .35)
    tyre = C.smooth(.3, .7, np.sin(t.v * math.tau * 2 + (t.fbm(1.5, 2, 84) - .5) * 2) * .5 + .5) * .5
    h = exposed * .0016 - crack * .0025 - (1 - stone) * .0006 + snake * .0008 - patch * .0003
    rough = .9 - exposed * .07 - oil * .2 - snake * .35 - tyre * .06 + patch * .02
    return dict(col=col, h=h, rough=rough, metal=0)


def Terrazzo(t):
    m = t.metres
    col = base(t, '#d2cbbd')
    col = C.tint(col, t.fbm(1.0, 4, 81), .05)
    # chips at three sizes
    layers = ((.02, 82, .55), (.008, 83, .45), (.004, 84, .35))
    h = np.zeros((t.n, t.n), np.float32)
    palette = np.array([C.hexc(c) for c in ('#5c5f63', '#2e2f31', '#d9d7d0', '#9a9387', '#7a5a46', '#6f7d72', '#b9b2a6')], np.float32)
    for size, seed, frac in layers:
        e, ident, f1 = t.stones(size, seed, jitter=.9, warp=size * .2)
        chip = C.smooth(.12, .22, e) * (ident < frac)
        pick = palette[(ident / frac * len(palette)).astype(int) % len(palette)]
        col = C.lerp(col, pick, chip * .95)
        h = h + chip * .00005
    # brass divider strips every 1.5 m, 4 mm
    strip = np.maximum(joints(t.u, .5, .004, m), joints(t.v, .5, .004, m))
    col = C.mix(col, '#a8894f', strip)
    metal = strip * .95
    wear = t.fbm(.7, 4, 85)
    rough = .38 + (wear - .5) * .12 + strip * .2
    col = C.mix(col, '#a69e8f', C.smooth(.6, .8, wear) * .15)
    return dict(col=col, h=h, rough=rough, metal=metal)


def CarpetTile(t):
    """Loop-pile carpet tiles, 0.5 m, laid quarter turned. The pile is a soft ladder of tufted ribs every 8 mm (never a
    one-pixel pattern: it shimmered), a heather of two yarns in 3 to 6 mm flecks, per-tile tone, tile seams, a worn
    walking line and a few spots."""
    m = t.metres
    i, j = np.floor(t.u * m / .5), np.floor(t.v * m / .5)
    turn = ((i + j) % 2) == 0
    fu = np.where(turn, t.u, t.v)
    fv = np.where(turn, t.v, t.u)
    rib = np.sin(fv * m / .008 * math.tau) * .5 + .5
    rib = rib * (.75 + .25 * C.value(fu * m / .012, fv * m / .008, (int(round(m / .012)), int(round(m / .008))), 91))
    fleck = C.fbm(t.u, t.v, t.cells(.004), 2, 92)
    col = base(t, '#59524c')                                   # charcoal-brown multi-level loop, as in office carpet
    col = C.mix(col, '#2f2b29', C.smooth(.52, .68, fleck) * .8)
    col = C.mix(col, '#76685a', C.smooth(.3, .2, fleck) * .5)
    # striations: wavy bands of darker and lighter yarn along the ribs, a few cm apart
    stri = np.sin((fv * m / .03 + C.fbm(t.u, t.v, t.cells(.1), 3, 95) * 3) * math.tau) * .5 + .5
    col = C.mix(col, '#2a2725', C.smooth(.65, .9, stri) * .16)
    col = C.tint(col, rib, .1)
    tid = C.rand(i % 4, j % 4, seed=93)
    col = C.tint(col, tid, .05)
    seam = np.maximum(joints(t.u, .25, .003, m), joints(t.v, .25, .003, m))
    col = C.mix(col, '#262321', seam * .45)
    trail = C.smooth(.6, .8, t.fbm(.8, 4, 94))
    col = C.mix(col, '#6a6259', trail * .14)
    spot = C.smooth(.05, .02, t.stones(.3, 96)[2] * .3) * (t.stones(.3, 96)[1] > .9)
    col = C.mix(col, '#3a332c', spot * .3)
    h = rib * .0008 - seam * .0008 - trail * .0002
    return dict(col=col, h=h, rough=.95 - trail * .05, metal=0)


def PaintedWall(t):
    col = base(t, '#d5d2ca')
    col = C.tint(col, t.fbm(1.2, 4, 101), .03)
    stipple = t.fbm(.003, 2, 102)
    roller = C.fbm(t.u, t.v, (t.cells(.25), t.cells(.02)), 3, 103)
    col = C.tint(col, roller, .015)
    marks = C.smooth(.72, .8, C.fbm(t.u, t.v * 1, (t.cells(.6), t.cells(.05)), 4, 104)) * C.smooth(.55, .7, t.fbm(1.5, 3, 105))
    col = C.mix(col, '#8f8b84', marks * .25)
    h = (stipple - .5) * .00025 + (roller - .5) * .0002
    return dict(col=col, h=h, rough=.78 + (stipple - .5) * .06, metal=0)


def WhiteSteel(t):
    """White paint on steel: a faint orange peel, slightly uneven gloss, touched-up patches a shade off, dust settled,
    rare small chips. Low dose of wear (WEAR); nothing at the one-pixel scale."""
    col = base(t, '#d4d3ce')
    col = C.tint(col, t.fbm(1.5, 4, 111), .03)
    peel = C.fbm(t.u, t.v, t.cells(.006), 2, 112)
    dust = C.smooth(.5, .8, t.fbm(.6, 5, 113))
    col = C.mix(col, '#a29d93', dust * .12)
    e, ident, f1 = t.stones(.5, 115, warp=.05)
    touch = C.smooth(.02, .06, e) * (ident > .88)
    col = C.mix(col, '#dcdad2', touch * .5)
    chips = C.smooth(.06, .03, t.stones(.4, 114)[2]) * (t.stones(.4, 114)[1] > .93)
    col = C.mix(col, '#6f6a62', chips * .6)
    h = (peel - .5) * .00012 - chips * .0002 + touch * .00004
    return dict(col=col, h=h, rough=.38 + (t.fbm(.3, 3, 116) - .5) * .08 + dust * .1 - touch * .06, metal=chips * .6)


def GreySteel(t):
    col = base(t, '#7b8085')
    big = t.fbm(1.0, 4, 121)
    col = C.tint(col, big, .06)
    # wear: patches and scratches down to bare steel
    wear = C.smooth(.74, .8, t.fbm(.12, 5, 122))
    scr = C.smooth(.985, .995, C.value(t.u * t.cells(.002), t.v * t.cells(.25), (t.cells(.002), t.cells(.25)), 124)) * C.smooth(.5, .7, t.fbm(.5, 3, 125))
    bare = np.clip(wear + scr, 0, 1)
    col = C.mix(col, '#a2a4a5', bare)
    rust = C.smooth(.75, .85, t.fbm(.2, 5, 126)) * C.smooth(.4, .7, big)
    col = C.mix(col, '#6b4128', rust * .6)
    grime = C.smooth(.5, .8, t.fbm(.7, 5, 127))
    col = C.mix(col, '#4b4a46', grime * .2)
    h = -bare * .0002 + rust * .0003 + (C.fbm(t.u, t.v, t.cells(.003), 3, 128) - .5) * .0001
    rough = .48 + bare * -.12 + rust * .35 + grime * .1
    return dict(col=col, h=h, rough=rough, metal=np.clip(bare * .95 + .05, 0, 1) * (1 - rust))


def Grating(t):
    # bearing bars every 1/34 m along v (bars run along u), cross bars every 0.1 m; galvanised; gaps dark and deep
    m = t.metres
    pv = 1 / 34
    bar = joints(t.v, pv, .005, m)
    cross = joints(t.u, .1, .006, m)
    solid = np.maximum(bar, cross)
    gal = C.fbm(t.u, t.v, t.cells(.05), 4, 131)
    col = C.mix(base(t, '#9ea2a1'), '#878c8b', C.smooth(.4, .7, gal))
    col = C.mix(col, '#c5c8c6', C.smooth(.75, .9, t.fbm(.01, 2, 132)) * .3)          # spangle
    dirt = C.smooth(.55, .8, t.fbm(.4, 4, 133))
    col = C.mix(col, '#5c5a54', dirt * .3)
    col = C.lerp(base(t, '#141414'), col, solid)
    d_bar = np.abs((t.v / pv + .5) % 1 - .5) * pv * m
    h = solid * .02 - (1 - solid) * .02 + bar * np.sqrt(np.clip(1 - (d_bar / .0025) ** 2, 0, 1)) * .001
    ao = np.where(solid > .5, 1.0, .25)
    return dict(col=col, h=h, rough=.55 + dirt * .15, metal=solid * .85, ao=ao)


def HazardStripe(t):
    m = t.metres
    band = C.smooth(-.01, .01, np.sin((t.u + t.v) * m / .25 * math.pi))      # 45 degrees, 0.25 m pitch along u
    col = C.lerp(base(t, '#1d1d1c'), base(t, '#cfa21f'), band)
    wear = C.smooth(.68, .74, t.fbm(.08, 6, 141)) * C.smooth(.4, .7, t.fbm(.5, 3, 142))
    col = C.mix(col, '#7a7a76', wear * .7)
    dirt = C.smooth(.5, .85, t.fbm(.4, 5, 142))
    col = C.mix(col, '#4c463b', dirt * .3)
    h = (t.fbm(.004, 2, 143) - .5) * .0002 - wear * .0004
    return dict(col=col, h=h, rough=.55 + wear * .2 + dirt * .1, metal=0)


def OakSlats(t):
    # vertical slats 0.08 m with 0.02 m dark gaps (20 across 2 m), grain along v, a tone per slat
    m = t.metres
    pitch = .1
    s = t.u * m / pitch
    si = np.floor(s)
    fs = (s - si) * pitch
    gap = C.smooth(.079, .081, fs)
    tone = C.rand(si % int(round(m / pitch)), seed=151)
    shift = C.rand(si % int(round(m / pitch)), seed=152)
    gx = t.u * m * 30 + shift[...] * 10
    ring = C.fbm(t.u + shift * .37, t.v, (t.cells(.004), t.cells(.4)), 4, 153)
    grain = np.sin((ring * 6 + gx * .02) * math.tau) * .5 + .5
    fine = C.fbm(t.u, t.v, (t.cells(.0015), t.cells(.08)), 3, 154)
    col = base(t, '#a7794b')
    lin = C.to_linear(col) * (.78 + .42 * tone[..., None])
    col = C.to_srgb(lin)
    col = C.mix(col, '#7a5230', C.smooth(.55, .9, grain) * .45)
    col = C.tint(col, fine, .1)
    col = C.lerp(col, base(t, '#1f1813'), gap)
    edge = C.smooth(.004, .0, np.minimum(fs, .08 - fs).clip(0)) * (1 - gap)
    h = -gap * .01 + (fine - .5) * .0002 + grain * .0001 - edge * .0005
    return dict(col=col, h=h, rough=.55 + (fine - .5) * .1 + gap * .3, metal=0, ao=1 - gap * .6)


def CeilingPanel(t):
    m = t.metres
    p = .6 / m
    grid_ = np.maximum(joints(t.u, p, .024, m), joints(t.v, p, .024, m))
    fiss = C.smooth(.9, .97, C.ridged(*C.warp(t.u, t.v, t.cells(.05), .01, 161), t.cells(.012), 3, 162))
    pin = C.smooth(.12, .06, t.stones(.008, 163)[2]) * (t.stones(.008, 163)[1] > .6)
    col = base(t, '#d3d2cd')
    col = C.tint(col, t.fbm(.6, 3, 164), .03)
    col = C.mix(col, '#a9a7a1', np.clip(fiss + pin, 0, 1) * .5)
    col = C.lerp(col, base(t, '#dddcd8'), grid_)
    shadow = np.maximum(joints(t.u, p, .034, m), joints(t.v, p, .034, m)) * (1 - grid_)
    col = C.mix(col, '#8d8b86', shadow * .4)
    h = -fiss * .0008 - pin * .0006 + grid_ * .004 - shadow * .001
    return dict(col=col, h=h, rough=.92 - grid_ * .5, metal=grid_ * .3)


def RedSand(t):
    """Mars-like test yard: fine red dust in soft wind ripples, drifts, darker coarse patches and wheel tracks; rocks are
    models (Science Center), so only a few half-buried pebbles here, the same red, never the chips of a terrazzo."""
    col = base(t, '#a35a3c')
    big = t.fbm(1.5, 5, 171)
    col = C.tint(col, big, .12)
    col = C.mix(col, '#7e4430', C.smooth(.55, .75, t.fbm(.5, 5, 172)) * .35)
    col = C.mix(col, '#b8714f', C.smooth(.6, .8, t.fbm(.9, 4, 177)) * .25)            # drift of lighter dust
    wu, wv = C.warp(t.u, t.v, 3, .05, 173)
    ripple = np.sin((wv * t.cells(.12) + (t.fbm(.6, 3, 178) - .5) * 3) * math.tau) * .5 + .5
    ripple = ripple * C.smooth(.35, .6, big)
    col = C.tint(col, ripple, .06)
    grain = C.fbm(t.u, t.v, t.cells(.003), 2, 174)
    col = C.tint(col, grain, .05)
    e, ident, f1 = t.stones(.04, 175, warp=.015)
    peb = C.smooth(.15, .4, e) * (ident > .9)
    col = C.lerp(col, C.to_srgb(C.to_linear(col) * .7), peb * .8)
    # tracks: two wheel ruts across the tile
    tr = np.abs(((t.u * 3 + (t.fbm(1.0, 2, 179) - .5) * .6) % 1) - .5)
    rut = C.smooth(.06, .03, tr) * C.smooth(.4, .55, t.fbm(1.2, 2, 180))
    col = C.mix(col, '#874832', rut * .2)
    h = (big - .5) * .015 + ripple * .004 + peb * .006 - rut * .006 + (grain - .5) * .0003
    return dict(col=col, h=h, rough=.95 - peb * .1, metal=0)


def Ballast(t):
    e, ident, f1 = t.stones(.045, 181, jitter=1.0, warp=.012)
    e2, id2, _ = t.stones(.02, 182, jitter=1.0, warp=.006)
    stone = C.smooth(.02, .2, e)
    small = C.smooth(.02, .18, e2) * (1 - stone)
    shade = np.where(stone > .05, ident, id2)
    pal = np.array([C.hexc(c) for c in ('#7a7671', '#8e8a84', '#615e5a', '#a19c95', '#6f6a64', '#857a6f')], np.float32)
    col = pal[(shade * len(pal)).astype(int) % len(pal)]
    facet = C.value(t.u * t.cells(.015), t.v * t.cells(.015), t.cells(.015), 183)
    col = C.tint(col, facet, .15)
    col = C.tint(col, t.fbm(.004, 2, 184), .06)
    rust = C.smooth(.6, .8, t.fbm(.6, 4, 185))
    col = C.mix(col, '#6a4a33', rust * .35)
    gap = np.clip(1 - stone - small, 0, 1)
    col = C.lerp(col, base(t, '#2a2826'), gap * .8)
    h = np.sqrt(np.clip(e, 0, .5)) * .05 * (stone > 0) + np.sqrt(np.clip(e2, 0, .5)) * .025 * small + facet * .004
    ao = .35 + .65 * C.smooth(0, .3, np.maximum(e, e2 * (small > .1)))
    return dict(col=col, h=h, rough=.9, metal=0, ao=ao)



def EpoxyFloor(t):
    """Clean room floor: glossy pale grey self-levelling epoxy over concrete. Long soft waves in the gloss, faint roller
    laps, the slab's saw cuts showing through as fine lines every 4 m... here 2 m, black heel and trolley marks, ghosts
    of old floor tape, a few small chips to the grey concrete, dust toward nowhere in particular."""
    m = t.metres
    col = base(t, '#c4c8c7')
    big = t.fbm(1.4, 4, 241)
    col = C.tint(col, big, .025)
    wave = C.fbm(t.u, t.v, t.cells(.6), 3, 242)
    lap = C.fbm(t.u, t.v, (t.cells(1.0), t.cells(.12)), 3, 243)
    col = C.tint(col, lap, .012)
    dj = np.minimum(jdist(t.u, .5, m), jdist(t.v, .5, m))
    cut = C.smooth(.0025, .001, dj)
    col = C.mix(col, '#9ea2a1', cut * .5)
    su, sv = C.warp(t.u, t.v, t.cells(.5), .06, 244)
    heel = C.smooth(.82, .9, C.fbm(su, sv, (t.cells(.04), t.cells(.25)), 3, 245)) * C.smooth(.5, .65, t.fbm(.9, 3, 246))
    col = C.mix(col, '#55585a', heel * .35)
    # tape ghosts: straight 50 mm bands, slightly yellowed and duller
    band = joints(t.u + .13, .5, .05, m) * C.smooth(.55, .65, t.fbm(1.0, 2, 247))
    col = C.mix(col, '#d4d2c4', band * .5)
    e, ident, f1 = t.stones(.4, 248)
    chip = C.smooth(.03, .015, f1 * .4) * (ident > .9)
    col = C.mix(col, '#8f8f8b', chip * .8)
    h = (wave - .5) * .0006 - cut * .0008 - chip * .0006
    rough = .14 + (wave - .5) * .06 + heel * .1 + band * .12 + chip * .4 + cut * .2
    return dict(col=col, h=h, rough=rough, metal=0)


def Glass(t):
    col = base(t, '#b3c8cb')
    smudge = t.fbm(.3, 5, 201)
    rain = C.smooth(.6, .85, C.fbm(t.u, t.v, (t.cells(.03), t.cells(.6)), 4, 202)) * C.smooth(.5, .7, t.fbm(1.5, 3, 203))
    spot = C.smooth(.03, .01, t.stones(.15, 204)[2]) * (t.stones(.15, 204)[1] > .7)
    alpha = .08 + .05 * smudge + .08 * rain + .1 * spot
    col = C.mix(col, '#9aa39a', np.clip(rain + spot, 0, 1) * .5)
    return dict(col=col, h=(smudge - .5) * .00002, rough=.03 + rain * .12 + spot * .2 + smudge * .03, metal=0, alpha=alpha)


def jdist(coord, pitch, metres):
    """Distance in metres to the nearest line every `pitch` (tile fraction) along coord."""
    return np.abs((coord / pitch + .5) % 1 - .5) * pitch * metres


def cracks(t, size_m, seed, width_m=.0012, share=.45, wander=.012):
    """Hairline cracks: the edges of warped cells about size_m across, only on some of them (share), 0..1."""
    u, v = C.warp(t.u, t.v, max(3, t.cells(size_m * .25)), wander, seed)
    f1, f2, ident = C.worley(u, v, t.cells(size_m), seed + 1)
    w = width_m / (t.metres / t.cells(size_m))                 # f2 - f1 is in cell units
    line = C.smooth(w * 1.5, w * .4, f2 - f1)
    keep = C.smooth(1 - share - .05, 1 - share + .05, C.fbm(*C.warp(t.u, t.v, 3, .05, seed + 2), max(3, t.cells(size_m * 1.5)), 3, seed + 3))
    return line * keep


def CastConcrete(t):
    col, h, rough = concrete(t, '#a49f96', 11, pores=1.2, aggregate=.6, large=.07, mid=.06)
    m = t.metres
    # plywood formwork panels 1.2 x 2.4 m... here 1 x 2 m on the 4 m tile: each panel its own tone and its own grain
    pi, pj = np.floor(t.u * m / 1.0), np.floor(t.v * m / 2.0)
    ptone = C.rand(pi % int(m), pj % int(m / 2), seed=12)
    col = C.tint(col, np.broadcast_to(ptone, t.u.shape), .12)
    col = C.tint(col, t.fbm(.003, 2, 18), .05)                 # sand grain
    grain = C.fbm(*C.warp(t.u, t.v, 6, .01, 13), (t.cells(.9), t.cells(.012)), 3, 14)
    col = C.tint(col, grain, .035)
    # panel joints: a thin dark line with a sharp grout fin beside it
    dj = np.minimum(jdist(t.u, 1 / m, m), jdist(t.v, 2 / m, m))
    line = C.smooth(.003, .0012, dj)
    fin = C.smooth(.007, .004, dj) - line
    col = C.mix(col, '#615c55', line * .85)
    col = C.mix(col, '#bdb8ae', np.clip(fin, 0, 1) * .4)
    h = h - line * .002 + np.clip(fin, 0, 1) * .0015
    # tie holes: 25 mm cones, plugged with darker mortar, on a 0.5 x 0.5 m grid inside each panel
    tu = (t.u * m / .5) % 1 - .5
    tv = (t.v * m / .5) % 1 - .5
    r = np.hypot(tu, tv) * .5
    hole = C.smooth(.014, .010, r)
    ring = C.smooth(.022, .016, r) - hole
    col = C.mix(col, '#5f5a53', hole * .9)
    col = C.mix(col, '#8a857c', np.clip(ring, 0, 1) * .5)
    h = h - hole * .008 - np.clip(ring, 0, 1) * .002
    # coarse aggregate showing through at kitten distance, hairline cracks, rain streaks from the lift lines
    e, ident, _ = t.stones(.018, 15, warp=.002)
    agg = C.smooth(.15, .3, e) * (ident > .72) * C.smooth(.4, .6, t.fbm(.5, 3, 16))
    col = C.mix(col, '#878279', agg * .5)
    crack = cracks(t, .5, 17)
    col = C.mix(col, '#55514b', crack * .7)
    h = h - crack * .0015
    streak = C.value(t.u * t.cells(.03), t.v * 2, (t.cells(.03), 2), 21) * C.value(t.u * t.cells(.4), t.v * 4, (t.cells(.4), 4), 22)
    streak = C.smooth(.4, .85, streak)
    col = C.mix(col, '#7a756c', streak * .22)
    # lift lines every 2 m with a darker band of laitance above, and broad water staining that reads from afar
    lift = C.smooth(.12, .0, jdist(t.v, .5, m)) * C.smooth(.3, .6, t.fbm(.8, 3, 23))
    col = C.mix(col, '#8a857b', lift * .18)
    wash = C.smooth(.45, .75, C.fbm(*C.warp(t.u, t.v, 3, .04, 24), (t.cells(.35), 3), 4, 25))
    col = C.mix(col, '#8b867c', wash * .16)
    rough = rough + streak * .05 + hole * .05
    return dict(col=col, h=h, rough=rough, metal=0)


def FloorConcrete(t):
    col, h, rough = concrete(t, '#a19d96', 23, pores=.3, aggregate=.45, large=.08, mid=.05, polish=.9)
    m = t.metres
    # saw-cut joints every 3 m, 4 mm, dark and dirty, a few chipped edges
    dj = np.minimum(jdist(t.u, .5, m), jdist(t.v, .5, m))
    cut = C.smooth(.0028, .0012, dj)
    chip = C.smooth(.012, .004, dj) * C.smooth(.68, .75, t.fbm(.05, 4, 24)) * (1 - cut)
    col = C.mix(col, '#3a3835', cut * .9)
    col = C.mix(col, '#7d7870', chip * .5)
    h = h - cut * .004 - chip * .0015
    # power-trowel marks: overlapping arcs from the machine's passes, seen as gloss more than colour
    e, ident, f1 = t.stones(.9, 25, jitter=.8)
    arcs = np.sin(f1 * .9 / .018 * math.tau + ident * 40) * .5 + .5
    arcs = arcs * C.smooth(.0, .25, e)
    col = C.tint(col, arcs, .025)
    rough = .34 + (arcs - .5) * .14 + (t.fbm(.8, 4, 31) - .5) * .1
    # sanded aggregate: small cut stones in the polish, visible up close
    e2, id2, _ = t.stones(.014, 26, warp=.002)
    stone = C.smooth(.18, .32, e2) * (id2 > .6)
    tones = C.rand((id2 * 1e6).astype(np.int64), seed=27)
    col = C.mix(col, C.mix(base(t, '#857f76'), '#b8b2a7', (tones > .5).astype(np.float32)), stone * .45)
    # hairline shrinkage cracks, faint scuffs and stains
    crack = cracks(t, .8, 28, width_m=.001, share=.35)
    col = C.mix(col, '#4d4944', crack * .6)
    su, sv = C.warp(t.u, t.v, t.cells(.5), .08, 32)
    scuff = C.smooth(.7, .82, C.fbm(su, sv, (t.cells(.06), t.cells(.5)), 4, 33)) * C.smooth(.45, .65, t.fbm(1.0, 3, 34))
    col = C.mix(col, '#5f5b55', scuff * .15)
    stain = C.smooth(.64, .74, t.fbm(.5, 5, 35))
    col = C.mix(col, '#857a69', stain * .14)
    h = h - crack * .001
    rough = rough + scuff * .15 - stain * .05 + cut * .4 + crack * .2
    return dict(col=col, h=h, rough=rough, metal=0)


def PadConcrete(t):
    """Pad deck: heavy concrete in 4 m slabs, fine staining, rust bleed, chipped joints and hairline cracks. No scorch:
    the pad module lays its own scorch decals, so the tile stays even from afar and shows no repeat."""
    col, h, rough = concrete(t, '#99948c', 41, pores=1.3, aggregate=.8, large=.05, mid=.07)
    m = t.metres
    dj = np.minimum(jdist(t.u, .5, m), jdist(t.v, .5, m))
    slab = C.smooth(.012, .007, dj)
    chip = C.smooth(.05, .015, dj) * C.smooth(.66, .74, t.fbm(.08, 4, 42)) * (1 - slab)
    col = C.mix(col, '#2e2b28', slab * .85)
    col = C.mix(col, '#b3ada2', chip * .4)
    h = h - slab * .01 - chip * .004
    # fine staining: small blots and water marks a few cm to 20 cm, everywhere a little
    blot = C.smooth(.6, .72, t.fbm(.1, 5, 43)) * C.smooth(.3, .7, t.fbm(.4, 3, 44))
    col = C.mix(col, '#6f6961', blot * .22)
    drip = C.smooth(.7, .8, t.fbm(.03, 3, 46))
    col = C.mix(col, '#7e776c', drip * .12)
    # rust bleed from embedded steel: small, rare
    e, ident, f1 = t.stones(.5, 45)
    rust = C.smooth(.1, .0, f1) * (ident > .85)
    rust = np.clip(np.maximum(rust, C.blur(rust, 5) * 1.4), 0, 1)
    col = C.mix(col, '#7b4a2b', rust * .35)
    crack = cracks(t, 1.0, 47, width_m=.0018, share=.35)
    col = C.mix(col, '#4a4641', crack * .65)
    h = h - crack * .002
    rough = rough + chip * .05 + crack * .1
    return dict(col=col, h=h, rough=np.clip(rough, .6, 1), metal=0)


def RailSteel(t):
    """Weathered rail web and foot: brown rust over dark mill scale, in long streaks along the rail (u) and small
    patches, never a blotch big enough to read up close; flakes and pits as structure, not noise."""
    col = base(t, '#644433')
    big = t.fbm(.5, 4, 191)
    col = C.tint(col, big, .05)
    along = C.fbm(t.u, t.v, (t.cells(.4), t.cells(.015)), 4, 196)          # streaks along the rail
    scale_ = C.smooth(.5, .7, along * .6 + t.fbm(.05, 4, 192) * .4)
    col = C.mix(col, '#3e3834', scale_ * .45)                              # mill scale
    e, ident, f1 = t.stones(.012, 193, warp=.004)
    flake = C.smooth(.1, .25, e) * (ident > .7) * C.smooth(.45, .65, t.fbm(.15, 3, 197))
    col = C.mix(col, '#8a5532', flake * .35)
    pit = C.smooth(.08, .04, t.stones(.006, 198)[2]) * (t.stones(.006, 198)[1] > .8)
    col = C.mix(col, '#3a2a20', pit * .4)
    h = flake * .0004 - pit * .0003 + (along - .5) * .0003
    return dict(col=col, h=h, rough=.78 + flake * .12 - scale_ * .2, metal=.35 + scale_ * .4 - flake * .3)


def RailHead(t):
    """The running surface of a rail head: bright polished steel, fine isotropic scratches, a little dark contact
    grime and the odd rust spot."""
    col = base(t, '#a6a49f')
    col = C.tint(col, t.fbm(.2, 4, 201), .06)
    scr = C.smooth(.82, .9, C.fbm(*C.warp(t.u, t.v, 6, .03, 202), (t.cells(.25), t.cells(.002)), 3, 203))
    scr2 = C.smooth(.82, .9, C.fbm(*C.warp(t.u, t.v, 6, .03, 204), (t.cells(.002), t.cells(.25)), 3, 205))
    s = np.maximum(scr, scr2)
    col = C.mix(col, '#c3c2bd', s * .4)
    grime = C.smooth(.55, .8, t.fbm(.05, 4, 206))
    col = C.mix(col, '#55534f', grime * .3)
    rust = C.smooth(.8, .86, t.fbm(.03, 4, 207))
    col = C.mix(col, '#7a4a2c', rust * .6)
    h = s * .00005 - rust * .0002
    return dict(col=col, h=h, rough=.22 + grime * .15 + rust * .5 - s * .05, metal=np.clip(.95 - rust - grime * .3, 0, 1))


def Lawn(t):
    """Mown lawn (Terrain bucket: blends with the ground's colour): mowing stripes, clumps and small dry spots, clover,
    blades as soft 1 to 4 cm streaks rather than single pixels."""
    col = base(t, '#5b7a3b')
    big = t.fbm(.8, 5, 211)
    col = C.tint(col, big, .08)
    col = C.mix(col, '#7d8445', C.smooth(.66, .8, t.fbm(.35, 5, 212)) * .2)          # small dry spots
    stripe = np.sin(t.u * math.tau * t.metres / 2.0 * .5) * .5 + .5               # mower passes 1 m wide
    col = C.tint(col, stripe, .05)
    blades = C.fbm(t.u, t.v, (t.cells(.008), t.cells(.03)), 2, 213)
    blades2 = C.fbm(t.u, t.v, (t.cells(.03), t.cells(.008)), 2, 214)
    b = np.maximum(blades, blades2)
    col = C.tint(col, b, .22)
    col = C.mix(col, '#3c5228', C.smooth(.3, .15, b) * .4)
    clover = C.smooth(.08, .04, t.stones(.03, 215)[2]) * (t.stones(.03, 215)[1] > .85)
    col = C.mix(col, '#4e7a34', clover * .5)
    h = b * .003 + clover * .0015
    return dict(col=col, h=h, rough=.92, metal=0)


def Firebrick(t):
    """Flame trench firebrick: buff to brown bricks, courses of two heights, some half bricks and some replaced with
    paler new ones, every course set off by its own amount, joints uneven, faces spalled, soot in streaks."""
    m = t.metres
    nr = int(round(m / .125))
    rows = t.v * m / .125
    ri = np.floor(rows)
    off = C.rand(ri % nr, seed=220)
    half = C.rand(ri % nr, seed=236) > .75                                     # some courses of half bricks
    blen = np.where(half, .125, .25)
    nc = np.where(half, int(round(m / .125)), int(round(m / .25)))
    cols = t.u * m / blen + off
    ci = np.floor(cols)
    fu, fv = (cols - ci) * blen, (rows - ri) * .125
    bid = (ci % nc) + 1000 * (ri % nr)
    jw = .003 + .004 * C.rand(ci % nc, ri % nr, seed=228)                       # joint half width per brick, 3 to 7 mm
    tilt = (C.rand(ci % nc, ri % nr, seed=229) - .5) * .02
    fv2 = fv + (fu - blen / 2) * tilt
    wob = (t.fbm(.05, 3, 230) - .5) * .004
    edge = np.minimum(np.minimum(fu, blen - fu), np.minimum(fv2, .125 - fv2)) + wob
    joint = C.smooth(jw + .0015, jw - .0005, edge)
    tone = C.rand(ci % nc, ri % nr, seed=221)
    hue = C.rand(ci % nc, ri % nr, seed=222)
    new = C.rand(ci % nc, ri % nr, seed=237) > .93
    col = base(t, '#8d6c4c')
    lin = C.to_linear(col) * (.6 + .5 * tone[..., None])
    lin = C.lerp(lin, lin * np.array([1.2, .82, .66], np.float32), hue * .7)
    lin = np.where(new[..., None], C.to_linear(C.hexc('#b89a74')) * (.9 + .2 * tone[..., None]), lin)
    col = C.to_srgb(lin)
    col = C.tint(col, t.fbm(.04, 4, 231), .12)
    sand = t.fbm(.004, 2, 223)
    col = C.tint(col, sand, .08)
    # spalls: broken faces, lighter and recessed, on some bricks
    spall = C.smooth(.6, .66, t.fbm(.025, 4, 224)) * (C.rand(ci % nc, ri % nr, seed=232) > .7) * C.smooth(.004, .012, edge)
    col = C.mix(col, '#9c7a58', spall * .4)
    chip = C.smooth(.014, .0, edge) * C.smooth(.55, .75, t.fbm(.03, 3, 233))
    col = C.mix(col, '#a98a68', chip * .4)
    col = C.lerp(col, base(t, '#6a6259'), joint)
    # soot: vertical streaks and a per-brick wash, less on the new bricks
    soot = C.smooth(.45, .8, C.fbm(*C.warp(t.u, t.v, 4, .03, 225), (t.cells(.12), max(3, t.cells(.8))), 5, 226))
    soot = np.clip(soot * .85 + C.rand(ci % nc, ri % nr, seed=234) * .15 - .05, 0, 1) * np.where(new, .4, 1.0)
    col = C.mix(col, '#1f1c1a', soot * .5)
    glaze = C.smooth(.7, .8, t.fbm(.3, 4, 227)) * soot
    h = -joint * .006 - chip * .003 - spall * .004 + (sand - .5) * .0003 + (tone - .5) * .0008 + (t.fbm(.03, 3, 235) - .5) * spall * .003
    rough = .87 - glaze * .3 + joint * .05 + spall * .05
    return dict(col=col, h=h, rough=rough, metal=0)


# -- wear (art.md "Wear"): light, cause-driven, the same everywhere so no mark repeats; large stains belong in decals ----
WEAR = dict(WhiteSteel=.35, EpoxyFloor=.5, PaintedWall=.7, CeilingPanel=.5, Terrazzo=.8, Glass=.7, RailHead=.8,
            Lawn=0, RedSand=0, Ballast=0)                       # dose per material, 1 = light (the default)
METALS = {'WhiteSteel', 'GreySteel', 'Grating', 'RailSteel', 'RailHead', 'HazardStripe'}
FLOORS = {'EpoxyFloor', 'FloorConcrete', 'PadConcrete', 'Asphalt', 'Terrazzo', 'Paver', 'Kerb', 'CarpetTile', 'Grating', 'OakSlats'}


def scratches(t, seed, per_m2=40, length=(.01, .08)):
    """Fine scratches: thin, slightly bent strokes at every angle, 1 to 8 cm, wrapped round the tile; 0..1."""
    rng = np.random.default_rng(seed)
    k = int(per_m2 * t.metres ** 2)
    ppm = t.n / t.metres
    x0, y0 = rng.uniform(0, t.n, (2, k))
    ang = rng.uniform(0, math.tau, k)
    ln = rng.uniform(*length, k) * ppm
    bend = rng.normal(0, .25, k)
    op = rng.uniform(.4, 1, k)
    steps = int(length[1] * ppm * 2) + 2
    f = np.linspace(0, 1, steps)[None, :]
    a2 = ang[:, None] + bend[:, None] * f
    x = (x0[:, None] + np.cos(a2) * ln[:, None] * f).ravel()
    y = (y0[:, None] + np.sin(a2) * ln[:, None] * f).ravel()
    w = np.repeat(op, steps)
    out = np.zeros((t.n, t.n), np.float32)
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - xi, y - yi
    for dx, dy, wt in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
        np.add.at(out, ((yi + dy) % t.n, (xi + dx) % t.n), w * wt)
    return np.clip(out * 1.6, 0, 1)

def wear(t, r, name):
    """Handling smudges and fine scratches in the roughness, dust settled in the low parts, and on metals faint rust
    runs, on floors small oil drops and fine scuffs. Strength WEAR[name] (default 1, light)."""
    dose = WEAR.get(name, 1.0)
    if not dose:
        return r
    col = np.clip(r['col'], 0, 1)
    rough = np.broadcast_to(np.asarray(r['rough'], np.float32), (t.n, t.n)).copy()
    metal = np.broadcast_to(np.asarray(r['metal'], np.float32), (t.n, t.n)).copy()
    h = r['h'] if np.ndim(r['h']) else np.zeros((t.n, t.n), np.float32)
    # smudges: soft patches 3 to 10 cm, up and down in roughness
    half = Tile(name, t.n // 2)                # broad fields at half size, doubled (they are smooth)
    lo = lambda a: np.repeat(np.repeat(a, 2, 0), 2, 1)
    smudge = lo(half.fbm(.06, 4, 901)) - .5
    rough = rough + smudge * .26 * dose
    # fine scratches in all directions, sparse; brighter and glossier on metal, lighter on paint and stone
    sc = scratches(t, 960, per_m2=40 * dose)
    sc = sc * min(1., dose + .3)
    if name in METALS:
        col = C.mix(col, C.to_srgb(np.clip(C.to_linear(col) * 1.4 + .04, 0, 1)), sc * .8)
        rough = rough - sc * .2
    else:
        col = C.mix(col, C.to_srgb(np.clip(C.to_linear(col) * 1.15, 0, 1)), sc * .35)
        rough = rough + sc * .06
    # dust in the low parts (from the height), a grey-beige film
    low = np.clip(-(h - C.blur(h, max(2, t.n // 256))) / (np.std(h) * 3 + 1e-9), 0, 1) if np.ptp(h) > 0 else 0
    dust = np.clip(low * .6 + C.smooth(.6, .8, lo(half.fbm(.15, 4, 920))) * .3, 0, 1) * dose
    col = C.mix(col, '#9d968a', dust * .18)
    rough = rough + dust * .06
    if name in METALS:                       # faint rust runs: short thin streaks down the tile's v (up on walls)
        runs = C.smooth(.78, .9, C.fbm(t.u, t.v, (t.cells(.008), max(3, t.cells(.25))), 3, 930)) * C.smooth(.6, .75, lo(half.fbm(.3, 3, 931)))
        col = C.mix(col, '#7a4a2e', runs * .22 * dose)
        rough = rough + runs * .1 * dose
        metal = metal - runs * .3 * dose
    if name in FLOORS:                       # small oil drops and fine scuffs where feet and wheels go
        e, ident, f1 = t.stones(.25, 940)
        oil = C.smooth(.05, .02, f1 * .25) * (ident > .93)
        col = C.mix(col, '#2c2a28', oil * .3 * dose)
        rough = rough - oil * .2 * dose
        scuff = C.smooth(.75, .85, C.fbm(*C.warp(t.u, t.v, 6, .08, 941), (t.cells(.15), t.cells(.02)), 3, 942)) * C.smooth(.5, .7, lo(half.fbm(.6, 3, 943)))
        col = C.mix(col, '#55524d', scuff * .1 * dose)
        rough = rough + scuff * .08 * dose
    r = dict(r, col=col, rough=np.clip(rough, .04, 1), metal=np.clip(metal, 0, 1))
    if 'alpha' in r and name == 'Glass':     # dust and dried drops on glass, toward a little more opacity
        _, ident, f1 = t.stones(.01, 950)
        r['alpha'] = np.clip(np.asarray(r['alpha']) + dust * .05 + C.smooth(.08, .04, f1) * (ident > .9) * .08 * dose, 0, 1)
    return r

MATERIALS = {k: v for k, v in list(globals().items()) if k in materials.TABLE and materials.is_tiling(k)}


def make(name, size):
    t = Tile(name, size)
    r = wear(t, MATERIALS[name](t), name)
    # albedo kept inside 0.035..0.72 linear: darker cracks and gaps come from the AO channel and the normal, not from
    # black paint; nothing is whiter than fresh paint
    col = C.to_srgb(np.clip(C.to_linear(np.clip(r['col'], 0, 1)), .035, .72))
    h = r['h'] if np.ndim(r['h']) else np.zeros((size, size), np.float32)
    h = C.blur(h, 1)                                           # nothing at the one-pixel scale in the normal map
    normal = C.normal_from_height(h, t.mpp)
    ao = C.cavity(h, max(2, size // 256)) if np.ptp(h) > 0 else np.ones((size, size), np.float32)
    if 'ao' in r:
        ao = ao * r['ao']
    rough = C.blur(np.broadcast_to(np.asarray(r['rough'], np.float32), (size, size)), 1)
    metal = np.broadcast_to(np.asarray(r['metal'], np.float32), (size, size))
    maps = dict(Diffuse=col, Normal=normal, ORM=C.orm(ao, rough, metal))
    if materials.blended(name):
        maps['Alpha'] = np.clip(np.broadcast_to(np.asarray(r.get('alpha', 1.0), np.float32), (size, size)), 0, 1)
    return maps


def main():
    a = argparse.ArgumentParser()
    a.add_argument('names', nargs='*')
    a.add_argument('--size', type=int, default=0)
    a.add_argument('--out', default='')
    a = a.parse_args()
    for name in a.names or MATERIALS:
        size = a.size or materials.TABLE[name][1]
        maps = make(name, size)
        rep = C.albedo_report(name, maps['Diffuse'])
        print(f"ALBEDO {name}: mean {rep['mean']:.3f} p2 {rep['p2']:.3f} p98 {rep['p98']:.3f}", flush=True)
        if a.out:
            for which, img in maps.items():
                C.write_png(Path(a.out) / f'{materials.tex_name(name, which)}.png', img)
        else:
            C.install(name, maps)


if __name__ == '__main__':
    main()
