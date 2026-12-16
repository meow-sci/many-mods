"""Draws the site plan from layout.json, to compare with Alex's mockup: python art/complex/plan.py [out.svg]"""
import json, math, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
L = json.loads((HERE.parents[1] / 'complex/game/Content/layout.json').read_text(encoding='utf-8'))
S, X0, Y1 = 3.6, -480, 150                       # pixels per metre, left and top edge
W, H = int((190 - X0) * S), int((Y1 + 500) * S)


class Svg:
    def __init__(self): self.out = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}"><rect width="{W}" height="{H}" fill="#1c2417"/>']
    def add(self, tag, fill=None, outline=None, width=1, body='', **kw):
        at = ' '.join(f'{k.replace("_", "-")}="{v}"' for k, v in kw.items())
        self.out.append(f'<{tag} {at} fill="{fill or "none"}" stroke="{outline or "none"}" stroke-width="{width}">{body}</{tag}>')
    def ellipse(self, b, fill=None, outline=None, width=1):
        self.add('ellipse', fill, outline, width, cx=(b[0] + b[2]) / 2, cy=(b[1] + b[3]) / 2, rx=(b[2] - b[0]) / 2, ry=(b[3] - b[1]) / 2)
    def polygon(self, pts, fill=None, outline=None): self.add('polygon', fill, outline, points=' '.join(f'{x:.1f},{y:.1f}' for x, y in pts))
    def rectangle(self, b, fill=None, outline=None, width=1):
        self.polygon([(b[0], b[1]), (b[2], b[1]), (b[2], b[3]), (b[0], b[3])], fill, outline)
    def line(self, pts, fill=None, width=1, joint=None):
        self.add('polyline', None, fill, width, points=' '.join(f'{x:.1f},{y:.1f}' for x, y in pts), stroke_linejoin='round')
    def text(self, p, body, fill='white', font_size=20): self.add('text', fill, None, 0, body, x=p[0], y=p[1], font_size=font_size, font_family='sans-serif')


d = Svg()


def px(p): return ((p[0] - X0) * S, (Y1 - p[1]) * S)


def disc(c, r, fill, line='#ffffff'):
    x, y = px(c); d.ellipse((x - r * S, y - r * S, x + r * S, y + r * S), fill=fill, outline=line, width=2)


def polar(c, r, a): return (c[0] + r * math.cos(math.radians(a)), c[1] + r * math.sin(math.radians(a)))


def spline(pts, closed, n=14):
    out, k = [], len(pts)
    get = (lambda i: pts[i % k]) if closed else (lambda i: pts[max(0, min(k - 1, i))])
    for i in range(k if closed else k - 1):
        a, b, c, e = get(i - 1), get(i), get(i + 1), get(i + 2)
        for j in range(n):
            t = j / n
            out.append(tuple(.5 * (2 * b[q] + (c[q] - a[q]) * t + (2 * a[q] - 5 * b[q] + 4 * c[q] - e[q]) * t * t
                                   + (3 * b[q] - a[q] - 3 * c[q] + e[q]) * t ** 3) for q in (0, 1)))
    out.append(tuple(pts[0] if closed else pts[-1]))
    return out


def rail():
    """Centre line: straight out of the VAB along its axis, one arc, straight east to the pad. [(x, y, heading)]"""
    r = L['rail']; a = math.radians(r['axis']); (vx, vy), py, T = r['vab'], r['pad'][1], r['tangent']
    cx = vx + (py - vy) / math.tan(a)                              # where the two straights meet
    R = T / math.tan(a / 2); run = math.dist((vx, vy), (cx, py))
    out = [(vx + math.cos(a) * s, vy + math.sin(a) * s, a) for s in (-r['behindVab'], run - T)]
    x1, y1 = cx - T * math.cos(a), py - T * math.sin(a)
    for i in range(1, 25):
        h = a * (1 - i / 24)
        out.append((x1 + R * (math.sin(a) - math.sin(h)), y1 + R * (math.cos(h) - math.cos(a)), h))
    return out + [(r['endX'], py, 0.)]


P = L['paths']
d.polygon([px(p) for p in L['plaza']], fill='#8a8f86')
G = L['proving']; E = L['engineTest']
for area, fill, name in ((G, '#3a3320', 'rover proving grounds'), (E, '#33352f', 'engine testing site')):
    (cx, cy), (a, b) = area['centre'], area['semi']
    d.polygon([px((cx + a * math.cos(t / 30 * math.pi), cy + b * math.sin(t / 30 * math.pi))) for t in range(60)], fill=fill, outline='#ffffff')
    d.text(px((cx - 40, cy - b + 12)), name)
for pts, closed in [(G['main'], True), (G['link'], False), (G['inner'], False), (G['outer'], False)]:
    d.line([px(q) for q in spline(pts, closed)], fill='#d08af0', width=int(G['trackWidth'] * S), joint='curve')
for pts, closed in [(P['loop'], True)] + [(s, False) for s in P['spurs']] + [(P['hall'], False)]:
    d.line([px(p) for p in spline(pts, closed)], fill='#6fae55', width=int(P['width'] * S), joint='curve')
pad = L['pad']
disc((0, 0), pad['bermRadius'], '#39482f'); disc((0, 0), pad['radius'], '#777777')
d.line([px((pad['ramp']['x'], pad['ramp'][k])) for k in ('from', 'to')], fill='#999999', width=int(pad['ramp']['width'] * S))
d.rectangle((*px((pad['bay']['west'], 11.3)), *px((pad['bay']['east'], -11.3))), fill='#3b2b4b', outline='#b44ae0', width=3)
d.rectangle((*px((pad['bay']['east'], 5.2)), *px((pad['trench']['east'], -5.2))), fill='#5a2a1a')
disc(pad['serviceTower']['centre'], 5, '#c05030'); disc(pad['deluge']['centre'], 6, '#4080c0')
for a in pad['lightning']['azimuths']: disc(polar((0, 0), pad['lightning']['radius'], a), 2, '#ffffff')
for x, y, r in pad['tanks']: disc((x, y), r, '#dddddd')
disc(L['dish']['centre'], 32, '#b0b0b060'); disc(L['dish']['centre'], L['dish']['towerRadius'], '#9b7255')
v = L['vab']
disc(v['centre'], v['bulgeRadius'], '#9fc4d860'); disc(v['centre'], v['baseRadius'], '#9fc4d850')
for dome in L['domes'].values():
    base = math.sqrt(dome['radius'] ** 2 - (dome['sphereZ'] - L['floorZ']) ** 2)
    disc(dome['centre'], base, '#9fc4d870')
    for i in range(L['steps']['count']):
        r = base + .6 + i * L['steps']['tread']
        d.line([px(polar(dome['centre'], r, dome['axis'] + a)) for a in range(dome['steps'][0], dome['steps'][1] + 1)], fill='#ff5050', width=3)
    d.text(px((dome['centre'][0] - 18, dome['centre'][1])), dome['title'], fill='white', font_size=22)
d.text(px((v['centre'][0] - 10, v['centre'][1] + 22)), 'VAB', fill='white', font_size=22)
A, ax = L['domes']['admin'], L['domes']['admin']['axis']
st, ga = L['admin']['stair'], L['admin']['gallery']
d.line([px(polar(A['centre'], st['radius'], ax + a)) for a in range(st['azimuth'][1], st['azimuth'][0])], fill='#ffc040', width=12)
d.line([px(polar(A['centre'], 38.7, ax + a)) for a in range(*ga['azimuth'])], fill='#40c0ff', width=14)
d.line([px(A['centre']), px((0, 0))], fill='#ffffff30', width=2)
half = L['rail']['trackSpacing'] / 2
for o in (-half, half):
    d.line([px((x - math.sin(h) * o, y + math.cos(h) * o)) for x, y, h in rail()], fill='#4aa0ff', width=4)
for c, turn in ((L['rail']['vab'], math.radians(L['rail']['axis'])), (L['rail']['pad'], 0)):
    d.polygon([px((c[0] + x * math.cos(turn) - y * math.sin(turn), c[1] + x * math.sin(turn) + y * math.cos(turn)))
               for x, y in ((-12, -11), (12, -11), (12, 11), (-12, 11))], outline='#ffffff')
bw, bl = L['parking']['bay']
for row in L['parking']['rows']:
    a, h = math.radians(row['along']), math.radians(row['heading'])
    for i in range(row['bays']):
        o = (row['from'][0] + math.cos(a) * bw * i, row['from'][1] + math.sin(a) * bw * i)
        q = [o, (o[0] + math.cos(a) * bw, o[1] + math.sin(a) * bw)]
        q += [(q[1][0] + math.cos(h) * bl, q[1][1] + math.sin(h) * bl), (o[0] + math.cos(h) * bl, o[1] + math.sin(h) * bl)]
        d.polygon([px(p) for p in q], fill='#e060e0' if i < row['carts'] else None, outline='#ffffff')
Path(sys.argv[1] if len(sys.argv) > 1 else HERE / 'site-plan.svg').write_text('\n'.join(d.out + ['</svg>']), encoding='utf-8')
