"""Views of the VAB's interior for the look-and-refine loop, with the VAB's own atlases on (the rest of the site as
preview.py draws it). Renders to out/previews/vab/<view>[-night].png and a sheet.

    blender --background --factory-startup --python vab_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
"""
import argparse
import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout as lay  # noqa: E402
import pad_preview  # noqa: E402
import preview  # noqa: E402

E, F0, D = .9, lay.FLOOR, lay.DECK
V = lay.VAB
VIEWS = {
    'floor': (V.site(-6, -24, F0 + E), V.site(6, 4, 14), 18),
    'up': (V.site(-2, -30, F0 + E), V.site(4, 0, 90), 14),
    'up-north': (V.site(10, 28, F0 + E), V.site(-4, -6, 100), 14),
    'gallery': (V.site(-8, -14, D + E), V.site(6, 14, D + 4), 18),
    'station': (V.site(11.5, -27.5, F0 + E), V.site(7, -29, F0 + .8), 22),
    'shop-west': (V.site(-10, -18, F0 + E), V.site(-26, 4, F0 + 3), 18),
    'shop-north': (V.site(6, 20, F0 + E), V.site(-24, 22, F0 + 3), 18),
    'door-in': (V.site(32, -8, F0 + E), V.site(-20, 0, 20), 16),
    'deck': (V.site(6, 22, 44 + E), V.site(-6, -20, 30), 16),
    'crown': (V.site(20, -14, 108), V.site(-6, 8, 128), 20),
    'engine': (V.site(-19.5, 10.5, F0 + E), V.site(-24, 14, F0 + 1.5), 22),
}


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'vab')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    preview.load_site(scene)
    for name in ('VabMachines', 'VabCranes', 'VabDecals'):
        try:
            pad_preview.textured(name, a.night)
        except Exception as e:                     # placeholders or not yet baked
            print('PREVIEW untextured', name, e, flush=True)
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
