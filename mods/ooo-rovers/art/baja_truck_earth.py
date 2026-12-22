"""The Earth Baja truck's corner and hub motor in full detail, after desert race trucks: plate shock tower, boxed lower arm,
tube upper arm on ball joints, machined upright, coil-over beside a bypass shock, electric steering actuator; outer-rotor
motor with a ring disc and an inside caliper. Every unit is self-contained: no line runs to the body.

Weld beads, the can's grooves and the bolt pads are painted (baja_truck_surfaces.py); the mesh goes to silhouettes."""
import math

from mathutils import Vector

import geo
from baja_truck_detail import Solid, ball_joint, band, bar, ear, hexhead, panel, pipe, round_path, spring, stitch, through, turned, weld, weld_ring
from baja_truck_kit import X, Y, Z, paint
from geo import V

RAD = math.pi / 180


def rounded(hx, hy, r, seg=2):
    """Section of a rectangular tube."""
    out = []
    for cx, cy, q in ((hx - r, hy - r, 0), (r - hx, hy - r, 90), (r - hx, r - hy, 180), (hx - r, r - hy, 270)):
        out += [(cx + r * math.cos((q + 90 * i / seg) * RAD), cy + r * math.sin((q + 90 * i / seg) * RAD)) for i in range(seg + 1)]
    return out


def box_tube(s, a, b, u, v, hu, hv, r=.007):
    """Rectangular tube from a to b, half sizes hu and hv along u and v."""
    a, b, u, v = Vector(a), Vector(b), Vector(u), Vector(v)
    s.rings([[p + u * x + v * y for x, y in rounded(hu, hv, r)] for p in (a, b)])


class EarthDetail:
    """Mixed into baja_truck_corner.Corner."""
    ZC, ZB = -.110, .105                                      # coil-over and bypass, across the truck's length
    LEG = .25                                                 # arm roots, half spread

    # -- on the frame ----------------------------------------------------------------------------------------------------
    def base(self):
        s, E, q = self.s['Base'], self.E, self.q
        t, ti = q['springTop'], q['tieInner']
        x = lambda h: h - self.H
        beams = ((.575, .655), (1.0, 1.08), (1.46, 1.60))
        with paint(s, 'Powder'):
            for z in (-self.LEG, self.LEG):
                box_tube(s, E(.565, .0225, z), E(1.60, .0225, z), Y, Z, .0225, .040)
                for h in ('lowerHinge', 'upperHinge'):
                    c = q[h]
                    for dz in (-.038, .038):
                        panel(s, ear([(c.x - .058, .030), (c.x + .058, .030)], (c.x, c.y), .034), V(0, 0, z + dz), X, Y, .012)
                        g = 1 if dz > 0 else -1
                        o = V(0, .0455, z + dz + g * .007)
                        weld(s, [o + X * (c.x - .054), o + X * (c.x + .054)], Y + Z * g)
            for h0, h1 in beams:
                box_tube(s, E((h0 + h1) / 2, .0215, -.212), E((h0 + h1) / 2, .0215, .212), X, Y, (h1 - h0) / 2, .0185)
                for g in (-1, 1):
                    weld(s, [E(h0 + .004, .041, g * .2085), E(h1 - .004, .041, g * .2085)], Y - Z * g)
                for h, e in ((h0, -1), (h1, 1)):
                    if h < 1.59:
                        weld(s, [E(h, .036, -.2095), E(h, .006, -.2095)], X * e + Z, .0034)
                        weld(s, [E(h, .036, .2095), E(h, .006, .2095)], X * e - Z, .0034)
            # shear panels with flared holes, stitched to the posts and beams
            for h0, h1, holes in ((.655, 1.0, [(-.128, .046), (0, .046), (.128, .046)]), (1.08, 1.46, [(-.104, .062), (.104, .062)])):
                m = (h0 + h1) / 2
                rows = [(dh, z, r) for z, r in holes for dh in ((-.090, .090) if h0 > 1 else (0,))]
                panel(s, [(-.213, -(h1 - h0) / 2 - .004), (.213, -(h1 - h0) / 2 - .004), (.213, (h1 - h0) / 2 + .004), (-.213, (h1 - h0) / 2 + .004)],
                      E(m, .020), Z, X, .004, [(z, dh, r) for dh, z, r in rows], flare=-.009, n=12, lean=True)
                for g in (-1, 1):
                    stitch(s, E(h0 + .02, .0225, g * .2095), E(h1 - .02, .0225, g * .2095), Y - Z * g)
                stitch(s, E(h0 + .001, .0225, -.19), E(h0 + .001, .0225, .19), Y + X)
            # shock tower: three gussets, a folded cap, a stiffening flange along the outer gussets
            foot, top = [(x(1.20), .036), (x(1.598), .036)], (t.x + .042, t.y + .008)
            rim = [foot[0], foot[1], top, (t.x + .026, t.y + .036), (t.x - .030, t.y + .034)]
            for z in (-.212, 0, .212):
                panel(s, rim, V(0, 0, z), X, Y, .008, [(.478, .104, .040)] + ([(.372, .066, .016, 8)] if z else []), flare=.007 if z >= 0 else -.007, n=12, lean=z == 0)
                for g in ((-1, 1) if z == 0 else (-1 if z > 0 else 1,)):
                    weld(s, [V(x(1.215), .0455, z + g * .0045), V(x(1.59), .0455, z + g * .0045)], Y + Z * g)
            for g in (-1, 1):
                a, b = V(rim[0][0], rim[0][1] + .008, g * .223), V(rim[4][0], rim[4][1], g * .223)
                n = (b - a).cross(Z).normalized()
                bar(s, (a, Z * .014, n * .002), (b, Z * .014, n * .002))
            a, b = V(foot[1][0] + .001, .010, 0), V(top[0] + .001, top[1] + .004, 0)
            d = (b - a).normalized()
            L = (b - a).length
            panel(s, [(0, -.226), (L, -.226), (L, .226), (0, .226)], a, d, Z, .005,
                  [(L * .55, zz, .038) for zz in (-.148, 0, .148)], flare=-.008 if d.cross(Z).x > 0 else .008, n=12, lean=True)
            for z in (-.212, .212):
                g = 1 if z > 0 else -1
                e = V(0, 0, z + g * .0055) - X * .0025
                weld(s, [a + d * .03 + e, b - d * .01 + e], Z * g - X * .7)
            # steering ram clevis on the front post
            for dx in (-.045, .045):
                panel(s, ear([(.030, .222), (.030, .288)], (ti.y, ti.z), .027), V(ti.x + dx, 0, 0), Y, Z, .012)
                g = 1 if dx > 0 else -1
                weld(s, [V(ti.x + dx + g * .007, .0455, .222), V(ti.x + dx + g * .007, .0455, .286)], Y + X * g)
        with paint(s, 'Steel'):
            turned(s, [(0, -.2165, '-'), (.0185, -.2165, 'Steel'), (.0185, .2165, '-'), (0, .2165)], V(t.x, t.y, 0), 'Z', 10)     # shock pin
        for g in (-1, 1):
            hexhead(s, V(t.x, t.y, g * .2165), Z * g, .028, .024)
        for z in (-self.LEG, self.LEG):
            for h in ('lowerHinge', 'upperHinge'):
                through(s, q[h] + Z * z, Z, .0445, .014, .021, pin=False, small=True)
        through(s, ti, X, .0515, .010, .016, pin=False, small=True)
        for h0, h1 in beams:                                                    # frame bolts
            for z in (-.170, 0, .170):
                hexhead(s, E((h0 + h1) / 2, .040, z), Y, .0125, small=True)

    # -- arms ------------------------------------------------------------------------------------------------------------
    def pivot(self, s, c, R=.030, half=.030, surf='Powder'):
        """Hinge eye of an arm; its ends, bushing and sleeve lie between Base's lugs."""
        turned(s, [(0, -half, '-'), (R, -half, surf), (R, half, '-'), (0, half)], c, 'Z', 14)

    def lower(self):
        s, A = self.s['LowerArm'], lambda u, n=0., z=0.: self.on_arm('lowerHinge', u, n, z)
        n, d, b, sb = self.k.n, self.k.d, self.q['lowerBall'], self.q['springBottom']
        f, h = self.t['corner']['springOnArm']
        L = self.k.arm.length
        s.painted = False                                       # seen from close by, so these beads are real
        with paint(s, 'Powder'):
            for g in (-1, 1):                                                   # boxed legs of 3 mm plate, seams welded outside
                bar(s, (A(.028, 0, g * .25), Z * .024, n * .023), (A(.16, -.007, g * .222), Z * .034, n * .032), (A(.34, -.016, g * .185), Z * .045, n * .040),
                    (A(.64, -.024, g * .115), Z * .060, n * .043), (A(.80, -.014, g * .066), Z * .044, n * .031), (A(.962, 0, g * .020), Z * .026, n * .019),
                    weld_edges=((1, 2) if g > 0 else (0, 3)))
                weld(s, [A(.030, .024, g * .275), A(.030, .024, g * .226)], n - d, .0045)
            o = A(0, 0)                                                         # web skins between the legs
            deck = [(.40, -.165), (.64, -.100), (.80, -.052), (.945, -.012), (.945, .012), (.80, .052), (.64, .100), (.40, .165), (.455, .085), (.475, 0), (.455, -.085)]
            for nn, holes, fl in ((.0085, [(.752 * L, 0, .024)], -.007), (-.040, [(.60 * L, -.040, .026), (.60 * L, .040, .026), (.745 * L, 0, .022)], .007)):
                panel(s, [(u * L, z) for u, z in deck], o + n * nn, d, Z, .004, holes, flare=fl, n=12, lean=True)
            for g in (-1, 1):
                weld(s, [A(.42, .012, g * .118), A(.60, .012, g * .066), A(.80, .012, g * .027), A(.90, .012, g * .008)], n - Z * g * .6, .0045)
            for zc in (self.ZC, self.ZB):                                       # shock clevises with a shear web behind
                for z in (zc - .042, zc + .042):
                    panel(s, ear([(-.078, 0), (.078, 0)], (0, h - .010), .031), A(f, .010, z), d, n, .012)
                    g = 1 if z > zc else -1
                    weld(s, [A(f - .080, .0195, z + g * .0075), A(f + .080, .0195, z + g * .0075)], n + Z * g, .005)
                panel(s, [(-.037, 0), (.037, 0), (.037, .046), (-.037, .046)], A(f - .055, .008, zc), Z, n, .006)
            weld_ring(s, b - d * .031, -d, .020, .0045)
        for g in (-1, 1):
            self.pivot(s, A(0, 0, g * .25))
        ball_joint(s, b, 'X', cup='Powder', n=14, lean=True)
        for zc in (self.ZC, self.ZB):
            through(s, sb + Z * zc, Z, .0485, .014, .021, small=True)

    def upper(self):
        s, A = self.s['UpperArm'], lambda u, n=0., z=0.: self.on_arm('upperHinge', u, n, z)
        n, d, b, L = self.k.n, self.k.d, self.q['upperBall'], self.k.arm.length
        with paint(s, 'Powder'):
            for g in (-1, 1):                                                   # legs run wide past both shocks, then close
                pipe(s, round_path([A(.028, 0, g * .25), A(.60, 0, g * .235), A(.966, 0, g * .024)], .16, 3), .022, 14)
                weld_ring(s, A(.036, 0, g * .25), d, .022)
            pipe(s, [A(.77, 0, -.130), A(.77, 0, .130)], .016, 10)
            for g in (-1, 1):
                weld_ring(s, A(.77, 0, g * .108), -Z * g, .016, .004)
            deck = [(.775, -.125), (.945, -.026), (.945, .026), (.775, .125)]
            for nn in (.017,):
                panel(s, [(u * L, z) for u, z in deck], A(0, nn), d, Z, .004, [(.842 * L, 0, .030)], flare=-.007, n=12, lean=True)
                for g in (-1, 1):
                    weld(s, [A(.785, nn + .002, g * .115), A(.935, nn + .002, g * .028)], n - Z * g * .3, .004)
            weld(s, [A(.966, .016, -.036), A(.966, .023, -.018), A(.966, .023, .018), A(.966, .016, .036)], n + d, .005)
        for g in (-1, 1):
            self.pivot(s, A(0, 0, g * .25))
        ball_joint(s, b, 'X', R=.033, cup='Powder', n=14, lean=True)

    # -- wheel carrier ---------------------------------------------------------------------------------------------------
    def upright(self):
        s, q, k = self.s['Upright'], self.q, self.k
        hub, ub, lb, to = k.hub, q['upperBall'], q['lowerBall'], q['tieOuter']
        y = lambda dd: hub.y - dd
        arc = lambda r, a0, a1, m: [(r * math.sin(a * RAD), r * math.cos(a * RAD)) for a in (a0 + (a1 - a0) * i / m for i in range(m + 1))]
        right = [(-.134, .024), (-.126, .031), (-.104, .052)] + arc(.104, -38, 42, 5) + [(.108, .056), (.140, .036), (.176, .030), (.184, .023)]
        outline = right + [(a, -b) for a, b in right[::-1]]
        with paint(s, 'Alu'):
            panel(s, outline, V(hub.x, y(.050), 0), X, Z, .056, [(.118, 0, .020, 12), (-.092, 0, .013, 10)], chamfer=.004)
            for g in (-1, 1):                                                   # ribs left standing by the pockets
                bar(s, (V(hub.x + .060, y(.082), g * .052), Z * .005, Y * .009), (V(hub.x + .168, y(.080), g * .021), Z * .004, Y * .005))
                bar(s, (V(hub.x - .045, y(.082), g * .056), Z * .005, Y * .009), (V(hub.x - .118, y(.080), g * .018), Z * .004, Y * .005))
            turned(s, [(.100, y(.024)), (.112, y(.024)), (.118, y(.018)), (.150, y(.018)), (.150, y(0)), (.100, y(0))],
                   V(hub.x, 0, 0), 'Y', 32, closed=True)
            turned(s, [(0, y(.070), '-'), (.060, y(.070), 'Alu'), (.060, y(.084)), (.054, y(.090), 'Black'), (.036, y(.094)), (0, y(.094))], V(hub.x, 0, 0), 'Y', 20)   # cap over the bore
            r = Z * .046                                                        # steering arm, bolted to the body
            bar(s, (V(hub.x + .020, y(.050), .075), X * .046, Y * .021), (V(hub.x + .052, y(.055), .125), X * .040, Y * .019),
                (V(to.x, to.y + .012, to.z - .052), X * .034, Y * .017), (V(to.x, to.y + .002, to.z - .034), X * .034, Y * .017), edge=.004)
            for dx in (-.028, .028):
                panel(s, ear([(to.y - .016, to.z - .046), (to.y + .022, to.z - .046)], (to.y, to.z), .021), V(to.x + dx, 0, 0), Y, Z, .011)
        through(s, to, X, .034, .009, .0145, pin=False, small=True)
        for a in (-42, -14, 14, 42):                                            # motor bolts
            for g in (-1, 1):
                hexhead(s, V(hub.x + .134 * math.sin(a * RAD), y(.018), g * .134 * math.cos(a * RAD)), -Y, .0105, small=True)
        for dx in (-.004, .044):
            hexhead(s, V(hub.x + dx + .012, y(.072), .098), -Y, .0095, small=True)
        for b, g in ((ub, 1), (lb, -1)):                                        # ball joint pins, nuts at both ends
            turned(s, [(0, -.066, '-'), (.0125, -.066, 'Steel'), (.0125, .036, '-'), (0, .036)], b, X * g, 10)
        hexhead(s, ub + X * .036, X, .0175, .009)
        hexhead(s, lb - X * .036, -X, .0195, .015)
        hexhead(s, V(hub.x + .1385, y(.050), 0), -X, .0145, .014)

    # -- shocks ------------------------------------------------------------------------------------------------------------
    def eye(self, s, c, d, r_neck, collar, surf='Alu'):
        """Shock end: bearing eye across the truck, neck up to the collar."""
        turned(s, [(0, -.0245, '-'), (.0195, -.0245, 'Chrome'), (.0225, -.0215, surf), (.0290, -.0215), (.0290, .0215), (.0225, .0215, 'Chrome'),
                   (.0195, .0245, '-'), (0, .0245)], c, 'Z', 14)
        turned(s, [(0, .018, '-'), (r_neck, .018, surf), (r_neck, collar, '-'), (0, collar)], c, d, 12)

    def spring(self):
        q, d, up, lo, coil = self.q, self.ds, self.s['SpringUpper'], self.s['SpringLower'], self.s['Coil']
        side = Z.cross(d).normalized()
        side = side if side.y > 0 else -side                                    # square to the shocks, facing outboard
        L = self.lmin - .075
        R = self.lmax - L + .05                                                 # 50 mm of rod still inside at full droop
        assert R < self.lmin - .03, (self.t['name'], 'rod bottoms', R, self.lmin)
        # 4.5 in bypass shock
        a, b = q['springTop'] + Z * self.ZB, q['springBottom'] + Z * self.ZB
        self.eye(up, a, d, .023, .034)
        turned(up, [(0, .030, '-'), (.026, .030, 'Black'), (.0600, .042), (.0600, .069), (.0570, .071, 'Blue'), (.0570, L - .056, 'Black'), (.0610, L - .054),
                    (.0610, L - .004), (.030, L, 'Rubber'), (.027, L + .012, '-'), (0, L + .012)], a, d, 26)
        for w, t0, t1 in ((-56, .105, .57), (-8, .155, L - .085), (44, .125, .50)):                    # bypass tubes, each its own length
            e = side * math.cos(w * RAD) + Z * math.sin(w * RAD)
            with paint(up, 'Steel'):
                pipe(up, round_path([a + d * t0 + e * .050, a + d * t0 + e * .0705, a + d * t1 + e * .0705, a + d * t1 + e * .050], .020, 2), .0105, 7)
            v = a + d * (t0 - .002) + e * .0705                                 # check valve and its adjuster at the upper end
            turned(up, [(0, -.021, 'Red'), (.0090, -.021), (.0095, -.012, 'Black'), (.0135, -.011), (.0135, .040), (0, .041)], v, d, 9)
        r0 = a + side * .137 + d * .050                                         # its reservoir on a machined bridge
        self.reservoir(up, r0, d, .038, .315, 'Black', 18)
        bar(up, (a + side * .040 + d * .054, Z * .022, d * .013), (a + side * .088 + d * .058, Z * .017, d * .012), (r0 + d * .016 - side * .020, Z * .024, d * .013), edge=.003, skin='Alu')
        clip = r0 + d * .235
        band(up, clip, d, .038, .0025, .016, 18)
        bar(up, (clip - side * .088, Z * .014, d * .008), (clip - side * .036, Z * .014, d * .008), skin='Alu')
        # 3 in coil-over, its reservoir on a bridge too
        a2, b2 = q['springTop'] + Z * self.ZC, q['springBottom'] + Z * self.ZC
        self.eye(up, a2, d, .021, .032)
        turned(up, [(0, .028, '-'), (.024, .028, 'Black'), (.0415, .037), (.0415, .050), (.0400, .051, 'Alu'), (.0400, L - .002), (.022, L, 'Rubber'), (.020, L + .012, '-'), (0, L + .012)],
               a2, d, 20)
        r1 = a2 + side * .121 + d * .075 - Z * .012
        self.reservoir(up, r1, d, .030, .255, 'Black', 16)
        bar(up, (a2 + side * .024 + d * .043, Z * .016, d * .008), (a2 + side * .078 + d * .062 - Z * .004, Z * .013, d * .009), (r1 + d * .014 - side * .016, Z * .018, d * .011), edge=.003, skin='Alu')
        c = r1 + d * .130                                                       # and hangs on the bypass shock's one
        o = r0 + d * ((c - r0).dot(d))
        band(up, c, d, .030, .0025, .013, 16)
        e = (o - c).normalized()
        bar(up, (c + e * .029, side * .008, d * .006), (o - e * .037, side * .008, d * .006), skin='Alu')
        # rods, lower eyes, bump rubbers
        for bb, rr, body in ((b, .016, .026), (b2, .0125, .024)):
            self.eye(lo, bb, -d, body - .003, .034)
            turned(lo, [(0, -.034, '-'), (body, -.034, 'Alu'), (body, -.052), (rr + .004, -.062, 'Chrome'), (rr, -.063), (rr, -R, '-'), (0, -R)], bb, d, 16)
        # springs: see SPRING in baja_trucks.json for the sums
        S = self.t['corner']['coil']
        w, rm, s0, s1 = S['wire'] / 2, S['mean'] / 2, .055, .075
        ro = rm + w
        turned(coil, [(.0405, s0 - .014, 'Black'), (ro + .004, s0 - .003), (ro + .004, s0 + .006), (rm - w - .002, s0 + .018),
                      (.0405, s0 + .018, '-')], a2, d, 22, closed=True)
        turned(coil, [(.0130, s1 - .012, 'Black'), (ro + .003, s1 - .002), (ro + .003, s1 + .006), (rm - w - .002, s1 + .020), (.0130, s1 + .020, '-')],
               b2, -d, 22, closed=True)
        p0, p1 = a2 + d * (s0 + .006), b2 - d * (s1 + .006)
        m = p0.lerp(p1, S['split'])
        turned(coil, [(.0405, -.018, 'Black'), (ro + .002, -.005), (ro + .002, .005), (.0405, .018, '-')],
               m, d, 22, closed=True)
        with paint(coil, 'SpringRed'):
            n = S['turns']
            spring(coil, p0, m - d * .005, rm, w, round(n * S['split'] * 2) / 2, 6, 18)
            spring(coil, m + d * .005, p1, rm, w, round(n * (1 - S['split']) * 2) / 2, 6, 18)

    def reservoir(self, s, c, d, r, L, surf, n):
        turned(s, [(0, -.002, 'Alu'), (r - .005, -.002), (r, .004), (r, .024, surf), (r, L - .026, 'Alu'), (r, L - .006), (r - .005, L), (0, L)], c, d, n)

    def tierod(self):
        """Self-contained electric steering actuator: motor beside the screw, gear case across both, chromed rod, spherical ends."""
        s, a, b = self.s['TieRod'], self.q['tieInner'], self.q['tieOuter']
        d, L = (b - a).normalized(), (b - a).length
        side = d.cross(X).normalized()
        up = side.cross(d).normalized()
        up = up if up.x > 0 else -up
        off = .050
        ball_joint(s, a, 'X', R=.025, half=.018, bore=.0105, reach=.0385, n=12, lean=True)
        ball_joint(s, b, 'X', R=.0205, half=.013, bore=.0095, reach=.0222, n=12, cup='Steel', lean=True)
        turned(s, [(0, .020, '-'), (.017, .020, 'Steel'), (.017, .040, '-'), (0, .040)], a, d, 12)
        with paint(s, 'Alu'):
            pts = [(math.cos(q * RAD) * .031, -math.sin(q * RAD) * .031) for q in range(0, 181, 30)] + [(-math.cos(q * RAD) * .025, off + math.sin(q * RAD) * .025) for q in range(0, 181, 30)]
            panel(s, pts, a + d * .056, side, up, .036, chamfer=.003)
        turned(s, [(0, .070, '-'), (.0285, .070, 'Powder'), (.0285, .452, 'Black'), (.0315, .453), (.0315, .487), (.0145, .494, 'Chrome'), (.0125, .494), (.0125, L - .080, 'Steel'),
                   (.0145, L - .080), (.0145, L - .034, '-'), (0, L - .034)], a, d, 18)
        turned(s, [(0, .072, '-'), (.0215, .072, 'Black'), (.0215, .196), (.017, .202), (0, .202)], a + up * off, d, 16)


def motor_earth(truck):
    m = truck['motor']
    R, L, F, P = m['diameter'] / 2, m['length'], m['face'], m['pilot']
    st, ro, O = Solid(), Solid(), V(0, 0, 0)
    ring = lambda r, y, a: V(r * math.sin(a), y, r * math.cos(a))
    # stator: mounting flange, carrier, dust shield behind the disc
    turned(st, [(0, -.004, 'Alu'), (.0445, -.004), (.0445, 0), (.147, 0), (.150, .003), (.150, .017), (.127, .022), (.127, .060, 'Black'),
                (.203, .061, '-'), (.203, .066), (.130, .066), (.130, .20), (0, .20)], O, 'Y', 36)
    # caliper: grips the ring disc's inner edge from the flange side
    sector = lambda prof, a0, a1, surf, n: turned(st, prof, O, 'Y', n, surf=surf, closed=True, a0=a0, a1=a1)
    top = geo.basis(Y)[0]
    mid = math.atan2(X.dot(geo.basis(Y)[1]), X.dot(top))
    w, c = 27 * RAD, .004
    sector([(.120, .020 + c), (.120 + c, .020), (.200 - c, .020), (.200, .020 + c), (.200, .034), (.165, .034, '-'), (.165, .071), (.120, .071)], mid - w, mid + w, 'Caliper', 6)
    for w in (-1, 1):
        a = mid + w * 14 * RAD                                                  # a pad shows past each end
        sector([(.170, .0345), (.203, .0345), (.203, .0385, '-'), (.170, .0385)], a - 11 * RAD, a + 11 * RAD, 'Steel', 3)
        p = ring(.181, 0, math.pi / 2 + w * 13 * RAD)
        turned(st, [(0, -.012, 'Caliper'), (.018, -.012), (.021, -.009), (.021, -.003, '-'), (0, -.003)], V(p.x, .024, p.z), 'Y', 14)
        hexhead(st, ring(.160, .020, math.pi / 2 + w * 22 * RAD), -Y, .0075, small=True)
    # rotor: ring disc bolted to the can, machined can with ribs, hub face for the wheel
    turned(ro, [(.168, .039), (.2095, .039), (.2095, .051), (.168, .051)], O, 'Y', 48, surf='Disc', closed=True)
    turned(ro, [(.2035, .036, 'Black'), (R - .003, .036), (R, .039), (R, .195), (R - .004, .200), (.205, .210), (.146, .223, 'Alu'), (F, .234), (F, L - .0005), (.045, L - .0005, '-'),
                (.045, .208), (.2035, .208)], O, 'Y', 48, surf='Black', closed=True)
    for i in range(12):
        a = math.tau * i / 12
        e, t = ring(1, 0, a), ring(1, 0, a + math.pi / 2)
        bar(ro, (e * .146 + Y * .2215, t * .0055, Y * .006), (e * .203 + Y * .2085, t * .0042, Y * .0055), skin='Black')
    for i in range(12):
        hexhead(ro, ring(.182, .2145, math.tau * (i + .5) / 12), Y + ring(.24, 0, math.tau * (i + .5) / 12), .0085, small=True)
    for i in range(12):                                                         # disc bobbins
        hexhead(ro, ring(.2145, .036, math.tau * (i + .5) / 12), -Y, .0068, small=True)
    turned(ro, [(0, L - .02, '-'), (.0475, L - .02, 'Alu'), (.0475, L + P - .004), (.043, L + P), (.028, L + P), (.026, L + P - .004), (0, L + P - .004)], O, 'Y', 28)
    return {'Stator': st, 'Rotor': ro}
