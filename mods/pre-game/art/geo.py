"""Mesh kit for the rover parts: closed solids built in part space, stored in Blender space.

Part space is the contract (+X up, +Y outboard, +Z forward). Blender keeps +Z up, so a part point (x, y, z) is stored at
Blender (y, z, x): the model stands upright in Blender, and export.py turns it back with TO_PART. A Shape is built around
its sub-part's pivot: every point given in part space, stored relative to the pivot.

Every primitive is a closed shell (the game culls back faces and check.py refuses open edges); shells may overlap.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

TO_PART = Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
AXES = {'X': Vector((1, 0, 0)), 'Y': Vector((0, 1, 0)), 'Z': Vector((0, 0, 1))}


def P(p):
    """Part point to Blender point."""
    return Vector((p[1], p[2], p[0]))


def V(*a):
    return Vector(a)


def basis(d, hint=None):
    """Two unit vectors square to d (part space)."""
    d = Vector(d).normalized()
    a = Vector(hint) if hint is not None else (V(1, 0, 0) if abs(d.x) < .9 else V(0, 0, 1))
    u = a.cross(d)
    if u.length < 1e-9:
        u = V(0, 1, 0).cross(d)
    u.normalize()
    return u, d.cross(u)


class Shape:
    def __init__(self, pivot=(0, 0, 0)):
        self.bm = bmesh.new()
        self.pivot = Vector(pivot)

    def vert(self, p):
        return self.bm.verts.new(P(Vector(p) - self.pivot))

    def face(self, vs):
        return self.bm.faces.new(vs)

    # -- rings and bands ----------------------------------------------------------------------------------------------
    def rings(self, loops, close_u=True, cap0=True, cap1=True, close_v=False):
        """Faces between consecutive point loops (lists of part points of equal length). close_v joins the last loop to
        the first (a torus); otherwise the end loops are capped with n-gons."""
        vs = [[self.vert(p) for p in loop] for loop in loops]
        n = len(vs[0])
        pairs = list(zip(vs, vs[1:])) + ([(vs[-1], vs[0])] if close_v else [])
        for a, b in pairs:
            for i in range(n if close_u else n - 1):
                j = (i + 1) % n
                self.face((a[i], a[j], b[j], b[i]))
        if not close_v:
            if cap0:
                self.face(list(reversed(vs[0])))
            if cap1:
                self.face(vs[-1])
        return vs

    # -- primitives (part space) --------------------------------------------------------------------------------------
    def revolve(self, loop, centre, axis, n=32, phase=0.0, a0=None, a1=None, uv=None):
        """Closed solid of revolution of a closed 2D loop of (radius, along-axis) points, all radius > 0.
        With a0/a1 (radians) only that sector, capped at both ends. uv=(u0, u1, v0, v_scale) unrolls a full one into a
        strip of the atlas and pins it, so packing leaves it in place."""
        c, d = Vector(centre), AXES[axis] if isinstance(axis, str) else Vector(axis).normalized()
        u, w = basis(d)
        full = a0 is None
        steps = n if full else n + 1
        angles = [phase + math.tau * i / n for i in range(n)] if full else \
            [a0 + (a1 - a0) * i / n for i in range(steps)]
        loops = [[c + d * t + (u * math.cos(a) + w * math.sin(a)) * r for r, t in loop] for a in angles]
        if uv is None or not full:
            return self.rings(loops, close_u=True, close_v=full, cap0=not full, cap1=not full)
        # Unrolled: u runs with the angle, v along the profile in metres times v_scale, seams on both.
        u0, u1, v0, v_scale = uv
        layer = self.bm.loops.layers.uv.verify()
        vs = [[self.vert(p) for p in ring] for ring in loops]
        m = len(loop)
        cum = [0.]
        for k in range(m):
            a, b = loop[k], loop[(k + 1) % m]
            cum.append(cum[-1] + math.hypot(a[0] - b[0], a[1] - b[1]))
        for i in range(n):
            for k in range(m):
                corners = ((i, k), (i, k + 1), (i + 1, k + 1), (i + 1, k))
                f = self.face([vs[ii % n][kk % m] for ii, kk in corners])
                for lp, (ii, kk) in zip(f.loops, corners):
                    lp[layer].uv = (u0 + (u1 - u0) * ii / n, v0 + cum[kk] * v_scale)
                    lp[layer].pin_uv = True
        return vs

    def lathe(self, profile, centre, axis, n=32, phase=0.0):
        """Closed solid of revolution of an open profile (radius, along) whose ends lie on the axis (radius 0)."""
        c, d = Vector(centre), AXES[axis] if isinstance(axis, str) else Vector(axis).normalized()
        u, w = basis(d)
        inner = profile[1:-1]
        loops = [[c + d * t + (u * math.cos(phase + math.tau * i / n) + w * math.sin(phase + math.tau * i / n)) * r
                  for i in range(n)] for r, t in inner]
        vs = [[self.vert(p) for p in loop] for loop in loops]
        a, b = self.vert(c + d * profile[0][1]), self.vert(c + d * profile[-1][1])
        for i in range(n):
            j = (i + 1) % n
            self.face((vs[0][j], vs[0][i], a))
            self.face((vs[-1][i], vs[-1][j], b))
        for x, y in zip(vs, vs[1:]):
            for i in range(n):
                j = (i + 1) % n
                self.face((x[i], x[j], y[j], y[i]))

    def cylinder(self, p0, p1, r, n=24, r1=None, phase=0.0):
        p0, p1 = Vector(p0), Vector(p1)
        d = p1 - p0
        u, w = basis(d)
        loops = [[p + (u * math.cos(phase + math.tau * i / n) + w * math.sin(phase + math.tau * i / n)) * rr
                  for i in range(n)] for p, rr in ((p0, r), (p1, r if r1 is None else r1))]
        return self.rings(loops)

    def tube(self, p0, p1, r_out, r_in, n=24):
        """Hollow cylinder (closed annular solid)."""
        p0, p1 = Vector(p0), Vector(p1)
        L = (p1 - p0).length
        self.revolve([(r_in, 0), (r_out, 0), (r_out, L), (r_in, L)], p0, p1 - p0, n)

    def box(self, lo, hi):
        lo, hi = Vector(lo), Vector(hi)
        c, h = (lo + hi) / 2, (hi - lo) / 2
        self.obox(c, V(h.x, 0, 0), V(0, h.y, 0), V(0, 0, h.z))

    def obox(self, c, ex, ey, ez):
        """Box from centre and three half-axis vectors (right-handed)."""
        c, ex, ey, ez = Vector(c), Vector(ex), Vector(ey), Vector(ez)
        if ex.cross(ey).dot(ez) < 0:
            ez = -ez
        loops = [[c + s * ex - ey - ez, c + s * ex + ey - ez, c + s * ex + ey + ez, c + s * ex - ey + ez] for s in (-1, 1)]
        self.rings(loops)

    def beam(self, p0, p1, w, h, up=(1, 0, 0)):
        """Rectangular bar from p0 to p1, h along 'up' (as far as it is square to the bar), w across."""
        p0, p1 = Vector(p0), Vector(p1)
        d = (p1 - p0)
        side = d.cross(Vector(up))
        if side.length < 1e-9:
            side = d.cross(V(0, 0, 1) if abs(d.normalized().z) < .9 else V(0, 1, 0))
        side.normalize()
        upv = side.cross(d).normalized()
        self.obox((p0 + p1) / 2, d / 2, side * w / 2, upv * h / 2)

    def sweep(self, path, profile, up, cap=True, closed=False):
        """A 2D profile [(s, n)] carried along a path of part points; 's' runs along side = tangent x up, 'n' along up.
        'up' is one vector or one per path point. closed joins the path into a ring."""
        m = len(path)
        ups = up if isinstance(up, list) else [up] * m
        loops = []
        for i, p in enumerate(path):
            p = Vector(p)
            if closed:
                t = Vector(path[(i + 1) % m]) - Vector(path[i - 1])
            else:
                t = Vector(path[min(i + 1, m - 1)]) - Vector(path[max(i - 1, 0)])
            t.normalize()
            side = t.cross(Vector(ups[i])).normalized()
            nrm = side.cross(t).normalized()
            loops.append([p + side * s + nrm * q for s, q in profile])
        return self.rings(loops, close_v=closed, cap0=cap, cap1=cap)

    def coil(self, p0, p1, radius, wire, turns, n_around=8, per_turn=24):
        """Helical spring from p0 to p1 with flat ground ends (a closed swept tube)."""
        p0, p1 = Vector(p0), Vector(p1)
        d = p1 - p0
        u, w = basis(d)
        steps = int(turns * per_turn)
        path = [p0 + d * (i / steps) + (u * math.cos(math.tau * turns * i / steps) +
                                        w * math.sin(math.tau * turns * i / steps)) * radius for i in range(steps + 1)]
        prof = [(wire * math.cos(math.tau * k / n_around), wire * math.sin(math.tau * k / n_around)) for k in range(n_around)]
        ups = [(path[i] - (p0 + d * (i / steps))).normalized() for i in range(steps + 1)]
        self.sweep(path, prof, ups)

    def bolt_ring(self, centre, axis, radius, count, head_r, head_h, n=6, phase=0.0):
        """Hex bolt heads standing on a face, axis pointing out of it."""
        c, d = Vector(centre), Vector(axis).normalized()
        u, w = basis(d)
        for i in range(count):
            a = phase + math.tau * i / count
            p = c + (u * math.cos(a) + w * math.sin(a)) * radius
            self.cylinder(p - d * head_h * .3, p + d * head_h, head_r, n)

    # -- hard-surface kit (boxes, plates, tubes, fasteners, lettering) --------------------------------------------------
    def hull(self, points):
        """Closed convex solid around part points; coplanar triangles are merged, so flat sides stay single faces."""
        tmp = bmesh.new()
        for p in points:
            tmp.verts.new(Vector(p) - self.pivot)
        res = bmesh.ops.convex_hull(tmp, input=tmp.verts[:])
        bmesh.ops.delete(tmp, geom=[g for g in set(res['geom_interior'] + res['geom_unused'])
                                    if isinstance(g, bmesh.types.BMVert)], context='VERTS')
        bmesh.ops.dissolve_limit(tmp, angle_limit=.0005, verts=tmp.verts[:], edges=tmp.edges[:])
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces[:])
        self.merge(tmp)

    def merge(self, other, matrix=None):
        """Append another bmesh (part space relative to this pivot, or Blender space through 'matrix'), then free it."""
        bmesh.ops.transform(other, matrix=matrix if matrix is not None else TO_PART.inverted(), verts=other.verts[:])
        vmap = {v: self.bm.verts.new(v.co) for v in other.verts}
        for f in other.faces:
            self.bm.faces.new([vmap[v] for v in f.verts]).smooth = f.smooth
        other.free()

    def rbox(self, lo, hi, r=.0015, seg=2):
        """Box with rounded edges of radius r (seg steps per quarter round): the 0.5 to 2 mm edge every real part has."""
        lo, hi = Vector(lo), Vector(hi)
        pts = []
        for cx in (lo.x + r, hi.x - r):
            for cy in (lo.y + r, hi.y - r):
                for cz in (lo.z + r, hi.z - r):
                    sx, sy, sz = (1 if cx > (lo.x + hi.x) / 2 else -1), (1 if cy > (lo.y + hi.y) / 2 else -1), \
                        (1 if cz > (lo.z + hi.z) / 2 else -1)
                    for i in range(seg + 1):
                        a = math.pi / 2 * i / seg
                        for j in range(seg + 1):
                            b = math.pi / 2 * j / seg
                            pts.append((cx + sx * r * math.cos(a) * math.cos(b), cy + sy * r * math.cos(a) * math.sin(b),
                                        cz + sz * r * math.sin(a)))
        self.hull(pts)

    def prism(self, outline, origin, u, v, t0, t1):
        """A flat solid: a closed 2D outline (any shape, counter-clockwise) in the plane origin + a u + b v, from t0 to t1
        along u x v. Arrows, gussets, letters' backing plates."""
        o, u, v = Vector(origin), Vector(u).normalized(), Vector(v).normalized()
        n = u.cross(v)
        loops = [[o + u * a + v * b + n * t for a, b in outline] for t in (t0, t1)]
        return self.rings(loops)

    def tube_path(self, path, r, n=10, cap=True, closed=False):
        """Round tube or cable along a path of part points; the section is carried along without twist."""
        pts = [Vector(q) for q in path]
        m = len(pts)
        u = None
        loops = []
        for i in range(m):
            if closed:
                t = pts[(i + 1) % m] - pts[i - 1]
            else:
                t = pts[min(i + 1, m - 1)] - pts[max(i - 1, 0)]
            t.normalize()
            u = basis(t)[0] if u is None else (u - t * u.dot(t))
            if u.length < 1e-9:
                u = basis(t)[0]
            u.normalize()
            w = t.cross(u)
            loops.append([pts[i] + (u * math.cos(math.tau * k / n) + w * math.sin(math.tau * k / n)) * r for k in range(n)])
        return self.rings(loops, close_v=closed, cap0=cap and not closed, cap1=cap and not closed)

    def bolt(self, p, axis, head_r, kind='socket', n=10):
        """A fastener head standing on a face at p, axis out of the face: 'socket' (cap screw with its hex recess shown as
        a smaller top), 'hex', 'button' (dome) or 'rivet'."""
        p, d = Vector(p), Vector(axis).normalized()
        if kind == 'hex':
            self.cylinder(p - d * .0005, p + d * head_r * .7, head_r, 6)
            self.cylinder(p - d * .0005, p + d * head_r * .12, head_r * 1.12, n)          # washer
        elif kind == 'socket':
            self.cylinder(p - d * .0005, p + d * head_r * .9, head_r, n)
            self.cylinder(p + d * head_r * .9, p + d * head_r * 1.0, head_r * .55, 6)
        else:
            h = head_r * (.55 if kind == 'button' else .45)
            prof = [(0, -.0005)] + [(head_r * math.cos(a), h * math.sin(a))
                                    for a in (k * math.pi / 2 / 3 for k in range(3))] + [(0, h)]
            prof[1] = (head_r, -.0005)
            self.lathe(prof, p, d, n)

    def text(self, body, origin, u, v, height, depth, font=None):
        """Raised lettering: Blender's built-in font, one closed solid per glyph, baseline along u, letters up along v,
        height of a capital in metres, standing 'depth' out of the face along u x v. Returns the width."""
        cu = bpy.data.curves.new('_text', 'FONT')
        cu.body = body
        cu.size = height / .7                  # Bfont capitals stand about 0.7 of the size
        cu.extrude = depth / 2
        cu.fill_mode = 'BOTH'
        cu.resolution_u = 3
        if font:
            cu.font = font
        cu.align_x = 'CENTER'
        ob = bpy.data.objects.new('_text', cu)
        bpy.context.scene.collection.objects.link(ob)
        dg = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        tmp = bmesh.new()
        tmp.from_mesh(me)
        bmesh.ops.remove_doubles(tmp, verts=tmp.verts[:], dist=1e-6)
        lo = min(v_.co.x for v_ in tmp.verts)
        hi = max(v_.co.x for v_ in tmp.verts)
        o, u, v = Vector(origin) - self.pivot, Vector(u).normalized(), Vector(v).normalized()
        n = u.cross(v)
        # Text space (x along the line, y up, z out of the face, centred on z 0) to Blender space via part axes.
        m = Matrix.Identity(4)
        for i, axis in enumerate((u, v, n)):
            b = P(axis)
            m[0][i], m[1][i], m[2][i] = b.x, b.y, b.z
        c = P(o + n * depth / 2)
        m[0][3], m[1][3], m[2][3] = c.x, c.y, c.z
        self.merge(tmp, m)
        bpy.data.objects.remove(ob)
        bpy.data.curves.remove(cu)
        bpy.data.meshes.remove(me)
        return hi - lo

    # -- finishing ----------------------------------------------------------------------------------------------------
    def mirror_y(self):
        """Part Y to -Y (Blender X): the left-hand twin. Mirroring turns faces inside out, so they are reversed."""
        bmesh.ops.scale(self.bm, vec=(-1, 1, 1), verts=self.bm.verts[:])
        bmesh.ops.reverse_faces(self.bm, faces=self.bm.faces[:])

    def finish(self, smooth_angle=None, uv='box'):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        if smooth_angle is not None:
            smooth_by_angle(bm, smooth_angle)
        if uv == 'box' and not bm.loops.layers.uv:
            box_uv(bm)
        return bm


def smooth_by_angle(bm, degrees):
    limit = math.radians(degrees)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0) > limit)


def box_uv(bm, margin=.02):
    """Planar projection along each face's main axis, fitted into 0..1 (for flat block-out textures)."""
    uv = bm.loops.layers.uv.new('UVMap')
    lo = Vector([min(v.co[i] for v in bm.verts) for i in range(3)]) if bm.verts else Vector()
    hi = Vector([max(v.co[i] for v in bm.verts) for i in range(3)]) if bm.verts else Vector((1, 1, 1))
    size = max(max(hi - lo), 1e-6)
    for f in bm.faces:
        k = max(range(3), key=lambda i: abs(f.normal[i]))
        a, b = [(1, 2), (0, 2), (0, 1)][k]
        for loop in f.loops:
            co = (loop.vert.co - lo) / size
            loop[uv].uv = (margin + co[a] * (1 - 2 * margin), margin + co[b] * (1 - 2 * margin))


def tris(bm):
    return sum(len(f.verts) - 2 for f in bm.faces)


# -- scene helpers --------------------------------------------------------------------------------------------------------
def collection(name, parent=None):
    c = bpy.data.collections.get(name) or bpy.data.collections.new(name)
    if c.name not in (parent or bpy.context.scene.collection).children:
        (parent or bpy.context.scene.collection).children.link(c)
    return c


def material(name, colour=(.5, .5, .5), rough=.5, metal=0.):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF')
    if b:
        b.inputs['Base Color'].default_value = (*colour, 1)
        b.inputs['Roughness'].default_value = rough
        b.inputs['Metallic'].default_value = metal
    return m


def to_object(name, bm, pivot, coll, mat=None):
    """A mesh object with origin at the pivot (part space), mesh and object both named 'name'."""
    old = bpy.data.objects.get(name)
    if old:
        bpy.data.objects.remove(old)
    mesh = bpy.data.meshes.get(name)
    if mesh:
        bpy.data.meshes.remove(mesh)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    if mat:
        mesh.materials.append(mat)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = P(pivot)
    coll.objects.link(obj)
    return obj


def srgb_to_linear(hexcode):
    c = [int(hexcode[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c)


# -- pipes and shared atlases (motors, suspensions, mast) -----------------------------------------------------------------
def transport_frames(path, hint=None):
    """(u, w) square to the path at each point, carried along without twist, so swept tubes do not corkscrew."""
    pts = [Vector(p) for p in path]
    m = len(pts)
    tans = [(pts[min(i + 1, m - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(m)]
    u, _ = basis(tans[0], hint)
    out = []
    for t in tans:
        u = u - t * u.dot(t)
        if u.length < 1e-9:
            u, _ = basis(t)
        u.normalize()
        out.append((u.copy(), t.cross(u).normalized()))
    return out


def tube_path(s, path, r, n=12, r1=None, cap=True, phase=0.0):
    """Round bar of radius r (tapering to r1) along a path of part points; a closed solid."""
    m = len(path)
    loops = []
    for i, (p, (u, w)) in enumerate(zip(path, transport_frames(path))):
        rr = r if r1 is None else r + (r1 - r) * i / (m - 1)
        loops.append([Vector(p) + (u * math.cos(phase + math.tau * k / n) + w * math.sin(phase + math.tau * k / n)) * rr
                      for k in range(n)])
    return s.rings(loops, cap0=cap, cap1=cap)


def smooth_path(points, per=4):
    """Catmull-Rom through part points, 'per' samples per span: bends for cables and tubes."""
    P = [Vector(p) for p in points]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(per):
            t = k / per
            out.append(.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(P[-2])
    return out


def pack_uv(objects, angle=50, margin=.003):
    """One atlas for all the objects: every face smart-projected at one texel density, then packed together."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_mode(type='FACE')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, area_weight=0, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=margin, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')
