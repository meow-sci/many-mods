"""TheDish_Tower: the three-storey rendered concrete tower, windows, entrance, balcony, stairs, track."""
import math

import numpy as np

import params as P
from geo import (V, Builder, beam, box, frame, handrail, lathe, lathe_sharp, loft, poly, polytube, prism, rotz, stair,
                 translate, tube, unit)

R_BASE, R_WAIST, Z_WAIST = 6.6, 6.1, 9.3
R_LEDGE, Z_LEDGE0 = 7.2, 10.42
DOOR_AZ = math.radians(90)
HALF = 0.65 / 6.3            # window half angle
SILLS = [0.6, 4.1, 7.4]
WIN_H = 1.62
FLOOR3 = 6.75                # top storey floor = balcony level


def wall_r(z):
    if z <= Z_WAIST:
        return R_BASE + (R_WAIST - R_BASE) * z / Z_WAIST
    t = min(1.0, (z - Z_WAIST) / (Z_LEDGE0 - Z_WAIST)) * 0.93
    return R_WAIST + (R_LEDGE - 0.12 - R_WAIST) * (1 - math.sqrt(1 - t * t)) / (1 - math.sqrt(1 - .93 * .93))


def wp(a, z, off=0.0):
    r = wall_r(z) + off
    return V(r * math.cos(a), r * math.sin(a), z)


def openings():
    """(azimuth, half angle, z0, z1, kind)."""
    out = []
    for k in range(16):
        a = DOOR_AZ + k * math.radians(22.5)
        if k == 0:
            out.append((a, HALF, FLOOR3, FLOOR3 + 2.25, 'door'))
        else:
            out.append((a, HALF, SILLS[2], SILLS[2] + WIN_H, 'window'))
    for k in range(8):
        out.append((DOOR_AZ + k * math.radians(45), HALF, SILLS[1], SILLS[1] + WIN_H, 'window'))
    for k in range(8):
        a = DOOR_AZ + math.radians(22.5) + k * math.radians(45)
        out.append((a, HALF, SILLS[0], SILLS[0] + WIN_H, 'window'))
    out.append((DOOR_AZ + math.pi, 1.45 / 6.55, 0.0, 2.55, 'entrance'))
    return out


def build():
    b = Builder('TheDish_Tower', (0, 0, 0))
    ops = openings()
    two_pi = 2 * math.pi
    # --- wall grid with holes ---------------------------------------------------------------------------------
    edges = set()
    for a, h, *_ in ops:
        edges.add(round((a - h) % two_pi, 6))
        edges.add(round((a + h) % two_pi, 6))

    def in_hole_a(x):
        return any(abs((x - a + math.pi) % two_pi - math.pi) < h - 1e-4 for a, h, *_ in ops)

    reg = [two_pi * i / 96 for i in range(96)]
    angs = sorted(edges | {round(x, 6) for x in reg if not in_hole_a(x)
                           and all(abs((x - e + math.pi) % two_pi - math.pi) > 0.012 for e in edges)})
    zs = {0.0, 0.25, Z_WAIST}
    for _, _, z0, z1, _ in ops:
        zs.add(z0)
        zs.add(z1)
    nflare = 8
    for i in range(1, nflare + 1):
        zs.add(Z_WAIST + (Z_LEDGE0 - Z_WAIST) * i / nflare)
    zs = sorted(zs)
    zz = []
    for z0, z1 in zip(zs, zs[1:]):          # no tall cells
        k = max(1, int(math.ceil((z1 - z0) / 2.0)))
        zz += [z0 + (z1 - z0) * i / k for i in range(k)]
    zz.append(zs[-1])
    na, nz = len(angs), len(zz)
    verts = [wp(a, z) for a in angs for z in zz]
    lens = [0.0]
    for z0, z1 in zip(zz, zz[1:]):
        lens.append(lens[-1] + math.hypot(z1 - z0, wall_r(z1) - wall_r(z0)))
    faces, uvs = [], []
    for i in range(na):
        i2 = (i + 1) % na
        a0, a1 = angs[i], angs[i2] if i2 else angs[0] + two_pi
        am = (a0 + a1) / 2
        for j in range(nz - 1):
            zm = (zz[j] + zz[j + 1]) / 2
            if any(abs((am - a + math.pi) % two_pi - math.pi) < h and z0 < zm < z1 for a, h, z0, z1, _ in ops):
                continue
            faces.append([i * nz + j, i2 * nz + j, i2 * nz + j + 1, i * nz + j + 1])
            ua, ub = a0 * R_BASE, a1 * R_BASE
            uvs.append([(ua, lens[j]), (ub, lens[j]), (ub, lens[j + 1]), (ua, lens[j + 1])])
    b.add(verts, faces, 'Tower_Render', uvs, smooth=True)

    # --- ledge slab, roof, track ---------------------------------------------------------------------------------
    r_under = wall_r(Z_LEDGE0)
    lathe_sharp(b, [(r_under, Z_LEDGE0), (R_LEDGE, Z_LEDGE0), (R_LEDGE, P.TOWER_H)], 'Tower_Concrete', segs=96)
    lathe(b, [(R_LEDGE, P.TOWER_H), (6.05, P.TOWER_H)], 'Tower_Concrete', segs=96, planar=True)
    # track plinth and rail
    zt = P.TRACK_Z
    lathe_sharp(b, [(6.05, P.TOWER_H), (6.05, zt - 0.13), (5.80, zt - 0.13)], 'Tower_Concrete', segs=96)
    lathe_sharp(b, [(5.80, zt - 0.13), (5.80, zt - 0.03), (5.76, zt), (5.62, zt), (5.58, zt - 0.03), (5.58, zt - 0.13)],
                'Tower_Track', segs=96, uv=('stack', 'rail', (4.0, 0.5)))
    lathe_sharp(b, [(5.58, zt - 0.13), (5.33, zt - 0.13), (5.33, P.TOWER_H)], 'Tower_Concrete', segs=96)
    lathe(b, [(5.33, P.TOWER_H), (1.0, P.TOWER_H)], 'Tower_Concrete', segs=48, planar=True)
    # independent central column carrying the master equatorial (static; the counterweight slot passes around it)
    lathe_sharp(b, [(1.0, P.TOWER_H), (1.0, 12.6), (0.8, 13.2), (0.8, 19.3), (1.0, 19.5), (1.0, 20.25), (0.0, 20.45)],
                'Tower_Concrete', segs=20)
    # plinth at the ground
    lathe_sharp(b, [(R_BASE + 0.06, -0.01), (R_BASE + 0.06, 0.22), (R_BASE - 0.005, 0.25)], 'Tower_Concrete', segs=96)

    # solid underside in the wall's finish: on a rocket the tower is seen from below
    lathe(b, [(0.0, -0.01), (R_BASE + 0.06, -0.01)], 'Tower_Render', segs=96, planar=True)

    # --- openings ----------------------------------------------------------------------------------------------
    rng = np.random.RandomState(7)
    for a, h, z0, z1, kind in ops:
        opening(b, a, h, z0, z1, kind, rng)

    balcony_and_stairs(b)
    ledge_rail(b)
    lights_and_pipe(b)
    return b


def opening(b, a, h, z0, z1, kind, rng):
    """Splayed white reveal, glass, frame bars, blind. Local frame: x tangential, y outward, z up, origin on the
    chord through the hole's bottom corners."""
    stack_rev = ('stack', 'reveal-' + kind, (2.0, 2.4))
    c0, c1 = wp(a - h, z0), wp(a + h, z0)
    t0, t1 = wp(a - h, z1), wp(a + h, z1)
    n = V(math.cos(a), math.sin(a), 0)
    tx = V(-math.sin(a), math.cos(a), 0)
    # hole corners, counter-clockwise seen from outside: tangential +tx is to the left when looking at the tower
    # from outside?  Seen from outside (looking along -n), +tx points to the viewer's right when n x tx = +z ...
    outer = [c1, c0, t0, t1]       # start at the +tx bottom corner
    depth = 0.46 if kind != 'entrance' else 0.5
    splay = 0.11
    w = np.linalg.norm(c1 - c0)
    mid = (c0 + c1) / 2 - n * depth
    hw = w / 2 - splay
    zb = z0 + (splay if kind == 'window' else 0.0)
    zt = z1 - splay
    inner = [mid + tx * hw + V(0, 0, zb - z0), mid - tx * hw + V(0, 0, zb - z0),
             mid - tx * hw + V(0, 0, zt - z0), mid + tx * hw + V(0, 0, zt - z0)]
    # which order is CCW from outside?  outward normal n; polygon normal of 'outer':
    nn = np.cross(outer[1] - outer[0], outer[2] - outer[1])
    if np.dot(nn, n) < 0:
        outer.reverse()
        inner.reverse()
    # reveal faces (facing into the opening): quads outer[i], inner[i], inner[i+1], outer[i+1] reversed to face in
    for i in range(4):
        j = (i + 1) % 4
        q = [outer[i], outer[j], inner[j], inner[i]]
        if kind != 'window' and abs(outer[i][2] - outer[j][2]) < 1e-6 and outer[i][2] < (z0 + z1) / 2:
            poly(b, q, 'Tower_Concrete', uv=stack_rev)       # door threshold
        else:
            poly(b, q, 'Tower_WindowReveal', uv=stack_rev)
    # proud white surround
    fw, proud = 0.1, 0.035
    oc = [np.array(p) for p in outer]
    cen = sum(oc) / 4
    for i in range(4):
        j = (i + 1) % 4
        if kind != 'window' and abs(oc[i][2] - oc[j][2]) < 1e-6 and oc[i][2] < cen[2]:
            continue
        e = unit(oc[j] - oc[i])
        out = unit(np.cross(e, n))          # in-plane, pointing away from the opening centre
        if np.dot(out, (oc[i] + oc[j]) / 2 - cen) < 0:
            out = -out
        # a door's side bars stop at the floor
        foot = min(p[2] for p in oc) if kind != 'window' else -1.0
        p0 = oc[i] - e * (0 if abs(oc[i][2] - foot) < 1e-6 else fw) + out * fw / 2
        p1 = oc[j] + e * (0 if abs(oc[j][2] - foot) < 1e-6 else fw) + out * fw / 2
        # push the bar out to the wall surface at its own height
        beam(b, p0 + n * (proud - 0.06), p1 + n * (proud - 0.06), fw, 0.12 + 0.0, 'Tower_WindowReveal', up=n,
             uv=('stack', 'surround', (2.2, 0.3)))
    m = frame(mid - tx * hw + V(0, 0, zb - z0), tx, n, V(0, 0, 1))
    iw, ih = 2 * hw, zt - zb
    stack_g = ('stack', 'glass-' + kind, (1.6, 2.4))
    if kind == 'window':
        prism(b, [(0, -0.02), (iw, -0.02), (iw, 0), (0, 0)], 0, ih, 'Tower_Glass', m, caps=(False, False),
              uv=stack_g, skip=(0, 1, 3))
        # frame: perimeter and one mullion + transom
        fr = 0.05
        for (x0, x1, y0, y1) in ((0, iw, 0, fr), (0, iw, ih - fr, ih), (0, fr, fr, ih - fr), (iw - fr, iw, fr, ih - fr),
                                 (iw / 2 - fr / 2, iw / 2 + fr / 2, fr, ih - fr)):
            box(b, ((x0 + x1) / 2, 0.02, (y0 + y1) / 2), (x1 - x0, 0.04, y1 - y0), 'Tower_WindowReveal', m,
                uv=('stack', 'bar', (1.6, 0.2)))
        f = rng.uniform(0.15, 0.7)
        for x0, x1 in ((fr, iw / 2 - fr / 2), (iw / 2 + fr / 2, iw - fr)):
            ff = f if rng.rand() > 0.25 else rng.uniform(0.1, 0.9)
            bh = (ih - 2 * fr) * ff
            box(b, ((x0 + x1) / 2, 0.012, ih - fr - bh / 2), (x1 - x0, 0.012, bh), 'Tower_Blind', m,
                uv=('stack', 'blind', (0.6, 1.4)), skip=(2,))
    elif kind == 'door':
        box(b, (iw / 2, -0.03, ih / 2), (iw, 0.06, ih), 'Tower_Door', m, uv=('pack', 1.0), skip=(0,))
        box(b, (iw / 2, 0.012, ih * 0.68), (0.36, 0.02, 0.5), 'Tower_Glass', m, uv=stack_g, skip=(0,))
        box(b, (iw * 0.86, 0.03, ih * 0.47), (0.04, 0.06, 0.14), 'Tower_GreySteel', m, uv=('stack', 'bar', (1.6, 0.2)))
    else:
        prism(b, [(0, -0.02), (iw, -0.02), (iw, 0), (0, 0)], 0, ih, 'Tower_Glass', m, caps=(False, False),
              uv=('pack', 1.0), skip=(0, 1, 3))
        fr = 0.07
        bars = [(0, iw, 0, 0.12), (0, iw, ih - fr, ih), (0, fr, 0, ih), (iw - fr, iw, 0, ih),
                (0, iw, ih * 0.80, ih * 0.80 + fr)]
        for k in (0.25, 0.5, 0.75):
            bars.append((iw * k - fr / 2, iw * k + fr / 2, 0, ih))
        for (x0, x1, y0, y1) in bars:
            box(b, ((x0 + x1) / 2, 0.025, (y0 + y1) / 2), (x1 - x0, 0.05, y1 - y0), 'Tower_WindowReveal', m,
                uv=('stack', 'bar', (1.6, 0.2)))
        for k in (0.46, 0.54):
            box(b, (iw * k, 0.07, ih * 0.42), (0.03, 0.04, 0.35), 'Tower_GreySteel', m, uv=('stack', 'bar', (1.6, 0.2)))
        # canopy slab over the entrance and a step
        mo = frame(wp(a, 0) , tx, n, V(0, 0, 1))
        box(b, (0, 0.75, 2.78), (3.4, 1.6, 0.12), 'Tower_Concrete', mo)
        box(b, (0, 0.8, 0.06), (3.6, 1.7, 0.12), 'Tower_Concrete', mo)


RED = 'Tower_RedPaint'
STEEL = 'Tower_GreySteel'
RAILUV = ('stack', 'redrail', (3.0, 0.15))


def balcony_and_stairs(b):
    a = DOOR_AZ
    n = V(math.cos(a), math.sin(a), 0)
    tx = V(-math.sin(a), math.cos(a), 0)       # to the left when facing the door from outside
    m = frame(V(0, 0, 0), tx, n, V(0, 0, 1))   # local x: to the right seen from outside, y: outward (mirrored frame)
    b.push(m)
    rw = wall_r(FLOOR3)
    y0, y1 = rw - 0.05, 7.45
    xl, xr = -2.45, 1.55
    z = FLOOR3
    # deck
    box(b, ((xl + xr) / 2, (y0 + y1) / 2, z - 0.04), (xr - xl, y1 - y0, 0.08), STEEL)
    for x in (xl + 0.05, xr - 0.05, -0.75):
        beam(b, (x, y0, z - 0.2), (x, y1, z - 0.2), 0.1, 0.22, STEEL)
        beam(b, (x, y0 + 0.02, z - 1.25), (x, y1 - 0.15, z - 0.3), 0.07, 0.07, STEEL)     # knee brace
    beam(b, (xl, y1 - 0.05, z - 0.2), (xr, y1 - 0.05, z - 0.2), 0.1, 0.22, STEEL)
    # stair geometry: lower flight rises outward on the right part, upper flight returns to the ledge
    sw = 0.78
    xs1 = xr - sw / 2 - 0.05          # lower flight centre
    xs2 = xs1 - sw - 0.08             # upper flight centre
    zl = 8.75                         # landing
    yl = 9.05                         # landing inner edge
    handrail(b, [(xs1 - sw / 2, y1, z), (xl, y1, z), (xl, y0 + 0.05, z)], RED, uv=RAILUV)
    handrail(b, [(xr, y0 + 0.05, z), (xr, y1, z)], RED, uv=RAILUV)
    stair(b, (xs1, y1, z), (xs1, yl, zl), sw, STEEL, RED, uv=None, stack=RAILUV)
    # landing
    lx0, lx1 = xs2 - sw / 2 - 0.02, xs1 + sw / 2 + 0.02
    box(b, ((lx0 + lx1) / 2, yl + 0.45, zl - 0.03), (lx1 - lx0, 0.9, 0.06), STEEL)
    handrail(b, [(lx0, yl, zl), (lx0, yl + 0.9, zl), (lx1, yl + 0.9, zl), (lx1, yl, zl)], RED, uv=RAILUV)
    # landing props back to the wall
    for x in (lx0 + 0.05, lx1 - 0.05):
        beam(b, (x, yl + 0.8, zl - 0.1), (x, wall_r(6.6) , 6.3), 0.08, 0.08, STEEL)
    stair(b, (xs2, yl, zl), (xs2, R_LEDGE + 0.02, P.TOWER_H), sw, STEEL, RED, stack=RAILUV)
    b.pop()


def ledge_rail(b):
    """Red railing round the ledge with a gap at the head of the stairs."""
    rr = R_LEDGE - 0.08
    gap0 = DOOR_AZ - 0.2 / rr           # stair head: local x -0.14..0.64 (viewer's right = increasing azimuth)
    gap1 = DOOR_AZ + 0.7 / rr
    n = 88
    a_start, a_end = gap1, gap0 + 2 * math.pi
    pts = [(rr * math.cos(a_start + (a_end - a_start) * i / n), rr * math.sin(a_start + (a_end - a_start) * i / n),
            P.TOWER_H) for i in range(n + 1)]
    handrail(b, pts, RED, h=1.05, r=0.024, post_every=10, uv=RAILUV)
    # extra low rail
    polytube(b, [(x, y, z + 0.28) for x, y, z in pts], 0.018, RED, 5, uv=RAILUV)


def lights_and_pipe(b):
    lampuv = ('stack', 'lamp', (0.6, 0.4))
    for k in range(8):
        a = DOOR_AZ + math.radians(11.25 + 45 * k)
        r = R_LEDGE - 0.35
        m = frame(V(r * math.cos(a), r * math.sin(a), Z_LEDGE0), V(-math.sin(a), math.cos(a), 0),
                  V(math.cos(a), math.sin(a), 0), V(0, 0, 1))
        b.push(m)
        tube(b, (0, 0, 0), (0, 0, -0.2), 0.02, STEEL, 5, uv=lampuv)
        tube(b, (0, 0, -0.2), (0, 0.06, -0.42), 0.07, STEEL, 8, r1=0.13, uv=lampuv, caps=(True, False))
        tube(b, (0, 0.06, -0.42), (0, 0.062, -0.425), 0.125, 'Tower_Lamp', 8, uv=lampuv, caps=(False, True))
        b.pop()
    # downpipe right of the balcony
    a = DOOR_AZ + math.radians(15.5)
    pts = [wp(a, Z_LEDGE0 - 0.02, 0.0)] + [wp(a, z, 0.09) for z in (9.6, 9.3, 6.0, 3.0, 0.3)]
    polytube(b, pts, 0.055, STEEL, 6, uv=('stack', 'pipe', (10.0, 0.4)))
    for z in (8.5, 6.0, 3.5, 1.0):
        p = wp(a, z, 0.09)
        tube(b, p - V(0, 0, 0.03), p + V(0, 0, 0.03), 0.07, STEEL, 6, uv=lampuv)
