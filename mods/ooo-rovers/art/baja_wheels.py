"""Build, bake, keep and measure the two Baja wheels (WheelEarthBaja, WheelMarsBaja). Blender only; nothing is exported.

    blender --background --factory-startup --python-exit-code 1 --python baja_wheels.py -- --part WheelEarthBaja
            --stage model|bake|keep|measure [more stages] [--samples 64] [--size 4096] [--into <folder>]

Other scripts read art/<Name>.blend and its maps while they render trucks: send drafts --into a scratch folder.

model    out/<Name>.blend: the light mesh the game draws and, in a collection <Name>_Detail, the detailed one, an object per surface
bake     the detailed mesh's procedural surfaces (surfaces_baja.py) onto the light mesh's atlas, into art/textures/
keep     art/<Name>.blend: the light mesh wearing the baked maps
measure  sizes, free travel, triangles, closed shells, floating pieces, UV overlap; exit code 1 on a miss

baja_wheels.json overlays dims.json here, so the checks on the shipped parts do not see these prototypes.
"""
import argparse
import json
import sys
import time
from pathlib import Path

import bmesh
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402

_load = spec.load


def load():
    data = _load()
    extra = json.loads((spec.ART / 'baja_wheels.json').read_text())
    data['parts'] = {k: dict(v, name=k, side=1) for k, v in extra['parts'].items()}
    data['sets'] = extra['sets']
    return data


spec.load = load
spec.TEXTURES = spec.ART / 'textures'
import baja_kit  # noqa: E402
import geo  # noqa: E402

MODELS = {'WheelEarthBaja': ('wheel_earthbaja', 'EarthBaja'), 'WheelMarsBaja': ('wheel_marsbaja', 'MarsBaja')}


def wheel_class(name):
    import importlib
    module, cls = MODELS[name]
    return getattr(importlib.import_module(module), cls)


def model(name):
    import blockout
    from wheels import Slots
    t = time.time()
    data = load()
    p = data['parts'][name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    coll = geo.collection(name)
    W = wheel_class(name)
    wheel = W(p)
    slots = Slots(p['set'], W.SURFACES)
    for s, m in zip(W.SURFACES, slots.mats):
        c = geo.srgb_to_linear(W.PREVIEW[s])
        geo.material(m.name, c, .5, 0.)
    pivots = {s['name']: s['pivot'] for s in p['subparts']}
    # the source of the maps: every surface an object of its own, so that a light surface reads only its own twins
    source = geo.collection(f'{name}_Detail')
    many = 0
    for sub, kit in wheel.build().items():
        baja_kit.drop_buried(kit)
        many += kit.tris()
        faces = kit.f
        for slot in sorted({f[1] for f in faces}):
            kit.f = [f for f in faces if f[1] == slot]
            obj = geo.to_object(f'{name}_Detail_{sub}_{slot}', baja_kit.to_bmesh(kit, [f[3] for f in kit.f], slots), pivots[sub], source)
            slots.attach(obj)
            obj.hide_render = True
    print(f'BUILT {name}: detailed source {many} tris', flush=True)
    kits = wheel.light()
    bad = sum(baja_kit.open_edges(k) for k in kits.values())
    gone = sum(baja_kit.drop_buried(k) for k in kits.values())
    coll['open_edges'] = bad
    print(f'BUILT {name}: {bad} open edges before {gone} buried triangles were left out', flush=True)
    uvs, scale, filled = baja_kit.pack(list(kits.values()))
    size = data['sets'][p['set']]['size']
    print(f'BUILT {name}: atlas {filled:.0%} full, {scale * size / 100:.1f} px/cm at {size}', flush=True)
    total = 0
    for (sub, kit), uv in zip(kits.items(), uvs):
        by = {}
        for f in kit.f:
            by[f[1]] = by.get(f[1], 0) + len(f[0]) - 2
        obj = geo.to_object(spec.mesh_name(name, sub), baja_kit.to_bmesh(kit, uv, slots, flat=W.FLAT), pivots[sub], coll)
        slots.attach(obj)
        total += kit.tris()
        for each, c in getattr(kit, 'heads', {}).items():
            print(f'BUILT {name}_{sub}: {c} hex heads of {each} triangles', flush=True)
        print('BUILT', obj.name, kit.tris(), 'tris', by, flush=True)
    if hasattr(wheel, 'lettering'):
        baja_kit.lettering(*wheel.lettering())
        for im in bpy.data.images:
            im.use_fake_user = True
    vm = geo.material(spec.material_name(p['set']))
    for sub, shape in blockout.shapes(p, 10, data['parts']).items():
        geo.to_object(spec.mesh_name(name, sub) + '_VM', shape.finish(), pivots[sub], coll, vm)
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{name}.blend'), compress=True)
    print(f'BUILT {name}: {total} tris of {p["budget"]}, {time.time() - t:.1f} s', flush=True)


def bake(name, samples, size):
    """Every surface of the light mesh reads its own twins in the detailed one along its normals (selected to active);
    all of the detailed wheel is there to shade them, the light one is not."""
    import bake as baker
    import surfaces
    import textures
    t = time.time()
    data = load()
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    p = data['parts'][name]
    q = data['sets'][p['set']]
    size = size or q['size']
    scene = baker.cycles(samples)
    W = wheel_class(name)
    detail = [o for o in bpy.data.objects if o.name.startswith(f'{name}_Detail_')]
    built = {}
    for m in {s.material for o in detail for s in o.material_slots}:
        built[m.name] = surfaces.build(m, dict(surfaces.preset(m.name), tip_radius=p['diameter'] / 2 + p['grousers'][1]))
    swap = {}                                               # light surface: (detailed objects, what they wear for it)
    for slot, (surface, other) in getattr(W, 'SWAP', {}).items():
        m = bpy.data.materials.new(f"{p['set']}_{other}")
        built[m.name] = surfaces.build(m, surfaces.preset(m.name))
        swap[slot] = [o for o in detail if o.name.endswith('_' + surface)], W.SURFACES.index(surface), m
    target = bpy.data.materials.new('target')
    target.use_nodes = True
    node = target.node_tree.nodes.new('ShaderNodeTexImage')
    target.node_tree.nodes.active = node
    lights = []
    for s in p['subparts']:
        whole = bpy.data.objects[spec.mesh_name(name, s['name'])]
        for i, slot in enumerate(W.SURFACES):
            if not any(f.material_index == i for f in whole.data.polygons):
                continue
            bm = bmesh.new()
            bm.from_mesh(whole.data)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index != i], context='FACES')
            for f in bm.faces:
                f.material_index = 0
            lights.append((slot, geo.to_object(f'light_{s["name"]}_{slot}', bm, s['pivot'], bpy.context.scene.collection, target)))
    for o in bpy.data.objects:
        o.hide_render = o not in detail
        o.hide_set(False)
    results = {}
    for which in ('Diffuse', 'ORM', 'Normal'):
        node.image = image = bpy.data.images.new(f'bake_{which}', size, size, alpha=True, float_buffer=True, is_data=True)
        image.generated_color = (0, 0, 0, 0)
        for b in built.values():
            links = b['nodes'].t.links
            if which != 'Normal':
                links.new(b['colours'][which], b['emission'].inputs['Color'])
            links.new(b['shader'] if which == 'Normal' else b['emission'].outputs[0], b['out'].inputs['Surface'])
        for k, (slot, o) in enumerate(lights):
            reads, out, reach = W.BAKE[slot]
            bpy.ops.object.select_all(action='DESELECT')
            for d in detail:
                d.select_set(d.name.rsplit('_', 1)[1] in reads)
            o.select_set(True)
            o.hide_render = False
            others, at, m = swap.get(slot, ((), 0, None))
            for d in others:
                m, d.material_slots[at].material = d.material_slots[at].material, m
            bpy.context.view_layer.objects.active = o
            bpy.ops.object.bake(type='NORMAL' if which == 'Normal' else 'EMIT', use_clear=k == 0, margin=0, use_selected_to_active=True,
                                use_cage=False, cage_extrusion=out / 1000, max_ray_distance=(out + reach) / 1000)
            for d in others:
                m, d.material_slots[at].material = d.material_slots[at].material, m
            o.hide_render = True
        results[which] = baker.pixels(image, size)
        bpy.data.images.remove(image)
        print(f'BAKE {name} {which} {time.time() - t:.0f} s', flush=True)
    covered = results['ORM'][..., 0:1] > 0
    results, covered = baker.dilate(results, covered)
    orm = min(size, q['ormSize'])
    spec.TEXTURES.mkdir(parents=True, exist_ok=True)
    for which, a in results.items():
        mask = covered
        if which == 'ORM' and orm < size:
            a, mask = baker.shrink(a, orm), baker.shrink(covered.astype(np.float32), orm) > .5
        rgb = baker.to_srgb(a[..., :3]) if which == 'Diffuse' else a[..., :3]
        rgb = np.where(mask, rgb, np.array({'Diffuse': (.2, .2, .2), 'ORM': (1, .5, 0), 'Normal': (.5, .5, 1)}[which], np.float32))
        textures.write_png(spec.TEXTURES / f"{spec.texture_name(p['set'], which)}.png", rgb)
    print(f'BAKED {name} {time.time() - t:.0f} s', flush=True)


def keep(name, into=None):
    import runpy
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    for o in list(bpy.data.collections[f'{name}_Detail'].objects):
        bpy.data.objects.remove(o)
    bpy.data.collections.remove(bpy.data.collections[f'{name}_Detail'])
    for o in bpy.data.objects:                              # the bake's attributes have done their work
        for a in ('loc', 'meta'):
            if o.type == 'MESH' and a in o.data.attributes:
                o.data.attributes.remove(o.data.attributes[a])
    for im in list(bpy.data.images):
        bpy.data.images.remove(im)
    script, home = str(spec.ART / 'keep.py'), spec.ART
    data = spec.load()
    spec.load, spec.ART = lambda: data, into or home
    try:
        runpy.run_path(script, run_name='keep')
    finally:
        spec.load, spec.ART = load, home


def measure(name):
    import baja_measure
    return baja_measure.run(name, load()['parts'][name], wheel_class(name))


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('--part', nargs='+', default=list(MODELS))
    a.add_argument('--stage', nargs='+', default=['model', 'measure', 'bake', 'keep'],
                   help='measure needs the surfaces of a fresh model, so it goes before bake')
    a.add_argument('--samples', type=int, default=64)
    a.add_argument('--size', type=int)
    a.add_argument('--into', type=Path, help='folder for the kept .blend and its maps instead of art')
    a = a.parse_args(argv)
    if a.into:
        spec.TEXTURES = a.into.resolve() / 'textures'
    ok = True
    for name in a.part:
        for stage in a.stage:
            if stage == 'bake':
                bake(name, a.samples, a.size)
            elif stage == 'measure':
                ok = measure(name) and ok
            elif stage == 'keep':
                keep(name, a.into and a.into.resolve())
            else:
                model(name)
    if not ok:
        raise SystemExit('measure failed')


if __name__ == '__main__':
    main()
