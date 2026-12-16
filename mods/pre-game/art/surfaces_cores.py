"""Surfaces of the rover cores (picked up by surfaces.py), and hard(), the painter of every boxy part: cores, batteries
and chassis.

hard() paints a finish (paint, anodising, conversion coat, powder coat, foil, plastic) as a base with broad mottling, a
micro surface in the normal map (orange peel, cast grain, brushing, crinkled film), edges rubbed through to what lies
under the finish, sparse chips and scuffs, grime streaks running down side faces, and dust: a fine film on faces that
look up, packed into corners and around fasteners. Masks come from occlusion and bevel nodes, so they follow any shape.
Object coordinates are Blender's (part Y, part Z, part X): object Z is up.

Keys of a surface (all optional): base, alt (second tone), metal, rough, rough_var, finish ('paint', 'anodised',
'cast', 'brushed', 'foil', 'plastic', 'rubber'), brush (object axis 0..2 the brushing runs along), bare (what edges wear
to), bare_metal, bare_rough, edge, chips, streaks, dust, film, up_dust, glow (emissive colour), glow_power, stripes
(hazard band: colour of the second stripe), stripe_pitch, ao, corner_d, low_dust (dust thrown up from the ground,
fading out between object heights low_z), crinkle (how deep foil creases), wear (surfaces.weather(): stains, smudges and
hairlines; 1 is usual).
"""
from surfaces import Nodes, for_game, linear, weather

DUST = '#857c70'           # neutral grey-tan: suits Moon, Mars and Earth
AL = '#c9ccd0'             # aluminium where a finish is rubbed through

D = dict(base='#808080', alt=None, metal=0., rough=.5, rough_var=.08, finish='paint', brush=1, bare=AL, bare_metal=1.,
         bare_rough=.3, edge=.4, chips=0., streaks=0., dust=.4, film=.06, up_dust=.25, glow=None, glow_power=1.,
         stripes=None, stripe_pitch=.025, ao=.04, corner_d=.008, round=.0015, low_dust=0., low_z=(0., .08), crinkle=1.,
         wear=1.)


def hard(mat, p):
    p = dict(D, **{k: v for k, v in p.items() if k in D or k in ('builder',)})
    p['alt'] = p['alt'] or p['base']
    n = Nodes(mat)
    obj = n.new('TexCoord').outputs['Object']
    xyz = n.new('SeparateXYZ', {0: obj}).outputs
    geo_n = n.new('NewGeometry').outputs['Normal']
    up = n.new('SeparateXYZ', {0: geo_n}).outputs[2]

    # Masks from the real shape.
    ao = n.new('AmbientOcclusion', {'Distance': p['ao']}, samples=24).outputs['AO']
    crevice = n.math('SUBTRACT', 1., n.ramp(ao, .3, .85))
    corner = n.math('SUBTRACT', 1., n.ramp(n.new('AmbientOcclusion', {'Distance': p['corner_d']}, samples=16)
                                           .outputs['AO'], .45, .92))
    bevel_n = n.new('Bevel', {'Radius': p['round']}, samples=8).outputs[0]
    curv = n.math('SUBTRACT', 1., n.new('VectorMath', {0: bevel_n, 1: geo_n}, operation='DOT_PRODUCT').outputs['Value'])
    convex = n.mul(n.ramp(curv, .003, .04), n.ramp(ao, .7, .97))
    broken = n.ramp(n.noise(obj, 55., 5., .62), .4, .62)
    edge = n.mul(n.mul(convex, broken), p['edge'], clamp=True)
    if p['chips']:
        # Paint chips: small, sparse, mostly where things get knocked (lower half and edges).
        chip = n.ramp(n.noise(obj, 140., 3., .7), .70, .73)
        low = n.math('SUBTRACT', 1., n.ramp(n.mul(n.add(up, 1.), .5), .55, .9))
        chip = n.mul(chip, n.add(n.mul(convex, 2.), n.mul(low, .6)), clamp=True)
        edge = n.add(edge, n.mul(chip, p['chips']), clamp=True)

    # The finish's own micro surface (normal map only) and its roughness bands.
    height = n.mul(n.noise(obj, 500., 2.), .000002)
    rough_band = n.noise(obj, 18., 3.)
    f = p['finish']
    if f == 'paint':
        height = n.add(height, n.mul(n.noise(obj, 900., 2., .5), .000006))            # orange peel
    elif f == 'cast':
        height = n.add(height, n.mul(n.noise(obj, 700., 4., .7), .000018))            # cast or powder grain
    elif f in ('brushed', 'anodised'):
        stretch = [1500., 1500., 1500.]
        stretch[p['brush']] = 6.
        lines = n.noise(n.new('VectorMath', {0: obj, 1: tuple(stretch)}, operation='MULTIPLY').outputs[0], 1., 3., .6)
        height = n.add(height, n.mul(lines, .000006 if f == 'brushed' else .000003))
        s2 = [40., 40., 40.]
        s2[p['brush']] = 1.5
        rough_band = n.noise(n.new('VectorMath', {0: obj, 1: tuple(s2)}, operation='MULTIPLY').outputs[0], 1., 4., .6)
    elif f == 'foil':
        # Crinkled film: facets from a Voronoi cell pattern, warped so the creases wander.
        warp = n.new('VectorMath', {0: obj, 1: n.new('VectorMath', {0: n.new('TexNoise', {'Vector': obj, 'Scale': 30.,
                                                                                            'Detail': 2.}).outputs['Color'],
                                                                     1: (.006, .006, .006)}, operation='MULTIPLY').outputs[0]},
                     operation='ADD').outputs[0]
        cells = n.new('TexVoronoi', {'Vector': warp, 'Scale': 55.}, feature='F1')
        cells2 = n.new('TexVoronoi', {'Vector': warp, 'Scale': 140.}, feature='F1')
        crinkle = n.add(n.mul(n.new('SeparateColor', {0: cells.outputs['Color']}).outputs[0], .00025 * p['crinkle']),
                        n.mul(cells2.outputs['Distance'], .00008 * p['crinkle']))
        height = n.add(height, crinkle)
    elif f == 'rubber':
        height = n.add(height, n.mul(n.noise(obj, 300., 2.), .000012))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', rough_band, .5), p['rough_var'] * 2))

    # Colour: broad mottling of the finish, optional hazard band, worn edges and chips through to what lies under it.
    mottle = n.ramp(n.add(n.mul(n.noise(obj, 3., 4.), .6), n.mul(n.noise(obj, 30., 3.), .4)), .3, .72)
    col = n.mix(mottle, linear(p['base']), linear(p['alt']))
    if f == 'foil':
        # Film is never one colour: the creases tint the gold toward bronze and pale gold.
        tint = n.ramp(n.new('SeparateColor', {0: cells.outputs['Color']}).outputs[1], .2, .8)
        col = n.mix(n.mul(tint, .5), col, linear(p['alt']))
    if p['stripes']:
        diag = n.add(xyz[0], xyz[1], xyz[2])
        # Blender's bands repeat every 2 pi / 20 of the scaled coordinate.
        band = n.ramp(n.new('TexWave', {'Vector': n.vec(diag, 0.), 'Scale': .31416 / p['stripe_pitch'], 'Detail': 0.},
                             wave_type='BANDS', bands_direction='X', wave_profile='SAW').outputs['Fac'], .48, .52)
        col = n.mix(band, col, linear(p['stripes']))
    col = n.mix(edge, col, linear(p['bare']))
    metal = n.lerp(edge, p['metal'], p['bare_metal'])
    rough = n.lerp(edge, rough, p['bare_rough'])
    height = n.add(height, n.mul(edge, -.00002))
    if p['streaks']:
        # Grime runs down side faces from edges and fasteners: long vertical streaks, darker and rougher.
        side = n.math('SUBTRACT', 1., n.ramp(n.math('ABSOLUTE', up), .5, .9))
        runs = n.ramp(n.noise(n.new('VectorMath', {0: obj, 1: (60., 60., 2.)}, operation='MULTIPLY').outputs[0], 1., 3., .55),
                      .5, .8)
        grime = n.mul(n.mul(runs, side), p['streaks'], clamp=True)
        col = n.mix(grime, col, n.mix(.5, col, linear('#4a4640')))
        rough = n.lerp(grime, rough, .7)

    # Dust: a fine layer on faces that look up, packed in corners and around fasteners, a thin film elsewhere.
    lumps = n.ramp(n.noise(obj, 20., 5., .65), .35, .7)
    fine = n.ramp(n.noise(obj, 90., 3., .55), .3, .75)          # the film is fine-grained, never cloudy
    faces_up = n.ramp(up, .3, .95)
    dust = n.add(n.mul(n.mul(n.add(crevice, n.mul(corner, 1.2)), n.add(.35, n.mul(lumps, .9))), p['dust']),
                 n.mul(n.mul(faces_up, n.add(.55, n.mul(lumps, .45))), p['up_dust']), n.mul(fine, p['film']), clamp=True)
    if p['low_dust']:
        low = n.math('SUBTRACT', 1., n.ramp(xyz[2], *p['low_z']))
        dust = n.add(dust, n.mul(n.mul(low, n.add(.5, n.mul(lumps, .6))), p['low_dust']), clamp=True)
    dust = n.mul(dust, n.math('SUBTRACT', 1., n.mul(edge, .7)), clamp=True)
    col = n.mix(dust, col, linear(DUST))
    metal = n.mul(metal, n.math('SUBTRACT', 1., dust), clamp=True)
    rough = n.math('MINIMUM', n.lerp(dust, rough, 1.), 1.)
    height = n.add(height, n.mul(dust, .00012))

    col, metal, rough, height = weather(n, obj, ao, col, metal, rough, height, p.get('wear', 1.))
    col, metal, rough = for_game(n, col, metal, rough)
    orm = n.new('CombineColor', {0: n.add(.3, n.mul(ao, .7)), 1: rough, 2: metal}).outputs[0]
    bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1.}).outputs[0]
    colours = {'Diffuse': col, 'ORM': orm}
    if p['glow']:
        g = linear(p['glow'])
        colours['Emissive'] = n.new('RGB').outputs[0]
        colours['Emissive'].default_value = (g[0] * p['glow_power'], g[1] * p['glow_power'], g[2] * p['glow_power'], 1)
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': metal})
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours=colours, shader=shader.outputs[0], emission=emission, out=out, target=target)


def S(**kw):
    return dict(builder=hard, **kw)


# Rugged avionics box: dark grey hard-anodised housing and fins, gold conversion coat on the mounting feet (bare metal
# for a good ground), safety-orange arrow, white lettering, amber lamp, olive cadmium connectors, amber cable wrap.
SURFACES = {
    'Cores_Housing': S(base='#2f3135', alt='#34363a', metal=.4, rough=.38, rough_var=.1, finish='anodised', brush=1, edge=.55,
                       chips=.12, dust=.4, up_dust=.12, film=.03, streaks=.2),
    'Cores_Fin': S(base='#2c2e32', alt='#313337', metal=.4, rough=.36, finish='anodised', brush=1, edge=.8, dust=.5,
                   up_dust=.12, film=.03, corner_d=.006),
    'Cores_Foot': S(base='#9c8644', alt='#ad9550', metal=.85, rough=.38, finish='brushed', brush=1, edge=.35, dust=.5,
                    up_dust=.2),
    'Cores_Arrow': S(base='#e0621c', alt='#d45a18', metal=0., rough=.48, finish='paint', bare='#3a3c40', bare_metal=.3,
                     bare_rough=.45, edge=.45, chips=.25, dust=.3, up_dust=.35),
    'Cores_Text': S(base='#c6c4bd', alt='#bdbbb3', metal=0., rough=.55, finish='paint', bare='#3a3c40', bare_metal=.3,
                    edge=.3, chips=.1, dust=.3, up_dust=.35),
    'Cores_Lens': S(base='#ffb347', alt='#ffa733', metal=0., rough=.12, finish='plastic', edge=0., dust=.15, up_dust=.05,
                    film=.02, wear=.3, glow='#ffae40', glow_power=1.),
    'Cores_Bezel': S(base='#1d1e20', alt='#232427', metal=.3, rough=.45, finish='anodised', edge=.6, dust=.4),
    'Cores_Connector': S(base='#5b583c', alt='#66623f', metal=.75, rough=.45, finish='cast', bare='#a7a9ab', edge=.6,
                         dust=.45),
    'Cores_Cable': S(base='#b9812f', alt='#a87229', metal=0., rough=.55, finish='plastic', edge=0., dust=.35, up_dust=.3),
    'Cores_Tie': S(base='#c6c3ba', metal=0., rough=.6, finish='plastic', edge=0., dust=.3),
    'Cores_Bolt': S(base='#a6a8ab', alt='#9a9c9f', metal=1., rough=.3, finish='cast', bare='#cfd1d3', edge=.5, dust=.5,
                    corner_d=.004),
    'Cores_Plate': S(base='#c7cace', alt='#bcbfc3', metal=1., rough=.33, finish='brushed', brush=0, edge=.3, dust=.3),
    'Cores_Guard': S(base='#9fa2a5', alt='#93969a', metal=1., rough=.28, finish='brushed', brush=0, edge=.5, dust=.35),
}
