"""Maps of the railway's two atlases: Platform (the launch platform) and Railway (locomotives, rails, track equipment).

    blender --background --factory-startup out/railway.blend --python railway_bake.py -- [--samples 48] [--reuse]

Two halves, see railway_kit.py for the layout:
* Trim cells (top of each atlas) are drawn here in 2D with numpy: tread plate, riveted girder webs, stencils, hazard
  bands, the rail's running surface and rusty web, the ballast bed with sleepers for far off, cable trough lids, grates,
  fishplates, the locomotives' name boards, numbers and emblem. Height maps give their normals and cavities.
* The auto region (every other face, unwrapped by railway_kit.layout_uvs) is baked by Cycles from the model: surface id,
  world position, world normal, edge (bevel against flat normal), ambient occlusion and a tangent normal map with
  rounded edges. These passes are cached in out/railway-bake/ (--reuse skips the bake) and painted here: base colour per
  named surface, edge wear on paint, rust runs, grime in cavities and near the ground, soot round the flame hole, oil.
Writes assets/Textures/Complex_{Platform,Railway}_{Diffuse,Normal,ORM,Emissive}.png (Normal OpenGL, ORM = occlusion,
roughness, metal; Emissive alpha 1 = glows always, 0 = after dusk)."""
import math
import sys
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout as lay  # noqa: E402
import materials  # noqa: E402
import railway_kit as rk  # noqa: E402
sys.path.insert(0, str(HERE / 'surfaces'))
import draw  # noqa: E402

N = rk.ATLAS
CACHE = lay.OUT / 'railway-bake'
PASSES = ('ID', 'POS', 'WN', 'EDGE', 'AO', 'NRM')
L = lay.L
TOP, DECK = L['rail']['topZ'], lay.DECK
PX, PY, PH = lay.RAIL.platform(0.0)            # the platform at rest (as built)


def hexc(h):
    h = h.lstrip('#')
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], np.float32)


# Surfaces: base colour (sRGB), roughness, metal, style. Styles: paint (edge chips, rust runs, grime), steel (bare,
# rust bloom), rubber, glow (a lamp lens), concrete, rust, plain.
SURF = {
    'Paint': ('#8f918c', .62, 0, 'paint'), 'PaintDark': ('#5d605e', .6, 0, 'paint'), 'DarkSteel': ('#45474a', .55, .35, 'steel'),
    'Oily': ('#2c2a27', .38, .2, 'oily'), 'Scorch': ('#3a3530', .85, .1, 'scorch'), 'Machined': ('#a9abac', .32, 1, 'steel'),
    'Yellow': ('#d7a11f', .55, 0, 'paint'), 'Galv': ('#a3a8a8', .5, .85, 'galv'), 'Rubber': ('#1d1d1e', .85, 0, 'rubber'),
    'Cabinet': ('#8d9690', .5, 0, 'paint'), 'Lamp': ('#f4efe0', .15, 0, 'lamp'), 'Red': ('#a3291f', .5, 0, 'paint'),
    'Hazard': ('#d7a11f', .55, 0, 'hazard'), 'Skip': ('#7f817e', .6, 0, 'paint'),
    'Navy': ('#243552', .42, 0, 'paint'), 'Cream': ('#d9ccaa', .42, 0, 'paint'), 'Black': ('#222324', .6, .1, 'paint'),
    'SignalRed': ('#5a0e0c', .1, 0, 'lens'), 'SignalGreen': ('#26c45a', .1, 0, 'lit'), 'SignalAmber': ('#5a3a0a', .1, 0, 'lens'),
    'Concrete': ('#a09b92', .9, 0, 'concrete'), 'Rust': ('#6e4b36', .8, .3, 'rust'), 'Interior': ('#8e9a8c', .6, 0, 'paint'),
    'Seat': ('#4a3a2c', .7, 0, 'rubber'), 'Panel': ('#3a4046', .5, .2, 'panel'), 'Grey': ('#7d8082', .55, .2, 'steel'),
    'Wood': ('#6f5338', .8, 0, 'plain'),
}
RUST = hexc('#6a3f26')
DIRT = hexc('#6f6352')
SOOT = hexc('#1a1816')


# -- noise ----------------------------------------------------------------------------------------------------------------------------
def _hash(ix, iy, iz, seed):
    h = (ix * 374761393 + iy * 668265263 + iz * 2147483647 + seed * 974634899) & 0xffffffff
    h = ((h ^ (h >> 13)) * 1274126177) & 0xffffffff
    return ((h ^ (h >> 16)) & 0xffff).astype(np.float32) / 65535.0


def vnoise(p, scale, seed=0):
    """Value noise of points p (..., 3) at feature size `scale` (same units), in 0..1."""
    q = p / scale
    i = np.floor(q).astype(np.int64)
    f = q - i
    f = f * f * (3 - 2 * f)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2])
                out = out + w * _hash(i[..., 0] + dx, i[..., 1] + dy, i[..., 2] + dz, seed)
    return out


def fbm(p, scale, oct=4, seed=0):
    out, amp, tot = 0, 1.0, 0
    for o in range(oct):
        out = out + amp * vnoise(p, scale / 2 ** o, seed + o * 17)
        tot += amp
        amp *= .5
    return out / tot


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    t = np.asarray(t, np.float32)
    if t.ndim and np.ndim(a) and np.shape(a)[-1] == 3 and t.shape[-1:] != (3,):
        t = t[..., None]
    return a + (b - a) * t


def blur(a, r):
    """Box blur of a 2D array, radius r px (twice, near Gaussian)."""
    for _ in range(2):
        k = 2 * r + 1
        c = np.cumsum(np.pad(a, ((r + 1, r), (0, 0)), mode='edge'), 0)
        a = (c[k:] - c[:-k]) / k
        c = np.cumsum(np.pad(a, ((0, 0), (r + 1, r)), mode='edge'), 1)
        a = (c[:, k:] - c[:, :-k]) / k
    return a


def normals_from_height(h, mpp, strength=1.0):
    """Tangent normals (OpenGL, +y up the image) of a height map h (metres), mpp metres per pixel (x, y)."""
    gy, gx = np.gradient(h)
    sx, sy = gx / mpp[0] * strength, -gy / mpp[1] * strength          # slopes along +u and +v (rows run down)
    n = np.stack([-sx, -sy, np.ones_like(h)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


# -- lettering and the emblem with surfaces/draw.py ----------------------------------------------------------------------------------
def _signs():
    """The emblem and its pictures, taken from surfaces/atlases.py (that file runs on import, so only its functions)."""
    import ast
    src = (HERE / 'surfaces' / 'atlases.py').read_text(encoding='utf-8')
    keep = [n for n in ast.parse(src).body if isinstance(n, ast.FunctionDef) and n.name in ('emblem', 'rocket', 'kitten', 'star')]
    ns = {'math': math, 'np': np, 'draw': draw}
    exec(compile(ast.Module(body=keep, type_ignores=[]), 'atlases.py', 'exec'), ns)
    return ns


SIGNS = None


def emblem(cv, cx, cy, r):
    global SIGNS
    SIGNS = SIGNS or _signs()
    SIGNS['emblem'](cv, cx, cy, r)


def _resample(a, h, w):
    """Linear resample of a (H, W, C) array to (h, w, C)."""
    H, W = a.shape[:2]
    ys, xs = (np.arange(h) + .5) * H / h - .5, (np.arange(w) + .5) * W / w - .5
    y0 = np.clip(np.floor(ys).astype(int), 0, H - 1)
    x0 = np.clip(np.floor(xs).astype(int), 0, W - 1)
    y1, x1 = np.clip(y0 + 1, 0, H - 1), np.clip(x0 + 1, 0, W - 1)
    fy, fx = np.clip(ys - y0, 0, 1)[:, None, None], np.clip(xs - x0, 0, 1)[None, :, None]
    a00, a01, a10, a11 = a[y0][:, x0], a[y0][:, x1], a[y1][:, x0], a[y1][:, x1]
    return (a00 * (1 - fx) + a01 * fx) * (1 - fy) + (a10 * (1 - fx) + a11 * fx) * fy


def drawn(c, fn):
    """Draw fn(cv, ppm) on a transparent canvas of the cell's metres at even pixels per metre (cv in px, y down),
    resampled onto the cell; returns its rgba (straight alpha)."""
    ppm = max(c.w / c.mw, c.h / c.mh)
    cv = draw.Canvas(max(2, int(round(c.mw * ppm))), max(2, int(round(c.mh * ppm))))
    fn(cv, ppm)
    return _resample(cv.img, c.h, c.w)


def stencil(cv, s, x, y, size, colour, font='bold', align='center'):
    """Stencilled text: real letters with a bridge across each one, overspray painted separately (see sprayed)."""
    w = cv.text_width(s, size, font)
    x0 = {'left': x, 'center': x - w / 2, 'right': x - w}[align]
    cv.text(s, x0, y, size, colour, font=font)
    acc = 0.0
    for k, ch in enumerate(s):
        wch = cv.text_width(s[:k + 1], size, font) - acc
        if ch.strip() and ch not in '-.':
            cx = x0 + acc + wch / 2
            xa, xb = int(cx - size * .035), int(math.ceil(cx + size * .035))
            ya, yb = int(y - size * .75), int(y + size * .05)
            cv.img[max(0, ya):max(0, yb), max(0, xa):max(0, xb), 3] = 0     # the bridge
        acc += wch


def sprayed(c, rgba, colour, seed, spray=.35):
    """Paint a stencil's rgba onto a canvas with a little overspray round it and a worn, uneven coat."""
    a = rgba[..., 3]
    r = max(1, int(round(c.w / c.mw * .006)))
    halo = np.clip(blur(a, r) * 1.6, 0, 1) * spray * (.5 + .5 * c.noise(.05, seed, 2))
    coat = a * (.75 + .25 * smooth(.3, .7, c.noise(.08, seed + 1, 2)))
    c.paint(np.maximum(halo * (1 - a), 0) + coat, colour, rough=.55)


def drawn_paint(c, rgba, rough=.45):
    """Paint drawn artwork (its own colours) onto a canvas."""
    a = rgba[..., 3]
    c.col = mix(c.col, rgba[..., :3], a)
    c.rough = mix(c.rough, rough, a)


# -- canvas: one cell's maps -------------------------------------------------------------------------------------------------------------
class Canvas:
    """Maps of one cell, rows top-down: colour (sRGB), height (m), rough, metal, ao, emission (rgba). x, y in metres."""

    def __init__(self, w, h, mw, mh, colour, rough, metal):
        self.w, self.h, self.mw, self.mh = w, h, mw, mh
        self.col = np.ones((h, w, 3), np.float32) * hexc(colour) if isinstance(colour, str) else np.ones((h, w, 3), np.float32) * colour
        self.hgt = np.zeros((h, w), np.float32)
        self.rough = np.full((h, w), rough, np.float32)
        self.metal = np.full((h, w), metal, np.float32)
        self.ao = np.ones((h, w), np.float32)
        self.em = np.zeros((h, w, 4), np.float32)
        xs = (np.arange(w) + .5) / w * mw
        ys = (np.arange(h) + .5) / h * mh
        self.x, self.y = np.meshgrid(xs, ys)                       # y down the picture
        self.p = np.stack([self.x, self.y, np.zeros_like(self.x)], -1)

    def noise(self, scale, seed=0, oct=3):
        return fbm(self.p, scale, oct, seed)

    def paint(self, mask, colour, rough=None, metal=None):
        c = hexc(colour) if isinstance(colour, str) else colour
        self.col = mix(self.col, c, mask)
        if rough is not None:
            self.rough = mix(self.rough, rough, mask)
        if metal is not None:
            self.metal = mix(self.metal, metal, mask)

    def rivets(self, xs, ys, r=.012, hgt=.01):
        """Round heads at all (x, y) combinations (metres)."""
        for y in ys:
            for x in xs:
                d = np.hypot(self.x - x, self.y - y)
                dome = np.sqrt(np.clip(1 - (d / r) ** 2, 0, 1)) * hgt
                self.hgt = np.maximum(self.hgt, dome)

    def weather(self, seed, rust=.5, grime=.5, chips=.4):
        """Paint ageing: streaks from the top down, grime toward the bottom, chips at the borders."""
        n = self.noise(.4, seed)
        streak = fbm(np.stack([self.x * 14, self.y * .6, np.zeros_like(self.x)], -1), 1.0, 3, seed + 5)
        self.col *= (1 + .10 * (n - .5))[..., None]
        runs = smooth(.6, .85, streak) * rust
        self.paint(runs * .55, RUST, rough=.75)
        low = np.clip(self.y / self.mh, 0, 1) ** 2
        self.paint(low * grime * .5 * self.noise(.3, seed + 9), DIRT, rough=.8)
        edge = np.minimum.reduce([self.x, self.mw - self.x, self.y, self.mh - self.y])
        ch = (smooth(.04, 0, edge) * self.noise(.05, seed + 3, 2) > .45 - .2 * chips).astype(np.float32)
        self.paint(ch * .9, '#55524c', rough=.6, metal=.5)

    def finish(self, mpp_scale=1.0):
        """Cavity occlusion from the height map, and the normals."""
        mpp = (self.mw / self.w, self.mh / self.h)
        r = max(1, int(.02 / mpp[0]))
        cav = np.clip((blur(self.hgt, r) - self.hgt) * 60, 0, .6)
        self.ao = np.clip(self.ao - cav, 0, 1)
        self.nrm = normals_from_height(self.hgt, mpp, mpp_scale)


# -- Platform cells ---------------------------------------------------------------------------------------------------------------------
def tread(c, seed, worn=.5, soot=0.0):
    """Diamond tread plate: lugs 25 x 6 mm on a 30 mm grid, alternating 45 degrees. Calm and without features that
    give the plate away when it repeats: worn bright where walked, scratches, dried puddle rings; soot (variant Deck2)
    fans in from the picture's bottom edge (the deck turns these plates so that edge faces the flame hole)."""
    rng = np.random.default_rng(seed)
    g = .032
    i, j = np.floor(c.x / g), np.floor(c.y / g)
    fx, fy = c.x / g - i - .5, c.y / g - j - .5
    sgn = np.where((i + j) % 2 == 0, 1.0, -1.0)
    a = (fx + sgn * fy) / math.sqrt(2)
    b = (fx - sgn * fy) / math.sqrt(2)
    lug = np.clip(1 - (a / .40) ** 2 - (b / .10) ** 2, 0, 1)
    c.hgt += np.sqrt(lug) * .0018
    c.col *= (1 + .05 * (c.noise(1.5, seed, 2) - .5) + .03 * (c.noise(.2, seed + 7, 2) - .5))[..., None]
    path = smooth(.4, .8, c.noise(1.6, seed, 2)) * worn
    top = (lug > .3).astype(np.float32) * path
    c.paint(top * .7, '#9fa09c', rough=.35, metal=.8)
    # dried puddles: a pale mineral ring and a slightly darker, smoother inside
    pud = c.noise(.9, seed + 11, 3)
    inside = smooth(.66, .7, pud)
    ring = np.clip(1 - np.abs(pud - .68) / .012, 0, 1)
    c.paint(inside * .18, '#5e605b', rough=.45)
    c.paint(blur(ring, 2) * .12, '#a9a79d', rough=.75)
    # scratches: thin bright lines in a few directions
    sc = np.zeros_like(c.x)
    for _ in range(14):
        x0, y0 = rng.uniform(0, c.mw), rng.uniform(0, c.mh)
        an = rng.uniform(0, math.pi)
        ln = rng.uniform(.15, .7)
        dx, dy = math.cos(an), math.sin(an)
        t_ = np.clip((c.x - x0) * dx + (c.y - y0) * dy, 0, ln)
        d = np.hypot(c.x - (x0 + t_ * dx), c.y - (y0 + t_ * dy))
        sc = np.maximum(sc, np.clip(1 - d / .002, 0, 1) * rng.uniform(.3, .7))
    c.paint(sc, '#a9aaa6', rough=.3, metal=.7)
    c.paint(smooth(.55, .85, c.noise(.5, seed + 3, 2)) * .2, DIRT, rough=.8)
    if soot:
        fan = np.clip(c.y / c.mh, 0, 1) ** 1.6
        rays = fbm(np.stack([(c.x - c.mw / 2) * 3 / (.4 + c.y), c.y * .4, np.zeros_like(c.x)], -1), .5, 3, seed + 2)
        s = np.clip(fan * (.55 + .7 * (rays - .5)), 0, 1) * soot
        c.paint(s, SOOT, rough=.9, metal=0)


def web(c, seed, patch=False, text=None, soot=0.0, under=False):
    """A girder's web plate: rivet rows along the flanges, stiffener welds at the ends, paint, rust runs."""
    rows = (.06, .13, c.mh - .13, c.mh - .06)
    c.rivets(np.arange(.08, c.mw, .1), rows, .011, .009)
    for x in (.02, c.mw - .02):
        w = np.exp(-((c.x - x) / .006) ** 2)
        c.hgt += w * .003 * (1 + .3 * c.noise(.01, seed + 1))
    if patch:
        x0, x1, y0, y1 = c.mw * .55, c.mw * .85, c.mh * .35, c.mh * .62
        inside = ((c.x > x0) & (c.x < x1) & (c.y > y0) & (c.y < y1)).astype(np.float32)
        c.hgt += blur(inside, 1) * .008
        c.rivets(np.arange(x0 + .04, x1, .09), (y0 + .04, y1 - .04), .01, .008)
    if text is not None:
        for m, colour in text:
            c.paint(m, colour, rough=.5)
    c.weather(seed, rust=.7 if not under else .4, grime=.7, chips=.5)
    if soot or under:
        s = (.35 + .65 * smooth(.3, .8, c.noise(1.2, seed + 4, 2))) * (soot or .55)
        c.paint(s, SOOT, rough=.9)
    if under:
        c.paint(smooth(.55, .8, c.noise(.3, seed + 6)) * .35, '#3d2a1e', rough=.85)


def platform_cells():
    out = {}
    for k in range(4):
        x, y, w, h = rk.CELLS['Platform'][f'Deck{k}']
        c = Canvas(w, h, 2.4, 2.4, '#74766f', .7, 0)
        tread(c, 10 + k, worn=.6 if k != 2 else .3, soot=.8 if k == 2 else 0.0)
        if k == 3:                                                  # a tie-down socket in the middle
            d = np.hypot(c.x - 1.2, c.y - 1.2)
            c.hgt = np.where(d < .09, -.01, c.hgt)
            c.paint((d < .11).astype(np.float32), '#4f4d48', rough=.5, metal=.7)
        out[f'Deck{k}'] = c
    for name, kw, seed in (('Web0', {}, 20), ('Web1', {'patch': True}, 21), ('Under', {'under': True}, 23)):
        x, y, w, h = rk.CELLS['Platform'][name]
        c = Canvas(w, h, 2.4, 2.1, '#8f918c' if name != 'Under' else '#4b4c49', .6, 0)
        web(c, seed, **kw)
        out[name] = c
    # stencils across two web segments (4.8 m)
    x, y, w, h = rk.CELLS['Platform']['WebText']
    c = Canvas(w, h, 4.8, 2.1, '#8f918c', .6, 0)
    web(c, 22)
    big = drawn(c, lambda cv, k: stencil(cv, 'MLP-1', cv.w / 2, 1.12 * k, .78 * k, '#ffffff'))
    name = drawn(c, lambda cv, k: stencil(cv, 'MEOW SPACE CENTER', cv.w / 2, 1.5 * k, .2 * k, '#ffffff'))
    warn = drawn(c, lambda cv, k: stencil(cv, 'KEEP CLEAR WHEN MOVING', cv.w / 2, 1.76 * k, .11 * k, '#ffffff'))
    sprayed(c, big, '#e9e4d6', 70)
    sprayed(c, name, '#e9e4d6', 71)
    sprayed(c, warn, '#d7a11f', 72)
    out['WebText'] = c
    # hazard band: 2.4 m x 0.25 m, stripes at 45 degrees
    x, y, w, h = rk.CELLS['Platform']['Hazard']
    c = Canvas(w, h, 2.4, .25, '#d7a11f', .55, 0)
    st = (((c.x + c.y) / .2) % 1 < .5).astype(np.float32)
    c.paint(st, '#1f1f1f')
    tread(c, 30, worn=.7)
    out['Hazard'] = c
    x, y, w, h = rk.CELLS['Platform']['Rim']
    c = Canvas(w, h, 2.5, .4, '#3d3934', .85, .2)
    for xs in np.arange(.12, c.mw, .25):
        dd = np.hypot(c.x - xs, c.y - .2)
        c.hgt += np.sqrt(np.clip(1 - (dd / .02) ** 2, 0, 1)) * .008
    c.paint(smooth(.3, .7, c.noise(.3, 31)), SOOT)
    c.paint(smooth(.6, .8, c.noise(.1, 32)) * .6, '#6a4a32', rough=.9)
    out['Rim'] = c
    x, y, w, h = rk.CELLS['Platform']['Edge']
    c = Canvas(w, h, 2.4, .1, '#55575a', .6, .1)
    c.weather(33, rust=.8)
    out['Edge'] = c
    x, y, w, h = rk.CELLS['Platform']['Gap']
    c = Canvas(w, h, .1, .1, '#3d3f3e', .7, 0)
    c.ao[:] = .55
    out['Gap'] = c
    x, y, w, h = rk.CELLS['Platform']['WebWarn']
    c = Canvas(w, h, 3.3, .3, '#1f1f1f', .6, 0)
    m = drawn(c, lambda cv, k: stencil(cv, 'DANGER  KEEP CLEAR', cv.w / 2, .22 * k, .17 * k, '#ffffff'))
    sprayed(c, m, '#d7a11f', 73)
    out['WebWarn'] = c
    return out


# -- Railway cells ------------------------------------------------------------------------------------------------------------------------
def rail_cell():
    x, y, w, h = rk.CELLS['Railway']['Rail']
    c = Canvas(w, h, rk.SEG, 1.0, '#5f4636', .8, .5)
    cum = rk.perimeter(rk.RAIL_PROFILE)
    per = cum[-1]
    t = 1 - c.y / c.mh                                               # profile fraction, 0 at the cell's bottom
    edge = np.searchsorted(np.array(cum[1:]) / per, t)
    n = c.noise(.25, 40)
    rust = mix(hexc('#5a3b28'), hexc('#7b4c2e'), n)
    c.col = rust
    crown = np.isin(edge, (9, 10)).astype(np.float32)
    corner = np.isin(edge, (8, 11)).astype(np.float32)
    c.paint(crown, '#b8babb', rough=.18, metal=1)
    c.paint(corner * .6, '#8b8d8c', rough=.35, metal=.9)
    tf = np.array(cum) / per                                         # streaks of brown along the crown's edge
    k = np.clip(edge, 0, len(cum) - 2)
    inside = (t - tf[k]) / np.maximum(tf[k + 1] - tf[k], 1e-6)
    c.paint(crown * (np.minimum(inside, 1 - inside) < .12) * .5, '#6f6a62', rough=.4)
    c.paint(np.isin(edge, (0,)).astype(np.float32) * .6, '#2a2520', rough=.9)
    c.hgt += (1 - crown) * c.noise(.01, 41, 2) * .0006
    return c


def band_cell():
    x, y, w, h = rk.CELLS['Railway']['Band']
    c = Canvas(w, h, rk.SEG, 3.0, '#8a857c', .95, 0)
    # ballast: stones about 50 mm, cells of noise
    p = c.p
    s1, s2 = fbm(p, .05, 2, 50), fbm(p, .02, 2, 51)
    c.col = mix(hexc('#77736c'), hexc('#a8a298'), s1)
    c.col = mix(c.col, hexc('#6a5e50'), smooth(.55, .8, c.noise(.6, 52)) * .5)
    c.hgt = (s1 * .03 + s2 * .01)
    c.ao = .65 + .35 * s1
    # sleepers every 0.6 m from 0.3 m, 2.6 m long across (centred), 0.3 m wide; rusty fastenings at the rails
    for k in range(10):
        u = .3 + .6 * k
        sl = ((np.abs(c.x - u) < .14) & (np.abs(c.y - 1.5) < 1.3)).astype(np.float32)
        c.paint(sl, '#a7a29a', rough=.85)
        c.hgt = np.where(sl > 0, .03, c.hgt)
        c.ao = np.where(sl > 0, .9, c.ao)
        for v in (1.5 - .754, 1.5 + .754):
            fx = ((np.abs(c.x - u) < .06) & (np.abs(c.y - v) < .12)).astype(np.float32)
            c.paint(fx, '#5b3c2a', rough=.7, metal=.4)
    for v in (1.5 - .754, 1.5 + .754):                               # the rails' rust shadow on the bed
        c.paint(np.exp(-((c.y - v) / .05) ** 2) * .5, '#4c3a2e')
    return c


def trough_cell():
    x, y, w, h = rk.CELLS['Railway']['Trough']
    c = Canvas(w, h, rk.SEG, .9, '#a29d94', .9, 0)
    t = 1 - c.y / c.mh
    top = ((t > .18) & (t < .82)).astype(np.float32)
    joints = (np.abs(((c.x + .5) % 1.0) - .5) < .006).astype(np.float32) * top
    c.hgt -= joints * .01
    for k in range(6):
        for dv in (-.12, .12):
            d = np.hypot(c.x - (k + .5), (t - .5) * c.mh - dv)
            c.hgt -= (d < .015) * .01
    c.col *= (1 + .12 * (c.noise(.3, 60) - .5))[..., None]
    c.paint(smooth(.6, .9, c.noise(.5, 61)) * .5, DIRT)
    c.paint(1 - top, '#8f8a82')
    return c


def drain_cell():
    x, y, w, h = rk.CELLS['Railway']['Drain']
    c = Canvas(w, h, rk.SEG, .3, '#2d2b28', .6, .6)
    bars = (np.abs(((c.x / .04) % 1) - .5) < .2).astype(np.float32)
    c.hgt = bars * .01
    c.paint(bars, '#4a4642', rough=.6, metal=.7)
    c.paint(bars * smooth(.5, .8, c.noise(.2, 62)) * .7, RUST, rough=.8)
    c.ao = .4 + .6 * bars
    return c


def flange_cell():
    x, y, w, h = rk.CELLS['Railway']['Flange']
    c = Canvas(w, h, rk.SEG, .3, '#6d6f70', .45, .8)
    groove = (np.abs(c.y - .15) < .055).astype(np.float32)
    c.paint(groove, '#2b2a28', rough=.7)
    c.hgt -= groove * .01
    c.paint(smooth(.55, .8, c.noise(.2, 63)) * .4, '#504c46')
    return c


def paint_cell():
    x, y, w, h = rk.CELLS['Railway']['Paint']
    c = Canvas(w, h, rk.SEG, .1, '#d6b02a', .6, 0)
    c.paint(smooth(.5, .75, c.noise(.15, 64)) * .7, '#a29d94', rough=.9)
    return c


def hood_cell():
    """The long hood's name board (4.7 x 0.55 m): the emblem and the name in real letters, cream on navy."""
    x, y, w, h = rk.CELLS['Railway']['HoodL']
    c = Canvas(w, h, 4.7, .55, '#243552', .42, 0)

    def art(cv, k):
        cv.rect(.02 * k, .02 * k, cv.w - .04 * k, cv.h - .04 * k, '#d9ccaa', width=.012 * k, r=.03 * k)
        emblem(cv, .36 * k, cv.h / 2, .23 * k)
        cv.text('MEOW SPACE CENTER', .72 * k, .355 * k, .2 * k, '#e2d6b4', font='bold', spacing=.04)
    drawn_paint(c, drawn(c, art))
    c.rivets((.05, c.mw - .05), (.05, c.mh - .05), .01, .004)
    c.weather(65, rust=.08, grime=.35, chips=.15)
    return c


def number_cell(name, num):
    x, y, w, h = rk.CELLS['Railway'][name]
    c = Canvas(w, h, 1.03, .45, '#243552', .42, 0)

    def art(cv, k):
        cv.rect(.02 * k, .02 * k, cv.w - .04 * k, cv.h - .04 * k, '#d9ccaa', width=.015 * k, r=.03 * k)
        cv.text(f'MSC {num:02d}', cv.w / 2, .31 * k, .23 * k, '#e2d6b4', font='bold', align='center', spacing=.03)
    drawn_paint(c, drawn(c, art))
    c.rivets((.04, c.mw - .04), (.04, c.mh - .04), .009, .004)
    c.weather(66 + num, rust=.08, grime=.3, chips=.15)
    return c


def emblem_cell():
    """The Meow Space Center emblem on a navy plate."""
    x, y, w, h = rk.CELLS['Railway']['Emblem']
    c = Canvas(w, h, .7, .6, '#243552', .42, 0)
    drawn_paint(c, drawn(c, lambda cv, k: emblem(cv, cv.w / 2, cv.h / 2, .28 * k)))
    c.weather(68, rust=.05, grime=.2, chips=.1)
    return c


def fish_cell():
    x, y, w, h = rk.CELLS['Railway']['Fish']
    c = Canvas(w, h, .66, .076, '#5d3f2d', .8, .4)
    for xs in (.09, .25, .41, .57):
        d = np.maximum(np.abs(c.x - xs), np.abs(c.y - .038) * 1.0)
        nut = (d < .016).astype(np.float32)
        c.hgt += nut * .012 + (np.hypot(c.x - xs, c.y - .038) < .009) * .006
        c.paint(nut, '#4a3528', rough=.7, metal=.5)
    c.paint(smooth(.5, .8, c.noise(.03, 67)) * .6, '#7b4c2e')
    return c


def railway_cells():
    out = {'Rail': rail_cell(), 'Band': band_cell(), 'Trough': trough_cell(), 'Drain': drain_cell(),
           'Flange': flange_cell(), 'Paint': paint_cell(), 'HoodL': hood_cell(), 'CabNum1': number_cell('CabNum1', 1),
           'CabNum2': number_cell('CabNum2', 2), 'Emblem': emblem_cell(), 'Fish': fish_cell()}
    x, y, w, h = rk.CELLS['Railway']['Dark']
    c = Canvas(w, h, .1, .1, '#1e1d1c', .8, 0)
    c.ao[:] = .5
    out['Dark'] = c
    return out


# -- baking the auto region ----------------------------------------------------------------------------------------------------------
def gpu():
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for kind in ('OPTIX', 'CUDA', 'HIP', 'ONEAPI'):
            try:
                prefs.compute_device_type = kind
            except TypeError:
                continue
            prefs.get_devices()
            devs = [d for d in prefs.devices if d.type != 'CPU']
            if devs:
                for d in prefs.devices:
                    d.use = d.type != 'CPU'
                bpy.context.scene.cycles.device = 'GPU'
                print('BAKE on', kind, [d.name for d in devs], flush=True)
                return
    except Exception as e:                                           # noqa: BLE001
        print('BAKE gpu:', e)
    print('BAKE on the CPU', flush=True)


def atlas_objects(atlas):
    return [ob for ob in bpy.data.objects if ob.type == 'MESH' and '.placed' not in ob.name and ob.data.materials
            and ob.data.materials[0] and ob.data.materials[0].name.endswith('_' + atlas)]


def bake_material():
    m = bpy.data.materials.new('rwbake')
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    geo = nt.nodes.new('ShaderNodeNewGeometry')
    att = nt.nodes.new('ShaderNodeAttribute')
    att.attribute_type, att.attribute_name = 'GEOMETRY', 'surf'
    bev = nt.nodes.new('ShaderNodeBevel')
    bev.samples = 8
    bev.inputs['Radius'].default_value = .012
    img = nt.nodes.new('ShaderNodeTexImage')
    nt.nodes.active = img
    # id: surface index / 64 in red
    div = nt.nodes.new('ShaderNodeMath')
    div.operation = 'DIVIDE'
    div.inputs[1].default_value = 64.0
    nt.links.new(att.outputs['Fac'], div.inputs[0])
    comb = nt.nodes.new('ShaderNodeCombineColor')
    nt.links.new(div.outputs[0], comb.inputs[0])
    comb.inputs[1].default_value = 1.0
    # world normal to 0..1
    wn = nt.nodes.new('ShaderNodeVectorMath')
    wn.operation = 'MULTIPLY_ADD'
    wn.inputs[1].default_value = (.5, .5, .5)
    wn.inputs[2].default_value = (.5, .5, .5)
    nt.links.new(geo.outputs['Normal'], wn.inputs[0])
    # edge: 1 - bevel . normal (scaled)
    dot = nt.nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    nt.links.new(bev.outputs['Normal'], dot.inputs[0])
    nt.links.new(geo.outputs['Normal'], dot.inputs[1])
    edge = nt.nodes.new('ShaderNodeMath')
    edge.operation = 'MULTIPLY_ADD'
    edge.inputs[1].default_value = -4.0
    edge.inputs[2].default_value = 4.0
    nt.links.new(dot.outputs['Value'], edge.inputs[0])
    nt.links.new(bev.outputs['Normal'], bsdf.inputs['Normal'])
    nodes = dict(out=out, em=em, bsdf=bsdf, geo=geo, comb=comb, wn=wn, edge=edge, img=img)
    return m, nodes


def bake_atlas(atlas, samples):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    gpu()
    objs = atlas_objects(atlas)
    keep = {ob.name for ob in bpy.data.objects if ob.type == 'MESH' and '.placed' not in ob.name and 'Glass' not in ob.name}
    for ob in bpy.data.objects:
        ob.hide_render = ob.name not in keep
    m, nd = bake_material()
    saved = {}
    for ob in objs:
        saved[ob.name] = [s.material for s in ob.material_slots]
        for s in ob.material_slots:
            s.material = m
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if sc.world is None:
        sc.world = bpy.data.worlds.new('w')
    sc.world.light_settings.distance = 1.2
    nt = m.node_tree
    res = {}
    for p in PASSES:
        img = bpy.data.images.new(f'rw_{atlas}_{p}', N, N, alpha=True, float_buffer=True)
        img.colorspace_settings.name = 'Non-Color'
        img.generated_color = (0, 0, 0, 0)
        nd['img'].image = img
        for l in list(nd['out'].inputs['Surface'].links):
            nt.links.remove(l)
        kind = 'EMIT'
        if p in ('ID', 'POS', 'WN', 'EDGE'):
            src = {'ID': nd['comb'].outputs[0], 'POS': nd['geo'].outputs['Position'], 'WN': nd['wn'].outputs[0],
                   'EDGE': nd['edge'].outputs[0]}[p]
            for l in list(nd['em'].inputs['Color'].links):
                nt.links.remove(l)
            nt.links.new(src, nd['em'].inputs['Color'])
            nt.links.new(nd['em'].outputs[0], nd['out'].inputs['Surface'])
            sc.cycles.samples = 1 if p != 'EDGE' else 8
        elif p == 'AO':
            kind = 'AO'
            nt.links.new(nd['bsdf'].outputs[0], nd['out'].inputs['Surface'])
            sc.cycles.samples = samples
        else:
            kind = 'NORMAL'
            nt.links.new(nd['bsdf'].outputs[0], nd['out'].inputs['Surface'])
            sc.cycles.samples = 8
        sc.render.bake.margin = 4
        sc.render.bake.margin_type = 'EXTEND' if p != 'ID' else 'ADJACENT_FACES'
        sc.render.bake.use_clear = True
        sc.render.bake.normal_space = 'TANGENT'
        print('BAKE', atlas, p, len(objs), 'objects', flush=True)
        bpy.ops.object.bake(type=kind, use_clear=True, margin=4)
        a = np.array(img.pixels[:], np.float32).reshape(N, N, 4)[::-1].copy()
        res[p] = a
        np.save(CACHE / f'{atlas}_{p}.npy', a)
    for ob in objs:
        for s, mat in zip(ob.material_slots, saved[ob.name]):
            s.material = mat
    return res


# -- painting the auto region --------------------------------------------------------------------------------------------------------
def paint_auto(atlas, P, maps):
    X, Y, W, H = rk.AUTO[atlas]
    sl = (slice(Y, Y + H), slice(X, X + W))
    idp = P['ID'][sl]
    cov = idp[..., 1] > .5
    sid = np.round(idp[..., 0] * 64).astype(np.int32)
    pos = P['POS'][sl][..., :3]
    wn = P['WN'][sl][..., :3] * 2 - 1
    edge = np.clip(P['EDGE'][sl][..., 0], 0, 1)
    ao = np.where(cov, P['AO'][sl][..., 0], 1.0)
    nrm = P['NRM'][sl][..., :3]
    names = rk.SURFACES[atlas]
    col = np.zeros(pos.shape, np.float32)
    rough = np.zeros(pos.shape[:2], np.float32)
    metal = np.zeros(pos.shape[:2], np.float32)
    em = np.zeros(pos.shape[:2] + (4,), np.float32)
    style = np.full(pos.shape[:2], '', object)
    for i, n in enumerate(names):
        mk = (sid == i) & cov
        if not mk.any():
            continue
        hx, r, mt, st = SURF[n]
        col[mk] = hexc(hx)
        rough[mk], metal[mk] = r, mt
        style[mk] = st
    big, mid, fine = fbm(pos, 1.2, 3, 1), fbm(pos, .25, 3, 2), fbm(pos, .04, 2, 3)
    streak = fbm(pos * np.array([10, 10, .5], np.float32), 1.0, 3, 4)
    up, down = np.clip(wn[..., 2], 0, 1), np.clip(-wn[..., 2], 0, 1)
    hgt = pos[..., 2] - TOP
    col *= (1 + .12 * (big - .5) + .06 * (mid - .5))[..., None]
    isp = (style == 'paint') | (style == 'hazard')
    if (style == 'hazard').any():
        hz = (style == 'hazard')
        stripes = (((pos[..., 0] + pos[..., 1] + pos[..., 2]) / .28) % 1 < .5)
        col[hz & stripes] = hexc('#1f1f1f')
    # paint: chips at edges, rust runs below them, dust on top faces
    chip = isp & (edge * (fine + .3) > .55)
    col = np.where(chip[..., None], mix(hexc('#56524b'), RUST, mid), col)
    rough = np.where(chip, .65, rough)
    metal = np.where(chip, .35, metal)
    yel = sid == rk.SURFACES[atlas].index('Yellow')
    runs = isp * smooth(.62, .85, streak) * (1 - up) * np.where(yel, .15, .6)
    col = mix(col, RUST, runs)
    # steel: rust bloom; galv: white rust; rubber: dust; oily: glossy dark patches
    st_ = (style == 'steel') | (style == 'galv') | (style == 'rust')
    bloom = st_ * smooth(.5, .8, mid) * np.where(style == 'rust', .9, .35)
    col = mix(col, RUST, bloom)
    rough = mix(rough, .8, bloom)
    metal = mix(metal, .2, bloom)
    gal = (style == 'galv') * smooth(.55, .8, fine) * .4
    col = mix(col, hexc('#c9cbc6'), gal)
    oily = (style == 'oily')
    rough = np.where(oily, mix(.25, .6, mid), rough)
    sc_ = (style == 'scorch')
    col = mix(col, SOOT, sc_ * smooth(.3, .7, mid))
    col = mix(col, hexc('#6b4a35'), sc_ * smooth(.65, .85, big) * .6)
    con = (style == 'concrete')
    col = mix(col, DIRT, con * smooth(.5, .8, mid) * .4)
    # everywhere: dust on upward faces, grime in cavities and near the ground
    dust = up * smooth(.4, .8, mid) * .35 * (~(style == 'lamp'))
    col = mix(col, hexc('#8c8170'), dust)
    rough = mix(rough, .85, dust)
    grime = np.clip((1 - ao) * 1.4, 0, 1) * .6
    side = 1 - up - down
    splash = isp * side * smooth(2.2, .9, hgt) * (.4 + .6 * fine) * .35
    col = mix(col, DIRT * .8, splash)
    col = mix(col, col * .55 + DIRT * .1, grime)
    ground = smooth(1.6, .1, hgt) * .45 * (style != 'lamp')
    col = mix(col, DIRT, ground * (.5 + .5 * mid))
    if atlas == 'Platform':                                          # soot round the flame hole, oil near the bogies
        hidden = (pos[..., 2] < DECK - .1) & (pos[..., 2] > 3.5)
        dark = hidden * np.clip(.35 * down + 1.2 * (1 - ao) + .25, 0, .7)
        col = mix(col, col * .45 + DIRT * .08, dark)
        rough = mix(rough, .85, dark * .6)
        r = np.hypot(pos[..., 0] - PX, pos[..., 1] - PY)
        soot = smooth(11, 4, r) * smooth(.3, .7, big) * (pos[..., 2] > 5)
        col = mix(col, SOOT, soot * .85)
        rough = mix(rough, .9, soot)
        oil = smooth(2.2, .7, hgt) * smooth(.66, .8, fine) * .4
        col = mix(col, hexc('#1c1a18'), oil)
        rough = mix(rough, .3, oil)
    # lamps and lenses
    lamp = style == 'lamp'
    em[lamp] = (1.0, .93, .78, 0.0)                                  # after dusk
    lit = style == 'lit'
    em[lit] = (.25, 1.0, .45, 1.0)                                   # the signals show green, always
    col = np.where(lamp[..., None], hexc('#f4efe0'), col)
    # micro bump on rough surfaces (concrete, rust, scorch, rubber)
    rb = (con | (style == 'rust') | sc_ | (style == 'rubber')).astype(np.float32)
    gy, gx = np.gradient(fine * rb * .6)
    n = nrm * 2 - 1
    n[..., 0] -= gx * 2
    n[..., 1] += gy * 2
    n /= np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)
    keep = cov[..., None]
    maps['col'][sl] = np.where(keep, np.clip(col, 0, 1), maps['col'][sl])
    maps['nrm'][sl] = np.where(keep, n * .5 + .5, maps['nrm'][sl])
    orm = np.stack([ao, np.clip(rough, .05, 1), np.clip(metal, 0, 1)], -1)
    maps['orm'][sl] = np.where(keep, orm, maps['orm'][sl])
    maps['em'][sl] = np.where(keep, em, maps['em'][sl])
    # swatches and uncovered pixels: flat surface colours already where baked; the rest stays neutral
    print('PAINT', atlas, int(cov.sum()), 'px covered of', W * H, flush=True)


def put_cells(atlas, cells, maps):
    for name, c in cells.items():
        x, y, w, h = rk.CELLS[atlas][name]
        c.finish()
        maps['col'][y:y + h, x:x + w] = np.clip(c.col, 0, 1)
        maps['nrm'][y:y + h, x:x + w] = c.nrm * .5 + .5
        maps['orm'][y:y + h, x:x + w] = np.stack([np.clip(c.ao, 0, 1), np.clip(c.rough, .05, 1), np.clip(c.metal, 0, 1)], -1)
        maps['em'][y:y + h, x:x + w] = c.em


def save(atlas, maps):
    lay.TEXTURES.mkdir(parents=True, exist_ok=True)
    for key, which, cs in (('col', 'Diffuse', 'sRGB'), ('nrm', 'Normal', 'Non-Color'), ('orm', 'ORM', 'Non-Color'),
                           ('em', 'Emissive', 'sRGB')):
        a = maps[key]
        if a.shape[-1] == 3:
            a = np.concatenate([a, np.ones(a.shape[:2] + (1,), np.float32)], -1)
        img = bpy.data.images.new(f'out_{atlas}_{which}', N, N, alpha=True)
        img.colorspace_settings.name = cs
        img.pixels.foreach_set(np.ascontiguousarray(a[::-1]).ravel())
        path = lay.TEXTURES / f'{materials.tex_name(atlas, which)}.png'
        img.filepath_raw = str(path)
        img.file_format = 'PNG'
        img.save()
        print('WROTE', path, flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    samples = int(argv[argv.index('--samples') + 1]) if '--samples' in argv else 48
    reuse = '--reuse' in argv
    CACHE.mkdir(parents=True, exist_ok=True)
    for atlas, cells in (('Platform', platform_cells), ('Railway', railway_cells)):
        if reuse and all((CACHE / f'{atlas}_{p}.npy').exists() for p in PASSES):
            P = {p: np.load(CACHE / f'{atlas}_{p}.npy') for p in PASSES}
        else:
            P = bake_atlas(atlas, samples)
        maps = {'col': np.full((N, N, 3), .5, np.float32), 'nrm': np.tile(np.array([.5, .5, 1], np.float32), (N, N, 1)),
                'orm': np.tile(np.array([1, .6, 0], np.float32), (N, N, 1)), 'em': np.zeros((N, N, 4), np.float32)}
        paint_auto(atlas, P, maps)
        put_cells(atlas, cells(), maps)
        save(atlas, maps)


main()
