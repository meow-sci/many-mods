"""Module grounds: the cart roads. Asphalt 6 m wide with a flush precast edge strip each side (kerb units laid level, so
carts and kittens cross them without a step), flared mouths where a spur or the hall path joins the loop, centre dashes,
cart symbols with an arrow in each lane, zebra crossings across every spur mouth, gully grates along the edges, sign
posts at the junctions.

Levels: every road top is z = 0 (TOP), 0.3 m deep. A junction's flare lies 4 mm under the loop, so where the two overlap
only the loop shows; the flare shows outside it. Paint stands 8 mm proud (a closed shell, never coplanar with the
asphalt). Spurs end square and level at their last point (the gates of the proving grounds and the engine test site,
the dish yard)."""
import math

from kit import layout as lay, L

W = L['paths']['width']
KERB = .3
TOP, BOT = 0.0, -.3
PAINT = .008
FLARE = 3.0                       # m the mouth widens each side of a spur where it meets the loop
SINK = .004


# -- polyline helpers --------------------------------------------------------------------------------------------------------
def tangents(pts, closed):
    n = len(pts)
    out = []
    for i in range(n):
        if closed:
            a, b = pts[i - 1], pts[(i + 1) % n]
        else:
            a, b = pts[max(i - 1, 0)], pts[min(i + 1, n - 1)]
        d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
        out.append((d[0], d[1]))
    return out


def lengths(pts):
    out = [0.0]
    for a, b in zip(pts, pts[1:]):
        out.append(out[-1] + math.dist(a, b))
    return out


def cut(pts, s0, s1):
    """The polyline between arc lengths s0 and s1 (open), with interpolated ends."""
    acc = lengths(pts)
    out = []
    for i in range(len(pts) - 1):
        a, b, la, lb = pts[i], pts[i + 1], acc[i], acc[i + 1]
        if lb < s0 or la > s1 or lb == la:
            continue
        if not out:
            t = max(0.0, (s0 - la) / (lb - la))
            out.append(lay.lerp(a, b, t))
        if lb <= s1:
            out.append(tuple(b))
        else:
            out.append(lay.lerp(a, b, (s1 - la) / (lb - la)))
            break
    return out


def at(pts, s):
    """(point, unit tangent) at arc length s."""
    acc = lengths(pts)
    for i in range(len(pts) - 1):
        if acc[i + 1] >= s or i == len(pts) - 2:
            a, b = pts[i], pts[i + 1]
            t = 0.0 if acc[i + 1] == acc[i] else (s - acc[i]) / (acc[i + 1] - acc[i])
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            return lay.lerp(a, b, min(max(t, 0), 1)), (d[0], d[1])


def ribbon(s, pts, tans, s0, s1, z0, z1, closed=False):
    """A closed prism along pts between lateral offsets s0 and s1 (positive to the right of travel), z0..z1."""
    rings = []
    for p, t in zip(pts, tans):
        r = (t[1], -t[0])
        rings.append([(p[0] + r[0] * a, p[1] + r[1] * a, z) for a, z in ((s0, z0), (s1, z0), (s1, z1), (s0, z1))])
    s.rings(rings, close_u=True, cap0=not closed, cap1=not closed, close_v=closed)


def quad(c, d, along, across):
    """Corners (ccw) of a rectangle centred on c, long axis d."""
    n = (-d[1], d[0])
    return [(c[0] + d[0] * x + n[0] * y, c[1] + d[1] * x + n[1] * y)
            for x, y in ((-along / 2, -across / 2), (along / 2, -across / 2), (along / 2, across / 2), (-along / 2, across / 2))]


# -- the network -------------------------------------------------------------------------------------------------------------
def network():
    """dict(loop=pts, branches=[dict(pts, joins=[(end, J, tangent at J, side)])])."""
    P = lay.paths()
    loop = P[0][0]
    ltan = tangents(loop, True)
    branches = []
    for pts, _ in P[1:]:
        joins = []
        for end in (0, -1):
            p = pts[end]
            i = min(range(len(loop)), key=lambda k: math.dist(p, loop[k]))
            if math.dist(p, loop[i]) < 3.0:
                inner = pts[1] if end == 0 else pts[-2]
                v = (inner[0] - loop[i][0], inner[1] - loop[i][1])
                side = 1 if ltan[i][0] * v[1] - ltan[i][1] * v[0] < 0 else -1     # +1: the branch leaves to the loop's right
                joins.append(dict(end=end, J=loop[i], i=i, t=ltan[i], side=side))
        branches.append(dict(pts=pts, joins=joins))
    return dict(loop=loop, ltan=ltan, branches=branches)


def trimmed(b):
    """A branch's centre line without the part that lies on the loop."""
    pts = b['pts']
    total = lengths(pts)[-1]
    s0 = W / 2 + KERB + .05 if any(j['end'] == 0 for j in b['joins']) else 0.0
    s1 = total - (W / 2 + KERB + .05) if any(j['end'] == -1 for j in b['joins']) else total
    return cut(pts, s0, s1)


def build(M, kit):
    net = network()
    loop, ltan = net['loop'], net['ltan']
    mouths = [(j['J'], j['side']) for b in net['branches'] for j in b['joins']]
    k = 0

    def kerbs(pts, tans, closed, guard=None):
        """Edge strips both sides, broken where a branch's mouth opens on that side (guard: [(point, side)])."""
        nonlocal k
        for side in (-1, 1):
            runs, cur = [], []
            for p, t in zip(pts, tans):
                gap = guard and any(sd == side and math.dist(p, J) < W / 2 + KERB + FLARE + .6 for J, sd in guard)
                if gap:
                    if len(cur) > 1:
                        runs.append(cur)
                    cur = []
                else:
                    cur.append((p, t))
            if len(cur) > 1:
                runs.append(cur)
            for run in runs:
                for i in range(0, len(run) - 1, 30):
                    part = run[i:i + 31]
                    with M.piece(f'Kerb{k // 8}', 'Kerb', interior=False) as s:
                        a, b = (W / 2, W / 2 + KERB) if side > 0 else (-W / 2 - KERB, -W / 2)
                        ribbon(s, [p for p, _ in part], [t for _, t in part], a, b, BOT, TOP, closed=False)
                    k += 1

    # asphalt: the loop in runs of about 30 points; each run's ends use the loop's own tangents, so the joints are seamless
    n = len(loop)
    for r, i in enumerate(range(0, n, 30)):
        idx = [j % n for j in range(i, min(i + 31, n + 1))]
        with M.piece(f'Road{r // 3}', 'Asphalt', interior=False) as s:
            ribbon(s, [loop[j] for j in idx], [ltan[j] for j in idx], -W / 2, W / 2, BOT, TOP)
    for a, b, ta, tb in zip(loop, loop[1:] + loop[:1], ltan, ltan[1:] + ltan[:1]):
        hull(M, a, b, ta, tb, W / 2 + KERB, TOP)
    kerbs(loop, ltan, True, guard=mouths)

    for bi, b in enumerate(net['branches']):
        pts = trimmed(b)
        tans = tangents(pts, False)
        with M.piece(f'Spur{bi}', 'Asphalt', interior=False) as s:
            ribbon(s, pts, tans, -W / 2, W / 2, BOT, TOP)
        for p, q, tp, tq in zip(pts, pts[1:], tans, tans[1:]):
            hull(M, p, q, tp, tq, W / 2 + KERB, TOP)
        kerbs(pts, tans, False)
        # flared mouths: a trapezoid from the trimmed end (road and kerbs) to the loop's centre line, a little lower
        for j in b['joins']:
            e = pts[0] if j['end'] == 0 else pts[-1]
            t = ltan[j['i']]
            d = lay.norm((e[0] - j['J'][0], e[1] - j['J'][1], 0))
            r = (d[1], -d[0])
            h = W / 2 + KERB
            outline = [(j['J'][0] - t[0] * (h + FLARE), j['J'][1] - t[1] * (h + FLARE)),
                       (j['J'][0] + t[0] * (h + FLARE), j['J'][1] + t[1] * (h + FLARE)),
                       (e[0] + r[0] * h + d[0] * .05, e[1] + r[1] * h + d[1] * .05),
                       (e[0] - r[0] * h + d[0] * .05, e[1] - r[1] * h + d[1] * .05)]
            outline = convex(outline)
            with M.piece('Mouths', 'Asphalt', interior=False) as s:
                s.prism_z(outline, BOT, TOP - SINK)
            M.collider_hull([(x, y, z) for x, y in outline for z in (BOT, TOP - SINK)])
    # the pad ramp's foot: road from the loop up to where the ramp starts, flush (the loop wins where they overlap)
    (rx, ry0, rz0), _, rw = lay.pad_ramp()
    lo = min(range(len(loop)), key=lambda i: math.dist(loop[i], (rx, ry0)))
    y0 = loop[lo][1] - .5
    outline = [(rx - rw / 2 - KERB, y0), (rx + rw / 2 + KERB, y0), (rx + rw / 2 + KERB, ry0 + .3), (rx - rw / 2 - KERB, ry0 + .3)]
    with M.piece('Mouths', 'Asphalt', interior=False) as s:
        s.prism_z(outline, BOT, TOP - SINK)
    M.collider_hull([(x, y, z) for x, y in outline for z in (BOT, TOP - SINK)])
    paint(M, net)
    drains(M, net)
    signposts(M, net)
    return net


def hull(M, a, b, ta, tb, h, top):
    ra, rb = (ta[1], -ta[0]), (tb[1], -tb[0])
    ext_a, ext_b = (-ta[0] * .2, -ta[1] * .2), (tb[0] * .2, tb[1] * .2)
    pts = [(a[0] + ext_a[0] + ra[0] * h * sg, a[1] + ext_a[1] + ra[1] * h * sg) for sg in (-1, 1)] + \
          [(b[0] + ext_b[0] + rb[0] * h * sg, b[1] + ext_b[1] + rb[1] * h * sg) for sg in (-1, 1)]
    M.collider_hull([(x, y, z) for x, y in pts for z in (BOT, top)])


def convex(pts):
    pts = sorted(set(pts))

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, hi = [], []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0:
            lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(hi) >= 2 and cross(hi[-2], hi[-1], p) <= 0:
            hi.pop()
        hi.append(p)
    return lo[:-1] + hi[:-1]


# -- paint -------------------------------------------------------------------------------------------------------------------
def near_mouth(p, net, r):
    return any(math.dist(p, j['J']) < r for b in net['branches'] for j in b['joins'])


def paint(M, net):
    plaza = [tuple(p) for p in L['plaza']]
    with M.piece('RoadPaint', 'Grounds', interior=False, shadow=False) as s, s.surface('LinePaint'):
        lines = [(net['loop'] + net['loop'][:1], True)] + [(trimmed(b), False) for b in net['branches']]
        for li, (pts, is_loop) in enumerate(lines):
            total = lengths(pts)[-1]
            a = 4.0
            while a + 3 < total - 3:
                piece = cut(pts, a, a + 3.0)
                mid = piece[len(piece) // 2]
                if len(piece) > 1 and not near_mouth(mid, net, W / 2 + FLARE + 6) and not lay.inside_poly(mid, plaza):
                    ribbon(s, piece, tangents(piece, False), -.06, .06, TOP, TOP + PAINT)
                a += 6.0
            # a cart symbol and arrow in each lane every 90 m (the loop) or once (branches longer than 40 m)
            marks = [total * f for f in ((.5,) if not is_loop else [i / max(1, int(total // 90)) for i in range(int(total // 90))])]
            if not is_loop and total < 40:
                marks = []
            for sm in marks:
                for lane in (1, -1):
                    p, t = at(pts, sm + (2.5 if lane > 0 else -2.5))
                    if near_mouth(p, net, W / 2 + FLARE + 10) or lay.inside_poly(p, plaza):
                        continue
                    d = t if lane > 0 else (-t[0], -t[1])            # travel direction in this lane (keep right)
                    c = (p[0] + d[1] * 1.5, p[1] - d[0] * 1.5)
                    cart_symbol(s, c, d)
        # zebra crossings across each branch, 5 m in from its mouth
        for b in net['branches']:
            pts = trimmed(b)
            total = lengths(pts)[-1]
            for j in b['joins']:
                sm = 5.0 if j['end'] == 0 else total - 5.0
                p, t = at(pts, sm)
                n = (t[1], -t[0])
                for q in range(-5, 6, 2):
                    c = (p[0] + n[0] * q * .5, p[1] + n[1] * q * .5)
                    s.prism_z(quad(c, t, 2.5, .5), TOP, TOP + PAINT)
        # parking bay lines
        bw, bl = L['parking']['bay']
        for row in L['parking']['rows']:
            a, h = math.radians(row['along']), math.radians(row['heading'])
            o = row['from']
            ua, uh = (math.cos(a), math.sin(a)), (math.cos(h), math.sin(h))
            for i in range(row['bays'] + 1):
                p = (o[0] + ua[0] * bw * i + uh[0] * bl / 2, o[1] + ua[1] * bw * i + uh[1] * bl / 2)
                s.prism_z(quad(p, uh, bl, .1), TOP + .005, TOP + .005 + PAINT)


def cart_symbol(s, c, d):
    """A golf cart seen from the side, laid along the lane (stretched 2.5 times along, as road symbols are), then an
    arrow ahead. c: centre, d: travel direction."""
    n = (-d[1], d[0])

    def rect(x0, x1, y0, y1):
        q = [(c[0] + d[0] * x + n[0] * y, c[1] + d[1] * x + n[1] * y) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]
        if lay.poly_area(q) < 0:
            q = q[::-1]
        s.prism_z(q, TOP, TOP + PAINT)
    # (x along travel, y across: the cart's height in the side view, its front toward +x)
    rect(-1.1, -.55, -.35, -.05)      # rear wheel
    rect(.45, 1.0, -.35, -.05)        # front wheel
    rect(-1.3, 1.25, -.02, .22)       # body
    rect(-.9, -.75, .22, .62)         # rear post
    rect(.55, .7, .22, .62)           # front post
    rect(-1.2, 1.0, .62, .72)         # canopy
    rect(1.9, 3.1, -.06, .06)         # arrow shaft
    tri = [(c[0] + d[0] * 3.9, c[1] + d[1] * 3.9), (c[0] + d[0] * 3.1 + n[0] * .35, c[1] + d[1] * 3.1 + n[1] * .35),
           (c[0] + d[0] * 3.1 - n[0] * .35, c[1] + d[1] * 3.1 - n[1] * .35)]
    if lay.poly_area(tri) < 0:
        tri = tri[::-1]
    s.prism_z(tri, TOP, TOP + PAINT)


# -- drains and sign posts ---------------------------------------------------------------------------------------------------
def drains(M, net):
    with M.piece('Drains', 'Grounds', interior=False, shadow=False) as s, s.surface('Grille'):
        lines = [(net['loop'] + net['loop'][:1])] + [trimmed(b) for b in net['branches']]
        side = 1
        for pts in lines:
            total = lengths(pts)[-1]
            a = 20.0
            while a < total - 10:
                p, t = at(pts, a)
                if not near_mouth(p, net, W / 2 + FLARE + 8):
                    r = (t[1] * side, -t[0] * side)
                    c = (p[0] + r[0] * (W / 2 - .3), p[1] + r[1] * (W / 2 - .3))
                    s.prism_z(quad(c, t, .7, .4), TOP - .02, TOP + .004)
                a += 45.0
                side = -side


PLATES = {   # branch index (layout spurs, then the hall path): the plates its sign post carries
    0: ['GroundStation'],
    1: ['ProvingGrounds', 'Parking'],
    2: ['EngineTest', 'Danger'],
    3: ['AstronautHall'],
}


def signposts(M, net):
    """A galvanised post at the right of each branch mouth, with plates facing traffic coming along the loop."""
    for bi, b in enumerate(net['branches']):
        names = PLATES.get(bi, [])
        for j in b['joins']:
            pts = trimmed(b)
            e = pts[0] if j['end'] == 0 else pts[-1]
            d = lay.norm((e[0] - j['J'][0], e[1] - j['J'][1], 0))
            r = (d[1], -d[0])
            p = (e[0] + d[0] * 3 + r[0] * (W / 2 + KERB + 1.2), e[1] + d[1] * 3 + r[1] * (W / 2 + KERB + 1.2))
            face = (-d[0], -d[1])               # plates face back toward the loop
            destination_post(M, p, face, names)
    # The nameplate is on the plaza side of the VAB apron, beyond the crawler's full swept width.
    # Its face meets players crossing toward the apron from the cart parking row.
    p = lay.VAB.site(53.0, -17.0)
    a = lay.VAB.a - math.radians(30)
    destination_post(M, p, (math.cos(a), math.sin(a)), ('VehicleAssembly',))


def destination_post(M, p, face, names):
    with M.piece('SignPosts', 'Grounds', interior=False) as s, s.surface('Galvanised'):
        s.cylinder((p[0], p[1], lay.TERRAIN - .3), (p[0], p[1], 2.9), .045, 8)
    M.collider_cylinder((p[0], p[1], lay.TERRAIN), (p[0], p[1], 2.9), .1)
    for k, name in enumerate(names):
        if name in ('Parking', 'Danger'):
            w, h = .5, .5
        elif name in ('ProvingGrounds', 'VehicleAssembly'):
            w, h = 2.24, .56
        else:
            w, h = 1.6, .4
        z = 2.6 - k * .6 - h / 2
        for sg in (1, -1):              # two plates back to back, each readable from its own side
            f = (face[0] * sg, face[1] * sg)
            c = (p[0] + f[0] * .06, p[1] + f[1] * .06)
            u = (-f[1], f[0])
            with M.piece('SignPlates', 'Signs', interior=False) as s, s.cell(name, axis=(f[0], f[1], 0)):
                s.obox((c[0], c[1], z), (f[0] * .01, f[1] * .01, 0), (u[0] * w / 2, u[1] * w / 2, 0), (0, 0, h / 2))
