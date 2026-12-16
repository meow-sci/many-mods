"""The finished wheels. WheelChevron (after Curiosity) is the pilot that sets the look for the others.

Writes out/<Name>.blend: <Name>_Wheel (skin, lips, stiffening ring, grousers), <Name>_Inner (hub, flexures, bolts),
their _VM picking meshes, one material slot per surface (<Set>_<Surface>, painted by bake.py) and the UV atlas the two
share: outer skin unrolled across the top quarter, inner skin below it, every other island packed into the lower half.

    blender --background --factory-startup --python-exit-code 1 --python wheels.py -- --part WheelChevron
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import blockout  # noqa: E402
import geo  # noqa: E402
import spec  # noqa: E402
from geo import Shape  # noqa: E402

DEG = math.pi / 180

# Atlas: outer and inner skin unrolled by angle (u) and width (v); everything else packed under them.
U0, U_SPAN = .006, .988
OUTER_V0, INNER_V0, REST_V1 = .750, .500, .425
LIP_V0 = (.462, .479)        # the two lips, unrolled like the skin
RING_V0 = .428               # the stiffening ring
V_PER_M = .61                # v per metre of skin width (u per metre of circumference is about the same)


class Slots:
    """Material slots by surface name, shared by the wheel's two objects (bake.py paints <Set>_<Surface>)."""

    def __init__(self, set_name, names):
        self.names = names
        self.index = {n: i for i, n in enumerate(names)}
        self.mats = [bpy.data.materials.get(f'{set_name}_{n}') or bpy.data.materials.new(f'{set_name}_{n}') for n in names]

    def attach(self, obj):
        for m in self.mats:
            obj.data.materials.append(m)


def tag(bm, first_face, slot):
    """Give the faces made since first_face (an index) one material slot."""
    bm.faces.ensure_lookup_table()
    for f in bm.faces[first_face:]:
        f.material_index = slot


# -- the Curiosity wheel ----------------------------------------------------------------------------------------------------
class Chevron:
    """All sizes in metres, relative to the wheel centre; y across the width (part +Y outboard), angles about the axle."""

    SURFACES = ['SkinOuter', 'SkinInner', 'SkinEdge', 'Lip', 'Grouser', 'Ring', 'Hub', 'Spoke', 'Bolt']
    # Atlas layout (see the module text); a wheel of another size picks its own.
    U0, U_SPAN, OUTER_V0, INNER_V0, REST_V1, LIP_V0, RING_V0, V_PER_M = U0, U_SPAN, OUTER_V0, INNER_V0, REST_V1, LIP_V0, \
        RING_V0, V_PER_M
    SKIN = .0016          # the real skin is 0.75 mm; thicker reads the same and keeps both faces apart
    CROWN = .0025         # how far the edges drop below the middle
    LIP, LIP_T = .012, .0022
    RING_T, RING_DEPTH = .003, .021
    GROUSER_EDGE = .006   # grousers stop short of the lips
    WIDTH_BREAKS = 10     # skin faces across the width (they carry the crown)

    def __init__(self, p):
        self.p = p
        self.R, self.W, self.c = p['diameter'] / 2, p['width'], p['centreY']
        self.e = self.W / 2
        self.hg = p['grousers'][1]
        self.pitches = p['grousers'][0]
        # Stiffening ring two thirds of the width from the inboard edge.
        self.ring_y = -self.e + self.W * 2 / 3

    # geometry helpers
    def r_out(self, y):
        return self.R - self.CROWN * (2 * y / self.W) ** 2

    def r_in(self, y):
        return self.r_out(y) - self.SKIN

    def at(self, r, y, a):
        return (r * math.cos(a), self.c + y, r * math.sin(a))

    # -- layout of the tread -------------------------------------------------------------------------------------------
    def layout(self):
        """19 chevrons at 15 degree pitch, then the odometry zone: 8 straight bars, three rows of marker holes 25 degrees
        apart that read M S C in Morse across the width (square = dot, long = dash)."""
        pitch = 2 * math.pi / self.pitches
        chevrons = [i * pitch for i in range(19)]
        zone0, zone1 = 19 * pitch, 2 * math.pi
        step = (zone1 - zone0) / 9
        bars = [zone0 + step * (i + 1) for i in range(8)]
        dot, dash, gap = .022, .044, .016
        morse = ['--', '...', '-.-.']
        holes = []
        half_a = .0105 / self.R
        for row, gap_index in zip(morse, (0, 3, 6)):
            a = zone0 + step * (gap_index + 1.5)
            lengths = [dash if s == '-' else dot for s in row]
            total = sum(lengths) + gap * (len(lengths) - 1)
            y = -total / 2
            for length in lengths:
                holes.append((a - half_a, a + half_a, y, y + length))
                y += length + gap
        return chevrons, bars, holes

    # -- skin: one closed shell with lips and real holes --------------------------------------------------------------
    def skin(self, s, slots, holes, segments=192):
        bm = s.bm
        uv = bm.loops.layers.uv.verify()
        e, lt = self.e, self.LIP_T
        # Angle lines: an even ring, with the lines inside a hole replaced by the hole's edges.
        lines = [2 * math.pi * i / segments for i in range(segments)]
        for a0, a1, _, _ in holes:
            lines = [a for a in lines if not (a0 - .25 * DEG < a < a1 + .25 * DEG)]
        lines = sorted(set(lines) | {h[0] for h in holes} | {h[1] for h in holes})
        n = len(lines)
        nb = self.WIDTH_BREAKS
        base = sorted({-e, e, -(e - lt), e - lt} | {self.W * (k / nb - .5) for k in range(1, nb)})

        def col_holes(k):
            a = (lines[k] + (lines[(k + 1) % n] if k + 1 < n else lines[0] + 2 * math.pi)) / 2
            return [(y0, y1) for a0, a1, y0, y1 in holes if a0 <= a <= a1]

        hcols = [col_holes(k) for k in range(n)]

        def col_breaks(k):
            ys = [y for y in base if not any(y0 < y < y1 for y0, y1 in hcols[k])]
            return sorted(set(ys) | {y for h in hcols[k] for y in h})

        breaks = [col_breaks(k) for k in range(n)]
        line_ys = [sorted(set(breaks[k]) | set(breaks[k - 1])) for k in range(n)]
        verts = {}

        def v(k, side, y):
            key = (k % n, side, round(y, 7))
            if key not in verts:
                a = lines[k % n]
                r = {'o': self.r_out, 'i': self.r_in}[side](y) if isinstance(side, str) else side
                verts[key] = s.vert(self.at(r, y, a))
            return verts[key]

        def u_of(k):
            return self.U0 + self.U_SPAN * (lines[k] if k < n else 2 * math.pi) / (2 * math.pi)

        def put(face, uvs, slot, pin=True):
            face.material_index = slots.index[slot]
            for loop, t in zip(face.loops, uvs):
                loop[uv].uv = t
                loop[uv].pin_uv = pin

        lip_r = self.R - self.LIP

        for k in range(n):
            k1 = k + 1
            ua, ub = u_of(k), u_of(k1)
            holes_here = hcols[k]
            for side, lo, hi, v0, slot in (('o', -e, e, self.OUTER_V0, 'SkinOuter'),
                                           ('i', -(e - lt), e - lt, self.INNER_V0, 'SkinInner')):
                ys = [y for y in breaks[k] if lo - 1e-9 <= y <= hi + 1e-9]
                for y0, y1 in zip(ys, ys[1:]):
                    if any(h0 <= (y0 + y1) / 2 <= h1 for h0, h1 in holes_here):
                        continue
                    left = [y for y in line_ys[k] if y0 - 1e-9 <= y <= y1 + 1e-9]
                    right = [y for y in line_ys[k1 % n] if y0 - 1e-9 <= y <= y1 + 1e-9]
                    ring = [v(k, side, y) for y in left] + [v(k1, side, y) for y in reversed(right)]
                    uvs = [(ua, v0 + (y + e) * self.V_PER_M) for y in left] + \
                          [(ub, v0 + (y + e) * self.V_PER_M) for y in reversed(right)]
                    put(bm.faces.new(ring), uvs, slot)
            # Lips: outer edge -> radial wall -> inner edge, at both sides of the width.
            for sgn, lv0 in zip((-1, 1), self.LIP_V0):
                ye, yi = sgn * e, sgn * (e - lt)
                d0 = self.r_out(ye) - lip_r                  # profile length: down the wall, across the rim, up again
                prof = {(('o', ye)): 0., (lip_r, ye): d0, (lip_r, yi): d0 + lt, ('i', yi): d0 + lt + self.r_in(yi) - lip_r}
                for a, b in ((('o', ye), (lip_r, ye)), ((lip_r, ye), (lip_r, yi)), ((lip_r, yi), ('i', yi))):
                    quad = ((k, *a), (k1, *a), (k1, *b), (k, *b))
                    uvs = [(u, lv0 + prof[q[1:]] * self.V_PER_M) for u, q in zip((ua, ub, ub, ua), quad)]
                    put(bm.faces.new([v(*q) for q in quad]), uvs, 'Lip')
            # Hole walls: along the angle lines (sides) and across them (ends).
            for h0, h1 in holes_here:
                for kk in (k, k1):
                    ys = [y for y in line_ys[kk % n] if h0 - 1e-9 <= y <= h1 + 1e-9]
                    ring = [v(kk, 'o', y) for y in ys] + [v(kk, 'i', y) for y in reversed(ys)]
                    put(bm.faces.new(ring), [(0, 0)] * len(ring), 'SkinEdge', False)
                for y in (h0, h1):
                    put(bm.faces.new([v(k, 'o', y), v(k1, 'o', y), v(k1, 'i', y), v(k, 'i', y)]), [(0, 0)] * 4, 'SkinEdge', False)

    # -- grousers ------------------------------------------------------------------------------------------------------
    def bar(self, s, pts, height=None, top=.0018, base=.0032):
        """A grouser bar along (y, angle) points on the skin: chamfered trapezoid section, 0.5 mm sunk into the skin."""
        h = height or self.hg
        path, ups = [], []
        for y, a in pts:
            r = self.r_out(y)
            path.append(self.at(r, y, a))
            ups.append((math.cos(a), 0, math.sin(a)))
        ch = .0006
        prof = [(-base / 2, -.0005), (base / 2, -.0005), (top / 2 + ch, h - ch), (top / 2, h), (-top / 2, h), (-top / 2 - ch, h - ch)]
        s.sweep(path, prof, ups)

    def subdivide(self, a, b, n):
        return [(a[0] + (b[0] - a[0]) * t / n, a[1] + (b[1] - a[1]) * t / n) for t in range(n + 1)]

    def chevron(self, s, a0):
        """A V across the width, apex leading, each arm broken once by a short step back (as on the flight wheels)."""
        ye = self.e - self.GROUSER_EDGE
        lead = .068 / self.R            # how far the apex runs ahead of the ends
        step = .010 / self.R
        ys = .30 * ye                   # where the step sits, from the edge
        for sgn in (-1, 1):
            p_edge = (sgn * ye, a0)
            p_kink = (sgn * (ye - ys), a0 + lead * ys / ye)
            p_back = (sgn * (ye - ys), a0 + lead * ys / ye - step)
            p_apex = (0.0, a0 + lead - step)
            self.bar(s, self.subdivide(p_edge, p_kink, 2))
            self.bar(s, [p_kink, p_back])
            self.bar(s, self.subdivide(p_back, p_apex, 4))

    def straight(self, s, a):
        ye = self.e - self.GROUSER_EDGE
        self.bar(s, self.subdivide((-ye, a), (ye, a), 6))

    def ring(self, s):
        """Stiffening ring inside the skin."""
        y0, y1 = self.ring_y - self.RING_T / 2, self.ring_y + self.RING_T / 2
        r0 = self.R - self.RING_DEPTH
        r1 = self.r_in(self.ring_y) + .0004
        s.revolve([(r0, self.c + y0), (r1, self.c + y0), (r1, self.c + y1), (r0, self.c + y1)], (0, 0, 0), 'Y', 192,
                  uv=(self.U0, self.U0 + self.U_SPAN, self.RING_V0, self.V_PER_M * .62))

    # -- hub and flexures ----------------------------------------------------------------------------------------------
    HUB = [(.020, 0.0), (.085, 0.0), (.085, .009), (.082, .012), (.082, .036), (.067, .036), (.067, .016), (.041, .016),
           (.041, .034), (.026, .034), (.026, .027), (.020, .027)]     # (radius, part Y from the mounting face)
    HOOK = [(.080, .030), (.092, .060), (.110, .090), (.135, .112), (.165, .121), (.193, .112), (.214, .088),
            (.228, .058), (.234, .034), (.236, .024)]                     # (radius, part Y) of one flexure's centre line

    def hub(self, s, slots):
        bm = s.bm
        f0 = len(bm.faces)
        s.revolve(self.HUB, (0, 0, 0), 'Y', 72)
        for k in range(12):                         # radial ribs between the pockets
            a = (k + .5) * 30 * DEG
            d = Vector((math.cos(a), 0, math.sin(a)))
            t = Vector((-math.sin(a), 0, math.cos(a)))
            c = d * .054 + Vector((0, .025, 0))
            s.obox(c, d * .0135, Vector((0, .009, 0)), t * .002)
        tag(bm, f0, slots.index['Hub'])
        f0 = len(bm.faces)
        for i in range(6):
            a = i * 60 * DEG
            for off in (-6, 6):                     # spoke bolts on the rim of the hub
                self.bolt(s, (.075, .036), a + off * DEG, .0042)
            self.bolt(s, (.033, .034), a + 30 * DEG, .0038)     # drive bolts
        tag(bm, f0, slots.index['Bolt'])

    def bolt(self, s, ry, a, head):
        r, y = ry
        p = Vector((r * math.cos(a), y, r * math.sin(a)))
        up = Vector((0, 1, 0))
        s.cylinder(p - up * .001, p + up * head * .9, head, 10)
        s.cylinder(p + up * head * .9, p + up * head * 1.05, head * .82, 10)

    def flexures(self, s, slots):
        bm = s.bm
        f0 = len(bm.faces)
        pts = catmull(self.HOOK, 4)
        band_w, band_t = .021, .0042
        prof = [(-band_t / 2, -band_w / 2), (band_t / 2, -band_w / 2), (band_t / 2, band_w / 2), (-band_t / 2, band_w / 2)]
        ring_y = self.c + self.ring_y + self.RING_T / 2
        for i in range(6):
            a = i * 60 * DEG
            d = Vector((math.cos(a), 0, math.sin(a)))
            t = Vector((-math.sin(a), 0, math.cos(a)))
            path = [d * r + Vector((0, y, 0)) for r, y in pts]
            s.sweep(path, prof, t)
            # The band then runs along the stiffening ring to the next spoke.
            # revolve() counts angles from +Z toward +X, at() from +X toward +Z.
            s.revolve([(.223, ring_y), (.245, ring_y), (.245, ring_y + band_t), (.223, ring_y + band_t)], (0, 0, 0), 'Y', 14,
                      a0=math.pi / 2 - a - 42 * DEG, a1=math.pi / 2 - a + 3 * DEG)
        tag(bm, f0, slots.index['Spoke'])
        f0 = len(bm.faces)
        for i in range(6):
            for off in (4, 36):
                self.bolt(s, (.234, ring_y + band_t), (i * 60 + off) * DEG, .0035)
        tag(bm, f0, slots.index['Bolt'])

    def build(self, slots):
        chevrons, bars, holes = self.layout()
        piv = (0, self.c, 0)
        wheel = Shape(piv)
        self.skin(wheel, slots, holes)
        f0 = len(wheel.bm.faces)
        self.ring(wheel)
        tag(wheel.bm, f0, slots.index['Ring'])
        f0 = len(wheel.bm.faces)
        for a in chevrons:
            self.chevron(wheel, a)
        for a in bars:
            self.straight(wheel, a)
        tag(wheel.bm, f0, slots.index['Grouser'])
        inner = Shape(piv)
        self.hub(inner, slots)
        self.flexures(inner, slots)
        return {'Wheel': wheel, 'Inner': inner}



def catmull(points, per):
    """Catmull-Rom through (a, b) points, 'per' samples per span."""
    P = [Vector(p) for p in points]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(per):
            t = k / per
            out.append(.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(P[-2])
    return [tuple(v) for v in out]


def unwrap(objects, u0=U0, u_span=U_SPAN, rest_v1=REST_V1):
    """Pinned faces (skin, lips, ring) keep their unrolled UVs; every other face is projected and packed around them,
    into the box u0..u0+u_span, 0..rest_v1."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_mode(type='FACE')
    bpy.ops.mesh.select_all(action='DESELECT')
    for o in objects:
        bm = bmesh.from_edit_mesh(o.data)
        uv = bm.loops.layers.uv.verify()
        for f in bm.faces:
            if not f.loops[0][uv].pin_uv:
                f.select_set(True)
        bmesh.update_edit_mesh(o.data)
    bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=.002, area_weight=0, scale_to_bounds=False)
    for o in objects:                         # start the loose islands in the free lower part
        bm = bmesh.from_edit_mesh(o.data)
        uv = bm.loops.layers.uv.active
        for f in bm.faces:
            if f.select:
                for loop in f.loops:
                    x, y = loop[uv].uv
                    loop[uv].uv = (u0 + x * u_span, .006 + y * (rest_v1 - .012))
        bmesh.update_edit_mesh(o.data)
    # Packing does not avoid pinned islands, so the unrolled faces are hidden while the rest is packed into its box.
    bpy.ops.mesh.hide(unselected=True)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(udim_source='ORIGINAL_AABB', rotate=True, margin_method='FRACTION', margin=.003,
                            shape_method='CONCAVE')
    bpy.ops.mesh.reveal()
    bpy.ops.object.mode_set(mode='OBJECT')


# Each finished wheel: (module, class). Chevron lives here; the others have a module each and reuse its pieces.
MODELS = {'WheelChevron': (None, 'Chevron'), 'WheelFineTread': ('wheel_finetread', 'FineTread'),
          'WheelScout': ('wheel_scout', 'Scout'), 'WheelMesh': ('wheel_mesh', 'MeshWheel'),
          'WheelSpring': ('wheel_spring', 'SpringWheel')}


def model(name):
    module, cls = MODELS[name]
    if module is None:
        return globals()[cls]
    import importlib
    return getattr(importlib.import_module(module), cls)


def build(name):
    data = spec.load()
    p = data['parts'][name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    coll = geo.collection(name)
    Model = model(name)
    slots = Slots(p['set'], Model.SURFACES)
    wheel = Model(p)
    made = wheel.build(slots)
    pivots = {s['name']: s['pivot'] for s in p['subparts']}
    objects = []
    for sub, shape in made.items():
        bm = shape.finish(smooth_angle=getattr(wheel, 'SMOOTH', 38), uv=None)
        for f0, f1 in getattr(shape, 'round_faces', ()):   # round stock (wire, coil) shades smooth whatever its facets
            bm.faces.ensure_lookup_table()
            for f in bm.faces[f0:f1]:
                f.smooth = True
                for e in f.edges:
                    e.smooth = True
        mesh_name = spec.mesh_name(name, sub)
        obj = geo.to_object(mesh_name, bm, pivots[sub], coll)
        slots.attach(obj)
        objects.append(obj)
        print('BUILT', mesh_name, sum(len(f.vertices) - 2 for f in obj.data.polygons), 'tris', flush=True)
    unwrap(objects, wheel.U0, wheel.U_SPAN, wheel.REST_V1)
    vm_mat = geo.material(spec.material_name(p['set']))
    for sub, shape in blockout.shapes(p, 10, data['parts']).items():
        geo.to_object(spec.mesh_name(name, sub) + '_VM', shape.finish(), pivots[sub], coll, vm_mat)
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{name}.blend'), compress=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    build(argv[argv.index('--part') + 1])


if __name__ == '__main__':
    main()
