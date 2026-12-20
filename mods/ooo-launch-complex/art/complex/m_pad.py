"""Module pad: launch pad LC-1.

A concrete disc 8 m high with grass banks, entered from the west by the platform bay (the platform rolls in on its rails
and stops astride a steel wedge deflector) and from the south by the cart ramp. The flame trench runs east from the
bay between firebrick walls, out through the banks onto an apron. North of the bay the fixed service tower with three
swing arms held clear of the craft; around it the deluge water tower, four lightning towers with their catenary wires,
the propellant farm with its pipe rack, floodlight masts, cameras, a bunker and the big sign.

Machinery, steel and the deflector are in the pad's own atlas (`Pad`, cells in pad_util.SURF); concrete, firebrick,
asphalt, grating and lawn tile in metres; stains, scorch, soot and paint lie over them in `PadDecals` (blended).
Sizes from layout.json (pad, platform, rail, vab.craftMaxWidth). Photographs: art/reference/complex/launch-pad/."""
import contextlib
import math

import kit
import pad_util as U
from kit import Module, layout as lay, L
from pad_util import surf, decal_quad, railing

M = Module('pad')
P = L['pad']
TOP, R, RB, T0 = P['topZ'], P['radius'], P['bermRadius'], lay.TERRAIN
bay, tr = P['bay'], P['trench']
BW, TW = bay['width'] / 2, tr['width'] / 2
BE, TE = bay['east'], tr['east']
PL = L['platform']
HALF, G = L['rail']['trackSpacing'] / 2, L['rail']['gauge'] / 2
SLAB = L['rail']['topZ'] - .17                       # top of the railway's slab in the bay
CRAFT = L['vab']['craftMaxWidth'] / 2                 # the craft's room: a cylinder of this radius over the pad
NEAR, MID, FAR = 220.0, 650.0, None                   # draw distances of small, middle and landmark things
RNG = M.rng
X_DISC = math.sqrt(R ** 2 - BW ** 2)                  # where the bay walls leave the disc (x = -X_DISC)
X_TR = math.sqrt(R ** 2 - (TW + .8) ** 2)             # where the trench walls leave it (east)


def berm_z(r):
    return TOP - (TOP - T0) * (min(RB, max(R, r)) - R) / (RB - R)


def ground_z(x, y):
    """Top of the disc, the banks or the terrain under (x, y), outside the cuts."""
    r = math.hypot(x, y)
    return TOP if r <= R else (berm_z(r) if r <= RB else T0)


@contextlib.contextmanager
def apiece(name, default, **kw):
    """A piece in the pad atlas; faces made without an inner surf() take `default`."""
    with M.piece(name, 'Pad', **kw) as s, surf(s, default):
        yield s


def disc(r, step=4.0):
    return [(r * math.cos(math.radians(a)), r * math.sin(math.radians(a))) for a in range(0, 360, int(step))]


def clip(poly, hp):
    for n, d in hp:                                    # keep n.p >= -d  ->  (-n).p <= d
        poly = lay.clip_halfplane(poly, (-n[0], -n[1]), d)
        if len(poly) < 3:
            return []
    return poly


# =====================================================================================================================
# Deck: north and south of the bay, and the two strips east of it either side of the trench.
REGIONS = [[((0, 1), -BW)], [((0, -1), -BW)],
           [((1, 0), -BE), ((0, -1), -TW), ((0, 1), BW)], [((1, 0), -BE), ((0, 1), -TW), ((0, -1), BW)]]
RAMP = P['ramp']
RX, RW = RAMP['x'], RAMP['width']
RAMP_LEFT, RAMP_RIGHT = RX - RW / 2, RX + RW / 2
LANDING_END = lay.pad_ramp_landing_end()

deck_polys = []
for k, hp in enumerate(REGIONS):
    poly = clip(disc(R), hp)
    deck_polys.append(poly)
    if k == 1:
        # The south deck meets the level asphalt landing on a straight seam. Partition its
        # original polygon into convex pieces to leave a real opening in both mesh and collider.
        # The original outline still locates the outer kerb and railing.
        south = ((0, -1), LANDING_END)
        M.slab('Deck1_', clip(poly, [((0, 1), -LANDING_END)]), TOP, TOP - T0, 'PadConcrete', tile=48, interior=False)
        M.slab('Deck1Left_', clip(poly, [south, ((-1, 0), RAMP_LEFT)]), TOP, TOP - T0, 'PadConcrete', tile=48, interior=False)
        M.slab('Deck1Right_', clip(poly, [south, ((1, 0), -RAMP_RIGHT)]), TOP, TOP - T0, 'PadConcrete', tile=48, interior=False)
    else:
        M.slab(f'Deck{k}_', poly, TOP, TOP - T0, 'PadConcrete', tile=48, interior=False)


def on_arc(p):
    return abs(math.hypot(*p) - R) < .05


def arc_runs():
    """Runs of the disc's edge that are open to the banks (no bay, no trench, no ramp): lists of plan points."""
    runs = []
    for poly in deck_polys:
        n = len(poly)
        edges = [(poly[i], poly[(i + 1) % n]) for i in range(n)]
        arc = [on_arc(a) and on_arc(b) and math.dist(a, b) < 4.0 for a, b in edges]
        k = arc.index(False)
        cur = []
        for j in range(1, n + 1):
            i = (k + j) % n
            if arc[i]:
                if not cur:
                    cur = [edges[i][0]]
                cur.append(edges[i][1])
            elif cur:
                runs.append(cur)
                cur = []
        if cur:
            runs.append(cur)
    x0, x1 = RX - RW / 2 - .4, RX + RW / 2 + .4
    inside = lambda p: p[1] < 0 and x0 < p[0] < x1
    out = []
    for run in runs:
        cur = [] if inside(run[0]) else [run[0]]
        for a, b in zip(run, run[1:]):
            ia, ib = inside(a), inside(b)
            if ia == ib:
                if not ia:
                    cur.append(b)
                continue
            ts = [(xx - a[0]) / (b[0] - a[0]) for xx in (x0, x1) if b[0] != a[0]]
            t = next(t for t in ts if 0 <= t <= 1)
            c = U.lerp(a, b, t)
            if ib:
                cur.append(c)
                out.append(cur)
                cur = []
            else:
                cur = [c, b]
        if len(cur) > 1:
            out.append(cur)
    return out


RUNS = arc_runs()

# Edge kerb and railings round the disc, a kerb along the bay and the trench too.
with M.piece('Kerb', 'CastConcrete', distance=MID) as s:
    for run in RUNS:
        for a, b in zip(run, run[1:]):
            ia, ib = [(x * (R - .45) / R, y * (R - .45) / R) for x, y in (a, b)]
            s.prism_z([a, b, ib, ia][::-1] if lay.poly_area([a, b, ib, ia]) < 0 else [a, b, ib, ia], TOP - .3, TOP + .16)
for run in RUNS:
    for a, b in zip(run, run[1:]):
        c = ((a[0] + b[0]) / 2 * (R - .22) / R, (a[1] + b[1]) / 2 * (R - .22) / R)
        M.collider_box((c[0], c[1], TOP + .6), (math.dist(a, b), .2, 1.2), yaw=math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])))

with apiece('Railings', 'Galvanised', distance=MID) as s:
    for run in RUNS:
        railing(s, [(x * (R - .22) / R, y * (R - .22) / R, TOP + .16) for x, y in run], post=3.2)
    # along the open bay west of the platform's stop, and along the trench
    for sg in (-1, 1):
        pts = [(-X_DISC + .3, sg * (BW + .25), TOP), (-PL['length'] / 2 - .9, sg * (BW + .25), TOP)]
        railing(s, pts, post=2.6)
        M.collider_box(((pts[0][0] + pts[1][0]) / 2, sg * (BW + .25), TOP + .55), (pts[1][0] - pts[0][0], .12, 1.1))
        pts = [(BE + 1.2, sg * (TW + .3), TOP), (X_TR - .3, sg * (TW + .3), TOP)]
        railing(s, pts, post=2.6)
        M.collider_box(((pts[0][0] + pts[1][0]) / 2, sg * (TW + .3), TOP + .55), (pts[1][0] - pts[0][0], .12, 1.1))
        # short returns where the bay meets the trench, kept off the platform's end
        railing(s, [(BE + 1.2, sg * (TW + .3), TOP), (BE + 1.2, sg * (BW - 1.0), TOP)], post=2.5)

# =====================================================================================================================
# Grass banks from the disc's edge down to the terrain, open over the bay, trench and cart ramp.
# The south bank never extends beneath the asphalt causeway's support solid.
allowed = [[((0, 1), -BW - .6)],
           [((0, -1), -BW - .6), ((-1, 0), RAMP_LEFT)],
           [((0, -1), -BW - .6), ((1, 0), -RAMP_RIGHT)],
           [((1, 0), 0), ((0, -1), -TW - .8), ((0, 1), BW)],
           [((1, 0), 0), ((0, 1), -TW - .8), ((0, -1), BW)]]
step = 6
with M.piece('Banks', 'Lawn') as s:
    for a in range(0, 360, step):
        a0, a1 = math.radians(a), math.radians(a + step)
        cell = [(R * math.cos(a0), R * math.sin(a0)), (RB * math.cos(a0), RB * math.sin(a0)),
                (RB * math.cos(a1), RB * math.sin(a1)), (R * math.cos(a1), R * math.sin(a1))]
        for hp in allowed:
            poly = clip(cell, hp)
            if len(poly) < 3 or abs(lay.poly_area(poly)) < .05:
                continue
            top = [(x, y, berm_z(math.hypot(x, y))) for x, y in poly]
            bot = [(x, y, T0 - .3) for x, y in poly]
            s.rings([bot, top])
            M.collider_hull(top + bot)

# =====================================================================================================================
# Walls: the bay's through the banks (west), the trench's through the banks to its open end (east), wing walls and
# the apron. Their tops follow the banks down, as at LC-39B.
xw = -math.sqrt(RB ** 2 - BW ** 2)
SEG = 8
with M.piece('Walls', 'CastConcrete', distance=MID) as s:
    for sgn in (-1, 1):
        for i in range(SEG):
            xa, xb = xw + (-X_DISC - xw) * i / SEG, xw + (-X_DISC - xw) * (i + 1) / SEG
            za, zb = berm_z(math.hypot(xa, BW)) + .35, berm_z(math.hypot(xb, BW)) + .35
            y0, y1 = sorted((sgn * BW, sgn * (BW + .6)))
            pts = [(x, y, z) for x, zt in ((xa, za), (xb, zb)) for y in (y0, y1) for z in (T0 - .3, zt)]
            s.hull(pts)
            M.collider_hull(pts)
        # trench: inside the disc the deck's own cut is the wall; from its edge out to the open end
        y0, y1 = sorted((sgn * TW, sgn * (TW + .8)))
        for i in range(SEG):
            xa, xb = X_TR - .5 + (TE - X_TR + .5) * i / SEG, X_TR - .5 + (TE - X_TR + .5) * (i + 1) / SEG
            za = max(1.2, berm_z(math.hypot(xa, TW + .8)) + .45) if i else TOP
            zb = max(1.2, berm_z(math.hypot(xb, TW + .8)) + .45)
            pts = [(x, y, z) for x, zt in ((xa, za), (xb, zb)) for y in (y0, y1) for z in (T0 - .3, zt)]
            s.hull(pts)
            M.collider_hull(pts)
        # wing walls flaring out round the apron
        a, b = (TE, sgn * (TW + .4)), (TE + 14, sgn * (TW + 7))
        d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
        nrm = (-d[1] * .4 * sgn, d[0] * .4 * sgn)
        pts = [(x + nx, y + ny, z) for (x, y), zt in ((a, 1.2), (b, .45)) for nx, ny in ((0, 0), nrm) for z in (T0 - .3, zt)]
        s.hull(pts)
        M.collider_hull(pts)
    # wall coping where the trench walls meet the deck's edge
APRON = [(TE - .2, -TW), (TE + 14, -TW - 6.6), (TE + 14, TW + 6.6), (TE - .2, TW)]
with M.piece('Apron', 'CastConcrete', distance=MID) as s:
    s.prism_z(APRON, T0 - .3, 0.0)
M.collider_hull([(x, y, z) for x, y in APRON for z in (T0 - .3, 0.0)])

# Formwork panels on the bay walls (2.44 x 1.25 m lifts, each standing a little proud), on the deck's cut and on the
# walls through the banks.
with M.piece('Formwork', 'CastConcrete', distance=MID) as s:
    for sgn in (-1, 1):
        x = xw + .3
        while x < BE - .3:
            w = min(2.44, BE - .3 - x)
            for row in range(7):
                z0 = SLAB + .02 + row * 1.25
                top_a = TOP - .05 if x >= -X_DISC else berm_z(math.hypot(x, BW)) + .3
                top_b = TOP - .05 if x + w >= -X_DISC else berm_z(math.hypot(x + w, BW)) + .3
                if z0 > min(top_a, top_b) - .3:
                    continue
                za, zb = min(z0 + 1.235, top_a), min(z0 + 1.235, top_b)
                proud = RNG.uniform(.012, .03)
                y0, y1 = sorted((sgn * BW, sgn * (BW - proud)))
                s.hull([(xx, y, z) for xx, zt in ((x + .008, za), (x + w - .008, zb)) for y in (y0, y1) for z in (z0, zt)])
            x += w

# =====================================================================================================================
# Flame trench: firebrick floor and lining from the bay's end to the open east end.
with M.piece('Trench', 'Firebrick', distance=MID) as s:
    s.box((BE - .5, -TW, T0 - .3), (TE, TW, 0.0))
    s.box((BE - .5, -TW, 0.0), (L['rail']['endX'] + .4, TW, SLAB + .03))        # sill over the end of the rail slab
    for sgn in (-1, 1):
        y0, y1 = sorted((sgn * TW, sgn * (TW - .22)))
        for i in range(SEG + 1):
            xa = BE if i == 0 else X_TR - .5 + (TE - X_TR + .5) * (i - 1) / SEG
            xb = X_TR - .5 if i == 0 else X_TR - .5 + (TE - X_TR + .5) * i / SEG
            za = TOP - .05 if i <= 1 else max(1.2, berm_z(math.hypot(xa, TW + .8)) + .45) - .05
            zb = TOP - .05 if i == 0 else max(1.2, berm_z(math.hypot(xb, TW + .8)) + .45) - .05
            s.hull([(x, y, z) for x, zt in ((xa, za), (xb, zb)) for y in (y0, y1) for z in (0.0, zt)])
M.collider_box(((BE + TE) / 2, 0, -.2), (TE - BE, 2 * TW, .4))

# Water: a manifold along each trench wall with nozzles every 3 m, fed from the deluge line at the open end.
with apiece('TrenchPipes', 'GreyPaint', distance=MID) as s:
    for sgn in (-1, 1):
        yp = sgn * (TW - .55)
        s.tube_path([(BE + .5, yp, 2.4), (TE + 2.5, yp, 2.4)], .28, n=10)
        for x in [BE + 2 + 3 * k for k in range(int((TE - BE - 3) / 3))]:
            with surf(s, 'Soot'):
                s.cylinder((x, yp, 2.4), (x, yp - sgn * .55, 2.9), .12, 8)
                s.cylinder((x, yp - sgn * .55, 2.9), (x, yp - sgn * .7, 2.95), .17, 8)
            s.box((x - .1, sgn * (TW - .22), 1.9), (x + .1, yp, 2.1))
        for x in [BE + 4 + 6 * k for k in range(int((TE - BE - 6) / 6))]:
            s.box((x - .08, sgn * (TW - .22) - .01, 2.1), (x + .08, yp - sgn * .3, 2.22))
    # each manifold turns down into the apron at the open end, where the buried header joins them
    for sgn in (-1, 1):
        yp = sgn * (TW - .55)
        s.tube_path([(TE + 2.5, yp, 2.4), (TE + 3.3, yp, 2.0), (TE + 3.3, yp, -.3)], .28, n=10)
        with surf(s, 'Concrete'):
            s.box((TE + 2.5, yp - .6, 0.0), (TE + 4.1, yp + .6, .35))

# =====================================================================================================================
# Deflector: a steel wedge between the tracks under the flame hole, its face of shingled plates turning the flame east.
XA, ZA = -5.5, PL['undersideZ'] - .3               # its crest: just under the platform's deck
XT, ZF = 6.0, SLAB + .35                            # where the curve meets the run-out
RC = ((XT - XA) ** 2 + (ZA - ZF) ** 2) / (2 * (ZA - ZF))
WD = min(TW - .2, HALF - G - .45 - 1.4 + .55)      # half width: clear of the bogies (track +- 1.4 m)
WD = min(WD, 5.0)


def face(x):
    if x >= XT:
        return ZF
    return ZF + RC - math.sqrt(max(0.0, RC ** 2 - (x - XT) ** 2))


def face_pts(n=40):
    """(x, z, tangent angle) along the face from the crest to the trench, by arc length."""
    xs = [XA + (XT - XA) * (1 - math.cos(math.pi / 2 * i / n)) for i in range(n + 1)] + [XT + (BE - XT) * i / 6 for i in range(1, 7)]
    return [(x, face(x)) for x in xs]


FP = face_pts()
ARC = [0.0]
for a, b in zip(FP, FP[1:]):
    ARC.append(ARC[-1] + math.dist(a, b))


def along(sv):
    """Point (x, z) and unit tangent (tx, tz) at arc length sv down the face; its normal out of the face is (-tz, tx)."""
    for i in range(len(ARC) - 1):
        if ARC[i + 1] >= sv or i == len(ARC) - 2:
            t = (sv - ARC[i]) / max(ARC[i + 1] - ARC[i], 1e-9)
            a, b = FP[i], FP[i + 1]
            d = math.dist(a, b)
            return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t), ((b[0] - a[0]) / d, (b[1] - a[1]) / d)


with apiece('Deflector', 'DarkSteel', distance=MID) as s:
    # body: slices from the face down to the slab, and its back
    for a, b in zip(FP, FP[1:]):
        s.hull([(x, y, z) for x, zt in (a, b) for y in (-WD, WD) for z in (SLAB, zt - .06)])
    s.box((XA - .6, -WD, SLAB), (XA + .02, WD, ZA - .06))
    # cheeks: side plates standing proud of the face, stepped like the real one
    for sgn in (-1, 1):
        y0, y1 = sorted((sgn * WD, sgn * (WD + .16)))
        with surf(s, 'Soot'):
            for a, b in zip(FP, FP[1:]):
                s.hull([(x, y, z) for x, zt in (a, b) for y in (y0, y1) for z in (SLAB, zt + .32)])
    # plates: rows down the face, eight across, each a shingle whose lower edge stands out over the next row
    S_END = ARC[-1]
    rows = int(S_END / 1.02)
    cols = 8
    for r_ in range(rows):
        s0, s1 = r_ * S_END / rows, (r_ + 1) * S_END / rows
        (x0, z0), (tx0, tz0) = along(s0)
        (x1, z1), (tx, tz) = along(min(S_END, s1 + .1))
        nx0, nz0, nx1, nz1 = -tz0, tx0, -tz, tx
        xm = (x0 + x1) / 2
        for c in range(cols):
            ya, yb = -WD + 2 * WD * c / cols + .015, -WD + 2 * WD * (c + 1) / cols - .015
            hot = -2.5 < xm < 4.5 and abs((ya + yb) / 2) < WD * .8
            k = RNG.randrange(16, 24) if hot and RNG.random() < .75 else (RNG.randrange(8, 16) if xm < 7 else RNG.randrange(0, 12))
            with surf(s, 'Plate', variant=k, along=(0, 1, 0)):
                pts = []
                for (x, z, nx, nz, lo, hi) in ((x0, z0, nx0, nz0, 0.0, .07), (x1, z1, nx1, nz1, .05, .13)):
                    for y in (ya, yb):
                        pts += [(x + nx * lo, y, z + nz * lo), (x + nx * hi, y, z + nz * hi)]
                s.hull(pts)
            # cleats under the lower edge of each plate
            if r_ < rows - 1:
                for yc in (ya + .3, yb - .3):
                    q = (x1 + nx1 * .13, z1 + nz1 * .13)
                    s.obox((q[0] + tx * .06, yc, q[1] + tz * .06), (tx * .1, 0, tz * .1), (0, .1, 0), (nx1 * .05, 0, nz1 * .05))
    # the crest: a header pipe across the top and its row of nozzles
    with surf(s, 'Soot'):
        s.cylinder((XA - .35, -WD - .1, ZA - .35), (XA - .35, WD + .1, ZA - .35), .22, 10)
        for i in range(10):
            y = -WD + (i + .5) * 2 * WD / 10
            s.cylinder((XA - .35, y, ZA - .2), (XA - .1, y, ZA + .1), .13, 8)
            s.cylinder((XA - .1, y, ZA + .1), (XA, y, ZA + .18), .2, 8)
    # feet on the slab at the toe
    for y in (-WD + .4, 0.0, WD - .4):
        s.box((BE - .6, y - .3, 0.0), (BE - .1, y + .3, ZF + .05))
for i0, i1 in ((0, 10), (10, 22), (22, 34), (34, len(FP) - 1)):
    seg = FP[i0:i1 + 1]
    M.collider_hull([(x, y, z) for x, zt in seg for y in (-WD, WD) for z in (SLAB, zt)] + ([(XA - .6, y, z) for y in (-WD, WD) for z in (SLAB, ZA)] if i0 == 0 else []))

# =====================================================================================================================
# The platform's stop: gap plates over the 0.3 m gap, guide rails and locating sockets on the bay walls, pedestals,
# service boxes with their hoses, ladders and lamps.
HL, HW = PL['length'] / 2, PL['width'] / 2
with apiece('Bay', 'DarkSteel', distance=MID) as s:
    for sgn in (-1, 1):
        x = -HL
        while x < HL - .01:
            x1 = min(HL, x + 2.0)
            with surf(s, 'Chequer'):
                y0, y1 = sorted((sgn * (HW + .02), sgn * BW))
                s.box((x + .02, y0, TOP - .045), (x1 - .02, y1, TOP - .015))
            for xh in (x + .4, x1 - .4):                                     # hinges on the deck's edge
                s.cylinder((xh - .18, sgn * (BW + .07), TOP + .03), (xh + .18, sgn * (BW + .07), TOP + .03), .04, 6)
            x = x1
        y = TW
        while y < BW - .01:                                                  # the bay's east end
            y1 = min(BW, y + 2.0)
            with surf(s, 'Chequer'):
                ya, yb = sorted((sgn * (y + .02), sgn * (y1 - .02)))
                s.box((HL + .02, ya, TOP - .045), (BE, yb, TOP - .015))
            y = y1
        # guide rails on brackets along both walls, and locating sockets where the bogies stop
        yg0, yg1 = sorted((sgn * (BW - .17), sgn * BW))
        s.box((-X_DISC + 1, yg0, PL['undersideZ'] - .7), (BE - .4, yg1, PL['undersideZ'] - .5))
        for x in [-X_DISC + 2 + 3 * k for k in range(int((BE + X_DISC - 3) / 3))]:
            s.box((x - .1, yg0, PL['undersideZ'] - 1.0), (x + .1, yg1, PL['undersideZ'] - .7))
        for bx in PL['bogieX']:
            with surf(s, 'YellowPaint'):
                ys = sorted((sgn * (BW - .26), sgn * BW))
                s.box((bx - .9, ys[0], PL['undersideZ'] - 1.6), (bx - .25, ys[1], PL['undersideZ'] - .75))
                s.box((bx + .25, ys[0], PL['undersideZ'] - 1.6), (bx + .9, ys[1], PL['undersideZ'] - .75))
            ys = sorted((sgn * (BW - .1), sgn * BW))
            s.box((bx - .25, ys[0], PL['undersideZ'] - 1.6), (bx + .25, ys[1], PL['undersideZ'] - 1.2))
        # ladders down the bay walls west of the stop, and lamps
        for x in (-40.0, -24.0):
            U.ladder(s, (x, sgn * BW, SLAB), (x, sgn * BW, TOP), (0, -sgn), rung=.36)
        for x in (-38.0, -26.0, -15.0):
            with surf(s, 'GreyPaint'):
                ys = sorted((sgn * (BW - .2), sgn * BW))
                s.box((x - .35, ys[0], 4.6), (x + .35, ys[1], 5.0))
            with surf(s, 'Lamp'):
                ys = sorted((sgn * (BW - .21), sgn * (BW - .19)))
                s.box((x - .3, ys[0], 4.63), (x + .3, ys[1], 4.97))
    # pedestals the platform rests on west of the flame hole
    for y in (-3.4, 3.4):
        with surf(s, 'YellowPaint'):
            s.box((-HL + 1.0, y - .6, SLAB), (-HL + 2.2, y + .6, PL['undersideZ'] - .06))
        s.box((-HL + .8, y - .8, SLAB), (-HL + 2.4, y + .8, SLAB + .3))
for y in (-3.4, 3.4):
    M.collider_box((-HL + 1.6, y, (SLAB + PL['undersideZ']) / 2), (1.6, 1.6, PL['undersideZ'] - .06 - SLAB))
for x in (-38.0, -15.0):
    M.light('point', (x, 0, 4.4), range=16, intensity=260, color=(1, .86, .66), when='night')

# Service boxes on the deck beside the platform's north edge: umbilical connections and their hoses down to it.
with apiece('Service', 'GreyPaint', distance=NEAR) as s:
    for k, x in enumerate((-7.0, -1.0, 5.0)):
        y0 = BW + 1.6
        s.box((x - .8, y0, TOP), (x + .8, y0 + 1.1, TOP + 1.25))
        with surf(s, 'YellowPaint'):
            s.box((x - .85, y0 - .05, TOP + 1.25), (x + .85, y0 + 1.15, TOP + 1.33))
        with surf(s, 'Louvre'):
            s.box((x - .6, y0 - .02, TOP + .3), (x + .6, y0, TOP + 1.05))
        with surf(s, 'Rubber' if k != 1 else 'Frost'):
            for dx in (-.4, .1, .5):
                pts = [(x + dx, y0 + .05, TOP + .5), (x + dx, y0 - .4, TOP + .35), (x + dx * 1.2, y0 - 1.0, TOP + .12),
                       (x + dx * 1.4, BW + .25, TOP + .05)]
                s.tube_path(pts, .06 + .02 * (dx > 0), n=6)
        with surf(s, 'Stainless'):
            s.box((x - .5, BW + .2, TOP), (x + .5, BW + .5, TOP + .12))
    with surf(s, 'GreyPaint'):                                     # electrical cabinet
        s.box((9.0, BW + 1.6, TOP), (10.4, BW + 2.3, TOP + 1.6))
    with surf(s, 'Hazard'):
        s.box((8.95, BW + 1.55, TOP + 1.6), (10.45, BW + 2.35, TOP + 1.66))
for x in (-7.0, -1.0, 5.0):
    M.collider_box((x, BW + 2.15, TOP + .65), (1.7, 1.2, 1.3))
M.collider_box((9.7, BW + 1.95, TOP + .8), (1.4, .7, 1.6))

# =====================================================================================================================
# Rainbirds: four water towers round the stop that flood the deck at ignition, numbered.
RAINBIRDS = [(-16.5, 16.5, 1), (16.5, 16.5, 2), (16.5, -16.5, 3), (-16.5, -16.5, 4)]
with M.prop('PadRainbird', 'Pad', distance=MID, structure='exterior') as s, surf(s, 'WhitePaint'):
    with surf(s, 'Concrete'):
        s.box((-1.1, -1.1, TOP), (1.1, 1.1, TOP + .35))
    s.cylinder((0, 0, TOP + .35), (0, 0, TOP + 6.3), .55, 12)
    s.cylinder((0, 0, TOP + .35), (0, 0, TOP + .9), .75, 12)
    with surf(s, 'GreyPaint'):
        s.lathe([(0, 0), (.55, 0), (.9, .5), (.95, .9), (.5, 1.1), (0, 1.12)], (0, 0, TOP + 6.3), (0, 0, 1), n=12)
        s.box((-1.6, -1.6, TOP + 5.3), (1.6, 1.6, TOP + 5.42))
        for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            s.beam((dx * 1.4, dy * 1.4, TOP + 5.3), (dx * .5, dy * .5, TOP + 4.0), .1, .1)
    with surf(s, 'Galvanised'):
        ring = [(-1.55, -1.55, TOP + 5.42), (1.55, -1.55, TOP + 5.42), (1.55, 1.55, TOP + 5.42),
                (-1.55, 1.55, TOP + 5.42), (-1.55, -1.0, TOP + 5.42)]
        railing(s, ring, h=1.0, post=1.6)
        U.ladder(s, (0, -.55, TOP + .35), (0, -.55, TOP + 5.42), (0, -1), width=.42, rung=.36)
for x, y, num in RAINBIRDS:
    M.place('PadRainbird', (x, y, 0))
    M.collider_cylinder((x, y, TOP), (x, y, TOP + 7.4), .8)
with M.piece('RainbirdDecks', 'Grating', distance=MID) as s:
    for x, y, num in RAINBIRDS:
        s.box((x - 1.58, y - 1.58, TOP + 5.42), (x + 1.58, y + 1.58, TOP + 5.47))

# =====================================================================================================================
# Cable trenches with chequer covers, drains, tie-down rings and the embedded rails of a mobile crane.
TOWER = P['serviceTower']
TCX, TCY = TOWER['centre']
with apiece('DeckGear', 'Chequer', distance=NEAR) as s:
    runs = [((TCX - 3.0, TCY - 5.6), (TCX - 3.0, BW + 1.2)), ((TCX + 5.6, TCY - 1.5), (38.0, TCY - 1.5)),
            ((TCX - 5.6, TCY - 1.5), (-40.0, TCY - 1.5)), ((-12.0, R - 1.5), (-12.0, TCY + 5.6))]
    for a, b in runs:
        L_ = math.dist(a, b)
        d = ((b[0] - a[0]) / L_, (b[1] - a[1]) / L_)
        n = int(L_ / 1.0)
        for i in range(n):
            c = (a[0] + d[0] * (i + .5) * L_ / n, a[1] + d[1] * (i + .5) * L_ / n)
            s.obox((c[0], c[1], TOP + .012), (d[0] * (L_ / n / 2 - .012), d[1] * (L_ / n / 2 - .012), 0),
                   (-d[1] * .42, d[0] * .42, 0), (0, 0, .018))
        with surf(s, 'DarkSteel'):
            for sg in (-1, 1):
                p0 = (a[0] - d[1] * .47 * sg, a[1] + d[0] * .47 * sg, TOP + .01)
                p1 = (b[0] - d[1] * .47 * sg, b[1] + d[0] * .47 * sg, TOP + .01)
                s.beam(p0, p1, .06, .025, up=(0, 0, 1))
    with surf(s, 'DarkSteel'):
        drains = [(-30, 30), (-20, -26), (24, 30), (30, -22), (-36, -12.8), (-28, 12.8), (14.5, 9.5), (14.5, -9.5),
                  (38, 8), (38, -8), (-6, -40), (20, -40), (0, 40)]
        for x, y in drains:
            s.box((x - .45, y - .25, TOP - .01), (x + .45, y + .25, TOP + .015))
        for x, y in ((-HL - 2.5, BW + 1.1), (-HL - 2.5, -BW - 1.1), (HL + 1.5, BW + 1.1), (HL + 1.5, -BW - 1.1),
                     (-2, -BW - 1.4), (-2, BW + 1.0)):
            s.box((x - .3, y - .3, TOP - .01), (x + .3, y + .3, TOP + .02))
            s.revolve([(.11, 0), (.16, 0), (.16, .035), (.11, .035)], (x, y, TOP + .02), (0, 0, 1), n=10)
with M.piece('DeckRails', 'RailSteel', distance=MID) as s:
    for rr in (30.0 - .8, 30.0 + .8):
        a0, a1 = math.radians(214), math.radians(326)
        pts = [(rr * math.cos(a0 + (a1 - a0) * i / 40), rr * math.sin(a0 + (a1 - a0) * i / 40), TOP - .1) for i in range(41)]
        s.sweep(pts, [(-.04, 0), (.04, 0), (.04, .108), (-.04, .108)], (0, 0, 1))

# =====================================================================================================================
# Cameras in blast boxes, loudspeakers, a windsock.
with apiece('Cameras', 'GreyPaint', distance=NEAR) as s:
    cams = [(44.0, 10), (44.0, 62), (44.0, 118), (44.0, 162), (44.0, 198), (44.0, 248), (44.0, 300), (42.0, 340)]
    for r_, az in cams:
        a = math.radians(az)
        x, y = r_ * math.cos(a), r_ * math.sin(a)
        f = (-math.cos(a), -math.sin(a))
        side = (-f[1], f[0])
        with surf(s, 'Concrete'):
            s.box((x - .3, y - .3, TOP), (x + .3, y + .3, TOP + .15))
        with surf(s, 'DarkSteel'):
            s.box((x - .07, y - .07, TOP + .15), (x + .07, y + .07, TOP + .9))
        c = (x, y, TOP + 1.18)
        s.obox(c, (f[0] * .45, f[1] * .45, 0), (side[0] * .32, side[1] * .32, 0), (0, 0, .28))
        s.obox((c[0] + f[0] * .2, c[1] + f[1] * .2, c[2] + .32), (f[0] * .6, f[1] * .6, 0), (side[0] * .36, side[1] * .36, 0), (0, 0, .04))
        with surf(s, 'Glass'):
            g = (c[0] + f[0] * .455, c[1] + f[1] * .455, c[2] + .02)
            s.obox(g, (f[0] * .01, f[1] * .01, 0), (side[0] * .22, side[1] * .22, 0), (0, 0, .14))
        M.collider_box((x, y, TOP + .73), (.9, .9, 1.46), yaw=az)
    # cameras looking into the trench from its walls
    for x in (26.0, 44.0):
        for sgn in (-1, 1):
            c = (x, sgn * (TW + 1.1), TOP + .55)
            s.box((c[0] - .4, c[1] - .3, TOP), (c[0] + .4, c[1] + .3, TOP + .8))
            with surf(s, 'Glass'):
                s.box((c[0] - .2, c[1] - sgn * .31, TOP + .4), (c[0] + .2, c[1] - sgn * .29, TOP + .62))
    # loudspeakers: paired horns on poles
    for r_, az in ((45.0, 95), (45.0, 228), (45.0, 312)):
        a = math.radians(az)
        x, y = r_ * math.cos(a), r_ * math.sin(a)
        with surf(s, 'DarkSteel'):
            s.cylinder((x, y, TOP), (x, y, TOP + 4.6), .07, 6)
        for da in (-35, 35):
            b = math.radians(az + 180 + da)
            p0 = (x + .1 * math.cos(b), y + .1 * math.sin(b), TOP + 4.3)
            p1 = (x + .75 * math.cos(b), y + .75 * math.sin(b), TOP + 4.1)
            s.cylinder(p0, p1, .07, 8, r1=.3)
        M.collider_cylinder((x, y, TOP), (x, y, TOP + 4.6), .15)
    # windsock on its mast at the west edge
    wx, wy = -34.0, 31.0
    with surf(s, 'DarkSteel'):
        s.cylinder((wx, wy, TOP), (wx, wy, TOP + 7.5), .08, 8, r1=.05)
        s.cylinder((wx, wy, TOP + 7.3), (wx + .1, wy, TOP + 7.3), .2, 8)
    with surf(s, 'Windsock', along=(1, 0, 0)):
        s.cylinder((wx + .1, wy, TOP + 7.3), (wx + 3.4, wy + .6, TOP + 6.6), .32, 10, r1=.14)
    M.collider_cylinder((wx, wy, TOP), (wx, wy, TOP + 7.5), .12)

# =====================================================================================================================
# Fixed service tower north of the bay: a steel truss with grating floors, a stair, a lift, pipes, three swing arms held
# clear of the craft, a crane on top and its warning lights.
H = TOWER['height']
ZT = TOP + H
HB = 5.0                                              # half its side
LEV = [TOP + 6 * k for k in range(int(H / 6) + 1)]
corners = lambda z: [(TCX - HB, TCY - HB), (TCX + HB, TCY - HB), (TCX + HB, TCY + HB), (TCX - HB, TCY + HB)]
with M.prop('PadTowerStairs', 'Pad', structure='exterior') as s:
    sx0, sx1 = .4, HB - .6
    for k, (ya, yb, xa, xb) in enumerate(((-HB + .4, -HB + 1.5, sx0, sx1), (-HB + 1.7, -HB + 2.8, sx1, sx0))):
        za, zb = 3 * k, 3 * (k + 1)
        n = 16
        with surf(s, 'GreyPaint'):
            prof = []
            for i in range(n):
                xi, xj = xa + (xb - xa) * i / n, xa + (xb - xa) * (i + 1) / n
                zi = za + (zb - za) * (i + 1) / n
                prof += [(xi, zi), (xj, zi)]
            prof += [(xb, zb - .35), (xa, za - .35 + (zb - za) / n)]
            if xb < xa:
                prof = prof[::-1]
            s.prism([(x, z) for x, z in prof], (0, yb, 0), (1, 0, 0), (0, 0, 1), 0, yb - ya)
        with surf(s, 'Galvanised'):
            s.beam((xa, ya - .02, za + 1.0), (xb, ya - .02, zb + 1.0), .05, .05, up=(0, 0, 1))
            s.beam((xa, yb + .02, za + 1.0), (xb, yb + .02, zb + 1.0), .05, .05, up=(0, 0, 1))
    with surf(s, 'GreyPaint'):
        s.box((sx1, -HB + .4, 2.9), (sx1 + .5, -HB + 2.8, 3.0))
    with surf(s, 'Galvanised'):
        w = HB - .1
        railing(s, [(x, y, 6.3) for x, y in ((-w, -w), (w, -w), (w, w), (-w, w), (-w, -w))], h=1.1, post=2.5)
with apiece('Tower', 'WhitePaint') as s:
    with surf(s, 'Concrete'):
        s.box((TCX - HB - .6, TCY - HB - .6, TOP), (TCX + HB + .6, TCY + HB + .6, TOP + .35))
    U.lattice(s, corners, LEV, leg=.7, girt=.42, brace=.3, x_brace=False)
    # lift shaft in the north-west corner, clad every level, its machine room on the roof
    lx0, lx1, ly0, ly1 = TCX - HB + .5, TCX - HB + 3.3, TCY + HB - 3.3, TCY + HB - .5
    with surf(s, 'GreyPaint'):
        for z0, z1 in zip(LEV, LEV[1:]):
            s.box((lx0, ly0, z0 + .45), (lx1, ly1, z1 - .05))
        s.box((lx0 - .3, ly0 - .3, ZT), (lx1 + .5, ly1 + .3, ZT + 3.2))
    with surf(s, 'BlueSteel'):
        for z in LEV[1:-1]:
            s.box((lx0 + .7, ly0 - .03, z + .45), (lx1 - .7, ly0, z + 2.6))
    # The two flights in the south-east quarter and the floor's perimeter rail repeat every six metres.
    # The lift, utilities, clutter and warning lamps stay unique to each level.
    for z in LEV[:-1]:
        M.place('PadTowerStairs', (TCX, TCY, z))
    # pipes up the south face: propellants, water and gas
    for k, (dx, r_, sf) in enumerate(((-4.2, .26, 'Frost'), (-3.5, .2, 'Stainless'), (-2.9, .14, 'YellowPaint'), (-2.4, .16, 'RedPaint'))):
        with surf(s, sf):
            top = TOP + [30, 56, 56, 76][k] + 1.0
            s.tube_path([(TCX + dx, TCY + HB + 1.0, TOP + .4), (TCX + dx, TCY + HB + .45, TOP + 1.2), (TCX + dx, TCY + HB + .45, top)], r_, n=8)
        for z in LEV[1:]:
            if z < top:
                s.box((TCX + dx - .06, TCY + HB, z - .3), (TCX + dx + .06, TCY + HB + .45, z - .2))
    # clutter: a cable tray and conduits up the east face, junction boxes on the legs, and on some floors an electrical
    # cabinet, a hose reel, gas bottles and a toolbox, so the tower reads as worked on (small, low poly, baked with the rest)
    import random as _r
    cr = _r.Random(77)
    with surf(s, 'Galvanised'):
        s.box((TCX + HB + .05, TCY - 1.3, TOP + .4), (TCX + HB + .14, TCY - .7, ZT - .2))                  # cable tray
    with surf(s, 'Cable'):
        for dy in (-.5, -.35, -.2):
            s.cylinder((TCX + HB + .1, TCY + dy, TOP + .4), (TCX + HB + .1, TCY + dy, ZT - .3), .025, 5)    # conduits
    with surf(s, 'Galvanised'):
        for z in LEV[1:]:
            s.box((TCX + HB, TCY - 1.35, z - .45), (TCX + HB + .2, TCY - .1, z - .38))                     # brackets
    for z in LEV[1:-1]:
        with surf(s, 'GreyPaint'):
            for (x, y) in corners(z):
                if cr.random() < .55:
                    sx, sy = (1 if x > TCX else -1), (1 if y > TCY else -1)
                    s.box((x - sx * .55 - .15, y - sy * .4 - .1, z + 1.1), (x - sx * .55 + .15, y - sy * .4 + .1, z + 1.45))
        if cr.random() < .5:                                                                                # cabinet
            with surf(s, 'GreyPaint'):
                s.box((TCX - 1.6, TCY - HB + .45, z + .3), (TCX - .4, TCY - HB + .85, z + 2.2))
            with surf(s, 'Hazard'):
                s.box((TCX - 1.2, TCY - HB + .42, z + 1.6), (TCX - .8, TCY - HB + .45, z + 1.9))
        if cr.random() < .45:                                                                               # hose reel
            with surf(s, 'RedPaint'):
                s.cylinder((TCX - HB + .45, TCY - .6, z + 1.2), (TCX - HB + .75, TCY - .6, z + 1.2), .35, 10)
        if cr.random() < .35:                                                                               # gas bottles
            with surf(s, 'BlueSteel'):
                for k in range(cr.randint(2, 3)):
                    s.cylinder((TCX + 2.0 + k * .32, TCY + HB - .6, z + .3), (TCX + 2.0 + k * .32, TCY + HB - .6, z + 1.75), .12, 8)
        if cr.random() < .4:                                                                                # toolbox
            with surf(s, 'RedPaint'):
                bx, by = TCX + cr.uniform(-2.5, 2.5), TCY + cr.uniform(-1.5, 1.5)
                s.box((bx - .3, by - .15, z + .3), (bx + .3, by + .15, z + .6))
    # aircraft warning lights at the roof's corners and half way up
    with surf(s, 'RedLamp'):
        for x, y in corners(ZT):
            for z in (ZT + .05, LEV[len(LEV) // 2] + .45):
                s.cylinder((x, y, z), (x, y, z + .3), .14, 8)
with M.piece('TowerFloors', 'Grating', distance=MID) as s:
    for z in LEV[1:]:
        s.box((TCX - HB + .35, TCY - HB + .35, z + .2), (TCX + HB - .35, TCY + HB - .35, z + .3))
M.collider_box((TCX, TCY, TOP + H / 2), (2 * HB, 2 * HB, H))
M.light('point', (TCX + HB, TCY - HB, ZT + .6), range=8, intensity=60, color=(1, .12, .05), when='night')
M.light('point', (TCX - HB, TCY + HB, ZT + .6), range=8, intensity=60, color=(1, .12, .05), when='night')


def in_craft_room(p, clear):
    """The craft's room above the deck: a cylinder over the pad and the corridor it rolls in along from the west."""
    return abs(p[1]) < clear if p[0] <= 0 else math.hypot(p[0], p[1]) < clear


def arm_length(hinge, d, side, clear, reach=0.0, most=12.0):
    """Longest arm (at most `most`) from the hinge along d whose end (plus reach, both edges) keeps out of the craft's room."""
    L_ = 2.0
    while L_ < most:
        ends = [(hinge[0] + d[0] * (L_ + reach) + side[0] * w, hinge[1] + d[1] * (L_ + reach) + side[1] * w) for w in (-1.6, 1.6)]
        if any(in_craft_room(e, clear) for e in ends):
            break
        L_ += .1
    return L_ - .1


ARMS = [(TOP + 30, (TCX - 3.5, TCY - HB), 202.0, 'umbilical'), (TOP + 56, (TCX + 3.5, TCY - HB), 325.0, 'umbilical'),
        (TOP + 76, (TCX - 4.5, TCY - HB), 194.0, 'crew')]
with apiece('TowerArms', 'WhitePaint') as s:
    for z, hinge, az, kind in ARMS:
        d = (math.cos(math.radians(az)), math.sin(math.radians(az)))
        reach = 3.4 if kind == 'crew' else 1.0
        L_ = arm_length(hinge, d, (-d[1], d[0]), CRAFT + 1.0, reach=reach)
        tip = (hinge[0] + d[0] * L_, hinge[1] + d[1] * L_)
        with surf(s, 'GreyPaint'):
            s.cylinder((hinge[0], hinge[1], z - 1.0), (hinge[0], hinge[1], z + 3.4), .35, 10)
        U.truss(s, (hinge[0], hinge[1], z), (tip[0], tip[1], z), 2.0, 2.4, max(2, round(L_ / 2.4)), chord=.2, web=.12)
        side = (-d[1], d[0])
        with surf(s, 'Galvanised'):
            for sg in (-1, 1):
                railing(s, [(hinge[0] + side[0] * .95 * sg, hinge[1] + side[1] * .95 * sg, z + .1),
                            (tip[0] + side[0] * .95 * sg, tip[1] + side[1] * .95 * sg, z + .1)], h=1.0, post=2.2, mid=False)
        if kind == 'crew':                                           # the white room at its end, parked aside
            c = (tip[0] + d[0] * 1.6, tip[1] + d[1] * 1.6)
            s.obox((c[0], c[1], z + 1.4), (d[0] * 1.6, d[1] * 1.6, 0), (side[0] * 1.5, side[1] * 1.5, 0), (0, 0, 1.5))
            with surf(s, 'Rubber'):
                s.obox((c[0] + d[0] * 1.65, c[1] + d[1] * 1.65, z + 1.4), (d[0] * .12, d[1] * .12, 0), (side[0] * 1.1, side[1] * 1.1, 0), (0, 0, 1.2))
            with surf(s, 'Glass'):
                s.obox((c[0] + side[0] * 1.51, c[1] + side[1] * 1.51, z + 1.9), (d[0] * .9, d[1] * .9, 0), (side[0] * .01, side[1] * .01, 0), (0, 0, .4))
        else:                                                        # umbilical plate and the hoses hanging from the arm
            with surf(s, 'DarkSteel'):
                s.obox((tip[0] + d[0] * .4, tip[1] + d[1] * .4, z + .9), (d[0] * .4, d[1] * .4, 0), (side[0] * .9, side[1] * .9, 0), (0, 0, .9))
            with surf(s, 'Frost' if az < 250 else 'Rubber'):
                for sg in (-.5, .5):
                    p0 = (hinge[0] + d[0] * 1.5 + side[0] * sg, hinge[1] + d[1] * 1.5 + side[1] * sg, z - .1)
                    p1 = (tip[0] + side[0] * sg, tip[1] + side[1] * sg, z + .5)
                    mid = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2, z - 2.2)
                    s.tube_path([p0, U.lerp(p0, mid, .5), mid, U.lerp(mid, p1, .5), p1], .16, n=8)
        M.collider_box(((hinge[0] + tip[0]) / 2, (hinge[1] + tip[1]) / 2, z + 1.2), (L_, 2.2, 2.6), yaw=az)
    # hammerhead crane on the roof: jib north over the tower, counter-jib south, hook hanging
    kz = ZT + 3.2
    with surf(s, 'YellowPaint'):
        s.box((TCX - .7, TCY - .7, ZT), (TCX + .7, TCY + .7, kz))
        U.truss(s, (TCX, TCY - 6.0, kz), (TCX, TCY + 18.0, kz), 1.4, 1.6, 10, chord=.18, web=.1)
        s.box((TCX - .9, TCY + .8, kz - 1.6), (TCX + .9, TCY + 2.6, kz))
    with surf(s, 'Concrete'):
        s.box((TCX - .9, TCY - 6.0, kz + .1), (TCX + .9, TCY - 4.2, kz + 1.5))
    with surf(s, 'DarkSteel'):
        hook = (TCX, TCY + 15.0)
        s.box((hook[0] - .6, hook[1] - .5, kz - .3), (hook[0] + .6, hook[1] + .5, kz))
        s.cylinder((hook[0], hook[1], kz - .3), (hook[0], hook[1], ZT - 9), .05, 4)
        s.box((hook[0] - .3, hook[1] - .25, ZT - 10), (hook[0] + .3, hook[1] + .25, ZT - 9))
    with surf(s, 'RedLamp'):
        s.cylinder((TCX, TCY + 18.0, kz + 1.6), (TCX, TCY + 18.0, kz + 1.9), .14, 8)
for z, frac in ((TOP + 34, .5), (TOP + 62, .6)):
    M.light('spot', (TCX + HB - .3, TCY - HB - .3, z), dir=(-(TCX + HB) * frac, -(TCY - HB), -6), range=60, outer=34, inner=22,
            intensity=2500, color=(1, .93, .82), when='night')

# =====================================================================================================================
# Lightning towers on the banks: tapering lattices with a white mast on top, joined by catenary wires, each guyed out.
LT = P['lightning']
LTS = []
zb = berm_z(LT['radius'])
zl = LT['height'] - 24.0
lv, z, h = [zb + .6], zb + .6, 9.0
while z < zl - .5:
    z = min(zl, z + h)
    lv.append(z)
    h = max(5.0, h * .92)


def lightning_corners(z, x, y, u, v):
    half = 4.2 + (1.0 - 4.2) * (z - zb) / (zl - zb)
    return [(x + (u[0] * i + v[0] * j) * half, y + (u[1] * i + v[1] * j) * half)
            for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]


# Model the east-facing lattice once, rotating it about the pad centre. The square footings,
# head platforms and warning lights keep their original site alignment, as do the guy wires.
with M.prop('PadLightningFrame', 'Pad', structure='exterior') as s, surf(s, 'Galvanised'):
    U.lattice(s, lambda z: lightning_corners(z, LT['radius'], 0, (1, 0), (0, 1)), lv,
              leg=.36, girt=.2, brace=.14, x_brace=False)

with apiece('Lightning', 'WhitePaint') as s:
    for az in LT['azimuths']:
        a = math.radians(az)
        x, y = lay.polar((0, 0), LT['radius'], a)
        u, v = (math.cos(a), math.sin(a)), (-math.sin(a), math.cos(a))
        cs = lambda z: lightning_corners(z, x, y, u, v)
        M.place('PadLightningFrame', (0, 0, 0), az)
        with surf(s, 'Concrete'):
            for cx_, cy_ in cs(zb):
                s.box((cx_ - .8, cy_ - .8, zb - 1.2), (cx_ + .8, cy_ + .8, zb + .6))
        with surf(s, 'Galvanised'):
            s.box((x - 1.6, y - 1.6, zl), (x + 1.6, y + 1.6, zl + .12))
            ring = [(px, py, zl + .12) for px, py in [(x - 1.5, y - 1.5), (x + 1.5, y - 1.5), (x + 1.5, y + 1.5), (x - 1.5, y + 1.5), (x - 1.5, y - 1.5)]]
            railing(s, ring, h=1.0, post=1.5)
        s.cylinder((x, y, zl), (x, y, LT['height']), .6, 10, r1=.22)
        for zz in (zl + 6, zl + 12, zl + 18):
            s.cylinder((x, y, zz - .25), (x, y, zz + .25), .6 - .38 * (zz - zl) / 24 + .08, 10)
        with surf(s, 'RedLamp'):
            s.cylinder((x, y, LT['height']), (x, y, LT['height'] + .4), .18, 8)
        LTS.append((x, y, LT['height']))
        M.collider_hull([(px, py, zz) for zz in (zb, zl) for px, py in cs(zz)])
        M.collider_cylinder((x, y, zl), (x, y, LT['height']), .6)
        M.light('point', (x, y, LT['height'] + .8), range=7, intensity=50, color=(1, .12, .05), when='night')
    with surf(s, 'Cable'):
        for i in (0, 2, 3):                                         # none over the rollout from the west
            p0, p1 = LTS[i], LTS[(i + 1) % 4]
            s.tube_path(U.catenary((p0[0], p0[1], p0[2] - .5), (p1[0], p1[1], p1[2] - .5), 9.0, 18), .04, n=4)
        for (x, y, z), az in zip(LTS, LT['azimuths']):
            a = math.radians(az)
            g = (x + 40 * math.cos(a), y + 40 * math.sin(a), T0 + .6)
            s.tube_path(U.catenary((x, y, z - 1.0), g, 2.5, 10), .035, n=4)
            with surf(s, 'Concrete'):
                s.box((g[0] - .9, g[1] - .9, T0 - .4), (g[0] + .9, g[1] + .9, T0 + .6))

# =====================================================================================================================
# Deluge water tower east of the tower, its riser, the pump house and the line to the trench.
DL = P['deluge']
DX, DY = DL['centre']
TANK_R, TANK_H = 7.2, 13.0
ZTK = DL['height'] - TANK_H                         # bottom of the tank
with apiece('Deluge', 'WhitePaint') as s:
    cs = lambda z: [(DX + sx * (6.5 - 2.2 * (z - T0) / (ZTK - T0)), DY + sy * (6.5 - 2.2 * (z - T0) / (ZTK - T0)))
                    for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    with surf(s, 'Concrete'):
        for x, y in cs(T0):
            s.box((x - 1.0, y - 1.0, T0 - .3), (x + 1.0, y + 1.0, T0 + .5))
    lv = [T0 + .5, 11.0, 21.0, 31.0, ZTK + 1.5]
    U.lattice(s, cs, lv, leg=.6, girt=.32, brace=.09, x_brace=True)
    s.cylinder((DX, DY, T0 + .5), (DX, DY, ZTK + 1.0), 1.1, 14)
    prof = [(0, -.2)] + [(TANK_R * math.cos(t), TANK_H / 2 * math.sin(t) * .96) for t in (math.radians(a) for a in range(-80, 90, 12))] + [(0, TANK_H / 2)]
    s.lathe(prof, (DX, DY, ZTK + TANK_H / 2), (0, 0, 1), n=24)
    with surf(s, 'GreyPaint'):
        s.revolve([(TANK_R - .2, -.12), (TANK_R + 1.1, -.12), (TANK_R + 1.1, 0), (TANK_R - .2, 0)], (DX, DY, ZTK + TANK_H / 2), (0, 0, 1), n=24)
    with surf(s, 'Galvanised'):
        rr = TANK_R + 1.0
        railing(s, [(DX + rr * math.cos(t), DY + rr * math.sin(t), ZTK + TANK_H / 2) for t in (math.tau * i / 24 for i in range(25))], h=1.0, post=2.0, mid=False)
        U.ladder(s, (DX - 1.1, DY, T0 + .5), (DX - 1.1, DY, ZTK + .2), (-1, 0), rung=.4)
    s.cylinder((DX, DY, DL['height'] - .3), (DX, DY, DL['height'] + 1.2), .25, 8)
    with surf(s, 'RedLamp'):
        s.cylinder((DX, DY, DL['height'] + 1.2), (DX, DY, DL['height'] + 1.5), .16, 8)
    # outlet to the pump house and on to the trench's open end
    with surf(s, 'GreyPaint'):
        line = [(DX, DY, 1.0), (DX + 10, DY - 6, 1.0), (TE + 2.5, 12.0, 1.0), (TE + 2.5, TW + .3, 1.0), (TE + 2.5, TW - .55, 2.1)]
        s.tube_path(line, .5, n=10)
        for a, b in zip(line, line[1:3]):
            n = int(math.dist(a, b) / 6)
            for i in range(1, n):
                q = U.lerp(a, b, i / n)
                s.box((q[0] - .35, q[1] - .35, T0), (q[0] + .35, q[1] + .35, .6))
M.collider_hull([(x, y, z) for z in (T0, ZTK) for x, y in cs(z)])
M.collider_cylinder((DX, DY, ZTK), (DX, DY, DL['height']), TANK_R)
M.light('point', (DX, DY, DL['height'] + 1.8), range=7, intensity=50, color=(1, .12, .05), when='night')
PH = (DX + 15.0, DY - 9.0)                         # pump house
with M.piece('PumpHouse', 'CastConcrete', distance=MID) as s:
    s.box((PH[0] - 4.5, PH[1] - 3.2, T0 - .2), (PH[0] + 4.5, PH[1] + 3.2, 4.0))
    s.box((PH[0] - 4.8, PH[1] - 3.5, 4.0), (PH[0] + 4.8, PH[1] + 3.5, 4.35))
with apiece('PumpGear', 'BlueSteel', distance=NEAR) as s:
    s.box((PH[0] - 4.53, PH[1] - .9, 0.0), (PH[0] - 4.5, PH[1] + .9, 2.6))
    with surf(s, 'Louvre'):
        for dy in (-2.2, 2.2):
            s.box((PH[0] - 4.53, PH[1] + dy - .5, 2.2), (PH[0] - 4.5, PH[1] + dy + .5, 3.1))
    with surf(s, 'GreyPaint'):
        for dx in (-2.5, 0.0, 2.5):
            s.box((PH[0] + dx - .4, PH[1] - .4, 4.35), (PH[0] + dx + .4, PH[1] + .4, 5.1))
    with surf(s, 'Lamp'):
        s.box((PH[0] - 4.65, PH[1] - .25, 2.85), (PH[0] - 4.5, PH[1] + .25, 3.0))
M.collider_box((PH[0], PH[1], 2.1), (9.0, 6.4, 4.5))
M.light('point', (PH[0] - 5.2, PH[1], 3.0), range=10, intensity=120, color=(1, .86, .66), when='night')

# =====================================================================================================================
RACK_Z = 4.2
RACK_X = -8.0
# Propellant farm north of the pad: spheres on legs with frost-stained insulation, a gas cylinder bank, vertical tanks,
# the vaporizer, a flare stack and the pipe rack that carries it all to the tower.
with apiece('Tanks', 'Frost') as s:
    for i, (x, y, r_) in enumerate(P['tanks']):
        zc = r_ + 2.0
        prof = [(0, -r_)] + [(r_ * math.cos(t), r_ * math.sin(t)) for t in (math.radians(a) for a in range(-78, 90, 12))] + [(0, r_)]
        s.lathe(prof, (x, y, zc), (0, 0, 1), n=24)
        with surf(s, 'WhitePaint'):
            n = 8
            for k in range(n):
                t = math.tau * (k + .5) / n
                px, py = x + (r_ + .05) * math.cos(t), y + (r_ + .05) * math.sin(t)
                s.cylinder((px, py, T0), (px, py, zc + .2), .32, 8)
                with surf(s, 'Concrete'):
                    s.box((px - .6, py - .6, T0 - .2), (px + .6, py + .6, T0 + .4))
                t2 = math.tau * (k + 1.5) / n
                qx, qy = x + (r_ + .05) * math.cos(t2), y + (r_ + .05) * math.sin(t2)
                s.beam((px, py, T0 + .6), (qx, qy, zc * .55), .1, .1)
                s.beam((qx, qy, T0 + .6), (px, py, zc * .55), .1, .1)
            s.revolve([(r_ * .985, -.25), (r_ + .25, -.25), (r_ + .25, .25), (r_ * .985, .25)], (x, y, zc), (0, 0, 1), n=24)
        with surf(s, 'Galvanised'):
            s.box((x - 1.5, y - 1.5, zc + r_ - .1), (x + 1.5, y + 1.5, zc + r_ + .05))
            railing(s, [(x - 1.45, y - 1.45, zc + r_ + .05), (x + 1.45, y - 1.45, zc + r_ + .05), (x + 1.45, y + 1.45, zc + r_ + .05),
                        (x - 1.45, y + 1.45, zc + r_ + .05), (x - 1.45, y - .4, zc + r_ + .05)], h=1.0, post=1.5)
            lx = x - 1.45
            U.ladder(s, (lx - r_ * 0 - 0.0, y - r_ - .4, T0), (lx, y - r_ - .4, zc), (0, -1), rung=.4)
        with surf(s, 'Stainless'):
            yr = 100.0 + (1.5 if y > 100 else -1.5)
            s.tube_path([(x, y, zc - r_ + .1), (x, y, 1.2), (x, yr, 1.2), (x, yr, RACK_Z + .6)], .3 if i != 1 else .2, n=8)
        M.collider_cylinder((x, y, T0), (x, y, zc + r_), r_ * .95)
    # gas cylinder bank west of the LOX sphere, vertical tanks by the LH2 sphere
    gx, gy = -84.0, 92.0
    with surf(s, 'WhitePaint'):
        for row in range(2):
            for k in range(4):
                yy = gy + k * 1.7
                zz = 1.2 + row * 1.6
                s.cylinder((gx - 7, yy, zz), (gx + 7, yy, zz), .75, 12)
                s.cylinder((gx - 7.4, yy, zz), (gx - 7.0, yy, zz), .5, 12)
                s.cylinder((gx + 7.0, yy, zz), (gx + 7.4, yy, zz), .5, 12)
        with surf(s, 'Concrete'):
            for dx in (-5.0, 0.0, 5.0):
                s.box((gx + dx - .4, gy - 1.0, T0), (gx + dx + .4, gy + 6.1, .55))
        with surf(s, 'GreyPaint'):
            for dx in (-5.0, 0.0, 5.0):
                s.box((gx + dx - .2, gy - 1.0, 1.95), (gx + dx + .2, gy + 6.1, 2.05))
    M.collider_box((gx, gy + 2.55, 1.7), (14.8, 7.0, 3.6))
    vt = [(58.0, 110.0), (62.0, 110.0), (66.0, 110.0)]
    with surf(s, 'WhitePaint'):
        for x, y in vt:
            s.cylinder((x, y, T0 + .5), (x, y, 11.0), 1.5, 14)
            s.lathe([(0, 0), (1.5, 0), (1.2, .6), (.6, .9), (0, 1.0)], (x, y, 11.0), (0, 0, 1), n=14)
            with surf(s, 'Concrete'):
                s.box((x - 1.9, y - 1.9, T0 - .2), (x + 1.9, y + 1.9, T0 + .5))
            M.collider_cylinder((x, y, T0), (x, y, 12.0), 1.5)
    # vaporizer: rows of finned columns on a frame
    vx, vy = 56.0, 132.0
    with surf(s, 'Stainless'):
        star = [((.6 if k % 2 == 0 else .14) * math.cos(math.tau * k / 16), (.6 if k % 2 == 0 else .14) * math.sin(math.tau * k / 16)) for k in range(16)]
        for i in range(5):
            for j in range(3):
                cx_, cy_ = vx + i * 1.6, vy + j * 1.6
                s.prism_z([(cx_ + px, cy_ + py) for px, py in star], .6, 6.0)
        s.box((vx - .8, vy - .3, 6.0), (vx + 7.2, vy + .3, 6.4))
        s.box((vx - .8, vy + 2.9, 6.0), (vx + 7.2, vy + 3.5, 6.4))
    with surf(s, 'GreyPaint'):
        s.box((vx - 1.0, vy - 1.0, T0), (vx + 7.4, vy + 4.2, .6))
    M.collider_box((vx + 3.2, vy + 1.6, 3.2), (8.4, 5.2, 6.4))
    # flare stack, guyed
    fx, fy = 86.0, 150.0
    with surf(s, 'GreyPaint'):
        s.cylinder((fx, fy, T0), (fx, fy, 30.0), .45, 10, r1=.3)
        s.box((fx - 1.0, fy - 1.0, 26.0), (fx + 1.0, fy + 1.0, 26.12))
    with surf(s, 'Soot'):
        s.cylinder((fx, fy, 30.0), (fx, fy, 31.5), .4, 10)
    with surf(s, 'Cable'):
        for t in (0, 120, 240):
            a = math.radians(t + 30)
            s.tube_path([(fx, fy, 24.0), (fx + 16 * math.cos(a), fy + 16 * math.sin(a), T0 + .3)], .03, n=4)
    with surf(s, 'Concrete'):
        s.box((fx - 1.2, fy - 1.2, T0 - .2), (fx + 1.2, fy + 1.2, .4))
    M.collider_cylinder((fx, fy, T0), (fx, fy, 31.5), .5)

# Pipe rack: from the farm along y = 100, south along x = -8 to the bank, up it and across the deck to the tower.
LINES = [(-.9, .28, 'Frost'), (-.25, .32, 'Stainless'), (.35, .14, 'YellowPaint'), (.8, .12, 'GreyPaint')]
with apiece('PipeRack', 'GreyPaint', distance=MID) as s:
    xs = [-92 + 6 * k for k in range(int((44 + 92) / 6) + 1)]
    for x in xs:                                                        # bents along y = 100
        s.box((x - .15, 100 - 1.3, T0), (x + .15, 100 - 1.0, RACK_Z))
        s.box((x - .15, 100 + 1.0, T0), (x + .15, 100 + 1.3, RACK_Z))
        s.box((x - .2, 100 - 1.4, RACK_Z), (x + .2, 100 + 1.4, RACK_Z + .25))
    y_bank = math.sqrt(RB ** 2 - RACK_X ** 2) + 1.0
    ys = [100 - 6 * k for k in range(1, int((100 - y_bank) / 6) + 1)]
    for y in ys:
        s.box((RACK_X - 1.3, y - .15, T0), (RACK_X - 1.0, y + .15, RACK_Z))
        s.box((RACK_X + 1.0, y - .15, T0), (RACK_X + 1.3, y + .15, RACK_Z))
        s.box((RACK_X - 1.4, y - .2, RACK_Z), (RACK_X + 1.4, y + .2, RACK_Z + .25))
    y_edge = math.sqrt(R ** 2 - RACK_X ** 2) - .6
    for t in (.25, .5, .75):                                            # supports up the bank
        y = y_bank + (y_edge - y_bank) * t
        zt = RACK_Z + (TOP + .5 - RACK_Z) * t
        zg = berm_z(math.hypot(RACK_X, y))
        s.box((RACK_X - .15, y - .15, zg - .5), (RACK_X + .15, y + .15, zt))
        s.box((RACK_X - 1.4, y - .2, zt), (RACK_X + 1.4, y + .2, zt + .25))
    with surf(s, 'Concrete'):                                           # sleepers on the deck
        for y in [y_edge - 3 - 4 * k for k in range(int((y_edge - TCY - HB - 3) / 4))]:
            s.box((RACK_X - 1.4, y - .25, TOP), (RACK_X + 1.4, y + .25, TOP + .5))
    for dx, r_, sf in LINES:
        with surf(s, sf):
            zp = RACK_Z + .25 + r_
            x_from = 44.0 if sf == 'Stainless' else -92.0
            path = [(x_from, 100 + dx, zp), (RACK_X + dx, 100 + dx, zp), (RACK_X + dx, y_bank, zp),
                    (RACK_X + dx, y_edge, TOP + .75 + r_), (RACK_X + dx, TCY + HB + 3.0, TOP + .75 + r_)]
            s.tube_path(path, r_, n=8)
    with surf(s, 'YellowPaint'):                                        # valve skid at the tower's foot
        s.box((RACK_X - 1.5, TCY + HB + 1.2, TOP), (RACK_X + 1.5, TCY + HB + 3.0, TOP + 1.4))
    s.box((RACK_X + 1.5, TCY + HB + .6, TOP), (TCX - 2.0, TCY + HB + 1.4, TOP + .6))
M.collider_box((RACK_X, (TCY + HB + 2.1 + y_edge) / 2, TOP + .7), (3.0, y_edge - TCY - HB - 2.1, 1.4))

# =====================================================================================================================
# Floodlight masts on the banks.
with apiece('Floodlights', 'Galvanised') as s:
    for az in (65, 115, 245, 295):
        a = math.radians(az)
        x, y = lay.polar((0, 0), 60, a)
        zb = berm_z(60)
        f = (-math.cos(a), -math.sin(a))
        side = (-f[1], f[0])
        with surf(s, 'Concrete'):
            s.box((x - 1.1, y - 1.1, zb - 1.0), (x + 1.1, y + 1.1, zb + .5))
        s.cylinder((x, y, zb + .5), (x, y, 30.0), .45, 10, r1=.24)
        s.obox((x + f[0] * .3, y + f[1] * .3, 30.4), (f[0] * .9, f[1] * .9, 0), (side[0] * 1.9, side[1] * 1.9, 0), (0, 0, .06))
        railing(s, [(x - f[0] * .5 + side[0] * 1.8 * sg, y - f[1] * .5 + side[1] * 1.8 * sg, 30.46) for sg in (-1, 1)], h=1.0, post=1.2)
        for i in range(3):
            for j in range(2):
                c = (x + f[0] * .95 + side[0] * (i - 1) * 1.2, y + f[1] * .95 + side[1] * (i - 1) * 1.2, 31.1 + j * .85)
                with surf(s, 'GreyPaint'):
                    s.obox(c, (f[0] * .22, f[1] * .22, -.08), (side[0] * .38, side[1] * .38, 0), (0, 0, .34))
                with surf(s, 'Lamp'):
                    s.obox((c[0] + f[0] * .23, c[1] + f[1] * .23, c[2] - .02), (f[0] * .01, f[1] * .01, 0), (side[0] * .32, side[1] * .32, 0), (0, 0, .28))
        s.beam((x + side[0] * 1.9, y + side[1] * 1.9, 31.0), (x - side[0] * 1.9, y - side[1] * 1.9, 31.0), .12, .12)
        s.beam((x + side[0] * 1.9, y + side[1] * 1.9, 32.8), (x - side[0] * 1.9, y - side[1] * 1.9, 32.8), .12, .12)
        U.ladder(s, (x - f[0] * .45, y - f[1] * .45, zb + .5), (x - f[0] * .45, y - f[1] * .45, 30.4), (-f[0], -f[1]), rung=.4)
        M.collider_cylinder((x, y, zb), (x, y, 30.0), .45)
        M.light('spot', (x + f[0], y + f[1], 31.5), dir=(-x, -y, -24), range=170, outer=42, inner=26, intensity=22000, when='night')
        M.light('spot', (x + f[0], y + f[1], 32.6), dir=(TCX - x, TCY - y, 18), range=220, outer=22, inner=12, intensity=18000,   # the tower, seen across the field
                color=(1, .95, .88), when='night')

# Perimeter lamps round the foot of the banks.
with apiece('Lamps', 'DarkSteel', distance=MID) as s:
    for az in range(15, 360, 30):
        if az in (195, 285):                                            # the bay's mouth and the ramp
            continue
        a = math.radians(az)
        x, y = lay.polar((0, 0), RB + 3.0, a)
        if abs(y) < BW + 2 and x < 0 or abs(y) < TW + 8 and x > 0:
            continue
        s.cylinder((x, y, T0), (x, y, 6.0), .09, 8, r1=.06)
        s.beam((x, y, 6.0), (x - math.cos(a) * 1.0, y - math.sin(a) * 1.0, 6.1), .08, .08)
        hx, hy = x - math.cos(a) * 1.1, y - math.sin(a) * 1.1
        s.box((hx - .3, hy - .18, 5.95), (hx + .3, hy + .18, 6.18))
        with surf(s, 'Lamp'):
            s.box((hx - .26, hy - .15, 5.93), (hx + .26, hy + .15, 5.95))
        if az % 60 == 15:
            M.light('point', (hx, hy, 5.7), range=18, intensity=300, color=(1, .84, .62), when='night')
        M.collider_cylinder((x, y, T0), (x, y, 6.0), .12)

# =====================================================================================================================
# Stairs in the banks, north-west and south-east, with cheek walls and hand rails.
BANK_STAIRS = []
for az in (152.0, -28.0):
    a = math.radians(az)
    top = (math.cos(a) * (R - .6), math.sin(a) * (R - .6), TOP)
    bot = (math.cos(a) * (RB + 1.5), math.sin(a) * (RB + 1.5), 0.0)
    BANK_STAIRS.append((bot, top))
    M.stair(f'BankStair{len(BANK_STAIRS)}', [bot, top], width=2.0, material='CastConcrete', rail=False, interior=False)
with M.piece('BankStairCheeks', 'CastConcrete', distance=MID) as s:
    for bot, top in BANK_STAIRS:
        d = lay.norm((top[0] - bot[0], top[1] - bot[1], 0))
        side = (-d[1], d[0])
        for sg in (-1, 1):
            o = (side[0] * 1.15 * sg, side[1] * 1.15 * sg)
            pts = [(p[0] + o[0] + side[0] * w * sg, p[1] + o[1] + side[1] * w * sg, z) for p in (bot, top) for w in (-.15, .15)
                   for z in (min(p[2], ground_z(p[0], p[1])) - .5, p[2] + .35)]
            s.hull(pts)
with apiece('BankStairRails', 'Galvanised', distance=MID) as s:
    for bot, top in BANK_STAIRS:
        d = lay.norm((top[0] - bot[0], top[1] - bot[1], 0))
        side = (-d[1], d[0])
        for sg in (-1, 1):
            o = (side[0] * 1.1 * sg, side[1] * 1.1 * sg)
            railing(s, [(bot[0] + o[0], bot[1] + o[1], bot[2] + .35), (top[0] + o[0], top[1] + o[1], top[2] + .35)], h=.9, post=3.0)

# =====================================================================================================================
# Cart ramp from the south: the causeway, its side walls and safety barriers.
(rx, ry0, _), (_, ry1, _), rw = lay.pad_ramp()
edge = -math.sqrt(R ** 2 - rx ** 2)
ramp_z = lambda y: TOP * (y - ry0) / (ry1 - ry0)
# The rising ramp followed by its level landing is one convex solid. The visible shell
# and collision hull use exactly the same vertices and have no internal face at the crest.
ramp_bottom = T0 - .3
ramp_rings = [[(RAMP_LEFT, y, ramp_bottom), (RAMP_RIGHT, y, ramp_bottom),
               (RAMP_RIGHT, y, z), (RAMP_LEFT, y, z)]
              for y, z in ((ry0, 0.0), (ry1, TOP), (LANDING_END, TOP))]
with M.piece('Ramp', 'Asphalt') as s:
    s.rings(ramp_rings)
M.collider_hull([p for ring in ramp_rings for p in ring])
with M.piece('RampWalls', 'CastConcrete', distance=MID) as s:
    for sg in (-1, 1):
        x0 = rx + sg * (rw / 2 + .15)
        n = 8
        for i in range(n):
            ya, yb = ry0 + (ry1 - ry0) * i / n, ry0 + (ry1 - ry0) * (i + 1) / n
            s.hull([(x, y, z) for x in (x0 - .15, x0 + .15) for y, zt in ((ya, ramp_z(ya)), (yb, ramp_z(yb))) for z in (T0 - .3, zt + .05)])
        # barriers on the ramp's edges (precast safety shapes)
        xb = rx + sg * (rw / 2 - .32)
        prof = [(-.3, 0), (.3, 0), (.18, .25), (.08, .8), (-.08, .8), (-.18, .25)]
        y0b, y1b = ry0 + .5, ry1 + 1.5
        for k in range(int((y1b - y0b) / 4.0)):
            ya, yb = y0b + k * 4.0, min(y1b, y0b + (k + 1) * 4.0 - .05)
            path = [(xb, ya, ramp_z(min(ya, ry1)) if ya < ry1 else TOP), (xb, yb, ramp_z(min(yb, ry1)) if yb < ry1 else TOP)]
            s.sweep(path, prof, (0, 0, 1))
            M.collider_hull([(xb + px, y, z_ + pz) for y, z_ in ((path[0][1], path[0][2]), (path[1][1], path[1][2])) for px, pz in prof])

# =====================================================================================================================
# Bunker south-west of the pad: a concrete box under an earth mound, slits toward the pad, a blast door at the back.
BX, BY = -54.0, -80.0
BA = math.degrees(math.atan2(-BY, -BX))              # its front faces the pad
F = lay.Frame((BX, BY), BA)
with M.piece('Bunker', 'CastConcrete', distance=MID) as s:
    kit.lbox(s, F, (-4.0, -7.0, T0 - .2), (4.0, 7.0, 3.6))
    kit.lbox(s, F, (-4.4, -7.4, 3.6), (4.4, 7.4, 4.1))
    kit.lbox(s, F, (-6.5, -2.2, T0 - .2), (-4.0, -1.8, 3.0))           # blast wall before the door
    kit.lbox(s, F, (-6.5, 1.8, T0 - .2), (-4.0, 2.2, 3.0))
    kit.lbox(s, F, (-6.9, -2.3, T0 - .2), (-6.5, 2.3, 3.0))
with M.piece('BunkerMound', 'Lawn', distance=MID) as s:
    for v0, v1 in ((-7.0, -11.5), (7.0, 11.5)):
        s.hull([F.site(u, v, z) for u in (-4.0, 4.0) for v, z in ((v0, 3.6), (v0, T0 - .2), (v1, T0 - .2))])
    s.hull([F.site(u, v, z) for v in (-7.0, 7.0) for u, z in ((-4.0, 3.6), (-4.0, T0 - .2), (-8.5, T0 - .2))])
with apiece('BunkerGear', 'DarkSteel', distance=NEAR) as s:
    with surf(s, 'Glass'):
        for v in (-4.5, -1.5, 1.5, 4.5):
            kit.lbox(s, F, (4.0, v - 1.0, 2.5), (4.03, v + 1.0, 2.85))
    with surf(s, 'BlueSteel'):
        kit.lbox(s, F, (-4.04, -.9, 0.0), (-4.0, .9, 2.3))
    with surf(s, 'Lamp'):
        kit.lbox(s, F, (-4.2, -.25, 2.6), (-4.0, .25, 2.75))
    with surf(s, 'GreyPaint'):
        a, b = F.site(1.5, 3.5), F.site(-2.0, -4.0)
        s.cylinder((a[0], a[1], 4.1), (a[0], a[1], 5.6), .15, 8)
        s.box((a[0] - .3, a[1] - .2, 5.6), (a[0] + .3, a[1] + .2, 5.9))
        s.cylinder((b[0], b[1], 4.1), (b[0], b[1], 12.0), .06, 6)
        for z in (8.0, 10.0, 11.6):
            s.beam((b[0] - .6, b[1], z), (b[0] + .6, b[1], z), .05, .05)
kit.lcollider(M, F, (-4.4, -7.4, T0), (4.4, 7.4, 4.1))
kit.lcollider(M, F, (-6.9, -2.3, T0), (-4.0, 2.3, 3.0))
M.light('point', F.site(-4.6, 0, 2.6), range=8, intensity=120, color=(1, .86, .66), when='night')

# =====================================================================================================================
# The pad's big sign, facing Mission Control across the site.
ADM = L['domes']['admin']['centre']
SX, SY = -86.0, -27.0
nrm = lay.norm((ADM[0] - SX, ADM[1] - SY, 0))
uu = (-nrm[1], nrm[0], 0)
SA = math.degrees(math.atan2(uu[1], uu[0]))
SF = lay.Frame((SX, SY), SA)
with M.piece('Sign', 'CastConcrete', distance=FAR) as s:
    kit.lbox(s, SF, (-11.0, -1.2, T0 - .2), (11.0, 1.2, 1.4))
    kit.lbox(s, SF, (-10.4, -.8, 1.4), (10.4, .8, 1.7))
kit.lcollider(M, SF, (-11.0, -1.2, T0), (11.0, 1.2, 1.7))
with apiece('SignLetters', 'SignBlue') as s:
    U.letters(s, 'LC-1', SF.site(0, .5, 1.7), uu, (0, 0, 1), 6.0, 1.0)
    with surf(s, 'SignWhite'):
        o = SF.site(0, -1.21, .45)
        U.letters(s, 'PSSPS', o, uu, (0, 0, 1), .62, .06)
kit.lcollider(M, SF, (-9.0, -.5, 1.7), (9.0, .5, 7.7))
for sg in (-1, 1):
    p = SF.site(sg * 7.0, -9.0, 0.3)
    q = SF.site(sg * 3.0, 0, 4.5)
    M.light('spot', p, dir=(q[0] - p[0], q[1] - p[1], q[2] - p[2]), range=22, outer=40, inner=25, intensity=900,
            color=(1, .93, .82), when='night')
with apiece('SignLamps', 'DarkSteel', distance=NEAR) as s:
    for sg in (-1, 1):
        p = SF.site(sg * 7.0, -9.0)
        s.box((p[0] - .3, p[1] - .3, T0), (p[0] + .3, p[1] + .3, .3))
        with surf(s, 'Lamp'):
            s.box((p[0] - .22, p[1] - .22, .3), (p[0] + .22, p[1] + .22, .33))

# =====================================================================================================================
# Overlays (blended): scorch fanning from the bay and trench, soot down the trench, stains, patches, tyre marks and the
# painted marks of the deck.
with M.piece('Decals', 'PadDecals', distance=MID) as s:
    Z = TOP
    # scorch fans out from the trench mouth and the bay's sides
    for sg in (-1, 1):
        decal_quad(s, 'ScorchFan', (BE + 9.0, sg * (TW + .8 + 7.0), Z), (sg, 0, 0), 16.0, 14.0, lift=.03)
        decal_quad(s, 'ScorchFan', (BE + 28.0, sg * (TW + .8 + 4.0), Z), (sg, 0, 0), 14.0, 8.0, lift=.02)
        decal_quad(s, 'ScorchFan', (1.0, sg * (BW + .6 + 6.0), Z), (sg, 0, 0), 28.0, 12.0, lift=.025)
    # soot down the trench walls and floor, dark at the deflector, fading east
    for sg in (-1, 1):
        yw = sg * (TW - .22)
        for x0, x1, z0, z1, lift in ((BE, BE + 34, 0.2, TOP - .3, .02), (BE + 20, BE + 56, 0.2, 5.0, .03)):
            decal_quad(s, 'SootWall', ((x0 + x1) / 2, yw, (z0 + z1) / 2), (1, 0, 0), x1 - x0, z1 - z0, normal=(0, -sg, 0), lift=lift,
                       flip_v=sg < 0)
        for x in (BE + 3, BE + 9, BE + 17):
            decal_quad(s, 'Spall', (x + RNG.uniform(-1, 1), yw, RNG.uniform(1.0, 4.5)), (1, 0, 0), RNG.uniform(2.0, 3.5),
                       RNG.uniform(1.2, 2.0), normal=(0, -sg, 0), lift=.035)
    decal_quad(s, 'SootFloor', (BE + 22, 0, 0.0), (1, 0, 0), 44.0, 2 * TW - .5, lift=.02)
    decal_quad(s, 'SootFloor', (BE + 45, 0, 0.0), (1, 0, 0), 30.0, 2 * TW - .5, lift=.03)
    # stains and patches about the deck
    for k in range(26):
        for _ in range(30):
            r_, a = math.sqrt(RNG.random()) * (R - 3), RNG.uniform(0, math.tau)
            x, y = r_ * math.cos(a), r_ * math.sin(a)
            if (x < BE + .5 and abs(y) < BW + 1.0) or (x > 0 and abs(y) < TW + 1.5) or math.hypot(x - TCX, y - TCY) < 7.5:
                continue
            break
        name = RNG.choice(['Stain0', 'Stain0', 'Patch', 'Oil', 'Stain1'])
        a = RNG.uniform(0, 180)
        size = RNG.uniform(2.5, 6.0) if name != 'Patch' else RNG.uniform(2.0, 4.0)
        decal_quad(s, name, (x, y, Z), (math.cos(math.radians(a)), math.sin(math.radians(a)), 0), size, size * RNG.uniform(.6, 1.0),
                   lift=.012 + .002 * (k % 5))
    # rust drips down the tower's plinth and under the rainbirds
    for x, y, num in RAINBIRDS:
        decal_quad(s, 'Stain0', (x, y, Z), (1, 0, 0), 4.2, 4.2, lift=.022)
        decal_quad(s, 'Ring', (x, y, Z), (1, 0, 0), 4.6, 4.6, lift=.026)
        sx = 1 if x > 0 else -1
        sy = 1 if y > 0 else -1
        decal_quad(s, f'Digit{num}', (x - sx * 3.4, y, Z), (0, -1, 0) if sx > 0 else (0, 1, 0), 1.6, 1.6, lift=.03)
    # hazard lines along the platform's edges, walkway lines, the ramp's tyre tracks onto the deck
    for sg in (-1, 1):
        decal_quad(s, 'HazardLine', (0, sg * (BW + .45), Z), (1, 0, 0), 2 * HL, .32, lift=.028)
        decal_quad(s, 'YellowLine', ((-X_DISC + -HL) / 2, sg * (BW + 1.4), Z), (1, 0, 0), X_DISC - HL - 1, .16, lift=.028)
    for sg in (-1, 1):
        decal_quad(s, 'HazardLine', (BE + .5, sg * (TW + (BW - TW) / 2), Z), (0, 1, 0), BW - TW, .32, lift=.028)
    decal_quad(s, 'WhiteLine', (rx - 2.0, (edge + -14.0) / 2, Z), (0, 1, 0), -14.0 - edge, .14, lift=.028)
    decal_quad(s, 'WhiteLine', (rx + 2.0, (edge + -14.0) / 2, Z), (0, 1, 0), -14.0 - edge, .14, lift=.028)
    decal_quad(s, 'Tyres', (rx, (edge + -20.0) / 2, Z), (0, 1, 0), -20.0 - edge, 2.2, lift=.022)
    decal_quad(s, 'Tyres', (rx, (ry0 + ry1) / 2, (ramp_z(ry0) + ramp_z(ry1)) / 2), (0, ry1 - ry0, TOP), math.hypot(ry1 - ry0, TOP) - 1, 2.2,
               normal=(0, -TOP, ry1 - ry0), lift=.02)
    # LC-1 painted on the deck, readable from the air and from the ramp
    decal_quad(s, 'LC1', (-24.0, -30.0, Z), (1, 0, 0), 15.0, 2.5, lift=.024)

M.visit('pad', 'Launch pad LC-1', (0.0, -32.0, TOP), 90)

# =====================================================================================================================
# Night lighting (props and helpers of grounds_lights.py): floods on the service tower's south face at three levels
# aimed at the deck and the craft, floods on the trench rim, tall street lamps up the ramp, bollards at the bank stairs,
# two flood poles in the tank farm. The mast floods above are the deck's main light; the red obstruction lights stay.
import grounds_lights as GL  # noqa: E402

with M.piece('TowerFloods', 'Props', distance=MID) as s:
    for z, aim in ((TOP + 18, TOP + 2), (TOP + 42, TOP + 30), (TOP + 66, TOP + 70)):
        for sg in (-1, 1):
            h = (TCX + sg * (HB - .6), TCY - HB - .7, z)
            for t in ((0.0, 0.0, aim), (-sg * 7.0, -5.0, TOP)) if z == TOP + 18 else ((0.0, 0.0, aim),):
                d = lay.norm(lay.sub(t, h))
                side = lay.norm((-d[1], d[0], 0))
                up = lay.cross(side, d)
                c = lay.add(h, lay.mul(side, (t[0] - TCX) * .02))
                with s.cell('PaintedGreyMetal'):
                    s.obox(lay.sub(c, lay.mul(d, .14)), lay.mul(d, .14), lay.mul(side, .3), lay.mul(up, .22))
                    s.box((c[0] - .05, c[1] + .1, c[2] - .3), (c[0] + .05, TCY - HB + .1, c[2] - .2))
                with s.cell('LampGlow'):
                    s.obox(lay.add(c, lay.mul(d, .01)), lay.mul(d, .012), lay.mul(side, .26), lay.mul(up, .18))
                M.light('spot', lay.add(c, lay.mul(d, .1)), dir=d, range=90, outer=40, inner=22, color=GL.NEUTRAL, intensity=5500,
                        when='night')
# trench rim: a ground flood either side at the deck's edge, looking down the trench to its open end
for sg in (-1, 1):
    p = (X_TR - 2.0, sg * (TW + 2.4), TOP)
    t = (TE - 8.0, 0.0, 0.0)
    M.place('Uplight', p, math.degrees(math.atan2(t[1] - p[1], t[0] - p[0])))
    M.light('spot', (p[0], p[1], TOP + .3), dir=lay.sub(t, (p[0], p[1], TOP + .3)), range=55, outer=40, inner=22, color=GL.NEUTRAL,
            intensity=5000, when='night')
# ramp: two tall street lamps beside its east wall, arms over the causeway
rp = L['pad']['ramp']
for y in (rp['from'] + 8.0, rp['from'] + 32.0):
    GL.street_lamp(M, (rp['x'] + rp['width'] / 2 + 1.6, y, T0), 180.0, scale=1.35)
# bank stairs: a bollard either side at the foot, one at the top
for bot, top in BANK_STAIRS:
    d = lay.norm((top[0] - bot[0], top[1] - bot[1], 0))
    side = (-d[1], d[0])
    for sg in (-1, 1):
        GL.bollard(M, (bot[0] - d[0] * .6 + side[0] * 1.9 * sg, bot[1] - d[1] * .6 + side[1] * 1.9 * sg, ground_z(bot[0], bot[1])))
    GL.bollard(M, (top[0] + d[0] * .8 + side[0] * 1.9, top[1] + d[1] * .8 + side[1] * 1.9, TOP))
# tank farm: a flood pole south of each group of tanks
for pos, aims in (((-77.0, 94.0), [(-62.0, 118.0, 5.0), (-92.0, 112.0, 4.0)]), ((40.0, 106.0), [(40.0, 124.0, 6.0), (28.0, 118.0, 1.0)])):
    c = ((aims[0][0] + aims[1][0]) / 2, (aims[0][1] + aims[1][1]) / 2)
    GL.flood_pole(M, (pos[0], pos[1], T0), math.degrees(math.atan2(c[1] - pos[1], c[0] - pos[0])), aims, intensity=9000, range_=60)
