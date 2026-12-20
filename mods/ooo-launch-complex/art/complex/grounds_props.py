"""Props of module grounds: planting (Tree, TreePalm, Shrub, Plant, PlantPalm, PlantFern) and street furniture (Bollard,
PathLamp, ParkBench, BikeRack, ChargePost, LitterBin, FlagPole). Every room of the complex places them.

Local frame of every prop: origin on the ground (or the soil of a bed), front facing +x, metres.

Foliage (atlas Foliage, one material for every plant; alpha is a cut-out where the game supports it, blended until
then; materials.py 'cutout'): leaves are **cards** carrying the drawn twigs and leaves, laid over a bent, folded and
slightly twisted surface. A card is two faces back to back on the same points, closed as a flat shell whose winding is
chosen in float64 about the card's own centre, so it shows from both sides even with back-face culling on. Crowns are
loose: many small twig cards round the ends of the limbs, gaps where the sky shows through, a small dark core only
where a crown would otherwise look hollow. Normals are bent away from the crown's middle (kit `s.bent`), so a crown
shades as one round mass. Trees have a cheap variant for the distance (TreeFar, TreePalmFar: the forest edge).

Sizes: trees and the palm are real size (structures and nature keep real size); benches, bins, racks and posts are kitten
size (0.65 of human)."""
import math
import random

import kit
import materials
from kit import Module  # noqa: F401  (type of M)


# -- leaf cards ------------------------------------------------------------------------------------------------------------
def card(s, cell, grid, place):
    """A two-sided leaf card. grid: rows of (a, [(u, v, b), ...]) with a 0..1 along the leaf, b -1..1 across it and (u, v)
    the cell fractions drawn there; place(a, b) -> (x, y, z) in the shape's frame. Rows need at least two points each."""
    uv, mark = materials.ensure_layers(s.bm)
    keep = s.bm.faces.layers.int.get(kit.KEEP) or s.bm.faces.layers.int.new(kit.KEEP)
    u0, v0, u1, v1 = materials.cell_rect(cell)
    rows = [[(place(a, b), (u0 + u * (u1 - u0), v0 + v * (v1 - v0))) for u, v, b in pts] for a, pts in grid]
    flat = [p for row in rows for p, _ in row]
    c = tuple(sum(p[k] for p in flat) / len(flat) for k in range(3))
    rows = [[(s.vert(p), q, tuple(p[k] - c[k] for k in range(3))) for p, q in row] for row in rows]

    def tri(*corners):
        f = s.bm.faces.new([c[0] for c in corners])
        for lp, c in zip(f.loops, corners):
            lp[uv].uv = c[1]
        f[mark] = 1
        f[keep] = 1
    for r0, r1 in zip(rows, rows[1:]):
        for j in range(len(r0) - 1):
            a, b, c, d = r0[j], r0[j + 1], r1[j + 1], r1[j]
            quad = [(a, b, c), (a, c, d), (a, d, b), (b, d, c)]
            if _volume(quad) < 0:                    # a bent quad: split it the other way so the shell is not inside out
                quad = [(a, b, d), (b, c, d), (a, c, b), (a, d, c)]
            for t in quad:
                tri(*t)


def _volume(tris):
    """Signed volume (x6) of a closed set of triangles, in float64 about the card's centre (python floats)."""
    v = 0.0
    for t in tris:
        p, q, r = (c[2] for c in t)
        x = _cross(q, r)
        v += p[0] * x[0] + p[1] * x[1] + p[2] * x[2]
    return v


def leaf_place(origin, d, side, length, width, droop=0.0, fold=0.0, curl=0.0):
    """place(a, b) for a leaf from origin along unit d (b across along unit side): it sags by droop * a^2 (metres), folds up
    along its midrib by fold * |b| and curls its tip down by curl * a^4."""
    up = _cross(side, d)
    if up[2] < 0:
        up = tuple(-x for x in up)

    def place(a, b):
        z = -droop * a * a - curl * a ** 4 + fold * abs(b) + .03 * length * a * b      # a little twist: no flat quads
        return tuple(origin[i] + d[i] * a * length + side[i] * b * width / 2 + up[i] * z for i in range(3))
    return place


def _cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def _norm(a):
    n = math.sqrt(sum(x * x for x in a)) or 1.0
    return tuple(x / n for x in a)


def direction(az, el):
    """Unit vector at azimuth az (radians from +x) and elevation el (radians up)."""
    return (math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el))


def side_of(d):
    return _norm(_cross((0, 0, 1), d)) if abs(d[2]) < .99 else (0, 1, 0)


# Cell drawings as grids (fractions of the cell, v up): rows along the leaf from its stalk.
MONSTERA = [(0.0, [(.49, .02, -1), (.51, .02, 1)]), (.1, [(.47, .05, -1), (.53, .05, 1)]),
            (.3, [(.22, .2, -1), (.78, .2, 1)]), (.65, [(.27, .5, -1), (.72, .5, 1)]), (1.0, [(.47, .9, -1), (.53, .9, 1)])]
PALM_FAN = [(0.0, [(.47, .02, -1), (.5, .02, 0), (.53, .02, 1)]), (.3, [(.44, .07, -1), (.5, .07, 0), (.56, .07, 1)]),
            (.45, [(.12, .18, -1), (.5, .3, 0), (.88, .18, 1)]), (.75, [(.02, .4, -1), (.5, .62, 0), (.98, .4, 1)]),
            (1.0, [(.15, .62, -1), (.5, .9, 0), (.85, .62, 1)])]
FERN = [(0.0, [(.2, .04, -1), (.38, .02, 1)]), (.3, [(.12, .2, -1), (.52, .3, 1)]), (.6, [(.4, .42, -1), (.72, .52, 1)]),
        (1.0, [(.74, .74, -1), (.92, .88, 1)])]


def rect_grid(cell_rect, flip=False):
    """A plain 2 x 2 card over a part (u0, v0, u1, v1) of a cell; flip hangs it upside down."""
    u0, v0, u1, v1 = cell_rect
    if flip:
        v0, v1 = v1, v0
    return [(0.0, [(u0, v0, -1), (u1, v0, 1)]), (1.0, [(u0, v1, -1), (u1, v1, 1)])]


def clump(s, centre, radii, rng, n=22, cell='Hedge', rect=(.22, .22, .78, .78), keep=None):
    """An opaque leafy mass: a closed hull of n points on an ellipsoid, on an opaque part of a cell."""
    pts = []
    for i in range(n):
        z = -1 + 2 * (i + .5) / n
        a = i * 2.39996 + rng.uniform(-.3, .3)
        r = math.sqrt(max(0.0, 1 - z * z)) * rng.uniform(.85, 1.1)
        pts.append((centre[0] + radii[0] * r * math.cos(a), centre[1] + radii[1] * r * math.sin(a),
                    centre[2] + radii[2] * z * rng.uniform(.85, 1.05)))
    if keep is not None:
        pts = [pts[round(i * (n - 1) / (keep - 1))] for i in range(keep)]
    before = set(s.bm.faces)
    s.hull(pts)
    uv, mark = materials.ensure_layers(s.bm)
    u0, v0, u1, v1 = materials.cell_rect(cell, rect=rect)
    for f in s.bm.faces:
        if f in before:
            continue
        for lp in f.loops:                 # one continuous projection: azimuth folded about x (no seam) and height
            d = [(lp.vert.co[k] - centre[k]) / radii[k] for k in range(3)]
            u = abs(math.atan2(d[1], d[0])) / math.pi
            v = min(1.0, max(0.0, (d[2] + 1) / 2))
            lp[uv].uv = (u0 + u * (u1 - u0), v0 + v * (v1 - v0))
        f[mark] = 1


def limb(s, path, r0, r1, n=6):
    """A tapering branch through a few points, on bark."""
    with s.cell('Bark'):
        m = len(path)
        loops = []
        for i, p in enumerate(path):
            t = _norm(tuple(path[min(i + 1, m - 1)][k] - path[max(i - 1, 0)][k] for k in range(3)))
            u = side_of(t)
            w = _cross(t, u)
            r = r0 + (r1 - r0) * i / (m - 1)
            loops.append([tuple(p[k] + (u[k] * math.cos(math.tau * j / n) + w[k] * math.sin(math.tau * j / n)) * r
                                for k in range(3)) for j in range(n)])
        s.rings(loops)


# -- the props -------------------------------------------------------------------------------------------------------------
def build(M):
    rng = random.Random(1907)
    live_oak(M, rng)
    cabbage_palm(M, rng)
    shrub(M, rng)
    plants(M, rng)
    furniture(M)


def spray(s, rng, o, d, length, width, cell='OakLeaves', droop=.3, rect=(.02, .02, .98, .98), draw=True):
    """A twig card from o pointing along d, turned a random amount about d so neighbours do not line up."""
    sd = side_of(d)
    up = _cross(sd, d)
    t = rng.uniform(-.9, .9)
    if not draw:
        return   # keep the original random sequence for the remaining cards and other props
    sd = tuple(sd[k] * math.cos(t) + up[k] * math.sin(t) for k in range(3))
    card(s, cell, rect_grid(rect), leaf_place(o, d, sd, length, width, droop=droop))


def oak_skeleton(s, rng, limbs=5, n=6, twigs=True):
    """Trunk and limbs; returns the limb ends (az, reach, point) and the sub-branch tips."""
    limb(s, [(0, 0, -.2), (.05, 0, 1.4), (.15, .05, 2.6)], .55, .42, n=n + 1)
    ends, tips = [], []
    for k in range(limbs):
        az = k * math.tau / limbs + rng.uniform(-.3, .3)
        reach = rng.uniform(4.8, 6.4)
        p1 = (.15 + math.cos(az) * reach * .45, .05 + math.sin(az) * reach * .45, rng.uniform(3.8, 4.6))
        p2 = (math.cos(az) * reach, math.sin(az) * reach, rng.uniform(5.2, 6.4))
        limb(s, [(.15, .05, 2.4), p1, p2], .3, .12, n=n)
        ends.append((az, reach, p2))
        if twigs:
            for sgn in (-1, 1):                                    # two sub-branches up and out from the middle of the limb
                a2 = az + sgn * rng.uniform(.5, .8)
                q = (p1[0] + math.cos(a2) * 2.2, p1[1] + math.sin(a2) * 2.2, p1[2] + rng.uniform(1.8, 2.8))
                limb(s, [p1, q], .1, .04, n=4)
                tips.append((a2, q))
    return ends, tips


def live_oak(M, rng):
    """Southern live oak, the tree of the Florida coast: short thick trunk, a few long limbs reaching out and up, a broad
    low crown wider than tall (11 m high, 17 m across) built of loose twig sprays, Spanish moss in strands from the limbs.
    TreeFar: the same tree for the forest edge, a quarter of the triangles."""
    top = (0, 0, 6.8)
    with M.prop('Tree', 'Foliage', distance=2500) as s:
        ends, tips = oak_skeleton(s, rng)
        with s.bent(top, .8):
            for az, reach, p in ends:                              # small dark cores: depth inside the sprays
                clump(s, (p[0] * .92, p[1] * .92, p[2] + .8), (1.1, 1.1, .75), rng, n=10)
            heads = [(az, p, 3.0, 24) for az, reach, p in ends] + [(az, q, 2.2, 11) for az, q in tips] + \
                    [(k * 2.1, (math.cos(k * 2.1) * 1.6, math.sin(k * 2.1) * 1.6, 8.4), 2.6, 10) for k in range(3)]
            for az, p, r, n in heads:
                for i in range(n):
                    u = rng.uniform(-1, 1)
                    a = rng.uniform(0, math.tau)
                    off = (math.cos(a) * r * math.sqrt(1 - u * u), math.sin(a) * r * math.sqrt(1 - u * u), u * r * .55 + .6)
                    o = (p[0] + off[0] * .55, p[1] + off[1] * .55, p[2] + off[2] * .55)
                    out = _norm((off[0] + math.cos(az) * .8, off[1] + math.sin(az) * .8, off[2] * .6 + .35))
                    # Thin the interior of each lobe, where sprays overlap. Keep the crown's outer edge.
                    spray(s, rng, o, out, rng.uniform(2.0, 2.7), rng.uniform(1.9, 2.5), draw=i % 3 != 0 or abs(u) > .65)
        for az, reach, p in ends:                                  # Spanish moss: thin strands hung from the limbs
            for j in range(3):
                f = rng.uniform(.45, .95)
                q = (p[0] * f, p[1] * f, p[2] * (.7 + .3 * f) - .25)
                sd = (math.cos(az + rng.uniform(.8, 2.2)), math.sin(az + rng.uniform(.8, 2.2)), 0)
                L = rng.uniform(1.2, 2.4)
                card(s, 'SpanishMoss', rect_grid((.15, .05, .85, .98), flip=True),
                     leaf_place(q, (0, 0, -1), _norm(sd), L, rng.uniform(.35, .6)))
    with M.prop('TreeFar', 'Foliage', distance=4000) as s:
        ends, _ = oak_skeleton(s, rng, limbs=4, n=4, twigs=False)
        with s.bent(top, .85):
            for az, reach, p in ends:
                clump(s, (p[0] * .95, p[1] * .95, p[2] + .9), (3.2, 3.2, 2.0), rng, n=14, keep=9)
                for i in range(5):
                    a = az + rng.uniform(-1.0, 1.0)
                    o = (p[0] + math.cos(a) * 2.2, p[1] + math.sin(a) * 2.2, p[2] + rng.uniform(0, 2.0))
                    spray(s, rng, o, _norm((math.cos(a), math.sin(a), rng.uniform(-.1, .6))), 2.4, 2.4, draw=i % 2 == 0)
            clump(s, (0, 0, 8.2), (3.4, 3.4, 2.0), rng, n=14, cell='Boxwood', keep=9)


def palm_trunk(s, n=6, boots=True):
    lean = (.35, .1)
    path = [(lean[0] * (t ** 2), lean[1] * (t ** 2), -.2 + 9.0 * t) for t in (0, .35, .7, 1.0)]
    with s.cell('PalmTrunk'):
        m = len(path)
        loops = []
        for i, p in enumerate(path):
            r = .24 - .04 * i / (m - 1)
            loops.append([(p[0] + r * math.cos(math.tau * j / n), p[1] + r * math.sin(math.tau * j / n), p[2]) for j in range(n)])
        if boots:
            loops.append([(path[-1][0] + .36 * math.cos(math.tau * j / n + .5), path[-1][1] + .36 * math.sin(math.tau * j / n + .5),
                           path[-1][2] + .7) for j in range(n)])            # the boots
        s.rings(loops)
    return (path[-1][0], path[-1][1], path[-1][2] + .6)


def cabbage_palm(M, rng):
    """Sabal palmetto, Florida's state tree: a slim grey trunk with a slight lean, the old leaf bases ('boots') at the
    top, and a round head of 18 costapalmate fans with split, feathered tips on long stalks, the lowest hanging."""
    with M.prop('TreePalm', 'Foliage', distance=2500) as s:
        head = palm_trunk(s)
        fan = PALM_FAN[:1] + PALM_FAN[2:]  # the almost straight stem takes one segment
        with s.bent(head, .55):
            n = 18
            for k in range(n):
                az = k * 2.39996 + rng.uniform(-.1, .1)
                el = .72 - .95 * (k / (n - 1)) + rng.uniform(-.06, .06)          # rising young fans to hanging old ones
                d = direction(az, el)
                o = (head[0] + d[0] * .1, head[1] + d[1] * .1, head[2] - .3 + .4 * math.sin(el))
                stalk = 1.0 + .6 * (k / n)
                o = (o[0] + d[0] * stalk * .5, o[1] + d[1] * stalk * .5, o[2] + d[2] * stalk * .5)
                card(s, 'PalmFrond', fan, leaf_place(o, d, side_of(d), 3.0, 2.8, droop=.9 + .5 * (k / n), fold=.5, curl=.35))
    with M.prop('TreePalmFar', 'Foliage', distance=4000) as s:
        head = palm_trunk(s, n=4, boots=False)
        with s.bent(head, .55):
            for k in range(9):
                az = k * 2.39996
                el = .9 - 1.2 * k / 8
                d = direction(az, el)
                o = (head[0] + d[0] * .5, head[1] + d[1] * .5, head[2])
                card(s, 'PalmFrond', PALM_FAN[1::2], leaf_place(o, d, side_of(d), 3.2, 2.8, droop=1.0, fold=.4))


def shrub(M, rng):
    """A loose round shrub (Indian hawthorn, wax myrtle) of 30 leafy twig cards round a small dark core, uneven outline;
    1.4 m across and 1.1 m tall; planting beds place it at 0.65 to 1.0."""
    with M.prop('Shrub', 'Foliage', distance=300) as s:
        with s.bent((0, 0, .3), .85):
            clump(s, (0, 0, .45), (.45, .45, .38), rng, n=12, keep=10)
            for i in range(30):
                az = i * 2.39996 + rng.uniform(-.2, .2)
                el = rng.uniform(.05, 1.3)
                r = rng.uniform(.15, .4)
                o = (math.cos(az) * r, math.sin(az) * r, .2 + .35 * math.sin(el) + rng.uniform(0, .15))
                d = direction(az + rng.uniform(-.4, .4), el)
                spray(s, rng, o, d, rng.uniform(.45, .7), rng.uniform(.4, .6), cell='BroadLeaves', droop=.08,
                      rect=(.04, .02, .98, .98), draw=i % 4 != 1 or (r > .32 and el > .8))


def plants(M, rng):
    # Plant: a monstera in a wooden planter box, 0.75 m tall: indoor pots, desks (scaled), beds.
    with M.prop('Plant', 'Foliage') as s:
        with s.cell('Bark'):
            s.box((-.19, -.19, 0), (.19, .19, .3))
        top = [f for f in s.bm.faces if f.normal.z > .9 and f.calc_center_median().z > .29]
        s.cell_faces(top, 'Moss')
        with s.bent((0, 0, .45), .5):
            for k in range(7):
                az = k * math.tau / 7 + rng.uniform(-.2, .2)
                el = (1.1, .55, .8, .4, .9, .6, .7)[k]
                d = direction(az, el)
                o = (math.cos(az) * .04, math.sin(az) * .04, .29)
                card(s, 'Monstera', MONSTERA, leaf_place(o, d, side_of(d), .62, .4, droop=.28, fold=.04))
    # PlantPalm: a saw palmetto clump for beds, 1 m tall and 1.4 m across, no pot.
    with M.prop('PlantPalm', 'Foliage') as s:
        with s.bent((0, 0, .3), .55):
            for k in range(6):
                az = k * math.tau / 6 + rng.uniform(-.2, .2)
                el = (1.05, .6, .85, .4, .95, .5)[k]
                d = direction(az, el)
                card(s, 'PalmFrond', PALM_FAN[1:], leaf_place((0, 0, -.02), d, side_of(d), 1.05, .9, droop=.25, fold=.08))
    # PlantFern: a sword fern clump for beds and shade, 0.6 m tall, arching fronds.
    with M.prop('PlantFern', 'Foliage') as s:
        with s.bent((0, 0, .2), .5):
            for k in range(10):
                az = k * math.tau / 10 + rng.uniform(-.2, .2)
                el = (1.1, .7, .95, .55, 1.0, .65, .85, .5, .9, .6)[k]
                d = direction(az, el)
                card(s, 'Fern', FERN, leaf_place((0, 0, -.02), d, side_of(d), .75, .32, droop=.35, curl=.1))


def furniture(M):
    def ring(s, z_r, n, phase=0.0):
        """A closed solid of revolution from (z, r) pairs, bottom to top, capped; returns the faces it added by band."""
        loops = [[(r * math.cos(phase + math.tau * j / n), r * math.sin(phase + math.tau * j / n), z) for j in range(n)]
                 for z, r in z_r]
        s.rings(loops)

    def mapped(s, cell, fn, **kw):
        with s.cell(cell, **kw):
            fn()

    # Bollard: kitten-high steel bollard with a light band that glows after dusk.
    with M.prop('Bollard', 'Props', cell='PaintedGreyMetal') as s:
        ring(s, [(0, .11), (.56, .11)], 8)
        mapped(s, 'LampGlow', lambda: ring(s, [(.56, .1), (.66, .1)], 8))
        mapped(s, 'PaintedGreyMetal', lambda: ring(s, [(.66, .115), (.74, .115), (.78, .07)], 8))
    # PathLamp: 1 m post with a glowing diffuser under a flat cap (light points down onto the path).
    with M.prop('PathLamp', 'Props', cell='PaintedGreyMetal', distance=200) as s:
        ring(s, [(0, .1), (.06, .07), (.78, .055)], 8)
        mapped(s, 'LampGlow', lambda: ring(s, [(.78, .09), (.94, .09)], 8))
        mapped(s, 'PaintedGreyMetal', lambda: ring(s, [(.94, .15), (.99, .15), (1.02, .05)], 8))
    # ParkBench: oak slats on two cast frames, seat 0.3 m, back 0.55 m, 1.2 m long, facing +x.
    with M.prop('ParkBench', 'Props', cell='PaintedGreyMetal') as s:
        for y in (-.5, .5):
            s.box((-.2, y - .03, 0), (.18, y + .03, .05))
            s.box((.12, y - .03, .05), (.16, y + .03, .28))
            s.box((-.2, y - .03, .05), (-.16, y + .03, .55))
            s.box((-.2, y - .03, .26), (.2, y + .03, .29))
        with s.cell('Oak'):
            for k, x in enumerate((-.13, -.03, .07, .17)[:3]):
                s.box((x - .045, -.6, .29), (x + .045, .6, .32))
            for z in (.36, .47):
                s.box((-.215, -.6, z - .04), (-.185, .6, z + .04))
    # BikeRack: two steel hoops on a rail, for kitten bicycles and scooters.
    with M.prop('BikeRack', 'Props', cell='BrushedSteel') as s:
        for y in (-.35, .35):
            pts = [(-.28, y, 0)] + [(-.28 * math.cos(a), y, .3 + .2 * math.sin(a)) for a in (math.pi * i / 4 for i in range(5))][1:4] + [(.28, y, 0)]
            for a, b in zip(pts, pts[1:]):
                s.beam(a, b, .035, .035, up=(0, 1, 0))
        s.box((-.33, -.5, 0), (.33, .5, .03))
    # ChargePost: white post with a lit panel, a cable on a hook, for the carts.
    with M.prop('ChargePost', 'Props', cell='PaintedWhiteMetal') as s:
        s.box((-.12, -.15, 0), (.12, .15, .95))
        s.box((-.14, -.17, .95), (.16, .17, 1.02))
        with s.cell('ControlPanel'):
            s.box((.12, -.11, .62), (.14, .11, .86))
        with s.cell('BlackPlastic'):
            s.box((.12, -.05, .45), (.19, .05, .55))
        with s.cell('Cables'):
            pts = [(.17, 0, .5), (.24, .05, .3), (.22, .1, .12), (.14, .16, .35), (.13, .16, .6)]
            for a, b in zip(pts, pts[1:]):
                s.beam(a, b, .03, .03, up=(0, 0, 1))
    # LitterBin: round steel bin with a domed lid and a slot.
    with M.prop('LitterBin', 'Props', cell='PaintedGreenMetal') as s:
        ring(s, [(0, .17), (.5, .19)], 8)
        mapped(s, 'BlackPlastic', lambda: ring(s, [(.5, .17), (.54, .17)], 8))
        mapped(s, 'PaintedGreenMetal', lambda: ring(s, [(.54, .2), (.58, .2), (.62, .1)], 8))
    # FlagPole: 9 m white mast with a gilt ball; the flags themselves are pieces of grounds (Signs atlas).
    with M.prop('FlagPole', 'Props', cell='PaintedWhiteMetal', distance=1500) as s:
        with s.cell('PropConcrete'):
            ring(s, [(-.05, .3), (.12, .3)], 8, phase=math.pi / 8)
        ring(s, [(.12, .07), (9.0, .04)], 8)
        with s.cell('Brass'):
            s.cylinder((0, 0, 9.0), (0, 0, 9.18), .08, 6)
