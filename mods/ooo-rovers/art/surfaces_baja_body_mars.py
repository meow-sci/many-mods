"""Surfaces of the Mars Baja truck's body: titanium tube, machined and anodised aluminium, white thermal paint, gold film
insulation, carbon composite. The metals use surfaces_baja's painter.

baja_body_mars.py gives tubes the corner attribute 'loc' = (metres along, share of the way round, radius) and 'meta' =
(random per piece, length of the tube, 1 where its ends are welded); machined plates and the screen carry their place in the
picture, decks a 1 in z. Red dust lies on everything: thickest low down, in corners and on faces that look up."""
import bpy

import surfaces_baja as sb
from surfaces import linear

PAD = 1.0                    # height of the object's origin above the ground at ride height


class Ctx(sb.Ctx):
    def __init__(self, mat, p):
        super().__init__(mat, p)
        n = self.n
        pos = n.new('SeparateXYZ', {0: self.obj}).outputs
        self.h = n.add(pos[2], PAD)
        nrm = n.new('SeparateXYZ', {0: self.geo}).outputs
        self.up = n.ramp(nrm[2], .35, .95)
        self.wall = n.math('SUBTRACT', 1., n.ramp(n.math('ABSOLUTE', nrm[2]), .25, .7))
        self.low = n.math('SUBTRACT', 1., n.ramp(n.add(self.h, n.mul(n.math('SUBTRACT', n.noise(self.obj, 6., 4., .6), .5), .5)), .60, 1.30))
        self.hot = n.new('SeparateXYZ', {0: n.new('Attribute', attribute_name='meta').outputs['Vector']}).outputs[2]
        self.side = n.vec(n.mul(pos[0], 1.), n.mul(pos[1], 1.), n.mul(pos[2], .07))

    def dust(self, col, metal, rough, height, amount, keep_off=0.):
        """Fine iron-red dust over what is there. amount is the painter's own share (corners, film). What settles lies as an even
        veil that thins where boots and gloves pass; spray from the wheels is a fine speckle low on the walls."""
        n, q = self.n, self.p.get('red', 1.)
        drift = n.ramp(n.noise(self.obj, 3.2, 3., .5), .34, .66)
        grain = n.ramp(n.noise(self.obj, 260., 4., .72), .32, .68)
        speck = n.ramp(n.noise(self.obj, 120., 5., .74), .47, .64)
        veil = n.mul(n.mul(self.up, n.add(.09, n.mul(drift, .12))), n.mul(n.add(.72, n.mul(grain, .56)), q))
        splash = n.mul(n.mul(self.low, n.add(.05, n.mul(drift, .06), n.mul(speck, .20))), q)
        runs = n.mul(n.mul(self.wall, n.ramp(n.noise(self.side, 48., 5., .62), .52, .74)), .10 * q)
        amount = n.add(n.mul(amount, n.add(.60, n.mul(self.low, .6))), veil, splash, runs, clamp=True)
        amount = n.mul(amount, n.math('SUBTRACT', 1., keep_off), clamp=True)
        amount = n.math('MINIMUM', amount, .80)
        tone = n.mix(n.ramp(n.noise(self.obj, 9., 3.), .38, .64), linear('#8d7563'), linear('#a38a77'))
        return (n.mix(amount, col, tone), n.mul(metal, n.math('SUBTRACT', 1., amount)), n.lerp(amount, rough, .95),
                n.add(height, n.mul(amount, .00015)))

    def finish(self, col, metal, rough, height, wear):
        n = self.n
        if self.p.get('heat'):
            # Oxide colours in the last centimetres of a welded tube: straw, then a breath of violet and blue at the bead.
            end = n.math('MINIMUM', self.u, n.math('SUBTRACT', self.kind, self.u))
            end = n.add(end, n.mul(n.math('SUBTRACT', n.noise(self.obj, 40., 4., .6), .5), .03))
            on = n.mul(self.hot, self.p['heat'])
            for lo, hi, c, k in ((.045, .115, '#a58a55', .75), (.028, .062, '#6d5a72', .65), (.012, .040, '#5b6f88', .7)):
                col = n.mix(n.mul(n.math('SUBTRACT', 1., n.ramp(end, lo, hi)), n.mul(on, k)), col, linear(c))
        return super().finish(col, metal, rough, height, wear)


def metal(mat, p):
    """surfaces_baja's metal, under this truck's dust."""
    old, sb.Ctx = sb.Ctx, Ctx
    try:
        return sb.metal(mat, p)
    finally:
        sb.Ctx = old


def machined(mat, p):
    """Milled and anodised aluminium: fine tool marks, bright broken edges, and the pockets of the big plates (loc z 1),
    chemically milled a shade darker than the lands between them."""
    k = Ctx(mat, p)
    n = k.n
    pos = n.new('SeparateXYZ', {0: k.obj}).outputs
    cloud = n.add(n.mul(n.noise(k.obj, 3.5, 4., .55), .6), n.mul(n.noise(k.obj, 38., 4., .6), .4))
    marks = n.noise(n.vec(n.mul(pos[0], 26.), n.mul(pos[1], 26.), n.mul(pos[2], 340.)), 1., 3., .6)
    col = n.mix(n.ramp(cloud, .36, .64), linear(p['base']), linear(p['alt']))
    col = k.scale(col, n.add(1., n.mul(n.math('SUBTRACT', marks, .5), .30)))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', cloud, .5), .35), n.mul(n.math('SUBTRACT', marks, .5), .25))
    height = n.mul(marks, .00002)
    plate = n.math('GREATER_THAN', k.w, .9)
    tex = n.new('TexImage', {0: n.vec(k.u, k.v)}, image=bpy.data.images['MarsBajaPockets'], extension='EXTEND', interpolation='Linear')
    rg = n.new('SeparateColor', {0: tex.outputs[0]}).outputs
    deep = n.mul(rg[0], plate)
    foot = n.mul(deep, n.math('SUBTRACT', 1., n.ramp(rg[1], .10, .75)))
    col = n.mix(n.mul(deep, .55), col, linear('#787673'))
    lip = n.mul(n.mul(n.ramp(rg[0], .02, .25), n.math('SUBTRACT', 1., n.ramp(rg[0], .35, .75))), plate)
    col = n.mix(n.mul(lip, .45), col, linear('#c0c3c6'))
    rough = n.add(rough, n.mul(deep, .10))
    height = n.add(height, n.mul(deep, -.0032))
    bare = n.mul(n.mul(k.convex, n.ramp(n.noise(k.obj, 55., 5., .65), .36, .58)), p['edge'], clamp=True)
    col = n.mix(bare, col, linear(p['bare']))
    rough = n.lerp(bare, rough, p['bare_rough'])
    rub = n.mul(n.ramp(n.noise(n.vec(n.mul(pos[0], 60.), n.mul(pos[1], 14.), n.mul(pos[2], 30.)), 1., 5., .7), .56, .70), n.ramp(n.noise(k.obj, 4., 2.), .48, .60))
    col = n.mix(n.mul(rub, .22), col, linear('#c3c5c7'))
    lumps = n.ramp(n.noise(k.obj, 60., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(n.mul(k.crevice, .6), k.corner, n.mul(foot, .55)), n.mul(n.add(.25, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    col, met, rough, height = k.dust(col, p['metal'], rough, height, dust)
    return k.finish(col, met, rough, height, p['wear'])


def white(mat, p):
    """Thermal control paint on composite and sheet: fine orange peel, chalky patches, stained runs, chipped edges."""
    k = Ctx(mat, p)
    n = k.n
    cloud = n.add(n.mul(n.noise(k.obj, 5., 5., .6), .6), n.mul(n.noise(k.obj, 48., 4., .65), .4))
    col = n.mix(n.ramp(cloud, .34, .68), linear(p['base']), linear(p['alt']))
    col = k.scale(col, n.add(.97, n.mul(k.rnd, .06)))
    peel = n.noise(k.obj, 520., 2., .5)
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', cloud, .5), .30))
    height = n.mul(peel, .000022)
    # Brown staining where dust has been wiped and left a tint, and in runs down the walls.
    stain = n.mul(n.ramp(n.noise(k.obj, 7.5, 5., .64), .47, .68), n.ramp(n.noise(k.obj, 60., 5., .7), .34, .62))
    runs = n.mul(k.wall, n.ramp(n.noise(k.side, 70., 5., .65), .54, .72))
    col = n.mix(n.add(n.mul(stain, .16), n.mul(runs, .14), clamp=True), col, linear('#a08a74'))
    # Threaded inserts in the decks (loc z 1), every 100 mm: a steel bush flush with the skin, its hole filled with shadow and dust.
    pos = n.new('SeparateXYZ', {0: k.obj}).outputs
    away = n.math('SQRT', n.add(*[n.math('POWER', n.math('SUBTRACT', n.math('PINGPONG', n.add(pos[i], 10.), .05), .05), 2.) for i in (0, 1)]))
    deck = n.math('GREATER_THAN', k.w, .9)
    bush = n.mul(n.math('SUBTRACT', 1., n.ramp(away, .0066, .0078)), deck)
    bore = n.mul(n.math('SUBTRACT', 1., n.ramp(away, .0030, .0042)), deck)
    height = n.add(height, n.mul(bore, -.0010), n.mul(n.mul(n.ramp(away, .0062, .0072), bush), -.0003))
    # Chips along edges and a few on open faces: grey primer round bare metal.
    chew = n.ramp(n.noise(k.obj, 85., 5., .72), .48, .60)
    edge = n.mul(n.mul(k.convex, chew), p['edge'], clamp=True)
    cell = n.new('TexVoronoi', {'Vector': k.obj, 'Scale': 14.}, feature='F1')
    pick = n.new('SeparateColor', {0: cell.outputs['Color']}).outputs
    knock = n.mul(n.ramp(n.add(cell.outputs['Distance'], n.mul(n.noise(k.obj, 190., 4., .7), .10)), .125, .10), n.ramp(pick[0], .90, .92))
    chip = n.math('MAXIMUM', edge, knock)
    col = n.mix(chip, col, linear('#76787a'))
    met = n.mul(chip, .7)
    rough = n.lerp(chip, rough, .42)
    height = n.add(height, n.mul(chip, -.00012))
    col = n.mix(bore, n.mix(bush, col, linear('#94918c')), linear('#3a3531'))
    met = n.math('MAXIMUM', met, n.mul(n.math('SUBTRACT', bush, bore), .9))
    rough = n.lerp(bush, rough, .42)
    lumps = n.ramp(n.noise(k.obj, 26., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(n.mul(k.crevice, .7), k.corner), n.mul(n.add(.2, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    col, met, rough, height = k.dust(col, met, rough, height, dust)
    return k.finish(col, met, rough, height, p['wear'])


def foil(mat, p):
    """Gold-coated polyimide film over many layers: crumpled into facets, creased, dull where it was handled."""
    k = Ctx(mat, p)
    n = k.n
    warp = n.new('VectorMath', {0: k.obj, 1: n.new('VectorMath', {0: n.new('TexNoise', {'Vector': k.obj, 'Scale': 9., 'Detail': 3.}).outputs[1],
                                                                  3: .045}, operation='SCALE').outputs[0]}, operation='ADD').outputs[0]
    big = n.new('TexVoronoi', {'Vector': warp, 'Scale': 17.}, feature='F1').outputs['Distance']
    mid = n.new('TexVoronoi', {'Vector': warp, 'Scale': 44.}, feature='F1').outputs['Distance']
    ridge = n.math('SUBTRACT', 1., n.mul(n.math('ABSOLUTE', n.math('SUBTRACT', n.noise(warp, 26., 3., .55), .5)), 5.))
    crease = n.ramp(ridge, .72, 1.)
    height = n.add(n.mul(big, .0075), n.mul(mid, .0024), n.mul(crease, .0012), n.mul(n.noise(k.obj, 240., 3.), .00012))
    tone = n.add(n.mul(big, .7), n.mul(n.noise(k.obj, 12., 5., .6), .5))
    col = n.mix(n.ramp(tone, .25, .80), linear(p['base']), linear(p['alt']))
    col = n.mix(n.mul(crease, .35), col, linear('#d9b270'))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', n.noise(k.obj, 30., 5., .7), .5), .45))
    lumps = n.ramp(n.noise(k.obj, 30., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(k.crevice, k.corner), n.mul(n.add(.1, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    col, met, rough, height = k.dust(col, p['metal'], rough, height, dust)
    return k.finish(col, met, rough, height, p['wear'])


def composite(mat, p):
    """Carbon fibre skin: broad tows of a coarse weave under a satin coat, scuffed by boots on top."""
    k = Ctx(mat, p)
    n = k.n
    pos = n.new('SeparateXYZ', {0: k.obj}).outputs
    w1, w2 = [n.math('SINE', n.mul(n.add(q, r), 3.14159265 / .0115)) for q, r in ((pos[0], pos[2]), (pos[1], pos[2]))]
    weave = n.ramp(n.mul(w1, w2), -.4, .4)
    cloud = n.add(n.mul(n.noise(k.obj, 6., 5., .6), .6), n.mul(n.noise(k.obj, 55., 4., .65), .4))
    col = n.mix(n.mul(weave, .8), linear(p['base']), linear(p['alt']))
    col = k.scale(col, n.add(.82, n.mul(cloud, .36)))
    rough = n.add(p['rough'], n.mul(weave, -.07), n.mul(n.math('SUBTRACT', cloud, .5), .35))
    height = n.add(n.mul(weave, .00006), n.mul(cloud, .0002))
    scuff = n.mul(n.mul(k.up, n.ramp(n.noise(n.vec(n.mul(pos[0], 40.), n.mul(pos[1], 9.)), 1., 5., .7), .52, .70)), n.ramp(n.noise(k.obj, 4., 3.), .42, .60))
    col = n.mix(n.mul(scuff, .35), col, linear('#6e6c69'))
    rub = n.mul(k.convex, n.ramp(n.noise(k.obj, 80., 5., .7), .42, .60))
    col = n.mix(n.mul(rub, .45), col, linear('#6d6e70'))
    lumps = n.ramp(n.noise(k.obj, 22., 6., .68), .38, .64)
    dust = n.add(n.mul(n.add(k.crevice, k.corner), n.mul(n.add(.25, lumps), p['dust'])), n.mul(lumps, p['film']), clamp=True)
    col, met, rough, height = k.dust(col, .06, rough, height, dust)
    return k.finish(col, met, rough, height, p['wear'])


def display(mat, p):
    """Dark coated glass. Screens (loc z 1) show a faint page: heading tape, a map grid, bars."""
    k = Ctx(mat, p)
    n = k.n
    screen = n.math('GREATER_THAN', k.w, .5)
    cell = lambda x, w: n.math('SUBTRACT', 1., n.ramp(n.math('PINGPONG', x, w / 2), .006, .016))
    box = lambda x0, x1, y0, y1: n.mul(n.mul(n.math('GREATER_THAN', k.u, x0), n.math('LESS_THAN', k.u, x1)),
                                       n.mul(n.math('GREATER_THAN', k.v, y0), n.math('LESS_THAN', k.v, y1)))
    grid = n.mul(n.math('MAXIMUM', cell(k.u, .11), cell(k.v, .14)), box(.06, .62, .10, .78))
    level = n.new('TexWhiteNoise', {'W': n.math('FLOOR', n.mul(k.v, 11.))}, noise_dimensions='1D').outputs[0]
    bars = n.mul(n.mul(box(.68, .94, .10, .78), n.math('LESS_THAN', k.u, n.add(.70, n.mul(level, .22)))), n.math('GREATER_THAN', n.math('FRACT', n.mul(k.v, 11.)), .45))
    tape = n.mul(box(.06, .94, .84, .93), n.math('GREATER_THAN', n.math('FRACT', n.mul(k.u, 24.)), .55))
    col = linear('#14181c')
    for f, c, q in ((grid, '#4c6664', .45), (bars, '#8d7a4c', .65), (tape, '#8b9694', .5)):
        col = n.mix(n.mul(n.mul(f, screen), q), col, linear(c))
    dust = n.mul(n.ramp(n.noise(k.obj, 55., 5., .68), .44, .70), .12)
    col, met, rough, height = k.dust(col, 0., .16, 0., dust, .55)
    return k.finish(col, met, rough, height, .3)


M = dict(sb.M, builder=metal, dust=.75, film=.02, ao=.05, corner_d=.012, round=.0016, wear=.45)
AL = dict(M, builder=machined, base='#9f9e9c', alt='#92908e', rough=.40, edge=.9, bare='#cfd1d3', bare_rough=.30, film=.02, wear=.32)
STEEL = dict(sb.STEEL, builder=metal, dust=.6, ao=.03, corner_d=.008, round=.0006)
TABLE = dict(
    Titanium=dict(M, base='#aaa49b', alt='#9f998f', metal=1., rough=.42, dust=.42, bare='#c8c3ba', bare_rough=.34, spread=.07, grain='rolled', grain_f=(4., 90.), heat=.7),
    Weld=dict(M, base='#b0aba9', alt='#8f8794', metal=1., rough=.36, spread=.2, edge=.2, dust=.4),
    Aluminium=AL,
    GoldAnodise=dict(M, base='#b08638', alt='#9e752e', metal=.85, rough=.36, edge=.85, bare='#c9cbcd', bare_rough=.30, spread=.06, film=.02, red=.7),
    Bolt=STEEL,
    Black=dict(M, base='#2c2d30', alt='#36373a', metal=.25, rough=.46, edge=.8, red=.55, bare='#a9abae', spread=.10),
    Belly=dict(AL, base='#85868a', alt='#75767a', knocks=1.6, scuffs=.3, red=1.25),
    Rubber=dict(M, base='#29292b', alt='#313133', red=.6, metal=0., rough=.66, rough_var=.04, edge=.15, bare='#4b4a48', bare_rough=.7),
    White=dict(builder=white, base='#b9b7b0', alt='#b0aea6', rough=.58, edge=.75, dust=.85, film=.05, ao=.06, corner_d=.012, round=.0025, wear=.35),
    Foil=dict(builder=foil, base='#985d1f', alt='#bd8436', metal=.92, rough=.27, dust=.5, film=.02, ao=.06, corner_d=.010, round=.004, wear=.25, red=.55),
    Composite=dict(builder=composite, base='#2b2d30', alt='#3a3d41', rough=.46, dust=.9, film=.03, ao=.07, corner_d=.014, wear=.3, red=.62),
    Display=dict(builder=display, ao=.02, wear=.3, red=.3),
)
SURFACES = {f'BodyMarsBaja_{k}': dict(v) for k, v in TABLE.items()}
