"""Frames and shape helpers of module crew: everything in the Astronaut Hall is written in its own plan frame (u toward
the entrance, south; v to its left, east; z site height), or in small frames turned inside it (a desk, a bunk room).

    fr = Fr(-20, 4, 45)                 # a frame at (u, v) = (-20, 4), its a axis turned 45 degrees from u toward v
    s = LS(shape, fr)                   # kit shape in that frame: box, cyl, hull, beam, sweep, tube, ring, prism, cells
    s.box((a0, b0, z0), (a1, b1, z1))   # oriented boxes everywhere (the frame may be turned)
    place(M, 'Chair', fr, a, b, z, yaw) # props; yaw in degrees from the frame's a axis
    col_box(M, fr, lo, hi)              # colliders the same way
"""
import math

import kit
from kit import layout as lay

B = lay.BUBBLES['crew']
C = B.frame
F0 = lay.FLOOR
UZ = 5.0                                   # top of the upper floor
YAW = math.degrees(C.a)
RAD = math.pi / 180


class Fr:
    def __init__(self, ou=0.0, ov=0.0, ang=0.0):
        self.ou, self.ov, self.ang = ou, ov, ang
        self.ca, self.sa = math.cos(ang * RAD), math.sin(ang * RAD)

    def uv(self, a, b):
        return (self.ou + a * self.ca - b * self.sa, self.ov + a * self.sa + b * self.ca)

    def p(self, q):
        u, v = self.uv(q[0], q[1])
        return C.site(u, v, q[2])

    def d(self, q):
        a, b = q[0] * self.ca - q[1] * self.sa, q[0] * self.sa + q[1] * self.ca
        x, y = C.vec(a, b)
        return (x, y, q[2])

    def sub(self, a, b, ang=0.0):
        u, v = self.uv(a, b)
        return Fr(u, v, self.ang + ang)

    def yaw(self, deg=0.0):
        return YAW + self.ang + deg

    def site_angle(self, a):
        return C.a + self.ang * RAD + a


ROOT = Fr()


class LS:
    """A kit shape seen through a frame."""

    def __init__(self, s, fr=ROOT):
        self.s, self.fr = s, fr

    def P(self, q):
        return self.fr.p(q)

    def box(self, lo, hi):
        c = tuple((a + b) / 2 for a, b in zip(lo, hi))
        h = tuple(abs(b - a) / 2 for a, b in zip(lo, hi))
        self.s.obox(self.fr.p(c), self.fr.d((h[0], 0, 0)), self.fr.d((0, h[1], 0)), (0, 0, h[2]))

    def obox(self, c, ex, ey, ez):
        self.s.obox(self.fr.p(c), self.fr.d(ex), self.fr.d(ey), self.fr.d(ez))

    def cyl(self, p0, p1, r, n=12, r1=None):
        self.s.cylinder(self.fr.p(p0), self.fr.p(p1), r, n, r1=r1)

    def hull(self, pts):
        self.s.hull([self.fr.p(q) for q in pts])

    def beam(self, p0, p1, w, h, up=(0, 0, 1)):
        self.s.beam(self.fr.p(p0), self.fr.p(p1), w, h, up=self.fr.d(up))

    def sweep(self, path, prof, up=(0, 0, 1), cap=True, closed=False):
        ups = [self.fr.d(x) for x in up] if isinstance(up, list) else self.fr.d(up)
        self.s.sweep([self.fr.p(q) for q in path], prof, ups, cap=cap, closed=closed)

    def tube(self, path, r, n=8, closed=False):
        self.s.tube_path([self.fr.p(q) for q in path], r, n, closed=closed)

    def revolve(self, loop, c, axis=(0, 0, 1), n=16):
        self.s.revolve(loop, self.fr.p(c), self.fr.d(axis), n)

    def lathe(self, prof, c, axis=(0, 0, 1), n=12):
        self.s.lathe(prof, self.fr.p(c), self.fr.d(axis), n)

    def prism(self, outline, origin, u, v, t0, t1):
        self.s.prism(outline, self.fr.p(origin), self.fr.d(u), self.fr.d(v), t0, t1)

    def prism_z(self, outline, z0, z1):
        self.s.prism_z([self.fr.p((a, b, 0))[:2] for a, b in outline], z0, z1)

    def ring(self, c, r0, r1, z0, z1, a0=None, a1=None, n=48):
        if a0 is None:
            self.s.ring(self.fr.p((c[0], c[1], 0))[:2], r0, r1, z0, z1, n=n)
        else:
            self.s.ring(self.fr.p((c[0], c[1], 0))[:2], r0, r1, z0, z1, self.fr.site_angle(a0), self.fr.site_angle(a1), n=n)

    def circle_tube(self, c, r, z, w, h, n=32):
        """A closed ring of rectangular section (w across, h tall) round a vertical axis."""
        self.ring(c, r - w / 2, r + w / 2, z - h / 2, z + h / 2, n=n)

    def text(self, body, origin, u, v, height, depth):
        # Font meshes are built in part axes before Shape.text merges them into the site mesh.
        def part(p):
            return p[2], p[0], p[1]
        return self.s.text(body, part(self.fr.p(origin)), part(self.fr.d(u)), part(self.fr.d(v)), height, depth)

    def cell(self, name, **kw):
        for k in ('axis', 'up'):
            if k in kw and kw[k] is not None:
                kw[k] = self.fr.d(kw[k])
        return self.s.cell(name, **kw)

    def surface(self, name):
        return self.s.surface(name)


# -- props and colliders in a frame ------------------------------------------------------------------------------------------------
def place(M, prop, fr, a, b, z, yaw=0.0, **kw):
    M.place(prop, fr.p((a, b, z)), fr.yaw(yaw), **kw)


def col_box(M, fr, lo, hi, building=None, moves=None):
    c = tuple((x + y) / 2 for x, y in zip(lo, hi))
    M.collider_box(fr.p(c), tuple(abs(y - x) for x, y in zip(lo, hi)), yaw=fr.yaw(), building=building, moves=moves)


def col_cyl(M, fr, p0, p1, r, building=None, moves=None):
    M.collider_cylinder(fr.p(p0), fr.p(p1), r, building=building, moves=moves)


def col_hull(M, fr, pts, building=None, moves=None):
    M.collider_hull([fr.p(q) for q in pts], building=building, moves=moves)


def solid(M, s, lo, hi):
    """Box in the mesh and the same box as a collider."""
    s.box(lo, hi)
    col_box(M, s.fr, lo, hi)


def col_ring(M, c, r0, r1, z0, z1, n=24, a0=0.0, a1=math.tau, fr=ROOT):
    """A ring wall of collider hulls (a fence, a parapet)."""
    for k in range(n):
        b0, b1 = a0 + (a1 - a0) * k / n, a0 + (a1 - a0) * (k + 1) / n
        pts = [(c[0] + r * math.cos(b), c[1] + r * math.sin(b)) for b in (b0, b1) for r in (r0, r1)]
        col_hull(M, fr, [(x, y, z) for x, y in pts for z in (z0, z1)])


# -- plan polygons (local u, v) ------------------------------------------------------------------------------------------------
def local_floor():
    pts = [C.local(p) for p in lay.floor_outline('crew')]
    return pts if lay.poly_area(pts) > 0 else pts[::-1]


def clip_convex(poly, outline):
    """Clip a polygon to a convex outline (counter-clockwise)."""
    out = list(poly)
    n = len(outline)
    for i in range(n):
        a, b = outline[i], outline[(i + 1) % n]
        e = (b[0] - a[0], b[1] - a[1])
        nrm = (e[1], -e[0])                       # outward for a counter-clockwise outline
        ln = math.hypot(*nrm)
        if ln < 1e-9:
            continue
        nrm = (nrm[0] / ln, nrm[1] / ln)
        out = lay.clip_halfplane(out, nrm, nrm[0] * a[0] + nrm[1] * a[1])
        if len(out) < 3:
            return []
    return out


def _breaks(lo, hi, cuts, step):
    xs = sorted(set([lo, hi] + [c for c in cuts if lo < c < hi]))
    out = [xs[0]]
    for a, b in zip(xs, xs[1:]):
        n = max(1, math.ceil((b - a) / step))
        out += [a + (b - a) * i / n for i in range(1, n + 1)]
    return out


def floor_tiles(outline, holes=(), step=16.0, sectors=16):
    """Convex tiles covering a convex outline except round holes [(cu, cv, half, r)]: a grid with the holes' squares as
    cells, and in each square the ring of sectors between the circle and the square."""
    us, vs = [p[0] for p in outline], [p[1] for p in outline]
    ucuts = [h[0] + s * h[2] for h in holes for s in (-1, 1)]
    vcuts = [h[1] + s * h[2] for h in holes for s in (-1, 1)]
    ub = _breaks(min(us), max(us), ucuts, step)
    vb = _breaks(min(vs), max(vs), vcuts, step)
    tiles = []
    for u0, u1 in zip(ub, ub[1:]):
        for v0, v1 in zip(vb, vb[1:]):
            cu, cv = (u0 + u1) / 2, (v0 + v1) / 2
            if any(abs(cu - h[0]) < h[2] and abs(cv - h[1]) < h[2] for h in holes):
                continue
            t = lay.clip_box(list(outline), u0, v0, u1, v1)
            if len(t) >= 3 and abs(lay.poly_area(t)) > .01:
                tiles.append(t)
    for hu, hv, h, r in holes:
        for k in range(sectors):
            a0, a1 = math.tau * k / sectors, math.tau * (k + 1) / sectors
            pts = []
            for a in (a0, a1):
                d = (math.cos(a), math.sin(a))
                t = h / max(abs(d[0]), abs(d[1]))
                pts.append((hu + d[0] * t, hv + d[1] * t))
            poly = [(hu + r * math.cos(a0), hv + r * math.sin(a0)), (hu + r * math.cos(a1), hv + r * math.sin(a1)), pts[1], pts[0]]
            poly = poly if lay.poly_area(poly) > 0 else poly[::-1]
            poly = clip_convex(poly, outline)
            if len(poly) >= 3 and abs(lay.poly_area(poly)) > .01:
                tiles.append(poly)
    return tiles


def disc(c, r, n=24):
    return [(c[0] + r * math.cos(math.tau * k / n), c[1] + r * math.sin(math.tau * k / n)) for k in range(n)]


def slab(M, name, material, tiles, z0, z1, collider=True):
    with M.piece(name, material, interior=True) as s:
        ls = LS(s)
        for t in tiles:
            ls.prism_z(t, z0, z1)
    if collider:
        for t in tiles:
            col_hull(M, ROOT, [(u, v, z) for u, v in t for z in (min(z0, z1 - .3), z1)])
