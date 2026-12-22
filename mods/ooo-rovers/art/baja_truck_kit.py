"""Shared helpers of the Baja truck layouts: flat materials, lofted bars, plates, and a corner's kinematics."""
import json
import math
from pathlib import Path

from mathutils import Matrix, Vector

import geo
from corners import aim
from geo import V

HERE = Path(__file__).resolve().parent
DEG = math.pi / 180
X, Y, Z = V(1, 0, 0), V(0, 1, 0), V(0, 0, 1)
T = geo.TO_PART.inverted()          # part space to Blender space

# name: (linear colour, roughness, metallic). Flat stand-ins for the later texture sets.
FLAT = {
    'Frame': ((.105, .115, .125), .5, .0), 'Arm': ((.20, .21, .22), .5, .0), 'Machined': ((.42, .43, .44), .45, .3),
    'Panel': ((.24, .15, .07), .55, .0), 'Dark': ((.045, .047, .05), .6, .0), 'Shock': ((.05, .13, .30), .45, .0),
    'Spring': ((.33, .07, .04), .5, .0), 'Rod': ((.60, .60, .60), .3, .5), 'Battery': ((.17, .19, .16), .6, .0),
    'Skid': ((.18, .185, .19), .5, .2), 'Lamp': ((.45, .45, .42), .3, .0), 'Orange': ((.55, .16, .02), .5, .0),
    'White': ((.27, .27, .262), .55, .0), 'Ti': ((.34, .32, .29), .45, .3), 'Gold': ((.34, .19, .04), .45, .3),
    'Radiator': ((.32, .345, .37), .4, .0), 'Boot': ((.07, .07, .075), .75, .0), 'Kitten': ((.33, .33, .35), .7, .0),
    'Visor': ((.05, .05, .07), .2, .0),
    # Surfaces of the finished corners and motors (baja_truck_surfaces.py); the colours here only serve quick looks.
    'Powder': ((.27, .28, .29), .5, .0), 'PowderWeld': ((.24, .25, .26), .5, .0), 'Alu': ((.50, .51, .52), .4, .4),
    'Steel': ((.36, .36, .37), .4, .4), 'Bolt': ((.42, .42, .43), .4, .4), 'Chrome': ((.62, .62, .63), .3, .45),
    'Blue': ((.04, .11, .28), .4, .2), 'Black': ((.045, .047, .052), .5, .1), 'Red': ((.32, .04, .02), .4, .2),
    'SpringRed': ((.34, .055, .03), .5, .0), 'Rubber': ((.03, .03, .032), .7, .0), 'Braid': ((.30, .30, .31), .5, .3),
    'HV': ((.55, .13, .015), .5, .0), 'Conduit': ((.04, .04, .042), .7, .0), 'Disc': ((.32, .32, .32), .4, .4),
    'Caliper': ((.09, .095, .10), .5, .1), 'TiWeld': ((.36, .33, .31), .45, .3), 'TiMach': ((.42, .39, .36), .4, .35),
    'Bellows': ((.075, .072, .07), .75, .0), 'Kapton': ((.45, .24, .04), .4, .2), 'Paint': ((.52, .52, .50), .55, .0), 'Sleeve': ((.36, .35, .32), .75, .0),
}
SLOT = {n: i for i, n in enumerate(FLAT)}


class paint:
    """with paint(shape, 'Frame'): every face made inside gets that material."""
    def __init__(self, s, name):
        self.s, self.i = s, SLOT[name]

    def __enter__(self):
        self.n = len(self.s.bm.faces)
        return self.s

    def __exit__(self, *_):
        for f in list(self.s.bm.faces)[self.n:]:
            if not f.material_index:                            # faces that already chose their own surface keep it
                f.material_index = self.i


def load(name):
    p = json.loads((HERE / 'baja_trucks.json').read_text())['trucks'][name]
    p['name'] = name
    return p


def to_object(name, shape, coll):
    obj = geo.to_object(name, shape.finish(35), shape.pivot, coll)
    for n, (c, r, m) in FLAT.items():
        obj.data.materials.append(geo.material('Flat_' + n, c, r, m))
    return obj


def loft(s, *sections):
    """Bar through sections (centre, half-width vector, half-height vector)."""
    s.rings([[c - w - h, c + w - h, c + w + h, c - w + h] for c, w, h in
             ((Vector(c), Vector(w), Vector(h)) for c, w, h in sections)])


def plate(s, pts, t):
    """Flat plate through convex corner points, thickness t centred on them."""
    p = [Vector(q) for q in pts]
    n = (p[1] - p[0]).cross(p[2] - p[0]).normalized() * t / 2
    s.hull([q + n for q in p] + [q - n for q in p])


def tube(s, a, b, r, n=14):
    s.cylinder(Vector(a), Vector(b), r, n)


def bent(s, pts, r, n=12, per=5):
    """Tube through points with rounded corners (radius about 4 r)."""
    p = [Vector(q) for q in pts]
    path = [p[0]]
    for a, b, c in zip(p, p[1:], p[2:]):
        k = min(4 * r, (a - b).length * .45, (c - b).length * .45)
        q0, q1 = b + (a - b).normalized() * k, b + (c - b).normalized() * k
        path += [q0.lerp(b, u).lerp(b.lerp(q1, u), u) for u in (i / per for i in range(per + 1))]
    path.append(p[-1])
    s.tube_path(path, r, n)


def flip(q):
    return V(q[0], -q[1], q[2])


class Kin:
    """A corner as the game moves it. Arms equal and parallel to the virtual arm (hub minus pivot), so the ball joints stay
    on the held-upright upright exactly. Points come out in the corner's own frame (X = h - padHeight)."""
    def __init__(self, truck):
        c, H = truck['corner'], truck['padHeight']
        L = lambda q: V(q[0] - H, q[1], q[2])
        self.truck, self.arm = truck, V(c['arm'][0], c['arm'][1], 0)
        q = self.q = {k: L(c[k]) for k in ('lowerHinge', 'upperHinge', 'tieInner', 'tieOuter', 'springTop')}
        q['lowerBall'], q['upperBall'] = q['lowerHinge'] + self.arm, q['upperHinge'] + self.arm
        d = self.d = self.arm.normalized()
        self.n = V(d.y, -d.x, 0)                               # up, square to the arms at ride height
        q['springBottom'] = q['lowerHinge'] + self.arm * c['springOnArm'][0] + self.n * c['springOnArm'][1]
        self.hub = L(c['hub'])
        self.pivot = self.hub - self.arm
        self.lengths = [self.pose(dx)[1]['spring'] for dx in (truck['travel'][0], 0, -truck['travel'][1])]

    def pose(self, dx, steer=0.):
        """Matrices (corner frame) of every sub-part from its rest place; dx is wheel travel up, steer in radians."""
        q, L = self.q, self.arm.length
        a0, a1 = math.asin(self.arm.x / L), math.asin((self.arm.x + dx) / L)
        D = V(L * math.sin(a1), L * math.cos(a1), 0) - self.arm
        turn = Matrix.Rotation(-(a1 - a0), 4, 'Z')
        about = lambda c, R: Matrix.Translation(c) @ R @ Matrix.Translation(-c)
        M = {'Base': Matrix.Identity(4), 'UpperArm': about(q['upperHinge'], turn), 'LowerArm': about(q['lowerHinge'], turn)}
        king = V(0, q['upperBall'].y, 0)
        M['Upright'] = Matrix.Translation(D) @ about(king, Matrix.Rotation(steer, 4, 'X'))
        top, rest = q['springTop'], q['springBottom']
        bottom, out, inner = M['LowerArm'] @ rest, M['Upright'] @ q['tieOuter'], q['tieInner']
        M['SpringUpper'], _ = aim(top, rest - top, bottom - top)
        M['SpringLower'] = Matrix.Translation(bottom - rest) @ aim(rest, top - rest, top - bottom)[0]
        M['Coil'], k = aim(top, rest - top, bottom - top, stretch=True)
        M['TieRod'], kt = aim(inner, q['tieOuter'] - inner, out - inner, stretch=True)
        ball = max((M[a] @ q[b] - M['Upright'] @ q[b]).length for a, b in (('LowerArm', 'lowerBall'), ('UpperArm', 'upperBall')))
        return M, {'coil': k, 'tie': kt, 'tieLength': (out - inner).length, 'spring': (bottom - top).length, 'ballGap': ball,
                   'armDeg': a1 / DEG, 'inward': -D.y}


def place(truck, side, end):
    """Corner frame to the truck's frame (X = height above ground). The left side is the same part turned about X."""
    m = Matrix.Translation(V(truck['padHeight'], side * truck['padY'], end * truck['wheelbase'] / 2))
    return m if side > 0 else m @ Matrix.Rotation(math.pi, 4, 'X')
