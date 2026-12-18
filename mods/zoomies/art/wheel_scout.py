"""WheelScout, after the Spirit and Opportunity wheel (research 3.4): a strongly crowned black drum with 25 thin straight
bars; the outboard face is one machined disc, a rim ring and a hub plate joined by 8 spiral flexures, amber foam between
them to keep stones out, 12 round holes in the hub plate and a centre cap. One sub-part (`Wheel`); the hub barrel
reaches back to the mounting face, where the hub motor's flange sits.

Skin and lips come from the pilot (wheels.Chevron). Real holes are cut with Blender's exact boolean, which keeps
closed shells closed.
"""
import math

import bmesh
import bpy
from mathutils import Vector

from geo import Shape
from wheels import Chevron, tag

DEG = math.pi / 180


def merge(dst, src):
    """Copy every face of the bmesh src into dst (both in the same space)."""
    vmap = {v: dst.verts.new(v.co) for v in src.verts}
    for f in src.faces:
        dst.faces.new([vmap[v] for v in f.verts])
    src.free()


def cut(target, cutter, op='DIFFERENCE'):
    """target minus cutter (both Shapes around the same pivot) by the exact boolean; returns a new bmesh."""
    objs = []
    for name, s in (('_cut_target', target), ('_cut_tool', cutter)):
        me = bpy.data.meshes.new(name)
        s.bm.to_mesh(me)
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        objs.append(o)
    mod = objs[0].modifiers.new('cut', 'BOOLEAN')
    mod.operation, mod.object, mod.solver = op, objs[1], 'EXACT'
    objs[1].hide_render = objs[1].hide_viewport = True
    ev = objs[0].evaluated_get(bpy.context.evaluated_depsgraph_get())
    out = bmesh.new()
    out.from_mesh(ev.to_mesh())
    ev.to_mesh_clear()
    # The boolean leaves slivers shorter than check.py's 10 micron weld; fold them away so every shell stays closed.
    bmesh.ops.remove_doubles(out, verts=out.verts[:], dist=5e-5)
    bmesh.ops.dissolve_degenerate(out, edges=out.edges[:], dist=5e-5)
    for o in objs:
        me = o.data
        bpy.data.objects.remove(o)
        bpy.data.meshes.remove(me)
    return out


class Scout(Chevron):
    SURFACES = ['SkinOuter', 'SkinInner', 'SkinEdge', 'Lip', 'Grouser', 'Face', 'Foam', 'Cap', 'Bolt']
    U0, U_SPAN, OUTER_V0, INNER_V0, REST_V1, LIP_V0, V_PER_M = .006, .988, .79, .60, .55, (.555, .578), 1.15
    SKIN = .0016
    CROWN = .015          # 0.262 m in the middle, 0.232 at the edges
    LIP, LIP_T = .023, .002
    GROUSER_EDGE = .004
    WIDTH_BREAKS = 7
    SEGMENTS = 96

    def layout(self):
        return [], [], []

    def straight(self, s, a):
        ye = self.e - self.GROUSER_EDGE
        self.bar(s, self.subdivide((-ye, a), (ye, a), 6), top=.0012, base=.0026)

    # -- outboard face (part Y; the outboard edge is at c + e) ---------------------------------------------------------
    def face(self, s, slots):
        bm = s.bm
        y1 = self.c + self.e                       # 0.06
        r_rim = self.r_in(self.e - self.LIP_T) - .0004
        # Rim ring, inside the outboard lip.
        f0 = len(bm.faces)
        s.revolve([(.095, y1 - .016), (r_rim, y1 - .016), (r_rim, y1 - .0025), (.098, y1 - .0025), (.095, y1 - .005)],
                  (0, 0, 0), 'Y', self.SEGMENTS)
        # Hub barrel back to the mounting face, and the hub plate with 12 real holes.
        s.revolve([(.022, 0.), (.044, 0.), (.044, .004), (.032, .011), (.032, y1 - .018), (.022, y1 - .018)], (0, 0, 0), 'Y', 48)
        plate = Shape(s.pivot)
        plate.revolve([(.020, y1 - .019), (.0595, y1 - .019), (.0595, y1 - .0055), (.020, y1 - .0055)], (0, 0, 0), 'Y', 64)
        holes = Shape(s.pivot)
        for k in range(12):
            a = (k + .5) * 30 * DEG
            p = Vector((.0425 * math.cos(a), 0, .0425 * math.sin(a)))
            holes.cylinder(p + Vector((0, y1 - .025, 0)), p + Vector((0, y1, 0)), .0048, 16)
        merge(bm, cut(plate, holes))
        holes.bm.free()
        # Spiral flexures, cut from the same billet: hub plate to rim in 110 degrees.
        for i in range(8):
            a0 = i * 45 * DEG
            path = []
            for k in range(17):
                t = k / 16
                r = .057 + (.098 - .057) * t
                a = a0 + 110 * DEG * (1 - (1 - t) ** 1.6)
                path.append(Vector((r * math.cos(a), y1 - .0098, r * math.sin(a))))
            s.sweep(path, [(-.0019, -.0053), (.0019, -.0053), (.0019, .0053), (-.0019, .0053)], Vector((0, 1, 0)))
        tag(bm, f0, slots.index['Face'])
        # Amber foam between the flexures, a few millimetres below their faces.
        f0 = len(bm.faces)
        s.revolve([(.058, y1 - .0145), (.0975, y1 - .0145), (.0975, y1 - .0085), (.058, y1 - .0085)], (0, 0, 0), 'Y', 64)
        tag(bm, f0, slots.index['Foam'])
        # Centre cap and its screws.
        f0 = len(bm.faces)
        s.lathe([(0, y1 - .008), (.0205, y1 - .008), (.0205, y1 - .0035), (.017, y1 - .002), (.008, y1 - .0007), (0, y1 - .0005)],
                (0, 0, 0), 'Y', 40)
        tag(bm, f0, slots.index['Cap'])
        f0 = len(bm.faces)
        for k in range(6):
            a = k * 60 * DEG
            self.screw(s, .0145, a, y1 - .0026, .0019)
        for k in range(16):
            self.screw(s, .0545, (k + .25) * 22.5 * DEG, y1 - .0055, .0017)
        for k in range(8):
            self.screw(s, .106, (k + .5) * 45 * DEG, y1 - .0025, .0018)
        tag(bm, f0, slots.index['Bolt'])

    def screw(self, s, r, a, y, head):
        """A low pan-head screw standing on a face square to the axle."""
        p = Vector((r * math.cos(a), y, r * math.sin(a)))
        up = Vector((0, 1, 0))
        s.cylinder(p - up * .0006, p + up * head * .55, head, 7)

    def build(self, slots):
        piv = (0, self.c, 0)
        wheel = Shape(piv)
        self.skin(wheel, slots, [], segments=self.SEGMENTS)
        f0 = len(wheel.bm.faces)
        for i in range(self.pitches):
            self.straight(wheel, (i + .5) * 2 * math.pi / self.pitches)
        tag(wheel.bm, f0, slots.index['Grouser'])
        self.face(wheel, slots)
        return {'Wheel': wheel}
