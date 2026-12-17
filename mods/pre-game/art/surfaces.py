"""Procedural surfaces of the rover parts, baked by bake.py into each set's atlas.

A material slot named <Set>_<Surface> takes SURFACES[<Surface>]. Every surface is a base (with a second tone in broad
mottling), machining marks (turned rings, turned bands or brushing), worn edges down to bare metal, scratches and dents
along the rolling direction, and dust packed into corners with a fine film elsewhere. Masks come from Cycles' ambient
occlusion and bevel nodes, so they follow the real shape. Coordinates are the object's own, metres: +X is the part's
+Y (the wheel axle), so r and the angle about X describe anything round.
"""
import bpy

# Colours are sRGB hex as picked against the reference photographs; rough and metal are 0..1.
DUST = dict(colour='#857c70', rough=1.0)
BARE = dict(colour='#c3c6ca', metal=1.0, rough=.28)     # aluminium where the anodising is rubbed off
D = dict(base='#808080', alt=None, metal=0., rough=.5, rough_var=.08,
         machining=None, pitch=.0016, machining_depth=.000004,
         edge=.0, tips=None, scratches=0., dents=0., speckle=0., dust=.4, film=.05, ao=.03, wear=1.)

SURFACES = {
    # Black anodised aluminium skin of the Mars wheels (research 3.7: #1C1C1E, metal 0.3, rough 0.45).
    'SkinOuter': dict(base='#202123', alt='#2a2b2e', metal=.35, rough=.42, machining='axial', edge=.6, scratches=.75,
                      dents=.6, speckle=.5, dust=.35, film=.03),
    'SkinInner': dict(base='#232427', alt='#2c2d30', metal=.3, rough=.5, machining='axial', edge=.3, speckle=.2, dust=.5,
                      film=.08),
    'SkinEdge': dict(base='#222325', alt='#2a2b2e', metal=.35, rough=.42, edge=.9, dust=.35, film=.04),
    'Lip': dict(base='#222325', alt='#2a2b2e', metal=.35, rough=.42, edge=.7, scratches=.3, dust=.4, film=.06),
    'Grouser': dict(base='#212224', alt='#2b2c2f', metal=.35, rough=.4, edge=.8, tips=.0016, scratches=.4, dust=.45,
                    film=.03),
    'Ring': dict(base='#252629', alt='#2d2e31', metal=.3, rough=.5, edge=.5, dust=.45, film=.06),
    # Bare machined aluminium hub with turning rings, brushed titanium flexures, steel bolts.
    'Hub': dict(base='#b6b8bb', alt='#a8aaad', metal=1., rough=.34, rough_var=.1, machining='radial', pitch=.0009,
                machining_depth=.000006, edge=.3, dust=.25, film=.02),
    'Spoke': dict(base='#9c968e', alt='#8f8a83', metal=1., rough=.36, rough_var=.1, machining='brushed', edge=.25,
                  dust=.25, film=.02),
    'Bolt': dict(base='#8c8e91', alt='#7f8184', metal=1., rough=.32, edge=.4, dust=.3, film=.02),
}


def linear(code):
    c = [int(code[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return (*[x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c], 1)


# The game's light (docs/rovers/art.md, "Metal in the game's light"). KSA's mesh shader lights a part with the sun, the
# planet below (near a world with air only) and the sky (inside the air only); in space and on airless worlds a
# surface reflects black, and a fully metallic one keeps no diffuse colour, so it turns black wherever the sun's
# highlight is not. Recipes name the real material (metal 1 for bare metal, photographed colours); for_game() turns
# every surface into what that shader needs, so that metal reads as metal in sun and still shows its form in planet
# light:
GAME_METAL = .45          # bare metal (1) goes in at .45: just over half its colour stays diffuse
GAME_METAL_ROUGH = .34    # the metallic share is no smoother than this: the sun's highlight spreads over the shape
GAME_WHITE = .75          # sRGB: no paint or plastic brighter (a whiter one blows out to pure white in the sun)
GAME_METAL_WHITE = .86    # sRGB: the brightest bare metal


def for_game(n, col, metal, rough):
    """Diffuse colour, metal and roughness sockets as the game's shader needs them (see GAME_*)."""
    raw = metal
    metal = n.mul(raw, GAME_METAL)
    rough = n.lerp(raw, rough, n.math('MAXIMUM', rough, GAME_METAL_ROUGH))
    # A soft ceiling on the brightest channel: values below 80 % of it pass, the rest bend over to it.
    cap = n.lerp(raw, GAME_WHITE ** 2.2, GAME_METAL_WHITE ** 2.2)
    knee = n.mul(cap, .8)
    rgb = n.new('SeparateColor', {0: col}).outputs
    peak = n.math('MAXIMUM', n.math('MAXIMUM', rgb[0], rgb[1]), rgb[2])
    over = n.math('MAXIMUM', n.math('SUBTRACT', peak, knee), 0.)
    room = n.math('SUBTRACT', cap, knee)
    bent = n.add(n.math('MINIMUM', peak, knee), n.mul(room, n.math('TANH', n.math('DIVIDE', over, room))))
    scale = n.math('DIVIDE', bent, n.math('MAXIMUM', peak, .0001))
    col = n.new('VectorMath', {0: col, 3: scale}, operation='SCALE').outputs[0]
    return col, metal, rough


# Use leaves marks where the shape gives no reason for them: the recipes' own wear follows edges, corners and faces that
# look up, so without this a wide flat face comes out factory clean. Every painter runs weather() last, before
# for_game(). Surfaces set 'wear' (0 none, 1 usual); glass, lenses and foil carry little.
GRIME = '#3f3931'


def weather(n, obj, ao, col, metal, rough, height, wear=1.):
    """Uneven tone, smudged sheen, thin grime that creeps out of corners, a few stains and faint hairline scratches."""
    if not wear:
        return col, metal, rough, height
    def turned(angles, scale):
        return n.new('Mapping', {'Vector': obj, 'Rotation': angles, 'Scale': scale}).outputs[0]
    # Blender's noise keeps close to .5 (nearly all of it within .35 to .65): the thresholds below are chosen for that.
    # Tone: broad cloudy patches with finer breakup, about 20 % darker to 10 % lighter; bare metal tarnishes warm.
    broad = n.add(n.mul(n.noise(obj, 5., 5., .62), .6), n.mul(n.noise(obj, 33., 5., .7), .4))
    tone = n.add(1. - .05 * wear, n.mul(n.math('SUBTRACT', broad, .5), 1.25 * wear))
    col = n.new('VectorMath', {0: col, 3: tone}, operation='SCALE').outputs[0]
    tarnish = n.mul(n.ramp(n.noise(obj, 7., 6., .7), .47, .66), n.mul(metal, .42 * wear))
    col = n.mix(tarnish, col, n.mix(.62, col, linear('#6d5d4a')))
    rough = n.add(rough, n.mul(tarnish, .25))
    # Grime: creeps out of corners and seams in ragged tongues, and lies in a few soft stains on open faces.
    near = n.math('SUBTRACT', 1., n.ramp(ao, .5, 1.))
    ragged = n.add(.25, n.mul(n.ramp(n.noise(obj, 42., 6., .72), .40, .62), .75))
    stain = n.mul(n.ramp(n.noise(obj, 8.5, 4., .6), .49, .68), n.ramp(n.noise(obj, 70., 5., .7), .36, .60))
    spots = n.mul(n.ramp(n.noise(obj, 210., 2., .5), .66, .72), n.ramp(n.noise(obj, 11., 2.), .45, .60))
    grime = n.add(n.mul(n.mul(near, ragged), .72 * wear), n.mul(stain, .42 * wear), n.mul(spots, .5 * wear), clamp=True)
    col = n.mix(grime, col, linear(GRIME))
    metal = n.mul(metal, n.math('SUBTRACT', 1., n.mul(grime, .7)))
    # Sheen: smudges and wiped patches, seen when the highlight passes over.
    smudge = n.noise(turned((.4, .9, .3), (9., 22., 14.)), 1., 6., .68)
    rough = n.add(rough, n.mul(n.math('SUBTRACT', smudge, .46), .55 * wear), n.mul(grime, .22))
    # Hairlines: straight, faint, in patches, in three unrelated directions so that every face meets one of them.
    lines = None
    for angles in ((.5, .2, 1.1), (1.3, .7, .2), (.1, 1.2, 2.3)):
        line = n.ramp(n.noise(turned(angles, (1500., 1500., 16.)), 1., 1., .4), .67, .72)
        lines = line if lines is None else n.math('MAXIMUM', lines, line)
    lines = n.mul(lines, n.ramp(n.noise(obj, 13., 3.), .44, .60))
    # A scratch is a lighter shade of what it runs through: one bright colour for all reads as dried drips on dark metal.
    col = n.new('VectorMath', {0: col, 3: n.add(1., n.mul(lines, .5 * wear))}, operation='SCALE').outputs[0]
    # Dings: small knocks in a few places, 2 to 5 mm across, dark at the bottom.
    cell = n.new('TexVoronoi', {'Vector': obj, 'Scale': 30.}, feature='F1')
    pick = n.new('SeparateColor', {0: cell.outputs['Color']}).outputs
    reach = n.add(.04, n.mul(pick[1], .07))
    ding = n.mul(n.ramp(cell.outputs['Distance'], reach, n.mul(reach, .35)), n.ramp(pick[0], .80, .83))
    col = n.mix(n.mul(ding, .55 * wear), col, linear(GRIME))
    height = n.add(height, n.mul(lines, -.000012 * wear), n.mul(stain, .00001 * wear), n.mul(ding, -.0003 * wear))
    rough = n.math('MINIMUM', n.math('MAXIMUM', rough, .06), 1.)
    return col, metal, rough, height


# A family may bring its own surfaces in surfaces_<family>.py: SURFACES keyed '<Set>_<Surface>', each a dict like the
# ones above, optionally with 'builder', a function(mat, p) that returns what build() returns. They win over SURFACES.
BY_SET = None


def family_surfaces():
    global BY_SET
    if BY_SET is None:
        import importlib
        import sys
        import spec

        # A standalone part project can use the bake helpers and supply its own surface recipes.
        sys.path.insert(0, str(spec.ART))
        BY_SET = {}
        for f in sorted(spec.ART.glob('surfaces_*.py')):
            BY_SET.update(importlib.import_module(f.stem).SURFACES)
    return BY_SET


def preset(material_name):
    own = family_surfaces().get(material_name.split('.')[0])
    if own is not None:
        p = dict(D, **own)
        p['alt'] = p['alt'] or p['base']
        return p
    surface = material_name.split('_', 1)[1].split('.')[0]
    if surface not in SURFACES:
        print('WARN no surface for', material_name, '- plain grey')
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

    def add(self, *xs, clamp=False):
        out = xs[0]
        for x in xs[1:]:
            out = self.math('ADD', out, x, clamp=clamp)
        return out

    def mul(self, a, b, clamp=False):
        return self.math('MULTIPLY', a, b, clamp=clamp)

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
        return self.add(self.mul(self.math('SUBTRACT', 1., f), a), self.mul(f, b))

    def noise(self, vector, scale, detail=4., rough=.55):
        return self.new('TexNoise', {'Vector': vector, 'Scale': scale, 'Detail': detail, 'Roughness': rough}).outputs[0]

    def vec(self, x, y, z=0.):
        return self.new('CombineXYZ', {0: x, 1: y, 2: z}).outputs[0]


def build(mat, p):
    """Builds the material's procedural nodes. Returns the colour sockets ('Diffuse', 'ORM'), the shader carrying the bump,
    and the nodes bake.py rewires."""
    if p.get('builder'):
        return p['builder'](mat, p)
    n = Nodes(mat)
    obj = n.new('TexCoord').outputs['Object']
    nrm = n.new('NewGeometry').outputs['Normal']
    xyz = n.new('SeparateXYZ', {0: obj})
    x, y, z = xyz.outputs[0], xyz.outputs[1], xyz.outputs[2]
    r = n.math('SQRT', n.add(n.mul(y, y), n.mul(z, z)))
    theta = n.math('ARCTAN2', z, y)
    arc = n.mul(theta, r)                                   # metres along the rolling direction

    # Masks.
    ao = n.new('AmbientOcclusion', {'Distance': p['ao']}, samples=24).outputs['AO']
    crevice = n.math('SUBTRACT', 1., n.ramp(ao, .3, .85))
    # Dust packs hardest in tight corners, such as the foot of a grouser: a short-range occlusion finds them.
    corner = n.math('SUBTRACT', 1., n.ramp(n.new('AmbientOcclusion', {'Distance': .008}, samples=16).outputs['AO'], .45, .9))
    bevel = n.new('Bevel', {'Radius': .0012}, samples=8).outputs[0]
    curv = n.math('SUBTRACT', 1., n.new('VectorMath', {0: bevel, 1: nrm}, operation='DOT_PRODUCT').outputs['Value'])
    convex = n.mul(n.ramp(curv, .004, .05), n.ramp(ao, .75, .97))
    broken = n.ramp(n.noise(obj, 60., 5., .6), .38, .62)
    edge = n.mul(n.mul(convex, broken), p['edge'], clamp=True)
    if p['tips']:
        # Grouser tips are the first to go bright.
        tip_r = p['tip_radius'] - p['tips']
        edge = n.add(edge, n.mul(n.ramp(r, tip_r, tip_r + .001), n.ramp(n.noise(obj, 90., 3.), .3, .5)), clamp=True)

    # Machining marks and the roughness bands that come with them.
    height = n.mul(n.noise(obj, 400., 3.), .000004)
    rough_band = n.noise(obj, 30., 3.)
    if p['machining']:
        coord = {'axial': x, 'radial': r, 'brushed': n.mul(theta, 1.)}[p['machining']]
        if p['machining'] == 'brushed':
            stretched = n.vec(n.mul(theta, 300.), n.mul(n.add(r, x), 4.))
            rough_band = n.noise(stretched, 1., 6., .7)
            lines = n.noise(n.vec(n.mul(theta, 3000.), n.mul(n.add(r, x), 20.)), 1., 2.)
        else:
            wave = n.new('TexWave', {'Vector': n.vec(coord, 0.), 'Scale': 1. / p['pitch'], 'Distortion': .3, 'Detail': 1.},
                         wave_type='BANDS', bands_direction='X', wave_profile='SIN').outputs['Fac']
            lines = wave
            rough_band = n.noise(n.vec(n.mul(coord, 80.), 0.), 1., 4., .6)
        height = n.add(height, n.mul(lines, p['machining_depth']))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', rough_band, .5), p['rough_var'] * 2))

    # Scratches along the rolling direction, dents and peening.
    scratch = n.mul(n.ramp(n.noise(n.vec(n.mul(x, 700.), n.mul(arc, 35.), n.mul(r, 50.)), 1., 3., .5), .66, .70),
                    n.ramp(n.noise(obj, 9., 2.), .45, .62))
    scratch = n.mul(scratch, p['scratches'])
    vor = n.new('TexVoronoi', {'Vector': obj, 'Scale': 22.}, feature='F1')
    dent = n.mul(n.mul(n.ramp(vor.outputs['Distance'], .32, 0.), n.ramp(n.new('SeparateColor', {0: vor.outputs['Color']}).outputs[0],
                                                                        .72, .78)), p['dents'])
    speck = n.mul(n.ramp(n.noise(obj, 1400., 1.), .6, .75), p['speckle'])
    height = n.add(height, n.mul(dent, -.0004), n.mul(scratch, -.00002), n.mul(speck, .000008))

    # Colour: base mottle, worn bare metal, scratches, dust.
    mottle = n.ramp(n.add(n.mul(n.noise(obj, 4., 4.), .6), n.mul(n.noise(obj, 40., 3.), .4)), .35, .68)
    col = n.mix(mottle, linear(p['base']), linear(p['alt']))
    bare = n.add(edge, n.mul(scratch, .8), n.mul(speck, .15), clamp=True)
    col = n.mix(bare, col, linear(BARE['colour']))
    metal = n.lerp(bare, p['metal'], BARE['metal'])
    rough = n.lerp(bare, rough, BARE['rough'])
    lumps = n.ramp(n.noise(obj, 25., 5., .65), .35, .7)
    dust = n.add(n.mul(n.mul(n.add(crevice, n.mul(corner, 1.2)), n.add(.35, n.mul(lumps, .9))), p['dust']),
                 n.mul(lumps, p['film']), clamp=True)
    dust = n.mul(dust, n.math('SUBTRACT', 1., n.mul(edge, .7)), clamp=True)    # rubbed edges stay clean
    col = n.mix(dust, col, linear(DUST['colour']))
    metal = n.mul(metal, n.math('SUBTRACT', 1., dust), clamp=True)
    rough = n.math('MINIMUM', n.lerp(dust, rough, DUST['rough']), 1.)
    height = n.add(height, n.mul(dust, .00015))

    col, metal, rough, height = weather(n, obj, ao, col, metal, rough, height, p['wear'])
    col, metal, rough = for_game(n, col, metal, rough)
    orm = n.new('CombineColor', {0: n.add(.3, n.mul(ao, .7)), 1: rough, 2: metal}).outputs[0]
    bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1.}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': metal})
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours={'Diffuse': col, 'ORM': orm}, shader=shader.outputs[0], emission=emission, out=out,
                target=target)
