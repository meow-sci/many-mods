"""WheelEarthBaja: an airless desert racing wheel, 1.24 m skin, 0.50 m wide.

Built like the airless tyres that exist (Michelin X Tweel UTV and SSL, Uptis): a steel-hard centre, a hub band clamped on
its rim, a fan of thin curved spokes that hang the load from a stiff shear belt, and an ordinary off-road tread vulcanised
onto the belt. Load path, inside out: ten hub bolts into the motor's flange, a machined centre with eight I-section spokes, the
rim barrel, two bolted clamp rings that grip the urethane hub band, cord-reinforced polyurethane spokes bonded into elastomer shoes on the
band and on the belt's liner, the laminated shear belt, the rubber.

The leaves stand in two rows that bow opposite ways, so that the wheel neither steers nor winds up under load. Between
the rows a urethane bump ring on the rim takes over after 165 mm of travel.

Wheel: tyre, belt, leaves and their shoes. Inner: hub band, bump ring, clamp rings, rim, centre, fasteners.
"""
import math

from baja_kit import TAU, Kit, add, lerp, polar

DEG = math.pi / 180


class EarthBaja:
    BELT, STOP = ('Urethane', 'Shear', 'Casing'), ('Urethane', 'Rim', 'Clamp')      # what baja_measure.py calls belt and bump stop
    SURFACES = ['Tread', 'Lug', 'Casing', 'Shear', 'Urethane', 'Leaf', 'Rim', 'Centre', 'Clamp', 'Bolt', 'Cap']
    PREVIEW = dict(Tread='#2b2b2d', Lug='#2b2b2d', Casing='#242426', Shear='#4a4538', Urethane='#1f1f22', Leaf='#8a8566',
                   Rim='#8f9296', Centre='#b9bcc0', Clamp='#b08a45', Bolt='#c0c2c4', Cap='#3a3b3e')
    UNITS = 40                    # tread units round the tyre, each two block pitches long
    LINER_R, BAND_R = .556, .365  # the leaves span between these
    LEAVES = 34                   # a row
    BUMP_R = .378

    def __init__(self, p):
        self.R, self.W = p['diameter'] / 2, p['width']
        self.hg = p['grousers'][1]
        self.tyre, self.inner = Kit(11), Kit(12)

    def crown(self, x):
        """Skin radius across the width: 15 mm lower at 0.36 of the width."""
        a = abs(x) / (.36 * self.W)
        return self.R - .015 * (a * a if a < 1 else 2 * a - 1)

    # -- tread -------------------------------------------------------------------------------------------------------
    # One tread unit of the right half, millimetres: along the tyre (97.4 long) and out from the centre line. Four
    # interlocking blocks, none of them a rectangle, with 9 mm grooves; the notches are the biting edges.
    UNIT = 97.4
    BLOCKS = [
        [(2, 9), (22, 3), (43, 11), (43, 29), (35, 36), (40, 61), (22, 70), (2, 58), (2, 42), (10, 35), (2, 27)],
        [(53, 3), (77, 8), (90, 17), (90, 44), (76, 52), (76, 66), (56, 60), (52, 43), (59, 34)],
        [(27, 81), (46, 72), (62, 70), (71, 79), (68, 99), (75, 108), (70, 157), (30, 155), (26, 119), (34, 110)],
        [(84, 78), (98, 70), (112, 79), (115, 97), (107, 105), (115, 114), (112, 139), (81, 137), (84, 116)],
    ]

    def units(self):
        """(start angle, angular length) of each unit: three lengths in an irregular order, as real treads have against hum."""
        order = [0, 1, 2, 1, 0, 2, 2, 1, 0, 0, 1, 2, 0, 2, 1, 1, 0, 2, 1, 2, 0, 1, 1, 2, 0, 0, 2, 1, 2, 1, 0, 2, 0, 1, 1, 0, 2, 2, 1, 0]
        size = [(.95, 1., 1.05)[o] for o in order]
        k = TAU / sum(size)
        t = 0.
        for s in size:
            yield t, s * k
            t += s * k

    def tread(self):
        K = self.tyre
        for side in (1, -1):
            for t0, dt in self.units():
                t0 = t0 + (0. if side > 0 else .27 * dt)
                ang = lambda u: t0 + side * u / (self.UNIT / 1000.) * dt
                K.slot = 'Tread'
                for shape in self.BLOCKS:
                    K.piece()
                    pts = [(u / 1000., v / 1000.) for u, v in shape]
                    lift = K.rng.uniform(-.0005, .0003)              # moulds and wear leave no two blocks level
                    # (u, x) turns with the side: the left half is the right half turned round, so the tread has no direction
                    at = lambda u, v, h: polar(self.crown(v) + h, side * v, ang(u))
                    K.block(pts, at, self.hg + lift, chamfer=.0016)
                    self.count += 1
                K.slot = 'Lug'
                for q, (u, w, end) in enumerate(((33.5, 33., .594), (82., 30., .604))):
                    self.lug(side, ang, u / 1000., w / 1000., end, .167 if q == 0 else .149)
                # stone ejectors: low bars on the floor of the centre groove and of the groove inboard of the lugs
                K.slot = 'Casing'
                for u, v, lu, lv in ((77., 126., 3.6, 13.),):
                    K.piece()
                    at = lambda a, b, h: polar(self.crown(b) + h, side * b, ang(a))
                    K.block([(u / 1e3 - lu / 2e3, v / 1e3 - lv / 1e3), (u / 1e3 + lu / 2e3, v / 1e3 - lv / 1e3),
                             (u / 1e3 + lu / 2e3, v / 1e3 + lv / 1e3), (u / 1e3 - lu / 2e3, v / 1e3 + lv / 1e3)], at, .0065,
                            chamfer=.0008, draft=.001)

    def lug(self, side, ang, u, w, end, x0):
        """A shoulder lug: from the tread over the shoulder and down onto the sidewall, thinning as it goes."""
        K = self.tyre
        K.piece()
        c = self.crown
        # (outer x, outer r, inner x, inner r, width factor, skew along the tyre in metres)
        st = [(x0 + .001, c(x0) + self.hg, x0 - .001, c(x0) - .003, .94, .000),
              (.2295, c(.2295) + self.hg, .220, c(.220) - .004, 1., -.007),
              (.2455, .6065, .2350, .592, .97, -.009),
              (.2492, lerp(end, .6065, .35), .2405, .586, .93, -.0095),
              (.2478, end - .004, .2440, end - .010, .84, -.010)]
        ch = .0016
        rings, locs = [], []
        mid = u + w / 2
        run = 0.
        for i, (xo, ro, xi, ri, f, skew) in enumerate(st):
            if i:
                run += math.hypot(xo - st[i - 1][0], ro - st[i - 1][1])
            hw = w / 2 * f
            deep = math.hypot(xo - xi, ro - ri)
            hb = hw + min(.0022, deep * .12)
            nx, nr = (xo - xi) / deep, (ro - ri) / deep
            cut = min(ch, deep * .4)
            side_pt = (xo - nx * cut, ro - nr * cut)
            row = [(-hb, xi, ri), (hb, xi, ri), (hw, *side_pt), (hw - cut, xo, ro), (-hw + cut, xo, ro), (-hw, *side_pt)]
            rings.append([polar(r, side * x, ang(mid + skew + a)) for a, x, r in row])
            # depth: 0 at the foot, the lug's height at its top
            locs.append([(a, .160 + run, 0. if q < 2 else self.hg - (0. if q in (3, 4) else cut)) for q, (a, _, _) in enumerate(row)])
        K.sweep(rings, locs, kinds=[9., 2., 1., 0., 1., 2.], cap_kind=2., strips=[(0, 1, .15), (1, 5, 1.)])
        self.count += 1

    # -- casing, belt, liner ----------------------------------------------------------------------------------------
    def casing(self):
        K = self.tyre
        c = self.crown
        K.slot = 'Casing'
        K.piece()
        half = [(.2405, .5735), (.2458, .5760), (.2472, .5795), (.2472, .5930), (.2420, .5980), (.2300, c(.234)), (.15, c(.15)), (.07, c(.07))]
        loop = half + [(-x, r) for x, r in half[::-1]]
        n = len(loop)
        # strips: outboard sidewall, tread floor, inboard sidewall, the face bonded to the belt
        K.revolve(loop, 72, bands=[0, 5, 10, n - 1], hidden=[n - 1], kinds=[3.] * 5 + [0.] * 5 + [3.] * 5 + [9.],
                  dense={0: 1.9, 10: 1.9})
        K.slot = 'Shear'
        K.piece()
        K.revolve([(-.2412, .5615), (.2412, .5615), (.2412, .5742), (-.2412, .5742)], 72, bands=[1, 2, 3], hidden=[0, 2],
                  kinds=[9., 1., 9., 1.])
        K.slot = 'Urethane'
        K.piece()
        L = self.LINER_R
        K.revolve([(.2360, L + .0065), (-.2360, L + .0065), (-.2380, L + .004), (-.2365, L + .001), (-.2340, L), (.2340, L),
                   (.2365, L + .001), (.2380, L + .004)], 72, bands=[0, 1, 4, 5], hidden=[0])

    # -- leaves -----------------------------------------------------------------------------------------------------
    def leaf_line(self, f, way):
        """(radius, angle) of a leaf's middle line at f = 0 (hub band) to 1 (belt): it leaves both ends almost radially and
        bows to one side between them, so that it buckles that way when the belt comes in."""
        r = lerp(self.BAND_R - .004, self.LINER_R + .003, f)
        bow = .036 * math.sin(math.pi * f) ** 1.25
        lean = .020 * (f - .5)
        return r, way * (bow + lean) / r

    def leaf_steps(self, spans=8):
        """Stations along a spoke at equal turns of its curve: the fewest that keep its outline smooth."""
        n = 400
        pts = [(r * math.sin(t), r * math.cos(t)) for r, t in (self.leaf_line(i / n, 1.) for i in range(n + 1))]
        way = [math.atan2(b[0] - a[0], b[1] - a[1]) for a, b in zip(pts, pts[1:])]
        run = [0.]
        for a, b in zip(way, way[1:]):
            run.append(run[-1] + abs(b - a) + .12 / n)                       # a little weight on plain length
        out, k = [0.], 1
        for i, s in enumerate(run):
            if k < spans and s >= run[-1] * k / spans:
                out.append((i + .5) / n)
                k += 1
        return out + [1.]

    def leaves(self):
        K = self.tyre
        steps = self.leaf_steps()                       # the same stations as the light spoke, so that its maps fit it
        for row, way in ((1, 1.), (-1, -1.)):
            for i in range(self.LEAVES):
                a0 = TAU * (i + (0. if row > 0 else .5)) / self.LEAVES
                K.slot = 'Leaf'
                K.piece()
                rings, locs = [], []
                run = 0.
                prev = None
                for f in steps:
                    r, t = self.leaf_line(f, way)
                    (ra, ta), (rb, tb) = self.leaf_line(max(f - .02, 0.), way), self.leaf_line(min(f + .02, 1.), way)
                    dr, ds = rb - ra, (tb - ta) * r
                    k = math.hypot(dr, ds)
                    nr, ns = -ds / k, dr / k                                     # normal of the leaf, in the wheel's plane
                    th = lerp(.0032, .0046, abs(2 * f - 1) ** 2.2)                # half thickness: thicker at the roots
                    waist = .010 * math.sin(math.pi * f) ** 1.5
                    x0, x1 = .030 + waist * .5, .2225 - waist
                    ch = .0011
                    row_pts = [(x0, -th), (x1 - ch, -th), (x1, -th + ch), (x1, th - ch), (x1 - ch, th), (x0, th)]
                    pt = (r * math.cos(t), r * math.sin(t))
                    if prev:
                        run += math.dist(pt, prev)
                    prev = pt
                    ring = []
                    for x, h in row_pts:
                        rr, tt = r + nr * h, a0 + t + ns * h / r
                        ring.append(polar(rr, row * x, tt))
                    rings.append(ring)
                    locs.append([(run, x - .126, h) for x, h in row_pts])
                K.sweep(rings, locs, kinds=[0., 1., 1., 1., 0., 1.], cap_hidden=(True, True))
                # Elastomer shoes the leaf ends are bonded into, moulded with band and liner.
                K.slot = 'Urethane'
                for f0, base_r, top, out in ((0., self.BAND_R, .0128, 1.), (1., self.LINER_R, .0128, -1.)):
                    K.piece()
                    r1 = base_r + out * top
                    f1 = (r1 - (self.BAND_R - .004)) / (self.LINER_R + .003 - self.BAND_R + .004)
                    tb, tt = self.leaf_line(f0, way)[1], self.leaf_line(f1, way)[1]
                    prof = [(base_r - out * .003, tb - .0190 / base_r), (base_r - out * .003, tb + .0190 / base_r),
                            (base_r + out * .0035, tb + .0135 / base_r), (r1, tt + .0074 / r1), (r1, tt - .0074 / r1),
                            (base_r + out * .0035, tb - .0135 / base_r)]
                    ends = [(.0270, .80), (.2262, .80)]
                    rings = []
                    for x, s in ends:
                        rings.append([polar(r, row * x,
                                            a0 + t) for q, (r, t) in enumerate(prof)])
                    K.sweep(rings, kinds=[9., 0., 0., 0., 0., 0.], density=.8)

    # -- inner ------------------------------------------------------------------------------------------------------
    def rim(self):
        K = self.inner
        B = self.BAND_R
        K.slot = 'Urethane'
        K.piece()
        K.revolve([(-.2300, B - .003), (-.2270, B), (.2270, B), (.2300, B - .003), (.2300, .3440), (-.2300, .3440)], 72,
                  bands=[0, 3, 5], hidden=[4])
        K.piece()                                                               # bump ring between the rows
        b = self.BUMP_R
        K.revolve([(-.0215, B - .002), (-.0205, b - .006), (-.0140, b - .001), (-.0110, b), (.0110, b), (.0140, b - .001),
                   (.0205, b - .006), (.0215, B - .002)], 72, bands=[0, 7], hidden=[7])
        K.slot = 'Clamp'
        for sg in (1, -1):
            K.piece()
            loop = [(.2290, .3300), (.2290, .3722), (.2375, .3722), (.2395, .3702), (.2395, .3385), (.2375, .3300)]
            K.revolve([(sg * x, r) for x, r in loop], 96 if sg > 0 else 72, bands=[1, 5], hidden=[5], drop=[])
        K.slot = 'Rim'
        K.piece()
        # The barrel: bead lands at both ends, a drop between them, turned from one ring.
        K.revolve([(-.2310, .3455), (.2310, .3455), (.2340, .3425), (.2340, .3240), (.2310, .3215), (.2020, .3215), (.1880, .3290),
                   (.1300, .3290), (.1220, .3215), (.0560, .3215), (.0480, .3290), (-.1900, .3290), (-.2030, .3215), (-.2310, .3215),
                   (-.2340, .3240), (-.2340, .3425)], 72, bands=[0, 1, 4, 9, 13], hidden=[0])
        K.slot = 'Bolt'
        for sg in (1, -1):
            for i in range(32):
                K.piece()
                K.hexhead(polar(.3560, sg * .2395, TAU * (i + .5) / 32), (sg, 0., 0.), .0076, phase=i * .7)

    PILOT_R = .0480
    HUB_X = -.04                                   # the motor's side of the hub, the part's origin

    def front(self, r):
        """Outboard face of the centre: flat round the hub, then dished outward to the rim."""
        f = min(max((r - .118) / (.3230 - .118), 0.), 1.)
        return -.006 + .100 * (f * f * (3 - 2 * f) * .55 + f * .45)

    def centre(self):
        K = self.inner
        K.slot = 'Centre'
        K.piece()
        K.windows(8, .112, .3235, self.front, lambda r: lerp(.030, .024, (r - .11) / .21), (.146, .300, .046, .017), lip=.0085,
                  pocket=.0055, per=11, density=1.7)
        K.piece()
        # Hub: a turned boss, the bore under the cap.
        hx = self.HUB_X
        # The motor's flange seats on the flat face at the part's origin; its spigot enters the bore (baja_wheels.json, envelope).
        K.revolve([(.0020, .1160), (.0040, .1140), (.0040, .0560), (.0010, .0530), (-.0100, .0530), (-.0100, self.PILOT_R),
                   (hx + .0020, self.PILOT_R), (hx, self.PILOT_R + .0020), (hx, .1135), (hx + .0025, .1160)], 36, bands=[0, 3, 6, 9], cuts=2)
        K.slot = 'Cap'
        K.piece()
        K.revolve([(-.0110, .0020), (-.0110, .0525), (.0090, .0510), (.0120, .0480), (.0135, .0300), (.0135, .0020)], 24, bands=[1, 5, 0],
                  hidden=[0, 5], cuts=1, drop=[0])
        K.slot = 'Bolt'
        for i in range(10):                         # hub bolts into the motor's flange
            K.piece()
            K.hexhead(polar(.0870, .0040, TAU * i / 10), (1, 0, 0), .0142, .0130, phase=i * .7)
        for i in range(6):
            K.piece()
            K.hexhead(polar(.0405, .0125, TAU * (i + .5) / 6), (1, 0, 0), .0044, .0036, phase=i * .7)

    # -- the light mesh: what the game draws. build() stays the source its maps are baked from ---------------------------
    # Both use the same steps round every ring and along every spoke: where the outlines differ, rays pass each other by.
    # Light surface: (the detailed surfaces it reads, how far outside it the rays start, how far they reach), millimetres.
    BAKE = dict(Tread=(('Tread', 'Casing'), 2., 30.), Lug=(('Lug', 'Casing'), 3., 24.), Casing=(('Casing',), 8., 16.), Shear=(('Shear',), 1., 5.),
                Urethane=(('Urethane',), 2.5, 9.), Leaf=(('Leaf',), 1.5, 4.5), Rim=(('Rim',), 3., 9.), Centre=(('Centre',), 4., 13.),
                Clamp=(('Clamp',), 1.5, 5.), Bolt=(('Bolt',), 2., 6.), Cap=(('Cap',), 2., 8.))
    SWAP = dict(Tread=('Casing', 'Floor'))              # the floor seen through a notch is in deep shade
    FLAT = ('Tread', 'Bolt')
    # The same four blocks without the notches in their flanks: those are dark floor in the maps.
    LIGHT_BLOCKS = [
        [(2, 9), (22, 3), (43, 11), (43, 29), (40, 61), (22, 70), (2, 58)],
        [(53, 3), (77, 8), (90, 17), (90, 44), (76, 66), (56, 60), (52, 43)],
        [(27, 81), (62, 70), (71, 79), (75, 108), (70, 157), (30, 155), (26, 119)],
        [(84, 78), (98, 70), (112, 79), (115, 106), (112, 139), (81, 137)],
    ]

    def light(self):
        self.tyre, self.inner = Kit(11), Kit(12)
        K, c, L, B, b = self.tyre, self.crown, self.LINER_R, self.BAND_R, self.BUMP_R
        # casing, belt, liner
        K.slot = 'Casing'
        K.piece()
        half = [(.2405, .5735), (.2472, .5785), (.2472, .5935), (.2300, c(.234)), (.14, c(.14))]
        K.revolve(half + [(0., c(0.))] + [(-x, r) for x, r in half[::-1]], 72, bands=[0, 3, 7, 10], hidden=[10], dense={0: 1.9, 7: 1.9})
        K.slot = 'Shear'
        K.piece()
        K.revolve([(-.2412, .5615), (.2412, .5615), (.2412, .5742), (-.2412, .5742)], 72, bands=[1, 2, 3], hidden=[0, 2])
        K.slot = 'Urethane'
        K.piece()
        K.revolve([(.2375, L + .0065), (-.2375, L + .0065), (-.2375, L), (.2375, L)], 72, bands=[0, 1, 2, 3], hidden=[0])
        # tread
        for side in (1, -1):
            for t0, dt in self.units():
                t0 = t0 + (0. if side > 0 else .27 * dt)
                ang = lambda u: t0 + side * u / (self.UNIT / 1000.) * dt
                K.slot = 'Tread'
                for shape in self.LIGHT_BLOCKS:
                    K.piece()
                    K.prism([(u / 1000., v / 1000.) for u, v in shape], lambda u, v, h: polar(c(v) + h, side * v, ang(u)), self.hg)
                K.slot = 'Lug'
                for u, w, end, x0 in ((.0335, .033, .594, .167), (.082, .030, .604, .149)):
                    K.piece()
                    st = [(x0 + .001, c(x0) + self.hg, x0 - .001, c(x0) - .003, .94, .000),
                          (.2295, c(.2295) + self.hg, .220, c(.220) - .004, 1., -.007),
                          (.2478, .6055, .2370, .5890, .96, -.009), (.2486, end - .004, .2440, end - .010, .85, -.010)]
                    rings = []
                    for xo, ro, xi, ri, f, skew in st:
                        hw = w / 2 * f
                        hb = hw + min(.0022, math.hypot(xo - xi, ro - ri) * .12)
                        rings.append([polar(r, side * x, ang(u + w / 2 + skew + a)) for a, x, r in
                                      ((-hb, xi, ri), (hb, xi, ri), (hw, xo, ro), (-hw, xo, ro))])
                    K.sweep(rings, kinds=[9., 0., 0., 0.], strips=[(0, 1, .15), (1, 3, 1.)])
        # spokes and their shoes
        for row, way in ((1, 1.), (-1, -1.)):
            for i in range(self.LEAVES):
                a0 = TAU * (i + (0. if row > 0 else .5)) / self.LEAVES
                K.slot = 'Leaf'
                K.piece()
                rings = []
                for f in self.leaf_steps():
                    r, t = self.leaf_line(f, way)
                    (ra, ta), (rb, tb) = self.leaf_line(max(f - .02, 0.), way), self.leaf_line(min(f + .02, 1.), way)
                    dr, ds = rb - ra, (tb - ta) * r
                    k = math.hypot(dr, ds)
                    th = lerp(.0032, .0046, abs(2 * f - 1) ** 2.2)
                    waist = .010 * math.sin(math.pi * f) ** 1.5
                    x0, x1 = .030 + waist * .5, .2225 - waist
                    rings.append([polar(r - ds / k * h, row * x, a0 + t + dr / k * h / r) for x, h in ((x0, -th), (x1, -th), (x1, th), (x0, th))])
                K.sweep(rings, cap_hidden=(True, True))
                K.slot = 'Urethane'
                for f0, base_r, out in ((0., B, 1.), (1., L, -1.)):
                    K.piece()
                    r1 = base_r + out * .0128
                    tb, tt = self.leaf_line(f0, way)[1], self.leaf_line((r1 - (B - .004)) / (L + .003 - B + .004), way)[1]
                    prof = [(base_r - out * .003, tb - .0190 / base_r), (base_r - out * .003, tb + .0190 / base_r),
                            (r1, tt + .0078 / r1), (r1, tt - .0078 / r1)]
                    K.sweep([[polar(r, row * x, a0 + t) for r, t in prof] for x in (.0270, .2262)], kinds=[9., 0., 0., 0.], density=.8)
        # hub band, bump ring, clamp rings, rim
        K = self.inner
        K.slot = 'Urethane'
        K.piece()
        K.revolve([(-.2300, B), (.2300, B), (.2300, .3440), (-.2300, .3440)], 72, bands=[0, 1], hidden=[1, 2, 3])
        K.piece()
        K.revolve([(-.0215, B - .002), (-.0185, b), (.0185, b), (.0215, B - .002)], 72, bands=[0, 3], hidden=[3])
        K.slot = 'Clamp'
        for sg in (1, -1):
            K.piece()
            edge = ((.2375, .3722), (.2395, .3702)) if sg > 0 else ((.2395, .3722),)          # the outboard chamfer catches the light
            K.revolve([(sg * x, r) for x, r in ((.2290, .3300), (.2290, .3722), *edge, (.2395, .3300))], 96 if sg > 0 else 72, bands=[0, 1], hidden=[0])
        K.slot = 'Rim'
        K.piece()
        K.revolve([(.2340, .3425), (.2340, .3215), (.2020, .3215), (.1880, .3290), (.1300, .3290), (.1220, .3215), (.0560, .3215), (.0480, .3290),
                   (-.1900, .3290), (-.2030, .3215), (-.2340, .3215), (-.2340, .3425)], 72, bands=[0, 1, 3, 6, 9, 11], hidden=[11])
        # centre, cap, bolts
        K.slot = 'Centre'
        K.piece()
        K.windows(8, .112, .3235, self.front, lambda r: lerp(.030, .024, (r - .11) / .21), (.146, .300, .046, .017), pocket=.0055, per=5,
                  density=1.7, light=True)
        K.piece()
        hx, P = self.HUB_X, self.PILOT_R
        K.revolve([(.0040, .1155), (.0040, .0520), (-.0100, .0520), (-.0100, P), (hx + .0020, P), (hx, P + .0020), (hx, .1135)], 36,
                  bands=[0, 1, 3, 5, 6], hidden=[1, 2], cuts=2)
        K.slot = 'Cap'
        K.piece()
        K.revolve([(-.0110, 0.), (-.0110, .0525), (.0112, .0505), (.0135, .0300), (.0135, 0.)], 24, bands=[0, 1], hidden=[0], cuts=1)
        K.slot = 'Bolt'
        for sg in (1, -1):
            for i in range(32):
                K.piece()
                K.hexhead(polar(.3560, sg * .2395, TAU * (i + .5) / 32), (sg, 0., 0.), .0076, chamfer=False, phase=i * .7, density=2.2, light=True)
        for i in range(10):
            K.piece()
            K.hexhead(polar(.0870, .0040, TAU * i / 10), (1, 0, 0), .0142, .0130, chamfer=False, phase=i * .7, density=2.2, light=True)
        for i in range(6):
            K.piece()
            K.hexhead(polar(.0405, .0122, TAU * (i + .5) / 6), (1, 0, 0), .0044, .0039, chamfer=False, phase=i * .7, density=2.2, light=True)
        return {'Wheel': self.tyre, 'Inner': self.inner}

    def build(self):
        self.count = 0
        self.casing()
        self.tread()
        self.leaves()
        self.rim()
        self.centre()
        return {'Wheel': self.tyre, 'Inner': self.inner}

    # moulded lettering on both sidewalls: (text, share of the way round, letter height, height in the band)
    BAND = (.5775, .5945)
    def lettering(self):
        r = .586
        L = TAU * r
        h = self.BAND[1] - self.BAND[0]
        big, small = .0098, .0056
        items = []
        for k in range(2):
            o = k * .5
            items += [('OUT OF ALIGNMENT ROVERS', o + .085, big), ('49x20 A-36  NON-PNEUMATIC', o + .235, big * .86),
                      ('DO NOT INFLATE', o + .335, small), ('MAX LOAD 2300 KG  SINGLE', o + .395, small),
                      ('TREAD RUBBER  BELT 4 PLY GLASS + 2 PLY ARAMID', o + .458, small)]
        return 'BajaEarthLetters', [(t, f * L, s, h * .5) for t, f, s in items], L, h
