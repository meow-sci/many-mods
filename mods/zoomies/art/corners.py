"""The corner suspensions: CornerL after the Lunar Roving Vehicle, CornerXL after desert race trucks.

Sub-parts as parts.md lists them: Base (bracket on a bolted foot, fixed), UpperArm and LowerArm (A-arms hinged on the
bracket about part Z), Upright (knuckle that carries the hub; it moves with the arms and steers about the kingpin through
both ball joints), SpringUpper (damper body, pivot on the bracket), SpringLower (damper rod, pivot on the lower arm),
Coil (stretched between the spring seats), TieRod (steering actuator from the bracket to the steering arm).

How the game poses them (and `pose()` below does the same): the physics swings the hub about the virtual pivot while
the upright stays upright; each arm turns about its hinge toward its ball joint on the moved upright (up to 2 cm long
or short at full travel, hidden in the ball joints); damper body and rod aim at each other's eyes; Coil and TieRod aim
from their pivot at the far end and stretch to reach it, so both are modelled at rest length with ends that survive it.

    blender --background --factory-startup --python-exit-code 1 --python corners.py -- --part CornerL
    blender --background --factory-startup --python-exit-code 1 --python corners.py -- --part CornerL --poses
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import blockout  # noqa: E402
import geo  # noqa: E402
import motors  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402
from motors import Paint, cable_ties, hex_head, socket_head  # noqa: E402

DEG = math.pi / 180
X, Y, Z = V(1, 0, 0), V(0, 1, 0), V(0, 0, 1)

SURFACES = ['Plate', 'Machined', 'Tube', 'Paint', 'Gold', 'Black', 'Chrome', 'Spring', 'Rubber', 'Bolt', 'Weld', 'Amber',
            'Tie', 'Blue']
TURNED = []

# Per corner: tube sizes, how wide the arm roots spread, the damper and coil, the finish of arms and bracket. The joint
# points, pivots and hub come from dims.json.
STYLE = {
    'CornerL': dict(tube=.0145, bush=.017, bush_len=.03, spread=.074, ball=.019, pin=.0075, lug_t=.007, foot_t=.012,
                    body=.02, rod=.0085, eye=.012, seat=.039, coil_r=.031, wire=.0058, turns=8, tie_body=.017,
                    tie_rod=.0075, flange=.118, seat_off=.06, arm='Tube', base='Plate', damper='Gold', reservoir=False, dual=False,
                    knuckle='Machined'),
    'CornerXL': dict(tube=.021, bush=.024, bush_len=.04, spread=.085, ball=.027, pin=.011, lug_t=.010, foot_t=.016,
                     body=.029, rod=.012, eye=.017, seat=.056, coil_r=.046, wire=.0085, turns=8.5, tie_body=.022,
                     tie_rod=.010, flange=.148, seat_off=.11, arm='Paint', base='Paint', damper='Blue', reservoir=True, dual=True,
                     knuckle='Machined'),
}


# -- small kit ------------------------------------------------------------------------------------------------------------
def rounded(x0, x1, y0, y1, r, seg=4):
    """Counter-clockwise outline of a rectangle with round corners."""
    pts = []
    for cx, cy, a0 in ((x1 - r, y0 + r, -90), (x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180)):
        for k in range(seg + 1):
            a = (a0 + 90 * k / seg) * DEG
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def lug(base0, base1, centre, radius, seg=10):
    """Outline of an ear plate: a straight foot from base0 to base1 (2D) round to a half circle about centre."""
    b0, b1, c = Vector(base0), Vector(base1), Vector(centre)
    mid = (b0 + b1) / 2
    d = (c - mid).normalized()
    side = Vector((-d.y, d.x))
    pts = [tuple(b0), tuple(b1)] if (b1 - b0).dot(side) < 0 else [tuple(b1), tuple(b0)]
    a_side = math.atan2(-side.y, -side.x)
    for k in range(seg + 1):
        a = a_side + math.pi * k / seg
        pts.insert(len(pts), (c.x + radius * math.cos(a), c.y + radius * math.sin(a)))
    return pts


def slab(s, outline, origin, u, v, t0, t1):
    """Flat solid from a 2D outline in the plane origin + a u + b v, from t0 to t1 along u x v."""
    o, u, v = Vector(origin), Vector(u).normalized(), Vector(v).normalized()
    n = u.cross(v)
    s.rings([[o + u * a + v * b + n * t for a, b in outline] for t in (t0, t1)])


def tube(s, a, b, r, n=12):
    s.cylinder(Vector(a), Vector(b), r, n)


def coil_ends(s, p0, p1, radius, wire, turns, n_around=8, per_turn=20, closed_turns=.75):
    """Compression spring from p0 to p1: the first and last turns close up (flat ends), the rest open."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    L = d.length
    u, w = geo.basis(d)
    steps = int(turns * per_turn)
    pitch_end = wire * 2.05
    ends = closed_turns * pitch_end
    open_pitch = (L - 2 * wire - 2 * ends) / (turns - 2 * closed_turns)
    path, ups = [], []
    for i in range(steps + 1):
        t = turns * i / steps
        if t < closed_turns:
            h = wire + t * pitch_end
        elif t > turns - closed_turns:
            h = L - wire - (turns - t) * pitch_end
        else:
            h = wire + ends + (t - closed_turns) * open_pitch
        a = math.tau * t
        radial = u * math.cos(a) + w * math.sin(a)
        path.append(p0 + d.normalized() * h + radial * radius)
        ups.append(radial)
    prof = [(wire * math.cos(math.tau * k / n_around), wire * math.sin(math.tau * k / n_around)) for k in range(n_around)]
    # Quarter turns as separate closed pieces end to end: a whole helix unwraps into one island that overlaps itself.
    q = max(2, per_turn // 4)
    for i in range(0, steps, q):
        j = min(i + q, steps)
        s.sweep(path[i:j + 1], prof, ups[i:j + 1])


# -- kinematics (part space, metres) -------------------------------------------------------------------------------------
class Kin:
    def __init__(self, p):
        self.p = p
        self.q = {k: Vector(v) for k, v in p['points'].items()}
        self.hub0 = Vector(p['hub'])
        self.P = Vector(p['pivot'])

    def delta(self, dx):
        """Upright translation for a hub moved dx up (+X) on its circle about the virtual pivot."""
        R = self.hub0 - self.P
        r = math.hypot(R.x, R.y)
        a1 = math.asin(max(-1., min(1., (R.x + dx) / r)))
        hub = self.P + Vector((r * math.sin(a1), r * math.cos(a1), 0))
        return hub - self.hub0

    def pose(self, dx, steer=0.):
        """World matrices (part space) of every sub-part, relative to its rest place, and the stretch of Coil and TieRod."""
        q, D = self.q, self.delta(dx)
        M = {'Base': Matrix.Identity(4)}
        for arm, h, b in (('UpperArm', 'upperHinge', 'upperBall'), ('LowerArm', 'lowerHinge', 'lowerBall')):
            v0, v1 = q[b] - q[h], q[b] + D - q[h]
            a = math.atan2(v1.x, v1.y) - math.atan2(v0.x, v0.y)
            M[arm] = Matrix.Translation(q[h]) @ Matrix.Rotation(-a, 4, 'Z') @ Matrix.Translation(-q[h])
        king = Vector((0, q['upperBall'].y, 0))
        M['Upright'] = Matrix.Translation(D) @ Matrix.Translation(king) @ Matrix.Rotation(steer, 4, 'X') @ \
            Matrix.Translation(-king)
        bottom = M['LowerArm'] @ q['springBottom']
        top = q['springTop']
        out = M['Upright'] @ q['tieOuter']
        inner = q['tieInner']
        M['SpringUpper'], _ = aim(top, q['springBottom'] - top, bottom - top)
        M['SpringLower'] = Matrix.Translation(bottom - q['springBottom']) @ aim(q['springBottom'], top - q['springBottom'],
                                                                                 top - bottom)[0]
        M['Coil'], k_coil = aim(top, q['springBottom'] - top, bottom - top, stretch=True)
        M['TieRod'], k_tie = aim(inner, q['tieOuter'] - inner, out - inner, stretch=True)
        return M, {'coil': k_coil, 'tie': k_tie, 'spring': (bottom - top).length, 'tie_len': (out - inner).length}


def aim(pivot, rest, now, stretch=False):
    """Matrix turning a sub-part about its pivot from the rest direction to the new one (and stretching along it)."""
    pivot = Vector(pivot)
    R = rest.normalized().rotation_difference(now.normalized()).to_matrix().to_4x4()
    k = now.length / rest.length
    S = Matrix.Identity(4)
    if stretch:
        d = rest.normalized()
        for i in range(3):
            for j in range(3):
                S[i][j] += (k - 1) * d[i] * d[j]
    return Matrix.Translation(pivot) @ R @ S @ Matrix.Translation(-pivot), k


# -- the model -----------------------------------------------------------------------------------------------------------
class Corner:
    def __init__(self, p):
        self.p = p
        self.st = STYLE[p['name']]
        self.q = {k: Vector(v) for k, v in p['points'].items()}
        self.paint = Paint(p['set'], SURFACES, TURNED)
        self.piv = {s['name']: s['pivot'] for s in p['subparts']}
        self.s = {k: Shape(v) for k, v in self.piv.items()}
        self.kin = Kin(p)

    def build(self):
        self.base()
        for arm in ('UpperArm', 'LowerArm'):
            self.arm(arm)
        self.upright()
        self.damper()
        self.tierod()
        return self.s, self.paint

    # Bracket: a bolted foot plate, two hinge pins in their lugs, the damper's top clevis, the steering actuator's mount.
    def base(self):
        s, P, st, q, p = self.s['Base'], self.paint, self.st, self.q, self.p
        lo, hi = Vector(p['base']['min']), Vector(p['base']['max'])
        ft = st['foot_t']
        sp = st['spread'] + st['bush_len'] / 2 + .004          # lugs stand just outside the arm bushings
        with P(s, st['base']):
            # Foot: a plate with round corners on the mounting face, a little inside the hull box.
            slab(s, rounded(lo.x + .006, hi.x - .006, lo.z + .006, hi.z - .006, .02), (0, 0, 0), X, Z, -ft, 0)
            # Spine plate standing on the foot, carrying both hinges and the damper clevis.
            for zc in (-sp - st['lug_t'] / 2, sp + st['lug_t'] / 2):
                for hinge in ('upperHinge', 'lowerHinge'):
                    h = q[hinge]
                    out = lug((h.x - st['bush'] * 1.6, ft), (h.x + st['bush'] * 1.6, ft), (h.x, h.y), st['bush'] * 1.25)
                    slab(s, out, (0, 0, zc - st['lug_t'] / 2), X, Y, 0, st['lug_t'])
            # Ribs between the hinge lugs, so the bracket is one stiff piece.
            for zc in (-sp - st['lug_t'] / 2, sp + st['lug_t'] / 2):
                x0, x1 = q['lowerHinge'].x + st['bush'], q['upperHinge'].x - st['bush']
                slab(s, [(x0, ft), (x1, ft), (x1, ft + .03), (x0, ft + .03)], (0, 0, zc - st['lug_t'] / 2), X, Y, 0,
                     st['lug_t'])
            # Damper clevis at the top, on a tower from the foot.
            t = q['springTop']
            gap = st['eye'] * 1.1 + st['lug_t'] / 2
            for zc in (-gap, gap):
                out = lug((t.x - st['eye'] * 2.4, ft), (t.x + st['eye'] * 1.8, ft), (t.x, t.y), st['eye'] * 1.35)
                slab(s, out, (0, 0, zc - st['lug_t'] / 2), X, Y, 0, st['lug_t'])
            slab(s, rounded(t.x - st['eye'] * 2.4, t.x + st['eye'] * 1.8, -gap - st['lug_t'] / 2, gap + st['lug_t'] / 2, .004, 2),
                 (0, ft, 0), X, Z, -.012, 0)
            # Steering actuator mount: a block reaching forward with a vertical clevis pin.
            ti = q['tieInner']
            slab(s, rounded(ti.x - .028, ti.x + .028, sp - .01, ti.z + .022, .01), (0, 0, 0), X, Z, -(ti.y - .012), 0)
            for xc in (ti.x - st['tie_body'] - st['lug_t'] / 2, ti.x + st['tie_body'] + st['lug_t'] / 2):
                slab(s, rounded(ti.y - .016, ti.y + .016, ti.z - .016, ti.z + .02, .008), (xc - st['lug_t'] / 2, 0, 0), Y, Z, 0,
                     st['lug_t'])
        with P(s, 'Machined'):
            for hinge in ('upperHinge', 'lowerHinge'):          # a pin through each bushing and its lug, open between
                h = q[hinge]
                for sgn in (-1, 1):
                    tube(s, (h.x, h.y, sgn * (st['spread'] - st['bush_len'] / 2 - .003)),
                         (h.x, h.y, sgn * (sp + st['lug_t'] + .006)), st['pin'], 12)
            tube(s, (t.x, t.y, -gap - st['lug_t'] / 2 - .005), (t.x, t.y, gap + st['lug_t'] / 2 + .005), st['pin'] * .8, 10)
            tube(s, (ti.x - st['tie_body'] - st['lug_t'] - .005, ti.y, ti.z), (ti.x + st['tie_body'] + st['lug_t'] + .005,
                                                                            ti.y, ti.z), st['pin'] * .7, 10)
        with P(s, 'Bolt'):
            for hinge in ('upperHinge', 'lowerHinge'):
                h = q[hinge]
                for sgn in (-1, 1):
                    hex_head(s, (h.x, h.y, sgn * (sp + st['lug_t'])), Z * sgn, st['pin'] * 1.5)
            # Foot bolts round the edge.
            x0, x1, z0, z1 = lo.x + .02, hi.x - .02, lo.z + .02, hi.z - .02
            r = .006 if st['foot_t'] < .014 else .008
            for x, z in ((x0, z0), (x1, z0), (x0, z1), (x1, z1), (x0, (z0 + z1) / 2 - .02), (x1, (z0 + z1) / 2 - .02),
                         ((x0 + x1) / 2, z0), (ti.x + .05, z1), (ti.x - .05, z1)):
                hex_head(s, (x, ft, z), Y, r)

    def arm(self, name):
        """A-arm of two tubes from the hinge bushings to the ball joint housing, a cross brace and gussets."""
        s, P, st, q = self.s[name], self.paint, self.st, self.q
        h = q['upperHinge' if name == 'UpperArm' else 'lowerHinge']
        b = q['upperBall' if name == 'UpperArm' else 'lowerBall']
        sp = st['spread']
        ends = [h + Z * sgn * sp for sgn in (-1, 1)]
        housing_r = st['ball']
        # Where the coil-over passes the arm (in the side view), the tubes bow out round the coil, as race arms do, over
        # the stretch the coil sweeps through the travel.
        tc = self.crossing(h, b)
        crossed = tc is not None
        tc = tc if crossed else .5
        clear = st['coil_r'] + st['wire'] + st['tube'] + .01 if crossed else 0
        zc = max(sp * (1 - tc) + sp * .42 * tc, clear)
        zt = max(sp * .42, zc * .85) if tc > .5 else sp * .42
        tips = [b + Z * sgn * zt for sgn in (-1, 1)]
        u0, u1 = max(.1, tc - .15), min(.9, tc + .15)
        paths = [geo.smooth_path([e, h.lerp(b, u0) + Z * sgn * zc, h.lerp(b, u1) + Z * sgn * zc, t], 6)
                 for e, t, sgn in zip(ends, tips, (-1, 1))]
        z_at = lambda u: (sp + (zc - sp) * u / u0) if u < u0 else zc if u < u1 else (zc + (zt - zc) * (u - u1) / (1 - u1))
        with P(s, st['arm']):
            for path in paths:
                geo.tube_path(s, path, st['tube'], 12)
            tube(s, tips[0] - Z * st['tube'], tips[1] + Z * st['tube'], st['tube'] * .95, 12)   # yoke across the ball
            # Cross brace on the far side of the coil from the crossing.
            ub = .38 if not crossed else .62 if tc < .5 else .3
            a0, a1 = h.lerp(b, ub) - Z * z_at(ub), h.lerp(b, ub) + Z * z_at(ub)
            if not crossed or tc < .5:
                tube(s, a0, a1, st['tube'] * .72, 10)
            else:                                           # dropped under the arm, out of the coil's way at droop
                down = (b - h).cross(Z).normalized()
                down = down if down.x < 0 else -down
                mid = (a0 + a1) / 2 + down * (st['coil_r'] + .02)
                geo.tube_path(s, geo.smooth_path([a0, a0.lerp(mid, .6) + down * .01, mid, a1.lerp(mid, .6) + down * .01, a1], 3),
                              st['tube'] * .72, 10)
            if name == 'LowerArm':
                # Damper mount: a saddle plate across both tubes with a clevis under the spring's lower eye.
                sb = q['springBottom']
                t = (sb.y - h.y) / (b.y - h.y)
                zw = z_at(t) + st['tube'] * .6
                axis = (b - h).normalized()
                n = axis.cross(Z).normalized()
                if n.x < 0:
                    n = -n
                drop = st['tube'] * .8
                c = sb - n * drop                              # saddle across the tubes, below the eye
                s.obox(c, axis * .022, Z * zw, n * .005)
                gap = st['eye'] * 1.1 + st['lug_t'] / 2
                for zc in (-gap, gap):
                    out = lug((-.024, 0), (.024, 0), (0, drop), st['eye'] * 1.3)
                    slab(s, out, c + Z * (zc - st['lug_t'] / 2), axis, n, 0, st['lug_t'])
        with P(s, 'Machined'):
            for e in ends:                                     # bushings on the hinge pin
                tube(s, e - Z * st['bush_len'] / 2, e + Z * st['bush_len'] / 2, st['bush'], 16)
            # Ball joint housing: a short cylinder along the kingpin.
            tube(s, b - X * housing_r * .75, b + X * housing_r * .75, housing_r, 16)
            if name == 'LowerArm':
                sb = q['springBottom']
                tube(s, sb - Z * (gap + st['lug_t'] / 2 + .004), sb + Z * (gap + st['lug_t'] / 2 + .004), st['pin'] * .8, 10)
        with P(s, 'Weld'):
            for e, path in zip(ends, paths):                   # weld beads where tubes meet bushings and yoke
                d = (path[1] - e).normalized()
                tube(s, e + d * (st['bush'] - .002), e + d * (st['bush'] + .003), st['tube'] * 1.18, 12)
            for sgn in (-1, 1):
                c = b + Z * sgn * housing_r * 1.02
                tube(s, c - Z * sgn * .004, c + Z * sgn * .001, st['tube'] * 1.12, 12)
        if name == 'UpperArm':
            # The motor's harness rides along the top of one tube, tied on, ending in a connector near the ball joint.
            cr = st['tube'] * .38
            run = paths[0][len(paths[0]) // 6: -len(paths[0]) // 8]
            cable = [q_ + X * (st['tube'] + cr * .9) for q_ in run]
            with P(s, 'Amber' if st['arm'] == 'Tube' else 'Rubber'):
                geo.tube_path(s, cable, cr, 8)
            with P(s, 'Tie'):
                cable_ties(s, cable, cr * 1.25, .05, .004)
            with P(s, 'Black'):
                end, back = cable[-1], (cable[-1] - cable[-2]).normalized()
                tube(s, end - back * .002, end + back * .02, cr * 1.5, 10)
                tube(s, end + back * .02, end + back * .032, cr * 1.9, 12)
        with P(s, 'Rubber'):
            # Boot over the ball stud, toward the upright.
            sgn = 1 if name == 'UpperArm' else -1
            tube(s, b + X * sgn * housing_r * .75, b + X * sgn * (housing_r * .75 + .009), housing_r * .7, 14)
        with P(s, 'Bolt'):
            sgn = 1 if name == 'UpperArm' else -1
            for k in range(3):
                a = math.tau * k / 3 + .5
                hex_head(s, b - X * sgn * housing_r * .75 + (Z * math.cos(a) + Y * math.sin(a)) * housing_r * .62,
                         -X * sgn, .0035, washer=False)

    def crossing(self, h, b):
        """How far along the arm from hinge h to ball b the spring line crosses it, in the side view (0..1)."""
        t0, b0 = self.q['springTop'], self.q['springBottom']
        d1, d2 = b - h, b0 - t0
        den = d1.x * d2.y - d1.y * d2.x
        u = ((t0.x - h.x) * d2.y - (t0.y - h.y) * d2.x) / den
        v = ((t0.x - h.x) * d1.y - (t0.y - h.y) * d1.x) / den
        return min(max(u, .2), .8) if 0 < u < 1.05 and -.05 < v < 1.05 else None

    def upright(self):
        """Knuckle: a spine outboard of the kingpin, ears with ball studs at both ends, the hub flange and a steering arm."""
        s, P, st, q, p = self.s['Upright'], self.paint, self.st, self.q, self.p
        ub, lb = q['upperBall'], q['lowerBall']
        hub = Vector(p['hub'])
        hr = st['ball']
        spine_y = ub.y + hr * 1.5
        fr = st['flange']
        with P(s, st['knuckle']):
            # Spine: a tapered web from above the upper ball to below the lower ball, square to the axle.
            top, bot = ub.x + hr * 2.1, lb.x - hr * 2.1
            web = [(bot, -hr * 1.1), (hub.x - fr * .55, -hr * 1.6), (hub.x + fr * .55, -hr * 1.6), (top, -hr * 1.1),
                   (top, hr * 1.1), (hub.x + fr * .55, hr * 1.6), (hub.x - fr * .55, hr * 1.6), (bot, hr * 1.1)]
            slab(s, web, (0, spine_y + .012, 0), X, Z, 0, .024)
            for sgn in (-1, 1):                                     # cast edge flanges make it a channel section
                fl = [(bot + .004, 0), (hub.x - fr * .5, 0), (hub.x - fr * .5, .016), (bot + .012, .01)]
                fu = [(hub.x + fr * .5, 0), (top - .004, 0), (top - .012, .01), (hub.x + fr * .5, .016)]
                for f in (fl, fu):
                    z0 = sgn * hr * 1.1 - (.006 if sgn > 0 else 0)
                    slab(s, [(a, spine_y + .012 + b_) for a, b_ in f], (0, 0, z0 + (0 if sgn > 0 else 0)), X, Y, 0, .006)
            # Ears over and under the ball housings, carrying the studs.
            for b, sgn in ((ub, 1), (lb, -1)):
                x0 = b.x + sgn * (hr * .75 + .011)
                ear = lug((spine_y, -hr * 1.1), (spine_y, hr * 1.1), (b.y, 0), hr * .9)
                slab(s, ear, (x0 - .006, 0, 0), Y, Z, 0, .012)
            # Hub flange that the motor bolts to, backed by a boss on the spine.
            s.revolve([(.02, spine_y + .006), (fr * .55, spine_y + .006), (fr * .55, hub.y - .02), (fr, hub.y - .016),
                       (fr, hub.y - .0015), (fr - .0015, hub.y), (.02, hub.y)], (hub.x, 0, hub.z), 'Y', 40)
            # Cast ribs behind the flange.
            for k in range(6):
                a = math.tau * (k + .5) / 6
                rad = Z * math.cos(a) + X * math.sin(a)
                c0 = Vector((hub.x, 0, 0))
                y0, y1 = spine_y + .012, hub.y - .016
                rib = [(fr * .5, y0), (fr * .5, y1), (fr - .006, y1), (fr * .62, y0 + (y1 - y0) * .35)]
                o = c0 + rad.cross(Y).normalized() * -.003
                s.rings([[c0 + rad * a_ + Y * b_ + rad.cross(Y).normalized() * t for a_, b_ in rib] for t in (-.003, .003)])
            # Steering arm forward to the tie rod's ball joint.
            to = q['tieOuter']
            arm_y = to.y + .002
            s.obox(Vector((to.x, spine_y - .006, to.z / 2)), X * .011, Y * .012, Z * (to.z / 2 + .01))
            s.obox(Vector((to.x, (spine_y + arm_y) / 2 - .004, to.z)), X * .011, Y * ((spine_y - arm_y) / 2 + .012), Z * .014)
        with P(s, 'Machined'):
            for b, sgn in ((ub, 1), (lb, -1)):                       # ball studs down into the housings
                tube(s, b + X * sgn * (hr * .75 + .011), b + X * sgn * (hr * .75 - .002), hr * .45, 12)
            tube(s, to + X * .011, to - X * (.011 + .012), .007, 10)    # tie rod ball stud
        with P(s, 'Bolt'):
            for k in range(6):
                a = math.tau * k / 6
                hex_head(s, Vector((hub.x + math.cos(a) * fr * .4, spine_y + .006, math.sin(a) * fr * .4)), -Y, .005)
            hex_head(s, to + X * .011, X, .0065)

    def damper(self):
        """Coil-over: body with top eye and upper spring seat (SpringUpper), rod with bottom eye and lower seat (SpringLower),
        the coil between the seats. Sized from the posed lengths so the rod never leaves the body or hits its top."""
        st, q = self.st, self.q
        top, bot = q['springTop'], q['springBottom']
        L0 = (bot - top).length
        lens = [self.kin.pose(dx)[1]['spring'] for dx in (self.p['travel'][0], -self.p['travel'][1])]
        lmin, lmax = min(lens + [L0]), max(lens + [L0])
        d = (bot - top).normalized()
        eye = st['eye']
        body_len = lmin - eye * 2.2 - .03                       # body stops short of the rod's eye at full bump
        rod_len = min(lmax - body_len + .04, lmin - eye * 1.6 - .01)   # inside the body at full droop, clear of the top
        assert lmax - rod_len < body_len - .02, ('rod leaves the body', lmin, lmax, body_len, rod_len)
        self.damper_dims = dict(L0=L0, lmin=lmin, lmax=lmax, body=body_len, rod=rod_len)
        su, sl, coil, P = self.s['SpringUpper'], self.s['SpringLower'], self.s['Coil'], self.paint
        u, w = geo.basis(d)
        with P(su, 'Machined'):
            tube(su, top - Z * (eye * .9), top + Z * (eye * .9), eye, 16)                    # top eye
        with P(su, st['damper']):
            su.revolve([(st['body'] * .55, eye * .7), (st['body'] * .55, eye * 1.4), (st['body'], eye * 1.6),
                        (st['body'], body_len - .006), (st['body'] - .003, body_len), (st['rod'] * 1.4, body_len),
                        (st['rod'] * 1.4, eye * .7)], top, d, 28)
            # Threaded collar for the spring seat, and the seat itself.
            su.revolve([(st['body'] + .0002, eye * 2.2), (st['body'] + .003, eye * 2.2), (st['body'] + .003, eye * 2.2 + .05),
                        (st['body'] + .0002, eye * 2.2 + .05)], top, d, 28)
        with P(su, 'Black'):
            if st['reservoir']:
                # Piggyback reservoir beside the body, joined by a short bridge, with its cap.
                rr = st['body'] * .75
                rv = -Z * (st['coil_r'] + st['wire'] + rr + .006)    # behind the body, between the arms
                r0 = top + d * (eye * .4) + rv
                tube(su, top + d * (eye * 1.2), top + d * (eye * 1.2) + rv, st['body'] * .45, 12)
                su.revolve([(.001, 0), (rr, 0), (rr, .11), (.001, .11)], r0, d, 20)
                su.revolve([(.001, -.012), (rr * .85, -.012), (rr * .85, .003), (.001, .003)], r0, d, 20)
        with P(su, 'Rubber'):                                    # bump stop under the body
            su.revolve([(st['rod'] * 1.05, body_len), (st['body'] * .8, body_len), (st['body'] * .7, body_len + .02),
                        (st['rod'] * 1.05, body_len + .022)], top, d, 20)
        # Rod side: chrome rod, lower seat, bottom eye.
        dr = -d
        with P(sl, 'Chrome'):
            tube(sl, bot + dr * eye * .8, bot + dr * rod_len, st['rod'], 16)
        with P(sl, 'Machined'):
            tube(sl, bot - Z * (eye * .9), bot + Z * (eye * .9), eye, 16)
            sl.revolve([(.002, eye * .6), (st['rod'] * 1.5, eye * .6), (st['rod'] * 1.5, eye * 1.8), (.002, eye * 1.8)], bot,
                       dr, 16)
        # Spring seats ride with the coil (Coil stretches about the top eye, so a seat on it keeps its place on the coil;
        # it slides a few millimetres along the body or rod, which is round there, instead of the coil leaving it).
        seat_at = st['seat_off']                                # clear of the arm when the coil swings past it
        cup = st['coil_r'] + st['wire'] * 1.3
        with P(coil, 'Black'):
            for c, dd, r_in in ((top, d, st['body'] + .002), (bot, dr, st['rod'] * 1.1)):
                at = eye * 2.2 if c is top else seat_at
                coil.revolve([(r_in, at), (st['seat'], at), (st['seat'], at + .007), (cup + .003, at + .007),
                              (cup + .003, at + .02), (cup, at + .02), (cup, at + .007), (r_in, at + .012)], c, dd, 28)
        # Coil from seat to seat at rest length; dual-rate on the XL with a slider ring between the two springs.
        a = top + d * (eye * 2.2 + .007)
        b = bot - d * (seat_at + .007)
        with P(coil, 'Spring'):
            if st['dual']:
                mid = a.lerp(b, .36)
                coil_ends(coil, a, mid - d * .004, st['coil_r'], st['wire'], st['turns'] * .36 + .6, 8, 18)
                coil_ends(coil, mid + d * .004, b, st['coil_r'], st['wire'] * 1.15, st['turns'] * .64, 8, 18)
            else:
                coil_ends(coil, a, b, st['coil_r'], st['wire'], st['turns'], 8, 20)
        if st['dual']:
            with P(coil, 'Black'):
                mid = a.lerp(b, .36)
                coil.revolve([(st['body'] + .001, -.004), (st['coil_r'] + st['wire'] * 1.4, -.004),
                              (st['coil_r'] + st['wire'] * 1.4, .004), (st['body'] + .001, .004)], mid, d, 28)

    def tierod(self):
        """Steering actuator: motor and screw housing at the bracket, a rod to a rod-end at the steering arm."""
        s, P, st, q = self.s['TieRod'], self.paint, self.st, self.q
        a, b = q['tieInner'], q['tieOuter']
        L = (b - a).length
        d = (b - a).normalized()
        with P(s, 'Machined'):
            tube(s, a - X * st['tie_body'], a + X * st['tie_body'], st['tie_body'] * .62, 14)   # eye on the clevis pin
        with P(s, 'Black'):
            s.revolve([(.002, st['tie_body'] * .4), (st['tie_body'], st['tie_body'] * .6), (st['tie_body'], L * .5),
                       (st['tie_body'] * .7, L * .5 + .006), (.002, L * .5 + .006)], a, d, 20)
            # Motor can hanging under the screw housing, with its connector.
            m0 = a + d * (L * .16) - X * (st['tie_body'] * 1.6)
            tube(s, m0, m0 + d * (L * .3), st['tie_body'] * .75, 16)
            tube(s, a + d * (L * .12), a + d * (L * .12) - X * (st['tie_body'] * 1.6), st['tie_body'] * .5, 10)
        with P(s, 'Chrome'):
            tube(s, a + d * (L * .5), b - d * .016, st['tie_rod'], 12)
        with P(s, 'Machined'):
            tube(s, b - d * .02, b - d * .008, st['tie_rod'] * 1.4, 6)         # lock nut
            tube(s, b - X * .007, b + X * .007, .014 if st['tie_body'] < .02 else .018, 16)  # rod-end eye on the stud
        with P(s, 'Amber'):
            path = geo.smooth_path([m0 - X * st['tie_body'] * .7 + d * .01, m0 - X * st['tie_body'] * 1.1,
                                    a - X * st['tie_body'] * 2.2 + d * .005, a - X * st['tie_body'] * 2.4 - d * .01], 4)
            geo.tube_path(s, path, .0035, 8)


def build(p):
    return Corner(p).build()


# -- posing check ---------------------------------------------------------------------------------------------------------
def fitted(p_corner, data):
    """The motor and wheel a ready-made rover fits on this corner, as true-size shapes on the hub."""
    motor, wheel = {'CornerL': ('MotorL', 'WheelMesh'), 'CornerXL': ('MotorXL', 'WheelSpring')}[p_corner['name']]
    return motor, wheel


def poses(name):
    """Pose the built corner with its motor and wheel at both ends of travel and full steering; report clashes between
    pieces that do not touch by design, and render each pose."""
    data = spec.load()
    p = data['parts'][name]
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    kin = Kin(p)
    objs = {s['name']: bpy.data.objects[spec.mesh_name(name, s['name'])] for s in p['subparts']}
    motor_name, wheel_name = fitted(p, data)
    hub = Vector(p['hub'])
    extra = {}
    mp = data['parts'][motor_name]
    made, _ = motors.Motor(mp).build()
    coll = bpy.data.collections[name]
    for sub, shape in made.items():
        o = geo.to_object(f'fit_{motor_name}_{sub}', shape.finish(), (0, 0, 0), coll)
        extra['Motor' + sub] = (o, Matrix.Translation(hub))
    wp = data['parts'][wheel_name]
    for sub, shape in blockout.shapes(wp, 48, data['parts']).items():
        o = geo.to_object(f'fit_{wheel_name}_{sub}', shape.finish(), wp['subparts'][0]['pivot'], coll)
        extra['Wheel' + sub] = (o, Matrix.Translation(hub + Y * mp['length'] + Vector(wp['subparts'][0]['pivot'])))
    joined = {('UpperArm', 'Base'), ('LowerArm', 'Base'), ('UpperArm', 'Upright'), ('LowerArm', 'Upright'),
              ('SpringUpper', 'Base'), ('SpringLower', 'LowerArm'), ('SpringUpper', 'SpringLower'), ('Coil', 'SpringUpper'),
              ('Coil', 'SpringLower'), ('TieRod', 'Base'), ('TieRod', 'Upright'), ('MotorStator', 'Upright'),
              ('MotorStator', 'MotorRotor'), ('MotorRotor', 'WheelWheel'), ('MotorStator', 'WheelWheel'),
              ('MotorRotor', 'WheelInner'), ('WheelWheel', 'WheelInner'), ('MotorStator', 'WheelInner')}
    rest = {k: o.matrix_world.copy() for k, o in objs.items()}
    T = geo.TO_PART.inverted()
    up, down = p['travel']
    steer = p['steerDeg'] * DEG
    report = []
    shots = []
    for label, dx, st in (('rest', 0, 0), ('bump', up, 0), ('droop', -down, 0), ('bump-steer', up, steer),
                          ('droop-steer', -down, -steer), ('steer-out', 0, -steer)):
        M, info = kin.pose(dx, st)
        place = {}
        for k, o in objs.items():
            mw = T @ M[k] @ geo.TO_PART @ rest[k]
            o.matrix_world = mw
            place[k] = o
        for k, (o, m0) in extra.items():
            o.matrix_world = T @ M['Upright'] @ m0 @ geo.TO_PART @ Matrix.Translation(-geo.P((0, 0, 0)))
            place[k] = o
        bpy.context.view_layer.update()
        trees, cents = {}, {}
        dg = bpy.context.evaluated_depsgraph_get()
        for k, o in place.items():
            me = o.evaluated_get(dg).to_mesh()
            mw = o.matrix_world
            co = [mw @ v.co for v in me.vertices]
            trees[k] = BVHTree.FromPolygons(co, [f.vertices for f in me.polygons])
            cents[k] = [sum((co[i] for i in f.vertices), Vector()) / len(f.vertices) for f in me.polygons]
            cents[k + '#'] = [o.material_slots[f.material_index].name.split('_')[-1] if o.material_slots else '?'
                              for f in me.polygons]
            o.evaluated_get(dg).to_mesh_clear()
        keys = sorted(trees)
        clashes = []
        for i, a in enumerate(keys):
            for b in keys[i + 1:]:
                if (a, b) in joined or (b, a) in joined:
                    continue
                ov = trees[a].overlap(trees[b])
                if ov:
                    c = geo.TO_PART @ (sum((cents[a][i] for i, _ in ov), Vector()) / len(ov))
                    ma = sorted({cents[a + '#'][i] for i, _ in ov})
                    mb = sorted({cents[b + '#'][j] for _, j in ov})
                    pts = [geo.TO_PART @ cents[b][j] for _, j in ov]
                    lo = Vector([min(q[i] for q in pts) for i in range(3)])
                    hi = Vector([max(q[i] for q in pts) for i in range(3)])
                    clashes.append(f'{a}{ma}x{b}{mb}:{len(ov)} in ({lo.x:.3f},{lo.y:.3f},{lo.z:.3f})..'
                                   f'({hi.x:.3f},{hi.y:.3f},{hi.z:.3f})')
        line = f"POSE {name} {label:12} coil x{info['coil']:.3f} tie x{info['tie']:.3f} spring {info['spring']:.3f} " \
               f"clashes {' '.join(clashes) or 'none'}"
        print(line, flush=True)
        report.append(line)
        shots.append(label)
        render_pose(name, label, list(place.values()))
    return report


def render_pose(name, label, objs):
    """A quick look from in front and above the wheel at each pose (out/previews/<Name>-pose-<label>.png)."""
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light, sh.color_type, sh.show_cavity, sh.show_shadows = 'STUDIO', 'RANDOM', True, True
    scene.render.resolution_x = scene.render.resolution_y = 800
    cam = bpy.data.objects.get('PoseCam') or bpy.data.objects.new('PoseCam', bpy.data.cameras.new('PoseCam'))
    if cam.name not in scene.collection.objects:
        scene.collection.objects.link(cam)
        sun = bpy.data.objects.new('PoseSun', bpy.data.lights.new('PoseSun', 'SUN'))
        sun.data.energy = 4
        sun.rotation_euler = (.7, .2, .9)
        scene.collection.objects.link(sun)
        w = bpy.data.worlds.new('PoseSky')
        w.use_nodes = True
        w.node_tree.nodes['Background'].inputs['Color'].default_value = (.5, .55, .62, 1)
        scene.world = w
    scene.camera = cam
    for o in bpy.data.objects:
        if o.type == 'MESH':
            o.hide_render = o.name.endswith('_VM') or 'Wheel' in o.name
    span = .9 if name == 'CornerL' else 1.3
    target = geo.P((-.08, .3 * span, 0))
    cam.location = geo.P((.25 * span, .2 * span, 1.1 * span)) + target
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = 35
    scene.render.filepath = str(spec.OUT / 'previews' / f'{name}-pose-{label}.png')
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    name = argv[argv.index('--part') + 1]
    if '--poses' in argv:
        poses(name)
    else:
        motors.build_set(name, spec.load(), build)


if __name__ == '__main__':
    main()
