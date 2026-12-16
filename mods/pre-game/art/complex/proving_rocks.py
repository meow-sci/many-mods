"""Rocks of the proving grounds (module proving): five boulder shapes (props Boulder1..5), the boulder garden along the
inner spur, boulders strewn round craters, heaps and track sides, slabs, and gravel.

A boulder is a convex body (a jittered superellipsoid, convex hull) cut by its beds: every bedding plane, tilted a few
degrees, is a groove 12 mm deep at 1 m size, and a crack runs down one side, 16 mm deep. So its convex hull, the
collider, stands at most 16 mm off the drawn rock at 1 m, 48 mm at 3 m; the bake paints the
beds (surface 'Sandstone' or 'Limestone', pattern 'strata') and the dust settled on top.

Every prop is built at 1 m: its longest side is 1. Placed with `scale` = its size in metres, sunk by a tenth of it below
the lowest ground under it (proving_terrain.height), so nothing floats on a slope.
Colliders: one hull per boulder of 0.15 m and more (the coordinator's rover rules: at most about 20 in any 6 m circle,
checked by count_crowding)."""
import math
import random

import proving_terrain as PT
from kit import layout as lay

T0 = lay.TERRAIN

# name: (dims at 1 m (x, y, z), blockiness (2 round .. 6 square), beds, bed dip (deg), surface, seed)
SHAPES = {
    'Boulder1': dict(dims=(1.0, .78, .62), block=3.2, beds=5, dip=6, surface='Sandstone', seed=11),    # rounded block
    'Boulder2': dict(dims=(1.0, .82, .3), block=4.0, beds=3, dip=3, surface='Sandstone', seed=12),     # slab
    'Boulder3': dict(dims=(.72, .66, 1.0), block=4.5, beds=8, dip=9, surface='Sandstone', seed=13),    # tall, angular
    'Boulder4': dict(dims=(1.0, .64, .55), block=2.6, beds=4, dip=14, surface='Sandstone', seed=14),   # wedge, steep beds
    'Boulder5': dict(dims=(1.0, .92, .66), block=2.2, beds=4, dip=4, surface='Limestone', seed=15),    # rounded erratic
}
GROOVE, CRACK = .012, .016


def _superellipsoid(rng, dims, e, n=74):
    """Points on |x/a|^e + |y/b|^e + |z/c|^e = 1, jittered inward, the bottom flattened (it stands, sunk)."""
    a, b, c = (d / 2 for d in dims)
    pts = []
    for i in range(n):
        z = 1 - 2 * (i + .5) / n
        r = math.sqrt(max(0., 1 - z * z))
        t = i * math.pi * (3 - math.sqrt(5)) + rng.uniform(-.2, .2)
        v = (r * math.cos(t), r * math.sin(t), z)
        k = (abs(v[0]) ** e + abs(v[1]) ** e + abs(v[2]) ** e) ** (-1 / e)
        j = rng.uniform(.9, 1.0)
        p = [v[0] * k * a * j, v[1] * k * b * j, v[2] * k * c * j]
        p[2] = max(p[2], -c * .82)                       # flat-ish base
        pts.append(p)
    return pts


def shape_bm(name):
    """bmesh of one boulder at 1 m, origin at the middle of its base; also its convex points (collider)."""
    import bmesh
    from mathutils import Vector
    sh = SHAPES[name]
    rng = random.Random(sh['seed'])
    pts = _superellipsoid(rng, sh['dims'], sh['block'])
    zmin = min(p[2] for p in pts)
    pts = [(p[0], p[1], p[2] - zmin) for p in pts]
    bm = bmesh.new()
    for p in pts:
        bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    for v in [v for v in bm.verts if not v.link_faces]:
        bm.verts.remove(v)
    hull = [tuple(v.co) for v in bm.verts]
    h = max(p[2] for p in hull)
    # beds: tilted planes, each cut pushed in to a groove
    dip = math.radians(sh['dip'])
    az = rng.uniform(0, math.tau)
    nrm = Vector((math.sin(dip) * math.cos(az), math.sin(dip) * math.sin(az), math.cos(dip)))
    cx = sum(p[0] for p in hull) / len(hull)
    cy = sum(p[1] for p in hull) / len(hull)
    for k in range(sh['beds']):
        z = h * (k + .6 + rng.uniform(-.2, .2)) / (sh['beds'] + .4)
        res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(cx, cy, z), plane_no=nrm)
        depth = GROOVE * rng.uniform(.6, 1.0)
        for v in [g for g in res['geom_cut'] if isinstance(g, bmesh.types.BMVert)]:
            d = Vector((v.co.x - cx, v.co.y - cy, 0))
            if d.length > 1e-6 and v.co.z > .02:
                v.co -= d.normalized() * depth
    # a crack down one side
    a = rng.uniform(0, math.tau)
    res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(cx + .1 * math.cos(a), cy + .1 * math.sin(a), 0),
                                 plane_no=(math.cos(a + 1.3), math.sin(a + 1.3), .15))
    side = Vector((math.cos(a), math.sin(a), 0))
    for v in [g for g in res['geom_cut'] if isinstance(g, bmesh.types.BMVert)]:
        if (v.co - Vector((cx, cy, v.co.z))).dot(side) > 0 and v.co.z > .03:
            n = sum((f.normal for f in v.link_faces), Vector()).normalized()
            v.co -= n * CRACK
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm, hull


def build_props(M):
    for name, sh in SHAPES.items():
        bm, hull = shape_bm(name)
        sh['hull'] = hull
        sh['height'] = max(p[2] for p in hull)
        with M.prop(name, 'Proving', distance=400) as s:
            with s.surface(sh['surface']):
                s.merge(bm)


# -- placing ---------------------------------------------------------------------------------------------------------------------
PLACED = []          # (x, y, size, has collider)


def ground_under(x, y, r):
    hs = [PT.height(x + r * math.cos(a), y + r * math.sin(a)) for a in (0, 1.57, 3.14, 4.71)] + [PT.height(x, y)]
    return min(hs)


def place(M, name, x, y, size, yaw, collider=None):
    """A boulder of `size` (its longest side, m) on the ground, sunk by a tenth of its size."""
    sh = SHAPES[name]
    z = T0 + ground_under(x, y, .35 * size) - .1 * size
    M.place(name, (x, y, z), yaw, size, collider=False)
    col = size >= .15 if collider is None else collider
    if col:
        c, s_ = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
        M.collider_hull([(x + size * (p[0] * c - p[1] * s_), y + size * (p[0] * s_ + p[1] * c), z + size * p[2]) for p in sh['hull']],
                        building='proving')
    PLACED.append((x, y, size, col))


def _free(x, y, r, gap=.15):
    return all(math.hypot(x - a, y - b) > (r + s / 2 * .9 + gap) for a, b, s, _ in PLACED)


def garden(M, rng, line, s0=8.0, s1=55.0):
    """The boulder garden along the inner spur from s0 to s1 (m along it): a few big ones beside the lane, gathered
    smaller ones in their lee (east, the side the old flood came from), size falling off like nature's (many small, few
    big), long sides along the flow, and rover obstacles of 0.3 to 0.6 m in the lane itself, staggered."""
    def at(t, off):
        x, y, h = line.at(t, off)
        return x, y, math.degrees(h)

    kinds = ['Boulder1', 'Boulder3', 'Boulder4', 'Boulder5', 'Boulder1', 'Boulder4']
    flow = 15.0                                       # long sides lie roughly east-west
    bigs = []
    for t, off, size in ((10, 7.5, 2.6), (17, -6.8, 1.9), (26, 8.5, 3.0), (31, -9.0, 2.2), (41, 6.4, 1.7), (47, -7.4, 2.8),
                         (53, 8.8, 1.5)):
        x, y, _ = at(t, off)
        place(M, kinds[len(bigs) % len(kinds)], x, y, size, flow + rng.uniform(-25, 25))
        bigs.append((x, y, size))
    # gathered smaller ones in the lee of each big one
    for x, y, size in bigs:
        for _ in range(rng.randint(3, 6)):
            r = rng.uniform(.6, 1.5) * size
            a = rng.uniform(-1.2, 1.2)                # mostly to the east
            sz = min(size * .6, .25 + rng.paretovariate(2.2) * .25)
            px, py = x + r * math.cos(a), y + r * math.sin(a)
            if _free(px, py, sz / 2) and _lane_clear(line, px, py, sz):
                place(M, rng.choice(kinds), px, py, sz, flow + rng.uniform(-40, 40))
    # obstacles in the lane, staggered: the rover chooses a line or climbs
    t = s0 + 2.0
    side = 1
    while t < s1:
        sz = rng.uniform(.3, .6)
        x, y, h = at(t, side * rng.uniform(.6, 2.4))
        if _free(x, y, sz / 2, .6):
            place(M, rng.choice(['Boulder1', 'Boulder2', 'Boulder5']), x, y, sz, h + rng.uniform(-30, 30))
        t += rng.uniform(3.2, 4.6)
        side = -side
    # scattered middle and small ones over the garden's width
    for _ in range(70):
        t = rng.uniform(s0, s1)
        off = rng.choice((-1, 1)) * rng.uniform(4.2, 13.0)
        sz = min(1.4, .2 + rng.paretovariate(2.0) * .18)
        x, y, _ = at(t, off)
        if _free(x, y, sz / 2):
            place(M, rng.choice(kinds), x, y, sz, flow + rng.uniform(-50, 50))


def _lane_clear(line, x, y, size):
    q = line.q
    d = min(math.hypot(x - a, y - b) for a, b in q[::4])
    return d > PT.WR + size / 2 or size < .6


def strewn(M, rng, lines):
    """Boulders where nature and the builders left them: blocks thrown out of the craters onto their rims, rubble at the
    foot of the spoil heaps, a few along the track sides and at the foot of the link hill, the edges of the grounds."""
    allq = [p for ln in lines.values() for p in ln.q[::6]]

    def clear(x, y, sz):
        return min(math.hypot(x - a, y - b) for a, b in allq) > PT.WR + 2.0 + sz and PT.ellipse(x, y) < .93 \
            and PT.flat_mask(x, y) < .05

    for _, c, r, _ in PT.CRATERS:
        for _ in range(9):
            a = rng.uniform(0, math.tau)
            rr = r * rng.uniform(1.0, 1.9)
            sz = min(1.1, .25 + rng.paretovariate(2.4) * .2)
            x, y = c[0] + rr * math.cos(a), c[1] + rr * math.sin(a)
            if clear(x, y, sz) and _free(x, y, sz / 2):
                place(M, rng.choice(list(SHAPES)), x, y, sz, math.degrees(a) + rng.uniform(-30, 30))
    for _, c, h, a_, b_, yaw in PT.HEAPS:
        for _ in range(7):
            a = rng.uniform(0, math.tau)
            x, y = c[0] + a_ * 1.05 * math.cos(a), c[1] + b_ * 1.05 * math.sin(a)
            sz = rng.uniform(.3, .9)
            if clear(x, y, sz) and _free(x, y, sz / 2):
                place(M, rng.choice(['Boulder1', 'Boulder4', 'Boulder2']), x, y, sz, rng.uniform(0, 360))
    for _ in range(60):
        th = rng.uniform(0, math.tau)
        e = rng.uniform(.35, .9)
        x, y = PT.CX + PT.SA * e * math.cos(th), PT.CY + PT.SB * e * math.sin(th)
        sz = min(2.2, .3 + rng.paretovariate(1.8) * .3)
        if clear(x, y, sz) and _free(x, y, sz / 2, 1.0):
            place(M, rng.choice(list(SHAPES)), x, y, sz, rng.uniform(0, 360))


def gravel(M, rng, lines):
    """Stones under 0.15 m (no colliders) as one piece per area: along the garden, on the shoulders of the main loop,
    round the boulders, flat slabs half buried on the link's south side."""
    import bmesh

    def stone(s, x, y, sz):
        k = rng.randint(6, 8)
        z0 = T0 + PT.height(x, y)
        pts = []
        for i in range(k):
            a = math.tau * i / k + rng.uniform(-.3, .3)
            r = sz / 2 * rng.uniform(.6, 1.0)
            pts.append((x + r * math.cos(a), y + r * math.sin(a) * rng.uniform(.6, 1.0), z0 - sz * .25))
        pts.append((x + rng.uniform(-.2, .2) * sz, y + rng.uniform(-.2, .2) * sz, z0 + sz * rng.uniform(.25, .45)))
        s.hull(pts)

    with M.piece('Gravel', 'Proving', interior=False, distance=150, shadow=False) as s, s.surface('Sandstone'):
        for x, y, size, _ in list(PLACED):
            for _ in range(int(min(6, 1 + size * 2.5))):
                a = rng.uniform(0, math.tau)
                r = size * rng.uniform(.5, 1.0)
                stone(s, x + r * math.cos(a), y + r * math.sin(a), rng.uniform(.04, .14))
        q = lines['main'].q
        for i in range(0, len(q), 4):
            if rng.random() < .65:
                continue
            j = min(i + 1, len(q) - 1)
            d = (q[j][0] - q[i - 1][0], q[j][1] - q[i - 1][1])
            n = math.hypot(*d) or 1
            off = rng.choice((-1, 1)) * rng.uniform(PT.WR + .2, PT.WR + 2.5)
            x, y = q[i][0] - d[1] / n * off, q[i][1] + d[0] / n * off
            if PT.flat_mask(x, y) < .5:
                stone(s, x, y, rng.uniform(.04, .12))


def count_crowding(r=3.0):
    """The most colliding boulders in any circle of radius r (6 m across) around a boulder."""
    cols = [(x, y) for x, y, _, c in PLACED if c]
    return max((sum(1 for a, b in cols if math.hypot(a - x, b - y) < r) for x, y in cols), default=0)
