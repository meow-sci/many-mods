"""The wheels' own surfaces (picked up by surfaces.py): SURFACES keyed '<Set>_<Surface>', all painted by build() below.

Differences to the shared surface: wear is believable rather than stamped. Scuffs are long, faint streaks in the
rolling direction that polish the finish instead of cutting it to bare metal (short bright lines and nicks read as
dashes stamped on from near and far, so the rigid wheels have none). Dents are a few shallow bowls with dust in them;
dust also lies in broad patches. Grouser tips and convex edges are worn bright and their edges are rounded in the
normal map, so they catch the light; dust packs at the foot of every grouser, in corners and around fasteners. Object
coordinates: +X is the axle (part +Y), so r and the angle about X describe the wheel.
"""
import surfaces
from surfaces import Nodes, for_game, linear, weather

DUST = '#857c70'
BARE_AL = '#cfd2d5'      # aluminium rubbed bright
BARE_TI = '#b8b2a9'


def build(mat, p):
    n = Nodes(mat)
    obj = n.new('TexCoord').outputs['Object']
    xyz = n.new('SeparateXYZ', {0: obj})
    x, y, z = xyz.outputs[0], xyz.outputs[1], xyz.outputs[2]
    r = n.math('SQRT', n.add(n.mul(y, y), n.mul(z, z)))
    theta = n.math('ARCTAN2', z, y)
    arc = n.mul(theta, p.get('arc_r', .25))                # metres along the rolling direction (at a typical radius)

    # Masks from the real shape.
    ao = n.new('AmbientOcclusion', {'Distance': p['ao']}, samples=24).outputs['AO']
    crevice = n.math('SUBTRACT', 1., n.ramp(ao, .3, .85))
    corner = n.math('SUBTRACT', 1., n.ramp(n.new('AmbientOcclusion', {'Distance': p.get('corner_d', .008)}, samples=16)
                                           .outputs['AO'], .45, .92))
    bevel_n = n.new('Bevel', {'Radius': p.get('round', .0012)}, samples=8).outputs[0]
    geo_n = n.new('NewGeometry').outputs['Normal']
    curv = n.math('SUBTRACT', 1., n.new('VectorMath', {0: bevel_n, 1: geo_n}, operation='DOT_PRODUCT').outputs['Value'])
    convex = n.mul(n.ramp(curv, .004, .05), n.ramp(ao, .75, .97))
    broken = n.ramp(n.noise(obj, 45., 5., .62), .36, .6)
    edge = n.mul(n.mul(convex, broken), p['edge'], clamp=True)
    if p.get('tips'):
        tip_r = p['tip_radius'] - p['tips']
        tip = n.mul(n.ramp(r, tip_r, tip_r + .0012), n.ramp(n.noise(obj, 70., 3.), .32, .52))
        edge = n.add(edge, n.mul(tip, p.get('tip_wear', 1.)), clamp=True)
    if p.get('top_wear'):
        # The outermost points of round stock (wire tops) rub bright where they touch the ground.
        gn = n.new('SeparateXYZ', {0: geo_n}).outputs
        outward = n.math('DIVIDE', n.add(n.mul(gn[1], y), n.mul(gn[2], z)), n.math('MAXIMUM', r, .001))
        top = n.mul(n.ramp(outward, .55, .95), n.ramp(r, p['top_r0'], p['top_r1']))
        edge = n.add(edge, n.mul(top, p['top_wear']), clamp=True)

    # Machining marks.
    height = n.mul(n.noise(obj, 400., 3.), .000003)
    rough_band = n.noise(obj, 30., 3.)
    if p['machining']:
        if p['machining'] == 'brushed':
            rough_band = n.noise(n.vec(n.mul(theta, 300.), n.mul(n.add(r, x), 4.)), 1., 6., .7)
            lines = n.noise(n.vec(n.mul(theta, 3000.), n.mul(n.add(r, x), 20.)), 1., 2.)
        elif p['machining'] == 'linear':                    # rolled strip: lines along the strap
            rough_band = n.noise(n.vec(n.mul(arc, 3.), n.mul(x, 120.)), 1., 5., .6)
            lines = n.noise(n.vec(n.mul(arc, 8.), n.mul(x, 2500.)), 1., 2.)
        else:
            coord = {'axial': x, 'radial': r}[p['machining']]
            lines = n.new('TexWave', {'Vector': n.vec(coord, 0.), 'Scale': 1. / p['pitch'], 'Distortion': .3, 'Detail': 1.},
                          wave_type='BANDS', bands_direction='X', wave_profile='SIN').outputs['Fac']
            rough_band = n.noise(n.vec(n.mul(coord, 80.), n.mul(theta, .6)), 1., 4., .6)
        height = n.add(height, n.mul(lines, p['machining_depth']))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', rough_band, .5), p['rough_var'] * 2))

    # Scuffs: long soft streaks along the rolling direction, gathered in patches; a few fine lines cut to bare metal.
    patch = n.ramp(n.noise(n.vec(n.mul(x, 12.), n.mul(arc, 3.)), 1., 3.), .42, .7)
    streak = n.ramp(n.noise(n.vec(n.mul(x, 160.), n.mul(arc, 2.5), n.mul(r, 20.)), 1., 4., .55), .5, .72)
    scuff = n.mul(n.mul(streak, patch), p['scuffs'], clamp=True)
    fine = n.mul(n.ramp(n.noise(n.vec(n.mul(x, 1100.), n.mul(arc, 6.), n.mul(r, 60.)), 1., 2., .4), .7, .74),
                 n.ramp(n.noise(n.vec(n.mul(x, 9.), n.mul(arc, 2.)), 1., 2.), .55, .7))
    fine = n.mul(fine, p['scratches'], clamp=True)
    if p.get('nicks'):
        fine = n.add(fine, n.mul(nicks(n, x, arc, p.get('nick_cell', .02)), p['nicks']), clamp=True)
    vor = n.new('TexVoronoi', {'Vector': n.vec(x, n.mul(arc, 1.), n.mul(r, 1.)), 'Scale': p.get('dent_scale', 14.)},
                feature='F1')
    pick = n.ramp(n.new('SeparateColor', {0: vor.outputs['Color']}).outputs[0], .86, .9)
    bowl = n.ramp(vor.outputs['Distance'], .38, 0.)
    dent = n.mul(n.mul(bowl, pick), p['dents'])
    speck = n.mul(n.ramp(n.noise(obj, 1400., 1.), .62, .76), p['speckle'])
    height = n.add(height, n.mul(dent, -.0005), n.mul(fine, -.000012), n.mul(scuff, -.000002), n.mul(speck, .000006))

    # Colour.
    mottle = n.ramp(n.add(n.mul(n.noise(obj, 4., 4.), .6), n.mul(n.noise(obj, 40., 3.), .4)), .35, .68)
    col = n.mix(mottle, linear(p['base']), linear(p['alt']))
    if p.get('scuff_colour'):
        col = n.mix(n.mul(scuff, .8), col, linear(p['scuff_colour']))
    rough = n.math('SUBTRACT', rough, n.mul(scuff, p.get('scuff_polish', .12)))
    bare_c = linear(p.get('bare', BARE_AL))
    bare = n.add(edge, n.mul(fine, .9), n.mul(speck, .12), clamp=True)
    col = n.mix(bare, col, bare_c)
    metal = n.lerp(bare, p['metal'], 1.)
    rough = n.lerp(bare, rough, p.get('bare_rough', .26))

    # Dust: packed in corners and at the foot of grousers, in dents, a film elsewhere; rubbed edges stay clean.
    lumps = n.ramp(n.noise(obj, 25., 5., .65), .35, .7)
    packed = n.mul(n.add(crevice, n.mul(corner, p.get('corner_dust', 1.2))), n.add(.15, n.mul(lumps, 1.1)))
    dust = n.add(n.mul(packed, p['dust']), n.mul(lumps, p['film']), n.mul(dent, .2), clamp=True)
    if p.get('patches'):
        # Broad dusty patches where the wheel last sat in soil, longer along the rolling direction.
        blot = n.ramp(n.noise(n.vec(n.mul(x, 6.), n.mul(arc, 2.2), n.mul(r, 6.)), 1., 3., .55), .52, .72)
        dust = n.add(dust, n.mul(n.mul(blot, n.add(.4, n.mul(lumps, .6))), p['patches']), clamp=True)
    dust = n.mul(dust, n.math('SUBTRACT', 1., n.mul(edge, .85)), clamp=True)
    col = n.mix(dust, col, linear(DUST))
    metal = n.mul(metal, n.math('SUBTRACT', 1., dust), clamp=True)
    rough = n.math('MINIMUM', n.math('MAXIMUM', n.lerp(dust, rough, 1.), .05), 1.)
    height = n.add(height, n.mul(dust, .00012))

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


def nicks(n, x, arc, cell):
    """Short scratches left by stones: one in some Voronoi cells, each its own length and angle (mostly along the
    rolling direction), so no two look alike and they never line up into a pattern."""
    s = 1. / cell
    v = n.vec(n.mul(x, s), n.mul(arc, s))
    vor = n.new('TexVoronoi', {'Vector': v, 'Scale': 1., 'Randomness': 1.}, voronoi_dimensions='2D', feature='F1')
    rnd = n.new('SeparateColor', {0: vor.outputs['Color']}).outputs
    local = n.new('VectorMath', {0: v, 1: vor.outputs['Position']}, operation='SUBTRACT').outputs[0]
    lx, ly = [n.new('SeparateXYZ', {0: local}).outputs[i] for i in (0, 1)]
    ang = n.mul(n.math('SUBTRACT', rnd[1], .5), 1.6)            # within about 45 degrees of the rolling direction
    c, sn = n.math('COSINE', ang), n.math('SINE', ang)
    along = n.add(n.mul(ly, c), n.mul(lx, sn))
    across = n.math('SUBTRACT', n.mul(lx, c), n.mul(ly, sn))
    half = n.add(.06, n.mul(n.math('FRACT', n.mul(rnd[0], 13.)), .4))   # 2 to 7 mm on a 16 mm cell
    width = n.add(.018, n.mul(rnd[2], .03))
    line = n.mul(n.ramp(n.math('ABSOLUTE', across), width, n.mul(width, .2)), n.ramp(n.math('ABSOLUTE', along), half,
                                                                                   n.mul(half, .3)))
    strength = n.mul(n.ramp(rnd[0], .62, .66), n.add(.25, n.mul(n.math('FRACT', n.mul(rnd[1], 7.)), .75)))
    return n.mul(line, strength)                                 # some cells only, each as deep as it happens to be


W = dict(builder=build, scuffs=0., scratches=0., dents=0., speckle=0., tips=None)

# Black anodised aluminium (research 3.7) with a lighter, polished anodise where scuffed.
ANOD = dict(W, base='#38393c', alt='#414246', metal=.25, rough=.52, ao=.012, rough_var=.07, scuff_colour='#4b4d51',
            scuff_polish=.1, machining='axial', pitch=.0016, machining_depth=.000003)
MACHINED = dict(W, base='#ced1d5', alt='#c2c5c9', metal=1., rough=.27, rough_var=.1, machining='radial', pitch=.0008,
                machining_depth=.000005, edge=.25, dust=.18, film=.015, bare='#dadcdf', bare_rough=.2)
TITANIUM = dict(W, base='#b6b0a7', alt='#aaa49b', metal=1., rough=.36, rough_var=.1, machining='brushed', edge=.25,
                dust=.22, film=.02, bare=BARE_TI)
STEEL = dict(W, base='#a6a8ab', alt='#9a9c9f', metal=1., rough=.3, edge=.4, dust=.3, film=.02, round=.0004)

CHEVRON = {
    'SkinOuter': dict(ANOD, edge=.5, scuffs=.6, dents=.3, speckle=.1, dust=.2, film=.03, patches=.45,
                      corner_dust=2.6, corner_d=.004),
    'SkinInner': dict(ANOD, edge=.3, scuffs=.3, speckle=.05, dust=.5, film=.08, patches=.3),
    'SkinEdge': dict(ANOD, edge=.9, dust=.35, film=.04),
    'Lip': dict(ANOD, edge=.75, scuffs=.5, dust=.4, film=.06, patches=.3),
    'Grouser': dict(ANOD, edge=.55, tips=.0011, tip_wear=1., scuffs=.4, dust=.15, film=.03, round=.0007,
                    corner_dust=2.4, corner_d=.004, machining=None, patches=.3),
    'Ring': dict(ANOD, edge=.5, dust=.45, film=.06),
    'Hub': MACHINED,
    'Spoke': TITANIUM,
    'Bolt': STEEL,
}

# Perseverance: the same finishes, a younger wheel (fewer nicks), wider grouser tops.
FINE_TREAD = dict(CHEVRON, SkinOuter=dict(CHEVRON['SkinOuter'], scuffs=.5, dents=.2),
                  Grouser=dict(CHEVRON['Grouser'], tips=.002))

# Spirit and Opportunity: black drum, bright machined face, amber Solimide foam (research 3.7: #B5622A, rough 0.95).
SCOUT = dict(
    SkinOuter=dict(ANOD, edge=.5, scuffs=.6, dents=.15, dent_scale=30., speckle=.1, dust=.25, film=.04, patches=.45,
                   corner_dust=2.4, corner_d=.003, arc_r=.13),
    SkinInner=dict(CHEVRON['SkinInner'], arc_r=.13),
    SkinEdge=CHEVRON['SkinEdge'],
    Lip=dict(CHEVRON['Lip'], arc_r=.13),
    Grouser=dict(ANOD, edge=.55, tips=.0008, tip_wear=1., scuffs=.4, dust=.15, film=.03, patches=.3,
                 round=.0005, corner_dust=2.4, corner_d=.003, machining=None, arc_r=.13),
    Face=dict(MACHINED, pitch=.0006, dust=.3, film=.03, edge=.35, round=.0006),
    Foam=dict(W, base='#b0602a', alt='#9c5323', metal=0., rough=.93, rough_var=.04, machining=None, speckle=1., edge=.0,
              dust=.5, film=.08, corner_d=.004, round=.0004),
    Cap=dict(MACHINED, machining='radial', pitch=.0005, dust=.2, film=.02),
    Bolt=dict(STEEL, round=.0003),
)

# Lunar Roving Vehicle: zinc-coated steel wire (dull, rubbed bright on the crown), titanium straps, spun aluminium.
MESH = dict(
    Wire=dict(W, base='#85878a', alt='#76787b', metal=.9, rough=.6, rough_var=.1, machining=None, edge=.0, round=.0004,
              top_wear=.55, top_r0=.396, top_r1=.408, bare='#c8cacc', bare_rough=.3, dust=.45, film=.06, ao=.02,
              corner_d=.003, speckle=.4),
    Clamp=dict(MACHINED, machining='radial', pitch=.0007, dust=.4, film=.04, edge=.3),
    Strap=dict(TITANIUM, base='#a7a39c', alt='#9a958e', machining='linear', rough=.46, rough_var=.12, edge=.5,
               scuffs=.7, scratches=.2, nicks=.2, nick_cell=.011, dust=.3, film=.03, round=.0004, scuff_colour='#bdb9b2', scuff_polish=.1,
               arc_r=.41, bare='#c6c2bb'),
    Rivet=dict(STEEL, base='#a3a5a8', round=.0003, dust=.35),
    Disc=dict(MACHINED, machining='radial', pitch=.0012, rough=.38, dust=.12, film=.015, edge=.3),
    Cap=dict(W, base='#bcbab2', alt='#b2b0a8', metal=0., rough=.62, rough_var=.06, machining=None, edge=.15,
             bare='#a9abae', dust=.45, film=.06),
    Frame=dict(TITANIUM, rough=.45, dust=.3, film=.03),
    Drum=dict(MACHINED, machining='axial', pitch=.001, rough=.42, dust=.3, film=.03),
)

# Spring tyre: bronze-brown nickel-titanium coils (an oxide colour, rubbed to metal on the crown), machined aluminium rim.
SPRING = dict(
    Coil=dict(W, base='#5e5247', alt='#4f453b', metal=.9, rough=.5, rough_var=.12, machining=None, edge=.0, round=.0006,
              top_wear=.5, top_r0=.44, top_r1=.452, bare='#a89a88', bare_rough=.3, dust=.5, film=.07, ao=.02,
              corner_d=.004, speckle=.3),
    Clamp=dict(MACHINED, machining='radial', pitch=.0009, rough=.33, dust=.35, film=.04, edge=.35),
    Rim=dict(MACHINED, machining='axial', pitch=.0009, rough=.3, dust=.25, film=.03, edge=.3),
    Rib=dict(MACHINED, machining='linear', rough=.32, dust=.3, film=.03, edge=.45),
    Disc=dict(MACHINED, base='#9aa0a8', alt='#8c929a', machining='radial', pitch=.0007, rough=.34, dust=.15, film=.02,
              edge=.3),
    Bolt=dict(STEEL, base='#a3a5a8', round=.0004, dust=.3),
    Drum=dict(ANOD, dust=.35, film=.05),
)

SURFACES = {f'{set_name}_{k}': v for set_name, table in (('WheelChevron', CHEVRON), ('WheelFineTread', FINE_TREAD),
                                                         ('WheelScout', SCOUT), ('WheelMesh', MESH),
                                                         ('WheelSpring', SPRING))
            for k, v in table.items()}
