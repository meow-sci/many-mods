"""TheDish_Turret: rotating base on the azimuth track, the two tapered A-frames with horns, decks, drives."""
import math

import numpy as np

import params as P
from geo import (V, Builder, beam, box, frame, handrail, lathe, lathe_sharp, loft, poly, polytube, prism, rotz, scale,
                 stair, tube, unit)

GREY = 'Machinery_GreyPlate'
DARK = 'Machinery_DarkGrey'
RED = 'Machinery_RedPaint'
GEAR = 'Machinery_GearSteel'
RAIL = ('stack', 'redrail', (3.0, 0.15))
SMALL = ('stack', 'small', (0.5, 0.5))
Z_BASE = 11.3
Z_FLOOR = 12.75          # machinery floor (top of the base drum)
Z_DECK = 12.9            # upper deck
R_DRUM = 5.3
R_DECK = 6.7
DECK_A0, DECK_A1 = math.radians(144), math.radians(396)      # deck sector (open at the back, +Y)
# A-frame (the +X one; the other is its mirror)
F_Z0, F_Z1 = 11.9, P.AXIS_Z + 0.3
F_XI = 2.65
F_BASE = (6.1, 3.5, 2.7)      # nose x, half width in y at the inner face, half width of the nose, at F_Z0
F_TOP = (3.45, 0.75, 0.5)
BETA = math.radians(32)  # where the elevation pinions meet the racks (angle from straight down toward +Y)
Z_HORN = 16.25           # flat top of the horn brackets


def f_at(z):
    """(nose x, half width at the inner face, half width of the nose) of the A-frame at height z."""
    k = (z - F_Z0) / (F_Z1 - F_Z0)
    return tuple(F_BASE[i] + (F_TOP[i] - F_BASE[i]) * k for i in range(3))


def f_loop(z, s=1, grow=0.0):
    x, by, ny = f_at(z)
    return [(s * F_XI, -by - grow, z), (s * (x + grow), -ny, z), (s * (x + grow), ny, z), (s * F_XI, by + grow, z)]


def ring_sector(b, r0, r1, z0, z1, a0, a1, mat, segs=48, top_mat=None, dens=1.0):
    uv = ('pack', dens)
    lathe(b, [(r0, z0), (r1, z0)], mat, segs=segs, a0=a0, a1=a1, planar=True, uv=uv)
    lathe(b, [(r1, z0), (r1, z1)], mat, segs=segs, a0=a0, a1=a1, uv=uv)
    lathe(b, [(r1, z1), (r0, z1)], top_mat or mat, segs=segs, a0=a0, a1=a1, planar=True, uv=uv)
    lathe(b, [(r0, z1), (r0, z0)], mat, segs=segs, a0=a0, a1=a1, uv=uv)
    if abs((a1 - a0) - 2 * math.pi) > 1e-6:
        for a, flip in ((a0, False), (a1, True)):
            c, s = math.cos(a), math.sin(a)
            q = [(r0 * c, r0 * s, z0), (r1 * c, r1 * s, z0), (r1 * c, r1 * s, z1), (r0 * c, r0 * s, z1)]
            poly(b, q[::-1] if flip else q, mat, uv=uv)


def build():
    b = Builder('TheDish_Turret', (0, 0, P.TRACK_Z), region=(0, 0, 1, 0.5))
    base(b)
    deck(b)
    for s in (1, -1):
        b.push(scale(s, 1, 1))
        a_frame(b, s)
        elevation_drive(b)
        b.pop()
    central(b)
    machinery(b)
    return b


def base(b):
    # base drum and machinery floor
    lathe(b, [(R_DRUM, Z_BASE), (R_DRUM, Z_FLOOR)], GREY, segs=64)
    lathe(b, [(R_DRUM, Z_FLOOR), (1.2, Z_FLOOR)], 'Machinery_Deck', segs=64, planar=True, uv=('pack', 0.6))
    lathe(b, [(4.6, Z_BASE), (R_DRUM, Z_BASE)], DARK, segs=64, planar=True, uv=('pack', 0.3))
    lathe(b, [(4.6, P.TOWER_H + 0.02), (4.6, Z_BASE)], DARK, segs=32, uv=('pack', 0.3))
    # ring girder over the bogies
    lathe_sharp(b, [(R_DRUM, 11.62), (6.02, 11.62), (6.02, 11.95), (R_DRUM, 11.95)], GREY, segs=64)
    # panel seams / doors on the drum
    for k in range(16):
        a = 2 * math.pi * (k + 0.5) / 16
        with b.push(rotz(a)):
            box(b, (R_DRUM + 0.015, 0, (11.95 + Z_FLOOR) / 2), (0.03, 0.06, Z_FLOOR - 11.95), GREY,
                uv=('stack', 'seam', (1.0, 0.2)))
    # four bogies with two wheels each
    wz = P.TRACK_Z + 0.5334
    for k in range(4):
        a = math.radians(45 + 90 * k)
        with b.push(rotz(a)):
            for dy in (-0.62, 0.62):
                tube(b, (P.TRACK_R - 0.09, dy, wz), (P.TRACK_R + 0.09, dy, wz), 0.5334, GEAR, 18, caps=(True, True),
                     uv=('stack', 'wheel', (3.4, 1.1)))
                tube(b, (P.TRACK_R - 0.27, dy, wz), (P.TRACK_R + 0.27, dy, wz), 0.16, DARK, 8, caps=(True, True),
                     uv=SMALL)
            for dx in (-0.2, 0.2):
                box(b, (P.TRACK_R + dx, 0, 11.52), (0.05, 2.5, 0.62), DARK, uv=('pack', 0.5))
            box(b, (P.TRACK_R, 0, 11.86), (0.62, 2.6, 0.12), DARK, uv=('pack', 0.5))
            if k >= 2:
                azimuth_drive(b)


def azimuth_drive(b):
    """Gearbox drum facing outward beside a driven bogie, with its motor."""
    y = 1.75
    z = 11.55
    tube(b, (5.55, y, z), (6.42, y, z), 0.64, GREY, 16, caps=(False, True))
    tube(b, (6.42, y, z), (6.5, y, z), 0.3, GREY, 12, caps=(False, True), uv=SMALL)
    for k in range(8):                       # ribs on the drum face
        a = 2 * math.pi * k / 8
        c = V(6.44, y + math.cos(a) * 0.45, z + math.sin(a) * 0.45)
        d = V(0, math.cos(a), math.sin(a))
        beam(b, c - d * 0.17, c + d * 0.17, 0.05, 0.06, GREY, up=(1, 0, 0), uv=SMALL)
    tube(b, (5.9, y + 0.55, z + 0.25), (5.9, y + 1.5, z + 0.25), 0.26, DARK, 10, caps=(True, True), uv=('pack', 0.5))
    box(b, (5.9, y + 1.0, z - 0.3), (0.5, 0.8, 0.5), DARK, uv=('pack', 0.5))


def deck(b):
    # deep box deck: flat walking surface, fascia, chamfered soffit back to the drum
    seg = 56
    kw = dict(segs=seg, a0=DECK_A0, a1=DECK_A1)
    zf = Z_DECK - 0.7
    lathe(b, [(R_DRUM - 0.1, Z_DECK - 1.25), (R_DECK - 0.25, zf)], GREY, **kw)
    lathe(b, [(R_DECK - 0.25, zf), (R_DECK, zf)], GREY, planar=True, uv=('pack', 0.5), **kw)
    lathe(b, [(R_DECK, zf), (R_DECK, Z_DECK)], GREY, **kw)
    lathe(b, [(R_DECK, Z_DECK), (5.15, Z_DECK)], 'Machinery_Deck', planar=True, **kw)
    for a, flip in ((DECK_A0, False), (DECK_A1, True)):
        c, sn = math.cos(a), math.sin(a)
        q = [(r * c, r * sn, z) for r, z in ((R_DRUM - 0.1, Z_DECK - 1.25), (R_DECK - 0.25, zf), (R_DECK, zf),
                                              (R_DECK, Z_DECK), (R_DRUM - 0.1, Z_DECK))]
        poly(b, q[::-1] if flip else q, GREY)
    # railing round the deck edge
    rr = R_DECK - 0.07
    m = 60
    pts = [(rr * math.cos(DECK_A0 + (DECK_A1 - DECK_A0) * i / m), rr * math.sin(DECK_A0 + (DECK_A1 - DECK_A0) * i / m),
            Z_DECK) for i in range(m + 1)]
    c1, s1 = math.cos(DECK_A1), math.sin(DECK_A1)
    c0, s0 = math.cos(DECK_A0), math.sin(DECK_A0)
    pts = [(5.75 * c0, 5.75 * s0, Z_DECK)] + pts            # return along the -X end; the +X end is the stair head
    handrail(b, pts, RED, h=1.05, r=0.024, post_every=8, uv=RAIL)
    polytube(b, [(x, y, z + 0.28) for x, y, z in pts], 0.018, RED, 5, uv=RAIL)
    # stair from the tower ledge up to the deck, rising along the ledge at the +X end of the deck
    r = 6.3
    a_top, a_bot = DECK_A1 + math.radians(1.0), DECK_A1 + math.radians(21)
    p_top = V(r * math.cos(a_top), r * math.sin(a_top), Z_DECK)
    p_bot = V(r * math.cos(a_bot), r * math.sin(a_bot), P.TOWER_H + 0.06)
    stair(b, p_bot, p_top, 0.7, DARK, RED, stack=RAIL)


def a_frame(b, s):
    """One A-frame: triangular in plan (flat inner face against the counterweight, nose pointing outward along the
    elevation axis), tapering to the bearing."""
    loft(b, f_loop(F_Z0), f_loop(F_Z1), GREY)
    tx = F_TOP[0]
    for z in (14.3, 16.7, 19.1):
        polytube(b, f_loop(z, grow=0.012), 0.03, GREY, 4, uv=('stack', 'seam', (1.0, 0.2)))
    # bearing housing at the top
    tube(b, (F_XI - 0.03, 0, P.AXIS_Z), (tx + 0.1, 0, P.AXIS_Z), 0.5, GREY, 18, caps=(True, True))
    tube(b, (tx + 0.1, 0, P.AXIS_Z), (tx + 0.18, 0, P.AXIS_Z), 0.3, DARK, 12, caps=(False, True), uv=SMALL)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        c = V(tx + 0.1, 0.4 * math.cos(a), P.AXIS_Z + 0.4 * math.sin(a))
        tube(b, c, c + V(0.05, 0, 0), 0.04, GEAR, 6, caps=(False, True), uv=SMALL)
    # hatch outline on the back diagonal face (c1)
    z = 14.6
    x, by, ny = f_at(z)
    pa, pb = V(F_XI, by, z), V(x, ny, z)
    x2, by2, ny2 = f_at(z + 1)
    up = unit(V((F_XI + x2) / 2, (by2 + ny2) / 2, z + 1) - (pa + pb) / 2)
    e = unit(pb - pa)
    nrm = unit(np.cross(up, e))
    if nrm[1] < 0:
        nrm = -nrm
    m = frame((pa + pb) / 2, np.cross(up, nrm), up, nrm)
    box(b, (0, 0, 0.012), (0.95, 0.95, 0.024), GREY, m)
    # horn bracket on the nose
    zr0 = Z_HORN - 1.55
    xr = f_at(Z_HORN)[0] - 0.25
    r0 = [(xr, -1.0, zr0), (xr, 1.0, zr0), (xr, 1.0, Z_HORN), (xr, -1.0, Z_HORN)]
    r1 = [(8.4, -0.36, Z_HORN - 0.3), (8.4, 0.36, Z_HORN - 0.3), (8.4, 0.36, Z_HORN), (8.4, -0.36, Z_HORN)]
    loft(b, r0, r1, GREY, caps=(False, True))
    box(b, (6.4, 0, Z_HORN - 0.95), (0.18, 0.18, 0.12), 'Machinery_Lamp', uv=SMALL)
    # vestibule with the white door under the horn
    zv = Z_HORN - 1.62
    xn = f_at(Z_DECK)[0]
    box(b, (xn - 0.05, 0, (Z_DECK + zv) / 2), (1.2, 2.0, zv - Z_DECK), GREY)
    box(b, (xn + 0.08, 1.015, Z_DECK + 0.95), (0.8, 0.03, 1.85), 'Machinery_WhiteDoor')
    box(b, (xn + 0.38, 1.04, Z_DECK + 0.95), (0.04, 0.04, 0.14), DARK, uv=SMALL)
    # ladder up the front diagonal face to the bearing platform
    def face_mid(z, off=0.1):
        x, by, ny = f_at(z)
        pa, pb = V(F_XI, -by, z), V(x, -ny, z)
        e = unit(pb - pa)
        out = V(e[1], -e[0], 0)
        if out[1] > 0:
            out = -out
        return pa + (pb - pa) * 0.62 + out * off, e, out
    zp = 19.9
    p0, e, out = face_mid(Z_DECK)
    p1, _, _ = face_mid(zp)
    d = p1 - p0
    for o in (-0.22, 0.22):
        tube(b, p0 + e * o, p1 + e * o + unit(d) * 1.0, 0.028, RED, 5, uv=RAIL)
    L = np.linalg.norm(d)
    for k in range(1, int(L / 0.3)):
        c = p0 + d * (k * 0.3 / L)
        tube(b, c - e * 0.22, c + e * 0.22, 0.018, RED, 4, uv=RAIL)
    for k in range(0, int(L / 1.8) + 1):
        c = p0 + d * min(1.0, k * 1.8 / L)
        for o in (-0.22, 0.22):
            tube(b, c + e * o, c + e * o - out * 0.12, 0.02, RED, 4, uv=RAIL)
    # bearing platform at the ladder head, wrapping the nose (kept below the axis: the ribs sweep past above)
    x, by, ny = f_at(zp)
    loop = [V(F_XI + 0.5, -by - 0.1, zp), V(F_XI + 0.5, -by - 1.0, zp), V(x + 1.0, -ny - 0.45, zp), V(x + 1.0, ny + 0.2, zp),
            V(x - 0.05, ny + 0.2, zp), V(x - 0.05, -ny, zp)]
    loft(b, [p - V(0, 0, 0.06) for p in loop], loop, 'Machinery_Deck', uv=('pack', 0.6))
    handrail(b, [loop[0], loop[1], loop[2], loop[3], loop[4]], RED, h=0.95, post_every=1.2, uv=RAIL)
    for q in (loop[1], loop[2], loop[3]):
        tube(b, q - V(0, 0, 0.05), V(max(F_XI + 0.2, min(q[0] - 0.9, f_at(zp - 1.2)[0])), q[1] * 0.8, zp - 1.2), 0.035, GREY, 5,
             uv=('stack', 'seam', (1.0, 0.2)))


def elevation_drive(b):
    """Elevation gearbox at the foot of the rack (the +X one), on a pedestal from the A-frame foot."""
    eR = V(0, math.sin(BETA), -math.cos(BETA))      # radial, away from the elevation axis
    eT = V(0, math.cos(BETA), math.sin(BETA))
    o = V(0, 0, P.AXIS_Z)
    m = frame(o, V(1, 0, 0), eT, eR)                # local z = radial distance from the axis
    b.push(m)
    x0, x1 = 1.55, 2.62
    xm = (x0 + x1) / 2
    box(b, (xm, 0.05, 9.55), (x1 - x0 - 0.16, 1.7, 0.9), GREY)
    # gear stages: round bolted housings with a split flange each
    for yc, zc, r in ((0.0, 9.38, 0.86), (0.98, 9.95, 0.6), (-0.92, 9.8, 0.5)):
        tube(b, (x0, yc, zc), (x1, yc, zc), r, GREY, 14, caps=(True, True), uv=('pack', 0.8))
        tube(b, (xm - 0.07, yc, zc), (xm + 0.07, yc, zc), r + 0.08, GREY, 14, caps=(True, True), uv=SMALL)
        for sx, xe in ((-1, x0), (1, x1)):
            tube(b, (xe, yc, zc), (xe + sx * 0.1, yc, zc), r * 0.42, GREY, 10, caps=(sx < 0, sx > 0), uv=SMALL)
            nb = 8 if r > 0.55 else 6
            for k in range(nb):
                t = 2 * math.pi * k / nb
                cy, cz = yc + math.cos(t) * r * 0.8, zc + math.sin(t) * r * 0.8
                tube(b, (xe, cy, cz), (xe + sx * 0.05, cy, cz), 0.055, GEAR, 5, caps=(sx < 0, sx > 0), uv=SMALL)
    # cooling ribs on the outer end
    for k in range(5):
        y = -0.6 + 1.3 * k / 4
        box(b, (xm, y, 10.03), (x1 - x0 - 0.3, 0.05, 0.1), GREY, uv=('stack', 'rib', (1.2, 0.3)))
    # pinion on the rack
    tube(b, (2.02, 0, 8.56), (2.46, 0, 8.56), 0.2, GEAR, 12, caps=(True, True), uv=SMALL)
    # motor on the inboard side
    tube(b, (0.55, 0.3, 9.45), (x0, 0.3, 9.45), 0.3, DARK, 12, caps=(True, False), uv=('pack', 0.5))
    box(b, (1.0, 0.3, 9.85), (0.5, 0.4, 0.2), DARK, uv=SMALL)
    b.pop()
    # pedestal down to the base ring
    c = o + eR * 9.6 + V(2.06, 0, 0)
    box(b, (c[0], c[1] - 0.1, (c[2] - 0.6 + 11.95) / 2), (1.0, 1.1, c[2] - 0.6 - 11.95), GREY)
    box(b, (c[0], 5.0, 12.2), (1.1, 2.9, 0.5), GREY, uv=('pack', 0.6))


HOUSE_Y0, HOUSE_Y1, HOUSE_TOP = -5.85, -3.85, 15.0
STAIR_X0, STAIR_X1 = -1.25, -0.4


def central(b):
    """Enclosure of the master equatorial column between the frames, the front house with its stair slot, the
    gangway to the upper door and the ship ladder down to the tower ledge."""
    # central tower (the counterweight slot passes around it)
    box(b, (0, -0.3, (Z_FLOOR + 19.5) / 2), (2.7, 2.4, 19.5 - Z_FLOOR), GREY)
    box(b, (0, -0.3, 19.56), (2.9, 2.6, 0.12), GREY, uv=('pack', 0.5))
    xd = (STAIR_X0 + STAIR_X1) / 2
    box(b, (xd, -1.52, HOUSE_TOP + 1.0), (0.8, 0.04, 2.0), RED, skip=(2,))
    box(b, (xd, -1.545, HOUSE_TOP + 1.45), (0.36, 0.02, 0.45), 'Machinery_WhiteDoor', uv=SMALL)
    # front house in two blocks either side of the stair slot
    yc, dy = (HOUSE_Y0 + HOUSE_Y1) / 2, HOUSE_Y1 - HOUSE_Y0
    zc, dz = (Z_DECK + HOUSE_TOP) / 2 - 0.05, HOUSE_TOP - Z_DECK + 0.1
    XS = 1.5           # the counterweight cheeks pass over the house outside this: the house is notched there
    for x0, x1, top in ((-F_XI + 0.02, -XS, 13.85), (-XS, STAIR_X0, HOUSE_TOP), (STAIR_X1, XS, HOUSE_TOP),
                        (XS, F_XI - 0.02, 13.85)):
        box(b, ((x0 + x1) / 2, yc, (Z_DECK + top) / 2 - 0.05), (x1 - x0, dy, top - Z_DECK + 0.1), GREY)
        if top < HOUSE_TOP:
            continue
        n = max(1, int((x1 - x0) / 1.0))
        for k in range(n):
            xx = x0 + (x1 - x0) * (k + 0.5) / n
            box(b, (xx, HOUSE_Y0 + 0.12, HOUSE_TOP + 0.14), ((x1 - x0) / n * 0.55, 0.24, 0.28), GREY,
                uv=('stack', 'parapet', (0.8, 0.5)))
    box(b, (-1.48, HOUSE_Y0 - 0.015, Z_DECK + 0.98), (0.42, 0.03, 1.95), GREY, skip=(2,))
    box(b, (0.55, HOUSE_Y0 - 0.015, Z_DECK + 0.98), (0.8, 0.03, 1.95), RED, skip=(2,))
    box(b, (0.55, HOUSE_Y0 - 0.035, Z_DECK + 1.4), (0.36, 0.02, 0.45), 'Machinery_WhiteDoor', uv=SMALL)
    # stair in the slot, then the gangway through the counterweight slot to the upper door
    stair(b, (xd, HOUSE_Y0 - 0.25, Z_DECK), (xd, HOUSE_Y1 - 0.1, HOUSE_TOP), STAIR_X1 - STAIR_X0 - 0.08, DARK, RED,
          stack=RAIL)
    box(b, (xd, (HOUSE_Y1 - 0.1 - 1.5) / 2, HOUSE_TOP - 0.03), (STAIR_X1 - STAIR_X0, abs(HOUSE_Y1 - 0.1 + 1.5), 0.06), DARK,
        uv=('pack', 0.5))
    for x in (STAIR_X0 + 0.03, STAIR_X1 - 0.03):
        handrail(b, [(x, HOUSE_Y1 - 0.1, HOUSE_TOP), (x, -1.56, HOUSE_TOP)], RED, h=1.0, uv=RAIL)
    # ship ladder from the tower ledge up to the deck edge at the front
    a = math.radians(-112)
    er = V(math.cos(a), math.sin(a), 0)
    stair(b, er * 7.0 + V(0, 0, P.TOWER_H + 0.06), er * (R_DECK + 0.02) + V(0, 0, Z_DECK), 0.6, DARK, RED, stack=RAIL,
          rise=0.24, tread_d=0.16)


def machinery(b):
    """Cabinets and plant on the machinery floor at the back, air conditioners on the drum."""
    for x, y, sx, sy, sz in ((-0.2, 3.3, 1.6, 0.7, 0.95), (0.9, 4.2, 0.8, 0.8, 1.1), (-1.1, 4.3, 0.9, 0.6, 0.9)):
        box(b, (x, y, Z_FLOOR + sz / 2), (sx, sy, sz), DARK, uv=('pack', 0.6), caps=(False, True))
    tube(b, (-0.9, 2.4, Z_FLOOR), (-0.9, 2.4, Z_FLOOR + 0.9), 0.3, GREY, 10, caps=(False, True), uv=('pack', 0.5))
    # low rail across the back of the machinery floor
    rr = R_DRUM - 0.1
    pts = [(rr * math.cos(a), rr * math.sin(a), Z_FLOOR) for a in np.linspace(math.radians(62), math.radians(118), 9)]
    handrail(b, pts, RED, h=1.0, uv=RAIL, post_every=8)
    # air conditioners under the deck on both sides (3848)
    for a in (math.radians(183), math.radians(197), math.radians(-3), math.radians(-17), math.radians(255)):
        with b.push(rotz(a)):
            box(b, (R_DECK + 0.18, 0, Z_DECK - 0.36), (0.4, 0.95, 0.62), 'Machinery_WhiteDoor', uv=('stack', 'ac', (1.5, 1.2)))
            tube(b, (R_DECK + 0.38, 0, Z_DECK - 0.36), (R_DECK + 0.4, 0, Z_DECK - 0.36), 0.26, DARK, 12, caps=(False, True), uv=SMALL)
    # cable drape from the deck down to the tower ledge at the front (azimuth cable wrap)
    polytube(b, [(-3.2, -4.4, Z_DECK - 0.2), (-3.4, -4.7, 12.0), (-3.3, -4.5, 11.4)], 0.06, 'Machinery_DarkRubber', 6,
             uv=SMALL)


def collision_volumes():
    """Convex volumes (8 corners each, world coordinates at azimuth 0) used by check.py for the 0..60 deg sweep."""
    vols = {}
    for s in (1, -1):
        vols[f'frame{s:+d}'] = f_loop(F_Z0, s) + f_loop(F_Z1, s)
        vols[f'horn{s:+d}'] = [(s * 4.4, -1.0, Z_HORN - 1.55), (s * 4.4, 1.0, Z_HORN - 1.55), (s * 4.4, 1.0, Z_HORN),
                               (s * 4.4, -1.0, Z_HORN), (s * 8.4, -0.36, Z_HORN - 0.3), (s * 8.4, 0.36, Z_HORN - 0.3),
                               (s * 8.4, 0.36, Z_HORN), (s * 8.4, -0.36, Z_HORN)]

    def bx8(c, size):
        x, y, z = c
        a, d, e = size[0] / 2, size[1] / 2, size[2] / 2
        return [(x + i * a, y + j * d, z + k * e) for k in (-1, 1) for j in (-1, 1) for i in (-1, 1)]
    vols['centralTower'] = bx8((0, -0.3, (Z_FLOOR + 19.62) / 2), (2.9, 2.6, 19.62 - Z_FLOOR))
    vols['house'] = bx8((0, (HOUSE_Y0 + HOUSE_Y1) / 2, (Z_DECK + HOUSE_TOP + 0.28) / 2), (3.0, HOUSE_Y1 - HOUSE_Y0, HOUSE_TOP + 0.28 - Z_DECK))
    vols['houseLow'] = bx8((0, (HOUSE_Y0 + HOUSE_Y1) / 2, (Z_DECK + 13.85) / 2), (2 * F_XI, HOUSE_Y1 - HOUSE_Y0, 13.85 - Z_DECK))
    vols['gangway'] = bx8((-0.82, -2.7, HOUSE_TOP + 0.5), (0.9, 2.4, 1.1))
    vols['drum'] = bx8((0, 0, (Z_BASE + Z_FLOOR) / 2), (2 * R_DRUM * 0.7, 2 * R_DRUM * 0.7, Z_FLOOR - Z_BASE))
    return vols
