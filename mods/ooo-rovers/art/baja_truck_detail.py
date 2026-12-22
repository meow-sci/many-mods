"""Detail kit of the Baja truck corners and motors: turned solids, plates with flared holes, weld beads, hoses, ball
joints and the one hex head, all in part space on a geo.Shape.

Work sits on geo.Shape so the layouts keep working, with three extra layers: loop 'loc' = (metres along, share of the way
round, radius) for the surfaces that follow a tube, a bead or a turning; face 'soft' (edges between soft faces shade
smooth whatever their angle) and 'bury' (left out of the mesh once the normals are set: undersides nobody sees)."""
import math

import bmesh
from mathutils import Vector, geometry
from mathutils.bvhtree import BVHTree

import geo
from baja_kit import offset
from baja_truck_kit import SLOT, X, Y, Z
from geo import V

TAU = math.tau


class Solid(geo.Shape):
    def __init__(self, pivot=(0, 0, 0)):
        super().__init__(pivot)
        bm = self.bm
        bm.loops.layers.float_vector.new('loc')
        bm.faces.layers.int.new('soft')
        bm.faces.layers.int.new('bury')
        self.loc = bm.loops.layers.float_vector['loc']
        self.soft, self.bury = bm.faces.layers.int['soft'], bm.faces.layers.int['bury']
        self.heat = []                                          # points along the weld beads (part space, truck corner frame)
        self.heads = 0
        self.painted = False                                    # True: weld() leaves its bead to the texture (baja_truck_surfaces.py, 'seam')

    def quad(self, vs, locs=None, soft=False, bury=False, surf=None):
        keep = [i for i in range(len(vs)) if vs[i] is not vs[i - 1]]
        if len(keep) < 3:
            return None
        f = self.bm.faces.new([vs[i] for i in keep])
        if locs:
            for lp, i in zip(f.loops, keep):
                lp[self.loc] = locs[i]
        f[self.soft], f[self.bury] = int(soft), int(bury)
        if surf:
            f.material_index = SLOT[surf]
        return f

    def finish(self, smooth_angle=None, uv='box'):
        bm = super().finish(smooth_angle, uv)
        if smooth_angle is not None:
            for e in bm.edges:
                if len(e.link_faces) == 2 and all(f[self.soft] for f in e.link_faces):
                    e.smooth = True
        gone = [f for f in bm.faces if f[self.bury]]
        if smooth_angle is not None:
            gone += self.sunk()
        if gone:
            bmesh.ops.delete(bm, geom=list(set(gone)), context='FACES')
        return bm

    def sunk(self):
        """Faces that lie wholly inside another closed piece of the same sub-part: ends of tubes, bolted feet."""
        bm = self.bm
        bm.faces.ensure_lookup_table()
        bm.normal_update()
        tree = BVHTree.FromBMesh(bm)
        rays = [Vector(v).normalized() for v in ((.31, .87, .38), (-.72, .21, -.66))]

        def inside(p):
            for d in rays:
                turns, o = 0, p
                for _ in range(60):
                    hit, n, _i, _d = tree.ray_cast(o, d)
                    if hit is None:
                        break
                    turns += 1 if n.dot(d) > 0 else -1
                    o = hit + d * 2e-5
                if turns <= 0:
                    return False
            return True
        out = []
        for f in bm.faces:
            if f[self.bury]:
                continue
            c = f.calc_center_median()
            co = [v.co for v in f.verts]
            pts = [c.lerp(q, .96) for q in co] + [c.lerp((a + b) / 2, .96) for a, b in zip(co, co[1:] + co[:1])] + [c]
            if len(co) <= 4 and f.calc_perimeter() > .1:
                pts += [c.lerp(a.lerp(b, t), k) for a, b in zip(co, co[1:] + co[:1]) for t in (.2, .4, .6, .8) for k in (.5, .97)]
            if all(inside(p + f.normal * 1e-4) for p in pts):
                out.append(f)
        return out


def skin(s, loops, loc, caps=(0, 0), soft=True, close=False):
    """Quads between point loops (closed round). loc(i, j) for ring i and point j (j may be n). caps: 0 buried, 1 drawn."""
    vs = [[s.vert(p) for p in lp] for lp in loops]
    m, n = len(vs), len(vs[0])
    for i in range(m if close else m - 1):
        a, b = vs[i], vs[(i + 1) % m]
        for j in range(n):
            k = (j + 1) % n
            s.quad((a[j], a[k], b[k], b[j]), (loc(i, j), loc(i, j + 1), loc(i + 1, j + 1), loc(i + 1, j)), soft)
    if not close:
        s.quad(vs[0][::-1], bury=not caps[0])
        s.quad(vs[-1], bury=not caps[1])
    return vs


def turned(s, prof, c, axis, n=24, surf=None, closed=False, a0=None, a1=None, phase=0.):
    """Turned solid: points (radius, along[, surface of the segment that starts here]). An open profile runs from the axis
    round to the axis; a closed one is a ring; a0..a1 makes a sector of it. The surface '-' marks a segment nobody sees."""
    c, d = Vector(c), geo.AXES[axis] if isinstance(axis, str) else Vector(axis).normalized()
    u, w = geo.basis(d)
    if not closed:
        if prof[0][0] > 0:
            prof = [(0, prof[0][1], *prof[0][2:])] + list(prof)
        if prof[-1][0] > 0:
            prof = list(prof) + [(0, prof[-1][1])]
    part = a0 is not None
    ang = [a0 + (a1 - a0) * i / n for i in range(n + 1)] if part else [phase + TAU * i / n for i in range(n)]
    cols = []
    for p in prof:
        if p[0] < 1e-6:
            cols.append([s.vert(c + d * p[1])] * len(ang))
        else:
            cols.append([s.vert(c + d * p[1] + (u * math.cos(a) + w * math.sin(a)) * p[0]) for a in ang])
    m, now = len(prof), surf
    for k in range(m if closed else m - 1):
        p, q = prof[k], prof[(k + 1) % m]
        now = p[2] if len(p) > 2 else (now if not closed or k else surf)
        for i in range(len(ang) - 1 if part else n):
            j = (i + 1) % len(ang)
            at = lambda pt, ii: (pt[1], ii / n, pt[0])
            s.quad((cols[k][i], cols[k][j], cols[(k + 1) % m][j], cols[(k + 1) % m][i]),
                   (at(p, i), at(p, i + 1), at(q, i + 1), at(q, i)), bury=now == '-', surf=None if now == '-' else now)
    if part:
        for i in (0, -1):
            f = s.quad([col[i] for col in cols], surf=surf)
            if f and i == 0:
                f.normal_flip()


def band(s, c, axis, r, thick, width, n=20, surf='Alu'):
    """Strap or clamp ring round something of radius r: only its outside and its two edges are drawn."""
    h = width / 2
    turned(s, [(r - .001, -h, surf), (r + thick, -h), (r + thick, h), (r - .001, h, '-')], c, axis, n, closed=True)


def round_path(pts, k, per=4):
    p = [Vector(q) for q in pts]
    out = [p[0]]
    for a, b, c in zip(p, p[1:], p[2:]):
        r = min(k, (a - b).length * .48, (c - b).length * .48)
        q0, q1 = b + (a - b).normalized() * r, b + (c - b).normalized() * r
        out += [q0.lerp(b, t).lerp(b.lerp(q1, t), t) for t in (i / per for i in range(per + 1))]
    return out + [p[-1]]


def pipe(s, path, r, n=12, caps=(0, 0), r1=None):
    """Round tube, rod or hose along a path."""
    path = [Vector(p) for p in path]
    path = [p for i, p in enumerate(path) if i == 0 or (p - path[i - 1]).length > 1e-5]
    run = [0.]
    for a, b in zip(path, path[1:]):
        run.append(run[-1] + (b - a).length)
    rr = lambda i: r if r1 is None else r + (r1 - r) * run[i] / run[-1]
    loops = [[p + (u * math.cos(TAU * k / n) + w * math.sin(TAU * k / n)) * rr(i) for k in range(n)]
             for i, (p, (u, w)) in enumerate(zip(path, geo.transport_frames(path)))]
    skin(s, loops, lambda i, j: (run[i], j / n, r), caps)


def strands(path, offsets):
    """Paths side by side: each offset (a, b) kept in the carried frame of the middle path."""
    fr = geo.transport_frames(path)
    return [[Vector(p) + u * a + w * b for p, (u, w) in zip(path, fr)] for a, b in offsets]


def weld(s, path, up, r=.0042, surf='PowderWeld', closed=False):
    """Fillet bead along a joint: a flattened half round whose underside is left out; up (one or per point) faces away
    from the joint."""
    path = [Vector(p) for p in path]
    if s.painted:
        return seam(s, path, closed)
    m = len(path)
    ups = up if isinstance(up, list) else [up] * m
    run = [0.]
    for i in range(1, m + 1):
        run.append(run[-1] + (path[i % m] - path[i - 1]).length)
    loops = []
    prof = [(-1.15, -.55), (-.48, .62), (.48, .62), (1.15, -.55)]
    for i, p in enumerate(path):
        t = (path[(i + 1) % m] - path[i - 1]) if closed else path[min(i + 1, m - 1)] - path[max(i - 1, 0)]
        t.normalize()
        e = Vector(ups[i])
        e = (e - t * e.dot(t)).normalized()
        w = t.cross(e)
        loops.append([p + w * a * r + e * b * r for a, b in prof])
    vs = [[s.vert(p) for p in lp] for lp in loops]
    n = len(prof)
    for i in range(m if closed else m - 1):
        a, b = vs[i], vs[(i + 1) % m]
        for j in range(n):
            k = (j + 1) % n
            L = lambda ii, jj: (run[ii], jj / (n - 1), r)
            s.quad((a[j], a[k], b[k], b[j]), (L(i, j), L(i, j + 1), L(i + 1, j + 1), L(i + 1, j)), True, bury=j == n - 1, surf=surf)
    if not closed:
        s.quad(vs[0][::-1], soft=True, surf=surf)
        s.quad(vs[-1], soft=True, surf=surf)
    for a, b in zip(path, path[1:] + (path[:1] if closed else [])):
        k = max(1, int((b - a).length / .006))
        s.heat += [a.lerp(b, i / k) for i in range(k)]


def seam(s, path, closed=False, step=.0042):
    """Points along a bead the texture paints; their spacing is the ripple."""
    for a, b in zip(path, path[1:] + (path[:1] if closed else [])):
        k = max(1, round((b - a).length / step))
        s.heat += [a.lerp(b, i / k) for i in range(k)]


def weld_ring(s, c, axis, r, w=.0042, surf='PowderWeld', n=10):
    """Bead round a tube of radius r where it lands on something; axis points along the tube away from the joint."""
    c, d = Vector(c), Vector(axis).normalized()
    u, v = geo.basis(d)
    rad = [u * math.cos(TAU * i / n) + v * math.sin(TAU * i / n) for i in range(n)]
    weld(s, [c + e * (r + w * .3) for e in rad], [e + d for e in rad], w, surf, True)


def stitch(s, a, b, up, length=.045, gap=.04, r=.0036, surf='PowderWeld'):
    """Stitch weld: short beads with gaps between, as thin sheet is joined."""
    a, b = Vector(a), Vector(b)
    L = (b - a).length
    n = max(1, round((L + gap) / (length + gap)))
    p = (L - n * length) / max(1, n)
    for i in range(n):
        t = p / 2 + i * (length + p)
        weld(s, [a.lerp(b, t / L), a.lerp(b, (t + length) / L)], up, r, surf)


def hexhead(s, p, axis, r, h=None, surf='Bolt', phase=0., small=False):
    """The one fastener: baja_kit's solid hex head (HexHead304's proportions), scaled. 28 triangles, no underside
    (16 for small ones, whose chamfer and flats are one taper, as in the kit). Nuts are the same head."""
    h, d, p = h or r * 1.058, Vector(axis).normalized(), Vector(p)
    u, w = geo.basis(d)
    vs = [[s.vert(p + d * z + (u * math.cos(phase + TAU * i / 6) + w * math.sin(phase + TAU * i / 6)) * q) for i in range(6)]
          for z, q in ((-min(.001, h * .2), r),) + (() if small else ((h - .15 * r, r),)) + ((h, r * .875),)]
    for a, b in zip(vs, vs[1:]):
        for i in range(6):
            s.quad((a[i], a[(i + 1) % 6], b[(i + 1) % 6], b[i]), surf=surf)
    s.quad(vs[0][::-1], bury=True, surf=surf)
    s.quad(vs[-1], surf=surf)
    s.heads += 1


def through(s, c, axis, half, r, head=None, n=10, surf='Bolt', pin=True, small=False):
    """Bolt through a joint: shank between two faces and the same hex at both ends."""
    c, d = Vector(c), Vector(axis).normalized()
    if pin:
        turned(s, [(0, -half, '-'), (r, -half, 'Steel'), (r, half, '-'), (0, half)], c, d, n)
    for g in (-1, 1):
        hexhead(s, c + d * g * half, d * g, head or r * 1.55, surf=surf, small=small)


def ear(base, centre, r, seg=6):
    """Outline of a tab: the convex hull of its foot points and a round end."""
    pts = [Vector(b) for b in base] + [Vector(centre) + Vector((math.cos(a), math.sin(a))) * r for a in (TAU * i / (2 * seg) for i in range(2 * seg))]
    return [tuple(pts[i]) for i in geometry.convex_hull_2d(pts)]


def panel(s, outline, o, u, v, t, holes=(), flare=0., chamfer=0., n=14, back=True, surf=None, lean=False):
    """Plate of thickness t centred on the plane o + a u + b v, any outline, holes (a, b, r[, sides]) or outlines. flare > 0 gives the
    holes the pressed lip of a dimple die, chamfer breaks the edges; back=False leaves out the face at -t/2 (out of sight). lean: the lip
    comes to an edge, and a plate without a back has no rim either."""
    o, u, v = Vector(o), Vector(u).normalized(), Vector(v).normalized()
    w = u.cross(v)
    if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(outline, list(outline[1:]) + [outline[0]])) < 0:
        outline = list(outline)[::-1]
    at = lambda q, h: s.vert(o + u * q[0] + v * q[1] + w * h)
    H, c = t / 2, chamfer
    inner = offset(list(outline), -c) if c else outline
    levels = [(inner, H)] + ([(outline, H - c), (outline, c - H)] if c else []) + [(inner, -H)]
    rim = [[at(q, h) for q in ol] for ol, h in levels]
    rings, flat = [rim], [[Vector((*q, 0)) for q in inner]]
    f = abs(flare)
    for hole in holes:
        if not isinstance(hole[0], (int, float)):               # a window given by its outline
            if sum(p[0] * q[1] - q[0] * p[1] for p, q in zip(hole, list(hole[1:]) + [hole[0]])) < 0:
                hole = list(hole)[::-1]
            wide = offset(list(hole), c) if c else hole
            rings.append([[at(q, h) for q in ol] for ol, h in ([(wide, H), (hole, H - c), (hole, c - H), (wide, -H)] if c else [(hole, H), (hole, -H)])])
            flat.append([Vector((*q, 0)) for q in wide])
            continue
        a, b, r, *per = hole
        n_ = per[0] if per else n
        lip = [(r + f * 1.2, H), (r, H + flare), (r, flare - H), (r + f * 1.2, -H)]
        if lean and f:
            lip = [lip[0], (r, flare), lip[3]]
        lv = lip if f else \
            ([(r + c, H), (r, H - c), (r, c - H), (r + c, -H)] if c else [(r, H), (r, -H)])
        circ = lambda q: [(a + q * math.cos(TAU * i / n_), b + q * math.sin(TAU * i / n_)) for i in range(n_)]
        rings.append([[at(q, h) for q in circ(rr)] for rr, h in lv])
        flat.append([Vector((*q, 0)) for q in circ(lv[0][0])])
    for k, col in enumerate(rings):
        for x, y in zip(col, col[1:]):
            m = len(x)
            for i in range(m):
                s.quad((x[i], x[(i + 1) % m], y[(i + 1) % m], y[i]), bury=not back and (y is col[-1] and f > 0 if k else lean), surf=surf)
    for side in (0, -1):
        if len(rings) == 1:
            s.quad(rim[side] if side else rim[side][::-1], bury=bool(side) and not back, surf=surf)
            continue
        flatv = [q for col in rings for q in col[side]]
        for tri in geometry.tessellate_polygon(flat):
            s.quad([flatv[i] for i in tri], bury=bool(side) and not back, surf=surf)


def bar(s, *sections, edge=0., weld_edges=(), surf='PowderWeld', skin=None):
    """Boxed or solid bar through sections (centre, half-width vector, half-height vector). weld_edges: corner numbers
    (0 -w-h, 1 +w-h, 2 +w+h, 3 -w+h) that carry a bead all along."""
    sec = [(Vector(c), Vector(w), Vector(h)) for c, w, h in sections]
    loops = []
    for c, w, h in sec:
        if edge:
            ew, eh = w.normalized() * edge, h.normalized() * edge
            loops.append([c - w - h + ew, c + w - h - ew, c + w - h + eh, c + w + h - eh, c + w + h - ew, c - w + h + ew, c - w + h - eh, c - w - h + eh])
        else:
            loops.append([c - w - h, c + w - h, c + w + h, c - w + h])
    n0 = len(s.bm.faces)
    s.rings(loops)
    if skin:
        for f in list(s.bm.faces)[n0:]:
            f.material_index = SLOT[skin]
    for k in weld_edges:
        sw, sh = ((-1, -1), (1, -1), (1, 1), (-1, 1))[k]
        weld(s, [c + w * sw + h * sh for c, w, h in sec], [w.normalized() * sw + h.normalized() * sh for _, w, h in sec], .0036, surf)


def ball_joint(s, b, axis, R=.034, half=.022, bore=.013, reach=.036, n=16, cup='Alu', ring='Steel', lean=False):
    """Spherical bearing in its cup: retaining rings, the ball and the stepped spacers that let it tilt."""
    if lean:
        return turned(s, [(0, -reach, '-'), (bore, -reach, 'Steel'), (bore + .008, -half + .004, 'Chrome'), (R - .0085, -half, cup), (R, -half), (R, half),
                          (R - .0085, half, 'Chrome'), (bore + .008, half - .004, 'Steel'), (bore, reach, '-'), (0, reach)], b, axis, n)
    q = half - .007
    turned(s, [(0, -reach, 'Steel'), (bore, -reach), (bore + .009, -q + .002, 'Chrome'), (R - .0085, -q + .005, ring), (R - .0085, -half, cup),
               (R, -half), (R, half), (R - .0085, half, ring), (R - .0085, q - .005, 'Chrome'), (bore + .009, q - .002, 'Steel'),
               (bore, reach), (0, reach)], b, axis, n)


def bush(s, c, axis, R=.030, half=.030, n=16, cup='Powder'):
    """Hinge eye of an arm: welded housing round a polyurethane bushing (its sleeve and bolt lie between Base's lugs)."""
    turned(s, [(.012, -half, '-'), (R - .003, -half, 'Rubber'), (R - .003, -half + .006, cup), (R, -half + .006), (R, half - .006),
               (R - .003, half - .006, 'Rubber'), (R - .003, half, '-'), (.012, half, '-')], c, axis, n, closed=True)


def clamp_band(s, c, d, r, up, width=.012, surf='Black', head=True):
    """Two-piece clamp round a hose or tube, its ears and bolt on the 'up' side."""
    c, d = Vector(c), Vector(d).normalized()
    up = (Vector(up) - d * Vector(up).dot(d)).normalized()
    band(s, c, d, r, .003, width, 9, surf)
    if head:
        hexhead(s, c + up * (r + .0025), up, .0055, small=True)


def spring(s, p0, p1, radius, wire, turns, around=5, per_turn=16, closed=.75):
    """Compression spring with closed end turns, one smooth tube."""
    p0, p1 = Vector(p0), Vector(p1)
    d, L = (p1 - p0).normalized(), (p1 - p0).length
    u, w = geo.basis(d)
    steps, pe = int(turns * per_turn), wire * 2.05
    ends = closed * pe
    op = (L - 2 * wire - 2 * ends) / (turns - 2 * closed)
    loops = []
    for i in range(steps + 1):
        t = turns * i / steps
        h = wire + t * pe if t < closed else (L - wire - (turns - t) * pe if t > turns - closed else wire + ends + (t - closed) * op)
        e = u * math.cos(TAU * t) + w * math.sin(TAU * t)
        tan = (w * math.cos(TAU * t) - u * math.sin(TAU * t))
        n2 = e.cross(tan)
        loops.append([p0 + d * h + e * radius + (e * math.cos(TAU * k / around) + n2 * math.sin(TAU * k / around)) * wire for k in range(around)])
    skin(s, loops, lambda i, j: (TAU * radius * turns * i / steps, j / around, wire), (1, 1))
