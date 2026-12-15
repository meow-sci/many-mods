"""Bake the atlas of the finished part in the open .blend: every material slot <Set>_<Surface> gets its procedural
surface (surfaces.py), Cycles bakes Diffuse, ORM and Normal into the set's UV atlas, and the maps go straight to
assets/Textures/PreGame_Rover_<Set>_{Diffuse,Normal,ORM}.png at the set's size.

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

# Sub-parts that move as one, per family; every other mesh is hidden while a group bakes.
RIGID = {'wheel': [['Wheel', 'Inner']], 'motor': [['Stator'], ['Rotor']]}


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


def bake_part(name, p, size, orm_size=None):
    groups = RIGID.get(p['family'], [[s['name'] for s in p['subparts']]])
    objects = [bpy.data.objects[spec.mesh_name(name, s)] for g in groups for s in g]
    built = {}
    for o in objects:
        for slot in o.material_slots:
            if slot.material and slot.material.name not in built:
                pre = surfaces.preset(slot.material.name)
                if p['family'] == 'wheel':
                    pre['tip_radius'] = p['diameter'] / 2 + p['grousers'][1]
                built[slot.material.name] = surfaces.build(slot.material, pre)
    results = {}
    for which in ('Diffuse', 'ORM', 'Normal'):
        image = bpy.data.images.new(f'bake_{which}', size, size, alpha=True, float_buffer=True, is_data=True)
        image.generated_color = (0, 0, 0, 0)
        for b in built.values():
            b['target'].image = image
            links = b['nodes'].t.links
            if which == 'Normal':
                links.new(b['shader'], b['out'].inputs['Surface'])
            else:
                links.new(b['colours'][which], b['emission'].inputs['Color'])
                links.new(b['emission'].outputs[0], b['out'].inputs['Surface'])
        first = True
        for group in groups:
            members = {spec.mesh_name(name, s) for s in group}
            for o in bpy.data.objects:
                if o.type == 'MESH':
                    o.hide_render = o.name not in members
            for o in (bpy.data.objects[m] for m in members):
                bpy.ops.object.select_all(action='DESELECT')
                o.select_set(True)
                bpy.context.view_layer.objects.active = o
                t = time.time()
                bpy.ops.object.bake(type='NORMAL' if which == 'Normal' else 'EMIT', use_clear=first, margin=16)
                first = False
                print(f'BAKE {name} {which} {o.name} {time.time() - t:.1f}s', flush=True)
        results[which] = pixels(image, size)
        bpy.data.images.remove(image)
    for o in bpy.data.objects:
        o.hide_render = False

    covered = results['ORM'][..., 0:1] > 0            # occlusion is never zero where a face was baked
    neutral = {'Diffuse': (.2, .2, .2), 'ORM': (1, .5, 0), 'Normal': (.5, .5, 1)}
    spec.TEXTURES.mkdir(parents=True, exist_ok=True)
    masks = {which: covered for which in results}
    if orm_size and orm_size < size:
        results['ORM'] = shrink(results['ORM'], orm_size)
        masks['ORM'] = shrink(covered.astype(np.float32), orm_size) > .5
    for which, a in results.items():
        covered = masks[which]
        rgb = to_srgb(a[..., :3]) if which == 'Diffuse' else a[..., :3]
        rgb = np.where(covered, rgb, np.array(neutral[which], np.float32))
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
    for name, p in data['parts'].items():
        if name in bpy.data.collections and 'model' in p:
            bake_part(name, p, a.size or data['sets'][p['set']]['size'], data['sets'][p['set']].get('ormSize'))


main()
