"""Views of the grounds, the dish and the cart for the look-and-refine loop, with real textures (the rest of the site as
preview.py draws it). Renders to out/previews/grounds/<view>[-night].png and a sheet.

    blender --background --factory-startup --python grounds_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
    blender ... --python grounds_preview.py -- --lineup [--views near,far]      the props of grounds and cart in a row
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
from cart_model import R_WHEEL  # noqa: E402

E = .9
DC = lay.L['dish']['centre']
VIEWS = {
    'plaza-kitten': ((-262.0, -118.0, E), (-300.0, -80.0, 4.0), 18),
    'plaza-fountain': ((-240.0, -70.0, E), (-262.0, -95.0, 2.0), 20),
    'plaza-air': ((-180.0, -150.0, 60.0), (-262.0, -100.0, 0.0), 26),
    'parking-admin': ((-262.0, -66.0, E), (-252.0, -55.0, .5), 20),
    'road-kitten': ((-140.0, -66.0, E), (-95.0, -88.0, 1.0), 20),
    'road-air': ((-80.0, -60.0, 40.0), (-110.0, -100.0, 0.0), 28),
    'dish-path': ((-128.0, -190.0, E), (DC[0], DC[1], 26.0), 16),
    'dish-under': ((DC[0] + 18, DC[1] - 26, E), (DC[0], DC[1], 30.0), 14),
    'dish-far': ((DC[0] + 160, DC[1] + 140, 30.0), (DC[0], DC[1], 25.0), 35),
    'hut': ((DC[0] - 13, DC[1] - 7, E), (DC[0] - 22, DC[1] - 15, 1.5), 20),
    'dish-gate': ((DC[0] - 45, DC[1] + 2, E), (DC[0] - 20, DC[1] - 4, 3.0), 30),
    'aerial-south': ((-150.0, -420.0, 160.0), (-150.0, -150.0, 0.0), 30),
    'plaza-rings': ((-255.0, -95.0, E), (-290.0, -78.0, .5), 22),
    'junction': ((-224.0, -148.0, E), (-208.0, -172.0, .5), 22),
    'rocket': ((-218.0, -126.0, E), (-233.0, -140.0, 6.0), 24),
    'gates-air': ((-90.0, -170.0, 140.0), (-95.0, -285.0, 0.0), 32),
    'mc-to-pad': ((-292.0, -86.0, 16.0), (0.0, 14.0, 20.0), 40),
}
LINEUP = {
    'near': ((0.0, -6.5, 1.6), (0.0, 0.0, .5), 26),
    'kitten': ((-2.0, -2.5, E), (1.0, 1.0, .5), 20),
    'trees': ((0.0, -14.0, 1.5), (0.0, 14.0, 6.0), 20),
    'under': ((-7.0, 11.0, E), (-9.0, 14.0, 6.0), 14),
    'far': ((60.0, -300.0, 30.0), (0.0, 14.0, 5.0), 60),
    'cart': ((8.2, -2.6, 1.0), (6.0, 0.0, .65), 26),
    'cart-side': ((6.3, -6.5, .9), (6.0, 0.0, .6), 30),
    'cart-rear': ((3.4, 2.0, 1.2), (6.0, 0.0, .6), 28),
    'cart-parts': ((12.5, 0.0, 1.6), (9.5, 0.0, .4), 28),
}


def textured(name, night):
    """Image textures on one of our materials (all maps); emission only at night; alpha dithered, or cut at 0.5 (cutout)."""
    m = bpy.data.materials.get(materials.mat_id(name))
    if m is None:
        return
    nt = m.node_tree
    for n in list(nt.nodes):
        if n.type not in ('BSDF_PRINCIPLED', 'OUTPUT_MATERIAL'):
            nt.nodes.remove(n)
    b = nt.nodes['Principled BSDF']
    tex = {}
    if name == 'CoreFoil':
        # Optional decoded maps for previews only. The saved .blend keeps its gold proxy.
        paths = {key: HERE / 'out' / 'core-foil' / f'CoreSurfacesB_{suffix}.png'
                 for key, suffix in zip(materials.MAPS, ('Diffuse', 'Normal', 'PBR'))}
    else:
        paths = {key: lay.TEXTURES / f'{materials.tex_file(name, key)}.png' for key in materials.maps(name)}
    for which, path in paths.items():
        if not path.exists():
            return
        im = bpy.data.images.load(str(path), check_existing=True)
        if which not in ('Diffuse', 'Emissive'):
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
        if 'cutout' in materials.TABLE[name][6]:              # the game's cut-out: alpha under 0.5 gone, both sides drawn
            cut = nt.nodes.new('ShaderNodeMath')
            cut.operation = 'GREATER_THAN'
            cut.inputs[1].default_value = .5
            nt.links.new(sep2.outputs[0], cut.inputs[0])
            nt.links.new(cut.outputs[0], b.inputs['Alpha'])
            m.use_backface_culling = False
        else:
            nt.links.new(sep2.outputs[0], b.inputs['Alpha'])
        try:
            m.surface_render_method = 'DITHERED'
        except AttributeError:
            m.blend_method = 'HASHED'


def lineup():
    for c in list(bpy.data.objects):
        bpy.data.objects.remove(c)
    site = bpy.data.collections.new('Site')
    bpy.context.scene.collection.children.link(site)
    x = -7.0
    for m in ('grounds', 'cart'):
        blend = lay.OUT / f'{m}.blend'
        if not blend.exists():
            continue
        with bpy.data.libraries.load(str(blend), link=False) as (src, dst):
            dst.objects = [n for n in src.objects if n.startswith('PreGameComplex_Prop_')]
        for ob in dst.objects:
            tris = sum(len(f.vertices) - 2 for f in ob.data.polygons)
            fixed = {'_Cart': (6.0, 0.0), '_CartBlue': (6.0, 2.6), '_CartOrange': (6.0, -2.6),
                     '_CartBody': (9.5, 2.6), '_CartWheel': (9.5, -1.0), '_CartAxle': (9.5, -2.6)}
            key = '_' + ob.name.split('_')[-1]
            if key in fixed:
                ob.location = (*fixed[key], R_WHEEL if key == '_CartWheel' else 0.0)
            elif ob.name.endswith(('_Tree', '_TreePalm', '_TreeFar', '_TreePalmFar')):
                ob.location = {'_Tree': (-9.0, 14.0), '_TreePalm': (9.0, 14.0), '_TreeFar': (-26.0, 34.0),
                               '_TreePalmFar': (24.0, 34.0)}[key] + (0,)
            else:
                w = max(ob.dimensions.x, ob.dimensions.y, .5)
                ob.location = (x + w / 2, 0, 0)
                x += w + .3
            site.objects.link(ob)
            print('LINEUP', ob.name, tris, 'tris', flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--lineup', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'grounds')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    views = LINEUP if a.lineup else VIEWS
    if a.lineup:
        lineup()
    else:
        preview.load_site(scene)
    for name in materials.TABLE:
        if name != 'NetGlass':
            textured(name, a.night)
    cam = preview.stage(a, scene)
    sc = bpy.context.scene
    sc.render.use_stamp = True
    for k in ('date', 'time', 'render_time', 'frame', 'camera', 'lens', 'scene', 'filename'):
        setattr(sc.render, f'use_stamp_{k}', False)
    sc.render.use_stamp_note = True
    sc.render.stamp_font_size = 22
    a.out.mkdir(parents=True, exist_ok=True)
    names = a.views.split(',') if a.views else list(views)
    done = []
    for name in names:
        pos, target, lens = views[name]
        cam.location = pos
        cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = lens
        sc.render.stamp_note_text = name + (' night' if a.night else '')
        path = a.out / f'{"lineup-" if a.lineup else ""}{name}{"-night" if a.night else ""}.png'
        sc.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        print('RENDER', path, flush=True)
        done.append(path)
    if len(done) > 1:
        preview.sheet(done, a.out / f'sheet{"-lineup" if a.lineup else ""}{"-night" if a.night else ""}.png')


if __name__ == '__main__':
    main()
