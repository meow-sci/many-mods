"""Small procedural mesh kit for The Dish: a face/UV/material accumulator plus tube, box, loft and lathe primitives.

Conventions: metres, +Z up, faces wound counter-clockwise seen from outside. UVs are produced in metres and resolved
per island at finalise time:
    ('pack', density)        unique island, shelf-packed into the builder's region of 0..1
    ('stack', slot, (w, h))  island fitted into a shared named slot (repeated small parts overlap on purpose)
    ('tile',)                tileable steel: 0.25 UV per metre, random U offset per island, tubes wrap V once
    ('raw',)                 UVs given are final
"""
import math
import random
import zlib

import numpy as np

TILE = ('tile',)
RAW = ('raw',)


def V(*a):
    return np.array(a, dtype=float)


def unit(v):
    v = np.asarray(v, dtype=float)
    n = np.linalg.norm(v)
    return v / n if n > 1e-12 else v


def rotz(a):
    c, s = math.cos(a), math.sin(a)
    m = np.eye(4)
    m[0, 0], m[0, 1], m[1, 0], m[1, 1] = c, -s, s, c
    return m


def rotx(a):
    c, s = math.cos(a), math.sin(a)
    m = np.eye(4)
    m[1, 1], m[1, 2], m[2, 1], m[2, 2] = c, -s, s, c
    return m


def roty(a):
    c, s = math.cos(a), math.sin(a)
    m = np.eye(4)
    m[0, 0], m[0, 2], m[2, 0], m[2, 2] = c, s, -s, c
    return m


def translate(x, y, z):
    m = np.eye(4)
    m[:3, 3] = (x, y, z)
    return m


def scale(x, y, z):
    return np.diag([x, y, z, 1.0])


def frame(o, ex, ey, ez):
    m = np.eye(4)
    m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = ex, ey, ez, o
    return m


def perp(d):
    d = unit(d)
    a = V(0, 0, 1) if abs(d[2]) < 0.9 else V(1, 0, 0)
    u = unit(np.cross(a, d))
    return u, np.cross(d, u)


class Builder:
    def __init__(self, name, origin=(0, 0, 0), region=(0, 0, 1, 1), default_uv=('pack', 1.0), margin=0.0016):
        self.name = name
        self.origin = np.array(origin, float)
        self.region = region
        self.default_uv = default_uv
        self.margin = margin
        self.verts = []
        self.nv = 0
        self.faces = []
        self.fmat = []
        self.fsmooth = []
        self.fuv = []
        self.mats = []
        self.islands = []      # (first face, last face + 1, mode tuple)
        self.rng = random.Random(zlib.crc32(name.encode()))
        self.stack = [np.eye(4)]
        self.uv_scale = None

    # transform stack ------------------------------------------------------------------------------------------
    def push(self, m):
        self.stack.append(self.stack[-1] @ m)
        return self

    def pop(self):
        self.stack.pop()

    def __enter__(self):
        return self

    def __exit__(self, *a):
        self.pop()

    def mat(self, name):
        if name not in self.mats:
            self.mats.append(name)
        return self.mats.index(name)

    def add(self, verts, faces, mat, uvs, smooth=False, uv=None):
        """verts (n,3); faces lists of indices; uvs per face list of (u,v) in metres (same length as the face)."""
        verts = np.asarray(verts, float).reshape(-1, 3)
        m = self.stack[-1]
        flip = np.linalg.det(m[:3, :3]) < 0
        self.verts.append(verts @ m[:3, :3].T + m[:3, 3])
        mi = self.mat(mat)
        f0 = len(self.faces)
        for f, t in zip(faces, uvs):
            f = [i + self.nv for i in f]
            t = list(t)
            if flip:
                f.reverse()
                t.reverse()
            self.faces.append(f)
            self.fuv.append(t)
            self.fmat.append(mi)
            self.fsmooth.append(smooth)
        self.nv += len(verts)
        self.islands.append((f0, len(self.faces), uv or self.default_uv))

    @property
    def tris(self):
        return sum(len(f) - 2 for f in self.faces)

    # UV resolution --------------------------------------------------------------------------------------------
    def resolve_uvs(self):
        packs = []          # [w, h, faces range list, rot, density]
        slots = {}
        for f0, f1, mode in self.islands:
            if f1 <= f0:
                continue
            pts = np.array([p for i in range(f0, f1) for p in self.fuv[i]], float)
            lo, hi = pts.min(0), pts.max(0)
            kind = mode[0]
            if kind == 'raw':
                continue
            if kind == 'tile':
                off = self.rng.random()
                for i in range(f0, f1):
                    self.fuv[i] = [((u - lo[0]) * .25 + off, v * .25) for u, v in self.fuv[i]]
                continue
            for i in range(f0, f1):
                self.fuv[i] = [(u - lo[0], v - lo[1]) for u, v in self.fuv[i]]
            w, h = max(hi[0] - lo[0], 1e-4), max(hi[1] - lo[1], 1e-4)
            if kind == 'stack':
                sw, sh = mode[2]
                if (w > h) != (sw > sh) and max(w, h) > min(sw, sh):
                    for i in range(f0, f1):
                        self.fuv[i] = [(v, u) for u, v in self.fuv[i]]
                    w, h = h, w
                k = min(1.0, sw / w, sh / h)
                slot = slots.setdefault(mode[1], {'size': (sw, sh), 'faces': [], 'density': mode[3] if len(mode) > 3 else 1.0})
                for i in range(f0, f1):
                    self.fuv[i] = [(u * k, v * k) for u, v in self.fuv[i]]
                slot['faces'].append((f0, f1))
            else:
                d = mode[1] if len(mode) > 1 else 1.0
                packs.append([w * d, h * d, [(f0, f1)], d])
        for s in slots.values():
            d = s['density']
            packs.append([s['size'][0] * d, s['size'][1] * d, s['faces'], d])
        if not packs:
            return
        for p in packs:
            p.append(p[1] > p[0])       # rotate to landscape
            if p[4]:
                p[0], p[1] = p[1], p[0]
        packs.sort(key=lambda p: -p[1])
        x0, y0, x1, y1 = self.region
        W, H = x1 - x0, y1 - y0
        mg = self.margin

        def layout(s):
            x = y = 0.0
            row = 0.0
            out = []
            for w, h, *_ in packs:
                w, h = w * s + mg, h * s + mg
                if w > W:
                    return None
                if x + w > W:
                    x, y, row = 0.0, y + row, 0.0
                out.append((x, y))
                x += w
                row = max(row, h)
                if y + row > H:
                    return None
            return out

        lo, hi = 0.0, 10.0
        for _ in range(40):
            mid = (lo + hi) / 2
            if layout(mid):
                lo = mid
            else:
                hi = mid
        s = lo
        pos = layout(s)
        self.uv_scale = s
        for (w, h, ranges, d, rot), (px, py) in zip(packs, pos):
            for f0, f1 in ranges:
                for i in range(f0, f1):
                    t = self.fuv[i]
                    if rot:
                        t = [(v, u) for u, v in t]
                    self.fuv[i] = [(x0 + px + mg / 2 + u * d * s, y0 + py + mg / 2 + v * d * s) for u, v in t]

    def all_verts(self):
        return np.vstack(self.verts) if self.verts else np.zeros((0, 3))


# ------------------------------------------------------------------------------------------------------------------
def planar_uv(pts):
    """UVs in metres for a planar polygon, U along its longest edge."""
    pts = np.asarray(pts, float)
    n = np.zeros(3)
    for i in range(len(pts)):
        a, c = pts[i], pts[(i + 1) % len(pts)]
        n += np.cross(a, c)
    n = unit(n)
    edges = [pts[(i + 1) % len(pts)] - pts[i] for i in range(len(pts))]
    e = max(edges, key=lambda e: np.dot(e, e))
    u = unit(e - n * np.dot(e, n))
    v = np.cross(n, u)
    return [(float(np.dot(p, u)), float(np.dot(p, v))) for p in pts]


def poly(b, pts, mat, uv=None, two_sided=False, smooth=False):
    """One planar polygon (convex)."""
    pts = np.asarray(pts, float)
    t = planar_uv(pts)
    n = len(pts)
    b.add(pts, [list(range(n))], mat, [t], smooth, uv)
    if two_sided:
        b.add(pts, [list(range(n - 1, -1, -1))], mat, [t[::-1]], smooth, uv)


def tube(b, p0, p1, r, mat, n=6, caps=(False, False), r1=None, uv=None, smooth=True, phase=0.0):
    p0, p1 = np.asarray(p0, float), np.asarray(p1, float)
    d = p1 - p0
    L = np.linalg.norm(d)
    if L < 1e-6:
        return
    u, v = perp(d)
    r1 = r if r1 is None else r1
    mode = uv or b.default_uv
    circ = 4.0 if mode[0] == 'tile' else 2 * math.pi * max(r, r1)
    ang = [phase + 2 * math.pi * i / n for i in range(n)]
    ring = np.array([math.cos(a) * u + math.sin(a) * v for a in ang])
    verts = np.vstack([p0 + ring * r, p1 + ring * r1])
    faces, uvs = [], []
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, j, n + j, n + i])
        v0, v1 = circ * i / n, circ * (i + 1) / n
        uvs.append([(0, v0), (0, v1), (L, v1), (L, v0)])
    b.add(verts, faces, mat, uvs, smooth, uv)
    if caps[0] or caps[1]:
        cu = [(math.cos(a) * r, math.sin(a) * r) for a in ang]
        cmode = uv if (uv and uv[0] != 'pack') else ('pack', 0.5) if b.default_uv[0] == 'pack' else b.default_uv
        if uv is None and b.default_uv[0] != 'pack':
            cmode = b.default_uv
        if caps[0]:
            b.add(verts[:n], [list(range(n - 1, -1, -1))], mat, [cu[::-1]], False, cmode)
        if caps[1]:
            b.add(verts[n:], [list(range(n))], mat, [cu], False, cmode)


def polytube(b, pts, r, mat, n=6, closed=False, caps=False, uv=None, smooth=True, up=None):
    """Tube along a polyline with mitred joints."""
    pts = [np.asarray(p, float) for p in pts]
    m = len(pts)
    if m < 2:
        return
    mode = uv or b.default_uv
    circ = 4.0 if mode[0] == 'tile' else 2 * math.pi * r
    dirs = []
    for i in range(m):
        if closed:
            a, c = pts[(i - 1) % m], pts[(i + 1) % m]
        else:
            a, c = pts[max(i - 1, 0)], pts[min(i + 1, m - 1)]
        d_in = unit(pts[i] - a) if np.linalg.norm(pts[i] - a) > 1e-9 else None
        d_out = unit(c - pts[i]) if np.linalg.norm(c - pts[i]) > 1e-9 else None
        if d_in is None:
            d_in = d_out
        if d_out is None:
            d_out = d_in
        dirs.append((d_in, d_out))
    t0 = unit(dirs[0][0] + dirs[0][1])
    if up is not None:
        u = unit(np.cross(up, t0))
        if np.linalg.norm(u) < 1e-6:
            u, _ = perp(t0)
    else:
        u, _ = perp(t0)
    rings = []
    lens = [0.0]
    for i in range(m):
        d_in, d_out = dirs[i]
        t = unit(d_in + d_out)
        if np.linalg.norm(d_in + d_out) < 1e-6:
            t = d_out
        un = u - t * np.dot(u, t)               # parallel transport
        if np.linalg.norm(un) < 0.2 and i:      # the frame's u fell onto the new tangent: carry the old v instead
            un = vprev - t * np.dot(vprev, t)
            un = np.cross(un, t)
        u = unit(un)
        v = np.cross(t, u)
        vprev = v
        k = 1.0 / max(0.35, float(np.dot(t, d_out)))     # mitre stretch
        # stretch only along the bisector normal direction
        nb = d_out - d_in
        ring = []
        for j in range(n):
            a = 2 * math.pi * j / n
            off = (math.cos(a) * u + math.sin(a) * v) * r
            if np.linalg.norm(nb) > 1e-6:
                nbn = unit(nb)
                off = off + nbn * np.dot(off, nbn) * (k - 1)
            ring.append(pts[i] + off)
        rings.append(ring)
        if i:
            lens.append(lens[-1] + np.linalg.norm(pts[i] - pts[i - 1]))
    if closed:
        lens.append(lens[-1] + np.linalg.norm(pts[0] - pts[-1]))
    verts = np.array([p for ring in rings for p in ring])
    faces, uvs = [], []
    segs = m if closed else m - 1
    for i in range(segs):
        i2 = (i + 1) % m
        for j in range(n):
            j2 = (j + 1) % n
            faces.append([i * n + j, i * n + j2, i2 * n + j2, i2 * n + j])
            v0, v1 = circ * j / n, circ * (j + 1) / n
            uvs.append([(lens[i], v0), (lens[i], v1), (lens[i + 1], v1), (lens[i + 1], v0)])
    b.add(verts, faces, mat, uvs, smooth, uv)
    if caps and not closed:
        cu = [(math.cos(2 * math.pi * j / n) * r, math.sin(2 * math.pi * j / n) * r) for j in range(n)]
        cm = uv if uv else (('pack', 0.5) if b.default_uv[0] == 'pack' else b.default_uv)
        b.add(verts[:n], [list(range(n - 1, -1, -1))], mat, [cu[::-1]], False, cm)
        b.add(verts[-n:], [list(range(n))], mat, [cu], False, cm)


def loft(b, A, B, mat, caps=(True, True), uv=None, smooth=False, split=True, skip=()):
    """Join two loops (same count; counter-clockwise seen from B looking at A). Sides, then optional caps.
    skip: side indices to leave out."""
    A, B = np.asarray(A, float), np.asarray(B, float)
    n = len(A)
    verts = np.vstack([A, B])
    if smooth or not split:
        # one unrolled island
        faces, uvs = [], []
        x = 0.0
        for i in range(n):
            j = (i + 1) % n
            if i in skip:
                continue
            w0 = np.linalg.norm(A[j] - A[i])
            h = np.linalg.norm((B[i] + B[j]) / 2 - (A[i] + A[j]) / 2)
            faces.append([i, j, n + j, n + i])
            uvs.append([(x, 0), (x + w0, 0), (x + w0, h), (x, h)])
            x += w0
        if faces:
            b.add(verts, faces, mat, uvs, smooth, uv)
    else:
        for i in range(n):
            if i in skip:
                continue
            j = (i + 1) % n
            q = [verts[i], verts[j], verts[n + j], verts[n + i]]
            if np.linalg.norm(q[0] - q[1]) < 1e-7:
                q = [q[0], q[2], q[3]]
            elif np.linalg.norm(q[2] - q[3]) < 1e-7:
                q = q[:3]
            b.add(q, [list(range(len(q)))], mat, [planar_uv(q)], False, uv)
    for k, (loop, on) in enumerate(((A, caps[0]), (B, caps[1]))):
        if not on:
            continue
        idx = triangulate(loop)
        t = planar_uv(loop)
        if k == 0:
            faces = [list(reversed(f)) for f in idx]
        else:
            faces = idx
        b.add(loop, faces, mat, [[t[i] for i in f] for f in faces], False, uv)


def triangulate(loop):
    """Indices for a simple polygon; a single n-gon when convex, ear clipping otherwise."""
    loop = np.asarray(loop, float)
    n = len(loop)
    if n <= 4:
        return [list(range(n))]
    nrm = np.zeros(3)
    for i in range(n):
        nrm += np.cross(loop[i], loop[(i + 1) % n])
    nrm = unit(nrm)
    convex = True
    for i in range(n):
        a, c, d = loop[i - 1], loop[i], loop[(i + 1) % n]
        if np.dot(np.cross(c - a, d - c), nrm) < -1e-9:
            convex = False
            break
    if convex:
        return [list(range(n))]
    from mathutils import Vector
    from mathutils.geometry import tessellate_polygon
    tris = tessellate_polygon([[Vector(p) for p in loop]])
    out = []
    for t in tris:
        t = list(t)
        a, c, d = loop[t[0]], loop[t[1]], loop[t[2]]
        if np.dot(np.cross(c - a, d - a), nrm) < 0:
            t.reverse()
        out.append(t)
    return out


def prism(b, pts2d, z0, z1, mat, m=None, caps=(True, True), uv=None, skip=()):
    """Extrude a 2D polygon (counter-clockwise in local XY) from z0 to z1 in the local frame m."""
    A = np.array([(x, y, z0) for x, y in pts2d], float)
    B = np.array([(x, y, z1) for x, y in pts2d], float)
    if m is not None:
        b.push(m)
    loft(b, A, B, mat, caps, uv, skip=skip)
    if m is not None:
        b.pop()


def box(b, c, size, mat, m=None, uv=None, skip=(), caps=(True, True)):
    """Axis-aligned box in the current (or given local) frame; c centre, size (x, y, z). skip: side indices 0..3
    (-y, +x, +y, -x)."""
    x, y, z = c
    sx, sy, sz = size[0] / 2, size[1] / 2, size[2] / 2
    pts = [(x - sx, y - sy), (x + sx, y - sy), (x + sx, y + sy), (x - sx, y + sy)]
    prism(b, pts, z - sz, z + sz, mat, m, caps, uv, skip)


def beam(b, p0, p1, w, h, mat, up=(0, 0, 1), uv=None, caps=(True, True)):
    """Rectangular bar from p0 to p1, w across, h along 'up' (made perpendicular)."""
    p0, p1 = np.asarray(p0, float), np.asarray(p1, float)
    d = unit(p1 - p0)
    upv = np.asarray(up, float)
    side = np.cross(d, upv)
    if np.linalg.norm(side) < 1e-6:
        side, _ = perp(d)
    side = unit(side)
    upv = np.cross(side, d)
    # loop CCW seen from p1 looking at p0 (looking along -d): right-handed (side', up') with side' x up' = d
    a = side * (w / 2)
    c = upv * (h / 2)
    sgn = 1 if np.dot(np.cross(a, c), d) > 0 else -1
    offs = [-a - c, a - c, a + c, -a + c] if sgn > 0 else [-a - c, -a + c, a + c, a - c]
    loft(b, [p0 + o for o in offs], [p1 + o for o in offs], mat, caps, uv)


def lathe(b, profile, mat, segs=48, a0=0.0, a1=2 * math.pi, uv=None, smooth=True, planar=False, breaks=None):
    """Revolve (r, z) points about local Z. Outside lies to the right of the direction of travel along the profile.
    planar=True projects UVs from above (for discs and shallow cones) instead of unrolling."""
    prof = [(float(r), float(z)) for r, z in profile]
    full = abs((a1 - a0) - 2 * math.pi) < 1e-9
    angs = breaks if breaks is not None else [a0 + (a1 - a0) * i / segs for i in range(segs + 1)]
    na = len(angs)
    rref = max(r for r, _ in prof)
    s = [0.0]
    for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
        s.append(s[-1] + math.hypot(r1 - r0, z1 - z0))
    verts = []
    for a in angs:
        ca, sa = math.cos(a), math.sin(a)
        for r, z in prof:
            verts.append((r * ca, r * sa, z))
    npf = len(prof)
    faces, uvs = [], []
    for i in range(na - 1):
        for j in range(npf - 1):
            q = [i * npf + j, (i + 1) * npf + j, (i + 1) * npf + j + 1, i * npf + j + 1]
            if planar:
                t = [(verts[k][0], verts[k][1]) for k in q]
            else:
                ua, ub = (angs[i] - angs[0]) * rref, (angs[i + 1] - angs[0]) * rref
                t = [(ua, s[j]), (ub, s[j]), (ub, s[j + 1]), (ua, s[j + 1])]
            # drop degenerate edges on the axis
            if prof[j][0] < 1e-9:
                q, t = [q[0], q[2], q[3]], [t[0], t[2], t[3]]
            elif prof[j + 1][0] < 1e-9:
                q, t = q[:3], t[:3]
            faces.append(q)
            uvs.append(t)
    b.add(verts, faces, mat, uvs, smooth, uv)


def lathe_sharp(b, profile, mat, **kw):
    """Lathe where every profile segment is its own smooth strip (sharp creases between segments)."""
    for p0, p1 in zip(profile, profile[1:]):
        lathe(b, [p0, p1], mat, **kw)


def grid(b, P, mat, uvs=None, uv=None, smooth=True, flip=False, wrap_u=False):
    """Surface through a (nu, nv, 3) array of points. Normal = dP/du x dP/dv (flip reverses)."""
    P = np.asarray(P, float)
    nu, nv = P.shape[:2]
    verts = P.reshape(-1, 3)
    faces, t = [], []
    for i in range(nu if wrap_u else nu - 1):
        i2 = (i + 1) % nu
        for j in range(nv - 1):
            q = [i * nv + j, i2 * nv + j, i2 * nv + j + 1, i * nv + j + 1]
            if uvs is not None:
                qq = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                tt = [tuple(uvs[a][c]) for a, c in qq]
            else:
                tt = [(verts[k][0], verts[k][1]) for k in q]
            if flip:
                q.reverse()
                tt.reverse()
            faces.append(q)
            t.append(tt)
    b.add(verts, faces, mat, t, smooth, uv)


def circle(r, n, z=0.0, a0=0.0):
    return [(r * math.cos(a0 + 2 * math.pi * i / n), r * math.sin(a0 + 2 * math.pi * i / n), z) for i in range(n)]


def arc_pts(r, a0, a1, n, z=0.0):
    return [(r * math.cos(a0 + (a1 - a0) * i / n), r * math.sin(a0 + (a1 - a0) * i / n), z) for i in range(n + 1)]


def handrail(b, pts, mat, h=1.05, r=0.022, n=5, posts=None, mid=True, closed=False, uv=None, up=(0, 0, 1),
             post_every=1.5, kick=None):
    """Tubular handrail along a polyline at floor level: top rail, mid rail, posts."""
    pts = [np.asarray(p, float) for p in pts]
    upv = np.asarray(up, float)
    top = [p + upv * h for p in pts]
    polytube(b, top, r, mat, n, closed=closed, uv=uv)
    if mid:
        polytube(b, [p + upv * h * 0.52 for p in pts], r * 0.85, mat, n, closed=closed, uv=uv)
    # posts: at polyline points, plus intermediate ones on long spans
    ps = []
    m = len(pts)
    for i in range(m if closed else m - 1):
        a, c = pts[i], pts[(i + 1) % m]
        L = np.linalg.norm(c - a)
        k = max(1, int(round(L / post_every)))
        for j in range(k):
            ps.append(a + (c - a) * j / k)
    if not closed:
        ps.append(pts[-1])
    for p in ps:
        tube(b, p, p + upv * h, r, mat, n, uv=uv)


def stair(b, p0, p1, width, mat_steel, mat_rail, rise=0.2, uv=None, rails=(True, True), rail_h=1.0, tread_d=0.24,
          rail_r=0.022, stack=None):
    """Open steel stair from bottom centre p0 to top centre p1: two stringers, treads, handrails."""
    p0, p1 = np.asarray(p0, float), np.asarray(p1, float)
    d = p1 - p0
    run = unit(V(d[0], d[1], 0))
    side = np.cross(run, V(0, 0, 1))
    n = max(2, int(round(abs(d[2]) / rise)))
    suv = stack or uv
    for s in (-1, 1):
        o = side * (s * width / 2)
        beam(b, p0 + o, p1 + o, 0.05, 0.2, mat_steel, up=(0, 0, 1), uv=uv)
        if rails[0 if s < 0 else 1]:
            handrail(b, [p0 + o, p1 + o], mat_rail, h=rail_h, r=rail_r, post_every=1.2, uv=suv)
    for i in range(1, n):
        c = p0 + d * i / n
        m = frame(c, run, np.cross(V(0, 0, 1), run), V(0, 0, 1))
        box(b, (0, 0, 0), (tread_d, width - 0.05, 0.03), mat_steel, m=m, uv=suv)
