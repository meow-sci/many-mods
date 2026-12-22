"""Surfaces of the two Baja wheels (picked up by surfaces.py): rubber, cord-reinforced polyurethane, urethane, machined and
anodised aluminium, titanium plate, oxidised nickel-titanium, spring steel.

baja_kit.py gives every face corner two attributes that the painters read: 'loc', the position inside the piece in metres
(along, across, through), and 'meta' = (random number per piece, kind of face, free). So cords run along each spoke,
plies show on its edges, sipes sit on block tops only and no two pieces are the same tone. Patterns that run round the
wheel use the cosine and sine of the angle, so there is no seam where the angle wraps.
"""
import bpy

from surfaces import Nodes, for_game, linear, weather

DUST = '#857c70'
TAU = 6.283185307


class Ctx:
    """Coordinates and shape masks every painter starts from."""

    def __init__(self, mat, p):
        n = self.n = Nodes(mat)
        self.p = p
        self.obj = n.new('TexCoord').outputs['Object']
        s = n.new('SeparateXYZ', {0: self.obj}).outputs
        self.x = s[0]
        self.r = n.math('MAXIMUM', n.math('SQRT', n.add(n.mul(s[1], s[1]), n.mul(s[2], s[2]))), .001)
        self.c, self.s = n.math('DIVIDE', s[1], self.r), n.math('DIVIDE', s[2], self.r)
        self.theta = n.math('ARCTAN2', s[2], s[1])
        loc = n.new('Attribute', attribute_name='loc').outputs['Vector']
        self.u, self.v, self.w = n.new('SeparateXYZ', {0: loc}).outputs
        self.rnd, self.kind, _ = n.new('SeparateXYZ', {0: n.new('Attribute', attribute_name='meta').outputs['Vector']}).outputs
        self.geo = n.new('NewGeometry').outputs['Normal']
        self.ao = n.new('AmbientOcclusion', {'Distance': p['ao']}, samples=24).outputs['AO']
        near = n.new('AmbientOcclusion', {'Distance': p.get('corner_d', .006)}, samples=16).outputs['AO']
        self.corner = n.math('SUBTRACT', 1., n.ramp(near, .45, .92))
        self.crevice = n.math('SUBTRACT', 1., n.ramp(self.ao, .25, .85))
        self.bevel = n.new('Bevel', {'Radius': p.get('round', .0012)}, samples=8).outputs[0]
        curv = n.math('SUBTRACT', 1., n.new('VectorMath', {0: self.bevel, 1: self.geo}, operation='DOT_PRODUCT').outputs['Value'])
        self.convex = n.mul(n.ramp(curv, .004, .05), n.ramp(near, .75, .97))

    def ring(self, along, across, radial=0.):
        """Coordinates for noise that runs round the wheel: along, across (and radial) are frequencies per metre."""
        n = self.n
        k = self.p.get('arc_r', .5) * along
        return n.vec(n.mul(self.c, k), n.mul(self.s, k), n.add(n.mul(self.x, across), n.mul(self.r, radial)))

    def piece(self, along, across, through=0.):
        """Coordinates inside the piece, shifted per piece."""
        n = self.n
        return n.vec(n.add(n.mul(self.u, along), n.mul(self.rnd, 91.)), n.add(n.mul(self.v, across), n.mul(self.rnd, 37.)),
                     n.add(n.mul(self.w, through), n.mul(self.rnd, 13.)))

    def is_kind(self, k):
        return self.n.math('COMPARE', self.kind, float(k), .25)

    def scale(self, col, f):
        return self.n.new('VectorMath', {0: col, 3: f}, operation='SCALE').outputs[0]

    def finish(self, col, metal, rough, height, wear):
        n = self.n
        col, metal, rough, height = weather(n, self.obj, self.ao, col, metal, rough, height, wear)
        col, metal, rough = for_game(n, col, metal, rough)
        metal = n.mul(metal, self.p.get('metal_up', 1.))
        orm = n.new('CombineColor', {0: n.add(.3, n.mul(self.ao, .7)), 1: rough, 2: metal}).outputs[0]
        bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1., 'Normal': self.bevel}).outputs[0]
        shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': metal})
        emission, out = n.new('Emission'), n.new('OutputMaterial')
        n.t.links.new(shader.outputs[0], out.inputs['Surface'])
        target = n.new('TexImage')
        n.t.nodes.active = target
        return dict(nodes=n, colours={'Diffuse': col, 'ORM': orm}, shader=shader.outputs[0], emission=emission, out=out,
                    target=target)

    def dust(self, col, metal, rough, height, amount, keep_off=0.):
        """Lay dust over what is there: amount 0..1, keep_off where rubbing keeps it away."""
        n = self.n
        amount = n.mul(amount, n.math('SUBTRACT', 1., keep_off), clamp=True)
        tone = n.mix(n.ramp(n.noise(self.obj, 19., 4.), .4, .62), linear('#746c61'), linear(DUST))
        return (n.mix(amount, col, tone), n.mul(metal, n.math('SUBTRACT', 1., amount)), n.lerp(amount, rough, .97),
                n.add(height, n.mul(amount, .00015)))


def rubber(mat, p):
    """Tread rubber: block tops scuffed satin grey, sides darker with dust at the foot, zigzag sipes, moulded letters."""
    k = Ctx(mat, p)
    n = k.n
    top = n.math('LESS_THAN', k.kind, .5) if p['tops'] else 0.
    grain = n.noise(k.obj, 900., 3., .6)
    height = n.mul(grain, .00006)
    cloud = n.add(n.mul(n.noise(k.obj, 9., 5., .62), .6), n.mul(n.noise(k.obj, 60., 4., .65), .4))
    col = n.mix(n.ramp(cloud, .30, .70), linear(p['base']), linear(p['alt']))
    col = k.scale(col, n.add(.92, n.mul(k.rnd, .16)))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', cloud, .5), .30))
    lumps = n.ramp(n.noise(k.obj, 34., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(k.crevice, n.mul(k.corner, .8)), n.mul(n.add(.2, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    clean = 0.
    if p['tops']:
        # scuffing: fine drag marks along the rolling direction, coarse abrasion, chewed edges
        drag = n.ramp(n.noise(k.ring(7., 420.), 1., 4., .6), .42, .66)
        chew = n.ramp(n.noise(k.obj, 130., 5., .7), .40, .60)
        scuff = n.mul(n.add(n.mul(drag, .5), n.mul(chew, .5)), n.ramp(n.noise(k.obj, 15., 3.), .36, .58))
        col = n.mix(n.mul(n.mul(scuff, top), .60), col, linear(p['scuff']))
        rough = n.add(rough, n.mul(n.mul(scuff, top), .10))
        rim = n.mul(k.convex, n.ramp(n.noise(k.obj, 80., 5., .7), .40, .58))
        col = n.mix(n.mul(rim, .55), col, linear('#4d4b48'))
        height = n.add(height, n.mul(n.mul(chew, top), -.00012), n.mul(rim, -.0003))
        # foot of the block: dust climbs a third of the way up, in ragged tongues
        climb = n.add(.002, n.mul(n.noise(k.obj, 45., 5., .7), .017))
        foot = n.mul(n.math('SUBTRACT', 1., n.ramp(k.w, n.mul(climb, .25), climb)), n.math('GREATER_THAN', k.kind, 1.5))
        dust = n.add(dust, n.mul(foot, p['foot']), clamp=True)
        clean = n.mul(top, .55)
        # sipes: zigzag cuts across the block, 1.7 mm wide so that they survive the atlas
        zig = n.mul(n.math('PINGPONG', k.v, .0055), .75)
        d = n.math('PINGPONG', n.add(k.u, zig, p['sipe_off']), p['sipe'] / 2)
        cut = n.mul(n.math('SUBTRACT', 1., n.ramp(d, .0008, .0016)), top)
        col = n.mix(n.mul(cut, .9), col, linear('#0c0c0d'))
        height = n.add(height, n.mul(cut, -.0016))
        rough = n.lerp(cut, rough, .9)
    if p.get('letters'):
        side = n.math('SIGN', k.x)
        face = n.mul(k.is_kind(3), n.mul(n.math('GREATER_THAN', k.r, .5775), n.math('LESS_THAN', k.r, .5945)))
        uu = n.math('DIVIDE', n.mul(k.theta, n.mul(side, -1.)), TAU)
        vv = n.math('DIVIDE', n.math('SUBTRACT', k.r, .5775), .017)
        tex = n.new('TexImage', {0: n.vec(uu, vv)}, image=bpy.data.images[p['letters']], extension='REPEAT', interpolation='Cubic')
        text = n.mul(n.ramp(tex.outputs[0], .30, .70), face)
        lines = n.add(*[n.math('SUBTRACT', 1., n.ramp(n.math('ABSOLUTE', n.math('SUBTRACT', k.r, q)), .0003, .0009)) for q in (.5762, .5953)])
        raised = n.math('MAXIMUM', text, n.mul(lines, k.is_kind(3)))
        col = n.mix(n.mul(raised, .75), col, linear('#5b5955'))
        rough = n.math('SUBTRACT', rough, n.mul(raised, .12))
        height = n.add(height, n.mul(raised, .0007))
        # ozone-brown bloom and road film on the sidewall
        bloom = n.mul(k.is_kind(3), n.ramp(n.noise(k.ring(3., 30., 60.), 1., 5., .65), .40, .66))
        dust = n.add(dust, n.mul(bloom, .22), clamp=True)
        clean = n.math('MAXIMUM', clean, n.mul(raised, .85))
    col, metal, rough, height = k.dust(col, 0., rough, height, dust, clean)
    return k.finish(col, metal, rough, height, p['wear'])


def cord_cast(mat, p):
    """The spokes: amber polyurethane cast round a cord ply that shows faintly through its satin skin, layers on the trimmed edges."""
    k = Ctx(mat, p)
    n = k.n
    edge = k.is_kind(1)
    tow = n.noise(k.piece(14., 200.), 1., 3., .6)                      # rovings, 5 mm, short so that they do not read as grain
    filament = n.noise(k.piece(90., 1100.), 1., 2., .6)                   # filaments
    veil = n.noise(k.piece(420., 26.), 1., 2., .5)                     # stitching across
    resin = n.add(n.mul(n.noise(k.piece(9., 14.), 1., 4., .6), .65), n.mul(n.noise(k.piece(55., 60.), 1., 3.), .35))
    # plain weave of 4.6 mm rovings, seen through the resin: warp and weft take turns on top
    wob = n.mul(n.math('SUBTRACT', n.noise(k.piece(16., 16.), 1., 3.), .5), .006)
    warp, weft = [n.math('SINE', n.mul(n.add(q, wob), 3.14159265 / .0046)) for q in (k.u, k.v)]
    weave = n.add(.5, n.mul(n.math('MULTIPLY', warp, weft), .5))
    f = n.add(n.mul(n.ramp(weave, .0, 1.), .60), n.mul(n.ramp(filament, .36, .64), .30), n.mul(n.ramp(tow, .34, .66), .10))
    col = n.mix(f, linear(p['base']), linear(p['alt']))
    col = n.mix(n.mul(n.ramp(resin, .36, .66), .42), col, linear(p['resin']))
    col = k.scale(col, n.add(.86, n.mul(k.rnd, .26)))
    ply = n.math('PINGPONG', n.add(k.w, .02), .00055)
    layers = n.mix(n.ramp(ply, .00012, .00042), linear(p['ply'][0]), linear(p['ply'][1]))
    layers = n.mix(n.mul(n.ramp(n.noise(k.obj, 300., 3.), .4, .6), .25), layers, linear(p['base']))
    col = n.mix(edge, col, layers)
    rough = n.add(n.lerp(edge, p['rough'], .66), n.mul(n.math('SUBTRACT', resin, .5), .45), n.mul(n.math('SUBTRACT', f, .5), .10))
    height = n.add(n.mul(weave, .00004), n.mul(filament, .00002), n.mul(resin, .00006))
    # light through the leaf: honey in the middle, dark brown where the clamped ends let none through
    end = n.mul(n.math('ABSOLUTE', n.math('SUBTRACT', n.math('DIVIDE', k.u, p['length']), .5)), 2.)
    end = n.add(end, n.mul(n.math('SUBTRACT', resin, .5), .5))
    col = n.mix(n.mul(n.mul(n.math('SUBTRACT', 1., n.ramp(end, .0, .62)), n.math('SUBTRACT', 1., edge)), .55), col, linear(p['core']))
    col = n.mix(n.mul(n.ramp(end, .42, 1.02), n.lerp(edge, .86, .5)), col, linear(p['ends']))
    # stone bruises: the resin whitens round a hit
    cell = n.new('TexVoronoi', {'Vector': k.obj, 'Scale': 21.}, feature='F1')
    pick = n.new('SeparateColor', {0: cell.outputs['Color']}).outputs
    hit = n.mul(n.ramp(n.add(cell.outputs['Distance'], n.mul(n.noise(k.obj, 160., 4., .7), .16)), .20, .10), n.ramp(pick[0], .83, .87))
    col = n.mix(n.mul(hit, .45), col, linear('#8f8068'))
    rough = n.add(rough, n.mul(hit, .2))
    rub = n.mul(k.convex, n.ramp(n.noise(k.obj, 70., 4., .65), .42, .60))
    col = n.mix(n.mul(rub, .4), col, linear('#7d6749'))
    lumps = n.ramp(n.noise(k.obj, 26., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(n.mul(k.crevice, .5), k.corner), n.mul(n.add(.15, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    col, metal, rough, height = k.dust(col, 0., rough, height, dust, n.mul(rub, .6))
    return k.finish(col, metal, rough, height, p['wear'])


def shear(mat, p):
    """The shear belt's edge: plies of glass and aramid cord in dark rubber."""
    k = Ctx(mat, p)
    n = k.n
    ply = n.math('PINGPONG', n.math('SUBTRACT', k.r, .5615), .00105)
    band = n.ramp(ply, .0002, .0008)
    cord = n.ramp(n.noise(k.ring(420., 0., 900.), 1., 2.), .42, .60)
    col = n.mix(band, linear('#252526'), n.mix(cord, linear('#33241a'), linear('#573e27')))
    rough = n.add(.62, n.mul(cord, .12))
    lumps = n.ramp(n.noise(k.obj, 30., 5., .68), .38, .64)
    height = n.add(n.mul(band, .0002), n.mul(cord, .00005))
    dust = n.add(n.mul(k.crevice, n.mul(lumps, .7)), n.mul(lumps, .10), clamp=True)
    col, metal, rough, height = k.dust(col, 0., rough, height, dust)
    return k.finish(col, metal, rough, height, .5)


def metal(mat, p):
    """Every metal here. Options: grain ('turned' along x or r, 'rolled' along the piece, 'milled'), two tone colours,
    pocket (a finish for the milled floors of a centre), tint (heat colours along a spring), tips, soil (drag marks)."""
    k = Ctx(mat, p)
    n = k.n
    mottle = n.ramp(n.add(n.mul(n.noise(k.obj, 6., 4.), .6), n.mul(n.noise(k.obj, 45., 4., .65), .4)), .38, .62)
    col = n.mix(mottle, linear(p['base']), linear(p['alt']))
    col = k.scale(col, n.add(1. - p['spread'] / 2, n.mul(k.rnd, p['spread'])))
    met, rough = p['metal'], p['rough']
    height = n.mul(n.noise(k.obj, 500., 3.), .000003)
    grain = p['grain']
    if grain in ('axial', 'radial'):
        # turned: fine feed marks and broader bands of sheen that run right round
        c = k.x if grain == 'axial' else k.r
        lines = n.noise(n.vec(n.mul(c, 1. / p.get('pitch', .0008)), 0.), 1., 2., .5)
        band = n.noise(n.vec(n.mul(c, 95.), n.mul(k.c, .5), n.mul(k.s, .5)), 1., 4., .6)
        height = n.add(height, n.mul(lines, .000007))
    elif grain == 'rolled':
        lines = n.noise(k.piece(*p.get('grain_f', (1400., 12.))), 1., 3., .6)
        band = n.noise(k.piece(*[q * .12 for q in p.get('grain_f', (1400., 12.))]), 1., 5., .65)
        height = n.add(height, n.mul(lines, .000010))
    else:
        lines = band = n.noise(k.obj, 60., 5., .65)
    if p.get('turned'):
        # Tool marks a texel can hold: ridges a few millimetres apart whose strength changes from pass to pass and round
        # the wheel, over passes 20 to 60 mm wide with their own sheen. x + r runs along every turned face, barrel or lip.
        c = n.add(k.x, k.r)
        fine = n.noise(n.vec(n.mul(c, 330.), n.mul(k.c, .35), n.mul(k.s, .35)), 1., 1., .5)
        step = n.noise(n.vec(n.mul(c, 38.), n.mul(k.c, .2), n.mul(k.s, .2)), 1., 2., .6)
        gate = n.add(.35, n.mul(n.ramp(n.noise(k.ring(2.5, 25., 25.), 1., 3.), .38, .60), .65))
        cut = n.mul(n.mul(n.math('SUBTRACT', fine, .5), gate), p['turned'])
        height = n.add(height, n.mul(cut, .00032))
        col = k.scale(col, n.add(1., n.mul(cut, .95), n.mul(n.math('SUBTRACT', step, .5), .55 * p['turned'])))
        rough = n.add(rough, n.mul(cut, .22), n.mul(n.math('SUBTRACT', step, .5), .45 * p['turned']))
        # heat and hands: straw to brown bloom round the clamped feet, wiped smears elsewhere
        far = n.math('SUBTRACT', 1., n.ramp(n.new('AmbientOcclusion', {'Distance': .055}, samples=16).outputs['AO'], .45, .95))
        bloom = n.mul(far, n.ramp(n.noise(k.obj, 16., 5., .65), .36, .60))
        col = n.mix(n.mul(bloom, .50 * p['turned']), col, linear('#7d6548'))
        smear = n.mul(n.ramp(n.noise(k.ring(9., 30., 30.), 1., 5., .68), .50, .66), n.ramp(n.noise(k.obj, 6., 2.), .42, .58))
        col = n.mix(n.mul(smear, .30 * p['turned']), col, linear('#6f6a62'))
        rough = n.add(rough, n.mul(bloom, .10), n.mul(smear, .16))
    rough = n.add(rough, n.mul(n.math('SUBTRACT', band, .5), p['rough_var'] * 2.4), n.mul(n.math('SUBTRACT', lines, .5), .10))
    col = k.scale(col, n.add(1., n.mul(n.math('SUBTRACT', band, .5), .55), n.mul(n.math('SUBTRACT', lines, .5), .25)))
    if p.get('tint'):
        # Oxide of a heat-set leaf: bronze, going through straw to blue-grey towards the feet, different on every spring.
        t = n.add(n.mul(n.math('ABSOLUTE', n.math('SUBTRACT', n.math('DIVIDE', k.u, p['tint']), .5)), 2.),
                  n.mul(n.math('SUBTRACT', k.rnd, .5), .34), n.mul(n.math('SUBTRACT', n.noise(k.piece(14., 9.), 1., 4., .6), .5), .7))
        col = n.mix(n.mul(n.ramp(t, .34, .56), .60), col, linear('#7c674a'))
        col = n.mix(n.mul(n.ramp(t, .54, .74), .75), col, linear('#5b4a4c'))
        col = n.mix(n.mul(n.ramp(t, .72, .92), .80), col, linear('#4c545d'))
    keep = 0.
    if p.get('pocket'):
        # kinds 0 and 1: floors and walls between the raised lips, painted or left as milled; the lips are faced bright
        q = p['pocket']
        inside = n.math('LESS_THAN', k.kind, 1.5)
        inside = n.mul(inside, n.math('SUBTRACT', 1., n.mul(k.convex, .8)))
        tone = n.mix(mottle, linear(q['base']), linear(q['alt']))
        pebble = n.noise(k.obj, 700., 2.)
        col = n.mix(inside, col, tone)
        met = n.lerp(inside, met, q['metal'])
        rough = n.lerp(inside, rough, n.add(q['rough'], n.mul(n.math('SUBTRACT', pebble, .5), .15)))
        height = n.add(height, n.mul(n.mul(inside, pebble), .00002))
    # rubbed edges, contact wear
    broken = n.ramp(n.noise(k.obj, 48., 5., .65), .38, .60)
    bare = n.mul(n.mul(k.convex, broken), p['edge'], clamp=True)
    if p.get('tips'):
        lo, hi = p['tips']
        worn = n.mul(n.ramp(n.add(k.w, n.mul(n.math('SUBTRACT', n.noise(k.obj, 38., 5., .65), .5), .016)), lo, hi), p.get('tip_wear', .8))
        bare = n.add(bare, worn, clamp=True)
        keep = worn
    if p.get('soil'):
        # drag marks where the blade goes through the ground: fine, up and down the blade, fading towards its root
        drag = n.mul(n.ramp(n.noise(n.vec(n.mul(k.v, 700.), n.mul(k.w, 22.), n.mul(k.rnd, 50.)), 1., 3., .6), .48, .68), n.ramp(k.w, .004, .028))
        bare = n.add(bare, n.mul(drag, p['soil']), clamp=True)
        rough = n.add(rough, n.mul(drag, .08))
        height = n.add(height, n.mul(drag, -.00003))
    if p.get('scuffs'):
        patch = n.ramp(n.noise(k.ring(5., 14.), 1., 3.), .44, .64)
        streak = n.mul(n.ramp(n.noise(k.ring(5., 260.), 1., 4., .6), .48, .68), patch)
        bare = n.add(bare, n.mul(streak, p['scuffs']), clamp=True)
    col = n.mix(bare, col, linear(p['bare']))
    met = n.lerp(bare, met, 1.)
    rough = n.lerp(bare, rough, p['bare_rough'])
    if p.get('knocks'):
        cell = n.new('TexVoronoi', {'Vector': k.obj, 'Scale': 17.}, feature='F1')
        pick = n.ramp(n.new('SeparateColor', {0: cell.outputs['Color']}).outputs[0], .84, .88)
        height = n.add(height, n.mul(n.mul(n.ramp(cell.outputs['Distance'], .36, 0.), pick), -.0005 * p['knocks']))
    lumps = n.ramp(n.noise(k.obj, 28., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(n.mul(k.crevice, .7), n.mul(k.corner, 1.1)), n.mul(n.add(.12, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    if p.get('patches'):
        blot = n.ramp(n.noise(k.ring(2.4, 7.), 1., 5., .62), .48, .68)
        dust = n.add(dust, n.mul(n.mul(blot, n.add(.35, n.mul(lumps, .65))), p['patches']), clamp=True)
    col, met, rough, height = k.dust(col, met, rough, height, dust, n.math('MAXIMUM', n.mul(bare, .6), keep))
    return k.finish(col, met, rough, height, p['wear'])


R = dict(builder=rubber, base='#272729', alt='#2c2c2d', scuff='#3f3d3a', rough=.62, ao=.025, round=.0012, corner_d=.008, dust=.62,
         film=.045, foot=.62, tops=True, sipe=.0145, sipe_off=.002, wear=.22)
M = dict(builder=metal, metal=1., rough_var=.10, spread=.06, grain=None, edge=.35, bare='#d6d8da', bare_rough=.26, dust=.45,
         film=.03, ao=.02, corner_d=.005, round=.0008, wear=.8)
AL = dict(M, base='#a3a6ab', alt='#93969c', rough=.32)
TI = dict(M, base='#918b83', alt='#7d7770', rough=.37, bare='#cdc8bf', bare_rough=.30, spread=.14)
# The mod's stainless 304 hex heads (Hardware: #b1ada7, roughness .38, metal .96). Between that metalness and the .45 of
# the other metals here, so that they belong with the chassis bolts and still show their flats in shade.
STEEL = dict(M, base='#b1ada7', alt='#a49f98', rough=.38, metal_up=1.5, edge=.45, round=.0004, spread=.16)

EARTH = dict(
    Tread=R,
    Lug=dict(R, sipe=.080, sipe_off=-.002),
    Casing=dict(R, tops=False, dust=1.05, film=.16, letters='BajaEarthLetters', rough=.70),
    Floor=dict(R, tops=False, base='#101010', alt='#151413', dust=.12, film=.0, rough=.85),
    Urethane=dict(R, tops=False, base='#2a2a2d', alt='#2f2f31', rough=.46, dust=.7, film=.06),
    Shear=dict(M, builder=shear),
    Leaf=dict(M, builder=cord_cast, base='#3c2f20', alt='#4a3a27', resin='#2f251a', core='#5f4a2b', ends='#16110d', length=.205, ply=('#4e3a26', '#7a6040'), rough=.30, dust=.6, film=.05,
              round=.0010, wear=.6),
    Rim=dict(AL, grain='axial', pitch=.0009, film=.05),
    Centre=dict(AL, grain='radial', pitch=.0007, edge=.6, round=.0016, wear=.8,
                pocket=dict(base='#404246', alt='#4a4c50', metal=.2, rough=.55)),
    Clamp=dict(M, base='#937545', alt='#84683c', metal=.95, rough=.36, grain='radial', pitch=.0010, edge=.75, bare='#cfc7b4', film=.05,
               round=.0010, scuffs=.12),
    Bolt=STEEL,
    Cap=dict(M, base='#36373a', alt='#404145', metal=.3, rough=.42, grain='radial', edge=.7),
)
MARS = dict(
    Plate=dict(TI, grain='rolled', grain_f=(1300., 10.), scuffs=.35, knocks=1., dust=.95, film=.035, patches=.26, corner_d=.009, edge=.5,
               ao=.03),
    Cleat=dict(TI, base='#8b857d', alt='#76716a', grain='rolled', grain_f=(900., 9.), tips=(.0285, .0345), soil=.45, dust=.9, film=.05,
               corner_d=.009, edge=.7),
    Rib=dict(TI, base='#8b857d', alt='#76716a', tips=(.0100, .0140), soil=.2, dust=.8, film=.05, corner_d=.007, edge=.6),
    Rivet=dict(STEEL, dust=.6),
    Band=dict(M, base='#3f444b', alt='#4b4a4b', metal=.85, rough=.42, grain='axial', edge=.6, dust=.6, film=.10, spread=0.),
    Spring=dict(M, base='#6f5a45', alt='#57493d', metal=.9, rough=.40, rough_var=.12, grain='rolled', grain_f=(9., 1100.), tint=.47, spread=.24,
                edge=.75, bare='#b3a48f', bare_rough=.30, dust=.55, film=.05, round=.0008),
    Rim=dict(AL, base='#9b9b9d', alt='#8a8a8b', bare='#c8c9ca', grain=None, turned=1.35, rough=.33, film=.035, dust=1.05, corner_d=.012, ao=.03,
             edge=.7, round=.0014, wear=.6),
    Centre=dict(AL, base='#aeaba5', alt='#a19e98', grain='radial', pitch=.0007, edge=.6, round=.0016,
                pocket=dict(base='#5d5b56', alt='#686660', metal=.7, rough=.50)),
    Clamp=dict(M, base='#55575b', alt='#606266', metal=.5, rough=.45, edge=.8, dust=.55, spread=.10, bare='#c3c6ca'),
    Bolt=STEEL,
    Cap=dict(M, base='#36373a', alt='#404145', metal=.3, rough=.42, grain='radial', edge=.7),
)
SURFACES = {f'{s}_{k}': v for s, table in (('WheelEarthBaja', EARTH), ('WheelMarsBaja', MARS)) for k, v in table.items()}
