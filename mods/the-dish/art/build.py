"""Rebuild The Dish (Parkes 64 m telescope) from scratch into art/out/the-dish.blend and write art/dims.json.

    blender --background --factory-startup --python-exit-code 1 --python mods/the-dish/art/build.py [-- only,names]
"""
import importlib
import json
import math
import sys
import time
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import materials  # noqa: E402
import params as P  # noqa: E402

MODULES = ['tower', 'turret', 'hub', 'reflector', 'backstructure', 'cabin']
PARENT = {'TheDish_Tower': None, 'TheDish_Turret': 'TheDish_AzimuthAxis', 'TheDish_Hub': 'TheDish_ElevationAxis',
          'TheDish_Reflector': 'TheDish_ElevationAxis', 'TheDish_BackStructure': 'TheDish_ElevationAxis',
          'TheDish_FocusCabin': 'TheDish_ElevationAxis'}


def material(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    hexs, rough, metal = materials.MATERIALS.get(name, ('FF00FF', .5, 0))
    if name not in materials.MATERIALS:
        print('WARNING: no colour for material', name)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = materials.rgb(hexs)
    bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    m.diffuse_color = materials.rgb(hexs)
    m.use_backface_culling = True
    return m


def to_object(b, parent):
    b.resolve_uvs()
    verts = b.all_verts() - b.origin
    mesh = bpy.data.meshes.new(b.name)
    mesh.from_pydata(verts.tolist(), [], b.faces, shade_flat=False)
    uvl = mesh.uv_layers.new(name='UVMap')
    flat = np.array([c for f in b.fuv for t in f for c in t], dtype=np.float32)
    assert len(flat) == 2 * len(mesh.loops), (b.name, len(flat), len(mesh.loops))
    uvl.data.foreach_set('uv', flat)
    for name in b.mats:
        mesh.materials.append(material(name))
    mesh.polygons.foreach_set('material_index', np.array(b.fmat, dtype=np.int32))
    mesh.polygons.foreach_set('use_smooth', np.array(b.fsmooth, dtype=bool))
    mesh.update()
    ob = bpy.data.objects.new(b.name, mesh)
    bpy.context.scene.collection.objects.link(ob)
    if parent:
        ob.parent = parent
        ob.location = b.origin - np.array(parent.matrix_world.translation)
    else:
        ob.location = b.origin
    return ob


def stats(b):
    v = b.all_verts()
    areas = 0
    degenerate = 0
    for f in b.faces:
        p = v[f]
        n = np.zeros(3)
        for i in range(1, len(f) - 1):
            n += np.cross(p[i] - p[0], p[i + 1] - p[0])
        if np.linalg.norm(n) < 1e-10:
            degenerate += 1
    uv = np.array([t for f in b.fuv for t in f])
    return {'triangles': b.tris, 'vertices': int(len(v)), 'degenerateFaces': degenerate,
            'boundsMin': [round(float(x), 3) for x in v.min(0)], 'boundsMax': [round(float(x), 3) for x in v.max(0)],
            'uvMin': [round(float(x), 4) for x in uv.min(0)], 'uvMax': [round(float(x), 4) for x in uv.max(0)],
            'uvMetresToUnit': None if b.uv_scale is None else round(b.uv_scale, 5),
            'materials': list(b.mats)}


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    t0 = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    az = bpy.data.objects.new('TheDish_AzimuthAxis', None)
    az.empty_display_size = 3
    az.location = (0, 0, P.TRACK_Z)
    scene.collection.objects.link(az)
    el = bpy.data.objects.new('TheDish_ElevationAxis', None)
    el.empty_display_size = 3
    el.parent = az
    el.location = (0, 0, P.AXIS_Z - P.TRACK_Z)
    scene.collection.objects.link(el)
    bpy.context.view_layer.update()
    meshes = {}
    builders = []
    for name in MODULES:
        t = time.time()
        mod = importlib.import_module(name)
        res = mod.build()
        for b in (res if isinstance(res, (list, tuple)) else [res]):
            builders.append(b)
        print(f'BUILT {name} {time.time() - t:.1f}s')
    for b in builders:
        parent = bpy.data.objects.get(PARENT[b.name]) if PARENT[b.name] else None
        to_object(b, parent)
        meshes[b.name] = stats(b)
        s = meshes[b.name]
        print(f"  {b.name:24s} tris {s['triangles']:7d}  degenerate {s['degenerateFaces']}  uv {s['uvMin']}..{s['uvMax']}"
              f"  scale {s['uvMetresToUnit']}")
    total = sum(m['triangles'] for m in meshes.values())
    print('TOTAL triangles', total)
    dims = {
        'units': 'metres, +Z up, tower base centre at origin, dish at zenith',
        'trackHeight': P.TRACK_Z, 'elevationAxisHeight': P.AXIS_Z,
        'azimuthAxis': {'object': 'TheDish_AzimuthAxis', 'position': [0, 0, P.TRACK_Z], 'axis': [0, 0, 1]},
        'elevationAxis': {'object': 'TheDish_ElevationAxis', 'position': [0, 0, P.AXIS_Z], 'axis': [1, 0, 0],
                          'note': 'positive rotation tips the dish toward -Y; zenith angle 0..60 deg'},
        'key': {'dishDiameter': 2 * P.R_DISH, 'focalLength': P.F, 'dishDepth': round(P.R_DISH ** 2 / (4 * P.F), 3),
                'vertexHeight': P.VERTEX_Z, 'solidSurfaceRadius': P.R_SOLID, 'panelZoneRadii': [P.R_PLATE, P.R_2003, P.R_SOLID],
                'towerHeight': P.TOWER_H, 'azimuthTrackRadius': P.TRACK_R, 'hubRadius': P.HUB_R,
                'elevationRackRadius': P.RACK_R, 'tripodFootRadius': P.FOOT_R,
                'tripodLegAnglesDeg': [round(math.degrees(a), 1) for a in P.LEG_AZ],
                'focusHeight': P.VERTEX_Z + P.F, 'cabinTop': P.CABIN_Z1, 'derrickTip': P.DERRICK_TIP,
                'ribs': P.N_RIBS, 'reflectorUvSpan': 54.8},
        'extentsRelativeToElevationAxis': {**importlib.import_module('hub').extents(),
                                            **importlib.import_module('cabin').extents()},
        'totalTriangles': total,
        'meshes': meshes,
    }
    (HERE / 'dims.json').write_text(json.dumps(dims, indent=1))
    out = HERE / 'out' / 'the-dish.blend'
    out.parent.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(out), check_existing=False)
    print(f'SAVED {out} in {time.time() - t0:.1f}s')


main()
