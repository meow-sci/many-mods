"""Texture and keep the Baja trucks' corners and hub motors. Blender only; nothing is exported.

    blender --background --factory-startup --python-exit-code 1 --python baja_truck_bake.py -- --part CornerEarthBaja
            --stage model|bake|keep [more] [--samples 48] [--size 4096]

model  out/<Name>.blend: every sub-part unwrapped into one atlas, a material slot per surface
bake   art/textures/: Diffuse, Normal and ORM of the set (bake.py does the work, baja_truck_surfaces.py paints)
keep   art/<Name>.blend wearing the baked maps; baja_trucks.py --kept shows it on the truck"""
import argparse
import sys
import time
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.kdtree import KDTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402

PARTS = {'CornerEarthBaja': ('EarthBajaTruck', 'corner', 4096, 13000), 'MotorEarthBaja': ('EarthBajaTruck', 'motor', 2048, 3500),
         'CornerMarsBaja': ('MarsBajaTruck', 'corner', 4096, 13000), 'MotorMarsBaja': ('MarsBajaTruck', 'motor', 2048, 3500)}
SUBS = {'corner': ['Base', 'UpperArm', 'LowerArm', 'Upright', 'SpringUpper', 'SpringLower', 'Coil', 'TieRod'], 'motor': ['Stator', 'Rotor']}


def load():
    return {'parts': {n: {'name': n, 'side': 1, 'family': f, 'set': n, 'budget': b, 'subparts': [{'name': s, 'pivot': [0, 0, 0]} for s in SUBS[f]]}
                      for n, (_, f, _, b) in PARTS.items()},
            'sets': {n: {'size': z, 'ormSize': z // 2} for n, (_, _, z, _) in PARTS.items()}}


spec.load = load
spec.TEXTURES = spec.ART / 'textures'
import bake as baker  # noqa: E402
import baja_truck_corner as corner  # noqa: E402
import baja_truck_kit as kit  # noqa: E402
import baja_truck_surfaces as looks  # noqa: E402
import geo  # noqa: E402
import surfaces  # noqa: E402


def shapes(name):
    truck, family = PARTS[name][:2]
    t = kit.load(truck)
    return corner.build(t, kit.Kin(t)) if family == 'corner' else corner.motor(t)


def model(name):
    t0 = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    coll, heat, objs = geo.collection(name), [], []
    names = list(kit.SLOT)
    total = 0
    for sub, s in shapes(name).items():
        heat += [geo.P(p) for p in s.heat]
        obj = geo.to_object(spec.mesh_name(name, sub), s.finish(35), s.pivot, coll)
        me = obj.data
        used = sorted({p.material_index for p in me.polygons})
        for i in used:
            me.materials.append(geo.material(f'{name}_{names[i]}', *kit.FLAT[names[i]]))
        new = {i: k for k, i in enumerate(used)}
        for p in me.polygons:
            p.material_index = new[p.material_index]
        n = sum(len(p.vertices) - 2 for p in me.polygons)
        total += n
        print('BUILT', obj.name, n, 'tris', [names[i] for i in used], flush=True)
        objs.append(obj)
    unwrap(objs)
    from motors import texel_density
    size = PARTS[name][2]
    area = sum(p.area for o in objs for p in o.data.polygons)
    print(f'BUILT {name}: {total} tris of {PARTS[name][3]}, {area:.2f} m2, {texel_density(objs, size):.1f} px/cm at {size}, {time.time() - t0:.0f} s', flush=True)
    spec.OUT.mkdir(exist_ok=True)
    np.save(spec.OUT / f'{name}-heat.npy', np.array(heat or [(9, 9, 9)], np.float32))
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{name}.blend'), compress=True)


def unwrap(objs):
    """One texel density for everything; the painters take their directions from loc, not from the atlas."""
    geo.pack_uv(objs, angle=60, margin=.0012)


def near_map(name, size=2048):
    """Distance to the nearest weld bead over the atlas, as the image the painters read."""
    objs = [o for o in bpy.data.objects if o.type == 'MESH']
    img = bpy.data.images.new('position', size, size, float_buffer=True, is_data=True, alpha=True)
    img.generated_color = (0, 0, 0, 0)
    for m in bpy.data.materials:
        if m.use_nodes:
            node = m.node_tree.nodes.new('ShaderNodeTexImage')
            node.image = img
            m.node_tree.nodes.active = node
    samples, bpy.context.scene.cycles.samples = bpy.context.scene.cycles.samples, 1
    for i, o in enumerate(objs):
        bpy.ops.object.select_all(action='DESELECT')
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.bake(type='POSITION', use_clear=i == 0, margin=0)
    bpy.context.scene.cycles.samples = samples
    a = np.empty(size * size * 4, np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(size, size, 4)
    covered = np.abs(a[..., :3]).sum(-1) > 0
    heat = np.load(spec.OUT / f'{name}-heat.npy')
    tree = KDTree(len(heat))
    for i, p in enumerate(heat):
        tree.insert(p, i)
    tree.balance()
    d = np.full((size, size, 1), 1., np.float32)
    for y, x in zip(*np.nonzero(covered)):
        d[y, x, 0] = min(1., tree.find(Vector(a[y, x, :3]))[2] / .06)
    maps, _ = baker.dilate({'d': d}, covered[..., None], 6)
    out = bpy.data.images.new(looks.NEAR, size, size, float_buffer=True, is_data=True)
    px = np.ones((size, size, 4), np.float32)
    px[..., :3] = maps['d']
    out.pixels.foreach_set(px.ravel())
    out.pack()
    bpy.data.images.remove(img)
    print(f'NEAR {name}: {covered.mean():.0%} of the atlas used, {(d[covered] < .3).mean():.0%} of it within 18 mm of a weld', flush=True)


def bake(name, samples, size):
    t0 = time.time()
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    surfaces.family_surfaces()
    surfaces.BY_SET.update(looks.recipes(name))
    baker.cycles(samples)
    near_map(name)
    q = load()
    size = size or q['sets'][name]['size']
    baker.bake_part(name, q['parts'][name], size, min(size, q['sets'][name]['ormSize']))
    print(f'BAKED {name} {time.time() - t0:.0f} s', flush=True)


def keep(name):
    import runpy
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    for o in bpy.data.objects:                                  # the bake's helpers have done their work
        for a in ('loc', 'soft', 'bury'):
            if o.type == 'MESH' and a in o.data.attributes:
                o.data.attributes.remove(o.data.attributes[a])
    for im in list(bpy.data.images):
        bpy.data.images.remove(im)
    runpy.run_path(str(spec.DEFAULT_ART / 'keep.py'), run_name='keep')
    print('KEPT', spec.ART / f'{name}.blend', flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('--part', nargs='+', default=list(PARTS))
    a.add_argument('--stage', nargs='+', default=['model', 'bake', 'keep'])
    a.add_argument('--samples', type=int, default=48)
    a.add_argument('--size', type=int)
    a = a.parse_args(argv)
    for name in a.part:
        for stage in a.stage:
            bake(name, a.samples, a.size) if stage == 'bake' else {'model': model, 'keep': keep}[stage](name)


if __name__ == '__main__':
    main()
