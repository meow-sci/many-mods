"""Module pad (block-out): the concrete disc with the platform bay and the flame trench cut out, grass banks, the cart
ramp from the south, deflector, service tower with swing arms held clear, deluge tower, lightning towers, propellant
spheres and floodlights."""
import math

import kit
from kit import Module, layout as lay, L

M = Module('pad')
P = L['pad']
TOP, R, RB = P['topZ'], P['radius'], P['bermRadius']
bay, tr = P['bay'], P['trench']
BW, TW = bay['width'] / 2, tr['width'] / 2
T0 = lay.TERRAIN


def disc(r, step=4.0):
    return [(r * math.cos(math.radians(a)), r * math.sin(math.radians(a))) for a in range(0, 360, int(step))]


def berm_z(r):
    return TOP - (TOP - T0) * (r - R) / (RB - R)


# Disc: north and south of the bay, and the two strips east of the bay either side of the trench.
regions = [[((0, 1), -BW)], [((0, -1), -BW)],
           [((1, 0), -bay['east']), ((0, -1), -TW), ((0, 1), BW)], [((1, 0), -bay['east']), ((0, 1), -TW), ((0, -1), BW)]]
for k, hp in enumerate(regions):
    poly = disc(R)
    for n, d in hp:                                    # keep n.p >= -d  ->  (-n).p <= d
        poly = lay.clip_halfplane(poly, (-n[0], -n[1]), d)
    M.slab(f'Deck{k}_', poly, TOP, TOP - T0, 'PadConcrete', tile=48, interior=False)

# Grass banks from the disc's edge down to the terrain, open over the bay and the trench (Terrain bucket).
allowed = [[((0, 1), -BW)], [((0, -1), -BW)], [((1, 0), 0), ((0, -1), -TW), ((0, 1), BW)],
           [((1, 0), 0), ((0, 1), -TW), ((0, -1), BW)]]
step = 6
with M.piece('Banks', 'Lawn') as s:
    for a in range(0, 360, step):
        a0, a1 = math.radians(a), math.radians(a + step)
        cell = [(R * math.cos(a0), R * math.sin(a0)), (RB * math.cos(a0), RB * math.sin(a0)),
                (RB * math.cos(a1), RB * math.sin(a1)), (R * math.cos(a1), R * math.sin(a1))]
        for hp in allowed:
            poly = cell
            for n, d in hp:
                poly = lay.clip_halfplane(poly, (-n[0], -n[1]), d)
                if len(poly) < 3:
                    break
            if len(poly) < 3 or abs(lay.poly_area(poly)) < .05:
                continue
            top = [(x, y, berm_z(min(RB, max(R, math.hypot(x, y))))) for x, y in poly]
            bot = [(x, y, T0 - .3) for x, y in poly]
            s.rings([bot, top])
            M.collider_hull(top + bot)

# Bay and trench side walls through the banks, the trench floor and its firebrick lining.
xw = -math.sqrt(RB ** 2 - BW ** 2)
with M.piece('Walls', 'CastConcrete') as s:
    for sgn in (-1, 1):
        x0 = -math.sqrt(R ** 2 - BW ** 2)
        n = 8
        for i in range(n):
            xa, xb = xw + (x0 - xw) * i / n, xw + (x0 - xw) * (i + 1) / n
            za, zb = berm_z(math.hypot(xa, BW)), berm_z(math.hypot(xb, BW))
            y0, y1 = sorted((sgn * BW, sgn * (BW + .6)))
            s.rings([[(xa, y0, T0 - .3), (xa, y1, T0 - .3), (xa, y1, za + .2), (xa, y0, za + .2)],
                     [(xb, y0, T0 - .3), (xb, y1, T0 - .3), (xb, y1, zb + .2), (xb, y0, zb + .2)]])
            M.collider_hull([(x, y, z) for x, z_ in ((xa, za), (xb, zb)) for y in (y0, y1) for z in (T0 - .3, z_ + .2)])
        y0, y1 = sorted((sgn * TW, sgn * (TW + .8)))
        xe = math.sqrt(R ** 2 - TW ** 2) - .5
        s.box((xe, y0, T0 - .3), (tr['east'], y1, TOP))
        M.collider_box(((xe + tr['east']) / 2, (y0 + y1) / 2, (T0 - .3 + TOP) / 2), (tr['east'] - xe, y1 - y0, TOP - T0 + .3))
with M.piece('Trench', 'Firebrick') as s:
    s.box((bay['east'] - .5, -TW, T0 - .3), (tr['east'], TW, 0.0))
    for sgn in (-1, 1):
        y0, y1 = sorted((sgn * TW, sgn * (TW - .2)))
        s.box((bay['east'], y0, 0.0), (tr['east'], y1, TOP - .05))
M.collider_box(((bay['east'] + tr['east']) / 2, 0, -.2), (tr['east'] - bay['east'], 2 * TW, .4))

# Deflector: a steel wedge under the flame hole, between the tracks, turning the flame east into the trench.
with M.piece('Deflector', 'GreySteel') as s:
    w = min(TW, L['rail']['trackSpacing'] / 2 - L['rail']['gauge'] / 2 - 1.2)
    s.hull([(x, y, z) for y in (-w, w) for x, z in ((-5.0, lay.FLOOR - .2), (-5.0, L['platform']['undersideZ'] - .4),
                                                    (-2.0, L['platform']['undersideZ'] - .4), (bay['east'], lay.FLOOR - .2))])
    M.collider_hull([(x, y, z) for y in (-w, w) for x, z in ((-5.0, lay.FLOOR - .2), (-5.0, L['platform']['undersideZ'] - .4),
                                                             (-2.0, L['platform']['undersideZ'] - .4), (bay['east'], lay.FLOOR - .2))])

# Cart ramp from the south up to the disc.
(rx, ry0, _), (_, ry1, _), rw = lay.pad_ramp()
edge = -math.sqrt(R ** 2 - rx ** 2)
with M.piece('Ramp', 'Asphalt') as s:
    n = 8
    for i in range(n):
        ya, yb = ry0 + (ry1 - ry0) * i / n, ry0 + (ry1 - ry0) * (i + 1) / n
        za, zb = TOP * i / n, TOP * (i + 1) / n
        s.rings([[(rx - rw / 2, ya, T0 - .3), (rx + rw / 2, ya, T0 - .3), (rx + rw / 2, ya, za), (rx - rw / 2, ya, za)],
                 [(rx - rw / 2, yb, T0 - .3), (rx + rw / 2, yb, T0 - .3), (rx + rw / 2, yb, zb), (rx - rw / 2, yb, zb)]])
    s.box((rx - rw / 2, ry1, T0 - .3), (rx + rw / 2, edge + 1.5, TOP))
M.ramp((rx, ry0, 0.0), (rx, ry1, TOP), rw, thickness=TOP + .3)
M.collider_box((rx, (ry1 + edge + 1.5) / 2, TOP / 2), (rw, edge + 1.5 - ry1, TOP + .3))
with M.piece('RampKerbs', 'Kerb') as s:
    for sgn in (-1, 1):
        x0 = rx + sgn * (rw / 2 - .15)
        s.hull([(x0 + dx, y, z + dz) for dx in (-.15, .15) for y, z in ((ry0, 0.0), (ry1, TOP)) for dz in (0, .25)])

# Service tower north of the bay, swing arms held clear of the largest craft.
st = P['serviceTower']
cx, cy = st['centre']
craft = L['vab']['craftMaxWidth'] / 2
with M.piece('ServiceTower', 'Machines') as s:
    for dx in (-5, 4.4):
        for dy in (-5, 4.4):
            s.box((cx + dx, cy + dy, TOP), (cx + dx + .6, cy + dy + .6, TOP + st['height']))
    for z in range(int(TOP) + 6, int(TOP + st['height']), 6):
        s.box((cx - 5, cy - 5, z), (cx + 5, cy + 5, z + .4))
    for z in (TOP + 30, TOP + 56, TOP + 76):
        s.box((cx - 1.2, craft + .8, z), (cx + 1.2, cy - 5, z + 2.2))
M.collider_box((cx, cy, TOP + st['height'] / 2), (10, 10, st['height']))
for z in (TOP + 30, TOP + 56, TOP + 76):
    M.collider_box((cx, (craft + .8 + cy - 5) / 2, z + 1.1), (2.4, cy - 5 - craft - .8, 2.2))

# Lightning towers on the banks, deluge water tower, propellant spheres.
lt = P['lightning']
with M.piece('Lightning', 'GreySteel') as s:
    for a in lt['azimuths']:
        x, y = lay.polar((0, 0), lt['radius'], math.radians(a))
        s.cylinder((x, y, T0), (x, y, lt['height']), 1.0, 8, r1=.25)
        M.collider_cylinder((x, y, T0), (x, y, lt['height']), 1.0)
dl = P['deluge']
with M.piece('Deluge', 'WhiteSteel') as s:
    x, y = dl['centre']
    for dx in (-4, 4):
        for dy in (-4, 4):
            s.box((x + dx - .4, y + dy - .4, T0), (x + dx + .4, y + dy + .4, dl['height'] - 14))
    s.cylinder((x, y, dl['height'] - 15), (x, y, dl['height']), 7.0, 20)
M.collider_box((x, y, (dl['height'] - 14) / 2), (8.8, 8.8, dl['height'] - 14 - T0))
M.collider_cylinder((x, y, dl['height'] - 15), (x, y, dl['height']), 7.0)
with M.piece('Tanks', 'WhiteSteel') as s:
    for x, y, r in P['tanks']:
        prof = [(0, -r)] + [(r * math.cos(t), r * math.sin(t)) for t in (math.radians(a) for a in range(-75, 90, 15))] + [(0, r)]
        s.lathe(prof, (x, y, r + 2.0), (0, 0, 1), n=20)
        s.cyl_z((x, y), r * .55, T0, 2.6, 16)
        M.collider_cylinder((x, y, T0), (x, y, 2.0 + 2 * r), r * .95)

# Floodlights: four masts on the banks.
with M.piece('Floodlights', 'GreySteel') as s:
    for a in (65, 115, 245, 295):
        x, y = lay.polar((0, 0), 60, math.radians(a))
        s.cylinder((x, y, T0), (x, y, 26), .35, 8)
        s.box((x - 1.2, y - 1.2, 26), (x + 1.2, y + 1.2, 27.6))
        M.collider_cylinder((x, y, T0), (x, y, 26), .35)
        M.light('spot', (x, y, 27), dir=(-x, -y, -22), range=90, outer=40, inner=25, intensity=4000, when='night')

M.visit('pad', 'Launch pad LC-1', (0.0, -32.0, TOP), 90)
