"""Hand-laid cart atlas. Artwork coordinates are PNG pixels, origin top left.

Repeated parts share identical islands. Three 472 px rows hold the individual liveries. The bottom strip
holds higher-frequency relief for the wheels, upholstery, footwell and instruments. Run inside Blender
for the built-in font outlines, as part of the cart model stage.
"""
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent / 'surfaces'))
import common
from draw import Canvas
from branding import emblem

SIZE = 2048
ROW = {'hunter': 0, 'polaris': 472, 'banjo': 944}
RING, TYRE_SCALE = (310, 1728), 1030
TREAD = (644, 1540)
CHIPS = {name: (660 + 94 * i, 1982) for i, name in enumerate(
    ('rubber', 'frame', 'trim', 'alloy', 'vinyl', 'spring', 'gunmetal'))}
COLOURS = {
    'hunter': ('#8FD1F1', '#FA5A13', '#102641', '6'),
    'polaris': ('#EFF0EC', '#EA1939', '#112544', '88'),
    'banjo': ('#F7A7B0', '#9A2548', '#721E37', '23'),
}

def dashed(c, points, width=5, pitch=24):
    """Space dashes by arc length, keeping even a short section at a bend in phase."""
    total = sum(math.dist(p, q) for p, q in zip(points, points[1:]))
    unit = total / max(1, round(total / pitch))
    length = 0
    for p, q in zip(points, points[1:]):
        step = math.dist(p, q)
        def at(t):
            return tuple(a + (b - a) * (t - length) / step for a, b in zip(p, q))
        for i in range(math.floor(length / unit), math.ceil((length + step) / unit)):
            lo, hi = max(length, (i + .16) * unit), min(length + step, (i + .75) * unit)
            if hi > lo:
                c.line([at(lo), at(hi)], width, COLOURS['banjo'][2])
        length += step


def stripes(c, livery, x, y, length, across=False):
    if livery == 'hunter':
        bands = [(53, '#112441'), (49, '#ff620f')]
    else:
        bands = [(79, '#0c1e44'), (68, '#37bbee'), (51, '#0c1e44'), (45, '#37bbee'),
                 (29, '#0c1e44'), (21, '#ee1631')]
    for w, colour in bands:
        if across:
            c.rect(x, y - w * .915, length, 2 * w * .915, colour)
        else:
            c.rect(x - w, y, w * 2, length, colour)


def roundel(c, x, y, radius, number):
    c.circle(x, y, radius, '#122038')
    c.circle(x, y, radius - 2.5, '#fafaf4')
    c.text(number, x, y + .465 * radius, 1.45 * radius, '#121c2a', 'bold', 'center',
           max_width=1.55 * radius, spacing=-.026)


def livery(name):
    paint, accent, ink, number = COLOURS[name]
    c = Canvas(SIZE, 472, paint)
    if name == 'banjo':
        for curve in (
            [(68, 124), (81, 92), (116, 79), (510, 79), (549, 99), (569, 149), (569, 321),
             (552, 366), (514, 393), (114, 393), (83, 379), (68, 348), (68, 124)],
            [(207, 79), (232, 152), (235, 217), (211, 297), (202, 393)],
            [(426, 79), (397, 175), (381, 274), (430, 393)],
            [(68, 232), (142, 216), (233, 221), (385, 252), (482, 221), (569, 234)],
            [(733, 47), (780, 68), (891, 79), (1002, 68), (1049, 47)],
            [(735, 28), (750, 122), (729, 181), (787, 220), (891, 242), (992, 220), (1051, 181), (1030, 122), (1047, 28)],
            [(765, 89), (807, 134), (891, 151), (975, 134), (1017, 89)],
            [(891, 79), (891, 151)],
        ):
            dashed(c, curve, 4.7, 22)
        c.text('HINTER', 481, 317, 18, ink, 'bold', 'center', spacing=.06, angle=7)
        c.text('SCHULTER', 147, 161, 16, ink, 'bold', 'center', spacing=.07, angle=-8)
    else:
        stripes(c, name, 0, 236, 630, True)
        stripes(c, name, 891, 0, 347)
    roundel(c, 318, 236, 96, number)
    roundel(c, 891, 151, 67, number)
    # Side graphics hug the top edge of the fenders.
    for base, rear in ((0, False), (176, True)):
        line = [(1151, 43), (1214, 27), (1293, 18), (1398, 14), (1462, 18), (1545, 129)] if not rear else [
            (1154, 93), (1188, 50), (1254, 43), (1338, 36), (1410, 42), (1500, 50), (1545, 60)]
        if name == 'banjo':
            dashed(c, [(x, base + y + 6) for x, y in line], 4.5, 19)
            dashed(c, [(1453, base + (54 if rear else 19)), (1421, base + 68), (1449, base + 129)], 4.5, 19)
        else:
            bands = [(25, ink), (21, accent)] if name == 'hunter' else [(27, ink), (18, '#3ac9f0'), (9, ink), (6, accent)]
            for width, colour in bands:
                c.line([(x, base + y + 8) for x, y in line], width, colour)

    # Name is part of the gutter. The small diagonal bars repeat the car's racing palette.
    c.rect(641, 354, 912, 116, '#191f2a')
    c.rect(641, 382, 912, 56, ink)
    for i, colour in enumerate((paint, accent, '#32c4ed' if name == 'polaris' else paint)):
        for x in (767 + i * 28, 1333 + i * 28):
            c.polygon([(x, 382), (x + 19, 382), (x + 3, 438), (x - 16, 438)], colour)
    c.text(name.upper(), 1096, 426, 47, '#fff9ec', 'bold', 'center', spacing=.12)
    c.rect(1650, 320, 65, 106, accent)

    # Projection lens, amber marker and a segmented daytime running light inside each moulding.
    c.rect(1560, 6, 478, 143, '#141e2b')
    c.line([(1734, 66), (1744, 96), (1842, 96), (1856, 68)], 8, '#d4e7eb')
    c.line([(1734, 66), (1744, 96), (1842, 96), (1856, 68)], 4, '#ffffff')
    c.line([(1841, 54), (1858, 54)], 7, '#ff8224')
    for x, y, r in ((1765, 72, 19), (1809, 71, 16)):
        for scale, colour in ((1, '#657382'), (.86, '#d5e7ed'), (.73, '#213e56'), (.52, '#6c869e'), (.36, '#385a7c')):
            c.circle(x, y, r * scale, colour)
        c.circle(x - 5, y - 5, 4, '#feffff')
    c.polygon([(816, 242), (966, 242), (951, 273), (831, 273)], '#111e2b')
    c.text('PSSPS', 891, 265, 25, '#e7f1fa', 'bold', 'center', spacing=.08, max_width=117)
    for x in (1654, 1948):
        c.rect(x - 49, 189, 98, 53, '#171e29', r=15)
        c.rect(x - 45, 192, 90, 44, '#ae1825', r=13)
        for i in range(3):
            c.rect(x - 37 + 26 * i, 196, 19, 34, '#ff3135', r=6)
            c.rect(x - 33 + 26 * i, 199, 11, 8, '#ffac86', r=3)
    c.rect(1721, 194, 160, 57, ink, r=7)
    c.text('PSSPS / ' + number, 1801, 232, 28, '#fff9e9', 'bold', 'center', spacing=.01, max_width=146)
    return c.img[:, :, :3]

def wheel_face(c, h, orm):
    """Machine-cut spokes over a dark barrel. Concentric rim and sidewall ribs, lettering and hex studs in relief."""
    cx, cy = RING
    for r, colour, depth, rough, metal in (
        (292, '#181c21', .05, .84, 0), (273, '#25282d', .3, .75, 0), (251, '#1b1f25', .0, .78, 0),
        (246, '#303439', .85, .72, 0), (242, '#22252a', .1, .77, 0), (187, '#181c21', 0, .86, 0),
        (183, '#292d33', .6, .75, 0), (179, '#121417', .0, .83, 0), (173, '#555c66', .3, .3, .9),
        (169, '#b7c1c7', .8, .22, .88), (163, '#303944', .7, .34, .8), (151, '#778592', .7, .3, .76),
        (147, '#111820', .1, .45, .43), (124, '#080d15', .1, .53, .33),
    ):
        c.circle(cx, cy, r, colour)
        h.circle(cx, cy, r, (depth, 0, 0))
        orm.circle(cx, cy, r, (1, rough, metal))

    def polar(angle, r):
        return cx + r * math.cos(angle), cy + r * math.sin(angle)
    for i in range(60):
        a = math.tau * i / 60
        points = [polar(a, 252), polar(a + .043, 261), polar(a + .041, 281),
                  polar(a - .012, 280), polar(a - .029, 272), polar(a - .025, 257)]
        c.polygon(points, '#34373b')
        h.polygon(points, (.93, 0, 0))
        if i % 4 == 0:
            x, y = polar(a, 157)
            c.circle(x, y, 3.9, '#111822')
            c.circle(x, y, 2.7, '#b1bac8')
            h.circle(x, y, 3, (1, 0, 0))
    for i in range(5):
        a = -math.pi / 2 + math.tau * i / 5
        for side in (-1, 1):
            def channel(r, t):
                return (cx + r * math.cos(a) - side * t * math.sin(a), cy + r * math.sin(a) + side * t * math.cos(a))
            shell = [channel(35, 0), channel(35, 22), channel(134, 45), channel(144, 32), channel(144, 0)]
            c.polygon(shell, '#384353')
            for target, colour in ((c, '#b3bbc4'), (h, (.88, 0, 0)), (orm, (1, .25, .88))):
                target.polygon([channel(36, 3), channel(36, 17), channel(142, 27), channel(142, 16),
                                channel(99, 8)], colour)
    for r, colour in ((60, '#333944'), (53, '#74818f'), (48, '#1c2531'), (29, '#bbc2c7'), (25, '#1d2936')):
        c.circle(cx, cy, r, colour)
    orm.circle(cx, cy, 52, (1, .28, .78))
    h.circle(cx, cy, 52, (.74, 0, 0))
    for i in range(5):
        x, y = polar(math.tau * (i + .25) / 5, 39)
        c.circle(x, y, 9, '#101822')
        c.circle(x, y, 6.5, '#b0bfc8')
        c.circle(x, y, 3, '#66737c')
        h.circle(x, y, 7, (1, 0, 0))
    emblem(c, cx, cy, 24)
    for canvas, colour in ((c, '#51545a'), (h, (.68, 0, 0))):
        canvas.text_arc('TRAIL  A/T', cx, cy, 201, 90, 37, colour, spacing=.1)
        canvas.text_arc('PSSPS  •  600 × 190', cx, cy, 228, 270, 28, colour, spacing=.09, inside=True)
    for a in (-15, 165):
        for i in range(3):
            c.arc(cx, cy, 207 + 9 * i, a, a + 30, '#33373c', width=4)
            h.arc(cx, cy, 207 + 9 * i, a, a + 30, (.57, 0, 0), width=4)


def tread(c, h):
    u, v = TREAD
    for i in range(-1, 10):
        x = u + 46 * i
        for side in (-1, 1):
            def lug(points, colour, height):
                points = [(x + dx, v + side * dy) for dx, dy in points]
                c.polygon(points, colour)
                h.polygon(points, (height, 0, 0))
            if (i % 2 == 0) == (side > 0):
                lug([(-29, 7), (-15, 0), (13, 5), (39, 56), (31, 89), (2, 84), (-4, 44)], '#424348', 1)
            else:
                lug([(-27, 10), (14, 4), (23, 39), (12, 51), (-9, 42)], '#363940', .94)
                lug([(-20, 60), (3, 58), (25, 74), (31, 100), (-14, 103)], '#353940', .84)
            lug([(-15, 13), (-11, 11), (3, 32), (-3, 34)], '#14171b', .22)
    c.rect(1024, 1487, 89, 162, '#3c3e43')
    for i in range(3):
        for target, colour in ((c, '#1a1e22'), (h, (.0, 0, 0))):
            target.line([(1049 + 8 * i, 1537), (1069 + 8 * i, 1572), (1065 + 8 * i, 1583),
                         (1083 + 8 * i, 1607)], 3, colour)


def cockpit(c, h, orm):
    # Stitched charcoal vinyl over a ribbed centre insert, running boards and a moulded anti-slip floor mat.
    c.rect(1114, 1420, 450, 309, '#22252b')
    orm.rect(1114, 1420, 450, 309, (1, .59, .0))
    for i in range(10):
        x = 1200 + i * 28
        c.rect(x, 1468, 27, 218, '#414651', r=10)
        h.rect(x, 1468, 27, 218, (.94, 0, 0), r=10)
    for x in (1187, 1491):
        c.line([(x, 1430), (x, 1707)], 7, '#14181f')
        for y in range(1438, 1704, 7):
            c.line([(x + 6, y), (x + 6, y + 3)], 1.6, '#abaeaf')
        h.line([(x, 1430), (x, 1707)], 4, (.05, 0, 0))
    c.rect(1588, 1420, 451, 322, '#1f2229')
    for y in range(1445, 1720, 12):
        c.rect(1620, y, 396, 8, '#393b3e', r=4)
        h.rect(1620, y, 396, 8, (.95, 0, 0), r=4)
    # Mirror glass with a shallow rubber seal.
    c.rect(1702, 1736, 178, 194, '#242c32', r=20)
    c.gradient(1712, 1742, 158, 184, '#b7d1db', '#607384')
    c.rect(1737, 1765, 108, 136, '#252c35', r=11, width=4)
    orm.rect(1704, 1736, 173, 194, (1, .2, .87))
    # Two cubbies and a compact LCD cluster behind the steering wheel.
    c.rect(1136, 1735, 440, 118, '#21262e')
    for x in (1172, 1460):
        c.rect(x, 1768, 83, 54, '#10141a', r=8)
        c.rect(x, 1768, 83, 54, '#48505a', r=8, width=3)
        h.rect(x, 1768, 83, 54, (.0, 0, 0), r=8)
    c.rect(1292, 1754, 128, 69, '#0b1723', r=12)
    c.rect(1292, 1754, 128, 69, '#63717c', r=12, width=3)
    orm.rect(1292, 1754, 128, 69, (1, .19, .18), r=12)
    for i in range(14):
        c.rect(1307 + i * 7, 1802, 5, 8, '#47eacc' if i < 11 else '#425768')
    c.text('PSSPS', 1356, 1796, 28, '#d0f6ff', 'bold', 'center', max_width=110)


def draw_atlas(output):
    """Write albedo, OpenGL normals and packed AO/roughness/metal, with consistent finishes across all variants."""
    c = Canvas(SIZE, SIZE, '#1c2026')
    h = Canvas(SIZE, SIZE, (.45, 0, 0))
    orm = Canvas(SIZE, SIZE, (1, .79, .0))
    for name, y in ROW.items():
        c.img[y:y + 472, :, :3] = livery(name)
        orm.rect(0, y, SIZE, 472, (1, .31, .12))
        orm.rect(640, y + 355, 905, 114, (1, .39, .27))
        orm.rect(1560, y + 5, 473, 144, (1, .16, .38))
    for key, colour, roughness, metal in (
        ('rubber', '#282b30', .82, .0), ('trim', '#21252b', .51, .03), ('frame', '#282e36', .36, .44),
        ('alloy', '#adb7c3', .27, .86), ('vinyl', '#23262b', .61, .0), ('spring', '#ff6021', .27, .12),
        ('gunmetal', '#525d68', .4, .72),
    ):
        u, v = CHIPS[key]
        c.rect(u - 44, v - 44, 88, 88, colour)
        orm.rect(u - 44, v - 44, 88, 88, (1, roughness, metal))
    wheel_face(c, h, orm)
    tread(c, h)
    cockpit(c, h, orm)
    # Fine vinyl grain and tyre scuff stay in roughness, leaving paint graphics clean through the mip chain.
    rng = np.random.default_rng(728)
    for block, amount in (((slice(1435, 1717), slice(1120, 1552)), .15),
                          ((slice(1425, 2031), slice(8, 592)), .1)):
        region = orm.img[block][:, :, 1]
        grain = common.blur(rng.normal(size=region.shape).astype(np.float32), 1, wrap=False)
        region += grain * amount
        h.img[block][:, :, 0] += grain * amount * .32
    relief = common.blur(h.img[:, :, 0], 1, wrap=False)
    maps = orm.img[:, :, :3]
    maps[:, :, 0] = np.clip(1 + .55 * (relief - common.blur(relief, 5, wrap=False)), .58, 1)
    normal = common.normal_from_height(relief, .49, wrap=False)
    for name, pixels in (('Diffuse', c.img[:, :, :3]), ('Normal', normal), ('ORM', maps)):
        common.write_png(output / f'OutOfOptions_Rover_Cart_{name}.png', pixels)
