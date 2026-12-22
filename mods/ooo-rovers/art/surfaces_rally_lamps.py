"""Surfaces of the rally driving lamps (picked up by surfaces.py): powder-coated and bare cast aluminium, a chromed bezel, a
faceted mirror, the glass's moulded rim, moulded plastic and rubber.

A part reflects nothing in the game but the sun, so chrome painted as plain metal comes out as a flat grey disc. Here the
mirror wears a ray-traced picture of itself (rally_lamps.py --stage optic), and its normals lean towards the front: a real
mirror shows what lies ahead of it wherever one looks into it, so all of it should answer the light and not only the half that
faces the sun. The facets stay in the normal map and catch the sun's highlight one by one. The bezel gets the bright and dark
bands that chrome shows across a rounded edge.
"""
import math

import bpy

from surfaces import linear
from surfaces_baja import M, STEEL, Ctx, metal

MARK = 'RallyLampMark'


def images(lettering, lamps, pivot):
    """The pictures the painters look up; call it in the open file before the bake."""
    import spec
    for size in lamps:
        for which in ('chrome', 'lit', 'slope'):
            name = f'rally_{size}_{which}'
            old = bpy.data.images.get(name)
            if old:
                bpy.data.images.remove(old)
            im = bpy.data.images.load(str(spec.OUT / f'rally_optic_{size}_{which}.exr'))
            im.name = name
            im.colorspace_settings.name = 'Non-Color'
    # (text, middle along, letter height, middle across) on a 60 x 30 mm field
    lettering(MARK, [('RALLY LED', .030, .0062, .0205), ('5700 K', .030, .0046, .0105)], .060, .030, 4000.)
    SURFACES['RallyLamps_Housing']['axes'] = tuple(lamps[s]['axis'] - pivot for s in 'SL')
    for size, q in lamps.items():
        shape = {k: q[k] for k in ('bowl', 'lip', 'front')}
        for s in ('Bowl', 'Bezel', 'Glass'):
            SURFACES[f'RallyLamps_{s}{size}'].update(shape, axis=q['axis'] - pivot, radius=q['R'], rear=q['front'] - q['ring'] + .0045)


def sub(n, a, b):
    return n.math('SUBTRACT', a, b)


def finish(k, col, met, rough, height, normal, emit=None):
    """Like Ctx.finish without its shading rules for the game's metals: these painters set metal and roughness as they ship."""
    n = k.n
    orm = n.new('CombineColor', {0: n.add(.3, n.mul(k.ao, .7)), 1: rough, 2: met}).outputs[0]
    bump = n.new('Bump', {'Height': height, 'Distance': 1., 'Strength': 1., 'Normal': normal}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': rough, 'Metallic': met})
    emission, out = n.new('Emission'), n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    colours = {'Diffuse': col, 'ORM': orm}
    if emit is not None:
        colours['Emissive'] = n.vec(emit, emit, emit) if not hasattr(emit, 'type') or emit.type == 'VALUE' else emit
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours=colours, shader=shader.outputs[0], emission=emission, out=out, target=target)


def pits(k, scale, reach, share, facing=None):
    """Stone chips: small ragged spots. scale: cells per metre, reach: size in cells, share of the cells that have one.
    Returns (the chip, the raised rim round it)."""
    n = k.n
    cell = n.new('TexVoronoi', {'Vector': k.obj, 'Scale': scale}, feature='F1')
    pick = n.new('SeparateColor', {0: cell.outputs['Color']}).outputs
    d = n.add(cell.outputs['Distance'], n.mul(sub(n, n.noise(k.obj, scale * 5., 3., .7), .5), reach * 1.3))
    size = n.mul(reach, n.add(.35, n.mul(pick[1], .9)))
    on = n.math('LESS_THAN', pick[0], n.mul(share, facing) if facing is not None else share)
    inner = n.mul(n.ramp(d, size, n.mul(size, .75)), on)
    outer = n.mul(n.ramp(d, n.mul(size, 1.45), n.mul(size, 1.1)), on)
    return inner, sub(n, outer, inner)


def around(k, along, across=0.):
    """Coordinates for noise that runs round the lamp without a seam: along is a frequency per metre at 0.1 m radius."""
    n = k.n
    a = n.math('DIVIDE', k.u, n.math('MAXIMUM', k.w, .001))
    f = .1 * along
    return n.vec(n.mul(n.math('COSINE', a), f), n.mul(n.math('SINE', a), f), n.mul(k.v, across))


def front(k):
    """The normal's share along the beam, -1 to 1 (Blender's +y)."""
    return k.n.new('SeparateXYZ', {0: k.geo}).outputs[1]


def turned(k, p, nr, nf):
    """The normal of a body turned about the beam: nr outward, nf forward."""
    n = k.n
    s = n.new('SeparateXYZ', {0: k.obj}).outputs
    x, z = s[0], sub(n, s[2], p['axis'])
    r = n.math('MAXIMUM', n.math('SQRT', n.add(n.mul(x, x), n.mul(z, z))), .001)
    v = n.vec(n.mul(n.math('DIVIDE', x, r), nr), nf, n.mul(n.math('DIVIDE', z, r), nr))
    return n.new('VectorMath', {0: v}, operation='NORMALIZE').outputs[0]


def cell_dust(k, p, extra=0.):
    n = k.n
    lumps = n.ramp(n.noise(k.obj, 40., 6., .68), .38, .64)
    return n.add(n.mul(n.add(n.mul(k.crevice, .5), n.mul(k.corner, 1.1)), n.mul(n.add(.10, lumps), p['dust'])), n.mul(lumps, p['film']), extra, clamp=True)


def bowl(mat, p):
    k = Ctx(mat, p)
    n = k.n
    s = n.new('SeparateXYZ', {0: k.obj}).outputs
    x, z = n.math('DIVIDE', s[0], p['bowl']), n.math('DIVIDE', sub(n, s[2], p['axis']), p['bowl'])
    r = n.math('SQRT', n.add(n.mul(x, x), n.mul(z, z)))
    uv = n.vec(n.add(.5, n.mul(x, .4985)), n.add(.5, n.mul(z, .4985)))
    look = lambda which: n.new('TexImage', {'Vector': uv}, image=bpy.data.images[f"rally_{p['size']}_{which}"], extension='EXTEND',
                               interpolation='Cubic').outputs[0]
    picture = look('chrome')
    tone = n.new('SeparateColor', {0: picture}).outputs
    peak = n.math('MAXIMUM', n.math('MAXIMUM', tone[0], tone[1]), .001)
    # squeeze the picture's range into what a diffuse map holds: whites stay below blow-out, blacks stay open
    squeezed = n.math('DIVIDE', n.mul(peak, 1.12), n.add(peak, .50))
    col = k.scale(picture, n.math('DIVIDE', n.add(squeezed, .012), peak))
    # the step between two rings of facets: one fine dark line
    for at in (.20, .47, .74):
        step = sub(n, 1., n.ramp(n.math('ABSOLUTE', sub(n, r, at)), .002, .0055))
        col = k.scale(col, sub(n, 1., n.mul(step, .55)))
    # mirror coating: fine haze and a few water marks, more towards the rim; dust that crept past the seal
    haze = n.mul(n.ramp(n.noise(k.obj, 26., 5., .65), .42, .66), n.ramp(r, .35, 1.))
    col = n.mix(n.mul(haze, .16), col, linear('#9a9894'))
    dust = n.mul(n.mul(n.ramp(r, .84, 1.), n.ramp(n.noise(k.obj, 60., 6., .7), .36, .64)), .42)
    col = n.mix(dust, col, linear('#857c70'))
    # chips in the glass in front of it: small stars
    star, ring = pits(k, 48., .055, .16)
    col = n.mix(n.mul(star, .8), col, linear('#dfe4e4'))
    col = n.mix(n.mul(ring, .4), col, linear('#4a4f52'))
    met = n.mul(.50, sub(n, 1., n.mul(dust, .8)))
    rough = n.add(.20, n.mul(haze, .10), n.mul(dust, .5))
    fwd = n.new('VectorMath', {0: n.new('VectorMath', {0: k.geo, 3: 1. - p['lean']}, operation='SCALE').outputs[0], 1: (0., p['lean'], 0.)},
                operation='ADD').outputs[0]
    fwd = n.new('VectorMath', {0: fwd}, operation='NORMALIZE').outputs[0]
    slope = n.new('SeparateColor', {0: look('slope')}).outputs
    tilt = n.vec(n.mul(sub(n, slope[0], .5), -p['facet']), 0., n.mul(sub(n, slope[1], .5), -p['facet']))
    fwd = n.new('VectorMath', {0: n.new('VectorMath', {0: fwd, 1: tilt}, operation='ADD').outputs[0]}, operation='NORMALIZE').outputs[0]
    lit = n.new('SeparateColor', {0: look('lit')}).outputs[1]
    glow = n.add(.10, n.mul(n.math('DIVIDE', lit, n.add(lit, .75)), 1.05))
    glow = n.mul(glow, sub(n, 1., n.mul(n.add(dust, n.mul(star, .3)), .35)), clamp=True)
    return finish(k, col, met, rough, 0., fwd, glow)


def glass(mat, p):
    """Between bezel and mirror: the gasket's black lip, then the lens's moulded rim, pale and polished, with a dark line
    where the two meet. It glows a little with the lamp on."""
    k = Ctx(mat, p)
    n = k.n
    t = n.mul(sub(n, p['lip'], k.w), 1000.)                                    # millimetres in from the bezel
    lens = n.ramp(t, .9, 1.2)
    bead = n.mul(n.ramp(t, 1.5, 2.1), sub(n, 1., n.ramp(t, 2.7, 3.5)))
    wave = n.noise(around(k, 34.), 1., 3., .6)
    col = n.mix(n.ramp(wave, .36, .64), linear('#5d6766'), linear('#c6cfcd'))
    col = n.mix(n.mul(sub(n, 1., n.ramp(t, 1.5, 2.1)), .55), col, linear('#2c3333'))
    col = n.mix(lens, linear('#131314'), col)
    dust = cell_dust(k, p)
    col = n.mix(dust, col, linear('#857c70'))
    nr = n.add(-.88, n.mul(bead, .80))
    nf = n.math('SQRT', sub(n, 1., n.mul(nr, nr)))
    rough = n.lerp(lens, .62, n.add(.14, n.mul(dust, .7)))
    return finish(k, col, n.mul(lens, .05), rough, 0., turned(k, p, nr, nf), n.mul(lens, n.add(.16, n.mul(bead, .22))))


def chrome(mat, p):
    """The bezel: polished chrome with the light and dark bands it shows across a rounded edge, stone chips and light polish marks."""
    k = Ctx(mat, p)
    n = k.n
    # the rounded section, from the way out from the axis: inner lip, flat face, outer round, flank with a rolled rear edge
    flank, step = k.is_kind(6), k.is_kind(8)
    nr = sub(n, n.ramp(k.w, p['radius'] - .0048, p['radius']), n.mul(sub(n, 1., n.ramp(k.w, p['lip'], p['lip'] + .0028)), .88))
    f = n.math('SQRT', n.math('MAXIMUM', sub(n, 1., n.mul(nr, nr)), 0.))
    f = n.lerp(flank, f, n.mul(sub(n, 1., n.ramp(k.v, p['rear'], p['rear'] + .0028)), -.75))
    nr = n.lerp(flank, nr, n.math('SQRT', sub(n, 1., n.mul(f, f))))
    f, nr = n.lerp(step, f, -.75), n.lerp(step, nr, .66)
    shape = turned(k, p, nr, f)
    ramp = n.new('ValToRGB', {0: n.add(.5, n.mul(f, .5))})
    e = ramp.color_ramp.elements
    e[0].position, e[0].color = .0, (.16, .17, .18, 1)
    e[1].position, e[1].color = 1., (.50, .52, .54, 1)
    for at, v in ((.47, .30), (.52, .52), (.62, .62), (.70, .16), (.80, .12), (.90, .60), (.965, .72)):
        e.new(at).color = (v, v * 1.015, v * 1.03, 1)
    col = ramp.outputs[0]
    # the flat outer band mirrors a horizon: v is the way along the beam axis
    band = k.is_kind(6)
    t = n.math('DIVIDE', sub(n, p['front'], k.v), .026)
    hor = n.new('ValToRGB', {0: n.add(t, n.mul(sub(n, n.noise(around(k, 9.), 1., 3., .55), .5), .55))})
    e = hor.color_ramp.elements
    e[0].position, e[0].color = .10, (.66, .68, .70, 1)
    e[1].position, e[1].color = .95, (.34, .35, .36, 1)
    for at, v in ((.36, .74), (.47, .13), (.60, .20)):
        e.new(at).color = (v, v * 1.01, v * 1.02, 1)
    col = n.mix(band, col, hor.outputs[0])
    # broad reflections that come and go round the ring
    wedge = n.noise(around(k, 15.), 1., 2., .5)
    col = k.scale(col, n.add(.40, n.mul(n.ramp(wedge, .43, .57), .80)))
    # the face is very slightly crowned: a thin dark line runs round it, nearer the outside where the ring turns away
    across = n.math('DIVIDE', sub(n, k.w, sub(n, p['radius'], .0040)), .008)
    flat = k.is_kind(3)
    line = n.math('ABSOLUTE', n.add(across, n.mul(sub(n, n.noise(around(k, 11.), 1., 2., .5), .5), 1.1), .48))
    col = n.mix(n.mul(flat, n.mul(sub(n, 1., n.ramp(line, .05, .26)), .80)), col, linear('#3b3d40'))
    polish = n.noise(n.vec(n.mul(k.u, 24.), n.mul(n.add(k.v, k.w), 2600.)), 1., 3., .6)
    rough = n.add(p['rough'], n.mul(sub(n, polish, .5), .14), n.mul(sub(n, n.noise(k.obj, 34., 5., .65), .5), .22))
    chip, rim = pits(k, 150., .23, .20, n.ramp(f, -.1, .7))
    fine, _ = pits(k, 420., .26, .16, n.ramp(f, .0, .7))
    col = n.mix(chip, col, linear('#47433f'))
    col = n.mix(n.mul(rim, .55), col, linear('#e0e0de'))
    col = n.mix(n.mul(fine, .7), col, linear('#4f4c48'))
    dust = cell_dust(k, p)
    col = n.mix(dust, col, linear('#857c70'))
    height = n.add(n.mul(chip, -.00022), n.mul(fine, -.00006), n.mul(polish, .0000012), n.mul(dust, .00006))
    met = n.mul(.52, sub(n, 1., n.add(n.mul(chip, .8), dust, clamp=True)))
    rough = n.add(rough, n.mul(chip, .45), n.mul(dust, .6), clamp=True)
    return finish(k, col, met, rough, height, shape)


def coat(mat, p):
    """Powder coat, moulded plastic or rubber. Options: peel (orange-peel height), chips down to bare (colour), edge wear, mark."""
    k = Ctx(mat, p)
    n = k.n
    cloud = n.add(n.mul(n.noise(k.obj, 14., 5., .62), .6), n.mul(n.noise(k.obj, 90., 4., .65), .4))
    col = n.mix(n.ramp(cloud, .34, .66), linear(p['base']), linear(p['alt']))
    peel = n.noise(k.obj, p['peel'][0], 2., .5)
    height = n.mul(peel, p['peel'][1])
    rough = n.add(p['rough'], n.mul(sub(n, cloud, .5), .28))
    met = p['metal']
    if p.get('ribs'):
        # cooling ribs down the dome (kind 4 on the large lamp, 5 on the small one), flat on top, with rounded ends
        count, wide, tall = p['ribs']
        big = k.is_kind(4)
        at = n.new('SeparateXYZ', {0: k.obj}).outputs
        a = n.math('ARCTAN2', at[0], sub(n, at[2], n.lerp(big, *p['axes'])))
        lo, hi = n.lerp(big, .0620, .0650), n.lerp(big, .0880, .1130)
        pitch = math.tau / count
        side = n.mul(n.math('PINGPONG', a, pitch / 2), k.w)
        end = n.math('MAXIMUM', n.math('MAXIMUM', sub(n, n.add(lo, wide), k.w), sub(n, k.w, sub(n, hi, wide))), 0.)
        far = n.math('SQRT', n.add(n.mul(side, side), n.mul(end, end)))
        on = n.add(big, k.is_kind(5))
        rib = n.mul(sub(n, 1., n.ramp(far, wide - .0006, wide + .0008)), on)
        foot = n.mul(n.mul(n.ramp(far, wide, wide + .0009), sub(n, 1., n.ramp(far, wide + .0010, wide + .0050))), on)
        crest = n.mul(n.mul(n.ramp(far, wide - .0014, wide - .0005), sub(n, 1., n.ramp(far, wide - .0004, wide + .0002))), on)
        col = k.scale(col, sub(n, 1., n.mul(foot, .55)))
        col = n.mix(n.mul(n.mul(crest, n.ramp(n.noise(k.obj, 85., 4., .6), .40, .62)), .55), col, linear(p['bare']))
        height = n.add(height, n.mul(rib, tall))
    if p.get('chips'):
        broken = n.ramp(n.noise(k.obj, 85., 5., .68), .44, .60)
        worn = n.mul(n.mul(k.convex, broken), p['edge'], clamp=True)
        chip, rim = pits(k, 170., .24, p['chips'], n.add(.35, n.ramp(front(k), -.3, .6)))
        bare = n.math('MAXIMUM', worn, chip)
        col = n.mix(n.mul(rim, .35), col, linear('#5a5a5a'))
        col = n.mix(bare, col, linear(p['bare']))
        met, rough = n.lerp(bare, met, .45), n.lerp(bare, rough, .40)
        height = n.add(height, n.mul(chip, -.00016))
        rub = n.mul(n.ramp(n.noise(k.obj, 9., 3.), .46, .64), n.ramp(n.noise(k.obj, 130., 4., .7), .38, .62))
        col = n.mix(n.mul(rub, .12), col, linear('#4a4a49'))
    if p.get('mark'):
        uv = n.vec(n.add(.5, n.math('DIVIDE', k.u, .060)), n.add(.5, n.math('DIVIDE', k.v, .030)))
        tex = n.new('TexImage', {'Vector': uv}, image=bpy.data.images[p['mark']], extension='CLIP', interpolation='Cubic').outputs[0]
        flat = n.math('SQRT', n.add(n.mul(k.u, k.u), n.mul(k.v, k.v)))
        ring = sub(n, 1., n.ramp(n.math('ABSOLUTE', sub(n, flat, .0290)), .0004, .0009))
        text = n.mul(n.math('MAXIMUM', n.ramp(tex, .25, .75), ring), k.is_kind(1))
        col = n.mix(n.mul(text, .62), col, linear('#77777a'))
        height = n.add(height, n.mul(text, .0005))
    dust = cell_dust(k, p)
    col = n.mix(dust, col, linear('#857c70'))
    met = n.mul(met, sub(n, 1., dust))
    rough = n.lerp(dust, rough, .95)
    height = n.add(height, n.mul(dust, .0001))
    return finish(k, col, met, n.math('MINIMUM', rough, 1.), height, k.bevel)


def bridge(mat, p):
    """The bar across the mirror: black anodised, its front cut into cooling slots."""
    k = Ctx(mat, p)
    n = k.n
    ways = n.math('PINGPONG', k.x, .0027)
    slot = n.mul(n.ramp(ways, .0013, .0009), n.ramp(front(k), .80, .95))
    slot = n.mul(slot, sub(n, 1., n.ramp(n.math('ABSOLUTE', k.x), .074 if p.get('wide') else .062, .076 if p.get('wide') else .064)))
    col = n.mix(n.ramp(n.noise(k.obj, 60., 4.), .4, .6), linear('#37383c'), linear('#44454a'))
    col = n.mix(slot, col, linear('#08080a'))
    edge = n.mul(k.convex, n.ramp(n.noise(k.obj, 70., 4.), .3, .5))
    col = n.mix(n.mul(edge, .6), col, linear('#8b8d90'))
    rough = n.lerp(slot, .36, .8)
    glow = n.mul(sub(n, 1., n.ramp(front(k), -.2, .35)), .30)                    # its back and flanks catch the mirror's light
    return finish(k, col, n.lerp(slot, .30, 0.), rough, n.mul(slot, -.0012), k.bevel, glow)


def hub(mat, p):
    """The cap over the light source: turned aluminium, rings about the axis."""
    k = Ctx(mat, p)
    n = k.n
    disc = k.is_kind(0)
    r = n.lerp(disc, k.w, n.math('SQRT', n.add(n.mul(k.u, k.u), n.mul(k.v, k.v))))
    q = n.math('DIVIDE', r, k.w)                                               # the face is dished and falls off to its edge
    dish = n.mul(disc, n.add(n.mul(n.ramp(q, .58, .70), .0011), n.mul(n.ramp(q, .72, 1.02), -.0012)))
    fine = n.noise(n.vec(n.mul(r, 1500.), 0.), 1., 2., .6)
    broad = n.noise(n.vec(n.mul(r, 260.), 4.), 1., 2., .6)
    a = n.math('ARCTAN2', k.v, k.u)
    fan = n.math('SINE', n.add(n.mul(a, 2.), .7))                               # the bow tie of light on a turned face
    tone = n.add(.72, n.mul(n.mul(fan, disc), .24), n.mul(sub(n, broad, .5), .5), n.mul(sub(n, fine, .5), .25))
    col = k.scale(n.mix(n.ramp(n.noise(k.obj, 30., 3.), .4, .6), linear('#a9acb0'), linear('#b9bbbe')), tone)
    groove = sub(n, 1., n.ramp(n.math('ABSOLUTE', sub(n, r, .0072)), .0003, .0007))
    col = n.mix(n.mul(n.mul(groove, disc), .8), col, linear('#2a2b2d'))
    dust = cell_dust(k, p)
    col = n.mix(dust, col, linear('#857c70'))
    glow = n.mul(sub(n, 1., n.ramp(front(k), -.3, .2)), .35)
    return finish(k, col, .48, n.add(.30, n.mul(sub(n, broad, .5), .2)), n.add(dish, n.mul(fine, .000008), n.mul(n.mul(groove, disc), -.0003)), k.bevel, glow)


def post(mat, p):
    """The LED post: strips of yellow phosphor on a bright carrier; white hot when on."""
    k = Ctx(mat, p)
    n = k.n
    end = k.is_kind(1)
    strip = n.ramp(n.math('PINGPONG', n.add(k.u, .00204), .00204), .0009, .0013)
    strip = n.lerp(end, strip, .9)
    col = n.mix(strip, linear('#8f9194'), linear('#cda63c'))
    return finish(k, col, n.lerp(strip, .45, 0.), n.lerp(strip, .35, .5), 0., k.bevel, n.add(.45, n.mul(strip, .55)))




C = dict(ao=.014, corner_d=.004, round=.0006, dust=.55, film=.035)
P = dict(C, builder=coat, metal=0., rough=.46, peel=(900., .00002), edge=0.)
SURFACES = {f'RallyLamps_{k}': v for k, v in dict(
    Housing=dict(P, ribs=(16, .0027, .0028), axes=(.0895, .1195), base='#1d1e20', alt='#26272a', metal=.10, rough=.42, peel=(620., .00006), chips=.06, edge=.75, bare='#8b8d90', film=.045,
                 dust=.55),
    BezelL=dict(C, builder=chrome, front=.0605, radius=.123, rough=.19, dust=.6, film=.015),
    BezelS=dict(C, builder=chrome, front=.0530, radius=.098, rough=.19, dust=.6, film=.015),
    BowlL=dict(C, builder=bowl, size='L', axis=.1195, bowl=.105, lean=.62, facet=1.0),
    BowlS=dict(C, builder=bowl, size='S', axis=.0895, bowl=.081, lean=.62, facet=1.0),
    GlassL=dict(C, builder=glass, dust=.7, film=.02),
    GlassS=dict(C, builder=glass, dust=.7, film=.02),
    Bridge=dict(C, builder=bridge),
    Hub=dict(C, builder=hub, dust=.4, film=.02),
    Post=dict(C, builder=post),
    Cap=dict(P, base='#1a1b1c', alt='#222325', rough=.55, peel=(1100., .00004), mark=MARK, dust=.8, film=.06),
    Bracket=dict(M, builder=metal, base='#8b8d91', alt='#7b7d81', metal=.9, rough=.42, edge=.7, bare='#cfd1d4', knocks=.6, dust=.75, film=.05,
                 ao=.014, corner_d=.005, spread=.04, wear=.8),
    Bolt=dict(STEEL, ao=.010, corner_d=.003),
    Cable=dict(P, base='#18181a', alt='#202022', rough=.60, dust=.6, film=.10),
    Plug=dict(P, base='#222326', alt='#2b2c30', rough=.50, dust=.7, film=.05),
    Lock=dict(P, base='#c4591a', alt='#b04e17', rough=.48, dust=.7, film=.05),
).items()}
