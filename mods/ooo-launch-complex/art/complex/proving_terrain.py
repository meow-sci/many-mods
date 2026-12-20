"""The rover proving grounds' ground: one height function h(x, y) and the terrain decal that carries it into the game.

    python proving_terrain.py            (any Python with numpy, e.g. Blender's) -> writes
        assets/Textures/Complex_ProvingHeight.png    16 bit grey height map of the decal (R channel), 2048 x 2048
        assets/Textures/Complex_ProvingHeight.toml   tells the game to keep it 16 bit (format = 70, R16_UNORM)
        art/complex/proving_heights.json             tracks, features, a 1 m height grid, decal settings
        art/complex/out/proving_*.png                plan pictures (hillshade, slope) for judging
    python proving_terrain.py --verify   also evaluates the game's decal code (DecalModifierReference.Evaluate, float32
                                         as the game runs it) against h and prints the errors (art/complex/proving_terrain.md)

h is metres above layout.json terrainZ in the site frame (x east, y north). It is the bilinear interpolation of a grid
whose nodes are the texel centres of the decal's height map, so the decal reproduces it up to the 16 bit step
(0.31 mm) and the game's float32 positions. It is zero, with zero slope, on and outside the ellipse `proving`.

What is in it (all sizes in METRES below, places from layout.json `proving`):
* the four tracks (main loop, link, inner spur, outer spur), smoothed from the drawing, 7 m running width; the
  surface follows the ground smoothed along the track (sigma 6 m), with a 2 % crown on straights, banked turns of 8 to 15
  degrees (outer edge raised, inner edge a little low, so water runs to the inside and out at the turn's ends), whoops
  (seven 0.3 m waves 4.5 m long) on the north straight, and 6 m shoulders blending into the ground;
* the link's hill (5 m) with a marked climb up its west face, a taller hill southwest of the loop with a steeper
  southwest face, the inner spur's summit, two crests on the main loop, and a dip on the middle straight;
* natural relief between the tracks, three small craters, a 31 m impact crater with a low approach on its northwest
  rim, and three spoil heaps;
* flat ground (h = 0) under the gate compound and the outer spur's skills lane.

Placing things: `height(x, y)` (numpy arrays or floats) and `normal(x, y)`; m_proving.py uses them.
"""
import hashlib
import json
import math
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout as lay  # noqa: E402

P = lay.L['proving']
CX, CY = P['centre']
SA, SB = P['semi']
WR = P['trackWidth'] / 2            # running half width
SHOULDER = 6.0                      # blend from the track's edge into the ground
DECAL_R = 140.0                     # decal Radius (m): the map covers 280 m square around the centre
N = 2048                            # texels per side: 0.137 m
AMP = 20.0                          # decal Amplitude (m): texel value v gives (v - 0.5) * AMP
SMOOTH = 0.05                       # decal SmoothFactor: full strength out to 133 m, the ellipse reaches 130 m
G = 2 * DECAL_R / N
XS = CX - DECAL_R + (np.arange(N) + .5) * G      # grid nodes, ascending east
YS = CY - DECAL_R + (np.arange(N) + .5) * G      # ascending north
TEX = lay.ASSETS / 'Textures' / 'Complex_ProvingHeight.png'
JSON = HERE / 'proving_heights.json'
CACHE = lay.OUT / 'proving_h.npz'

# -- the drawing's tracks, smoothed --------------------------------------------------------------------------------------------
TRACKS = {'main': True, 'link': False, 'inner': False, 'outer': False}     # name: closed


def _resample(pts, closed, step):
    p = np.array(pts + [pts[0]] if closed else pts, float)
    seg = np.hypot(*np.diff(p, axis=0).T)
    s = np.concatenate([[0], np.cumsum(seg)])
    n = max(2, int(round(s[-1] / step)))
    t = np.linspace(0, s[-1], n + 1)
    q = np.stack([np.interp(t, s, p[:, 0]), np.interp(t, s, p[:, 1])], 1)
    return q[:-1] if closed else q


def _gauss(a, sigma, closed):
    """Gaussian smoothing along samples (sigma in samples); open curves keep their end values."""
    k = np.arange(-int(3 * sigma), int(3 * sigma) + 1)
    w = np.exp(-.5 * (k / sigma) ** 2)
    w /= w.sum()
    pad = len(k) // 2
    if closed:
        b = np.concatenate([a[-pad:], a, a[:pad]])
    else:
        b = np.concatenate([2 * a[:1] - a[pad:0:-1], a, 2 * a[-1:] - a[-2:-pad - 2:-1]])     # odd reflection: ends kept
    out = np.stack([np.convolve(b[:, j], w, 'valid') for j in range(a.shape[1])], 1) if a.ndim == 2 else np.convolve(b, w, 'valid')
    return out


def centrelines(step=0.5):
    """{name: (points (n, 2), closed)}: Catmull-Rom through the drawn points (layout.spline), even 0.5 m steps,
    smoothed with sigma 4 m so the hand's wobble goes and the shape stays."""
    out = {}
    for name, closed in TRACKS.items():
        q = _resample(lay.spline(P[name], closed), closed, step)
        out[name] = (_gauss(q, 4.0 / step, closed), closed)
    return out


def arclength(q, closed):
    d = np.hypot(*np.diff(np.vstack([q, q[:1]]) if closed else q, axis=0).T)
    return np.concatenate([[0], np.cumsum(d)])


def curvature(q, closed):
    """Signed curvature (1/m, positive turning left) per sample."""
    if closed:
        a, b = np.roll(q, 1, 0), np.roll(q, -1, 0)
    else:
        a, b = np.vstack([q[:1], q[:-1]]), np.vstack([q[1:], q[-1:]])
    d1, d2 = (b - a) / 2, b - 2 * q + a
    k = (d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]) / np.maximum(np.hypot(*d1.T) ** 3, 1e-9)
    if not closed:
        k[0], k[-1] = k[1], k[-2]
    return k


# -- features of the ground ----------------------------------------------------------------------------------------------------
# hills: (name, centre, height, sigma west, east, south, north). Different sigmas per side keep the slope continuous.
# hills: (name, centre, height, shape). ('gauss', sigma west, east, south, north): different sigmas per side keep the slope
# continuous. ('mesa', top radius, fall, steep side (degrees from east), fall there): a round top, then a smoothstep fall
# (steepest 1.5 h / fall) that is shorter, so steeper, toward one side.
HILLS = [
    ('link hill', (-342.0, -333.0), 4.7, ('mesa', 9.0, 18.0, 180.0, 11.0)),   # its steep west side is the marked hill-climb lane
    ('southwest hill', (-385.0, -379.0), 8.5, ('mesa', 4.5, 24.0, 235.0, 12.5)),
    ('summit', (-306.0, -337.5), 3.2, ('mesa', 9.0, 15.0, 0.0, 15.0)),        # the inner spur's hook ends on its top, flag there
    ('crest north', (-366.0, -298.5), 2.0, ('gauss', 10.0, 10.0, 14.0, 12.0)),   # a blind crest on the north straight
    ('crest east', (-270.0, -371.0), 2.4, ('gauss', 13.0, 13.0, 9.0, 9.0)),      # a crest on the east climb
    ('south rise', (-300.0, -404.0), 1.6, ('gauss', 18.0, 18.0, 10.0, 12.0)),    # the south hairpin sits on a rise
    ('infield knoll', (-322.0, -316.0), 0.9, ('gauss', 8.0, 8.0, 7.0, 7.0)),
    ('garden mound', (-272.0, -351.0), 0.6, ('gauss', 8.0, 8.0, 6.0, 6.0)),
    ('west knoll', (-388.0, -365.0), 1.3, ('gauss', 9.0, 9.0, 9.0, 9.0)),
]
DIPS = [('dip', (-349.0, -366.0), 1.5, 8.0, 10.0)]                    # (name, centre, depth, sigma along, sigma across)
CRATERS = [('crater west', (-380.0, -323.0), 5.0, 0.9), ('crater south', (-330.0, -392.0), 6.5, 1.1),
           ('crater infield', (-284.0, -318.0), 4.0, 0.7)]          # (name, centre, rim radius, depth below ground)
IMPACT = dict(name='impact crater', centre=(-237.0, -380.0), radius=15.5, depth=3.7, rim=1.1, approach=145.0)
HEAPS = [('heap 1', (-222.0, -372.0), 1.6, 7.0, 5.5, 30.0), ('heap 2', (-212.0, -383.0), 1.2, 5.5, 4.6, -20.0),
         ('heap 3', (-412.0, -360.0), 1.4, 6.5, 5.0, 70.0)]          # (name, centre, height, half length, half width, yaw)
FLAT = [((-246.0, -272.0), 16.0), ((-263.0, -288.0), 14.0), ((-250.0, -295.0), 10.0), ((-203.0, -328.0), 27.0)]   # (centre, radius): h = 0
LANE = dict(start=(-367.0, -333.0), end=(-351.0, -333.0), width=6.0)    # the hill-climb lane, up the link hill's west face
WHOOPS = dict(track='main', start=(-306.0, -300.0), count=7, length=4.5, height=0.3)
BANK_MIN, BANK_MAX = 8.0, 15.0      # degrees
BANK_R = (40.0, 14.0)               # radius at which a turn gets BANK_MIN, BANK_MAX; gentler turns stay flat (crowned)


def _smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def _hill(X, Y, c, h, shape):
    dx, dy = X - c[0], Y - c[1]
    if shape[0] == 'gauss':
        _, sw, se, ss, sn = shape
        sx, sy = np.where(dx < 0, sw, se), np.where(dy < 0, ss, sn)
        return h * np.exp(-.5 * ((dx / sx) ** 2 + (dy / sy) ** 2))
    _, top, fall, steep_deg, steep_fall = shape
    rho = np.hypot(dx, dy)
    toward = np.maximum(np.cos(np.arctan2(dy, dx) - math.radians(steep_deg)), 0) ** 12   # 1 on the steep side, narrow
    w = fall + (steep_fall - fall) * toward
    return h * (1 - _smoothstep(0, 1, (rho - top) / w))


def _vnoise(X, Y, lam, seed):
    """Smooth value noise (quintic fade between random lattice values every lam metres), -1..1."""
    tab = np.random.default_rng(seed).uniform(-1, 1, (256, 256))
    fx, fy = X / lam + 37.3, Y / lam + 91.7
    ix, iy = np.floor(fx).astype(int), np.floor(fy).astype(int)
    tx, ty = fx - ix, fy - iy
    tx, ty = tx * tx * tx * (tx * (tx * 6 - 15) + 10), ty * ty * ty * (ty * (ty * 6 - 15) + 10)

    def v(i, j):
        return tab[j % 256, i % 256]
    return (v(ix, iy) * (1 - tx) + v(ix + 1, iy) * tx) * (1 - ty) + (v(ix, iy + 1) * (1 - tx) + v(ix + 1, iy + 1) * tx) * ty


def _relief(X, Y):
    """Natural small relief: value noise, 0.2 m at 30 m, 0.08 m at 11 m, 0.03 m at 4.5 m."""
    return .2 * _vnoise(X, Y, 30., 1) + .08 * _vnoise(X, Y, 11., 2) + .03 * _vnoise(X, Y, 4.5, 3)


def _crater(X, Y, c, r, depth):
    rho = np.hypot(X - c[0], Y - c[1])
    rim = .35 * depth
    bowl = (depth + rim) * np.exp(-(rho / (.62 * r)) ** 2)
    ring = rim * np.exp(-((rho - r) / (.45 * r)) ** 2)
    return ring - bowl                                                   # floor about -depth, rim about +rim


def _impact_crater(X, Y):
    cx, cy = IMPACT['centre']
    dx, dy = X - cx, Y - cy
    bearing = np.arctan2(dy, dx)
    radius = IMPACT['radius'] * (1 + .05 * np.cos(3 * bearing + .6) + .025 * np.sin(5 * bearing - .5))
    rho = np.hypot(dx, dy) / radius
    # A broader inner slope and a low lip give the northwest approach a gentler grade.
    approach = _smoothstep(.65, .96, np.cos(bearing - math.radians(IMPACT['approach'])))
    bowl = -IMPACT['depth'] * (1 - _smoothstep(.22 - .18 * approach, 1, rho))
    rim = IMPACT['rim'] * (1 - .81 * approach) * (1 + .14 * np.cos(2 * bearing + .8))
    return bowl + rim * (1 - _smoothstep(0, .42, np.abs(rho - 1)))


def _heap(X, Y, c, h, a, b, yaw):
    t = math.radians(yaw)
    u = (X - c[0]) * math.cos(t) + (Y - c[1]) * math.sin(t)
    v = -(X - c[0]) * math.sin(t) + (Y - c[1]) * math.cos(t)
    q = np.sqrt((u / a) ** 2 + (v / b) ** 2)
    lumpy = 1 + .05 * np.sin(u * 1.4 + v * 1.1) * np.sin(v * 1.2 - u * .7)
    return h * lumpy * (1 - _smoothstep(0, 1, q))


def ellipse(X, Y):
    return np.sqrt(((X - CX) / SA) ** 2 + ((Y - CY) / SB) ** 2)


def flat_mask(X, Y):
    m = np.zeros_like(X)
    for c, r in FLAT:
        m = np.maximum(m, 1 - _smoothstep(r, r + 9, np.hypot(X - c[0], Y - c[1])))
    return m


def base(X, Y):
    """The ground before the tracks: hills, dip, relief, craters, heaps; flat zones held at zero."""
    z = _relief(X, Y)
    for _, c, h, shape in HILLS:
        z += _hill(X, Y, c, h, shape)
    for _, c, d, sa, sc in DIPS:
        z -= d * np.exp(-.5 * (((X - c[0]) / sa) ** 2 + ((Y - c[1]) / sc) ** 2))
    for _, c, r, d in CRATERS:
        z += _crater(X, Y, c, r, d)
    z += _impact_crater(X, Y)
    for _, c, h, a, b, yaw in HEAPS:
        z += _heap(X, Y, c, h, a, b, yaw)
    return z * (1 - flat_mask(X, Y))


# -- tracks on the ground ------------------------------------------------------------------------------------------------------
def _bilinear(Z, x, y):
    fx = np.clip((np.asarray(x, float) - XS[0]) / G, 0, N - 1.000001)
    fy = np.clip((np.asarray(y, float) - YS[0]) / G, 0, N - 1.000001)
    i, j = np.floor(fx).astype(int), np.floor(fy).astype(int)
    tx, ty = fx - i, fy - j
    return ((Z[j, i] * (1 - tx) + Z[j, i + 1] * tx) * (1 - ty) + (Z[j + 1, i] * (1 - tx) + Z[j + 1, i + 1] * tx) * ty)


def track_profiles(B):
    """Per track: points, closed, s, smoothed ground zc(s) (whoops added), bank angle (rad, signed: + raises the
    right-hand side), crown weight."""
    out = {}
    lines = centrelines()
    for name, (q, closed) in lines.items():
        s = arclength(q, closed)[:len(q)]
        zc = _gauss(_bilinear(B, q[:, 0], q[:, 1]), 6.0 / .5, closed)
        if name == WHOOPS['track']:
            i0 = int(np.argmin(np.hypot(q[:, 0] - WHOOPS['start'][0], q[:, 1] - WHOOPS['start'][1])))
            L = WHOOPS['count'] * WHOOPS['length']
            t = (s - s[i0]) % s[-1] if closed else s - s[i0]
            # the loop runs west along the north straight: whoops start at `start` and run with the track
            inside = (t >= 0) & (t <= L)
            zc = zc + np.where(inside, WHOOPS['height'] * .5 * (1 - np.cos(math.tau * t / WHOOPS['length'])), 0)
        bank = np.zeros(len(q))
        if name in ('main', 'link'):
            k = curvature(q, closed)
            r = 1 / np.maximum(np.abs(k), 1e-6)
            deg = np.where(r < BANK_R[0] * 1.25, BANK_MIN + (BANK_MAX - BANK_MIN) * _smoothstep(BANK_R[0], BANK_R[1], r), 0)
            deg = np.where(r < BANK_R[0] * 1.25, np.maximum(deg, BANK_MIN * _smoothstep(BANK_R[0] * 1.25, BANK_R[0], r)), 0)
            # no banking near a junction with another track
            for other, (o, _) in lines.items():
                if other == name:
                    continue
                for e in (o[0], o[-1]):
                    dd = np.hypot(q[:, 0] - e[0], q[:, 1] - e[1])
                    deg = deg * _smoothstep(10, 22, dd)
            if not closed:
                deg = deg * _smoothstep(8, 20, s) * _smoothstep(8, 20, s[-1] - s)
            deg = _gauss(deg * np.sign(k), 5.0 / .5, closed)        # smooth transitions in and out of a turn, and
            bank = np.radians(deg)                                  # through zero between opposite turns; left turn: + 
        crown = 1 - _smoothstep(1.0, 4.0, np.degrees(np.abs(bank)))
        out[name] = dict(q=q, closed=closed, s=s, zc=zc, bank=bank, crown=crown)
    # an open track's end on another track meets it at that track's level, eased in over its last 20 m
    for name, p in out.items():
        if p['closed']:
            continue
        for end in (0, -1):
            e = p['q'][end]
            for host, h in out.items():
                if host == name:
                    continue
                dd = np.hypot(h['q'][:, 0] - e[0], h['q'][:, 1] - e[1])
                k = int(np.argmin(dd))
                if dd[k] < 6:
                    from_end = p['s'] if end == 0 else p['s'][-1] - p['s']
                    p['zc'] = p['zc'] + (h['zc'][k] - p['zc'][end]) * (1 - _smoothstep(0, 20, from_end))
                    break
    return out


TAU = .7     # soft-min length (m): where two pieces of track are equally near, their surfaces blend over about 2 m


def _surface(p, a, t, off):
    """Track surface height at sample a + t of profile p, lateral offset off (left +)."""
    n = len(p['q'])
    j = (a + 1) % n
    zc = p['zc'][a] * (1 - t) + p['zc'][j] * t
    bank = p['bank'][a] * (1 - t) + p['bank'][j] * t
    crown = p['crown'][a] * (1 - t) + p['crown'][j] * t
    dl = np.clip(off, -WR, WR)
    # banking: the outer edge 1.5 WR tan(bank) up, the inner edge 0.5 WR tan(bank) down (bank > 0: left turn, right side up)
    zb = np.tan(np.abs(bank)) * (np.clip(-np.sign(bank) * dl, -WR, WR) + .5 * WR)
    zr = -.02 * (np.sqrt(dl ** 2 + .25) - .5) * crown          # 2 % crown on straights
    return zc + zb + zr


def corridors(profs, X, Y):
    """Soft-min over every segment of every track: blended track surface Z and soft distance D (inf where no track
    is within reach). Continuous where pieces of track meet or come near each other."""
    margin = WR + SHOULDER + 1
    ksum = np.zeros(X.shape)
    zsum = np.zeros(X.shape)
    dsum = np.zeros(X.shape)
    x0, y0 = X[0, 0], Y[0, 0]
    for p in profs.values():
        q, closed = p['q'], p['closed']
        n = len(q)
        for a in range(n if closed else n - 1):
            b = (a + 1) % n
            p0, p1 = q[a], q[b]
            lo = np.minimum(p0, p1) - margin
            hi = np.maximum(p0, p1) + margin
            i0, i1 = max(0, int((lo[0] - x0) / G)), min(X.shape[1], int((hi[0] - x0) / G) + 2)
            j0, j1 = max(0, int((lo[1] - y0) / G)), min(X.shape[0], int((hi[1] - y0) / G) + 2)
            if i1 <= i0 or j1 <= j0:
                continue
            x, y = X[j0:j1, i0:i1], Y[j0:j1, i0:i1]
            d = p1 - p0
            t0 = ((x - p0[0]) * d[0] + (y - p0[1]) * d[1]) / (d @ d)
            t = np.clip(t0, 0, 1)
            dd = np.hypot(p0[0] + t * d[0] - x, p0[1] + t * d[1] - y)
            sgn = np.where(d[0] * (y - p0[1]) - d[1] * (x - p0[0]) >= 0, 1., -1.)
            # a segment counts less the farther the point lies beyond its ends (o, metres), so the surface is never
            # averaged along the track, yet stays continuous across the wedge outside each vertex of a bend
            lo_t = -np.inf if (not closed and a == 0) else 0          # an open track's own ends reach on beyond them
            hi_t = np.inf if (not closed and a == n - 2) else 1
            o = np.maximum(np.maximum(lo_t - t0, t0 - hi_t), 0) * math.sqrt(d @ d)
            k = np.exp(-dd / TAU - (o / .25) ** 2) * (dd < margin)
            ksum[j0:j1, i0:i1] += k
            zsum[j0:j1, i0:i1] += k * _surface(p, a, t, sgn * dd)
            dsum[j0:j1, i0:i1] += k * dd
    ok = ksum > 1e-300
    Z = np.where(ok, zsum / np.where(ok, ksum, 1), 0)
    D = np.where(ok, dsum / np.where(ok, ksum, 1), np.inf)
    return Z, D


def build(X=None, Y=None):
    if X is None:
        X, Y = np.meshgrid(XS, YS)
    B = base(X, Y)
    profs = track_profiles(B)
    Z, D = corridors(profs, X, Y)
    w = 1 - _smoothstep(WR + .3, WR + SHOULDER, D)
    H = B + w * (Z - B)
    H *= 1 - flat_mask(X, Y)
    H *= 1 - _smoothstep(.9, 1.0, ellipse(X, Y))
    return H, profs


def _key():
    return hashlib.sha1(Path(__file__).read_bytes() + lay.LAYOUT.read_bytes()).hexdigest()


_H = None


def grid():
    """The height grid (N x N, rows north-ascending y, columns east-ascending x), cached in out/."""
    global _H
    if _H is None:
        key = _key()
        if CACHE.exists():
            d = np.load(CACHE)
            if str(d['key']) == key:
                _H = d['H']
        if _H is None:
            _H, _ = build()
            CACHE.parent.mkdir(exist_ok=True)
            np.savez_compressed(CACHE, H=_H, key=key)
    return _H


def height(x, y):
    """h(x, y): metres above terrainZ at site points (floats or arrays). Zero outside the decal."""
    x, y = np.asarray(x, float), np.asarray(y, float)
    inside = (np.abs(x - CX) < DECAL_R - G) & (np.abs(y - CY) < DECAL_R - G)
    v = _bilinear(grid(), x, y)
    v = np.where(inside, v, 0.0)
    return float(v) if v.ndim == 0 else v


def normal(x, y, e=.25):
    hx = (height(x + e, y) - height(x - e, y)) / (2 * e)
    hy = (height(x, y + e) - height(x, y - e)) / (2 * e)
    n = np.array([-hx, -hy, 1.0])
    return n / np.linalg.norm(n)


def track_lines():
    """{name: [(x, y), ...]} the smoothed centre lines every 0.5 m (what the terrain and the obstacles follow)."""
    return {k: [tuple(map(float, p)) for p in q] for k, (q, _) in centrelines().items()}


# -- writing -------------------------------------------------------------------------------------------------------------------
def write_png16(path, img):
    """16 bit greyscale PNG, row 0 first (top)."""
    h, w = img.shape
    raw = b''.join(b'\x00' + img[j].astype('>u2').tobytes() for j in range(h))

    def chunk(t, d):
        return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 16, 0, 0, 0, 0)) + \
        chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b'')
    Path(path).write_bytes(png)


def write_png8(path, rgb):
    h, w, _ = rgb.shape
    raw = b''.join(b'\x00' + rgb[j].astype(np.uint8).tobytes() for j in range(h))

    def chunk(t, d):
        return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    Path(path).write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) +
                          chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))


def texels16(H):
    """The decal's texels: image row j, column i. With Rotation 0 the game maps u to the WEST and v to the SOUTH
    (proven in verify()), so column 0 is the east edge and row 0 the north edge: the grid turned half a turn."""
    v = np.rint(32767.5 + H / AMP * 65535)
    assert v.min() >= 0 and v.max() <= 65535, 'heights exceed the amplitude'
    return v[::-1, ::-1].astype(np.uint16)


def slope_deg(H):
    gy, gx = np.gradient(H, G)
    return np.degrees(np.arctan(np.hypot(gx, gy)))


def lane_mask(X, Y):
    a, b = np.array(LANE['start']), np.array(LANE['end'])
    d = b - a
    t = np.clip(((X - a[0]) * d[0] + (Y - a[1]) * d[1]) / (d @ d), -.3, 1.2)
    return np.hypot(a[0] + t * d[0] - X, a[1] + t * d[1] - Y) < LANE['width']


def pictures(H, profs):
    X, Y = np.meshgrid(XS, YS)
    gy, gx = np.gradient(H, G)
    shade = np.clip(.55 + (-gx * .6 + gy * .6) * 2.2, 0, 1)
    tint = np.clip(.5 + H / 6, 0, 1)
    rgb = np.stack([shade * (.6 + .4 * tint), shade * (.55 + .3 * tint), shade * .45], -1)
    sl = slope_deg(H)
    for p in profs.values():
        for x, y in p['q'][::4]:
            i, j = int((x - XS[0]) / G), int((y - YS[0]) / G)
            rgb[j - 2:j + 3, i - 2:i + 3] = (.85, .2, .8)
    rgb[ellipse(X, Y) > 1] *= .7
    write_png8(lay.OUT / 'proving_plan.png', (rgb[::-1, ::2][::2] * 255))
    s = np.stack([np.clip(sl / 30, 0, 1), np.clip(1 - sl / 30, 0, 1), (sl > 30).astype(float)], -1)
    write_png8(lay.OUT / 'proving_slope.png', (s[::-1, ::2][::2] * 255))


def main():
    H, profs = build()
    CACHE.parent.mkdir(exist_ok=True)
    np.savez_compressed(CACHE, H=H, key=_key())
    X, Y = np.meshgrid(XS, YS)
    sl = slope_deg(H)
    lane = lane_mask(X, Y)
    inside = ellipse(X, Y) < 1
    print(f'h: {H.min():.3f} .. {H.max():.3f} m; steepest {sl.max():.1f} deg, outside the lane {sl[~lane].max():.1f} deg, '
          f'in the lane {sl[lane].max():.1f} deg; over 30 deg outside the lane: {int((sl[~lane] > 30).sum())} texels', flush=True)
    for name, p in profs.items():
        b = np.degrees(np.abs(p['bank']))
        print(f'  {name}: {p["s"][-1]:.0f} m, bank up to {b.max():.1f} deg, ground {p["zc"].min():.2f} .. {p["zc"].max():.2f} m')
    TEX.parent.mkdir(exist_ok=True)
    write_png16(TEX, texels16(H))
    TEX.with_suffix('.toml').write_text('# 16 bit single channel (VkFormat R16_UNORM): read by TextureReference as a manifest\n'
                                        'format = 70\nmipMaps = false\n', encoding='utf-8')
    pictures(H, profs)
    xs = np.arange(math.ceil(CX - SA), math.floor(CX + SA) + 1, 1.0)
    ys = np.arange(math.ceil(CY - SB), math.floor(CY + SB) + 1, 1.0)
    GX, GY = np.meshgrid(xs, ys)
    hg = _bilinear(H, GX, GY)
    doc = dict(schema=1, about='Written by art/complex/proving_terrain.py. Heights in metres above layout.json terrainZ, '
               'site frame (x east, y north). grid.h[row][col] is at (x0 + col * step, y0 + row * step), bilinear between; '
               'the exact function is proving_terrain.height(x, y) (the same grid at 0.137 m). Tracks: smoothed centre lines '
               'every 0.5 m that the terrain and the obstacles follow.',
               decal=dict(texture='Complex_ProvingHeight', size=N, radius=DECAL_R, amplitude=AMP, smoothFactor=SMOOTH,
                          rotationDegrees=0, additive=True, centre=[CX, CY]),
               trackWidth=2 * WR,
               tracks={k: [[round(float(a), 2), round(float(b), 2)] for a, b in p['q'][::2]] for k, p in profs.items()},
               features=dict(hills=[dict(name=n, centre=c, height=h) for n, c, h, *_ in HILLS],
                             dips=[dict(name=n, centre=c, depth=d) for n, c, d, *_ in DIPS],
                             craters=[dict(name=n, centre=c, radius=r, depth=d) for n, c, r, d in CRATERS] + [IMPACT],
                             heaps=[dict(name=n, centre=c, height=h) for n, c, h, *_ in HEAPS],
                             hillClimbLane=LANE, whoops=WHOOPS, flat=[dict(centre=c, radius=r) for c, r in FLAT]),
               grid=dict(x0=float(xs[0]), y0=float(ys[0]), step=1.0, cols=len(xs), rows=len(ys),
                         h=[[round(float(v), 3) for v in row] for row in hg]))
    JSON.write_text(json.dumps(doc, separators=(',', ':')), encoding='utf-8')
    print('wrote', TEX.name, JSON.name, flush=True)
    if '--verify' in sys.argv:
        verify(H)


# -- proof against the game's decal code ---------------------------------------------------------------------------------------
R_EARTH = 6371000.0
LC1 = (28.67429, -80.72030)
H0 = 80.25                           # site z = 0 over the mean radius (integration.md, "Ground and landmarks")


def _ll(lat, lon):
    return np.array([math.cos(lat) * math.cos(lon), math.cos(lat) * math.sin(lon), math.sin(lat)])


def site_frame():
    up = _ll(math.radians(LC1[0]), math.radians(LC1[1]))
    south = np.cross(np.cross([0, 0, 1.], up), up)
    south /= np.linalg.norm(south)
    return up, np.cross(up, south), -south            # up, east, north (SiteFrame.Axes)


def decal_location():
    """Latitude and longitude (degrees, 8 places as the XML takes them) of the decal's centre."""
    up, east, north = site_frame()
    c = up * (R_EARTH + H0) + east * CX + north * CY
    c /= np.linalg.norm(c)
    return round(math.degrees(math.asin(c[2])), 8), round(math.degrees(math.atan2(c[1], c[0])), 8)


def _qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return np.array([bx * aw + bw * ax + bz * ay - by * az, by * aw - bz * ax + bw * ay + bx * az,
                     bz * aw + by * ax - bx * ay + bw * az, bw * aw - bx * ax - by * ay - bz * az])


def _axang(ax, an):
    s = math.sin(an / 2)
    return np.array([ax[0] * s, ax[1] * s, ax[2] * s, math.cos(an / 2)])


def decal_quat(lat, lon, rot_deg=0.0):
    """DecalModifierReference.BuildFrame: Rz(rotation + pi/2 - longitude) * FromToRotation(forward, +Z)."""
    fwd = _ll(math.radians(lat), math.radians(lon))
    ax = np.cross(fwd, [0, 0, 1.])
    ft = _axang(ax / np.linalg.norm(ax), math.acos(fwd[2]))
    return fwd, _qmul(_axang([0, 0, 1.], math.radians(rot_deg) + math.pi / 2 - math.radians(lon)), ft)


def game_height(xs, ys, tex, amp=AMP, bits=16, f32=True, rot_deg=0.0):
    """DecalModifierReference.Evaluate (Additive) at site points, with the game's float32 arithmetic (f32) or exact."""
    up, east, north = site_frame()
    lat, lon = decal_location()
    fwd, q = decal_quat(lat, lon, rot_deg)
    p = up[None] * (R_EARTH + H0) + east[None] * xs[:, None] + north[None] * ys[:, None]
    d = p / np.linalg.norm(p, axis=1)[:, None]
    ft = np.float32 if f32 else np.float64
    fwd_, q_, d_, r_ = fwd.astype(ft), q.astype(ft), d.astype(ft), ft(R_EARTH)
    v = d_ * r_ - fwd_ * r_                                          # TextureNormal * R - forward * R
    t = ft(2) * np.cross(q_[:3], v)
    loc = v + q_[3] * t + np.cross(q_[:3], t)
    rad = ft(DECAL_R)
    u = (loc[:, 0] / rad + ft(1)) * ft(.5)
    w = (loc[:, 1] / rad + ft(1)) * ft(.5)
    dist = np.hypot(u - .5, w - .5) * 2
    feather = 1 - _smoothstep(1 - SMOOTH, 1, dist)
    # TextureAsset.SampleBilinearWrapped (power of two size)
    n = tex.shape[0]
    fx, fy = u.astype(float) * n - .5, w.astype(float) * n - .5
    i, j = np.floor(fx).astype(int), np.floor(fy).astype(int)
    tx, ty = (fx - i).astype(np.float32), (fy - j).astype(np.float32)
    scale = 65535.0 if bits == 16 else 255.0
    T = tex.astype(np.float32) / np.float32(scale)
    a, b = T[j % n, i % n], T[j % n, (i + 1) % n]
    c, e = T[(j + 1) % n, i % n], T[(j + 1) % n, (i + 1) % n]
    s = (a + (b - a) * tx) + ((c + (e - c) * tx) - (a + (b - a) * tx)) * ty
    return (s - .5) * amp * feather, u, w


def verify(H):
    rng = np.random.default_rng(1)
    up, east, north = site_frame()
    lat, lon = decal_location()
    print(f'decal centre {lat:.8f}, {lon:.8f}', flush=True)
    # orientation and scale: where do points east and north of the centre land in the picture?
    _, u, w = game_height(np.array([CX, CX + 100, CX]), np.array([CY, CY, CY + 100]), np.zeros((4, 4)), f32=False)
    print(f'uv: centre ({u[0]:.5f}, {w[0]:.5f}); 100 m east ({u[1]:.5f}, {w[1]:.5f}); 100 m north ({u[2]:.5f}, {w[2]:.5f})'
          f'  -> {(u[0] - u[1]) * 2 * DECAL_R:.4f} m west per unit u... per 100 m', flush=True)
    tex16 = texels16(H)
    tex8 = np.rint(127.5 + H / AMP * 255).clip(0, 255)[::-1, ::-1]
    # sample points: the whole ellipse, and the tracks with the hill-climb lane
    n = 200000
    th = rng.uniform(0, math.tau, n)
    rr = np.sqrt(rng.uniform(0, 1, n))
    xs, ys = CX + SA * rr * np.cos(th), CY + SB * rr * np.sin(th)
    truth = height(xs, ys)
    sl = np.degrees(np.arctan(np.hypot(*[(height(xs + e[0], ys + e[1]) - height(xs - e[0], ys - e[1])) / .2
                                         for e in ((.1, 0), (0, .1))])))
    rows = []
    for label, tex, bits, f32 in (('16 bit, exact positions', tex16, 16, False), ('16 bit, float32 as the game', tex16, 16, True),
                                  ('8 bit, exact positions', tex8, 8, False), ('8 bit, float32 as the game', tex8, 8, True)):
        g, _, _ = game_height(xs, ys, tex, bits=bits, f32=f32)
        err = g - truth
        flat = sl < 2
        rows.append((label, np.abs(err).max(), np.sqrt((err ** 2).mean()), np.abs(err[flat]).max(), np.abs(err[sl > 10]).max() if (sl > 10).any() else 0))
        print(f'  {label:32s} max {rows[-1][1] * 1000:7.2f} mm  rms {rows[-1][2] * 1000:6.2f} mm  on flat ground (<2 deg) max '
              f'{rows[-1][3] * 1000:6.2f} mm  on slopes over 10 deg max {rows[-1][4] * 1000:6.2f} mm', flush=True)
    # orientation proof with a marker: the summit's top must come out where h puts it
    hx, hy = HILLS[0][1]
    g, _, _ = game_height(np.array([hx]), np.array([hy]), tex16)
    print(f'  link hill top: h {height(hx, hy):.3f} m, game {g[0]:.3f} m', flush=True)
    return rows


if __name__ == '__main__':
    main()
