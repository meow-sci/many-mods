"""Views of the rover proving grounds for the look-and-refine loop, with real textures, and the terrain drawn from
proving_terrain's height map as a ground mesh. That mesh is PREVIEW ONLY: it never goes into proving.blend or the export
(the game makes the ground from the decal, proving_terrain.md). Renders to out/previews/proving/<view>[-night].png.

    blender --background --factory-startup --python proving_preview.py -- [--views a,b] [--night] [--res 1280] [--samples 16]
    blender ... --python proving_preview.py -- --lineup        the props of proving in a row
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
import proving_terrain as PT  # noqa: E402
import proving_track as T  # noqa: E402
from grounds_preview import textured  # noqa: E402

E = .9
LN = T.lines()


def _on(track, t, off=0.0, up=E):
    x, y, h = LN[track].at(t, off)
    return (x, y, T.gz(x, y) + up), h


def views():
    v = {}
    gx, gy = PT.P['gate']
    v['gate'] = ((-225.9, -247.4, 1.2), (-236.0, -258.3, 4.15), 28)
    v['gate-far'] = ((-210.0, -236.5, 1.35), (-236.0, -258.3, 4.15), 38)
    v['gate-exit'] = ((gx - 8.0, gy - 12.0, 1.2), (-236.0, -258.3, 4.15), 32)
    v['air'] = ((-160.0, -470.0, 150.0), (-300.0, -340.0, 0.0), 30)
    v['air-top'] = ((-300.0, -345.0, 420.0), (-300.0, -344.0, 0.0), 30)
    v['air-west'] = ((-470.0, -250.0, 70.0), (-320.0, -345.0, 0.0), 30)
    v['tent'] = ((-243.0, -280.0, E), (-252.0, -271.0, 1.2), 18)
    p, h = _on('main', T.START - 16.0, 1.0)
    v['start'] = (p, (p[0] + 20 * math.cos(h), p[1] + 20 * math.sin(h), p[2] + 1.5), 20)
    v['stand'] = ((-266.0, -288.4, T.gz(-266, -289) + .7 + E), (-262.0, -305.0, -.5), 18)
    p, h = _on('main', T.CHICANE[0] - 14.0, .5)
    v['chicane'] = (p, (p[0] + 20 * math.cos(h), p[1] + 20 * math.sin(h), p[2] - .3), 20)
    p, h = _on('inner', 4.0, 0.0)
    v['garden'] = (p, (p[0] + 20 * math.cos(h), p[1] + 20 * math.sin(h), p[2] - .5), 18)
    p, h = _on('inner', 30.0, 10.0, 3.0)
    q, _ = _on('inner', 30.0, 0.0, 0.0)
    v['garden-side'] = (p, q, 18)
    a, b = PT.LANE['start'], PT.LANE['end']
    v['hill-climb'] = ((a[0] - 9.0, a[1] + 1.5, T.gz(a[0] - 9, a[1]) + E), (b[0], b[1], T.gz(*b) + 1.0), 18)
    p, h = _on('outer', 4.0, 0.0)
    v['skills'] = (p, (p[0] + 20 * math.cos(h), p[1] + 20 * math.sin(h), p[2] - .4), 20)
    p, h = _on('main', 100.0, 0.0)
    v['hairpin-west'] = (p, (p[0] + 20 * math.cos(h), p[1] + 20 * math.sin(h), p[2] - .5), 20)
    p, h = _on('main', 0.0, 0.0)
    v['whoops'] = (p, (p[0] + 20 * math.cos(h), p[1] + 20 * math.sin(h), p[2] - .6), 22)
    c = PT.HILLS[1][1]
    v['summit'] = ((c[0] + 8.0, c[1] - 6.0, T.gz(c[0] + 8, c[1] - 6) + E), (c[0], c[1], T.gz(*c) + 2.0), 22)
    v['map-sign'] = ((-233.48, -262.4, E + .35), (-235.83, -264.46, 1.40), 30)
    return v


LINEUP = {
    'near': ((0.0, -7.5, 1.6), (0.0, 0.0, .5), 26),
    'kitten': ((-2.5, -3.0, E), (1.0, 1.0, .5), 20),
}


def ground():
    """The terrain as a mesh every 0.55 m inside the ellipse (and a little past it), coloured like dry sand and grit."""
    import numpy as np
    H = PT.grid()
    k = 4
    xs, ys, Hs = PT.XS[::k], PT.YS[::k], H[::k, ::k]
    X, Y = np.meshgrid(xs, ys)
    keep = PT.ellipse(X, Y) < 1.04
    idx = -np.ones(X.shape, int)
    idx[keep] = np.arange(keep.sum())
    verts = np.stack([X[keep], Y[keep], lay.TERRAIN + .004 + Hs[keep]], 1)
    faces = []
    n, m = X.shape
    for i in range(n - 1):
        row = idx[i]
        nxt = idx[i + 1]
        for j in range(m - 1):
            a, b, c, d = row[j], row[j + 1], nxt[j + 1], nxt[j]
            if min(a, b, c, d) >= 0:
                faces.append((a, b, c, d))
    me = bpy.data.meshes.new('proving_ground_preview')
    me.from_pydata(verts.tolist(), [], faces)
    me.shade_smooth() if hasattr(me, 'shade_smooth') else None
    mat = bpy.data.materials.new('proving_ground_preview')
    mat.use_nodes = True
    nt = mat.node_tree
    b = nt.nodes['Principled BSDF']
    tc = nt.nodes.new('ShaderNodeTexCoord')
    nz = nt.nodes.new('ShaderNodeTexNoise')
    nz.inputs['Scale'].default_value = .35
    nz.inputs['Detail'].default_value = 8.0
    nt.links.new(tc.outputs['Object'], nz.inputs['Vector'])
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].color = (.36, .27, .16, 1)
    ramp.color_ramp.elements[1].color = (.55, .44, .29, 1)
    nt.links.new(nz.outputs['Fac'], ramp.inputs['Fac'])
    nt.links.new(ramp.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = .95
    bump = nt.nodes.new('ShaderNodeBump')
    nz2 = nt.nodes.new('ShaderNodeTexNoise')
    nz2.inputs['Scale'].default_value = 40.0
    nt.links.new(tc.outputs['Object'], nz2.inputs['Vector'])
    nt.links.new(nz2.outputs['Fac'], bump.inputs['Height'])
    bump.inputs['Strength'].default_value = .25
    nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
    me.materials.append(mat)
    ob = bpy.data.objects.new('proving_ground_preview', me)
    bpy.context.scene.collection.objects.link(ob)
    print('PREVIEW ground mesh', len(verts), 'verts', flush=True)


def lineup():
    for c in list(bpy.data.objects):
        bpy.data.objects.remove(c)
    site = bpy.data.collections.new('Site')
    bpy.context.scene.collection.children.link(site)
    with bpy.data.libraries.load(str(lay.OUT / 'proving.blend'), link=False) as (src, dst):
        dst.objects = [n for n in src.objects if n.startswith('PreGameComplex_Prop_')]
    x = -6.0
    for ob in dst.objects:
        w = max(ob.dimensions.x, ob.dimensions.y, .4)
        ob.location = (x + w / 2, 0, 0)
        x += w + .3
        site.objects.link(ob)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--views')
    p.add_argument('--res', type=int, default=1280)
    p.add_argument('--samples', type=int, default=16)
    p.add_argument('--night', action='store_true')
    p.add_argument('--lineup', action='store_true')
    p.add_argument('--out', type=Path, default=lay.OUT / 'previews' / 'proving')
    a = p.parse_args(argv)
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    vs = LINEUP if a.lineup else views()
    if a.lineup:
        lineup()
    else:
        preview.load_site(scene)
    for name in materials.TABLE:
        if name != 'NetGlass':
            textured(name, a.night)
    # A zero glow alpha selects dusk in KSA. EEVEE otherwise multiplies the gate's diffuser RGB by zero.
    for image in bpy.data.images:
        if 'Emissive' in image.name:
            image.alpha_mode = 'CHANNEL_PACKED'
    cam = preview.stage(a, scene)
    if not a.lineup:
        ground()
    sc = bpy.context.scene
    sc.render.use_stamp = True
    for k in ('date', 'time', 'render_time', 'frame', 'camera', 'lens', 'scene', 'filename'):
        setattr(sc.render, f'use_stamp_{k}', False)
    sc.render.use_stamp_note = True
    sc.render.stamp_font_size = 22
    a.out.mkdir(parents=True, exist_ok=True)
    names = a.views.split(',') if a.views else list(vs)
    done = []
    for name in names:
        pos, target, lens = vs[name]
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
