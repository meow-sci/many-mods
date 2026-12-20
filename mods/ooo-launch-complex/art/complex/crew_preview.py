"""Views of the Astronaut Hall (module crew) for the look-and-refine loop, at kitten height, with the module's machine atlas
on once it is baked and, with --lamps, the module's indoor lights burning in daylight too. Renders to
out/previews/crew/<view>[-night].png and a sheet.

    blender --background --factory-startup --python crew_preview.py -- [--views a,b] [--night] [--lamps] [--res 1280] [--samples 16]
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
import pad_preview  # noqa: E402
import preview  # noqa: E402

E, F0, UZ = .9, lay.FLOOR, 5.0
C = lay.BUBBLES['crew'].frame


def v(cam, target, lens):
    return (C.site(*cam), C.site(*target), lens)


VIEWS = {
    'door-in': v((-6.0, 19.0, F0 + E), (10.0, 0.0, 2.5), 16),
    'hall': v((20.0, 8.0, F0 + E), (-20.0, 2.0, 3.0), 16),
    'centrifuge': v((-9.5, 14.5, F0 + E), (-20.0, 4.0, F0), 18),
    'gondola': v((-11.5, 6.0, F0 + E), (-20.0, 11.0, F0 + .3), 24),
    'pool': v((12.0, 13.0, F0 + E), (5.0, 5.0, F0 - 1.5), 18),
    'simulator': v((18.5, 4.0, F0 + E), (13.5, -3.5, F0 + 2.0), 18),
    'gimbal': v((3.5, -3.0, F0 + E), (-6.0, -2.0, 2.4), 18),
    'gym': v((-6.5, -6.8, F0 + E), (-11.0, -14.0, F0 + 1.0), 18),
    'suitup': v((11.0, -7.0, F0 + E), (11.0, -17.0, F0 + 1.0), 16),
    'tank-top': v((5.0, 11.2, F0 + 1.2 + E), (4.0, 5.0, F0 + .4), 20),
    'porthole': v((5.0 + 6.5, 5.0 + .3, F0 + .8), (5.0, 5.0, F0 + .8), 30),
    'suit-close': v((10.3, -9.3, F0 + .95), (9.7, -11.0, F0 + .7), 32),
    'medical': v((-15.5, -8.0, F0 + E), (-19.0, -16.0, F0 + 1.0), 18),
    'lockers': v((24.5, -10.0, F0 + E), (17.0, -14.0, F0 + .8), 18),
    'stair': v((24.0, 5.0, F0 + E), (19.0, -8.0, UZ + 1.0), 16),
    'from-upstairs': v((2.0, -8.9, UZ + E), (2.0, 12.0, F0), 16),
    'common': v((23.5, -9.2, UZ + E), (12.0, -18.0, UZ + .8), 16),
    'dining': v((9.0, -11.0, UZ + E), (-2.0, -22.0, UZ + .8), 16),
    'corps-wall': v((4.0, -15.0, UZ + E), (-4.0, -19.5, UZ + 1.4), 18),
    'kitchen': v((3.0, -19.5, UZ + E), (3.0, -26.0, UZ + .9), 16),
    'corridor': v((-2.0, -10.0, UZ + E), (-26.0, -11.0, UZ + 1.0), 18),
    'bunkroom': v((-13.0, -13.0, UZ + E), (-13.5, -22.0, UZ + .7), 16),
    'telescope': v((13.5, -17.0, UZ + E), (18.5, -23.5, UZ + 1.3), 18),
    'air-in': v((26.0, 16.0, 20.0), (-6.0, -6.0, 0.0), 16),
}


def lamps(scene):
    """The scene's indoor lights within the bubble, burning by day."""
    B = lay.BUBBLES['crew']
    for i, l in enumerate(scene['lights']):
        if l['when'] != 'indoor' or math.hypot(l['pos'][0] - B.c[0], l['pos'][1] - B.c[1]) > B.R:
            continue
        kind = 'SPOT' if l['kind'] == 'spot' else 'POINT'
        ld = bpy.data.lights.new(f'lamp{i}', kind)
        ld.color, ld.energy = l['color'], l['intensity']
        ob = bpy.data.objects.new(f'lamp{i}', ld)
        ob.location = l['pos']
        if kind == 'SPOT':
            ld.spot_size = math.radians(l['outer'])
            ld.spot_blend = max(0.0, 1 - l['inner'] / max(l['outer'], 1e-3))
            ob.rotation_euler = Vector(l['dir']).to_track_quat('-Z', 'Y').to_euler()
        bpy.context.scene.collection.objects.link(ob)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--lamps', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'crew')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    preview.load_site(scene)
    for name in ('CrewMachines', 'AdminArt', 'CrewArt', 'CrewWater'):
        try:
            pad_preview.textured(name, a.night)
        except Exception as e:                     # placeholders or not yet baked
            print('PREVIEW untextured', name, e, flush=True)
    cam = preview.stage(a, scene)
    if a.lamps and not a.night:
        lamps(scene)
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
