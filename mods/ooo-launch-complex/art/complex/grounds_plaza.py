"""Module grounds: the plaza between Mission Control, the Science Center and the loop. Pavers (the Plaza slab), with
bands of light kerb stone in rings round Mission Control that follow its curved steps and stop short of the Science
Center's, the emblem inlaid on the axis toward the pad, three flag poles with the site flag, the landmark (Whisker 0,
the first sounding rocket launched here, on its plinth), square planters with shrubs, benches facing the rings, bike
racks by the doors, litter bins, lamps.

Nothing tall stands on the line from Mission Control to the pad."""
import math

from kit import layout as lay, L

TOP = 0.0
PLAZA = [tuple(p) for p in L['plaza']]
ADMIN = L['domes']['admin']
SCI = L['domes']['science']
AX = math.radians(ADMIN['axis'])
STEPS_OUT = L['steps']['count'] * L['steps']['tread']
BAND_HALF = .225
SEAL_RADIUS, SEAL_RING_RADIUS = 3.5, 4.1
SEAL_CLEARANCE = .04                   # compensates for the chord at the skewed cut end


def P(c, r, a):
    return (c[0] + r * math.cos(a), c[1] + r * math.sin(a))


def seal_radius_from_admin():
    return lay.BUBBLES['admin'].floor_r + STEPS_OUT + 17.5


def inside(p, margin=0.0):
    if not lay.inside_poly(p, PLAZA):
        return False
    if margin <= 0:
        return True
    n = len(PLAZA)
    for i in range(n):
        a, b = PLAZA[i], PLAZA[(i + 1) % n]
        ab = (b[0] - a[0], b[1] - a[1])
        t = max(0, min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1]) / (ab[0] ** 2 + ab[1] ** 2)))
        if math.dist(p, (a[0] + ab[0] * t, a[1] + ab[1] * t)) < margin:
            return False
    return True


def clear_of_domes(p, extra):
    return all(math.dist(p, b.c) > b.floor_r + STEPS_OUT + extra for b in lay.BUBBLES.values())


def sight(p):
    """Distance from the line Mission Control -> pad."""
    a, b = ADMIN['centre'], (0.0, 0.0)
    ab = (b[0] - a[0], b[1] - a[1])
    t = max(0, min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1]) / (ab[0] ** 2 + ab[1] ** 2)))
    return math.dist(p, (a[0] + ab[0] * t, a[1] + ab[1] * t))


def on_road(p, net, margin):
    from grounds_roads import W
    pts = net['loop'] + [q for b in net['branches'] for q in b['pts']]
    return any(math.dist(p, q) < W / 2 + .3 + margin for q in pts)


def build(M, net):
    aprons(M)
    rings(M)
    seal = emblem(M)
    flags(M)
    rocket(M)
    furniture(M, net, seal)
    M.visit('plaza', 'Plaza', (-280.0, -75.0, TOP), 194)
    for p in ((-280, -75), (-245, -95), (-275, -130), (-235, -150)):
        M.light('point', (p[0], p[1], 5.0), range=18, intensity=500, when='night')


def aprons(M):
    """Paving from the foot of each dome's entrance (its steps and cart ramps) out to the plaza, 2 mm under the plaza's
    top so the plaza wins where they overlap: no gap and no step between ramp, apron and plaza."""
    ST = L['steps']
    for name in ('admin', 'science'):
        B = lay.BUBBLES[name]
        a0, a1 = [math.radians(L['domes'][name]['axis'] + x) for x in L['domes'][name]['steps']]
        r0 = B.floor_r + .6 + (ST['count'] - 1) * ST['tread'] - .1
        r1 = r0 + 4.5
        n = max(4, int((a1 - a0) * r1 / 2.0))
        for i in range(n):
            b0, b1 = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
            quad = [P(B.c, r0, b0), P(B.c, r1, b0), P(B.c, r1, b1), P(B.c, r0, b1)]
            if lay.poly_area(quad) < 0:
                quad = quad[::-1]
            with M.piece('Plaza', 'Paver', interior=False) as s:
                s.prism_z(quad, -.3, TOP + .008)
            M.collider_hull([(x, y, z) for x, y in quad for z in (-.3, TOP + .008)])


def rings(M):
    """Bands 0.45 m wide of dark stone (asphalt-grey), 6 mm proud of the pavers, every 7 m outward from the steps' foot."""
    c = ADMIN['centre']
    r0 = lay.BUBBLES['admin'].floor_r + STEPS_OUT
    with M.piece('PlazaRings', 'Asphalt', interior=False, shadow=False) as s:
        for k in range(1, 14):
            r = r0 + 7.0 * k
            run = []
            for i in range(721):
                a = math.radians(i * .5)
                p = P(c, r, a)
                ok = inside(p, .5) and clear_of_domes(p, 1.0)
                if ok:
                    run.append(a)
                if (not ok or i == 720) and len(run) > 2:
                    band(s, c, r, run)
                if not ok:
                    run = []


def band(s, c, r, angles):
    start, end = angles[0], angles[-1]
    radii = (r - BAND_HALF, r + BAND_HALF)

    def segment(starts, ends):
        # Chords of the outer edge may fall at most 1 cm inside the circle.
        step = 2 * math.acos(1 - .01 / radii[1])
        n = max(1, math.ceil(max(b - a for a, b in zip(starts, ends)) / step))
        profile = ((0, TOP + .004), (1, TOP + .004), (1, TOP + .016), (0, TOP + .016))
        s.rings([[(*P(c, radii[k], starts[k] + (ends[k] - starts[k]) * i / n), z)
                  for k, z in profile] for i in range(n + 1)])

    # Terminate both edges of an intersecting band on the outside of the
    # seal's dark stone ring. Their angles differ, so the end of the band
    # follows the cutout instead of crossing the emblem or leaving square ends.
    seal_r = seal_radius_from_admin()
    clear = SEAL_RING_RADIUS + SEAL_CLEARANCE
    if all(abs(rr - seal_r) < clear for rr in radii):
        half_angles = [math.acos((rr * rr + seal_r * seal_r - clear * clear) / (2 * rr * seal_r))
                       for rr in radii]
        axis = AX % math.tau
        left, right = axis - max(half_angles), axis + max(half_angles)
        if start < right and end > left:
            if start < left:
                segment((start, start), tuple(axis - a for a in half_angles))
            if end > right:
                segment(tuple(axis + a for a in half_angles), (end, end))
            return
    segment((start, start), (end, end))


def emblem(M):
    """The 7 m emblem inlaid on the pad axis, just above its dark stone surround."""
    c = P(ADMIN['centre'], seal_radius_from_admin(), AX)
    up = (math.cos(AX), math.sin(AX), 0)
    with M.piece('Emblem', 'Signs', interior=False, shadow=False) as s, s.cell('Emblem', axis=(0, 0, 1), up=up):
        s.cylinder((c[0], c[1], TOP + .004), (c[0], c[1], TOP + .018), SEAL_RADIUS, 48)
    with M.piece('PlazaRings', 'Asphalt', interior=False, shadow=False) as s:
        s.ring(c, SEAL_RADIUS, SEAL_RING_RADIUS, TOP + .004, TOP + .016, n=48)
    return c


def flags(M):
    """Three poles in a row by the steps, south of the axis; the flags fly toward the north-east."""
    c = ADMIN['centre']
    r = lay.BUBBLES['admin'].floor_r + STEPS_OUT + 6.0
    for k in range(3):
        a = AX - math.radians(14 + 4 * k)
        p = P(c, r, a)
        M.place('FlagPole', (p[0], p[1], TOP), 0)
        M.collider_cylinder((p[0], p[1], TOP), (p[0], p[1], 3.0), .12)
        wind = (math.cos(math.radians(40)), math.sin(math.radians(40)))
        with M.piece('Flags', 'Grounds', interior=False) as s, s.surface('FlagMeow'):
            # 1.8 x 1.2 m in three panels that wave a little, 2 cm thick
            zt, zb = 8.75, 7.55
            prev = None
            for i in range(4):
                x = .05 + .6 * i
                y = .12 * math.sin(i * 1.7 + k)
                q = (p[0] + wind[0] * x - wind[1] * y, p[1] + wind[1] * x + wind[0] * y)
                if prev is not None:
                    d = lay.norm((q[0] - prev[0], q[1] - prev[1], 0))
                    n = (-d[1] * .01, d[0] * .01)
                    s.obox(((prev[0] + q[0]) / 2, (prev[1] + q[1]) / 2, (zt + zb) / 2),
                           ((q[0] - prev[0]) / 2 * 1.02, (q[1] - prev[1]) / 2 * 1.02, 0), (n[0], n[1], 0), (0, 0, (zt - zb) / 2))
                prev = q


def rocket(M):
    """Whisker 0, a two-stage sounding rocket 13 m tall on a plinth, in the plaza's south-east corner."""
    c = (-233.0, -140.0)
    if not inside(c, 6):
        c = (-236.0, -128.0)
    with M.piece('Landmark', 'Grounds', interior=False) as s:
        with s.surface('Concrete'):                           # plinth with a chamfered cap, a step all round
            s.box((c[0] - 2.4, c[1] - 2.4, TOP - .1), (c[0] + 2.4, c[1] + 2.4, TOP + .14))
            s.box((c[0] - 1.8, c[1] - 1.8, TOP + .14), (c[0] + 1.8, c[1] + 1.8, TOP + 1.0))
            s.box((c[0] - 1.9, c[1] - 1.9, TOP + 1.0), (c[0] + 1.9, c[1] + 1.9, TOP + 1.12))
        with s.surface('Brass'):                               # the plaque, on the side that faces the loop
            s.box((c[0] + 1.8, c[1] - .45, TOP + .35), (c[0] + 1.83, c[1] + .45, TOP + .85))
        with s.surface('GreyPaint'):                           # launch stand ring and its four legs
            s.ring(c, .52, .62, TOP + 1.12, TOP + 1.42, n=24)
        z0 = TOP + 1.42
        with s.surface('WhitePaint'):
            s.cylinder((c[0], c[1], z0), (c[0], c[1], z0 + 4.2), .42, 24)                     # booster
            s.cylinder((c[0], c[1], z0 + 4.5), (c[0], c[1], z0 + 9.8), .32, 24)              # upper stage
            s.cylinder((c[0], c[1], z0 + 9.8), (c[0], c[1], z0 + 12.0), .32, 24, r1=.02)     # nose
        with s.surface('BlackPaint'):                          # roll pattern bands, nozzle, interstage
            s.cylinder((c[0], c[1], z0 + 2.4), (c[0], c[1], z0 + 3.0), .425, 24)
            s.cylinder((c[0], c[1], z0 + 7.2), (c[0], c[1], z0 + 7.7), .325, 24)
            s.cylinder((c[0], c[1], z0 + 4.2), (c[0], c[1], z0 + 4.5), .42, 24, r1=.32)
            s.cylinder((c[0], c[1], z0 - .2), (c[0], c[1], z0), .22, 16, r1=.3)
        with s.surface('RedPaint'):                            # fins: four on the booster, four smaller above
            for i in range(4):
                a = math.radians(45 + 90 * i)
                u, v = (math.cos(a), math.sin(a)), (-math.sin(a), math.cos(a))
                for r0, r1, za, zb, zc in ((.4, 1.25, 0., 1.5, .3), (.3, .75, 4.6, 5.6, 4.7)):
                    pts = [(r0, za + .2), (r1, zc), (r1, zc + .35), (r0, zb)]
                    hull = []
                    for rr, zz in pts:
                        for t in (-.025, .025):
                            hull.append((c[0] + u[0] * rr + v[0] * t, c[1] + u[1] * rr + v[1] * t, z0 + zz))
                    s.hull(hull)
                for rr in (.0,):
                    s.beam((c[0] + u[0] * .55, c[1] + u[1] * .55, TOP + 1.12), (c[0] + u[0] * .55, c[1] + u[1] * .55, z0 + .3),
                           .06, .06)
    M.collider_box((c[0], c[1], TOP + .5), (4.8, 4.8, 1.2))
    M.collider_box((c[0], c[1], TOP + .56), (3.8, 3.8, 1.12))
    M.collider_cylinder((c[0], c[1], TOP + 1.1), (c[0], c[1], z0 + 12), .5)
    M.light('spot', (c[0] - 6, c[1] - 6, .3), dir=tuple(lay.norm((6, 6, 7))), range=20, outer=40, inner=25, intensity=600,
            color=(1, .9, .75), when='night')


def furniture(M, net, seal):
    import random
    rng = random.Random(11)
    c = ADMIN['centre']
    r0 = lay.BUBBLES['admin'].floor_r + STEPS_OUT
    used = []

    def ok(p, m=3.0, tall=False):
        if not inside(p, 1.5) or not clear_of_domes(p, 1.5) or on_road(p, net, 1.0):
            return False
        if tall and sight(p) < 25:
            return False
        if math.dist(p, (-233.0, -140.0)) < 5 or any(math.dist(p, q) < m for q in used):
            return False
        return True
    # benches on the rings, facing the domes
    for k in (2, 4, 6, 8, 10):
        r = r0 + 7.0 * k + 1.4
        for j in range(18):
            a = AX + math.radians(-80 + j * 9 + rng.uniform(-2, 2))
            p = P(c, r, a)
            if ok(p, 8.0) and rng.random() < .55:
                # Keep the seal and its surrounding ring clear; preserve the layout's spacing and random sequence.
                if math.dist(p, seal) >= 4.1 + .82:
                    M.place('ParkBench', (p[0], p[1], TOP), math.degrees(a) + 180 + 90)
                used.append(p)
    # square planters of kerb stone with a shrub, between the rings
    for k in (3, 7, 11):
        r = r0 + 7.0 * k + 3.5
        for j in range(12):
            a = AX + math.radians(-75 + j * 13)
            p = P(c, r, a)
            if ok(p, 9.0, tall=True):
                with M.piece('Planters', 'Kerb', interior=False) as s:
                    s.box((p[0] - .9, p[1] - .9, TOP - .05), (p[0] + .9, p[1] + .9, TOP + .45))
                with M.piece('PlanterSoil', 'Props', interior=False, shadow=False) as s, s.cell('Soil'):
                    s.box((p[0] - .75, p[1] - .75, TOP + .45), (p[0] + .75, p[1] + .75, TOP + .47))
                M.collider_box((p[0], p[1], TOP + .2), (1.8, 1.8, .5))
                M.place('Shrub', (p[0], p[1], TOP + .45), rng.uniform(0, 360), .75, collider=False)
                used.append(p)
    # litter bins beside some benches, lamps on the outer rings
    for p in list(used)[::3]:
        q = (p[0] + 1.6, p[1] + .4)
        if ok(q, 1.0):
            yaw = rng.uniform(0, 360)
            if math.dist(q, seal) >= 4.1 + .63:
                M.place('LitterBin', (q[0], q[1], TOP), yaw)
            used.append(q)
    for k in (5, 9, 12):
        r = r0 + 7.0 * k
        for j in range(10):
            a = AX + math.radians(-85 + j * 17)
            p = P(c, r + .9, a)
            if ok(p, 6.0):
                M.place('PathLamp', (p[0], p[1], TOP), 0)
                used.append(p)
    # bike racks by Mission Control's and the Science Center's steps
    for dome, offs in (('admin', (-28, -20, 30)), ('science', (-40, 38))):
        b = lay.BUBBLES[dome]
        ax = math.radians(L['domes'][dome]['axis'])
        for o in offs:
            a = ax + math.radians(o)
            p = P(b.c, b.floor_r + STEPS_OUT + 2.5, a)
            if ok(p, 2.0):
                M.place('BikeRack', (p[0], p[1], TOP), math.degrees(a))
                used.append(p)
