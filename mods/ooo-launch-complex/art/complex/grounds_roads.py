"""Module grounds: the cart roads. Asphalt 6 m wide with a flush precast edge strip each side (kerb units laid level, so
carts and kittens cross them without a step), flared mouths where a spur or the hall path joins the loop, centre dashes,
cart symbols with an arrow in each lane, zebra crossings across every spur mouth, gully grates along the edges, sign
posts at the junctions.

Levels: every road top is z = 0 (TOP), 0.3 m deep. Junction flares fill only the uncovered portions of the network.
Paint stands 20 mm proud (a closed shell, never coplanar with the
asphalt). Spurs end square and level at their last point (the gates of the proving grounds and the engine test site,
the dish yard)."""
import math

from kit import layout as lay, L
from pavement import offset_convex, planes as edge_planes, section

W = L['paths']['width']
KERB = .3
TOP, BOT = 0.0, -.3
PAINT = .020
ZEBRA_INSET = 9.0
ZEBRA_LENGTH = 2.5
FLARE = 3.0                       # m the mouth widens each side of a spur where it meets the loop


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


class RoadBorders:
    """Build cores first, then the kerbs along the exposed perimeter of their union."""

    def __init__(self, paved, top=TOP, bottom=BOT):
        self.paved, self.top, self.bottom = paved, top, bottom
        self.strips, self.junctions = [], []

    def strip(self, shape, pts, tangents, width=W):
        self.paved.strip(shape, pts, tangents, -width / 2, width / 2, self.bottom, self.top)
        self.strips.append((pts, tangents, width / 2))

    def junction(self, shape, outline, outer=None):
        self.paved.slab(shape, outline, self.bottom, self.top)
        self.junctions.append(offset_convex(outline, KERB) if outer is None else outer)

    def finish(self, M, prefix='Kerb'):
        for i, (pts, tans, half) in enumerate(self.strips):
            with M.piece(f'{prefix}{i // 3}', 'Kerb', interior=False) as s:
                for a, b in ((-half - KERB, -half), (half, half + KERB)):
                    self.paved.strip(s, pts, tans, a, b, self.bottom, self.top)
        if self.junctions:
            with M.piece(f'{prefix}Junction', 'Kerb', interior=False) as s:
                for outer in self.junctions:
                    self.paved.slab(s, outer, self.bottom, self.top)


def build(M, kit, paved):
    net = network()
    loop, ltan = net['loop'], net['ltan']
    borders = RoadBorders(paved)
    core_start = len(paved.cells)

    # Both loop ribbons share the same cross-sections at their joins.
    n = len(loop)
    for r, i in enumerate(range(0, n, 30)):
        idx = [j % n for j in range(i, min(i + 31, n + 1))]
        with M.piece(f'Road{r // 3}', 'Asphalt', interior=False) as s:
            borders.strip(s, [loop[j] for j in idx], [ltan[j] for j in idx])

    for bi, b in enumerate(net['branches']):
        pts = trimmed(b)
        tans = tangents(pts, False)
        # A facility gate uses the original path's end tangent in both modules.
        original = tangents(b['pts'], False)
        for end in (0, -1):
            if not any(j['end'] == end for j in b['joins']):
                tans[end] = original[end]
        with M.piece(f'Spur{bi}', 'Asphalt', interior=False) as s:
            borders.strip(s, pts, tans)
        for j in b['joins']:
            t, centre, end = ltan[j['i']], j['J'], j['end']
            h = W / 2
            outline = [lay.sub(centre, lay.mul(t, h + FLARE)), lay.add(centre, lay.mul(t, h + FLARE))]
            outline += section(pts[end], tans[end], -h, h)
            with M.piece('Mouths', 'Asphalt', interior=False) as s:
                borders.junction(s, outline)

    # The pad approach ends at the ramp's road and side-wall cross-section.
    (rx, ry0, _), _, rw = lay.pad_ramp()
    lo = min(range(len(loop)), key=lambda i: math.dist(loop[i], (rx, ry0)))
    y0 = loop[lo][1] - .5

    def pad_outline(extra):
        base, end = rw / 2 + KERB + extra, rw / 2 + extra
        return [(rx - base, y0), (rx + base, y0), (rx + end, ry0), (rx - end, ry0)]

    with M.piece('Mouths', 'Asphalt', interior=False) as s:
        borders.junction(s, pad_outline(0), pad_outline(KERB))

    # Everything that can connect to a road has claimed its footprint before kerbs.
    # Markings only belong on the actual asphalt road, not the concrete aprons.
    road_cells = paved.cells[core_start:]
    borders.finish(M)

    def on_asphalt(points):
        return all(any(box[0] - 1e-7 <= p[0] <= box[2] + 1e-7
                       and box[1] - 1e-7 <= p[1] <= box[3] + 1e-7
                       and all(lay.dot(normal, p) <= d + 1e-6 for normal, d in edge_planes(poly))
                       for poly, _, _, box in road_cells) for p in points)

    paint(M, net, on_asphalt)
    drains(M, net, on_asphalt)
    signposts(M, net)
    return net


def terminal_section(point, width):
    """Shared approach at a spur's end, in travel order."""
    approach = next(pts for pts, closed in lay.paths() if not closed and pts[-1] == tuple(point))
    tangent = tangents(approach, False)[-1]
    return section(approach[-1], tangent, -width / 2, width / 2)


# -- paint -------------------------------------------------------------------------------------------------------------------
def near_mouth(p, net, r):
    return any(math.dist(p, j['J']) < r for b in net['branches'] for j in b['joins'])


def paint(M, net, on_asphalt):
    plaza = [tuple(p) for p in L['plaza']]
    with M.piece('RoadPaint', 'Grounds', interior=False, shadow=False) as s, s.surface('LinePaint'):
        lines = [(net['loop'] + net['loop'][:1], None)] + [(trimmed(b), b) for b in net['branches']]
        for pts, branch in lines:
            is_loop = branch is None
            total = lengths(pts)[-1]
            crossings = [] if is_loop else [ZEBRA_INSET if j['end'] == 0 else total - ZEBRA_INSET
                                            for j in branch['joins']]
            a = 4.0
            while a + 3 < total - 3:
                piece = cut(pts, a, a + 3.0)
                mid = piece[len(piece) // 2]
                clear_crossing = all(a + 3 < c - ZEBRA_LENGTH / 2 or a > c + ZEBRA_LENGTH / 2 for c in crossings)
                if len(piece) > 1 and clear_crossing and not near_mouth(mid, net, W / 2 + FLARE + 6):
                    tans = tangents(piece, False)
                    if on_asphalt([q for p, t in zip(piece, tans) for q in section(p, t, -.06, .06)]):
                        ribbon(s, piece, tans, -.06, .06, TOP, TOP + PAINT)
                a += 6.0
            # a cart symbol and arrow in each lane every 90 m (the loop) or once (branches longer than 40 m)
            marks = [total * f for f in ((.5,) if not is_loop else [i / max(1, int(total // 90)) for i in range(int(total // 90))])]
            if not is_loop and total < 40:
                marks = []
            for sm in marks:
                for lane in (1, -1):
                    p, t = at(pts, sm + (2.5 if lane > 0 else -2.5))
                    if (any(abs(sm + (2.5 if lane > 0 else -2.5) - c) < 5.5 for c in crossings)
                            or near_mouth(p, net, W / 2 + FLARE + 10) or lay.inside_poly(p, plaza)):
                        continue
                    d = t if lane > 0 else (-t[0], -t[1])            # travel direction in this lane (keep right)
                    c = (p[0] + d[1] * 1.5, p[1] - d[0] * 1.5)
                    if on_asphalt(quad(lay.add(c, lay.mul(d, 1.25)), d, 5.3, 1.5)):
                        cart_symbol(s, c, d)
        # Follow the road's bend and leave the entire crossing clear of the flared junction.
        for b in net['branches']:
            pts = trimmed(b)
            total = lengths(pts)[-1]
            for j in b['joins']:
                sm = ZEBRA_INSET if j['end'] == 0 else total - ZEBRA_INSET
                piece = cut(pts, sm - ZEBRA_LENGTH / 2, sm + ZEBRA_LENGTH / 2)
                tans = tangents(piece, False)
                for q in range(-5, 6, 2):
                    left, right = q * .5 - .25, q * .5 + .25
                    if on_asphalt([v for p, t in zip(piece, tans) for v in section(p, t, left, right)]):
                        ribbon(s, piece, tans, left, right, TOP, TOP + PAINT)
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
def drains(M, net, on_asphalt):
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
                    outline = quad(c, t, .7, .4)
                    if on_asphalt(outline):
                        s.prism_z(outline, TOP - .02, TOP + .004)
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
