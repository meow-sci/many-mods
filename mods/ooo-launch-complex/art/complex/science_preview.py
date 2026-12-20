"""Views of the Science Center (module science) for the look-and-refine loop, with its baked Builds atlas on (once baked)
and stand-ins for shared atlases that are still placeholders (admin_preview's, if present). Renders to
out/previews/science/<view>[-night].png and a sheet.

    blender --background --factory-startup --python science_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
"""
import argparse
import json
import math
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

import bpy
from mathutils import Euler, Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout as lay  # noqa: E402
import materials  # noqa: E402
import pad_preview  # noqa: E402
import preview  # noqa: E402

S = lay.BUBBLES['science'].frame
F0, E = lay.FLOOR, .9


def V(u, v, z):
    return S.site(u, v, z)


VIEWS = {
    'entrance': (V(33, -1, F0 + E), V(0, 0, F0 + 2.5), 18),
    'visitor': (V(25, 1, F0 + E), V(0, 0, F0 + 2.0), 20),
    'airlock': (V(15.5, -.6, F0 + E), V(9, .3, F0 + 1.2), 20),
    'inside': (V(7.6, -1.9, F0 + E), V(-6, -2.5, F0 + 1.3), 18),
    'rover-big': (V(-9.9, -6.7, F0 + 1.0), V(-7.4, -3.9, F0 + .8), 20),
    'rover-open': (V(-7.0, -1.6, F0 + 2.0), V(-7.4, -3.9, F0 + .7), 22),
    'probe': (V(6.8, -2.6, F0 + E), V(3.6, 0, F0 + 2.6), 18),
    'probe-up': (V(5.8, -1.8, F0 + E), V(3.6, 0, F0 + 5.6), 14),
    'small-rover': (V(-6.4, 2.6, F0 + E), V(-8.6, 4.6, F0 + .6), 22),
    'wing': (V(5.8, 3.2, F0 + E), V(0, 5.6, F0 + 1.2), 18),
    'lander': (V(8.0, -2.4, F0 + E), V(5.6, -4.9, F0 + 1.0), 20),
    'cleanroom-air': (V(18, 15, 15), V(-3, 0, 1.5), 22),
    'from-admin': (V(-21, 14.6, F0 + E), V(0, 0, F0 + 2.0), 18),
    'chem': (V(-1, 11, F0 + E), V(-4, 18, F0 + 1.2), 20),
    'plants': (V(2, 13, F0 + E), V(6, 17.4, F0 + .8), 20),
    'workshop': (V(0, 25.5, F0 + E), V(-4, 22.5, F0 + .7), 20),
    'chamber': (V(-16, -.5, F0 + E), V(-25, -3.6, F0 + 2.5), 18),
    'shaker': (V(-17, -13, F0 + E), V(-21.2, -16.6, F0 + 1.2), 20),
    'samples': (V(-8, -11, F0 + E), V(-11, -16, F0 + .9), 20),
    'engine': (V(2, -13.5, F0 + E), V(-.8, -17.6, F0 + 1.5), 20),
    'yard': (V(10.5, -12.6, F0 + E), V(21, -17, F0 + .5), 18),
    'yard-air': (V(8, -6, 9), V(20, -18, 0), 24),
    'lecture': (V(19.5, 20.5, F0 + E), V(15, 27, F0 + 1.2), 20),
    'catman': (V(22.42, .42, F0 + 1.55), V(21, -5.68, F0 + 1.24), 32),
    'plinths': (V(19.88, -2.53, F0 + 1.42), V(21.16, -4.92, F0 + .73), 18),
    'benches': (V(21.12, -5.53, F0 + 1.31), V(21, -7.3, F0 + .775), 16),
}


def rover_displays():
    """Show the original OutOfOptions render meshes at the pivots written to the static XML."""
    doc = ET.parse(lay.ASSETS / 'PreGameComplex_RoverDisplays.xml')
    scene = json.loads(lay.SCENE.with_name('scene-actions.json').read_text(encoding='utf-8'))
    for piece in scene['pieces']:
        obj = doc.find(f'StaticObject[@Id="{piece["object"]}"]')
        if obj is None:
            continue
        part = piece['object'].removeprefix('PreGameComplex_Display_')
        pose = Matrix.Translation(piece['pos']) @ Matrix.Rotation(math.radians(piece['yaw']), 4, 'Z')
        placements = obj.findall('SubObjects/SubObject')
        path = lay.MOD.parent / f'ooo-rovers/art/{part}.blend'
        with bpy.data.libraries.load(str(path), link=False) as (_, dst):
            dst.objects = [doc.find(f'StaticSubObject[@Id="{p.get("Ref")}"]//Mesh').get('Ref') for p in placements]
        for model, sub in zip(dst.objects, placements):
            xyz = sub.find('Transform/Position')
            rot = sub.find('Transform/Rotation')
            pos = [float(xyz.get(k)) for k in 'YZX']
            turn = Euler([float(rot.get(k, 0)) if rot is not None else 0 for k in 'YZX'])
            model.matrix_world = pose @ Matrix.Translation(pos) @ turn.to_matrix().to_4x4()
            bpy.context.scene.collection.objects.link(model)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'science')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    preview.load_site(scene)
    rover_displays()
    # Older local build caches may still point to the original names of now-shared maps.
    shared = materials.shared()
    for image in bpy.data.images:
        path = Path(bpy.path.abspath(image.filepath))
        key = path.stem.removeprefix('Complex_').replace('_', '/')
        if not path.exists() and key in shared:
            image.filepath = str(lay.TEXTURES / f'{shared[key]}.png')
    builds = lay.TEXTURES / f'{materials.tex_file("Builds", "Diffuse")}.png'
    if builds.exists() and bpy.data.images.load(str(builds), check_existing=True).size[0] > materials.PLACEHOLDER:
        pad_preview.textured('Builds', a.night)
    try:
        import admin_preview
        admin_preview.dress_atlases(a.night)
    except Exception as e:                                 # not there, or changed: flat colours then
        print('PREVIEW shared atlases flat:', e, flush=True)
    cam = preview.stage(a, scene)
    sc = bpy.context.scene
    sc.render.use_stamp = True
    for k in ('date', 'time', 'render_time', 'frame', 'camera', 'lens', 'scene', 'filename'):
        setattr(sc.render, f'use_stamp_{k}', False)
    sc.render.use_stamp_note = True
    sc.render.stamp_font_size = 22
    a.out = a.out.resolve()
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
