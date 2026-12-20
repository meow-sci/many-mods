"""Surfaces of the hub motors (picked up by surfaces.py: SURFACES keyed '<Set>_<Surface>'), and the builder the
suspension and mast surfaces use too.

The builder paints machined, cast and painted metal, rubber, harness wrap and fasteners:
* turned parts carry fine rings (on the sides along the axis, on the faces about it), with roughness banded the same way;
  cast parts a fine pitting; brushed parts long streaks along the object's X;
* convex edges are rounded in the normal map and wear to the under-layer (bare aluminium under paint and anodising);
* dust settles on faces that look up and packs into corners and around fasteners, a thin film elsewhere; neutral tan;
* paint and plastics stay dielectric and no paint is whiter than 0.75; metals are named as they are (metal 1) and
  surfaces.for_game() hands them to the game's light.
Object coordinates are metres about the sub-part's pivot; Blender +Z is the part's up.
"""
from surfaces import Nodes, for_game, linear, weather

DUST = '#857c70'
UNDER = {'al': '#cfd2d5', 'ti': '#b8b2a9', 'steel': '#aeb0b3', 'none': None}


def build(mat, p):
    n = Nodes(mat)
    obj = n.new('TexCoord').outputs['Object']
    xyz = n.new('SeparateXYZ', {0: obj})
    x, y, z = xyz.outputs[0], xyz.outputs[1], xyz.outputs[2]
    r = n.math('SQRT', n.add(n.mul(y, y), n.mul(z, z)))
    geo_n = n.new('NewGeometry').outputs['Normal']
    up = n.new('SeparateXYZ', {0: geo_n}).outputs[2]

    # Masks from the real shape.
    ao = n.new('AmbientOcclusion', {'Distance': p.get('ao_d', .03)}, samples=24).outputs['AO']
    crevice = n.math('SUBTRACT', 1., n.ramp(ao, .3, .85))
    corner = n.math('SUBTRACT', 1., n.ramp(n.new('AmbientOcclusion', {'Distance': .006}, samples=16).outputs['AO'],
                                           .45, .92))
    bevel_n = n.new('Bevel', {'Radius': p.get('round', .0012)}, samples=8).outputs[0]
    curv = n.math('SUBTRACT', 1., n.new('VectorMath', {0: bevel_n, 1: geo_n}, operation='DOT_PRODUCT').outputs['Value'])
    convex = n.mul(n.ramp(curv, .004, .05), n.ramp(ao, .75, .97))
    broken = n.ramp(n.noise(obj, 55., 5., .62), .40, .62)
    edge = n.mul(n.mul(convex, broken), p.get('edge', 0.), clamp=True)
    if p.get('chips'):                    # paint chipped in small flakes, mostly near edges
        flakes = n.ramp(n.noise(obj, 140., 4., .7), .62, .66)
        edge = n.add(edge, n.mul(n.mul(flakes, n.add(n.mul(convex, 2.), .15)), p['chips']), clamp=True)

    # Finish: machining marks, roughness bands, casting pits.
    height = n.mul(n.noise(obj, 500., 3.), p.get('grain', .000002))
    rough_band = n.noise(obj, 25., 3.)
    m = p.get('machining')
    if m in ('axial', 'radial'):
        coord = x if m == 'axial' else r
        lines = n.new('TexWave', {'Vector': n.vec(coord, 0.), 'Scale': 1. / p.get('pitch', .0009), 'Distortion': .4,
                                  'Detail': 1.}, wave_type='BANDS', bands_direction='X', wave_profile='SIN').outputs['Fac']
        height = n.add(height, n.mul(lines, p.get('machining_depth', .000004)))
        rough_band = n.noise(n.vec(n.mul(coord, 90.), n.mul(n.add(y, z), 2.)), 1., 4., .6)
    elif m == 'brushed':
        streak = n.noise(n.vec(n.mul(x, 4.), n.mul(y, 600.), n.mul(z, 600.)), 1., 5., .7)
        height = n.add(height, n.mul(streak, .000004))
        rough_band = streak
    elif m == 'cast':
        vor = n.new('TexVoronoi', {'Vector': obj, 'Scale': 900.}, feature='F1').outputs['Distance']
        pits = n.ramp(vor, .25, 0.)
        height = n.add(height, n.mul(pits, -.000012), n.mul(n.noise(obj, 160., 4.), .00001))
        rough_band = n.add(n.mul(n.noise(obj, 60., 3.), .7), n.mul(pits, .5))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', rough_band, .5), p.get('rough_var', .08) * 2))

    # Colour: base mottle, worn edges to the under-layer, dust.
    mottle = n.ramp(n.add(n.mul(n.noise(obj, 3., 4.), .6), n.mul(n.noise(obj, 30., 3.), .4)), .35, .68)
    col = n.mix(mottle, linear(p['base']), linear(p.get('alt') or p['base']))
    metal = p['metal']
    under = UNDER[p.get('under', 'al')]
    if under:
        col = n.mix(edge, col, linear(under))
        metal = n.lerp(edge, p['metal'], 1.)
        rough = n.lerp(edge, rough, .3)
    lumps = n.ramp(n.noise(obj, 20., 5., .65), .35, .72)
    settle = n.ramp(up, .35, .9)
    dust = n.add(n.mul(n.mul(n.add(crevice, n.mul(corner, 1.3), n.mul(settle, .45)), n.add(.3, n.mul(lumps, .9))),
                       p.get('dust', .35)),
                 n.mul(lumps, p.get('film', .04)), clamp=True)
    dust = n.mul(dust, n.math('SUBTRACT', 1., n.mul(edge, .7)), clamp=True)
    col = n.mix(dust, col, linear(DUST))
    metal = n.mul(metal, n.math('SUBTRACT', 1., dust), clamp=True)
    rough = n.math('MINIMUM', n.lerp(dust, rough, 1.), 1.)
    height = n.add(height, n.mul(dust, .0001))

    col, metal, rough, height = weather(n, obj, ao, col, metal, rough, height, p.get('wear', 1.))
    col, metal, rough = for_game(n, col, metal, rough)
    orm = n.new('CombineColor', {0: n.add(.3, n.mul(ao, .7)), 1: rough, 2: metal}).outputs[0]
    bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1., 'Normal': bevel_n}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': metal})
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours={'Diffuse': col, 'ORM': orm}, shader=shader.outputs[0], emission=emission, out=out,
                target=target)


def turned(base, **k):
    """A turned metal surface and its face variant: rings along the sides, rings about the axis on the faces."""
    side = dict(base, machining='axial', **k)
    return side, dict(side, machining='radial')


# Shared looks, picked against the photographs (sRGB hex; rough and metal 0..1).
BLACK_ANODISED = dict(base='#2a2b2e', alt='#323336', metal=.35, rough=.4, rough_var=.07, edge=.55, dust=.3, film=.04,
                      under='al')
BARE_AL = dict(base='#c9ccd0', alt='#bec1c5', metal=1., rough=.3, rough_var=.1, edge=.15, dust=.28, film=.03,
               machining_depth=.000005, pitch=.0007, under='al')
WHITE_PAINT = dict(base='#bcbab3', alt='#b3b0a8', metal=0., rough=.66, rough_var=.06, edge=.2, chips=.35, dust=.45,
                   film=.07, under='al')
CAST_AL = dict(base='#9c9ea1', alt='#909295', metal=1., rough=.52, rough_var=.12, machining='cast', edge=.35, dust=.42,
               film=.06, under='al')
STEEL_BOLT = dict(base='#a8aaad', alt='#9c9ea1', metal=1., rough=.32, edge=.45, dust=.35, film=.03, under='steel',
                  round=.0005)
RUBBER = dict(base='#262628', alt='#2c2c2e', metal=0., rough=.78, rough_var=.06, edge=0., dust=.5, film=.08,
              under='none', round=.0008)
AMBER_WRAP = dict(base='#b07a2c', alt='#9e6b25', metal=.1, rough=.5, rough_var=.1, machining='brushed', edge=0., dust=.35,
                  film=.05, under='none', round=.0015)
TIE = dict(base='#c4c1b8', alt='#bbb7ac', metal=0., rough=.55, edge=0., dust=.3, film=.04, under='none', round=.0004)
OLIVE_CAD = dict(base='#5d5b3f', alt='#67654a', metal=.55, rough=.45, rough_var=.1, edge=.45, dust=.35, film=.04,
                 under='steel')
BRAID = dict(base='#a0a2a5', alt='#909295', metal=1., rough=.5, rough_var=.15, machining='cast', edge=.2, dust=.4,
             film=.06, under='steel', round=.002)

_black, _black_face = turned(BLACK_ANODISED)
_bare, _bare_face = turned(BARE_AL)
_white, _white_face = turned(WHITE_PAINT, machining_depth=.0000015)
_disc, _disc_face = turned(dict(base='#7a7976', alt='#84837f', metal=1., rough=.36, rough_var=.12, edge=.15, dust=.3,
                                film=.04, under='steel', pitch=.0005, machining_depth=.000006))
SURFACES = {f'Motors_{k}': dict(v, builder=build) for k, v in {
    'Black': _black, 'BlackFace': _black_face,
    'Bare': _bare, 'BareFace': _bare_face,
    'White': _white, 'WhiteFace': _white_face,
    'Cast': CAST_AL, 'CastFace': CAST_AL,
    'Disc': _disc, 'DiscFace': _disc_face,
    'Caliper': dict(CAST_AL, base='#3b3c3e', alt='#444548', metal=.2, rough=.6, under='steel', edge=.3),
    'Amber': AMBER_WRAP,
    'Orange': dict(RUBBER, base='#c8571b', alt='#b94f18', rough=.45, dust=.35),
    'Rubber': RUBBER,
    'Olive': OLIVE_CAD,
    'Braid': BRAID,
    'Bolt': STEEL_BOLT,
    'Tie': TIE,
}.items()}
