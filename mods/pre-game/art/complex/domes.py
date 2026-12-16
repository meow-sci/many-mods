"""The bubbles' frame and glass: the Amazon Spheres' pentagon pattern on any surface of revolution.

Pattern: a geodesic icosahedron of frequency n (class I) on the unit sphere, its faces turned into pentagons by Conway's
gyro (each triangle becomes three pentagons: centre, the two thirds of one edge, the corner, a third of the next edge),
so 60 n^2 pentagons. n is chosen per bubble so that a pentagon is about frame.cell metres across. Each unit direction is
mapped onto the bubble by polar angle (arc length of the profile, so the egg's cells stay even) and azimuth.

Cut where layout.keep() says: at the plinth top, at the door opening, at the true intersection with each neighbour.
Primary bars follow the pentagons' edges (rectangular section, wide at the nodes, narrow mid-span, smooth normals); each
pentagon has two secondary bars (triangular section), the diagonals from the gyro's face centre, and three flat glass
panes between them, inner and outer faces frame.glass apart. All of it split into frame.sectors sectors by azimuth: <Name>FrameS<k> (WhiteSteel) and
<Name>GlassS<k> (Glass).

Also here, because they follow the same surfaces: plinths, entrance steps, lintels and posts, the VAB portal, the ribs,
walls and glass where bubbles meet, and the dome wall colliders (tilted boxes 0.4 m thick).
"""
import math

import layout as lay
from layout import add, sub, mul, dot, cross, norm, lerp, length

F = lay.L['frame']
PHI = (1 + 5 ** .5) / 2


# -- the pattern on the unit sphere ------------------------------------------------------------------------------------------------
def icosahedron():
    v = [(0, s1, s2 * PHI) for s1 in (-1, 1) for s2 in (-1, 1)] + [(s1, s2 * PHI, 0) for s1 in (-1, 1) for s2 in (-1, 1)] + \
        [(s2 * PHI, 0, s1) for s1 in (-1, 1) for s2 in (-1, 1)]
    a = math.atan2(1, PHI)                                       # turn (0, 1, phi) onto +z: a vertex at each pole
    c, s = math.cos(a), math.sin(a)
    v = [norm((x, y * c - z * s, y * s + z * c)) for x, y, z in v]
    faces = []
    for i in range(12):
        for j in range(i + 1, 12):
            for k in range(j + 1, 12):
                if all(abs(length(sub(v[p], v[q])) - 1.0515) < .01 for p, q in ((i, j), (j, k), (i, k))):
                    f = (i, j, k)
                    if dot(cross(sub(v[j], v[i]), sub(v[k], v[i])), v[i]) < 0:
                        f = (i, k, j)
                    faces.append(f)
    assert len(faces) == 20
    return v, faces


def geodesic(n):
    """Class I geodesic sphere: (unit vertices, CCW faces)."""
    v0, f0 = icosahedron()
    verts, index, faces = [], {}, []

    def vid(p):
        p = norm(p)
        k = tuple(round(x, 6) for x in p)
        if k not in index:
            index[k] = len(verts)
            verts.append(p)
        return index[k]

    for a, b, c in f0:
        A, B, C = v0[a], v0[b], v0[c]
        P = {}
        for i in range(n + 1):
            for j in range(n + 1 - i):
                P[i, j] = vid(add(A, add(mul(sub(B, A), i / n), mul(sub(C, A), j / n))))
        for i in range(n):
            for j in range(n - i):
                faces.append((P[i, j], P[i + 1, j], P[i, j + 1]))
                if i + j < n - 1:
                    faces.append((P[i + 1, j], P[i + 1, j + 1], P[i, j + 1]))
    return verts, faces


def gyro(verts, faces):
    """Conway's gyro: (unit points, pentagons as CCW index lists)."""
    pts = list(verts)
    third = {}

    def e(a, b):
        if (a, b) not in third:
            third[a, b] = len(pts)
            pts.append(norm(add(verts[a], mul(sub(verts[b], verts[a]), 1 / 3))))
        return third[a, b]

    pents = []
    for f in faces:
        c = len(pts)
        pts.append(norm(add(add(verts[f[0]], verts[f[1]]), verts[f[2]])))
        for i in range(3):
            v1, v2, v3 = f[i - 1], f[i], f[(i + 1) % 3]
            pents.append([c, e(v1, v2), e(v2, v1), v2, e(v2, v3)])
    return pts, pents


# -- a bubble's frame ------------------------------------------------------------------------------------------------------------------
class Frame:
    """The pattern mapped onto bubble `name`; geometry computed on demand, cut by layout.keep."""

    def __init__(self, name, n=None):
        self.name = name
        self.B = lay.BUBBLES[name]
        self.spin = self.B.frame.a
        self.n = n or self.choose_n()
        self.dirs, self.pents = gyro(*geodesic(self.n))
        self.pos = [self.map(d) for d in self.dirs]

    def map(self, d):
        return self.B.map_dir(d, self.spin)

    def curve(self, a, b, t):
        """Point t (0..1) along the bar from point a to b, on the surface."""
        return self.map(norm(lerp(self.dirs[a], self.dirs[b], t)))

    def choose_n(self):
        best = None
        for n in range(1, 8):
            dirs, pents = gyro(*geodesic(n))
            pos = [self.B.map_dir(d) for d in dirs]
            sizes = [max(math.dist(pos[i], pos[j]) for i in p for j in p) for p in pents
                     if all(pos[i][2] > lay.FLOOR for i in p)]
            mean = sum(sizes) / len(sizes)
            if best is None or abs(mean - F['cell']) < abs(best[1] - F['cell']):
                best = (n, mean)
        self.mean_size = best[1]
        return best[0]

    def g(self, p):
        return lay.keep(self.name, p)

    def sector(self, p, count):
        a = (math.atan2(p[1] - self.B.c[1], p[0] - self.B.c[0]) - self.spin) % math.tau
        return min(count - 1, int(a / math.tau * count))

    def edges(self):
        seen = {}
        for p in self.pents:
            for i in range(5):
                a, b = p[i], p[(i + 1) % 5]
                seen.setdefault((min(a, b), max(a, b)), 0)
                seen[min(a, b), max(a, b)] += 1
        return list(seen)

    def intervals(self, f, steps=10):
        """Kept parts [(t0, t1)] of a curve f(t), t in 0..1, ends found by bisection."""
        ts = [i / steps for i in range(steps + 1)]
        gs = [self.g(f(t)) for t in ts]
        out, start = [], (0.0 if gs[0] > 0 else None)

        def edge(t0, t1, inside0):
            for _ in range(30):
                m = (t0 + t1) / 2
                if (self.g(f(m)) > 0) == inside0:
                    t0 = m
                else:
                    t1 = m
            return (t0 + t1) / 2

        for i in range(steps):
            a, b = gs[i] > 0, gs[i + 1] > 0
            if a and not b:
                out.append((start, edge(ts[i], ts[i + 1], True)))
                start = None
            elif b and not a:
                start = edge(ts[i], ts[i + 1], False)
        if start is not None:
            out.append((start, 1.0))
        return [(a, b) for a, b in out if b - a > 1e-3]


def width(t, node, mid):
    return mid + (node - mid) * abs(2 * t - 1) ** 1.5


def tube(s, loops, smooth=True):
    """Closed tube through rings of points (same count); sides smooth, caps flat."""
    vs = [[s.vert(p) for p in ring] for ring in loops]
    k = len(vs[0])
    for a, b in zip(vs, vs[1:]):
        for i in range(k):
            j = (i + 1) % k
            s.face((a[i], a[j], b[j], b[i])).smooth = smooth
    s.face(list(reversed(vs[0]))).smooth = False
    s.face(vs[-1]).smooth = False


def bar_ring(c, tangent, normal, w, d, sides, inset=0.0):
    side = norm(cross(tangent, normal))
    up = norm(cross(side, tangent))
    c = add(c, mul(up, inset))
    if sides == 4:
        return [add(c, add(mul(side, sw * w / 2), mul(up, su * d / 2))) for sw, su in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
    return [add(c, add(mul(side, math.cos(a) * w / 2), mul(up, math.sin(a) * d / 2)))
            for a in (math.pi / 2, math.pi / 2 + math.tau / 3, math.pi / 2 + 2 * math.tau / 3)]


def build_frame(M, name):
    """Frame and glass pieces of one bubble. Returns statistics."""
    fr = Frame(name)
    B = fr.B
    N = F['sectors'][name]
    Name = name.capitalize()
    node, mid, depth = F['primary']
    sw, sd = F['secondary']
    stats = dict(n=fr.n, pentagons=0, bars=0, panes=0, mean=round(getattr(fr, 'mean_size', 0), 2))

    # Primary bars along the pentagons' edges.
    for a, b in fr.edges():
        f = (lambda t, a=a, b=b: fr.curve(a, b, t))
        for t0, t1 in fr.intervals(f):
            ts = [t0, (t0 + t1) / 2, t1]
            loops = []
            for t in ts:
                p = f(t)
                tan = norm(sub(f(min(1, t + 1e-3)), f(max(0, t - 1e-3))))
                loops.append(bar_ring(p, tan, B.normal(p), width(t, node, mid), depth, 4))
            with M.piece(f'{Name}FrameS{fr.sector(f(.5 * (t0 + t1)), N)}', 'WhiteSteel', zone=name, smooth=None) as s:
                tube(s, loops)
            stats['bars'] += 1

    # Glazing, F['glazing']['offset'] outside the structure: per pentagon its three triangles (from corner 0), each cut
    # into subdivide x subdivide flat panes whose corners lie on the surface pushed out, so neighbouring panes tilt a
    # little apart (flat normals, never smoothed); and the net: thin bars along the two diagonals.
    # TODO(glazing net): the full net (2 to 3.5 m triangles with a steel star at each node, design.md "Bubbles") needs a
    # bar on every pane edge; at about 8 triangles a bar that is some 250 000 triangles more, so it waits for a texture
    # trick or a cheaper bar. Add it in glazing_net() below; the panes already have the right size.
    GZ = F['glazing']
    off, sub_n = GZ['offset'], GZ['subdivide']
    nw, nd = GZ['net']

    def out(p):
        return add(p, mul(B.normal(p), off))

    glass = {}
    for pent in fr.pents:
        corners = [fr.pos[i] for i in pent]
        dirs = [fr.dirs[i] for i in pent]
        any_kept = False
        for i in (2, 3):
            p, q = corners[0], corners[i]
            f = (lambda t, p=p, q=q: fr.map(norm(lerp(dirs[0], dirs[i], t))))
            for t0, t1 in fr.intervals(f, 6):
                a, b = out(f(t0)), out(f(t1))
                tan = norm(sub(b, a))
                loops = [bar_ring(x, tan, B.normal(x), nw, nd, 3) for x in (a, b)]
                with M.piece(f'{Name}NetS{fr.sector(lerp(a, b, .5), N)}', 'GreySteel', zone=name, smooth=None) as s:
                    tube(s, loops)
                any_kept = True
        for i in (1, 2, 3):
            for tri_d in subdivide([dirs[0], dirs[i], dirs[i + 1]], sub_n):
                tri = clip_polygon([fr.map(d) for d in tri_d], fr.g)
                if len(tri) < 3:
                    continue
                mid = mul(add(add(tri[0], tri[1]), tri[2]), 1 / 3)
                k = fr.sector(mid, N)
                glass.setdefault(k, []).append([out(x) for x in tri])
                stats['panes'] += 1
                any_kept = True
        stats['pentagons'] += any_kept
    for k, polys in glass.items():
        with M.piece(f'{Name}GlassS{k}', 'Glass', zone=name, smooth=None) as s:
            double_layer(s, polys, B.normal, F['glass'])
    glazing_net(M, fr, name)
    return stats


def subdivide(tri, n):
    """A spherical triangle of unit directions cut into n x n triangles (directions, counter-clockwise kept)."""
    a, b, c = tri

    def at(i, j):
        w = (n - i - j) / n, i / n, j / n
        return norm(tuple(w[0] * a[q] + w[1] * b[q] + w[2] * c[q] for q in range(3)))
    out = []
    for i in range(n):
        for j in range(n - i):
            out.append([at(i, j), at(i + 1, j), at(i, j + 1)])
            if i + j < n - 1:
                out.append([at(i + 1, j), at(i + 1, j + 1), at(i, j + 1)])
    return out


def glazing_net(M, fr, name):
    """Place for the full glazing net (bars on every pane edge, steel stars at the nodes): not built yet, see build_frame."""
    return None


# -- glass ----------------------------------------------------------------------------------------------------------------------------
def crossing(a, b, g):
    """Where g changes sign on the segment a-b; computed from the ordered endpoints so both neighbours agree."""
    if b < a:
        a, b = b, a
    ga = g(a) > 0
    t0, t1 = 0.0, 1.0
    for _ in range(30):
        m = (t0 + t1) / 2
        if (g(lerp(a, b, m)) > 0) == ga:
            t0 = m
        else:
            t1 = m
    return lerp(a, b, (t0 + t1) / 2)


def clip_polygon(poly, g):
    out = []
    k = len(poly)
    for i in range(k):
        a, b = poly[i], poly[(i + 1) % k]
        ina, inb = g(a) > 0, g(b) > 0
        if ina:
            out.append(a)
        if ina != inb:
            out.append(crossing(a, b, g))
    return out


def key(p):
    return tuple(round(x, 4) for x in p)


def double_layer(s, polys, normal, gap):
    """Closed glass: the polygons (convex, CCW from outside) as an outer and an inner skin `gap` apart, joined along
    every boundary edge."""
    index, pts, tris = {}, [], []
    for poly in polys:
        ids = []
        for p in poly:
            k = key(p)
            if k not in index:
                index[k] = len(pts)
                pts.append(p)
            ids.append(index[k])
        ids = [x for i, x in enumerate(ids) if x != ids[i - 1]]
        for i in range(1, len(ids) - 1):
            if len({ids[0], ids[i], ids[i + 1]}) == 3:
                tris.append((ids[0], ids[i], ids[i + 1]))
    if not tris:
        return
    nrm = [normal(p) for p in pts]
    outer = [s.vert(add(p, mul(n, gap / 2))) for p, n in zip(pts, nrm)]
    inner = [s.vert(sub(p, mul(n, gap / 2))) for p, n in zip(pts, nrm)]
    count = {}
    for a, b, c in tris:
        s.face((outer[a], outer[b], outer[c])).smooth = True
        s.face((inner[c], inner[b], inner[a])).smooth = True
        for e in ((a, b), (b, c), (c, a)):
            count[e] = count.get(e, 0) + 1
    for (a, b), n in count.items():
        if (b, a) not in count:
            s.face((outer[b], outer[a], inner[a], inner[b])).smooth = False


# -- plinths, entrances, portal, ribs, walls -------------------------------------------------------------------------------------
def runs(ok, a0, a1, step):
    """Angular runs [(b0, b1)] in a0..a1 where ok(angle) holds, ends refined by bisection."""
    n = max(2, int(math.ceil((a1 - a0) / step)))
    angs = [a0 + (a1 - a0) * i / n for i in range(n + 1)]
    flags = [ok(a) for a in angs]
    out, start = [], (a0 if flags[0] else None)

    def edge(x0, x1, inside0):
        for _ in range(30):
            m = (x0 + x1) / 2
            if ok(m) == inside0:
                x0 = m
            else:
                x1 = m
        return (x0 + x1) / 2

    for i in range(n):
        if flags[i] and not flags[i + 1]:
            out.append((start, edge(angs[i], angs[i + 1], True)))
            start = None
        elif flags[i + 1] and not flags[i]:
            start = edge(angs[i], angs[i + 1], False)
    if start is not None:
        out.append((start, a1))
    return out


def plinth(M, name):
    """The concrete ring the frame stands on, cut at the doors and where a neighbour begins; hull colliders in 6 m runs."""
    B = lay.BUBBLES[name]
    P = lay.L['plinth']
    top = lay.FLOOR + P['height']
    r = B.r_at(top)
    a0 = B.frame.a + math.pi                                 # start opposite the axis: the door never straddles it
    ok = (lambda a: lay.keep(name, B.point(a, top - .2), z_cut=-1e9) > 0)
    for b0, b1 in runs(ok, a0, a0 + math.tau, math.radians(1.5)):
        with M.piece(f'{name.capitalize()}Plinth', 'CastConcrete', zone=name) as s:
            s.ring(B.c, r - P['inside'], r + P['outside'], -.15, top, b0, b1, n=120)
        k = max(1, int(math.ceil((b1 - b0) * r / 6)))
        for i in range(k):
            c0, c1 = b0 + (b1 - b0) * i / k, b0 + (b1 - b0) * (i + 1) / k
            pts = [(B.c[0] + rr * math.cos(a), B.c[1] + rr * math.sin(a), z)
                   for a in (c0, c1) for rr in (r - P['inside'], r + P['outside']) for z in (-.15, top)]
            M.collider_hull(pts, building=name)


def entrance(M, name):
    """A dome's steps (landing at floor level, five risers down to the path), the lintel and posts of its opening."""
    B = lay.BUBBLES[name]
    d = lay.L['domes'][name]
    st, E = lay.L['steps'], lay.ENT
    a0, a1 = [B.frame.a + x * lay.RAD for x in d['steps']]
    rf = B.floor_r
    rs = [rf + .6 + i * st['tread'] for i in range(st['count'])]
    with M.piece(f'{name.capitalize()}Steps', 'CastConcrete', zone=name) as s:
        s.ring(B.c, rf - .3, rs[0], -.15, lay.FLOOR, a0, a1, n=180)
        for k in range(1, st['count']):
            s.ring(B.c, rf - .3, rs[k], -.15, lay.FLOOR - k * st['rise'], a0, a1, n=180)
    n = max(2, int(math.ceil((a1 - a0) * rf / 5)))
    for i in range(n):
        c0, c1 = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
        pts = []
        for a in (c0, c1):
            for rr, z in ((rf - .3, lay.FLOOR), (rs[0], lay.FLOOR), (rs[-1], lay.FLOOR - st['count'] * st['rise'])):
                pts += [(B.c[0] + rr * math.cos(a), B.c[1] + rr * math.sin(a), z),
                        (B.c[0] + rr * math.cos(a), B.c[1] + rr * math.sin(a), -.45)]
        M.collider_hull(pts, building=name)
    # lintel over the opening and posts at the ends and every E.posts metres, leaving the middle free
    inset = E['inset'] * lay.RAD
    b0, b1 = a0 + inset, a1 - inset
    zt = lay.FLOOR + E['height']
    r = B.r_at(zt + .25)
    with M.piece(f'{name.capitalize()}Entrance', 'WhiteSteel', zone=name) as s:
        s.ring(B.c, r - .35, r + .35, zt, zt + .55, b0 - inset, b1 + inset, n=90)
        mid = (b0 + b1) / 2
        span = (b1 - b0) * r
        offs = [x for x in frange(E['posts'] / 2, span / 2, E['posts'])] + [span / 2]
        for o in offs:
            for sgn in (-1, 1):
                a = mid + sgn * o / r
                p = B.point(a, lay.FLOOR, 0)
                rr = B.r_at(lay.FLOOR + 1.5)
                c = (B.c[0] + rr * math.cos(a), B.c[1] + rr * math.sin(a))
                s.box((c[0] - .2, c[1] - .2, lay.FLOOR), (c[0] + .2, c[1] + .2, zt + .1))
                M.collider_box((c[0], c[1], (lay.FLOOR + zt) / 2), (.4, .4, zt - lay.FLOOR), building=name)


def frange(a, b, step):
    x = a
    while x < b - 1e-6:
        yield x
        x += step


def arch_path(n=90):
    """The VAB opening's outline on the egg, left foot to right foot, evenly spaced along its length."""
    B = lay.BUBBLES['vab']
    H, W = lay.VAB_DOOR['height'], lay.VAB_DOOR['width'] / 2
    fine = []
    for i in range(2001):
        t = -1 + 2 * i / 2000
        v = W * t
        z = lay.FLOOR + H * (1 - t * t)
        r = B.r_at(z)
        u = math.sqrt(max(r * r - v * v, 0))
        fine.append(B.frame.site(u, v, z))
    cum = [0.0]
    for a, b in zip(fine, fine[1:]):
        cum.append(cum[-1] + math.dist(a, b))
    out, j = [], 0
    for i in range(n + 1):
        sd = cum[-1] * i / n
        while j < len(cum) - 2 and cum[j + 1] < sd:
            j += 1
        t = (sd - cum[j]) / max(cum[j + 1] - cum[j], 1e-9)
        out.append(lerp(fine[j], fine[j + 1], t))
    return out


def portal(M):
    """The deep white steel portal around the VAB opening, wholly outside the opening, and its colliders."""
    B = lay.BUBBLES['vab']
    path = arch_path()
    # depth along the VAB's axis (the way a craft travels), so the portal's inner face is the opening's outline
    ax = (*B.frame.vec(1, 0), 0.0)
    ups = [ax for p in path]
    # side = tangent x up; take the sign that points away from the opening.
    t = norm(sub(path[10], path[8]))
    side = norm(cross(t, ups[9]))
    out = 1 if lay.door_outside('vab', add(path[9], mul(side, 1.0))) > 0 else -1
    w, d0, d1 = 2.6, -3.5, 1.8
    prof = [(out * .02, d0), (out * w, d0), (out * w, d1), (out * .02, d1)]
    with M.piece('VabPortal', 'WhiteSteel', zone='vab') as s:
        s.sweep(path, prof, ups, cap=True)
    for a, b, ua, ub in zip(path, path[1:], ups, ups[1:]):
        tan = norm(sub(b, a))
        up = norm(add(ua, ub))
        sd = norm(cross(tan, up))
        up = norm(cross(sd, tan))
        c = add(lerp(a, b, .5), add(mul(sd, out * w / 2), mul(up, (d0 + d1) / 2)))
        M.collider_box(c, (math.dist(a, b) + .3, w, d1 - d0), rot=(tan, sd, up), building='vab')


def portal_wall(M, a, b):
    """Rib along the true intersection of bubbles a and b; below portalWall.top a wall with one doorway; clear glass up
    to the rib where glassAbove lists the pair."""
    A, Bb = lay.BUBBLES[a], lay.BUBBLES[b]
    W = lay.L['portalWall']
    curve = lay.intersection(A, Bb)
    o, along, normal = lay.wall_frame(A, Bb)
    tag = f'{a.capitalize()}{b.capitalize()}'
    rw, rd = W['rib']
    prof = [(-rw / 2, -rd / 2), (rw / 2, -rd / 2), (rw / 2, rd / 2), (-rw / 2, rd / 2)]
    with M.piece(f'Rib{tag}', 'WhiteSteel', zone=a) as s:
        s.sweep(curve, prof, normal, cap=True)
    for p, q in zip(curve, curve[1:]):
        tan = norm(sub(q, p))
        side = norm(cross(tan, normal))
        M.collider_box(lerp(p, q, .5), (math.dist(p, q) + .2, rw, rd), rot=(tan, side, normal), building=a)

    def s_of(p):
        return dot(sub(p, o), along)

    def at(sv, z):
        return add(o, add(mul(along, sv), (0, 0, z - o[2])))

    half = len(curve) // 2
    left, right = curve[:half], curve[half + 1:][::-1]            # both from the floor up
    top, t2 = W['top'], W['thickness'] / 2

    def edge_s(side, z):
        pts = left if side < 0 else right
        for p, q in zip(pts, pts[1:]):
            if p[2] <= z <= q[2]:
                return s_of(lerp(p, q, (z - p[2]) / max(q[2] - p[2], 1e-9)))
        return s_of(pts[-1])

    zs = [lay.FLOOR + (top - lay.FLOOR) * i / 8 for i in range(9)]
    dw, dh = W['doorWidth'] / 2, lay.FLOOR + W['doorHeight']
    with M.piece(f'Wall{tag}', 'PaintedWall', zone=a, interior=True) as s:
        for sgn in (-1, 1):                                       # each jamb side: from the curve to the doorway
            outline = [(edge_s(sgn, z) - sgn * .3, z) for z in zs] + [(sgn * dw, top), (sgn * dw, lay.FLOOR)]
            if sgn > 0:
                outline = outline[::-1]
            loops = [[add(at(sv, z), mul(normal, t)) for sv, z in outline] for t in (-t2, t2)]
            s.rings(loops)
        s.obox(at(0, (dh + top) / 2), mul(along, dw + .3), mul(normal, t2), (0, 0, (top - dh) / 2))
    for sgn in (-1, 1):
        for z0, z1 in ((lay.FLOOR, (lay.FLOOR + top) / 2), ((lay.FLOOR + top) / 2, top)):
            e = min(abs(edge_s(sgn, z0)), abs(edge_s(sgn, z1))) - .3
            M.collider_box(at(sgn * (dw + e) / 2, (z0 + z1) / 2), (e - dw, W['thickness'], z1 - z0),
                           rot=(along, normal, (0, 0, 1)), building=a)
    M.collider_box(at(0, (dh + top) / 2), (2 * dw + .6, W['thickness'], top - dh), rot=(along, normal, (0, 0, 1)), building=a)
    if [a, b] in W['glassAbove']:
        zt = max(p[2] for p in curve)
        zs = [top + (zt - top) * (1 - (1 - i / 30) ** 2) for i in range(31)]
        outline = [(edge_s(-1, z) + .2, z) for z in zs[:-1]] + [(0, zt - .3)] + [(edge_s(1, z) - .2, z) for z in zs[-2::-1]]
        polys = [[at(sv, z) for sv, z in outline]]
        with M.piece(f'Glass{tag}', 'Glass', zone=a, smooth=None) as s:
            loops = [[add(p, mul(normal, t)) for p in polys[0]] for t in (-.02, .02)]
            s.rings(loops)
        for z0 in frange(top, zt - 2, 4.0):
            z1 = min(z0 + 4, zt)
            e = min(abs(edge_s(-1, z1)), abs(edge_s(1, z1)))
            if e > 1:
                M.collider_box(at(0, (z0 + z1) / 2), (2 * e, .3, z1 - z0), rot=(along, normal, (0, 0, 1)), building=a)


def wall_colliders(M, name, size=7.0):
    """Tilted boxes 0.4 m thick along the shell, wherever the shell stands, smaller near cuts."""
    B = lay.BUBBLES[name]
    E = lay.ENT
    z0 = lay.FLOOR
    bands = [z0, z0 + E['height'] + .55]
    while bands[-1] < B.top - 1:
        bands.append(min(B.top, bands[-1] + size))

    def boxes(za, zb, aa, ab, depth):
        corners = [B.point(a, z) for a in (aa, ab) for z in (za, zb)]
        samples = corners + [B.point((aa + ab) / 2, (za + zb) / 2), B.point(aa, (za + zb) / 2), B.point(ab, (za + zb) / 2),
                             B.point((aa + ab) / 2, za), B.point((aa + ab) / 2, zb)]
        ok = [lay.keep(name, p, z_cut=z0 - 1) > .2 for p in samples]
        if all(ok):
            return [(za, zb, aa, ab)]
        if not any(ok) and depth > 0:
            return []
        if depth >= 2:
            return []
        za2, aa2 = (za + zb) / 2, (aa + ab) / 2
        return [x for q in ((za, za2, aa, aa2), (za, za2, aa2, ab), (za2, zb, aa, aa2), (za2, zb, aa2, ab))
                for x in boxes(*q, depth + 1)]

    count = 0
    for za, zb in zip(bands, bands[1:]):
        rmax = max(B.r_at(za), B.r_at(zb), B.r_at((za + zb) / 2))
        if rmax < 2:
            continue
        n = max(6, int(math.ceil(math.tau * rmax / size)))
        for i in range(n):
            aa, ab = B.frame.a + math.pi + math.tau * i / n, B.frame.a + math.pi + math.tau * (i + 1) / n
            for qa, qb, ra, rb in boxes(za, zb, aa, ab, 0):
                p00, p01, p10, p11 = B.point(ra, qa), B.point(ra, qb), B.point(rb, qa), B.point(rb, qb)
                c = mul(add(add(p00, p01), add(p10, p11)), .25)
                tan = norm(sub(add(p10, p11), add(p00, p01)))
                up = norm(sub(add(p01, p11), add(p00, p10)))
                nrm = norm(cross(tan, up))
                up = norm(cross(nrm, tan))
                wdt = max(math.dist(p00, p10), math.dist(p01, p11)) + .3
                hgt = max(dot(sub(p01, p00), up), dot(sub(p11, p10), up)) + .3
                # centre the slab on the surface (the chord plane lies inside a convex shell)
                sag = dot(sub(B.point((ra + rb) / 2, (qa + qb) / 2), c), nrm)
                cc = add(c, mul(nrm, sag / 2))
                corners = [add(cc, add(add(mul(tan, sx * wdt / 2), mul(up, sy * hgt / 2)), mul(nrm, sz * .2)))
                           for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
                if min(lay.door_outside(name, q) for q in corners) < .05:
                    continue                 # never reaches into an opening (the portal and the posts close the edge)
                M.collider_box(cc, (wdt, hgt, .4), rot=(tan, up, nrm), building=name)
                count += 1
    # the crown
    zc = bands[-1]
    if B.r_at(zc - .01) < 6:
        M.collider_cylinder((B.c[0], B.c[1], zc - .5), (B.c[0], B.c[1], zc + .1), max(B.r_at(zc - .6), 1.0), building=name)
    return count
