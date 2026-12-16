"""Draws module crew's own atlas CrewArt (materials.py, _crew_art) and the tank water CrewWater: sixteen portraits of
invented kitten astronauts, six crew pictures, the training schedule, a dive plan, four posters, station numbers,
wall bands, two murals, the mission clock, the tank bottom under light and the water behind a porthole. Procedural
(surfaces/draw.py, Blender's free fonts), no photograph pixels, no real people or emblems.

    blender --background --factory-startup --python crew_art.py"""
import math
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE / 'surfaces'))
import common as C  # noqa: E402
import draw  # noqa: E402
from common import materials  # noqa: E402

S = 2048
NAVY, GOLD, CREAM, ORANGE, BLUE = '#14284a', '#d8b040', '#f2e6c0', '#e8762a', '#2f62b0'
SUITS = ('#e8762a', '#f0f0ec', '#2f62b0', '#e8762a', '#f0f0ec', '#4a8a5a')


def compose(cv, tmp, mask=None):
    """Lay canvas tmp over cv (same size), its alpha cut by mask (h x w, 0..1) if given."""
    a = tmp.img[..., 3:] * (1 if mask is None else mask[..., None])
    d = cv.img
    out = a + d[..., 3:] * (1 - a)
    d[..., :3] = (tmp.img[..., :3] * a + d[..., :3] * d[..., 3:] * (1 - a)) / np.maximum(out, 1e-6)
    d[..., 3:] = out


def disc_mask(w, h, cx, cy, rx, ry):
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32) + .5
    d = np.hypot((xs - cx) / rx, (ys - cy) / ry)
    return np.clip((1 - d) * min(rx, ry) + .5, 0, 1)


# -- kittens -----------------------------------------------------------------------------------------------------------------------
# fur: base, second colour, pattern; eyes: iris colours (left, right)
FUR = [
    ('#e0a050', '#b86a28', 'tabby', ('#5aa040', '#5aa040')),
    ('#2a2a2c', '#f4f2ee', 'tux', ('#e8b830', '#e8b830')),
    ('#f2eee6', '#d07a3a', 'calico', ('#4a90d8', '#e8a030')),
    ('#9a9a9e', '#6a6a70', 'tabby', ('#e8b830', '#e8b830')),
    ('#efe6d6', '#5a4030', 'point', ('#4a90d8', '#4a90d8')),
    ('#f4f2ee', '#f4f2ee', 'solid', ('#4a90d8', '#5aa040')),
    ('#6a4a30', '#3a2818', 'tabby', ('#c88a28', '#c88a28')),
    ('#3a3a40', '#c8c8cc', 'tux', ('#5aa040', '#5aa040')),
    ('#d89040', '#f4ece0', 'tux', ('#c88a28', '#c88a28')),
    ('#1c1c1e', '#1c1c1e', 'solid', ('#e8b830', '#e8b830')),
    ('#c8b8a0', '#8a7058', 'spots', ('#5aa040', '#5aa040')),
    ('#f2eee6', '#2a2a2c', 'calico', ('#c88a28', '#c88a28')),
    ('#7a8a98', '#7a8a98', 'solid', ('#e8a030', '#e8a030')),
    ('#e8c890', '#c08850', 'tabby', ('#4a90d8', '#4a90d8')),
    ('#4a3a32', '#e0a050', 'calico', ('#5aa040', '#5aa040')),
    ('#f0e8dc', '#7a5a48', 'point', ('#3a78c8', '#3a78c8')),
]
NAMES = ['T. MARMALADE', 'O. PAWLINA', 'C. BISCUIT', 'R. SMUDGE', 'N. SARDINE', 'B. SNOWDROP', 'H. MOCHA', 'V. SOCKS',
         'D. TOFFEE', 'P. PEPPER', 'L. JUNIPER', 'M. CLEMENTINE', 'G. DUSTY', 'F. CRUMPET', 'K. TORTELLINI', 'A. MOONPIE']
ROLES = ['COMMANDER', 'PILOT', 'ENGINEER', 'SCIENTIST', 'SURGEON', 'PILOT', 'COMMANDER', 'ENGINEER',
         'GEOLOGIST', 'PILOT', 'BOTANIST', 'ENGINEER', 'COMMANDER', 'NAVIGATOR', 'SCIENTIST', 'PILOT']


def kitten_head(cv, cx, cy, r, fur, seed=0, helmet=False):
    """A kitten's head with its fur pattern drawn inside the face; ears, eyes, nose, whiskers."""
    base, alt, pat, eyes = fur
    rng = np.random.default_rng(seed)
    inner = '#f0a8a0'
    for s in (-1, 1):
        ear = [(cx + s * r * .98, cy - r * .1), (cx + s * r * .82, cy - r * 1.3), (cx + s * r * .18, cy - r * .78)]
        cv.polygon(ear, alt if pat == 'point' else base)
        cv.polygon([(cx + s * r * .8, cy - r * .3), (cx + s * r * .74, cy - r * 1.05), (cx + s * r * .36, cy - r * .72)], inner)
        if pat == 'calico' and s == (1 if seed % 2 else -1):
            cv.polygon(ear, alt)
    cv.circle(cx, cy, r, base)
    for s in (-1, 1):                                                              # cheeks
        cv.circle(cx + s * r * .45, cy + r * .35, r * .55, base)
    tmp = draw.Canvas(cv.w, cv.h)
    if pat == 'tabby':
        for k in (-1, 0, 1):                                                       # the M on the forehead
            tmp.line([(cx + k * r * .22, cy - r * .85), (cx + k * r * .18, cy - r * .45)], r * .09, alt)
        for s in (-1, 1):
            for k in range(3):
                y = cy + r * (.05 + .2 * k)
                tmp.line([(cx + s * r * 1.2, y - r * .05), (cx + s * r * .78, y + r * .02)], r * .08, alt)
    elif pat == 'tux':
        tmp.polygon([(cx - r * .18, cy - r * .2), (cx + r * .18, cy - r * .2), (cx + r * .7, cy + r * 1.2), (cx - r * .7, cy + r * 1.2)], alt)
        tmp.circle(cx, cy + r * .5, r * .5, alt)
    elif pat == 'calico':
        for k in range(4):
            a = rng.uniform(0, math.tau)
            tmp.circle(cx + r * .8 * math.cos(a), cy + r * .7 * math.sin(a) - r * .3, r * rng.uniform(.35, .6), alt if k % 2 == 0 else '#2a2a2c')
        tmp.circle(cx, cy + r * .5, r * .45, '#f4f2ee')
    elif pat == 'point':
        tmp.circle(cx, cy + r * .4, r * .55, alt, opacity=.85)
    elif pat == 'spots':
        for k in range(9):
            tmp.circle(cx + rng.uniform(-.9, .9) * r, cy + rng.uniform(-.8, .3) * r, r * .1, alt)
    compose(cv, tmp, np.maximum(disc_mask(cv.w, cv.h, cx, cy, r, r), np.maximum(
        disc_mask(cv.w, cv.h, cx - r * .45, cy + r * .35, r * .55, r * .55), disc_mask(cv.w, cv.h, cx + r * .45, cy + r * .35, r * .55, r * .55))))
    cv.circle(cx, cy + r * .5, r * .32, '#f8f4ee', opacity=.35 if pat not in ('point', 'tux') else 0)     # muzzle
    for s, col in ((-1, eyes[0]), (1, eyes[1])):
        ex, ey = cx + s * r * .4, cy - r * .05
        cv.circle(ex, ey, r * .2, '#1a1a1a')
        cv.circle(ex, ey, r * .17, col)
        cv.rect(ex - r * .035, ey - r * .14, r * .07, r * .28, '#101010', r=r * .035)
        cv.circle(ex + r * .06, ey - r * .07, r * .045, '#ffffff')
        for k in (-1, 0, 1):
            cv.line([(cx + s * r * .32, cy + r * .5 + k * r * .06), (cx + s * r * 1.35, cy + r * .4 + k * r * .18)], max(1, r * .022), '#f8f8f8' if base in ('#1c1c1e', '#2a2a2c', '#3a3a40') else '#3a2a20', opacity=.8)
    cv.polygon([(cx - r * .11, cy + r * .3), (cx + r * .11, cy + r * .3), (cx, cy + r * .42)], '#e07a7a')
    cv.line([(cx, cy + r * .42), (cx, cy + r * .5)], max(1, r * .03), '#5a3a30')
    cv.line([(cx - r * .16, cy + r * .5), (cx - r * .08, cy + r * .57), (cx, cy + r * .5), (cx + r * .08, cy + r * .57), (cx + r * .16, cy + r * .5)], max(1, r * .03), '#5a3a30')
    if helmet:
        cv.circle(cx, cy + r * .1, r * 1.7, '#d8e8f8', opacity=.25)
        cv.circle(cx, cy + r * .1, r * 1.7, '#e8eef4', width=r * .1)
        cv.arc(cx, cy + r * .1, r * 1.45, 110, 160, '#ffffff', width=r * .08, opacity=.7)


def suit_body(cv, cx, top, w, h, col, patch=True):
    """Shoulders and chest of a launch suit seen from the front, neck ring, a corps patch and a flag."""
    cv.rect(cx - w / 2, top, w, h * 1.5, col, r=w * .28)
    for s in (-1, 1):
        cv.line([(cx + s * w * .32, top + h * .1), (cx + s * w * .22, top + h * 1.2)], w * .04, '#2a2a2a', opacity=.5)   # harness
        cv.circle(cx + s * w * .38, top + h * .35, w * .045, '#9aa0a6')                                                  # hose ports
    cv.rect(cx - w * .26, top - h * .08, w * .52, h * .16, '#9aa0a6', r=h * .06)                                         # neck ring
    if patch:
        cv.circle(cx - w * .22, top + h * .6, w * .1, NAVY)
        cv.circle(cx - w * .22, top + h * .6, w * .1, GOLD, width=w * .02)
        star(cv, cx - w * .22, top + h * .6, w * .05, CREAM)
        flag(cv, cx + w * .12, top + h * .48, w * .2)


def star(cv, x, y, r, col):
    pts = []
    for k in range(10):
        a = math.pi / 2 + k * math.pi / 5
        rr = r if k % 2 == 0 else r * .45
        pts.append((x + rr * math.cos(a), y - rr * math.sin(a)))
    cv.polygon(pts, col)


def paw(cv, x, y, s, col):
    cv.circle(x, y + s * .25, s * .42, col)
    for k, a in enumerate((-60, -20, 20, 60)):
        cv.circle(x + s * .5 * math.sin(math.radians(a)), y - s * .3 - s * .15 * (k in (1, 2)), s * .17, col)


def flag(cv, x, y, w):
    """The corps flag: navy, a gold paw, a white stripe."""
    h = w * .62
    cv.rect(x, y, w, h, NAVY)
    cv.rect(x, y + h * .72, w, h * .14, '#f4f4f4')
    paw(cv, x + w * .5, y + h * .38, h * .45, GOLD)


def portrait(cv, k):
    n = cv.w
    fur = FUR[k]
    cv.gradient(0, 0, n, n, ['#5a7aa8', '#7a5a8a', '#4a7a7a', '#8a6a4a'][k % 4], '#1a2438')
    flag(cv, n * .62, n * .1, n * .3)                                              # the corps flag behind
    suit_body(cv, n / 2, n * .72, n * .78, n * .22, SUITS[k % len(SUITS)])
    kitten_head(cv, n / 2, n * .46, n * .2, fur, seed=k)
    cv.rect(0, 0, n, n, '#6a4a2a', width=n * .07)                                  # frame
    cv.rect(n * .035, n * .035, n * .93, n * .93, GOLD, width=n * .012)
    cv.rect(n * .14, n * .82, n * .72, n * .13, '#d8c38a', r=4)                    # brass name plate
    cv.text(NAMES[k], n / 2, n * .9, n * .065, '#2a1a0a', font='bold', align='center', max_width=n * .66)
    cv.text(ROLES[k], n / 2, n * .935, n * .032, '#4a3a1a', align='center')


def group(cv, k):
    w, h = cv.w, cv.h
    bgs = [('#9cc4e4', '#e8d8b8'), ('#1a2440', '#3a5070'), ('#c8d8e0', '#8a9aa8'), ('#f0c890', '#a07050'),
           ('#7ab0d8', '#d8e8f0'), ('#203040', '#506070')]
    cv.gradient(0, 0, w, h, *bgs[k])
    if k in (0, 4):
        rocket(cv, w * .85, h * .45, h * .8)
    elif k in (1, 5):
        for j in range(30):
            cv.circle((j * 97 + k * 31) % w, (j * 53) % int(h * .6), 1.5, '#ffffff')
        cv.circle(w * .85, h * .3, h * .18, '#c8c8c0')
    else:
        capsule(cv, w * .84, h * .55, h * .5)
    n = 3 + k % 3
    for j in range(n):
        x = w * (.12 + .62 * (j + .5) / n)
        f = FUR[(k * 5 + j * 3) % 16]
        suit_body(cv, x, h * .555, h * .3, h * .14, SUITS[(k + j) % len(SUITS)], patch=False)
        kitten_head(cv, x, h * .44, h * .1, f, seed=k * 7 + j, helmet=(k == 2))
    cv.rect(0, h * .84, w, h * .16, '#f8f6f0')
    caps = ['CREW 1  WHISKER 1', 'CREW 3  POUNCE', 'CREW 4  NINE LIVES', 'CREW 5  YARNBALL', 'CREW 6  HIGH JUMP', 'CREW 7  MOONBEAM']
    cv.text(caps[k], w / 2, h * .95, h * .08, '#202a36', font='bold', align='center')
    cv.rect(0, 0, w, h, '#2a2a2a', width=6)


def rocket(cv, cx, cy, hh):
    w = hh * .2
    cv.polygon([(cx - w / 2, cy + hh * .45), (cx - w / 2, cy - hh * .2), (cx, cy - hh * .5), (cx + w / 2, cy - hh * .2), (cx + w / 2, cy + hh * .45)], '#eeeeea')
    for s in (-1, 1):
        cv.polygon([(cx + s * w / 2, cy + hh * .15), (cx + s * w * 1.1, cy + hh * .5), (cx + s * w / 2, cy + hh * .45)], '#c0392b')
    cv.circle(cx, cy - hh * .05, w * .22, BLUE)


def capsule(cv, cx, cy, hh):
    cv.polygon([(cx - hh * .5, cy + hh * .4), (cx + hh * .5, cy + hh * .4), (cx + hh * .2, cy - hh * .4), (cx - hh * .2, cy - hh * .4)], '#d8d8d2')
    cv.rect(cx - hh * .5, cy + hh * .4, hh, hh * .1, '#6a4a2a')
    cv.circle(cx, cy, hh * .1, '#2a3a50')


def schedule(cv):
    w, h = cv.w, cv.h
    cv.fill('#fbfaf6')
    cv.rect(0, 0, w, 36, NAVY)
    cv.text('TRAINING WEEK 23', 12, 26, 22, CREAM, font='bold')
    cv.text('ASTRONAUT HALL', w - 12, 26, 16, GOLD, font='bold', align='right')
    days = ['MON', 'TUE', 'WED', 'THU', 'FRI', 'SAT', 'SUN']
    acts = [('CENTRIFUGE', '#e8762a'), ('POOL', '#3a9ad8'), ('SIMULATOR', '#7a5ab8'), ('GYM', '#5aa040'), ('NAP', '#d8b040'),
            ('GIMBAL', '#c04040'), ('CLIMB', '#8a6a4a')]
    cw = (w - 60) / 7
    for i, d in enumerate(days):
        cv.text(d, 60 + cw * i + cw / 2, 56, 15, '#202a36', font='bold', align='center')
    for r_, t in enumerate(('08', '10', '13', '15', '17')):
        y = 66 + r_ * 36
        cv.text(t + ':00', 8, y + 24, 13, '#404a56', font='mono')
        for i in range(7):
            a = acts[(i * 3 + r_ * 2) % 7] if not (r_ == 2) else ('NAP', '#d8b040')
            if i >= 5 and r_ % 2:
                a = ('NAP', '#d8b040')
            cv.rect(62 + cw * i, y + 3, cw - 4, 30, a[1], r=4, opacity=.85)
            cv.text(a[0], 62 + cw * i + (cw - 4) / 2, y + 23, 10.5, '#ffffff', font='bold', align='center', max_width=cw - 10)


def planboard(cv):
    w, h = cv.w, cv.h
    cv.fill('#f6f8f8')
    cv.rect(0, 0, w, h, '#9aa0a6', width=10)
    cv.circle(130, 130, 80, '#2a5ab0', width=4)
    capsule(cv, 130, 140, 60)
    for k in range(3):
        cv.line([(220, 80 + k * 40), (300, 80 + k * 40)], 3, '#c03030')
        cv.polygon([(300, 72 + k * 40), (316, 80 + k * 40), (300, 88 + k * 40)], '#c03030')
    for k, s in enumerate(('DIVE 14', '1 HATCH OPEN', '2 ALL OUT', '3 NO SPLASHING')):
        cv.text(s, 330, 90 + k * 40, 22, '#1a3a8a' if k else '#c03030', font='bold' if k == 0 else 'sans')
    paw(cv, 60, 225, 22, '#2a5ab0')


def poster(cv, k):
    w, h = cv.w, cv.h
    bg, ink, l1, l2 = [('#2f62b0', '#f4f2ee', 'REST IS', 'TRAINING'), ('#e8762a', '#14284a', 'FLOAT LIKE', 'A FEATHER'),
                       ('#5aa040', '#f4f2ee', 'DRINK YOUR', 'WATER'), ('#14284a', '#d8b040', 'NINE LIVES', 'ONE CREW')][k]
    cv.fill(bg)
    cv.rect(10, 10, w - 20, h - 20, ink, width=6)
    if k == 0:
        cv.circle(w / 2, 240, 80, '#f0c070')
        kitten_head(cv, w / 2, 250, 50, FUR[0], seed=1)
        cv.text('z z z', w * .72, 150, 30, ink, font='bold')
    elif k == 1:
        kitten_head(cv, w / 2, 230, 50, FUR[2], seed=2, helmet=True)
        for j in range(5):
            cv.circle(60 + j * 35, 360 - j * 25, 8 + j * 2, '#ffffff', width=3)
    elif k == 2:
        cv.rect(w / 2 - 40, 160, 80, 150, '#f4f2ee', r=12)
        cv.rect(w / 2 - 34, 210, 68, 94, '#3a9ad8', r=8)
        kitten_head(cv, w / 2, 130, 34, FUR[5], seed=3)
    else:
        for j in range(9):
            a = math.tau * j / 9
            star(cv, w / 2 + 80 * math.cos(a), 250 + 80 * math.sin(a), 14, ink)
        capsule(cv, w / 2, 250, 70)
    cv.text(l1, w / 2, 410, 32, ink, font='bold', align='center', max_width=w - 40)
    cv.text(l2, w / 2, 452, 36, ink, font='bold', align='center', max_width=w - 40)
    cv.text('MEOW SPACE CENTER', w / 2, 486, 12, ink, align='center')


STATIONS = ['CENTRIFUGE', 'POOL', 'SIMULATOR', 'GIMBAL', 'CLIMB', 'SUIT UP']


def station(cv, k):
    n = cv.w
    cv.fill(NAVY)
    cv.circle(n / 2, n * .44, n * .36, '#f4f2ee')
    cv.circle(n / 2, n * .44, n * .36, GOLD, width=n * .04)
    cv.text(str(k + 1), n / 2, n * .6, n * .48, NAVY, font='bold', align='center')
    cv.text(STATIONS[k], n / 2, n * .93, n * .1, '#f4f2ee', font='bold', align='center', max_width=n * .9)


def hazard(cv):
    n = cv.w
    cv.fill('#f2c418')
    for k in range(-4, 8):
        x = k * n / 4
        cv.polygon([(x, 0), (x + n / 8, 0), (x + n / 8 + n, n), (x + n, n)], '#151515')


def blueband(cv):
    n = cv.w
    cv.fill('#f4f4f2')
    for y, hh, c in ((.18, .3, BLUE), (.55, .08, BLUE), (.7, .04, ORANGE)):
        cv.rect(0, n * y, n, n * hh, c)


def mural(cv, k):
    w, h = cv.w, cv.h
    if k == 0:
        cv.fill(NAVY)
        for j in range(6):
            x = w * .58 + j * 34
            cv.polygon([(x, h), (x + 18, h), (x + 18 + h * .6, 0), (x + h * .6, 0)], ORANGE if j % 2 == 0 else BLUE)
        cv.text('TRAINING', 30, h * .62, h * .48, '#f4f2ee', font='bold', max_width=w * .55)
        cv.text('ASTRONAUT HALL   MEOW SPACE CENTER', 34, h * .85, h * .085, GOLD, font='bold')
        suit_body(cv, w * .9, h * .62, h * .5, h * .2, '#f0f0ec')
        kitten_head(cv, w * .9, h * .4, h * .13, FUR[3], seed=4, helmet=True)
    else:
        cv.fill('#f4f0e6')
        cv.rect(0, 0, w, h * .12, NAVY)
        cv.rect(0, h * .88, w, h * .12, NAVY)
        cv.rect(0, h * .12, w, h * .03, GOLD)
        for j in range(8):
            x = w * (.07 + .124 * j)
            cv.circle(x, h * .45, h * .2, ['#3a6ab0', '#8a8a8a', '#c0392b', '#2e8b57', '#e07a20', '#6aa84f', '#d8b040', '#5b3a8a'][j])
            cv.circle(x, h * .45, h * .2, CREAM, width=4)
            kitten_head(cv, x, h * .47, h * .08, FUR[(j * 5) % 16], seed=j)
            cv.text(f'Y{j + 1}', x, h * .8, h * .09, NAVY, font='bold', align='center')
        cv.text('THE ASTRONAUT CORPS', w / 2, h * .09, h * .07, CREAM, font='bold', align='center')


def clock(cv):
    w, h = cv.w, cv.h
    cv.fill('#0a0a0c')
    cv.rect(6, 6, w - 12, h - 12, '#2a2a2e', width=6, r=8)
    cv.text('MET', 30, 60, 30, '#c8c8c8', font='bold')
    cv.text('002:14:37:09', w / 2 + 20, 120, 66, '#ff4a2a', font='mono', align='center')
    cv.text('T-', 30, 200, 30, '#c8c8c8', font='bold')
    cv.text('00:09:12', w / 2 + 20, 215, 60, '#ffb020', font='mono', align='center')


def caustics(cv, wrap=None):
    n, m = cv.w, cv.h
    ys, xs = np.mgrid[0:m, 0:n].astype(np.float32)
    u, v = xs / n * 6, ys / m * 3
    c = sum(np.abs(np.sin(u * f1 + v * f2 + ph)) for f1, f2, ph in ((3.1, 1.3, 0), (-1.7, 2.9, 1.3), (2.3, -2.1, 2.1)))
    c = np.clip(1.2 - c / 1.4, 0, 1) ** 2
    base = C.hexc('#8cd0e4') * (.85 + .15 * c[..., None]) + c[..., None] * .35
    grid = ((xs % (n / 12)) < 2.5) | ((ys % (m / 6)) < 2.5)
    base = np.where(grid[..., None], base * .85, base)
    cv.img[..., :3] = np.clip(base, 0, 1)
    cv.img[..., 3] = 1


def window(cv):
    n, m = cv.w, cv.h
    cv.gradient(0, 0, n, m, '#7ad0e8', '#2a7aa8')
    for k in range(5):
        x = 60 + k * 100
        cv.polygon([(x, 0), (x + 40, 0), (x + 120, m), (x + 60, m)], '#ffffff', opacity=.12)
    for k in range(14):
        cv.circle((k * 137) % n, (k * 71) % m, 3 + k % 4, '#ffffff', width=1.5, opacity=.6)
    cv.rect(0, m * .82, n, m * .18, '#d8e8ec', opacity=.6)


def diveboard(cv):
    w, h = cv.w, cv.h
    cv.fill('#1e3a2a')
    cv.rect(0, 0, w, h, '#6a4a2a', width=10)
    cv.text('DIVE LOG', 20, 40, 26, '#f4f2ee', font='bold')
    for k in range(5):
        y = 70 + k * 34
        cv.text(NAMES[k * 3], 20, y + 20, 18, '#e8e8e0', font='mono')
        cv.text(f'{2 + k % 3}h {10 + 7 * k:02d}m', w - 20, y + 20, 18, '#f2c418', font='mono', align='right')
        cv.line([(20, y + 28), (w - 20, y + 28)], 1, '#f4f2ee', opacity=.3)


def main():
    img = np.zeros((S, S, 4), np.float32)
    glow = np.zeros((S, S), np.float32)
    jobs = [(f'Portrait{k + 1:02d}', lambda cv, k=k: portrait(cv, k)) for k in range(16)]
    jobs += [(f'CrewGroup{k + 1}', lambda cv, k=k: group(cv, k)) for k in range(6)]
    jobs += [('TrainingSchedule', schedule), ('PlanBoard', planboard)]
    jobs += [(n, lambda cv, k=k: poster(cv, k)) for k, n in enumerate(('PosterNap', 'PosterFloat', 'PosterHydrate', 'PosterTogether'))]
    jobs += [(f'Station{k + 1}', lambda cv, k=k: station(cv, k)) for k in range(6)]
    jobs += [('HazardBand', hazard), ('BlueBand', blueband), ('MuralTraining', lambda cv: mural(cv, 0)), ('MuralCorps', lambda cv: mural(cv, 1)),
             ('MissionClock', clock), ('PoolCaustics', caustics), ('WaterWindow', window), ('DiveBoard', diveboard)]
    for name, fn in jobs:
        cell = materials.CELLS['CrewArt'][name]
        u0, v0, u1, v1 = cell.rect
        x0, y0 = int(round(u0 * S)), int(round((1 - v1) * S))
        w, h = int(round((u1 - u0) * S)), int(round((v1 - v0) * S))
        cv = draw.Canvas(w, h, '#f4efe4')
        fn(cv)
        img[y0:y0 + h, x0:x0 + w] = cv.img
        if cell.glow:
            glow[y0:y0 + h, x0:x0 + w] = 1
        print('DREW', name, flush=True)
    col = img[..., :3]
    flat = np.zeros((S, S, 3), np.float32)
    flat[...] = (.5, .5, 1.0)
    C.install('CrewArt', dict(Diffuse=col, Normal=flat, ORM=C.orm(np.ones((S, S), np.float32), np.full((S, S), .55, np.float32), 0.0),
                              Emissive=np.concatenate([col * glow[..., None], np.ones((S, S, 1), np.float32)], -1)))


def water():
    """CrewWater: teal, see-through, calm ripples that tile (whole waves across the texture)."""
    n = materials.TABLE['CrewWater'][1]
    ys, xs = np.mgrid[0:n, 0:n].astype(np.float32) / n * math.tau
    hgt = np.zeros((n, n), np.float32)
    rng = np.random.default_rng(5)
    for k in range(14):
        fx, fy = int(rng.integers(-9, 10)), int(rng.integers(-9, 10))
        if fx == 0 and fy == 0:
            continue
        hgt += np.sin(fx * xs + fy * ys + rng.uniform(0, math.tau)).astype(np.float32) / math.hypot(fx, fy)
    hgt *= .0025
    normal = C.normal_from_height(hgt, materials.TABLE['CrewWater'][2] / n, wrap=True)
    shade = (hgt - hgt.min()) / (np.ptp(hgt) + 1e-6)
    # deep enough to read as water and not as tinted glass: a teal that darkens in the troughs, more opaque there
    col = C.hexc('#1e7fa4') * (.8 + .35 * shade[..., None])
    alpha = .66 + .1 * (1 - shade)
    C.install('CrewWater', dict(Diffuse=col.astype(np.float32), Normal=normal, ORM=C.orm(np.ones((n, n), np.float32), np.full((n, n), .04, np.float32), 0.0),
                                Alpha=alpha.astype(np.float32)))


main()
water()
