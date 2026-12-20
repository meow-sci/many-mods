"""Judge tiling materials: each on a 12 m wall, a floor four tiles across and a 2 m sphere in daylight, a top-down view of
four by four tiles (repeat check), and its reference photograph beside them, in one sheet per material.

    blender --background --factory-startup --python surfaces/show.py -- [Name ...] [--dir out/surfaces/tiles1k]
            [--out out/surfaces/show] [--samples 32]

Textures come from --dir (default art/textures). Writes <out>/<Name>.png (the sheet) and prints its path.
"""
import argparse
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import common as C  # noqa: E402
from common import materials  # noqa: E402

REF = HERE.parents[1] / 'reference' / 'complex'
PHOTOS = {
    'CastConcrete': 'materials/cast-concrete-fine-aggregate.jpg',
    'FloorConcrete': 'materials/ground-concrete-exposed-aggregate.jpg',
    'PadConcrete': 'launch-pad/lc39b-pad-deck-and-trench-opening.jpg',
    'Firebrick': 'launch-pad/lc39b-flame-trench-walls-under-construction.jpg',
    'Paver': 'curved-steps-and-plaza/plaza-with-curved-seating-steps.jpg',
    'Asphalt': 'materials/asphalt-worn-cracked.jpg',
    'Kerb': 'curved-steps-and-plaza/concrete-plaza-steps-and-handrails.jpg',
    'Terrazzo': 'materials/terrazzo-with-divider-strip.jpg',
    'CarpetTile': 'offices-reception/cubicle-rows-carpet-tile.jpg',
    'PaintedWall': 'offices-reception/white-atrium-glass-balustrades.jpg',
    'WhiteSteel': 'amazon-spheres/spheres-interior-steel-node-close-up.jpg',
    'GreySteel': 'vab-and-vertical-integration/vab-high-bay-3-platforms-looking-up.jpg',
    'Grating': 'arched-steel-mezzanine/industrial-steel-mezzanine-deck-underside.jpg',
    'HazardStripe': 'curved-steps-and-plaza/curved-steps-with-nosing-stripes.jpg',
    'OakSlats': 'offices-reception/reception-desk-slatted-wood-wall.jpg',
    'CeilingPanel': 'offices-reception/cubicle-farm-wide.jpg',
    'RedSand': 'clean-room/perseverance-on-work-stand-system-test.jpg',
    'Ballast': 'materials/rail-on-concrete-sleeper-in-ballast.jpg',
    'RailSteel': 'materials/rail-steel-crossing-frog-rusty.jpg',
    'Glass': 'materials/curved-glazing-reflections.jpg',
    'Lawn': 'curved-steps-and-plaza/round-memorial-plaza-and-steps-aerial.jpg',
}
W, H = 640, 400


def material(name, tex_dir):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    uvn = nt.nodes.new('ShaderNodeUVMap')

    def img(which, colour):
        t = nt.nodes.new('ShaderNodeTexImage')
        path = tex_dir / f'{materials.tex_name(name, which)}.png'
        if not path.exists():
            path = tex_dir / f'{materials.tex_file(name, which)}.png'
        t.image = bpy.data.images.load(str(path))
        t.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
        nt.links.new(uvn.outputs[0], t.inputs['Vector'])
        return t
    nt.links.new(img('Diffuse', True).outputs['Color'], b.inputs['Base Color'])
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(img('ORM', False).outputs['Color'], sep.inputs[0])
    nt.links.new(sep.outputs[1], b.inputs['Roughness'])
    nt.links.new(sep.outputs[2], b.inputs['Metallic'])
    nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(img('Normal', False).outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs[0], b.inputs['Normal'])
    if materials.blended(name):
        nt.links.new(img('Alpha', False).outputs['Color'], b.inputs['Alpha'])
    return m


def plane(name, corners, uvs, mat):
    me = bpy.data.meshes.new(name)
    me.from_pydata(corners, [], [(0, 1, 2, 3)])
    uv = me.uv_layers.new()
    for i, lp in enumerate(me.loops):
        uv.data[i].uv = uvs[lp.vertex_index]
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def scene(samples):
    s = bpy.context.scene
    s.render.engine = 'CYCLES'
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
    s.cycles.device = 'GPU'
    s.cycles.samples = samples
    s.cycles.use_denoising = True
    s.render.resolution_x, s.render.resolution_y = W, H
    s.view_settings.view_transform = 'AgX'
    world = bpy.data.worlds.new('w')
    s.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes['Background']
    bg.inputs[0].default_value = (.55, .68, .9, 1)          # a clear sky's light, about a fifth of the sun's
    bg.inputs[1].default_value = .6
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.energy = 3.5
    sun.data.angle = math.radians(.6)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-25))
    s.collection.objects.link(sun)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    s.collection.objects.link(cam)
    s.camera = cam
    return s, cam


def look(cam, pos, target, lens):
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = lens


def render(s, path):
    s.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(str(path))
    a = np.empty(im.size[0] * im.size[1] * 4, np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(im.size[1], im.size[0], 4)[::-1, :, :3]


def photo(rel):
    p = REF / rel
    if not p.exists():
        return np.zeros((H, W, 3), np.float32)
    im = bpy.data.images.load(str(p))
    w, h = im.size
    k = min(W / w, H / h)
    im.scale(max(1, int(w * k)), max(1, int(h * k)))
    a = np.empty(im.size[0] * im.size[1] * 4, np.float32)
    im.pixels.foreach_get(a)
    a = a.reshape(im.size[1], im.size[0], 4)[::-1, :, :3]
    out = np.zeros((H, W, 3), np.float32)
    out[:a.shape[0], :a.shape[1]] = a
    return out


def show(name, tex_dir, out, samples):
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    s, cam = scene(samples)
    t = materials.tile(name)
    m = material(name, tex_dir)
    F = max(12.0, 4 * t)                                     # floor: four tiles across at least
    plane('Floor', [(0, 0, 0), (F, 0, 0), (F, F, 0), (0, F, 0)], {0: (0, 0), 1: (F / t, 0), 2: (F / t, F / t), 3: (0, F / t)}, m)
    plane('Wall', [(0, F, 0), (12, F, 0), (12, F, 12), (0, F, 12)], {0: (0, 0), 1: (12 / t, 0), 2: (12 / t, 12 / t), 3: (0, 12 / t)}, m)
    bpy.ops.mesh.primitive_uv_sphere_add(radius=1.0, location=(4.5, F - 4, 1.0), segments=64, ring_count=32)
    sph = bpy.context.active_object
    for lp in sph.data.uv_layers[0].data:
        lp.uv = (lp.uv[0] * 2 * math.pi / t, lp.uv[1] * math.pi / t)
    bpy.ops.object.shade_smooth()
    sph.data.materials.append(m)
    if materials.blended(name):
        m.surface_render_method = 'BLENDED' if hasattr(m, 'surface_render_method') else m.blend_method
    shots = []
    look(cam, (1.0, F - 12.5, 1.6), (6.0, F, 3.0), 24)
    shots.append(render(s, out / f'{name}-eye.png'))
    look(cam, (F / 2, F / 2, F * 1.15), (F / 2, F / 2 + .01, 0), 35)
    shots.append(render(s, out / f'{name}-top.png'))
    look(cam, (4.5, F - 6.2, 1.6), (4.5, F - 4, 1.0), 50)
    shots.append(render(s, out / f'{name}-sphere.png'))
    shots.append(photo(PHOTOS.get(name, '')))
    sheet = np.concatenate([np.concatenate(shots[:2], 1), np.concatenate(shots[2:], 1)], 0)
    C.write_png(out / f'{name}.png', sheet)
    print('SHEET', out / f'{name}.png', flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('names', nargs='*')
    a.add_argument('--dir', default='')
    a.add_argument('--out', default=str(C.OUT / 'show'))
    a.add_argument('--samples', type=int, default=32)
    a = a.parse_args(argv)
    tex_dir = Path(a.dir).resolve() if a.dir else C.TEXTURES
    out = Path(a.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    for name in a.names or [n for n in materials.TABLE if materials.is_tiling(n)]:
        show(name, tex_dir, out, a.samples)


main()
