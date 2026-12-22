"""Surfaces of the Baja trucks' corners and motors, painted for the atlas bake (baja_truck_bake.py registers them with
surfaces.py under '<Set>_<Surface>').

Two inputs besides the shape itself: loop attribute 'loc' = (metres along, share of the way round, radius) from
baja_truck_detail.py, so tool marks follow the turning axis, ripples follow a bead and braid follows a hose; and the image
'near', the distance to the closest weld bead (white = 60 mm or more), for heat tint and brushed weld zones."""
import math

import bpy

from surfaces import Nodes, for_game, linear, weather

DUST = '#857c70'
UNDER = {'al': '#cfd2d5', 'ti': '#b8b2a9', 'steel': '#a2a4a7', 'primer': '#5b5a57', 'none': None}
NEAR = 'near'
TAU = 6.283185307


def build(mat, p):
    n = Nodes(mat)
    obj = n.new('TexCoord').outputs['Object']
    geo_n = n.new('NewGeometry').outputs['Normal']
    up = n.new('SeparateXYZ', {0: geo_n}).outputs[2]
    lx, la, lr = n.new('SeparateXYZ', {0: n.new('Attribute', attribute_name='loc').outputs['Vector']}).outputs
    sub = lambda a, b: n.math('SUBTRACT', a, b)
    scale = lambda c, f: n.new('VectorMath', {0: c, 3: f}, operation='SCALE').outputs[0]

    # masks from the shape
    ao = n.new('AmbientOcclusion', {'Distance': p.get('ao_d', .035)}, samples=24).outputs['AO']
    crevice = sub(1., n.ramp(ao, .3, .85))
    near_ao = n.new('AmbientOcclusion', {'Distance': .007}, samples=16).outputs['AO']
    corner = sub(1., n.ramp(near_ao, .45, .92))
    bevel_n = n.new('Bevel', {'Radius': p.get('round', .0013)}, samples=8).outputs[0]
    curv = sub(1., n.new('VectorMath', {0: bevel_n, 1: geo_n}, operation='DOT_PRODUCT').outputs['Value'])
    convex = n.mul(n.ramp(curv, .004, .05), n.ramp(near_ao, .75, .97))
    broken = n.ramp(n.noise(obj, 48., 5., .65), .43, .62)
    edge = n.mul(n.mul(convex, broken), p.get('edge', 0.), clamp=True)
    if p.get('chips'):                                          # stone chips: clusters of small flakes, more at the edges
        flakes = n.ramp(n.noise(obj, 170., 4., .72), .635, .665)
        where = n.ramp(n.noise(obj, 7., 3.), .50, .66)
        edge = n.add(edge, n.mul(n.mul(flakes, n.add(n.mul(convex, 1.6), n.mul(where, .8))), p['chips']), clamp=True)

    # finish: tool marks, orange peel, casting, and the ones that follow a path
    height = n.mul(n.noise(obj, 420., 3.), p.get('grain', .000003))
    band = n.noise(obj, 25., 3.)
    f = p.get('finish')
    shade = None
    if f == 'turned':
        c = n.add(lx, lr)
        fine = n.noise(n.vec(n.mul(c, 700.), n.mul(la, .7)), 1., 2., .6)
        height = n.add(height, n.mul(fine, .000022))
        band = n.add(n.mul(n.noise(n.vec(n.mul(c, 160.), n.mul(la, 1.5)), 1., 4., .7), .7), n.mul(n.noise(obj, 30., 3.), .3))
    elif f == 'rod':                                            # hard chrome: hairlines along the stroke, a dry oil film
        band = n.noise(n.vec(n.mul(lx, 5.), n.mul(la, 90.)), 1., 4., .7)
        height = n.add(height, n.mul(band, .000004))
    elif f == 'brushed':
        s = n.new('SeparateXYZ', {0: obj}).outputs
        band = n.noise(n.vec(n.mul(s[0], 700.), n.mul(s[1], 700.), n.mul(s[2], 9.)), 1., 5., .7)
        height = n.add(height, n.mul(band, .000010))
    elif f == 'milled':                                         # long overlapping cutter passes
        s = n.new('SeparateXYZ', {0: obj}).outputs
        w = n.new('TexWave', {'Vector': obj, 'Scale': 38., 'Distortion': 1.2, 'Detail': 2.}, wave_type='RINGS', rings_direction='SPHERICAL',
                  wave_profile='SIN').outputs['Fac']
        band = n.add(n.mul(w, .35), n.mul(n.noise(obj, 45., 4., .65), .65))
        height = n.add(height, n.mul(w, .000014))
    elif f == 'peel':
        height = n.add(height, n.mul(n.noise(obj, 330., 2., .4), .000060))
        band = n.noise(obj, 60., 3.)
    elif f == 'cast':
        pits = n.ramp(n.new('TexVoronoi', {'Vector': obj, 'Scale': 520.}, feature='F1').outputs['Distance'], .3, 0.)
        height = n.add(height, n.mul(pits, -.00003), n.mul(n.noise(obj, 190., 4.), .00008))
        band = n.add(n.mul(n.noise(obj, 60., 3.), .7), n.mul(pits, .5))
    elif f == 'weld':                                           # stacked ripples, bowed to the middle of the bead
        v = sub(la, .5)
        t = n.add(lx, n.mul(n.mul(v, v), -.012), n.mul(n.noise(obj, 260., 2.), .0009))
        rip = n.math('PINGPONG', t, .0021)
        rip = n.math('DIVIDE', rip, .0021)
        height = n.add(height, n.mul(n.math('SQRT', rip), .00055))
        band = rip
        shade = n.add(.80, n.mul(rip, .25))
    elif f == 'braid':                                          # stainless braid: two families of strands over and under
        k = p.get('strands', 10.)
        a, b = n.mul(la, k), n.mul(lx, 95.)
        s1 = n.math('ABSOLUTE', n.math('SINE', n.mul(n.add(a, b), TAU / 2)))
        s2 = n.math('ABSOLUTE', n.math('SINE', n.mul(sub(a, b), TAU / 2)))
        over = n.math('GREATER_THAN', n.math('SINE', n.mul(b, TAU)), 0.)
        weave = n.lerp(over, n.math('MAXIMUM', s1, n.mul(s2, .72)), n.math('MAXIMUM', n.mul(s1, .72), s2))
        height = n.add(height, n.mul(weave, .00045))
        band = weave
        shade = n.add(.42, n.mul(weave, .62))
    elif f == 'corrugate':
        w = n.math('POWER', n.math('ABSOLUTE', n.math('SINE', n.mul(lx, TAU / 2 / .0075))), .7)
        height = n.add(height, n.mul(w, .0016))
        band = w
        shade = n.add(.55, n.mul(w, .5))
    elif f == 'weave':                                          # textile sleeve
        w = n.mul(n.math('SINE', n.mul(la, TAU * 14.)), n.math('SINE', n.mul(lx, TAU / .0055)))
        height = n.add(height, n.mul(w, .00018))
        shade = n.add(.9, n.mul(w, .18))
    rough = n.add(p['rough'], n.mul(sub(band, .5), p.get('rough_var', .08) * 2))

    # colour: base in broad mottling, then heat, worn edges, dust
    mottle = n.ramp(n.add(n.mul(n.noise(obj, 3.5, 4.), .6), n.mul(n.noise(obj, 30., 3.), .4)), .35, .68)
    col = n.mix(mottle, linear(p['base']), linear(p.get('alt') or p['base']))
    if shade is not None:
        col = scale(col, shade)
    metal = p['metal']
    if p.get('heat'):                                           # straw, then violet and blue, then bare again, from the bead out
        d = n.new('TexImage')
        d.image = bpy.data.images.get(NEAR)
        d.extension = 'EXTEND'
        mm = n.add(n.mul(d.outputs[0], 60.), n.mul(sub(n.noise(obj, 40., 4., .6), .5), 9.))
        ring = lambda a, b, c_, d_: n.mul(n.ramp(mm, a, b), sub(1., n.ramp(mm, c_, d_)))
        for tint, m in (('#a58a55', ring(-2., 3., 9., 20.)), ('#6d5a72', ring(2., 5., 8., 13.)), ('#5b6f88', ring(-3., -1., 4., 8.))):
            col = n.mix(n.mul(m, p['heat']), col, linear(tint))
    if p.get('drilled'):                                        # cross-drilled ring disc, three staggered rows
        for i, r0 in enumerate((.1775, .1885, .1995)):
            u = sub(n.math('FRACT', n.add(n.mul(la, 42.), i * .333)), .5)
            du, dr = n.mul(u, TAU * r0 / 42.), sub(lr, r0)
            q = n.math('SQRT', n.add(n.mul(du, du), n.mul(dr, dr)))
            hole = sub(1., n.ramp(q, .0024, .0032))
            col = n.mix(hole, col, linear('#1d1c1b'))
            rough = n.lerp(hole, rough, .8)
            height = n.add(height, n.mul(hole, -.0012))
        sweep = n.noise(n.vec(n.mul(lr, 900.), n.mul(la, 1.)), 1., 3., .7)
        col = scale(col, n.add(.82, n.mul(sweep, .36)))
        height = n.add(height, n.mul(sweep, .00003))
    if p.get('seam'):                                           # a weld bead along the joint: its dots are the ripple
        d = n.new('TexImage')
        d.image = bpy.data.images.get(NEAR)
        d.extension = 'EXTEND'
        mm = n.mul(d.outputs[0], 60.)
        bead = sub(1., n.ramp(mm, 3.4, 5.6))
        crown = sub(1., n.ramp(mm, .5, 5.4))
        height = n.add(height, n.mul(crown, .0016))
        col = n.mix(n.mul(bead, .55), col, linear(p['seam']))
        rough = n.lerp(n.mul(bead, .5), rough, .5)
    for pts, r0, y0, y1, depth, tint in p.get('spots', ()):     # bolt pads and bores in a turned face: centres (x, z) in part space
        s = n.new('SeparateXYZ', {0: obj}).outputs
        away = None
        for px, pz in pts:
            dx, dz = sub(s[2], px), sub(s[1], pz)
            q = n.math('SQRT', n.add(n.mul(dx, dx), n.mul(dz, dz)))
            away = q if away is None else n.math('MINIMUM', away, q)
        inside = n.mul(n.math('GREATER_THAN', s[0], y0), n.math('LESS_THAN', s[0], y1))
        spot = n.mul(sub(1., n.ramp(away, r0 - .0003, r0 + .0003)), inside)
        col = n.mix(spot, col, linear(tint))
        rough = n.lerp(spot, rough, .7)
        metal = n.mul(metal, sub(1., n.mul(spot, .8)))
        height = n.add(height, n.mul(spot, depth))
    for a, b, r0 in p.get('grooves', ()):                       # turned grooves round a cylinder of radius r0 and more
        g = n.mul(n.mul(n.ramp(lx, a - .0007, a + .0003), sub(1., n.ramp(lx, b - .0003, b + .0007))), n.math('GREATER_THAN', lr, r0))
        height = n.add(height, n.mul(g, -.0022))
        col = scale(col, sub(1., n.mul(g, .55)))
    under = UNDER[p.get('under', 'al')]
    if under:
        col = n.mix(edge, col, linear(under))
        metal = n.lerp(edge, p['metal'], .9)
        rough = n.lerp(edge, rough, .38)
        height = n.add(height, n.mul(edge, -.00005 if p.get('chips') else 0.))
    lumps = n.ramp(n.noise(obj, 20., 5., .65), .35, .72)
    settle = n.ramp(up, .35, .9)
    dust = n.add(n.mul(n.mul(n.add(crevice, n.mul(corner, 1.3), n.mul(settle, .42)), n.add(.3, n.mul(lumps, .9))), p.get('dust', .35)),
                 n.mul(lumps, p.get('film', .04)), clamp=True)
    dust = n.mul(dust, sub(1., n.mul(edge, .7)), clamp=True)
    col = n.mix(dust, col, linear(DUST))
    metal = n.mul(metal, sub(1., dust), clamp=True)
    rough = n.math('MINIMUM', n.lerp(dust, rough, .95), 1.)
    height = n.add(height, n.mul(dust, .00010))

    col, metal, rough, height = weather(n, obj, ao, col, metal, rough, height, p.get('wear', .8))
    col, metal, rough = for_game(n, col, metal, rough)
    orm = n.new('CombineColor', {0: n.add(.3, n.mul(ao, .7)), 1: rough, 2: metal}).outputs[0]
    bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1., 'Normal': bevel_n}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': metal})
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours={'Diffuse': col, 'ORM': orm}, shader=shader.outputs[0], emission=emission, out=out, target=target)


POWDER = dict(base='#606264', alt='#696b6c', metal=.1, rough=.44, rough_var=.07, finish='peel', edge=.75, chips=.85, dust=.46, film=.07,
              under='steel', wear=.65, seam='#6a6a69')
ALU = dict(base='#c0c3c7', alt='#b5b8bc', metal=1., rough=.34, rough_var=.11, finish='turned', edge=.2, dust=.3, film=.03, under='al', wear=.65)
STEEL = dict(base='#96989b', alt='#8b8d90', metal=1., rough=.38, rough_var=.1, finish='turned', edge=.35, dust=.32, film=.03, under='steel')
TITAN = dict(base='#aaa49b', alt='#9f998f', metal=1., rough=.42, rough_var=.10, finish='brushed', edge=.3, dust=.30, film=.04, under='ti', heat=.85, seam='#b9b6b1')
BLACK = dict(base='#2c2d30', alt='#343538', metal=.4, rough=.42, rough_var=.09, finish='turned', edge=.5, dust=.30, film=.04, under='al', wear=.5)
RUBBER = dict(base='#29292b', alt='#303032', metal=0., rough=.76, rough_var=.06, edge=0., dust=.48, film=.08, under='none', round=.0008)
COMMON = {
    'Powder': POWDER,
    'PowderWeld': dict(POWDER, finish='weld', chips=.25, edge=.2, dust=.5, round=.0006),
    'Alu': ALU, 'Steel': STEEL,
    'Bolt': dict(base='#a4a6a9', alt='#97999c', metal=1., rough=.33, edge=.5, dust=.32, film=.03, under='steel', round=.0006, finish='peel'),
    'Chrome': dict(base='#cdd0d3', alt='#c3c6c9', metal=1., rough=.14, rough_var=.07, finish='rod', edge=0., dust=.16, film=.02, under='none', wear=.35),
    'Blue': dict(base='#25527f', alt='#2c5c8b', metal=.6, rough=.32, rough_var=.08, finish='turned', edge=.45, dust=.28, film=.04, under='al', wear=.5),
    'Black': BLACK,
    'Red': dict(base='#8e2620', alt='#9c2f26', metal=.7, rough=.34, finish='turned', edge=.4, dust=.25, film=.03, under='al'),
    'SpringRed': dict(POWDER, seam=None, base='#94301f', alt='#a03a27', rough=.40, chips=.30, edge=.2, dust=.30),
    'Rubber': RUBBER,
    'Braid': dict(base='#b4b6b9', alt='#a4a6a9', metal=1., rough=.42, rough_var=.12, finish='braid', edge=0., dust=.42, film=.05, under='none', wear=.6),
    'HV': dict(base='#c4581c', alt='#b84f18', metal=0., rough=.48, edge=0., dust=.38, film=.05, under='none', wear=.6),
    'Conduit': dict(RUBBER, finish='corrugate', base='#303032', alt='#38383a', rough=.62),
    'Disc': dict(base='#8a8986', alt='#939290', metal=1., rough=.34, rough_var=.10, edge=.15, dust=.22, film=.03, under='steel', drilled=True, wear=.6),
    'Caliper': dict(base='#46494d', alt='#4e5155', metal=.25, rough=.52, finish='cast', edge=.5, dust=.4, film=.05, under='al'),
    'Ti': TITAN,
    'TiMach': dict(TITAN, base='#98958f', alt='#8c8983', finish='milled', heat=.0, rough=.38),
    'TiWeld': dict(TITAN, seam=None, base='#b9b6b1', alt='#aca8a2', finish='weld', heat=.55, dust=.35, round=.0006, wear=.5),
    'Bellows': dict(RUBBER, base='#3a3835', alt='#43413d', rough=.80, dust=.55, film=.10),
    'Kapton': dict(base='#b98232', alt='#a7742c', metal=.3, rough=.36, rough_var=.16, edge=0., dust=.25, film=.04, under='none', finish='weave', wear=.5),
    'Sleeve': dict(base='#a29e92', alt='#969285', metal=0., rough=.78, edge=0., dust=.45, film=.08, under='none', finish='weave', wear=.6),
    'Paint': dict(POWDER, seam=None, base='#b9b7b0', alt='#b0aea6', rough=.55, chips=.40, dust=.42, film=.07, under='al'),
    'Machined': dict(ALU, finish='milled'),
    'Gold': dict(base='#a8823a', alt='#9a7531', metal=.85, rough=.36, finish='peel', edge=.3, dust=.3, film=.04, under='ti'),
}
# Per set: what differs from COMMON.
def pads(r, angles, r0, y0, y1, depth=-.0004, tint='#29292b'):
    """'spots' entry: points at radius r, angles in degrees from part Z towards X."""
    return [(r * math.sin(math.radians(a)), r * math.cos(math.radians(a))) for a in angles], r0, y0, y1, depth, tint


SPECIAL = {
    'CornerEarthBaja': {'Alu': dict(ALU, finish='milled')}, 'CornerMarsBaja': {},
    'MotorEarthBaja': {
        'Alu': dict(ALU, spots=[pads(.134, (-42, -14, 14, 42, 138, 166, 194, 222), .0062, -.001, .002), pads(.087, range(0, 360, 36), .0062, .245, .255)]),
        'Black': dict(BLACK, grooves=[(.0655, .0700, .22), (.1755, .1800, .22)])},
    'MotorMarsBaja': {
        'TiMach': dict(TITAN, base='#98958f', alt='#8c8983', finish='turned', heat=.0, seam=None, rough=.38, grooves=[(.1675, .1700, .164), (.1720, .1745, .164)],
                       spots=[pads(.104, (-40, -13, 13, 40, 140, 167, 193, 220), .0058, -.001, .002), pads(.093, range(0, 360, 30), .0062, .195, .205), pads(.125, range(15, 360, 30), .0034, .195, .205, .0008, '#a4a6a9')])}}


def recipes(set_name):
    return {f'{set_name}_{k}': dict(v, builder=build) for k, v in {**COMMON, **SPECIAL.get(set_name, {})}.items()}
