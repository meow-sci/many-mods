"""Paints the VAB's floor decal atlas, procedurally (numpy and Blender's fonts, no photograph pixels):

  Complex_VabDecals_{Diffuse,Normal,ORM,Alpha}.png     the rectangles of vab_kit.DECALS

    blender --background --factory-startup --python vab_textures.py

Painted lines worn by wheels and feet, hazard bands, chevrons and stencilled words, a hatched keep-out square, bay
numbers in rings, deck level plates, a green walkway, tyre tracks, oil, grime and water marks, dust scuffs, a drain grate,
a chequer plate pit cover and a ribbed rubber mat."""
import math
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(1, str(HERE / 'surfaces'))
import layout  # noqa: E402
import pad_textures as P  # noqa: E402
import vab_kit as K  # noqa: E402
from draw import Canvas  # noqa: E402

S = K.DECAL_SIZE
YELLOW, WHITE, BLACK, RED, GREEN = '#d9a91f', '#ebe8e0', '#1c1c1c', '#a8261f', '#3f7a4a'


def build(rng):
    D = np.zeros((S, S, 3), np.float32)
    A = np.zeros((S, S), np.float32)
    H = np.zeros((S, S), np.float32)                       # height for the normal map (paint edges, grate, chequer)
    ORM = np.zeros((S, S, 3), np.float32)
    ORM[..., 0], ORM[..., 1] = 1, .9

    def grid(name):
        x, y, w, h = K.DECALS[name]
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        return w, h, xx / w, 1 - yy / h

    def put(name, col, alpha, rough, height=None, metal=0.0):
        x, y, w, h = K.DECALS[name]
        D[y:y + h, x:x + w] = np.clip(col, 0, 1)
        A[y:y + h, x:x + w] = np.clip(alpha, 0, 1)
        ORM[y:y + h, x:x + w, 1] = rough
        ORM[y:y + h, x:x + w, 2] = metal
        if height is not None:
            H[y:y + h, x:x + w] = height

    def colour(hexs, w, h, vary=.12):
        return np.ones((h, w, 3), np.float32) * P.hexc(hexs) * (1 - vary + 2 * vary * P.fbm(h, w, 60, rng))[..., None]

    def wear(w, h, scale=14, lo=.15, hi=.45):
        """Paint worn by wheels and feet: holes in the film, more along the middle."""
        return P.smooth(lo, hi, P.fbm(h, w, scale, rng, 3))

    def text_mask(name, text, size, font='bold', y=None, x=None, align='center', spacing=.05):
        _, _, w, h = K.DECALS[name]
        c = Canvas(w, h)
        c.text(text, w / 2 if x is None else x, h * .78 if y is None else y, size, '#ffffff', font=font, align=align,
               spacing=spacing, max_width=w * .94)
        return c.img[..., 3]

    # lines
    for name, hx in (('YellowLine', YELLOW), ('WhiteLine', WHITE), ('RedLine', RED)):
        w, h, u, v = grid(name)
        a = P.smooth(.08, .16, v) * P.smooth(.92, .84, v) * wear(w, h) * .92
        put(name, colour(hx, w, h, .05), a, .55, a * .4)
    w, h, u, v = grid('Joint')
    a = P.smooth(.3, .45, v) * P.smooth(.7, .55, v) * (.75 + .25 * P.fbm(h, w, 8, rng))
    put('Joint', colour('#1e1d1b', w, h, .15), a, .8, -a)
    w, h, u, v = grid('HazardLine')
    band = (((u * w + v * h) / h) % 1) < .5
    col = np.where(band[..., None], P.hexc(BLACK), P.hexc(YELLOW)).astype(np.float32)
    a = P.smooth(.0, .05, v) * P.smooth(1, .95, v) * wear(w, h) * .93
    put('HazardLine', col, a, .55, a * .4)
    w, h, u, v = grid('Tyres')
    tread = np.repeat(P.noise(1, w, 4, rng), h, 0)
    a = (P.smooth(.1, .2, v) * P.smooth(.42, .32, v) + P.smooth(.58, .68, v) * P.smooth(.9, .8, v)) \
        * (.3 + .3 * tread) * P.smooth(.15, .7, P.fbm(h, w, 40, rng))
    put('Tyres', colour('#1b1a19', w, h, .1), a * .8, .75)
    # chevrons pointing to +u, and the stencilled words
    w, h, u, v = grid('Chevrons')
    pitch = .25
    d = ((u + np.abs(v - .5) * h / w * 1.2) % pitch) / pitch
    a = P.smooth(.0, .03, d) * P.smooth(.5, .47, d) * P.smooth(.0, .06, v) * P.smooth(1, .94, v) * wear(w, h) * .9
    put('Chevrons', colour(YELLOW, w, h, .06), a, .55, a * .4)
    for name, text, hx in (('HighBay', 'HIGH BAY 1', WHITE), ('KeepClear', 'KEEP CLEAR  -  PLATFORM PATH', YELLOW)):
        w, h, u, v = grid(name)
        m = text_mask(name, text, h * .82, y=h * .84)
        a = m * wear(w, h, 10, .1, .4) * .92
        put(name, colour(hx, w, h, .05), a, .55, a * .4)
    # keep-out square: yellow and black hatching in a yellow border
    w, h, u, v = grid('KeepOut')
    e = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    border = P.smooth(.0, .01, e) * P.smooth(.07, .06, e)
    hatch = (((u + v) * 6) % 1) < .5
    inner = P.smooth(.08, .09, e)
    col = np.where((hatch & (inner > .5))[..., None], P.hexc(BLACK), P.hexc(YELLOW)).astype(np.float32)
    a = np.maximum(border, inner * .9) * wear(w, h, 12, .1, .4)
    put('KeepOut', col, a * .92, .55, a * .4)
    # stains, oil, water marks, scuffs
    w, h, u, v = grid('Stain0')
    rr = np.hypot(u - .5, v - .5) * 2
    a = P.smooth(.45, .7, P.fbm(h, w, 70, rng, 5) * (1.25 - rr)) * .45
    put('Stain0', colour('#3a342c', w, h, .2), a, .85)
    w, h, u, v = grid('Oil')
    rr = np.hypot(u - .5, (v - .5) * 1.3) * 2
    a = P.smooth(.4, .62, P.fbm(h, w, 50, rng, 4) * (1.4 - rr)) * .75
    put('Oil', colour('#15120f', w, h, .1), a, .25)
    w, h, u, v = grid('Stain1')
    a = np.zeros((h, w), np.float32)
    for _ in range(5):
        cx, cy, r0 = rng.uniform(.2, .8), rng.uniform(.2, .8), rng.uniform(.08, .25)
        d_ = np.hypot(u - cx, v - cy)
        a = np.maximum(a, P.smooth(r0 - .02, r0, d_) * P.smooth(r0 + .015, r0, d_) * .35 + P.smooth(r0, r0 * .3, d_) * .08)
    put('Stain1', colour('#4a4237', w, h, .15), a * (.6 + .4 * P.fbm(h, w, 30, rng)), .7)
    w, h, u, v = grid('Scuffs')
    a = np.zeros((h, w), np.float32)
    for _ in range(40):
        cx, cy = rng.uniform(.1, .9), rng.uniform(.1, .9)
        ang, ln = rng.uniform(0, math.pi), rng.uniform(.03, .12)
        dx, dy = u - cx, v - cy
        along = dx * math.cos(ang) + dy * math.sin(ang)
        across = -dx * math.sin(ang) + dy * math.cos(ang)
        a = np.maximum(a, P.smooth(ln, ln * .5, np.abs(along)) * P.smooth(.006, .002, np.abs(across)) * rng.uniform(.2, .5))
    a = np.maximum(a, P.smooth(.55, .75, P.fbm(h, w, 25, rng)) * .18)
    put('Scuffs', colour('#c9c4ba', w, h, .1), a * P.smooth(.5, .3, np.hypot(u - .5, v - .5)), .9)
    # drain grate: steel frame, slots, dark below
    w, h, u, v = grid('Drain')
    e = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    frame = P.smooth(.0, .01, e) * P.smooth(.1, .09, e)
    slots = ((u * 12) % 1 < .55) & (e > .1)
    col = np.where(slots[..., None], P.hexc('#0f0e0d'), P.hexc('#5d5d5b')).astype(np.float32)
    col = col * (1 - .3 * frame)[..., None] + P.hexc('#77736c') * (.3 * frame)[..., None]
    height = np.where(slots, -1.0, 0.0) + frame * .5
    put('Drain', col, P.smooth(.0, .012, e), .5, height, metal=.6)
    # pit cover: chequer plate in an angle frame with two lift holes
    w, h, u, v = grid('PitCover')
    e = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    k = (np.floor(xx / 10) + np.floor(yy / 10)) % 2
    lu, lv = (xx % 10) - 5, (yy % 10) - 5
    ang = np.where(k > 0, lu + lv, lu - lv)
    perp = np.where(k > 0, lu - lv, lu + lv)
    lug = P.smooth(1.6, 1.0, np.abs(perp) / 1.414) * P.smooth(5, 3.5, np.abs(ang) / 1.414)
    holes = np.zeros((h, w), np.float32)
    for cx in (.25, .75):
        holes = np.maximum(holes, P.smooth(.04, .03, np.hypot(u - cx, v - .5)))
    col = colour('#8c8d8a', w, h, .12) * (1 - .25 * holes)[..., None]
    col = col * (1 - .15 * P.smooth(.03, .02, e))[..., None]
    put('PitCover', col, P.smooth(0, .01, e), .45, lug * .5 - holes + P.smooth(.03, .02, e) * .3, metal=.75)
    # bay numbers in yellow rings, deck plates, walkway, arrow, mat
    for n_ in '1234':
        name = f'Bay{n_}'
        w, h, u, v = grid(name)
        rr = np.hypot(u - .5, v - .5)
        ring = P.smooth(.47, .46, rr) * P.smooth(.40, .41, rr)
        m = text_mask(name, n_, h * .62, y=h * .73)
        a = np.maximum(ring, m) * wear(w, h, 10, .1, .4) * .92
        put(name, colour(YELLOW, w, h, .05), a, .55, a * .4)
    for z in (24, 44, 64, 84):
        name = f'Deck{z}'
        w, h, u, v = grid(name)
        m = text_mask(name, f'DECK  {z} M', h * .72, y=h * .8)
        e = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v) * 4)
        plate = P.smooth(.0, .01, e)
        col = np.where(m[..., None] > .5, P.hexc('#f2efe6'), P.hexc('#1f3f6a')).astype(np.float32)
        put(name, col, plate, .5, plate * .3 + m * .2)
    w, h, u, v = grid('Walkway')
    edge = (P.smooth(.04, .1, v) * P.smooth(.2, .14, v)) + (P.smooth(.8, .86, v) * P.smooth(.96, .9, v))
    body = P.smooth(.02, .05, v) * P.smooth(.98, .95, v)
    c = Canvas(w, h)
    c.polygon([(w * .39, h * .43), (w * .53, h * .43), (w * .53, h * .28), (w * .65, h * .5),
               (w * .53, h * .72), (w * .53, h * .57), (w * .39, h * .57)], '#ffffff')
    white = np.maximum(edge, c.img[..., 3])[..., None]
    col = (P.hexc(GREEN) * (1 - white) + P.hexc(WHITE) * white) * (.94 + .06 * P.fbm(h, w, 30, rng))[..., None]
    # Retain subtle surface wear without a second layer of translucent grime.
    a = body * (.76 + .17 * wear(w, h, 16, .08, .35))
    put('Walkway', col, a, .55, a * .4)
    w, h, u, v = grid('Arrow')
    c = Canvas(w, h)
    c.polygon([(w * .15, h * .4), (w * .55, h * .4), (w * .55, h * .22), (w * .88, h * .5), (w * .55, h * .78), (w * .55, h * .6),
               (w * .15, h * .6)], '#ffffff')
    a = c.img[..., 3] * wear(w, h, 10, .1, .4) * .92
    put('Arrow', colour(WHITE, w, h, .04), a, .55, a * .4)
    w, h, u, v = grid('Mat')
    ribs = (np.sin(v * h / 6 * math.pi) * .5 + .5)
    e = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    col = colour('#232425', w, h, .08) * (.85 + .15 * ribs)[..., None]
    put('Mat', col, P.smooth(.0, .01, e), .85, ribs * .5 + P.smooth(.02, .0, e) * -.5)

    # a filled crack: a wandering dark line of sealant with a few side hairs
    w, h, u, v = grid('Crack')
    path = .5 + .22 * (P.noise(1, w, 90, rng)[0] - .5) * 2 + .08 * (P.noise(1, w, 20, rng)[0] - .5)
    d = np.abs(v - path[None, :])
    a = P.smooth(.05, .015, d) * (.55 + .45 * P.fbm(h, w, 12, rng)) * P.smooth(0, .04, u) * P.smooth(1, .96, u)
    put('Crack', colour('#2a2724', w, h, .2), a * .85, .75, -a * .6)
    # worn walking line: the floor's sealer polished by paws and boots, a little lighter, lower roughness
    w, h, u, v = grid('Walkwear')
    band = P.smooth(.0, .35, v) * P.smooth(1, .65, v)
    a = band * P.smooth(.3, .7, P.fbm(h, w, 30, rng)) * .35
    D_ = colour('#b9b4aa', w, h, .08)
    put('Walkwear', D_, a, .3)
    # grime round a column's foot: darker toward the column, scuffed by boots
    w, h, u, v = grid('ColumnGrime')
    rr = np.hypot(u - .5, v - .5) * 2
    a = P.smooth(1.0, .35, rr) * (.4 + .6 * P.fbm(h, w, 14, rng)) * .55
    put('ColumnGrime', colour('#3b352d', w, h, .25), a, .85)

    N = P.normals(H * 2.0, 1.0)
    return D, N, ORM, np.repeat(A[..., None], 3, -1)


def main():
    rng = np.random.default_rng(1966)
    T = layout.TEXTURES
    D, N, ORM, A = build(rng)
    # Match the shipped atlas resolutions for linear alpha and ORM data.
    ORM = ORM.reshape(256, S // 256, 256, S // 256, 3).mean((1, 3))
    A = A.reshape(1024, S // 1024, 1024, S // 1024, 3).mean((1, 3))
    P.write_png(T / 'Complex_VabDecals_Diffuse.png', D)
    P.write_png(T / 'Complex_VabDecals_Normal.png', N)
    P.write_png(T / 'Complex_VabDecals_ORM.png', ORM)
    P.write_png(T / 'Complex_VabDecals_Alpha.png', A)


if __name__ == '__main__':
    main()
