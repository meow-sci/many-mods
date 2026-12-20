"""Fixed views of the whole launch complex, from the built modules, for the look-and-refine loop.

    blender --background --factory-startup --python preview.py -- [--views aerial,reception,...] [--night]
            [--res 1280] [--samples 16] [--out DIR] [--sheet NAME]

Loads the pieces of every out/<module>.blend (site metres, as built), places every prop where scene.json puts it, and
renders each view to <out>/<view>[-night].png; --sheet tiles all renders of the run into <out>/<NAME>.png with their names
burnt in by Blender's own stamp. Daylight: high sun, clear sky, the terrain as a pale green plane at terrainZ. --night:
no sun, a dark sky and every light of scene.json. Views from the air, and at kitten height (eye 0.9 m) at every visit place
of scene.json plus a few more rooms."""
import argparse
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import kit  # noqa: E402
import layout as lay  # noqa: E402

EYE = .9


def views(scene):
    """name: (camera position, target, lens mm)."""
    A, V = lay.ADMIN, lay.VAB
    v = {
        'aerial': ((-40.0, -420.0, 260.0), (-200.0, -70.0, 0.0), 30),
        'aerial-west': ((-560.0, -330.0, 200.0), (-300.0, -80.0, 20.0), 30),
        'aerial-top': ((-180.0, -110.0, 900.0), (-180.0, -109.0, 0.0), 30),
        'pad-air': ((140.0, -150.0, 90.0), (0.0, 0.0, 10.0), 30),
        'vab-door': ((-200.0, -5.0, 12.0), (-340.0, -20.0, 60.0), 24),
        'admin-front': ((-270.0, -70.0, 3.0), (-357.0, -94.0, 25.0), 24),
    }
    for p in scene['places']:
        x, y, z = p['pos']
        a = math.radians(p['yaw'])
        v[p['id']] = ((x, y, z + EYE), (x + 10 * math.cos(a), y + 10 * math.sin(a), z + EYE + 1.5), 18)
    MZ = lay.L['admin']['mezzanine']
    v['atrium-up'] = (A.site(30, -6, lay.FLOOR + EYE), A.site(-10, 0, 30), 16)
    v['offices'] = (A.site(-6, -1, lay.FLOOR + EYE), A.site(-36, -1, lay.FLOOR + 1.5), 20)
    v['admin-gallery'] = (A.polar(39, math.radians(100), MZ['z'] + EYE), V.site(0, 0, 40), 18)
    v['vab-up'] = (V.site(-2, -30, lay.FLOOR + EYE), V.site(4, 0, 90), 14)
    v['platform-deck'] = (V.site(-10, 8, lay.DECK + EYE), V.site(40, 0, 20), 18)
    return v


def args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews')
    p.add_argument('--sheet')
    return p.parse_args(argv)


def load_site(scene):
    for c in list(bpy.data.objects):
        bpy.data.objects.remove(c)
    site = bpy.data.collections.new('Site')
    bpy.context.scene.collection.children.link(site)
    props = {}
    for m in kit.MODULES:
        blend = lay.OUT / f'{m}.blend'
        if not blend.exists():
            print('PREVIEW skips', m, '(not built)', flush=True)
            continue
        with bpy.data.libraries.load(str(blend), link=False) as (src, dst):
            dst.objects = [n for n in src.objects if n.startswith('PreGameComplex_') and not n.endswith('.placed')]
        for ob in dst.objects:
            if ob is None:
                continue
            if ob.name.startswith('PreGameComplex_Prop_'):
                props[ob.name] = ob.data
            else:
                site.objects.link(ob)
    n = 0
    # Repeated structures share a prop mesh but the renderer culls them as individual pieces.
    structures = [dict(object=p['object'], places=[*p['pos'], p['yaw'], 1.0])
                  for p in scene['pieces'] if p['object'] in props]
    for g in scene['props'] + structures:
        me = props.get(g['object'])
        if me is None:
            continue
        pl = g['places']
        for i in range(0, len(pl), 5):
            ob = bpy.data.objects.new(g['object'], me)
            ob.location = pl[i:i + 3]
            ob.rotation_euler = (0, 0, math.radians(pl[i + 3]))
            ob.scale = (pl[i + 4],) * 3
            site.objects.link(ob)
            n += 1
    print('PREVIEW site:', len(site.objects), 'objects,', n, 'props', flush=True)


def stage(a, scene):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.eevee.taa_render_samples = a.samples
    for attr, val in (('use_shadows', True), ('use_raytracing', True), ('ray_tracing_method', 'SCREEN'),
                      ('fast_gi_method', 'AMBIENT_OCCLUSION_ONLY'), ('shadow_ray_count', 2)):
        try:
            setattr(sc.eevee, attr, val)
        except (AttributeError, TypeError):
            pass
    sc.render.resolution_x, sc.render.resolution_y = a.res, a.res * 9 // 16
    sc.view_settings.view_transform = 'AgX'
    w = bpy.data.worlds.new('sky')
    w.use_nodes = True
    bg = w.node_tree.nodes['Background']
    bg.inputs[0].default_value = (.012, .016, .03, 1) if a.night else (.55, .7, .95, 1)
    bg.inputs[1].default_value = .3 if a.night else 1.0
    sc.world = w
    ground = bpy.data.meshes.new('ground')
    s = 1500
    ground.from_pydata([(-s - 200, -s - 100, lay.TERRAIN), (s - 200, -s - 100, lay.TERRAIN), (s - 200, s - 100, lay.TERRAIN),
                        (-s - 200, s - 100, lay.TERRAIN)], [], [(0, 1, 2, 3)])
    gm = bpy.data.materials.new('ground')
    gm.use_nodes = True
    gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.16, .24, .1, 1)
    gm.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = .95
    ground.materials.append(gm)
    sc.collection.objects.link(bpy.data.objects.new('ground', ground))
    if not a.night:
        sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
        sun.data.energy = 4.5
        sun.data.angle = math.radians(1.0)
        sun.rotation_euler = (math.radians(38), 0, math.radians(-35))
        sc.collection.objects.link(sun)
    else:
        for i, l in enumerate(scene['lights']):
            kind = 'SPOT' if l['kind'] == 'spot' else 'POINT'
            ld = bpy.data.lights.new(f'l{i}', kind)
            ld.color = l['color']
            ld.energy = l['intensity']
            # with 300 and more lights EEVEE's shadow pool overflows and lights without pages go black: only the big
            # floods cast shadows
            ld.use_shadow = l['range'] >= 120
            try:
                ld.use_custom_distance, ld.cutoff_distance = True, l['range']
            except AttributeError:
                pass
            ob = bpy.data.objects.new(f'l{i}', ld)
            ob.location = l['pos']
            if kind == 'SPOT':
                ld.spot_size = math.radians(l['outer'])
                ld.spot_blend = max(0.0, 1 - l['inner'] / max(l['outer'], 1e-3))
                ob.rotation_euler = Vector(l['dir']).to_track_quat('-Z', 'Y').to_euler()
            sc.collection.objects.link(ob)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    cam.data.clip_start, cam.data.clip_end = .05, 6000
    sc.collection.objects.link(cam)
    sc.camera = cam
    return cam


def sheet(paths, out):
    """Tile the renders into one image, 3 across."""
    imgs = [bpy.data.images.load(str(p)) for p in paths]
    w, h = imgs[0].size
    cols = 3
    rows = (len(imgs) + cols - 1) // cols
    import numpy as np
    canvas = np.zeros((rows * h, cols * w, 4), np.float32)
    for k, im in enumerate(imgs):
        px = np.array(im.pixels[:], np.float32).reshape(h, w, 4)
        r, c = divmod(k, cols)
        y0 = (rows - 1 - r) * h
        canvas[y0:y0 + h, c * w:(c + 1) * w] = px
    big = bpy.data.images.new('sheet', cols * w, rows * h, alpha=True)
    big.pixels = canvas.ravel()
    big.filepath_raw = str(out)
    big.file_format = 'PNG'
    big.save()
    print('SHEET', out, flush=True)


def main():
    a = args()
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    load_site(scene)
    cam = stage(a, scene)
    sc = bpy.context.scene
    sc.render.use_stamp = True
    sc.render.use_stamp_date = sc.render.use_stamp_time = sc.render.use_stamp_render_time = False
    sc.render.use_stamp_frame = sc.render.use_stamp_camera = sc.render.use_stamp_lens = False
    sc.render.use_stamp_scene = sc.render.use_stamp_filename = False
    sc.render.use_stamp_note = True
    sc.render.stamp_font_size = 22
    a.out.mkdir(parents=True, exist_ok=True)
    vs = views(scene)
    names = a.views.split(',') if a.views else list(vs)
    done = []
    for name in names:
        pos, target, lens = vs[name]
        cam.location = pos
        cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = lens
        sc.render.stamp_note_text = name + (' night' if a.night else '')
        path = a.out / f'{name}{"-night" if a.night else ""}.png'
        sc.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        print('RENDER', path, flush=True)
        done.append(path)
    if a.sheet and done:
        sheet(done, a.out / f'{a.sheet}.png')


if __name__ == '__main__':
    main()
