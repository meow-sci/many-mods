"""Module admin, structure: the second floor (a thin deck that touches the dome nowhere) and its gallery arm to the VAB
glass, carried by white arched steel ribs that spring from feet in the ground floor, sweep up and meet in pointed arches
under the deck, tied by beams under its oak ceiling; glass balustrades with a steel cap; the sweeping stair on the left.

    import admin_structure; admin_structure.build(M)  -> DECK (site polygons of the floors at Z), FEET"""
import math

import kit
from kit import layout as lay
from admin_common import A, F0, MZ, GA, Z, SR, SW, SA0, SA1, polar
from pavement import Pavement

DECK = []          # (site polygon, 'deck' | 'gallery')
FEET = []          # (u, v) of rib feet
UNDER = Z - .5     # underside of the deck slab
BEAM = 1.1         # tie beams: from UNDER - BEAM + ... (bottom at Z - BEAM)
# Carry the stair notch to the straight overlook edge. Ending it just before that
# intersection leaves a disconnected triangular deck sliver with overlapping rail panes.
STAIR_NOTCH_END = max(360 + math.degrees(SA0) - 11.0,
                      360 - math.degrees(math.acos(MZ['frontU'] / MZ['outer'])))

WO, WAL, WN = lay.wall_frame(lay.BUBBLES['vab'], lay.BUBBLES['admin'])          # WN points from the VAB into admin
WALL_N, WALL_D = (-WN[0], -WN[1]), -(WO[0] * WN[0] + WO[1] * WN[1] + .6)        # keep n.p <= d: 0.6 m short of the glass


def to_admin_side(site):
    return lay.clip_halfplane(site, WALL_N, WALL_D)


def deck_r(az):
    a = math.degrees(az) % 360
    if 360 + math.degrees(SA1) - .01 <= a <= STAIR_NOTCH_END:
        return SR - SW / 2 - .3
    if 90 <= a <= GA['azimuth'][1]:
        return GA['outer']
    return MZ['outer']


def wedge(a0, a1, rfun, clips):
    n = max(2, int(math.ceil(abs(a1 - a0) / math.radians(2))))
    r = rfun((a0 + a1) / 2)
    pts = [(0.0, 0.0)] + [(r * math.cos(a0 + (a1 - a0) * i / n), r * math.sin(a0 + (a1 - a0) * i / n)) for i in range(n + 1)]
    for nrm, d in clips:
        pts = lay.clip_halfplane(pts, nrm, d)
        if len(pts) < 3:
            return []
    return pts


def floors(M):
    """Partition the deck and gallery into matching, non-overlapping rendered and collision slabs."""
    DECK.clear()
    paving = Pavement()

    def slab(name, material, outline, kind):
        start = len(paving.cells)
        with M.piece(name, material, interior=True) as s:
            paving.slab(s, outline, UNDER, Z)
        DECK.extend((poly, kind) for poly, *_ in paving.cells[start:])

    breaks = sorted(set([90 + 10 * i for i in range(19)] + [GA['azimuth'][1], 360 + math.degrees(SA1), STAIR_NOTCH_END]))
    clips = [((1, 0), MZ['frontU']), ((-1, 0), -MZ['backU'])]
    for a0, a1 in zip(breaks, breaks[1:]):
        poly = wedge(math.radians(a0), math.radians(a1), deck_r, clips)
        if len(poly) < 3:
            continue
        mid = math.radians((a0 + a1) / 2)
        bis = (math.cos(mid), math.sin(mid))
        for part, (n, d) in (('In', (bis, 21.0)), ('Out', ((-bis[0], -bis[1]), -21.0))):
            half_ = lay.clip_halfplane(poly, n, d)
            if len(half_) < 3:
                continue
            site = [A.site(u, v) for u, v in half_]
            if lay.poly_area(site) < 0:
                site = site[::-1]
            site = to_admin_side(site)
            if len(site) < 3 or abs(lay.poly_area(site)) < .05:
                continue
            slab(f'Deck{part}{int(a0) // 20}', 'AdminCarpet', site, 'deck')
    a0, a1 = GA['azimuth']
    for k in range(int(a0), int(a1), 16):
        b0, b1 = math.radians(k), math.radians(min(k + 16, a1))
        n = max(1, math.ceil(math.degrees(b1 - b0) / 2))
        # The straight inside chord makes each larger gallery sector convex.
        # Its visible floor and supporting hull now have the same footprint.
        poly = [(GA['inner'] * math.cos(b), GA['inner'] * math.sin(b)) for b in (b0, b1)]
        poly += [(GA['outer'] * math.cos(b1 - (b1 - b0) * i / n), GA['outer'] * math.sin(b1 - (b1 - b0) * i / n)) for i in range(n + 1)]
        poly = lay.clip_halfplane(poly[::-1] if lay.poly_area(poly) < 0 else poly, (-1, 0), -MZ['frontU'])
        if len(poly) < 3:
            continue
        site = to_admin_side([A.site(u, v) for u, v in poly])
        if len(site) < 3:
            continue
        slab('Gallery', 'Terrazzo', site, 'gallery')
    paving.colliders(M)


def inside_deck(p, margin=0.0):
    for poly, _ in DECK:
        if lay.inside_poly(p, poly):
            if margin <= 0:
                return True
            # far enough from every edge of the polygon
            ok = True
            for a, b in zip(poly, poly[1:] + poly[:1]):
                ab = (b[0] - a[0], b[1] - a[1])
                L2 = ab[0] ** 2 + ab[1] ** 2
                t = max(0, min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1]) / max(L2, 1e-9)))
                if math.dist(p, (a[0] + ab[0] * t, a[1] + ab[1] * t)) < margin:
                    ok = False
                    break
            if ok:
                return True
    return False


def stair_arrival(p):
    """Where the stair meets the deck: no balustrade, no fascia."""
    r = math.dist(p, A.o)
    az = math.degrees(A.azimuth(p))
    return 35.4 < r < 40.6 and math.degrees(SA1) - 2.5 < az < math.degrees(SA1) + 1.5


def cross2(a, b):
    return a[0] * b[1] - a[1] * b[0]


def deck_boundary(polygons):
    """Get the actual union perimeter. Split at intersections and shared edge endpoints before testing exposure."""
    eps = 1e-6
    segments = []
    for poly in polygons:
        if lay.poly_area(poly) < 0:
            poly = poly[::-1]
        segments.extend((a, b) for a, b in zip(poly, poly[1:] + poly[:1]) if math.dist(a, b) > eps)
    result = {}
    for a, b in segments:
        ab = lay.sub(b, a)
        length = lay.length(ab)
        n = (ab[1] / length, -ab[0] / length)
        cuts = {0., 1.}
        for c, d in segments:
            cd, ac = lay.sub(d, c), lay.sub(c, a)
            det = cross2(ab, cd)
            if abs(det) > eps:
                t, u = cross2(ac, cd) / det, cross2(ac, ab) / det
                if -eps <= u <= 1 + eps and eps < t < 1 - eps:
                    cuts.add(t)
            elif abs(cross2(ac, ab)) < eps:
                for p in (c, d):
                    t = lay.dot(lay.sub(p, a), ab) / (length * length)
                    if eps < t < 1 - eps:
                        cuts.add(t)
        cuts = sorted(cuts)
        for t0, t1 in zip(cuts, cuts[1:]):
            p, q = lay.lerp(a, b, t0), lay.lerp(a, b, t1)
            if math.dist(p, q) < eps:
                continue
            outside = lay.add(lay.lerp(p, q, .5), lay.mul(n, .0002))
            if any(lay.inside_poly(outside, poly) for poly in polygons):
                continue
            key = tuple(round(x, 5) for x in (*p, *q))
            result.setdefault(key, (p, q, n))
    return list(result.values())


def exterior_edges():
    """Trim the outer deck boundary at the stair arrival, leaving the landing open."""
    out = []
    for a, b, n in deck_boundary([poly for poly, _ in DECK]):
        k = max(1, math.ceil(math.dist(a, b) / .5))
        run = None
        for i in range(k):
            p0, p1 = lay.lerp(a, b, i / k), lay.lerp(a, b, (i + 1) / k)
            m = lay.add(lay.lerp(p0, p1, .5), lay.mul(n, .2))
            if stair_arrival(m):
                if run is not None:
                    out.append((run, p0, n))
                run = None
            elif run is None:
                run = p0
        if run is not None:
            out.append((run, b, n))
    return out


def trim_runs(edges):
    """Join the short chords in each run of fascia or handrail. Leave hard corners,
    stair gaps and separate culling sections. The glass and its colliders stay pane by pane."""
    pending = list(edges)
    while pending:
        run = [pending.pop()]
        length = math.dist(*run[0][:2])
        for reverse in (False, True):
            while True:
                a, b, n = run[0 if reverse else -1]
                end = a if reverse else b
                nxt = next((i for i, (p, q, m) in enumerate(pending)
                            if math.dist(end, q if reverse else p) < 1e-5 and lay.dot(n, m) > .998), None)
                if nxt is None:
                    break
                extra = math.dist(*pending[nxt][:2])
                if length + extra > 14:
                    break
                length += extra
                run.insert(0 if reverse else len(run), pending.pop(nxt))
        yield run


def mitre(n, m):
    dot = lay.dot(n, m)
    return lay.mul(lay.add(n, m), 1 / (1 + dot)) if dot > -.95 else n


def joint_normals(edges):
    """Cross-sections shared by adjacent rails, including separate culling runs."""
    def key(p): return tuple(round(x, 5) for x in p)
    starts = {key(a): n for a, _, n in edges}
    ends = {key(b): n for _, b, n in edges}
    return {p: mitre(n, ends[p]) if p in ends else n for p, n in starts.items()} | {
        p: n for p, n in ends.items() if p not in starts}


def trim_rings(run, joints):
    """Cross-section frames along one run, with straight internal joins removed."""
    a, _, n = run[0]
    rings = [(a, joints[tuple(round(x, 5) for x in a)])]
    for p, _, m in run[1:]:
        dot = lay.dot(n, m)
        if dot < 1 - 1e-9:                        # a straight joint needs no extra loop
            rings.append((p, mitre(n, m)))
        n = m
    _, b, n = run[-1]
    rings.append((b, joints[tuple(round(x, 5) for x in b)]))
    return rings


def trim(s, run, section, joints):
    """Sweep to the same mitre planes at both ends of every run, without overlapping caps."""
    rings = trim_rings(run, joints)
    s.rings([[(*lay.add(p, lay.mul(out, w)), z) for w, z in section] for p, out in rings])


def edges(M):
    """Fascia (white steel band round the deck's edge), balustrade glass with a base shoe and steel cap."""
    G_TOP = Z + .86
    perimeter = exterior_edges()
    joints = joint_normals(perimeter)
    with M.piece('Balustrade', 'Glass', interior=True, smooth=None) as s:
        for run in trim_runs(perimeter):
            trim(s, run, [(-.07, Z + .06), (-.05, Z + .06), (-.05, G_TOP), (-.07, G_TOP)], joints)
            rings = trim_rings(run, joints)
            for a, b in zip(rings, rings[1:]):
                # Collision panes meet on the same mitre planes as the glass.
                M.collider_hull([(*lay.add(p, lay.mul(n, w)), z)
                                 for p, n in (a, b) for w in (-.16, .04) for z in (Z + .06, G_TOP)])
    with M.piece('Fascia', 'WhiteSteel', interior=True) as fascia, \
            M.piece('Handrails', 'Props', interior=True, cell='BrushedSteel') as rails:
        for run in trim_runs(perimeter):
            trim(fascia, run, [(0, Z + .03), (.1, Z + .03), (.1, UNDER - .05), (0, UNDER - .12)], joints)
            for z0, z1, w in ((Z, Z + .08, .07), (G_TOP - .01, G_TOP + .03, .06)):
                lo, hi = -.06 - w / 2, -.06 + w / 2
                trim(rails, run, [(lo, z0), (hi, z0), (hi, z1), (lo, z1)], joints)


def underside(M):
    """Oak slat ceiling under the floors, with downlights in a grid."""
    for poly, _ in DECK:
        with M.piece('Ceiling', 'OakSlats', interior=True) as s:
            s.prism_z(poly, UNDER - .06, UNDER)
    with M.prop('AdminDownlight', 'Props', structure='interior', cell='BrushedAluminium') as s:
        s.cyl_z((0, 0), .14, .01, .05, 6)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            s.cyl_z((0, 0), .1, 0, .01, 6)
    for i in range(-12, 14):
        for j in range(-12, 14):
            u, v = -6.0 - i * 3.0 + (1.5 if j % 2 else 0), j * 3.4
            p = A.site(u, v)
            if inside_deck(p, 1.2):
                M.place('AdminDownlight', (*p, UNDER - .11))


# -- ribs ---------------------------------------------------------------------------------------------------------------------------
def foot_grid():
    feet = []
    for u in (-4.6, -19.5, -33.0):
        for v in (-31.5, -22.5, -13.5, -4.5, 4.5, 13.5, 22.5, 31.5):
            if math.hypot(u, v) <= 34.0:
                feet.append((u, v))
    gal = [polar(38.75, az) for az in (44, 62, 80, 95)]
    return feet, [A.local(p) for p in gal]


def rib(s, F, m, top, w0=.46, d0=.62, taper=.62, n=10, p=2.1):
    """Half an arch from a foot at F to the midspan m, with a tapered chamfered box section."""
    hd = (m[0] - F[0], m[1] - F[1])
    dist = math.hypot(*hd)
    if dist < .1:
        return
    dh = (hd[0] / dist, hd[1] / dist)
    across = (-dh[1], dh[0], 0.0)
    H = top - F[2]
    pts = []
    for i in range(n + 1):
        t = i / n
        h = dist * t ** p
        pts.append((F[0] + dh[0] * h, F[1] + dh[1] * h, F[2] + H * t))
    loops = []
    for i, q in enumerate(pts):
        a, b = pts[max(i - 1, 0)], pts[min(i + 1, n)]
        tg = lay.norm(lay.sub(b, a))
        nrm = lay.norm(lay.cross(across, tg))                 # in the arch's plane, square to the rib
        k = 1 - (1 - taper) * (i / n)
        hw, hd_ = w0 / 2 * k, d0 / 2 * k
        c = min(hw, hd_) * .35
        prof = [(-hw + c, -hd_), (hw - c, -hd_), (hw, -hd_ + c), (hw, hd_ - c), (hw - c, hd_), (-hw + c, hd_), (-hw, hd_ - c), (-hw, -hd_ + c)]
        loops.append([lay.add(q, lay.add(lay.mul(across, x), lay.mul(nrm, y))) for x, y in prof])
    s.rings(loops)


def arch(s, a, b):
    """Both halves and the tie beam. A short span needs eight steps: max chord error
    for x(t) = halfspan * t**2.1 is at most halfspan * 2.1 * 1.1 / (8 * n**2)."""
    m = lay.lerp(a, b, .5)
    top = a[2] + Z - BEAM - F0
    n = 8 if math.dist(a, b) <= 10 else 10
    rib(s, a, m, top, n=n)
    rib(s, b, m, top, n=n)
    h = UNDER - (Z - BEAM)
    s.beam((*a[:2], top + h / 2), (*b[:2], top + h / 2), .36, h, up=(0, 0, 1))


def ribs(M):
    feet, gal = foot_grid()
    FEET.extend(feet + gal)
    pairs = []
    rows = {}
    for u, v in feet:
        rows.setdefault(u, []).append(v)
    for u, vs in rows.items():
        vs.sort()
        pairs += [((u, a), (u, b)) for a, b in zip(vs, vs[1:]) if b - a < 9.5]
    cols = {}
    for u, v in feet:
        cols.setdefault(v, []).append(u)
    for v, us in cols.items():
        us.sort()
        pairs += [((a, v), (b, v)) for a, b in zip(us, us[1:])]
    # One local mesh for each span in the rectangular grid. The irregular gallery stays in site metres.
    lengths = sorted({round(math.dist(f, g), 6) for f, g in pairs})
    spans = dict(zip(lengths, ('AdminArch', 'AdminArchRear', 'AdminArchLong'), strict=True))
    for length, name in spans.items():
        with M.prop(name, 'WhiteSteel', structure='interior', smooth=50) as s:
            arch(s, (-length / 2, 0, 0), (length / 2, 0, 0))
    for f, g in pairs:
        a, b = A.site(*f, F0), A.site(*g, F0)
        M.place(spans[round(math.dist(f, g), 6)], lay.lerp(a, b, .5), math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])))
    gallery = list(zip(gal, gal[1:] + [(-4.6, 31.5)]))
    with M.piece('GalleryRibs', 'WhiteSteel', interior=True, smooth=50) as s:
        for f, g in gallery:
            arch(s, A.site(*f, F0), A.site(*g, F0))
    pairs += gallery
    with M.prop('AdminArchFoot', 'WhiteSteel', structure='interior', smooth=50) as s:
        s.cyl_z((0, 0), .62, 0, .06, 8)
        s.cylinder((0, 0, .06), (0, 0, .9), .5, 8, r1=.36)
    for f in FEET:
        c = A.site(*f, F0)
        M.place('AdminArchFoot', c)
        M.collider_cylinder(c, (*c[:2], F0 + 2.4), .5)
    return pairs


# -- stair --------------------------------------------------------------------------------------------------------------------------
def thirds(segs):
    """Divide the stair into short runs that meet at endpoints."""
    h = max(1, len(segs) // 3)
    return [segs[:h], segs[h:2 * h], segs[2 * h:]]


def stair_path():
    half = (SA0 - SA1) / 2
    land = 4.0 / SR

    def arcpts(a0, a1, z0, z1, n):
        return [A.polar(SR, a0 + (a1 - a0) * i / n, z0 + (z1 - z0) * i / n) for i in range(n + 1)]
    p1 = arcpts(SA0, SA0 - (half - land / 2), F0, (F0 + Z) / 2, 8)
    p2 = arcpts(SA0 - (half + land / 2), SA1, (F0 + Z) / 2, Z, 8)
    return [A.polar(SR, SA0 + math.radians(3), F0)] + p1 + p2 + [A.polar(SR, SA1 - math.radians(1.5), Z)]


def oak_tread(tr, corners, z0, z1):
    """The two long edges are single oak boards. Keep their grain parallel to the nosing."""
    kit.materials.ensure_layers(tr.bm)
    bottom, top = tr.prism_z(corners, z0, z1)
    cuts = [(bottom[i], bottom[j], top[j], top[i]) for i, j in ((0, 1), (3, 2))]
    kit.oak_boards(tr, cuts, board=round(z1 / kit.STEP_RISE))


def stair(M):
    """Open oak treads on two white steel stringers, a steel landing half way on a post, frameless glass with a steel
    hand rail on both sides; one ramp collider per 3 m."""
    path = stair_path()
    rise_ = kit.STEP_RISE
    rails = ([], [])
    with M.piece('StairTreads', 'OakSlats', interior=True) as tr, M.piece('StairSteel', 'WhiteSteel', interior=True) as st:
        for a, b in zip(path, path[1:]):
            rise = b[2] - a[2]
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            side = (-d[1], d[0], 0)
            if abs(rise) < .01:
                # The atrium slab is the lower landing. At the other landings, the oak nosing
                # rides just above the adjoining tread and deck where the curved edges meet.
                if a[2] > F0:
                    corners = [(c[0] + side[0] * w, c[1] + side[1] * w) for c, w in ((a, -SW / 2), (b, -SW / 2), (b, SW / 2), (a, SW / 2))]
                    oak_tread(tr, corners, a[2] - .05, a[2] + .008)
                    st.prism_z(corners, a[2] - .3, a[2] - .05)
            else:
                n = max(1, round(abs(rise) / rise_))
                for i in range(n):
                    t0, t1 = i / n, (i + 1) / n
                    z = a[2] + rise * t1
                    c0, c1 = lay.lerp(a, b, t0 - .02), lay.lerp(a, b, t1)
                    corners = [(c[0] + side[0] * w, c[1] + side[1] * w) for c, w in ((c0, -SW / 2 + .05), (c1, -SW / 2 + .05), (c1, SW / 2 - .05), (c0, SW / 2 - .05))]
                    oak_tread(tr, corners, z - .05, z)
            for k, w in enumerate((-SW / 2, SW / 2)):
                p = (a[0] + side[0] * w, a[1] + side[1] * w, a[2])
                q = (b[0] + side[0] * w, b[1] + side[1] * w, b[2])
                rails[k].append((p, q))
        for side_rails in rails:
            for segs in thirds(side_rails[1:]):                     # the lower landing is supported by the slab
                pts = [segs[0][0]] + [q for _, q in segs]
                st.sweep(pts, [(-.05, -.42), (.05, -.42), (.05, .03), (-.05, .03)], (0, 0, 1))
        mid = path[len(path) // 2]
        st.cylinder((mid[0], mid[1], F0), (mid[0], mid[1], mid[2] - .3), .2, 10)
        M.collider_cylinder((mid[0], mid[1], F0), (mid[0], mid[1], mid[2] - .3), .2)
    with M.piece('StairGlass', 'Glass', interior=True, smooth=None) as gl, \
            M.piece('StairRails', 'Props', interior=True, cell='BrushedSteel') as hr:
        for k in range(2):
            segs = rails[k]
            for p, q in segs:
                if math.dist(p[:2], q[:2]) < .05:
                    continue
                d = lay.norm((q[0] - p[0], q[1] - p[1], 0))
                nn = (-d[1] * .01, d[0] * .01, 0)
                inset = lay.mul((-d[1], d[0], 0), .07 if k == 0 else -.07)
                p2, q2 = lay.add(p, inset), lay.add(q, inset)
                quad = [(p2[0], p2[1], p2[2] + .04), (q2[0], q2[1], q2[2] + .04), (q2[0], q2[1], q2[2] + .9), (p2[0], p2[1], p2[2] + .9)]
                gl.hull([lay.add(x, nn) for x in quad] + [lay.sub(x, nn) for x in quad])
                M.collider_hull([lay.add(x, lay.mul(nn, 8)) for x in quad] + [lay.sub(x, lay.mul(nn, 8)) for x in quad])
            for part in thirds(segs):
                top = []
                for p, q in part:
                    d = lay.norm((q[0] - p[0], q[1] - p[1], 0))
                    inset = lay.mul((-d[1], d[0], 0), .07 if k == 0 else -.07)
                    if not top:
                        top.append(lay.add(lay.add(p, inset), (0, 0, .93)))
                    top.append(lay.add(lay.add(q, inset), (0, 0, .93)))
                hr.tube_path(top, .028, n=6)
    from pavement import Pavement
    deck_paving = Pavement()
    for poly, _ in DECK:
        for i, j, k in lay.triangulate(poly):
            deck_paving.reserve([poly[i], poly[j], poly[k]])
    for a, b in zip(path, path[1:]):
        if abs(a[2] - b[2]) < .01 and abs(a[2] - F0) < .01:
            continue  # the atrium floor already supplies this landing's collision
        if abs(a[2] - b[2]) < .01 and abs(a[2] - Z) < .01:
            d = lay.norm(lay.sub(b[:2], a[:2]))
            side = (-d[1] * SW / 2, d[0] * SW / 2)
            outline = [lay.sub(a[:2], side), lay.add(a[:2], side), lay.add(b[:2], side), lay.sub(b[:2], side)]
            for part in deck_paving.claim(outline, Z - .4, Z):
                M.collider_hull([(x, y, z) for x, y in part for z in (Z - .4, Z)])
            continue
        n = max(1, math.ceil(math.dist(a[:2], b[:2]) / 3.0))
        for i in range(n):
            M.ramp(lay.lerp(a, b, i / n), lay.lerp(a, b, (i + 1) / n), SW)
    return path


def build(M):
    floors(M)
    edges(M)
    underside(M)
    pairs = ribs(M)
    path = stair(M)
    return pairs, path
