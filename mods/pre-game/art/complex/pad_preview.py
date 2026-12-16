"""Views of launch pad LC-1 for the look-and-refine loop, with the pad's own atlases on (the rest of the site as
preview.py draws it). Renders to out/previews/pad/<view>[-night].png and a sheet.

    blender --background --factory-startup --python pad_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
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
import materials  # noqa: E402
import preview  # noqa: E402

E = .9
TOP = lay.DECK
VIEWS = {
    'from-mc': ((-292.0, -86.0, 16.0), (0.0, 14.0, 45.0), 55),
    'pad-air': ((140.0, -150.0, 90.0), (0.0, 0.0, 10.0), 30),
    'pad-air-nw': ((-120.0, 150.0, 110.0), (0.0, 10.0, 0.0), 30),
    'deck': ((0.0, -32.0, TOP + E), (0.0, 24.0, 30.0), 18),
    'bay-west': ((-34.0, -12.6, TOP + E), (10.0, 0.0, 2.0), 20),
    'trench-floor': ((40.0, -2.0, E), (0.0, 0.0, 3.5), 18),
    'deflector': ((22.0, -3.5, E), (0.0, 0.0, 3.0), 20),
    'trench-east': ((96.0, 3.0, E), (20.0, 0.0, 4.0), 22),
    'deflector-top': ((14.0, 9.5, TOP + E), (-2.0, 0.0, 1.0), 18),
    'tower-base': ((12.0, 8.0, TOP + E), (0.0, 24.0, 55.0), 14),
    'ramp': ((12.0, -122.0, 1.0), (10.0, -30.0, 12.0), 24),
    'farm': ((-18.0, 78.0, 2.0), (-62.0, 118.0, 10.0), 24),
    'sign': ((-120.0, -40.0, 1.5), (-86.0, -27.0, 4.0), 28),
}


def textured(name, night):
    """Image textures on the pad's own materials."""
    m = bpy.data.materials.get(materials.mat_id(name))
    if m is None:
        return
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    tex = {}
    for which in materials.maps(name):
        path = lay.TEXTURES / f'{materials.tex_name(name, which)}.png'
        im = bpy.data.images.load(str(path), check_existing=True)
        if which != 'Diffuse':
            im.colorspace_settings.name = 'Non-Color'
        n = nt.nodes.new('ShaderNodeTexImage')
        n.image = im
        tex[which] = n
    nt.links.new(tex['Diffuse'].outputs['Color'], b.inputs['Base Color'])
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(tex['ORM'].outputs['Color'], sep.inputs['Color'])
    nt.links.new(sep.outputs[1], b.inputs['Roughness'])
    nt.links.new(sep.outputs[2], b.inputs['Metallic'])
    nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(tex['Normal'].outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    if 'Emissive' in tex:
        nt.links.new(tex['Emissive'].outputs['Color'], b.inputs['Emission Color'])
        b.inputs['Emission Strength'].default_value = 6.0 if night else 0.0
    if 'Alpha' in tex:
        sep2 = nt.nodes.new('ShaderNodeSeparateColor')
        nt.links.new(tex['Alpha'].outputs['Color'], sep2.inputs['Color'])
        nt.links.new(sep2.outputs[0], b.inputs['Alpha'])
        try:
            m.surface_render_method = 'DITHERED'
        except AttributeError:
            m.blend_method = 'HASHED'


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'pad')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    preview.load_site(scene)
    for name in ('Pad', 'PadDecals'):
        textured(name, a.night)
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
