"""Sight lines from Mission Control, by rays: from the seated eye (1.0 m) of every console seat and theatre seat, and from
standing spots along the gallery, to the pad (its centre at 10 m and a rocket's middle at 30 m), to the launch
platform in the VAB (from the gallery: its deck is under the floor) and a rocket's middle on it (from the left half). Glass is seen through; everything else blocks. Prints each blocked ray and the objects in the way.

  blender --background --factory-startup --python admin_rays.py [-- --all]   (needs out/*.blend from the build)"""
import json
import math
import sys
from collections import Counter
from pathlib import Path

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import layout as lay  # noqa: E402
import preview  # noqa: E402
import admin_mc as MC  # noqa: E402
from admin_common import A, Z, TR, GA  # noqa: E402

EYE = 1.0


def seats():
    out = []
    for R, z, n, name in ((MC.R1, Z, 7, 'row1'), (MC.R2, Z + TR, 8, 'row2')):
        step = math.degrees(1.6 / R)
        for i in range(-n, n + 1):
            out.append((f'{name}[{i:+d}]', MC.at(R + .55, i * step, z + EYE)))
    for R, z, name in ((MC.T2 + 1.5, Z + 2 * TR, 'view1'), (MC.T3 + 1.5, Z + 2 * TR + MC.SUB, 'view2')):
        step = math.degrees(.64 / R)
        for side in (-1, 1):
            i = 0
            while abs(1.6 + i * step) <= 15.5:
                out.append((f'{name}[{side * (i + 1):+d}]', MC.at(R, side * (1.6 + i * step), z + EYE)))
                i += 1
    rg = (GA['inner'] + GA['outer']) / 2
    for az in range(int(GA['azimuth'][0]) + 2, 100, 6):
        out.append((f'gallery[{az}]', A.polar(rg, math.radians(az), Z + EYE)))
    return out


def main():
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    preview.load_site(scene)
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys, owner = [], [], []
    centre = Vector((*A.site(0, 0), 0))
    for ob in bpy.context.scene.objects:
        if ob.type != 'MESH':
            continue
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        mw = ob.matrix_world
        mats = [s.material.name if s.material else '' for s in ob.material_slots]
        me.calc_loop_triangles()
        base = len(verts)
        vs = [mw @ v.co for v in me.vertices]
        if not vs or min((v.xy - centre.xy).length for v in vs[::max(1, len(vs) // 64)]) > 420:
            ev.to_mesh_clear()
            continue
        verts.extend(vs)
        for t in me.loop_triangles:
            mname = mats[t.material_index] if t.material_index < len(mats) else ''
            if 'Glass' in mname:
                continue
            polys.append(tuple(base + i for i in t.vertices))
            owner.append(ob.name)
        ev.to_mesh_clear()
    bvh = BVHTree.FromPolygons(verts, polys, all_triangles=True)
    targets = {'pad': Vector((0, 0, 10.0)), 'rocket': Vector((0, 0, 30.0)), 'vab-platform': Vector((*lay.VAB.site(0, 0), lay.DECK + 2.0)),
               'vab-rocket': Vector((*lay.VAB.site(0, 0), lay.DECK + 20.0))}
    blockers = Counter()
    report = []
    for name, eye in seats():
        e = Vector(eye)
        for tname, t in targets.items():
            if tname == 'vab-platform' and not name.startswith('gallery'):
                continue                       # the platform's deck is 4.6 m under the floor: seen from the gallery
            if tname == 'vab-rocket' and not name.startswith(('gallery', 'row1[+', 'row2[+', 'view1[+', 'view2[+')):
                continue                       # the VAB lies to the left: from the left half of the room
            d = t - e
            L = d.length
            hit = bvh.ray_cast(e + d.normalized() * .05, d.normalized(), L - 1.0)
            if hit[0] is not None:
                ob = owner[hit[2]]
                ob = ob.split('.')[0]
                blockers[ob] += 1
                report.append((name, tname, ob, round((hit[0] - e).length, 1)))
    n = len(seats())
    print(f'RAYS {n} eyes; blocked {len(report)}', flush=True)
    for r in report:
        print('BLOCKED', *r, flush=True)
    for ob, c in blockers.most_common():
        print('BLOCKER', ob, c, flush=True)


main()
