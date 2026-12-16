"""Views of the engine testing site for the look-and-refine loop: the site's own pieces, the grounds around it and every
prop placed there (the rest of the complex is left out, it is far away). Renders to out/previews/engines/<view>[-night].png
and a sheet.

    blender --background --factory-startup --python engines_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
"""
import argparse
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout as lay  # noqa: E402
import preview  # noqa: E402

E = .9
VIEWS = {
    'air': ((-30.0, -250.0, 150.0), (60.0, -385.0, 0.0), 24),
    'air-south': ((60.0, -560.0, 110.0), (60.0, -380.0, 5.0), 26),
    'gate': ((46.0, -296.0, 1.6), (60.0, -390.0, 10.0), 22),
    'road-stand1': ((70.0, -366.0, E), (95.0, -400.0, 14.0), 20),
    'stand1-south': ((95.0, -470.0, 1.6), (95.0, -400.0, 16.0), 24),
    'stand1-portal': ((96.0, -416.0, 1.6 + E), (95.0, -400.0, 14.0), 14),
    'stand1-deck': ((86.0, -396.0, 28.0 + E), (100.0, -402.0, 30.0), 18),
    'stand1-stair': ((78.0, -384.0, E), (85.0, -391.0, 8.0), 18),
    'stand2': ((124.0, -380.0, E), (130.0, -366.0, 3.0), 20),
    'stand2-side': ((128.0, -345.0, 4.0), (128.0, -368.0, 3.0), 22),
    'cells': ((-22.0, -408.0, E), (-25.0, -390.0, 2.0), 18),
    'cell-inside': ((-20.0, -394.5, E), (-19.8, -388.0, 1.2), 16),
    'bunker-out': ((40.0, -360.0, 1.6), (52.0, -382.0, 2.0), 22),
    'bunker-door': ((45.5, -372.5, E), (47.0, -380.0, 1.2), 18),
    'bunker-in': ((50.5, -382.5, E), (70.0, -390.0, 1.0), 16),
    'farm': ((92.0, -352.0, 2.0), (112.0, -336.0, 4.0), 22),
    'flare': ((120.0, -432.0, 1.6), (140.0, -418.0, 6.0), 22),
}


def load(scene):
    """The engines and grounds pieces; props of every module (placed by scene.json near the site)."""
    for c in list(bpy.data.objects):
        bpy.data.objects.remove(c)
    site = bpy.data.collections.new('Site')
    bpy.context.scene.collection.children.link(site)
    props = {}
    for m in ('engines', 'grounds', 'admin', 'science'):
        blend = lay.OUT / f'{m}.blend'
        if not blend.exists():
            continue
        with bpy.data.libraries.load(str(blend), link=False) as (src, dst):
            dst.objects = [n for n in src.objects if n.startswith('PreGameComplex_') and not n.endswith('.placed')
                           and (m in ('engines', 'grounds') or n.startswith('PreGameComplex_Prop_'))]
        for ob in dst.objects:
            if ob is None:
                continue
            if ob.name.startswith('PreGameComplex_Prop_'):
                props[ob.name] = ob.data
            else:
                site.objects.link(ob)
    n = 0
    for g in scene['props']:
        me = props.get(g['object'])
        if me is None:
            continue
        pl = g['places']
        for i in range(0, len(pl), 5):
            if not (-80 < pl[i] < 180 and -480 < pl[i + 1] < -290):
                continue
            ob = bpy.data.objects.new(g['object'], me)
            ob.location = pl[i:i + 3]
            ob.rotation_euler = (0, 0, math.radians(pl[i + 3]))
            ob.scale = (pl[i + 4],) * 3
            site.objects.link(ob)
            n += 1
    print('PREVIEW engines:', len(site.objects), 'objects,', n, 'props', flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'engines')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    load(scene)
    scene = dict(scene, lights=[l for l in scene['lights'] if -80 < l['pos'][0] < 180 and -480 < l['pos'][1] < -290])
    cam = preview.stage(a, scene)
    sc = bpy.context.scene
    sc.render.use_stamp = True
    for k in ('date', 'time', 'render_time', 'frame', 'camera', 'lens', 'scene', 'filename'):
        setattr(sc.render, f'use_stamp_{k}', False)
    sc.render.use_stamp_note = True
    sc.render.stamp_font_size = 22
    a.out.mkdir(parents=True, exist_ok=True)
    names = a.views.split(',') if a.views else list(VIEWS)
    done = []
    for name in names:
        pos, target, lens = VIEWS[name]
        cam.location = pos
        cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = lens
        sc.render.stamp_note_text = name + (' night' if a.night else '')
        path = a.out / f'{name}{"-night" if a.night else ""}.png'
        sc.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        print('RENDER', path, flush=True)
        done.append(path)
    if len(done) > 1:
        preview.sheet(done, a.out / f'sheet{"-night" if a.night else ""}.png')


if __name__ == '__main__':
    main()
