"""The hub motors, MotorS to MotorXL, and the kit the running-gear families share (corners.py, rockers.py, mast.py).

All four motors share the Motors texture set, so every run builds all four, packs one atlas over them and keeps only the
part asked for in out/<Name>.blend; bake.py brings the others in when it bakes the set.

Each motor stands on its mounting flange (part Y 0, the face that meets a suspension or any body) and drives a wheel
bolted to the rotor flange at Y = length. Stator: flange, motor, gearbox or drum, connectors and cables (it steers and
bounces, never spins). Rotor: output flange, wheel bolts, cap (spins about +Y).

    MotorS   after the small rovers' drive actuators: brushed motor and planetary gearhead, black anodised
    MotorM   after Curiosity's: narrow motor end, stepped gearbox with flange joints every stage, amber flat cable
    MotorL   after the Lunar Roving Vehicle's traction drive: white painted can, harmonic drive, round connectors
    MotorXL  after road in-wheel motors: finned cast can, junction box, orange high-voltage cables, disc brake

    blender --background --factory-startup --python-exit-code 1 --python motors.py -- --part MotorM
"""
import math
import sys
from contextlib import contextmanager
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import blockout  # noqa: E402
import geo  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402
from wheels import Slots, tag  # noqa: E402

DEG = math.pi / 180
Y = Vector((0, 1, 0))


# == kit shared by the running-gear families ===========================================================================
class Paint:
    """Material slots by surface name; `with paint(s, 'Black'):` gives every face made inside the block that slot.
    Surfaces listed in `turned` get a second slot <Surface>Face for faces square to the turning axis, so turning marks
    run as rings on both the faces and the sides of a turned part."""

    def __init__(self, set_name, names, turned=()):
        names = list(names) + [n + 'Face' for n in turned]
        self.slots = Slots(set_name, names)
        self.turned = set(turned)

    @contextmanager
    def __call__(self, s, name):
        f0 = len(s.bm.faces)
        yield s
        tag(s.bm, f0, self.slots.index[name])

    def split_faces(self, bm, axis):
        """Faces of a turned surface that look along the turning axis (Blender space) take its Face slot."""
        axis = Vector(axis).normalized()
        by_index = {self.slots.index[n]: self.slots.index[n + 'Face'] for n in self.turned}
        for f in bm.faces:
            if f.material_index in by_index and abs(f.normal.dot(axis)) > .7:
                f.material_index = by_index[f.material_index]


def ring_at(r, y, a):
    """Point at radius r, axial position y, angle a about part Y (a = 0 is part +X, up)."""
    return Vector((r * math.cos(a), y, r * math.sin(a)))


def socket_head(s, p, axis, r, n=None):
    """Socket-head cap screw standing on a face: round head with a chamfered top (the recess is left to the texture)."""
    s.lathe([(0, -.0006), (r, -.0006), (.8 * r, r), (0, r)], Vector(p), Vector(axis), n or (8 if r > .0035 else 6))


def hex_head(s, p, axis, r, washer=True):
    p, d = Vector(p), Vector(axis).normalized()
    if washer:
        s.cylinder(p - d * .0006, p + d * r * .14, r * 1.2, 10)
    s.lathe([(0, 0), (r, 0), (r, .6 * r), (.85 * r, .7 * r), (0, .7 * r)], p, d, 6, phase=math.pi / 6)


def bolt_circle(s, radius, y, count, r, face=+1, phase=0.0, kind='socket', skip=()):
    """Fasteners on a face square to part Y at axial position y, heads pointing face * +Y."""
    for i in range(count):
        a = phase + math.tau * i / count
        if any(abs(math.remainder(a - b, math.tau)) < w for b, w in skip):
            continue
        p = ring_at(radius, y, a)
        if kind == 'socket':
            socket_head(s, p, Y * face, r)
        else:
            hex_head(s, p, Y * face, r, washer=kind == 'hex')


def lathe(s, profile, n=32, centre=(0, 0, 0), axis='Y'):
    """Solid turned about part Y from a profile of (radius, y) that starts and ends on the axis."""
    s.lathe(profile, centre, axis, n)


def turn(s, paint, outline, n=32):
    """One turned solid from an outline of (radius, y, surface) running from the axis round to the axis: each segment
    takes the surface of the point it starts from. A body of several finishes as one shell, so no buried end caps
    waste the atlas."""
    c = Vector((0, 0, 0))
    u, w = geo.basis(Y)
    ring_pts = lambda r, y: [s.vert(c + Y * y + (u * math.cos(math.tau * i / n) + w * math.sin(math.tau * i / n)) * r)
                             for i in range(n)]
    inner = outline[1:-1]
    loops = [ring_pts(r, y) for r, y, _ in inner]
    a, b = s.vert(c + Y * outline[0][1]), s.vert(c + Y * outline[-1][1])
    slot = lambda k: paint.slots.index[outline[k][2]]
    for i in range(n):
        j = (i + 1) % n
        s.face((loops[0][j], loops[0][i], a)).material_index = slot(0)
        s.face((loops[-1][i], loops[-1][j], b)).material_index = slot(len(outline) - 2)
    for k, (x, y_) in enumerate(zip(loops, loops[1:])):
        for i in range(n):
            j = (i + 1) % n
            s.face((x[i], x[j], y_[j], y_[i])).material_index = slot(k + 1)


def ring(s, profile, n=32, centre=(0, 0, 0), axis='Y', a0=None, a1=None):
    """Annular turned solid from a closed (radius, y) loop, all radii > 0; with a0/a1 (part angle about Y from +X) only
    that sector."""
    if a0 is None:
        s.revolve(profile, centre, axis, n)
    else:
        # revolve() counts angles from part +Z toward +X; ours count from +X toward +Z.
        s.revolve(profile, centre, axis, n, a0=math.pi / 2 - a1, a1=math.pi / 2 - a0)


def cable_ties(s, path, r, every, width=.004):
    """Thin bands around a cable or tube, every 'every' metres along its path."""
    pts = [Vector(p) for p in path]
    run, nxt = 0.0, every / 2
    for a, b in zip(pts, pts[1:]):
        seg = (b - a).length
        while run + seg >= nxt:
            t = (nxt - run) / seg
            c, d = a.lerp(b, t), (b - a).normalized()
            s.cylinder(c - d * width / 2, c + d * width / 2, r, 10)
            nxt += every
        run += seg


def flat_cable(s, path, width, thick, up):
    """A flat harness (wrapped ribbon) along a path; 'up' is the face normal, one vector or one per point."""
    prof = [(-width / 2, -thick / 2), (width / 2, -thick / 2), (width / 2, thick / 2), (-width / 2, thick / 2)]
    s.sweep(path, prof, up)


def build_set(target, data, build, turned_axes=None):
    """Build every finished part of target's set (build(p) -> ({sub: Shape}, Paint)), pack one atlas over all of them,
    keep only the target (a mirrored target is made from its twin, sharing its texels) and save out/<target>.blend."""
    parts = data['parts']
    p_target = parts[target]
    twin = p_target.get('mirrorOf')
    set_name = p_target['set']
    names = [n for n, q in parts.items() if q['set'] == set_name and 'model' in q and 'mirrorOf' not in q]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    built, render = {}, []
    for name in names:
        p = parts[name]
        coll = geo.collection(name)
        made, paint = build(p)
        pivots = {s['name']: s['pivot'] for s in p['subparts']}
        objs = {}
        for sub, shape in made.items():
            bm = shape.finish(smooth_angle=32, uv=None)
            if turned_axes and sub in turned_axes:
                paint.split_faces(bm, geo.P(turned_axes[sub]))
            obj = geo.to_object(spec.mesh_name(name, sub), bm, pivots[sub], coll)
            paint.slots.attach(obj)
            objs[sub] = obj
            render.append(obj)
            print('BUILT', obj.name, sum(len(f.vertices) - 2 for f in obj.data.polygons), 'tris', flush=True)
        built[name] = (coll, objs)
    geo.pack_uv(render, angle=66)
    print('DENSITY', set_name, f'{texel_density(render, data["sets"][set_name]["size"]):.1f} px/cm', flush=True)
    keep = twin or target
    for name, (coll, objs) in built.items():
        if name != keep:
            for o in objs.values():
                bpy.data.objects.remove(o)
            bpy.data.collections.remove(coll)
    if twin:
        mirror_into(twin, target, built[twin], p_target)
    coll = bpy.data.collections[target]
    pivots = {s['name']: s['pivot'] for s in p_target['subparts']}
    vm_mat = geo.material(spec.material_name(set_name))
    for sub, shape in blockout.shapes(p_target, 10, parts).items():
        geo.to_object(spec.mesh_name(target, sub) + '_VM', shape.finish(), pivots[sub], coll, vm_mat)
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{target}.blend'), compress=True)


def texel_density(objects, size):
    """Mean pixels per centimetre over the objects' faces at the atlas size."""
    area3, area2 = 0., 0.
    for o in objects:
        uv = o.data.uv_layers.active.data
        for poly in o.data.polygons:
            area3 += poly.area
            pts = [uv[i].uv for i in poly.loop_indices]
            area2 += abs(sum(a.x * b.y - b.x * a.y for a, b in zip(pts, pts[1:] + pts[:1]))) / 2
    return math.sqrt(area2 * size * size / (area3 * 1e4))


def mirror_into(twin, target, twin_built, p_target):
    """The left-hand part from its right-hand twin: geometry mirrored in part Y, UVs kept."""
    coll_twin, objs = twin_built
    coll = geo.collection(target)
    flip = Matrix.Scale(-1, 4, (1, 0, 0))           # part Y is Blender X
    for sub, o in objs.items():
        me = o.data.copy()
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.transform(bm, matrix=flip, verts=bm.verts[:])
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        bm.to_mesh(me)
        bm.free()
        name = spec.mesh_name(target, sub)
        me.name = name
        obj = bpy.data.objects.new(name, me)
        obj.location = (-o.location.x, o.location.y, o.location.z)
        coll.objects.link(obj)
        bpy.data.objects.remove(o)
    bpy.data.collections.remove(coll_twin)


def main_for(build, turned_axes=None):
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    build_set(argv[argv.index('--part') + 1], spec.load(), build, turned_axes)


# == the motors =========================================================================================================
SURFACES = ['Black', 'Bare', 'White', 'Cast', 'Disc', 'Caliper', 'Amber', 'Orange', 'Rubber', 'Olive', 'Braid', 'Bolt',
            'Tie']
TURNED = ['Black', 'Bare', 'White', 'Cast', 'Disc']


def connector_round(s, paint, base, out, r, coupling=True):
    """A round bayonet connector standing out of a surface: receptacle flange, body, knurled coupling ring (or a plain
    plug), backshell. It reaches 3.5 r (3.2 r without coupling) from the surface."""
    base, out = Vector(base), Vector(out).normalized()
    with paint(s, 'Olive'):
        u, w = geo.basis(out)
        s.obox(base + out * .0015, u * r * 1.55, w * r * 1.55, out * .0015)     # square receptacle flange
        s.cylinder(base, base + out * r * 1.6, r * 1.02, 16)
    with paint(s, 'Bolt'):
        for i in range(4):
            a = math.tau * (i + .5) / 4
            s.cylinder(base + out * .0028 + (u * math.cos(a) + w * math.sin(a)) * r * 1.35,
                       base + out * .0045 + (u * math.cos(a) + w * math.sin(a)) * r * 1.35, r * .16, 6)
    if coupling:
        with paint(s, 'Olive'):
            c0 = base + out * r * 1.6
            # Knurled coupling ring: a 32-sided ring with every other side raised.
            loops = []
            for t in (0, r * 1.1):
                loop = []
                for k in range(32):
                    a = math.tau * k / 32
                    rr = r * (1.3 if k % 2 else 1.24)
                    loop.append(c0 + out * t + (u * math.cos(a) + w * math.sin(a)) * rr)
                loops.append(loop)
            s.rings(loops)
            s.cylinder(c0 + out * r * 1.1, c0 + out * r * 1.9, r * .95, 16, r1=r * .75)       # backshell
    else:
        with paint(s, 'Olive'):
            c0 = base + out * r * 1.6
            s.cylinder(c0, c0 + out * r * 1.6, r * .95, 10, r1=r * .7)


class Motor:
    def __init__(self, p):
        self.p = p
        self.r, self.L = p['diameter'] / 2, p['length']
        self.paint = Paint(p['set'], SURFACES, TURNED)
        self.stator, self.rotor = Shape(), Shape()

    def build(self):
        getattr(self, self.p['name'])()
        return {'Stator': self.stator, 'Rotor': self.rotor}, self.paint

    # -- MotorS: brushed motor, planetary gearhead -------------------------------------------------------------------
    def MotorS(self):
        s, r, P = self.stator, self.rotor, self.paint
        B, K = 'Bare', 'Black'
        out = [(0, 0, B), (.048, 0, B), (.05, .0015, B), (.05, .0045, B), (.0485, .006, B),        # mounting flange
               (.0265, .006, K), (.0265, .0445, B),                                                # motor can
               (.031, .0455, B), (.031, .0525, K),                                                 # clamp ring
               (.0365, .0532, K), (.038, .0545, K)]                                                # gearhead...
        for y in (.066, .079):                                                                     # ...three stages
            out += [(.038, y - .001, K), (.0368, y, K), (.0368, y + .0015, K), (.038, y + .0025, K)]
        out += [(.038, .094, K), (.0365, .0955, B), (.0295, .0965, B), (.0295, .1005, B), (.0285, .1015, B), (0, .1015, B)]
        turn(s, P, out, 32)
        with P(s, 'Bolt'):
            bolt_circle(s, .0415, .006, 6, .0031, phase=30 * DEG, skip=[(0, .3)])
            bolt_circle(s, .0335, .0532, 4, .0019, face=-1, phase=45 * DEG)
        # Connector and its lead: out of the can on top, down along it and into a grommet in the flange.
        connector_round(s, P, (.0262, .03, 0), (1, 0, 0), .0042)
        with P(s, 'Amber'):
            path = geo.smooth_path([(.039, .03, 0), (.043, .029, 0), (.0445, .022, 0), (.0435, .013, .002),
                                    (.040, .0065, .004)], 5)
            geo.tube_path(s, path, .0028, 10)
        with P(s, 'Tie'):
            cable_ties(s, path[5:], .0033, .009, .0016)
        with P(s, 'Rubber'):
            ring(s, [(.0025, .006), (.0055, .006), (.0055, .009), (.0025, .009)], 10, centre=(.040, 0, .004))
        # Rotor: seal, output flange with six screws, hub boss.
        with P(r, 'Rubber'):
            ring(r, [(.0255, .1012), (.0305, .1012), (.0305, .103), (.0255, .103)], 24)
        turn(r, P, [(0, .1025, B), (.0425, .1025, B), (.044, .104, B), (.044, .1075, B), (.0425, .109, B), (.0195, .109, B),
                    (.019, .1095, B), (.019, .1185, B), (.0175, .12, B), (0, .12, B)], 40)
        with P(r, 'Bolt'):
            bolt_circle(r, .033, .109, 6, .0028)

    # -- MotorM: Curiosity's drive actuator ---------------------------------------------------------------------------
    def MotorM(self):
        s, r, P = self.stator, self.rotor, self.paint
        B, K = 'Bare', 'Black'
        turn(s, P, [(0, 0, B), (.093, 0, B), (.095, .002, B), (.095, .008, B), (.093, .010, B), (.056, .010, B),   # flange
                    (.055, .013, B), (.048, .013, K),                                       # spigot, motor end
                    (.048, .036, K), (.0465, .0385, K), (.048, .041, K), (.048, .066, B),
                    (.0535, .067, B), (.0535, .077, K),                                     # brake ring
                    (.0705, .086, K), (.0705, .1135, B),                                    # first gear stage
                    (.0835, .1145, B), (.0845, .1155, B), (.0845, .1215, B), (.0835, .1225, B),   # flange joint
                    (.076, .1225, K), (.076, .1485, B),                                     # second stage
                    (.0865, .1495, B), (.0875, .1505, B), (.0875, .1575, B), (.0865, .1585, B),   # flange joint
                    (.071, .1585, B), (.071, .1695, B), (.0695, .1705, B), (0, .1705, B)], 44)  # output bearing
        with P(s, 'Bolt'):
            bolt_circle(s, .087, .010, 8, .0042, phase=22.5 * DEG)
            bolt_circle(s, .0802, .1225, 12, .0025, phase=15 * DEG)      # a screw every 30 degrees
            bolt_circle(s, .0795, .1585, 12, .0026)
        # Main and encoder connectors on the motor end; one flat amber harness into the flange.
        connector_round(s, P, (.0475, .052, 0), (1, 0, 0), .0075)
        cdir = Vector((math.cos(35 * DEG), 0, math.sin(35 * DEG)))
        connector_round(s, P, ring_at(.0472, .026, 35 * DEG), cdir, .0048, coupling=False)
        with P(s, 'Amber'):
            path = geo.smooth_path([(.0695, .052, 0), (.077, .051, 0), (.0805, .044, 0), (.080, .03, -.002),
                                    (.0775, .018, -.006), (.074, .010, -.009)], 5)
            ups = [Vector((1, 0, 0))] * len(path)
            flat_cable(s, path, .018, .006, ups)
            path2 = geo.smooth_path([ring_at(.0635, .026, 35 * DEG), ring_at(.0675, .024, 33 * DEG),
                                     ring_at(.068, .019, 28 * DEG), ring_at(.068, .012, 25 * DEG),
                                     ring_at(.066, .0095, 25 * DEG)], 5)
            geo.tube_path(s, path2, .0032, 8)
        with P(s, 'Tie'):
            for t in (.3, .65):
                i = int(t * (len(path) - 1))
                c, d = Vector(path[i]), (Vector(path[i + 1]) - Vector(path[i - 1])).normalized()
                s.obox(c, d * .002, Vector((1, 0, 0)).cross(d).normalized() * .0105, Vector((1, 0, 0)) * .0042)
        with P(s, 'Rubber'):
            ring(s, [(.009, .010), (.0125, .010), (.0125, .0135), (.009, .0135)], 10, centre=(.074, 0, -.009))
            ring(s, [(.004, .010), (.0065, .010), (.0065, .0125), (.004, .0125)], 10, centre=ring_at(.066, 0, 25 * DEG))
        # Rotor: output flange, eight wheel screws, black centre cap with its screws.
        turn(r, P, [(0, .1705, B), (.086, .1705, B), (.088, .1725, B), (.088, .1835, B), (.086, .1855, B),
                    (.0395, .1855, K), (.0395, .1955, K), (.0375, .1975, K), (0, .1975, K)])
        with P(r, 'Bolt'):
            bolt_circle(r, .074, .1855, 8, .0042, phase=22.5 * DEG)
            bolt_circle(r, .029, .1975, 6, .0022)

    # -- MotorL: the LRV traction drive -------------------------------------------------------------------------------
    def MotorL(self):
        s, r, P = self.stator, self.rotor, self.paint
        B, W = 'Bare', 'White'
        out = [(0, 0, B), (.118, 0, B), (.12, .0015, B), (.12, .0065, B), (.118, .008, B), (.1, .008, W)]
        for y in (.03, .094):                                                       # sealed can with two rolled beads
            out += [(.1, y - .003, W), (.1025, y - .0015, W), (.1025, y + .0015, W), (.1, y + .003, W)]
        out += [(.1, .1165, B), (.110, .1165, B), (.112, .1185, B), (.112, .1335, B), (.110, .1355, B), (0, .1355, B)]
        turn(s, P, out, 48)                                                         # flange, can, harmonic drive
        with P(s, 'Bolt'):
            bolt_circle(s, .1055, .1165, 12, .0034, face=-1, phase=15 * DEG)
            bolt_circle(s, .111, .008, 8, .0038, phase=22.5 * DEG, skip=[(0, .5)])
        with P(s, 'White'):                                               # filler and test port boss
            s.cylinder(ring_at(.096, .058, 180 * DEG), ring_at(.108, .058, 180 * DEG), .009, 16)
        with P(s, 'Bolt'):
            hex_head(s, ring_at(.108, .058, 180 * DEG), V(-1, 0, 0), .006)
        # Two round connectors on top, each with a braided conduit down to the flange.
        for a, y in ((-18 * DEG, .07), (18 * DEG, .045)):
            base = ring_at(.0985, y, a)
            connector_round(s, P, base, ring_at(1, 0, a), .0052, coupling=True)
            # The conduit bends over at the backshell and lies along the can, over the bead, into the flange.
            with P(s, 'Braid'):
                pts = [ring_at(.116, y, a), ring_at(.1135, y - .007, a), ring_at(.109, y - .014, a * 1.05)]
                pts += [ring_at(.1085, yy, a * 1.1) for yy in (.036, .022) if yy < y - .02]
                pts.append(ring_at(.109, .0085, a * 1.15))
                path = geo.smooth_path(pts, 5)
                geo.tube_path(s, path, .0052, 10)
            with P(s, 'Rubber'):
                ring(s, [(.0052, .008), (.0082, .008), (.0082, .011), (.0052, .011)], 10,
                     centre=ring_at(.109, 0, a * 1.15))
        # Data plate, riveted, on the side of the can.
        with P(s, 'Bare'):
            ring(s, [(.0996, .047), (.1006, .047), (.1006, .071), (.0996, .071)], 6, a0=82 * DEG, a1=98 * DEG)
        with P(s, 'Bolt'):
            for aa in (84 * DEG, 96 * DEG):
                for yy in (.0495, .0685):
                    socket_head(s, ring_at(.1005, yy, aa), ring_at(1, 0, aa), .0011, 6)
        # Rotor: the drum of the drum brake with its cooling ribs, hub plate, five wheel nuts and a cap.
        C = 'Cast'
        turn(r, P, [(0, .1365, C), (.113, .1365, C), (.115, .1385, C), (.115, .1505, C), (.113, .1525, B),
                    (.0635, .1525, B), (.0635, .1545, B), (.062, .156, B), (.03, .156, B), (.028, .16, B), (0, .16, B)], 48)
        with P(r, 'Cast'):
            for k in range(16):
                a = math.tau * k / 16
                d, t = ring_at(1, 0, a), ring_at(1, 0, a + math.pi / 2)
                r.obox(ring_at(.0875, .1535, a), d * .0225, t * .0022, Y * .002)
        with P(r, 'Bolt'):
            bolt_circle(r, .048, .156, 5, .0055, kind='hex')

    # -- MotorXL: a road car's in-wheel motor -------------------------------------------------------------------------
    def MotorXL(self):
        s, r, P = self.stator, self.rotor, self.paint
        C = 'Cast'
        turn(s, P, [(0, 0, C), (.148, 0, C), (.15, .002, C), (.15, .010, C), (.147, .013, C), (.126, .013, C),
                    (.126, .166, C), (.122, .17, C), (.0725, .17, C), (.0725, .1885, C), (.071, .1895, C), (0, .1895, C)],
             48)                                                                    # flange, can, bearing spigot
        with P(s, 'Cast'):
            for k in range(36):                                          # cast cooling fins, gap under the junction box
                a = math.tau * k / 36
                if abs(math.remainder(a, math.tau)) < 24 * DEG:
                    continue
                d, t = ring_at(1, 0, a), ring_at(1, 0, a + math.pi / 2)
                s.obox(ring_at(.1325, .0895, a), d * .0095, t * .002, Y * .0745)
            # Junction box on top with a bolted lid.
            s.obox(V(.131, .086, 0), V(.012, 0, 0), V(0, .04, 0), V(0, 0, .044))
            s.obox(V(.1445, .086, 0), V(.0015, 0, 0), V(0, .037, 0), V(0, 0, .041))
        with P(s, 'Bolt'):
            for y in (.053, .119):
                for z in (-.035, .035):
                    hex_head(s, (.146, y, z), V(1, 0, 0), .0035)
            bolt_circle(s, .139, .013, 12, .0055, kind='hexbare', phase=15 * DEG, skip=[(0, .45)])
        # Three high-voltage cables out of the box through glands and into the flange.
        for z in (-.026, 0, .026):
            with P(s, 'Rubber'):
                s.cylinder((.13, .046, z), (.13, .036, z), .0105, 16)
                s.cylinder((.13, .036, z), (.13, .031, z), .0085, 6, phase=math.pi / 6)
            with P(s, 'Orange'):
                path = geo.smooth_path([(.13, .033, z), (.131, .026, z * 1.25), (.134, .019, z * 1.6),
                                        (.137, .0125, z * 1.8)], 5)
                geo.tube_path(s, path, .0078, 10)
            with P(s, 'Rubber'):
                ring(s, [(.0078, .013), (.0105, .013), (.0105, .016), (.0078, .016)], 10, centre=(.137, 0, z * 1.8))
        # Caliper on a bracket, straddling the disc low at the back.
        ca, half = 200 * DEG, 17 * DEG
        with P(s, 'Caliper'):
            ring(s, [(.113, .1805), (.149, .1805), (.149, .1885), (.113, .1885)], 10, a0=ca - half, a1=ca + half)
            ring(s, [(.113, .2075), (.149, .2075), (.149, .214), (.113, .214)], 10, a0=ca - half, a1=ca + half)
            ring(s, [(.1385, .1805), (.15, .1805), (.15, .214), (.1385, .214)], 10, a0=ca - half * .9, a1=ca + half * .9)
        with P(s, 'Cast'):
            ring(s, [(.096, .168), (.125, .168), (.125, .1815), (.096, .1815)], 8, a0=ca - 12 * DEG, a1=ca + 12 * DEG)
        with P(s, 'Bolt'):
            for off in (-9 * DEG, 9 * DEG):
                hex_head(s, ring_at(.122, .214, ca + off), Y, .0048, washer=False)
        # Rotor: ventilated disc on its hat, five studs with nuts, centre cap.
        with P(r, 'Disc'):
            ring(r, [(.082, .19), (.135, .19), (.135, .1955), (.082, .1955)], 40)
            ring(r, [(.082, .2005), (.135, .2005), (.135, .206), (.082, .206)], 40)
            for k in range(32):
                a = math.tau * k / 32
                t = ring_at(1, 0, a + 8 * DEG + math.pi / 2)
                r.obox(ring_at(.111, .198, a), ring_at(.023, 0, a + 8 * DEG), t * .0022, Y * .0028)
        turn(r, P, [(0, .1895, C), (.086, .1895, C), (.086, .2045, C), (.084, .2065, 'Bare'), (.029, .2065, 'Bare'),
                    (.029, .2175, 'Bare'), (.027, .2195, 'Bare'), (0, .2195, 'Bare')], 40)
        with P(r, 'Bolt'):
            for k in range(5):
                a = math.tau * k / 5
                c = ring_at(.054, .2065, a)
                hex_head(r, c, Y, .0105)
                r.cylinder(c, c + Y * .0135, .0055, 10)


def build(p):
    return Motor(p).build()


if __name__ == '__main__':
    main_for(build, turned_axes={'Stator': (0, 1, 0), 'Rotor': (0, 1, 0)})
