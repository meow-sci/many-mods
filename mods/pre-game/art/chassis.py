"""The rover bodies: plain structure that wheels, suspensions, cores and batteries are put on (no battery, no control).

Each follows a real body:

* ChassisS and ChassisM: the warm electronics box of the Mars rovers, a box wrapped in its thermal finish under a deck
  that carries a grid of threaded inserts. ChassisS is the small one in gold multi-layer insulation under a carbon deck;
  ChassisM the large one in white thermal paint with riveted panels, harnesses, handles, vents and the differential bar.
* ChassisL: the Lunar Roving Vehicle's welded aluminium frame, beaded floor panels, room for two seats with foot rests and
  an open bay in front where a BatteryL drops in.
* ChassisDune: a desert racer's welded chromoly tube frame, powder-coated, with a floor for two seats, a skid plate, a
  rear tray for two BatteryL and a braced roll hoop carrying a lamp bar.

Origin in the middle of the body (part X up, Y right, Z forward); sides are flat where suspensions mount. Every body is
its own texture set. Colliders and picking meshes are the boxes of dims.json, which follow the open bays and floors.

    blender --background --factory-startup --python-exit-code 1 --python chassis.py -- --part ChassisS
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import cores  # noqa: E402
import geo  # noqa: E402
import spec  # noqa: E402
from cores import Painter  # noqa: E402
from geo import Shape, V  # noqa: E402
from wheels import Slots  # noqa: E402


def hashf(*a):
    """A repeatable value in -1..1 from numbers: wrinkles and scatter without a random generator."""
    x = math.sin(sum(v * k for v, k in zip(a, (12.9898, 78.233, 37.719, 4.581))) + len(a)) * 43758.5453
    return (x - math.floor(x)) * 2 - 1


def pillow(s, lo, hi, bulge, wrinkle=0., cuts=6, keep=()):
    """A soft box: a blanket over a frame. Faces bow out by 'bulge' in their middle and wrinkle a little; faces whose
    outward axis is in 'keep' (e.g. '+Y') stay flat."""
    lo, hi = Vector(lo), Vector(hi)
    c, h = (lo + hi) / 2, (hi - lo) / 2
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=2.)
    bmesh.ops.subdivide_edges(tmp, edges=tmp.edges[:], cuts=cuts, use_grid_fill=True)
    for v in tmp.verts:
        q = Vector(v.co)                                   # -1..1 per axis, part axes (x, y, z)
        off = Vector((0, 0, 0))
        for k in range(3):
            if abs(abs(q[k]) - 1) > 1e-6:
                continue
            key = ('+' if q[k] > 0 else '-') + 'XYZ'[k]
            if key in keep:
                continue
            a, b = [q[j] for j in range(3) if j != k]
            w = (1 - a * a) * (1 - b * b)
            n = math.copysign(1, q[k])
            off[k] += n * (bulge * w + wrinkle * w * hashf(round(a, 3), round(b, 3), k, n))
        v.co = Vector((c.x + q.x * h.x + off.x, c.y + q.y * h.y + off.y, c.z + q.z * h.z + off.z)) - s.pivot
    s.merge(tmp)


def insert(s, p, axis, r=.0045, hole=None):
    """A threaded insert flush in a panel: a thin bare ring, its bore drawn in 'hole' slot by the caller."""
    d = Vector(axis).normalized()
    p = Vector(p)
    s.cylinder(p - d * .0005, p + d * .0005, r, 8)
    if hole:
        with hole as h:
            h.cylinder(p + d * .0004, p + d * .0008, r * .45, 6)


def rivet_row(s, p0, p1, axis, pitch, r=.0022, kind='rivet', n=6, skip=None):
    p0, p1 = Vector(p0), Vector(p1)
    k = max(1, int((p1 - p0).length / pitch))
    for i in range(k + 1):
        p = p0 + (p1 - p0) * i / k
        if skip and skip(p):
            continue
        s.bolt(p, axis, r, kind, n)


def clamp_band(s, centre, axis, r, width=.008, t=.0012, n=10):
    """A P-clamp's band around a cable (axis along the cable)."""
    c, d = Vector(centre), Vector(axis).normalized()
    s.tube(c - d * width / 2, c + d * width / 2, r + t, r - .0003, n)


# -- ChassisS: the small warm electronics box ---------------------------------------------------------------------------
class ChassisS:
    SURFACES = ['Foil', 'Tape', 'Button', 'Deck', 'Edge', 'Insert', 'Hole', 'Bracket', 'Bolt', 'Harness', 'Clamp',
                'Belly', 'Radiator', 'Connector']

    def __init__(self, p, slots):
        self.p, self.slots = p, slots
        self.x, self.y, self.z = p['size']

    def build(self):
        s = Shape()
        paint = Painter(s, self.slots)
        X, Y, Z = self.x / 2, self.y / 2, self.z / 2          # .10, .23, .35
        bx0, bx1 = -X + .006, X - .028                          # blanket box: under the belly plate to below the deck
        by, bz = Y - .025, Z - .025
        d0, d1 = X - .02, X - .0015                             # deck panel
        # The box in its blanket: soft, bowed faces, tape over the seams, buttons holding the layers.
        with paint('Foil') as s:
            pillow(s, (bx0, -by, -bz), (bx1, by, bz), .004, .0018, 12)
        with paint('Tape') as s:
            for sg in (-1, 1):
                for zz in (-bz * .34, bz * .34):            # vertical seams on the long sides
                    s.box((bx0 + .004, sg * by - .0015, zz - .012), (bx1 - .004, sg * by + .0015, zz + .012))
                for yy in (-by, by):                           # the corner seams
                    s.box((bx0 + .004, yy - .007, sg * bz - .007), (bx1 - .004, yy + .007, sg * bz + .007))
                s.box((bx1 - .012, -by + .01, sg * bz - .0015), (bx1 - .002, by - .01, sg * bz + .0015))   # top hem
                s.box((bx1 - .012, sg * by - .0015, -bz + .01), (bx1 - .002, sg * by + .0015, bz - .01))
        with paint('Button') as s:
            for sg in (-1, 1):
                for zz in (-bz * .34, bz * .34):
                    for xx in (bx0 + .03, (bx0 + bx1) / 2, bx1 - .03):
                        s.bolt((xx, sg * (by + .0015), zz), (0, sg, 0), .0035, 'button', 8)
                for yy in (-by * .5, by * .5):
                    s.bolt(((bx0 + bx1) / 2, yy, sg * (bz + .0015)), (0, 0, sg), .0035, 'button', 8)
        # Rocker-bogie mounting pads: machined plates through the blanket, flat on the body's sides at Y +-0.23.
        pad_z, pad_h, pad_l = .12, .065, .075
        with paint('Tape') as s:                               # the blanket's taped cut-out around each pad
            for sg in (-1, 1):
                s.box((-pad_h - .012, sg * by - .0018 * sg - .001, pad_z - pad_l - .012),
                      (pad_h + .012, sg * by + .0018 * sg + .001, pad_z + pad_l + .012))
        with paint('Bracket') as s:
            for sg in (-1, 1):
                lo_y, hi_y = sorted((sg * (by - .004), sg * (Y - .004)))
                s.rbox((-pad_h, lo_y, pad_z - pad_l), (pad_h, hi_y, pad_z + pad_l), .003, 1)
                lo_y, hi_y = sorted((sg * (Y - .0045), sg * Y))
                s.rbox((-pad_h + .012, lo_y, pad_z - pad_l + .012), (pad_h - .012, hi_y, pad_z + pad_l - .012), .0015, 1)
        with paint('Bolt') as s:
            for sg in (-1, 1):
                for xx in (-pad_h + .007, pad_h - .007):
                    for zz in (pad_z - pad_l + .007, pad_z, pad_z + pad_l - .007):
                        s.bolt((xx, sg * (Y - .004), zz), (0, sg, 0), .003, 'socket', 8)
        # Belly plate.
        with paint('Belly') as s:
            s.rbox((-X, -by + .01, -bz + .01), (-X + .007, by - .01, bz - .01), .002, 1)
        with paint('Bolt') as s:
            rivet_row(s, (-X, -by + .018, -bz + .02), (-X, -by + .018, bz - .02), (-1, 0, 0), .05)
            rivet_row(s, (-X, by - .018, -bz + .02), (-X, by - .018, bz - .02), (-1, 0, 0), .05)
            for zz in (-bz + .018, bz - .018):
                rivet_row(s, (-X, -by + .05, zz), (-X, by - .05, zz), (-1, 0, 0), .05)
        # Radiator patch on the back face and a connector bulkhead on the front face.
        with paint('Radiator') as s:
            s.rbox((bx0 + .03, -by * .62, -bz - .0045), (bx1 - .035, by * .62, -bz + .002), .0015, 1)
        with paint('Tape') as s:
            for xx in (bx0 + .03, bx1 - .035):
                s.box((xx - .006, -by * .62 - .006, -bz - .005), (xx + .006, by * .62 + .006, -bz + .002))
        with paint('Bracket') as s:
            s.rbox((-.045, -by * .55, bz - .002), (.035, by * .55, bz + .006), .002, 1)
        with paint('Connector') as s:
            for yy in (-by * .3, by * .3):
                cores.knurled(s, (-.005, yy, bz + .006), (-.005, yy, bz + .016), .011, 20, .0005)
                s.cylinder((-.005, yy, bz + .016), (-.005, yy, bz + .019), .008, 12)
        with paint('Bolt') as s:
            for yy in (-by * .5, by * .5):
                for xx in (-.037, .027):
                    s.bolt((xx, yy, bz + .006), (0, 0, 1), .0025, 'socket', 6)
        # The deck: carbon facesheets on honeycomb, an aluminium closeout round the edge, a grid of inserts.
        with paint('Deck') as s:
            s.rbox((d0, -Y + .003, -Z + .003), (d1, Y - .003, Z - .003), .002, 1)
        with paint('Edge') as s:
            for sg in (-1, 1):
                lo, hi = sorted((sg * (Y - .0035), sg * Y))
                s.box((d0 - .0005, lo, -Z), (d1 - .0003, hi, Z))
                lo, hi = sorted((sg * (Z - .0035), sg * Z))
                s.box((d0 - .0005, -Y + .003, lo), (d1 - .0003, Y - .003, hi))
        hole = paint('Hole')
        with paint('Insert') as s:
            for i in range(9):
                for j in range(13):
                    yy, zz = -.2 + .05 * i, -.3 + .05 * j
                    insert(s, (d1, yy, zz), (1, 0, 0), .0042, hole)
        with paint('Bolt') as s:
            for sg in (-1, 1):
                for zz in (-Z + .012, -Z * .33, Z * .33, Z - .012):
                    s.bolt((d1, sg * (Y - .012), zz), (1, 0, 0), .0028, 'socket', 8)
        # Flexure brackets between deck and box: the deck floats on them, clear of the blanket.
        with paint('Bracket') as s:
            for sg in (-1, 1):
                for zz in (-bz + .03, 0., bz - .03):
                    yy = sg * (by - .012)
                    s.rbox((bx1 - .012, yy - .012, zz - .016), (d0 + .0005, yy + .012, zz + .016), .002, 1)
                    s.prism([(-.012, 0), (.012, 0), (.004, .009), (-.004, .009)], (d0, yy, zz), (0, 0, 1), (-1, 0, 0),
                            -.004, .004)
        # Harness under the deck edge: a laced bundle each side in P-clamps, diving into the blanket at both ends.
        for sg in (-1, 1):
            xh, yh = bx1 - .014, sg * (by + .0075)
            path = [(bx1 - .05, sg * (by - .004), -bz + .03), (xh - .004, yh, -bz + .05), (xh, yh, -bz + .09),
                    (xh, yh, bz - .1), (xh - .004, yh, bz - .06), (bx1 - .05, sg * (by - .004), bz - .045)]
            path = geo.smooth_path(path, 4)
            with paint('Harness') as s:
                s.tube_path(path, .0055, 8)
            with paint('Clamp') as s:
                for zz in (-bz + .12, -.04, .1, bz - .13):
                    clamp_band(s, (xh, yh, zz), (0, 0, 1), .0055, .007, .0011, 8)
                    lo, hi = sorted((sg * (by - .001), yh - sg * .005))
                    s.box((xh - .0005, lo, zz - .0035), (xh + .0125, hi, zz + .0035))
            with paint('Button') as s:                         # grommets where the bundle enters the blanket
                for zz in (-bz + .03, bz - .045):
                    s.cylinder((bx1 - .05, sg * (by - .004), zz), (bx1 - .05, sg * (by + .0025), zz), .0095, 10)
        return s


BODIES = {'ChassisS': ChassisS}


def vm(name, p, coll, mat):
    """The picking mesh: the collider boxes, so a held part snaps where it will rest."""
    s = Shape(p['subparts'][0]['pivot'])
    for h in p['hulls']:
        s.box(h['box']['min'], h['box']['max'])
    geo.to_object(spec.mesh_name(name, 'Body') + '_VM', s.finish(), p['subparts'][0]['pivot'], coll, mat)


def build(name):
    data = spec.load()
    p = data['parts'][name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = BODIES[name]
    slots = Slots(p['set'], body.SURFACES)
    coll = geo.collection(name)
    bm = body(p, slots).build().finish(smooth_angle=40, uv=None)
    obj = geo.to_object(spec.mesh_name(name, 'Body'), bm, p['subparts'][0]['pivot'], coll)
    slots.attach(obj)
    print('BUILT', obj.name, sum(len(f.vertices) - 2 for f in obj.data.polygons), 'tris', flush=True)
    cores.pack([obj], mount=False)
    vm(name, p, coll, geo.material(spec.material_name(p['set'])))
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{name}.blend'), compress=True)
    print('SAVED', name, flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    build(argv[argv.index('--part') + 1])


if __name__ == '__main__':
    main()
