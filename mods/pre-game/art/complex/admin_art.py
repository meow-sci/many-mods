"""Draws module admin's own atlas AdminArt (materials.py, _ADMIN_ART): eight mission patches of invented missions, four
exhibition panels on the story of the Meow Space Center, a wall calendar, desk name plates, the information kiosk's
screen and an office poster. Procedural (surfaces/draw.py, Blender's free fonts), no photograph pixels.

    blender --background --factory-startup --python admin_art.py"""
import math
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE / 'surfaces'))
import common as C  # noqa: E402
import draw  # noqa: E402


class _Shared:
    """star, kitten and rocket from surfaces/atlases.py, taken from its source (importing it would redraw the shared
    atlases: it runs on import)."""

    def __init__(self):
        import ast
        src = (HERE / 'surfaces' / 'atlases.py').read_text(encoding='utf-8')
        tree = ast.parse(src)
        keep = [n for n in tree.body if isinstance(n, ast.FunctionDef) and n.name in ('star', 'kitten', 'rocket')]
        ns = {'math': math, 'np': np}
        exec(compile(ast.Module(body=keep, type_ignores=[]), 'atlases.py', 'exec'), ns)
        self.star, self.kitten, self.rocket = ns['star'], ns['kitten'], ns['rocket']


AT = _Shared()
from common import materials  # noqa: E402

S = 2048
N = 512
NAVY, GOLD, CREAM = '#14284a', '#d8b040', '#f2e6c0'


def patch(cv, name, rim, field, sub, draw_fn, top='', bottom=''):
    c, r = N / 2, N / 2 - 10
    cv.circle(c, c, r, rim)
    cv.circle(c, c, r * .97, '#101010', width=r * .02)
    cv.circle(c, c, r * .8, field)
    cv.circle(c, c, r * .8, CREAM, width=r * .02)
    cv.text_arc(name, c, c, r * .86, 90, r * .13, CREAM, font='bold', spacing=.08)
    if sub:
        cv.text_arc(sub, c, c, r * .86 - r * .1, 270, r * .09, CREAM, font='sans', spacing=.05, inside=True)
    draw_fn(cv, c, c, r * .78)


def planet(cv, x, y, r, col, ring=None, stripes=None):
    cv.circle(x, y, r, col)
    if stripes:
        for k in range(-2, 3):
            cv.rect(x - r, y + k * r * .3 - r * .06, 2 * r, r * .12, stripes, opacity=.7)
    if ring:
        pts = [(x + r * 1.7 * math.cos(a), y + r * .45 * math.sin(a)) for a in np.linspace(0, math.tau, 80)]
        cv.line(pts, r * .1, ring, closed=True)


def paw(cv, x, y, s, col):
    cv.circle(x, y + s * .25, s * .42, col)
    for dx, dy in ((-.48, -.2), (-.18, -.55), (.18, -.55), (.48, -.2)):
        cv.circle(x + dx * s, y + dy * s, s * .17, col)


def stars(cv, cx, cy, r, n, seed, col='#ffffff'):
    rng = np.random.default_rng(seed)
    for _ in range(n):
        a, d = rng.uniform(0, math.tau), rng.uniform(.3, .9) * r
        AT.star(cv, cx + d * math.cos(a), cy + d * math.sin(a), rng.uniform(.02, .045) * r, col)


def p_whisker(cv, x, y, r):
    stars(cv, x, y, r, 9, 1)
    planet(cv, x + r * .2, y + r * .25, r * .32, '#5c9bd6', ring='#e8c060')
    AT.kitten(cv, x - r * .25, y - r * .15, r * .3, '#e0a050')


def p_pounce(cv, x, y, r):
    stars(cv, x, y, r, 7, 2)
    cv.circle(x, y + r * .25, r * .5, '#9a9a96')
    for dx, dy, rr in ((-.2, .1, .08), (.15, .35, .06), (.25, .05, .05)):
        cv.circle(x + dx * r, y + dy * r, rr * r, '#7c7c78')
    paw(cv, x, y + r * .2, r * .28, '#2a2a2a')
    planet(cv, x - r * .45, y - r * .45, r * .12, '#5c9bd6')


def p_ninelives(cv, x, y, r):
    for k in range(9):
        a = math.pi / 2 + k * math.tau / 9
        AT.star(cv, x + r * .62 * math.cos(a), y - r * .62 * math.sin(a), r * .08, '#ffd84a')
    cv.polygon([(x - r * .25, y + r * .25), (x + r * .25, y + r * .25), (x + r * .12, y - r * .25), (x - r * .12, y - r * .25)], '#d8d8d2')
    cv.rect(x - r * .07, y - r * .1, r * .14, r * .1, '#203040')
    for dx in (-.35, .35):
        cv.line([(x + dx * r * .3, y - r * .25), (x + dx * r, y - r * .5)], r * .015, '#e8e8e8')
    cv.circle(x, y - r * .55, r * .1, '#e04a3a')


def p_yarn(cv, x, y, r):
    stars(cv, x, y, r, 6, 4)
    cv.circle(x, y, r * .35, '#c0392b')
    for k in range(5):
        a = k * math.pi / 5
        pts = [(x + r * .33 * math.cos(t) * math.cos(a) - r * .12 * math.sin(t) * math.sin(a),
                y + r * .33 * math.cos(t) * math.sin(a) + r * .12 * math.sin(t) * math.cos(a)) for t in np.linspace(0, math.tau, 40)]
        cv.line(pts, r * .02, '#7e1f16', closed=True)
    cv.line([(x + r * .3, y + r * .2), (x + r * .55, y + r * .45), (x + r * .3, y + r * .6)], r * .02, '#c0392b')
    for k in range(3):
        cv.arc(x, y, r * (.5 + k * .12), 20, 70, '#8fc8ff', width=r * .025)


def p_tabby(cv, x, y, r):
    stars(cv, x, y, r, 8, 5)
    planet(cv, x, y + r * .05, r * .42, '#e0a050', stripes='#a8612a')
    cv.circle(x, y + r * .05, r * .42, '#ffffff', width=r * .02, opacity=.5)
    cv.rect(x + r * .45, y - r * .5, r * .2, r * .12, '#d8d8d2')
    cv.rect(x + r * .3, y - r * .48, r * .5, r * .08, '#3a6ab0')


def p_catnip(cv, x, y, r):
    stars(cv, x, y, r, 7, 6)
    planet(cv, x, y + r * .15, r * .4, '#b5523a')
    pts = [(x, y - r * .05)]
    for t in np.linspace(0, 1, 12):
        pts.append((x + r * .28 * math.sin(math.pi * t), y - r * .05 - r * .6 * t))
    for t in np.linspace(1, 0, 12):
        pts.append((x - r * .28 * math.sin(math.pi * t), y - r * .05 - r * .6 * t))
    cv.polygon(pts, '#4caf50')
    cv.line([(x, y), (x, y - r * .6)], r * .02, '#1f5e23')


def p_highjump(cv, x, y, r):
    stars(cv, x, y, r, 10, 7)
    cv.circle(x - r * .1, y + r * .35, r * .45, '#e8e0c0')
    cv.circle(x + r * .05, y + r * .25, r * .42, '#1d3a66')
    AT.rocket(cv, x + r * .1, y - r * .05, r * .9)


def p_moonbeam(cv, x, y, r):
    stars(cv, x, y, r, 14, 8, '#ffe9a0')
    cv.circle(x, y, r * .55, '#f2e6a0')
    cv.circle(x + r * .22, y - r * .1, r * .5, '#0d1830')
    # a sitting cat on the crescent
    cx, cy = x - r * .32, y - r * .05
    cv.circle(cx, cy, r * .12, '#0a0a0a')
    cv.polygon([(cx - r * .11, cy - r * .03), (cx - r * .09, cy - r * .2), (cx - r * .02, cy - r * .1)], '#0a0a0a')
    cv.polygon([(cx + r * .11, cy - r * .03), (cx + r * .09, cy - r * .2), (cx + r * .02, cy - r * .1)], '#0a0a0a')
    cv.polygon([(cx - r * .14, cy + r * .08), (cx + r * .14, cy + r * .08), (cx + r * .2, cy + r * .42), (cx - r * .2, cy + r * .42)], '#0a0a0a')
    cv.line([(cx + r * .18, cy + r * .4), (cx + r * .32, cy + r * .3), (cx + r * .3, cy + r * .12)], r * .04, '#0a0a0a')


PATCHES = [
    ('PatchWhiskerOne', 'WHISKER 1', 'FIRST ORBIT', '#3a6ab0', '#0d1830', p_whisker),
    ('PatchPounce', 'POUNCE', 'FIRST LANDING', '#8a8a8a', '#10161e', p_pounce),
    ('PatchNineLives', 'NINE LIVES', 'CREW RESCUE', '#c0392b', '#1d2a44', p_ninelives),
    ('PatchYarnball', 'YARNBALL', 'RELAY NETWORK', '#2e8b57', '#0b1e1a', p_yarn),
    ('PatchTabby', 'TABBY', 'WEATHER WATCH', '#e07a20', '#0d1830', p_tabby),
    ('PatchCatnip', 'CATNIP', 'GREEN PROBE', '#6aa84f', '#1a0f0c', p_catnip),
    ('PatchHighJump', 'HIGH JUMP', 'HEAVY LIFT', '#d8b040', '#101828', p_highjump),
    ('PatchMoonbeam', 'MOONBEAM', 'THE LONG NIGHT', '#5b3a8a', '#0d1830', p_moonbeam),
]


def panel(cv, title, year, lines, art):
    cv.fill('#f4efe4')
    cv.rect(0, 0, N, 70, NAVY)
    cv.text(year, 20, 52, 40, GOLD, font='bold')
    cv.text(title, N - 20, 50, 28, CREAM, font='bold', align='right')
    cv.rect(24, 90, N - 48, 230, '#d9e2ea')
    art(cv)
    cv.rect(0, 70, N, 20, '#f4efe4')                        # the picture's art stays in its frame
    cv.rect(0, 320, N, N - 338, '#f4efe4')
    cv.rect(0, 90, 24, 230, '#f4efe4')
    cv.rect(N - 24, 90, 24, 230, '#f4efe4')
    for k, s in enumerate(lines):
        cv.text(s, 26, 360 + k * 30, 21, '#202a36')
    cv.rect(0, N - 18, N, 18, GOLD)


def art1(cv):
    cv.gradient(24, 90, N - 48, 230, '#9cc4e4', '#e8d8b8')
    cv.rect(24, 280, N - 48, 40, '#8a7a60')
    AT.rocket(cv, 256, 210, 160)
    for k in range(6):
        cv.circle(150 + k * 45, 300 - (k % 2) * 6, 26, '#ffffff', opacity=.8)


def art2(cv):
    cv.gradient(24, 90, N - 48, 230, '#bcd4e8', '#eef2f4')
    for k, (x, r) in enumerate(((140, 80), (300, 110), (420, 60))):
        cv.circle(x, 320, r, '#ffffff')
        cv.circle(x, 320, r, '#8aa0b4', width=3)
        for j in range(1, 4):
            cv.arc(x, 320, r * j / 4, 0, 180, '#8aa0b4', width=2)
    cv.rect(24, 300, N - 48, 20, '#6a8a4a')
    cv.line([(330, 110), (330, 250), (400, 250)], 5, '#d8b040')


def art3(cv):
    cv.gradient(24, 90, N - 48, 230, '#f0d8b0', '#c8a070')
    for k, col in enumerate(('#e0a050', '#7a7a7a', '#f2f2f2', '#3a3a3a')):
        AT.kitten(cv, 100 + k * 105, 230, 42, col, helmet=True)
        cv.rect(62 + k * 105, 268, 76, 52, '#3a6ab0')


def art4(cv):
    cv.rect(24, 90, N - 48, 230, '#0d1830')
    stars(cv, 256, 205, 200, 18, 11)
    for k in range(4):
        x = 90 + k * 110
        cv.circle(x, 205, 44, ['#3a6ab0', '#8a8a8a', '#c0392b', '#2e8b57'][k])
        cv.circle(x, 205, 34, '#1d2a44')
        AT.star(cv, x, 205, 18, CREAM)


STORY = [
    ('StoryPanel1', 'THE FIRST LAUNCH', 'Y1', ['A field, a pad of concrete and', 'a borrowed tower. Whisker 1 flew', 'three orbits and came home.', 'The crowd stayed until dark.'], art1),
    ('StoryPanel2', 'BUILDING THE DOMES', 'Y4', ['Glass bubbles on steel lattice:', 'warm in winter, lit by day.', 'The VAB was built first, then', 'Mission Control on its arches.'], art2),
    ('StoryPanel3', 'THE CREWS', 'Y6', ['Every kitten trains for a year:', 'the centrifuge, the pool, the', 'simulator, and a lot of naps.', 'Nine Lives brought four home.'], art3),
    ('StoryPanel4', 'THE MISSIONS', 'NOW', ['From the first orbit to the long', 'night on the moon, every patch', 'on these walls is a mission', 'flown from this room.'], art4),
]


def calendar(cv):
    cv.fill('#fbfaf6')
    cv.rect(0, 0, N, 250, '#8fb7d8')
    AT.kitten(cv, 256, 150, 90, '#e0a050')
    cv.rect(0, 210, N, 40, '#3a6ab0')
    cv.text('FELINUARY', 256, 240, 30, '#ffffff', font='bold', align='center')
    for i in range(5):
        for j in range(7):
            x, y = 20 + j * 68, 265 + i * 46
            cv.rect(x, y, 64, 42, '#e8e4da' if (i * 7 + j) % 9 else '#f2c418')
            cv.text(str(i * 7 + j + 1) if i * 7 + j < 31 else '', x + 6, y + 22, 16, '#303030')


def plates(cv):
    cv.fill('#202020')
    for k, (nm, role) in enumerate((('M. WHISKERS', 'FLIGHT DIRECTOR'), ('T. PAWSON', 'GUIDANCE'), ('O. MITTENS', 'TRAJECTORY'), ('S. TABITHA', 'SURGEON'))):
        y = k * 128
        cv.rect(8, y + 10, N - 16, 108, '#2b2b2b', r=6)
        cv.rect(8, y + 10, N - 16, 108, GOLD, r=6, width=3)
        cv.text(nm, 256, y + 62, 40, '#f2f2f2', font='bold', align='center')
        cv.text(role, 256, y + 100, 24, GOLD, align='center')


def kiosk(cv):
    cv.fill('#0b1a2a')
    cv.rect(0, 0, N, 60, '#14284a')
    cv.text('WELCOME  -  WHERE TO?', 256, 42, 28, '#e8f4ff', font='bold', align='center')
    spots = (('MISSION CONTROL', 256, 230, '#5fd3ff'), ('VAB', 400, 150, '#f2c418'), ('SCIENCE', 400, 330, '#7be07b'),
             ('ASTRONAUT HALL', 110, 300, '#ff9a6a'), ('LAUNCH PAD', 430, 250, '#ff6a6a'))
    for name, x, y, col in spots:
        cv.circle(x, y, 54 if name == 'MISSION CONTROL' else 36, col, opacity=.25)
        cv.circle(x, y, 54 if name == 'MISSION CONTROL' else 36, col, width=3)
        cv.text(name, x, y + 70, 18, '#e8f4ff', align='center')
    cv.circle(256, 230, 8, '#ff3030')
    cv.text('YOU ARE HERE', 256, 200, 16, '#ff8080', align='center')
    cv.rect(0, N - 60, N, 60, '#14284a')
    cv.text('T-00:09:12   GO FOR LAUNCH', 256, N - 22, 24, '#7be07b', font='mono', align='center')


def poster(cv):
    cv.fill('#f2c418')
    cv.rect(16, 16, N - 32, N - 32, '#151515', width=10)
    AT.kitten(cv, 256, 210, 120, '#e0a050')
    cv.text('KEEP YOUR', 256, 390, 48, '#151515', font='bold', align='center')
    cv.text('WHISKERS CLEAR', 256, 450, 48, '#151515', font='bold', align='center')


def main():
    img = np.zeros((S, S, 4), np.float32)
    glow = np.zeros((S, S), np.float32)
    jobs = []
    for name, title, sub, rim, field, fn in PATCHES:
        jobs.append((name, lambda cv, a=(title, rim, field, sub, fn): patch(cv, a[0], a[1], a[2], a[3], a[4])))
    for name, title, year, lines, art in STORY:
        jobs.append((name, lambda cv, a=(title, year, lines, art): panel(cv, *a)))
    jobs += [('WallCalendar', calendar), ('NamePlates', plates), ('KioskScreen', kiosk), ('SafetyPoster', poster)]
    for name, fn in jobs:
        cell = materials.CELLS['AdminArt'][name]
        u0, v0, u1, v1 = cell.rect
        x0, y0 = int(round(u0 * S)), int(round((1 - v1) * S))
        cv = draw.Canvas(N, N, '#1d2a44' if name.startswith('Patch') else '#f4efe4')
        fn(cv)
        img[y0:y0 + N, x0:x0 + N] = cv.img
        if cell.glow:
            glow[y0:y0 + N, x0:x0 + N] = 1
        print('DREW', name, flush=True)
    col = img[..., :3]
    rough = np.full((S, S), .55, np.float32)
    flat = np.zeros((S, S, 3), np.float32)
    flat[...] = (.5, .5, 1.0)
    C.install('AdminArt', dict(Diffuse=col, Normal=flat, ORM=C.orm(np.ones((S, S), np.float32), rough, 0.0),
                               Emissive=np.concatenate([col * glow[..., None], np.ones((S, S, 1), np.float32)], -1)))


def carpet():
    """AdminCarpet: the shared CarpetTile in Mission Control's navy (its texture recoloured by luminance; a little blue
    heather in the light yarn), so the control room reads as carpet and not as wood from across the atrium."""
    src = {k: C.read_png(C.TEXTURES / f'Complex_CarpetTile_{k}.png') for k in ('Diffuse', 'Normal', 'ORM')}
    d = src['Diffuse'][..., :3]
    lum = d @ np.array([.2126, .7152, .0722], np.float32)
    lum = lum / max(float(lum.mean()), 1e-3)
    navy, light = C.hexc('#26324a'), C.hexc('#4a6488')
    hi = np.clip((lum - 1.0) * 2.5, 0, 1)[..., None]
    col = (navy * (1 - hi) + light * hi) * np.clip(lum, .4, 1.6)[..., None]
    C.install('AdminCarpet', dict(Diffuse=np.clip(col, 0, 1), Normal=src['Normal'][..., :3], ORM=src['ORM'][..., :3]))


main()
carpet()
