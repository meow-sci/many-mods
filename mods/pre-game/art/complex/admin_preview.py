"""Views of Mission Control (module admin) for the look-and-refine loop, and a sheet of its props.

    blender --background --factory-startup --python admin_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
    blender --background --factory-startup --python admin_preview.py -- --props

Loads the site as preview.py does. While the shared atlases (Props, Screens, Signs, Foliage) are still placeholders, it
paints preview stand-ins from materials.CELLS (a colour per material cell, simple patterns for pictures), so the faces on
cells read; screens and signs glow. Renders to out/previews/admin/<view>[-night].png and a sheet."""
import argparse
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout as lay  # noqa: E402
import materials  # noqa: E402
import preview  # noqa: E402

A = lay.ADMIN
F0 = lay.FLOOR
MZ = lay.L['admin']['mezzanine']
Z = MZ['z']
E = .9


def views():
    v = {
        'entrance': (A.site(44, 4, F0 + E), A.site(0, 0, 10), 18),
        'reception': (A.site(26, -3, F0 + E), A.site(10, 0, 3.5), 20),
        'floor-emblem': (A.site(38, -3, F0 + 10), A.site(31, 0, F0), 20),
        'desk': (A.site(19.5, 5, F0 + E), A.site(14, -2, .6), 22),
        'lounge': (A.site(4, 12, F0 + E), A.site(14, 26, 1.0), 20),
        'coffee': (A.site(20, 14, F0 + E), A.site(8, 24, 1.0), 22),
        'atrium-up': (A.site(30, -6, F0 + E), A.site(-10, 0, 30), 16),
        'ribs': (A.site(16, 8, F0 + E), A.site(-6, -4, 9), 16),
        'ribs-side': (A.site(6, -30, F0 + E), A.site(-10, 6, 8), 16),
        'stair-foot': (A.site(14, -26, F0 + E), A.polar(38, math.radians(-110), 6), 18),
        'stair-on': (A.polar(38, math.radians(-100), 5.6 + E), A.polar(38, math.radians(-125), 12), 18),
        'offices': (A.site(-6, -1, F0 + E), A.site(-36, -1, F0 + 1.5), 20),
        'cubes': (A.site(-12, 13, F0 + E), A.site(-26, 4, F0 + .5), 22),
        'meeting': (A.site(-18, 12, F0 + E), A.site(-11, 19, F0 + 1.0), 22),
        'under-deck': (A.site(-8, -16, F0 + E), A.site(-30, 10, 12), 16),
        'mc-front': (A.site(MZ['frontU'] - 1.0, 0, Z + E), A.site(60, 0, Z), 22),
        'mc-room': (A.site(-3, 24, Z + 3.5), A.site(-16, -2, Z + .5), 18),
        'mc-tiers': (A.site(-5.0, -16, Z + E), A.site(-18, 6, Z + 1.5), 18),
        'mc-seat': (A.site(-19.5, 3, Z + 1.8 + 1.0), A.site(60, 0, Z - 2), 20),
        'mc-to-vab': (A.site(-14, 6, Z + .9 + 1.0), lay.VAB.site(0, 0, 14), 20),
        'mc-back': (A.site(-30, -8, Z + E), A.site(-20, 6, Z + 1.2), 18),
        'gallery-vab': (A.polar(38.5, math.radians(80), Z + E), lay.VAB.site(0, 0, 20), 20),
        'deck-air': (A.site(30, -30, 30), A.site(-18, 4, 12), 22),
        'section': (A.site(40, -2, 20), A.site(-20, 0, 9), 26),
        'garden': (A.site(26, 4, F0 + E), A.site(36, 16, 3.0), 18),
        'garden-right': (A.site(24, -8, F0 + E), A.site(38, -22, 3.5), 18),
        'basin': (A.site(36.5, -5, F0 + E), A.site(41, -11, F0), 22),
        'living-wall': (A.site(8, 18, F0 + E), A.site(3, 31, 2.6), 18),
        'exhibit': (A.site(20, 4.5, F0 + E), A.site(20, 13, 1.0), 20),
        'deck-edge': (A.site(14, -16, F0 + E), A.site(-2, -20, 12), 16),
        'banks-back': (A.site(32, 3, F0 + E), A.site(11, 0, 20), 20),
        'fd-office': (A.site(-12, 20, Z + E), A.site(-24, 28, Z + 1.0), 20),
        'backroom': (A.site(-6, -20, Z + E), A.site(-14, -31, Z + .8), 20),
        'cube-farm': (A.site(-7, -2, F0 + 1.6), A.site(-20, 20, F0 + .3), 20),
        'nap': (A.site(-28, 13, F0 + E), A.site(-33, 18, F0 + .2), 24),
    }
    return v


# -- stand-ins for the shared atlases ------------------------------------------------------------------------------------------------
COLOURS = {
    'Oak': '#b88a58', 'DarkWood': '#5a3a24', 'Plywood': '#d2b48a', 'WhitePlastic': '#e8e8e4', 'GreyPlastic': '#8c8f92',
    'BlackPlastic': '#1d1e20', 'BeigePlastic': '#cfc6ae', 'Laminate': '#d9d8d2', 'FabricBlue': '#3a5a8c', 'FabricGrey': '#9a9a96',
    'FabricRed': '#9c2a2a', 'FabricGreen': '#6f8a62', 'FabricMustard': '#c99a2e', 'FabricCharcoal': '#3a3b3e', 'Leather': '#2a2422',
    'CarpetEdge': '#5a5048', 'Paper': '#f2efe6', 'Cardboard': '#a8825a', 'Corkboard': '#b58a5a', 'BrushedSteel': '#b8bcbe',
    'BrushedAluminium': '#c8cacc', 'PaintedWhiteMetal': '#ecebe6', 'PaintedGreyMetal': '#7e8388', 'PaintedBlueMetal': '#25386a',
    'PaintedGreenMetal': '#4c7a4a', 'Chrome': '#d8dadc', 'Brass': '#b8963c', 'SafetyYellow': '#e0b020', 'SafetyRed': '#b02020',
    'SafetyOrange': '#e06a1a', 'SafetyBlue': '#1d4fa0', 'Rubber': '#202020', 'Ceramic': '#f0eee8', 'Terracotta': '#b0603a',
    'Soil': '#3a2a1e', 'PropConcrete': '#a6a29a', 'AcousticFoam': '#55585c', 'SuitWhite': '#e6e6e0', 'SuitOrange': '#e06a1a',
    'NetMesh': '#151515', 'Mattress': '#3a4f80', 'Towel': '#f2f2ee', 'Bark': '#5a4a3a', 'PalmTrunk': '#7a6a52',
    'ScreenOff': '#0a0c10', 'LampGlow': '#fff6e0', 'Keyboard': '#2a2b2e', 'Whiteboard': '#f4f4f0',
}


def _hex(h):
    return [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]


def paint_cell(px, size, name, cell, atlas):
    u0, v0, u1, v1 = cell.rect
    x0, x1, y0, y1 = int(u0 * size), int(u1 * size), int(v0 * size), int(v1 * size)
    w, h = x1 - x0, y1 - y0
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    fx, fy = xx / max(w, 1), yy / max(h, 1)
    rng = np.random.default_rng(abs(hash(name)) % 2 ** 32)
    img = np.empty((h, w, 4), np.float32)
    img[..., 3] = 1
    if name in COLOURS:
        base = np.array(_hex(COLOURS[name]))
    elif atlas == 'Screens':
        base = np.array([.03, .06, .12])
    elif atlas == 'Signs':
        base = np.array([.12, .2, .32])
    elif atlas == 'Foliage':
        base = np.array([.18, .32, .12])
    else:
        base = np.array([.8, .8, .78])
    img[..., :3] = base
    if atlas == 'Screens':
        hue = rng.uniform(0, 1, 3) * .6 + .3
        lines = (np.sin(fy * rng.uniform(20, 60)) > .85) | (np.abs(fx - .5 - .3 * np.sin(fy * 9 + rng.uniform(0, 6))) < .01)
        blocks = (np.floor(fx * 6) + np.floor(fy * 4)) % 3 == 0
        img[..., :3] += lines[..., None] * hue * .9 + blocks[..., None] * hue * .12
        if name == 'Countdown':
            img[..., :3] = [.02, .02, .02]
            img[(np.abs(fy - .5) < .25) & ((fx * 8) % 1 < .7), :3] = [1, .15, .1]
        if name == 'Clocks':
            img[..., :3] = [.02, .02, .02]
            img[(np.abs(fy - .5) < .2) & ((fx * 3) % 1 < .8) & ((fx * 18) % 1 < .7), :3] = [1, .2, .1]
    elif atlas == 'Signs':
        if name == 'Emblem':
            r = np.hypot(fx - .5, fy - .5)
            img[..., :3] = [.95, .95, .92]
            img[r < .48, :3] = [.08, .16, .4]
            img[(r < .44) & (r > .4), :3] = [.95, .75, .2]
            img[(r < .22), :3] = [.95, .95, .92]
            img[(np.abs(fx - .5) < .04) & (fy > .2) & (fy < .8), :3] = [.9, .3, .2]
            img[r > .5, 3] = 1
        else:
            img[..., :3] = [.1, .12, .14]
            img[(np.abs(fy - .5) < .18) & (fx > .08) & (fx < .92) & ((fx * 14) % 1 < .75), :3] = [.95, .95, .9]
    elif atlas == 'Foliage':
        blob = np.zeros((h, w), bool)
        for _ in range(14):
            cx, cy, rr = rng.uniform(.15, .85), rng.uniform(.15, .85), rng.uniform(.08, .22)
            blob |= ((fx - cx) / rr) ** 2 + ((fy - cy) / (rr * .55)) ** 2 < 1
        img[..., :3] = base * (1 + .3 * np.sin(fx * 40)[..., None])
        img[..., 3] = blob
        if name == 'Flowers':
            dots = blob & (rng.random((h, w)) > .93)
            img[dots, :3] = [.9, .2, .2]
    else:
        if name == 'PrintedPaper':
            img[(fy * 30 % 1 < .3) & (fx > .1) & (fx < .9) & (fy < .85), :3] = .35
        elif name == 'StickyNotes':
            for k, c in enumerate(([.95, .9, .3], [.95, .5, .7], [.5, .9, .5], [.4, .7, .95])):
                m = (np.floor(fx * 2) + 2 * np.floor(fy * 2)) == k
                img[m, :3] = c
        elif name == 'PhotoFrame':
            img[..., :3] = [.1, .1, .1]
            img[(fx > .12) & (fx < .88) & (fy > .12) & (fy < .88), :3] = [.5, .6, .75]
            img[np.hypot(fx - .5, fy - .45) < .2, :3] = [.85, .55, .25]
        elif name in ('ControlPanel', 'Buttons', 'Gauges', 'Connectors', 'Labels'):
            img[..., :3] = [.12, .13, .15]
            on = ((fx * 12) % 1 < .5) & ((fy * 6) % 1 < .5)
            col = rng.uniform(.2, 1, (6, 12, 3))
            idx = (np.minimum((fy * 6).astype(int), 5), np.minimum((fx * 12).astype(int), 11))
            img[on, :3] = col[idx][on]
        elif name == 'Keyboard':
            img[((fx * 18) % 1 < .8) & ((fy * 6) % 1 < .75), :3] = [.32, .33, .35]
        elif name in ('Vents',):
            img[(fy * 16) % 1 < .5, :3] = .2
        elif name == 'Whiteboard':
            img[np.abs(np.hypot((fx - .4) * 1.6, fy - .5) - .3) < .006, :3] = [.1, .3, .7]
            img[(fy * 10 % 1 < .05) & (fx > .7), :3] = [.7, .1, .1]
        elif name in ('EmblemPatch', 'MugPrint'):
            r = np.hypot(fx - .5, fy - .5)
            img[r < .45, :3] = [.1, .2, .5]
            img[(r < .45) & (r > .38), :3] = [.95, .75, .2]
        elif name == 'BookSpines':
            img[..., :3] = rng.uniform(.1, .8, (1, 24, 3))[:, (fx[0] * 24).astype(int)][0][None, :, :]
        elif name == 'HazardBands':
            img[((fx + fy) * 4) % 1 < .5, :3] = [.9, .7, .1]
            img[((fx + fy) * 4) % 1 >= .5, :3] = [.05, .05, .05]
        if cell.metres:
            img[..., :3] *= (1 + .08 * rng.standard_normal((h, w)))[..., None]
            if name in ('Oak', 'DarkWood', 'Plywood'):
                img[..., :3] *= (1 + .12 * np.sin(fy * 60 + 3 * np.sin(fx * 7)))[..., None]
    px[y0:y1, x0:x1] = np.clip(img, 0, 1)


def stand_in(atlas):
    size = 1024
    px = np.zeros((size, size, 4), np.float32)
    px[..., 3] = 1
    for name, cell in materials.CELLS[atlas].items():
        paint_cell(px, size, name, cell, atlas)
    img = bpy.data.images.new(f'{atlas}StandIn', size, size, alpha=True)
    img.pixels = px.ravel()
    img.pack()
    return img


def dress_atlases(night):
    stand = {}
    for m in list(bpy.data.materials):
        atlas = next((x for x in materials.SHARED_ATLASES if m.name.split('.')[0] == materials.mat_id(x)), None)
        if atlas is None or not m.use_nodes:
            continue
        diff = lay.TEXTURES / f'{materials.tex_file(atlas, "Diffuse")}.png'
        real = diff.exists() and bpy.data.images.load(str(diff), check_existing=True).size[0] > materials.PLACEHOLDER
        nt = m.node_tree
        b = nt.nodes['Principled BSDF']
        tex = nt.nodes.new('ShaderNodeTexImage')
        if not real and atlas not in stand:
            stand[atlas] = stand_in(atlas)
        tex.image = bpy.data.images.load(str(diff), check_existing=True) if real else stand[atlas]
        tex.interpolation = 'Closest' if not real else 'Linear'
        nt.links.new(tex.outputs['Color'], b.inputs['Base Color'])
        if atlas in ('Screens', 'Signs'):
            nt.links.new(tex.outputs['Color'], b.inputs['Emission Color'])
            b.inputs['Emission Strength'].default_value = 3.0 if night else 1.2
        if atlas == 'Foliage':
            nt.links.new(tex.outputs['Alpha'], b.inputs['Alpha'])
            try:
                m.surface_render_method = 'DITHERED'
            except AttributeError:
                m.blend_method = 'HASHED'


def props_scene():
    """Every admin prop in a row in an empty scene, lit, for a close look."""
    import kit
    blend = lay.OUT / 'admin.blend'
    with bpy.data.libraries.load(str(blend), link=False) as (src, dst):
        dst.objects = [n for n in src.objects if n.startswith('PreGameComplex_Prop_')]
    obs = [o for o in dst.objects if o is not None]
    big = [o for o in obs if o.dimensions.z > .4 or max(o.dimensions) > .9]
    small = [o for o in obs if o not in big]
    col = bpy.context.scene.collection
    for i, o in enumerate(big):
        o.location = ((i % 5) * 2.4, (i // 5) * 2.4, 0)
        col.objects.link(o)
    for i, o in enumerate(small):
        o.location = ((i % 7) * .7, -2.0 - (i // 7) * .7, 0)
        col.objects.link(o)
    x, xs = 4 * 2.4, 6 * .7
    floor = bpy.data.meshes.new('floor')
    floor.from_pydata([(-5, -10, 0), (20, -10, 0), (20, 10, 0), (-5, 10, 0)], [], [(0, 1, 2, 3)])
    col.objects.link(bpy.data.objects.new('floor', floor))
    return x, xs


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--props', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'admin')
    a = p.parse_args(argv)
    a.out.mkdir(parents=True, exist_ok=True)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    if a.props:
        for o in list(bpy.data.objects):
            bpy.data.objects.remove(o)
        xb, xs = props_scene()
        dress_atlases(False)
        cam = preview.stage(a, {'lights': []})
        sc = bpy.context.scene
        shots = {'props-big': ((xb / 2, -5.5, 3.4), (xb / 2, 1.2, .2), 24), 'props-small': ((xs / 2, -4.6, 1.5), (xs / 2, -2.4, 0.0), 26)}
        for n in ('Console', 'Chair', 'TheatreSeat', 'Cubicle'):
            o = bpy.data.objects.get(f'PreGameComplex_Prop_{n}')
            if o:
                c = o.location
                shots[f'prop-{n}'] = ((c.x - 1.6, c.y - 1.2, .9), (c.x, c.y, .4), 35)
    else:
        preview.load_site(scene)
        dress_atlases(a.night)
        cam = preview.stage(a, scene)
        sc = bpy.context.scene
        shots = views()
    sc.render.use_stamp = True
    for k in ('date', 'time', 'render_time', 'frame', 'camera', 'lens', 'scene', 'filename'):
        setattr(sc.render, f'use_stamp_{k}', False)
    sc.render.use_stamp_note = True
    sc.render.stamp_font_size = 22
    names = a.views.split(',') if a.views else list(shots)
    done = []
    for name in names:
        pos, target, lens = shots[name]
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
        preview.sheet(done, a.out / f'sheet{"-night" if a.night else ""}{"-props" if a.props else ""}.png')


if __name__ == '__main__':
    main()
