"""Write The Dish's game meshes from out/the-dish.blend: assets/Meshes/TheDish.glb (six render meshes and their
low-poly _VM picking meshes) and TheDish_Collision.glb (closed convex _ColMesh_ hulls), in KSA part space.

Part space: X = authored Z (up the stack), Y = authored X (the elevation axis), Z = authored Y. Each mesh keeps the
origin of its object, so the XML positions the sub-parts at the track height and the elevation axis (dims.json).

    blender --background --factory-startup --python-exit-code 1 out/the-dish.blend --python export.py
"""
import json
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

ART = Path(__file__).resolve().parent
MESHES = ART.parent / 'assets' / 'Meshes'
TO_PART = Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
PARTS = ['Tower', 'Turret', 'Hub', 'Reflector', 'BackStructure', 'FocusCabin']
F = 26.24                        # focal length
VERTEX = 6.0                     # reflector vertex above the elevation axis


def surface(r):
    return VERTEX + r * r / (4 * F)


def ring(r, z, n, phase=0.):
    return [Vector((r * math.cos(phase + math.tau * i / n), r * math.sin(phase + math.tau * i / n), z)) for i in range(n)]


def hull(points):
    bm = bmesh.new()
    for p in points:
        bm.verts.new(p)
    result = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.delete(bm, geom=[g for g in set(result['geom_interior'] + result['geom_unused']) if isinstance(g, bmesh.types.BMVert)],
                     context='VERTS')
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def lathe(profile, n):
    """Closed solid of revolution from (r, z) points."""
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in ring(max(r, .001), z, n)] for r, z in profile]
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    return bm


def join(bms):
    out = bpy.data.meshes.new('joined')
    total = bmesh.new()
    for bm in bms:
        bm.to_mesh(out)
        total.from_mesh(out)
        bm.free()
    bpy.data.meshes.remove(out)
    return total


def sector(r0, r1, below0, below1, i, n, lift=.05):
    """Points of one wedge of the dish between two radii, from just above the surface down to the given depths."""
    points = []
    for k in (0, .5, 1):
        a = math.tau * (i + k) / n
        for r, below in ((r0, below0), ((r0 + r1) / 2, None), (r1, below1)):
            d = Vector((math.cos(a), math.sin(a), 0))
            top = surface(r) + lift if below is not None else surface(r)
            points.append(d * r + Vector((0, 0, top)))
            if below is not None:
                points.append(d * r + Vector((0, 0, below)))
    return points


def leg(angle, w=.8):
    """One tripod leg: shoe on the dish at r 23 m up to the cabin wall."""
    d = Vector((math.cos(angle), math.sin(angle), 0))
    s = Vector((-d.y, d.x, 0)) * w
    foot, head = d * 23 + Vector((0, 0, surface(23))), d * 2.9 + Vector((0, 0, VERTEX + 27.2))
    out = d * .9 + Vector((0, 0, .6))
    return [foot + s * .4, foot - s * .4] + [head + s + out, head - s + out, head + s - out, head - s - out]


def cabin():
    return ring(2.95, VERTEX + 24.2, 6, math.radians(30)) + ring(2.95, VERTEX + 29.0, 6, math.radians(30))


def legs():
    """Tripod directions, read from the model so the hulls follow it."""
    dims = json.loads((ART / 'dims.json').read_text())
    return [math.radians(a) for a in dims.get('tripodLegAnglesDeg', (270, 30, 150))]


def collision(dims):
    track, axis = dims['trackHeight'], dims['elevationAxisHeight']
    down = track - axis                                # the ring track, seen from the elevation axis
    hulls = {'Tower': [ring(6.65, 0, 20) + ring(6.15, 8.9, 20), ring(6.15, 8.9, 20) + ring(7.1, track - .1, 20)],
             'Turret': [ring(6.5, .2, 12) + ring(6.5, 2.4, 12),
                        *([Vector((s * x, y, z)) for x, y, z in
                           ((2.5, -5.4, 2.4), (6.0, -5.4, 2.4), (2.5, 4.4, 2.4), (6.0, 4.4, 2.4),
                            (2.5, -.9, .9 - down), (4.3, -.9, .9 - down), (2.5, .9, .9 - down), (4.3, .9, .9 - down))]
                          for s in (-1, 1))],
             'Hub': [ring(3.45, VERTEX - .3, 14) + ring(3.45, -.8, 14),
                     [Vector((x, y, z)) for x in (-2.3, 2.3) for y, z in ((-3.2, -.8), (3.2, -.8), (-5.9, -5.2), (5.9, -5.2), (-5.2, -7.6), (5.2, -7.6))]],
             'Reflector': [], 'BackStructure': [],
             'FocusCabin': [cabin(), *(leg(a) for a in legs())]}
    n = 12
    for i in range(n):
        hulls['Reflector'].append(sector(1, 16, surface(1) - .25, surface(16) - .35, i, n))
        hulls['Reflector'].append(sector(16, 32, surface(16) - .35, surface(32) - .4, i, n))
        hulls['BackStructure'].append(sector(3.5, 13.2, VERTEX - 5.9, VERTEX - 3.9, i, n, -.4))
        hulls['BackStructure'].append(sector(13.2, 29.3, VERTEX - 3.9, VERTEX + 6, i, n, -.4))
    return hulls


def picking(dims):
    c = collision(dims)
    dish = lathe([(0, surface(0) - .1), (12, surface(12) - .1), (23, surface(23) - .1), (32, surface(32) - .1), (32, surface(32)),
                  (23, surface(23)), (12, surface(12)), (0, surface(0))], 30)
    back = lathe([(3.4, VERTEX - 6), (13.2, VERTEX - 3.9), (25, VERTEX + 2.5), (32, VERTEX + 9.4), (23, surface(23) - .4),
                  (12, surface(12) - .4), (3.4, surface(3.4) - .4)], 30)
    vm = {name: join([hull(p) for p in c[name]]) for name in ('Tower', 'Turret', 'Hub', 'FocusCabin')}
    vm['Reflector'], vm['BackStructure'] = dish, back
    return vm


def add(name, bm, collection):
    mesh = bpy.data.meshes.new(name)
    if not bm.loops.layers.uv:
        bm.loops.layers.uv.new('UVMap')
    bm.to_mesh(mesh)
    bm.free()
    mesh.transform(TO_PART)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


def render_mesh(name, collection):
    """The authored object, evaluated, in part space, with ONE material: the game draws only a mesh's first primitive."""
    source = bpy.data.objects[f'TheDish_{name}']
    mesh = bpy.data.meshes.new_from_object(source.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    source.name = source.data.name = f'source_{name}'
    mesh.name = f'TheDish_{name}'
    mesh.materials.clear()
    mesh.polygons.foreach_set('material_index', [0] * len(mesh.polygons))
    mesh.transform(TO_PART)
    obj = bpy.data.objects.new(f'TheDish_{name}', mesh)
    collection.objects.link(obj)
    return obj


def write(objects, path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', use_selection=True, export_yup=False,
                              export_animations=False, export_skins=False, export_morph=False, export_tangents=False,
                              export_materials='NONE')
    print('EXPORT', path.name, path.stat().st_size // 1024, 'KB',
          {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objects if not o.name.startswith('_Col')})


def main():
    MESHES.mkdir(parents=True, exist_ok=True)
    dims = json.loads((ART / 'dims.json').read_text())
    collection = bpy.data.collections.new('Export')
    bpy.context.scene.collection.children.link(collection)
    render = [render_mesh(p, collection) for p in PARTS]
    vm = [add(f'TheDish_{n}_VM', bm, collection) for n, bm in picking(dims).items()]
    write(render + vm, MESHES / 'TheDish.glb')
    cols = [add(f'_ColMesh_TheDish_{n}_{i + 1}', hull(p), collection) for n, hs in collision(dims).items() for i, p in enumerate(hs)]
    write(cols, MESHES / 'TheDish_Collision.glb')
    print('HULLS', {n: len(h) for n, h in collision(dims).items()})


main()
