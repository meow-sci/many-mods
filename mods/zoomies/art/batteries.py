"""The rover batteries: sealed packs in a white thermal-painted aluminium case, after the boxes that carry the battery of
a planetary rover or the Apollo LRV (white so the sun does not cook them).

Each is the same build at three sizes: mounting feet bolted through washers; vertical stiffening ribs on both sides; a
lid on a gasket band with cap screws, a hazard band, a name plate, a state-of-charge window and a pressure vent; two
terminal posts under red and black boots at the front of the lid, each with a heavy cable that bends over the front edge
and drops through a gland into the mounting face; a small data connector; bar handles on both ends. Sub-part Body,
origin on the mounting face. All three share one atlas (set Batteries), built together and cut into out/<Name>.blend.

    blender --background --factory-startup --python-exit-code 1 --python batteries.py -- --part BatteryM
"""
import math
import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import blockout  # noqa: E402
import cores  # noqa: E402
import geo  # noqa: E402
import spec  # noqa: E402
from geo import Shape, V  # noqa: E402
from wheels import Slots  # noqa: E402

SURFACES = ['Case', 'Rib', 'Foot', 'Lid', 'BootRed', 'BootBlack', 'Cable', 'Gland', 'Handle', 'Bolt', 'Plate', 'Hazard',
            'Gauge', 'Bar', 'Text', 'Connector']

LOOK = {
    'BatteryS': dict(ribs=4, lid_bolts=(4, 2), bolt_r=.0022, edge_r=.002, gauge=3),
    'BatteryM': dict(ribs=6, lid_bolts=(5, 3), bolt_r=.003, edge_r=.003, gauge=5),
    'BatteryL': dict(ribs=8, lid_bolts=(6, 4), bolt_r=.0038, edge_r=.004, gauge=5),
}


class Battery:
    def __init__(self, name, p, slots):
        self.name, self.p, self.k, self.slots = name, p, LOOK[name], slots
        self.x, self.y, self.z = p['size']

    def build(self):
        s = Shape()
        paint = cores.Painter(s, self.slots)
        X, Y, Z = self.x, self.y / 2, self.z / 2
        k, er = self.k, self.k['edge_r']
        t_foot = X * .05
        hy, hz = Y * .84, Z * .86                     # case half width and length
        lid0, lid1 = X * .86, X * .9
        rib = Y * .96                                 # ribs stand out to here; the feet reach Y
        with paint('Foot') as s:
            s.rbox((0, -hy - .002, -hz - .004), (t_foot, hy + .002, hz + .004), er * .6, 1)
            for sg in (-1, 1):
                lo, hi = (hy - .002, Y) if sg > 0 else (-Y, -hy + .002)
                s.rbox((0, lo, -hz * .92), (t_foot * .8, hi, hz * .92), er * .5, 1)
        with paint('Bolt') as s:
            for sg in (-1, 1):
                for i in range(3):
                    s.bolt((t_foot * .8, sg * (hy + (Y - hy) * .5), -hz * .8 + hz * .8 * i), (1, 0, 0), k['bolt_r'] * 1.05,
                           'hex', 6)
        with paint('Case') as s:
            s.rbox((t_foot * .5, -hy, -hz), (lid0, hy, hz), er, 2)
            s.rbox((lid0 - X * .045, -hy - .0015, -hz - .0015), (lid0 - X * .012, hy + .0015, hz + .0015), er * .5, 1)
        with paint('Rib') as s:                        # vertical ribs on both sides, and a band that ties them at the top
            n = k['ribs']
            t = max(.003, Z * .022)
            for sg in (-1, 1):
                lo, hi = (hy - .001, rib) if sg > 0 else (-rib, -hy + .001)
                for i in range(n):
                    zc = -hz * .86 + hz * 1.72 * i / (n - 1)
                    s.rbox((t_foot * .9, lo, zc - t / 2), (lid0 - X * .06, hi, zc + t / 2), t * .4, 1)
                lo2, hi2 = (hy - .001, hy + (rib - hy) * .55) if sg > 0 else (-hy - (rib - hy) * .55, -hy + .001)
                s.rbox((lid0 - X * .1, lo2, -hz * .9), (lid0 - X * .06, hi2, hz * .9), er * .4, 1)
            for sg in (-1, 1):                         # ribs on the ends too, between the handle blocks
                zlo, zhi = (hz - .001, hz + Z * .025) if sg > 0 else (-hz - Z * .025, -hz + .001)
                for yy in (-hy * .3, hy * .3):
                    s.rbox((t_foot * .9, yy - t / 2, zlo), (lid0 - X * .06, yy + t / 2, zhi), t * .4, 1)
        with paint('Lid') as s:
            s.rbox((lid0 - .001, -hy + .003, -hz + .003), (lid1, hy - .003, hz - .003), er * .8, 2)
        with paint('Bolt') as s:
            nz, ny = k['lid_bolts']
            m = Y * .05 + .003
            pts = [(sy * (hy - m), -hz + m + (2 * hz - 2 * m) * i / (nz - 1)) for i in range(nz) for sy in (-1, 1)]
            pts += [(-hy + m + (2 * hy - 2 * m) * j / (ny - 1), sz * (hz - m)) for j in range(1, ny - 1) for sz in (-1, 1)]
            for yy, zz in pts:
                s.bolt((lid1, yy, zz), (1, 0, 0), k['bolt_r'], 'socket', 8)
            s.cylinder((lid1, hy * .55, -hz * .3), (lid1 + X * .03, hy * .55, -hz * .3), Y * .05, 6)          # vent
            s.cylinder((lid1 + X * .03, hy * .55, -hz * .3), (lid1 + X * .05, hy * .55, -hz * .3), Y * .036, 10)
        with paint('Hazard') as s:                     # a striped band across the back of the lid
            s.rbox((lid1 - .0004, -hy * .8, -hz * .86), (lid1 + .0008, hy * .8, -hz * .7), .0006, 1)
        with paint('Plate') as s:
            s.rbox((lid1 - .0004, -hy * .8, -hz * .58), (lid1 + .0012, hy * .1, -hz * .12), .001, 1)
        with paint('Text') as s:                       # stamped lines of the name plate
            for i, w in enumerate((.75, .55, .65, .4)):
                zz = -hz * (.2 + .1 * i)
                s.rbox((lid1 + .001, -hy * .72, zz - Z * .008), (lid1 + .0016, -hy * (.72 - .8 * w), zz + Z * .008), .0003, 1)
        with paint('Bolt') as s:
            for yy in (-hy * .75, hy * .05):
                for zz in (-hz * .54, -hz * .16):
                    s.bolt((lid1 + .0012, yy, zz), (1, 0, 0), max(.0012, Y * .008), 'rivet', 6)
        # State-of-charge window: dark glass with lit bars behind it (painted, not glowing).
        with paint('Gauge') as s:
            s.rbox((lid1 - .0004, hy * .3, -hz * .55), (lid1 + .0015, hy * .8, -hz * .38), .001, 1)
        with paint('Bar') as s:
            g = k['gauge']
            for i in range(g):
                y0 = hy * .34 + hy * .42 * i / g
                s.rbox((lid1 + .0012, y0, -hz * .52), (lid1 + .0019, y0 + hy * .42 / g * .7, -hz * .41), .0002, 1)
        self.terminals(paint, X, Y, Z, hy, hz, t_foot, lid1)
        self.handles(paint, X, Y, Z, hy, hz, t_foot, lid0)
        return s

    def terminals(self, paint, X, Y, Z, hy, hz, t_foot, lid1):
        """Two posts under boots near the front of the lid; each cable bends over the front edge and drops into the mount."""
        rb = min(Y * .11, (X - lid1) * .55, Z * .07)
        zt = hz * .58
        for sg, boot, mark in ((-1, 'BootBlack', '-'), (1, 'BootRed', '+')):
            yt = sg * hy * .5
            with paint('Gland') as s:                  # the post's base: a hex insulator on the lid
                s.cylinder((lid1 - .001, yt, zt), (lid1 + (X - lid1) * .25, yt, zt), rb * 1.15, 6)
            with paint(boot) as s:                    # boot: domed cover, as high as the part goes
                h = X - lid1
                prof = [(0, lid1 + h * .2), (rb, lid1 + h * .2), (rb, lid1 + h * .7), (rb * .8, lid1 + h * .93),
                        (rb * .45, X), (0, X)]
                s.lathe(prof, (0, yt, zt), (1, 0, 0), 14)
                # The boot's sleeve runs forward with the cable.
                s.cylinder((lid1 + h * .45, yt, zt), (lid1 + h * .45, yt, zt + rb * 1.6), rb * .62, 12)
            cr = rb * .42
            x_run = lid1 + (X - lid1) * .45
            path = geo.smooth_path([(x_run, yt, zt + rb * 1.5), (x_run, yt, hz - cr * 1.2), (x_run - cr * 1.5, yt, hz + cr * 1.6),
                                    (X * .5, yt, hz + cr * 2.2), (t_foot + cr * 3, yt * 1.08, hz + cr * 2.2),
                                    (t_foot + .002, yt * 1.08, hz + cr * 2.2)], 4)
            with paint('Cable') as s:
                s.tube_path(path, cr, 10)
            with paint('Gland') as s:                  # cable gland where it enters the foot
                s.cylinder((t_foot - .0005, yt * 1.08, hz + cr * 2.2), (t_foot + cr * 1.8, yt * 1.08, hz + cr * 2.2), cr * 1.7, 6)
                s.cylinder((t_foot + cr * 1.8, yt * 1.08, hz + cr * 2.2), (t_foot + cr * 2.6, yt * 1.08, hz + cr * 2.2),
                           cr * 1.3, 10)
            with paint('Text') as s:                   # + and - beside the posts
                s.text(mark, (lid1 - .0003, yt - sg * rb * 2.1, zt - rb * .5), (0, 1, 0), (0, 0, 1), rb * 1.1, .0008)
        # Data connector on the front face, low, with a short pigtail into the mount.
        with paint('Connector') as s:
            rr = Y * .055
            xc = t_foot + X * .3
            s.rbox((xc - rr * 1.3, -rr * 1.3, hz - .001), (xc + rr * 1.3, rr * 1.3, hz + Z * .012), rr * .2, 1)
            cores.knurled(s, (xc, 0, hz + Z * .012), (xc, 0, hz + Z * .04), rr * 1.0, 16)
            s.cylinder((xc, 0, hz + Z * .04), (xc, 0, hz + Z * .055), rr * .8, 10, r1=rr * .6)
        with paint('Cable') as s:
            cr2 = rr * .35
            zc = hz + Z * .055
            s.tube_path(geo.smooth_path([(xc, 0, zc - .001), (xc, 0, zc + cr2 * 1.5), (xc - cr2 * 3, 0, zc + cr2 * 2.2),
                                         (t_foot + cr2 * 2, 0, zc + cr2 * 2.2)], 4) + [V(.0003, 0, zc + cr2 * 2.2)], cr2, 8)

    def handles(self, paint, X, Y, Z, hy, hz, t_foot, lid0):
        """Bar handles on both ends: two blocks bolted to the case and a round bar out to the part's end."""
        r = max(.0035, Y * .028)
        xh = t_foot + (lid0 - t_foot) * .66
        w = hy * .55
        for sg in (-1, 1):
            z0 = sg * hz
            with paint('Handle') as s:
                for sy in (-1, 1):
                    s.rbox((xh - r * 2.2, sy * w - r * 2, min(z0, z0 + sg * r * 3)), (xh + r * 2.2, sy * w + r * 2, max(z0, z0 + sg * r * 3)),
                           r * .5, 1)
                zf = sg * (Z - r)
                path = [V(xh, -w, z0 + sg * r * 2)]
                path += [V(xh, -w + r * 2.5 * (1 - math.cos(a)), zf - sg * r * 2.5 * (1 - math.sin(a)))
                         for a in (k * math.pi / 2 / 4 for k in range(5))]
                path += [V(xh, w - r * 2.5 * (1 - math.sin(a)), zf - sg * r * 2.5 * (1 - math.cos(a)))
                         for a in (k * math.pi / 2 / 4 for k in range(5))]
                path += [V(xh, w, z0 + sg * r * 2)]
                s.tube_path(path, r, 10)
            with paint('Bolt') as s:
                for sy in (-1, 1):
                    s.bolt((xh, sy * w, z0 + sg * r * 3), (0, 0, sg), r * .7, 'socket', 8)


def build_all(data):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    slots = Slots('Batteries', SURFACES)
    made = {}
    for name in ('BatteryS', 'BatteryM', 'BatteryL'):
        p = data['parts'][name]
        coll = geo.collection(name)
        bm = Battery(name, p, slots).build().finish(smooth_angle=40, uv=None)
        obj = geo.to_object(spec.mesh_name(name, 'Body'), bm, p['subparts'][0]['pivot'], coll)
        slots.attach(obj)
        print('BUILT', obj.name, sum(len(f.vertices) - 2 for f in obj.data.polygons), 'tris', flush=True)
        made[name] = obj
    cores.pack(list(made.values()))
    vm_mat = geo.material(spec.material_name('Batteries'))
    for name in made:
        p = data['parts'][name]
        for sub, shape in blockout.shapes(p, 10, data['parts']).items():
            geo.to_object(spec.mesh_name(name, sub) + '_VM', shape.finish(), p['subparts'][0]['pivot'],
                          bpy.data.collections[name], vm_mat)
    return made


def main():
    made = build_all(spec.load())
    cores.save_each(list(made), 'Batteries')


if __name__ == '__main__':
    main()
