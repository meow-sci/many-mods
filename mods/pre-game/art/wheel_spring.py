"""WheelSpring, after the shape-memory spring tyre (research: spring-tire): a tyre of interlocking nickel-titanium coils,
bronze-brown, each running from one bead over the crown to the other, held in a machined aluminium rim about 0.68 R
across with twelve ribs on its face, a recessed mounting disc and bolt circles.

The coils are real geometry: closed helical tubes of triangular wire that shade round. 96 coils, 48 mm across at a
30 mm pitch, of 6 mm wire, six points a turn; neighbours run half a turn apart so their turns thread between each
other, as the woven ones do. The real coils are finer and number in the hundreds: these are the most that fit the
budget without shimmering from a distance.

Wheel: coils and the two bead clamps. Inner: the rim (drum, faces, ribs, disc, bolts).
"""
import math

from mathutils import Vector

from wheel_mesh import MeshWheel
from wheels import catmull, tag

DEG = math.pi / 180


class SpringWheel(MeshWheel):
    SURFACES = ['Coil', 'Clamp', 'Rim', 'Rib', 'Disc', 'Bolt', 'Drum']
    # Atlas, top down: the coils unrolled end to end into rows (three thin strips each, its wire's sides), the turned
    # parts in bands, the bolts in small cells, then the rest packed below.
    U0, U_SPAN, REST_V1 = .006, .988, .3
    COILS = 96
    A = .021              # coil radius (to the wire's centre)
    PITCH = .030
    PER_TURN = 6
    RW = .003             # wire radius
    BEAD_Y, BEAD_R = .128, .318
    V_SCALE = .24
    S = .34               # uv per metre along and across the coil wire: 7 px/cm

    def __init__(self, p):
        self.p = p
        self.R, self.W, self.c = p['diameter'] / 2, p['width'], p['centreY']
        self.e = self.W / 2
        self.hg = p['grousers'][1]
        self.cursor = .994
        self.strap_count = 0
        self.stud_count = 0
        crown = self.R + self.hg - self.A - self.RW          # coil tops stand on the skin by the grouser height
        side = self.e - self.A - self.RW                      # and reach the part's width
        half = [(-self.BEAD_Y, self.BEAD_R), (-side, .350), (-.128, .392), (-.100, .418), (-.050, crown - .003),
                (0., crown)]
        ctrl = half + [(-y, r) for y, r in reversed(half[:-1])]
        self.prof = self.resample(catmull(ctrl, 24))
        # Start and end inside the bead clamps.
        self.s0, self.s1 = .012, self.prof[-1][0] - .012

    # -- coils ---------------------------------------------------------------------------------------------------------
    def coil_path(self, theta, phase):
        steps = int((self.s1 - self.s0) / self.PITCH * self.PER_TURN) + 1
        path, ups = [], []
        rad = Vector((math.cos(theta), 0, math.sin(theta)))
        around = Vector((-math.sin(theta), 0, math.cos(theta)))
        for k in range(steps + 1):
            s = self.s0 + (self.s1 - self.s0) * k / steps
            _, y, r, ny, nr, _ = self.at_s(s)
            centre = rad * r + Vector((0, self.c + y, 0))
            normal = rad * nr + Vector((0, ny, 0))
            ang = 2 * math.pi * (s - self.s0) / self.PITCH + phase
            out = normal * math.cos(ang) + around * math.sin(ang)
            path.append(centre + out * self.A)
            ups.append(out)
        return path, ups

    def coils(self, s):
        tri = [(0., self.RW), (.866 * self.RW, -.5 * self.RW), (-.866 * self.RW, -.5 * self.RW)]
        f0 = len(s.bm.faces)
        self.t = 0.                                         # distance along one long strip wrapped into rows
        self.row_len = self.U_SPAN - .006
        self.row_h = 2 * math.pi * self.RW * .9 * self.S + .0014
        self.rows_v1 = self.cursor
        for i in range(self.COILS):
            path, ups = self.coil_path(2 * math.pi * i / self.COILS, math.pi * (i % 2))
            first = len(s.bm.faces)
            s.sweep(path, tri, ups)
            self.coil_uv(s, first, path)
        self.cursor = self.rows_v1 - (int(self.t // self.row_len) + 1) * self.row_h - .004
        self.REST_V1 = self.cursor
        s.round_faces = [(f0, len(s.bm.faces))]

    def at_t(self, t, row):
        return self.U0 + .002 + t - row * self.row_len, self.rows_v1 - (row + 1) * self.row_h

    def coil_uv(self, s, first, path):
        """Pinned UVs for one coil: its wire's three sides as three strips one above the other, true length along, laid
        end to end with the other coils in rows across the atlas (a face that starts in a row stays in it)."""
        S = self.S
        side = 2 * math.pi * self.RW / 3 * .9 * S           # each flat side of the triangle, slightly less than round
        cap = 3 * side
        m = len(path)
        uv = s.bm.loops.layers.uv.verify()
        s.bm.faces.ensure_lookup_table()
        faces = s.bm.faces[first:]

        def put_cap(f):
            row = int(self.t // self.row_len)
            u, v = self.at_t(self.t, row)
            for loop, (du, dv) in zip(f.loops, ((0, 0), (cap * .8, 0), (cap * .4, cap * .8))):
                loop[uv].uv = (u + du, v + dv)
                loop[uv].pin_uv = True
            self.t += cap + .0012

        put_cap(faces[(m - 1) * 3])
        cum = [0.]
        for a, b in zip(path, path[1:]):
            cum.append(cum[-1] + (b - a).length * S)
        t0 = self.t
        for q, f in enumerate(faces[:(m - 1) * 3]):
            g, k = divmod(q, 3)
            row = int((t0 + cum[g]) // self.row_len)
            corners = ((g, k), (g, k + 1), (g + 1, k + 1), (g + 1, k))
            for loop, (gg, kk) in zip(f.loops, corners):
                u, v = self.at_t(t0 + cum[gg], row)
                loop[uv].uv = (u, v + side * kk)
                loop[uv].pin_uv = True
        self.t = t0 + cum[-1] + .0012
        put_cap(faces[(m - 1) * 3 + 1])

    def clamps(self, s):
        """The bead clamps the coil ends run into: a channel ring each side, screwed down."""
        for sgn in (-1, 1):
            y = self.c + sgn * self.BEAD_Y
            o, i = sgn * .020, -sgn * .006                  # outward to the rim face, inward over the coils
            loop = [(.294, y + i), (.338, y + i), (.343, y + i + sgn * .004), (.343, y + o), (.294, y + o)]
            if sgn > 0:
                loop.reverse()
            self.turned(s, loop, 96)

    # -- rim -----------------------------------------------------------------------------------------------------------
    def rim(self, s, slots):
        c = self.c
        f0 = len(s.bm.faces)
        yo, yi = c + self.BEAD_Y + .020, c - self.BEAD_Y - .020   # outboard and inboard faces of the rim
        # Drum between the clamps, inboard ring plate, outboard face with its stepped ring and the dish to the disc.
        # The drum under the coils is dark, as the inside of the real tyre looks through its coils.
        self.turned(s, [(.286, yi + .006), (.296, yi + .006), (.296, yo - .006), (.286, yo - .006)], 96)
        tag(s.bm, f0, slots.index['Drum'])
        f0 = len(s.bm.faces)
        self.turned(s, [(.205, yi), (.300, yi), (.300, yi + .006), (.215, yi + .006), (.205, yi + .010)], 96)
        self.turned(s, [(.300, yo), (.222, yo), (.222, yo - .003), (.200, yo - .003), (.196, yo - .008),
                        (.300, yo - .008)], 96)
        tag(s.bm, f0, slots.index['Rim'])
        f0 = len(s.bm.faces)
        # Twelve radial ribs across the face ring, between them shallow pockets (the ring is the pocket floor).
        for k in range(12):
            a = k * 30 * DEG
            rad = Vector((math.cos(a), 0, math.sin(a)))
            side = Vector((-math.sin(a), 0, math.cos(a)))
            ctr = rad * .261 + Vector((0, yo + .004, 0))
            s.obox(ctr, rad * .039, Vector((0, .004, 0)), side * .008)
        tag(s.bm, f0, slots.index['Rib'])
        f0 = len(s.bm.faces)
        # The dish down to the mounting disc at the hub face (y = 0), which has the bore the motor shaft enters.
        self.turned(s, [(.199, yo - .010), (.194, yo - .010), (.150, .012), (.060, .012), (.055, .008), (.055, 0.),
                        (.150, 0.), (.200, yo - .016)], 96)
        tag(s.bm, f0, slots.index['Disc'])
        f0 = len(s.bm.faces)
        up = Vector((0, 1, 0))
        for k in range(12):                                   # face screws between the ribs, inner and outer row
            a = (k + .5) * 30 * DEG
            for rr in (.236, .286):
                p = Vector((rr * math.cos(a), yo, rr * math.sin(a)))
                self.stud(s, p - up * .002, p + up * .0025, .0042, .0034)
        for k in range(10):                                   # the disc's bolt circle
            a = k * 36 * DEG
            p = Vector((.085 * math.cos(a), .012, .085 * math.sin(a)))
            self.stud(s, p - up * .002, p + up * .005, .0058, .0052)
        for sgn in (-1, 1):                                   # clamp screws
            for k in range(24):
                a = (k + .25) * 15 * DEG
                yy = c + sgn * (self.BEAD_Y + .020)
                p = Vector((.318 * math.cos(a), yy, .318 * math.sin(a)))
                self.stud(s, p - up * sgn * .002, p + up * sgn * .0022, .0032, .0028)
        tag(s.bm, f0, slots.index['Bolt'])

    def build(self, slots):
        from geo import Shape
        piv = (0, self.c, 0)
        wheel = Shape(piv)
        f0 = len(wheel.bm.faces)
        self.coils(wheel)
        tag(wheel.bm, f0, slots.index['Coil'])
        f0 = len(wheel.bm.faces)
        self.clamps(wheel)
        tag(wheel.bm, f0, slots.index['Clamp'])
        inner = Shape(piv)
        self.rim(inner, slots)
        return {'Wheel': wheel, 'Inner': inner}
