"""The meshes of The Dish (mods/the-dish/assets/Meshes/TheDish.glb, our own mod and art), thinned for the ground station
of the launch complex, where they are seen from 37 m and farther: 205 000 triangles down to about 50 000.

Per mesh, by loose part (the glb keeps every bolt, member and panel as its own closed shell):
* parts smaller than `drop` metres across go (bolts, hinges, labels, small brackets);
* simple straight members (few triangles, long and thin) become **twisted tetrahedra**: two end edges at right angles
  across the member's two thicknesses, four triangles, closed, never thinner than the member seen from any side; this
  keeps every member of the lattice under the bowl for a fifth of the triangles;
* everything else is decimated (collapse, UVs carried along) to `ratio`.
UVs come from the original (members take the UV of the nearest original vertex), so The Dish's atlases fit.

Frames: the glb holds each mesh relative to its sub-part origin in KSA's part frame; `load()` returns them in The Dish's
own frame (dims.json: metres, z up, tower base centre at the origin, dish at zenith, elevation axis along x)."""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.kdtree import KDTree

import kit
import layout

GLB = layout.MOD.parent / 'the-dish' / 'assets' / 'Meshes' / 'TheDish.glb'
TRACK_Z, AXIS_Z = 10.95, 21.4
ORIGIN_Z = {'TheDish_Tower': 0.0, 'TheDish_Turret': TRACK_Z, 'TheDish_Hub': AXIS_Z, 'TheDish_Reflector': AXIS_Z,
            'TheDish_BackStructure': AXIS_Z, 'TheDish_FocusCabin': AXIS_Z}


def load():
    """{name: bmesh with UVs in The Dish's frame} for the six meshes (the picking meshes _VM are left out)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(GLB))
    out = {}
    for o in set(bpy.data.objects) - before:
        if o.type == 'MESH' and o.name in ORIGIN_Z:
            bm = bmesh.new()
            bm.from_mesh(o.data)
            z0 = ORIGIN_Z[o.name]
            for v in bm.verts:                       # imported Blender (x up, y, z) -> dims (z, -y, x + origin)
                x, y, z = v.co
                v.co = Vector((z, -y, x + z0))
            out[o.name] = bm                     # (z, -y, x) has determinant +1: windings stay
    for o in set(bpy.data.objects) - before:
        bpy.data.objects.remove(o)
    return out


def _parts(bm):
    bm.faces.ensure_lookup_table()
    seen, parts = set(), []
    for f in bm.faces:
        if f.index in seen:
            continue
        stack, fs = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop()
            fs.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen:
                        seen.add(h.index)
                        stack.append(h)
        parts.append(fs)
    return parts


def _copy(dst, faces, uv_src, uv_dst):
    vmap = {}
    for f in faces:
        vs = []
        for v in f.verts:
            if v not in vmap:
                vmap[v] = dst.verts.new(v.co)
            vs.append(vmap[v])
        try:
            nf = dst.faces.new(vs)
        except ValueError:
            continue
        nf.smooth = f.smooth
        for a, b in zip(f.loops, nf.loops):
            b[uv_dst].uv = a[uv_src].uv


def _tetra(dst, verts, uvs, uv_dst):
    """A twisted tetrahedron along the principal axis of a member's points; False if the member is not a stick."""
    p = np.array([tuple(v) for v in verts])
    c = p.mean(0)
    w, vec = np.linalg.eigh(np.cov((p - c).T) + np.eye(3) * 1e-12)
    a, b, d = vec[:, 2], vec[:, 1], vec[:, 0]
    ta, tb, td = (p - c) @ a, (p - c) @ b, (p - c) @ d
    ln, wb, wd = ta.max() - ta.min(), tb.max() - tb.min(), td.max() - td.min()
    if ln < 1.0 or ln < 3 * max(wb, wd):
        return False
    wb, wd = max(wb, .06) * 1.4, max(wd, .06) * 1.4
    mid_b, mid_d = (tb.max() + tb.min()) / 2, (td.max() + td.min()) / 2
    base = c + b * mid_b + d * mid_d
    e0, e1 = base + a * ta.min(), base + a * ta.max()
    pts = [e0 + b * wb / 2, e0 - b * wb / 2, e1 + d * wd / 2, e1 - d * wd / 2]
    kd = KDTree(len(verts))
    for i, v in enumerate(verts):
        kd.insert(v, i)
    kd.balance()
    q = [Vector(x) for x in pts]
    tris = ((0, 1, 2), (0, 3, 1), (0, 2, 3), (1, 3, 2))
    if (q[1] - q[0]).cross(q[2] - q[0]).dot(q[3] - q[0]) > 0:      # outward faces: the fourth point behind the first face
        tris = tuple((t[0], t[2], t[1]) for t in tris)
    vs = [dst.verts.new(x) for x in q]
    for tri in tris:
        f = dst.faces.new([vs[i] for i in tri])
        f.smooth = False
        for lp, i in zip(f.loops, tri):
            lp[uv_dst].uv = uvs[kd.find(Vector(pts[i]))[1]]
    return True


def thin(bm, drop=.3, ratio=.3, member_tris=24):
    """A new bmesh: small parts dropped, sticks as tetrahedra, the rest decimated to `ratio`. Returns (bmesh, stats)."""
    uv_src = bm.loops.layers.uv.active
    keep, sticks = bmesh.new(), bmesh.new()
    uk, us = keep.loops.layers.uv.new('UVMap'), sticks.loops.layers.uv.new('UVMap')
    stats = dict(dropped=0, sticks=0, kept=0)
    for fs in _parts(bm):
        vs = list({v for f in fs for v in f.verts})
        lo = Vector((min(v.co.x for v in vs), min(v.co.y for v in vs), min(v.co.z for v in vs)))
        hi = Vector((max(v.co.x for v in vs), max(v.co.y for v in vs), max(v.co.z for v in vs)))
        if (hi - lo).length < drop:
            stats['dropped'] += sum(len(f.verts) - 2 for f in fs)
            continue
        if 4 < sum(len(f.verts) - 2 for f in fs) <= member_tris:     # (a single quad is cheaper as it is)
            uvs = {}
            for f in fs:
                for lp in f.loops:
                    uvs[lp.vert] = tuple(lp[uv_src].uv)
            if _tetra(sticks, [v.co.copy() for v in vs], [uvs[v] for v in vs], us):
                stats['sticks'] += 1
                continue
        _copy(keep, fs, uv_src, uk)
        stats['kept'] += sum(len(f.verts) - 2 for f in fs)
    if ratio < 1 and keep.faces:
        keep = _decimate(keep, ratio)
    out = bmesh.new()
    uo = out.loops.layers.uv.new('UVMap')
    for src in (keep, sticks):
        u = src.loops.layers.uv.active
        _copy(out, list(src.faces), u, uo)
        src.free()
    return out, stats


def _decimate(bm, ratio):
    me = bpy.data.meshes.new('_thin')
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new('_thin', me)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new('d', 'DECIMATE')
    mod.decimate_type = 'COLLAPSE'
    mod.ratio = ratio
    mod.use_collapse_triangulate = True
    dg = bpy.context.evaluated_depsgraph_get()
    res = bmesh.new()
    res.from_mesh(ob.evaluated_get(dg).to_mesh())
    ob.evaluated_get(dg).to_mesh_clear()
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    return res


def into(s, bm, offset):
    """Append a thinned bmesh to kit shape s, moved by offset (site metres), with its UVs (kit keeps an atlas piece's own)."""
    uv_dst = s.bm.loops.layers.uv.verify()
    keep = s.bm.faces.layers.int.get(kit.KEEP) or s.bm.faces.layers.int.new(kit.KEEP)   # source windings are right
    uv_src = bm.loops.layers.uv.active
    off = Vector(offset)
    vmap = {}
    for f in bm.faces:
        vs = []
        for v in f.verts:
            if v not in vmap:
                vmap[v] = s.bm.verts.new(v.co + off - s.pivot)
            vs.append(vmap[v])
        try:
            nf = s.bm.faces.new(vs)
        except ValueError:
            continue
        nf.smooth = f.smooth
        nf[keep] = 1
        for a, b in zip(f.loops, nf.loops):
            b[uv_dst].uv = a[uv_src].uv
    return sum(len(f.verts) - 2 for f in bm.faces)


def angle(deg):
    return math.radians(deg)
