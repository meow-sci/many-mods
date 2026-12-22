"""Surfaces of the Earth Baja truck's body (picked up by surfaces.py): worn powder coat on the frame, tan paint on trays and
steps, bare aluminium decks and skid plates, one small display.

They stand on surfaces_baja's painters and read the same two attributes: 'loc', metres inside the piece ((a, b) in the plane
of a sheet, along and round a tube), and 'meta' = (random number per piece, kind of face, free). Kinds: 1 the back of a
sheet, 2 its edges, 12 the display. The dirt follows the truck: thrown up from below, settled on what faces the sky."""
import bpy

from surfaces import linear
from surfaces_baja import M, STEEL, Ctx, metal

SET = 'BodyEarthBaja'
# name: (length, height, pixels per metre, [(text, along, letter height, across)])
TEXTS = {
    SET + 'Speed': (.172, .098, 4000., [('72', .052, .034, .056), ('KM/H', .052, .007, .026), ('BATT 81', .128, .009, .080), ('MOT 64 C', .128, .009, .062),
                                        ('CORE OK', .128, .009, .044)]),
}


def images():
    """The lettering the painters read; baja_kit draws it with Blender's built-in font."""
    import baja_kit
    for name, (length, height, ppm, items) in TEXTS.items():
        baja_kit.lettering(name, [(body, u, size, v) for body, u, size, v in items], length, height, ppm).use_fake_user = True


class Truck(Ctx):
    def __init__(self, mat, p):
        super().__init__(mat, dict(ao=.05, corner_d=.012, round=.0016) | p)
        n = self.n
        s = n.new('SeparateXYZ', {0: self.obj}).outputs
        self.side, self.fore, self.up = s
        nz = n.new('SeparateXYZ', {0: self.geo}).outputs[2]
        self.sky = n.ramp(nz, .25, .95)
        self.low = n.math('SUBTRACT', 1., n.ramp(self.up, -.30, .42))
        self.lumps = n.add(n.mul(n.ramp(n.noise(self.obj, 26., 7., .72), .34, .70), .6), n.mul(n.ramp(n.noise(self.obj, 150., 4., .65), .38, .66), .4))
        self.broad = n.ramp(n.noise(self.obj, 3.4, 4., .6), .36, .64)

    def dirt(self, p):
        """Settled dust, dust packed in corners, spatter thrown up from below."""
        n = self.n
        spat = n.ramp(n.noise(self.obj, 95., 4., .62), .57, .66)
        streak = n.ramp(n.noise(n.new('Mapping', {'Vector': self.obj, 'Rotation': (.35, 0, 0), 'Scale': (30., 7., 60.)}).outputs[0], 1., 5., .65), .46, .68)
        thrown = n.mul(self.low, n.add(n.mul(self.lumps, .45), n.mul(spat, .40), n.mul(streak, .35)))
        settled = n.mul(self.sky, n.add(.14, n.mul(self.lumps, .30), n.mul(self.broad, .12)))
        packed = n.mul(n.add(n.mul(self.crevice, .55), n.mul(self.corner, .6)), n.add(.25, self.lumps))
        return n.add(n.mul(thrown, p.get('thrown', .7)), n.mul(settled, p.get('settled', .6)), n.mul(packed, p.get('packed', .6)), clamp=True)

    def text(self, name, a0, b0, scale=1., turn=1.):
        """A lettering image laid flat round (a0, b0) of the sheet: 0..1."""
        n = self.n
        L, H = TEXTS[name][0] * scale, TEXTS[name][1] * scale
        uu = n.add(n.math('DIVIDE', n.mul(n.math('SUBTRACT', self.u, a0), turn), L), .5)
        vv = n.add(n.math('DIVIDE', n.mul(n.math('SUBTRACT', self.v, b0), turn), H), .5)
        return n.ramp(n.new('TexImage', {0: n.vec(uu, vv)}, image=bpy.data.images[name], extension='CLIP', interpolation='Cubic').outputs[0], .30, .70)

    def box(self, a0, b0, a, b, r, soft=.0012):
        """1 inside a rounded rectangle of half sizes a, b round (a0, b0)."""
        n = self.n
        q = lambda x, x0, h: n.math('MAXIMUM', n.math('SUBTRACT', n.math('ABSOLUTE', n.math('SUBTRACT', x, x0)), h - r), 0.)
        d = n.math('SQRT', n.add(*[n.mul(e, e) for e in (q(self.u, a0, a), q(self.v, b0, b))]))
        return n.math('SUBTRACT', 1., n.ramp(d, r - soft, r + soft))

    def dents(self, depth):
        """Broad shallow knocks a hand wide and a few small ones."""
        n, out = self.n, 0.
        for scale, lo, amount in ((4.6, .62, 1.), (13., .80, .35)):
            cell = n.new('TexVoronoi', {'Vector': self.obj, 'Scale': scale}, feature='F1')
            pick = n.ramp(n.new('SeparateColor', {0: cell.outputs['Color']}).outputs[0], lo, lo + .04)
            out = n.add(out, n.mul(n.mul(n.ramp(cell.outputs['Distance'], .42, .02), pick), -depth * amount))
        return n.add(out, n.mul(n.noise(self.obj, 3., 2.), depth * .9))

    def drag(self, along, across, lo=.60, hi=.70):
        """Fine scratches that run fore and aft."""
        n = self.n
        v = n.new('Mapping', {'Vector': self.obj, 'Rotation': (.05, 0, .03), 'Scale': (across, along, across)}).outputs[0]
        return n.ramp(n.noise(v, 1., 3., .55), lo, hi)


def coat(mat, p):
    """Powder coat, paint, moulded plastic, rubber: one colour with its own grain, worn on edges, dirty from below."""
    k = Truck(mat, p)
    n = k.n
    cloud = n.add(n.mul(n.noise(k.obj, 4., 4., .6), .55), n.mul(n.noise(k.obj, 38., 4., .65), .45))
    col = n.mix(n.ramp(cloud, .34, .66), linear(p['base']), linear(p['alt']))
    col = k.scale(col, n.add(1. - p.get('spread', .06) / 2, n.mul(k.rnd, p.get('spread', .06))))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', cloud, .5), .22))
    grain = n.noise(k.obj, p.get('peel', 420.), 2., .5)
    height = n.mul(grain, p.get('grain', .00005))
    met = p.get('metal', 0.)
    if p.get('ripple'):                                                      # stacked dimes under the coat
        w = n.math('SINE', n.mul(n.add(k.u, n.mul(n.noise(k.obj, 60., 2.), .004)), 6.2832 / .0066))
        height = n.add(height, n.mul(w, .00045))
        col = k.scale(col, n.add(.90, n.mul(w, .12)))
    broken = n.ramp(n.noise(k.obj, 34., 5., .68), .40, .58)
    chip = n.mul(n.mul(k.convex, broken), p.get('edge', .5), clamp=True)
    # stone chips: small, in swarms, more of them low down and on what faces the wheels
    cell = n.new('TexVoronoi', {'Vector': k.obj, 'Scale': 62.}, feature='F1')
    pick = n.new('SeparateColor', {0: cell.outputs['Color']}).outputs
    swarm = n.mul(n.ramp(n.noise(k.obj, 6., 3.), .47, .62), n.add(.35, n.mul(k.low, .65)))
    hit = n.mul(n.mul(n.ramp(n.add(cell.outputs['Distance'], n.mul(n.noise(k.obj, 300., 3.), .14)), .23, .15), n.ramp(pick[0], .74, .78)), n.mul(swarm, p.get('chips', .8)))
    bare = n.add(chip, hit, clamp=True)
    scuff = n.mul(k.drag(4., 150.), n.mul(n.ramp(n.noise(k.obj, 7., 3.), .46, .62), p.get('scuff', .35)))
    col = n.mix(scuff, col, k.scale(col, 1.7))
    rough = n.add(rough, n.mul(scuff, .12))
    col = n.mix(bare, col, linear(p.get('under', '#9a9b9c')))
    met = n.lerp(bare, met, p.get('under_metal', .8))
    rough = n.lerp(bare, rough, .42)
    height = n.add(height, n.mul(bare, -.00012))
    col, met, rough, height = k.dust(col, met, rough, height, k.dirt(p), n.mul(chip, .8))
    return k.finish(col, met, rough, height, p.get('wear', .55))


def panel(mat, p):
    """Painted sheet aluminium: an even coat, pressed beads and punched holes, bare metal on folds, hole rims and round bolts,
    a few fine scratches. Kinds 20 and 22 are the front and rear tray, 21 a step."""
    k = Truck(mat, p)
    n = k.n
    front = n.math('SUBTRACT', 1., k.is_kind(1))
    tray, step = n.add(k.is_kind(20), k.is_kind(22)), k.is_kind(21)
    tone = n.add(n.mul(n.noise(k.obj, 1.6, 2.), .7), n.mul(n.noise(k.obj, 60., 3.), .3))
    col = n.mix(n.ramp(tone, .30, .70), linear(p['base']), linear(p['alt']))
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', tone, .5), .10))
    height = n.mul(n.noise(k.obj, 480., 2.), .00004)                         # orange peel
    minus = lambda a, b: n.math('SUBTRACT', a, b)
    dist = lambda a, b: n.math('SQRT', n.add(n.mul(a, a), n.mul(b, b)))
    cell = lambda x, pitch, shift: minus(n.math('PINGPONG', n.add(x, shift + 100. * pitch), pitch / 2), 0.)   # distance to the next grid line
    # two pressed frames on a tray, one in each half: a round groove 15 mm wide and 3 mm deep
    groove = 0.
    for b0 in (-.2375, .2375):
        groove = n.add(groove, minus(k.box(0., b0, .1855, .220, .045, .0035), k.box(0., b0, .1705, .205, .030, .0035)))
    groove = n.mul(groove, tray, clamp=True)
    # mounting holes: 9 mm every 100 mm in four rows on a tray, 14 mm every 40 x 30 mm on a step
    d_tray = dist(cell(k.u, .10, .05), cell(k.v, .10, .05))
    in_tray = n.mul(tray, n.mul(n.math('LESS_THAN', n.math('ABSOLUTE', k.v), .40), n.math('LESS_THAN', n.math('ABSOLUTE', k.u), .20)))
    d_step = dist(cell(k.u, .04, .02), cell(k.v, .030, .0))
    in_step = n.mul(step, n.mul(n.math('LESS_THAN', n.math('ABSOLUTE', k.u), .13), n.math('LESS_THAN', n.math('ABSOLUTE', k.v), .042)))
    hole = n.add(n.mul(in_tray, minus(1., n.ramp(d_tray, .0040, .0050))), n.mul(in_step, minus(1., n.ramp(d_step, .0066, .0076))), clamp=True)
    rim = n.add(n.mul(in_tray, minus(1., n.ramp(d_tray, .0056, .0078))), n.mul(in_step, minus(1., n.ramp(d_step, .0082, .0104))), clamp=True)
    height = n.add(height, n.mul(groove, -.0030), n.mul(rim, -.0006), n.mul(hole, -.0030))
    # bare metal: folds, rims, a ring round each bolt where its head has turned
    broken = n.ramp(n.noise(k.obj, 42., 5., .68), .42, .56)
    fold = n.mul(k.is_kind(2), n.mul(k.sky, n.math('SUBTRACT', 1., n.ramp(k.sky, .93, 1.))))
    rub = n.mul(n.add(k.convex, n.mul(fold, .8), clamp=True), broken)
    sign = minus(k.is_kind(20), k.is_kind(22))
    bolt = 1.
    for v0 in (-.4745, .0255, .4725):
        bolt = n.math('MINIMUM', bolt, dist(minus(n.math('ABSOLUTE', k.u), .215), minus(n.mul(k.v, sign), v0)))
    ring = n.mul(tray, minus(1., n.ramp(n.add(bolt, n.mul(minus(n.noise(k.obj, 150., 4., .7), .5), .012)), .0105, .0125)))
    chips = n.new('TexVoronoi', {'Vector': k.obj, 'Scale': 70.}, feature='F1')
    pick = n.new('SeparateColor', {0: chips.outputs['Color']}).outputs
    chip = n.mul(n.ramp(n.add(chips.outputs['Distance'], n.mul(n.noise(k.obj, 300., 3.), .14)), .24, .17), n.ramp(pick[0], .955, .965))
    where = n.ramp(n.noise(k.obj, 3.1, 2.), .50, .60)
    scratch = n.mul(n.add(k.drag(1.3, 210., .69, .71), n.mul(k.drag(3., 330., .70, .72), .6), clamp=True), where)
    bare = n.add(rub, n.mul(ring, .95), chip, n.mul(scratch, .7), n.mul(n.mul(rim, broken), .7), clamp=True)
    col = n.mix(bare, col, linear('#a9abad'))
    met = n.mul(bare, .85)
    rough = n.lerp(bare, rough, .36)
    height = n.add(height, n.mul(bare, -.00008))
    back = n.mix(n.ramp(tone, .36, .64), linear(p['inside'][0]), linear(p['inside'][1]))
    col = n.mix(front, back, col)
    dirt = n.add(n.mul(k.dirt(p), n.math('SUBTRACT', 1., n.mul(ring, .6))), n.mul(groove, n.mul(k.lumps, .22)), clamp=True)
    col, met, rough, height = k.dust(col, met, rough, height, dirt, n.mul(bare, .6))
    col = n.mix(hole, col, linear('#121213'))
    met, rough = n.mul(met, minus(1., hole)), n.lerp(hole, rough, .9)
    return k.finish(col, met, rough, height, p.get('wear', .5))


def sheet(mat, p):
    """Bare aluminium: level decks with boot scuffs and dust; skid plates dragged over rock."""
    k = Truck(mat, p)
    n = k.n
    mottle = n.ramp(n.add(n.mul(n.noise(k.obj, 5., 4.), .6), n.mul(n.noise(k.obj, 40., 4., .65), .4)), .38, .62)
    col = k.scale(n.mix(mottle, linear(p['base']), linear(p['alt'])), n.add(.95, n.mul(k.rnd, .10)))
    roll = n.noise(n.new('Mapping', {'Vector': k.obj, 'Scale': (260., 5., 260.)}).outputs[0], 1., 4., .6)
    rough = n.add(p['rough'], n.mul(n.math('SUBTRACT', roll, .5), .30), n.mul(n.math('SUBTRACT', mottle, .5), .10))
    col = k.scale(col, n.add(1., n.mul(n.math('SUBTRACT', roll, .5), .35)))
    height = n.add(n.mul(roll, .00002), k.dents(p.get('dents', .001)))
    gouge = n.mul(n.add(n.mul(k.drag(2.2, 120., .56, .66), .6), n.mul(k.drag(1.2, 45., .60, .66), .6)), n.mul(n.ramp(n.noise(k.obj, 4., 3.), .42, .60), p.get('gouge', .3)), clamp=True)
    col = n.mix(n.mul(gouge, .7), col, linear('#a4a6a8'))
    rough = n.lerp(gouge, rough, .34)
    height = n.add(height, n.mul(gouge, -.0002 * p.get('gouge', .3)))
    if p.get('seams'):                                                       # sheets butted edge to edge
        lines = n.math('MINIMUM', n.math('ABSOLUTE', n.math('SUBTRACT', n.math('ABSOLUTE', k.u), .2985)), n.math('ABSOLUTE', n.math('SUBTRACT', n.math('ABSOLUTE', k.v), .975)))
        seam = n.mul(n.math('SUBTRACT', 1., n.ramp(lines, .0009, .0021)), k.is_kind(10))
        col = n.mix(n.mul(seam, .62), col, linear('#2c2d2e'))
        height = n.add(height, n.mul(seam, -.0008))
    rub = n.mul(k.convex, n.ramp(n.noise(k.obj, 40., 5., .65), .38, .60))
    col = n.mix(n.mul(rub, .5), col, linear('#aeb0b2'))
    met = p.get('metal', 1.)
    boots = n.mul(n.mul(k.sky, n.ramp(n.noise(k.obj, 13., 5., .66), .47, .60)), p.get('boots', .35))
    col = n.mix(boots, col, linear('#5d584f'))
    met, rough = n.mul(met, n.math('SUBTRACT', 1., n.mul(boots, .6))), n.add(rough, n.mul(boots, .2))
    col, met, rough, height = k.dust(col, met, rough, height, k.dirt(p), n.mul(gouge, .7))
    return k.finish(col, met, rough, height, p.get('wear', .7))


def screen(mat, p):
    """The display: dark glass with bright figures."""
    k = Truck(mat, p)
    n = k.n
    col = n.mix(n.ramp(k.v, -.07, .07), linear('#141a1e'), linear('#1d262b'))
    lines = n.mul(k.text(SET + 'Speed', 0., 0.), k.is_kind(12))
    bars = n.mul(n.math('SUBTRACT', k.box(-.0, -.040, .080, .0035, .001, .0006), 0.), k.is_kind(12))
    lines = n.add(lines, n.mul(bars, n.ramp(k.u, .032, .030)), clamp=True)
    col = n.mix(lines, col, linear('#a9c4c0'))
    col, met, rough, height = k.dust(col, 0., n.add(.20, n.mul(k.lumps, .10)), 0., n.mul(k.lumps, .10))
    return k.finish(col, met, rough, height, .15)


C = dict(builder=coat)
FRAME = dict(C, base='#5e6062', alt='#68696a', metal=.1, rough=.44, edge=.55, chips=.8, scuff=.35, thrown=.62, settled=.60, packed=.60, spread=.05)
MOULD = dict(C, base='#2b2c2e', alt='#323335', rough=.55, edge=.15, chips=0., under='#55565a', under_metal=0., thrown=.55, settled=.55, packed=.5, grain=.00006)
SHEET = dict(builder=sheet, base='#7f8285', alt='#777a7d', rough=.42, settled=.45, thrown=.30, packed=.75)
MET = dict(M, base='#a3a6ab', alt='#93969c', rough=.34, ao=.03, corner_d=.008, dust=.55, film=.07)
TABLE = dict(
    Frame=FRAME,
    Weld=dict(FRAME, ripple=1, base='#585a5c', alt='#626364', edge=.45, chips=.3, packed=.8),
    Panel=dict(builder=panel, wear=.15, base='#8b8170', alt='#887e6d', rough=.46, inside=('#8c8a80', '#7f7d74'), thrown=.12, settled=.06, packed=.32),
    Alu=dict(SHEET, wear=.28, dents=.0004, gouge=.35, seams=1, boots=.05, settled=.16),
    Skid=dict(SHEET, base='#77797c', alt='#6d6f72', rough=.42, gouge=1., dents=.0035, thrown=.55, settled=.55, boots=.2),
    Black=MOULD,
    Grip=dict(MOULD, base='#262627', alt='#2e2d2d', rough=.72, peel=340., grain=.00014, settled=.35),
    Red=dict(C, base='#972718', alt='#86220f', rough=.42, edge=.6, chips=.6, thrown=.4, settled=.45),
    Screen=dict(builder=screen, ao=.02),
    Machined=dict(MET, grain=None, edge=.4),
    Steel=dict(MET, base='#85878a', alt='#77797c', grain=None, edge=.4),
    Bolt=dict(STEEL, ao=.03, corner_d=.008, dust=.55, film=.08),
)
SURFACES = {f'{SET}_{k}': v for k, v in TABLE.items()}
