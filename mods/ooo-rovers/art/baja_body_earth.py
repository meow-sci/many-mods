"""Body of the Earth Baja truck: an open tube frame and cage for two kittens, level decks, trays, seat frames, panel lips.

    blender --background --factory-startup --python-exit-code 1 --python baja_body_earth.py -- --work <folder>
            --stage model|check|scene|bake|keep|render [more stages] [--samples 32] [--size 4096]

The drive units are self-contained, and core, batteries, seats and lamps are parts of their own: the body only carries them.

model    <work>/BodyEarthBaja.blend with plain preview colours, one slot per surface; prints triangles and loose tube ends
check    corners, motors and wheels from baja_trucks.py at ride, bump and droop, straight and at both locks, against the body;
         helmets, seats, core and batteries against the body; the free decks and their clear heights
bake     surfaces_baja_body_earth.py into art/textures/   (bake.py does the work)
keep     art/BodyEarthBaja.blend wearing the baked maps
render   the views of VIEWS into --output

Points are written (h, y, z): height above the ground at ride height, side, forward, metres. The part's own X is h minus
`origin` in baja_body_earth.json, so the four corner pads sit on X 0. <work> also holds copies of the wheel, seat, core and
Library .blend files (as for baja_trucks.py); kitten and game panel come from --ref and are only looked at and measured.

Mesh, UVs and bake attributes follow baja_kit.py: hand-laid islands in metres, hidden faces left out."""
import argparse
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector, geometry

sys.path.insert(0, str(Path(__file__).resolve().parent))
import baja_kit  # noqa: E402
import geo  # noqa: E402
import spec  # noqa: E402
from baja_kit import offset  # noqa: E402

NAME = 'BodyEarthBaja'
CONF = json.loads((spec.ART / 'baja_body_earth.json').read_text())
PART = CONF['parts'][NAME]
H0 = PART['origin']
TAU = math.tau
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
MAIN, BRACE, SMALL = .0254, .01905, .0127                      # 2 in, 1.5 in and 1 in tube, 2.4 mm wall
CLR = 6.                                                       # bend radius in tube radii (3 x diameter, a usual die)

SURFACES = ('Frame', 'Weld', 'Panel', 'Alu', 'Skid', 'Black', 'Machined', 'Bolt', 'Screen', 'Red', 'Grip', 'Steel')
PREVIEW = dict(Frame='#5b6066', Weld='#565b61', Panel='#a8865a', Alu='#a4a7aa', Skid='#8f9295', Black='#2f3032', Machined='#b4b6b9', Bolt='#a9a6a0',
               Screen='#26343a', Red='#a02a1c', Grip='#2a2a2c', Steel='#97989b')


def P(*a):
    return Vector(a)


def flip(q):
    return Vector((q[0], -q[1], q[2]))


def unit(v):
    return Vector(v).normalized()


def rect(a, b, r=0., seg=2):
    """Rectangle 2a x 2b round the origin, corners rounded."""
    return soft([(-a, -b), (a, -b), (a, b), (-a, b)], r, seg)


def soft(poly, r, seg=2):
    """A polygon with its corners rounded to radius r (or one radius per corner)."""
    if not r:
        return [tuple(p) for p in poly]
    out, n = [], len(poly)
    for i in range(n):
        a, b, c = Vector(poly[i - 1]), Vector(poly[i]), Vector(poly[(i + 1) % n])
        q = r[i] if isinstance(r, (list, tuple)) else r
        d0, d1 = (a - b).normalized(), (c - b).normalized()
        half = max(min(math.acos(max(-1., min(1., d0.dot(d1)))) / 2, math.pi / 2 - 1e-3), .1)
        k = min(q / math.tan(half), (a - b).length * .48, (c - b).length * .48)
        if k < 1e-4:
            out.append(tuple(b))
            continue
        q0, q1 = b + d0 * k, b + d1 * k
        for s in range(seg + 1):
            t = s / seg
            out.append(tuple(q0.lerp(b, t).lerp(b.lerp(q1, t), t)))
    return out


def arcs(pts, R, step=20.):
    """A path with every corner replaced by a true arc of radius R, a point each step degrees."""
    p = [Vector(q) for q in pts]
    out = [p[0]]
    for a, b, c in zip(p, p[1:], p[2:]):
        d0, d1 = (b - a).normalized(), (c - b).normalized()
        th = d0.angle(d1)
        if th < .01:
            out.append(b)
            continue
        k = min(R * math.tan(th / 2), (b - a).length * .47, (c - b).length * .47)
        r = k / math.tan(th / 2)
        q0 = b - d0 * k
        m = (d1 - d0 * d1.dot(d0)).normalized()
        n = max(2, math.ceil(math.degrees(th) / step))
        out += [q0 + d0 * r * math.sin(th * i / n) + m * r * (1 - math.cos(th * i / n)) for i in range(n + 1)]
    return out + [p[-1]]


class Rig(baja_kit.Kit):
    """baja_kit's islands with a truck's parts: tubes, welds at their joints, sheets with bent edges, turned parts."""

    def __init__(self):
        super().__init__(7)
        self.tubes, self.group, self.nhex, self.loose, self.use = [], 0, 0, [], 'Frame'

    def vert(self, p):
        return super().vert((p[1], p[2], p[0] - H0))

    def new(self, slot=None):
        self.piece()
        self.group += 1
        self.slot = slot or self.use
        return self.group

    def flat(self, pts, a, b, density=1., kind=0., slot=None, group=0, o=None):
        """One plane face with its own island, a and b its axes."""
        o = Vector(o) if o is not None else pts[0]
        self.face(pts, [((p - o).dot(a), (p - o).dot(b)) for p in pts], self.island(density), kind=kind, slot=slot, group=group)

    # -- swept --------------------------------------------------------------------------------------------------------
    def skin(self, rings, slot=None, caps=(False, False), closed=False, density=1., smooth=True, wrap=True, kinds=None, longest=2.6, only=None):
        """Quads between rings; the ends are hidden unless caps says otherwise. wrap=False: the face from the last point
        back to the first is hidden (an underside)."""
        g = self.new(slot)
        m, n = len(rings), len(rings[0])
        run = [0.]
        for i in range(m if closed else m - 1):
            run.append(run[-1] + sum((rings[(i + 1) % m][j] - rings[i][j]).length for j in range(n)) / n)
        v = [0.]
        for j in range(n):
            v.append(v[-1] + max((r[j] - r[(j + 1) % n]).length for r in rings))
        cut = 0.
        isl = self.island(density)
        for i in range(m if closed else m - 1):
            if run[i + 1] - cut > longest and run[i] > cut:
                isl, cut = self.island(density), run[i]
            for j in range(n):
                k = (j + 1) % n
                pts = [rings[i][j], rings[(i + 1) % m][j], rings[(i + 1) % m][k], rings[i][k]]
                if (j == n - 1 and not wrap) or (only is not None and j not in only):
                    self.hidden(pts)
                    continue
                self.face(pts, [(run[i], v[j]), (run[i + 1], v[j]), (run[i + 1], v[j + 1]), (run[i], v[j + 1])], isl,
                          kind=kinds[j] if kinds else 0., group=g if smooth else 0)
        if not closed:
            for which, r in ((0, rings[0][::-1]), (1, rings[-1])):
                if caps[which]:
                    a = (r[1] - r[0]).normalized()
                    nrm = sum(((p - r[0]).cross(q - r[0]) for p, q in zip(r[1:], r[2:])), Vector()).normalized()
                    self.flat(r, a, nrm.cross(a), density, 1.)
                else:
                    self.hidden(r)

    def pipe(self, path, r, n=10, slot=None, caps=(False, False), density=1., r1=None):
        """Round tube, rod, hose or cable along a path of points."""
        path = [Vector(p) for p in path]
        path = [p for i, p in enumerate(path) if i == 0 or (p - path[i - 1]).length > 1e-4]
        m = len(path)
        rr = lambda i: r if r1 is None else r + (r1 - r) * i / (m - 1)
        self.skin([[p + (u * math.cos(TAU * k / n) + w * math.sin(TAU * k / n)) * rr(i) for k in range(n)]
                   for i, (p, (u, w)) in enumerate(zip(path, geo.transport_frames(path)))], slot, caps, density=density)

    def hose(self, pts, r, slot='Rubber', n=8, R=None, density=1., step=30.):
        self.pipe(arcs(pts, R or r * 4.5, step), r, n, slot, density=density)

    # -- frame tubes ---------------------------------------------------------------------------------------------------
    def tube(self, *pts, r=BRACE, n=None, ends=('t', 't'), clr=CLR, step=26., dense=1.):
        """A frame tube; emitted by frame(), which moves each 't' end onto the axis of the tube it lands on and welds it
        there. An end may also be None (no weld) or a plane's normal (a round bead on a plate)."""
        self.tubes.append(dict(path=arcs(pts, clr * r, step), r=r, n=n or {MAIN: 10, BRACE: 8}.get(r, 6), ends=ends, dense=dense))

    def both(self, *pts, **kw):
        self.tube(*pts, **kw)
        kw['ends'] = tuple(flip(e) if isinstance(e, Vector) else e for e in kw.get('ends', ('t', 't')))
        self.tube(*[flip(p) for p in pts], **kw)

    def host(self, p, r, me, way):
        """The tube an end lands on; one that runs on in nearly the same direction only
        where there is no other."""
        best = None
        for t in self.tubes:
            if t is me or t['r'] < r - 1e-4:
                continue
            for a, b in zip(t['path'], t['path'][1:]):
                q, f = geometry.intersect_point_line(p, a, b)
                q = a.lerp(b, min(1., max(0., f)))
                d = (q - p).length - (.004 if t['r'] > r + 1e-4 else 0.) + (.05 if abs((b - a).normalized().dot(way)) > .75 else 0.)
                if best is None or d < best[0]:
                    best = (d, q, (b - a).normalized(), t)
        return best

    def frame(self):
        for t in self.tubes:                                                  # snap
            for e in (0, -1):
                if t['ends'][e] == 't':
                    d, q, h, o = self.host(t['path'][e], t['r'], t, (t['path'][1 if e == 0 else -2] - t['path'][e]).normalized())
                    if d > o['r'] + .085:
                        self.loose.append((tuple(round(c, 3) for c in t['path'][e]), round(d, 3)))
                    t['path'][e] = q
        from mathutils.bvhtree import BVHTree
        for t in self.tubes:                                                  # the skins, for the welds to sit on
            v, f = [], []
            for p, (a, b) in zip(t['path'], geo.transport_frames(t['path'])):
                v += [p + (a * math.cos(TAU * k / t['n']) + b * math.sin(TAU * k / t['n'])) * t['r'] for k in range(t['n'])]
            for i in range(len(t['path']) - 1):
                for k in range(t['n']):
                    q = [i * t['n'] + k, i * t['n'] + (k + 1) % t['n'], (i + 1) * t['n'] + (k + 1) % t['n'], (i + 1) * t['n'] + k]
                    c = sum((v[j] for j in q), Vector()) / 4
                    if (v[q[1]] - v[q[0]]).cross(v[q[3]] - v[q[0]]).dot(c - (t['path'][i] + t['path'][i + 1]) / 2) < 0:
                        q = q[::-1]
                    f.append(q)
            t['skin'] = (v, f)
        self.trees = {}
        for t in self.tubes:
            near = [o for o in self.tubes if o is not t]
            v, f = [], []
            for o in near:
                f += [[j + len(v) for j in q] for q in o['skin'][1]]
                v += o['skin'][0]
            t['tree'] = BVHTree.FromPolygons(v, f)
        for t in self.tubes:
            self.pipe(t['path'], t['r'], t['n'], 'Frame', density=t['dense'])
            for e in (0, -1):
                p, way = t['path'][e], t['path'][1 if e == 0 else -2]
                d = (way - p).normalized()
                if t['ends'][e] is None:
                    continue
                u, v = geo.transport_frames(t['path'])[e]
                spokes = [u * math.cos(TAU * k / t['n']) + v * math.sin(TAU * k / t['n']) for k in range(t['n'])]
                if t['ends'][e] == 't':
                    _, q, h, o = self.host(p, t['r'], t, d)
                    self.saddle(p, d, t['r'], q, h, o['r'], spokes=spokes, tree=t['tree'], room=min(.16, (way - p).length * .9))
                else:
                    self.saddle(p, d, t['r'], p, None, 0., t['ends'][e], spokes)

    def saddle(self, p, d, r, q, h, R, plane=None, spokes=None, w=.0062, tree=None, room=0.):
        """Weld round a tube (end p, going along d, radius r) where its skin meets another tube's or a plate: one flat strip
        from skin to skin, a point on each edge of the tube; the bead's relief is in the texture."""
        if spokes is None:
            u, v = geo.basis(d)
            spokes = [u * math.cos(TAU * i / 8) + v * math.sin(TAU * i / 8) for i in range(8)]
        rings = []
        for e in spokes:
            s = p + e * r
            if plane is not None:
                k = d.dot(plane)
                t = -(s - q).dot(plane) / k if abs(k) > .15 else 0.
                out = plane
            else:
                a, b = d - h * d.dot(h), (s - q) - h * (s - q).dot(h)
                A, B, C = a.dot(a), 2 * a.dot(b), b.dot(b) - R * R
                D = B * B - 4 * A * C
                if A < .06:
                    t = R
                else:
                    t = (-B + math.sqrt(max(D, 0.))) / (2 * A)
                    t = min(t, R + r / max(math.sqrt(A), .3) * 1.2)
                c = (s + d * t) - q
                out = (c - h * c.dot(h)).normalized()
            m = s + d * t
            if tree is not None:                                                # where this edge really meets a skin, seen from outside
                f = room
                while f > 1e-4:
                    c, nrm, _, L = tree.ray_cast(s + d * f, -d, f + r)
                    if c is None:
                        break
                    if nrm.dot(d) > .02:
                        m, out = c, nrm
                        break
                    f -= L + 1e-4
            side = e - out * e.dot(out)
            side = side.normalized() if side.length > .15 else e
            foot = m + side * w
            if tree is not None:
                c, nrm, _, L = tree.find_nearest(foot, .02)
                foot = c if c is not None else foot
            rings.append([m + d * w + e * .0005, foot + out * .0004, m - e * w - out * w])
        self.skin(rings, 'Weld', closed=True, density=.8, only=(0,))

    def bead(self, path, ups, w=.0045, closed=False):
        path = [Vector(p) for p in path]
        ups = ups if isinstance(ups, list) else [Vector(ups)] * len(path)
        m, rings = len(path), []
        for i, p in enumerate(path):
            t = (path[(i + 1) % m] - path[i - 1]) if closed else path[min(i + 1, m - 1)] - path[max(i - 1, 0)]
            t.normalize()
            e = (ups[i] - t * ups[i].dot(t)).normalized()
            s = t.cross(e)
            rings.append([p - s * 1.1 * w - e * .5 * w, p + e * .62 * w, p + s * 1.1 * w - e * .5 * w])
        self.skin(rings, 'Weld', closed=closed, density=.8, wrap=False)

    # -- sheets and blocks ----------------------------------------------------------------------------------------------
    def stack(self, outline, o, u, v, levels, split=None, holes=(), slot=None, back=True, back_slot=None, kind=0., density=1., back_density=.55,
              n=10, top=True):
        """A solid from one outline (a, b) at o + a u + b v, repeated at levels (offset outward, height along u x v) from the
        front face to the back one. The first `split` bands unfold with the front, the rest with the back. holes: (a, b, r) or
        (a, b, r, dimple) through a flat sheet of two outer levels."""
        g = self.new(slot)
        o, u, v = Vector(o), unit(u), unit(v)
        w = u.cross(v)
        if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(outline, list(outline[1:]) + [outline[0]])) < 0:
            outline = list(outline)[::-1]
        N, m = len(outline), len(levels)
        at = lambda q, h: o + u * q[0] + v * q[1] + w * h
        off = lambda d: offset(outline, d) if abs(d) > 1e-7 else [tuple(q) for q in outline]
        rows = [off(d) for d, _ in levels]
        split = m - 1 if split is None else split
        isl, bisl = self.island(density), self.island(density * back_density)
        zF, zB = levels[0][1], levels[-1][1]
        rings, ends = [], []
        for a, b, r, *more in holes:
            dim = more[0] if more else 0.
            circ = lambda q: [(a + q * math.cos(-TAU * i / n), b + q * math.sin(-TAU * i / n)) for i in range(n)]
            prof = [(r + 1.3 * dim, zF), (r, zF - dim), (r, zB - dim), (r + 1.3 * dim, zB)] if dim else [(r, zF), (r, zB)]
            rings.append([(circ(q), h) for q, h in prof])
            ends.append((circ(prof[0][0]), circ(prof[-1][0])))
        for side, row, z, i_, sl, kd in ((0, rows[0], zF, isl, None, kind), (1, rows[-1], zB, bisl, back_slot, 1.)):
            if not side and not top:
                self.hidden([at(q, z) for q in row])
                continue
            if side and not back:
                self.hidden([at(q, z) for q in row][::-1])
                continue
            if not holes:
                self.face([at(q, z) for q in row], row, i_, [(*q, z) for q in row], kd, slot=sl)
                continue
            loops = [row] + [e[side] for e in ends]
            allp = [q for lp in loops for q in lp]
            for tri in geometry.tessellate_polygon([[Vector((*q, 0)) for q in lp] for lp in loops]):
                f = [allp[i] for i in tri]
                self.face([at(q, z) for q in f], f, i_, [(*q, z) for q in f], kd, slot=sl)
        acc = [0.]
        for a, b in zip(levels, levels[1:]):
            acc.append(acc[-1] + math.hypot(a[0] - b[0], a[1] - b[1]))
        for k in range(m - 1):
            front = k < split
            base = levels[0][0] if front else levels[-1][0]
            fa, fb = [off(base + (q if front else acc[-1] - q)) for q in (acc[k], acc[k + 1])]
            for i in range(N):
                j = (i + 1) % N
                self.face([at(rows[k][i], levels[k][1]), at(rows[k][j], levels[k][1]), at(rows[k + 1][j], levels[k + 1][1]), at(rows[k + 1][i], levels[k + 1][1])],
                          [fa[i], fa[j], fb[j], fb[i]], isl if front else bisl,
                          [(*rows[k][i], levels[k][1]), (*rows[k][j], levels[k][1]), (*rows[k + 1][j], levels[k + 1][1]), (*rows[k + 1][i], levels[k + 1][1])],
                          2. if front else 1., slot=None if front else back_slot)
        for prof in rings:
            r0 = max(math.dist(prof[0][0][0], prof[0][0][1]), .001)
            hi = self.island(density * .7)
            t = 0.
            for (ca, ha), (cb, hb) in zip(prof, prof[1:]):
                dt = max(abs(ha - hb), math.dist(ca[0], cb[0]))
                for i in range(n):
                    j = (i + 1) % n
                    self.face([at(ca[i], ha), at(ca[j], ha), at(cb[j], hb), at(cb[i], hb)],
                              [(i * r0, t), ((i + 1) * r0, t), ((i + 1) * r0, t + dt), (i * r0, t + dt)], hi, kind=2., group=g)
                t += dt

    def plate(self, outline, o, u, v, t, c=.0012, **kw):
        """Flat plate, its front at o, broken edges."""
        self.stack(outline, o, u, v, [(-c, 0), (0, -c), (0, -t)] if c else [(0, 0), (0, -t)], **kw)

    def brick(self, c, u, v, a, b, h, ch=.004, r=0., slot=None, back=False, seg=2, **kw):
        """Box standing on c: 2a along u, 2b along v, h high along u x v; top edges chamfered, corners rounded by r."""
        w = unit(u).cross(unit(v))
        self.stack(rect(a, b, r, seg), Vector(c) + w * h, u, v, [(-ch, 0), (0, -ch), (0, -h)], slot=slot, back=back, **kw)

    def sheet(self, pts, out, along, t=.0025, flange=.016, bend=.005, corner=.02, slot='Panel', back_slot='PanelIn', bolts=.0, inset=.014,
              head=.0062, holes=(), lift=0., density=1., back_density=.45, kind=0., back=True, skip=(), n=10):
        """Panel through corner points (h, y, z), its front facing `out`, edges bent back by `flange`. along is the direction
        of its first axis. bolts: spacing of the hex heads round the edge. Returns (origin, u, v, normal)."""
        pts = [Vector(p) for p in pts]
        o = sum(pts, Vector()) / len(pts)
        nrm = sum(((pts[i] - o).cross(pts[(i + 1) % len(pts)] - o) for i in range(len(pts))), Vector()).normalized()
        if nrm.dot(Vector(out)) < 0:
            nrm, pts = -nrm, pts[::-1]
        u = Vector(along)
        u = (u - nrm * u.dot(nrm)).normalized()
        v = nrm.cross(u)
        o = o + nrm * lift
        flat = [((p - o).dot(u), (p - o).dot(v)) for p in pts]
        ol = soft(flat, corner)
        if flange:
            lv = [(-bend, 0), (-bend * .3, -bend * .3), (0, -bend), (0, -flange), (-t, -flange), (-t - .001, -t - .001), (-t - .0025, -t)]
            self.stack(ol, o, u, v, lv, split=4, slot=slot, back_slot=back_slot, holes=holes, density=density, back_density=back_density, kind=kind, back=back, n=n)
        else:
            self.plate(ol, o, u, v, t, slot=slot, back_slot=back_slot, holes=holes, density=density, back_density=back_density, kind=kind, back=back, n=n)
        if bolts:
            ring = offset(flat, -inset) if _ccw(flat) else offset(flat[::-1], -inset)
            for i, (a, b) in enumerate(zip(ring, ring[1:] + ring[:1])):
                if i in skip:
                    continue
                L = math.dist(a, b)
                k = max(1, round(L / bolts))
                for q in range(k):
                    f = q / k
                    self.hex(o + u * (a[0] + (b[0] - a[0]) * f) + v * (a[1] + (b[1] - a[1]) * f), nrm, head)
        return o, u, v, nrm

    # -- turned and small --------------------------------------------------------------------------------------------------
    def turned(self, prof, c, axis, n=16, slot=None, closed=False, density=1., phase=0.):
        """Turned solid of (radius, along[, surface from here on]) points; '-' marks a stretch nobody sees. closed: a ring."""
        g = self.new(slot)
        c, d = Vector(c), unit(axis)
        u, w = geo.basis(d)
        if not closed:
            prof = ([(0, prof[0][1], *prof[0][2:])] if prof[0][0] > 0 else []) + list(prof) + ([(0, prof[-1][1])] if prof[-1][0] > 0 else [])
        e = [u * math.cos(phase + TAU * i / n) + w * math.sin(phase + TAU * i / n) for i in range(n + 1)]
        e[-1] = e[0]
        m, now = len(prof), self.slot
        strip = None
        for k in range(m if closed else m - 1):
            p, q = prof[k], prof[(k + 1) % m]
            now = p[2] if len(p) > 2 else now
            dr, dx = abs(p[0] - q[0]), abs(p[1] - q[1])
            if now == '-':
                strip = None
                for i in range(n):
                    self.hidden([c + d * a[1] + e[ii] * a[0] for a, ii in ((p, i), (p, i + 1), (q, i + 1), (q, i))])
                continue
            disc = dr > dx * 1.2
            if disc or strip is None:
                isl, y = self.island(density), 0.
                strip = None if disc else (isl, max(p[0], q[0]))
            rr = max(p[0], q[0]) if disc else strip[1]
            L = math.hypot(dr, dx)
            for i in range(n):
                if disc:
                    uv = [(a[0] * math.cos(TAU * ii / n), a[0] * math.sin(TAU * ii / n)) for a, ii in ((p, i), (p, i + 1), (q, i + 1), (q, i))]
                else:
                    uv = [(TAU * ii / n * rr, y + yy) for yy, ii in ((0, i), (0, i + 1), (L, i + 1), (L, i))]
                self.face([c + d * a[1] + e[ii] * a[0] for a, ii in ((p, i), (p, i + 1), (q, i + 1), (q, i))], uv, isl,
                          [(a[1], TAU * ii / n * rr, a[0]) for a, ii in ((p, i), (p, i + 1), (q, i + 1), (q, i))], slot=now)
            y = 0. if disc else y + L

    def hex(self, p, axis, r=.0062, h=None, slot='Bolt', chamfer=False):
        self.new(slot)
        self.hexhead(tuple(p), tuple(axis), r, h, chamfer=chamfer, density=1.2)
        self.nhex += 1

    def clip(self, c, d, r, up, head=.0055):
        """P-clip: a rubber lined band round a hose, its bolt on the 'up' side."""
        d = unit(d)
        up = (Vector(up) - d * Vector(up).dot(d)).normalized()
        self.turned([(r - .001, -.006), (r + .003, -.006), (r + .003, .006), (r - .001, .006, '-')], c, d, 6, 'Black', closed=True)
        self.hex(Vector(c) + up * (r + .002), up, head)

    def cable(self, pts, r, slot='HV', n=8, clips=(), up=X, R=None):
        """Cable or hose along points, with clips at shares of its length."""
        path = arcs(pts, R or r * 6, 30.)
        self.pipe(path, r, n, slot)
        L = [0.]
        for a, b in zip(path, path[1:]):
            L.append(L[-1] + (b - a).length)
        for f in clips:
            s = f * L[-1]
            i = next(k for k in range(1, len(L)) if L[k] >= s - 1e-9)
            t = (s - L[i - 1]) / max(L[i] - L[i - 1], 1e-9)
            self.clip(path[i - 1].lerp(path[i], t), path[i] - path[i - 1], r, up)

    # -- mesh ------------------------------------------------------------------------------------------------------------
    def mesh(self, slots, size):
        drawn = [f for f in self.f if f[5][1] != 9.]
        area = {}
        for f in drawn:
            uvs = [Vector(q) for q in f[3]]
            q = abs(geometry.area_tri(*uvs[:3])) if len(uvs) == 3 else abs(sum(a.x * b.y - b.x * a.y for a, b in zip(uvs, uvs[1:] + uvs[:1]))) / 2
            k = f[1] + ('-back' if f[5][1] == 1. else '')
            area[k] = area.get(k, 0) + q * self.islands[f[2]] ** 2
        print('BUILT atlas share', {k: round(v / sum(area.values()), 3) for k, v in sorted(area.items(), key=lambda q: -q[1])}, round(sum(area.values()), 1), 'm2')
        gone = [f for f in self.f if f[5][1] == 9.]
        self.f = drawn
        (uvs,), scale, filled = baja_kit.pack([self], pad=4. / 4096, border=4. / 4096)
        self.f = drawn + gone
        bm = bmesh.new()
        vs = [bm.verts.new(p) for p in self.v]
        uv = bm.loops.layers.uv.new('UVMap')
        loc = bm.loops.layers.float_vector.new('loc')
        meta = bm.loops.layers.float_vector.new('meta')
        made, bad = [], 0
        for i, f in enumerate(self.f):
            try:
                face = bm.faces.new([vs[k] for k in f[0]])
            except ValueError:
                bad += 1
                continue
            face.material_index = slots.index(f[1]) if i < len(drawn) else 0
            made.append((face, f[6], i >= len(drawn)))
            for lp, q, lc in zip(face.loops, uvs[i] if i < len(drawn) else [(0, 0)] * len(f[0]), f[4]):
                lp[uv].uv, lp[loc], lp[meta] = q, lc, f[5]
        opened = sum(1 for e in bm.edges if len(e.link_faces) != 2)
        spots = {}
        for e in bm.edges:
            if len(e.link_faces) != 2:
                q = geo.TO_PART @ ((e.verts[0].co + e.verts[1].co) / 2)
                k = (round(q.x + H0, 1), round(q.y, 1), round(q.z, 1))
                spots[k] = spots.get(k, 0) + 1
        print('BUILT open edges near', spots)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        geo.smooth_by_angle(bm, 38.)
        gid = {f: g for f, g, _ in made}
        for e in bm.edges:
            gs = {gid.get(f, 0) for f in e.link_faces}
            if len(gs) == 1 and gs != {0}:
                e.smooth = True
        bmesh.ops.delete(bm, geom=[f for f, _, h in made if h], context='FACES')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        print(f'BUILT {NAME}: {opened} open edges and {bad} double faces before {sum(len(f[0]) - 2 for f in gone)} hidden triangles were left out; '
              f'atlas {filled:.0%} full, {scale * size / 100:.1f} px/cm at {size}', flush=True)
        return bm


def _ccw(p):
    return sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(p, list(p[1:]) + [p[0]])) > 0


# -- the truck --------------------------------------------------------------------------------------------------------------
AX = 1.90                                                      # half the wheelbase
RAIL_Y, LOW, MID, TOP = .272, .628, 1.04, 1.53                 # inner rails, at the corners' three bolting beams
SILL, WAIST_Y, WAIST = .90, .985, 1.20                         # cabin: outer lower rail, waist rail
HOOP, ROOF, HEAD, COWL, COWL_Z, HEAD_Z = -.62, 2.090, 2.068, 1.40, .92, .36
FOLD = [(-.013, 0), (-.008, 0), (-.0040, -.0011), (-.0011, -.0040), (0, -.008)]     # a sheet's edge bent down round 8 mm
FLOOR, TRAY = .660, .800                                        # the deck on the lower rails; the trays, level with the lips' tops


class Body(Rig):
    def build(self):
        self.count = {}
        for f in (self.space_frame, self.corner_mounts, self.bumpers, self.lips, self.side_lips, self.lamp_tabs, self.gussets, self.floor, self.trays,
                  self.skids, self.seat_mounts, self.controls):
            n = self.drawn()
            f()
            self.count[f.__name__] = self.drawn() - n
        n = self.drawn()
        self.frame()
        self.count['frame'] = self.drawn() - n
        return self

    def drawn(self):
        return sum(len(f[0]) - 2 for f in self.f if f[5][1] != 9.)

    # -- structure -----------------------------------------------------------------------------------------------------------
    def space_frame(self):
        t, both, N = self.tube, self.both, None
        both(P(.775, .25, 2.735), P(LOW, RAIL_Y, 2.30), P(LOW, RAIL_Y, -2.30), P(.775, .25, -2.735), r=MAIN, ends=(N, N))   # nose to tail, into the lips
        both(P(LOW, RAIL_Y, 1.50), P(LOW, SILL, .98), P(LOW, SILL, -.98), P(LOW, RAIL_Y, -1.50), r=MAIN)
        both(P(MID, RAIL_Y, 2.16), P(MID, RAIL_Y, 1.51), P(WAIST, WAIST_Y, .98), P(WAIST, WAIST_Y, -.96), P(MID, RAIL_Y, -1.51), P(MID, RAIL_Y, -2.16),
             r=MAIN, ends=(N, N))
        # Roof rail, windscreen post and front door post in one tube; the strut from the tower lands at its cowl bend.
        both(P(ROOF, .74, HOOP), P(HEAD, .725, HEAD_Z), P(COWL, .965, COWL_Z), P(LOW, SILL, .955), r=MAIN)
        t(P(LOW, SILL, HOOP), P(WAIST, WAIST_Y, HOOP), P(ROOF, .766, HOOP), P(ROOF, -.766, HOOP), P(WAIST, -WAIST_Y, HOOP), P(LOW, -SILL, HOOP), r=MAIN, clr=4)
        nose = lambda e: (P(1.10, .245, e * 2.52), P(.80, .24, e * 2.66))
        both(P(COWL, .955, COWL_Z), P(TOP, RAIL_Y, 1.550), P(TOP, RAIL_Y, 2.21), *nose(1), r=MAIN, ends=('t', X))
        both(P(ROOF - .01, .735, HOOP), P(TOP, RAIL_Y, -1.565), P(TOP, RAIL_Y, -2.21), *nose(-1), r=MAIN, ends=('t', X))
        t(P(HEAD, -.72, HEAD_Z), P(HEAD, .72, HEAD_Z), r=MAIN)                 # header
        t(P(COWL, -.96, COWL_Z), P(COWL, .96, COWL_Z), r=MAIN)                   # cowl bar
        # Tower loads into the cage: straight struts from the shock mounts to the corners of the cabin.
        both(P(TOP, RAIL_Y, 1.555), P(WAIST, WAIST_Y, .97))
        both(P(LOW, RAIL_Y, 1.58), P(WAIST - .02, WAIST_Y, .975))
        both(P(TOP, RAIL_Y, -1.555), P(WAIST, WAIST_Y, -.68))
        both(P(LOW, RAIL_Y, -1.58), P(WAIST - .02, WAIST_Y, -.955))
        both(P(LOW, SILL, -.955), P(WAIST, WAIST_Y, -.955))
        for g in (-1, 1):                                                        # plan bracing, front over the open bay, rear over the deck
            t(P(COWL, g * .02, COWL_Z), P(TOP, g * RAIL_Y, 1.655))
            t(P(ROOF, g * .02, HOOP), P(TOP, g * RAIL_Y, -1.655))
        both(P(LOW, SILL, -.58), P(WAIST, WAIST_Y, .10))                         # side impact bars
        both(P(LOW, SILL, .90), P(WAIST, WAIST_Y, .17))
        t(P(1.38, -.93, HOOP), P(1.38, .93, HOOP))                               # harness bar
        t(P(ROOF, .66, HOOP), P(1.38, -.90, HOOP))
        t(P(ROOF, .69, HOOP), P(HEAD, -.69, HEAD_Z))                             # roof X
        t(P(ROOF, -.69, HOOP), P(HEAD, .69, HEAD_Z))
        # Shock towers. The cabin side of each is braced; the outer side is a portal of the two box posts, so that the bay between
        # and ahead of the towers stays open from above.
        for e in (-1, 1):
            z0, z1 = e * (AX - .25), e * (AX + .25)
            for z in (z0, z1):
                t(P(TOP, -RAIL_Y, z), P(TOP, RAIL_Y, z))
                t(P(LOW, -RAIL_Y, z), P(LOW, RAIL_Y, z), n=6, ends=(N, N), dense=.4)
                t(P(TRAY - .033, -.2565, z), P(TRAY - .033, .2565, z), n=6, ends=(Y, Y * -1), dense=.6)   # carries the tray
            t(P(MID, -RAIL_Y, z0), P(MID, RAIL_Y, z0))
            t(P(MID, -RAIL_Y, z0), P(TOP, RAIL_Y, z0))
            both(P(LOW, RAIL_Y, z0), P(MID, RAIL_Y, z1))
            both(P(MID, RAIL_Y, z1), P(TOP, RAIL_Y, z0))
            both(P(MID, .275, e * 2.160), P(1.09, .245, e * 2.51), ends=(N, 't'))      # nose frame, let into the box post
            t(P(1.10, -.245, e * 2.52), P(1.10, .245, e * 2.52))

    def corner_mounts(self):
        """Welded box posts and bolting plates; the outer face stands on Y 0.30 and takes the corner's three beams."""
        for e in (-1, 1):
            for g in (-1, 1):
                for z in (-.25, .25):
                    c = lambda h: P(h, g * .2785, e * AX + z)
                    pr = soft([(-.0215, -.031), (.0215, -.031), (.0215, .031), (-.0215, .031)], .006, 1)
                    self.skin([[c(h) + Y * a * g + Z * b for a, b in pr] for h in (.598, 1.602)], 'Frame', caps=(False, True), smooth=False)
                for h, hh in ((.6225, .0425), (MID, .048), (TOP, .066)):
                    o = P(h, g * .30, e * AX)
                    self.plate(rect(.219, hh), o, Z * g, X, .012, c=0, slot='Frame', back_density=.6)
                    for z in (-.175, -.065, .065, .175) if h > .7 else ():       # through bolts of the corner: nuts inside the rail
                        self.hex(P(h, g * (RAIL_Y - MAIN), e * AX + z), Y * -g, .0135, .015)
                    for s in (-1, 1):
                        z = e * AX + s * .2195
                        self.bead([P(h - hh + .004, g * .2885, z), P(h + hh - .004, g * .2885, z)], P(0, -g, -s), .004)
                # side plates carry the tower load past the bends of the rails
                for z, s in ((-.25, -1), (.25, 1)):
                    for h, d in ((TOP - .02, -1), (LOW + .02, 1)):
                        a = P(h, g * .262, e * AX + z + s * .030)
                        short = d < 0 and s == e                               # there the rail already bends down to the nose
                        self.plate([(0, 0), (-.12, 0), (-.075, .055), (-.022, .055)] if short else [(0, 0), (d * .12, 0), (d * .02, .11), (0, .11)], a + Y * g * .003, X, Z * s, .006, c=0, slot='Frame', back_density=.8,
                                   holes=() if short else [(d * .038, .036, .017)], n=12)

    def bumpers(self):
        for e in (-1, 1):
            self.tube(P(LOW, RAIL_Y, e * 2.24), P(.90, .58, e * 2.60), P(.90, .47, e * 2.745), P(.90, -.47, e * 2.745), P(.90, -.58, e * 2.60),
                      P(LOW, -RAIL_Y, e * 2.24), r=MAIN, clr=4.5)
            top = 1.255 if e > 0 else 1.12
            self.tube(P(.90, .32, e * 2.745), P(top, .285, e * 2.685), P(top, -.285, e * 2.685), P(.90, -.32, e * 2.745), clr=5)
            self.both(P(top, .235, e * 2.685), P(top - .10, .245, e * 2.50) if e > 0 else P(1.08, .245, e * 2.53))
            self.both(P(.90, .235, e * 2.745), P(.90, .243, e * 2.61))
            for g in (-1, 1):                                                    # recovery points on the bar
                self.plate(soft([(-.03, -.035), (.055, -.035), (.055, .035), (-.03, .035)], (.0, .030, .030, .0), 2),
                           P(.925, g * .435 + .006, e * 2.742), X, Z, .012, slot='Red', holes=[(.022, 0, .0145)], back_density=1., n=8, c=0)

    def lips(self):
        """A welded box beam, 1.00 x 0.05, whose outer edge copies the edge of the game's flat panels."""
        hc, zo, L, c, half = .775, 2.80, .50, .007, .025
        for e in (-1, 1):
            pr = [(hc - half, 2.625), (hc - half, zo - c), (hc - half + c, zo), (hc + half - c, zo), (hc + half, zo - c), (hc + half, 2.625)]
            ends = ((-L, .004), (-L + .004, 0.), (L - .004, 0.), (L, .004))
            self.skin([[P(h + (d if h < hc else -d), y, e * (z - d)) for h, z in pr] for y, d in ends], 'Frame', caps=(True, True), smooth=False)
            for g in (-1, 1):
                self.tube(P(hc, g * .43, e * 2.72), P(LOW + .01, g * RAIL_Y, e * 2.22), ends=(None, 't'))
                for y in (.37, .14):                                             # gussets from the lip up to the bumper bar
                    a = P(hc + half, g * y + .004, e * 2.742)
                    self.plate([(0, -.075), (0, .018), (.070, .020), (.090, .008), (.090, -.018)], a, X, Z * e, .008, c=0, slot='Frame', back_density=1.)
                    for s in (-1, 1):
                        self.bead([a + Z * e * -.068 + Y * s * .0045 * 1.2 - Y * .004, a + Z * e * .014 + Y * s * .0054 - Y * .004], X + Y * s, .004)
                for y in (.06, .28, .46):                                        # clamp bolts for a panel's bracket, back from the edge
                    self.hex(P(hc + half, g * y, e * 2.665), X, .0105)

    def side_lips(self):
        """The same box beam along each sill, 2.00 long and level with the deck, so that panels carry the deck on at the sides."""
        hc, yo, L, c, half = FLOOR - .025, 1.00, 1.00, .007, .025
        for g in (-1, 1):
            pr = [(hc - half, SILL - .010), (hc - half, yo - c), (hc - half + c, yo), (hc + half - c, yo), (hc + half, yo - c), (hc + half, SILL - .010)]
            ends = ((-L, .004), (-L + .004, 0.), (L - .004, 0.), (L, .004))
            self.skin([[P(h + (d if h < hc else -d), g * (y - d), z) for h, y in pr] for z, d in ends], 'Frame', caps=(True, True), smooth=False)
            for z in (-.75, -.25, .25, .75):                                     # clamp bolts for a panel's bracket, back from the edge
                self.hex(P(hc + half, g * .962, z), X, .0105)

    def lamp_tabs(self):
        """A flat tab for each lamp's foot; the lamps are parts of their own."""
        for q in CONF['lamps']:
            h, y, z = q['at']
            big = q['size'] == 'large'
            self.plate(rect(.04, .04, .008, 1), P(h, y, z), Y, Z, .006, c=0, slot='Frame', back_density=.9)
            zt = HEAD_Z + .016 if big else 2.59
            ht = HEAD if big else .957
            for s in (-1, 1):
                a = P(h - .006, y + s * .026 + .002, z)
                self.plate([(-.0, -.036), (-.0, .036), (-.012, .036), (-(h - ht) - .012, (zt - z) + .012), (-(h - ht), (zt - z) - .004)] if big else
                           [(0, -.036), (0, .034), (-.010, .034), (-.024, (zt - z) + .010), (-.024, (zt - z) - .010)], a, X, Z, .004, c=0, slot='Frame', back_density=1.)
        self.tube(P(.957, -.243, 2.59), P(.957, .243, 2.59))

    def gussets(self):
        """Flat gussets with one hole in the corners of the cage."""
        def tri(c, a, b, out, la=.115, lb=.115, r=.020, t=.005):
            c, a, b = Vector(c), unit(a), unit(b)
            n = a.cross(b).normalized()
            if n.dot(Vector(out)) < 0:
                a, b, la, lb, n = b, a, lb, la, -n
            b2 = n.cross(a).normalized()
            q = lambda p: (p.dot(a), p.dot(b2))
            ol = [q(a * .012 + b * .012), q(a * la + b * .012), q(a * la + b * .035), q(b * lb + a * .035), q(b * lb + a * .012)]
            m = q((a * la + b * lb) * .30 + (a + b) * .012)
            self.plate(ol, c + n * t / 2, a, b2, t, c=0, slot='Frame', holes=[(*m, r)] if r else (), back_density=.9, n=12)
        for g in (-1, 1):
            tri(P(ROOF - .008, g * .735, HOOP), Y * -g, P(WAIST - ROOF, g * (WAIST_Y - .74), 0), Z * -1)
            tri(P(ROOF - .004, g * .738, HOOP), Z, P(WAIST - ROOF, g * (WAIST_Y - .74), 0), Y * g)
            tri(P(HEAD - .005, g * .722, HEAD_Z), Y * -g, P(COWL - HEAD, g * .24, COWL_Z - HEAD_Z), Z)
            tri(P(COWL - .006, g * .962, COWL_Z), Y * -g, P(-1, -g * .08, .04), Z)
            for e in (-1, 1):                                                     # knees of the towers' open side
                tri(P(TOP, g * RAIL_Y, e * (AX + .25)), Y * -g, X * -1, Z * e, .115, .115)
            for h, d in ((WAIST, 1), (WAIST, -1)):                                 # beads where the waist rail runs through the hoop
                p = P(WAIST, g * WAIST_Y, HOOP)
                self.saddle(p, Z * d, MAIN, p, P(1, -g * .06, 0).normalized(), MAIN)

    # -- decks, skids ------------------------------------------------------------------------------------------------------------
    def bolted(self, ring, o, step, r):
        """Hex heads along a closed ring of (y, z) points on a level face at height o."""
        for a, b in zip(ring, ring[1:] + ring[:1]):
            k = max(1, round(math.dist(a, b) / step))
            for q in range(k):
                self.hex(P(o, a[0] + (b[0] - a[0]) * q / k, a[1] + (b[1] - a[1]) * q / k), X, r)

    def floor(self):
        """One level from tower to tower, in two sheets on the lower rails: nothing stands up from it but the seat frames."""
        for z0, e in ((-.341, -1), (-.339, 1)):
            q = [(.885, z0), (.885, e * .985), (.2465, e * 1.497), (.2465, e * 1.615)]
            ol = q + [(-y, z) for y, z in q[::-1]]
            self.stack(ol, P(FLOOR, 0, 0), Y, Z, [(0, 0), (0, -.004)], slot='Alu', back=False, kind=10.)
            i = -e * .016
            q = [(.869, z0 - i), (.869, e * .985 + i * .5), (.2305, e * 1.497 + i * .5), (.2305, e * 1.615 + i)]
            self.bolted(q + [(-y, z) for y, z in q[::-1]], FLOOR, .42, .0075)

    def trays(self):
        """Level pans of folded sheet between and ahead of the shock towers, flush with the top of the panel lip. The beads and
        mounting holes are pressed in, not out, and live in the texture: the top is one flat face."""
        for e in (-1, 1):
            zc, b = e * (1.632 + 2.617) / 2, (2.617 - 1.632) / 2
            self.stack(rect(.2455, b, .024, 2), P(TRAY, 0, zc), Y, Z, FOLD + [(0, -.028)], slot='Panel', back=False, density=1.7, kind=20. if e > 0 else 22.)
            for y in (-.215, .215):
                for z in (AX - .25, AX + .25, 2.597):
                    self.hex(P(TRAY, y, e * z), X, .0075)

    def skids(self):
        s = self
        lo = LOW - MAIN - .001
        ol = [(-.245, 1.62), (-.245, 1.50), (-.89, .985), (-.89, -.985), (-.245, -1.50), (-.245, -1.62), (.245, -1.62), (.245, -1.50), (.89, -.985), (.89, .985), (.245, 1.50), (.245, 1.62)]
        s.stack(ol, P(lo - .006, 0, 0), Y * -1, Z, [(0, 0), (0, -.006)], slot='Skid', density=.42, back=False)
        for g in (-1, 1):
            for z in (-.80, 0., .80):
                s.hex(P(lo - .006, g * .862, z), X * -1, .010, .006)
        for e in (-1, 1):
            q = [(P(lo, 0, e * 1.60), .285), (P(lo, 0, e * 2.27), .285), (P(.7376 - MAIN - .001, 0, e * 2.622), .265)]
            for (a, wa), (b, wb) in zip(q, q[1:]):
                n = (b - a).cross(Y).normalized()
                n = n if n.x < 0 else -n
                u, L = (b - a).normalized(), (b - a).length
                k = 1 if u.cross(Y).dot(n) > 0 else -1
                s.stack([(0, -wa), (L, -wb), (L, wb), (0, wa)], a + n * .006, u, Y * k, [(0, 0), (0, -.006)], slot='Skid', density=.6, back_density=.6)

    # -- seats, controls -------------------------------------------------------------------------------------------------------------
    def seat_mounts(self):
        """Two bent tubes a seat, welded to the deck, with a pad under each of the seat's four feet."""
        h, y, z = (CONF['seats'][k] for k in 'hyz')
        for dz in (-.15, .21):
            for g in (-1, 1):
                self.tube(P(FLOOR, g * (y - .25), z + dz), P(h - .0225, g * (y - .25), z + dz), P(h - .0225, g * (y + .25), z + dz), P(FLOOR, g * (y + .25), z + dz),
                          ends=(X, X), clr=3.)
                for dy in (-.18, .18):
                    self.plate(rect(.048, .046), P(h, g * y + dy, z + dz), Y, Z, .006, c=0, slot='Frame', back_density=.8)
        for g in (-1, 1):
            self.tube(P(h - .05, g * (y + .25), z - .15), P(FLOOR + .03, g * (y + .25), z + .21), r=SMALL)

    def controls(self):
        """Steer by wire: wheel on a plain column, one display, both on a slim tube between the waist rails; a foot rest each."""
        s, y = self, CONF['seats']['y']
        zt = .50
        s.tube(P(WAIST, -WAIST_Y, zt), P(WAIST, WAIST_Y, zt))
        d = P(.36, 0, -.93).normalized()                                          # out of the wheel, towards the driver
        hub = P(1.108, y, .268)
        e1 = Y
        e2 = d.cross(e1).normalized()
        R, r, n = .088, .0125, 18
        s.skin([[hub + (e1 * math.cos(TAU * i / n) + e2 * math.sin(TAU * i / n)) * (R + r * math.cos(TAU * k / 6)) + d * r * math.sin(TAU * k / 6) for k in range(6)] for i in range(n)],
               'Grip', closed=True)
        for a in (90, 210, 330) if e2.x < 0 else (270, 150, 30):
            q = e1 * math.cos(math.radians(a)) + e2 * math.sin(math.radians(a))
            f = d.cross(q)
            s.stack([(.020, -.015), (R - .004, -.009), (R - .004, .009), (.020, .015)], hub - d * .010, q, f, [(0, 0), (0, -.004)], slot='Machined', back_density=1.)
        s.turned([(.030, -.030, 'Machined'), (.030, -.012), (.034, -.012, 'Black'), (.034, .002), (.028, .006)], hub, d, 12)
        col = hub - d * .30
        s.pipe([hub - d * .03, col], .0125, 8, 'Steel')
        s.turned([(.026, -.05, 'Black'), (.026, .055), (.018, .062)], col + d * .03, d, 10)
        for dy in (-.030, .030):                                                  # the column hangs from the cross tube
            s.plate([(WAIST + .010, zt - .020), (WAIST + .010, zt + .020), (col.x - .014, col.z + .006), (col.x + .012, col.z - .066)], P(0, y + dy + .002, 0), X, Z, .004, c=0,
                    slot='Frame', back_density=1.)
        # display, turned to the driver
        out, up = P(.28, 0, -.96).normalized(), P(.96, 0, .28).normalized()
        c = P(WAIST + .092, y - .27, zt - .012)
        s.brick(c, Y, up, .096, .058, .028, .003, slot='Black', back=True)
        s.plate(rect(.086, .049), c + out * .0288, Y, up, .0008, c=0, slot='Screen', density=2.4, back=False, kind=12.)
        for dy in (-.05, .05):
            s.plate([(WAIST, zt - .016), (WAIST, zt + .016), (WAIST + .075, zt + .014), (WAIST + .075, zt - .014)], P(0, c.y + dy + .002, 0), X, Z, .004, c=0, slot='Frame', back_density=1.)
        # foot rests: a sloping plate on two cheeks
        for g in (-1, 1):
            a, b = P(.80, g * y, .275), P(.945, g * y, .405)
            u = (b - a).normalized()
            nrm = P(.13, 0, -.145).normalized()
            k = 1 if Y.cross(u).dot(nrm) > 0 else -1
            s.stack(rect(.150, .100), (a + b) / 2, Y * k, u, [(0, 0), (0, -.004)], slot='Alu', back_density=.6)
            for dy in (-.110, .110):
                s.plate([(FLOOR, .300), (.797, .281), (.940, .409), (FLOOR, .440)], P(0, g * y + dy + .002, 0), X, Z, .004, c=0, slot='Frame', back_density=1.)


# -- stages --------------------------------------------------------------------------------------------------------------------
_load = spec.load


def overlay():
    data = _load()
    data['parts'] = {NAME: dict(PART, name=NAME, side=1, hulls=[], connectors={})}
    data['sets'] = CONF['sets']
    return data


def model(a):
    from wheels import Slots
    bpy.ops.wm.read_factory_settings(use_empty=True)
    coll = geo.collection(NAME)
    rig = Body().build()
    print('BUILT triangles', rig.count)
    if rig.loose:
        print('LOOSE tube ends (point, distance to the nearest tube):', rig.loose)
    by = {}
    for f in rig.f:
        if f[5][1] != 9.:
            by[f[1]] = by.get(f[1], 0) + len(f[0]) - 2
    slots = Slots(NAME, list(SURFACES))
    for s, m in zip(SURFACES, slots.mats):
        geo.material(m.name, geo.srgb_to_linear(PREVIEW[s]), .5, .25 if s in ('Machined', 'Bolt', 'Alu', 'Skid', 'Steel') else 0.)
    obj = geo.to_object(spec.mesh_name(NAME, 'Body'), rig.mesh(list(SURFACES), CONF['sets'][NAME]['size']), (0, 0, 0), coll)
    for m in slots.mats:
        obj.data.materials.append(m)
    obj.data.calc_loop_triangles()
    print(f'BUILT {NAME}: {len(obj.data.loop_triangles)} triangles of {PART["budget"]}, {rig.nhex} hex heads, {len(rig.tubes)} tubes,', dict(sorted(by.items(), key=lambda q: -q[1])), flush=True)
    import surfaces_baja_body_earth as own
    own.images()
    bpy.ops.wm.save_as_mainfile(filepath=str(a.work / f'{NAME}.blend'), compress=True)


def fetch(path, names, coll, prefix=''):
    """Objects of another file by name test, joined world positions kept."""
    with bpy.data.libraries.load(str(path)) as (src, dst):
        dst.objects = [o for o in src.objects if names(o)]
    out = []
    for o in dst.objects:
        if o.type == 'MESH':
            coll.objects.link(o)
            out.append(o)
    return out


class Scene:
    """The truck round the body: seats, kittens, core, lamp dummies, a game panel on the front lip, corners and wheels."""

    def __init__(self, a, kept=False):
        import baja_trucks as bt
        self.a, self.bt = a, bt
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.groups = {}
        coll = lambda n: geo.collection(n)
        up = Matrix.Translation(geo.P((H0, 0, 0)))
        path = (spec.ART if kept else a.work) / f'{NAME}.blend'
        with bpy.data.libraries.load(str(path)) as (src, dst):
            dst.objects = [spec.mesh_name(NAME, 'Body')]
        self.body = dst.objects[0]
        coll('body').objects.link(self.body)
        self.body.matrix_world = up
        self.groups['body'] = [self.body]
        q = CONF['seats']
        seat = bt.grab(a.work / 'SeatBucket.blend', 'SeatBucket', coll('src'))
        core = bt.grab(a.work / 'CoreM.blend', 'CoreM', coll('src'))
        lo = min(v.co.z for v in seat.data.vertices)
        kit = fetch(a.ref / 'kitten_part.blend', lambda n: n.startswith('Kitten_'), coll('src'))
        for i, (n, c, r, m) in enumerate((('Helmet', (.60, .60, .58), .4, 0.), ('Suit', (.42, .20, .06), .7, 0.), ('Face', (.25, .22, .20), .8, 0.), ('Eye', (.02, .03, .03), .3, 0.))):
            geo.material('Kitten' + n, c, r, m)
        seats, kittens, self.helmets = [], [], []
        for g in (-1, 1):
            at = geo.P((q['h'], g * q['y'], q['z']))
            o = bpy.data.objects.new('Seat', seat.data)
            o.matrix_world = Matrix.Translation(at - Vector((0, 0, lo)))
            seats.append(o)
            for k in kit:
                o = bpy.data.objects.new(k.name, k.data)
                k.data.materials.clear()
                k.data.materials.append(bpy.data.materials['Kitten' + ('Helmet' if 'Helmet' in k.name else 'Suit' if 'Body' in k.name else 'Eye' if 'Eye_' in k.name else 'Face')])
                o.matrix_world = Matrix.Translation(at) @ geo.TO_PART.inverted() @ k.matrix_basis
                kittens.append(o)
                if 'Helmet' in k.name:
                    self.helmets.append(o)
        self.put('seats', seats)
        self.put('kittens', kittens)
        o = bpy.data.objects.new('CoreM', core.data)
        o.matrix_world = Matrix.Translation(geo.P(CONF['core']['at']))
        self.put('core', [o])
        cell = bt.grab(spec.ART / 'BatteryL.blend', 'BatteryL', coll('src'))
        cells = []
        for q in CONF['batteries']:
            o = bpy.data.objects.new('BatteryL', cell.data)
            o.matrix_world = Matrix.Translation(geo.P(q['at'])) @ Matrix.Rotation(math.radians(q['turnDeg']), 4, 'Z')
            cells.append(o)
        self.put('batteries', cells)
        src = {k: bt.grab(spec.ART / f'{n}.blend', n, coll('src')) for k, n in (('large', 'RallyLampL'), ('small', 'RallyLampS'))}
        lamps = []
        for l in CONF['lamps']:
            o = bpy.data.objects.new('Lamp', src[l['size']].data)
            o.matrix_world = Matrix.Translation(geo.P(l['at']))
            lamps.append(o)
        self.put('lamps', lamps)
        # the game's 1 x 1 m panel, edge to edge with the front lip
        p = fetch(a.ref / 'core_panels.blend', lambda n: 'PanelFA' in n, coll('src'))[0]
        p.data.materials.clear()
        p.data.materials.append(geo.material('GamePanel', (.33, .34, .35), .5, .2))
        e = CONF['panelEdge'][0]['at']
        o = bpy.data.objects.new('GamePanel', p.data)
        o.matrix_world = Matrix.Translation(geo.P((e[0], 0, e[2] + .5))) @ Matrix.Rotation(math.pi / 2, 4, 'X')
        self.put('panel', [o])
        for c in bpy.data.collections['src'].objects:
            c.hide_render = True
        self.src = coll('src')

    def put(self, name, objs):
        c = geo.collection(name)
        for o in objs:
            c.objects.link(o)
        self.groups[name] = objs

    def corners(self):
        import baja_truck_corner as corner
        from baja_truck_kit import T, Kin, load, place, to_object
        bt = self.bt
        self.t = t = load('EarthBajaTruck')
        self.kin = Kin(t)
        self.sub = {n: to_object('Corner_' + n, s, self.src) for n, s in corner.build(t, self.kin).items()}
        self.motor = {n: to_object('Motor_' + n, s, self.src) for n, s in corner.motor(t).items()}
        bt.wear(self.sub, 'CornerEarthBaja')                                     # stage 2 corner and motor in their baked textures
        bt.wear(self.motor, 'MotorEarthBaja')
        self.wheel = bt.grab(self.a.work / 'WheelEarthBaja.blend', 'WheelEarthBaja', self.src)
        M, _ = self.kin.pose(0., 0.)
        out = []
        for pl in bt.PLACES:
            for n, s in list(self.sub.items()) + list(self.motor.items()) + [('Wheel', self.wheel)]:
                o = bpy.data.objects.new(n, s.data)
                o.matrix_world = T @ place(t, *pl) @ self.local(n, M) @ geo.TO_PART @ (s.matrix_basis if n in self.sub else Matrix())
                out.append(o)
        self.put('corners', out)
        for o in self.src.objects:
            o.hide_render = True

    def local(self, n, M):
        if n in self.sub:
            return M[n]
        return M['Upright'] @ Matrix.Translation(self.kin.hub) @ (Matrix.Translation(Y * self.t['motor']['length']) if n == 'Wheel' else Matrix())


def check(a):
    """Every pose against the body, and the crew against the cage."""
    from baja_truck_kit import DEG, place
    sc = Scene(a)
    bt = sc.bt
    sc.corners()
    bpy.context.view_layer.update()
    t, k = sc.t, sc.kin
    body = bt.Piece([sc.body], .012)
    whole = bt.Piece([sc.body] + sc.groups['lamps'], .012)
    lo, hi = body.box
    up, down, st = t['travel'][0], t['travel'][1], t['steerDeg'] * DEG
    print(f'SIZE body h {lo[0]:.3f}..{hi[0]:.3f}, y {lo[1]:.3f}..{hi[1]:.3f}, z {lo[2]:.3f}..{hi[2]:.3f}; with lamps {whole.box[1][0]:.3f} high')
    print(f'GROUND lowest {lo[0]:.3f} at ride height, {lo[0] - up:.3f} at full bump')
    pieces = {n: bt.Piece([o]) for n, o in sc.sub.items() if n != 'Base'}
    pieces['Motor'] = bt.Piece(list(sc.motor.values()))
    pieces['Wheel'] = bt.Piece([sc.wheel], .02)
    worst = {}
    for label, dx in (('ride', 0.), ('bump', up), ('droop', -down)):
        for sl, sa in (('left', -st), ('straight', 0.), ('right', st)):
            M, _ = k.pose(dx, sa)
            for pl in bt.PLACES:
                W = place(t, *pl)
                for n, p in pieces.items():
                    d, at = bt.gap(p, W @ sc.local(n, M), whole, Matrix(), reach=.35 if n == 'Wheel' else .12)
                    if n in ('Coil', 'SpringUpper', 'SpringLower') and at is None:
                        d, at = bt.gap(p, W @ sc.local(n, M), whole, Matrix(), reach=.4)
                    if d < worst.get(n, (9,))[0]:
                        worst[n] = (d, f'{label} {sl} {bt.WHERE[pl]}', at)
    for n, (d, where, at) in sorted(worst.items(), key=lambda q: q[1][0]):
        print(f"CLEAR {n:12} to body {'CLASH' if d < 0 else f'{d * 1000:5.0f} mm'}  {where:28} at " + (', '.join(f'{v:.2f}' for v in at) if at else 'beyond reach'))
    # The corner's base stands on the pads: list where any of it goes into the body.
    from mathutils.bvhtree import BVHTree
    base = bt.Piece([sc.sub['Base']])
    for pl in bt.PLACES:
        W = place(t, *pl)
        q = [W @ Vector(v) for v in base.tri.reshape(-1, 3)]
        tree = BVHTree.FromPolygons(q, [(3 * i, 3 * i + 1, 3 * i + 2) for i in range(len(q) // 3)])
        spots = {}
        for i, _ in tree.overlap(body.tree):
            c = (q[3 * i] + q[3 * i + 1] + q[3 * i + 2]) / 3
            if abs(abs(c.y) - .30) > .003:
                k = tuple(round(v, 2) for v in c)
                spots[k] = spots.get(k, 0) + 1
        print(f'PADS {bt.WHERE[pl]}: corner base enters the body near', dict(sorted(spots.items(), key=lambda s: -s[1])[:14]))
    # What of the body stands outside the pad faces inside a corner's footprint: must be nothing.
    c = body.pts
    m = (abs(abs(c[:, 2]) - AX) < .291) & (abs(c[:, 1]) > .3012) & (c[:, 0] > .56) & (c[:, 0] < 1.62)
    print(f'PADS points of the body outside Y 0.30 in the corner footprints: {int(m.sum())}', c[m][:4].round(3).tolist())
    only = body
    for i, h in enumerate(sc.helmets):
        d, at = bt.gap(bt.Piece([h], .015), Matrix(), only, Matrix(), reach=.4)
        print(f'HELMET {i} to body {d * 1000:.0f} mm at', [round(v, 2) for v in at])
    hs = [bt.Piece([h], .015) for h in sc.helmets]
    print(f'HELMETS apart {bt.gap(hs[0], Matrix(), hs[1], Matrix(), reach=.4)[0] * 1000:.0f} mm')
    n = len(sc.groups['kittens']) // 2
    for i in (0, 1):
        kitten = [o for o in sc.groups['kittens'][i * n:(i + 1) * n] if 'Helmet' not in o.name]
        d, at = bt.gap(bt.Piece(kitten, .015), Matrix(), only, Matrix(), reach=.4)
        print(f'KITTEN {i} body to truck body {d * 1000:.0f} mm at', [round(v, 2) for v in at] if at else None)
    crew = bt.Piece(sc.helmets, .015)
    for o in sc.groups['lamps']:                                                    # the head and its bracket, without the foot that rests on the tab
        p = bt.Piece([o], .008, lambda q, foot=o.matrix_world.translation.z: q[:, 0] > foot + .03)
        near = [bt.gap(p, Matrix(), other, Matrix(), reach=.6) for other in (only, crew)]
        rest = [bt.gap(p, Matrix(), bt.Piece([x], .012), Matrix(), reach=.3)[0] for x in sc.groups['lamps'] if x is not o]
        print(f"LAMP at {[round(v, 2) for v in p.box[0]]}..{[round(v, 2) for v in p.box[1]]}: body {near[0][0] * 1000:.0f} mm at {[round(v, 2) for v in near[0][1]] if near[0][1] else None}, "
              f"helmets {near[1][0] * 1000:.0f} mm, next lamp {min(rest) * 1000:.0f} mm")
    for name in ('seats', 'core', 'batteries', 'lamps', 'panel'):
        for o in sc.groups[name]:
            air = Matrix.Translation(Z * .001 if name == 'panel' else X * .001)       # what rests on a face stands a millimetre off it here
            d, at = bt.gap(bt.Piece([o], .012), air, only, Matrix())
            print(f"FIT {name} {'touches/crosses' if d < 0 else f'{d * 1000:.1f} mm'} at", [round(v, 3) for v in at] if at else None)


    loose = {n: bt.Piece(sc.groups[n], .012) for n in ('core', 'batteries', 'seats', 'kittens')}
    for a_, b_ in (('core', 'seats'), ('batteries', 'seats'), ('batteries', 'kittens'), ('core', 'batteries')):
        d, at = bt.gap(loose[a_], Matrix(), loose[b_], Matrix(), reach=.5)
        print(f'FIT {a_} to {b_} {d * 1000:.0f} mm')
    d, at = bt.gap(bt.Piece(sc.groups['batteries'], .012, lambda q: q[:, 0] > FLOOR + .02), Matrix(), bt.Piece([sc.body], .012, lambda q: q[:, 0] > FLOOR + .012), Matrix(), reach=.3)
    print(f'FIT batteries to the frame over the deck {d * 1000:.0f} mm at', [round(v, 2) for v in at] if at else None)
    # The free areas the JSON lists: rays up from a 10 mm grid for the clear height, rays down for a level face under all of it.
    def tree_of(names):
        v, f = [], []
        for o in (o for n in names for o in sc.groups[n]):
            M = geo.TO_PART @ o.matrix_world
            k = len(v)
            v += [M @ q.co for q in o.data.vertices]
            f += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
        return BVHTree.FromPolygons(v, f)
    trees = {'empty': tree_of(['body', 'seats', 'lamps']), 'fitted': tree_of(['body', 'seats', 'lamps', 'kittens', 'core', 'batteries'])}
    under = tree_of(['body'])
    for q in CONF['decks']:
        (h, y, z), (w, l) = q['at'], q['size']
        grid = [P(h, y + w * (i / m - .5), z + l * (j / k - .5)) for m, k in ((max(2, round(w / .01)), max(2, round(l / .01))),) for i in range(m + 1) for j in range(k + 1)]
        up_ = {}
        for n, tr in trees.items():
            best = min(((g[3], g[0]) for g in (tr.ray_cast(p + X * .010, X, 3.) for p in grid) if g[0]), key=lambda g: g[0], default=(9., None))
            up_[n] = (round(best[0] + .010, 3), [round(v, 2) for v in best[1]] if best[1] else None)
        falls = [under.ray_cast(p + X * .02, X * -1, .5) for p in grid]
        bad = sum(1 for f in falls if f[0] is None or abs(f[0].x - h) > .001)
        heads = sum(1 for f in falls if f[0] is not None and .001 < f[0].x - h < .012)
        print(f"DECK {q['name']}: {w:.2f} x {l:.2f} m at h {h:.3f}, clear {up_['empty']} empty, {up_['fitted']} with crew, core and batteries; JSON says {q['clear']}{'' if up_['empty'][0] >= q['clear'] else ' WRONG'}; {bad} of {len(grid)} rays off the level, {heads} of them on hex heads")


# direction to the camera (Blender: x side, y forward, z up), groups shown, and for close views target and distance
VIEWS = {
    'body-three-quarter': ((.85, 1.25, .48), 'body'), 'body-rear': ((.85, -1.25, .55), 'body'), 'body-side': ((1, 0, .04), 'body'), 'body-front': ((0, 1, .06), 'body'),
    'body-top': ((0, .001, 1), 'body'),
    'cockpit-side': ((1, .10, .16), 'body seats kittens core batteries lamps', (.2, .05, 1.42), 3.4),
    'cockpit-front-above': ((.42, 1.0, .72), 'body seats kittens core batteries lamps', (0, .10, 1.45), 3.5),
    'cockpit-inside': ((-.55, -1.0, 1.05), 'body seats core batteries', (.1, .25, 1.12), 2.3),
    'corner-mount': ((.95, .62, .42), 'body', (.27, 1.80, 1.06), 2.0),
    'front-lip': ((.75, 1.0, .55), 'body lamps panel', (.05, 2.78, .88), 2.5),
    'rear-deck': ((.55, -1.0, .62), 'body core batteries', (0, -1.30, 1.30), 2.5),
    'truck': ((.85, 1.25, .48), 'body seats kittens core batteries lamps corners'), 'truck-side': ((1, 0, .04), 'body seats kittens core batteries lamps corners'),
    'truck-rear': ((.85, -1.25, .55), 'body seats kittens core batteries lamps corners'),
    'truck-above': ((.42, -.30, 1), 'body seats kittens core batteries lamps corners'), 'body-above': ((.42, -.30, 1), 'body seats core batteries lamps'),
    'tray-close': ((.75, .55, .9), 'body', (.05, 1.95, .80), .95), 'side-lip': ((1, .45, .55), 'body', (.95, .35, .66), 2.2),
    'front-tray': ((.50, 1.0, .85), 'body lamps', (0, 2.05, 1.10), 2.2),
    'hood': ((0, .75, 1), 'body', (0, 1.85, 1.40), 1.9), 'gland': ((.65, -1, .30), 'body corners', (.32, 1.55, 1.0), .75), 'tail': ((.35, -1, .55), 'body', (0, -2.35, 1.2), 1.0), 'weld': ((.8, .3, .45), 'body', (.80, -.62, 2.05), .8), 'weld-low': ((1, .8, .5), 'body', (.95, .92, 1.22), .8),
    'under': ((.30, .12, -1), 'body'), 'door': ((1.0, .35, .25), 'body', (.95, .15, .95), 2.0), 'nose': ((.35, 1, .25), 'body', (0, 2.6, .95), 1.9),
    'wheel-pedals': ((-.45, -.6, .55), 'body seats', (.46, .35, 1.08), 1.0), 'shelf': ((.4, -.5, .8), 'body', (.1, -.85, .95), 1.6),
}


def render(a):
    sys.path.insert(0, str(spec.ART.parents[2] / 'tools' / 'modeling'))
    import showcase
    from ksa_preview_display import render_hable
    from ksa_preview_lighting import preview_materials
    from baja_truck_render import ground
    a.output.mkdir(parents=True, exist_ok=True)
    sc = Scene(a, a.kept)
    if any('corners' in VIEWS[v][1] for v in a.views):
        sc.corners()
    scene = bpy.context.scene
    floors = {n: ground(9, z) for n, z in (('truck', 0.), ('body', .585))}
    for g in floors.values():
        scene.collection.objects.link(g)
    bpy.context.view_layer.update()
    cam = showcase.add_camera(scene)
    showcase.render_settings(scene, tuple(a.size), a.samples)
    showcase.configure_device(scene, 'OPTIX')
    scene.world = bpy.data.worlds.new('sky')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0, 0, 0, 1)
    scene.cycles.max_bounces, scene.cycles.use_denoising, scene.render.dither_intensity = 0, False, 0
    objs = [o for g in sc.groups.values() for o in g]
    axes = preview_materials(list({o.data.name: o.data for o in objs + list(floors.values())}.values()), contact=True, contact_distance=.12)
    for v in a.views:
        d, names, *close = VIEWS[v]
        names, d = names.split(), Vector(d)
        for n, g in sc.groups.items():
            for o in g:
                o.hide_render = n not in names
        floors['truck'].hide_render = 'corners' not in names
        floors['body'].hide_render = 'corners' in names or d.z < 0
        if close:
            d.normalize()
            cam.data.type, cam.data.sensor_fit, cam.data.sensor_height = 'PERSP', 'VERTICAL', 24
            cam.data.lens = 12 / .28674538575880796
            cam.location = Vector(close[0]) + d * close[1]
            cam.rotation_mode, cam.rotation_quaternion = 'QUATERNION', (-d).to_track_quat('-Z', 'Y')
        else:
            pts = [o.matrix_world @ w.co for n in names for o in sc.groups[n] for w in list(o.data.vertices)[::7]]
            lo, hi = Vector(map(min, zip(*pts))), Vector(map(max, zip(*pts)))
            showcase.frame_perspective(cam, pts, (lo + hi) / 2, max(hi - lo), d, a.size, 1.06)
        cam.data.clip_start, cam.data.clip_end = .05, 80
        sun = showcase.sun_direction(d)
        for axis in axes:
            for i in range(3):
                axis.inputs[i].default_value = sun[i]
        stem = a.output / f'{NAME}--ksa--{v}'
        scene.render.image_settings.file_format, scene.render.image_settings.color_depth = 'OPEN_EXR', '16'
        scene.render.filepath = str(stem.with_suffix('.exr'))
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)
        render_hable(stem, glow=True, transparent=False)
        stem.with_suffix('.exr').unlink()
        print('RENDER', stem.with_suffix('.png'), flush=True)


def bake(a):
    import bake as baker
    bpy.ops.wm.open_mainfile(filepath=str(a.work / f'{NAME}.blend'))
    baker.cycles(a.samples)
    baker.bake_part(NAME, spec.load()['parts'][NAME], a.size_px, min(a.size_px, CONF['sets'][NAME]['ormSize']))


def keep(a):
    import runpy
    bpy.ops.wm.open_mainfile(filepath=str(a.work / f'{NAME}.blend'))
    for o in bpy.data.objects:
        for n in ('loc', 'meta'):
            if o.type == 'MESH' and n in o.data.attributes:
                o.data.attributes.remove(o.data.attributes[n])
    for im in list(bpy.data.images):
        bpy.data.images.remove(im)
    runpy.run_path(str(spec.ART / 'keep.py'), run_name='keep')


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    a = argparse.ArgumentParser()
    a.add_argument('--work', type=Path, required=True)
    a.add_argument('--ref', type=Path)
    a.add_argument('--stage', nargs='+', default=['model', 'check'])
    a.add_argument('--samples', type=int, default=32)
    a.add_argument('--size-px', type=int, default=4096)
    a.add_argument('--output', type=Path)
    a.add_argument('--views', nargs='+', default=list(VIEWS))
    a.add_argument('--size', nargs=2, type=int, default=(1600, 1200))
    a.add_argument('--kept', action='store_true', help='render the baked part instead of the plain model')
    a = a.parse_args(argv)
    a.work = a.work.resolve()
    a.ref = (a.ref or a.work.parent / 'ref').resolve()
    a.output = a.output and a.output.resolve()
    spec.load, spec.TEXTURES = overlay, spec.ART / 'textures'
    for s in a.stage:
        {'model': model, 'check': check, 'bake': bake, 'keep': keep, 'render': render}[s](a)


if __name__ == '__main__':
    main()
