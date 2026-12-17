"""Module admin, the garden of the atrium (as in the Spheres: a garden with rooms in it): planted islands edged by curved
oak benches and stone kerbs, a live oak and tall cabbage palms rising past the deck's edge, a living wall, ivy climbing
the ribs' feet from round planters and hanging from the stair, a shallow basin with stones by the entrance; the floor's
second tone (polished concrete paths along the walking routes, winding round the islands) and the entrance mat.

Every island keeps clear of the main axis and of check.py's walking routes (see ROUTES in the comments below)."""
import math

import kit
from kit import layout as lay
import materials
import admin_structure as S
from admin_common import A, F0, INLAY_U, INLAY_RADIUS, SW, RNG, site, place, axes, ybox

# Islands: centre (u, v), radii along their own axes, rotation (degrees, from u), bench arcs (parameter angles, degrees),
# trees [(prop, du, dv, scale)].
ISLANDS = [
    dict(c=(35.0, 17.0), rx=5.5, ry=4.2, rot=25, benches=[(215, 320)], trees=[('Tree', .4, 0, .9)]),
    dict(c=(37.0, -23.0), rx=4.0, ry=4.6, rot=-20, benches=[(55, 135)], trees=[('TreePalm', .3, -.4, 1.6), ('TreePalm', -1.6, 1.2, 1.1)]),
    dict(c=(3.2, -21.0), rx=4.0, ry=5.0, rot=15, benches=[(-50, 45)], trees=[('TreePalm', 2.6, -1.5, 1.4), ('TreePalm', -1.5, 1.6, .9)]),
    dict(c=(19.0, 27.2), rx=3.0, ry=2.3, rot=-35, benches=[(150, 250)], trees=[('TreePalm', 0, 0, .9)]),
]
BASIN = dict(c=(41.0, -11.0), rx=2.4, ry=3.4, rot=10)
LEAVES = ['Monstera', 'BroadLeaves', 'Fern', 'Bromeliad']
KERB, SEAT = .38, .3


def ell(isl, t, scale=1.0):
    """Site point at parameter angle t (degrees) of an island's outline, scaled about its centre."""
    a, r = math.radians(t), math.radians(isl['rot'])
    x, y = isl['rx'] * scale * math.cos(a), isl['ry'] * scale * math.sin(a)
    return A.site(isl['c'][0] + x * math.cos(r) - y * math.sin(r), isl['c'][1] + x * math.sin(r) + y * math.cos(r))


def outline(isl, scale=1.0, n=36):
    pts = [ell(isl, 360 * i / n, scale) for i in range(n)]
    return pts if lay.poly_area(pts) > 0 else pts[::-1]


def in_bench(isl, t):
    t = t % 360
    return any((a % 360 <= t <= b % 360) if a % 360 <= b % 360 else (t >= a % 360 or t <= b % 360) for a, b in isl['benches'])


def leaf_card(s, cell, c, along, across):
    """A two-sided leaf card centred at c, its picture's v along `along`, u along `across` (half vectors): two quads with
    a slight fold and twist, each closed as a flat tetrahedron whose winding is chosen here in float64 about the card's
    centre (grounds_props.card decides it from absolute float32 positions, which is noise this far from the origin)."""
    uv, mark = materials.ensure_layers(s.bm)
    keep = s.bm.faces.layers.int.get(kit.KEEP) or s.bm.faces.layers.int.new(kit.KEEP)
    u0, v0, u1, v1 = materials.cell_rect(cell)
    n = lay.norm(lay.cross(along, across))
    lift = .08 * math.dist((0, 0, 0), across)

    def at(a, b):
        return lay.add(c, lay.add(lay.add(lay.mul(along, 2 * a - 1), lay.mul(across, b)), lay.mul(n, lift * ((1 - b * b) + .6 * b * (2 * a - 1)))))
    rows = [[(at(a, b), (u0 + (b + 1) / 2 * (u1 - u0), v0 + a * (v1 - v0))) for b in (-1, 0, 1)] for a in (0, 1)]
    verts = [[(s.vert(p), q, p) for p, q in row] for row in rows]

    def vol(tris):
        tot = 0.0
        for tri in tris:
            p, q, r = (lay.sub(x[2], c) for x in tri)
            tot += lay.dot(p, lay.cross(q, r))
        return tot
    for j in range(2):
        a, b, cc, d = verts[0][j], verts[0][j + 1], verts[1][j + 1], verts[1][j]
        quad = [(a, b, cc), (a, cc, d), (a, d, b), (b, d, cc)]
        if vol(quad) < 0:
            quad = [(x, z, y) for x, y, z in quad]
        for tri in quad:
            f = s.bm.faces.new([x[0] for x in tri])
            for lp, x in zip(f.loops, tri):
                lp[uv].uv = x[1]
            f[mark] = 1
            f[keep] = 1


def islands(M):
    n = 48
    with M.piece('IslandKerbs', 'CastConcrete', interior=True) as k, M.piece('IslandBenches', 'OakSlats', interior=True) as b, \
            M.piece('IslandSoil', 'Props', interior=True, cell='Soil') as soil:
        for isl in ISLANDS:
            # kerb and bench round the edge, in runs of the same kind
            runs, cur = [], None
            for i in range(n + 1):
                t = 360 * i / n
                kind = 'bench' if in_bench(isl, t) else 'kerb'
                if cur is None or cur[0] != kind:
                    if cur:
                        cur[1].append(t)
                    cur = (kind, [t])
                    runs.append(cur)
                else:
                    cur[1].append(t)
            for kind, ts in runs:
                if len(ts) < 2:
                    continue
                inner = 1 - (.5 if kind == 'bench' else .22) / min(isl['rx'], isl['ry'])
                top = SEAT if kind == 'bench' else KERB
                loops = []
                for t in ts:
                    o, q = ell(isl, t), ell(isl, t, inner)
                    loops.append([(q[0], q[1], F0), (o[0], o[1], F0), (o[0], o[1], F0 + top - (.05 if kind == 'bench' else 0)),
                                  (q[0], q[1], F0 + top - (.05 if kind == 'bench' else 0))])
                k.rings(loops)
                if kind == 'bench':                                   # the oak seat, a little proud of the base
                    seat = []
                    for t in ts:
                        o, q = ell(isl, t, 1 + .04 / isl['rx']), ell(isl, t, inner - .02 / isl['rx'])
                        seat.append([(q[0], q[1], F0 + SEAT - .05), (o[0], o[1], F0 + SEAT - .05), (o[0], o[1], F0 + SEAT),
                                     (q[0], q[1], F0 + SEAT)])
                    b.rings(seat)
            soil.prism_z(outline(isl, 1 - .2 / min(isl['rx'], isl['ry'])), F0, F0 + KERB - .06)
            M.collider_hull([(x, y, z) for x, y in outline(isl, 1.0, 16) for z in (F0, F0 + .5)])
    with M.piece('IslandLeaves', 'Foliage', interior=True) as s, M.piece('IslandStems', 'Props', interior=True, cell='PaintedGreenMetal') as st:
        for ii, isl in enumerate(ISLANDS):
            top = F0 + KERB - .06
            area = isl['rx'] * isl['ry']
            for k in range(int(area * .9)):                       # big leaves on stems
                t = RNG.uniform(0, 360)
                rr = RNG.uniform(.3, .82)
                base = ell(isl, t, rr)
                base = (base[0], base[1], top)
                h = RNG.uniform(.5, 1.3)
                b = RNG.uniform(0, math.tau)
                out = (math.cos(b), math.sin(b), 0)
                tip = (base[0] + out[0] * .35, base[1] + out[1] * .35, top + h)
                st.cylinder(base, tip, .012, 3)
                ax = lay.norm((out[0] * .6, out[1] * .6, 1))
                c2 = lay.add(tip, (out[0] * .32, out[1] * .32, .06))
                leaf_card(s, LEAVES[(k + ii) % len(LEAVES)], c2, lay.mul(lay.norm((out[0], out[1], .35)), .4), (-out[1] * .3, out[0] * .3, 0))
            with s.cell('Moss', axis=(0, 0, 1)):                  # groundcover
                s.prism_z(outline(isl, 1 - .25 / min(isl['rx'], isl['ry']), 20), top, top + .02)
    for ii, isl in enumerate(ISLANDS):
        cu, cv = isl['c']
        for prop, du, dv, sc in isl['trees']:
            place(M, prop, cu + du, cv + dv, F0 + KERB - .06, RNG.uniform(0, 360), scale=sc, collider=False)
        area = isl['rx'] * isl['ry']
        for k in range(int(area * .5)):
            t = 360 * k / int(area * .5) + RNG.uniform(-10, 10)
            p = ell(isl, t, RNG.uniform(.45, .8))
            u, v = A.local(p)
            prop = ['Shrub', 'PlantPalm', 'PlantFern', 'PlantFern'][(k + ii) % 4]
            place(M, prop, u, v, F0 + KERB - .06, RNG.uniform(0, 360), scale=RNG.uniform(.6, .95), collider=False)
    # uplights in the islands
    with M.piece('IslandLights', 'Props', interior=True, cell='BlackPlastic') as s:
        for isl in ISLANDS[:3]:
            p = ell(isl, 180, .55)
            ybox(s, (p[0], p[1], F0 + KERB), (.16, .16, .14), 0)
            with s.cell('LampGlow', axis=(0, 0, 1)):
                ybox(s, (p[0], p[1], F0 + KERB + .075), (.12, .12, .01), 0)
            M.light('spot', (p[0], p[1], F0 + KERB + .125), dir=(0, 0, 1), range=7, outer=75, inner=25, intensity=30, color=(1, .9, .77))


def basin(M):
    """A shallow basin with a stone rim, dark floor, still water and stones, by the entrance."""
    isl = BASIN
    with M.piece('BasinRim', 'CastConcrete', interior=True) as s:
        loops = []
        n = 36
        for i in range(n + 1):
            t = 360 * i / n
            o, q = ell(isl, t), ell(isl, t, 1 - .3 / isl['rx'])
            loops.append([(q[0], q[1], F0), (o[0], o[1], F0), (o[0], o[1], F0 + .32), (q[0], q[1], F0 + .32)])
        s.rings(loops[:-1], close_u=True, cap0=False, cap1=False, close_v=True)
    with M.piece('BasinFloor', 'Props', interior=True, cell='BlackPlastic') as s:
        s.prism_z(outline(isl, 1 - .29 / isl['rx']), F0, F0 + .04)
    with M.piece('BasinWater', 'Glass', interior=True, smooth=None) as s:
        s.prism_z(outline(isl, 1 - .3 / isl['rx']), F0 + .2, F0 + .24)
    M.collider_hull([(x, y, z) for x, y in outline(isl, 1.0, 16) for z in (F0, F0 + .45)])
    with M.piece('BasinStones', 'Props', interior=True, cell='PropConcrete') as s:   # smooth river stones, some awash
        for k, (t, sc, rr, z) in enumerate(((20, .45, .4, .16), (75, .3, .2, .18), (140, .38, .55, .14), (230, .26, .35, .2),
                                            (300, .42, .1, .15), (330, .22, .62, .2), (100, .3, 1.13, 0), (200, .24, 1.12, 0),
                                            (280, .34, 1.14, 0), (160, .18, 1.2, 0))):
            p = ell(isl, t, rr)
            a = RNG.uniform(0, math.tau)
            sx, sy, sz = sc, sc * RNG.uniform(.6, .85), sc * RNG.uniform(.35, .55)
            pts = []
            for i in range(14):
                th, ph = RNG.uniform(0, math.tau), math.acos(RNG.uniform(-1, 1))
                x, y, zz = sx * math.sin(ph) * math.cos(th), sy * math.sin(ph) * math.sin(th), sz * math.cos(ph)
                pts.append((p[0] + x * math.cos(a) - y * math.sin(a), p[1] + x * math.sin(a) + y * math.cos(a), F0 + z + max(zz, -sz * .3)))
            for x, y in ((sx, 0), (-sx, 0), (0, sy), (0, -sy)):                    # keep the outline full
                pts.append((p[0] + x * math.cos(a) - y * math.sin(a), p[1] + x * math.sin(a) + y * math.cos(a), F0 + z + sz * .1))
            s.hull(pts)
    for t in (50, 250):
        p = ell(isl, t, .75)
        u, v = A.local(p)
        place(M, 'PlantFern', u, v, F0 + .2, RNG.uniform(0, 360), scale=.7, collider=False)


def living_wall(M):
    """A freestanding living wall on the left, behind the coffee bar and lounge: a steel frame, moss backing, leaves of
    many kinds standing out in relief, a trough at its foot and a lamp bar on top."""
    u0, u1, V, H = -3.4, 9.6, 30.7, 4.6
    with M.piece('LivingWallFrame', 'WhiteSteel', interior=True) as s:
        ybox(s, site((u0 + u1) / 2, V + .2, F0 + H / 2 + .2), (u1 - u0 + .3, .3, H + .4), 0, collider=True, M=M)
    with M.piece('LivingWallTrough', 'CastConcrete', interior=True) as s:
        ybox(s, site((u0 + u1) / 2, V - .25, F0 + .2), (u1 - u0 + .3, .6, .4), 0, collider=True, M=M)
    ex, ey = axes(0)
    nv = lay.mul(ey, -1)                                          # the wall faces -v
    with M.piece('LivingWall', 'Foliage', interior=True) as s:
        with s.cell('Moss', axis=nv):
            ybox(s, site((u0 + u1) / 2, V + .03, F0 + .4 + (H - .4) / 2), (u1 - u0, .02, H - .4), 0)
        cells = ['Fern', 'Ivy', 'BroadLeaves', 'Monstera', 'Bromeliad', 'Boxwood', 'Fern', 'Ivy']
        # planted in flowing drifts, as such walls are designed: the kind follows waves across the wall, not a grid, and
        # cards of every size overlap at random places and depths (a grid of cards read as a mosaic)
        for k in range(330):
            u = RNG.uniform(u0 + .12, u1 - .12)
            z = RNG.uniform(F0 + .5, F0 + H - .12)
            zz = z - F0
            wave = math.sin(u * .55 + zz * .8 + .9 * math.sin(u * .9 - zz * .4)) + .35 * math.sin(u * 1.7 + 2.0)
            band = int((wave + 1.35) / 2.7 * 6 + RNG.uniform(-.35, .35)) % len(cells)
            cell = cells[band] if RNG.random() < .85 else cells[RNG.randrange(len(cells))]
            c = site(u, V - .05 - RNG.uniform(.04, .34), z)
            tilt = RNG.uniform(-.7, .7)
            down = .5 if cell == 'Ivy' else -.15
            size = RNG.uniform(.7, 1.3)
            along = lay.norm((ex[0] * tilt + nv[0] * .3, ex[1] * tilt + nv[1] * .3, 1 if cell != 'Ivy' else -1))
            along = lay.mul(along, (.36 if cell != 'Ivy' else .5) * size)
            across = lay.mul(lay.norm(lay.cross(along, nv)), .3 * size)
            leaf_card(s, cell, (c[0], c[1], c[2] + down * .2), along, across)
    with M.piece('LivingWallLamp', 'Props', interior=True, cell='BrushedAluminium') as s:
        ybox(s, site((u0 + u1) / 2, V - .5, F0 + H + .1), (u1 - u0, .12, .08), 0)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            ybox(s, site((u0 + u1) / 2, V - .5, F0 + H + .055), (u1 - u0 - .1, .08, .01), 0)
        for du in (-4.0, 4.0):
            ybox(s, site((u0 + u1) / 2 + du, V - .25, F0 + H + .12), (.05, .5, .05), 0)
    for du in (-3, 3):
        M.light('spot', site((u0 + u1) / 2 + du, V - 2.5, F0 + H + .1), dir=lay.norm((nv[0] * -.4, nv[1] * -.4, -1)),
                range=7, outer=108, inner=45, intensity=55, color=(1, .92, .8))


def climbers(M):
    """Ivy climbing the ribs' feet in the atrium (under the deck's front edge and along the gallery) from round planters."""
    feet = [f for f in S.FEET if f[0] > -6.0]
    with M.prop('AdminPlanter', 'CastConcrete', structure='interior') as s:
        s.ring((0, 0), .62, .85, 0, .42, n=16)
    with M.prop('AdminSoil', 'Props', structure='interior', cell='Soil') as s:
        s.ring((0, 0), .5, .64, 0, .36, n=12)
    for u, v in feet:
        c = site(u, v, F0)
        M.place('AdminPlanter', c)
        M.place('AdminSoil', c)
        M.collider_cylinder(c, (*c[:2], F0 + .45), .85)
    with M.piece('FootIvy', 'Foliage', interior=True) as s:
        for fi, (u, v) in enumerate(feet):
            c = site(u, v)
            for k in range(14):
                a = k * 2.4 + fi
                h = .5 + k * .2 + RNG.uniform(-.1, .1)
                r = .55 - .015 * k
                p = (c[0] + r * math.cos(a), c[1] + r * math.sin(a), F0 + h)
                out = (math.cos(a), math.sin(a), 0)
                along = (0, 0, -.32)
                across = (-out[1] * .22, out[0] * .22, 0)
                leaf_card(s, 'Ivy' if k % 3 else 'Fern', lay.add(p, lay.mul(out, .06)), along, across)


def stair_green(M):
    """Long ivy strands hanging from the stair's outer stringer; planters along its foot."""
    path = S.stair_path()
    with M.piece('StairIvy', 'Foliage', interior=True) as s:
        for i, (a, b) in enumerate(zip(path, path[1:])):
            if b[2] - a[2] < .05 or a[2] < F0 + 2.0:
                continue
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            side = (-d[1], d[0], 0)
            for k in range(3):
                t = (k + .5) / 3
                p = lay.lerp(a, b, t)
                o = lay.add(p, lay.mul(side, SW / 2 + .1))
                rr = math.hypot(*A.local(o)[:2])
                if rr < math.hypot(*A.local(p)[:2]):                 # the inner side: flip to the outer one
                    o = lay.add(p, lay.mul(side, -(SW / 2 + .1)))
                L = RNG.uniform(.9, 2.2)
                c = (o[0], o[1], p[2] - .35 - L / 2)
                along = (0, 0, -L / 2)
                across = lay.mul(d, .25)
                leaf_card(s, 'Ivy', c, along, across)
    pts = [p for p in path if p[2] < F0 + 3.0][1:4]
    with M.piece('StairPlanters', 'CastConcrete', interior=True) as s:
        for p in pts:
            u, v = A.local(p)
            r = math.hypot(u, v)
            q = A.site(u * (r - 3.2) / r, v * (r - 3.2) / r)
            ybox(s, (q[0], q[1], F0 + .25), (1.1, .5, .5), math.degrees(math.atan2(v, u)) + 90, collider=True, M=M)
            for j in (-.3, .3):
                ex, ey = axes(math.degrees(math.atan2(v, u)) + 90)
                w = lay.add(q, lay.mul(ex, j))
                uu, vv = A.local(w)
                place(M, 'PlantFern', uu, vv, F0 + .48, RNG.uniform(0, 360), scale=.7, collider=False)


def floor(M):
    """The floor's second tone: polished concrete paths along the walking routes, winding round the islands; the
    entrance mat."""
    def smooth(pts, n=6):
        out = []
        for i in range(len(pts) - 1):
            p0, p1 = pts[max(i - 1, 0)], pts[i]
            p2, p3 = pts[i + 1], pts[min(i + 2, len(pts) - 1)]
            for k in range(n):
                t = k / n
                out.append(tuple(.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t * t
                                       + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t ** 3) for j in range(2)))
        out.append(pts[-1])
        return out
    def approach(degrees):
        # Stop the paths on a narrow terrazzo margin around the reception emblem.
        r, a = INLAY_RADIUS + .3, math.radians(degrees)
        return INLAY_U + r * math.cos(a), r * math.sin(a)

    PATHS = [
        ([(46.5, 3.2), (40.5, 2.3), approach(12)], 2.0),                         # entrance to emblem
        ([approach(115), (27.8, 7.5), (28.2, 12), (26.5, 22), (23.5, 31), (21.5, 37)], 1.25),  # to the VAB
        ([(22, -3), (24.5, -12), (26.5, -22), (28.0, -32)], 1.2),                # to the Science Center
        ([(17.5, -9), (14.5, -17), (11.5, -27), (8.5, -35)], 1.2),              # to the stair
        ([(16, -8), (8, -6.6), (2, -4.8), (-4, -1.0)], 1.2),                     # to the offices
        ([approach(65), (34.5, 8.5), (31, 12.2), (29, 13)], .8),                 # a loop by the oak's island
    ]
    for k, (pts, w) in enumerate(PATHS):
        with M.piece(f'Path{k}', 'FloorConcrete', interior=True) as s:
            pts = [A.site(u, v) for u, v in pts]
            line = smooth(pts)
            dz = .007 + .0008 * k
            profile = [(-w, 0), (w, 0), (w, dz), (-w, dz)]
            s.sweep([(x, y, F0) for x, y in line], profile, (0, 0, 1))
            if k == 0:  # Resume the entrance path on the desk side of the emblem.
                s.sweep([A.site(*approach(180), F0), A.site(21.5, 0, F0)], profile, (0, 0, 1))
    with M.piece('EntranceMat', 'Props', interior=True, cell='CarpetEdge') as s:
        ybox(s, site(44.0, 3.5, F0 + .006), (4.2, 8.0, .012), 4.5)


def build(M):
    floor(M)
    islands(M)
    basin(M)
    living_wall(M)
    climbers(M)
    stair_green(M)
