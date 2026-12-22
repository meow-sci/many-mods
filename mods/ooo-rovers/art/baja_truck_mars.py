"""The Mars Baja truck's corner and hub motor in full detail, after flight hardware on a race truck's layout: one-piece
machined titanium tower, welded titanium tube arms, one coil spring round a sealed damper under a dust bellows, booted
ball-screw steering, a wheel fender on stays; sealed motor with a planetary stage behind a labyrinth seal.

Every unit is self-contained: no line runs to the body. Weld beads, bolt pads and seal grooves are painted
(baja_truck_surfaces.py); the mesh goes to silhouettes."""
import math

from mathutils import Vector

import geo
from baja_truck_detail import Solid, ball_joint, band, bar, ear, hexhead, panel, pipe, round_path, spring, through, turned, weld_ring
from baja_truck_kit import X, Y, Z, paint
from geo import V

RAD = math.pi / 180


def bellows(s, c, d, t0, t1, r0, r1, m, n=20, surf='Bellows'):
    """Convoluted boot from t0 to t1 along d: m folds between radii r0 and r1, a smooth collar at both ends."""
    prof = [(0, t0 - .012, '-'), (r0, t0 - .012, surf)]                          # shaded smooth, so few sides do
    prof += [(r1 if i % 2 else r0, t0 + (t1 - t0) * i / (2 * m)) for i in range(2 * m + 1)]
    turned(s, prof + [(r0, t1 + .012, '-'), (0, t1 + .012)], c, d, n)


class MarsDetail:
    """Mixed into baja_truck_corner.Corner."""
    LEG = .20

    # -- on the frame ----------------------------------------------------------------------------------------------------
    def base(self):
        s, E, q = self.s['Base'], self.E, self.q
        t, ti = q['springTop'], q['tieInner']
        x = lambda h: h - self.H
        w0, w1, x0, x1, x2 = .242, .092, x(.615), x(1.26), t.x + .072
        with paint(s, 'TiMach'):                                                # one machined frame: windows, ribs left standing
            half = [(x0, w0), (x1, w0), (x2, w1)]
            win = [(x(.715), .150), (x(.735), .165), (x(1.125), .165), (x(1.145), .150)]
            window = win + [(a, -b) for a, b in win[::-1]]
            panel(s, half + [(a, -b) for a, b in half[::-1]], V(0, .0165, 0), X, Z, .033,
                  [window, (x2 - .115, 0, .034), (x2 - .155, .118, .026), (x2 - .155, -.118, .026)], chamfer=.003, n=14)
            for g in (-1, 1):
                for a, b in (((x0 + .004, w0 - .006), (x1, w0 - .006)), ((x1, w0 - .006), (x2 - .006, w1 - .005)), ((x(.700), .172), (x(1.16), .172))):
                    a, b = V(a[0], .040, g * a[1]), V(b[0], .040, g * b[1])
                    bar(s, (a, (b - a).cross(Y).normalized() * .004, Y * .010), (b, (b - a).cross(Y).normalized() * .004, Y * .010))
                for h in ('lowerHinge', 'upperHinge'):
                    c = q[h]
                    for dz in (-.034, .034):
                        panel(s, ear([(c.x - .055, .020), (c.x + .055, .020)], (c.x, c.y), .033), V(0, 0, g * .20 + dz), X, Y, .012)
                    for e in (-1, 1):                                           # ribs behind the lugs
                        bar(s, (V(c.x + e * .044, .040, g * .20), Z * .030, X * .004), (V(c.x + e * .030, .060, g * .20), Z * .030, X * .003))
                foot = V(0, .030, g * .122)                                     # side plates lean in to the shock pin
                v = V(0, t.y - .030, g * (.060 - .122))
                top = v.length
                panel(s, ear([(x2 - .285, 0), (x2 - .012, 0)], (t.x, top), .031), foot, X, v, .013,
                      [(x2 - .135, .064, .034), (x2 - .098, .145, .020, 10)])
            for z0 in (.205,):                                                  # steering actuator bracket
                for dx in (-.047, .047):
                    panel(s, ear([(.028, z0 - .030), (.028, z0 + .036)], (ti.y, ti.z), .025), V(ti.x + dx, 0, 0), Y, Z, .013)
        with paint(s, 'Ti'):                                                    # cross-brace tubes in the window
            c = V(x(.93), .020, 0)
            for g in (-1, 1):
                a, b = V(x(.722), .020, g * .152), V(x(1.138), .020, -g * .152)
                pipe(s, [a, b], .0095, 8)
                for p, d in ((a, b - a), (b, a - b)):
                    weld_ring(s, p + d.normalized() * .010, d, .0095, .0035, 'TiWeld')
            turned(s, [(0, -.012), (.030, -.012), (.030, .012), (0, .012)], c, 'Y', 16)
        through(s, V(t.x, t.y, 0), Z, .0670, .013, .0205, pin=False, small=True)
        for g in (-1, 1):
            turned(s, [(0, .030, '-'), (.021, .034, 'Steel'), (.021, .0540, '-'), (0, .0540)], V(t.x, t.y, 0), Z * g, 10)
        for g in (-1, 1):
            for h in ('lowerHinge', 'upperHinge'):
                through(s, q[h] + Z * g * .20, Z, .041, .012, .0185, pin=False, small=True)
        through(s, ti, X, .0545, .009, .0145, small=True)
        for h in (.655, 1.205):                                                 # frame bolts
            for z in (-.10, 0, .10):
                hexhead(s, E(h, .033, z), Y, .0115, small=True)
        for g in (-1, 1):
            hexhead(s, V(x2 - .030, .033, g * .045), Y, .0115, small=True)
            hexhead(s, E(.93, .033, g * .205), Y, .0115, small=True)

    # -- arms ------------------------------------------------------------------------------------------------------------
    def tube_arm(self, name, hinge, ball, r, sgn, cross):
        s, A = self.s[name], lambda u, n=0., z=0.: self.on_arm(hinge, u, n, z)
        b, n, d = self.q[ball], self.k.n, self.k.d
        s.painted = False                                       # seen from close by, so these beads are real
        with paint(s, 'Ti'):
            for g in (-1, 1):
                pipe(s, round_path([A(.030, 0, g * .20), A(.55, 0, g * .125), A(.90, 0, g * .042)], .30, 3), r, 14)
            for u, zz, rr in cross:
                pipe(s, [A(u, 0, -zz), A(u, 0, zz)], rr, 10)
        with paint(s, 'TiMach'):                                                # machined nose the tubes are welded to
            bar(s, (A(.868, 0), Z * .064, n * (r + .001)), (A(.925, 0), Z * .053, n * .0165), (A(.982, 0), Z * .029, n * .0145), edge=.005)
        for g in (-1, 1):
            weld_ring(s, A(.866, 0, g * .049), A(.55, 0, g * .125) - A(.90, 0, g * .042), r, .0042, 'TiWeld')
            weld_ring(s, A(.034, 0, g * .1995), d, r, .0042, 'TiWeld')
            turned(s, [(0, -.027, '-'), (r + .006, -.027, 'TiMach'), (r + .006, .027, '-'), (0, .027)], A(0, 0, g * .20), 'Z', 14)   # hinge eye
            for u, zz, rr in cross:
                weld_ring(s, A(u, 0, g * (zz - r)), -Z * g, rr, .0036, 'TiWeld')
            hexhead(s, A(.915, .0165 + (r - .0195) * .2, g * .024), n, .0085, small=True)
        ball_joint(s, b, 'X', R=.033, half=.028, reach=.040, cup='TiMach', n=14, lean=True)
        turned(s, [(0, .028, '-'), (.026, .028, 'Bellows'), (.021, .034), (.024, .039), (.0170, .048), (0, .048)], b, X * sgn, 12)
        return s, A

    def lower(self):
        s, A = self.tube_arm('LowerArm', 'lowerHinge', 'lowerBall', .0254, 1, [(.30, .150, .014)])
        n, d, (f, h) = self.k.n, self.k.d, self.t['corner']['springOnArm']
        sb = self.q['springBottom']
        with paint(s, 'TiMach'):                                                # saddle: one block over both tubes, lugs left standing
            L = self.k.arm.length
            z = lambda u: .125 + (.90 - u) / .35 * .0 + (.125 - .042) * (.55 - u) / .35 if u > .55 else .125
            a, b = f - .085, f + .085
            bar(s, (A(a, .010), Z * (z(a) + .036), n * .021), (A(b, .010), Z * (z(b) + .036), n * .021), edge=.005)
            for g in (-1, 1):
                panel(s, ear([(-.074, .020), (.074, .020)], (0, h), .030), A(f, 0, g * .040), d, n, .014)
            bar(s, (A(f - .045, .030), Z * .034, d * .004), (A(f - .035, .058), Z * .034, d * .003))
        for g in (-1, 1):
            for u in (f - .066, f + .066):
                hexhead(s, A(u, .031, g * (z(u) + .002)), n, .010, small=True)
        through(s, sb, Z, .048, .012, .0185, small=True)

    def upper(self):
        s, A = self.tube_arm('UpperArm', 'upperHinge', 'upperBall', .019, -1, [(.70, .096, .012)])
        n, b = self.k.n, self.q['upperBall']

    # -- wheel carrier ---------------------------------------------------------------------------------------------------
    def upright(self):
        s, q, hub = self.s['Upright'], self.q, self.k.hub
        ub, lb, to = q['upperBall'], q['lowerBall'], q['tieOuter']
        y = lambda dd: hub.y - dd
        eu, el = ub.x - hub.x - .058, hub.x - lb.x - .058
        arc = lambda r, a0, a1, m: [(r * math.sin(a * RAD), r * math.cos(a * RAD)) for a in (a0 + (a1 - a0) * i / m for i in range(m + 1))]
        right = [(-el + .030, .032), (-.128, .040)] + arc(.114, -48, 48, 6) + [(.128, .040), (eu - .030, .032)]
        with paint(s, 'TiMach'):
            panel(s, right + [(a, -b) for a, b in right[::-1]], V(hub.x, y(.029), 0), X, Z, .046, [(.112, 0, .018, 12), (-.112, 0, .018, 12)], chamfer=.004)
            turned(s, [(.100, y(.018)), (.135, y(.013)), (.135, y(0)), (.100, y(0))], V(hub.x, 0, 0), 'Y', 32, closed=True)
            for g, e in ((1, eu), (-1, el)):                                     # horns lie on the motor and end under the balls
                side = [(.095, -.050), (e - .043, -.050), (e, -.026), (e, .028), (e - .022, .028), (e - .022, .003), (.095, .001)]
                panel(s, [(hub.x + g * u, hub.y + v) for u, v in side], V(0, 0, 0), X, Y, .064, chamfer=.004)
                for gz in (-1, 1):
                    bar(s, (V(hub.x + g * .052, y(.056), gz * .060), Z * .005, Y * .010), (V(hub.x + g * (e - .045), y(.054), gz * .026), Z * .004, Y * .006))
            turned(s, [(0, y(.050), '-'), (.060, y(.050), 'TiMach'), (.060, y(.062)), (.055, y(.067), 'Paint'), (.038, y(.071)), (0, y(.071))], V(hub.x, 0, 0), 'Y', 20)   # cap over the bore
            bar(s, (V(hub.x + .005, y(.030), .080), X * .042, Y * .019), (V(to.x, to.y + .014, to.z - .052), X * .032, Y * .016), (V(to.x, to.y + .002, to.z - .034), X * .031, Y * .016), edge=.004)
            for dx in (-.0255, .0255):
                panel(s, ear([(to.y - .015, to.z - .046), (to.y + .020, to.z - .046)], (to.y, to.z), .020), V(to.x + dx, 0, 0), Y, Z, .011)
        through(s, to, X, .0315, .008, .013, pin=False, small=True)
        for a in (-40, -13, 13, 40):                                            # motor bolts
            for g in (-1, 1):
                hexhead(s, V(hub.x + .097 * math.sin(a * RAD), y(.052), g * .097 * math.cos(a * RAD)), -Y, .0095, small=True)
        for b, g in ((ub, 1), (lb, -1)):
            turned(s, [(0, -.064, '-'), (.0125, -.064, 'Steel'), (.0125, .040, '-'), (0, .040)], b, X * g, 10)
        hexhead(s, ub + X * .040, X, .017, .008, small=True)
        hexhead(s, lb - X * .040, -X, .019, .015)
        self.fender(s, hub)

    def fender(self, s, hub):
        """Rides with the wheel, so it clears it in every pose; symmetric fore and aft, since one corner serves all four places.
        A thin composite shell with rolled lips and two pressed beads, two titanium stays, rubber flaps at both ends."""
        c = V(hub.x, 0, 0)
        mid = hub.y + self.t['motor']['length'] + .04
        y0, y1, r = mid - .33, mid + .36, .800
        u, w = geo.basis(Y)
        mid_a = math.atan2(X.dot(w), X.dot(u))
        at = lambda a, rr, yy: c + (u * math.cos(mid_a + a * RAD) + w * math.sin(mid_a + a * RAD)) * rr + Y * yy
        crown = lambda yy: r + .008 + .012 * (1 - ((yy - (y0 + y1) / 2) / ((y1 - y0) / 2)) ** 2)
        outer = [(r - .011, y0), (r - .003, y0 - .005), (r + .007, y0 - .001)]
        for yc in (y0 + .115, y1 - .115):
            outer += [(crown(yc - .018), yc - .018), (crown(yc) + .009, yc - .010), (crown(yc) + .009, yc + .010), (crown(yc + .018), yc + .018)]
            if yc < mid:
                outer += [(crown(mid), mid)]
        outer += [(r + .007, y1 + .001), (r - .003, y1 + .005), (r - .011, y1)]
        inner = [(r - .010, y1 - .004), (r + .003, y1 - .006), (crown(mid) - .005, mid), (r + .003, y0 + .006), (r - .010, y0 + .004)]
        turned(s, outer + inner, c, 'Y', 22, surf='Paint', closed=True, a0=mid_a - 47 * RAD, a1=mid_a + 47 * RAD)
        for g in (-1, 1):
            a = [at(g * q, r + .002, 0) for q in (44.5, 52)]
            along = (a[1] - a[0]).normalized()
            L = (a[1] - a[0]).length
            nrm = along.cross(Y).normalized()
            panel(s, [(0, y0 + .02), (L, y0 + .035), (L, y1 - .035), (0, y1 - .02)], a[0] + (V(0, 0, 0)), along, Y, .005, surf='Rubber')
            n_out = (at(g * 45.5, 1, 0) - at(g * 45.5, 0, 0)).normalized()
            for yy in (y0 + .06, (y0 + y1) / 2, y1 - .06):
                hexhead(s, at(g * 45.6, crown(yy) - .0015, yy), n_out, .0075, small=True)
            ang = g * 36                                                        # stay: off the upright, round the belt, across under the shell
            o, e = at(ang, r - .006, y0 - .062) - X * .045, at(ang, r - .013, y0 + .03)
            foot = V(hub.x + .078, y(hub, .040), -g * .084) if (at(ang, 1, 0) - at(0, 1, 0)).z < 0 else V(hub.x + .078, y(hub, .040), g * .084)
            gz = 1 if o.z > 0 else -1
            foot.z = gz * .084
            path = round_path([foot, V(hub.x + .25, y0 - .065, gz * .34), o, at(ang, r - .013, y0 - .055), e, at(ang, r - .013, mid + .10)], .06, 2)
            with paint(s, 'Ti'):
                pipe(s, path, .012, 8, caps=(0, 1))
            turned(s, [(0, -.018, '-'), (.017, -.018, 'TiMach'), (.017, .014), (.0125, .022, '-'), (0, .022)], foot, (path[1] - foot).normalized(), 10)
            weld_ring(s, foot + (path[1] - foot).normalized() * .022, path[1] - foot, .012, .0036, 'TiWeld')
            out = (at(ang, 1, 0) - at(ang, 0, 0)).normalized()
            tan = out.cross(Y).normalized()
            for yy in (mid - .06,):                                             # a saddle clamps the stay to the shell
                bar(s, (at(ang, r - .012, yy), tan * .026, Y * .016), (at(ang, crown(yy) + .002, yy), tan * .026, Y * .016), skin='TiMach')
                for h in (-1, 1):
                    hexhead(s, at(ang, crown(yy) + .002, yy) + tan * h * .016, out, .0070, small=True)

    # -- spring and damper -------------------------------------------------------------------------------------------------
    def spring(self):
        q, d, up, lo, coil = self.q, self.ds, self.s['SpringUpper'], self.s['SpringLower'], self.s['Coil']
        a, b = q['springTop'], q['springBottom']
        L = self.lmin - .13
        R = self.lmax - L + .05
        assert R < self.lmin - .03, ('Mars rod bottoms', R, self.lmin)
        for s, c, e, r_neck, collar in ((up, a, d, .026, .040), (lo, b, -d, .025, .050)):
            turned(s, [(0, -.031, '-'), (.0195, -.031, 'Chrome'), (.0225, -.026, 'TiMach'), (.0295, -.026), (.0295, .026), (.0225, .026, 'Chrome'),
                       (.0195, .031, '-'), (0, .031)], c, 'Z', 14)
            turned(s, [(0, .018, '-'), (r_neck, .018, 'TiMach'), (r_neck, collar, '-'), (0, collar)], c, e, 12)
        turned(up, [(0, .034, '-'), (.030, .034, 'TiMach'), (.0525, .040), (.0525, .064), (.0500, .066, 'Black'), (.0500, L - .002, '-'), (0, L)], a, d, 24)
        turned(lo, [(0, -.045, '-'), (.030, -.045, 'TiMach'), (.030, -.060), (.016, -.070, 'Chrome'), (.016, -R, '-'), (0, -R)], b, d, 14)
        S = self.t['corner']['coil']
        w, rm, s0, s1 = S['wire'] / 2, S['mean'] / 2, .060, .068
        ro = rm + w
        turned(coil, [(.0505, s0 - .009, 'TiMach'), (.066, s0 - .009), (ro + .004, s0), (ro + .004, s0 + .010), (rm - w - .002, s0 + .011), (.0505, s0 + .016, '-')],
               a, d, 24, closed=True)
        turned(coil, [(.0165, s1 - .014, 'TiMach'), (.034, s1 - .014), (ro + .004, s1), (ro + .004, s1 + .010), (rm - w - .002, s1 + .011), (.0165, s1 + .018, '-')],
               b, -d, 24, closed=True)
        with paint(coil, 'Gold'):
            spring(coil, a + d * (s0 + .011), b - d * (s1 + .011), rm, w, S['turns'], around=6, per_turn=20)
        lead, top = self.L0 - s1 - .026, self.L0 * (L - .05) / self.lmax         # the bellows' mouth stays on the damper at full droop
        bellows(coil, a, d, top + .012, lead - .008, .053, .063, 9, 18)
        band(coil, a + d * (top + .006), d, .053, .003, .010, 18, 'TiMach')

    def tierod(self):
        """Ball-screw actuator: motor beside the screw, gear case across both, a boot over the screw."""
        s, a, b = self.s['TieRod'], self.q['tieInner'], self.q['tieOuter']
        d, L = (b - a).normalized(), (b - a).length
        ball_joint(s, a, 'X', R=.024, half=.018, bore=.0095, reach=.0400, n=12, cup='TiMach', lean=True)
        ball_joint(s, b, 'X', R=.0195, half=.013, bore=.0085, reach=.0195, n=12, cup='TiMach', lean=True)
        up = (X - d * d.x).normalized()
        side = d.cross(up)
        off = -.056
        turned(s, [(0, .018, '-'), (.017, .018, 'TiMach'), (.017, .036), (0, .036)], a, d, 12)
        with paint(s, 'TiMach'):                                                # gear case: a rounded plate box over both axes
            pts = [(math.cos(q * RAD) * .031, math.sin(q * RAD) * .031) for q in range(0, 181, 30)] + [(off * 0 + math.cos(q * RAD) * .029, off + math.sin(q * RAD) * .029) for q in range(180, 361, 30)]
            panel(s, pts, a + d * .055, side, up, .040, chamfer=.003)
        turned(s, [(0, .074, '-'), (.0265, .074, 'Alu'), (.0265, .395, 'TiMach'), (.0290, .396), (.0290, .418), (.024, .421, '-'), (0, .421)], a, d, 18)
        m = a + up * off
        turned(s, [(0, .074, '-'), (.0245, .074, 'Black'), (.0245, .222), (.020, .227), (0, .227)], m, d, 16)
        for q in (45, 135, 225, 315):
            e = up * math.sin(q * RAD) + side * math.cos(q * RAD)
            hexhead(s, a + d * .035 + e * .022 + up * (off if q > 180 else 0), -d, .0062, small=True)
        bellows(s, a, d, .432, L - .112, .0205, .0300, 8, 14)
        turned(s, [(0, L - .114, '-'), (.0225, L - .114, 'TiMach'), (.0225, L - .098, 'Chrome'), (.0115, L - .097), (.0115, L - .070, 'TiMach'), (.0140, L - .070), (.0140, L - .030, '-'), (0, L - .030)], a, d, 12)


def y(hub, dd):
    return hub.y - dd


def motor_mars(truck):
    m = truck['motor']
    R, L, F, P = m['diameter'] / 2, m['length'], m['face'], m['pilot']
    st, ro, O = Solid(), Solid(), V(0, 0, 0)
    ring = lambda r, yy, a: V(r * math.sin(a), yy, r * math.cos(a))
    # sealed can: mounting flange, smooth painted shell, planetary stage in its own bolted housing
    turned(st, [(0, -.004, 'TiMach'), (.0445, -.004), (.0445, 0), (.118, 0), (.120, .002), (.120, .012), (.116, .016), (.128, .017, 'Paint'), (R - .030, .018), (R - .010, .026), (R - .001, .040), (R, .100, 'TiMach'),
                (R + .0015, .101), (R + .0015, .113), (.166, .121), (.166, .150), (.162, .158), (.150, .160), (0, .160)], O, 'Y', 48)
    for i in range(12):
        a = math.tau * (i + .5) / 12
        hexhead(st, ring(.1735, .1165, a), Y, .0055, small=True)
    for i in range(12):                                                         # short ribs carry the planet stage's housing
        a = math.tau * i / 12
        e, t = ring(1, 0, a), ring(1, 0, a + math.pi / 2)
        bar(st, (e * .1665 + Y * .120, t * .0035, e * .0065), (e * .1645 + Y * .150, t * .0030, e * .0020), skin='TiMach')
    p, e = ring(R - .004, .066, 28 * RAD), ring(1, 0, 28 * RAD)                 # purge port on the shell
    turned(st, [(0, 0, '-'), (.012, 0, 'TiMach'), (.012, .008), (0, .008)], p, e, 10)
    hexhead(st, p + e * .007, e, .0070, small=True)
    # rotor: labyrinth ring, output flange, hub face for the wheel
    turned(ro, [(0, .1615, 'TiMach'), (.158, .1615), (.158, .164), (.1705, .164), (.1705, .1765), (.1650, .1785), (.158, .184), (F, .186), (F, L - .0005), (.140, L - .0005), (.138, L - .004), (.112, L - .004),
                (.110, L - .0005), (.045, L - .0005, '-'), (0, L - .0005)], O, 'Y', 48)
    turned(ro, [(0, L - .02, '-'), (.0475, L - .02, 'TiMach'), (.0475, L + P - .004), (.043, L + P), (.028, L + P), (.026, L + P - .004), (0, L + P - .004)], O, 'Y', 28)
    return {'Stator': st, 'Rotor': ro}
