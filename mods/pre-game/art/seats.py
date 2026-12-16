"""The rover seats, both in Wing Walker's External Seat axes (+X forward, -Z up, the surface mount 0.382 m below the
origin) and inside its chair, so either one takes its place on a craft (parts.md, "Seats").

    Seat        after the Lunar Roving Vehicle's seats: a folding frame of 25 mm bare aluminium tube with rounded
                corners, pan and low back of crossed nylon webbing sagging a little, tube legs with cross braces, foot
                plates with bolts, a lap belt with a metal buckle lying across the pan.
    SeatBucket  after off-road suspension seats: a dark powder-coated tube hoop, black open mesh cloth laced to it
                with side bolsters, a head pad, a dull orange five-point harness resting on the back and pan, a welded
                plinth with bolts.

The weave and the mesh's holes are texture (surfaces_seats.py), not geometry. Both share the Seats atlas, so every run
builds both (motors.build_set). Blender shows them upright (object turn only; export.py writes the mesh data, which
keeps the part axes).

    blender --background --factory-startup --python-exit-code 1 --python seats.py -- --part Seat
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import geo  # noqa: E402
import motors  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402
from motors import Paint, hex_head  # noqa: E402

MOUNT = 0.3821768          # the surface mount, part Z (Wing Walker's SurfaceMount)
UP = V(0, 0, -1)
SIDE = V(0, 1, 0)
SURFACES = ['Tube', 'Webbing', 'Belt', 'Buckle', 'Foot', 'Bolt', 'Frame', 'Mesh', 'Pad', 'Harness', 'Plinth', 'Lace']


def W(x, y, u):
    """Part point from forward x, side y and height u above the mount."""
    return V(x, y, MOUNT - u)


def fillet(points, r, k=4, closed=False):
    """A polyline with every inner corner (all of them when closed) replaced by an arc of radius r in k steps."""
    pts = [Vector(p) for p in points]
    m = len(pts)
    out = []
    for i in range(m):
        if not closed and i in (0, m - 1):
            out.append(pts[i])
            continue
        p, a, b = pts[i], pts[i - 1], pts[(i + 1) % m]
        d1, d2 = (a - p).normalized(), (b - p).normalized()
        cosang = max(-1., min(1., d1.dot(d2)))
        half = math.acos(cosang) / 2
        if half > math.radians(88):
            out.append(p)
            continue
        t = min(r / math.tan(half), (a - p).length * .49, (b - p).length * .49)
        rr = t * math.tan(half)
        c = p + (d1 + d2).normalized() * (rr / math.sin(half))
        s0, s1 = p + d1 * t, p + d2 * t
        v0, v1 = s0 - c, s1 - c
        ang = v0.angle(v1)
        axis = v0.cross(v1).normalized()
        for j in range(k + 1):
            q = v0.copy()
            q.rotate(Quaternion(axis, ang * j / k))
            out.append(c + q)
    return out


def strap(s, path, ups, w, t=.003):
    """Flat webbing along a path: width w across, thickness t along the per-point 'up'."""
    s.sweep(path, [(-w / 2, -t / 2), (w / 2, -t / 2), (w / 2, t / 2), (-w / 2, t / 2)], ups)


def orbox(s, c, ex, ey, ez, r, seg=2):
    """Box of half-axes ex, ey, ez (any orientation) with edges rounded by r: a convex hull of corner spheres."""
    c, axes = Vector(c), [Vector(e) for e in (ex, ey, ez)]
    units = [e.normalized() for e in axes]
    pts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                k = c + sum(((e - u * r) * sg for e, u, sg in zip(axes, units, (sx, sy, sz))), Vector())
                for i in range(seg + 1):
                    a = math.pi / 2 * i / seg
                    for j in range(seg + 1):
                        b = math.pi / 2 * j / seg
                        pts.append(k + units[0] * sx * r * math.cos(a) * math.cos(b)
                                   + units[1] * sy * r * math.cos(a) * math.sin(b) + units[2] * sz * r * math.sin(a))
    s.hull(pts)


# == Rover Seat (after the LRV) ========================================================================================
def rover_seat(p):
    s, P = Shape(), Paint(p['set'], SURFACES)
    R, up = .0125, .30                         # 25 mm tube; pan tube centre height
    x0, x1, hy = -.13, .27, .26                # pan frame centre line
    by = .285                                  # back frame sides, outboard of the pan's
    back = lambda y, t: W(-.09 - .11 * t, y, up + .40 * t)        # the back's plane, t 0 (hinge) to 1 (top tube)

    def pan_h(x, y):
        """Top of the pan webbing: on the tubes at the edges, sagging 14 mm in the middle."""
        fx = math.sin(math.pi * min(max((x - x0) / (x1 - x0), 0), 1))
        fy = math.cos(math.pi / 2 * min(abs(y) / hy, 1))
        return up + R * .55 - .014 * fx * fy

    with P(s, 'Tube'):
        s.tube_path(fillet([W(x0, -hy, up), W(x1, -hy, up), W(x1, hy, up), W(x0, hy, up)], .05, 4, True), R, 10,
                    closed=True)
        s.tube_path(fillet([back(-by, 0), back(-by, 1), back(by, 1), back(by, 0)], .05, 4), R, 10)
        s.cylinder(back(-by, .1), back(by, .1), R * .8, 10)              # the back webbing's lower tube
        # Legs, a little splayed, from the pan frame to the foot plates.
        legs = [(x, y) for x in (.22, -.08) for y in (-hy, hy)]
        for x, y in legs:
            s.cylinder(W(x, y, up - R * .5), W(x + (.02 if x > 0 else -.02), y * 1.04, .008), .011, 10)
        # Cross braces: an X on each side, and one across front and back.
        for y in (-hy, hy):
            yy = y * 1.02
            s.cylinder(W(-.085, yy, .06), W(.225, yy, .26), .006, 6)
            s.cylinder(W(.235, yy, .06), W(-.075, yy, .26), .006, 6)
        for x in (.23, -.09):
            s.cylinder(W(x, -hy * 1.02, .14), W(x, hy * 1.02, .14), .006, 6)
    with P(s, 'Foot'):
        # Hinges of the folding back, pins at the X crossings, foot plates.
        for y in (-1, 1):
            s.cylinder(W(-.09, y * (hy - .01), up), W(-.09, y * (by + .014), up), .016, 12)
            s.cylinder(W(.075, y * hy * .99, .16), W(.075, y * hy * 1.06, .16), .009, 8)
        for x, y in legs:
            fx, fy = x + (.02 if x > 0 else -.02), y * 1.04
            s.rbox(W(fx - .045, fy - .03, .006), W(fx + .045, fy + .03, 0), r=.003, seg=1)
            s.cylinder(W(fx, fy, .006), W(fx, fy, .03), .014, 10)        # socket the leg sits in
    with P(s, 'Bolt'):
        for x, y in legs:
            fx, fy = x + (.02 if x > 0 else -.02), y * 1.04
            for dx in (-.031, .031):
                hex_head(s, W(fx + dx, fy, .006), UP, .0055)
    with P(s, 'Webbing'):
        # Pan: five straps front to back over four across, woven over and under.
        ys, xs = (-.18, -.09, 0, .09, .18), (-.055, .04, .135, .225)
        for i, y in enumerate(ys):
            path = [W(x0 + (x1 - x0) * k / 16, y, 0) for k in range(17)]
            path = [W(q.x, y, pan_h(q.x, y) + .0016 * math.cos(math.pi * (q.x - xs[0]) / .095 + math.pi * i)) for q in path]
            strap(s, path, UP, .05)
        for j, x in enumerate(xs):
            path = [W(x, -hy + 2 * hy * k / 14, 0) for k in range(15)]
            path = [W(x, q.y, pan_h(x, q.y) - .0016 * math.cos(math.pi * (q.y - ys[0]) / .09 + math.pi * j)) for q in path]
            strap(s, path, UP, .05)
        # Back: four straps up over three across, sagging back a little.
        nb = (back(0, 1) - back(0, 0)).normalized().cross(SIDE)     # out of the back toward the sitter
        bys, bts = (-.17, -.057, .057, .17), (.35, .6, .85)
        for i, y in enumerate(bys):
            path = [back(y, .1 + .9 * k / 12) for k in range(13)]
            path = [q - nb * (.008 * math.sin(math.pi * k / 12) * math.cos(math.pi / 2 * y / by)
                              + .0015 * math.cos(math.pi * (.1 + .9 * k / 12 - bts[0]) / .25 + math.pi * i))
                    for k, q in enumerate(path)]
            strap(s, path, nb, .05)
        for j, t in enumerate(bts):
            path = [back(-by + 2 * by * k / 14, t) for k in range(15)]
            path = [q - nb * (.008 * math.sin(math.pi * (.1 + .9 * (t - .1) / .9)) * math.cos(math.pi / 2 * q.y / by)
                              - .0015 * math.cos(math.pi * (q.y - bys[0]) / .113 + math.pi * j)) for q in path]
            strap(s, path, nb, .05)
    # Lap belt: from anchors on the pan frame's rear sides across the pan to the buckle.
    bx, bh = .05, pan_h(.05, 0) + .005
    for y in (-1, 1):
        with P(s, 'Foot'):
            s.obox(W(-.06, y * hy, up + .012), V(.018, 0, 0), V(0, .008, 0), V(0, 0, .006))
        ctrl = [(-.06, y * (hy - .005)), (-.035, y * .2), (0, y * .12), (bx - .035, y * .03)]
        path = geo.smooth_path([V(x, yy, 0) for x, yy in ctrl], 4)
        path = [W(q.x, q.y, max(pan_h(q.x, q.y) + .0048, up + R * .8 if abs(q.y) > hy - .02 else 0)) for q in path]
        with P(s, 'Belt'):
            strap(s, path, UP, .038)
    with P(s, 'Buckle'):
        orbox(s, W(bx, 0, bh + .004), V(.032, 0, 0), V(0, .028, 0), V(0, 0, -.004), .003, 1)
        orbox(s, W(bx + .004, 0, bh + .0095), V(.018, 0, 0), V(0, .016, 0), V(0, 0, -.0015), .0012, 1)
    return {'Seat': s}, P


# == Rover Bucket Seat (after off-road suspension seats) ================================================================
class Bucket:
    T = .005                                   # cloth thickness
    EDGE = .245                                # half width of the cloth
    RAIL = .272                                # half width of the hoop's side rails

    def __init__(self, p):
        self.p = p
        ctrl = [(.285, .335), (.245, .305), (.12, .283), (0, .274), (-.10, .279), (-.15, .305), (-.18, .37), (-.205, .48),
                (-.228, .60), (-.248, .72), (-.258, .80)]
        pts = geo.smooth_path([W(x, 0, u) for x, u in ctrl], 2)
        self.c = pts
        self.cum = [0.]
        for a, b in zip(pts, pts[1:]):
            self.cum.append(self.cum[-1] + (b - a).length)
        self.L = self.cum[-1]
        self.tan, self.nrm = [], []
        for i in range(len(pts)):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            self.tan.append(t)
            self.nrm.append(t.cross(SIDE).normalized())       # toward the sitter

    def at(self, s):
        """Centre, tangent and normal at arc length s along the side profile."""
        s = min(max(s, 0.), self.L)
        i = max(k for k in range(len(self.cum)) if self.cum[k] <= s) if s < self.L else len(self.cum) - 2
        i = min(i, len(self.cum) - 2)
        f = (s - self.cum[i]) / max(self.cum[i + 1] - self.cum[i], 1e-9)
        lerp = lambda a, b: a.lerp(b, f)
        return lerp(self.c[i], self.c[i + 1]), lerp(self.tan[i], self.tan[i + 1]).normalized(), \
            lerp(self.nrm[i], self.nrm[i + 1]).normalized()

    def bolster(self, s):
        """Height of the side bolsters: low at the front lip, full at the pan's sides and the back, less at the head."""
        f = s / self.L
        if f < .12:
            return .03 + .35 * f
        if f > .85:
            return .072 - .25 * (f - .85)
        return .072 + .01 * math.sin(math.pi * (f - .12) / .73)

    def lift(self, y, s):
        """Cloth height above the centre line across the seat: flat in the middle, rising into the bolsters."""
        a = min(max((abs(y) - .135) / (self.EDGE - .135), 0), 1)
        return self.bolster(s) * (a * a * (3 - 2 * a))

    def point(self, s, y, off=0.):
        c, _, n = self.at(s)
        return c + SIDE * y + n * (self.lift(y, s) + off)

    def build(self):
        p, B = self.p, self
        s, P = Shape(), Paint(p['set'], SURFACES)
        L = self.L
        ss = [L * k / 20 for k in range(21)]
        ys = [-.245, -.232, -.212, -.185, -.15, -.09, 0, .09, .15, .185, .212, .232, .245]
        with P(s, 'Mesh'):
            loops = []
            for sv in ss:
                c, t, n = self.at(sv)
                top = [self.point(sv, y) for y in ys]
                bot = [self.point(sv, y) - n * self.T for y in reversed(ys)]
                loops.append(top + bot)
            s.rings(loops)
        # The hoop: side rails along the bolster tops, a cross tube under the front lip and one over the top.
        s0, s1 = -.012, L + .012
        rail = lambda sv, y: self.point(min(max(sv, 0), L), y * self.EDGE / abs(y), .0) + SIDE * (y - y * self.EDGE / abs(y)) \
            + self.at(sv)[1] * (min(sv, 0) + max(sv - L, 0))
        rs = [s0] + ss[2:-1:2] + [s1]
        left = [rail(sv, -self.RAIL) for sv in rs]
        right = [rail(sv, self.RAIL) for sv in reversed(rs)]
        loop = fillet(left + right, .035, 3, closed=True)
        with P(s, 'Frame'):
            s.tube_path(loop, .013, 8, closed=True)
            # Struts from the plinth's rails up to the hoop: two in front, two to the back.
            for y in (-1, 1):
                s.cylinder(W(.2, y * .15, .262), rail(L * .07, y * self.RAIL) + UP * -.005, .011, 8)
                s.cylinder(W(-.12, y * .15, .252), rail(L * .55, y * self.RAIL), .011, 8)
                s.cylinder(W(-.12, y * .15, .252), W(.2, y * .15, .262), .012, 8)
        # Lacing: cord from the cloth's edge round the hoop.
        with P(s, 'Lace'):
            for k in range(1, 12):
                sv = L * k / 12
                for y in (-1, 1):
                    s.cylinder(self.point(sv, y * (self.EDGE - .006), -self.T / 2), rail(sv, y * self.RAIL), .0028, 5)
            for y in (-.16, -.08, 0, .08, .16):
                s.cylinder(self.point(.004, y, -self.T / 2), self.point(.004, y) - self.at(0)[1] * .012, .0028, 5)
                s.cylinder(self.point(L - .004, y, -self.T / 2), self.point(L - .004, y) + self.at(L)[1] * .012, .0028, 5)
        # Head pad on the back, below the top tube.
        sp = L * .93
        c, t, n = self.at(sp)
        with P(s, 'Pad'):
            orbox(s, c + n * .022, -t * .065, SIDE * .11, n * .02, .012, 2)
        # Five-point harness: shoulder straps out of slots under the pad, lap straps off the bolsters, crotch strap.
        sb = L * .24
        bc, bt, bn = self.at(sb)
        hw = .045
        with P(s, 'Harness'):
            for y in (-1, 1):
                ctrl = [(L * .77, y * .085), (L * .6, y * .08), (L * .45, y * .07), (L * .36, y * .055), (sb + .06, y * .04),
                        (sb + .03, y * .025)]
                self._lay(s, ctrl, hw)
                ctrl = [(L * .42, y * .22), (L * .38, y * .19), (L * .33, y * .13), (sb + .06, y * .07), (sb + .02, y * .035)]
                self._lay(s, ctrl, hw)
            self._lay(s, [(.02, 0), (sb * .5, 0), (sb - .028, 0)], .05)
            # Slots the shoulder straps come out of.
            for y in (-1, 1):
                q = self.point(L * .78, y * .085)
                orbox(s, q + n * .004, -t * .008, SIDE * .03, n * .004, .002, 1)
        with P(s, 'Buckle'):
            q = self.point(sb, 0, .006)
            s.cylinder(q - bn * .002, q + bn * .01, .036, 16)
            s.cylinder(q + bn * .01, q + bn * .016, .018, 12)
            for y in (-1, 1):                                           # lap strap tongues
                orbox(s, self.point(sb + .03, y * .03, .007), -bt * .012, SIDE * .016, bn * .002, .001, 1)
        self.plinth(s, P)
        return {'Seat': s}, P

    def _lay(self, s, ctrl, w):
        """A strap lying on the cloth along (s, y) control points."""
        pts = geo.smooth_path([V(a, b, 0) for a, b in ctrl], 4)
        path = [self.point(q.x, q.y, .0045) for q in pts]
        ups = [self.at(q.x)[2] for q in pts]
        strap(s, path, ups, w, .0032)

    def plinth(self, s, P):
        with P(s, 'Plinth'):
            for y in (-1, 1):
                s.rbox(W(-.19, y * .18 - .02, .046), W(.25, y * .18 + .02, .006), r=.003, seg=1)       # runners
                s.rbox(W(.18, y * .15 - .0175, .262), W(.215, y * .15 + .0175, .046), r=.003, seg=1)   # front posts
                s.rbox(W(-.14, y * .15 - .0175, .252), W(-.105, y * .15 + .0175, .046), r=.003, seg=1)  # rear posts
                s.beam(W(-.12, y * .15, .07), W(.18, y * .15, .24), .022, .022, up=UP)                 # diagonal brace
                s.rbox(W(-.15, y * .15 - .02, .27), W(.23, y * .15 + .02, .252), r=.003, seg=1)        # seat rails
            for x in (-.165, .225):
                s.rbox(W(x - .018, -.16, .044), W(x + .018, .16, .008), r=.003, seg=1)                # cross members
        with P(s, 'Foot'):
            for x in (-.165, .225):
                for y in (-1, 1):
                    s.rbox(W(x - .045, y * .18 - .04, .006), W(x + .045, y * .18 + .04, 0), r=.002, seg=1)
        with P(s, 'Bolt'):
            for x in (-.165, .225):
                for y in (-1, 1):
                    for dy in (-.029, .029):
                        hex_head(s, W(x + (.028 if x > 0 else -.028), y * .18 + dy, .006), UP, .006)
            for y in (-1, 1):
                for x in (-.1, .17):
                    hex_head(s, W(x, y * .15, .27), UP, .005, washer=False)


def build(p):
    return rover_seat(p) if p['name'] == 'Seat' else Bucket(p).build()


def shell_inertia(objs):
    """Centre and per-kg inertia (Ixx, Iyy, Izz, part axes) of mass spread evenly over the surface."""
    import numpy as np
    pts, w = [], []
    for o in objs:
        me = o.data
        for poly in me.polygons:
            c = geo.TO_PART @ (o.location + poly.center)
            pts.append(c)
            w.append(poly.area)
    a, w = np.array(pts), np.array(w)
    w = w / w.sum()
    com = (a * w[:, None]).sum(0)
    d = a - com
    ixx = (w * (d[:, 1] ** 2 + d[:, 2] ** 2)).sum()
    iyy = (w * (d[:, 0] ** 2 + d[:, 2] ** 2)).sum()
    izz = (w * (d[:, 0] ** 2 + d[:, 1] ** 2)).sum()
    return com, (ixx, iyy, izz)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    target = argv[argv.index('--part') + 1]
    motors.build_set(target, spec.load(), build)
    coll = bpy.data.collections[target]
    render = [o for o in coll.objects if not o.name.endswith('_VM')]
    com, inertia = shell_inertia(render)
    print('INERTIA', target, 'centre', [round(v, 4) for v in com], 'per kg', [round(v, 5) for v in inertia], flush=True)
    for o in coll.objects:                    # upright in Blender: part -Z up, +X forward (Blender +Y)
        o.rotation_euler = (-math.pi / 2, 0, 0)
    bpy.ops.wm.save_mainfile(compress=True)


if __name__ == '__main__':
    main()
