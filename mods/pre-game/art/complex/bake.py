"""Bake a module's own atlas (Builds, Machines, Cart, Dish, Pad ...) from named surfaces, as The Dish does.

    # in m_<module>.py: a piece or prop on a module atlas names its surfaces; faces without one get 'Default'
    with M.piece('Crane', 'Machines') as s:
        with s.surface('YellowPaint'): s.box(...)
        with s.surface('HazardPaint'): s.box(...)
        with s.surface('StencilGrey'): s.box(...)        # 'NO STEP' stencilled in a sparse grid

    ./make.ps1 -Module vab -Stage model                 # kit.build -> bake.unwrap: one packed UV layout per atlas
    blender --background --factory-startup out/vab.blend --python bake.py -- [--atlas Machines] [--size 4096] [--samples 32]
    blender --background --factory-startup --python bake.py -- --example        # the example object, out/surfaces/bake-example/

How it works
* Surfaces live in surfaces/library.py (40-odd: paints, stencilled paints, hazard paint, galvanised, stainless, rusty
  steel, cast iron, aluminium, chrome, copper, brass, tread plate, perforated, grille, panel plates, rubbers, plastics,
  concrete, wood, canvas, gold and silver foil, solar cells, carbon fibre, insulation, circuit board, dark glass, lamps,
  screens, soot, paint). Each is a Cycles node tree over object coordinates in metres: base and second tone in broad
  mottling, grime in crevices (ambient occlusion), worn edges (bevel normal against the true normal), rust blooms, rain
  streaks down vertical faces, patterns and stencilled text, a bump.
* kit.build calls unwrap() for every piece and prop whose faces name surfaces: smart projection and one packing over all
  objects of the same atlas (texel density even over the module), so the model stage fixes the UVs and the bake can run
  later, again and again, from out/<module>.blend; the bake never saves the .blend.
* Pieces that move (`moves=`) bake apart from the rest: occlusion never crosses a moving joint.
* Maps: Diffuse (sRGB), Normal (OpenGL, tangent space), ORM, and Emissive (alpha 1 always, 0 after dusk: surfaces with
  emit='night') and Alpha where materials.TABLE asks for them, written to art/textures/Complex_<Atlas>_<Map>.png.
  Empty texels are filled by growing the islands (dilate), so mips never pull in black.

A module atlas belongs to one module (two modules packing the same atlas would overwrite each other).
"""
import argparse
import math
import sys
import time
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE / 'surfaces'))
import layout  # noqa: E402
import materials  # noqa: E402
import library  # noqa: E402

LAYER = 'surface'


# -- marking faces (kit: s.surface) -----------------------------------------------------------------------------------------------
class surface:
    """`with bake.surface(s, 'YellowPaint'):` names the surface of every face the block adds to kit Shape s."""

    def __init__(self, shape, name):
        assert name in library.SURFACES, f'unknown surface {name}: add it to surfaces/library.py'
        self.s, self.index = shape, library.NAMES.index(name) + 1

    def __enter__(self):
        bm = self.s.bm
        self.lay = bm.faces.layers.int.get(LAYER) or bm.faces.layers.int.new(LAYER)   # before remembering faces
        self.before = set(bm.faces)
        return self.s

    def __exit__(self, *exc):
        if exc[0] is None:
            bm = self.s.bm
            lay = bm.faces.layers.int.get(LAYER)
            for f in bm.faces:
                if f not in self.before:
                    f[lay] = self.index
        return False


# -- UVs ---------------------------------------------------------------------------------------------------------------------------
def unwrap(objects, margin=.004):
    """Smart-project every object that names surfaces and pack each atlas's objects together (deterministic)."""
    groups = {}
    for o in objects:
        if o.type == 'MESH' and LAYER in o.data.attributes and o.data.materials:
            groups.setdefault(o.data.materials[0].name, []).append(o)
    seen = set()
    for mat, objs in groups.items():
        objs = [o for o in objs if o.data.name not in seen]
        seen.update(o.data.name for o in objs)
        if not objs:
            continue
        view = bpy.context.view_layer
        for o in bpy.context.scene.objects:
            o.select_set(False)
        for o in objs:
            if not o.data.uv_layers:
                o.data.uv_layers.new(name='UVMap')
            o.select_set(True)
        view.objects.active = objs[0]
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=margin, area_weight=0.0,
                                 correct_aspect=True, scale_to_bounds=False)
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.pack_islands(udim_source='CLOSEST_UDIM', rotate=True, margin_method='FRACTION', margin=margin,
                                shape_method='CONCAVE')
        bpy.ops.object.mode_set(mode='OBJECT')
        print(f'UNWRAP {mat}: {len(objs)} objects', flush=True)


# -- nodes -------------------------------------------------------------------------------------------------------------------------
def lin(code):
    c = [int(code[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return (*[x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c], 1)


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

    def add(self, *xs, clamp=False):
        out = xs[0]
        for x in xs[1:]:
            out = self.math('ADD', out, x, clamp=clamp)
        return out

    def mul(self, a, b, clamp=False):
        return self.math('MULTIPLY', a, b, clamp=clamp)

    def sub(self, a, b, clamp=False):
        return self.math('SUBTRACT', a, b, clamp=clamp)

    def ramp(self, x, lo, hi):
        return self.new('MapRange', {'Value': x, 'From Min': lo, 'From Max': hi}, interpolation_type='SMOOTHSTEP').outputs[0]

    def mix(self, f, a, b):
        n = self.new('Mix', data_type='RGBA', clamp_factor=True)
        for socket, value in ((n.inputs[0], f), (n.inputs[6], a), (n.inputs[7], b)):
            if isinstance(value, bpy.types.NodeSocket):
                self.t.links.new(value, socket)
            else:
                socket.default_value = value
        return n.outputs[2]

    def lerp(self, f, a, b):
        return self.add(self.mul(self.sub(1., f), a), self.mul(f, b))

    def noise(self, vector, scale, detail=4., rough=.55):
        return self.new('TexNoise', {'Vector': vector, 'Scale': scale, 'Detail': detail, 'Roughness': rough}).outputs[0]

    def vec(self, x, y, z=0.):
        return self.new('CombineXYZ', {0: x, 1: y, 2: z}).outputs[0]

    def xyz(self, v):
        n = self.new('SeparateXYZ', {0: v})
        return n.outputs[0], n.outputs[1], n.outputs[2]

    def near_int(self, x):
        """Distance of x to the nearest integer, 0..0.5."""
        return self.math('ABSOLUTE', self.sub(self.math('FRACT', self.add(x, .5)), .5))


def planar(n, obj, nrm):
    """2D coordinates (a, b) in metres on the plane the face mostly faces: (x, y) up, (y, z) east-west, (x, z) north-south."""
    x, y, z = n.xyz(obj)
    ax, ay, az = (n.math('ABSOLUTE', c) for c in n.xyz(nrm))
    wz = n.mul(n.math('GREATER_THAN', az, ax), n.math('GREATER_THAN', az, ay))
    wx = n.mul(n.sub(1., wz), n.math('GREATER_THAN', ax, ay))
    wy = n.sub(n.sub(1., wz), wx)
    a = n.add(n.mul(wz, x), n.mul(wx, y), n.mul(wy, x))
    b = n.add(n.mul(wz, y), n.mul(wx, z), n.mul(wy, z))
    return a, b


def reading_sign(n, nrm):
    """+1 or -1 per face: multiplies planar()'s `a` so that text reads left to right seen from outside the face."""
    nx, ny, nz = n.xyz(nrm)
    ax, ay, az = (n.math('ABSOLUTE', c) for c in (nx, ny, nz))
    wz = n.mul(n.math('GREATER_THAN', az, ax), n.math('GREATER_THAN', az, ay))
    wx = n.mul(n.sub(1., wz), n.math('GREATER_THAN', ax, ay))
    wy = n.sub(n.sub(1., wz), wx)
    return n.add(wz, n.mul(wx, n.math('SIGN', nx)), n.mul(wy, n.mul(n.math('SIGN', ny), -1.)))


_STENCILS = {}


def stencil_image(text):
    """A repeating tile with `text` once (white on black), for the stencil mask; tile = 1.6 x text width, 4 x height."""
    if text in _STENCILS:
        return _STENCILS[text]
    import draw
    h = 96
    w_text = max(64, int(draw.glyph_tris(text, 'bold')[1] * h))
    W, H = int(w_text * 1.6) // 4 * 4 + 4, h * 4
    c = draw.Canvas(W, H, (0, 0, 0, 1))
    c.text(text, W / 2, H * .62, h, (1, 1, 1, 1), font='bold', align='center')
    img = bpy.data.images.new(f'stencil_{text}', W, H, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color'          # before the pixels: changing it regenerates a new image's buffer
    img.pixels.foreach_set(np.ascontiguousarray(c.img[::-1]).ravel())
    img.pack()
    _STENCILS[text] = (img, W / H)
    return _STENCILS[text]


def build(mat, p):
    """The surface's nodes. Returns the colour sockets (Diffuse, ORM, Emissive, Alpha), the shader with the bump, and the
    nodes the bake rewires."""
    n = Nodes(mat)
    obj = n.new('TexCoord').outputs['Object']
    geo = n.new('NewGeometry')
    nrm = geo.outputs['True Normal']
    up = n.xyz(nrm)[2]
    side = n.sub(1., n.math('ABSOLUTE', up), clamp=True)
    x, y, z = n.xyz(obj)
    a, b = planar(n, obj, nrm)

    # masks from the shape
    ao = n.new('AmbientOcclusion', {'Distance': .6}, samples=16).outputs['AO']
    crevice = n.sub(1., n.ramp(ao, .25, .95))
    bevel = n.new('Bevel', {'Radius': .012}, samples=8).outputs[0]
    curv = n.sub(1., n.new('VectorMath', {0: bevel, 1: nrm}, operation='DOT_PRODUCT').outputs['Value'])
    edge = n.mul(n.ramp(curv, .01, .1), n.ramp(n.noise(obj, 3., 5., .6), .4, .62))

    broad = n.noise(obj, .6, 5.)
    middle = n.noise(obj, p['scale'], 6.)
    stretched = n.new('VectorMath', {0: obj, 1: (5., 5., .2)}, operation='MULTIPLY').outputs[0]
    streaks = n.mul(n.ramp(n.noise(stretched, 1.4, 5., .6), .5, .76), side)
    height = n.mul(middle, p['bump'])

    col = n.mix(n.mul(n.ramp(n.add(n.mul(broad, .65), n.mul(middle, .35)), .36, .66), min(1., p['mottle'] * 1.8)),
                lin(p['base']), lin(p['alt']))
    rough = n.add(p['rough'], n.mul(n.sub(n.noise(obj, 9., 3.), .5), p['rough_var'] * 2))
    metal = p['metal']

    # patterns
    s = p['pattern_size']
    pat = p['pattern']
    if pat == 'plates':
        seam = n.ramp(n.math('MINIMUM', n.near_int(n.math('DIVIDE', a, s)), n.near_int(n.math('DIVIDE', b, s))), .006 / s, .002 / s)
        col = n.mix(n.mul(seam, .6), col, lin(p['grime']))
        height = n.sub(height, n.mul(seam, .002))
    elif pat == 'tread':
        u = n.sub(n.math('FRACT', n.math('DIVIDE', n.add(a, b), s * 2)), .5)
        v = n.sub(n.math('FRACT', n.math('DIVIDE', n.sub(a, b), s)), .5)
        alt_cell = n.math('FRACT', n.mul(n.math('FLOOR', n.math('DIVIDE', n.sub(a, b), s)), .5))
        u2 = n.lerp(n.math('GREATER_THAN', alt_cell, .25), u, n.sub(n.math('FRACT', n.math('DIVIDE', n.sub(b, a), s * 2)), .5))
        lozenge = n.ramp(n.add(n.mul(n.math('ABSOLUTE', u2), .8), n.mul(n.math('ABSOLUTE', v), 2.2)), .5, .38)
        height = n.add(height, n.mul(lozenge, .0015))
        rough = n.sub(rough, n.mul(lozenge, .12))
    elif pat == 'perforated':
        d = n.math('SQRT', n.add(n.math('POWER', n.near_int(n.math('DIVIDE', a, s)), 2.), n.math('POWER', n.near_int(n.math('DIVIDE', b, s)), 2.)))
        hole = n.ramp(d, .3, .26)
        col = n.mix(hole, col, lin('#0d0d0e'))
        height = n.sub(height, n.mul(hole, .002))
    elif pat == 'slots':
        slot = n.mul(n.ramp(n.near_int(n.math('DIVIDE', b, s)), .22, .18), n.ramp(n.near_int(n.math('DIVIDE', a, s * 6)), .42, .38))
        col = n.mix(slot, col, lin('#070707'))
        height = n.sub(height, n.mul(slot, .003))
    elif pat == 'ribs':
        rib = n.math('SINE', n.mul(n.math('DIVIDE', n.add(a, b), s), math.tau))
        height = n.add(height, n.mul(rib, .0008))
    elif pat == 'hazard':
        band = n.math('GREATER_THAN', n.math('FRACT', n.math('DIVIDE', n.add(a, b), s * 2)), .5)
        col = n.mix(band, col, lin('#1b1b1b'))
    elif pat == 'weave':
        ca = n.math('FRACT', n.math('DIVIDE', a, s))
        cb = n.math('FRACT', n.math('DIVIDE', b, s))
        check = n.math('GREATER_THAN', n.math('FRACT', n.mul(n.add(n.math('FLOOR', n.math('DIVIDE', a, s)),
                                                                     n.math('FLOOR', n.math('DIVIDE', b, s))), .5)), .25)
        thread = n.lerp(check, n.math('SINE', n.mul(ca, math.pi)), n.math('SINE', n.mul(cb, math.pi)))
        col = n.mix(n.mul(check, .35), col, lin(p['alt']))
        height = n.add(height, n.mul(thread, .0004))
    elif pat == 'cells':
        bus = n.ramp(n.math('MINIMUM', n.near_int(n.math('DIVIDE', a, s)), n.near_int(n.math('DIVIDE', b, s))), .02, .012)
        finger = n.mul(n.ramp(n.near_int(n.math('DIVIDE', b, .0025)), .08, .04), .35)
        col = n.mix(n.add(bus, finger, clamp=True), col, lin('#b9bcc0'))
        metal = n.lerp(bus, metal, .9)
    elif pat == 'crinkle':
        # Creased foil: Voronoi facets (two sizes) on warped coordinates, each a plane tilted its own way, so the baked
        # normals glint facet by facet; a tone and roughness per facet.
        warp = n.new('TexNoise', {'Vector': obj, 'Scale': .7 / s, 'Detail': 2.}).outputs['Color']
        q = n.new('VectorMath', {0: obj, 1: n.new('VectorMath', {0: warp, 1: (s * .6,) * 3}, operation='MULTIPLY').outputs[0]},
                  operation='ADD').outputs[0]
        tone = None
        for scale, tilt in ((1 / s, .3), (2.7 / s, .12)):
            vor = n.new('TexVoronoi', {'Vector': q, 'Scale': scale}, feature='F1')
            rel = n.new('VectorMath', {0: q, 1: vor.outputs['Position']}, operation='SUBTRACT').outputs[0]
            tilt_dir = n.new('VectorMath', {0: vor.outputs['Color'], 1: (.5, .5, .5)}, operation='SUBTRACT').outputs[0]
            h = n.new('VectorMath', {0: rel, 1: tilt_dir}, operation='DOT_PRODUCT').outputs['Value']
            height = n.add(height, n.mul(h, tilt))
            if tone is None:
                tone = n.xyz(vor.outputs['Color'])[0]
        col = n.mix(n.mul(n.ramp(tone, .2, .8), p['mottle']), col, lin(p['alt']))
        rough = n.add(rough, n.mul(n.sub(tone, .5), .12))
    elif pat == 'grain':
        grain = n.new('TexWave', {'Vector': n.vec(n.mul(a, .15), n.add(b, n.mul(n.noise(obj, 2., 3.), .08))), 'Scale': 40.,
                                  'Distortion': 4., 'Detail': 3.}, wave_type='BANDS', bands_direction='Y').outputs['Fac']
        col = n.mix(n.mul(grain, .45), col, lin(p['grime']))
    elif pat == 'strata':
        # sedimentary rock: beds pattern_size thick in object z, wavy and uneven, each its own tone between base and alt,
        # a dark parting at each bed's foot, and pale dust settled on faces that look up
        zz = n.add(z, n.mul(n.noise(obj, .35, 2.), s * .9))
        beds = n.math('DIVIDE', zz, s)
        tone = n.new('TexWhiteNoise', {'Vector': n.vec(n.math('FLOOR', beds), 0., 0.)}, noise_dimensions='3D').outputs['Value']
        col = n.mix(n.mul(tone, .8), col, lin(p['alt']))
        parting = n.ramp(n.math('FRACT', beds), .12, 0.)
        col = n.mix(n.mul(parting, .6), col, lin(p['grime']))
        height = n.sub(height, n.mul(parting, .004))
        settled = n.mul(n.ramp(up, .4, .8), n.ramp(n.noise(obj, 2.5, 4.), .3, .6))
        col = n.mix(n.mul(settled, .8), col, lin('#cbb791'))
        rough = n.add(rough, n.mul(settled, .05))

    # stencilled text in a sparse grid (one in three tiles)
    if p['stencil']:
        img, aspect = stencil_image(p['stencil'])
        th = p['stencil_size'] * 4
        tu, tv = n.math('DIVIDE', n.mul(a, reading_sign(n, nrm)), th * aspect), n.math('DIVIDE', b, th)
        tex = n.new('TexImage', {'Vector': n.vec(n.math('FRACT', tu), n.math('FRACT', tv))}, image=img, interpolation='Cubic')
        tile = n.new('TexWhiteNoise', {'Vector': n.vec(n.math('FLOOR', tu), n.math('FLOOR', tv))}, noise_dimensions='3D').outputs['Value']
        mark = n.mul(n.mul(tex.outputs['Color'], n.math('GREATER_THAN', tile, .45)), n.ramp(n.noise(obj, 25., 3.), .08, .3))
        col = n.mix(mark, col, lin(p['stencil_colour']))
        rough = n.add(rough, n.mul(mark, .05))

    # dirt, rust, wear
    dirt = n.add(n.mul(streaks, p['streak']), n.mul(crevice, n.mul(n.ramp(middle, .2, .7), p['crevice'])), clamp=True)
    if p.get('low'):                            # dust and splash along the lower edge, fading up to low_height (object z)
        low = n.mul(n.ramp(z, p.get('low_height', .4), 0.), n.ramp(n.noise(obj, 2.5, 4.), .25, .65))
        dirt = n.add(dirt, n.mul(low, p['low']), clamp=True)
    col = n.mix(n.mul(dirt, .8), col, lin(p['grime']))
    rust = n.mul(n.ramp(n.add(n.mul(n.noise(obj, 4.5, 6., .7), .8), n.mul(crevice, .25), n.mul(streaks, .15)), .6, .7), p['rust'])
    col = n.mix(rust, col, lin('#6a3f26'))
    worn = n.mul(edge, p['edge'])
    col = n.mix(worn, col, lin(p['edge_colour']))
    rough = n.add(rough, n.mul(dirt, .15), n.mul(rust, .3), n.mul(worn, -.1), clamp=True)
    if p.get('scuff'):                          # handling: fine smudges, and a polish where paws and hands rest (faces up)
        smudge = n.sub(n.noise(obj, 35., 3., .6), .5)
        polish = n.mul(n.math('MAXIMUM', up, 0.), n.ramp(n.noise(obj, 6., 3.), .45, .7))
        rough = n.add(rough, n.mul(smudge, .35 * p['scuff']), n.mul(polish, -.18 * p['scuff']), clamp=True)
    if p['edge'] and p['metal'] < .5:          # bare steel shows through paint: metallic there
        metal = n.add(metal, n.mul(worn, .8), clamp=True)
    # light wear by default (art.md "Wear"), strength p['wear']: smudges and fine scratches in the roughness, small chips
    # on edges, dust on faces that look up; on steel faint rust runs and oil. Nothing large: big stains are decals.
    w = p['wear']
    if w:
        rough = n.add(rough, n.mul(n.sub(n.noise(obj, 14., 3., .6), .5), .2 * w), clamp=True)
        sparse = n.ramp(n.noise(obj, 2.2, 3.), .45, .62)
        scratch = n.math('MAXIMUM', n.ramp(n.noise(n.vec(n.mul(a, 90.), n.mul(b, 2.5)), 1., 2.), .66, .7),
                         n.ramp(n.noise(n.vec(n.mul(a, 2.5), n.mul(b, 90.)), 1., 2.), .66, .7))
        scratch = n.mul(n.mul(scratch, sparse), min(1., w))
        steel = p['metal'] >= .5
        rough = n.add(rough, n.mul(scratch, -.18 if steel else .06), clamp=True)
        col = n.mix(n.mul(scratch, .15), col, lin('#d8d8d4'))
        chip = n.mul(n.mul(n.ramp(curv, .02, .08), n.ramp(n.noise(obj, 22., 4., .65), .64, .7)), min(1., .6 * w))
        col = n.mix(chip, col, lin(library.BARE if not steel else '#3c3a37'))
        if not steel:
            metal = n.add(metal, n.mul(chip, .7), clamp=True)
        rough = n.add(rough, n.mul(chip, -.08), clamp=True)
        dust = n.mul(n.mul(n.math('MAXIMUM', up, 0.), n.ramp(n.noise(obj, 3.5, 4.), .4, .75)), .25 * w)
        col = n.mix(dust, col, lin('#9d968a'))
        rough = n.add(rough, n.mul(dust, .25), clamp=True)
        if steel or p['edge'] or p['rust']:  # steel, bare or under paint
            runs = n.mul(n.ramp(n.noise(n.new('VectorMath', {0: obj, 1: (30., 30., .6)}, operation='MULTIPLY').outputs[0], 1., 3.), .72, .8),
                         n.mul(side, n.ramp(n.noise(obj, 1.5, 3.), .55, .7)))
            col = n.mix(n.mul(runs, .3 * w), col, lin('#7a4a2e'))
            oil = n.mul(n.ramp(n.noise(obj, 6., 3., .6), .7, .76), .2 * w)
            col = n.mix(oil, col, lin('#26241f'))
            rough = n.add(rough, n.mul(oil, -.15), clamp=True)
    metal = n.mul(metal, n.sub(1., n.add(dirt, rust), clamp=True), clamp=True)
    height = n.add(height, n.mul(rust, .0004))

    orm = n.new('CombineColor', {0: n.add(.3, n.mul(ao, .7)), 1: rough, 2: metal}).outputs[0]
    glow = p['emit']
    e = 1. if glow == 'night' else float(glow)
    emit = n.mix(0., lin('#000000'), col) if not e else n.mix(e, lin('#000000'), col)
    emit_alpha = 0. if glow == 'night' else 1.
    alpha = n.new('CombineColor', {0: p['alpha'], 1: p['alpha'], 2: p['alpha']}).outputs[0]
    bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1.}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': metal})
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    target = n.new('TexImage')
    n.t.nodes.active = target
    ea = n.new('CombineColor', {0: emit_alpha, 1: emit_alpha, 2: emit_alpha}).outputs[0]
    return dict(nodes=n, colours={'Diffuse': col, 'ORM': orm, 'Emissive': emit, 'EmissiveAlpha': ea, 'Alpha': alpha},
                shader=shader.outputs[0], emission=emission, out=out, target=target)


# -- baking ------------------------------------------------------------------------------------------------------------------------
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
    scene.view_settings.view_transform = 'Standard'
    return scene


def pixels(image, size):
    a = np.empty(size * size * 4, np.float32)
    image.pixels.foreach_get(a)
    return a.reshape(size, size, 4)[::-1]


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def dilate(maps, covered, px=24):
    """Grow every map out of the baked islands into empty texels (one margin for all objects)."""
    m = covered.copy()
    maps = {k: a.copy() for k, a in maps.items()}
    shifts = [(-1, 0), (1, 0), (0, -1), (0, 1)]
    for _ in range(px):
        cnt = sum(np.roll(m, sh, (0, 1)).astype(np.float32) for sh in shifts)
        grow = ~m & (cnt > 0)
        if not grow.any():
            break
        for k, a in maps.items():
            acc = sum(np.roll(a * m[..., None], sh, (0, 1)) for sh in shifts)
            a[grow] = acc[grow] / cnt[grow][:, None]
        m |= grow
    return maps, m


def assign_surfaces(objs, atlas):
    """Give each object one material slot per surface it uses (procedural); returns {surface: built}."""
    import bmesh
    built = {}
    for o in objs:
        attr = o.data.attributes[LAYER]
        idx = np.zeros(len(o.data.polygons), np.int32)
        attr.data.foreach_get('value', idx)
        used = sorted(set(idx.tolist()))
        o.data.materials.clear()
        slot = {}
        for k in used:
            name = library.NAMES[k - 1] if k > 0 else 'Default'
            key = f'{atlas}_{name}'
            if key not in built:
                m = bpy.data.materials.new(key)
                built[key] = build(m, library.get(name))
                built[key]['material'] = m
            slot[k] = len(o.data.materials)
            o.data.materials.append(built[key]['material'])
        o.data.polygons.foreach_set('material_index', np.array([slot[k] for k in idx], np.int32))
    return built


def bake_atlas(atlas, objs, size, out_dir=None, groups=None):
    """Bake objs (sharing atlas UVs) into the atlas maps. groups: lists of object names baked apart (moving parts)."""
    built = assign_surfaces(objs, atlas)
    want = materials.maps(atlas) if atlas in materials.TABLE else ('Diffuse', 'Normal', 'ORM', 'Emissive', 'Alpha')
    passes = ['Diffuse', 'ORM', 'Normal'] + [w for w in ('Emissive', 'Alpha') if w in want]
    if 'Emissive' in want:
        passes.append('EmissiveAlpha')
    groups = groups or [[o.name for o in objs]]
    results = {}
    for which in passes:
        image = bpy.data.images.new(f'bake_{atlas}_{which}', size, size, alpha=True, float_buffer=True, is_data=True)
        image.generated_color = (0, 0, 0, 0)
        for b in built.values():
            b['target'].image = image
            links = b['nodes'].t.links
            if which == 'Normal':
                links.new(b['shader'], b['out'].inputs['Surface'])
            else:
                links.new(b['colours'][which], b['emission'].inputs['Color'])
                links.new(b['emission'].outputs[0], b['out'].inputs['Surface'])
        first = True
        for g in groups:
            for o in bpy.data.objects:
                if o.type == 'MESH':
                    o.hide_render = o.name not in g
            for o in objs:
                if o.name not in g:
                    continue
                bpy.ops.object.select_all(action='DESELECT')
                o.select_set(True)
                bpy.context.view_layer.objects.active = o
                t = time.time()
                bpy.ops.object.bake(type='NORMAL' if which == 'Normal' else 'EMIT', use_clear=first, margin=0)
                first = False
                print(f'BAKE {atlas} {which} {o.name} {time.time() - t:.1f}s', flush=True)
        results[which] = pixels(image, size)
        bpy.data.images.remove(image)
    for o in bpy.data.objects:
        o.hide_render = False
    covered = results['ORM'][..., 0] > 0
    rgb = {k: v[..., :3] for k, v in results.items()}
    rgb, _ = dilate(rgb, covered)
    neutral = {'Diffuse': (.45, .45, .45), 'ORM': (1, .6, 0), 'Normal': (.5, .5, 1), 'Emissive': (0, 0, 0), 'Alpha': (1, 1, 1),
               'EmissiveAlpha': (1, 1, 1)}
    filled = dilate({'m': covered[..., None].astype(np.float32)}, covered)[1]
    maps = {}
    for which in passes:
        a = np.where(filled[..., None], rgb[which], np.array(neutral[which], np.float32))
        if which in ('Diffuse', 'Emissive'):
            a = to_srgb(a)
        maps[which] = a
    if 'Emissive' in maps:
        maps['Emissive'] = np.concatenate([maps['Emissive'], maps.pop('EmissiveAlpha')[..., :1]], -1)
    if 'Alpha' in maps:
        maps['Alpha'] = maps['Alpha'][..., 0]
    import common
    out_dir = Path(out_dir) if out_dir else common.TEXTURES
    for which, a in maps.items():
        path = out_dir / f'{materials.tex_name(atlas, which)}.png'
        common.write_png(path, a)
        print('WROTE', path.name, flush=True)
    return maps


def bake_module(atlas_filter, size, samples):
    meta = __import__('json').loads(bpy.data.texts['complex_meta'].as_string())
    cycles(samples)
    sources = {p['object'] for p in meta['pieces'] + meta['props']}
    objs = [o for o in bpy.data.objects if o.name in sources and o.type == 'MESH'
            and LAYER in o.data.attributes and o.data.materials]
    by_atlas = {}
    for o in objs:
        atlas = o.data.materials[0].name.replace('PreGameComplex_', '').split('.')[0]
        by_atlas.setdefault(atlas, []).append(o)
    moving = {}
    for p in meta['pieces']:
        moving.setdefault(p.get('moves') or '', []).append(p['object'])
    for atlas, os_ in by_atlas.items():
        if atlas_filter and atlas not in atlas_filter:
            continue
        names = {o.name for o in os_}
        groups = [[n for n in g if n in names] for g in moving.values()]
        props = [o.name for o in os_ if o.name not in {n for g in groups for n in g}]
        groups = [g for g in groups if g] + [[n] for n in props]
        bake_atlas(atlas, os_, size or materials.TABLE[atlas][1], groups=groups)


# -- the example ----------------------------------------------------------------------------------------------------------------------
def example(size, samples):
    """A machine on a plinth, a tank, a rusty beam, a hose drum and a panel: bakes, then renders the result."""
    import kit
    import common
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    out = common.OUT / 'bake-example'
    out.mkdir(parents=True, exist_ok=True)
    s = kit.Mesh()
    with surface(s, 'Concrete'):
        s.box((-1.6, -1.2, 0), (1.6, 1.2, .3))
    with surface(s, 'YellowPaint'):
        s.box((-1.2, -.8, .3), (.6, .8, 1.5))
    with surface(s, 'StencilYellow'):
        s.box((-1.25, -.6, .5), (-1.2, .6, 1.3))
    with surface(s, 'HazardPaint'):
        s.box((-1.3, -.9, 1.5), (.7, .9, 1.62))
    with surface(s, 'Grille'):
        s.box((-.2, -.82, .5), (.4, -.8, 1.2))
    with surface(s, 'TreadPlate'):
        s.box((.6, -1.1, .3), (1.5, 1.1, .36))
    with surface(s, 'WhitePaint'):
        s.cylinder((1.05, 0, .36), (1.05, 0, 2.6), .42, 24)
    with surface(s, 'StencilWhite'):
        s.cylinder((1.05, 0, 2.6), (1.05, 0, 2.7), .3, 24)
    with surface(s, 'RustySteel'):
        s.beam((-1.5, 1.0, .3), (-1.5, 1.0, 2.4), .14, .14, up=(1, 0, 0))
    with surface(s, 'Galvanised'):
        s.box((-1.58, .93, 2.4), (1.5, 1.07, 2.5))
    with surface(s, 'RubberHose'):
        s.cylinder((-.6, .85, 1.0), (-.6, 1.15, 1.0), .35, 20)
    with surface(s, 'Stainless'):
        s.cylinder((-.6, .8, 1.0), (-.6, 1.2, 1.0), .08, 12)
    with surface(s, 'LampAlways'):
        s.box((-.9, -.82, 1.25), (-.75, -.8, 1.4))
    with surface(s, 'SolarCells'):
        s.box((-1.2, -.8, 1.62), (.6, .8, 1.64))
    me = bpy.data.meshes.new('Example')
    kit.finish(s.bm, 'Machines', 35)
    s.bm.to_mesh(me)
    me.materials.append(kit.blender_material('Machines'))
    ob = bpy.data.objects.new('Example', me)
    bpy.context.scene.collection.objects.link(ob)
    unwrap([ob])
    cycles(samples)
    maps = bake_atlas('Machines', [ob], size, out_dir=out)
    render_example(ob, out, maps, size)


def render_example(ob, out, maps, size):
    """Swap the procedural slots for one textured material from the baked maps and render it in daylight."""
    import common
    m = bpy.data.materials.new('baked')
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    imgs = {}
    for which in ('Diffuse', 'ORM', 'Normal', 'Emissive'):
        img = bpy.data.images.load(str(out / f'{materials.tex_name("Machines", which)}.png'))
        img.colorspace_settings.name = 'sRGB' if which in ('Diffuse', 'Emissive') else 'Non-Color'
        t = nt.nodes.new('ShaderNodeTexImage')
        t.image = img
        imgs[which] = t
    nt.links.new(imgs['Diffuse'].outputs['Color'], b.inputs['Base Color'])
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(imgs['ORM'].outputs['Color'], sep.inputs[0])
    nt.links.new(sep.outputs[1], b.inputs['Roughness'])
    nt.links.new(sep.outputs[2], b.inputs['Metallic'])
    nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(imgs['Normal'].outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs[0], b.inputs['Normal'])
    nt.links.new(imgs['Emissive'].outputs['Color'], b.inputs['Emission Color'])
    b.inputs['Emission Strength'].default_value = 2.0
    ob.data.materials.clear()
    ob.data.materials.append(m)
    scene = bpy.context.scene
    world = bpy.data.worlds.new('w')
    scene.world = world
    world.use_nodes = True
    sky = world.node_tree.nodes.new('ShaderNodeTexSky')
    world.node_tree.links.new(sky.outputs[0], world.node_tree.nodes['Background'].inputs[0])
    world.node_tree.nodes['Background'].inputs[1].default_value = .25
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.energy = 4.0
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    scene.collection.objects.link(cam)
    scene.camera = cam
    for name, pos in (('front', (-4.6, -4.2, 2.6)), ('back', (4.2, 4.6, 2.9))):
        cam.location = pos
        d = -__import__('mathutils').Vector(pos) + __import__('mathutils').Vector((0, 0, 1.1))
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = 35
        scene.render.resolution_x, scene.render.resolution_y = 900, 700
        scene.cycles.samples = 64
        scene.cycles.use_denoising = True
        scene.render.filepath = str(out / f'render-{name}.png')
        bpy.ops.render.render(write_still=True)
        print('RENDER', scene.render.filepath, flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('--atlas', default='')
    a.add_argument('--size', type=int, default=0)
    a.add_argument('--samples', type=int, default=32)
    a.add_argument('--example', action='store_true')
    a = a.parse_args(argv)
    if a.example:
        example(a.size or 1024, a.samples)
    else:
        bake_module([x for x in a.atlas.split(',') if x], a.size, a.samples)


if __name__ == '__main__':
    main()
