"""WheelFineTread, after Perseverance's wheel (research 3.3): larger and narrower than Curiosity's, skin twice as thick,
48 gently S-curved grousers, no marker holes, six wider titanium spokes that leave the hub straight and curl into the
stiffening ring near the outboard edge, a machined hub with radial pockets and six bosses for the spokes.

Skin, lips, ring and atlas come from the pilot (wheels.Chevron); this module only changes what differs.
"""
import math

from mathutils import Vector

from wheels import Chevron, catmull, tag

DEG = math.pi / 180


class FineTread(Chevron):
    SKIN = .002           # the real skin is 1.65 mm
    CROWN = .0039         # the edges drop 1.5 % of R
    LIP, LIP_T = .014, .0024
    RING_T, RING_DEPTH = .004, .036
    GROUSER_EDGE = .003
    SPOKE_END = .28       # how far round (radians) a spoke's curl runs before it lands on the ring
    SHIFT = .6            # each grouser shifts sideways by this many pitches from one edge to the other

    def __init__(self, p):
        super().__init__(p)
        # The spokes land on the ring, a third of the width in from the outboard edge.
        self.ring_y = self.e - self.W / 3

    def layout(self):
        return [], [], []

    # -- grousers: one S-curved bar per pitch ---------------------------------------------------------------------------
    def grouser(self, s, a0):
        ye = self.e - self.GROUSER_EDGE
        pitch = 2 * math.pi / self.pitches
        pts = []
        for i in range(9):
            t = i / 8
            y = -ye + 2 * ye * t
            # A gentle S: steepest in the middle, square to the edges where it meets the lips.
            shift = self.SHIFT * pitch * (t - math.sin(2 * math.pi * t) / (2 * math.pi))
            pts.append((y, a0 + shift))
        self.bar(s, pts, top=.0034, base=.0058)

    # -- hub and spokes ---------------------------------------------------------------------------------------------
    HUB = [(.024, 0.0), (.097, 0.0), (.097, .007), (.094, .010), (.094, .030), (.080, .030), (.080, .014), (.050, .014),
           (.050, .036), (.031, .036), (.031, .031), (.024, .031)]     # (radius, part Y from the mounting face)

    def hub(self, s, slots):
        bm = s.bm
        f0 = len(bm.faces)
        s.revolve(self.HUB, (0, 0, 0), 'Y', 72)
        for k in range(12):                         # ribs between the radial pockets
            a = (k * 30 + 15) * DEG
            d = Vector((math.cos(a), 0, math.sin(a)))
            t = Vector((-math.sin(a), 0, math.cos(a)))
            s.obox(d * .065 + Vector((0, .022, 0)), d * .0155, Vector((0, .008, 0)), t * .0022)
        for i in range(6):                          # bosses that carry the spokes
            a = i * 60 * DEG
            d = Vector((math.cos(a), 0, math.sin(a)))
            t = Vector((-math.sin(a), 0, math.cos(a)))
            s.obox(d * .099 + Vector((0, .021, 0)), d * .012, Vector((0, .011, 0)), t * .013)
        tag(bm, f0, slots.index['Hub'])
        f0 = len(bm.faces)
        for i in range(6):
            a = i * 60 * DEG
            for off in (-4.2, 4.2):                 # two bolts through each spoke root
                self.bolt(s, (.1, .032), a + off * DEG, .0038)
            self.bolt(s, (.040, .036), a + 30 * DEG, .0036)     # drive bolts
        tag(bm, f0, slots.index['Bolt'])

    def spokes(self, s, slots):
        bm = s.bm
        f0 = len(bm.faces)
        ring_face = self.c + self.ring_y + self.RING_T / 2
        # (radius, turn from the root in radians, part Y) of one spoke's centre line: straight out, then a curl.
        end = self.SPOKE_END
        line = [(.100, 0., .021), (.140, 0., .027), (.178, .004, .036), (.204, .022, .047), (.221, .07, .058),
                (.2305, .17, ring_face + .0065), (.2335, end, ring_face + .005)]
        pts = catmull(line, 4)
        w, t, rc = .0105, .0045, .0025                # half width in the wheel plane, half thickness, corner radius
        prof = []
        for cx, cy, a0 in ((w - rc, t - rc, 0), (-(w - rc), t - rc, 90), (-(w - rc), -(t - rc), 180), (w - rc, -(t - rc), 270)):
            for k in range(2):
                a = (a0 + 15 + k * 60) * DEG
                prof.append((cx + rc * math.cos(a), cy + rc * math.sin(a)))
        for i in range(6):
            a = i * 60 * DEG
            path = [Vector((r * math.cos(a + da), y, r * math.sin(a + da))) for r, da, y in pts]
            s.sweep(path, prof, Vector((0, 1, 0)))
            # Clevis pad where the spoke lies on the ring.
            ae = a + end
            s.revolve([(.222, ring_face), (.245, ring_face), (.245, ring_face + .004), (.222, ring_face + .004)], (0, 0, 0),
                      'Y', 6, a0=math.pi / 2 - ae - 3 * DEG, a1=math.pi / 2 - ae + 9 * DEG)
        tag(bm, f0, slots.index['Spoke'])
        f0 = len(bm.faces)
        for i in range(6):
            for off in (-6.5, 1.5):
                self.bolt(s, (.2335, ring_face + .0095), i * 60 * DEG + end + off * DEG, .0032)
        tag(bm, f0, slots.index['Bolt'])

    def build(self, slots):
        from geo import Shape
        piv = (0, self.c, 0)
        wheel = Shape(piv)
        self.skin(wheel, slots, [], segments=192)
        f0 = len(wheel.bm.faces)
        self.ring(wheel)
        tag(wheel.bm, f0, slots.index['Ring'])
        f0 = len(wheel.bm.faces)
        for i in range(self.pitches):
            self.grouser(wheel, i * 2 * math.pi / self.pitches)
        tag(wheel.bm, f0, slots.index['Grouser'])
        inner = Shape(piv)
        self.hub(inner, slots)
        self.spokes(inner, slots)
        return {'Wheel': wheel, 'Inner': inner}
