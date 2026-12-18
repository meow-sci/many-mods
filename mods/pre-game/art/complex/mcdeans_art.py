"""McDEANS trim sheet. Pixel coordinates from top left. Paint and relief share the same wear masks.

One 2048 sheet holds front planks, sign timbers, yellow enamel, brushed steel, two hand-painted arrows
and the painted sides and trim. Keep the little lamp swatch clear of the adjacent UVs at low mips.
"""
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent / 'surfaces'))
import common as C
from draw import Canvas
from mcdeans_sign import contours

SIZE = 2048
# Rectangles x, y, width, height. Leave a border on each side for mipmaps.
FRONT = (0, 0, 2048, 480)
BACKING = (0, 480, 2048, 432)
LETTERS = (0, 912, 2048, 400)
STEEL = (0, 1312, 1200, 360)
QUALITY = (1200, 1312, 848, 180)
SARDINES = (1200, 1492, 848, 180)
SIDE = (0, 1672, 1152, 376)
POST = (1152, 1672, 896, 140)
TRIM = (1152, 1812, 896, 104)
RIM = (1152, 1916, 704, 132)
BULB = (1856, 1916, 192, 132)
CREAM, INK, CORAL, SUN = '#ffedb6', '#113b45', '#de4730', '#ffbc2e'


def noise(x, y, dx, dy, seed):
    return C.value(x/dx, y/dy, 4096, seed)


def fish(c, x, y, scale, angle, colour, details=False):
    """Painted sardine. The silhouette repeats in the little school going around the side."""
    ct, st = math.cos(angle)*scale, math.sin(angle)*scale

    def points(path):
        return [(x + u*ct - v*st, y + u*st + v*ct) for u, v in path]

    c.polygon(points([(-216, -67), (-139, -14), (-92, -33), (-60, -43), (-37, -67), (17, -77),
                      (9, -56), (77, -54), (158, -35), (216, -5), (183, 3), (204, 9), (166, 29),
                      (89, 50), (28, 61), (0, 75), (0, 58), (-54, 47), (-141, 14), (-231, 63),
                      (-190, -1)]), colour)
    if details:
        c.polygon(points([(-134, 2), (17, 9), (106, 6), (125, 30), (71, 43),
                          (27, 48), (-29, 42), (-86, 24)]), CREAM)
        c.polygon(points([(-84, -16), (-31, -37), (5, -43), (103, -40),
                          (86, -32), (-12, -28)]), '#41b8ae')
        c.line(points([(125,-32), (115,-14), (114,3), (120,21), (131,31)]), 4, CREAM)
        c.circle(*points([(157,-10)])[0], 11, CREAM)
        c.circle(*points([(159,-10)])[0], 5, INK)
        c.polygon(points([(92, 0), (22, 26), (52, 4)]), colour)
        for i in range(6):
            c.circle(*points([(74 - 22*i, -12 + i)])[0], 3.5, CREAM)


def mural(c):
    x, y = c.w/2, c.h/2
    if c.w == FRONT[2]:
        c.circle(x, y, 196, CREAM)
        c.circle(x, y, 184, INK)
        c.circle(x, y, 171, SUN)
        for i, h in enumerate((14, 19, 24, 30)):
            r = 157 - i*19
            c.rect(x-r, y+22+32*i, 2*r, h, '#f27b39', r=6)
        for sign in (-1, 1):
            for t in (-.54, -.29, -.07):
                c.line([(x + sign*d*math.cos(t), y + d*math.sin(t)) for d in (226, 291)], 9, CREAM)
        fish(c, x+4, y+9, 1.14, -.21, INK, True)
    for sign in (-1, 1):
        # Long cream and indigo wave stripes break over the joints between boards.
        for j, ink in enumerate((CREAM, INK, CREAM)):
            pts = [(x+sign*t, y+37+j*32+12*math.sin(.037*t + .25*j))
                   for t in range(249 if c.w == FRONT[2] else 0, int(x)+8, 4)]
            c.line(pts, (9, 16, 6)[j], ink)
        for a, b, k in ((.52, -.27, .35), (.78, -.40, .22), (.69, .03, .22)):
            fish(c, x + sign*a*x, y+b*y, k, -.16, CREAM)


# Each post board gets its own hand-lettered line, drawn in a ten-unit cap height.
STROKES = {
    'Q': [[(3,10),(1,9),(0,6),(1,2),(3,0),(5,1),(6,4),(6,7),(5,9),(3,10)], [(4,7),(7,11)]],
    'U': [[(0,0),(0,7),(1,9),(3,10),(5,9),(6,6),(6,0)]],
    'A': [[(0,10),(3,0),(4,0),(7,10)], [(1,7),(6,7)]],
    'L': [[(0,0),(0,10),(5,10)]],
    'I': [[(0,0),(3,0)], [(1.5,0),(1.4,10)], [(0,10),(3,10)]],
    'T': [[(0,0),(7,0)], [(3.5,0),(3.5,10)]],
    'Y': [[(0,0),(3,5),(7,0)], [(3,5),(3,10)]],
    'S': [[(6,1),(4,0),(2,0),(0,2),(1,4),(5,6),(6,8),(4,10),(1,10),(0,9)]],
    'R': [[(0,10),(0,0),(4,0),(6,2),(5,4),(3,5),(0,5)], [(3,5),(6,10)]],
    'D': [[(0,0),(0,10),(3,10),(5,8),(6,4),(5,2),(3,0),(0,0)]],
    'N': [[(0,10),(0,0),(6,10),(6,0)]],
    'E': [[(6,0),(0,0),(0,10),(6,10)], [(0,5),(5,5)]],
}


def lettering(c, word):
    rng = np.random.default_rng(len(word))
    x = 0
    lines = []
    for letter in word:
        skew, wobble = rng.uniform(-.1, .08), rng.uniform(-.48, .48)
        for path in STROKES[letter]:
            lines.append([(x + u + v*skew, v+wobble) for u,v in path])
        x += max(u for path in STROKES[letter] for u,v in path) + 3.8
    for dx, dy, color in ((4, 6, INK), (0, 0, CREAM)):
        for path in lines:
            c.line([(74 + dx + (u * 644/(x-3.8)) + (55 if word == 'SARDINES' else 0),
                     39 + dy + v*9.8) for u,v in path], 18, color)


def planks(region, palette, seed):
    """Salt-bleached cedar under flaking boat paint. Knots bend the grain and stain the finish."""
    _, _, w, h = region
    n = len(palette)
    c = Canvas(w, h)
    for j, color in enumerate(palette):
        c.rect(0, j*h/n, w, h/n, color)
    if region in (FRONT, SIDE):
        mural(c)
    if region in (QUALITY, SARDINES):
        lettering(c, 'QUALITY' if region == QUALITY else 'SARDINES')
    y, x = np.mgrid[:h, :w].astype(np.float32)
    edge = np.minimum.reduce([x, w-x, y % (h/n), h/n - y % (h/n)])
    f = noise(x, y, 126, 66, seed)
    v = y + 13*(f-.5) + 2*noise(x, y, 55, 22, seed+1)
    rng = np.random.default_rng(seed)
    knots = np.zeros_like(v)
    for j in range(n):
        for _ in range(2):
            dx = x - rng.uniform(.08,.92)*w
            dy = y - (j+rng.uniform(.22,.78))*h/n
            v += 13*np.tanh(dy/6)*np.exp(-((dx/67)**2 + (dy/26)**2))
            knots += np.exp(-((dx/20)**2 + (dy/8)**2))
    fibre = noise(x, v, 47, 2.9, seed+2)
    rings = np.sin(.53*v + 7*noise(x, v, 162, 29, seed+3))
    flecks = noise(x, y, 4, 3, seed+4)
    grain = (fibre-.5)*.22 + (f-.5)*.14 + .038*rings - .26*knots
    worn = .38*fibre + .28*noise(x, y, 35, 14, seed+5) + .19*flecks + .15*f
    worn += .23*np.exp(-np.maximum(0, edge-8)/10) + .11*knots
    if region == FRONT:
        # The painted sun and fish have a newer, second coat over the planks.
        worn -= .09*C.smooth(224, 170, np.hypot(x-w/2, y-h/2))
    flake = C.smooth(.64, .705, worn)
    undercoat = C.mix(c.img[...,:3], '#dfc996', C.smooth(.598, .665, worn)*.68)
    wood = C.hexc('#ab7853') + grain[...,None] + .18*(f[...,None]-.5)
    rgb = C.mix(undercoat + grain[...,None]*.62, wood, flake)
    base = .84 + .16*C.smooth(4,22,edge)
    height = (grain*2.0 - .52*flake + .86*base)
    if region in (FRONT, SIDE, BACKING):
        # Recess the screw heads and leave rust trails directly under them.
        px = 35 if region == BACKING else 86
        for j in range(n):
            for u in (px, w-px):
                dx = x - u - rng.uniform(-5, 5)
                dy = y - (j + rng.uniform(.38,.62))*h/n
                r = np.hypot(dx, dy)
                streak = np.exp(-np.abs(dx)/5 - np.abs(dy-15)/23)*.55
                rgb = C.mix(rgb, '#6e3a22', np.maximum(streak, C.smooth(12,6,r)))
                rgb = C.mix(rgb, '#272e30', C.smooth(7,5,r))
                rgb = C.mix(rgb, '#c4b8a2', C.smooth(5,4,r)*C.smooth(0,-3,dy))
                height -= C.smooth(10,6,r)
    return rgb*base[...,None], height, base, .64+.16*flake-.32*grain, 0.


def metal(region):
    _, y0, w, h = region
    y, x = np.mgrid[:h, :w].astype(np.float32)
    mottled = noise(x, y, 25, 23, y0)
    fine = noise(x, y, 4, 3, y0+1)
    patina = .5*mottled + .5*fine
    brush = noise(x, y, 98, 2.6, y0+2) - .5
    scratch = Canvas(w,h)
    rng = np.random.default_rng(y0)
    for _ in range(360 if region == STEEL else 100):
        a, b = rng.uniform(0,w), rng.uniform(0,h)
        scratch.line([(a,b), (a+rng.uniform(7,90), b+rng.uniform(-13,13))], rng.uniform(.6,2.4),
                     '#ffffff', opacity=rng.uniform(.1,.5))
    marks = scratch.img[...,3]
    if region == STEEL:
        # Handled, wiped counter. Scouring arcs are visible mostly in the reflections.
        rings = Canvas(w,h)
        for a,b in ((240,168), (996,210), (305,201)):
            for _ in range(7):
                rings.arc(a,b,rng.uniform(20,47),rng.uniform(0,250),rng.uniform(270,355), '#ffffff', 2, .3)
        scuff = marks + rings.img[...,3]*fine
        stain = noise(x, y, 145, 54, 93)-.5
        tone = .11*brush + .12*stain + .05*(patina-.5) - .16*scuff
        return C.hexc('#b8bdbe') + tone[...,None], .15*(brush-scuff), 1., .37+tone+.24*scuff+.27*stain, .78
    rim = region == RIM
    oxidized = C.smooth(.74, .86, patina + .15*marks)
    height = np.zeros_like(y)
    if not rim:
        edges, hardware = Canvas(w,h), Canvas(w,h)
        for paths, lamps in contours():
            for path in paths:
                path = [(a,b-y0) for a,b in path]
                for p,q in zip(path,path[1:]+path[:1]):
                    edges.line((p,q), 22, '#ffffff')
            for a,b in lamps:
                b -= y0
                edges.circle(a,b,22,'#ffffff')
                hardware.circle(a,b,20,'#61432c')
                hardware.circle(a,b,18,'#cab28c')
                hardware.circle(a,b,16,'#888478')
                hardware.circle(a,b,13,'#4c341e')
                hardware.arc(a,b,16,16,145,'#fff2ce',2)
                height += .84*C.smooth(22,17,np.hypot(x-a,y-b))
        ox = edges.img[...,3]
        oxidized = C.smooth(.76,.86,patina+.21*ox+.25*marks)
    base = C.hexc('#313035' if rim else '#ffbf1e')
    stain = noise(x, y, 183, 80, y0+3) - .5
    rgb = C.mix(base + (.16*stain+.08*(patina-.5))[...,None], '#844321', oxidized)
    if not rim:
        rgb = C.mix(rgb, hardware.img[...,:3], hardware.img[...,3])
    return rgb, height-.35*oxidized, 1., .44+.18*patina+.16*oxidized, .64 if rim else .14


def draw(directory):
    rgb = np.empty((SIZE,SIZE,3), np.float32)
    orm = np.empty_like(rgb)
    relief = np.empty((SIZE,SIZE), np.float32)

    def patch(region, data):
        x, y, w, h = region
        a = np.s_[y:y+h, x:x+w]
        rgb[a], relief[a], orm[a][...,0], orm[a][...,1], orm[a][...,2] = data

    paint = ['#24938d', '#36afa6', '#3eaaa4', '#209691', '#177878']
    patch(FRONT, planks(FRONT, paint, 366))
    patch(SIDE, planks(SIDE, paint, 221))
    patch(BACKING, planks(BACKING, ['#916843','#765641','#89664a','#7c5940'], 157))
    patch(POST, planks(POST, ['#268782'], 118))
    patch(TRIM, planks(TRIM, ['#ca4d36'], 157))
    patch(QUALITY, planks(QUALITY, [CORAL], 241))
    patch(SARDINES, planks(SARDINES, ['#148484'], 452))
    for region in (STEEL, LETTERS, RIM):
        patch(region, metal(region))
    patch(BULB, (C.hexc('#f89436'), .1, 1., .22, .12))

    # The mod's surface shader reads zero emissive alpha as night only.
    glow = np.zeros((128,128,4), np.float32)
    glow[120:,116:,:3] = C.hexc('#974009')
    half = lambda a: a.reshape(1024,2,1024,2,-1).mean(axis=(1,3))
    norm = C.normal_from_height(C.blur(half(relief)[...,0],1,False), 1.9, wrap=False)
    for key, data in (('Diffuse', rgb), ('ORM', half(orm)), ('Normal', norm), ('Emissive', glow)):
        C.write_png(directory / f'Complex_McDeans_{key}.png', data)
