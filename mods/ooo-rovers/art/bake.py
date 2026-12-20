"""Bake the atlas of the finished part in the open .blend: every material slot <Set>_<Surface> gets its procedural
surface (surfaces.py), Cycles bakes Diffuse, ORM and Normal into the set's UV atlas, and the maps go straight to
art/textures/OutOfOptions_Rover_<Set>_{Diffuse,Normal,ORM}.png at the set's size.

Only the sub-parts that turn together are visible while a part bakes, so occlusion never crosses a moving joint; a
wheel's Wheel and Inner spin as one.

    blender --background --factory-startup out/<Name>.blend --python bake.py -- [--samples 64] [--size 2048]
"""
import argparse
import sys
import time
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402
import surfaces  # noqa: E402
import textures  # noqa: E402
import daishi  # noqa: E402

# Sub-parts that move as one, per family; every other mesh is hidden while a group bakes.
RIGID = {'wheel': [['Wheel', 'Inner']], 'motor': [['Stator'], ['Rotor']],
         'light': [['Body'], ['Base'], ['Head']],
         'corner': [['Base'], ['UpperArm'], ['LowerArm'], ['Upright'], ['SpringUpper'], ['SpringLower'], ['Coil'], ['TieRod']],
         'rocker': [['Base'], ['Rocker'], ['Bogie'], ['SteerFront'], ['SteerRear']], 'mast': [['Base'], ['Head']]}


def cycles(samples):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for kind in ('OPTIX', 'CUDA', 'NONE'):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            break
        except TypeError:
            continue
    for d in prefs.devices:
        d.use = True
    scene.cycles.device = 'GPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 16
    scene.view_settings.view_transform = 'Standard'
    return scene


def pixels(image, size):
    a = np.empty(size * size * 4, np.float32)
    image.pixels.foreach_get(a)
    return a.reshape(size, size, 4)[::-1]


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def shrink(a, size):
    """Box-average a square map down to size: the ORM map carries no fine detail, so it ships smaller."""
    k = a.shape[0] // size
    return a.reshape(size, k, size, k, a.shape[2]).mean(axis=(1, 3))


def dilate(maps, covered, px=16):
    """Grow every map px pixels out of the baked islands into the empty texels around them (the bake margin, done
    once for all objects; Blender's own margin of a later object paints over the islands of an earlier one)."""
    m = covered[..., 0].copy()
    maps = {k: a.copy() for k, a in maps.items()}
    shifts = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)]
    for _ in range(px):
        cnt = sum(np.roll(m, sh, (0, 1)).astype(np.float32) for sh in shifts)
        grow = ~m & (cnt > 0)
        if not grow.any():
            break
        for k, a in maps.items():
            acc = sum(np.roll(a * m[..., None], sh, (0, 1)) for sh in shifts)
            a[grow] = acc[grow] / cnt[grow][:, None]
        m |= grow
    return maps, m[..., None]


def bake_part(name, p, size, orm_size=None, emissive=False):
    bake_set([(name, p)], size, orm_size, emissive)


def bake_set(members, size, orm_size=None, emissive=False):
    """Parts of one set into one atlas (their UVs never overlap); each rigid group of each part still bakes alone.
    A set marked emissive in dims.json also gets an _Emissive map from the surfaces that glow (colour 'Emissive')."""
    name, p = members[0]
    groups = [(n, g) for n, q in members for g in RIGID.get(q['family'], [[s['name'] for s in q['subparts']]])]
    # A family's group may name a sub-part this part does not have (the small wheel has no Inner).
    groups = [(n, [s for s in g if s in {x['name'] for x in dict(members)[n]['subparts']}]) for n, g in groups]
    groups = [(n, g) for n, g in groups if g]
    objects = [bpy.data.objects[spec.mesh_name(n, s)] for n, g in groups for s in g]
    built = {}
    for o in objects:
        for slot in o.material_slots:
            if slot.material and slot.material.name not in built:
                pre = surfaces.preset(slot.material.name)
                if p['family'] == 'wheel':
                    pre['tip_radius'] = p['diameter'] / 2 + p['grousers'][1]
                built[slot.material.name] = surfaces.build(slot.material, pre)
    results = {}
    for which in ('Diffuse', 'ORM', 'Normal') + (('Emissive',) if emissive else ()):
        image = bpy.data.images.new(f'bake_{which}', size, size, alpha=True, float_buffer=True, is_data=True)
        image.generated_color = (0, 0, 0, 0)
        for b in built.values():
            b['target'].image = image
            links = b['nodes'].t.links
            if which == 'Normal':
                links.new(b['shader'], b['out'].inputs['Surface'])
            elif which not in b['colours']:                   # a surface that does not glow
                for link in list(b['emission'].inputs['Color'].links):
                    links.remove(link)
                b['emission'].inputs['Color'].default_value = (0, 0, 0, 1)
                links.new(b['emission'].outputs[0], b['out'].inputs['Surface'])
            else:
                links.new(b['colours'][which], b['emission'].inputs['Color'])
                links.new(b['emission'].outputs[0], b['out'].inputs['Surface'])
        first = True
        margin = 0 if len(objects) > 1 else 16          # several objects: dilate() makes the margin afterwards
        for owner, group in groups:
            inside = {spec.mesh_name(owner, s) for s in group}
            for o in bpy.data.objects:
                if o.type == 'MESH':
                    o.hide_render = o.name not in inside
            for o in (bpy.data.objects[m] for m in inside):
                bpy.ops.object.select_all(action='DESELECT')
                o.select_set(True)
                bpy.context.view_layer.objects.active = o
                t = time.time()
                bpy.ops.object.bake(type='NORMAL' if which == 'Normal' else 'EMIT', use_clear=first, margin=margin)
                first = False
                print(f'BAKE {name} {which} {o.name} {time.time() - t:.1f}s', flush=True)
        results[which] = pixels(image, size)
        bpy.data.images.remove(image)
    for o in bpy.data.objects:
        o.hide_render = False

    covered = results['ORM'][..., 0:1] > 0            # occlusion is never zero where a face was baked
    if len(objects) > 1:
        results, covered = dilate(results, covered)
    neutral = {'Diffuse': (.2, .2, .2), 'ORM': (1, .5, 0), 'Normal': (.5, .5, 1), 'Emissive': (0, 0, 0)}
    spec.TEXTURES.mkdir(parents=True, exist_ok=True)
    masks = {which: covered for which in results}
    if orm_size and orm_size < size:
        results['ORM'] = shrink(results['ORM'], orm_size)
        masks['ORM'] = shrink(covered.astype(np.float32), orm_size) > .5
    for which, a in results.items():
        covered = masks[which]
        rgb = to_srgb(a[..., :3]) if which in ('Diffuse', 'Emissive') else a[..., :3]
        rgb = np.where(covered, rgb, np.array(neutral[which], np.float32))
        rgb = daishi.decorate(rgb, which, members)
        path = spec.TEXTURES / f"{spec.texture_name(p['set'], which)}.png"
        textures.write_png(path, rgb)
        print('INSTALLED', path.name, path.stat().st_size // 1024, 'KB', flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('--samples', type=int, default=64)
    a.add_argument('--size', type=int)
    a = a.parse_args(argv)
    data = spec.load()
    cycles(a.samples)
    present = [(n, p) for n, p in data['parts'].items() if n in bpy.data.collections and 'model' in p]
    for set_name in dict.fromkeys(p['set'] for _, p in present):
        size, orm = a.size or data['sets'][set_name]['size'], data['sets'][set_name].get('ormSize')
        glow = data['sets'][set_name].get('emissive', False)
        family = [(n, p) for n, p in data['parts'].items() if p['set'] == set_name and 'model' in p]
        if len(family) == 1:
            bake_part(*family[0], size, orm, glow)
            continue
        # A shared atlas: the set's other parts come in from their own out/<Name>.blend. Mirrored twins use their
        # twin's texels and are not baked.
        members = [(n, p) for n, p in family if 'mirrorOf' not in p and (n in bpy.data.collections or bring_in(n))]
        if members:
            bake_set(members, size, orm, glow)


def bring_in(name):
    path = spec.OUT / f'{name}.blend'
    if not path.exists():
        print('WARN', name, 'not built yet: its share of the atlas stays empty', flush=True)
        return False
    with bpy.data.libraries.load(str(path), link=False) as (_, into):
        into.collections = [name]
    for c in into.collections:
        bpy.context.scene.collection.children.link(c)
    return True


if __name__ == '__main__':
    main()
