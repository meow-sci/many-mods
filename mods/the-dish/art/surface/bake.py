"""Bake The Dish's atlases (Tower, Machinery, Cabin, and the loose parts of Reflector) from out/the-dish.blend.

Every material slot named <Set>_<Surface> is swapped for a procedural material (SURFACES below: paint, render, rubber,
glass with grime in the crevices, rain streaks, worn edges) and baked with Cycles into the set's UV atlas:
out/textures/<Set>_{Diffuse,Normal,ORM}.png, plus Tower_Emissive.png for the lit windows. The reflector's panels come
from reflector.py and are laid under the baked loose parts here. steel.py's texture tiles and needs no bake.

    blender --background --factory-startup out/the-dish.blend --python surface/bake.py -- [--sets Tower,Cabin]
            [--size 4096] [--samples 16]
"""
import argparse
import sys
import time
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from common import srgb_hex, write_png  # noqa: E402

OUT = HERE.parent / 'out' / 'textures'
SETS = {
    'Tower': ['TheDish_Tower'],
    'Machinery': ['TheDish_Turret', 'TheDish_Hub'],
    'Cabin': ['TheDish_FocusCabin'],
    'Reflector': ['TheDish_Reflector'],
}

# The parts that move together. Baked occlusion only holds within a group, so the other groups are hidden while it bakes.
RIGID = [{'TheDish_Tower'}, {'TheDish_Turret'}, {'TheDish_Hub', 'TheDish_Reflector', 'TheDish_BackStructure', 'TheDish_FocusCabin'}]

# base, second tone, grime colour (sRGB); rough, metal; amounts: mottle, streak, crevice, edge wear, rust; bump (m), bump scale
D = dict(base='#909090', alt=None, grime='#4d473f', rough=.6, metal=0, mottle=.35, streak=.3, crevice=.5, edge=.0,
         rust=0., bump=.002, scale=3.0, emit=0.)
SURFACES = {
    'Render': dict(base='#9b7255', alt='#876349', grime='#54392a', rough=.92, mottle=.55, streak=.42, crevice=.45,
                   bump=.006, scale=22),
    'WindowReveal': dict(base='#dcd9d0', alt='#cbc7bc', rough=.7, mottle=.3, streak=.2, crevice=.55),
    'Glass': dict(base='#3c4a4a', alt='#55686a', rough=.12, mottle=.5, streak=.05, crevice=.1, bump=0, emit=1.),
    'Blind': dict(base='#7fa5a6', alt='#8fb0ae', rough=.8, mottle=.2, streak=0, crevice=.2, emit=.35),
    'RedPaint': dict(base='#8a2029', alt='#74242a', rough=.55, mottle=.4, streak=.2, crevice=.4, edge=.3, rust=.2),
    'Concrete': dict(base='#8f8b84', alt='#7c786f', rough=.9, mottle=.6, streak=.45, crevice=.5, bump=.004, scale=14),
    'GreySteel': dict(base='#7e8284', alt='#6f7375', rough=.5, metal=.35, mottle=.45, streak=.4, crevice=.5, edge=.35,
                      rust=.35),
    'GreyPlate': dict(base='#9a9c9f', alt='#888b8f', grime='#4b4741', rough=.55, metal=.15, mottle=.5, streak=.5,
                      crevice=.45, edge=.35, rust=.14, bump=.003, scale=1.6),
    'WhiteDoor': dict(base='#d6d6d2', alt='#c6c5bf', rough=.5, mottle=.25, streak=.3, crevice=.5, edge=.2, rust=.1),
    'DarkRubber': dict(base='#26272a', alt='#34353a', grime='#57534c', rough=.85, mottle=.4, streak=.3, crevice=.2),
    'GearSteel': dict(base='#4a4b4d', alt='#38383a', grime='#1f1c19', rough=.4, metal=.75, mottle=.5, streak=.3,
                      crevice=.7, edge=.6, rust=.25),
    'WhitePaint': dict(base='#d9d7d0', alt='#cbc8bf', grime='#7b7364', rough=.5, mottle=.35, streak=.45, crevice=.45,
                       edge=.1, rust=.3),
    'DarkTray': dict(base='#33363b', alt='#42464b', rough=.6, metal=.3, mottle=.4, streak=.2, crevice=.3, edge=.3),
    'FeedWindow': dict(base='#9d938c', alt='#8c837e', rough=.45, mottle=.5, streak=.1, crevice=.4),
    'RedLight': dict(base='#b01818', alt='#8e1010', rough=.2, mottle=.2, streak=0, crevice=.1, bump=0),
    'Stiffener': dict(base='#b5b0a4', alt='#9e998d', rough=.6, metal=.2, mottle=.5, streak=.2, crevice=.3),
    'Mat': dict(base='#1d1e20', alt='#2b2c2e', grime='#5c564c', rough=.95, mottle=.5, streak=.2, crevice=.2),
    'WalkwayMat': dict(base='#1d1e20', alt='#2b2c2e', grime='#5c564c', rough=.95, mottle=.5, streak=.2, crevice=.2),
    'Track': dict(base='#5d5a56', alt='#494643', rough=.45, metal=.7, mottle=.5, streak=.3, crevice=.6, edge=.5, rust=.5),
    'Door': dict(base='#7c1c26', alt='#651a22', rough=.5, mottle=.4, streak=.25, crevice=.4, edge=.2),
    'DarkInterior': dict(base='#1f2123', alt='#2a2c2e', rough=.9, mottle=.3, streak=.1),
    'Deck': dict(base='#45474a', alt='#37393c', rough=.85, metal=.1, mottle=.5, streak=.1, edge=.4, rust=.4),
    'DarkGrey': dict(base='#55585c', alt='#474a4e', rough=.6, metal=.2, mottle=.5, streak=.3, edge=.4, rust=.3),
    'CreamPlate': dict(base='#c8bfa8', alt='#b3aa95', grime='#5a5145', rough=.6, mottle=.5, streak=.6, crevice=.6, edge=.2,
                       rust=.3),
    'SlotDark': dict(base='#45484c', alt='#38393c', rough=.8, mottle=.5, streak=.5, crevice=.6, rust=.2),
    'Seam': dict(base='#a39f95', alt='#8f8b81', rough=.65, mottle=.3, streak=.3, crevice=.3),
    'DarkGlass': dict(base='#20272c', alt='#2c343a', rough=.12, mottle=.3, streak=.05, crevice=.1, bump=0),
    'Grating': dict(base='#63676b', alt='#54585b', rough=.75, metal=.4, mottle=.4, streak=.1, edge=.3, rust=.3),
    'Lamp': dict(base='#e6e3d6', rough=.3, mottle=.1, streak=.1, crevice=.3, emit=1.),
    'Lattice': dict(base='#d6d4cd', alt='#c3c0b7', grime='#746b5c', rough=.5, mottle=.4, streak=.2, crevice=.3, rust=.35),
    'Hatch': dict(base='#9fa09b', alt='#8c8d89', rough=.6, metal=.2, mottle=.4, streak=.1, crevice=.5, edge=.3),
    'Equipment': dict(base='#b9bab6', alt='#a5a6a3', rough=.55, metal=.1, mottle=.4, streak=.3, crevice=.5, edge=.2, rust=.2),
    'Black': dict(base='#1b1b1c', alt='#242425', rough=.8),
}
PANELS = ('SolidPanel', 'Perforated70s', 'Perforated2003', 'BackSolid', 'Back70s', 'Back2003')


def linear(code):
    c = srgb_hex(code)
    return (*np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4).tolist(), 1)


def preset(name):
    surface = name.split('_', 1)[1].split('.')[0]
    if surface not in SURFACES and surface not in PANELS:
        print('NO PRESET for', name, '- using plain grey plate')
    p = dict(D, **SURFACES.get(surface, {}))
    p['alt'] = p['alt'] or p['base']
    return p


class Nodes:
    """Terse node building: every helper returns an output socket."""

    def __init__(self, mat):
        mat.use_nodes = True
        self.t = mat.node_tree
        self.t.nodes.clear()

    def new(self, kind, inputs=(), **props):
        n = self.t.nodes.new('ShaderNode' + kind)
        for k, v in props.items():
            setattr(n, k, v)
        for key, value in dict(inputs).items():
            if isinstance(value, bpy.types.NodeSocket):
                self.t.links.new(value, n.inputs[key])
            else:
                n.inputs[key].default_value = value
        return n

    def math(self, op, a, b=0., c=0., clamp=False):
        return self.new('Math', {0: a, 1: b, 2: c}, operation=op, use_clamp=clamp).outputs[0]

    def ramp(self, x, lo, hi):
        return self.new('MapRange', {'Value': x, 'From Min': lo, 'From Max': hi}, interpolation_type='SMOOTHSTEP').outputs[0]

    def mix(self, f, a, b):
        n = self.new('Mix', data_type='RGBA')
        for socket, value in ((n.inputs[0], f), (n.inputs[6], a), (n.inputs[7], b)):
            if isinstance(value, bpy.types.NodeSocket):
                self.t.links.new(value, socket)
            else:
                socket.default_value = value
        return n.outputs[2]

    def noise(self, vector, scale, detail=4., rough=.55):
        return self.new('TexNoise', {'Vector': vector, 'Scale': scale, 'Detail': detail, 'Roughness': rough}).outputs[0]


def build(mat, p):
    """Returns {'Diffuse','ORM','Emissive'} colour sockets and the BSDF (carrying the bump) of one procedural surface."""
    n = Nodes(mat)
    pos = n.new('NewGeometry').outputs['Position']
    nrm = n.new('NewGeometry').outputs['Normal']
    up = n.new('SeparateXYZ', {0: nrm}).outputs[2]
    side = n.math('SUBTRACT', 1., n.math('ABSOLUTE', up), clamp=True)
    stretched = n.new('VectorMath', {0: pos, 1: (5., 5., .22)}, operation='MULTIPLY').outputs[0]
    broad = n.noise(pos, .55, 5.)
    middle = n.noise(pos, p['scale'], 6.)
    streaks = n.math('MULTIPLY', n.ramp(n.noise(stretched, 1.3, 5., .6), .48, .74), side)
    ao = n.new('AmbientOcclusion', {'Distance': .9}, samples=16).outputs['AO']
    crevice = n.math('SUBTRACT', 1., n.ramp(ao, .25, .95))
    bevel = n.new('Bevel', {'Radius': .02}, samples=6).outputs[0]
    edge = n.ramp(n.math('SUBTRACT', 1., n.new('VectorMath', {0: bevel, 1: nrm}, operation='DOT_PRODUCT').outputs['Value']),
                  .015, .12)
    edge = n.math('MULTIPLY', edge, n.ramp(n.noise(pos, 2.5, 4.), .42, .62))

    col = n.mix(n.math('MULTIPLY', n.ramp(n.math('ADD', n.math('MULTIPLY', broad, .65), n.math('MULTIPLY', middle, .35)),
                                          .36, .66), min(1., p['mottle'] * 1.8)), linear(p['base']), linear(p['alt']))
    dirt = n.math('ADD', n.math('MULTIPLY', streaks, p['streak']),
                  n.math('MULTIPLY', crevice, n.math('MULTIPLY', n.ramp(middle, .2, .7), p['crevice'])), clamp=True)
    col = n.mix(n.math('MULTIPLY', dirt, .85), col, linear(p['grime']))
    rust = n.math('MULTIPLY', n.ramp(n.math('ADD', n.math('MULTIPLY', n.noise(pos, 4.5, 6., .7), .8),
                                            n.math('MULTIPLY', crevice, .22)), .58, .68), p['rust'])
    col = n.mix(rust, col, linear('#6e4229'))
    worn = n.math('MULTIPLY', edge, p['edge'])
    col = n.mix(worn, col, linear('#c4c4c0' if p['metal'] < .5 else '#b9babc'))

    rough = n.math('ADD', n.math('ADD', p['rough'], n.math('MULTIPLY', dirt, .18)), n.math('MULTIPLY', rust, .25), clamp=True)
    metal = n.math('MULTIPLY', p['metal'], n.math('SUBTRACT', 1., n.math('ADD', dirt, rust), clamp=True), clamp=True)
    orm = n.new('CombineColor', {0: n.math('ADD', .35, n.math('MULTIPLY', ao, .65)), 1: rough, 2: metal}).outputs[0]
    emit = n.new('CombineColor', {0: p['emit'], 1: p['emit'], 2: p['emit']}).outputs[0]
    bump = n.new('Bump', {'Height': n.math('MULTIPLY', middle, p['bump']), 'Distance': 1., 'Strength': 1.}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump}).outputs[0]
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours={'Diffuse': col, 'ORM': orm, 'Emissive': emit}, shader=shader, emission=emission, out=out,
                target=target)


def cycles(samples):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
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
    scene.cycles.device = 'GPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 12
    scene.view_settings.view_transform = 'Standard'
    return scene


def pixels(image, size):
    a = np.empty(size * size * 4, np.float32)
    image.pixels.foreach_get(a)
    return a.reshape(size, size, 4)[::-1]


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def bake_set(name, size):
    objects = [bpy.data.objects[o] for o in SETS[name] if o in bpy.data.objects]
    if name == 'Reflector':          # the panels come from reflector.py: bake only the loose parts, off the disc
        objects = [loose_parts(objects[0])]
    built = {}
    for o in objects:
        for slot in o.material_slots:
            if slot.material and slot.material.name not in built:
                built[slot.material.name] = build(slot.material, preset(slot.material.name))
    passes = ['Diffuse', 'ORM', 'Normal'] + (['Emissive'] if name == 'Tower' else [])
    results = {}
    for which in passes:
        image = bpy.data.images.new(f'bake_{name}_{which}', size, size, alpha=True, float_buffer=True, is_data=True)
        image.generated_color = (0, 0, 0, 0)
        for b in built.values():
            b['target'].image = image
            links = b['nodes'].t.links
            if which == 'Normal':
                links.new(b['shader'], b['out'].inputs['Surface'])
            else:
                links.new(b['colours'][which], b['emission'].inputs['Color'])
                links.new(b['emission'].outputs[0], b['out'].inputs['Surface'])
        for i, o in enumerate(objects):
            isolate(o)
            bpy.ops.object.select_all(action='DESELECT')
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
            t = time.time()
            bpy.ops.object.bake(type='NORMAL' if which == 'Normal' else 'EMIT', use_clear=i == 0, margin=12)
            print(f'BAKE {name} {which} {o.name} {time.time() - t:.1f}s', flush=True)
        results[which] = pixels(image, size)
        bpy.data.images.remove(image)

    covered = results['Diffuse'][..., :3].sum(-1, keepdims=True) > 0   # no surface is pure black
    neutral = {'Diffuse': (.45, .45, .45), 'ORM': (1, .7, 0), 'Normal': (.5, .5, 1), 'Emissive': (0, 0, 0)}
    under = {}
    if name == 'Reflector':
        for which in passes:
            panel = bpy.data.images.load(str(OUT / f'Reflector_Panels_{which}.png'))
            panel.colorspace_settings.name = 'Non-Color'
            assert panel.size[0] == size, 'run reflector.py at the same size'
            under[which] = pixels(panel, size)[..., :3]
    for which, a in results.items():
        rgb = to_srgb(a[..., :3]) if which == 'Diffuse' else a[..., :3]
        rgb = np.where(covered, rgb, under.get(which, np.array(neutral[which], np.float32)))
        write_png(OUT / f'{name}_{which}.png', rgb)


def isolate(baked):
    source = baked.name.split('.')[0]
    group = next(g for g in RIGID if source in g)
    for o in bpy.data.objects:
        if o.type == 'MESH':
            # A loose-parts copy lies on its original, which would occlude it fully.
            o.hide_render = o is not baked and (o.name not in group or o.name == source)


def loose_parts(obj):
    """A copy of the reflector without its panel faces (front and back share the disc projection)."""
    import bmesh
    copy = obj.copy()
    copy.data = obj.data.copy()
    bpy.context.scene.collection.objects.link(copy)
    drop = {i for i, s in enumerate(copy.material_slots) if s.material.name.split('_', 1)[1].split('.')[0] in PANELS}
    bm = bmesh.new()
    bm.from_mesh(copy.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in drop], context='FACES')
    bm.to_mesh(copy.data)
    bm.free()
    return copy


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('--sets', default=','.join(SETS))
    a.add_argument('--size', type=int, default=4096)
    a.add_argument('--samples', type=int, default=16)
    a = a.parse_args(argv)
    OUT.mkdir(parents=True, exist_ok=True)
    cycles(a.samples)
    for name in a.sets.split(','):
        bake_set(name, a.size)


main()
