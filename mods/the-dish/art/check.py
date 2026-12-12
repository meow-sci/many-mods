"""Sweep the elevation axis 0..60 deg and report moving geometry that enters turret/tower volumes or the ground.

    blender --background --factory-startup art/out/the-dish.blend --python art/check.py
"""
import math
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import params as P  # noqa: E402
import turret  # noqa: E402


def planes(corners):
    """Half-spaces of the convex hull of 8 corners (two quads): returns (normals, offsets) with n.x <= d inside."""
    import bmesh
    bm = bmesh.new()
    vs = [bm.verts.new(c) for c in corners]
    res = bmesh.ops.convex_hull(bm, input=vs)
    bm.normal_update()
    cen = np.mean(np.array(corners), axis=0)
    ns, ds = [], []
    for f in bm.faces:
        n = np.array(f.normal)
        p = np.array(f.verts[0].co)
        if np.dot(n, cen - p) > 0:
            n = -n
        ns.append(n)
        ds.append(np.dot(n, p))
    bm.free()
    return np.array(ns), np.array(ds)


def main():
    vols = {k: planes(v) for k, v in turret.collision_volumes().items()}
    # tower: cylinder r 7.2 up to the ledge, central column r 1.0 up to 20.45 (inside the turret's central tower)
    moving = {}
    for name in ('TheDish_Hub', 'TheDish_Reflector', 'TheDish_BackStructure', 'TheDish_FocusCabin'):
        ob = bpy.data.objects[name]
        v = np.empty(len(ob.data.vertices) * 3)
        ob.data.vertices.foreach_get('co', v)
        moving[name] = v.reshape(-1, 3)          # relative to the elevation axis
    worst = {}
    for deg in range(0, 61, 2):
        t = math.radians(deg)
        c, s = math.cos(t), math.sin(t)
        R = np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
        for name, v in moving.items():
            w = v @ R.T + np.array([0, 0, P.AXIS_Z])
            zmin = w[:, 2].min()
            key = (name, 'ground')
            if key not in worst or zmin < worst[key][0]:
                worst[key] = (zmin, deg)
            r = np.hypot(w[:, 0], w[:, 1])
            intower = (r < 7.2) & (w[:, 2] < P.TOWER_H)
            if intower.any():
                worst[(name, 'towerBody')] = (int(intower.sum()), deg)
            for vn, (ns, ds) in vols.items():
                depth = (w @ ns.T - ds).max(axis=1)       # < 0 inside
                inside = depth < -0.02
                if inside.any():
                    key = (name, vn)
                    d = float(depth.min())
                    if key not in worst or d < worst[key][0]:
                        worst[key] = (d, deg, int(inside.sum()))
    for k in sorted(worst):
        print('CHECK', k, worst[k])


main()


def swept_counterweight():
    """Static geometry (turret, tower) against the volume the counterweight sweeps over 0..60 deg."""
    import hub
    A0, A1, AC = math.degrees(hub.A0), math.degrees(hub.A1), math.degrees(hub.A_CLOSED)
    for name in ('TheDish_Turret', 'TheDish_Tower'):
        ob = bpy.data.objects[name]
        v = np.empty(len(ob.data.vertices) * 3)
        ob.data.vertices.foreach_get('co', v)
        w = v.reshape(-1, 3) + np.array(ob.matrix_world.translation)
        x = np.abs(w[:, 0])
        y, z = w[:, 1], w[:, 2] - P.AXIS_Z
        R = np.hypot(y, z)
        ang = np.degrees(np.arctan2(y, -z))
        m = 0.03
        cheeks = (x > hub.X_SLOT + m) & (x < hub.X_OUT - m) & (R > hub.R_IN) & (R < hub.R_CW + 0.11 - m) & (ang > A0) & (ang < A1 + 60)
        block = (x < hub.X_SLOT) & (R > 3.6 + m) & (R < hub.R_CW - m) & (ang > AC) & (ang < A1 + 60)
        strips = (x > hub.X_SLOT - 0.24 + m) & (x < hub.X_SLOT) & (R > hub.R_CW - 0.6 + m) & (R < hub.R_CW - m) & (ang > A0) & (ang < AC + 60)
        for label, mask in (('cheeks', cheeks), ('block', block), ('strips', strips)):
            if mask.any():
                p = w[mask]
                print('CHECK swept', name, label, int(mask.sum()), 'bounds', p.min(0).round(2).tolist(), p.max(0).round(2).tolist())
            else:
                print('CHECK swept', name, label, 'clear')


swept_counterweight()


def winding():
    """Signed volume of every closed shell (after welding): negative means the shell is inside out."""
    import bmesh
    for ob in bpy.data.objects:
        if ob.type != 'MESH':
            continue
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bm.faces.ensure_lookup_table()
        seen = set()
        closed = inverted = open_parts = 0
        closed_faces = open_faces = 0
        bad = []
        suspects = []
        for f in bm.faces:
            if f.index in seen:
                continue
            stack, part = [f], []
            seen.add(f.index)
            while stack:
                g = stack.pop()
                part.append(g)
                for e in g.edges:
                    for h in e.link_faces:
                        if h.index not in seen:
                            seen.add(h.index)
                            stack.append(h)
            if all(len(e.link_faces) == 2 for g in part for e in g.edges):
                vol = 0.0
                for g in part:
                    vs = [v.co for v in g.verts]
                    for k in range(1, len(vs) - 1):
                        vol += vs[0].dot(vs[k].cross(vs[k + 1])) / 6.0
                closed += 1
                closed_faces += len(part)
                if vol < -1e-9:
                    inverted += 1
                    c = part[0].calc_center_median()
                    bad.append((round(c.x, 2), round(c.y, 2), round(c.z, 2), round(vol, 5), len(part)))
            else:
                open_parts += 1
                open_faces += len(part)
                # heuristic for open parts (uncapped tubes, plates with a hidden side left out): faces should look
                # away from the part's centroid
                from mathutils import Vector
                cen = Vector((0, 0, 0))
                area = 0.0
                for g in part:
                    a = g.calc_area()
                    cen += g.calc_center_median() * a
                    area += a
                cen /= max(area, 1e-12)
                score = sum(g.calc_area() * g.normal.dot(g.calc_center_median() - cen) for g in part)
                if score < -1e-6 and len(part) > 1:
                    mat = ob.data.materials[part[0].material_index].name
                    suspects.append((len(part), mat, round(cen.x, 2), round(cen.y, 2), round(cen.z, 2), round(score, 3)))
        print('CHECK winding', ob.name, 'closed shells', closed, 'inverted', inverted, 'faces in closed', closed_faces,
              'faces in open parts', open_faces, bad[:8])
        for q in sorted(suspects, key=lambda q: q[-1])[:14]:
            print('CHECK   open-part suspect', ob.name, q)
        print('CHECK   open-part suspects total', ob.name, len(suspects))
        bm.free()


winding()
