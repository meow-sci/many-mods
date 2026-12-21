"""The launch complex layout, read from complex/game/Content/layout.json: the site frame, building frames, the rail path,
the bubbles (spheres and the VAB egg), their intersections, doors and floor outlines.

Plain Python (math only), so Blender scripts, check.py and preview.py share it. Site frame: metres, x east, y north,
z up, origin on the ground under the pad's centre. Angles in layout.json are degrees counter-clockwise from east;
functions here take and return radians unless a name says deg.
"""
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
MOD = HERE.parents[1]
LAYOUT = MOD / 'complex/game/Content/layout.json'
SCENE = MOD / 'complex/game/Content/scene.json'
ASSETS = MOD / 'assets'
MESHES = ASSETS / 'Meshes' / 'Complex'
TEXTURES = MOD / 'art' / 'textures'          # the PNG masters; basis.py --all writes assets/Textures/*.ktx2 from them
OOO_ROVERS = MOD.parent / 'ooo-rovers'
OOO_ROVERS_TEXTURES = OOO_ROVERS / 'art' / 'textures'
OUT = HERE / 'out'
FRAGMENTS = HERE / 'scene'

L = json.loads(LAYOUT.read_text(encoding='utf-8'))
FLOOR = L['floorZ']
DECK = L['deckZ']
TERRAIN = L['terrainZ']
RAD = math.pi / 180


# -- small vector helpers (tuples) ------------------------------------------------------------------------------------------
def add(a, b): return tuple(x + y for x, y in zip(a, b))
def sub(a, b): return tuple(x - y for x, y in zip(a, b))
def mul(a, s): return tuple(x * s for x in a)
def dot(a, b): return sum(x * y for x, y in zip(a, b))
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def length(a): return math.sqrt(dot(a, a))
def norm(a):
    n = length(a)
    return tuple(x / n for x in a) if n > 1e-12 else a
def lerp(a, b, t): return tuple(x + (y - x) * t for x, y in zip(a, b))
def polar(c, r, a): return (c[0] + r * math.cos(a), c[1] + r * math.sin(a))
def wrap(a):
    """Angle to (-pi, pi]."""
    return (a + math.pi) % math.tau - math.pi


class Frame:
    """A building's plan frame: origin (x, y), axis heading (radians). Local u along the axis, v to its left."""

    def __init__(self, origin, axis_deg):
        self.o, self.a = tuple(origin[:2]), axis_deg * RAD
        self.c, self.s = math.cos(self.a), math.sin(self.a)

    def site(self, u, v, z=None):
        p = (self.o[0] + u * self.c - v * self.s, self.o[1] + u * self.s + v * self.c)
        return p if z is None else (*p, z)

    def local(self, p):
        dx, dy = p[0] - self.o[0], p[1] - self.o[1]
        return (dx * self.c + dy * self.s, -dx * self.s + dy * self.c)

    def polar(self, r, az, z=None):
        """Point at radius r and azimuth az (radians from the axis, counter-clockwise)."""
        return self.site(r * math.cos(az), r * math.sin(az), z)

    def azimuth(self, p):
        u, v = self.local(p)
        return math.atan2(v, u)

    def vec(self, u, v):
        return (u * self.c - v * self.s, u * self.s + v * self.c)


# -- bubbles ---------------------------------------------------------------------------------------------------------------
class Bubble:
    """A surface of revolution about a vertical axis: radius r_at(z). Spheres are exact; the VAB egg is two half
    ellipses joined at its widest (bulgeZ), the lower one continued below the floor so that a whole closed egg exists
    to carry the frame pattern (only what is above the floor is built)."""

    def __init__(self, name, title, kind, k):
        self.name, self.title, self.kind = name, title, kind
        self.c = tuple(k['centre'][:2])
        self.frame = Frame(k['centre'], k['axis'])
        if kind == 'sphere':
            self.R, self.zc = k['radius'], k['sphereZ']
            self.top, self.bottom = self.zc + self.R, self.zc - self.R
        else:
            self.B, self.zb, self.top = k['bulgeRadius'], k['bulgeZ'], k['topZ']
            self.up = self.top - self.zb
            ratio = (k['baseRadius'] / self.B) ** 2
            self.down = (self.zb - FLOOR) / math.sqrt(1 - ratio)
            self.bottom = self.zb - self.down
        self.floor_r = self.r_at(FLOOR)
        self._profile = None

    def r_at(self, z):
        if z <= self.bottom or z >= self.top:
            return 0.0
        if self.kind == 'sphere':
            return math.sqrt(max(0.0, self.R ** 2 - (z - self.zc) ** 2))
        h = (z - self.zb) / (self.up if z >= self.zb else self.down)
        return self.B * math.sqrt(max(0.0, 1 - h * h))

    def dr_dz(self, z):
        e = 1e-3
        return (self.r_at(z + e) - self.r_at(z - e)) / (2 * e)

    def contains(self, p, margin=0.0):
        return math.hypot(p[0] - self.c[0], p[1] - self.c[1]) < self.r_at(p[2]) - margin

    def outside(self, p):
        """Signed distance-like value: horizontal distance beyond the surface (positive outside)."""
        return math.hypot(p[0] - self.c[0], p[1] - self.c[1]) - self.r_at(p[2])

    def point(self, az, z, r_offset=0.0):
        """Surface point at site azimuth az (radians from east) and height z."""
        r = self.r_at(z) + r_offset
        return (self.c[0] + r * math.cos(az), self.c[1] + r * math.sin(az), z)

    def normal(self, p):
        """Outward unit normal of the surface near p."""
        dx, dy = p[0] - self.c[0], p[1] - self.c[1]
        rh = math.hypot(dx, dy)
        if self.kind == 'sphere':
            return norm((dx, dy, p[2] - self.zc))
        if rh < 1e-6:
            return (0.0, 0.0, 1.0 if p[2] > self.zb else -1.0)
        z = min(max(p[2], self.bottom + 1e-3), self.top - 1e-3)
        slope = self.dr_dz(z)
        if abs(slope) > 1e4:
            return (0.0, 0.0, 1.0 if p[2] > self.zb else -1.0)
        return norm((dx / rh, dy / rh, -slope))

    # Profile by arc length, top to bottom: the frame pattern is mapped by polar angle onto it.
    def profile(self):
        if self._profile is None:
            n = 4000
            pts = []
            for i in range(n + 1):
                # Parametrise each half ellipse by angle, so the poles are sampled finely.
                if self.kind == 'sphere':
                    t = math.pi * i / n
                    pts.append((self.R * math.sin(t), self.zc + self.R * math.cos(t)))
                else:
                    t = math.pi * i / n
                    if t <= math.pi / 2:
                        pts.append((self.B * math.sin(t), self.zb + self.up * math.cos(t)))
                    else:
                        pts.append((self.B * math.sin(t), self.zb + self.down * math.cos(t)))
            cum = [0.0]
            for a, b in zip(pts, pts[1:]):
                cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
            self._profile = (pts, cum)
        return self._profile

    def area(self):
        pts, _ = self.profile()
        return sum(math.pi * (a[0] + b[0]) * math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(pts, pts[1:]))

    def map_dir(self, d, spin=0.0):
        """A unit direction (x, y, z) to a surface point: polar angle to arc length along the profile, azimuth kept
        (turned by spin)."""
        theta = math.acos(max(-1.0, min(1.0, d[2])))
        phi = math.atan2(d[1], d[0]) + spin
        if self.kind == 'sphere':
            r, z = self.R * math.sin(theta), self.zc + self.R * math.cos(theta)
        else:
            pts, cum = self.profile()
            s = theta / math.pi * cum[-1]
            lo, hi = 0, len(cum) - 1
            while hi - lo > 1:
                mid = (lo + hi) // 2
                if cum[mid] <= s:
                    lo = mid
                else:
                    hi = mid
            t = (s - cum[lo]) / max(cum[hi] - cum[lo], 1e-12)
            r = pts[lo][0] + (pts[hi][0] - pts[lo][0]) * t
            z = pts[lo][1] + (pts[hi][1] - pts[lo][1]) * t
        return (self.c[0] + r * math.cos(phi), self.c[1] + r * math.sin(phi), z)


def bubbles():
    v = L['vab']
    out = {'vab': Bubble('vab', 'Vehicle Assembly Building', 'egg', v)}
    for k, d in L['domes'].items():
        out[k] = Bubble(k, d['title'], 'sphere', d)
    return out


BUBBLES = bubbles()
PORTALS = [tuple(p) for p in L['portals']]


def neighbours(name):
    return [b if a == name else a for a, b in PORTALS if name in (a, b)]


def circles(z, A, B):
    """Where the horizontal sections of bubbles A and B at height z cross: (left, right) seen from A towards B, or None."""
    ra, rb = A.r_at(z), B.r_at(z)
    d = math.dist(A.c, B.c)
    if ra <= 0 or rb <= 0 or d >= ra + rb or d <= abs(ra - rb):
        return None
    a = (d * d + ra * ra - rb * rb) / (2 * d)
    h = math.sqrt(max(0.0, ra * ra - a * a))
    ex, ey = (B.c[0] - A.c[0]) / d, (B.c[1] - A.c[1]) / d
    mx, my = A.c[0] + ex * a, A.c[1] + ey * a
    return (mx - ey * h, my + ex * h, z), (mx + ey * h, my - ex * h, z)


def meet_top(A, B):
    """Highest z at which A and B still cross (bisection)."""
    lo, hi = FLOOR, min(A.top, B.top)
    for _ in range(60):
        mid = (lo + hi) / 2
        if circles(mid, A, B):
            lo = mid
        else:
            hi = mid
    return lo


def intersection(A, B, z0=None, step=0.6):
    """The true intersection curve of two bubbles from the left foot over the top to the right foot, at z >= z0
    (default the floor). Sampled finer near the top, where the curve turns."""
    z0 = FLOOR if z0 is None else z0
    top = meet_top(A, B)
    n = max(8, int((top - z0) / step))
    # s from 0 to 1 with z = top - (top - z0) * (1 - s)^2 near the crown: dense where dz/ds is small.
    zs = [z0 + (top - z0) * (1 - (1 - i / n) ** 2) for i in range(n + 1)]
    left, right = [], []
    for z in zs:
        c = circles(min(z, top - 1e-6), A, B)
        if c:
            left.append(c[0])
            right.append(c[1])
    apex = lerp(left[-1], right[-1], .5)
    return left + [apex] + right[::-1]


def wall_frame(A, B):
    """Frame of the wall between A and B: origin (floor midpoint), along (left to right), normal (A to B)."""
    l, r = circles(FLOOR, A, B)
    along = norm((r[0] - l[0], r[1] - l[1], 0.0))
    normal = (-along[1], along[0], 0.0)
    if dot(normal, (B.c[0] - A.c[0], B.c[1] - A.c[1], 0)) < 0:
        normal = mul(normal, -1)
    return lerp(l, r, .5), along, normal


def floor_outline(name, step_deg=3.0):
    """Plan outline of a bubble's floor at floorZ: its circle with every neighbour's lens cut off by the common chord.
    Convex. Counter-clockwise (x, y) points."""
    A = BUBBLES[name]
    halfplanes = []
    for nb in neighbours(name):
        B = BUBBLES[nb]
        l, r = circles(FLOOR, A, B)
        n = norm((B.c[0] - A.c[0], B.c[1] - A.c[1]))
        halfplanes.append((n, n[0] * l[0] + n[1] * l[1]))          # keep n.p <= d
    pts = [polar(A.c, A.floor_r, i * step_deg * RAD) for i in range(int(round(360 / step_deg)))]
    for n, d in halfplanes:
        pts = clip_halfplane(pts, n, d)
    return pts


def clip_halfplane(poly, n, d):
    """Convex polygon clipped to n.p <= d (Sutherland-Hodgman)."""
    out = []
    k = len(poly)
    for i in range(k):
        a, b = poly[i], poly[(i + 1) % k]
        fa, fb = n[0] * a[0] + n[1] * a[1] - d, n[0] * b[0] + n[1] * b[1] - d
        if fa <= 0:
            out.append(a)
        if (fa < 0 < fb) or (fb < 0 < fa):
            t = fa / (fa - fb)
            out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    return out


def clip_box(poly, x0, y0, x1, y1):
    for n, d in (((1, 0), x1), ((-1, 0), -x0), ((0, 1), y1), ((0, -1), -y0)):
        poly = clip_halfplane(poly, n, d)
        if not poly:
            break
    return poly


def poly_area(poly):
    return .5 * sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(poly, poly[1:] + poly[:1]))


def triangulate(poly):
    """Ear clipping of a simple plan polygon: [(i, j, k)] counter-clockwise."""
    idx = list(range(len(poly)))
    if poly_area(poly) < 0:
        idx.reverse()
    out = []

    def cross2(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    guard = 0
    while len(idx) > 3 and guard < 10000:
        guard += 1
        for k in range(len(idx)):
            i, j, l = idx[k - 1], idx[k], idx[(k + 1) % len(idx)]
            a, b, c = poly[i], poly[j], poly[l]
            if cross2(a, b, c) <= 1e-9:
                continue
            if any(cross2(a, b, poly[m]) >= 0 and cross2(b, c, poly[m]) >= 0 and cross2(c, a, poly[m]) >= 0
                   for m in idx if m not in (i, j, l)):
                continue
            out.append((i, j, l))
            idx.pop(k)
            break
    out.append(tuple(idx))
    return out


def inside_poly(p, poly):
    """Even-odd test for any simple polygon."""
    x, y = p[0], p[1]
    inside = False
    for (x0, y0), (x1, y1) in zip(poly, poly[1:] + poly[:1]):
        if (y0 > y) != (y1 > y) and x < x0 + (y - y0) * (x1 - x0) / (y1 - y0):
            inside = not inside
    return inside


# -- doors -------------------------------------------------------------------------------------------------------------------
ENT = L['entrances']
VAB_DOOR = L['vab']['door']


def door_halfwidth(z):
    """Half width of the VAB opening at height z: a parabolic arch from the floor."""
    h = z - FLOOR
    H = VAB_DOOR['height']
    if h >= H:
        return 0.0
    return VAB_DOOR['width'] / 2 * math.sqrt(max(0.0, 1 - max(h, 0.0) / H))


def door_outside(name, p):
    """Positive where p is not in the bubble's door opening (the VAB's arch, the domes' entrances over their steps)."""
    B = BUBBLES[name]
    if name == 'vab':
        u, v = B.frame.local(p)
        return max(abs(v) - door_halfwidth(p[2]), -u)
    a0, a1 = [x * RAD for x in L['domes'][name]['steps']]
    az = B.frame.azimuth(p)
    inset = ENT['inset'] * RAD
    ang = max(a0 + inset - az, az - (a1 - inset))
    return max(p[2] - (FLOOR + ENT['height']), ang * B.floor_r)


def keep(name, p, z_cut=None):
    """Where the shell of a bubble exists: above the plinth, outside its door and outside its neighbours.
    Positive = keep; continuous, so crossings can be found by bisection."""
    B = BUBBLES[name]
    z_cut = FLOOR + L['plinth']['height'] if z_cut is None else z_cut
    g = min(p[2] - z_cut, door_outside(name, p))
    for nb in neighbours(name):
        g = min(g, BUBBLES[nb].outside(p))
    return g


# -- rail path -------------------------------------------------------------------------------------------------------------
class RailPath:
    """Centre line of the two tracks: straight out of the VAB along its axis, one circular arc, straight east to the pad
    and on to endX. Distance 0 is the VAB centre, `length` the pad centre (the code's RailPath has the same numbers)."""

    def __init__(self):
        r = L['rail']
        self.a = r['axis'] * RAD
        (vx, vy), py, T = r['vab'], r['pad'][1], r['tangent']
        cx = vx + (py - vy) / math.tan(self.a)
        self.R = T / math.tan(self.a / 2)
        self.p0 = (vx, vy)
        self.s1 = math.dist((vx, vy), (cx, py)) - T                    # length of the first straight from the VAB centre
        self.arc = self.R * self.a
        self.q = (cx + T, py)                                            # start of the last straight
        self.length = self.s1 + self.arc + (r['pad'][0] - self.q[0])
        self.start, self.end = -r['behindVab'], self.s1 + self.arc + (r['endX'] - self.q[0])

    def at(self, s):
        """(x, y, heading) at distance s; straight on beyond both ends."""
        if s <= self.s1:
            return (self.p0[0] + math.cos(self.a) * s, self.p0[1] + math.sin(self.a) * s, self.a)
        if s >= self.s1 + self.arc:
            t = s - self.s1 - self.arc
            return (self.q[0] + t, self.q[1], 0.0)
        t = s - self.s1
        h = self.a - t / self.R
        x1 = self.p0[0] + math.cos(self.a) * self.s1
        y1 = self.p0[1] + math.sin(self.a) * self.s1
        return (x1 + self.R * (math.sin(self.a) - math.sin(h)), y1 + self.R * (math.cos(h) - math.cos(self.a)), h)

    def platform(self, s):
        """Platform pose at distance s: centre and heading of the chord between the bogie groups."""
        b0, b1 = L['platform']['bogieX']
        p, q = self.at(s + b0), self.at(s + b1)
        return ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, math.atan2(q[1] - p[1], q[0] - p[0]))

    def samples(self, step=2.0, s0=None, s1=None):
        s0 = self.start if s0 is None else s0
        s1 = self.end if s1 is None else s1
        n = max(1, int(math.ceil((s1 - s0) / step)))
        return [s0 + (s1 - s0) * i / n for i in range(n + 1)]


RAIL = RailPath()


# -- other places --------------------------------------------------------------------------------------------------------------
def spline(pts, closed, n=14):
    """Catmull-Rom through plan points (the same curve plan.py draws)."""
    out, k = [], len(pts)
    get = (lambda i: pts[i % k]) if closed else (lambda i: pts[max(0, min(k - 1, i))])
    for i in range(k if closed else k - 1):
        a, b, c, e = get(i - 1), get(i), get(i + 1), get(i + 2)
        for j in range(n):
            t = j / n
            out.append(tuple(.5 * (2 * b[q] + (c[q] - a[q]) * t + (2 * a[q] - 5 * b[q] + 4 * c[q] - e[q]) * t * t
                                   + (3 * b[q] - a[q] - 3 * c[q] + e[q]) * t ** 3) for q in (0, 1)))
    if not closed:
        out.append(tuple(pts[-1]))
    return out


def paths():
    """[(points, closed)] of every path centre line."""
    P = L['paths']
    return [(spline(P['loop'], True), True)] + [(spline(s, False), False) for s in P['spurs']] + [(spline(P['hall'], False), False)]


def bays():
    """Every cart bay: dict(row, index, centre (x, y), heading (radians, the way a parked cart faces), parked)."""
    bw, bl = L['parking']['bay']
    out = []
    for row in L['parking']['rows']:
        a, h = row['along'] * RAD, row['heading'] * RAD
        for i in range(row['bays']):
            o = (row['from'][0] + math.cos(a) * bw * (i + .5), row['from'][1] + math.sin(a) * bw * (i + .5))
            c = (o[0] + math.cos(h) * bl / 2, o[1] + math.sin(h) * bl / 2)
            out.append(dict(row=row['id'], index=i, centre=c, heading=h + math.pi, parked=i < row['carts']))
    return out


def parking_outline(row):
    """The paved footprint of a row of cart bays, shared by its adjacent road modules."""
    bw, bl = L['parking']['bay']
    a, h = row['along'] * RAD, row['heading'] * RAD
    origin = tuple(row['from'])
    along = (math.cos(a) * bw * row['bays'], math.sin(a) * bw * row['bays'])
    depth = (math.cos(h) * bl, math.sin(h) * bl)
    return [origin, add(origin, along), add(add(origin, along), depth), add(origin, depth)]


ADMIN = Frame(L['domes']['admin']['centre'], L['domes']['admin']['axis'])
VAB = Frame(L['vab']['centre'], L['vab']['axis'])


def pad_ramp():
    r = L['pad']['ramp']
    return (r['x'], r['from'], 0.0), (r['x'], r['to'], L['pad']['topZ']), r['width']


def pad_ramp_landing_end():
    """North edge of the level ramp landing, inside the circular deck at every ramp x."""
    radius = L['pad']['radius']
    x = L['pad']['ramp']['x']
    return -math.sqrt(radius ** 2 - x ** 2) + 1.5


def stair_arc():
    """Mission Control's stair: (radius, width, az_bottom, az_top) in the admin frame (radians)."""
    s = L['admin']['stair']
    return s['radius'], s['width'], s['azimuth'][0] * RAD, s['azimuth'][1] * RAD


def portal_door(a, b):
    """Doorway in the wall between bubbles a and b: centre (x, y, floor), along unit, width, height."""
    o, along, normal = wall_frame(BUBBLES[a], BUBBLES[b])
    W = L['portalWall']
    return o, along, normal, W['doorWidth'], W['doorHeight']


if __name__ == '__main__':
    for k, b in BUBBLES.items():
        print(k, 'floor radius %.2f' % b.floor_r, 'top %.1f' % b.top, 'area %.0f' % b.area())
    for a, b in PORTALS:
        A, B = BUBBLES[a], BUBBLES[b]
        l, r = circles(FLOOR, A, B)
        print(a, b, 'meet top %.2f' % meet_top(A, B), 'chord %.1f' % math.dist(l, r))
    print('rail length %.2f  arc radius %.1f  first straight %.1f' % (RAIL.length, RAIL.R, RAIL.s1))
    print('platform at VAB', RAIL.platform(0), 'at pad', RAIL.platform(RAIL.length))
