"""The gate of the proving grounds (module proving): the lane from the end of the grounds' path (layout proving.gate) down
to the start, the workshop tent with two bays, the timing gantry over the start line with its lit clock, a small
spectator stand, the map sign at the gate drawn from the real track lines, flood masts, and the fence round the grounds
with its gap at the gate and the parking row.

Flat ground (proving_terrain.FLAT) lies under the gate, the tent, the stand and the lane's end; paved things are slabs
0.3 m deep with their top at z = 0, like the grounds' paths. Props built here: FloodMast."""
import math

import proving_entrance
import proving_terrain as PT
from proving_stunt import AXIS, OPENING
from kit import layout as lay, L
from grounds_roads import KERB, terminal_section
from pavement import Pavement, section
from proving_track import gz, digits, text, START

P = L['proving']
GX, GY = P['gate']
T0 = lay.TERRAIN
TOP = 0.0
LANE_END = (-252.0, -294.0)
LANE_W = 5.0
TENT = dict(c=(-251.6, -272.5), depth=6.0, length=10.0, eave=2.6, ridge=3.5)
STAND = dict(c=(-266.0, -289.0), length=6.0, tiers=3, rise=.35, tread=.75)


def sheet(s, grid, t=.006):
    """A thin fabric or plate surface through a grid of points (rows along one way, points along the other), `t` thick
    along each row's local normal: a closed section carried along the rows."""
    import numpy as np
    loops = []
    for i, row in enumerate(grid):
        a = np.array(row, float)
        nxt = np.array(grid[min(i + 1, len(grid) - 1)], float)
        prv = np.array(grid[max(i - 1, 0)], float)
        du = nxt - prv
        out = []
        back = []
        for j in range(len(a)):
            dv = a[min(j + 1, len(a) - 1)] - a[max(j - 1, 0)]
            n = np.cross(du[j], dv)
            n = n / (np.linalg.norm(n) or 1) * t / 2
            out.append(tuple(a[j] + n))
            back.append(tuple(a[j] - n))
        loops.append(out + back[::-1])
    s.rings(loops)


def build_props(M):
    with M.prop('FloodMast', 'Proving', distance=900) as s:
        # a 9 m tapered steel mast on a concrete footing, a cross arm with two flood lamps aimed along +x and down
        with s.surface('Concrete'):
            s.cylinder((0, 0, -.3), (0, 0, .25), .32, 10)
        with s.surface('Galvanised'):
            s.cylinder((0, 0, .25), (0, 0, 9.0), .11, 10, r1=.06)
            s.box((-.06, -.85, 8.55), (.06, .85, 8.65))
            s.box((.11, -.1, 1.0), (.2, .1, 1.5))                   # the switch box
        for y in (-.6, .6):
            with s.surface('GreyPaint'):
                # lamp housing tilted 35 degrees down toward +x
                a = math.radians(35)
                c = (.28, y, 8.45)
                ex = (math.cos(a) * .1, 0, -math.sin(a) * .1)
                ez = (math.sin(a) * .22, 0, math.cos(a) * .22)
                s.obox(c, ex, (0, .3, 0), ez)
                s.beam((0, y, 8.6), (c[0], y, c[2] + .1), .04, .04, up=(0, 1, 0))
            with s.surface('LampLens'):
                f = (c[0] + math.cos(a) * .101, y, c[2] - math.sin(a) * .101)
                s.obox(f, (math.cos(a) * .005, 0, -math.sin(a) * .005), (0, .26, 0), (math.sin(a) * .19, 0, math.cos(a) * .19))


def build(M, L_):
    paved = Pavement()
    lane(M, paved)
    tent(M, paved)
    paved.colliders(M)
    gantry(M, L_)
    stand(M)
    map_sign(M, L_)
    floods(M, L_)
    fence(M)
    proving_entrance.gateway(M)


# -- the lane -------------------------------------------------------------------------------------------------------------------
def lane(M, paved):
    """A continuous collision hull with matching asphalt and flush precast borders."""
    gate_width = L['paths']['width']
    direction = lay.norm(lay.sub(LANE_END, (GX, GY)))
    e = lay.add(LANE_END, lay.mul(direction, 1.5))
    # The 0.3 m side strips run from the exact incoming gate section to the terrain ramp.
    def cross_sections(core_width, centre, tangent):
        half = core_width / 2
        return section(centre, tangent, -half - KERB, -half) + section(centre, tangent, half, half + KERB)

    gate = terminal_section((GX, GY), gate_width + 2 * KERB)
    inner = terminal_section((GX, GY), gate_width)
    rows = [[gate[0], inner[0], inner[1], gate[1]],
            cross_sections(LANE_W, LANE_END, direction), cross_sections(LANE_W, e, direction)]
    heights = (TOP, TOP, T0 - .01)

    def profile(points, z, lo, hi):
        a, b = points[lo], points[hi]
        return [(*a, TOP - .3), (*b, TOP - .3), (*b, z), (*a, z)]

    with M.piece('Lane', 'Asphalt', interior=False, distance=600) as s:
        s.rings([profile(row, z, 1, 2) for row, z in zip(rows, heights)])
    with M.piece('LaneKerbs', 'Kerb', interior=False, distance=600) as s:
        for lo, hi in ((0, 1), (2, 3)):
            s.rings([profile(row, z, lo, hi) for row, z in zip(rows, heights)])
    # The differently colored strips share this collider; no collision seam at their material boundaries or crest.
    paved.reserve([row[i] for row in rows for i in (0, 3)])
    M.collider_hull([p for row, z in zip(rows, heights) for p in profile(row, z, 0, 3)], building='proving')


# -- workshop tent -----------------------------------------------------------------------------------------------------------
def tent(M, paved):
    """A workshop tent of white PVC on galvanised poles, 10 x 6 m, two bays open to the lane (east), a valance with its
    name over the front; inside on a concrete floor: a rover jack in each bay, charging posts on the back wall, a work
    bench, a tool chest and trolley, spare wheels, a cable reel and a barrel; two lamps under the ridge."""
    cx, cy = TENT['c']
    hd, hl = TENT['depth'] / 2, TENT['length'] / 2
    x0, x1, y0, y1 = cx - hd, cx + hd, cy - hl, cy + hl
    eave, ridge = TENT['eave'], TENT['ridge']
    # floor: from the back wall to the lane's edge
    xe = GX + (-.351) * ((GY - cy) / .936) - LANE_W / 2 * .936 + .3
    floor = [(x0 - .3, y0 - .3), (xe, y0 - .3), (xe, y1 + .3), (x0 - .3, y1 + .3)]
    with M.piece('Floor', 'CastConcrete', interior=False, distance=500) as s:
        paved.slab(s, floor, TOP - .3, TOP)
    ys = [y0, cy, y1]
    with M.piece('Tent', 'Proving', interior=False, distance=800) as s:
        with s.surface('Galvanised'):
            for y in ys:
                for x in (x0, x1):
                    s.cylinder((x, y, TOP - .02), (x, y, TOP + eave), .045, 8)
                    s.box((x - .12, y - .12, TOP), (x + .12, y + .12, TOP + .01))       # base plate
                s.cylinder((cx, y, TOP + eave - .05), (cx, y, TOP + ridge), .04, 8) if y in (y0, y1) else None
                # rafters
                s.cylinder((x0, y, TOP + eave), (cx, y, TOP + ridge), .035, 6)
                s.cylinder((x1, y, TOP + eave), (cx, y, TOP + ridge), .035, 6)
                s.cylinder((x0, y, TOP + eave), (x1, y, TOP + eave), .025, 6)                 # tie
            for x, z in ((x0, eave), (x1, eave), (cx, ridge)):
                s.cylinder((x, y0, TOP + z), (x, y1, TOP + z), .035, 6)
        with s.surface('TentFabric'):
            # roof: two slopes per bay, each sagging 6 cm between the rafters
            for ya, yb in ((y0, cy), (cy, y1)):
                for xa in (x0 - .12, x1 + .12):
                    za = eave - .08 if xa < cx else eave - .08
                    grid = []
                    for i in range(7):
                        f = i / 6
                        y = ya + (yb - ya) * f
                        sag = .06 * math.sin(math.pi * f)
                        grid.append([(xa + (cx - xa) * g, y, TOP + za + (ridge + .04 - za) * g - sag * math.sin(math.pi * g) - .0)
                                     for g in (0, .25, .5, .75, 1.0)])
                    sheet(s, grid if xa < cx else [r[::-1] for r in grid])
            # back wall and the two gable ends (the front is open, a valance hangs over it)
            sheet(s, [[(x0 - .05, y, TOP + .02), (x0 - .05, y, TOP + eave)] for y in (y0, cy, y1)])
            for y in (y0 - .05, y1 + .05):
                sheet(s, [[(x, y, TOP + .02), (x, y, TOP + eave + (ridge - eave) * (1 - abs(x - cx) / hd))]
                          for x in (x0, x0 + hd / 2, cx, x1 - hd / 2, x1 - .9)])
            sheet(s, [[(x1 + .05, y, TOP + eave - .32), (x1 + .05, y, TOP + eave + .02)] for y in (y0, cy, y1)])
        with s.surface('BlackPaint'):
            for yc, txt in ((cy - hl / 2, 'BAY 1'), (cy + hl / 2, 'BAY 2')):
                text(s, txt, (x1 + .06, yc, TOP + eave - .25), (0, 1, 0), (0, 0, 1), .14, .004)
        with s.surface('RedPaint'):
            text(s, 'ROVER WORKSHOP', (x1 + .06, cy, TOP + eave - .25), (0, 1, 0), (0, 0, 1), .14, .004)
        # rover jacks: a low yellow stand with a screw lift in the middle of each bay
        for yc in (cy - hl / 2, cy + hl / 2):
            jx = cx + .4
            with s.surface('YellowPaint'):
                s.box((jx - .6, yc - .35, TOP), (jx + .6, yc - .27, TOP + .08))
                s.box((jx - .6, yc + .27, TOP), (jx + .6, yc + .35, TOP + .08))
                s.box((jx - .5, yc - .3, TOP + .08), (jx + .5, yc + .3, TOP + .12))
            with s.surface('BareSteel'):
                s.cylinder((jx, yc, TOP + .12), (jx, yc, TOP + .42), .03, 8)
            with s.surface('RubberBlack'):
                s.box((jx - .25, yc - .2, TOP + .42), (jx + .25, yc + .2, TOP + .47))
            M.collider_box((jx, yc, TOP + .235), (1.2, .7, .47), building='proving')
        # lamp fittings under the ridge
        for yc in (cy - hl / 2, cy + hl / 2):
            with s.surface('GreyPaint'):
                s.box((cx - .5, yc - .08, TOP + ridge - .18), (cx + .5, yc + .08, TOP + ridge - .1))
                s.cylinder((cx, yc, TOP + ridge - .1), (cx, yc, TOP + ridge), .01, 4)
            with s.surface('LampLens'):
                s.box((cx - .46, yc - .06, TOP + ridge - .185), (cx + .46, yc + .06, TOP + ridge - .18))
            M.light('point', (cx, yc, TOP + ridge - .4), range=7, intensity=120, color=(1, .9, .75), when='night')
    for y in ys:
        for x in (x0, x1):
            M.collider_cylinder((x, y, TOP), (x, y, TOP + eave), .06, building='proving')
    M.collider_box((x0 - .05, cy, TOP + eave / 2), (.1, TENT['length'], eave), building='proving')
    for y in (y0 - .05, y1 + .05):
        M.collider_box((cx - .45, y, TOP + eave / 2), (TENT['depth'] - .9, .1, eave), building='proving')
    # equipment
    M.place('Workbench', (x0 + .55, cy - hl / 2 - .3, TOP), 90)
    M.place('ToolChest', (x0 + .5, cy + hl / 2 + 1.6, TOP), 90)
    M.place('ToolTrolley', (x0 + 1.4, cy + hl / 2 + 1.0, TOP), 70)
    M.place('ChargePost', (x0 + .25, cy - hl / 2 + 1.6, TOP), 0)
    M.place('ChargePost', (x0 + .25, cy + hl / 2 - .9, TOP), 0)
    M.place('CableReel', (x0 + .7, cy + .6, TOP), 20)
    M.place('Barrel', (x0 + .45, y0 + .5, TOP), 0)
    for k, (x, y, yaw) in enumerate(((cx + .2, y1 - .3, 0), (cx - .45, y1 - .3, 0), (cx + .95, y1 - .32, 4), (x0 + 1.9, y0 + .3, 0))):
        M.place('SpareWheel', (x, y, TOP), yaw, collider=False)
        M.collider_cylinder((x, y - .1, TOP + .3), (x, y + .1, TOP + .3), .3, building='proving')


# -- timing gantry --------------------------------------------------------------------------------------------------------
def gantry(M, L_):
    """Over the start line: two lattice legs outside the track, a truss across at 4.2 m, a clock box on top lit on both
    faces (seven-segment minutes, seconds and tenths), a chequered START panel under it."""
    ln = L_['main']
    x, y, h = ln.at(START + .35)
    u = (-math.sin(h), math.cos(h), 0)          # across the track (left)
    f = (math.cos(h), math.sin(h), 0)           # along travel
    W = PT.WR + 1.1
    zl = [gz(x + u[0] * W * s, y + u[1] * W * s) for s in (-1, 1)]
    zt = max(zl) + 4.6
    with M.piece('Gantry', 'Proving', interior=False, distance=900) as s:
        with s.surface('Galvanised'):
            for sg, z0 in zip((-1, 1), zl):
                px, py = x + u[0] * W * sg, y + u[1] * W * sg
                # a square lattice leg, 0.3 m: four tubes and zig-zag lacing on the two faces along travel
                corners = [(px + f[0] * a + u[0] * b, py + f[1] * a + u[1] * b) for a in (-.15, .15) for b in (-.15, .15)]
                for cx_, cy_ in corners:
                    s.cylinder((cx_, cy_, z0 - .3), (cx_, cy_, zt + .25), .03, 6)
                k = 0
                zz = z0 + .2
                while zz < zt:
                    for a in (-.15, .15):
                        b0, b1 = (-.15, .15) if k % 2 == 0 else (.15, -.15)
                        p0 = (px + f[0] * a + u[0] * b0, py + f[1] * a + u[1] * b0, zz)
                        p1 = (px + f[0] * a + u[0] * b1, py + f[1] * a + u[1] * b1, min(zt, zz + .4))
                        s.cylinder(p0, p1, .012, 4)
                    zz += .4
                    k += 1
                with s.surface('Concrete'):
                    s.box((px - .35, py - .35, z0 - .3), (px + .35, py + .35, z0 + .12))
            # truss across: two chords and lacing, 0.4 m deep
            for a in (-.18, .18):
                for zc in (zt - .2, zt + .2):
                    p0 = (x + f[0] * a - u[0] * W, y + f[1] * a - u[1] * W, zc)
                    p1 = (x + f[0] * a + u[0] * W, y + f[1] * a + u[1] * W, zc)
                    s.cylinder(p0, p1, .03, 6)
                n = 12
                for i in range(n):
                    t0, t1 = -W + 2 * W * i / n, -W + 2 * W * (i + 1) / n
                    za, zb = (zt - .2, zt + .2) if i % 2 == 0 else (zt + .2, zt - .2)
                    s.cylinder((x + f[0] * a + u[0] * t0, y + f[1] * a + u[1] * t0, za),
                               (x + f[0] * a + u[0] * t1, y + f[1] * a + u[1] * t1, zb), .012, 4)
        # clock box on top, lit faces both ways
        zc = zt + .25 + .35
        with s.surface('BlackPaint'):
            s.obox((x, y, zc), (u[0] * .95, u[1] * .95, 0), (f[0] * .14, f[1] * .14, 0), (0, 0, .35))
        with s.surface('YellowPaint'):
            s.obox((x, y, zc + .37), (u[0] * .97, u[1] * .97, 0), (f[0] * .16, f[1] * .16, 0), (0, 0, .02))
        for sg in (-1, 1):
            face = (x + f[0] * .141 * sg, y + f[1] * .141 * sg, zc)
            uu = (u[0] * -sg, u[1] * -sg, 0)                       # reads left to right from that side
            with s.surface('LampAlways'):
                digits(s, '0' + ' ' + '00' + ' ' + '0', face, uu, (0, 0, 1), .38, .006)
                for dz in (-.08, .08):                                # colon after the minutes, point before the tenths
                    p = (face[0] + uu[0] * -.42 + f[0] * .003 * sg, face[1] + uu[1] * -.42 + f[1] * .003 * sg, zc + dz)
                    s.obox(p, (uu[0] * .025, uu[1] * .025, 0), (0, 0, .025), (f[0] * .003, f[1] * .003, 0))
                p = (face[0] + uu[0] * .42 + f[0] * .003 * sg, face[1] + uu[1] * .42 + f[1] * .003 * sg, zc - .17)
                s.obox(p, (uu[0] * .025, uu[1] * .025, 0), (0, 0, .025), (f[0] * .003, f[1] * .003, 0))
        # START banner under the truss, chequered border
        zb = zt - .55
        with s.surface('WhitePaint'):
            s.obox((x, y, zb), (u[0] * 1.6, u[1] * 1.6, 0), (f[0] * .02, f[1] * .02, 0), (0, 0, .28))
        for sg in (-1, 1):
            with s.surface('BlackPaint'):
                text(s, 'START', (x - f[0] * .021 * sg, y - f[1] * .021 * sg, zb - .12), (u[0] * sg, u[1] * sg, 0), (0, 0, 1), .26, .004)
            with s.surface('BlackPaint'):
                for k in range(16):
                    if k % 2 == 0:
                        a = -1.6 + .2 * k + .1
                        for zz in (zb + .24, zb - .24):
                            s.obox((x + u[0] * a - f[0] * .021 * sg, y + u[1] * a - f[1] * .021 * sg, zz),
                                   (u[0] * .1, u[1] * .1, 0), (f[0] * .003, f[1] * .003, 0), (0, 0, .04))
    for sg, z0 in zip((-1, 1), zl):
        px, py = x + u[0] * W * sg, y + u[1] * W * sg
        M.collider_box((px, py, (z0 + zt) / 2), (.45, .45, zt - z0 + .3), yaw=math.degrees(h), building='proving')
    M.light('spot', (x, y, zt - .3), dir=(0, 0, -1), range=10, outer=90, inner=60, intensity=150, color=(1, .95, .85),
            when='night')
    with M.piece('Gantry', 'Proving') as s, s.surface('LampLens'):
        s.obox((x, y, zt - .27), (u[0] * .3, u[1] * .3, 0), (f[0] * .1, f[1] * .1, 0), (0, 0, .03))


# -- spectator stand -----------------------------------------------------------------------------------------------------------
def stand(M):
    """Three tiers of timber benches on a galvanised frame, facing south over the start straight, a back rail, steps of
    0.12 m at the east end."""
    cx, cy = STAND['c']
    L2 = STAND['length'] / 2
    z0 = T0 + PT.height(cx, cy)
    rise, tread, n = STAND['rise'], STAND['tread'], STAND['tiers']
    yf = cy - n * tread / 2                     # front (south) edge
    with M.piece('Stand', 'Proving', interior=False, distance=600) as s:
        for k in range(n):
            ya, yb = yf + k * tread, yf + (k + 1) * tread
            zt = z0 + rise * (k + 1)
            with s.surface('Galvanised'):
                for x in (cx - L2, cx - L2 / 3, cx + L2 / 3, cx + L2):
                    s.box((x - .04, ya, z0), (x + .04, ya + .08, zt))
                    s.box((x - .04, yb - .08, z0), (x + .04, yb, zt))
                s.box((cx - L2, ya, zt - .1), (cx + L2, yb, zt - .04))
            with s.surface('Wood'):
                for j in range(3):
                    s.box((cx - L2, ya + .03 + j * .24, zt - .04), (cx + L2, ya + .03 + j * .24 + .2, zt))
                # seat plank on the back half of the tier
                s.box((cx - L2 + .1, yb - .34, zt + .26), (cx + L2 - .1, yb - .06, zt + .3))
            with s.surface('Galvanised'):
                for x in (cx - L2 + .3, cx, cx + L2 - .3):
                    s.box((x - .03, yb - .22, zt), (x + .03, yb - .16, zt + .26))
            M.collider_box((cx, (ya + yb) / 2, (z0 + zt) / 2 - .05), (STAND['length'], tread, zt - z0 + .1), building='proving')
        # back rail
        yb = yf + n * tread
        zt = z0 + rise * n
        with s.surface('Galvanised'):
            for x in (cx - L2, cx, cx + L2):
                s.box((x - .025, yb - .05, zt), (x + .025, yb, zt + .7))
            s.cylinder((cx - L2, yb - .025, zt + .7), (cx + L2, yb - .025, zt + .7), .025, 6)
    M.collider_box((cx, yb - .03, zt + .35), (STAND['length'], .08, .7), building='proving')
    xs = cx + L2 + .5
    steps = round(rise * n / .12)
    M.stair('StandSteps', [(xs, yf - 1.2, z0), (xs, yf - 1.2 + steps * .26, z0 + rise * n)], .9, interior=False)
    M.collider_box((xs, yf + n * tread / 2, z0 + rise * n - .05), (1.0, n * tread, .1), building='proving')


# -- map sign ---------------------------------------------------------------------------------------------------------------------
def map_sign(M, L_):
    """At the gate, beside the path: a 2 x 1.5 m board on two posts with the grounds drawn heads-up (the way you look
    as you arrive): fence, main loop, link, spurs, the station numbers, a red dot where you stand."""
    d = (-.75, -.66)                            # looking along the path's last stretch, south-west
    n_ = math.hypot(*d)
    d = (d[0] / n_, d[1] / n_)
    right = (d[1], -d[0])                        # the arriving walker's right
    sx, sy = GX - right[0] * 4.6 - d[0] * 1.5, GY - right[1] * 4.6 - d[1] * 1.5
    zg = T0 + PT.height(sx, sy)
    face = (-d[0], -d[1], 0)                     # the board faces the arriving walker
    u = (right[0], right[1], 0)
    W, H, zc = 1.0, .75, zg + 1.45
    scale = 1.45 / (2 * PT.SA)
    c = (PT.CX, PT.CY)

    def mp(px, py, off=.012):
        a = ((px - c[0]) * right[0] + (py - c[1]) * right[1]) * scale
        b = ((px - c[0]) * d[0] + (py - c[1]) * d[1]) * scale - .06
        return (sx + u[0] * a + face[0] * off, sy + u[1] * a + face[1] * off, zc + b)

    def line(s, pts, w):
        for p0, p1 in zip(pts, pts[1:]):
            q0, q1 = mp(*p0), mp(*p1)
            m = [(q0[i] + q1[i]) / 2 for i in range(3)]
            dv = [q1[i] - q0[i] for i in range(3)]
            ln = math.sqrt(sum(x * x for x in dv)) or 1e-6
            dv = [x / ln for x in dv]
            nv = (face[1] * dv[2] - face[2] * dv[1], face[2] * dv[0] - face[0] * dv[2], face[0] * dv[1] - face[1] * dv[0])
            s.obox(m, [x * (ln / 2 + w / 2) for x in dv], [x * w / 2 for x in nv], [x * .003 for x in face])

    with M.piece('MapSign', 'Proving', interior=False, distance=200) as s:
        with s.surface('Galvanised'):
            for k in (-.8, .8):
                s.box((sx + u[0] * k - .04, sy + u[1] * k - .04, zg - .4), (sx + u[0] * k + .04, sy + u[1] * k + .04, zc + H + .05))
        with s.surface('GreyPaint'):
            s.obox((sx - face[0] * .02, sy - face[1] * .02, zc), (u[0] * (W + .03), u[1] * (W + .03), 0), (0, 0, H + .03),
                   (face[0] * .02, face[1] * .02, 0))
        with s.surface('WhitePaint'):
            s.obox((sx + face[0] * .004, sy + face[1] * .004, zc), (u[0] * W, u[1] * W, 0), (0, 0, H), (face[0] * .004, face[1] * .004, 0))
        with s.surface('LeafGreen'):
            s.obox((sx + face[0] * .009, sy + face[1] * .009, zc + H - .1), (u[0] * W, u[1] * W, 0), (0, 0, .1), (face[0] * .002, face[1] * .002, 0))
        # Preserve the original islands when packing the shared Proving bake. The exporter drops this complete
        # lettering before writing the GLB. The replacement has its own UVs on the shared Signs atlas.
        with s.surface('PlasticWhite'):
            text(s, 'ROVER PROVING GROUNDS', (sx + face[0] * .011, sy + face[1] * .011, zc + H - .14), u, (0, 0, 1), .085, .003)
        with s.surface('BlackPaint'):
            ring = [(c[0] + PT.SA * .99 * math.cos(t * math.tau / 64), c[1] + PT.SB * .99 * math.sin(t * math.tau / 64)) for t in range(65)]
            line(s, ring, .006)
            for name, ln_ in L_.items():
                step = 10
                pts = ln_.q[::step] + ([ln_.q[0]] if ln_.closed else [ln_.q[-1]])
                line(s, pts, .022 if name == 'main' else .016)
        with s.surface('GreyPaint'):
            for name, cc, hh, _ in PT.HILLS[:2]:
                ring = [(cc[0] + 12 * math.cos(t * math.tau / 16), cc[1] + 12 * math.sin(t * math.tau / 16)) for t in range(17)]
                line(s, ring, .004)
        with s.surface('RedPaint'):
            p = mp(GX, GY, .014)
            s.cylinder((p[0] - face[0] * .004, p[1] - face[1] * .004, p[2]), (p[0] + face[0] * .004, p[1] + face[1] * .004, p[2]), .022, 10)
        from proving_track import STATIONS
        with s.surface('BlackPaint'):
            for num, (nm, t, side, _) in STATIONS.items():
                x, y, _ = L_[nm].at(t, side * (PT.WR + 9))
                digits(s, str(num), mp(x, y, .013), u, (0, 0, 1), .045, .002)
    proving_entrance.nameplate(M, (sx, sy, zc + H + .045), face, 2.12, .40, .008, .08)
    for k in (-.8, .8):
        M.collider_box((sx + u[0] * k, sy + u[1] * k, zg + 1.0), (.12, .12, 2.0), building='proving')
    M.collider_box((sx, sy, zc), (.06, 2.0, 1.5), yaw=math.degrees(math.atan2(face[1], face[0])), building='proving')


# -- flood masts --------------------------------------------------------------------------------------------------------------------
FLOOD_TARGETS = [('start', 'main', START), ('chicane', 'main', 323.0), ('garden', 'inner', 30.0), ('skills', 'outer', 45.0),
                 ('west hairpin', 'main', 118.0), ('hill climb', None, None)]


def floods(M, L_):
    """A mast for each place that is driven at night: the start, the chicane, the garden, the skills lane, the west
    hairpin, the hill climb; each stands 10 to 16 m off the track, clear of every track and boulder line, and aims its two
    lamps at its place."""
    allq = [p for ln in L_.values() for p in ln.q[::4]]
    lane_vector = lay.sub(LANE_END, (GX, GY))
    lane_length = math.dist((GX, GY), LANE_END)
    approach_end = lay.add(LANE_END, lay.mul(lane_vector, 1.5 / lane_length))
    approach_vector = lay.sub(approach_end, (GX, GY))
    approach_length_squared = lay.dot(approach_vector, approach_vector)
    for name, track, t in FLOOD_TARGETS:
        if track is None:
            tx, ty = (PT.LANE['start'][0] + PT.LANE['end'][0]) / 2, PT.LANE['start'][1]
        else:
            tx, ty, _ = L_[track].at(t)
        best = None
        for r in (11.0, 13.0, 15.0):
            for k in range(24):
                a = math.tau * k / 24
                x, y = tx + r * math.cos(a), ty + r * math.sin(a)
                clear = min(math.hypot(x - p[0], y - p[1]) for p in allq)
                along = max(0.0, min(1.0, lay.dot(lay.sub((x, y), (GX, GY)), approach_vector) / approach_length_squared))
                if math.dist((x, y), lay.lerp((GX, GY), approach_end, along)) < 4.5:
                    continue  # keep the entrance lane and terrain ramp clear of mast footings
                if clear < PT.WR + 3.0 or PT.ellipse(x, y) > .93:
                    continue
                g = float(PT.height(x, y))
                score = clear - abs(g) * 2 - r * .1
                if best is None or score > best[0]:
                    best = (score, x, y)
            if best:
                break
        _, x, y = best
        if name == 'skills':
            # The original position was in the eastern stunt landing corridor. Keep the target and light settings.
            x, y = -194.4, -332.57
        z = gz(x, y)
        yaw = math.degrees(math.atan2(ty - y, tx - x))
        M.place('FloodMast', (x, y, z), yaw)
        lx, ly = x + math.cos(math.radians(yaw)) * .3, y + math.sin(math.radians(yaw)) * .3
        tz = gz(tx, ty)
        M.light('spot', (lx, ly, z + 8.4), dir=(tx - lx, ty - ly, tz - z - 8.4), range=34, outer=75, inner=45,
                intensity=2600, color=(1, .93, .82), when='night')


# -- fence ----------------------------------------------------------------------------------------------------------------------
def fence(M):
    """A post-and-rail fence 1 m high just inside the ellipse's edge (where the ground has come back to zero), posts every
    3 m, two rails; a gap 26 m wide at the gate and the parking row, plus two 24 m stunt openings."""
    gate_c = (-236.0, -266.0)
    rx, ry = PT.SA * .985, PT.SB * .985
    half_open = OPENING / 2 + .06  # allow for the terminal posts themselves
    angles = []
    th = 0.0
    while th < math.tau:
        angles.append(th)
        # next post 3 m on
        dx, dy = -PT.SA * math.sin(th), PT.SB * math.cos(th)
        th += 3.0 / math.hypot(dx, dy)

    def at(angle):
        return (PT.CX + rx * math.cos(angle), PT.CY + ry * math.sin(angle))

    def stunt_open(p):
        return abs(p[1] - AXIS) < half_open - 1e-6

    # Insert terminal posts at the exact edges; no span or grouped collider may cross an opening.
    angles = [angle for angle in angles if not stunt_open(at(angle))]
    for y in (AXIS - half_open, AXIS + half_open):
        angle = math.asin((y - PT.CY) / ry)
        angles.extend((angle % math.tau, (math.pi - angle) % math.tau))
    angles.sort()
    pts = list(map(at, angles))
    open_ = [math.dist(p, gate_c) < 14.0 for p in pts]
    runs = []
    with M.piece('Fence', 'Proving', interior=False, distance=500, chunk=40) as s, s.surface('Galvanised'):
        run = []
        closed = []
        for i, p in enumerate(pts):
            q = pts[(i + 1) % len(pts)]
            mid = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2)
            closed.append(not (open_[i] or open_[(i + 1) % len(pts)] or stunt_open(mid)))
        for i, p in enumerate(pts):
            q = pts[(i + 1) % len(pts)]
            if open_[i]:
                continue
            z = gz(*p)
            end = not closed[i] or not closed[i - 1]
            s.box((p[0] - .04, p[1] - .04, z - .3), (p[0] + .04, p[1] + .04, z + (1.25 if end else 1.0)))
            if not closed[i]:
                if run:
                    runs.append(run)
                    run = []
                continue
            zq = gz(*q)
            for h in (.45, .9):
                s.beam((p[0], p[1], z + h), (q[0], q[1], zq + h), .035, .06, up=(0, 0, 1))
            run.append((p, q, z, zq))
        if run:
            runs.append(run)
    # Colliders cover at most four consecutive spans, never bridging an opening.
    for run in runs:
        for i in range(0, len(run), 4):
            part = run[i:i + 4]
            a, b = part[0][0], part[-1][1]
            z = sum(r[2] for r in part) / len(part)
            M.collider_box(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, z + .5), (math.dist(a, b), .3, 1.0),
                           yaw=math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])), building='proving')
