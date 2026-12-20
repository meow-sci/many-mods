"""The rover cores: rugged avionics boxes that make any craft a rover and show which way is forward (+Z) and up (+X).

Original procedural block-out retained as a reference. The editable Library.blend and linked core assemblies now own the released geometry.

A player puts a core on anything, stock tanks and panels included, so the way it points must read at a glance from 5 m:
a raised safety-orange arrow and "FWD" on the lid, a lit amber nose, an "UP" arrow on the back. The rest is what such
a box has: hard-anodised housing with cooling fins along both sides, a lid held by a ring of cap screws, mounting feet
in bare conversion coat bolted down through washers, round bayonet connectors at the back with backshells and cable
pigtails that run down into the mounting face, a pressure vent and a name plate.

Both cores share one atlas (set Cores), so every run builds both and packs them together, then writes each into its
own out/<Name>.blend (bake.py brings in the other one). Sub-part Body, origin on the mounting face.

    blender --background --factory-startup --python-exit-code 1 --python cores.py -- --part CoreM
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import blockout  # noqa: E402
import geo  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402
from wheels import Slots  # noqa: E402

SURFACES = ['Housing', 'Fin', 'Foot', 'Arrow', 'Text', 'Lens', 'Bezel', 'Connector', 'Cable', 'Tie', 'Bolt', 'Plate',
            'Guard']

# Per size: everything else scales with the box. Lengths in metres.
LOOK = {
    'CoreS': dict(fins=3, lid_bolts=(4, 2), connectors=1, bolt_r=.0022, text=.016, plate=False, edge_r=.002),
    'CoreM': dict(fins=7, lid_bolts=(5, 3), connectors=3, bolt_r=.0034, text=.034, plate=True, edge_r=.003),
}


class Painter:
    """Builds into one Shape while giving each piece its material slot."""

    def __init__(self, shape, slots):
        self.s, self.slots = shape, slots
        self.done = set()                  # faces an inner scope already painted

    def __call__(self, slot):
        painter = self

        class Scope:
            def __enter__(self):
                self.f0 = len(painter.s.bm.faces)
                return painter.s

            def __exit__(self, *exc):
                painter.s.bm.faces.ensure_lookup_table()
                for i in range(self.f0, len(painter.s.bm.faces)):
                    if i not in painter.done:
                        painter.s.bm.faces[i].material_index = painter.slots.index[slot]
                        painter.done.add(i)
        return Scope()


def knurled(s, p0, p1, r, teeth=24, depth=.0006):
    """A coupling nut: a cylinder whose rim alternates between r and r - depth."""
    p0, p1 = V(*p0), V(*p1)
    u, w = geo.basis(p1 - p0)
    ring = []
    for i in range(teeth * 2):
        a = math.tau * i / (teeth * 2)
        rr = r if i % 2 == 0 else r - depth
        ring.append((u * math.cos(a) + w * math.sin(a)) * rr)
    s.rings([[p0 + q for q in ring], [p1 + q for q in ring]])


class Core:
    def __init__(self, name, p, slots):
        self.name, self.p = name, p
        self.x, self.y, self.z = p['size']
        self.k = LOOK[name]
        self.slots = slots

    def build(self):
        s = Shape()
        paint = Painter(s, self.slots)
        X, Y, Z = self.x, self.y / 2, self.z / 2
        k = self.k
        er = k['edge_r']
        t_foot = X * .06                          # foot plate thickness
        hy, hz = Y * .8, Z * .835                  # housing half width and length
        lid0, lid1 = X * .845, X * .915            # lid plate, X
        fin_out = Y * .975                         # fins stand out to here
        # Mounting feet: one flange under the housing and a strip along each side that reaches the full width.
        with paint('Foot') as s:
            s.rbox((0, -hy - .002, -Z * .935), (t_foot, hy + .002, Z * .935), er * .6, 1)
            for sg in (-1, 1):
                s.rbox((0, sg * hy if sg > 0 else -Y, -Z * .9), (t_foot * .8, Y if sg > 0 else -hy, Z * .9), er * .5, 1)
        with paint('Bolt') as s:
            n_feet = 3 if k['fins'] > 3 else 2
            for sg in (-1, 1):
                for i in range(n_feet):
                    zz = -Z * .75 + Z * 1.5 * i / (n_feet - 1)
                    s.bolt((t_foot * .8, sg * (hy + (Y - hy) * .5), zz), (1, 0, 0), k['bolt_r'] * 1.05, 'hex', 6)
        # Housing with a raised band where the lid seats.
        with paint('Housing') as s:
            s.rbox((t_foot * .5, -hy, -hz), (lid0, hy, hz), er, 2)
            s.rbox((lid0 - X * .05, -hy - .0015, -hz - .0015), (lid0 - X * .012, hy + .0015, hz + .0015), er * .5, 1)
        # Cooling fins along both sides, running fore and aft: they also read as the box's long axis.
        with paint('Fin') as s:
            nf = k['fins']
            x0, x1 = X * .17, X * .74
            t = max(.0022, X * .022)
            for sg in (-1, 1):
                for i in range(nf):
                    xc = x0 + (x1 - x0) * i / max(nf - 1, 1)
                    lo, hi = (hy - .001, fin_out) if sg > 0 else (-fin_out, -hy + .001)
                    s.rbox((xc - t / 2, lo, -hz * .9), (xc + t / 2, hi, hz * .9), t * .45, 1)
                # Root rail that ties the fins to the wall.
                lo, hi = (hy - .001, hy + Y * .05) if sg > 0 else (-hy - Y * .05, -hy + .001)
                s.rbox((x0 - t, lo, -hz * .93), (x1 + t, hi, hz * .93), er * .4, 1)
        # Lid with its gasket line and screws.
        with paint('Housing') as s:
            s.rbox((lid0 - .001, -hy + .003, -hz + .003), (lid1, hy - .003, hz - .003), er * .8, 2)
        with paint('Bolt') as s:
            nz, ny = k['lid_bolts']
            m = Y * .06
            pts = [(-hy + m + .003, -hz + m + .003 + (2 * hz - 2 * m - .006) * i / (nz - 1)) for i in range(nz)]
            pts += [(hy - m - .003, zz) for _, zz in pts]
            pts += [(-hy + m + .003 + (2 * hy - 2 * m - .006) * j / (ny - 1), sg * (hz - m - .003))
                    for j in range(1, ny - 1) for sg in (-1, 1)]
            for yy, zz in pts:
                s.bolt((lid1, yy, zz), (1, 0, 0), k['bolt_r'], 'socket', 8)
            if k['plate']:                         # pressure vent: hex body and cap
                s.cylinder((lid1, -hy * .55, -hz * .55), (lid1 + .004, -hy * .55, -hz * .55), .006, 6)
                s.cylinder((lid1 + .004, -hy * .55, -hz * .55), (lid1 + .0075, -hy * .55, -hz * .55), .0045, 10)
        # The arrow: raised and painted, from the back of the lid to its front edge, as high as the part goes.
        top = X
        with paint('Arrow') as s:
            a_w, s_w = hy * .62, hy * .22
            tip, neck = hz * .9, hz * .9 - hy * .62
            tail = -hz * .1 if k['plate'] else -hz * .05
            outline = [(tip, 0), (neck, a_w), (neck, s_w), (tail, s_w), (tail, -s_w), (neck, -s_w), (neck, -a_w)]
            outline = [(b, a) for a, b in outline]         # (part Y, part Z)
            _arrow(s, outline, lid1 - .0005, top)
        # FWD behind the arrow, reading from behind the rover; baseline along +Y (right), letters up +Z (forward).
        with paint('Text') as s:
            zt = tail - k['text'] * .85 - hz * .06
            s.text('FWD', (lid1 - .0004, 0, zt), (0, 1, 0), (0, 0, 1), k['text'], top - lid1 - .0024)
        if k['plate']:
            with paint('Plate') as s:
                s.rbox((lid1 - .0004, hy * .1, -hz * .93), (lid1 + .0012, hy * .85, -hz * .62), .001, 1)
            with paint('Text') as s:              # stamped lines of the plate, read as print from a step away
                for i, w in enumerate((.62, .45, .55)):
                    zz = -hz * (.705 + .055 * i)
                    s.rbox((lid1 + .0010, hy * .22, zz - .0015), (lid1 + .0016, hy * (.22 + .5 * w), zz + .0015), .0003, 1)
            with paint('Bolt') as s:
                for yy in (hy * .16, hy * .79):
                    for zz in (-hz * .89, -hz * .66):
                        s.bolt((lid1 + .0012, yy, zz), (1, 0, 0), .0016, 'rivet', 6)
        self.nose(paint, X, Y, Z, hy, hz, t_foot, lid0)
        self.back(paint, X, Y, Z, hy, hz, t_foot, lid0)
        return s

    def nose(self, paint, X, Y, Z, hy, hz, t_foot, lid0):
        """Lamp across the front face: dark bezel, amber lens, and a guard bar on two posts out to the front edge."""
        xm = (t_foot + lid0) / 2
        bh, bw = (lid0 - t_foot) * .3, hy * .78
        with paint('Bezel') as s:
            s.rbox((xm - bh, -bw, hz - .001), (xm + bh, bw, hz + Z * .05), min(bh, .004) * .6, 2)
        with paint('Bezel') as s:                 # smoked lens window; the LEDs behind it glow
            s.rbox((xm - bh * .68, -bw * .9, hz + Z * .03), (xm + bh * .68, bw * .9, hz + Z * .07), min(bh, .004) * .5, 2)
        with paint('Lens') as s:
            leds = 5 if Y < .1 else 7
            for i in range(leds):
                yy = -bw * .78 + bw * 1.56 * i / (leds - 1)
                s.bolt((xm, yy, hz + Z * .07), (0, 0, 1), min(bh * .4, bw * 1.56 / (leds - 1) * .36), 'button', 8)
        with paint('Guard') as s:
            r = max(.0022, Y * .028)
            zg = Z - r
            for sg in (-1, 1):
                s.cylinder((xm + bh * 1.35, sg * bw * 1.08, hz - .001), (xm + bh * 1.35, sg * bw * 1.08, zg), r * 1.1, 8)
                s.cylinder((xm - bh * 1.35, sg * bw * 1.08, hz - .001), (xm - bh * 1.35, sg * bw * 1.08, zg), r * 1.1, 8)
            for xx in (xm + bh * 1.35, xm - bh * 1.35):
                s.cylinder((xx, -bw * 1.08 - r, zg), (xx, bw * 1.08 + r, zg), r, 10)
        with paint('Bolt') as s:
            for sg in (-1, 1):
                for xx in (xm + bh * .75, xm - bh * .75):
                    s.bolt((xx, sg * bw * .95, hz + Z * .05), (0, 0, 1), .0016 if Y < .1 else .0022, 'socket', 8)

    def back(self, paint, X, Y, Z, hy, hz, t_foot, lid0):
        """Round bayonet connectors with backshells; each pigtail drops into the mounting face. An UP arrow between."""
        k = self.k
        n = k['connectors']
        r = Y * (.085 if n > 1 else .13)
        xc = t_foot + (lid0 - t_foot) * .58
        ys = [0.] if n == 1 else [-hy * .62 + hy * 1.24 * i / (n - 1) for i in range(n)]
        if n > 1:
            ys = [ys[0], ys[-1]]                  # the middle place takes the UP arrow; the third plug sits low
            low = [(t_foot + (lid0 - t_foot) * .22, 0.)]
        else:
            low = []
        back = -hz
        for i, (xx, yy) in enumerate([(xc, y_) for y_ in ys] + low):
            rr = r * (.8 if (xx, yy) in low else 1.)
            with paint('Connector') as s:
                s.rbox((xx - rr * 1.35, yy - rr * 1.35, back - Z * .02), (xx + rr * 1.35, yy + rr * 1.35, back + .001),
                       rr * .2, 1)                               # square flange
                s.cylinder((xx, yy, back - Z * .02), (xx, yy, back - Z * .05), rr * .95, 12)
                knurled(s, (xx, yy, back - Z * .04), (xx, yy, back - Z * .095), rr * 1.08, 18)
                s.cylinder((xx, yy, back - Z * .095), (xx, yy, back - Z * .12), rr * .9, 12, r1=rr * .7)
            with paint('Bolt') as s:
                for sy in (-1, 1):
                    for sx in (-1, 1):
                        s.bolt((xx + sx * rr * 1.05, yy + sy * rr * 1.05, back - Z * .02), (0, 0, -1), rr * .16, 'socket', 6)
            # The pigtail: out of the backshell, a loop down, into the mounting face beside the foot.
            cr = rr * .42
            zb = back - Z * .12
            end_y = yy + (rr * .6 if yy >= 0 else -rr * .6)
            ze = back - Z * .035
            path = geo.smooth_path([(xx, yy, zb + .002), (xx - X * .02, yy, -Z + cr + .002),
                                    (max(xx * .45, cr + t_foot), end_y, -Z + cr + .0025),
                                    (cr * 2 + .002, end_y, ze), (cr + .001, end_y, ze)], 4) + [V(.0003, end_y, ze)]
            with paint('Cable') as s:
                s.tube_path(path, cr, 8)
            with paint('Bezel') as s:             # rubber grommet where the cable goes through the foot
                s.cylinder((t_foot - .0005, end_y, ze), (t_foot + .0025, end_y, ze), cr * 1.6, 10)
            with paint('Tie') as s:
                for j in (len(path) // 3, 2 * len(path) // 3):
                    a, b = V(*path[j]), V(*path[j + 1])
                    d = (b - a).normalized()
                    s.cylinder(a - d * .0015, a + d * .0015, cr * 1.25, 8)
        # UP: an arrow pointing +X between the upper connectors, with the word under it.
        with paint('Arrow') as s:
            h = (lid0 - t_foot) * (.42 if n > 1 else .3)
            w = hy * (.16 if n > 1 else .2)
            x0 = t_foot + (lid0 - t_foot) * (.5 if n > 1 else .62)
            yy = 0. if n > 1 else hy * .62
            outline = [(x0 + h, 0), (x0 + h * .5, w), (x0 + h * .5, w * .4), (x0, w * .4), (x0, -w * .4),
                       (x0 + h * .5, -w * .4), (x0 + h * .5, -w)]
            loops = [[V(a, yy + b, back - dz) for a, b in outline] for dz in (-.0005, .0016)]
            s.rings(loops)
        with paint('Text') as s:
            txt_h = k['text'] * .38
            s.text('UP', (x0 - txt_h * 1.3, yy, back + .0003), (0, 1, 0), (1, 0, 0), txt_h, .0013)


def _arrow(s, outline, x0, x1):
    """A raised plate from x0 up to x1 in the shape of 'outline' ((part Y, part Z) pairs, counter-clockwise from above)."""
    loops = [[V(x, a, b) for a, b in outline] for x in (x0, x1)]
    s.rings(loops)


def pack(objects, angle=66, margin=.001, mount=True, shrink=.12, density=None, visible_face=None):
    """One atlas for all the objects, texels where they are seen: every face smart-projected, then islands that are
    buried inside another solid (a lid's seat, a fin's root) or lie on the mounting face shrunk before packing, so the
    seen faces get their texels."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, area_weight=0, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    for o in objects:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        tree = BVHTree.FromBMesh(bm)
        uv = bm.loops.layers.uv.active
        bm.faces.ensure_lookup_table()
        parent = list(range(len(bm.faces)))

        def root(i):
            while parent[i] != i:
                parent[i] = parent[parent[i]]
                i = parent[i]
            return i

        for e in bm.edges:
            if len(e.link_faces) != 2:
                continue
            f, g = e.link_faces
            same = all((l[uv].uv - m[uv].uv).length < 1e-6 for v in e.verts
                       for l in f.loops if l.vert == v for m in g.loops if m.vert == v)
            if same:
                parent[root(f.index)] = root(g.index)
        hidden = {}
        for f in bm.faces:
            c, nrm = f.calc_center_median(), f.normal
            hit = tree.ray_cast(c + nrm * 1e-5, nrm, .003)
            buried = hit[0] is not None and hit[1].dot(nrm) > 0          # we are inside another solid
            if visible_face is not None and visible_face(f):
                buried = False
            on_mount = mount and nrm.z < -.9 and c.z < .002
            r = root(f.index)
            a = f.calc_area()
            tot = hidden.setdefault(r, [0., 0.])
            tot[0] += a * (buried or on_mount)
            tot[1] += a
        islands = {}
        for f in bm.faces:
            islands.setdefault(root(f.index), []).append(f)
        n_small = 0
        for r, faces in islands.items():
            scale = max(density.get(o.material_slots[f.material_index].name, 1.) for f in faces) if density else 1.
            if hidden[r][0] > .8 * hidden[r][1]:
                scale = shrink
                n_small += 1
            if scale != 1.:
                pts = [l[uv].uv.copy() for f in faces for l in f.loops]
                cx, cy = sum(q.x for q in pts) / len(pts), sum(q.y for q in pts) / len(pts)
                for f in faces:
                    for l in f.loops:
                        l[uv].uv.x = cx + (l[uv].uv.x - cx) * scale
                        l[uv].uv.y = cy + (l[uv].uv.y - cy) * scale
        bm.to_mesh(o.data)
        bm.free()
        print('PACK', o.name, len(islands), 'islands,', n_small, 'unseen shrunk', flush=True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=margin, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')


def build_all(data):
    """Both cores, one atlas. Returns {name: [objects]}."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    slots = Slots('Cores', SURFACES)
    made = {}
    for name in ('CoreS', 'CoreM'):
        p = data['parts'][name]
        coll = geo.collection(name)
        bm = Core(name, p, slots).build().finish(smooth_angle=40, uv=None)
        obj = geo.to_object(spec.mesh_name(name, 'Body'), bm, p['subparts'][0]['pivot'], coll)
        slots.attach(obj)
        print('BUILT', obj.name, sum(len(f.vertices) - 2 for f in obj.data.polygons), 'tris', flush=True)
        made[name] = obj
    pack(list(made.values()))
    vm_mat = geo.material(spec.material_name('Cores'))
    for name in made:
        p = data['parts'][name]
        for sub, shape in blockout.shapes(p, 10, data['parts']).items():
            geo.to_object(spec.mesh_name(name, sub) + '_VM', shape.finish(), p['subparts'][0]['pivot'],
                          bpy.data.collections[name], vm_mat)
    return made


def save_each(names, family):
    """One out/<Name>.blend per part, cut from the whole family's file, so the shared atlas is laid out once."""
    spec.OUT.mkdir(exist_ok=True)
    whole = spec.OUT / f'{family}-all.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(whole), compress=True)
    for name in names:
        bpy.ops.wm.open_mainfile(filepath=str(whole))
        for other in names:
            if other != name:
                c = bpy.data.collections[other]
                for o in list(c.all_objects):
                    mesh = o.data
                    bpy.data.objects.remove(o)
                    bpy.data.meshes.remove(mesh)
                bpy.data.collections.remove(c)
        bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{name}.blend'), compress=True)
        print('SAVED', name, flush=True)
    whole.unlink()


def main():
    data = spec.load()
    made = build_all(data)
    save_each(list(made), 'Cores')


if __name__ == '__main__':
    main()
