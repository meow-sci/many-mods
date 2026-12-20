"""The camera mast, after the remote-sensing masts of the Mars rovers: a bolted round foot (it sits as well on a round
tank as on a deck), the deploy hinge, a white tube with its harness tied along it, the pan actuator at the top (Base);
above it the head turns about the mast (Head): output flange, a yoke with the tilt actuator, and the camera head with a
wide-spaced stereo pair, a narrow navigation pair, sunshades, a heat-sink top and its lead in a service loop.

Sub-parts as parts.md names them: Base (pivot at the foot, fixed), Head (pivot at 0.93 m, turns about X).

    blender --background --factory-startup --python-exit-code 1 --python mast.py -- --part Mast
"""
import math
import sys
from pathlib import Path

from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import geo  # noqa: E402
import motors  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402
from motors import Paint, cable_ties, hex_head, socket_head  # noqa: E402

X, Y, Z = V(1, 0, 0), V(0, 1, 0), V(0, 0, 1)
SURFACES = ['White', 'Machined', 'Black', 'Glass', 'Bolt', 'Amber', 'Tie', 'Olive', 'Gold']


def tube(s, a, b, r, n=16, r1=None):
    s.cylinder(Vector(a), Vector(b), r, n, r1=r1)


class Mast:
    def __init__(self, p):
        self.p = p
        self.paint = Paint(p['set'], SURFACES)
        piv = {s['name']: s['pivot'] for s in p['subparts']}
        self.hx = piv['Head'][0]
        self.s = {'Base': Shape(piv['Base']), 'Head': Shape(piv['Head'])}

    def build(self):
        self.base()
        self.head()
        return self.s, self.paint

    def base(self):
        s, P, hx = self.s['Base'], self.paint, self.hx
        fr = self.p['hulls'][0]['cylinder']['radius']
        tr = .028
        with P(s, 'Machined'):
            # Foot: a flange with a spigot, then a short stub up to the deploy hinge.
            s.revolve([(.012, 0), (fr, 0), (fr, .009), (fr * .9, .012), (fr * .62, .014), (fr * .6, .03), (.012, .03)],
                      (0, 0, 0), 'X', 36)
            tube(s, (.028, 0, 0), (.085, 0, 0), .036, 24)
            for k in range(4):                                   # gussets
                a = math.tau * (k + .5) / 4
                rad = Y * math.cos(a) + Z * math.sin(a)
                side = rad.cross(X).normalized()
                rib = [(.012, .035), (.012, fr * .85), (.055, .036)]
                s.rings([[X * u + rad * v + side * t for u, v in rib] for t in (-.003, .003)])
        with P(s, 'White'):
            # Deploy hinge: knuckle across Z between two clevis plates, the mast's own knuckle in the middle.
            for zc in (-.042, .042):
                s.obox(Vector((.1, 0, zc)), X * .03, Y * .034, Z * .006)
            tube(s, (.11, 0, -.034), (.11, 0, .034), .03, 20)
            # The mast tube, with a stiffening collar every 0.25 m.
            tube(s, (.11, 0, 0), (hx - .095, 0, 0), tr, 24)
            for x in (.33, .58, .80):
                s.revolve([(tr - .001, x - .012), (tr + .004, x - .01), (tr + .004, x + .01), (tr - .001, x + .012)], (0, 0, 0),
                          'X', 24)
            # Pan actuator housing.
            s.revolve([(tr - .002, hx - .1), (.04, hx - .094), (.046, hx - .08), (.046, hx - .016), (.042, hx - .004),
                       (.02, hx - .004)], (0, 0, 0), 'X', 32)
        with P(s, 'Black'):
            tube(s, (.11, 0, -.046), (.11, 0, -.040), .02, 16)       # hinge pin caps
            tube(s, (.11, 0, .040), (.11, 0, .046), .02, 16)
            # Motor can of the pan actuator, out to one side.
            tube(s, (hx - .05, .04, 0), (hx - .05, .085, 0), .018, 16)
        with P(s, 'Machined'):
            s.revolve([(.02, hx - .0045), (.034, hx - .0045), (.034, hx - .0015), (.02, hx - .0015)], (0, 0, 0), 'X', 28)
        with P(s, 'Bolt'):
            for k in range(6):
                a = math.tau * (k + .5) / 6
                hex_head(s, (.009, math.cos(a) * fr * .8, math.sin(a) * fr * .8), X, .0055)
            for k in range(6):
                a = math.tau * k / 6
                socket_head(s, (hx - .08, math.cos(a) * .046, math.sin(a) * .046), -X, .003)
        motors.connector_round(s, P, Vector((hx - .05, .085, 0)), Y, .005, coupling=False)
        # Harness up the forward side of the tube, tied, with connectors at the foot.
        path = [Vector((.14, 0, tr + .006)), Vector((.4, 0, tr + .006)), Vector((.7, 0, tr + .006)),
                Vector((hx - .1, 0, tr + .008)), Vector((hx - .085, 0, .05))]
        path = geo.smooth_path(path, 6)
        with P(s, 'Amber'):
            geo.tube_path(s, path, .0055, 8)
            geo.tube_path(s, geo.smooth_path([Vector((.152, 0, tr + .006)), Vector((.09, 0, .045)), Vector((.05, 0, .05))], 4),
                          .0055, 8)
        with P(s, 'Tie'):
            cable_ties(s, path[:-6], .0072, .06, .004)
        motors.connector_round(s, P, Vector((.035, 0, .036)), Z, .006)

    def head(self):
        s, P, hx = self.s['Head'], self.paint, self.hx
        top = self.p['height']
        with P(s, 'Machined'):
            s.revolve([(.012, hx), (.042, hx), (.042, hx + .008), (.03, hx + .012), (.012, hx + .012)], (0, 0, 0), 'X', 32)
        with P(s, 'White'):
            # Yoke: a plate across, two cheeks up to the tilt axis.
            s.obox(Vector((hx + .016, 0, 0)), X * .005, Y * .09, Z * .03)
            for yc in (-.085, .085):
                s.obox(Vector((hx + .045, yc, 0)), X * .032, Y * .006, Z * .028)
            # Camera head body.
            s.rbox((hx + .052, -.075, -.055), (top - .008, .075, .06), r=.006, seg=2)
        with P(s, 'Black'):
            # Tilt actuator on the outside of one cheek, bearing cap on the other.
            tube(s, (hx + .065, .091, 0), (hx + .065, .125, 0), .022, 20)
            tube(s, (hx + .065, -.091, 0), (hx + .065, -.1, 0), .016, 16)
            # Heat sink on top: fins.
            for k in range(7):
                z = -.045 + k * .015
                s.obox(Vector((top - .004, 0, z)), X * .004, Y * .06, Z * .0018)
        cams = []
        for yc, r, depth in ((-.045, .019, .03), (.045, .019, .03), (-.062, .009, .018), (.062, .009, .018)):
            big = r > .012
            x = hx + (.095 if big else .064)
            c0 = Vector((x, yc, .06))
            with P(s, 'Black'):
                # Lens barrel and a sunshade cut back underneath.
                s.revolve([(r * .5, 0), (r, 0), (r, depth * .6), (r * 1.18, depth * .62), (r * 1.18, depth), (r * .95, depth),
                           (r * .95, depth * .66), (r * .5, depth * .66)], c0, 'Z', 24)
            with P(s, 'Machined'):
                s.revolve([(r * .5, depth * .6), (r * .82, depth * .6), (r * .82, depth * .7), (r * .5, depth * .7)], c0, 'Z',
                          20)
            with P(s, 'Glass'):
                s.revolve([(.0005, depth * .58), (r * .58, depth * .58), (r * .5, depth * .66), (.0005, depth * .67)], c0, 'Z',
                          20)
            cams.append(c0)
        with P(s, 'Gold'):
            # Small calibration target on top of the head, beside the fins.
            s.obox(Vector((top - .006, -.065, .045)), X * .003, Y * .008, Z * .008)
        with P(s, 'Bolt'):
            for k in range(6):
                a = math.tau * (k + .5) / 6
                socket_head(s, (hx + .012, math.cos(a) * .036, math.sin(a) * .036), X, .0028)
            for yc in (-.06, .06):
                for xc in (hx + .065, top - .02):
                    socket_head(s, (xc, yc, -.055), -Z, .0026)
        # Lead from the pan flange up the back of the head, in a loop that takes the pan rotation.
        loop = geo.smooth_path([Vector((hx + .014, .03, -.035)), Vector((hx + .02, .07, -.06)), Vector((hx + .035, .05, -.075)),
                                Vector((hx + .06, .02, -.064)), Vector((hx + .075, .0, -.0565))], 4)
        with P(s, 'Amber'):
            geo.tube_path(s, loop, .005, 8)


def build(p):
    return Mast(p).build()


if __name__ == '__main__':
    motors.main_for(build)
