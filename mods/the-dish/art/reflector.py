"""TheDish_Reflector: the solid surface r 0..27 m (two-sided), back stiffeners, vertex equipment, walkway mat."""
import math

import numpy as np

import params as P
from geo import RAW, V, Builder, beam, box, frame, grid, lathe, lathe_sharp, loft, poly, polytube, tube, unit

NSEG = 180
UVK = 54.8
THICK = 0.05
# (r0, r1, front material, back material, front offset along the normal)
ZONES = [(0.0, P.R_PLATE, 'Reflector_SolidPanel', 'Reflector_BackSolid', 0.0),
         (P.R_PLATE, P.R_2003, 'Reflector_Perforated70s', 'Reflector_Back70s', 0.018),
         (P.R_2003, P.R_SOLID, 'Reflector_Perforated2003', 'Reflector_Back2003', 0.04)]
CORNER = (0.004, 0.004, 0.142, 0.142)


def puv(p):
    return (0.5 + p[0] / UVK, 0.5 + p[1] / UVK)


def radii(r0, r1, step=0.75):
    n = max(1, int(round((r1 - r0) / step)))
    return [r0 + (r1 - r0) * i / n for i in range(n + 1)]


def ring(r, off):
    return [P.surf(r, 2 * math.pi * i / NSEG, off) for i in range(NSEG)]


def build():
    b = Builder('TheDish_Reflector', (0, 0, P.AXIS_Z), region=CORNER, margin=0.0012)
    for zi, (r0, r1, mf, mb, off) in enumerate(ZONES):
        for side, m, o in ((1, mf, off), (-1, mb, off - THICK)):
            rs = radii(r0, r1)
            rings = []
            for r in rs:
                if r < 1e-9:
                    rings.append([P.surf(0, 0, o)] * NSEG)
                else:
                    rings.append(ring(r, o))
            Pn = np.array(rings).transpose(1, 0, 2)           # (NSEG, nr, 3): u = azimuth, v = radius
            verts = Pn.reshape(-1, 3)
            nr = len(rs)
            faces, uvs = [], []
            for i in range(NSEG):
                i2 = (i + 1) % NSEG
                for j in range(nr - 1):
                    q = [i * nr + j, i * nr + j + 1, i2 * nr + j + 1, i2 * nr + j]    # normal up
                    if rs[j] < 1e-9:
                        q = q[1:]
                    if side < 0:
                        q = q[::-1]
                    faces.append(q)
                    uvs.append([puv(verts[k]) for k in q])
            b.add(verts, faces, m, uvs, smooth=True, uv=RAW)
        # step up from the previous zone (front) and closing band
        if zi:
            po = ZONES[zi - 1][4]
            band(b, r0, po, off, mf)                       # front step, faces inward/up
            band(b, r0, off - THICK, po - THICK, mb)       # back step
    r1, off = ZONES[-1][1], ZONES[-1][4]
    band(b, r1, off, off - THICK, ZONES[-1][2], outward=True)
    stiffeners(b)
    vertex_equipment(b)
    walkway(b)
    return b


def band(b, r, o0, o1, mat, outward=False):
    """Narrow ring wall at radius r between normal offsets o0 (start) and o1."""
    A, B = ring(r, o0), ring(r, o1)
    verts = np.array(A + B)
    faces, uvs = [], []
    for i in range(NSEG):
        j = (i + 1) % NSEG
        q = [j, i, NSEG + i, NSEG + j]
        faces.append(q)
        uvs.append([puv(verts[k]) for k in q])
    b.add(verts, faces, mat, uvs, smooth=True, uv=RAW)


def stiffeners(b):
    """Concentric and radial stiffening angles on the back of the aluminium panels."""
    suv = ('stack', 'stiff', (3.0, 0.25))
    d, w = 0.10, 0.045
    k = 120
    for (r0, r1, _, _, off) in ZONES[1:]:
        o = off - THICK
        rs = radii(r0, r1)
        mids = [(a + c) / 2 for a, c in zip(rs, rs[1:])] + rs[1:-1]
        for r in sorted(mids + [r0 + 0.06, r1 - 0.06]):
            prof = []
            for dr, dn in ((-w / 2, 0.0), (-w / 2, -d), (w / 2, -d), (w / 2, 0.0)):     # outside to the right
                x, y, z = P.surf(r + dr, 0, o + dn)
                prof.append((x, z - P.AXIS_Z))
            with b.push(np.array([[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, P.AXIS_Z], [0, 0, 0, 1.0]])):
                lathe_sharp(b, prof, 'Reflector_Stiffener', segs=k, uv=suv)
    # radial seams: 30 inside r=16, 60 outside
    for n, r0, r1 in ((30, P.R_PLATE, 16.0), (60, 16.0, P.R_SOLID)):
        for i in range(n):
            a = 2 * math.pi * (i + 0.5 * (n == 30) * 0) / n + (math.pi / 60 if n == 60 else math.pi / 30)
            rs = radii(r0, r1, 1.5)
            for ra, rb in zip(rs, rs[1:]):
                off = ZONES[1][4] if rb <= P.R_2003 + 1e-6 else ZONES[2][4]
                o = off - THICK - d / 2 - 0.005
                beam(b, P.surf(ra, a, o), P.surf(rb, a, o), w, d, 'Reflector_Stiffener', up=(0, 0, 1), uv=suv,
                     caps=(False, False))


def vertex_equipment(b):
    """Vertex radiator on a small frame, and access hatches near the vertex."""
    z0 = P.VERTEX_Z
    eq = 'Reflector_Equipment'
    # hatch into the hub: a square raised lid beside the vertex
    for (x, y, s) in ((1.9, 1.3, 0.9), (-2.3, 0.8, 0.7), (0.9, -2.6, 0.75)):
        r = math.hypot(x, y)
        a = math.atan2(y, x)
        p = np.array(P.surf(r, a, 0.0))
        nrm = unit(np.array(P.surf(r, a, 1.0)) - p)
        tx = V(-math.sin(a), math.cos(a), 0)
        m = frame(p, tx, np.cross(nrm, tx), nrm)
        box(b, (0, 0, 0.02), (s, s, 0.04), 'Reflector_Hatch', m)
        box(b, (0, s * 0.38, 0.055), (0.16, 0.04, 0.03), eq, m, uv=('stack', 'bits', (0.4, 0.2)))
    # vertex radiator: four-legged frame carrying a small horn
    h = 1.25
    for sx in (-1, 1):
        for sy in (-1, 1):
            tube(b, (0.45 * sx, 0.45 * sy, z0 + 0.004), (0.16 * sx, 0.16 * sy, z0 + h), 0.03, eq, 6,
                 uv=('stack', 'bits', (0.4, 0.2)))
    for s in (0.45,):
        polytube(b, [(s, s, z0 + 0.3), (-s * 1, s, z0 + 0.3), (-s, -s, z0 + 0.3), (s, -s, z0 + 0.3)], 0.025, eq, 5,
                 closed=True, uv=('stack', 'bits', (0.4, 0.2)))
    box(b, (0, 0, z0 + h + 0.03), (0.42, 0.42, 0.06), eq)
    tube(b, (0, 0, z0 + h + 0.06), (0, 0, z0 + h + 0.45), 0.10, eq, 12, r1=0.19, caps=(False, True))
    box(b, (0.0, 0.0, z0 + 0.12), (0.5, 0.35, 0.24), eq)
    # low plinth ring around the vertex
    with b.push(np.array([[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, z0], [0, 0, 0, 1.0]])):
        lathe_sharp(b, [(0.95, 0.0), (0.95, 0.045), (0.75, 0.045), (0.75, 0.0)], 'Reflector_Hatch', segs=24)


def walkway(b):
    """Black mat walkway from near the vertex to the lift-leg foot (-Y)."""
    a = P.LEG_AZ[0]
    w = 0.9
    rs = radii(1.4, P.FOOT_R - 1.6, 0.6)
    top, bot = [], []
    for r in rs:
        off = 0.0
        for r0, r1, _, _, o in ZONES:
            if r0 <= r <= r1 + 1e-9:
                off = o
        if any(abs(r - z[0]) < 0.31 for z in ZONES[1:]):
            off = max(off, [z[4] for z in ZONES if abs(r - z[0]) < 0.31][-1])
        c = np.array(P.surf(r, a, off + 0.03))
        base = np.array(P.surf(r, a, off - 0.005))
        tx = V(-math.sin(a), math.cos(a), 0) * (w / 2)
        top.append((c - tx, c + tx))
        bot.append((base - tx, base + tx))
    uv = ('stack', 'mat', (22.0, 1.0), 0.03)
    for (a0, a1), (c0, c1), (b0, b1), (d0, d1) in zip(top, top[1:], bot, bot[1:]):
        quad(b, [a0, c0, c1, a1], uv)
        quad(b, [b0, d0, c0, a0], uv)
        quad(b, [b1, a1, c1, d1], uv)
    quad(b, [bot[0][0], top[0][0], top[0][1], bot[0][1]], uv)
    quad(b, [bot[-1][1], top[-1][1], top[-1][0], bot[-1][0]], uv)


def quad(b, q, uv):
    poly(b, q, 'Reflector_Mat', uv=uv)
