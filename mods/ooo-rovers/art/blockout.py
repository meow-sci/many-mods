"""Block-out of every rover part: simple closed shapes with the true size, pivots and axes of dims.json, so the game
integration can start before the finished models land under the same names.

Writes out/blockout.blend: one collection per part, one object per sub-part (<Name>_<Sub>, origin at its pivot) and its
picking mesh (<Name>_<Sub>_VM). Hulls are made by export.py from dims.json.

    blender --background --factory-startup --python-exit-code 1 --python blockout.py -- [--parts A,B]
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import geo  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402


def lerp(a, b, t):
    return Vector(a).lerp(Vector(b), t)


# -- families: each returns {sub: Shape}; n sets the roundness (picking meshes use a low n) ------------------------------
def wheel(p, n):
    R, w, c = p['diameter'] / 2, p['width'], p['centreY']
    hg = p['grousers'][1]
    piv = p['subparts'][0]['pivot']
    tyre = Shape(piv)
    edge = p.get('edgeDiameter', p['diameter']) / 2 + hg       # a crowned drum is narrower at its edges
    tyre.revolve([(R * .9, c - w / 2), (edge, c - w / 2), (R + hg, c - w / 4), (R + hg, c + w / 4), (edge, c + w / 2),
                  (R * .9, c + w / 2)], (0, 0, 0), 'Y', n)
    hub = tyre if len(p['subparts']) == 1 else Shape(piv)
    # The hub plate sits outboard of the mounting face, so the hub motor fits inside the wheel behind it.
    hub.lathe([(0, 0), (R * .9, 0), (R * .9, .015), (0, .015)], (0, 0, 0), 'Y', n)
    out = {'Wheel': tyre}
    if len(p['subparts']) > 1:
        out['Inner'] = hub
    return out


def motor(p, n):
    r, L = p['diameter'] / 2, p['length']
    stator, rotor = Shape(), Shape()
    stator.cylinder((0, 0, 0), (0, .85 * L, 0), r, n)
    rotor.cylinder((0, .85 * L, 0), (0, L, 0), .76 * r, n)
    return {'Stator': stator, 'Rotor': rotor}


def corner(p, n):
    q = {k: Vector(v) for k, v in p['points'].items()}
    piv = {s['name']: s['pivot'] for s in p['subparts']}
    big = p['name'].endswith('XL')
    bar = .03 if big else .022
    out = {k: Shape(piv[k]) for k in piv}
    out['Base'].box(p['base']['min'], p['base']['max'])
    for arm, hinge, ball, spread in (('UpperArm', 'upperHinge', 'upperBall', .07), ('LowerArm', 'lowerHinge', 'lowerBall', .08)):
        for s in (-1, 1):
            out[arm].beam(q[hinge] + V(0, 0, s * spread), q[ball], bar, bar * 1.3)
        out[arm].cylinder(q[hinge] - V(0, 0, spread + .02), q[hinge] + V(0, 0, spread + .02), bar * .7, n)
    # Cross bar of the lower arm carries the spring's lower eye.
    t = (q['springBottom'].y - q['lowerHinge'].y) / (q['lowerBall'].y - q['lowerHinge'].y)
    out['LowerArm'].beam(q['springBottom'] - V(0, 0, .08 * (1 - t) + .01), q['springBottom'] + V(0, 0, .08 * (1 - t) + .01),
                         bar, bar)
    hub = Vector(p['hub'])
    king = Vector(piv['Upright'])
    out['Upright'].box((q['lowerBall'].x - .025, king.y - .03, -.05), (q['upperBall'].x + .025, hub.y, .05))
    out['Upright'].beam(V(q['tieOuter'].x, king.y, 0), q['tieOuter'], bar, bar)
    top, bot = q['springTop'], q['springBottom']
    rb = .04 if big else .028
    out['SpringUpper'].cylinder(top, lerp(top, bot, .55), rb, n)
    out['SpringLower'].cylinder(bot, lerp(bot, top, .6), rb * .42, n)
    out['Coil'].tube(lerp(top, bot, .12), lerp(top, bot, .9), rb * 1.45, rb * 1.15, n)
    out['TieRod'].cylinder(q['tieInner'], q['tieOuter'], .011 if not big else .015, max(n // 2, 6))
    return out


def rocker(p, n):
    """Built as the right-hand part; blockout mirrors the left one."""
    piv = {s['name']: Vector(s['pivot']) for s in p['subparts']}
    small = p['set'].endswith('S')
    rb = p['hulls'][0]['cylinder']['radius']
    t = .03 if small else .055
    by, hy, sy, sx = p['beamY'], p['hubY'], p['steerY'], p['steerTopX']
    out = {k: Shape(v) for k, v in piv.items()}
    base = out['Base']
    base.cylinder((0, 0, 0), (0, p['pivotY'], 0), rb, n)
    base.box((-rb * 1.5, 0, -rb * 1.5), (rb * 1.5, .012 if small else .02, rb * 1.5))     # mounting foot
    rk = out['Rocker']
    rk.cylinder(piv['Rocker'], V(0, by + t / 2, 0), rb * .7, n)
    front_top = V(sx, by, p['front'][1])
    rk.beam(V(0, by, 0), front_top, t, t)
    rk.beam(front_top, V(sx, sy, p['front'][1]), t, t)
    rk.beam(V(0, by, 0), V(p['bogie'][0], by, p['bogie'][1]), t, t)
    bg = out['Bogie']
    bp = piv['Bogie']
    bg.cylinder(bp - V(0, t, 0), bp + V(0, t, 0), rb * .55, n)
    mid = V(p['bogie'][0], by, p['middle'][1])
    bg.beam(bp, mid, t, t)
    my = p.get('middleHubY', hy)                                  # the middle wheel may sit further out
    bg.beam(mid, V(p['bogie'][0], my - t / 2, p['middle'][1]), t, t)
    bg.beam(V(p['bogie'][0] + t / 2, my - t / 2, p['middle'][1]), V(p['middle'][0] - t, my - t / 2, p['middle'][1]), t, t)
    rear = V(sx, by, p['rear'][1])
    bg.beam(bp, rear, t, t)
    bg.beam(rear, V(sx, sy, p['rear'][1]), t, t)
    for k, z in (('SteerFront', p['front']), ('SteerRear', p['rear'])):
        s = out[k]
        top = V(sx, sy, z[1])
        s.cylinder(top, top + V(t * 1.6, 0, 0), t * .9, n)
        s.beam(top, V(sx, hy - t / 2, z[1]), t, t * .8)
        s.beam(V(sx, hy - t / 2, z[1]), V(z[0] - t, hy - t / 2, z[1]), t, t)
    return out


def chassis(p, n):
    x, y, z = p['size']
    body = Shape()
    body.box((-x / 2, -y / 2, -z / 2), (x / 2, y / 2, z / 2))
    if 'hoopTop' in p:
        h, z0, z1 = p['hoopTop'], *p['hoop']['z']
        hw, pr = p['hoop']['halfWidth'], p['hoop']['post']
        for s in (-1, 1):                     # posts stop short of the bar's faces: no shared corners
            body.box((x / 2, s * hw - pr, z0), (h - .001, s * hw + pr, z1))
        body.box((h - 2 * pr, -hw - pr + .001, z0 + .001), (h, hw + pr - .001, z1 - .001))
    return {'Body': body}


def boxed(p, n):
    """Cores and batteries: a box on a foot plate, the core with a raised arrow pointing +Z."""
    x, y, z = p['size']
    body = Shape()
    rim = min(y, z) * .06
    body.box((0, -y / 2, -z / 2), (x * .12, y / 2, z / 2))                       # foot plate on the mounting face
    top = x - (.004 if p.get('arrow') else 0)
    body.box((x * .12, -y / 2 + rim, -z / 2 + rim), (top, y / 2 - rim, z / 2 - rim))
    if p.get('arrow'):
        a = min(y, z) * .32
        tip, back = V(top, 0, z / 2 - rim * 1.5), V(top, 0, z / 2 - rim * 1.5 - 2 * a)
        loops = [[V(h, 0, tip.z), V(h, -a, tip.z - a), V(h, -a * .4, tip.z - a), V(h, -a * .4, back.z),
                  V(h, a * .4, back.z), V(h, a * .4, tip.z - a), V(h, a, tip.z - a)] for h in (top - .001, x)]
        body.rings(loops)
    return {'Body': body}


def mast(p, n):
    piv = {s['name']: s['pivot'] for s in p['subparts']}
    head_x = piv['Head'][0]
    base, head = Shape(piv['Base']), Shape(piv['Head'])
    base.cylinder((0, 0, 0), (.02, 0, 0), .07, n)
    base.cylinder((0, 0, 0), (head_x - .03, 0, 0), .03, n)
    head.box((head_x - .03, -.13, -.05), (p['height'], .13, .07))
    return {'Base': base, 'Head': head}


def seat(p, n):
    """The seats: their hull boxes (pan, back, brackets or rails), which also serve as the picking mesh."""
    s = Shape()
    for h in p['hulls']:
        s.box(h['box']['min'], h['box']['max'])
    return {'Seat': s}


FAMILIES = {'wheel': wheel, 'motor': motor, 'corner': corner, 'rocker': rocker, 'chassis': chassis, 'core': boxed,
            'battery': boxed, 'mast': mast, 'seat': seat}


def shapes(p, n, parts):
    """A left-hand part is built as its right-hand twin, then mirrored."""
    out = FAMILIES[p['family']](parts[p['mirrorOf']] if p['side'] < 0 else p, n)
    if p['side'] < 0:
        for s in out.values():
            s.mirror_y()
    return out


def build(name, p, data):
    coll = geo.collection(name)
    flat = data['sets'][p['set']]['flat']
    mat = geo.material(spec.material_name(p['set']), geo.srgb_to_linear(flat['diffuse']), flat['rough'], flat['metal'])
    pivots = {s['name']: s['pivot'] for s in p['subparts']}
    for which, n in (('', 32), ('_VM', 10)):
        made = shapes(p, n, data['parts'])
        assert list(made) == list(pivots), (name, list(made))
        for sub, shape in made.items():
            geo.to_object(spec.mesh_name(name, sub) + which, shape.finish(), pivots[sub], coll, mat)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    only = set(argv[argv.index('--parts') + 1].split(',')) if '--parts' in argv else None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    data = spec.load()
    for name, p in data['parts'].items():
        if only is None or name in only:
            build(name, p, data)
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / 'blockout.blend'), compress=True)
    print('BLOCKOUT', len(bpy.data.objects), 'objects')


if __name__ == '__main__':
    main()
