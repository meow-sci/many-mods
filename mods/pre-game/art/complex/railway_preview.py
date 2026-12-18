"""Railway previews: the views that judge the track, the launch platform and its locomotives at kitten height.

    blender --background --factory-startup --python railway_preview.py -- [--at 60] [--views rw-side,...] [--night]
            [--res 1280] [--samples 16] [--modules railway,vab,pad] [--sheet NAME]

Loads the built modules (out/<module>.blend; default: railway, vab, pad, grounds), moves the platform and everything that
rides with it to rail distance --at (metres; 0 is its rest in the VAB) and renders with preview.py's stage."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import kit  # noqa: E402
import layout as lay  # noqa: E402
import preview  # noqa: E402

L = lay.L
TOP, D, HALF = L['rail']['topZ'], lay.DECK, L['rail']['trackSpacing'] / 2
MOVING = ('Platform', 'Locomotives', 'LocoGlass')


def frame(s):
    x, y, h = lay.RAIL.platform(s)
    c, sn = math.cos(h), math.sin(h)
    return lambda u, v, z: (x + u * c - v * sn, y + u * sn + v * c, z)


def rail_frame(s, v0=0.0):
    p = lay.RAIL.at(s)
    q = lay.RAIL.at(s + .5)
    h = math.atan2(q[1] - p[1], q[0] - p[0])
    c, sn = math.cos(h), math.sin(h)
    return lambda u, v, z: (p[0] + u * c - v * sn, p[1] + u * sn + v * c, z)


def my_views(at):
    F = frame(at)
    G = rail_frame(150.0)
    loco = -L['platform']['length'] / 2 - 7.1
    return {
        'rw-side': (F(-6, -17, TOP + .9), F(0, 0, 5.0), 20),
        'rw-corner': (F(-22, -20, TOP + .9), F(0, 0, 4.0), 20),
        'rw-under': (F(-10.5, 0, TOP + .9), F(6, -2, 4.6), 16),
        'rw-bogie': (F(5.0, -HALF - 3.2, TOP + 1.2), F(8.0, -HALF, TOP + 1.0), 18),
        'rw-deck': (F(-11, 9, D + .9), F(2, 0, D + 0.5), 18),
        'rw-grate': (F(-6, -3, D + 1.0), F(0, 0, D), 22),
        'rw-locos': (F(-36, -8, TOP + 1.2), F(-19, 0, 2.8), 24),
        'rw-loco-near': (F(-22, -HALF - 3.0, TOP + 1.3), F(-17, -HALF, 3.0), 18),
        'rw-daishi-detail': (F(loco-3.07, -HALF-2.35, 2.42), F(loco-3.07, -HALF-.995, 2.49), 46),
        'rw-daishi-context': (F(loco-1.2, -HALF-5.5, TOP+.9), F(loco-1.3, -HALF-.995, 2.9), 25),
        'rw-daishi-control': (F(loco-3.07, HALF+2.35, 2.42), F(loco-3.07, HALF+.995, 2.49), 46),
        'rw-cab': (F(-14.5, HALF - .7, 1.8 + .9), F(-20, HALF + .5, 3.2), 14),
        'rw-track': (G(0, 0, TOP + .9), G(30, 0, TOP), 24),
        'rw-rail': (G(0, -HALF - 1.4, TOP + .6), G(4, -HALF - .7, TOP), 30),
        'rw-far': (F(60, -90, 25), F(0, 0, 5), 35),
        'rw-mu': (F(-30, -3, 2.2), F(-25, 0, 1.3), 22),
        'rw-gallery': (lay.VAB.site(-12.0, -8.0, D + .9), F(-4, 2, 6.0), 18),      # use with --at 0
        'rw-pad': ((-26.0, 19.0, L['pad']['topZ'] + .9), (0.0, 0.0, 7.0), 22),   # use with --at the rail's length
        'rw-pad-under': ((-15.0, 2.0, TOP + .9), (0.0, -3.0, 5.0), 16),          # in the bay, under the platform at the pad
    }


def move_platform(at):
    if abs(at) < 1e-6:
        return
    x0, y0, h0 = lay.RAIL.platform(0.0)
    x1, y1, h1 = lay.RAIL.platform(at)
    m = Matrix.Translation((x1, y1, 0)) @ Matrix.Rotation(h1 - h0, 4, 'Z') @ Matrix.Translation((-x0, -y0, 0))
    for ob in bpy.data.objects:
        if any(ob.name.endswith('_' + n) or ('_' + n + '_') in ob.name for n in MOVING):
            ob.matrix_world = m @ ob.matrix_world
    return m


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    at, mods, rest = 60.0, ['railway', 'vab', 'pad', 'grounds'], []
    i = 0
    while i < len(argv):
        if argv[i] == '--at':
            at = lay.RAIL.length if argv[i + 1] == 'pad' else float(argv[i + 1]); i += 2
        elif argv[i] == '--modules':
            mods = argv[i + 1].split(','); i += 2
        else:
            rest.append(argv[i]); i += 1
    kit.MODULES = [m for m in kit.MODULES if m in mods]
    if '--out' not in rest:
        rest += ['--out', str(lay.OUT / 'previews' / 'railway')]
    sys.argv = [sys.argv[0], '--'] + rest
    base = preview.views
    preview.views = lambda scene: {**base(scene), **my_views(at)}
    orig_load = preview.load_site

    def load(scene):
        orig_load(scene)
        m = move_platform(at)
        if m is not None:                        # lamps that ride with the platform follow it
            for l in scene['lights']:
                if l.get('moves') == 'platform':
                    l['pos'] = list(m @ Vector(l['pos']))
                    l['dir'] = list(m.to_3x3() @ Vector(l['dir']))
    preview.load_site = load
    preview.main()


main()
