"""Write the game render, picking and collision meshes with the OutOfOptions_Rover_ namespace defined in spec.py.

Each mesh keeps its sub-part's pivot as origin and is turned into part space (+X up, +Y outboard, +Z forward) with
geo.TO_PART; glTF's own Y-up turn is switched off, so the file holds part coordinates as they are.

    blender --background --factory-startup --python-exit-code 1 out/<file>.blend --python export.py -- [--parts A,B]
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import geo  # noqa: E402
import spec  # noqa: E402


def hull_points(h):
    if 'box' in h:
        lo, hi = h['box']['min'], h['box']['max']
        return [Vector((x, y, z)) for x in (lo[0], hi[0]) for y in (lo[1], hi[1]) for z in (lo[2], hi[2])]
    c = h['cylinder']
    k = 'XYZ'.index(c['axis'])
    pts = []
    for t in (c['from'], c['to']):
        for i in range(12):
            a = math.tau * i / 12
            p = [0., 0., 0.]
            p[k] = t
            p[(k + 1) % 3], p[(k + 2) % 3] = c['radius'] * math.cos(a), c['radius'] * math.sin(a)
            pts.append(Vector(p))
    return pts


def hull_mesh(name, points, coll):
    """Convex hull of part-space points (relative to the hull's sub-part pivot), stored in part space."""
    bm = bmesh.new()
    for p in points:
        bm.verts.new(p)
    res = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.delete(bm, geom=[g for g in set(res['geom_interior'] + res['geom_unused']) if isinstance(g, bmesh.types.BMVert)],
                     context='VERTS')
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.loops.layers.uv.new('UVMap')
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    coll.objects.link(obj)
    return obj


def game_mesh(source, coll):
    """The authored object, evaluated, in part space, with no material slots: the game draws a mesh's first primitive only."""
    mesh = bpy.data.meshes.new_from_object(source.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    name = source.name
    source.name = source.data.name = f'source_{name}'
    mesh.name = name
    mesh.materials.clear()
    if len(mesh.polygons):
        mesh.polygons.foreach_set('material_index', [0] * len(mesh.polygons))
    mesh.transform(geo.TO_PART)
    obj = bpy.data.objects.new(name, mesh)
    coll.objects.link(obj)
    return obj


def write(objects, path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', use_selection=True, export_yup=False,
                              export_animations=False, export_skins=False, export_morph=False, export_tangents=False,
                              export_materials='NONE', export_apply=True)
    print('EXPORT', path.name, path.stat().st_size // 1024, 'KB', flush=True)


def export_part(name, p, coll):
    if p.get('modular'):
        raise ValueError(f'{name} uses the shared collection exporter in make.ps1')
    objects = []
    for s in p['subparts']:
        for suffix in ('', '_VM'):
            src = bpy.data.objects.get(spec.mesh_name(name, s['name']) + suffix)
            assert src is not None, f'{name}: no object {spec.mesh_name(name, s["name"]) + suffix}'
            objects.append(game_mesh(src, coll))
    write(objects, spec.MESHES / spec.mesh_file(name))
    hulls = [hull_mesh(spec.hull_name(name, i), hull_points(h), coll) for i, h in enumerate(p['hulls'])]
    write(hulls, spec.MESHES / spec.mesh_file(name, collision=True))


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    only = set(argv[argv.index('--parts') + 1].split(',')) if '--parts' in argv else None
    data = spec.load()
    spec.MESHES.mkdir(parents=True, exist_ok=True)
    coll = bpy.data.collections.new('Export')
    bpy.context.scene.collection.children.link(coll)
    present = {c.name for c in bpy.data.collections}
    for name, p in data['parts'].items():
        if name in present and (only is None or name in only):
            export_part(name, p, coll)


main()
