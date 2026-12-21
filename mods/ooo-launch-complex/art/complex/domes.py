"""The bubbles' frame and glass: the Amazon Spheres' two layers on any surface of revolution.

Pattern: a geodesic icosahedron of frequency n (class I) on the unit sphere, its faces turned into pentagons by Conway's
gyro (each triangle becomes three pentagons), so 60 n^2 pentagons; n is chosen per bubble so that a cell is about
frame.cell metres across. Each unit direction is mapped onto the bubble by polar angle (arc length of the profile, so the
egg's cells stay even) and azimuth.

Structure (inside, WhiteSteel, <Name>FrameS<k>): one closed web of bone-like arms. Each cell contributes its half of the
arms around it: a strip from the cell line (the arm's spine, frame.depth deep, frame.nodeDepth at the nodes) to the rim
of its hole, ARC steps at each corner (the fork, rounded with a fillet that grows where the corner is sharp)
and one along each arm. Rhombus section, all normals smooth, so arms read as round bone and swell into the forks.

Glazing (outside, NetGlass, <Name>GlassS<k>): a fan of flat triangular panes per cell. Split edges at cuts and round
the wider observation bay to keep the skin close to the curved steel. Each pane uses the net glass texture, so the net's
bars cost no triangles. Inside the bay the glass meets without bars. The closed skin is frame.glazing.gap thick.

Cuts (plinth, door and neighbours) meet the ring beam, rib, portal or lintel. The frame slides onto the line while
the glass is trimmed to it, so a pane never stretches from one end of an arch to the other.

Also here, because they follow the same surfaces: plinths, ring beams and feet, crown rings, the ribs, walls, doors and
glass where bubbles meet, the VAB arch's outline and the dome wall colliders (tilted boxes 0.4 m thick). Entrances:
shells_entrance.py; the VAB's portal, doors, lights and lettering: shells_vab.py.
"""
import math

import layout as lay
import materials
from layout import add, sub, mul, dot, cross, norm, lerp, length

F = lay.L['frame']
G = F['glazing']
PHI = (1 + 5 ** .5) / 2
ZP = lay.FLOOR + lay.L['plinth']['height']                   # where the frame stands: the plinth's top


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


def relax(pts, pents, rounds=80):
    """Pure gyro leaves one corner of every pentagon straight (two of its edges lie on one geodesic edge). Relaxing each
    point toward the mean of its neighbours on the sphere opens it into the Spheres' irregular pentagons, with a fork at
    every node."""
    nb = [set() for _ in pts]
    for p in pents:
        for k in range(5):
            a, b = p[k], p[(k + 1) % 5]
            nb[a].add(b)
            nb[b].add(a)
    nb = [list(x) for x in nb]
    pts = list(pts)
    for _ in range(rounds):
        new = []
        for i, p in enumerate(pts):
            m = (0.0, 0.0, 0.0)
            for j in nb[i]:
                m = add(m, pts[j])
            m = mul(m, 1 / len(nb[i]))
            new.append(norm(lerp(p, m, .5)))
        pts = new
    return pts, pents


# -- the surfaces ----------------------------------------------------------------------------------------------------------------
def snormal(B, p):
    """Outward unit normal of bubble B at (or near) p, from the implicit surface."""
    dx, dy = p[0] - B.c[0], p[1] - B.c[1]
    if B.kind == 'sphere':
        return norm((dx, dy, p[2] - B.zc))
    h = B.up if p[2] >= B.zb else B.down
    return norm((2 * dx / B.B ** 2, 2 * dy / B.B ** 2, 2 * (p[2] - B.zb) / h ** 2))


def project(B, p):
    """The surface point nearest p (Newton steps along the gradient)."""
    if B.kind == 'sphere':
        c = (B.c[0], B.c[1], B.zc)
        return add(c, mul(norm(sub(p, c)), B.R))
    for _ in range(4):
        dx, dy, dz = p[0] - B.c[0], p[1] - B.c[1], p[2] - B.zb
        h = B.up if dz >= 0 else B.down
        f = (dx * dx + dy * dy) / B.B ** 2 + dz * dz / h ** 2 - 1
        g = (2 * dx / B.B ** 2, 2 * dy / B.B ** 2, 2 * dz / h ** 2)
        p = sub(p, mul(g, f / max(dot(g, g), 1e-12)))
    return p


def z_at_r(B, r):
    """Height of the upper surface at radius r from the axis."""
    if B.kind == 'sphere':
        return B.zc + math.sqrt(B.R ** 2 - r * r)
    return B.zb + B.up * math.sqrt(1 - (r / B.B) ** 2)


def crown(name):
    """(z, radius) of the crown ring's circle on the surface."""
    B = lay.BUBBLES[name]
    r = F['crown']['radius'][name]
    return z_at_r(B, r), r


_ARCH = {}


def arch(A, Bn):
    """The intersection of A and B seen in the wall plane: (origin, along, [(s, point)] sorted by s)."""
    k = (A.name, Bn.name)
    if k not in _ARCH:
        o, along, _ = lay.wall_frame(A, Bn)
        curve = lay.intersection(A, Bn, step=.3)
        pts = sorted(((dot(sub(p, o), along), p) for p in curve), key=lambda x: x[0])
        _ARCH[k] = (o, along, pts)
    return _ARCH[k]


def arch_over(A, Bn, p):
    """The point of the intersection curve straight above p in the wall plane (the region beyond the wall, seen in the
    wall plane, lies under the arch: a vertical move onto it is continuous, so no face spans the doorway)."""
    o, along, pts = arch(A, Bn)
    sv = dot(sub(p, o), along)
    if sv <= pts[0][0]:
        return pts[0][1]
    for (s0, p0), (s1, p1) in zip(pts, pts[1:]):
        if s0 <= sv <= s1:
            return lerp(p0, p1, (sv - s0) / max(s1 - s0, 1e-9))
    return pts[-1][1]


def kept(name, p, with_crown=False):
    g = lay.keep(name, p)
    if with_crown:
        g = min(g, crown(name)[0] - p[2])
    return g


VAB_MARGIN = 2.0                  # the frame ends this far above the VAB's arch, under the portal


def clamp(name, p):
    """Surface point p, or where it lands when moved onto the cut it lies beyond, always straight up (in the wall plane for
    a neighbour), so the move is continuous and a face never spans an opening: onto the plinth's top, the intersection
    with a neighbour, the lintel of a door or the VAB's arch."""
    B = lay.BUBBLES[name]
    for _ in range(6):
        moved = False
        az = math.atan2(p[1] - B.c[1], p[0] - B.c[0])
        if p[2] < ZP - 1e-7:
            p, moved = B.point(az, ZP), True
        for nb in lay.neighbours(name):
            N = lay.BUBBLES[nb]
            if N.outside(p) < -1e-6:
                p, moved = arch_over(B, N, p), True
        if door_clamp_needed(name, p):
            p, moved = door_clamp(name, p), True
        if not moved:
            break
    return p


def door_clamp_needed(name, p, margin=VAB_MARGIN):
    if name == 'vab':
        u, v = lay.BUBBLES['vab'].frame.local(p)
        return u > 0 and p[2] < arch_z(v) + margin - 1e-6
    return lay.door_outside(name, p) < -1e-6


def arch_z(v):
    W, H = lay.VAB_DOOR['width'] / 2, lay.VAB_DOOR['height']
    return lay.FLOOR + H * (1 - min(1.0, (v / W) ** 2)) if abs(v) < W else -1e9


def door_clamp(name, p):
    B = lay.BUBBLES[name]
    if name == 'vab':
        u, v = B.frame.local(p)
        z = arch_z(v) + VAB_MARGIN
        rh = B.r_at(z)
        return B.frame.site(math.sqrt(max(rh * rh - v * v, 0)), v, z)
    az = math.atan2(p[1] - B.c[1], p[0] - B.c[0])
    return B.point(az, lay.FLOOR + lay.ENT['height'])


# -- a bubble's pattern ----------------------------------------------------------------------------------------------------------
class Frame:
    """The pattern mapped onto bubble `name`."""

    def __init__(self, name, n=None):
        self.name = name
        self.B = lay.BUBBLES[name]
        self.spin = self.B.frame.a
        self.n = n or self.choose_n()
        self.dirs, self.pents = relax(*gyro(*geodesic(self.n)))
        self.pos = [self.map(d) for d in self.dirs]
        self.cells, self.bay = self.pents, None
        if name == 'admin':
            self.cells, self.bay = self.observation_bay()

    def observation_bay(self):
        """Open up the fork over the entrance on the pad axis. Keep the original pattern for plinth feet and lights."""
        # Join the three cells at the fork nearest +u above the equator. Their unpaired edges trace the new rim.
        fork = max((i for i, d in enumerate(self.dirs) if d[2] > 0), key=lambda i: self.dirs[i][0])
        edges = {(p[k - 1], v) for p in self.pents if fork in p for k, v in enumerate(p)}
        rim = {a: b for a, b in edges if (b, a) not in edges}
        rest = [p for p in self.pents if fork not in p]
        # Where a branch used to meet two arms, one arc now spans both. Shorten the adjacent cells to match.
        bends = {v for v in rim if sum(v in p for p in rest) == 1}
        bay = []
        v = min(rim)
        for _ in rim:
            if v not in bends:
                bay.append(v)
            v = rim[v]
        return [[v for v in p if v not in bends] for p in rest] + [bay], bay

    def map(self, d):
        return self.B.map_dir(d, self.spin)

    def curve(self, a, b, t):
        """Point t (0..1) along the cell line from point a to b, on the surface."""
        return self.map(norm(lerp(self.dirs[a], self.dirs[b], t)))

    def choose_n(self):
        best = None
        target = F['cell'][self.name]
        for n in range(1, 8):
            dirs, pents = gyro(*geodesic(n))
            pos = [self.B.map_dir(d) for d in dirs]
            sizes = [max(math.dist(pos[i], pos[j]) for i in p for j in p) for p in pents
                     if all(pos[i][2] > lay.FLOOR for i in p)]
            mean = sum(sizes) / len(sizes)
            if best is None or abs(mean - target) < abs(best[1] - target):
                best = (n, mean)
        self.mean_size = best[1]
        return best[0]

    def sector(self, p, count):
        a = (math.atan2(p[1] - self.B.c[1], p[0] - self.B.c[0]) - self.spin) % math.tau
        return min(count - 1, int(a / math.tau * count))


ARC = 4                      # points round each fork's fillet (smooth normals carry the round; 7 cost 40 % more)
SHOULDER = (.62, .62)        # the arm's section: shoulder this far out to the rim, this high of the spine's depth


def ekey(a, b):
    return (a, b) if a < b else (b, a)


def build_frame(M, name):
    """Structure and glazing of one bubble. Returns statistics."""
    fr = Frame(name)
    stats = dict(n=fr.n, mean=round(fr.mean_size, 2))
    stats.update(structure(M, fr))
    stats.update(glazing(M, fr))
    stats['feet'] = feet(M, fr)
    return stats


def structure(M, fr):
    B, name = fr.B, fr.name
    N = F['sectors'][name]
    Name = name.capitalize()
    w = F['arm'][name] / 2
    hd, hn = F['depth'] / 2 * w / .5, F['nodeDepth'] / 2 * w / .5
    fil = F['fillet'] * fr.mean_size
    elen = {}
    for p in fr.cells:
        for k in range(len(p)):
            e = ekey(p[k], p[(k + 1) % len(p)])
            elen[e] = math.dist(fr.pos[e[0]], fr.pos[e[1]])
    ds = {e: min(.3 * L_, fil) for e, L_ in elen.items()}
    spine = {}                                                   # spine points (surface, clamped) by key

    def sample(e, v):
        k = ('e', e, v)
        if k not in spine:
            t = ds[e] / elen[e]
            spine[k] = fr.curve(e[0], e[1], t if v == e[0] else 1 - t)
        return k

    def mid(e):
        k = ('m', e)
        if k not in spine:
            spine[k] = fr.curve(e[0], e[1], .5)
        return k

    cells = []
    for ci, pent in enumerate(fr.cells):
        keys, holes, depth, runs_ = [], [], [], []
        cen = fr.map(norm(sum_pts([fr.dirs[i] for i in pent])))
        for k, v in enumerate(pent):
            vp, vn = pent[k - 1], pent[(k + 1) % len(pent)]
            ep, en = ekey(v, vp), ekey(v, vn)
            kp, kn = sample(ep, v), sample(en, v)
            spine.setdefault(('v', v), fr.pos[v])
            V = fr.pos[v]
            nv = snormal(B, V)

            def tdir(q):
                d = sub(q, V)
                return norm(sub(d, mul(nv, dot(d, nv))))
            e0, e1 = tdir(spine[kp]), tdir(spine[kn])
            alpha = math.acos(max(-1.0, min(1.0, dot(e0, e1))))
            bis = add(e0, e1)
            if length(bis) < 1e-3:
                bis = cross(nv, e0)
            if dot(bis, sub(cen, V)) < 0:
                bis = mul(bis, -1)
            bis = norm(bis)
            d = min(ds[ep], ds[en])
            rho = max(.15, d * math.tan(alpha / 2) - w)
            o = add(V, mul(bis, (w + rho) / math.sin(alpha / 2)))       # the fillet's centre
            r0 = mul(norm(sub(add(V, mul(e0, d)), o)), rho)
            r1 = mul(norm(sub(add(V, mul(e1, d)), o)), rho)
            om = math.acos(max(-1.0, min(1.0, dot(r0, r1) / rho ** 2)))
            ts = [i / (ARC - 1) for i in range(ARC)]
            for t in ts:                                                  # slerp round the fillet
                if om < 1e-4:
                    q = lerp(r0, r1, t)
                else:
                    q = add(mul(r0, math.sin((1 - t) * om) / math.sin(om)), mul(r1, math.sin(t * om) / math.sin(om)))
                holes.append(project(B, add(o, q)))
            keys += [kp] + [('v', v)] * (ARC - 2) + [kn]
            depth += [hd] + [hn] * (ARC - 2) + [hd]
            # the arm's middle, to the next corner
            km = mid(en)
            pm = spine[km]
            nm = snormal(B, pm)
            along = sub(spine[sample(en, vn)], spine[kn])
            inward = sub(cen, pm)
            inward = sub(inward, mul(nm, dot(inward, nm)))
            inward = norm(sub(inward, mul(norm(along), dot(inward, norm(along)))))
            holes.append(project(B, add(pm, mul(inward, w))))
            keys.append(km)
            depth.append(hd)
            runs_.append([('v', v), kn, km, sample(en, vn), ('v', vn)])
        pts = [spine[k] for k in keys] + holes
        flags = [kept(name, p) > 0 for p in pts]
        if not any(flags):
            continue
        m_ = len(keys)
        col_ok = [flags[i] or flags[m_ + i] for i in range(m_)]
        cells.append(dict(i=ci, pent=pent, keys=keys, holes=holes, depth=depth, runs=runs_, ok=col_ok, cut=not all(flags)))
    clamped = {k: clamp(name, p) for k, p in spine.items()}
    owner = {}
    for c in cells:
        c['holes'] = [clamp(name, p) for p in c['holes']]
        c['shoulders'] = [clamp(name, project(B, lerp(clamped[k], h, SHOULDER[0]))) for k, h in zip(c['keys'], c['holes'])]
        ctr = mul(sum_pts([clamped[k] for k in c['keys']]), 1 / len(c['keys']))
        c['sector'] = fr.sector(ctr, N)
        if c['cut']:
            continue
        for k, v in enumerate(c['pent']):
            owner.setdefault(ekey(c['pent'][k - 1], v), []).append(c['sector'])
    verts = {}

    def spine_vert(s, sec, key, hdepth):
        kk = (sec, key)
        if kk not in verts:                      # outer face on the surface, the depth all inside it
            p = clamped[key]
            n = snormal(B, p)
            verts[kk] = (s.vert(p), s.vert(sub(p, mul(n, 2 * hdepth))))
        return verts[kk]

    caps = solo = 0
    for c in cells:
        sec = c['sector']
        with M.piece(f'{Name}FrameS{sec}', 'WhiteSteel', zone=name, smooth=None) as s:
            if c['cut']:                                 # a cut cell is its own closed ring, ended where it is cut away
                local = {}
                sp = []
                for k, d in zip(c['keys'], c['depth']):
                    if k not in local:
                        p = clamped[k]
                        local[k] = (s.vert(p), s.vert(sub(p, mul(snormal(B, p), 2 * d))))
                    sp.append(local[k])
                solo += 1
            else:
                sp = [spine_vert(s, sec, k, d) for k, d in zip(c['keys'], c['depth'])]
            rows = []
            for (co, ci_), h, sh, d in zip(sp, c['holes'], c['shoulders'], c['depth']):
                n = snormal(B, sh)
                rows.append((co, s.vert(sub(sh, mul(n, d * (1 - SHOULDER[1])))), s.vert(sub(h, mul(snormal(B, h), d))),
                             s.vert(sub(sh, mul(n, d * (1 + SHOULDER[1])))), ci_))
            m = len(rows)
            ok = c['ok']
            seg = [ok[i] or ok[(i + 1) % m] for i in range(m)]
            for i in range(m):
                if not seg[i]:
                    continue
                j = (i + 1) % m
                a, b = rows[i], rows[j]
                for r in range(4):
                    if r == 0 and a[0] is b[0]:
                        s.face((a[0], b[1], a[1])).smooth = True
                    elif r == 3 and a[4] is b[4]:
                        s.face((a[3], b[3], a[4])).smooth = True
                    else:
                        s.face((a[r], b[r], b[r + 1], a[r + 1])).smooth = True
                if c['cut'] and a[0] is not b[0]:
                    s.face((a[0], a[4], b[4], b[0])).smooth = False
            if c['cut']:
                for i in range(m):                       # the end of each kept run
                    if seg[i] != seg[i - 1]:
                        r = rows[i]
                        s.face(r if seg[i] else r[::-1]).smooth = False
                continue
            for k, run in enumerate(c['runs']):              # close the arm where no neighbour of this piece goes on
                e = ekey(c['pent'][k], c['pent'][(k + 1) % len(c['pent'])])
                if owner[e].count(sec) > 1:
                    continue
                vs = [verts[(sec, x)] for x in run]
                for a, b in zip(vs, vs[1:]):
                    s.face((a[0], b[0], b[1], a[1])).smooth = True
                caps += 1
    return dict(cells=len(cells), caps=caps, cut=solo)


def sum_pts(ps):
    out = (0.0, 0.0, 0.0)
    for p in ps:
        out = add(out, p)
    return out


def subdivide(tri, n, bay=False):
    """Cut a fan into n x n triangles, each marked if it touches the rim b-c. Keep barycentric positions until
    after the last split, so two half-steps and one full step on the adjacent fan produce the same point."""
    a, b, c = tri

    def at(i, j):
        # A half-width border of framed panels leaves room for the top of the rocket from the outer seats.
        scale = 1 + .5 / (n - 1) if bay and i + j < n else 1
        w = 1 - (i + j) * scale / n, i * scale / n, j * scale / n
        return tuple(w[0] * a[q] + w[1] * b[q] + w[2] * c[q] for q in range(3))

    for i in range(n):
        for j in range(n - i):
            yield [at(i, j), at(i + 1, j), at(i, j + 1)], i + j == n - 1
            if i + j < n - 1:
                yield [at(i + 1, j), at(i + 1, j + 1), at(i, j + 1)], i + j == n - 2


def split_edges(tri, split):
    """Bisect only the marked edges. Both incident panes split together, so the skin never has T-junctions."""
    if not any(split):
        yield tri
        return
    if all(split):
        a, b, c = tri
        ab, bc, ca = lerp(a, b, .5), lerp(b, c, .5), lerp(c, a, .5)
        yield a, ab, ca
        yield ab, b, bc
        yield ca, bc, c
        yield ab, bc, ca
        return
    # Rotate so a-b is split and c-a is whole. Only b-c can need another split.
    i = next(k for k in range(3) if split[k] and not split[k - 1])
    a, b, c = tri[i:] + tri[:i]
    ab = lerp(a, b, .5)
    yield a, ab, c
    if split[(i + 1) % 3]:
        bc = lerp(b, c, .5)
        yield ab, b, bc
        yield ab, bc, c
    else:
        yield ab, b, c


def glazing(M, fr):
    """Flat panes, frame.glazing.offset outside the structure. All fans share the same base pitch per bubble."""
    B, name = fr.B, fr.name
    N = F['sectors'][name]
    Name = name.capitalize()
    off = G['offset']
    sides = []
    for pent in fr.pents[::7]:
        cd = norm(sum_pts([fr.dirs[i] for i in pent]))
        c = fr.map(cd)
        sides += [math.dist(c, fr.pos[i]) for i in pent] + [math.dist(fr.pos[pent[k]], fr.pos[pent[k - 1]]) for k in range(5)]
    sides.sort()
    n = max(1, math.ceil(sides[int(len(sides) * .8)] / G['pane']))
    longest = 0
    cache = {}

    def gpoint(d):
        d = norm(d)
        k = tuple(round(x, 7) for x in d)
        if k not in cache:
            p = fr.map(d)
            # The glass sits outside the steel. Seat it 1 m up inside the VAB portal, below the frame's 2 m cut.
            wall = lay.keep(name, p, z_cut=-1e9) > 0 and (name != 'vab' or not door_clamp_needed(name, p, margin=1.0))
            cache[k] = (add(p, mul(snormal(B, p), off)), p[2] > ZP, wall)
        return cache[k]

    def trim(poly, plane):
        """Intersect a crossing edge on the shell itself. Trace from the same end in both incident panes."""
        flags = [gpoint(d)[plane] for d in poly]
        pts = []
        for i, keep in enumerate(flags):
            if keep != flags[i - 1]:
                a, b = (poly[i], poly[i - 1]) if keep else (poly[i - 1], poly[i])
                for _ in range(18):
                    m = lerp(a, b, .5)
                    if gpoint(m)[plane]:
                        a = m
                    else:
                        b = m
                pts.append(a)
            if keep:
                pts.append(poly[i])
        return pts

    def clipped(tri):
        # Trim the plinth first so a pane spanning two cuts follows their corner, down to the foot of the rib.
        pts = [gpoint(d)[0] for d in trim(trim(tri, 1), 2)]
        for i in range(2, len(pts)):
            yield pts[0], pts[i - 1], pts[i]

    # The launch bay spans three cells. Double its divisions to follow the same curvature and match its neighbours.
    border = {key(lerp(fr.dirs[fr.bay[k - 1]], fr.dirs[v], i / n))
              for k, v in enumerate(fr.bay or []) for i in range(n)}

    def panels(fan, bay):
        for tri, rim in subdivide(fan, 2 * n if bay else n, bay):
            if bay:
                yield tri, not rim
                continue
            corners = [gpoint(d) for d in tri]
            on_bay = [key(d) in border for d in tri]
            split = [not (all(corners[i][1:]) and all(corners[j][1:])) or (on_bay[i] and on_bay[j])
                     or math.dist(corners[i][0], corners[j][0]) > G['pane'] * 1.05
                     for i, j in ((0, 1), (1, 2), (2, 0))]
            for part in split_edges(tri, split):
                yield part, False

    panes = {}
    count = 0
    for cell in fr.cells:
        dirs = [fr.dirs[i] for i in cell]
        cd = norm(sum_pts(dirs))
        # Keep the clear panes in one sector so no dark sector end cap crosses the view.
        bay = cell is fr.bay
        sector = fr.sector(fr.map(cd), N) if bay else None
        for k in range(len(dirs)):
            for tri, clear in panels([cd, dirs[k], dirs[(k + 1) % len(dirs)]], bay):
                for pts in clipped(tri):
                    if length(cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))) < 2e-3:
                        continue
                    ctr = mul(sum_pts(pts), 1 / 3)
                    sec = sector if bay else fr.sector(ctr, N)
                    panes.setdefault(sec, []).append((pts, clear))
                    longest = max(longest, *(math.dist(pts[i - 1], p) for i, p in enumerate(pts)))
                    count += 1
    for k, polys in panes.items():
        with M.piece(f'{Name}GlassS{k}', 'NetGlass', zone=name, smooth=None) as s:
            pane_skin(s, polys, B, G['gap'])
    return dict(panes=count, pane_cut=n, pane_max=round(longest, 2), pane_p80=round(sides[int(len(sides) * .8)] / n, 2))


def key(p):
    return tuple(round(x, 4) for x in p)


def pane_skin(s, panes, B, gap):
    """Flat triangular panes as one closed skin `gap` thick, with matching UVs on both faces of each pane
    and thin faces along the skin's edge on a bar texel."""
    index, pts, tris = {}, [], []
    for pane, clear in panes:
        ids = []
        for p in pane:
            k = key(p)
            if k not in index:
                index[k] = len(pts)
                pts.append(p)
            ids.append(index[k])
        if len(set(ids)) == 3:
            tris.append((ids, clear))
    nrm = [snormal(B, p) for p in pts]
    outer = [s.vert(add(p, mul(n, gap / 2))) for p, n in zip(pts, nrm)]
    inner = [s.vert(sub(p, mul(n, gap / 2))) for p, n in zip(pts, nrm)]
    uv = s.bm.loops.layers.uv.verify()
    # Butt-jointed glass inside the observation bay. Stay inside the clear part of the same atlas
    # on both faces. The surrounding course keeps the full bars and the steel star at each node.
    clear_uv = tuple(lerp(t, (.5, 1 / 3), .18) for t in materials.NET_UV)
    edges = set()
    for (a, b, c), clear in tris:
        UV = clear_uv if clear else materials.NET_UV
        corners = [(a, UV[0]), (b, UV[1]), (c, UV[2])]
        fn = cross(sub(pts[b], pts[a]), sub(pts[c], pts[a]))
        if dot(fn, nrm[a]) < 0:
            corners = [corners[0], corners[2], corners[1]]
        if any((corners[i][0], corners[(i + 1) % 3][0]) in edges for i in range(3)):
            continue                                         # a trimmed pane folded over its neighbour
        f = s.face([outer[i] for i, _ in corners])
        f.smooth = False
        for lp, (_, t) in zip(f.loops, corners):
            lp[uv].uv = t
        f = s.face([inner[i] for i, _ in corners[::-1]])
        f.smooth = False
        for lp, (_, t) in zip(f.loops, corners[::-1]):
            lp[uv].uv = t
        for i in range(3):
            edges.add((corners[i][0], corners[(i + 1) % 3][0]))
    for a, b in edges:
        if (b, a) not in edges:
            f = s.face((outer[b], outer[a], inner[a], inner[b]))
            f.smooth = False
            for lp in f.loops:
                lp[uv].uv = materials.NET_BAR_UV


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


def inner_depth(name):
    """How deep the structure reaches inside the surface (at the forks)."""
    return F['nodeDepth'] * F['arm'][name] / 2 / .5


def plinth(M, name, paved):
    """The concrete ring the frame stands on, cut at the doors and where a neighbour begins, with the white ring beam the
    frame and the glass land in, and a steel shoe under every arm that reaches it; hull colliders in 6 m runs."""
    B = lay.BUBBLES[name]
    P = lay.L['plinth']
    top = ZP
    r = B.r_at(top)
    ri, ro, rh = F['ringBeam']
    a0 = B.frame.a + math.pi                                 # start opposite the axis: the door never straddles it
    ok = (lambda a: lay.keep(name, B.point(a, top - .2), z_cut=-1e9) > 0)
    for b0, b1 in runs(ok, a0, a0 + math.tau, math.radians(1.5)):
        n = max(8, int((b1 - b0) / math.tau * 96))
        with M.piece(f'{name.capitalize()}Plinth', 'CastConcrete', zone=name) as s:
            # Clip the intersecting plinths together across all four domes, matching visible and physical paving.
            k = max(1, int(math.ceil((b1 - b0) * r / 6)))
            for i in range(k):
                c0, c1 = b0 + (b1 - b0) * i / k, b0 + (b1 - b0) * (i + 1) / k
                outline = [(B.c[0] + radius * math.cos(a), B.c[1] + radius * math.sin(a))
                           for a in (c0, c1) for radius in (r - P['inside'], r + P['outside'])]
                for part in paved.claim(outline, -.15, top):
                    s.prism_z(part, -.15, top)
                    M.collider_hull([(x, y, z) for x, y in part for z in (-.15, top)], building=name)
            # a chamfered drip edge on the outside
            s.ring(B.c, r + P['outside'], r + P['outside'] + .12, -.15, top - .35, b0, b1, n=round(n * math.tau / (b1 - b0)))
        with M.piece(f'{name.capitalize()}RingBeam', 'WhiteSteel', zone=name) as s:
            loops = []
            for i in range(n + 1):
                a = b0 + (b1 - b0) * i / n
                c, sn = math.cos(a), math.sin(a)
                rr = [(r - inner_depth(name) - ri, top), (r + ro, top), (r + ro, top + rh * .55), (r + ro - .12, top + rh),
                      (r - inner_depth(name) - ri + .1, top + rh), (r - inner_depth(name) - ri, top + rh * .7)]
                loops.append([(B.c[0] + q * c, B.c[1] + q * sn, z) for q, z in rr])
            s.rings(loops)


def feet(M, fr):
    """A cast steel shoe where an arm comes down onto the ring beam: the arm's spread, tapering up into it."""
    B, name = fr.B, fr.name
    w = F['arm'][name] / 2
    dep = inner_depth(name)
    ri, ro, rh = F['ringBeam']
    beam_r = B.r_at(ZP)
    beam_top = ZP + rh
    count = 0
    seen = set()
    for p in fr.pents:
        for k in range(5):
            a, b = p[k], p[(k + 1) % 5]
            if (min(a, b), max(a, b)) in seen:
                continue
            seen.add((min(a, b), max(a, b)))
            pa, pb = fr.pos[a], fr.pos[b]
            if (pa[2] - beam_top) * (pb[2] - beam_top) >= 0:
                continue
            lo, hi = (0.0, 1.0) if pa[2] < pb[2] else (1.0, 0.0)
            for _ in range(30):
                m = (lo + hi) / 2
                if fr.curve(a, b, m)[2] < beam_top:
                    lo = m
                else:
                    hi = m
            q = fr.curve(a, b, lo)
            if lay.keep(name, q, z_cut=-1e9) < 1.0:
                continue
            up = fr.curve(a, b, min(1.0, max(0.0, lo + (.05 if hi > lo else -.05))))
            n = snormal(B, q)
            t = norm(sub(up, q))
            side = norm(cross(n, t))
            base = add(q, mul(n, -dep / 2))
            topc = add(base, mul(t, 1.6))
            # Seat the shoes on the horizontal ring beam, even when the arm
            # arrives at a steep angle. Only their upper joint follows the arm.
            radial = norm((q[0] - B.c[0], q[1] - B.c[1], 0))
            tangent = (-radial[1], radial[0], 0)
            inside, outside = beam_r - dep - ri + .1, beam_r + ro - .12
            half_depth = min(dep * .62, (outside - inside) / 2 - .04)
            radius = dot(sub(base, (*B.c, 0)), radial)
            radius = max(inside + half_depth, min(outside - half_depth, radius))
            seat = add((*B.c, beam_top), mul(radial, radius))
            pts = [add(seat, add(mul(tangent, i * w * 1.9), mul(radial, j * half_depth)))
                   for i in (-1, 1) for j in (-1, 1)]
            upper = [add(topc, add(mul(side, i * w * 1.05), mul(n, j * dep * .5)))
                     for i in (-1, 1) for j in (-1, 1)]
            pts += [(x, y, max(z, beam_top + .12)) for x, y, z in upper]
            with M.piece(f'{name.capitalize()}Feet', 'WhiteSteel', zone=name) as s:
                s.hull(pts)
            count += 1
    return count


def crown_ring(M, name):
    """The crown at the top of a bubble: a deep ring of white plate where the arms end, a small inner ring and six spokes,
    floodlights on the ring."""
    B = lay.BUBBLES[name]
    zc, rc = crown(name)
    W, D = F['crown']['section']
    dep = inner_depth(name)
    Name = name.capitalize()
    n = 48

    def ring_loops(r_c, z_c, wid, d0, d1, count):
        loops = []
        for i in range(count):
            a = math.tau * i / count
            p = B.point(a, z_c) if r_c is None else (B.c[0] + r_c * math.cos(a), B.c[1] + r_c * math.sin(a), z_c)
            p = project(B, p)
            nn = snormal(B, p)
            tan = (-math.sin(a), math.cos(a), 0.0)
            mer = norm(cross(nn, tan))                             # along the surface, up the meridian
            loops.append([add(p, add(mul(mer, m_ * wid / 2), mul(nn, -d))) for m_, d in
                          ((-1, d0), (1, d0), (1, d1 * .85), (.7, d1), (-.7, d1), (-1, d1 * .85))])
        return loops

    with M.piece(f'{Name}Crown', 'WhiteSteel', zone=name) as s:
        loops = ring_loops(None, zc, W, -.05, dep + D * .4, n)
        vs = s.rings(loops + loops[:1], cap0=False, cap1=False)
        ri = rc * F['crown']['inner']
        zi = z_at_r(B, ri)
        loops = ring_loops(ri, zi, W * .6, -.05, D, 24)
        s.rings(loops + loops[:1], cap0=False, cap1=False)
        for k in range(6):
            a = math.tau * (k + .5) / 6
            p0 = project(B, (B.c[0] + (rc - W * .3) * math.cos(a), B.c[1] + (rc - W * .3) * math.sin(a), zc))
            p1 = project(B, (B.c[0] + (ri + W * .2) * math.cos(a), B.c[1] + (ri + W * .2) * math.sin(a), zi))
            path = [project(B, lerp(p0, p1, t)) for t in (0, .33, .66, 1)]
            path = [sub(q, mul(snormal(B, q), D * .45)) for q in path]
            up = [snormal(B, q) for q in path]
            s.sweep(path, [(-.22, -.3), (.22, -.3), (.22, .3), (-.22, .3)], up)
    # floodlights hung under the ring, aimed down to the floor
    lights = 4 if name != 'vab' else 6
    for k in range(lights):
        a = math.tau * (k + .25) / lights
        p = project(B, (B.c[0] + rc * math.cos(a), B.c[1] + rc * math.sin(a), zc))
        p = sub(p, mul(snormal(B, p), dep + D * .4 + .5))
        with M.piece(f'{Name}CrownLamps', 'GreySteel', zone=name) as s:
            s.box((p[0] - .35, p[1] - .35, p[2] - .2), (p[0] + .35, p[1] + .35, p[2] + .45))
            s.cylinder((p[0], p[1], p[2] - .2), (p[0], p[1], p[2] - .75), .42, 12)
        M.light('spot', (p[0], p[1], p[2] - .8), dir=(B.c[0] - p[0], B.c[1] - p[1], -(p[2] - lay.FLOOR) * 2.5),
                range=(p[2] - lay.FLOOR) * 1.4, outer=55, inner=35, intensity=2500 if name == 'vab' else 1500, when='indoor')


def rib_section(A, Bn, p):
    """Outward direction of the rib at curve point p (in the wall plane) and the frame across it."""
    return norm(add(snormal(A, p), snormal(Bn, p)))


def rib_loops(loops, tolerance=.025):
    """Keep the longest spans whose edges follow every sampled profile point within tolerance.
    Test the full section since it turns with the curve. The fine curve still defines glass and collision."""
    def fits(a, b):
        for p, q, *inside in zip(loops[a], loops[b], *loops[a + 1:b]):
            delta = sub(q, p)
            length2 = max(dot(delta, delta), 1e-12)
            for v in inside:
                t = max(0, min(1, dot(sub(v, p), delta) / length2))
                if math.dist(v, lerp(p, q, t)) > tolerance:
                    return False
        return True

    kept = [loops[0]]
    start = 0
    for end in range(2, len(loops)):
        if not fits(start, end):
            start = end - 1
            kept.append(loops[start])
    return kept + [loops[-1]]


def portal_wall(M, a, b):
    """Where bubbles a and b meet: a heavy arched rib of round section along the true intersection, standing on two
    footings; below portalWall.top a wall with one wide doorway, its leaves slid open; clear glass up to the rib (large
    panes on thin mullions) where glassAbove lists the pair."""
    A, Bb = lay.BUBBLES[a], lay.BUBBLES[b]
    W = lay.L['portalWall']
    curve = lay.intersection(A, Bb)
    o, along, normal = lay.wall_frame(A, Bb)
    tag = f'{a.capitalize()}{b.capitalize()}'
    rw, rd = W['rib']
    dep = max(inner_depth(a), inner_depth(b))
    out_c, rad_o = (G['offset'] + .35 - dep - .25) / 2, (G['offset'] + .35 + dep + .25) / 2
    prof = [(math.cos(t) * rad_o + out_c, math.sin(t) * rw / 2) for t in (math.tau * i / 12 for i in range(12))]
    with M.piece(f'Rib{tag}', 'WhiteSteel', zone=a, smooth=60) as s:
        loops = []
        for i, p in enumerate(curve):
            q = curve[min(i + 1, len(curve) - 1)]
            r_ = curve[max(i - 1, 0)]
            tan = norm(sub(q, r_))
            outw = rib_section(A, Bb, p)
            outw = norm(sub(outw, mul(tan, dot(outw, tan))))
            acr = norm(cross(tan, outw))
            loops.append([add(p, add(mul(outw, x), mul(acr, y))) for x, y in prof])
        s.rings(rib_loops(loops))
        # footings: a cast shoe on a concrete block at each foot
    for p in (curve[0], curve[-1]):
        with M.piece(f'Rib{tag}', 'WhiteSteel', zone=a, smooth=60) as s:
            s.obox((p[0], p[1], lay.FLOOR + .5), mul(normal, rw * .9), mul(along, rd * .8 + .3), (0, 0, .5))
        with M.piece(f'Rib{tag}Footing', 'CastConcrete', zone=a) as s:
            s.obox((p[0], p[1], (lay.FLOOR - .15) / 2 + .05), mul(normal, rw + .5), mul(along, rd + .9), (0, 0, (lay.FLOOR + .15) / 2 + .05))
        M.collider_box((p[0], p[1], lay.FLOOR / 2 + .25), (2 * rd + 1.8, 2 * rw + 1.0, lay.FLOOR + .9),
                       rot=(along, normal, (0, 0, 1)), building=a)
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
    # a white cap on the wall, a white frame round the doorway, the two leaves slid open beside it
    with M.piece(f'Wall{tag}Trim', 'WhiteSteel', zone=a, interior=True) as s:
        for sgn in (-1, 1):
            e = abs(edge_s(sgn, top)) - .35
            s.obox(at(sgn * (dw + e) / 2, top + .08), mul(along, (e - dw) / 2 + .2), mul(normal, t2 + .06), (0, 0, .1))
            s.obox(at(sgn * (dw + .12), (lay.FLOOR + dh) / 2), mul(along, .14), mul(normal, t2 + .08), (0, 0, (dh - lay.FLOOR) / 2 + .14))
        s.obox(at(0, top + .08), mul(along, dw + .2), mul(normal, t2 + .06), (0, 0, .1))
        s.obox(at(0, dh + .07), mul(along, dw + .26), mul(normal, t2 + .08), (0, 0, .14))
    lw, lt = dw + .1, .07
    for sgn in (-1, 1):
        c = add(at(sgn * (dw + lw / 2 + .2), lay.FLOOR + (dh - lay.FLOOR) / 2), mul(normal, -(t2 + .12)))
        with M.piece(f'Wall{tag}Doors', 'GreySteel', zone=a, interior=True) as s:
            hx, hz = lw / 2, (dh - lay.FLOOR) / 2 - .02
            for dx, dz, ex, ez in ((-hx + .05, 0, .05, hz), (hx - .05, 0, .05, hz), (0, hz - .05, hx, .05), (0, -hz + .07, hx, .07),
                                   (0, -.25, hx, .035)):
                s.obox(add(c, add(mul(along, dx), (0, 0, dz))), mul(along, ex), mul(normal, lt), (0, 0, ez))
        with M.piece(f'Wall{tag}DoorGlass', 'Glass', zone=a, interior=True, smooth=None) as s:
            s.obox(c, mul(along, lw / 2 - .08), mul(normal, .015), (0, 0, (dh - lay.FLOOR) / 2 - .1))
    for sgn in (-1, 1):
        for z0, z1 in ((lay.FLOOR, (lay.FLOOR + top) / 2), ((lay.FLOOR + top) / 2, top)):
            e = min(abs(edge_s(sgn, z0)), abs(edge_s(sgn, z1))) - .3
            M.collider_box(at(sgn * (dw + e) / 2, (z0 + z1) / 2), (e - dw, W['thickness'], z1 - z0),
                           rot=(along, normal, (0, 0, 1)), building=a)
    M.collider_box(at(0, (dh + top) / 2), (2 * dw + .6, W['thickness'], top - dh), rot=(along, normal, (0, 0, 1)), building=a)
    if [a, b] in W['glassAbove']:
        glass_above(M, a, tag, curve, top, edge_s, at, along, normal)


def glass_above(M, a, tag, curve, top, edge_s, at, along, normal, bay=5.0, band=12.0):
    """Clear glass from the wall up to the rib: panes `bay` wide between thin mullions, a slim transom every `band` metres."""
    zt = max(p[2] for p in curve) - .5
    zs = [top + (zt - top) * (1 - (1 - i / 60) ** 2) for i in range(61)]
    outline = [(edge_s(-1, z) + .3, z) for z in zs] + [(edge_s(1, z) - .3, z) for z in zs[::-1]]
    s0, s1 = min(x for x, _ in outline), max(x for x, _ in outline)
    cuts = [s0 + (s1 - s0) * i / max(1, round((s1 - s0) / bay)) for i in range(max(1, round((s1 - s0) / bay)) + 1)]

    def clip(poly, lo, hi):
        poly = lay.clip_halfplane(poly, (1, 0), hi)
        return lay.clip_halfplane(poly, (-1, 0), -lo) if poly else poly

    for lo, hi in zip(cuts, cuts[1:]):
        part = clip(outline, lo, hi)
        if len(part) < 3:
            continue
        zmax = max(z for _, z in part)
        with M.piece(f'Glass{tag}', 'Glass', zone=a, smooth=None) as s:
            loops = [[add(at(sv, z), mul(normal, t)) for sv, z in part] for t in (-.015, .015)]
            s.rings(loops)
        with M.piece(f'Glass{tag}Mullions', 'GreySteel', zone=a) as s:
            if hi < cuts[-1] - .01:
                zm = min(zmax, max(z for sv, z in clip(outline, hi - .05, hi + .05)) if clip(outline, hi - .05, hi + .05) else zmax)
                s.obox(at(hi, (top + zm) / 2), mul(along, .07), mul(normal, .2), (0, 0, (zm - top) / 2))
            zb = top + band
            while zb < zmax - 1:
                xs = [sv for sv, z in clip(outline, lo, hi)]
                lo2 = max(lo, edge_s(-1, zb) + .3)
                hi2 = min(hi, edge_s(1, zb) - .3)
                if hi2 - lo2 > .3:
                    s.obox(at((lo2 + hi2) / 2, zb), mul(along, (hi2 - lo2) / 2), mul(normal, .12), (0, 0, .06))
                zb += band
    with M.piece(f'Glass{tag}Mullions', 'GreySteel', zone=a) as s:
        s.obox(at(0, top + .2), mul(along, (s1 - s0) / 2), mul(normal, .16), (0, 0, .1))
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
