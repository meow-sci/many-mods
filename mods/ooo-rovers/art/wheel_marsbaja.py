"""WheelMarsBaja: an all-metal spring wheel for fast driving on Mars, 1.40 m skin, 0.70 m wide. No rubber anywhere.

It joins what real metal wheels do: Bridgestone's lunar tyres (thin S and C springs with bent feet, each bolted through a
clamp plate to a segmented tread; a spring-steel band riveted to every segment), NASA Glenn's nickel-titanium tyres (the
bronze to dark grey oxide, the ribbed machined rim), the Apollo wheel's riveted titanium chevrons.

Load path, inside out: twelve hub bolts into the motor's flange, a turned hub drum, six splayed pairs of I-beam spokes bolted to pads in the rim
barrel with three turned lands, sixty C springs in three rows clamped to the lands, three hoop bands, sixty thin plates.

The belt has no gaps: each plate's trailing edge is joggled down and slides under its neighbour, held by hex bolts in
short slots, so the plates shingle like armour when the belt flattens. Every plate carries a bolted V cleat and three
low ribs (middle and shoulders) for side bite. The springs of the middle row face the other way, so that load does not
wind the belt round the rim.

Wheel: plates, cleats, ribs, bands, springs, outer clamps. Inner: rim, lands, inner clamps, centre, fasteners.
"""
import math

from baja_kit import TAU, Kit, add, cross, lerp, polar, sub, unit

DEG = math.pi / 180


class MarsBaja:
    BELT, STOP = ('Band', 'Clamp', 'Bolt'), ('Rim', 'Clamp', 'Bolt')      # what baja_measure.py calls belt and bump stop
    SURFACES = ['Plate', 'Cleat', 'Rib', 'Rivet', 'Band', 'Spring', 'Pad', 'Rim', 'Centre', 'Clamp', 'Bolt', 'Cap', 'Edge']
    PREVIEW = dict(Plate='#8f8a82', Cleat='#a39d93', Rib='#a39d93', Rivet='#b4b2ad', Band='#4b4a49', Spring='#6e5a47', Pad='#9a9c9f',
                   Rim='#93959a', Centre='#aeb0b3', Clamp='#7d7f83', Bolt='#c0c2c4', Cap='#4a4b4e', Edge='#8f8a82')
    PLATES = 60
    SPRINGS = 20                         # a row
    ROWS = (-.2280, 0., .2280)
    LAND = .4300                         # the rim's lands the springs stand on
    LEAD = .058                          # how far the cleat's apex runs ahead of its ends
    T = .0022                            # plate

    def __init__(self, p):
        self.R, self.W = p['diameter'] / 2, p['width']
        self.hg = p['grousers'][1]
        self.belt, self.inner = Kit(21), Kit(22)
        self.e = self.W / 2 - .003

    def crown(self, x):
        a = abs(x) / (.36 * self.W)
        return self.R - .015 * a * a

    def lead(self, x):
        """Every plate edge and cleat follows this V, metres along the tyre."""
        return self.LEAD * (1 - abs(x) / self.e)

    # -- belt -------------------------------------------------------------------------------------------------------
    def plates(self):
        K = self.belt
        pitch = TAU / self.PLATES
        lap, jog = .025, .007                       # metres along the tyre
        xs = [-1., -.66, -.33, 0., .33, .66, 1.]
        R, T = self.R, self.T
        for k in range(self.PLATES):
            a0 = k * pitch
            K.slot = 'Plate'
            K.piece()
            full = pitch * R
            # tail under the neighbour's nose, joggle, flat, nose over the next plate's tail
            st = [(0., -T - .0007), (lap, -T - .0007), (lap + jog, 0.), (full + lap - .0065, 0.), (full + lap - .0020, -T * .9)]
            rings, locs = [], []
            for s, dh in st:
                top = [polar(self.crown(x * self.e) + dh, x * self.e, a0 + (s + self.lead(x * self.e)) / R) for x in xs]
                bot = [polar(self.crown(x * self.e) + dh - T, x * self.e, a0 + (s + self.lead(x * self.e)) / R) for x in xs]
                rings.append(top + bot[::-1])
                locs.append([(s, x * self.e, 0.) for x in xs] + [(s, x * self.e, -T) for x in xs[::-1]])
            n = len(xs)
            K.sweep(rings, locs, kinds=[0.] * (n - 1) + [1.] + [2.] * (n - 1) + [1.],
                    strips=[(0, n, 1.), (n, n, .55)])
            self.cleat(a0, full, lap, jog)

    def cleat(self, a0, full, lap, jog):
        """An extruded section: a bolted foot, a fillet, a blade 8 mm thick at its root and 4 mm at its rounded tip."""
        K = self.belt
        R = self.R
        s0 = lap + jog + .0085
        h = self.hg
        K.slot = 'Cleat'
        K.piece()
        # (along the tyre from the blade's root, height, scaled by the end taper or not)
        prof = [(-.0072, -.0016), (.0225, -.0016), (.0225, .0030), (.0075, .0040), (.0026, .0095), (.0012, h - .0022), (-.0004, h),
                (-.0026, h), (-.0040, h - .0020), (-.0060, .0060)]
        e = self.e - .0045
        st = [(-1., .46), (-.93, 1.), (-.62, 1.), (-.31, 1.), (0., 1.), (.31, 1.), (.62, 1.), (.93, 1.), (1., .46)]
        rings, locs = [], []
        for x, f in st:
            xx = x * e
            ring = []
            for s, q in prof:
                qq = q * f if q > .02 else q
                ring.append(polar(self.crown(xx) + qq, xx, a0 + (s0 + s + self.lead(xx)) / R))
            rings.append(ring)
            locs.append([(s, xx, q) for s, q in prof])
        K.sweep(rings, locs, kinds=[9., 1., 0., 0., 0., 1., 1., 1., 0., 0.], strips=[(0, 1, .15), (1, 9, 1.)])
        K.slot = 'Rivet'
        columns = [(i + .5) / 3 * .985 for i in range(-3, 3)]    # both rows share six even columns
        for x in columns:
            K.piece()
            xx = x * e
            t = a0 + (s0 + .0125 + self.lead(xx)) / R
            K.hexhead(polar(self.crown(xx) + .0030, xx, t), (0., math.cos(t), math.sin(t)), .0072, .0036, chamfer=False, top=.62)
        for x in columns:                            # hex heads that hold the lap and slide in the next plate's slots
            K.piece()
            xx = x * e
            t = a0 + (.0100 + self.lead(xx)) / R
            K.hexhead(polar(self.crown(xx), xx, t), (0., math.cos(t), math.sin(t)), .0072, .0036, chamfer=False, top=.62)
        # Low ribs between this cleat and the next: the middle one splits at the apex, the shoulder ones close the side.
        K.slot = 'Rib'
        pitch = full
        for x, hr, w in ((0., .0135, .0055), (-.955, .0150, .0050), (.955, .0150, .0050)):
            K.piece()
            xx = x * self.e
            sa, sb = s0 + .0205, s0 + pitch - .0036
            foot = -.0018
            rings, locs = [], []
            for s, f in ((sa, .30), (sa + .010, 1.), (sb - .001, 1.)):
                t = a0 + (s + self.lead(xx)) / R
                r = self.crown(xx)
                row = [(-w * 1.25, foot), (w * 1.25, foot), (w * .70, hr * f), (-w * .70, hr * f)]
                rings.append([polar(r + q, xx + d, t) for d, q in row])
                locs.append([(s, d, q) for d, q in row])
            K.sweep(rings, locs, kinds=[9., 0., 1., 0.], cap_hidden=(False, True), strips=[(0, 1, .15), (1, 3, 1.)])

    def band_r(self, x):
        """Inner face of the hoop bands."""
        return min(self.crown(abs(x) - .062), self.crown(abs(x) + .062)) - 2 * self.T - .0007 - .0020 - .0004

    def bands(self):
        K = self.belt
        K.slot = 'Band'
        for x in self.ROWS:
            K.piece()
            r = self.band_r(x)
            lo, hi = x - .062, x + .062
            f = lambda q: self.crown(q) - 2 * self.T - .0005
            K.revolve([(lo, r), (hi, r), (hi, f(hi)), (lo, f(lo))], 48, bands=[0, 1, 2, 3], hidden=[2])

    # -- springs ----------------------------------------------------------------------------------------------------
    FOOT = .046
    SPANS = ((6, 2), (4, 2), (6, 2))     # stations of a spring by row: in each bend, in half the arc between them

    def spring_line(self, r1, bends, arcs):
        """Middle line of a spring in the wheel's plane: (metres along the tyre, radius, foot 0..1). A foot flat on the
        land, a C that bulges to one side, a foot flat on the band."""
        r0 = self.LAND + .0027
        r1 = r1 - .0027
        h = r1 - r0
        # Rolled leaf: a tight bend out of each foot (75 degrees) and a wide arc between them.
        rho, bend = .082, 75 * DEG
        wide = (h / 2 - rho * (1 - math.cos(bend))) / math.cos(bend)
        half = [(-rho * math.sin(bend * i / bends), r0 + rho * (1 - math.cos(bend * i / bends)), 0.) for i in range(bends + 1)]
        s1 = half[-1][0]
        for i in range(1, arcs + 1):
            g = bend + (math.pi / 2 - bend) * i / arcs
            half.append((s1 - wide * (math.sin(g) - math.sin(bend)), half[bends][1] + wide * (math.cos(bend) - math.cos(g)), 0.))
        half = [(self.FOOT, r0, 1.)] + half
        return half + [(s, r0 + r1 - r, f) for s, r, f in half[-2::-1]]

    def springs(self):
        K = self.belt
        pitch = TAU / self.PLATES
        for row, x0 in enumerate(self.ROWS):
            way = -1. if row == 1 else 1.
            r1 = self.band_r(x0)
            line = self.spring_line(r1, *self.SPANS[row])
            n = len(line)
            run = [0.]
            for a, b in zip(line, line[1:]):
                run.append(run[-1] + math.dist(a[:2], b[:2]))
            for i in range(self.SPRINGS):
                # The outer foot sits under the cleat of plate 3i + row, whose bolts it shares the plate with.
                a0 = (3 * i + row) * pitch + (.040 + self.lead(x0)) / self.R - way * .022 / r1
                K.slot = 'Spring'
                K.piece()
                rings, locs = [], []
                for j, (s, r, foot) in enumerate(line):
                    p, q = line[max(j - 1, 0)], line[min(j + 1, n - 1)]
                    ds, dr = q[0] - p[0], q[1] - p[1]
                    k = math.hypot(ds, dr)
                    ns, nr = -dr / k, ds / k
                    f = run[j] / run[-1]
                    hw = lerp(.0500, .0715, min(1., abs(2 * f - 1) ** 1.6 * 1.05))
                    th = .0024
                    if j in (0, n - 1):
                        hw -= .006                                          # rounded corners of the feet
                    prof = [(-hw, -th), (hw, -th), (hw, th), (-hw, th)]
                    rings.append([polar(r + nr * h, x0 + d, a0 + way * (s + ns * h) / r) for d, h in prof])
                    locs.append([(run[j], d, h) for d, h in prof])
                K.sweep(rings, locs, kinds=[0., 1., 0., 1.])
                a1 = a0 + way * .0265 / r1
                K.slot = 'Clamp'
                self.foot(K, x0, r1 - .0051, a1, -1., .0072)
                a2 = a0 + way * .0265 / self.LAND
                self.inner.slot = 'Clamp'
                self.foot(self.inner, x0, self.LAND + .0051, a2, 1., .0072)

    def foot(self, K, x0, r, a, out, th):
        """The clamp plate over a spring foot with its two bolts; out = 1 faces outward (on the rim), -1 inward (the belt)."""
        K.piece()
        rad = (0., out * math.cos(a), out * math.sin(a))
        tan = (0., -math.sin(a), math.cos(a))
        c = polar(r - out * .0004, x0, a)
        K.slab(c, (.0560, 0., 0.), tuple(q * .0165 for q in tan), tuple(q * th for q in rad), chamfer=.0022)
        slot, K.slot = K.slot, 'Bolt'
        for sx in (-.036, .036):
            p = add(add(c, (1., 0., 0.), sx), rad, th)
            K.hexhead(p, rad, .0098, .0078, chamfer=out > 0 and x0 > .1, phase=x0 * 9 + sx * 30)
        K.slot = slot

    # -- inner ------------------------------------------------------------------------------------------------------
    PAD_R = .4085                    # raised ring in the barrel the spoke pads are bolted to

    def rim(self):
        K = self.inner
        L = self.LAND
        K.slot = 'Rim'
        K.piece()
        # One turned barrel with three lands, a stiffening flange inboard, a raised ring inside for the spoke pads.
        loop = [(-.3100, .4400), (-.3020, .4420), (-.3000, .4240)]
        for x in self.ROWS:
            loop += [(x - .0790, .4240), (x - .0750, L), (x + .0750, L), (x + .0790, .4240)]
        P = self.PAD_R
        loop += [(.3000, .4240), (.3000, .4080), (.2920, .4080), (.2820, .4140), (.1210, .4140), (.1190, P + .0015), (.1175, P), (.0265, P),
                 (.0250, P + .0015), (.0230, .4140), (-.2820, .4140), (-.2920, .4060), (-.3100, .4060)]
        n = len(loop)
        K.revolve(loop, 72, bands=[0, 2, 6, 10, 14, 15, 18, n - 3, n - 1], hidden=[15], density=1.15)
        K.piece()
        # The outboard lip is a ring of its own, bolted on so that the springs can be changed.
        K.revolve([(.2996, .4075), (.2996, .4400), (.3018, .4424), (.3078, .4424), (.3100, .4402), (.3100, .4082), (.3084, .4062), (.3012, .4062)],
                  96, bands=[0, 1, 4, 5], hidden=[0], density=1.5, drop=[])
        K.slot = 'Bolt'
        for sg in (1, -1):
            for i in range(28):
                K.piece()
                K.hexhead(polar(.4240, sg * .3100, TAU * (i + .5) / 28), (sg, 0., 0.), .0076, chamfer=sg > 0, phase=i * .7)

    PILOT_R = .0480
    HUB_X = -.04

    SPOKES = 6                       # pairs
    SPLAY = 15 * DEG                 # how far each spoke of a pair leans along the rim

    def beam(self, a0, way, light=False):
        """One forged I-beam from the hub drum to a pad on the barrel. It leans, so a pair takes drive torque as a truss."""
        K = self.inner
        ra, rb = .1380, .4040
        A, B = polar(ra, -.0080, a0 + way * 3.5 * DEG), polar(rb, .0720, a0 + way * self.SPLAY)
        along = unit(sub(B, A))
        side = unit(cross(along, (1., 0., 0.)))
        deep = cross(side, along)                                         # mostly the axle's way: the beam stands on edge
        K.slot = 'Centre'
        K.piece()
        rings, locs = [], []
        for f, flare in (0., 1.1), (1., 1.15):
            hx, w = lerp(.0290, .0200, f), lerp(.0135, .0110, f) * flare   # half depth, half width of the flanges
            web, fl = .0036, .0062
            prof = [(-hx, -w), (-hx, w), (-hx + fl, w), (-hx + fl + .003, web), (hx - fl - .003, web), (hx - fl, w), (hx, w), (hx, -w),
                    (hx - fl, -w), (hx - fl - .003, -web), (-hx + fl + .003, -web), (-hx + fl, -w)]
            ring = []
            for d, t in prof:
                q = add(add(add(A, sub(B, A), f), deep, d), side, t)
                if f in (0., 1.):                                         # trim the ends to the drum and the barrel
                    r = ra if f == 0. else rb
                    dot = q[1] * along[1] + q[2] * along[2]
                    k2 = along[1] ** 2 + along[2] ** 2
                    q = add(q, along, (-dot + math.sqrt(dot * dot - k2 * (q[1] ** 2 + q[2] ** 2 - r * r))) / k2)
                ring.append(q)
            rings.append(ring)
            locs.append([(f * .28, d, t) for d, t in prof])
        K.sweep(rings, locs, kinds=[3., 3., 3., 0., 3., 3., 3., 3., 3., 0., 3., 3.], cap_hidden=(True, True), density=1.3)
        # pad on the barrel, two bolts either side of the beam
        K.slot = 'Clamp'
        self.pad(.0720, a0 + way * self.SPLAY, light)

    def pad(self, x0, a, light=False):
        K = self.inner
        K.piece()
        rad, tan = (0., -math.cos(a), -math.sin(a)), (0., -math.sin(a), math.cos(a))
        c = polar(self.PAD_R + .0006, x0, a)
        size = (.0330, 0., 0.), tuple(q * .0400 for q in tan), tuple(q * .0085 for q in rad)
        K.plate(c, *size) if light else K.slab(c, *size, chamfer=.0020)
        K.slot = 'Bolt'
        for s in (-.0290, .0290):
            K.hexhead(add(add(c, tan, s), rad, .0085), rad, .0088, .0080, chamfer=False, phase=a * 5 + s * 40, light=light)

    def centre(self):
        K = self.inner
        for i in range(self.SPOKES):
            for way in (1., -1.):
                self.beam(TAU * (i + .5) / self.SPOKES, way)
        K.slot = 'Centre'
        K.piece()
        hx = self.HUB_X
        # Hub: a conical drum turned from one billet, its flanks relieved between two rings, the bolts sunk in its face.
        # The motor's flange seats on the flat face at the part's origin; its spigot enters the bore (baja_wheels.json, envelope).
        K.revolve([(.0110, .1110), (.0110, .0600), (.0080, .0570), (-.0050, .0570), (-.0050, self.PILOT_R), (hx + .0020, self.PILOT_R),
                   (hx, self.PILOT_R + .0020), (hx, .1440), (hx + .0040, .1480), (.0230, .1420), (.0260, .1390), (.0260, .1220), (.0240, .1190)],
                  40, bands=[0, 2, 5, 7, 10], kinds=[0., 3., 3., 3., 3., 3., 3., 3., 0., 3., 3., 3., 3.], cuts=2, density=1.3)
        K.slot = 'Cap'
        K.piece()
        K.revolve([(-.0060, .0020), (-.0060, .0565), (.0140, .0555), (.0240, .0500), (.0310, .0360), (.0340, .0020)], 24, bands=[1, 5, 0],
                  hidden=[0, 5], cuts=1, drop=[0])
        K.slot = 'Bolt'
        for i in range(12):
            K.piece()
            K.hexhead(polar(.0930, .0110, TAU * i / 12), (1, 0, 0), .0142, .0130, phase=i * .7)

    # -- the light mesh: what the game draws. build() stays the source its maps are baked from -------------------------
    # Both use the same steps round every ring and along every spring: where the outlines differ, rays pass each other by.
    # Light surface: (the detailed surfaces it reads, how far outside it the rays start, how far they reach), millimetres.
    BAKE = dict(Edge=(('Plate',), 1.5, 4.), Plate=(('Plate', 'Cleat', 'Rivet', 'Rib'), 8., 18.), Cleat=(('Cleat',), 3., 4.), Rib=(('Rib',), 2., 9.), Band=(('Band',), 1.5, 5.),
                Spring=(('Spring',), 2., 4.6), Clamp=(('Clamp',), 2., 7.), Rim=(('Rim',), 3., 12.), Centre=(('Centre',), 3., 16.),
                Bolt=(('Bolt',), 2., 6.), Cap=(('Cap',), 2., 8.))
    FLAT = ('Clamp', 'Bolt', 'Rib')

    def light(self):
        self.belt, self.inner = Kit(21), Kit(22)
        K, R, T, h, P = self.belt, self.R, self.T, self.hg, self.PAD_R
        pitch, lap, jog = TAU / self.PLATES, .025, .007
        full = pitch * R
        s0 = lap + jog + .0085
        for k in range(self.PLATES):
            a0 = k * pitch
            at = lambda r, x, s: polar(r, x, a0 + (s + self.lead(x)) / R)
            # One closed skin from nose to nose; laps, joggles, cleat feet and heads lie in the maps.
            K.slot = 'Plate'
            K.piece()
            xs = [q * self.e for q in (-1., -.5, 0., .5, 1.)]
            first = len(K.f)
            K.sweep([[at(self.crown(x), x, s) for x in xs] + [at(self.crown(x) - T - .0002, x, s) for x in xs[::-1]] for s in (lap - .003, lap - .003 + full)],
                    cap_hidden=(True, True), strips=[(0, 5, 1.), (5, 5, .55)])
            for j in (4, 9):                        # the sides look past the heads and cleats that stand behind them
                K.f[first + j] = (K.f[first + j][0], 'Edge') + tuple(K.f[first + j][2:])
            K.slot = 'Cleat'
            K.piece()
            e = self.e - .0045
            rings = []
            for x, f in ((-1., .46), (-.93, 1.), (-.5, 1.), (0., 1.), (.5, 1.), (.93, 1.), (1., .46)):
                xx = x * e
                rings.append([at(self.crown(xx) + q, xx, s0 + s) for s, q in ((-.0066, -.0016), (.0045, -.0016), (-.0002, h * f), (-.0036, h * f))])
            K.sweep(rings, kinds=[9., 0., 0., 0.], strips=[(0, 1, .15), (1, 3, 1.)])
            K.slot = 'Rib'
            for x, hr, w in ((0., .0135, .0055), (-.955, .0150, .0050), (.955, .0150, .0050)):
                K.piece()
                xx = x * self.e
                rings = []
                for s, ramp in ((s0 + .0200, .0098), (s0 + full - .0036, 0.)):         # its front slopes up as the detailed one does
                    rings.append([at(self.crown(xx) + q, xx + d, s + (ramp if q > 0 else 0.) - self.lead(xx + d) + self.lead(xx))
                                  for d, q in ((-w * 1.25, -.0018), (w * 1.25, -.0018), (w * .70, hr), (-w * .70, hr))])
                K.sweep(rings, kinds=[9., 0., 0., 0.], cap_hidden=(False, True), strips=[(0, 1, .15), (1, 3, 1.)])
        K.slot = 'Band'
        for x in self.ROWS:
            K.piece()
            r, lo, hi = self.band_r(x), x - .062, x + .062
            f = lambda q: self.crown(q) - T - .0004
            K.revolve([(lo, r), (hi, r), (hi, f(hi)), (lo, f(lo))], 48, bands=[0, 1, 2, 3], hidden=[2])
        # springs and their clamps
        for row, x0 in enumerate(self.ROWS):
            way = -1. if row == 1 else 1.
            r1 = self.band_r(x0)
            line = self.spring_line(r1, *self.SPANS[row])
            n, run = len(line), [0.]
            for a, b in zip(line, line[1:]):
                run.append(run[-1] + math.dist(a[:2], b[:2]))
            for i in range(self.SPRINGS):
                a0 = (3 * i + row) * pitch + (.040 + self.lead(x0)) / R - way * .022 / r1
                K.slot = 'Spring'
                K.piece()
                rings = []
                for j, (s, r, _) in enumerate(line):
                    p, q = line[max(j - 1, 0)], line[min(j + 1, n - 1)]
                    ds, dr = q[0] - p[0], q[1] - p[1]
                    k = math.hypot(ds, dr)
                    hw = lerp(.0500, .0715, min(1., abs(2 * run[j] / run[-1] - 1) ** 1.6 * 1.05))
                    rings.append([polar(r + ds / k * z, x0 + d, a0 + way * (s - dr / k * z) / r) for d, z in ((-hw, -.0024), (hw, -.0024), (hw, .0024), (-hw, .0024))])
                K.sweep(rings, cap_hidden=(True, True))
                self.light_foot(K, x0, r1 - .0051, a0 + way * .0265 / r1, -1.)
                self.light_foot(self.inner, x0, self.LAND + .0051, a0 + way * .0265 / self.LAND, 1.)
        # rim and lip
        K = self.inner
        K.slot = 'Rim'
        K.piece()
        K.revolve([(-.3100, .4400), (-.3020, .4420), (-.3000, .4300), (.2996, .4300), (.2996, .4080), (.2820, .4140), (.1205, .4140), (.1185, P), (.0255, P),
                   (.0235, .4140), (-.2820, .4140), (-.2920, .4060), (-.3100, .4060)], 72, bands=[0, 2, 3, 4, 7, 9, 12], hidden=[3], density=1.15)
        K.piece()
        K.revolve([(.2996, .4290), (.2996, .4424), (.3078, .4424), (.3100, .4402), (.3100, .4082), (.3084, .4062), (.2996, .4062)], 96, bands=[0, 1, 3, 4, 5, 6],
                  hidden=[6], density=1.5)
        K.slot = 'Bolt'
        for sg in (1, -1):
            for i in range(28):
                K.piece()
                K.hexhead(polar(.4240, sg * .3100, TAU * (i + .5) / 28), (sg, 0., 0.), .0076, chamfer=False, phase=i * .7, density=2., light=True)
        # spokes, pads, hub
        for i in range(self.SPOKES):
            for way in (1., -1.):
                self.beam(TAU * (i + .5) / self.SPOKES, way, light=True)
        K.slot = 'Centre'
        K.piece()
        hx, B = self.HUB_X, self.PILOT_R
        K.revolve([(.0110, .1115), (.0110, .0560), (-.0050, .0560), (-.0050, B), (hx + .0020, B), (hx, B + .0020), (hx, .1440), (hx + .0040, .1480),
                   (.0245, .1412), (.0258, .1205)], 40, bands=[0, 1, 3, 5, 7, 8], hidden=[1, 2], cuts=2, density=1.3)
        K.slot = 'Cap'
        K.piece()
        K.revolve([(-.0060, 0.), (-.0060, .0565), (.0140, .0555), (.0250, .0490), (.0315, .0340), (.0340, 0.)], 24, bands=[0, 1], hidden=[0], cuts=1)
        K.slot = 'Bolt'
        for i in range(12):
            K.piece()
            K.hexhead(polar(.0930, .0110, TAU * i / 12), (1, 0, 0), .0142, .0130, chamfer=False, phase=i * .7, density=2., light=True)
        return {'Wheel': self.belt, 'Inner': self.inner}

    def light_foot(self, K, x0, r, a, out):
        """foot() with a plain plate."""
        K.slot = 'Clamp'
        K.piece()
        rad = (0., out * math.cos(a), out * math.sin(a))
        c = polar(r - out * .0004, x0, a)
        K.plate(c, (.0560, 0., 0.), (0., -math.sin(a) * .0165, math.cos(a) * .0165), tuple(q * .0072 for q in rad))
        K.slot = 'Bolt'
        for sx in (-.036, .036):
            K.hexhead(add(add(c, (1., 0., 0.), sx), rad, .0072), rad, .0098, .0078, chamfer=False, phase=x0 * 9 + sx * 30, density=2., light=True)

    def build(self):
        self.plates()
        self.bands()
        self.springs()
        self.rim()
        self.centre()
        return {'Wheel': self.belt, 'Inner': self.inner}
