"""The rocker-bogies: RockerBogieM after Curiosity and Perseverance, RockerBogieS after Spirit and Opportunity.

Laid out after art/reference/rocker-bogie/perseverance-suspension-drawing.jpg and curiosity-profile.jpg: from the rocker
pivot (a cast hub with the differential crank on top) the front tube slopes gently down and out to the steering
actuator housing above the front wheel; the rear tube runs to the bogie pivot. The bogie's front leg runs straight to
the middle wheel's hub (no steering), its rear leg to the rear steering housing. Under each steering housing the fork
(SteerFront, SteerRear) turns on the actuator's output flange: a gooseneck runs inboard just above the wheel, down past
its inner side and out to the hub plate, so the steering axis passes through the wheel's centre and the wheel turns 90
degrees about it without touching anything. Titanium tubes with welded joints, black ribbed actuators, harnesses tied
along the tubes with service loops where they cross a joint.

Sub-parts: Base (pivot housing on its foot, fixed), Rocker, Bogie, SteerFront, SteerRear. The left-hand parts are the
right-hand ones mirrored (motors.build_set).

    blender --background --factory-startup --python-exit-code 1 --python rockers.py -- --part RockerBogieMRight
    blender --background --factory-startup --python-exit-code 1 --python rockers.py -- --part RockerBogieMRight --poses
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

SURFACES = ['Tube', 'Cast', 'Machined', 'Black', 'Bolt', 'Weld', 'Amber', 'White', 'Tie', 'Olive', 'Rubber']

# Sizes per rocker-bogie. Fitted wheels: M carries MotorM + WheelFineTread, S MotorS + WheelScout.
STYLE = {
    'RockerBogieM': dict(tube=.032, fork=.026, hub_r=.085, hub_w=.11, bogie_r=.06, house_r=.062, house_h=.10, motor_r=.042,
                         motor_h=.085, plate_r=.092, plate_t=.014, flange_t=.012, gap=.012, foot_t=.016, n=16,
                         motor='MotorM', wheel='WheelFineTread', crank=.16, cable=.0065),
    'RockerBogieS': dict(tube=.018, fork=.0135, hub_r=.044, hub_w=.06, bogie_r=.034, house_r=.034, house_h=.055,
                         motor_r=.023, motor_h=.048, plate_r=.05, plate_t=.009, flange_t=.007, gap=.008, foot_t=.01,
                         n=12, motor='MotorS', wheel='WheelScout', crank=.09, cable=.004),
}


def tube(s, a, b, r, n=12):
    s.cylinder(Vector(a), Vector(b), r, n)


def bent_tube(s, path, r, n=12, max_turn=35):
    """A tube along a path, cut into closed pieces wherever it has turned max_turn degrees: a long bend unwraps into one
    atlas island that folds over itself."""
    start, turned = 0, 0.
    for i in range(1, len(path) - 1):
        a, b = path[i] - path[i - 1], path[i + 1] - path[i]
        if a.length > 1e-9 and b.length > 1e-9:
            turned += math.degrees(a.angle(b))
        if turned > max_turn:
            geo.tube_path(s, path[start:i + 1], r, n)
            start, turned = i, 0.
    geo.tube_path(s, path[start:], r, n)


class Rocker:
    def __init__(self, p, data=None):
        self.p = p
        self.st = STYLE[p['set']]
        self.data = data or spec.load()
        self.paint = Paint(p['set'], SURFACES)
        piv = {s['name']: Vector(s['pivot']) for s in p['subparts']}
        self.piv = piv
        self.s = {k: Shape(v) for k, v in piv.items()}
        st, parts = self.st, self.data['parts']
        mp, wp = parts[st['motor']], parts[st['wheel']]
        self.wheel_r = wp['diameter'] / 2 + wp['grousers'][1]
        self.wheel_in = mp['length'] + wp['centreY'] - wp['width'] / 2      # wheel's inner edge, from the hub face

    def build(self):
        self.base()
        self.rocker()
        self.bogie()
        for name, z, owner in (('SteerFront', self.p['front'], 'Rocker'), ('SteerRear', self.p['rear'], 'Bogie')):
            self.housing(self.s[owner], z[1])
            self.fork(self.s[name], z)
        return self.s, self.paint

    # Pivot housing: a turned bearing housing on a square bolted foot.
    def base(self):
        s, P, st, p = self.s['Base'], self.paint, self.st, self.p
        rb, py = p['hulls'][0]['cylinder']['radius'], p['pivotY']
        ft = st['foot_t']
        with P(s, 'Cast'):
            a = rb * 1.5
            s.rbox((-a, 0, -a), (a, ft, a), r=ft * .3, seg=2)
            # Housing: a waist between the foot and the bearing flange.
            s.revolve([(rb * .55, ft - .001), (rb * .82, ft - .001), (rb * .78, ft + (py - ft) * .3), (rb * .74, py * .82),
                       (rb, py * .84), (rb, py - .003), (rb * .97, py), (rb * .55, py)], (0, 0, 0), 'Y', 32)
            for k in range(4):                                  # gussets from the foot up the housing
                a_ = math.tau * (k + .5) / 4
                rad = X * math.cos(a_) + Z * math.sin(a_)
                side = rad.cross(Y).normalized()
                rib = [(rb * .75, ft), (rb * 1.35, ft), (rb * .78, py * .75)]
                s.rings([[rad * u + Y * v + side * t for u, v in rib] for t in (-ft * .35, ft * .35)])
        with P(s, 'Bolt'):
            a = rb * 1.5 - ft * 1.2
            for x in (-a, a):
                for z in (-a, a):
                    hex_head(s, (x, ft, z), Y, ft * .55)
            for k in range(8):
                a_ = math.tau * k / 8
                socket_head(s, Vector((math.cos(a_), 0, math.sin(a_))) * rb * .88 + Y * (py * .84), -Y, rb * .07)

    def rocker(self):
        s, P, st, p, piv = self.s['Rocker'], self.paint, self.st, self.p, self.piv
        by, py, sy, sx = p['beamY'], p['pivotY'], p['steerY'], p['steerTopX']
        hr, hw, tr, n = st['hub_r'], st['hub_w'], st['tube'], st['n']
        fz = p['front'][1]
        bp = piv['Bogie']
        # Rocker hub: cast, on the pivot shaft, with bolted cover and the differential crank on top.
        y0, y1 = py + .002, by + hw / 2
        with P(s, 'Cast'):
            s.revolve([(hr * .3, y0), (hr * .72, y0), (hr * .72, y0 + .006), (hr, y0 + .012), (hr, y1 - .008), (hr * .95, y1),
                       (hr * .3, y1)], (0, 0, 0), 'Y', 36)
            # Bosses where the tubes go in.
            for d in (self.front_path()[1] - Vector((0, by, 0)), bp - Vector((0, by, 0))):
                d = Vector((d.x, 0, d.z)).normalized()
                tube(s, Vector((0, by, 0)) + d * hr * .6, Vector((0, by, 0)) + d * (hr + tr * .7), tr * 1.32, n)
            # Differential crank: a lug standing up from the hub with a clevis.
            c0, c1 = Vector((hr * .7, by, 0)), Vector((st['crank'], by, 0))
            s.obox((c0 + c1) / 2, (c1 - c0) / 2, Z * tr * .9, Y * tr * .55)
            for zc in (-tr * .8, tr * .8):
                s.obox(c1 + Z * zc, X * tr * .9, Z * tr * .18, Y * tr * .55)
        with P(s, 'Machined'):
            s.revolve([(hr * .25, y1 - .001), (hr * .8, y1 - .001), (hr * .78, y1 + .006), (hr * .25, y1 + .006)], (0, 0, 0),
                      'Y', 32)                                   # bearing cover
            tube(s, c1 - Z * tr * 1.1, c1 + Z * tr * 1.1, tr * .32, 10)
        with P(s, 'Bolt'):
            for k in range(8):
                a = math.tau * (k + .5) / 8
                socket_head(s, Vector((math.cos(a) * hr * .66, y1 + .006, math.sin(a) * hr * .66)), Y, hr * .06)
            for k in range(10):
                a = math.tau * k / 10
                socket_head(s, Vector((math.cos(a) * hr * .86, y0 + .006, math.sin(a) * hr * .86)), -Y, hr * .05)
        # Front tube to the front steering housing; rear tube to the inboard bearing of the bogie pivot.
        front = self.front_path()
        yh1 = by - hw / 2 - .002                                           # rocker's bearing, inboard of the bogie hub
        yh0 = max(yh1 - max(tr * 2.4, hw * .45), py * .3)
        ry = (yh0 + yh1) / 2
        rear_end = Vector((bp.x, ry, bp.z))
        rear = geo.smooth_path([Vector((0, by, 0)), Vector((bp.x * .5, by - (by - ry) * .2, bp.z * .5)),
                                rear_end + (Vector((0, by, 0)) - rear_end).normalized() * st['bogie_r']], 4)
        with P(s, 'Tube'):
            bent_tube(s, front, tr, n)
            bent_tube(s, rear, tr, n)
        self.welds(s, [front, rear], tr)
        # Bogie pivot: the rocker's bearing housing on the inboard side of the bogie hub.
        with P(s, 'Cast'):
            s.revolve([(st['bogie_r'] * .3, yh0), (st['bogie_r'] * 1.05, yh0),
                       (st['bogie_r'] * 1.05, yh1), (st['bogie_r'] * .3, yh1)],
                      Vector((bp.x, 0, bp.z)), 'Y', 28)
        with P(s, 'Bolt'):
            for k in range(6):
                a = math.tau * k / 6
                socket_head(s, Vector((bp.x + math.cos(a) * st['bogie_r'] * .75, yh0, bp.z + math.sin(a) *
                                       st['bogie_r'] * .75)), -Y, st['bogie_r'] * .07)
        # Harness: along the top of the front tube to the actuator, and along the rear tube to the bogie pivot, with a
        # service loop hanging there before it crosses to the bogie.
        self.harness(s, front[2:-3], tr, 'White', loop_end=False)
        self.harness(s, rear[2:-2], tr, 'Amber', loop_end=True)

    def front_path(self):
        p, st = self.p, self.st
        by, sy, sx = p['beamY'], p['steerY'], p['steerTopX']
        fz = p['front'][1]
        hr, hh = st['house_r'], st['house_h']
        end = Vector((sx + hh * .42, sy - hr * .95, fz - hr * .35))
        return geo.smooth_path([Vector((0, by, 0)), Vector((sx * .3, by + (sy - by) * .06, fz * .4)),
                                Vector((sx * .72, by + (sy - by) * .55, fz * .8)), end], 5)

    def welds(self, s, paths, r):
        with self.paint(s, 'Weld'):
            for path in paths:
                # Beads a little in from each end, where the tube meets its fitting.
                for i, j in ((1, 2), (-2, -3)):
                    a, b = path[i], path[j]
                    d = (b - a).normalized()
                    tube(s, a - d * .002, a + d * .004, r * 1.14, 12)

    def harness(self, s, path, tr, wrap, loop_end):
        """A cable bundle riding on top of a tube (+X side), tied every few centimetres; optionally a hanging service loop
        at its end."""
        st, P = self.st, self.paint
        cr = st['cable']
        run = [q + X * (tr + cr * .9) for q in path]
        if loop_end:
            e, d = run[-1], (run[-1] - run[-2]).normalized()
            side = d.cross(X).normalized()
            run = run + [e + d * tr * 2 + side * tr * .5 - X * tr * 1.2, e + d * tr * 1.2 + side * tr * .9 - X * tr * 3.2,
                         e - d * tr * .6 + side * tr * .8 - X * tr * 2.6]
            run = geo.smooth_path(run, 3)
        with P(s, wrap):
            bent_tube(s, run, cr, 8)
        with P(s, 'Tie'):
            cable_ties(s, run[:len(path)], cr * 1.3, .07 if tr > .02 else .045, .004 if tr > .02 else .003)

    def bogie(self):
        s, P, st, p, piv = self.s['Bogie'], self.paint, self.st, self.p, self.piv
        by, sy, sx = p['beamY'], p['steerY'], p['steerTopX']
        bp = piv['Bogie']
        br, hw, tr, n = st['bogie_r'], st['hub_w'], st['tube'], st['n']
        mx, mz = p['middle']
        my = p['middleHubY']
        rz = p['rear'][1]
        hr, hh = st['house_r'], st['house_h']
        with P(s, 'Cast'):
            s.revolve([(br * .3, by - hw / 2), (br, by - hw / 2), (br, by + hw * .3), (br * .9, by + hw * .4),
                       (br * .3, by + hw * .4)], Vector((bp.x, 0, bp.z)), 'Y', 28)
        with P(s, 'Machined'):
            s.revolve([(br * .2, by + hw * .4 - .001), (br * .7, by + hw * .4 - .001), (br * .68, by + hw * .4 + .005),
                       (br * .2, by + hw * .4 + .005)], Vector((bp.x, 0, bp.z)), 'Y', 24)
        with P(s, 'Bolt'):
            for k in range(6):
                a = math.tau * (k + .5) / 6
                socket_head(s, Vector((bp.x + math.cos(a) * br * .55, by + hw * .4 + .005, bp.z + math.sin(a) * br * .55)), Y,
                            br * .07)
        # Front leg: straight (in the side view) to the middle wheel; it stays inboard of the wheel's inner edge while it
        # is inside the wheel's circle, then turns out into the hub plate.
        y_in = my + self.wheel_in - st['gap'] - tr
        knee = Vector((mx + tr * 1.2, y_in, mz + tr * .6))
        start = Vector((bp.x, by, bp.z))
        leg = geo.smooth_path([start, start.lerp(knee, .5) + Y * (y_in - by) * .05, knee,
                               Vector((mx, y_in + (my - y_in) * .5, mz)), Vector((mx, my - st['plate_t'], mz))], 4)
        # Rear leg to the rear steering housing.
        end = Vector((sx + hh * .42, sy - hr * .95, rz + hr * .35))
        rleg = geo.smooth_path([start, Vector((bp.x + (end.x - bp.x) * .4, by + (sy - by) * .25, bp.z + (rz - bp.z) * .42)),
                                Vector((bp.x + (end.x - bp.x) * .85, by + (sy - by) * .75, bp.z + (rz - bp.z) * .84)), end], 5)
        with P(s, 'Tube'):
            bent_tube(s, leg, tr, n)
            bent_tube(s, rleg, tr, n)
        self.welds(s, [leg, rleg], tr)
        self.hub_plate(s, Vector((mx, my, mz)))
        self.harness(s, leg[2:-4], tr, 'Amber', loop_end=False)
        self.harness(s, rleg[2:-3], tr, 'White', loop_end=False)

    def hub_plate(self, s, hub):
        """The plate the motor's inner flange bolts to, square to Y, with a ring of bolts on its inboard face."""
        st, P = self.st, self.paint
        pr, pt = st['plate_r'], st['plate_t']
        with P(s, 'Machined'):
            s.revolve([(pr * .2, -pt), (pr, -pt), (pr, -.001), (pr - .001, 0), (pr * .2, 0)], hub, 'Y', 32)
            s.revolve([(pr * .2, -pt - .006), (pr * .55, -pt - .006), (pr * .55, -pt + .001), (pr * .2, -pt + .001)], hub, 'Y',
                      24)
        with P(s, 'Bolt'):
            for k in range(8):
                a = math.tau * (k + .5) / 8
                hex_head(s, hub + Vector((math.cos(a), 0, math.sin(a))) * pr * .8 - Y * pt, -Y, pr * .075)

    def housing(self, s, z):
        """Steering actuator on top of the fork: bearing ring, ribbed black gear housing, motor can with its connector,
        and the saddle the tube goes into."""
        st, P, p = self.st, self.paint, self.p
        sx, sy = p['steerTopX'], p['steerY']
        hr, hh, mr, mh = st['house_r'], st['house_h'], st['motor_r'], st['motor_h']
        c = Vector((0, sy, z))
        with P(s, 'Machined'):
            s.revolve([(hr * .3, sx + .001), (hr * .92, sx + .001), (hr * .92, sx + hh * .14), (hr * .3, sx + hh * .14)], c,
                      'X', 32)
        with P(s, 'Black'):
            s.revolve([(hr * .3, sx + hh * .14 - .002), (hr, sx + hh * .17), (hr, sx + hh * .72), (hr * .82, sx + hh * .8),
                       (hr * .82, sx + hh), (hr * .3, sx + hh)], c, 'X', 32)
            for k in range(12):                                      # cooling ribs
                a = math.tau * (k + .5) / 12
                rad = Y * math.cos(a) + Z * math.sin(a)
                ctr = c + X * (sx + hh * .44) + rad * (hr + hr * .07)
                s.obox(ctr, X * hh * .26, rad * hr * .09, rad.cross(X).normalized() * hr * .035)
            # Motor can.
            s.revolve([(mr * .3, sx + hh - .001), (mr, sx + hh - .001), (mr, sx + hh + mh - .004), (mr * .9, sx + hh + mh),
                       (mr * .3, sx + hh + mh)], c, 'X', 28)
            # Saddle where the tube enters: a block on the inboard side.
            sd = c + X * (sx + hh * .42) - Y * hr * .8 + Z * (-hr * .35 if z > 0 else hr * .35)
            s.obox(sd, X * hh * .3, Y * hr * .35, Z * hr * .45)
        with P(s, 'Bolt'):
            for k in range(8):
                a = math.tau * k / 8
                socket_head(s, c + X * (sx + hh * .14) + (Y * math.cos(a) + Z * math.sin(a)) * hr * .84, X, hr * .06)
            for k in range(4):
                a = math.tau * (k + .5) / 4
                socket_head(s, c + X * (sx + hh + mh) + (Y * math.cos(a) + Z * math.sin(a)) * mr * .7, X, mr * .08)
        # Connector on the motor can, facing inboard, with its lead to the tube harness.
        out = -Y
        base = c + X * (sx + hh + mh * .5) - Y * mr
        motors.connector_round(s, P, base, out, mr * .2, coupling=st['tube'] > .02)

    def fork(self, s, zx):
        """Gooseneck from the actuator's output flange: inboard above the wheel, down past its inner side, out to the
        hub plate."""
        st, P, p = self.st, self.paint, self.p
        hx, z = zx
        sx, sy, hy = p['steerTopX'], p['steerY'], p['hubY']
        fr, n = st['fork'], st['n']
        hr = st['house_r']
        c = Vector((0, sy, z))
        ft = st['flange_t']
        top_x = hx + self.wheel_r + st['gap'] + fr                 # just above the wheel's top
        y_in = hy + self.wheel_in - st['gap'] - fr                 # just inboard of its inner edge
        with P(s, 'Machined'):
            s.revolve([(hr * .3, sx - ft), (hr * .85, sx - ft), (hr * .85, sx - .001), (hr * .3, sx - .001)], c, 'X', 32)
        with P(s, 'Bolt'):
            for k in range(8):
                a = math.tau * (k + .5) / 8
                hex_head(s, c + X * (sx - ft) + (Y * math.cos(a) + Z * math.sin(a)) * hr * .7, -X, hr * .07, washer=False)
        path = geo.smooth_path([c + X * (sx - ft * .5), c + X * (top_x + fr * .2) - Y * fr * 1.5,
                                Vector((top_x, sy - (sy - y_in) * .55, z)), Vector((top_x - fr, y_in + fr * 1.5, z)),
                                Vector((top_x - fr * 4, y_in, z)), Vector(((top_x + hx) / 2, y_in, z)),
                                Vector((hx + fr * 2.5, y_in, z)), Vector((hx, y_in + fr * .8, z)),
                                Vector((hx, hy - st['plate_t'], z))], 4)
        with P(s, 'Tube'):
            bent_tube(s, path, fr, n)
        self.welds(s, [path], fr)
        # Gusset in the bend above the hub.
        with P(s, 'Tube'):
            g = [Vector((hx + fr * .5, y_in - fr * .2, z)), Vector((hx + fr * 4.5, y_in - fr * .2, z)),
                 Vector((hx + fr * .5, hy - st['plate_t'] - fr * .3, z))]
            s.rings([[q + Z * t for q in g] for t in (-fr * .25, fr * .25)])
        self.hub_plate(s, Vector((hx, hy, z)))
        # Hard stop lug on the flange, and the motor lead down the fork with a service loop at the top.
        with P(s, 'Machined'):
            s.obox(c + X * (sx - ft * .5) + Z * hr * .92, X * ft * .5, Y * hr * .14, Z * hr * .12)
        lead = [q + Z * (fr + st['cable'] * .9) for q in path[4:-6]]
        top = lead[0]
        loop = geo.smooth_path([top + X * fr * 2.5 + Y * fr * 1.2, top + X * fr * 1.2 + Y * fr * .5, top], 3)
        with P(s, 'Amber'):
            bent_tube(s, loop[:-1] + lead, st['cable'], 8)
        with P(s, 'Tie'):
            cable_ties(s, lead, st['cable'] * 1.3, .06 if fr > .02 else .04, .004 if fr > .02 else .003)


def build(p):
    return Rocker(p).build()


# -- posing check ---------------------------------------------------------------------------------------------------------
def poses(name):
    """Pose the built rocker-bogie with its motors and wheel blockouts at the rocker and bogie limits and at full steering;
    report clashes between pieces that do not touch by design and render each pose."""
    import corners
    data = spec.load()
    p = data['parts'][name]
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    st = STYLE[p['set']]
    piv = {s['name']: Vector(s['pivot']) for s in p['subparts']}
    objs = {s['name']: bpy.data.objects[spec.mesh_name(name, s['name'])] for s in p['subparts']}
    side = p['side']
    mp, wp = data['parts'][st['motor']], data['parts'][st['wheel']]
    coll = bpy.data.collections[name]
    extra = {}
    for tag, carrier, hub in (('F', 'SteerFront', (p['front'][0], p['hubY'], p['front'][1])),
                              ('M', 'Bogie', (p['middle'][0], p['middleHubY'], p['middle'][1])),
                              ('R', 'SteerRear', (p['rear'][0], p['hubY'], p['rear'][1]))):
        hub = Vector((hub[0], hub[1] * side, hub[2]))
        for sub, shape in blockout.shapes(mp, 24, data['parts']).items():
            o = geo.to_object(f'fit_{tag}_motor_{sub}', shape.finish(), (0, 0, 0), coll)
            extra[f'{tag}Motor{sub}'] = (o, carrier, Matrix.Translation(hub) @ Matrix.Scale(side, 4, Y))
        for sub, shape in blockout.shapes(wp, 48, data['parts']).items():
            o = geo.to_object(f'fit_{tag}_wheel_{sub}', shape.finish(), wp['subparts'][0]['pivot'], coll)
            extra[f'{tag}Wheel{sub}'] = (o, carrier, Matrix.Translation(hub + Y * side * mp['length']) @
                                         Matrix.Scale(side, 4, Y) @ Matrix.Translation(Vector(wp['subparts'][0]['pivot'])))
    joined = {('Base', 'Rocker'), ('Rocker', 'Bogie'), ('Rocker', 'SteerFront'), ('Bogie', 'SteerRear')}
    for tag, carrier in (('F', 'SteerFront'), ('M', 'Bogie'), ('R', 'SteerRear')):
        group = [k for k in extra if k.startswith(tag)]
        for a in group:
            joined.add((a, carrier))
            for b in group:
                joined.add((a, b))
    rest = {k: o.matrix_world.copy() for k, o in objs.items()}
    T = geo.TO_PART.inverted()
    r_lim, b_lim = p['limitsDeg']
    report = []
    for label, ra, ba, steer in (('rest', 0, 0, 0), ('pitch-up', r_lim, -b_lim, 0), ('pitch-down', -r_lim, b_lim, 0),
                                 ('steer-in', 0, 0, 90), ('steer-out', 0, 0, -90), ('up-steer', r_lim, -b_lim, 90),
                                 ('down-steer', -r_lim, b_lim, -90), ('bogie-up-steer', 0, b_lim, 90),
                                 ('bogie-down-steer', 0, -b_lim, -90)):
        rot = lambda a, c, axis: Matrix.Translation(c) @ Matrix.Rotation(a * DEG, 4, axis) @ Matrix.Translation(-c)
        M = {'Base': Matrix.Identity(4)}
        M['Rocker'] = rot(ra, piv['Rocker'], 'Y')
        M['Bogie'] = M['Rocker'] @ rot(ba, piv['Bogie'], 'Y')
        M['SteerFront'] = M['Rocker'] @ rot(steer * side, piv['SteerFront'], 'X')
        M['SteerRear'] = M['Bogie'] @ rot(-steer * side, piv['SteerRear'], 'X')
        place = {}
        for k, o in objs.items():
            o.matrix_world = T @ M[k] @ geo.TO_PART @ rest[k]
            place[k] = o
        for k, (o, carrier, m0) in extra.items():
            o.matrix_world = T @ M[carrier] @ m0 @ geo.TO_PART
            place[k] = o
        bpy.context.view_layer.update()
        clashes = clash_list(place, joined)
        line = f"POSE {name} {label:16} clashes {' '.join(clashes) or 'none'}"
        print(line, flush=True)
        report.append(line)
        render_pose(name, label, p)
    return report


def clash_list(place, joined):
    trees, cents = {}, {}
    dg = bpy.context.evaluated_depsgraph_get()
    for k, o in place.items():
        me = o.evaluated_get(dg).to_mesh()
        co = [o.matrix_world @ v.co for v in me.vertices]
        trees[k] = BVHTree.FromPolygons(co, [f.vertices for f in me.polygons])
        cents[k] = [sum((co[i] for i in f.vertices), Vector()) / len(f.vertices) for f in me.polygons]
        cents[k + '#'] = [o.material_slots[f.material_index].name.split('_')[-1] if o.material_slots else '?'
                          for f in me.polygons]
        o.evaluated_get(dg).to_mesh_clear()
    keys = sorted(place)
    out = []
    for i, a in enumerate(keys):
        for b in keys[i + 1:]:
            if (a, b) in joined or (b, a) in joined:
                continue
            ov = trees[a].overlap(trees[b])
            if ov:
                pts = [geo.TO_PART @ cents[b][j] for _, j in ov]
                lo = Vector([min(q[i] for q in pts) for i in range(3)])
                hi = Vector([max(q[i] for q in pts) for i in range(3)])
                ma = sorted({cents[a + '#'][i] for i, _ in ov})
                mb = sorted({cents[b + '#'][j] for _, j in ov})
                out.append(f'{a}{ma}x{b}{mb}:{len(ov)} in ({lo.x:.3f},{lo.y:.3f},{lo.z:.3f})..({hi.x:.3f},{hi.y:.3f},{hi.z:.3f})')
    return out


def render_pose(name, label, p):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light, sh.color_type, sh.show_cavity, sh.show_shadows = 'STUDIO', 'RANDOM', True, True
    scene.render.resolution_x, scene.render.resolution_y = 1100, 700
    cam = bpy.data.objects.get('PoseCam') or bpy.data.objects.new('PoseCam', bpy.data.cameras.new('PoseCam'))
    if cam.name not in scene.collection.objects:
        scene.collection.objects.link(cam)
    scene.camera = cam
    for o in bpy.data.objects:
        if o.type == 'MESH':
            o.hide_render = o.name.endswith('_VM')
    span = abs(p['front'][1] - p['rear'][1])
    zc = (p['front'][1] + p['rear'][1]) / 2
    target = geo.P((p['front'][0] * .5, p['steerY'] * .5 * p['side'], zc))
    cam.location = geo.P((span * .55, span * 1.1 * p['side'], zc + span * .35))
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
