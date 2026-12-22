"""Mesh kit for the Baja wheels: closed solids with their own hand-laid UV islands, all packed at one texel density.

Space: the wheel's own, as Blender shows it. +x is the axle (outboard), a point at radius r and angle t about it is
(x, r cos t, r sin t); t runs counter-clockwise seen from outboard. The origin is the wheel's middle (the pivot).

Every face carries a UV in metres in one of many islands (strips of a sweep, sectors of a turned part, block tops);
pack() lays all of them out without overlaps, so nothing goes through Blender's unwrapping. Each corner also carries
two vectors the surfaces read while baking (keep strips them): 'loc', the position inside the piece in metres
(along, across, through), and 'meta': (a random number per piece, what kind of face it is, free).
"""
import math
import random

import bmesh
import bpy
import numpy as np

TAU = math.tau


def polar(r, x, t):
    return (x, r * math.cos(t), r * math.sin(t))


def sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def add(a, b, k=1.):
    return (a[0] + b[0] * k, a[1] + b[1] * k, a[2] + b[2] * k)


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def unit(a):
    k = math.sqrt(a[0] ** 2 + a[1] ** 2 + a[2] ** 2) or 1.
    return (a[0] / k, a[1] / k, a[2] / k)


def dist(a, b):
    return math.dist(a, b)


def lerp(a, b, f):
    return a + (b - a) * f


def offset(poly, d):
    """A closed 2D outline (counter-clockwise) moved outward by d with mitred corners (inward for d < 0)."""
    out = []
    n = len(poly)
    for i in range(n):
        ax, ay = poly[i - 1]
        bx, by = poly[i]
        cx, cy = poly[(i + 1) % n]
        e0, e1 = math.hypot(bx - ax, by - ay), math.hypot(cx - bx, cy - by)
        n0 = ((by - ay) / e0, -(bx - ax) / e0)
        n1 = ((cy - by) / e1, -(cx - bx) / e1)
        k = max(1 + n0[0] * n1[0] + n0[1] * n1[1], .35)
        out.append((bx + d * (n0[0] + n1[0]) / k, by + d * (n0[1] + n1[1]) / k))
    return out


class Kit:
    def __init__(self, seed=1):
        self.v = []
        self.groups = 0
        self.f = []                   # (vertex ids, slot, island, uvs, locs, meta, group: its inner edges shade smooth)
        self.islands = []             # density factor of each
        self.rng = random.Random(seed)
        self.slot = ''
        self.piece()
        self.weld = {}

    def piece(self, rnd=None):
        """Start a new piece: a fresh random number and no shared vertices with what came before."""
        self.rnd = self.rng.random() if rnd is None else rnd
        self.weld = {}
        return self.rnd

    def vert(self, p):
        key = (round(p[0], 6), round(p[1], 6), round(p[2], 6))
        i = self.weld.get(key)
        if i is None:
            i = self.weld[key] = len(self.v)
            self.v.append(p)
        return i

    def island(self, density=1.):
        self.islands.append(density)
        return len(self.islands) - 1

    def face(self, pts, uvs, island, locs=None, kind=0., free=0., slot=None, group=0):
        ids = [self.vert(p) for p in pts]
        keep = [i for i in range(len(ids)) if ids[i] != ids[i - 1]]
        if len(keep) < 3:
            return
        locs = locs or [(u, v, 0.) for u, v in uvs]
        self.f.append(([ids[i] for i in keep], slot or self.slot, island, [uvs[i] for i in keep], [locs[i] for i in keep],
                       (self.rnd, kind, free), group))

    # -- solids ------------------------------------------------------------------------------------------------------
    def hidden(self, pts, kind=9.):
        """A face nobody sees (a block's underside, a buried end): it only closes the shell, so it takes a tiny island."""
        isl = self.island(1.)
        n = len(pts)
        self.face(pts, [(.0016 * math.cos(TAU * i / n), .0016 * math.sin(TAU * i / n)) for i in range(n)], isl, kind=kind)

    def sweep(self, rings, locs=None, density=1., caps=(True, True), kinds=None, closed=False, cap_hidden=(False, False),
              cap_kind=1., cuts=1, strips=None):
        """Quads between consecutive rings of points (each ring closed). The sides unroll into one island: u along, v
        round the ring. locs[i][j] gives 'loc' at ring i, point j; kinds[j] the kind of the face from point j to j+1.
        cuts splits the length into that many islands, strips the way round: (first point, how many, density) each."""
        m, n = len(rings), len(rings[0])
        last = m if closed else m - 1
        ring = lambda i: rings[i % m]
        mid = [tuple(sum(p[k] for p in r) / n for k in range(3)) for r in rings]
        u = [0.]
        for i in range(last):
            u.append(u[-1] + max(sum(dist(ring(i)[j], ring(i + 1)[j]) for j in range(n)) / n, 1e-5))
        v = [0.]
        for j in range(n):
            v.append(v[-1] + max(max(dist(r[j], r[(j + 1) % n]) for r in rings), 1e-5))
        per = max(1, math.ceil(last / cuts))
        strip_of = {j: q for q, (j0, cnt, _) in enumerate(strips or [(0, n, 1.)]) for j in range(j0, j0 + cnt)}
        for i in range(last):
            if i % per == 0:
                isls = [self.island(density * d) for _, _, d in strips or [(0, n, 1.)]]
            for j in range(n):
                isl = isls[strip_of[j]]
                k = (j + 1) % n
                corners = ((i, j, j), (i + 1, j, j), (i + 1, k, j + 1), (i, k, j + 1))
                self.face([ring(a)[b] for a, b, _ in corners], [(u[a], v[c]) for a, _, c in corners], isl,
                          [locs[a % m][b] for a, b, _ in corners] if locs else None, kinds[j] if kinds else 0.)
        if closed:
            return
        for which, i in ((0, 0), (1, m - 1)):
            if not caps[which]:
                continue
            pts = rings[i] if which else rings[i][::-1]
            if cap_hidden[which]:
                self.hidden(pts)
                continue
            o = pts[0]
            e = unit(sub(pts[1], o))
            nrm = (0., 0., 0.)
            for a, b in zip(pts, pts[1:] + pts[:1]):
                nrm = add(nrm, cross(sub(a, mid[i]), sub(b, mid[i])))
            w = cross(unit(nrm), e)
            uv = [(sum(x * y for x, y in zip(sub(p, o), e)), sum(x * y for x, y in zip(sub(p, o), w))) for p in pts]
            lc = (locs[i] if which else locs[i][::-1]) if locs else None
            self.face(pts, uv, self.island(density), lc, cap_kind)

    def revolve(self, loop, n, density=1., cuts=4, kinds=None, bands=None, hidden=(), loc_r=None, dense=None, drop=None):
        """A turned ring: a closed loop of (x, r) points once round in n steps. It unrolls into cuts sectors; bands
        lists the loop indices where a new strip starts, hidden the segments nobody sees, dense {strip start: extra density}. Hidden segments are left out of the mesh unless drop names fewer of them."""
        m = len(loop)
        bands = sorted(set(bands or [0]))
        strips = [[(b + i) % m for i in range((bands[(q + 1) % len(bands)] - b) % m or m)] for q, b in enumerate(bands)]
        cum = [0.]
        for k in range(m):
            a, b = loop[k], loop[(k + 1) % m]
            cum.append(cum[-1] + math.hypot(a[0] - b[0], a[1] - b[1]))
        per = math.ceil(n / cuts)
        for strip in strips:
            for part in ([k for k in strip if k not in hidden], [k for k in strip if k in hidden]):
                if not part:
                    continue
                buried = part[0] in hidden
                gone = part[0] in (hidden if drop is None else drop)
                r_ref = loc_r or max(max(loop[k][1], loop[(k + 1) % m][1]) for k in part)
                for c in range(0, n, per):
                    isl = self.island(density * (.12 if buried else (dense or {}).get(strip[0], 1.)))
                    for i in range(c, min(n, c + per)):
                        for k in part:
                            q = ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))
                            base = cum[k] if cum[k] >= cum[strip[0]] else cum[k] + cum[-1]
                            seg = cum[k + 1] - cum[k]
                            self.face([polar(loop[b % m][1], loop[b % m][0], TAU * (a % n) / n) for a, b in q],
                                      [(TAU * a / n * r_ref, base + (seg if b > k else 0.)) for a, b in q], isl,
                                      [(TAU * a / n * r_ref, loop[b % m][0], loop[b % m][1]) for a, b in q],
                                      9. if gone else (kinds[k] if kinds else 0.) % 9.)

    def block(self, outline, at, h, chamfer=.0015, draft=.0022, sink=.003, density=1., side_density=.62, kind=0.):
        """A moulded block: a 2D outline (counter-clockwise, metres) standing on a surface. at(a, b, h) maps the outline's
        plane and a height to a point. Its top and chamfer are one island, its sides a strip, the foot is hidden."""
        n = len(outline)
        foot = offset(outline, draft)
        top = offset(outline, -chamfer)
        P0 = [at(a, b, -sink) for a, b in foot]
        P1 = [at(a, b, h - chamfer) for a, b in outline]
        P2 = [at(a, b, h) for a, b in top]
        isl = self.island(density)
        self.face(P2, top, isl, [(a, b, h) for a, b in top], kind)
        strip = self.island(density * side_density)
        s = 0.
        for i in range(n):
            j = (i + 1) % n
            self.face([P1[i], P1[j], P2[j], P2[i]], [outline[i], outline[j], top[j], top[i]], isl,
                      [(*outline[i], h - chamfer), (*outline[j], h - chamfer), (*top[j], h), (*top[i], h)], kind + 1.)
            ln = math.hypot(outline[j][0] - outline[i][0], outline[j][1] - outline[i][1])
            self.face([P0[i], P0[j], P1[j], P1[i]], [(s, 0.), (s + ln, 0.), (s + ln, h + sink), (s, h + sink)], strip,
                      [(*foot[i], 0.), (*foot[j], 0.), (*outline[j], h - chamfer), (*outline[i], h - chamfer)], kind + 2.)
            s += ln
        self.hidden(P0[::-1])

    def hexhead(self, p, axis, r, h=None, chamfer=True, phase=0., density=1.5, light=False, top=.875):
        """The one fastener of both wheels: the mod's shared solid hex head (HexHead304: 12 mm over the corners, 6.35 mm high,
        a 0.75 mm chamfer), scaled to corner radius r and height h, on a face at p with axis out of the face. Chamfered 28
        triangles; 16 when the chamfer and the barrel are one taper, for small heads and ones deep inside. The underside is
        left out. Unfolded like a paper cup pressed flat. light: top and six straight sides, the chamfer comes from the bake.
        top: how far the head tapers; one that is seen in a normal map alone needs sides that lean, or it has none."""
        n, h = 6, h or r * 1.058
        d = unit(axis)
        u = unit(cross((1., 0., 0.) if abs(d[0]) < .9 else (0., 1., 0.), d))
        w = cross(d, u)
        levels = [(-min(.001, h * .2), r)] + ([(h - .15 * r, r)] if chamfer else []) + [(h, r if light else r * top)]
        cs = [(math.cos(phase + TAU * i / n), math.sin(phase + TAU * i / n)) for i in range(n)]
        rings = [[add(add(add(p, d, z), u, rr * c), w, rr * s) for c, s in cs] for z, rr in levels]
        flat = [levels[-1][1]]                                  # unfolded radius of each ring, from the top out
        for a, b in zip(levels[::-1], levels[::-1][1:]):
            flat.append(flat[-1] + math.hypot(a[0] - b[0], a[1] - b[1]))
        flat = flat[::-1]
        isl = self.island(density)
        for k in range(len(levels) - 1):
            for i in range(n):
                j = (i + 1) % n
                self.face([rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]],
                          [(cs[q][0] * flat[m], cs[q][1] * flat[m]) for q, m in ((i, k), (j, k), (j, k + 1), (i, k + 1))], isl)
        self.face(rings[-1], [(c * flat[-1], s * flat[-1]) for c, s in cs], isl)
        self.hidden(rings[0][::-1])
        self.heads = getattr(self, 'heads', {})
        self.heads[28 if chamfer else 16] = self.heads.get(28 if chamfer else 16, 0) + 1

    def prism(self, outline, at, h, sink=.003, density=1., side_density=.62):
        """The light twin of block(): its outline straight up, a top and sides."""
        n = len(outline)
        P0, P1 = [[at(a, b, z) for a, b in outline] for z in (-sink, h)]
        self.face(P1, outline, self.island(density))
        strip, s = self.island(density * side_density), 0.
        for i in range(n):
            j = (i + 1) % n
            ln = math.hypot(outline[j][0] - outline[i][0], outline[j][1] - outline[i][1])
            self.face([P0[i], P0[j], P1[j], P1[i]], [(s, 0.), (s + ln, 0.), (s + ln, h + sink), (s, h + sink)], strip)
            s += ln
        self.hidden(P0[::-1])

    def plate(self, c, ex, ey, ez, density=1.):
        """The light twin of slab(): five faces of a box, folded out round its top."""
        lx, ly, lz = [math.sqrt(sum(q * q for q in e)) for e in (ex, ey, ez)]
        sq = ((-1, -1), (1, -1), (1, 1), (-1, 1))
        P0, P1 = [[add(add(add(c, ex, a), ey, b), ez, z) for a, b in sq] for z in (0., 1.)]
        isl = self.island(density)
        T = [(a * lx, b * ly) for a, b in sq]
        self.face(P1, T, isl)
        for i, (a, b) in enumerate(((0., -1.), (1., 0.), (0., 1.), (-1., 0.))):
            j = (i + 1) % 4
            out = lambda q: (T[q][0] + a * lz, T[q][1] + b * lz)
            self.face([P0[i], P0[j], P1[j], P1[i]], [out(i), out(j), T[j], T[i]], isl)
        self.hidden(P0[::-1])

    def slab(self, c, ex, ey, ez, chamfer=.0015, density=1., kind=0., hide_foot=True):
        """A plate with a chamfered top: centre of its foot, half axes ex and ey, full height ez."""
        lx, ly, lz = math.sqrt(sum(q * q for q in ex)), math.sqrt(sum(q * q for q in ey)), math.sqrt(sum(q * q for q in ez))
        ux, uy, uz = unit(ex), unit(ey), unit(ez)
        ch = min(chamfer, lx * .5, ly * .5, lz * .5)
        ring = lambda ax, ay, z: [add(add(add(c, ux, a * ax), uy, b * ay), uz, z) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        P0, P1, P2 = ring(lx, ly, 0.), ring(lx, ly, lz - ch), ring(lx - ch, ly - ch, lz)
        isl = self.island(density)
        q = lambda ax, ay: [(-ax, -ay), (ax, -ay), (ax, ay), (-ax, ay)]
        T, S, F = q(lx - ch, ly - ch), q(lx, ly), q(lx + lz, ly + lz)
        self.face(P2, T, isl, [(*t, lz) for t in T], kind)
        for i in range(4):
            j = (i + 1) % 4
            self.face([P1[i], P1[j], P2[j], P2[i]], [S[i], S[j], T[j], T[i]], isl, [(*S[i], lz), (*S[j], lz), (*T[j], lz), (*T[i], lz)], kind)
            mid = lambda k: (F[k][0], F[k][1])
            self.face([P0[i], P0[j], P1[j], P1[i]], [mid(i), mid(j), S[j], S[i]], isl,
                      [(*S[i], 0.), (*S[j], 0.), (*S[j], lz), (*S[i], lz)], kind)
        if hide_foot:
            self.hidden(P0[::-1])
        else:
            self.face(P0[::-1], S[::-1], self.island(density), [(*s, 0.) for s in S[::-1]], kind)

    def windows(self, count, r0, r1, front, thick, window, lip=.010, pocket=.004, chamfer=.0016, phase=0., per=5,
                density=1., wall_density=1., back_density=.8, light=False):
        """A machined disc with count windows between spokes. front(r) is the outboard face's x, thick(r) its thickness,
        window = (r inner, r outer, spoke width, corner radius). A raised lip runs round each window and the metal between
        the lips is milled pocket deep, which leaves I-section spokes. Inner and outer edges are buried in hub and rim.
        light: lips, pocket wall and chamfers are left to the bake; the spokes stay hollowed towards their middle."""
        wr0, wr1, spoke, cr = window
        half = math.pi / count

        def ring(d):
            """The window's outline moved out by d: (r, angle from the sector's middle)."""
            pts = []
            a, b = wr0 - d, wr1 + d
            c = max(cr + d, .002)
            for cr_, ct, q0 in ((b - c, 1, 0.), (a + c, 1, 90.), (a + c, -1, 180.), (b - c, -1, 270.)):
                for i in range(per):
                    g = math.radians(q0 + 90. * i / (per - 1))
                    r = cr_ + c * math.cos(g)
                    edge = half * r - spoke / 2 + d                    # half width of the window at this radius, metres
                    pts.append((r, (ct * (edge - c) + c * math.sin(g)) / r))
            return pts

        base = ring(0.)
        rim = []
        for q in range(4):
            for i in range(per):
                r, t = base[q * per + i]
                sg = 1 if q in (0, 1) else -1
                rr = r1 if q in (0, 3) else r0
                j = i if q in (0, 2) else per - 1 - i                  # 0: on the arc end, per-1: on the spoke end
                m = (per - 1) // 2
                rim.append((rr, t) if j < m else ((rr, sg * half) if j == m else (r, sg * half)))
        n = len(base)
        pos = lambda q, a, back, dx: polar(q[0], (front(q[0]) - (thick(q[0]) if back else 0.)) + dx, a + q[1])
        for k in range(count):
            a = phase + TAU * k / count
            L0, L1, L2 = ring(lip + pocket * .5), ring(lip), ring(chamfer)
            stack = [(rim, 0, -pocket), (L0, 0, -pocket), (L1, 0, 0.), (L2, 0, 0.), (base, 0, -chamfer),
                     (base, 1, chamfer), (L2, 1, 0.), (rim, 1, 0.)]
            runs = (0, 4, density), (4, 5, wall_density), (5, 7, back_density)
            if light:
                stack = [(rim, 0, -pocket), (base, 0, 0.), (base, 1, 0.), (rim, 1, 0.)]
                runs = (0, 1, density), (1, 2, wall_density), (2, 3, back_density)
            wall = runs[1][0]
            for lo, hi, dens in runs:
                isl = self.island(dens)
                s = [0.]
                for i in range(n):
                    s.append(s[-1] + math.hypot(base[i][0] - base[(i + 1) % n][0],
                                                base[i][0] * (base[i][1] - base[(i + 1) % n][1])))
                for z in range(lo, hi):
                    (A, ba, xa), (B, bb, xb) = stack[z], stack[z + 1]
                    for i in range(n):
                        j = (i + 1) % n
                        pts = [pos(A[i], a, ba, xa), pos(A[j], a, ba, xa), pos(B[j], a, bb, xb), pos(B[i], a, bb, xb)]
                        if lo == wall:
                            uv = [(s[i], 0.), (s[i + 1], 0.), (s[i + 1], thick(wr0)), (s[i], thick(wr0))]
                        else:
                            uv = [(q[0], q[0] * q[1]) for q in (A[i], A[j], B[j], B[i])]
                        self.face(pts, uv, isl, [(p[0], math.hypot(p[1], p[2]), 0.) for p in pts], kind=float(z))
            # buried inner and outer edges
            for q in (0, 2):
                idx = [i for i in range(n) if abs(rim[i][0] - (r1 if q == 0 else r0)) < 1e-9]
                idx.sort(key=lambda i: rim[i][1])
                for i, j in zip(idx, idx[1:]):
                    self.hidden([pos(rim[i], a, 0, -pocket), pos(rim[j], a, 0, -pocket), pos(rim[j], a, 1, 0.), pos(rim[i], a, 1, 0.)])

    # -- layout --------------------------------------------------------------------------------------------------------
    def box(self, i, faces):
        us = [u for f in faces for u, _ in f[3]]
        vs = [v for f in faces for _, v in f[3]]
        return min(us), min(vs), max(us), max(vs)

    def tris(self):
        return sum(len(f[0]) - 2 for f in self.f)


def pack(kits, pad=4. / 4096, border=6. / 4096):
    """One atlas for all the kits: every island turned to lie flat, sorted by height, set on shelves at the largest common
    scale that fits. Returns uv per kit per face, the scale (uv per metre) and the filled share."""
    items = []
    for ki, kit in enumerate(kits):
        by = {}
        for f in kit.f:
            by.setdefault(f[2], []).append(f)
        for i, faces in by.items():
            u0, v0, u1, v1 = kit.box(i, faces)
            d = kit.islands[i]
            w, h = (u1 - u0) * d, (v1 - v0) * d
            items.append((ki, i, u0, v0, d, w, h, h > w))

    def place(scale):
        spots = {}
        order = sorted(items, key=lambda q: (-min(q[5], q[6]), -max(q[5], q[6])))
        shelves = []                                         # [y, height, x used]
        y = border
        for q in order:
            w, h = max(q[5], q[6]) * scale + pad, min(q[5], q[6]) * scale + pad
            if w > 1 - 2 * border:
                return None
            for sh in shelves:
                if sh[2] + w <= 1 - border and h <= sh[1] + 1e-12:
                    break
            else:
                sh = [y, h, border]
                y += h
                if y > 1 - border:
                    return None
                shelves.append(sh)
            spots[(q[0], q[1])] = (sh[2], sh[0], q)
            sh[2] += w
            if sh[2] > 1 - border - .004:
                shelves.remove(sh)
        return spots

    lo, hi = .01, 1.
    best = None
    for _ in range(18):
        mid = (lo + hi) / 2
        got = place(mid)
        if got:
            lo, best = mid, got
        else:
            hi = mid
    out = []
    for ki, kit in enumerate(kits):
        uvs = []
        for f in kit.f:
            x, y, (_, _, u0, v0, d, w, h, turn) = best[(ki, f[2])]
            k = d * lo
            uvs.append([(x + (v - v0) * k, y + (u - u0) * k) if turn else (x + (u - u0) * k, y + (v - v0) * k) for u, v in f[3]])
        out.append(uvs)
    filled = sum(q[5] * q[6] for q in items) * lo * lo
    return out, lo, filled


def open_edges(kit):
    """Edges not shared by exactly two faces: 0 when every piece is a closed solid."""
    count = {}
    for f in kit.f:
        for a, b in zip(f[0], f[0][1:] + f[0][:1]):
            count[(min(a, b), max(a, b))] = count.get((min(a, b), max(a, b)), 0) + 1
    return sum(1 for c in count.values() if c != 2)


def drop_buried(kit):
    """Turn every face outward while the shells are still closed (Blender guesses wrong on some open ones), then leave out
    the faces buried in a neighbour (kind 9: undersides, feet, bonded faces). Returns their triangles."""
    before = kit.tris()
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in kit.v]
    faces = [bm.faces.new([vs[i] for i in f[0]]) for f in kit.f]
    first = [f.loops[0].link_loop_next.vert for f in faces]
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    for k, (f, v) in enumerate(zip(faces, first)):
        after = next(q for q in f.loops if q.vert == vs[kit.f[k][0][0]]).link_loop_next.vert
        if after != v:
            q = kit.f[k]
            kit.f[k] = (q[0][::-1], *q[1:3], q[3][::-1], q[4][::-1], *q[5:])
    bm.free()
    kit.f = [f for f in kit.f if f[5][1] != 9.]
    return before - kit.tris()


def to_bmesh(kit, uvs, slots, smooth=38., flat=()):
    """The kit as a bmesh with material slots, UVs and the bake attributes; smooth by angle. drop_buried() has turned
    the faces outward."""
    import geo
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in kit.v]
    uv = bm.loops.layers.uv.new('UVMap')
    loc = bm.loops.layers.float_vector.new('loc')
    meta = bm.loops.layers.float_vector.new('meta')
    for f, t in zip(kit.f, uvs):
        try:
            face = bm.faces.new([vs[i] for i in f[0]])
        except ValueError:
            raise ValueError(f'double or degenerate face in slot {f[1]}: {[kit.v[i] for i in f[0]]}')
        face.material_index = slots.index[f[1]]
        for lp, q, lc in zip(face.loops, t, f[4]):
            lp[uv].uv = q
            lp[uv].pin_uv = True
            lp[loc] = lc
            lp[meta] = f[5]
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.faces.index_update()
    geo.smooth_by_angle(bm, smooth)
    bm.faces.ensure_lookup_table()
    groups = {i: f[6] for i, f in enumerate(kit.f) if f[6]}
    for i, g in groups.items():
        for e in bm.faces[i].edges:
            if all(groups.get(q.index) == g for q in e.link_faces):
                e.smooth = True
    for f, src in zip(bm.faces, kit.f):
        f.smooth = src[1] not in flat
    return bm


def lettering(name, items, length, height, px_per_m=1600.):
    """A grey image (white letters on black) of text laid along a band, for the surfaces to raise as moulded lettering.
    items: (text, middle along the band in metres, letter height, middle across the band in metres)."""
    W, H = int(length * px_per_m), int(height * px_per_m)
    ss = 3
    img = np.zeros((H * ss, W * ss), np.float32)
    for body, u, size, v in items:
        cu = bpy.data.curves.new('_t', 'FONT')
        cu.body, cu.size, cu.align_x = body, size / .7, 'CENTER'
        cu.space_character = 1.08
        cu.offset = size * .012
        ob = bpy.data.objects.new('_t', cu)
        bpy.context.scene.collection.objects.link(ob)
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        me.calc_loop_triangles()
        co = np.array([(p.co.x, p.co.y) for p in me.vertices])
        co = (co + (u, v - size / 2)) * px_per_m * ss
        for t in me.loop_triangles:
            a, b, c = co[list(t.vertices)]
            x0, x1 = int(min(a[0], b[0], c[0])), int(max(a[0], b[0], c[0])) + 2
            y0, y1 = max(int(min(a[1], b[1], c[1])), 0), min(int(max(a[1], b[1], c[1])) + 2, H * ss)
            X, Y = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
            e = lambda p, q: (q[0] - p[0]) * (Y - p[1]) - (q[1] - p[1]) * (X - p[0])
            s0, s1, s2 = e(a, b), e(b, c), e(c, a)
            inside = ((s0 >= 0) & (s1 >= 0) & (s2 >= 0)) | ((s0 <= 0) & (s1 <= 0) & (s2 <= 0))
            img[y0:y1, x0 % (W * ss):x0 % (W * ss) + inside.shape[1]][inside[:, :max(0, W * ss - x0 % (W * ss))]] = 1.
        bpy.data.objects.remove(ob)
        bpy.data.curves.remove(cu)
        bpy.data.meshes.remove(me)
    img = img.reshape(H, ss, W, ss).mean(axis=(1, 3))
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new(name, W, H, is_data=True)
    im.pixels.foreach_set(np.repeat(img[..., None], 4, axis=2).ravel())
    im.pack()
    return im
