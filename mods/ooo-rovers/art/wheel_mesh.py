"""WheelMesh, after the Lunar Roving Vehicle's wheel (research 3.1): a tyre of woven zinc-coated wire, titanium chevron
straps riveted over the tread, a titanium bump stop inside (a ring at 0.79 R held by 20 arched hoops per side), a rim
drum, a spun aluminium disc with two rows of rivets and a white hub cap.

The weave is real geometry (the game has no see-through). Each wire is a closed triangular tube that shades round. Two
families of 72 wires cross at 45 degrees on the tyre's surface (loxodromes, so the cells stay square from the bead to
the crown); every crossing is a vertex, where one wire lies over and the other under, alternating along both, as in
plain weave. Cells are about 2.5 times the real ones and the wire 2.6 mm instead of 0.8 mm: finer wire shimmers from
a distance and would not fit the budget.

Wheel: wires, bead clamps, straps and rivets. Inner: rim drum, bump stop, disc, hub, cap.
"""
import bisect
import math

from mathutils import Vector

from geo import Shape
from wheels import Chevron, catmull, tag

DEG = math.pi / 180


class MeshWheel(Chevron):
    SURFACES = ['Wire', 'Clamp', 'Strap', 'Rivet', 'Disc', 'Cap', 'Frame', 'Drum']
    # Atlas, top down, all laid out by hand except the last block: the wires unrolled into thin strips (packing 144 long
    # thin islands wastes nearly all of the atlas), each solid of revolution unrolled into a band (packed rings waste
    # their middles), the straps in cells, the studs in small cells (packed, they fall between texels), then the rest
    # packed below (REST_V1 follows the layout down).
    U0, U_SPAN, REST_V1 = .006, .988, .3
    WIRE_V0, WIRE_V1, WIRE_COLS = .88, .994, 3
    V_SCALE = .26         # v per metre of profile across a band: 5.3 px/cm; u runs once round
    N = 72                # wires per family
    RW = .0013            # wire radius
    STRAP_T = .0009
    STRAP_W = .030
    GAP = .0003           # between crossing straps: faces that touch bake black (no light reaches them)
    CHEVRONS = 32
    BEAD_Y, BEAD_R = .088, .236

    def __init__(self, p):
        super().__init__(p)
        self.cursor = self.WIRE_V0 - .006
        self.strap_count = 0
        self.stud_count = 0
        self.top = self.R + self.hg                 # strap tops: skin + grouser height
        # Wire tops, then a strap, its raised partner and a rivet head stack up to about R + h at the crown.
        mid_crown = self.top - 2 * self.STRAP_T - 2 * self.RW - self.GAP - .0004
        y_max = self.e - 2 * self.RW
        # Half profile of the wires' middle surface, (y, r), inboard bead to crown; mirrored for the outboard half.
        half = [(-self.BEAD_Y, self.BEAD_R), (-.103, .259), (-y_max + .0004, .296), (-y_max, .333), (-.103, .366),
                (-.080, .391), (-.045, mid_crown - .0018), (0., mid_crown)]
        ctrl = half + [(-y, r) for y, r in reversed(half[:-1])]
        pts = catmull(ctrl, 24)
        self.prof = self.resample(pts)

    def band(self, loop):
        """The next free band of the atlas for an unrolled solid of revolution with this profile loop."""
        per = sum(math.hypot(loop[k][0] - loop[k - 1][0], loop[k][1] - loop[k - 1][1]) for k in range(len(loop)))
        v0 = self.cursor - per * self.V_SCALE
        self.cursor = v0 - .006
        self.REST_V1 = self.cursor
        return (self.U0, self.U0 + self.U_SPAN, v0, self.V_SCALE)

    def turned(self, s, loop, n):
        s.revolve(loop, (0, 0, 0), 'Y', n, uv=self.band(loop))

    @staticmethod
    def resample(pts):
        """(s, y, r, ny, nr, phi) along the profile: arc length, point, outward normal, and phi = integral ds / r, the
        turn a 45 degree wire makes about the axle."""
        out, s, phi = [], 0., 0.
        for i, (y, r) in enumerate(pts):
            if i:
                py, pr = pts[i - 1]
                ds = math.hypot(y - py, r - pr)
                s += ds
                phi += ds / ((r + pr) / 2)
            a, b = pts[max(i - 1, 0)], pts[min(i + 1, len(pts) - 1)]
            ty, tr = b[0] - a[0], b[1] - a[1]
            k = math.hypot(ty, tr)
            out.append((s, y, r, -tr / k, ty / k, phi))
        return out

    def at_phi(self, phi):
        """Profile point where the wire has turned phi (linear between samples)."""
        phis = [q[5] for q in self.prof]
        i = min(max(bisect.bisect_left(phis, phi), 1), len(phis) - 1)
        a, b = self.prof[i - 1], self.prof[i]
        t = (phi - a[5]) / (b[5] - a[5])
        return [a[k] + (b[k] - a[k]) * t for k in range(6)]

    def at_s(self, s):
        ss = [q[0] for q in self.prof]
        i = min(max(bisect.bisect_left(ss, s), 1), len(ss) - 1)
        a, b = self.prof[i - 1], self.prof[i]
        t = (s - a[0]) / (b[0] - a[0])
        return [a[k] + (b[k] - a[k]) * t for k in range(6)]

    def r_at(self, y):
        """Radius of the wires' middle surface at axle offset y (from the wheel's centre plane), over the tread where
        the straps lie (there r rises to the crown and falls again, one value per y). None on the steep shoulders."""
        top = getattr(self, '_top', None)
        if top is None:
            top = self._top = sorted((q[1], q[2]) for q in self.prof if q[2] > .375)
        ys = [q[0] for q in top]
        if not ys[0] <= y <= ys[-1]:
            return None, 0.
        i = min(max(bisect.bisect_left(ys, y), 1), len(ys) - 1)
        (y0, r0), (y1, r1) = top[i - 1], top[i]
        # Full weight over the crown, fading to none 15 mm before the shoulders.
        return r0 + (r1 - r0) * (y - y0) / (y1 - y0), min(1., (y - ys[0]) / .015, (ys[-1] - y) / .015)

    def conform(self, p, lift):
        """p moved along its radius so it lies lift above the wires' middle surface (less so towards the shoulders,
        where the strap's ends lie flat on a surface that hardly curves across them)."""
        r, weight = self.r_at(p.y - self.c)
        if r is None:
            return p
        rad = Vector((p.x, 0., p.z))
        return p + rad.normalized() * (r + lift - rad.length) * weight

    def surf(self, q, theta, lift=0.):
        """Part point and outward normal at profile sample q, angle theta, 'lift' above the middle surface."""
        _, y, r, ny, nr, _ = q
        rad = Vector((math.cos(theta), 0, math.sin(theta)))
        n = rad * nr + Vector((0, ny, 0))
        return rad * r + Vector((0, self.c + y, 0)) + n * lift, n

    # -- the weave -----------------------------------------------------------------------------------------------------
    def weave(self, s):
        total = self.prof[-1][5]
        step = math.pi / self.N
        ks = [k for k in range(int(total / step) + 2) if 0 < (k + .5) * step < total]
        tri = [(0., self.RW), (.866 * self.RW, -.5 * self.RW), (-.866 * self.RW, -.5 * self.RW)]
        f0 = len(s.bm.faces)
        for fam in (1, -1):
            for i in range(self.N):
                base = 2 * math.pi * i / self.N + (0 if fam > 0 else math.pi / self.N)
                path, ups = [], []
                stations = [(0., 0.)] + [((k + .5) * step, (1 if k % 2 else -1) * fam * self.RW) for k in ks] + \
                           [(total, 0.)]
                for phi, lift in stations:
                    q = self.at_phi(phi)
                    p, n = self.surf(q, base + fam * phi, lift)
                    path.append(p)
                    ups.append(n)
                first = len(s.bm.faces)
                s.sweep(path, tri, ups)
                self.wire_uv(s, first, len(path), (0 if fam > 0 else self.N) + i)
        s.round_faces = [(f0, len(s.bm.faces))]

    def wire_uv(self, s, first, m, index):
        """Pinned UVs for one wire: its three sides as three thin strips side by side in its own cell of the strip area,
        the end caps as small triangles beside them."""
        rows = -(-2 * self.N // self.WIRE_COLS)
        row_h = (self.WIRE_V1 - self.WIRE_V0) / rows
        col_w = self.U_SPAN / self.WIRE_COLS
        u0 = self.U0 + (index % self.WIRE_COLS) * col_w
        v0 = self.WIRE_V0 + (index // self.WIRE_COLS) * row_h
        dv = row_h * .75 / 3
        cap = .0018
        ua, ub = u0 + cap + .0006, u0 + col_w - cap - .0012
        uv = s.bm.loops.layers.uv.verify()
        s.bm.faces.ensure_lookup_table()
        faces = s.bm.faces[first:]
        for q, f in enumerate(faces[:(m - 1) * 3]):
            seg, side = divmod(q, 3)
            corners = ((seg, side), (seg, side + 1), (seg + 1, side + 1), (seg + 1, side))
            for loop, (g, k) in zip(f.loops, corners):
                loop[uv].uv = (ua + (ub - ua) * g / (m - 1), v0 + dv * k)
                loop[uv].pin_uv = True
        for f, uc in zip(faces[(m - 1) * 3:], (u0, ub + .0006)):
            for loop, t in zip(f.loops, ((uc, v0), (uc + cap, v0), (uc + cap / 2, v0 + dv * 2.5))):
                loop[uv].uv = t
                loop[uv].pin_uv = True

    def clamps(self, s):
        """Rings that clamp the wire ends at both beads."""
        for sgn in (-1, 1):
            y = self.c + sgn * self.BEAD_Y
            self.turned(s, [(self.BEAD_R - .008, y - .006), (self.BEAD_R + .006, y - .006), (self.BEAD_R + .008, y - .003),
                       (self.BEAD_R + .008, y + .003), (self.BEAD_R + .006, y + .006), (self.BEAD_R - .008, y + .006)],
                      96)

    # -- chevron straps -------------------------------------------------------------------------------------------------
    def strap(self, s, s0, s1, a0, a1, raised):
        """One titanium strap with round ends, its centre line from profile length s0 at angle a0 to s1 at a1, lying on
        the wire tops (or on its partner's end, where raised). Returns the centre line's (sample, angle) at its middle
        and far end, for the rivets."""
        w, t = self.STRAP_W / 2, self.STRAP_T
        lift = 2 * self.RW + (t + self.GAP if raised else 0.)

        def centre(f):
            return self.at_s(s0 + (s1 - s0) * f), a0 + (a1 - a0) * f

        def frame(f):
            q, a = centre(f)
            p, n = self.surf(q, a)
            pa, _ = self.surf(*centre(f + .01))
            tang = (pa - p).normalized()
            return p + n * lift, n, tang, tang.cross(n).normalized()

        length = (self.surf(*centre(1.))[0] - self.surf(*centre(0.))[0]).length
        loops = []
        stations = [(-math.cos(g), math.sin(g)) for g in (DEG * d for d in (10, 30, 50, 70))] + \
                   [(k / 7 * length / w, 1.) for k in range(8)] + \
                   [(length / w + math.sin(g), math.cos(g)) for g in (DEG * d for d in (20, 40, 60, 80))]
        for along, half in stations:
            # along is in strap half widths from the start; beyond the ends the round caps follow the end tangent.
            f = min(max(along * w / length, 0.), 1.)
            c, n, tang, side = frame(f)
            c = c + tang * (along * w - f * length)
            hw = w * half
            # The tread is round across a strap too: a flat strap stands up to 2 mm off the crown at its edges, and
            # where the arms cross, the lower arm's corners came up through the raised one as light squares. Every
            # corner sits at its own height over the surface below it, so the arms stay GAP apart all over.
            a, b = self.conform(c - side * hw, lift), self.conform(c + side * hw, lift)
            loops.append([a, b, b + n * t, a + n * t])
        first = len(s.bm.faces)
        s.rings(loops, close_u=True)
        self.strap_uv(s, first, loops, [hw * w for _, hw in stations])
        return [centre(.5), centre(1. - .5 * w / length)]

    def strap_uv(self, s, first, loops, half):
        """Pinned UVs for one strap, unrolled into its own cell under the wire strips: bottom, top and the two thin
        sides as four bands, each station at its true distance along the strap and its true width."""
        S = .42                                           # u and v per metre: 8.6 px/cm
        cols = int(self.U_SPAN // .076)
        j = self.strap_count
        self.strap_count += 1
        cell_w = self.U_SPAN / cols
        if j % cols == 0:                                 # a new row of cells
            self.cursor -= .037
        u0 = self.U0 + (j % cols) * cell_w + .002
        v0 = self.cursor
        if j == self.CHEVRONS * 2 - 1:
            self.cursor -= .006
            self.REST_V1 = self.cursor
        w, t = self.STRAP_W / 2 * S, self.STRAP_T * S
        bands = {0: v0 + .001 + w, 2: v0 + .003 + 3 * w, 1: v0 + .005 + 4 * w, 3: v0 + .007 + 4 * w + t}
        cum = [0.]
        for a, b in zip(loops, loops[1:]):
            cum.append(cum[-1] + ((a[0] + a[1]) / 2 - (b[0] + b[1]) / 2).length)

        def uv_of(g, corner, k):
            u = u0 + .002 + cum[g] * S
            hw = half[g] * S
            if k == 0:
                return u, bands[0] + (-hw if corner == 0 else hw)
            if k == 2:
                return u, bands[2] + (hw if corner == 2 else -hw)
            if k == 1:
                return u, bands[1] + (0. if corner == 1 else t)
            return u, bands[3] + (t if corner == 3 else 0.)

        uv = s.bm.loops.layers.uv.verify()
        s.bm.faces.ensure_lookup_table()
        faces = s.bm.faces[first:]
        m = len(loops)
        for q, f in enumerate(faces[:(m - 1) * 4]):
            g, k = divmod(q, 4)
            corners = ((g, k), (g, (k + 1) % 4), (g + 1, (k + 1) % 4), (g + 1, k))
            for loop, (gg, cc) in zip(f.loops, corners):
                loop[uv].uv = uv_of(gg, cc, k)
                loop[uv].pin_uv = True
        assert .004 + cum[-1] * S + .0015 < cell_w, 'strap longer than its atlas cell'
        for f, uc in zip(faces[(m - 1) * 4:], (u0 + .0005, u0 + .004 + cum[-1] * S)):
            for loop, d in zip(f.loops, ((0, 0), (.0012, 0), (.0012, .0012), (0, .0012))):
                loop[uv].uv = (uc + d[0], v0 + .001 + d[1])
                loop[uv].pin_uv = True

    def stud(self, s, p0, p1, r, r1=None):
        """A six-sided stud (rivet head, washer, screw) with pinned UVs in its own small cell: the top unfolded flat with
        the sides around it like a paper cup pressed flat. Packed, these tiny islands fall between texels."""
        STEP, CELL = .0068, .0062
        per_row = int(self.U_SPAN // STEP)
        if self.stud_count % per_row == 0:
            self.stud_v = self.cursor - CELL
            self.cursor = self.stud_v - .003
            self.REST_V1 = self.cursor
        cu = self.U0 + (self.stud_count % per_row) * STEP + CELL / 2
        cv = self.stud_v + CELL / 2
        self.stud_count += 1
        first, first_v = len(s.bm.faces), len(s.bm.verts)
        s.cylinder(p0, p1, r, 6, r1=r1)
        height = (Vector(p1) - Vector(p0)).length
        top_r = r if r1 is None else r1
        reach = top_r + math.hypot(height, r - top_r)
        scale = CELL / 2 / reach * .92
        uv = s.bm.loops.layers.uv.verify()
        s.bm.verts.index_update()
        s.bm.faces.ensure_lookup_table()
        for f in s.bm.faces[first:]:
            rings = {(v.index - first_v) // 6 for v in f.verts}
            for loop in f.loops:
                ring, k = divmod(loop.vert.index - first_v, 6)
                # The cylinder's vertices: six round its base, then six round its top.
                rr = 0. if rings == {0} else (reach if ring == 0 else top_r)
                ang = math.tau * k / 6
                loop[uv].uv = (cu + math.cos(ang) * rr * scale, cv + math.sin(ang) * rr * scale)
                loop[uv].pin_uv = True

    def rivet(self, s, q, a, lift):
        p, n = self.surf(q, a, lift)
        self.stud(s, p - n * .0004, p + n * .0005, .0062)               # washer
        self.stud(s, p + n * .0005, p + n * .0013, .0042, .0030)        # flat-topped head

    def straps(self, s, slots):
        smid = self.prof[-1][0] / 2
        reach = .102                                      # profile length from the centre line to a strap's end
        lead = .060 / self.R                              # the apex leads the ends
        f0 = len(s.bm.faces)
        rivets = []
        for i in range(self.CHEVRONS):
            a0 = i * 2 * math.pi / self.CHEVRONS
            for sgn, raised in ((-1, False), (1, True)):
                # Each arm starts a little past the centre line, so the two overlap under the apex rivet.
                # The lower arm stops under the apex rivet's washer, so nothing shows through the raised one.
                past = .014 if raised else .003
                ends = self.strap(s, smid - sgn * past, smid + sgn * reach, a0 + lead * past / reach, a0 - lead, raised)
                rivets += [(q, a, raised) for q, a in ends]
            rivets.append((self.at_s(smid), a0, True))
        tag(s.bm, f0, slots.index['Strap'])
        f0 = len(s.bm.faces)
        for q, a, raised in rivets:
            self.rivet(s, q, a, 2 * self.RW + self.STRAP_T * (2 if raised else 1) + (self.GAP if raised else 0.))
        tag(s.bm, f0, slots.index['Rivet'])

    # -- inner: drum, bump stop, disc, hub, cap -----------------------------------------------------------------------
    def inner(self, s, slots):
        c = self.c
        f0 = len(s.bm.faces)
        self.turned(s, [(.2262, c - .090), (.2305, c - .090), (.2305, c + .080), (.2262, c + .080)], 96)
        self.turned(s, [(.226, c - .094), (.2455, c - .094), (.2455, c - .086), (.226, c - .086)], 96)
        self.turned(s, [(.05, 0.), (.075, 0.), (.075, .006), (.058, .012), (.058, .073), (.05, .073)], 48)
        tag(s.bm, f0, slots.index['Drum'])
        # Spun disc: a shallow dish from the rim to the hub.
        f0 = len(s.bm.faces)
        self.turned(s, [(.226, c + .078), (.2455, c + .078), (.2455, c + .084), (.20, c + .0865), (.13, c + .0905), (.062, c + .094),
                   (.062, c + .092), (.13, c + .0885), (.20, c + .0845), (.226, c + .0825)], 96)
        # A pressed bead stiffens the dish.
        self.turned(s, [(.168, c + .0868), (.176, c + .0896), (.184, c + .0862), (.176, c + .0850)], 72)
        tag(s.bm, f0, slots.index['Disc'])
        f0 = len(s.bm.faces)
        s.lathe([(0, c + .091), (.058, c + .091), (.058, c + .0975), (.054, c + .1005), (.040, c + .1055), (.020, c + .1085),
                 (0, c + .1092)], (0, 0, 0), 'Y', 48)
        tag(s.bm, f0, slots.index['Cap'])
        f0 = len(s.bm.faces)
        up = Vector((0, 1, 0))
        for k in range(8):                                  # cap fasteners
            a = (k + .5) * 45 * DEG
            p = Vector((.046 * math.cos(a), c + .0985, .046 * math.sin(a)))
            self.stud(s, p - up * .003, p + up * .001, .0028)
        for k in range(16):                                 # rivets that hold the hub to the disc
            a = (k + .5) * 22.5 * DEG
            p = Vector((.068 * math.cos(a), c + .0937, .068 * math.sin(a)))
            self.stud(s, p - up * .0008, p + up * .0011, .0022, .0016)
        for rr, yy, count, ph in ((.236, c + .0846, 32, 0.), (.2265, c + .0852, 32, .5)):   # double rivet row at the rim
            for k in range(count):
                a = (k + ph) * 2 * math.pi / count
                p = Vector((rr * math.cos(a), yy, rr * math.sin(a)))
                self.stud(s, p - up * .0008, p + up * .0011, .0022, .0016)
        tag(s.bm, f0, slots.index['Rivet'])
        # Bump stop: a titanium ring at 0.79 R, held by 20 arched hoops on each side.
        f0 = len(s.bm.faces)
        rb = .79 * self.R
        self.turned(s, [(rb - .0018, c - .032), (rb + .0012, c - .032), (rb + .0012, c + .032), (rb - .0018, c + .032)], 120)
        hoop = catmull([(.075, .2305), (.071, .262), (.060, .292), (.042, .314), (.024, rb - .0018)], 3)
        prof = [(-.011, 0.), (.011, 0.), (.011, .0016), (-.011, .0016)]
        for sgn in (-1, 1):
            for k in range(20):
                a = (k + (.25 if sgn < 0 else .75)) * 18 * DEG
                rad = Vector((math.cos(a), 0, math.sin(a)))
                tan = Vector((-math.sin(a), 0, math.cos(a)))
                path = [rad * r + Vector((0, c + sgn * y, 0)) for y, r in hoop]
                # The strip lies flat along its arch: its width runs round the wheel.
                ups = []
                for j in range(len(path)):
                    d = (path[min(j + 1, len(path) - 1)] - path[max(j - 1, 0)]).normalized()
                    ups.append(tan.cross(d).normalized())
                s.sweep(path, prof, ups)
        tag(s.bm, f0, slots.index['Frame'])

    def build(self, slots):
        piv = (0, self.c, 0)
        wheel = Shape(piv)
        f0 = len(wheel.bm.faces)
        self.weave(wheel)
        tag(wheel.bm, f0, slots.index['Wire'])
        f0 = len(wheel.bm.faces)
        self.clamps(wheel)
        tag(wheel.bm, f0, slots.index['Clamp'])
        self.straps(wheel, slots)
        inner = Shape(piv)
        self.inner(inner, slots)
        return {'Wheel': wheel, 'Inner': inner}
