"""Track furniture of the proving grounds (module proving): delineator posts along the main loop and the link, tyre walls
and painted tyre stacks at the chicane, the start line, numbered station boards, the hill-climb lane's marking, the
skills lane on the outer spur (step blocks of 0.1, 0.2 and 0.3 m, a side-slope block, a fixed see-saw ramp, slalom
posts, a stop box) and the summit flag on its cairn.

Everything stands on proving_terrain.height; every sharp edge a rover meets is a box or a hull collider (the terrain is
smooth by design). Props built here: MarkerPost, SlalomPost, TyreStack, SpareWheel."""
import math

import proving_terrain as PT
from kit import layout as lay

T0 = lay.TERRAIN


def gz(x, y):
    return T0 + PT.height(x, y)


# -- lines ----------------------------------------------------------------------------------------------------------------------
class Line:
    """A smoothed track centre line with arc length, position and heading at s, and lateral offsets (left +)."""

    def __init__(self, q, closed):
        self.q = [tuple(p) for p in q]
        self.closed = closed
        self.s = [0.0]
        pts = self.q + ([self.q[0]] if closed else [])
        for a, b in zip(pts, pts[1:]):
            self.s.append(self.s[-1] + math.dist(a, b))
        self.length = self.s[-1]

    def at(self, t, off=0.0):
        """(x, y, heading rad) at arc length t, moved `off` to the left."""
        if self.closed:
            t %= self.length
        t = max(0.0, min(self.length - 1e-6, t))
        lo, hi = 0, len(self.s) - 1
        while hi - lo > 1:
            m = (lo + hi) // 2
            lo, hi = (m, hi) if self.s[m] <= t else (lo, m)
        n = len(self.q)
        a, b = self.q[lo % n], self.q[(lo + 1) % n] if self.closed else self.q[min(lo + 1, n - 1)]
        f = (t - self.s[lo]) / max(1e-9, self.s[lo + 1] - self.s[lo])
        h = math.atan2(b[1] - a[1], b[0] - a[0])
        x, y = a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f
        return x - math.sin(h) * off, y + math.cos(h) * off, h

    def nearest(self, x, y):
        k = min(range(len(self.q)), key=lambda i: (self.q[i][0] - x) ** 2 + (self.q[i][1] - y) ** 2)
        return self.s[k]


def lines():
    return {k: Line(q, c) for k, (q, c) in PT.centrelines().items()}


# -- props ----------------------------------------------------------------------------------------------------------------------
def tyre(s, c, r_out=.31, r_in=.19, w=.2, n=12, z0=0.0, simple=False):
    """A car tyre lying flat: tread and sidewalls with rounded shoulders, open middle (a torus-like ring); `simple`:
    square shoulders (for walls of many, seen from the track)."""
    if simple:
        s.revolve([(r_in, z0), (r_out, z0), (r_out, z0 + w), (r_in, z0 + w)], (c[0], c[1], 0), 'Z', n)
        return
    prof = [(r_in, z0 + .02), (r_in + .03, z0), (r_out - .03, z0), (r_out, z0 + .035), (r_out, z0 + w - .035), (r_out - .03, z0 + w),
            (r_in + .03, z0 + w), (r_in, z0 + w - .02)]
    s.revolve(prof, (c[0], c[1], 0), 'Z', n)


def build_props(M):
    with M.prop('MarkerPost', 'Proving', distance=180) as s:
        # flat-faced delineator, 0.8 m: white plastic, black band, a red reflector facing +x and an amber one facing -x
        with s.surface('PlasticWhite'):
            s.box((-.035, -.05, -.25), (.035, .05, .66))
        with s.surface('BlackPaint'):
            s.box((-.037, -.052, .66), (.037, .052, .8))
        with s.surface('RedPaint'):
            s.box((.035, -.03, .69), (.043, .03, .77))
        with s.surface('OrangePaint'):
            s.box((-.043, -.03, .69), (-.035, .03, .77))
    with M.prop('SlalomPost', 'Proving', distance=150) as s:
        with s.surface('RubberBlack'):
            s.box((-.15, -.15, 0), (.15, .15, .05))
        with s.surface('OrangePaint'):
            s.cylinder((0, 0, .05), (0, 0, .55), .022, 6)
        with s.surface('PlasticWhite'):
            s.cylinder((0, 0, .55), (0, 0, .75), .022, 6)
        with s.surface('OrangePaint'):
            s.cylinder((0, 0, .75), (0, 0, 1.0), .022, 6, r1=.012)
    with M.prop('TyreStack', 'Proving', distance=200) as s:
        # four car tyres, painted white and red in turn, a post through the middle holding them
        for k in range(4):
            with s.surface('WhitePaint' if k % 2 == 0 else 'RedPaint'):
                tyre(s, (0, 0), z0=k * .2, n=10)
        with s.surface('Galvanised'):
            s.cylinder((0, 0, -.2), (0, 0, .86), .025, 6)
    with M.prop('SpareWheel', 'Proving', distance=120) as s:
        # a rover wheel standing on its tread, axle along y: lugged tyre, spoked rim, hub
        R, w = .3, .18
        with s.surface('RubberBlack'):
            prof = [(.2, -w / 2 + .02), (.23, -w / 2), (R - .025, -w / 2), (R, -w / 2 + .03), (R, w / 2 - .03), (R - .025, w / 2),
                    (.23, w / 2), (.2, w / 2 - .02)]
            s.revolve(prof, (0, 0, R), 'Y', 14)
            for k in range(10):
                a = math.tau * k / 10
                c, sn = math.cos(a), math.sin(a)
                s.obox((c * (R + .008), 0, R + sn * (R + .008)), (c * .012, 0, sn * .012), (0, w * .42, 0), (-sn * .03, 0, c * .03))
        with s.surface('Aluminium'):
            s.revolve([(.02, -.07), (.2, -.07), (.2, .07), (.02, .07)], (0, 0, R), 'Y', 12)
        with s.surface('GreyPaint'):
            s.cylinder((0, -.09, R), (0, .09, R), .05, 8)


def text(s, body, origin, u, v, height, depth):
    """Raised lettering (geo.Shape.text) given in site axes; geo works in part axes (x up, y east, z north)."""
    def tp(p):
        return (p[2], p[0], p[1])
    return s.text(body, tp(origin), tp(u), tp(v), height, depth)


# -- digits ---------------------------------------------------------------------------------------------------------------------
SEG = {'0': 'abcdef', '1': 'bc', '2': 'abged', '3': 'abgcd', '4': 'fgbc', '5': 'afgcd', '6': 'afgedc', '7': 'abc',
       '8': 'abcdefg', '9': 'abcdfg'}


def digits(s, text, centre, u, v, height, depth=.006):
    """Stencil-like seven-segment figures standing `depth` off a face: centre of the text, u along the line, v up,
    n = u x v out of the face."""
    n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
    w, t = height * .55, height * .14
    pitch = w + height * .25
    x0 = -pitch * (len(text) - 1) / 2

    def P(a, b, c=0.0):
        return tuple(centre[i] + u[i] * a + v[i] * b + n[i] * c for i in range(3))

    def seg(a0, b0, a1, b1):
        c = P((a0 + a1) / 2, (b0 + b1) / 2, depth / 2)
        ha, hb = abs(a1 - a0) / 2 + t / 2, abs(b1 - b0) / 2 + t / 2
        s.obox(c, tuple(x * ha for x in u), tuple(x * hb for x in v), tuple(x * depth / 2 for x in n))

    for k, ch in enumerate(text):
        cx = x0 + k * pitch
        L, R, T, M_, B = cx - w / 2, cx + w / 2, height / 2, 0.0, -height / 2
        g = .06 * height
        for sg in SEG.get(ch, ''):
            if sg == 'a':
                seg(L + g, T, R - g, T)
            elif sg == 'g':
                seg(L + g, M_, R - g, M_)
            elif sg == 'd':
                seg(L + g, B, R - g, B)
            elif sg == 'b':
                seg(R, M_ + g, R, T - g)
            elif sg == 'c':
                seg(R, B + g, R, M_ - g)
            elif sg == 'f':
                seg(L, M_ + g, L, T - g)
            elif sg == 'e':
                seg(L, B + g, L, M_ - g)
        if ch == '°':
            seg(cx - w * .3, T - t * 1.2, cx - w * .3 + t * .2, T - t * 1.2)


def board(M, num, x, y, facing, height=1.25):
    """A numbered station board: white panel 0.7 x 0.5 on two posts, black figures, facing `facing` (rad)."""
    z = gz(x, y)
    u = (-math.sin(facing), math.cos(facing), 0)        # along the panel, left to right seen from the front
    f = (math.cos(facing), math.sin(facing), 0)
    with M.piece('Boards', 'Proving', interior=False, distance=300) as s:
        with s.surface('Galvanised'):
            for k in (-.27, .27):
                s.box((x + u[0] * k - .03, y + u[1] * k - .03, z - .3), (x + u[0] * k + .03, y + u[1] * k + .03, z + height + .27))
        with s.surface('WhitePaint'):
            s.obox((x + f[0] * .04, y + f[1] * .04, z + height), (u[0] * .36, u[1] * .36, 0), (0, 0, .26), (f[0] * .012, f[1] * .012, 0))
        with s.surface('BlackPaint'):
            digits(s, str(num), (x + f[0] * .052, y + f[1] * .052, z + height), u, (0, 0, 1), .32)
    M.collider_box((x, y, z + .7), (.12, .7, 1.5), yaw=math.degrees(facing))


# -- the track -------------------------------------------------------------------------------------------------------------------
# where things are on the main loop (m along it from its first point; see proving_terrain: whoops start 7 m in)
STATIONS = {   # number: (line, s, side (+1 left / -1 right of travel), what)
    1: ('main', 409.0, -1, 'start and finish'), 2: ('main', 4.0, -1, 'whoops'), 3: ('main', 58.0, -1, 'crest north'),
    4: ('main', 108.0, 1, 'west hairpin, banked'), 5: ('main', 182.0, -1, 'dip'), 6: ('link', 14.0, 1, 'link over the hill'),
    7: ('main', 258.0, 1, 'south hairpin, banked'), 8: ('main', 307.0, -1, 'chicane'), 9: ('inner', 5.0, 1, 'boulder garden'),
    10: ('outer', 6.0, 1, 'skills lane'), 11: ('main', 214.0, 1, 'hill climb'),
}
CHICANE = (311.0, 338.0)          # s on the main loop
START = 409.0


def delineators(M, L):
    """White posts along both edges, 0.9 m outside the running width: every 14 m on straights, 6 m in turns, none
    across the junctions, the chicane or the start (other things stand there)."""
    for name in ('main', 'link'):
        ln = L[name]
        t = 0.0
        while t < ln.length - (0 if ln.closed else 2):
            x, y, h = ln.at(t)
            x2, y2, h2 = ln.at(t + 3)
            turn = abs((h2 - h + math.pi) % math.tau - math.pi)
            step = 6.0 if turn > .12 else 14.0
            skip = name == 'main' and (CHICANE[0] - 4 < t < CHICANE[1] + 4 or abs(t - START) < 6)
            if not skip:
                for side in (-1, 1):
                    px, py, _ = ln.at(t, side * (PT.WR + .9))
                    if _away_from_junctions(L, name, px, py):
                        M.place('MarkerPost', (px, py, gz(px, py)), math.degrees(h) + (90 if side > 0 else -90), collider=False)
            t += step


def _away_from_junctions(L, own, x, y, r=PT.WR + 1.5):
    for k, ln in L.items():
        if k == own:
            continue
        if min(math.hypot(x - a, y - b) for a, b in ln.q[::2]) < r:
            return False
    return True


def chicane(M, L):
    """Tyre walls on the outside of each bend of the S, stacks of three bound by a belt, painted white and red, with
    painted tyre stacks at the walls' ends and cones at the apexes."""
    ln = L['main']
    t0, t1 = CHICANE
    with M.piece('TyreWalls', 'Proving', interior=False, distance=400) as s:
        for t_a, t_b, side in ((t0, t0 + 12.0, 1), (t0 + 14.0, t1, -1)):
            # outside of a right bend is the left (+1), then the other way
            pts = []
            t = t_a
            while t <= t_b:
                pts.append(ln.at(t, side * (PT.WR + .7)))
                t += .62
            for i, (x, y, h) in enumerate(pts):
                z = gz(x, y)
                for k in range(3):
                    with s.surface('WhitePaint' if (i + k) % 2 == 0 else 'RedPaint'):
                        tyre(s, (x, y), z0=z - .05 + k * .2, n=8, simple=True)
            # the belt round the wall's face, at mid height
            for a, b in zip(pts, pts[1:]):
                za, zb = gz(a[0], a[1]), gz(b[0], b[1])
                with s.surface('RubberBlack'):
                    for sg in (-1, 1):
                        ox, oy = -math.sin(a[2]) * .32 * sg, math.cos(a[2]) * .32 * sg
                        s.beam((a[0] + ox, a[1] + oy, za + .3), (b[0] + ox, b[1] + oy, zb + .3), .02, .12, up=(0, 0, 1))
            for a, b in zip(pts[::5], pts[5::5] + [pts[-1]]):
                if a is b:
                    continue
                za, zb = gz(a[0], a[1]), gz(b[0], b[1])
                c = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (za + zb) / 2 + .3)
                M.collider_box(c, (math.dist(a[:2], b[:2]) + .62, .64, .75), yaw=math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])),
                               building='proving')
            for end, d in ((pts[0], -.9), (pts[-1], .9)):          # a painted stack at each end of the wall
                x, y, h = end
                M.place('TyreStack', (x + math.cos(h) * d, y + math.sin(h) * d, gz(x, y) - .05), 0)
    for t, side in ((t0 + 6, -1), (t0 + 20, 1)):
        x, y, h = ln.at(t, side * (PT.WR - .3))
        M.place('Cone', (x, y, gz(x, y)), math.degrees(h))


def start_line(M, L):
    """A chequered band across the track at the start (two rows of 0.35 m squares), painted on 20 mm plates that follow the
    ground."""
    ln = L['main']
    with M.piece('StartLine', 'Proving', interior=False, distance=250, shadow=False) as s:
        n = int(2 * PT.WR / .35)
        for row in range(2):
            for k in range(n):
                off0 = -PT.WR + k * .35
                ta = START + row * .35
                corners = [ln.at(ta, off0), ln.at(ta, off0 + .35), ln.at(ta + .35, off0 + .35), ln.at(ta + .35, off0)]
                pts = [(x, y) for x, y, _ in corners]
                zs = [gz(x, y) for x, y in pts]
                with s.surface('WhitePaint' if (k + row) % 2 == 0 else 'BlackPaint'):
                    s.rings([[(x, y, z - .01) for (x, y), z in zip(pts, zs)], [(x, y, z + .012) for (x, y), z in zip(pts, zs)]])


def stations(M, L):
    for num, (name, t, side, _) in STATIONS.items():
        ln = L[name]
        x, y, h = ln.at(t, side * (PT.WR + 2.4))
        board(M, num, x, y, h + math.pi + (.35 if side > 0 else -.35))    # faces oncoming traffic, turned a little to the track


def hill_climb(M):
    """The marked lane up the link hill's west face: red and white posts every 2.5 m along both edges, a board at its foot
    with the grade (31 degrees) under the station number."""
    a, b = PT.LANE['start'], PT.LANE['end']
    L_ = math.dist(a, b)
    d = ((b[0] - a[0]) / L_, (b[1] - a[1]) / L_)
    n = (-d[1], d[0])
    hw = 2.6
    k = 0
    t = 0.0
    while t <= L_ + .01:
        for sg in (-1, 1):
            x, y = a[0] + d[0] * t + n[0] * hw * sg, a[1] + d[1] * t + n[1] * hw * sg
            M.place('MarkerPost', (x, y, gz(x, y)), math.degrees(math.atan2(d[1], d[0])) + 90 * sg, collider=False)
        t += 2.5
        k += 1
    x, y = a[0] - d[0] * 2.5 + n[0] * (hw + 1.4), a[1] - d[1] * 2.5 + n[1] * (hw + 1.4)
    z = gz(x, y)
    facing = math.atan2(-d[1], -d[0])
    u = (-math.sin(facing), math.cos(facing), 0)
    f = (math.cos(facing), math.sin(facing), 0)
    with M.piece('Boards', 'Proving', interior=False, distance=300) as s:
        with s.surface('Galvanised'):
            s.box((x - .03, y - .03, z - .3), (x + .03, y + .03, z + 1.55))
        with s.surface('YellowPaint'):
            s.obox((x + f[0] * .04, y + f[1] * .04, z + 1.2), (u[0] * .32, u[1] * .32, 0), (0, 0, .22), (f[0] * .012, f[1] * .012, 0))
        with s.surface('BlackPaint'):
            digits(s, '31°', (x + f[0] * .052, y + f[1] * .052, z + 1.2), u, (0, 0, 1), .24)
    M.collider_cylinder((x, y, z - .2), (x, y, z + 1.5), .06, building='proving')


def skills_lane(M, L):
    """The outer spur's skills lane on flat ground, in the order a driver meets them: step blocks of 0.1, 0.2 and
    0.3 m (each a concrete block across the left half of the lane, hazard-painted edges), the side-slope block (one side
    of the rover up 0.45 m over 2.4 m, 6 m long), the fixed see-saw ramp (up 1:4 to a 0.5 m deck, down again), six slalom
    posts 4 m apart, and the stop box (a painted box with a white stop line)."""
    ln = L['outer']
    with M.piece('Skills', 'Proving', interior=False, distance=400) as s:
        t = 12.0
        for hgt in (.1, .2, .3):
            x, y, h = ln.at(t, 1.6)
            z = gz(x, y)
            u, v = (math.cos(h), math.sin(h)), (-math.sin(h), math.cos(h))
            ex, ey = (u[0] * .7, u[1] * .7, 0), (v[0] * 1.8, v[1] * 1.8, 0)
            with s.surface('Concrete'):
                s.obox((x, y, z + (hgt - .3) / 2), ex, ey, (0, 0, (hgt + .3) / 2))
            with s.surface('HazardPaint'):
                for sg in (-1, 1):
                    s.obox((x + u[0] * .69 * sg, y + u[1] * .69 * sg, z + hgt - .04), (u[0] * .015, u[1] * .015, 0), ey, (0, 0, .045))
            M.collider_box((x, y, z + (hgt - .3) / 2), (1.4, 3.6, hgt + .3), yaw=math.degrees(h), building='proving')
            t += 5.0
        # side slope: a hull from the lane's right edge (flush) up to 0.45 m at its middle line, 6 m long
        x, y, h = ln.at(t + 3.0, -.4)
        z = gz(x, y)
        u, v = (math.cos(h), math.sin(h)), (-math.sin(h), math.cos(h))
        pts = []
        for a in (-3.0, 3.0):
            for b, top in ((-1.5, 0.0), (.9, .45), (1.3, .45)):
                px, py = x + u[0] * a + v[0] * b, y + u[1] * a + v[1] * b
                pts += [(px, py, z + top + .002), (px, py, z - .3)]
        with s.surface('Concrete'):
            s.hull(pts)
        M.collider_hull(pts, building='proving')
        t += 9.0
        # see-saw-like ramp, fixed: 2 m up, 2 m deck, 2 m down, 2.4 m wide, on the lane's middle
        x, y, h = ln.at(t + 3.0, 0.0)
        z = gz(x, y)
        u, v = (math.cos(h), math.sin(h)), (-math.sin(h), math.cos(h))
        prof = [(-3.0, 0.0), (-1.0, .5), (1.0, .5), (3.0, 0.0)]
        for (a0, z0), (a1, z1) in zip(prof, prof[1:]):
            pts = [(x + u[0] * a + v[0] * b, y + u[1] * a + v[1] * b, z + zz) for a, zz in ((a0, z0), (a1, z1)) for b in (-1.2, 1.2)]
            pts += [(p[0], p[1], z - .2) for p in pts]
            with s.surface('GreyPaint' if a0 != -1.0 else 'TreadPlate'):
                s.hull(pts)
            M.collider_hull(pts, building='proving')
        with s.surface('YellowPaint'):                   # kerb rails along the deck's edges
            for b in (-1.25, 1.25):
                p0 = (x + u[0] * -1 + v[0] * b, y + u[1] * -1 + v[1] * b, z + .53)
                p1 = (x + u[0] * 1 + v[0] * b, y + u[1] * 1 + v[1] * b, z + .53)
                s.beam(p0, p1, .06, .06, up=(0, 0, 1))
        t += 9.0
    for k in range(6):
        x, y, h = ln.at(t + k * 4.0, 1.3 if k % 2 else -1.3)
        M.place('SlalomPost', (x, y, gz(x, y)), 0, collider=False)
        M.collider_cylinder((x, y, gz(x, y)), (x, y, gz(x, y) + 1.0), .05, building='proving')
    t += 6 * 4.0 + 4.0
    # stop box: 3 x 4 m outline 0.12 m wide, stop line across its far end
    x, y, h = ln.at(t, 0.0)
    u, v = (math.cos(h), math.sin(h)), (-math.sin(h), math.cos(h))
    with M.piece('StopBox', 'Proving', interior=False, distance=200, shadow=False) as s:
        def strip(a0, b0, a1, b1, surf):
            pts = [(x + u[0] * a + v[0] * b, y + u[1] * a + v[1] * b) for a, b in ((a0, b0), (a1, b0), (a1, b1), (a0, b1))]
            with s.surface(surf):
                s.rings([[(px, py, gz(px, py) - .01) for px, py in pts], [(px, py, gz(px, py) + .012) for px, py in pts]])
        strip(-2.0, -1.5, 2.0, -1.38, 'YellowPaint')
        strip(-2.0, 1.38, 2.0, 1.5, 'YellowPaint')
        strip(-2.0, -1.5, -1.88, 1.5, 'YellowPaint')
        strip(1.7, -1.5, 2.0, 1.5, 'WhitePaint')
    for sg in (-1, 1):
        px, py = x + u[0] * 2.0 + v[0] * 2.1 * sg, y + u[1] * 2.0 + v[1] * 2.1 * sg
        M.place('Cone', (px, py, gz(px, py)), 0)


def summit_flag(M):
    """On the summit's top: a cairn of stones and a 4 m flag pole with an orange flag in a breeze."""
    c = PT.HILLS[1][1]
    x, y = c[0], c[1]
    z = gz(x, y)
    with M.piece('SummitFlag', 'Proving', interior=False, distance=600) as s:
        with s.surface('Galvanised'):
            s.cylinder((x, y, z - .3), (x, y, z + 4.0), .035, 8, r1=.025)
            s.cylinder((x, y, z + 4.0), (x, y, z + 4.07), .045, 8)
        with s.surface('OrangePaint'):
            # a flag 1.2 x 0.8 m in two gentle folds, 15 mm thick, flying to the east-north-east
            a = math.radians(20)
            pts = []
            for k in range(7):
                f = k / 6
                w = .07 * math.sin(f * math.tau * 1.2)
                px, py = x + math.cos(a) * 1.2 * f - math.sin(a) * w, y + math.sin(a) * 1.2 * f + math.cos(a) * w
                pts.append((px, py))
            loops = []
            for zz in (z + 3.15, z + 3.95):
                loops.append([(px, py, zz) for px, py in pts])
            nx, ny = -math.sin(a) * .0075, math.cos(a) * .0075
            front = [[(p[0] + nx, p[1] + ny, p[2]) for p in loops[0]], [(p[0] + nx, p[1] + ny, p[2]) for p in loops[1]]]
            back = [[(p[0] - nx, p[1] - ny, p[2]) for p in loops[0]], [(p[0] - nx, p[1] - ny, p[2]) for p in loops[1]]]
            # a closed thin solid: ring of (bottom front, top front, top back, bottom back) carried along the flag
            ring = [[front[0][i], front[1][i], back[1][i], back[0][i]] for i in range(len(pts))]
            s.rings(ring)
        with s.surface('Sandstone'):
            import random
            rng = random.Random(5)
            for k in range(9):
                a = math.tau * k / 9
                r = .35 + rng.uniform(-.05, .1)
                sz = rng.uniform(.16, .26)
                px, py = x + r * math.cos(a), y + r * math.sin(a)
                s.hull([(px + sz * rng.uniform(-.5, .5), py + sz * rng.uniform(-.5, .5), z + sz * rng.uniform(-.2, .55)) for _ in range(9)])
            for k in range(4):
                a = math.tau * k / 4 + .4
                sz = .2
                px, py = x + .17 * math.cos(a), y + .17 * math.sin(a)
                s.hull([(px + sz * rng.uniform(-.5, .5), py + sz * rng.uniform(-.5, .5), z + .2 + sz * rng.uniform(-.2, .55)) for _ in range(9)])
    M.collider_cylinder((x, y, z - .2), (x, y, z + .55), .6, building='proving')
    M.collider_cylinder((x, y, z), (x, y, z + 4.0), .04, building='proving')
