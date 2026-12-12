"""TheDish_Hub: hub cylinder, gusset cone, elevation trunnions, counterweight with slot, rack sectors."""
import math

import numpy as np

import params as P
from geo import (V, Builder, beam, box, frame, handrail, lathe, lathe_sharp, loft, poly, polytube, prism, rotz, tube,
                 unit)

GREY = 'Machinery_GreyPlate'
X_OUT = 2.5            # half width of the counterweight along the elevation axis
X_SLOT = 1.8           # half width of the open slot
R_CW = 8.2             # counterweight rim radius about the elevation axis
R_IN = 0.9
CONE_Z0 = P.VERTEX_Z - 2.1   # where the plated cone leaves the hub drum
A0, A1 = -P.CW_HALF, P.CW_HALF
A_CLOSED = math.radians(20)        # the slot is closed from here to A1 (the +Y end)
SMALL = ('stack', 'bolt', (0.3, 0.3))


def yz(R, a):
    """Point at radius R from the elevation axis, angle a from straight down toward +Y: (y, z) world."""
    return R * math.sin(a), P.AXIS_Z - R * math.cos(a)


def sector(b, R0, R1, a0, a1, x0, x1, mat, n=16, rim_mat=None, faces='rim inner end0 end1 cap0 cap1', dens=1.0):
    """Annular sector about the elevation axis extruded along X (x0 < x1)."""
    uv = ('pack', dens)
    angs = [a0 + (a1 - a0) * i / n for i in range(n + 1)]
    want = faces.split()

    def pt(R, a, x):
        y, z = yz(R, a)
        return (x, y, z)
    if 'rim' in want:
        vs, fs, ts = [], [], []
        for i, a in enumerate(angs):
            vs += [pt(R1, a, x0), pt(R1, a, x1)]
        for i in range(n):
            # outward normal (radial): looking from outside, +a runs toward +Y; winding x0,a -> x1,a -> x1,a+ -> x0,a+
            fs.append([2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1])
            u0, u1 = angs[i] * R1, angs[i + 1] * R1
            ts.append([(u0, 0), (u1, 0), (u1, x1 - x0), (u0, x1 - x0)])
        b.add(vs, fs, rim_mat or mat, ts, True, uv)
    if 'inner' in want and R0 > 1e-6:
        vs, fs, ts = [], [], []
        for a in angs:
            vs += [pt(R0, a, x0), pt(R0, a, x1)]
        for i in range(n):
            fs.append([2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2])
            u0, u1 = angs[i] * R0, angs[i + 1] * R0
            ts.append([(u0, 0), (u0, x1 - x0), (u1, x1 - x0), (u1, 0)])
        b.add(vs, fs, mat, ts, True, uv)
    for key, a, sgn in (('end0', a0, -1), ('end1', a1, 1)):
        if key in want:
            q = [pt(R0, a, x0), pt(R1, a, x0), pt(R1, a, x1), pt(R0, a, x1)]
            if sgn > 0:
                q = q[::-1]
            poly(b, q, mat, uv=uv)
    for key, x, sgn in (('cap0', x0, -1), ('cap1', x1, 1)):
        if key in want:
            vs = [pt(R1, a, x) for a in angs] + [pt(R0, a, x) for a in angs]
            fs, ts = [], []
            for i in range(n):
                q = [i, i + 1, n + 1 + i + 1, n + 1 + i]
                if R0 < 1e-6:
                    q = [i, i + 1, n + 1]
                if sgn < 0:
                    q = q[::-1]
                fs.append(q)
                ts.append([(vs[k][1], vs[k][2]) for k in q])
            b.add(vs, fs, mat, ts, False, uv)


def build():
    b = Builder('TheDish_Hub', (0, 0, P.AXIS_Z), region=(0, 0.5, 1, 1))
    hub_body(b)
    cone(b)
    counterweight(b)
    racks(b)
    walkway(b)
    return b


def hub_body(b):
    zb, zt = P.HUB_BOT, P.HUB_TOP
    R = P.HUB_R
    lathe(b, [(R, zb), (R, zt)], GREY, segs=60)
    lathe(b, [(0, zb), (R, zb)], GREY, segs=60, planar=True)          # underside, seen through the slot
    # flange rings
    for z in (zb + 0.02, zb + 2.35, zt - 0.5):
        lathe_sharp(b, [(R, z), (R + 0.09, z), (R + 0.09, z + 0.14), (R, z + 0.14)], GREY, segs=60,
                    uv=('stack', 'flange', (6.0, 0.4)))
    # vertical stiffeners on the cylinder between the lower flanges
    for i in range(30):
        a = 2 * math.pi * (i + 0.5) / 30 + math.radians(6)
        with b.push(rotz(a)):
            box(b, (R + 0.05, 0, zb + 1.25), (0.1, 0.035, 2.2), GREY, uv=('stack', 'stiff', (2.4, 0.3)))
    # overlapping plates at the rib roots, just under the cone
    for i in range(30):
        a = 2 * math.pi * i / 30 + math.radians(6)
        with b.push(rotz(a)):
            box(b, (R + 0.02, 0, CONE_Z0 - 0.5), (0.04, 0.55, 1.0), GREY, uv=('stack', 'rootplate', (1.0, 0.55)))
    # access door on the hub wall facing the back (+Y)
    with b.push(rotz(math.radians(90))):
        box(b, (R + 0.015, 0, zb + 1.3), (0.05, 0.6, 1.7), 'Machinery_WhiteDoor')
    # saddles joining the cylinder to the counterweight cheeks (clear of the turret frames and the central tower)
    for s in (-1, 1):
        x0, x1 = (X_SLOT, X_OUT) if s > 0 else (-X_OUT, -X_SLOT)
        zc0, zc1 = P.AXIS_Z - 0.55, zb + 0.02
        prism(b, [(x0, -2.75), (x1, -2.3), (x1, 2.3), (x0, 2.75)] if s > 0 else
              [(x0, -2.3), (x1, -2.75), (x1, 2.75), (x0, 2.3)], zc0, zc1, GREY, caps=(True, False))
        # trunnion stub into the bearing
        xa, xb = (X_OUT, X_OUT + 0.14) if s > 0 else (-X_OUT - 0.14, -X_OUT)
        tube(b, (xa, 0, P.AXIS_Z), (xb, 0, P.AXIS_Z), 0.42, 'Machinery_GearSteel', 16, caps=(s < 0, s > 0))


def cone(b):
    """Plated cone under the central 17 m of the dish with its 30 radial gussets."""
    R = P.HUB_R
    z0 = CONE_Z0
    r1 = P.R_PLATE
    z1 = P.zsurf(r1) - 0.42
    lathe(b, [(R, z0), (r1, z1)], GREY, segs=60, planar=True)
    lathe_sharp(b, [(r1, z1), (r1, z1 + 0.3)], GREY, segs=60, uv=('stack', 'flange', (6.0, 0.4)))
    # top side of the cone is hidden under the reflector; close it with an annulus so nothing is see-through
    lathe(b, [(r1, z1 + 0.3), (R, P.HUB_TOP)], GREY, segs=60, planar=True, uv=('pack', 0.25))
    for i in range(30):
        a = 2 * math.pi * i / 30 + math.radians(6)
        er = V(math.cos(a), math.sin(a), 0)
        t = V(-math.sin(a), math.cos(a), 0)
        d = 0.42
        # triangular fin below the cone skin: deep at the hub, vanishing at the cone rim
        A = er * R + V(0, 0, z0)
        B = er * r1 + V(0, 0, z1)
        C = er * R + V(0, 0, z0 - 0.75)
        D = er * (R + 2.6) + V(0, 0, z0 + (z1 - z0) * 2.6 / (r1 - R) - 0.45)
        h = t * 0.02
        loop = [A, B, D, C]                      # counter-clockwise seen from +t
        loft(b, [p - h for p in loop], [p + h for p in loop], GREY, uv=('stack', 'fin', (5.6, 2.2)), skip=(0,))


CREAM = 'Machinery_CreamPlate'
SLOT = 'Machinery_SlotDark'
R_BOX = R_CW - 0.1     # the box face is the flat chord between its two corners at this radius


def quad(b, q, n_out, mat, uv=None):
    q = [np.asarray(p, float) for p in q]
    if np.dot(np.cross(q[1] - q[0], q[2] - q[1]), n_out) < 0:
        q = q[::-1]
    poly(b, q, mat, uv=uv)


def counterweight(b):
    # the two cheeks (sector plates): solid slabs from the trunnions to the rack rim
    for s in (-1, 1):
        x0, x1 = (X_SLOT, X_OUT) if s > 0 else (-X_OUT, -X_SLOT)
        sector(b, R_IN, R_CW, A0, A1, x0, x1, GREY, 24, faces='inner end0 end1 ' + ('cap1' if s > 0 else 'cap0'))
        sector(b, R_IN, R_CW, A0, A1, x0, x1, SLOT, 24, faces='cap0' if s > 0 else 'cap1', dens=0.5)
        # rim of the cheek: dark strip on the slot side (the rack takes the outer side)
        xa, xb = (X_SLOT, 2.06) if s > 0 else (-2.06, -X_SLOT)
        sector(b, R_CW, R_CW, A0, A1, xa, xb, 'Machinery_DarkRubber', 24, faces='rim', dens=0.6)
        xa, xb = (2.06, X_OUT) if s > 0 else (-X_OUT, -2.06)
        sector(b, R_CW, R_CW, A0, A1, xa, xb, GREY, 24, faces='rim', dens=0.6)
        # cream arc flange inside the open slot
        xa, xb = (X_SLOT - 0.24, X_SLOT) if s > 0 else (-X_SLOT, -X_SLOT + 0.24)
        sector(b, R_CW - 0.6, R_CW - 0.03, A0, A_CLOSED, xa, xb, CREAM, 14,
               faces='rim inner end0 ' + ('cap0' if s > 0 else 'cap1'), dens=0.7)
        fan_details(b, s)
    # the counterweight box closing the +Y end of the U: flat cream outer face between the rack arcs
    ex = V(1, 0, 0)
    P0, P1 = V(0, *yz(R_BOX, A_CLOSED)), V(0, *yz(R_BOX, A1))       # lower and upper edge of the face
    I0, I1 = V(0, *yz(3.6, A_CLOSED)), V(0, *yz(3.6, A1))
    along = unit(P1 - P0)
    nf = unit(np.cross(ex, along))
    if np.dot(nf, (P0 + P1) / 2 - V(0, 0, P.AXIS_Z)) < 0:
        nf = -nf
    L = np.linalg.norm(P1 - P0)
    xs = X_SLOT
    quad(b, [P0 - ex * xs, P0 + ex * xs, P1 + ex * xs, P1 - ex * xs], nf, CREAM)
    n0 = V(0, -math.cos(A_CLOSED), -math.sin(A_CLOSED))             # the box's lower end faces into the slot
    quad(b, [I0 - ex * xs, I0 + ex * xs, P0 + ex * xs, P0 - ex * xs], n0, SLOT, uv=('pack', 0.5))
    quad(b, [I0 - ex * xs, I0 + ex * xs, I1 + ex * xs, I1 - ex * xs], V(0, 0, 1), SLOT, uv=('pack', 0.4))
    # pressed ribs on the face, the lip along its lower edge, the eave along its top and the hoist bracket
    for k in range(11):
        x = -xs + 0.18 + (2 * xs - 0.36) * k / 10
        beam(b, P0 + ex * x + along * 0.15 + nf * 0.012, P1 + ex * x - along * 0.1 + nf * 0.012, 0.07, 0.024, CREAM,
             up=nf, uv=('stack', 'cwrib', (3.8, 0.2)))
    beam(b, P0 - ex * xs + nf * 0.02 + along * 0.07, P0 + ex * xs + nf * 0.02 + along * 0.07, 0.14, 0.22, CREAM,
         up=nf, uv=('pack', 0.7))
    for k in range(9):
        x = -xs + 0.2 + (2 * xs - 0.4) * k / 8
        box(b, tuple(P0 + ex * x - along * 0.04 + nf * 0.02), (0.2, 0.1, 0.1), GREY, uv=SMALL)
    c = P0 + along * (L * 0.72) + nf * 0.12
    beam(b, c - along * 0.3, c + along * 0.3, 0.34, 0.22, 'Machinery_DarkGrey', up=nf, uv=SMALL)
    beam(b, c - along * 0.12 + nf * 0.16, c + along * 0.12 + nf * 0.16, 0.1, 0.16, 'Machinery_GearSteel', up=nf,
         uv=SMALL)
    # roof plate along the +Y radial face, from the hub to the rim, overhanging as an eave
    y0, z0 = yz(R_IN, A1)
    y1, z1 = yz(R_CW + 0.12, A1)
    n = unit(V(0, math.cos(A1), math.sin(A1)))           # outward normal of the radial face at A1
    q = [V(-X_SLOT, y0, z0), V(-X_SLOT, y1, z1), V(X_SLOT, y1, z1), V(X_SLOT, y0, z0)]
    quad(b, q, n, GREY)
    quad(b, q, -n, SLOT, uv=('pack', 0.4))
    ya, za = yz(R_CW - 0.25, A1)
    eave = V(0, (ya + y1) / 2, (za + z1) / 2) + n * 0.04
    beam(b, eave - ex * (X_OUT + 0.05), eave + ex * (X_OUT + 0.05), 0.37, 0.08, GREY, up=n, uv=('pack', 0.7))
    # two stiffening ribs on the roof plate
    for k in (2, 4):
        R = R_IN + (R_CW - R_IN) * k / 6
        y, z = yz(R, A1)
        c = V(0, y, z) + n * 0.03
        beam(b, c - V(X_OUT, 0, 0), c + V(X_OUT, 0, 0), 0.1, 0.06, GREY, up=n, uv=('stack', 'stiff', (5.2, 0.3)))
    # front (-Y) end plates of the cheeks carry a lifting lug each
    for s in (-1, 1):
        y, z = yz(R_CW - 0.6, A0)
        box(b, (s * 2.15, y - 0.05, z), (0.3, 0.12, 0.4), GREY, uv=SMALL)


def fan_details(b, s):
    """Outer face of a sector plate: plain plate with a few weld-seam battens and one line of big bolts."""
    x = s * X_OUT
    ex = V(s, 0, 0)
    stiff = ('stack', 'stiff', (7.5, 0.3))

    def p(R, a, off=0.011):
        y, z = yz(R, a)
        return V(x + s * off, y, z)
    # seams: one radial, one diagonal, one chord
    beam(b, p(R_IN + 0.4, math.radians(8)), p(R_CW - 0.9, math.radians(8)), 0.07, 0.022, GREY, up=ex, uv=stiff)
    beam(b, p(4.1, A0 + 0.04), p(R_CW - 0.9, math.radians(8)), 0.07, 0.022, GREY, up=ex, uv=stiff)
    beam(b, p(4.6, A1 - 0.04), p(4.3, math.radians(8)), 0.07, 0.022, GREY, up=ex, uv=stiff)
    # flange band and bolt bosses along the rim
    aa = np.linspace(A0 + 0.01, A1 - 0.01, 21)
    for a0, a1 in zip(aa, aa[1:]):
        beam(b, p(R_CW - 0.9, a0), p(R_CW - 0.9, a1), 0.06, 0.022, GREY, up=ex, uv=stiff)
    for a in np.linspace(A0 + 0.05, A1 - 0.05, 20):
        c = p(R_CW - 0.5, a, 0.0)
        tube(b, c, c + ex * 0.09, 0.105, 'Machinery_GearSteel', 8, caps=(False, True), uv=SMALL)


def racks(b):
    """Elevation rack on the rim of each cheek, outer side: a band with real teeth."""
    pitch = 0.16
    Rr = R_CW
    n = int((A1 - A0) * Rr / pitch)
    da = (A1 - A0) / n
    for s in (-1, 1):
        xa, xb = (2.1, 2.46) if s > 0 else (-2.46, -2.1)
        for i in range(n):
            a = A0 + (i + 0.5) * da
            w0, w1, h = 0.085 / Rr, 0.04 / Rr, 0.11
            q = [(Rr - 0.01, a - w0), (Rr + h, a - w1), (Rr + h, a + w1), (Rr - 0.01, a + w0)]
            A = [V(xa, *yz(R, aa)) for R, aa in q]
            B = [V(xb, *yz(R, aa)) for R, aa in q]
            loft(b, A, B, 'Machinery_GearSteel', uv=('stack', 'tooth', (0.5, 0.25)), skip=(3,), split=False)


def walkway(b):
    """Hub walkway: railed catwalk across the back of the hub at the roof plate, with rungs down the plate."""
    red = 'Machinery_RedPaint'
    ruv = ('stack', 'redrail', (3.0, 0.15))
    n = unit(V(0, math.cos(A1), math.sin(A1)))
    along = V(0, math.sin(A1), -math.cos(A1))      # down the roof plate, away from the axis
    y0, z0 = yz(1.2, A1)
    o = V(0, y0, z0) + n * 0.02
    m = frame(o, V(1, 0, 0), along, n)
    b.push(m)
    box(b, (0, 0.55, 0.05), (2.8, 1.1, 0.04), 'Machinery_Deck')
    handrail(b, [(-1.4, 0.0, 0.07), (-1.4, 1.1, 0.07), (1.4, 1.1, 0.07), (1.4, 0.0, 0.07)], red, h=1.0, uv=ruv)
    # rungs down the plate to the closed rim panel
    for dx in (-0.25, 0.25):
        tube(b, (dx, 1.1, 0.08), (dx, R_CW - 1.4, 0.08), 0.025, red, 5, uv=ruv)
    yy = 1.3
    while yy < R_CW - 1.4:
        tube(b, (-0.25, yy, 0.08), (0.25, yy, 0.08), 0.02, red, 4, uv=ruv)
        yy += 0.3
    b.pop()


def extents():
    """Extents relative to the elevation axis for collision hulls."""
    return {
        'hubCylinder': {'radius': P.HUB_R, 'zMin': round(P.HUB_BOT - P.AXIS_Z, 3), 'zMax': round(P.HUB_TOP - P.AXIS_Z, 3),
                        'axis': 'Z (dish axis) through the elevation axis centre'},
        'hubCone': {'r0': P.HUB_R, 'z0': round(CONE_Z0 - P.AXIS_Z, 3), 'r1': P.R_PLATE,
                    'z1': round(P.zsurf(P.R_PLATE) - 0.42 - P.AXIS_Z, 3)},
        'counterweight': {'shape': 'annular sector about the elevation axis (X), extruded along X',
                          'xMin': -X_OUT, 'xMax': X_OUT, 'radiusInner': R_IN, 'radiusOuter': round(R_CW + 0.11, 3),
                          'angleFromDownDeg': [round(math.degrees(A0), 2), round(math.degrees(A1), 2)],
                          'angleNote': 'measured from -Z toward +Y at zenith',
                          'slot': {'xMin': -X_SLOT, 'xMax': X_SLOT, 'openAnglesDeg': [round(math.degrees(A0), 2), round(math.degrees(A_CLOSED), 2)]},
                          'boundsMin': [-X_OUT, round(R_CW * math.sin(A0), 3), round(-R_CW - 0.11, 3)],
                          'boundsMax': [X_OUT, round(R_CW * math.sin(P.CW_HALF), 3), round(-R_IN * math.cos(P.CW_HALF), 3)]},
    }
