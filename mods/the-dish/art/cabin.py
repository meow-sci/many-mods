"""TheDish_FocusCabin: hexagonal focus cabin, roof derrick, three lattice tripod legs, lift leg equipment, shoes."""
import math

import numpy as np

import params as P
from geo import V, Builder, beam, box, frame, handrail, lathe, lathe_sharp, loft, poly, polytube, tube, unit

WHITE = 'Cabin_WhitePaint'
LAT = 'Cabin_Lattice'
A_WIDE, B_NARROW = 4.3, 2.0
R_W = (A_WIDE + 2 * B_NARROW) * math.sqrt(3) / 6      # centre to a wide face
R_N = (2 * A_WIDE + B_NARROW) * math.sqrt(3) / 6      # centre to a narrow face (where the legs arrive)
Z_BOT = P.CABIN_Z0            # bottom plate
Z_WALL = P.CABIN_Z0 + 0.65    # foot of the vertical walls (above the chamfer)
Z_ROOF = P.CABIN_Z1
CHORD = ('stack', 'chord', (30.0, 0.3))
BRACE = ('stack', 'brace', (2.6, 0.2))
RUNG = ('stack', 'rung', (1.2, 0.15))
LEG_D, LEG_W = 1.7, 1.15      # lattice leg depth (in the radial plane) and width
LEG_TOP_Z = P.VERTEX_Z + 25.7


def hexagon(scale_w=1.0, inset=0.0):
    """Corners of the cabin plan, counter-clockwise from above. Narrow faces face the leg azimuths."""
    lines = []
    for k in range(3):
        a = P.LEG_AZ[k]
        lines.append((a, R_N - inset))
        lines.append((a + math.radians(60), R_W - inset))
    lines.sort(key=lambda t: t[0] % (2 * math.pi))
    pts = []
    n = len(lines)
    for i in range(n):
        (a0, d0), (a1, d1) = lines[i], lines[(i + 1) % n]
        m = np.array([[math.cos(a0), math.sin(a0)], [math.cos(a1), math.sin(a1)]])
        pts.append(np.linalg.solve(m, np.array([d0, d1])))
    return pts


def build():
    b = Builder('TheDish_FocusCabin', (0, 0, P.AXIS_Z))
    cabin(b)
    roof_gear(b)
    for k, a in enumerate(P.LEG_AZ):
        leg(b, k, a)
    lift_gear(b)
    return b


def cabin(b):
    hx = hexagon()
    hi = hexagon(inset=0.55)
    A = [(x, y, Z_BOT) for x, y in hi]
    B = [(x, y, Z_WALL) for x, y in hx]
    C = [(x, y, Z_ROOF) for x, y in hx]
    loft(b, A, B, WHITE, caps=(True, False))
    loft(b, B, C, WHITE, caps=(False, True))
    # roof kerb
    hk = hexagon(inset=0.06)
    polytube(b, [(x, y, Z_ROOF + 0.05) for x, y in hk], 0.06, WHITE, 4, closed=True, uv=('stack', 'kerb', (4.4, 0.3)))
    # seams: mid-height band and the wall foot
    for z in ((Z_WALL + Z_ROOF) / 2, Z_WALL + 0.02):
        hs = hexagon(inset=-0.008)
        polytube(b, [(x, y, z) for x, y in hs], 0.022, 'Cabin_Seam', 4, closed=True, uv=('stack', 'seam', (4.4, 0.1)))
    # vertical seams in the middle of each wide face
    for k in range(3):
        a = P.LEG_AZ[k] + math.radians(60)
        c = V(math.cos(a), math.sin(a), 0) * (R_W + 0.008)
        tube(b, c + V(0, 0, Z_WALL), c + V(0, 0, Z_ROOF), 0.02, 'Cabin_Seam', 4, uv=('stack', 'seam', (4.4, 0.1)))
    # feed opening: rimmed disc under the floor
    with b.push(np.array([[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, Z_BOT], [0, 0, 0, 1.0]])):
        lathe_sharp(b, [(1.5, 0.0), (1.5, -0.16), (1.38, -0.16)], WHITE, segs=40)
        lathe(b, [(1.38, -0.16), (1.38, -0.10)], WHITE, segs=40, uv=('pack', 0.5))
        lathe(b, [(1.38, -0.10), (0.0, -0.10)], 'Cabin_FeedWindow', segs=40, planar=True)
    # door and landing on the lift-leg face (upper half)
    a = P.LEG_AZ[0]
    er = V(math.cos(a), math.sin(a), 0)
    t = V(-math.sin(a), math.cos(a), 0)
    zd = (Z_WALL + Z_ROOF) / 2 + 0.15
    m = frame(er * R_N + V(0, 0, zd), t, er, V(0, 0, 1))
    box(b, (0, 0.012, 1.0), (0.8, 0.024, 1.95), 'Cabin_Seam', m)
    box(b, (0.28, 0.04, 1.0), (0.04, 0.04, 0.12), 'Cabin_GreySteel', m, uv=RUNG)
    # small equipment boxes and conduit on the narrow faces (cabin photo)
    for k in (1, 2):
        a = P.LEG_AZ[k]
        er = V(math.cos(a), math.sin(a), 0)
        t = V(-math.sin(a), math.cos(a), 0)
        m = frame(er * R_N + V(0, 0, Z_ROOF - 1.0), t, er, V(0, 0, 1))
        box(b, (0.45, 0.1, 0), (0.5, 0.2, 0.6), 'Cabin_GreySteel', m)


def roof_gear(b):
    hx = hexagon(inset=0.12)
    red = 'Cabin_RedLight'
    ruv = ('stack', 'rail', (3.0, 0.15))
    # handrails round two corners of the roof (cabin photo), open toward the derrick side
    n = len(hx)

    def P3(p):
        return V(p[0], p[1], Z_ROOF + 0.08)
    order = sorted(range(n), key=lambda i: math.atan2(hx[i][1], hx[i][0]))
    pts = [P3(hx[i]) for i in order]
    # corners sorted by angle; rail sections each wrapping one wide-face end
    def lerp(p, q, k):
        return p + (q - p) * k
    for i0 in (0, 2, 4):
        p0, p1, p2 = pts[i0], pts[(i0 + 1) % n], pts[(i0 + 2) % n]
        d01 = np.linalg.norm(p1 - p0)
        if d01 > 3.0:          # wide edge first: take its second half, the narrow edge, and part of the next
            sec = [lerp(p0, p1, 0.5), p1, p2, lerp(p2, pts[(i0 + 3) % n], 0.35)]
        else:
            sec = [lerp(pts[(i0 - 1) % n], p0, 0.5), p0, p1, lerp(p1, p2, 0.35)]
        if abs(math.atan2(sec[1][1] + sec[2][1], sec[1][0] + sec[2][0]) - P.LEG_AZ[0]) < 0.6:
            continue           # lift-leg side stays open for the derrick
        handrail(b, sec, WHITE, h=1.0, r=0.025, post_every=1.1, uv=ruv)
        polytube(b, [p + V(0, 0, 0.26) for p in sec], 0.02, WHITE, 5, uv=ruv)
    # derrick: tripod with a short jib and hook over the lift-leg side
    apex = V(0.0, -1.0, P.DERRICK_TIP - 0.25)
    for q in ((-1.6, -1.9), (1.6, -1.9), (0.0, 1.6)):
        tube(b, (q[0], q[1], Z_ROOF + 0.05), apex, 0.05, WHITE, 6, uv=CHORD)
    tube(b, apex, apex + V(0, 0, 0.25), 0.04, WHITE, 6, caps=(False, True), uv=RUNG)
    jib = apex + V(0, -2.0, -0.35)
    tube(b, apex, jib, 0.045, WHITE, 6, caps=(False, True), uv=BRACE)
    tube(b, jib + V(0, 0.15, 0), jib + V(0, 0.15, -1.1), 0.012, 'Cabin_GreySteel', 3, uv=RUNG)
    polytube(b, [jib + V(0, 0.15, -1.1), jib + V(0.06, 0.15, -1.2), jib + V(0, 0.15, -1.3), jib + V(-0.06, 0.15, -1.22)],
             0.02, 'Cabin_GreySteel', 4, uv=RUNG)
    # aviation lights: one on the derrick, three on outriggers at the roof corners over the wide faces
    lamp(b, apex + V(0, 0, 0.25))
    for k in range(3):
        a = P.LEG_AZ[k] + math.radians(60)
        base = V(math.cos(a), math.sin(a), 0) * (R_W - 0.2) + V(0, 0, Z_ROOF + 0.05)
        tip = V(math.cos(a), math.sin(a), 0) * (R_W + 0.45) + V(0, 0, Z_ROOF + 0.75)
        polytube(b, [base, base + V(0, 0, 0.7), tip], 0.025, WHITE, 5, uv=RUNG)
        lamp(b, tip)
    # roof hatch and vents
    box(b, (0.9, 1.2, Z_ROOF + 0.09), (0.8, 0.8, 0.18), WHITE, caps=(False, True))
    box(b, (-1.2, 0.3, Z_ROOF + 0.2), (0.5, 0.5, 0.4), 'Cabin_GreySteel', caps=(False, True))


def lamp(b, p):
    tube(b, p, p + V(0, 0, 0.06), 0.07, 'Cabin_GreySteel', 6, uv=RUNG)
    tube(b, p + V(0, 0, 0.06), p + V(0, 0, 0.2), 0.065, 'Cabin_RedLight', 6, r1=0.045, caps=(False, True), uv=RUNG)


def leg_frame(a):
    """Foot point, top point, unit axis, depth direction (toward the dish axis/up), tangential direction."""
    er = V(math.cos(a), math.sin(a), 0)
    t = V(-math.sin(a), math.cos(a), 0)
    foot = np.array(P.surf(P.FOOT_R, a, 0.0)) + V(0, 0, 0.55)
    top = er * (R_N + 0.05) + V(0, 0, LEG_TOP_Z)
    d = unit(top - foot)
    w = unit(np.cross(t, d))
    if w[2] < 0:
        w = -w
    return foot, top, d, w, t


def leg(b, k, a):
    foot, top, d, w, t = leg_frame(a)
    L = np.linalg.norm(top - foot)
    taper_len = 4.6
    pitch = 1.45
    n = int(round((L - taper_len) / pitch))
    stations = [0.0, taper_len * 0.5, taper_len] + [taper_len + (L - taper_len) * i / n for i in range(1, n + 1)]

    def size(s):
        k_ = min(1.0, s / taper_len)
        return 0.36 + (LEG_D - 0.36) * k_, 0.36 + (LEG_W - 0.36) * k_

    def corner(s, i):
        D, W = size(s)
        sw, st = ((-1, -1), (-1, 1), (1, 1), (1, -1))[i]
        return foot + d * s + w * (sw * D / 2) + t * (st * W / 2)
    s_end = L + 0.5
    for i in range(4):
        pts = [corner(s, i) for s in stations]
        pts.append(corner(L, i) + d * 0.5)
        polytube(b, pts, 0.048, LAT, 6, uv=CHORD)
    # battens and zigzag diagonals on the four faces
    for j, s in enumerate(stations):
        if j == 0:
            continue
        loop = [corner(s, i) for i in range(4)]
        for i in range(4):
            tube(b, loop[i], loop[(i + 1) % 4], 0.03, LAT, 5, uv=BRACE)
        s0 = stations[j - 1]
        for i in range(4):
            i2 = (i + 1) % 4
            if j % 2:
                tube(b, corner(s0, i), corner(s, i2), 0.028, LAT, 5, uv=BRACE)
            else:
                tube(b, corner(s0, i2), corner(s, i), 0.028, LAT, 5, uv=BRACE)
    # shoe: tapered steel point onto a pin and a base plate on the dish
    base = np.array(P.surf(P.FOOT_R, a, 0.0))
    nrm = unit(np.array(P.surf(P.FOOT_R, a, 1.0)) - base)
    A = [corner(0.0, i) for i in range(4)]
    tip = foot - d * 0.42
    Bq = [tip + (p - foot) * 0.3 for p in A]
    loft(b, A[::-1], Bq[::-1], WHITE, caps=(False, True)) if np.dot(np.cross(A[1] - A[0], A[2] - A[1]), d) > 0 else \
        loft(b, A, Bq, WHITE, caps=(False, True))
    tube(b, tip + d * 0.05, base + nrm * 0.05, 0.11, 'Cabin_GreySteel', 8, uv=RUNG)
    m = frame(base, t, np.cross(nrm, t), nrm)
    b.push(m)
    box(b, (0, 0, 0.035), (0.9, 0.9, 0.07), 'Cabin_GreySteel')
    for sx in (-1, 1):
        box(b, (sx * 0.2, 0, 0.2), (0.04, 0.5, 0.28), 'Cabin_GreySteel', uv=RUNG)
    b.pop()
    if k == 0:
        return
    # ladder on the upper (inner) face and the dark cable tray inside the leg
    def inner(s, off_t, off_w=0.0):
        D, W = size(s)
        return foot + d * s + w * (D / 2 + 0.07 + off_w) + t * off_t
    s0, s1 = 1.2, L
    for o in (-0.2, 0.2):
        polytube(b, [inner(s, o) for s in (s0, taper_len, s1)], 0.026, LAT, 5, uv=CHORD)
    s = s0 + 0.3
    while s < s1:
        tube(b, inner(s, -0.2), inner(s, 0.2), 0.022, LAT, 4, uv=RUNG)
        s += 0.32
    c0 = foot + d * 2.4 - w * 0.1
    c1 = foot + d * (L + 0.3) - w * 0.25
    beam(b, c0, c1, 0.42, 0.14, 'Cabin_DarkTray', up=w, uv=('stack', 'tray', (30.0, 0.6)))


def lift_gear(b):
    """Lift leg (-Y): guide rails, lift car at the foot, white clad foot structure, service platform."""
    a = P.LEG_AZ[0]
    foot, top, d, w, t = leg_frame(a)
    L = np.linalg.norm(top - foot)
    grey = 'Cabin_GreySteel'

    def on(s, off_t, off_w):
        return foot + d * s + w * off_w + t * off_t
    # guide rails on the inner face, all the way up and past the cabin's narrow face to the roof
    for o in (-0.42, 0.42):
        beam(b, on(1.5, o, LEG_D / 2 + 0.09), on(L + 0.4, o, LEG_D / 2 + 0.09), 0.08, 0.1, grey, up=w,
             uv=('stack', 'liftrail', (30.0, 0.4)))
    # dark cables and rack inside
    beam(b, on(2.0, 0, 0.1), on(L + 0.3, 0, -0.1), 0.3, 0.1, 'Cabin_DarkTray', up=w, uv=('stack', 'tray', (30.0, 0.6)))
    # ladder on the outer face
    for o in (-0.2, 0.2):
        tube(b, on(1.4, o, -LEG_D / 2 - 0.07), on(L, o, -LEG_D / 2 - 0.07), 0.026, LAT, 5, uv=CHORD)
    s = 1.7
    while s < L:
        tube(b, on(s, -0.2, -LEG_D / 2 - 0.07), on(s, 0.2, -LEG_D / 2 - 0.07), 0.022, LAT, 4, uv=RUNG)
        s += 0.32
    # white clad foot structure with hoops (c5)
    m = frame(foot, t, w, d)                      # local z along the leg
    b.push(m)
    for z0, z1, dd, ww in ((0.5, 2.6, 0.75, 0.7), (2.6, 4.9, 1.3, 1.0)):
        box(b, (0, 0.0, (z0 + z1) / 2), (ww, dd, z1 - z0), WHITE)
    for z in (1.2, 2.0, 2.8, 3.6, 4.4):
        pts = [(0.45 * math.cos(q), 0.72 + 0.45 * math.sin(q) + (0.0 if z < 2.6 else 0.2), z)
               for q in np.linspace(-0.2, math.pi + 0.2, 7)]
        polytube(b, pts, 0.02, WHITE, 4, uv=RUNG)
    # lift car / cabinet parked above the foot structure
    zc = 6.4
    box(b, (0, LEG_D / 2 + 0.75, zc), (1.15, 1.2, 2.3), grey)
    box(b, (0, LEG_D / 2 + 1.36, zc + 0.1), (0.8, 0.02, 1.7), 'Cabin_DarkGlass')
    for sx in (-1, 1):
        for sy in (0.15, 1.35):
            tube(b, (sx * 0.62, LEG_D / 2 + sy, zc - 1.35), (sx * 0.62, LEG_D / 2 + sy, zc + 1.35), 0.03, WHITE, 5,
                 uv=BRACE)
    for z in (zc - 1.35, zc + 1.35):
        polytube(b, [(-0.62, LEG_D / 2 + 0.15, z), (-0.62, LEG_D / 2 + 1.35, z), (0.62, LEG_D / 2 + 1.35, z),
                     (0.62, LEG_D / 2 + 0.15, z)], 0.03, WHITE, 5, closed=True, uv=BRACE)
    b.pop()
    # service platform on the dish beside the foot, toward the vertex, where the mat walkway ends
    er = V(math.cos(a), math.sin(a), 0)
    r0, r1 = P.FOOT_R - 2.6, P.FOOT_R - 0.7
    z = P.zsurf(r1) + 0.12
    c = er * ((r0 + r1) / 2) + V(0, 0, z)
    mm = frame(c, t, er, V(0, 0, 1))
    b.push(mm)
    box(b, (0, 0, -0.03), (2.2, r1 - r0, 0.06), 'Cabin_Grating')
    hw, hl = 1.1, (r1 - r0) / 2
    handrail(b, [(-0.45, -hl, 0), (-hw, -hl, 0), (-hw, hl, 0)], WHITE, h=1.0, r=0.024, uv=('stack', 'rail', (3.0, 0.15)))
    handrail(b, [(0.45, -hl, 0), (hw, -hl, 0), (hw, hl, 0)], WHITE, h=1.0, r=0.024, uv=('stack', 'rail', (3.0, 0.15)))
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = sx * (hw - 0.05), sy * (hl - 0.05)
            zz = P.zsurf(math.hypot(x, (r0 + r1) / 2 + y)) - z
            tube(b, (x, y, -0.03), (x, y, zz), 0.03, 'Cabin_GreySteel', 5, uv=BRACE)
    # control cabinet on the platform
    box(b, (0.75, 0.3, 0.6), (0.5, 0.4, 1.2), 'Cabin_GreySteel')
    b.pop()


def extents():
    hx = hexagon()
    return {
        'cabin': {'shape': 'hexagonal prism about the dish axis (wide faces %.2f m, narrow %.2f m)' % (A_WIDE, B_NARROW),
                  'cornersXY': [[round(float(x), 3), round(float(y), 3)] for x, y in hx],
                  'zMin': round(Z_BOT - 0.16 - P.AXIS_Z, 3), 'zMax': round(Z_ROOF - P.AXIS_Z, 3),
                  'derrickTipZ': round(P.DERRICK_TIP - P.AXIS_Z, 3),
                  'centreToWideFace': round(R_W, 3), 'centreToNarrowFace': round(R_N, 3)},
        'legs': [{'azimuthDeg': round(math.degrees(a), 1),
                  'foot': [round(float(c), 3) for c in (leg_frame(a)[0] - V(0, 0, P.AXIS_Z))],
                  'top': [round(float(c), 3) for c in (leg_frame(a)[1] - V(0, 0, P.AXIS_Z))],
                  'sectionDepth': LEG_D, 'sectionWidth': LEG_W, 'lift': k == 0} for k, a in enumerate(P.LEG_AZ)],
    }
