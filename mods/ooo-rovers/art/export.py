"""Write the game render, picking and collision meshes with the OutOfOptions_Rover_ namespace defined in spec.py.

Each mesh keeps its sub-part's pivot as origin and is turned into part space (+X up, +Y outboard, +Z forward) with
geo.TO_PART; glTF's own Y-up turn is switched off, so the file holds part coordinates as they are.

    blender --background --factory-startup --python-exit-code 1 out/<file>.blend --python export.py -- [--parts A,B]

A part marked "kept" in dims.json comes straight from art/<Name>.blend. Its picking meshes are made here when the file has
none: the hull of the sub-part's outermost points, and for a body the largest of its collision hulls.
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(1, str(Path(__file__).resolve().parents[3] / 'tools' / 'modeling'))
import geo  # noqa: E402
import spec  # noqa: E402
from part_format import Glb  # noqa: E402


def hull_points(h):
    if 'points' in h:
        return [Vector(p) for p in h['points']]
    if 'beam' in h:                          # a square bar round the line between two points: frame tubes
        a, b, r = Vector(h['beam']['from']), Vector(h['beam']['to']), h['beam']['half']
        u, v = geo.basis(b - a)
        return [p + (u * i + v * j) * r for p in (a, b) for i in (-1, 1) for j in (-1, 1)]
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


def drop_slivers(mesh):
    """Triangles without area have no tangent, which the normal map needs."""
    if all(f.area > 1e-10 for f in mesh.polygons):
        return
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() <= 1e-10], context='FACES')
    bm.to_mesh(mesh)
    bm.free()


def outermost(points, n=64):
    """The points farthest out in n even directions: their hull has at most 2n - 4 triangles."""
    out = {}
    for i in range(n):
        x = 1 - (2 * i + 1) / n
        r, a = math.sqrt(1 - x * x), i * math.pi * (3 - math.sqrt(5))
        d = Vector((x, r * math.cos(a), r * math.sin(a)))
        p = max(points, key=d.dot)
        out[tuple(round(c, 5) for c in p)] = p
    return list(out.values())


def picking_mesh(name, part, sub, render, coll):
    """A closed picking mesh under 400 triangles for a sub-part whose .blend has none."""
    points = [v.co.copy() for v in render.data.vertices]
    if part['family'] == 'body':
        groups = [hull_points(h) for h in part['hulls'] if h['on'] == sub['name']]
    elif 'picking' in sub:
        # A fender arched over the wheel: one hull would cover the wheel too, so the far points go in arcs round the axle.
        n, far = sub['picking']['arcs'], sub['picking']['beyond']
        arch = [p for p in points if math.hypot(p.x, p.z) > far]
        turn = [math.atan2(p.z, p.x) for p in arch]
        lo, step = min(turn), (max(turn) - min(turn)) / n
        groups = [outermost([p for p in points if math.hypot(p.x, p.z) <= far])]
        for i in range(n):
            groups.append(outermost([p for p, a in zip(arch, turn) if lo + (i - .15) * step <= a <= lo + (i + 1.15) * step], 16))
    else:
        groups = [outermost(points)]
    solids = []
    for g in groups:
        o = hull_mesh('picking', g, coll)
        bm = bmesh.new()
        bm.from_mesh(o.data)
        solids.append((bm.calc_volume(), bm, o))
    solids.sort(key=lambda s: -s[0])
    joined, count = bmesh.new(), 0
    joined.loops.layers.uv.new('UVMap')
    for k, (_, bm, o) in enumerate(solids):
        if count + len(bm.faces) < 400:
            # A hair smaller each, so that solids standing edge to edge stay separate closed shells.
            middle = sum((v.co for v in o.data.vertices), Vector()) / len(o.data.vertices)
            for v in o.data.vertices:
                v.co = middle + (v.co - middle) * (.998 - k * .0002)
            joined.from_mesh(o.data)
            count += len(bm.faces)
        bm.free()
        bpy.data.objects.remove(o)
    mesh = bpy.data.meshes.new(name)
    joined.to_mesh(mesh)
    joined.free()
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


def tilt_clip(p):
    """A lamp's aim: level, down to the lowest angle, up to the highest. It starts level because a new part sits at time 0.

    The game moves a still node below an animated one, so the Hinge turns and the Head hangs on it."""
    low, high = p['tiltDeg']
    keys = [(0., 0.), (1., low), (1. + (high - low) / abs(low), high)]
    keys = [(2. * t / keys[-1][0], a) for t, a in keys]
    clip = Glb()
    clip.doc['scenes'][0]['nodes'] = [0]
    still = dict(rotation=(0., 0., 0., 1.), scale=(1., 1., 1.))
    clip.doc['nodes'] = [dict(name='Hinge', children=[1], translation=p['subparts'][1]['pivot'], **still),
                         dict(name=p['subparts'][1]['name'], translation=(0., 0., 0.), **still)]
    half = [math.radians(a) / 2 for _, a in keys]
    times = clip.accessor([(t,) for t, _ in keys], 1, bounds=True)
    turns = clip.accessor([(0., math.sin(h), 0., math.cos(h)) for h in half], 4)      # about +Y: +Z towards +X, up
    clip.doc['animations'] = [dict(channels=[dict(sampler=0, target=dict(node=0, path='rotation'))],
                                   samplers=[dict(input=times, output=turns, interpolation='LINEAR')])]
    return clip.bytes()


def export_part(name, p, coll):
    if p.get('modular'):
        raise ValueError(f'{name} uses the shared collection exporter in make.ps1')
    objects = []
    for s in p['subparts']:
        for suffix in ('', '_VM'):
            full = spec.mesh_name(name, s['name']) + suffix
            src = bpy.data.objects.get(full)
            if src is None and suffix and p.get('kept'):
                objects.append(picking_mesh(full, p, s, objects[-1], coll))
                continue
            assert src is not None, f'{name}: no object {full}'
            objects.append(game_mesh(src, coll))
            drop_slivers(objects[-1].data)
    write(objects, spec.MESHES / spec.mesh_file(name))
    hulls = [hull_mesh(spec.hull_name(name, i), hull_points(h), coll) for i, h in enumerate(p['hulls'])]
    write(hulls, spec.MESHES / spec.mesh_file(name, collision=True))
    if 'tiltDeg' in p:
        path = spec.ANIMATIONS / spec.mesh_file(name)
        path.parent.mkdir(exist_ok=True)
        path.write_bytes(tilt_clip(p))
        print('EXPORT', path.name, 'aim', flush=True)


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
