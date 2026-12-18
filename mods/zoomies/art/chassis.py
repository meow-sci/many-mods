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


def rivet_row(s, p0, p1, axis, pitch, r=.0022, kind='rivet', n=5, skip=None):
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


# -- ChassisM: the large warm electronics box -------------------------------------------------------------------------
def louvre_vent(paint, c, u, v, w, h, n, out, frame='Frame', blade='Louvre'):
    """A louvred vent on a face: frame, slanted blades, screws. c centre on the face, u across, v up the face, out the
    face normal; w, h its size."""
    c, u, v, out = Vector(c), Vector(u).normalized(), Vector(v).normalized(), Vector(out).normalized()
    with paint(frame) as s:
        for sg in (-1, 1):
            s.obox(c + v * sg * (h / 2 - .006) + out * .004, u * w / 2, v * .006, out * .004)
            s.obox(c + u * sg * (w / 2 - .006) + out * .0041, u * .0058, v * (h / 2 - .0115), out * .0039)
        s.obox(c + out * .0005, u * (w / 2 - .01), v * (h / 2 - .01), out * .0006)      # dark backing
    with paint(blade) as s:
        pitch = (h - .024) / n
        for i in range(n):
            y = -h / 2 + .012 + pitch * (i + .5)
            s.obox(c + v * y + out * .0045, u * (w / 2 - .012), (v * .7 - out * .7).normalized() * pitch * .62,
                   (v * .7 + out * .7).normalized() * .0008)
    with paint('Bolt') as s:
        for su in (-1, 1):
            for sv in (-1, 1):
                s.bolt(c + u * su * (w / 2 - .006) + v * sv * (h / 2 - .006) + out * .008, out, .0022, 'socket', 6)


class ChassisM:
    SURFACES = ['Panel', 'Splice', 'Angle', 'Deck', 'Insert', 'Hole', 'Pad', 'Bolt', 'Rivet', 'Harness', 'Clamp',
                'Connector', 'Handle', 'Frame', 'Louvre', 'Belly', 'Diff', 'Radiator', 'Pipe']

    def __init__(self, p, slots):
        self.p, self.slots = p, slots
        self.x, self.y, self.z = p['size']

    def build(self):
        s = Shape()
        paint = Painter(s, self.slots)
        X, Y, Z = self.x / 2, self.y / 2, self.z / 2           # .21, .55, .90
        bx0, bx1, by = -X + .012, X - .035, Y - .02            # the box under the deck
        zf, zb = Z - .05, -Z + .02                             # its front (under the deck's overhang) and back
        ends = {1: zf, -1: zb}
        top, trough, shelf = X, X - .016, X - .024            # deck top, harness trough floor, rear shelf
        d0 = bx1                                               # deck underside
        zs = -Z + .2                                           # where the rear shelf starts
        # The box: white-painted panels on a frame; corner angles, splice straps and rivets show how it is put together.
        with paint('Panel') as s:
            s.rbox((bx0, -by, zb), (bx1 + .001, by, zf), .004, 1)
        with paint('Angle') as s:
            for sy in (-1, 1):
                for sz in (-1, 1):                             # vertical corner angles
                    yy, zz = sy * by, ends[sz]
                    lo, hi = sorted((yy, yy - sy * .03))
                    z0, z1 = sorted((zz, zz + sz * .0025))
                    s.box((bx0 + .004, lo, z0), (bx1 - .002, hi, z1))
                    lo, hi = sorted((yy - sy * .0004, yy + sy * .0025))
                    z0, z1 = sorted((zz + sz * .0004, zz - sz * .03))
                    s.box((bx0 + .004, lo, z0), (bx1 - .002, hi, z1))
                lo, hi = sorted((sy * by, sy * (by + .0025)))  # lower longerons
                s.box((bx0, lo, zb + .03), (bx0 + .03, hi, zf - .03))
            for sz in (-1, 1):
                lo, hi = sorted((ends[sz], ends[sz] + sz * .0025))
                s.box((bx0, -by + .03, lo), (bx0 + .03, by - .03, hi))
        splices = (-.45, .0, .5)
        with paint('Splice') as s:
            for sy in (-1, 1):
                for zz in splices:
                    lo, hi = sorted((sy * by, sy * (by + .003)))
                    s.rbox((bx0 + .03, lo, zz - .022), (bx1 - .004, hi, zz + .022), .001, 1)
            for sz in (-1, 1):
                for yy in (-.2, .2):
                    lo, hi = sorted((ends[sz], ends[sz] + sz * .003))
                    s.rbox((bx0 + .03, yy - .022, lo), (bx1 - .004, yy + .022, hi), .001, 1)
        pad_z, pad_r = .27, .13
        in_pad = lambda p: abs(p.z - pad_z) < pad_r + .012 and abs(p.x) < pad_r + .012
        with paint('Rivet') as s:
            for sy in (-1, 1):
                yy = sy * (by + .003)
                for zz in splices:
                    for dz in (-.012, .012):
                        rivet_row(s, (bx0 + .04, yy, zz + dz), (bx1 - .012, yy, zz + dz), (0, sy, 0), .05, .0021,
                                  skip=in_pad)
                for zz in (zb + .012, zf - .012):
                    rivet_row(s, (bx0 + .04, sy * (by + .0025), zz), (bx1 - .012, sy * (by + .0025), zz), (0, sy, 0),
                              .05, .0021)
                rivet_row(s, (bx0 + .015, sy * (by + .0025), zb + .05), (bx0 + .015, sy * (by + .0025), zf - .05),
                          (0, sy, 0), .045, .0021, skip=in_pad)
            for sz in (-1, 1):
                zz = ends[sz] + sz * .003
                for yy in (-.2, .2):
                    for dy in (-.012, .012):
                        rivet_row(s, (bx0 + .04, yy + dy, zz), (bx1 - .012, yy + dy, zz), (0, 0, sz), .05, .0021)
        # Rocker-bogie pivot pads: thick machined plates flat at Y +-0.55, a bearing ring and cap screws.
        with paint('Pad') as s:
            for sy in (-1, 1):
                lo, hi = sorted((sy * by, sy * (Y - .006)))
                s.rbox((-pad_r, lo, pad_z - pad_r), (pad_r, hi, pad_z + pad_r), .006, 2)
                lo, hi = sorted((sy * (Y - .0065), sy * Y))
                s.tube((0, lo, pad_z), (0, hi, pad_z), .085, .07, 24)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for i in range(8):
                    a = math.tau * (i + .5) / 8
                    s.bolt((math.cos(a) * .105, sy * (Y - .006), pad_z + math.sin(a) * .105), (0, sy, 0), .0055,
                           'socket', 8)
                for i in range(6):
                    a = math.tau * i / 6
                    s.bolt((math.cos(a) * .045, sy * (Y - .006), pad_z + math.sin(a) * .045), (0, sy, 0), .0045, 'hex', 6)
        # Lifting handles on the sides.
        with paint('Handle') as s:
            for sy in (-1, 1):
                for zz in (-.66, .68):
                    yb, yo = sy * (by + .002), sy * (Y - .016)
                    path = geo.smooth_path([(.04, yb, zz - .08), (.04, yo, zz - .07), (.04, yo, zz + .07),
                                            (.04, yb, zz + .08)], 3)
                    s.tube_path(path, .011, 10)
                    for dz in (-.08, .08):
                        lo, hi = sorted((sy * by, sy * (by + .008)))
                        s.rbox((.012, lo, zz + dz - .022), (.068, hi, zz + dz + .022), .003, 1)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for zz in (-.66, .68):
                    for dz in (-.08, .08):
                        for dx in (.022, .058):
                            s.bolt((dx, sy * (by + .008), zz + dz + (.012 if dz > 0 else -.012)), (0, sy, 0), .0028,
                                   'socket', 6)
        # Vents on the front, a radiator with its loop of coolant pipe on the back.
        for yy in (-.33, .33):
            louvre_vent(paint, (-.03, yy, zf + .0018), (0, 1, 0), (1, 0, 0), .2, .2, 7, (0, 0, 1))
        with paint('Radiator') as s:
            s.rbox((bx0 + .06, -.42, zb - .006), (bx1 - .04, .42, zb + .001), .002, 1)
        with paint('Pipe') as s:
            pts = []
            n = 7
            for i in range(n):
                yy = -.38 + .76 * i / (n - 1)
                a, b = (bx0 + .085, bx1 - .065) if i % 2 == 0 else (bx1 - .065, bx0 + .085)
                pts += [(a, yy, zb - .011), (b, yy, zb - .011)]
            path = [(bx0 + .085, -.44, zb + .002), (bx0 + .085, -.40, zb - .011)] + pts + \
                   [(pts[-1][0], .40, zb - .011), (pts[-1][0], .44, zb + .002)]
            s.tube_path(geo.smooth_path(path, 3), .0055, 8)
        with paint('Clamp') as s:
            for i in range(7):
                yy = -.38 + .76 * i / 6
                for xx in (bx0 + .14, bx1 - .12):
                    s.box((xx - .006, yy - .009, zb - .0175), (xx + .006, yy + .009, zb - .005))
        # Connector bulkhead on the front under the deck's overhang; its harnesses run out to the corners and aft along
        # the sides to the pads, where the rocker-bogies' motors are fed.
        with paint('Frame') as s:
            s.rbox((-.02, -.1, zf), (.13, .1, zf + .007), .003, 1)
        with paint('Connector') as s:
            for xx, yy in ((.025, -.05), (.025, .05), (.09, -.05), (.09, .05)):
                cores.knurled(s, (xx, yy, zf + .007), (xx, yy, zf + .019), .016, 24, .0006)
                s.cylinder((xx, yy, zf + .019), (xx, yy, zf + .026), .012, 12)
        xh = .125
        for sy in (-1, 1):
            for k, (xx, yy) in enumerate(((.025, sy * .05), (.09, sy * .05))):
                xr = xh - .03 * k                               # two bundles, one above the other
                path = [(xx, yy, zf + .024), (xx, yy, zf + .034), (xr, sy * .15, zf + .034), (xr, sy * .45, zf + .034),
                        (xr, sy * (by + .0075), zf - .03), (xr, sy * (by + .0075), .55),
                        (xr - .05, sy * (by + .0075), .48), (pad_r * .2 + .03 * k, sy * (by + .0075), pad_z + pad_r + .03)]
                with paint('Harness') as s:
                    s.tube_path(geo.smooth_path(path, 4), .0075, 8)
        with paint('Clamp') as s:
            for sy in (-1, 1):
                for zz in (.62, .78):
                    for k in range(2):
                        clamp_band(s, (xh - .03 * k, sy * (by + .0075), zz), (0, 0, 1), .0075, .01, .0014, 8)
                    lo, hi = sorted((sy * by, sy * (by + .006)))
                    s.box((xh - .045, lo, zz - .006), (xh + .012, hi, zz + .006))
        # Deck: a honeycomb panel with an insert grid; troughs along both edges carry harnesses below the top, and a
        # rear shelf holds the differential bar, so nothing stands above the deck the payload sits on.
        yi, yo = Y - .085, Y - .035
        with paint('Deck') as s:
            s.rbox((d0, -yi, zs), (top, yi, Z), .003, 1)
            for sy in (-1, 1):
                lo, hi = sorted((sy * yi, sy * yo))
                s.rbox((d0, lo, zs), (trough, hi, Z), .002, 1)
                lo, hi = sorted((sy * (yo - .0006), sy * Y))
                s.rbox((d0 + .0003, lo, zs), (top, hi, Z), .002, 1)
            s.rbox((d0, -Y, -Z), (shelf, Y, zs + .002), .003, 1)
        for sy in (-1, 1):
            yt = sy * (yi + yo) / 2
            for k, dy in enumerate((-.009, .009)):
                path = [(trough + .0075, yt + dy, Z - .05), (trough + .0075, yt + dy, zs + .03),
                        (shelf + .0075, yt + dy, zs - .03), (shelf + .0075, yt + dy, zs - .06 - .03 * k)]
                with paint('Harness') as s:
                    s.tube_path(geo.smooth_path(path, 4), .0075, 8)
            with paint('Connector') as s:                      # where the trough bundles end: a bracket of receptacles
                s.rbox((trough, yt - .02, Z - .05), (trough + .014, yt + .02, Z - .03), .002, 1)
            with paint('Clamp') as s:
                for zz in (-.3, .1, .5):
                    s.rbox((trough, yt - .022, zz - .006), (trough + .0155, yt + .022, zz + .006), .002, 1)
                for k, dy in enumerate((-.009, .009)):
                    s.cylinder((shelf - .001, yt + dy, zs - .06 - .03 * k), (shelf + .004, yt + dy, zs - .06 - .03 * k),
                               .012, 10)
        hole = paint('Hole')
        with paint('Insert') as s:
            for i in range(9):
                for j in range(14):
                    yy, zz = -.4 + .1 * i, zs + .07 + .1 * j
                    insert(s, (top, yy, zz), (1, 0, 0), .0055, hole)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for j in range(8):
                    zz = zs + .03 + (Z - .03 - zs - .03) * j / 7
                    s.bolt((top - .0035, sy * (Y - .016), zz), (1, 0, 0), .0035, 'socket', 6)
        # The differential bar: a box beam across the rear shelf on a central pivot, rod ends at its tips.
        xd, zd = shelf, -Z + .1
        with paint('Diff') as s:
            s.rbox((xd + .001, -Y + .05, zd - .025), (top - .002, Y - .05, zd + .025), .004, 1)
            for sy in (-1, 1):
                s.cylinder((xd + .0095, sy * (Y - .03), zd - .028), (xd + .0095, sy * (Y - .03), zd + .028), .0085, 16)
        with paint('Pad') as s:
            s.cylinder((xd, 0, zd), (top - .0005, 0, zd), .055, 20)
            s.cylinder((xd - .0005, 0, zd), (xd + .006, 0, zd), .07, 20)
        with paint('Bolt') as s:
            for i in range(6):
                a = math.tau * i / 6
                s.bolt((top - .0035, math.cos(a) * .038, zd + math.sin(a) * .038), (1, 0, 0), .0045, 'socket', 6)
                s.bolt((xd + .006, math.cos(a + .5) * .064, zd + math.sin(a + .5) * .064), (1, 0, 0), .003, 'socket', 6)
            for sy in (-1, 1):
                s.cylinder((xd + .0095, sy * (Y - .03), zd - .036), (xd + .0095, sy * (Y - .03), zd + .036), .004, 8)
        # Belly: a plate with stiffeners.
        with paint('Belly') as s:
            s.rbox((-X + .008, -by + .02, zb + .02), (bx0 + .002, by - .02, zf - .02), .003, 1)
            for yy in (-.3, 0., .3):
                s.rbox((-X, yy - .025, zb + .05), (-X + .012, yy + .025, zf - .05), .004, 1)
        with paint('Rivet') as s:
            for yy in (-.3, 0., .3):
                for dy in (-.017, .017):
                    rivet_row(s, (-X, yy + dy, zb + .07), (-X, yy + dy, zf - .07), (-1, 0, 0), .07, .002)
        return s


# -- ChassisL: the Lunar Roving Vehicle's frame ------------------------------------------------------------------------
def beaded(paint, lo, hi, pitch=.075, bead=.016, h=.0045, along='Y', slot='Floor'):
    """A beaded aluminium floor panel: a sheet from lo to hi (part X is its thickness) with pressed ribs on top, one every
    'pitch', running along 'along' ('Y' across the body, 'Z' fore and aft)."""
    lo, hi = Vector(lo), Vector(hi)
    with paint(slot) as s:
        s.rbox(lo, hi, .0015, 1)
        k, o = (2, 1) if along == 'Y' else (1, 2)     # the axis the beads step along, the one they run along
        u = Vector((0, 0, 0))
        u[k] = 1
        n_ = u.cross(Vector((1, 0, 0)))
        a, b = lo[o] + .02, hi[o] - .02
        t0, t1 = (a, b) if n_[o] > 0 else (-b, -a)
        span = hi[k] - lo[k]
        n = max(1, int(span / pitch))
        outline = [(-bead / 2, 0), (bead / 2, 0), (bead * .28, h), (-bead * .28, h)]
        for i in range(n):
            origin = Vector((hi.x - .0005, 0, 0))
            origin[k] = lo[k] + span * (i + .5) / n
            s.prism(outline, origin, u, (1, 0, 0), t0, t1)


class ChassisL:
    SURFACES = ['Frame', 'Gusset', 'Plate', 'Floor', 'Tread', 'Bay', 'Bumper', 'Bolt', 'Rivet', 'Hinge', 'Cable',
                'Clamp', 'Connector', 'Hole', 'Fitting']

    def __init__(self, p, slots):
        self.p, self.slots = p, slots
        self.x, self.y, self.z = p['size']

    def build(self):
        s = Shape()
        paint = Painter(s, self.slots)
        X, Y, Z = self.x / 2, self.y / 2, self.z / 2           # .08, .50, 1.55
        ri = Y - .05                                           # side rails' inner face
        bw = .25                                               # half width of the battery bay
        zb0, zb1 = .84, Z - .05                                # the bay, front to back
        mounts = (-1.1, 0., 1.1)                               # where the corners bolt on (dims, ready-made rovers)
        ml = .16                                               # half length of a mounting plate
        floor = X - .006                                       # floor sheets' top; beads reach the top
        # Side rails: a welded truss of two box chords, posts and diagonals, with thick plates where corners mount.
        with paint('Frame') as s:
            for sy in (-1, 1):
                lo, hi = sorted((sy * ri, sy * Y))
                s.rbox((X - .03, lo, -Z), (X, hi, Z), .003, 1)             # top chord
                s.rbox((-X, lo, -Z), (-X + .03, hi, Z), .003, 1)           # bottom chord
                lo, hi = sorted((sy * (ri + .005), sy * (Y - .005)))
                posts = [-Z + .05, -1.36, -.84, -.6, -.32, .3, .6, .84, 1.36, Z - .05]
                for zz in posts:
                    s.rbox((-X + .028, lo, zz - .0125), (X - .028, hi, zz + .0125), .002, 1)
                for a, b in zip(posts, posts[1:]):
                    if any(a - .01 < m - ml and b + .01 > m + ml or abs((a + b) / 2 - m) < ml for m in mounts):
                        continue
                    up = (X - .03, sy * (Y - .025), b - .012)
                    dn = (-X + .03, sy * (Y - .025), a + .012)
                    if posts.index(a) % 2:
                        up, dn = (X - .03, sy * (Y - .025), a + .012), (-X + .03, sy * (Y - .025), b - .012)
                    s.beam(dn, up, .036, .022, (0, sy, 0))
        with paint('Plate') as s:                              # corner mounting plates, flat at Y +-0.50
            for sy in (-1, 1):
                for m in mounts:
                    lo, hi = sorted((sy * (ri + .004), sy * (Y - .0035)))
                    s.rbox((-X + .002, lo, m - ml), (X - .002, hi, m + ml), .004, 1)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for m in mounts:
                    for xx in (-X + .03, 0, X - .03):
                        for dz in (-ml + .03, -ml * .35, ml * .35, ml - .03):
                            s.bolt((xx, sy * (Y - .0035), m + dz), (0, sy, 0), .0045, 'hex', 6)
        # End beams and cross tubes: round tube across, welded into the rails with gussets at the corners.
        with paint('Frame') as s:
            for sz in (-1, 1):
                lo, hi = sorted((sz * (Z - .045), sz * Z))
                s.rbox((-X + .004, -ri - .001, lo), (X - .004, ri + .001, hi), .004, 1)
            s.rbox((-X + .004, -ri - .001, zb0 - .04), (X - .004, ri + .001, zb0), .004, 1)   # the bay's back wall
            crosses = [-1.25, -.9, -.6, -.25, .1]
            for zz in crosses:
                s.cylinder((.035, -ri - .002, zz), (.035, ri + .002, zz), .022, 14)
            for zz in (.43, .76):                              # under the foot well
                s.cylinder((-.012, -ri - .002, zz), (-.012, ri + .002, zz), .02, 14)
            for sy in (-1, 1):                                 # bay walls: channels from the back wall to the nose
                lo, hi = sorted((sy * bw, sy * (bw + .03)))
                s.rbox((-X + .004, lo, zb0 - .001), (X - .004, hi, Z - .044), .003, 1)
                s.cylinder((.035, sy * (bw + .03), 1.17), (.035, sy * (ri + .002), 1.17), .02, 14)
        with paint('Gusset') as s:                             # flat gussets where the cross tubes meet the rails
            for sy in (-1, 1):
                for zz in crosses:
                    for sz in (-1, 1):
                        s.prism([(0, 0), (.06, 0), (0, .06)], (.054, sy * (ri - .001), zz + sz * .02), (0, -sy, 0),
                                (0, 0, sz), -.002, .002)
        # Hinges where the frame folded for the trip in the lander's bay: knuckles on the top chords, pins through them.
        with paint('Hinge') as s:
            for sy in (-1, 1):
                for sz in (-1, 1):
                    zz = sz * .6
                    for dz in (-.03, 0., .03):
                        s.cylinder((X - .014, sy * (ri - .006), zz + dz - .013), (X - .014, sy * (ri - .006), zz + dz + .013),
                                   .013, 12)
                    s.cylinder((X - .014, sy * (ri - .006), zz - .05), (X - .014, sy * (ri - .006), zz + .05), .005, 8)
        # Floors: beaded sheets over the rear deck, the crew area and the side decks beside the bay.
        beaded(paint, (floor - .004, -ri, -Z + .046), (floor, ri, -.62), along='Y')
        beaded(paint, (floor - .004, -ri, -.58), (floor, ri, .38), along='Y')
        for sy in (-1, 1):
            lo, hi = sorted((sy * (bw + .031), sy * ri))
            beaded(paint, (floor - .004, lo, zb0 + .001), (floor, hi, Z - .046), pitch=.09, along='Z')
        # Foot rests: a lowered foot well and an angled toe board for each of the two seats, with a raised tread.
        with paint('Floor') as s:
            s.rbox((.012, -ri, .4), (.017, ri, zb0 - .041), .0015, 1)
        d = V(.058, 0, .12).normalized()                   # toe boards rise toward the front
        nrm = d.cross(V(0, 1, 0)).normalized()
        if nrm.x < 0:
            nrm = -nrm
        with paint('Plate') as s:
            for sy in (-1, 1):
                s.obox(V(.046, sy * .245, .72), nrm * .0025, V(0, .19, 0), d * .067)
        with paint('Tread') as s:
            for sy in (-1, 1):
                for i in range(5):
                    for j in range(9):
                        p = V(.046, sy * .245, .72) + d * (-.05 + .025 * i) + V(0, -.16 + .04 * j, 0) + nrm * .0025
                        s.bolt(p, nrm, .0045, 'button', 6)
        with paint('Fitting') as s:                            # seat tie-down plates, flush on the crew floor
            for sy in (-1, 1):
                for zz in (-.42, .12):
                    for yy in (.08, .42):
                        s.rbox((floor - .001, sy * yy - .025, zz - .03), (floor + .002, sy * yy + .025, zz + .03),
                               .002, 1)
            for i in range(3):                                 # cargo tie-down rings on the rear deck
                for sy in (-1, 1):
                    zz = -1.4 + .35 * i
                    s.tube((floor - .001, sy * .4, zz), (floor + .002, sy * .4, zz), .018, .011, 12)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for zz in (-.42, .12):
                    for yy in (.08, .42):
                        for dz in (-.018, .018):
                            s.bolt((floor + .002, sy * yy, zz + dz), (1, 0, 0), .004, 'socket', 6)
        # The battery bay: a beaded tray low between the channels, rubber pads, drain holes, a connector on its back.
        beaded(paint, (-X, -bw, zb0), (-X + .012, bw, Z - .045), pitch=.1, along='Y', slot='Bay')
        with paint('Bumper') as s:
            for sy in (-1, 1):
                for zz in (zb0 + .12, Z - .17):
                    lo, hi = sorted((sy * bw, sy * (bw - .008)))
                    s.rbox((-X + .03, lo, zz - .05), (X - .03, hi, zz + .05), .002, 1)
        with paint('Hole') as s:
            for yy in (-.18, .18):
                for zz in (zb0 + .05, Z - .1):
                    s.cylinder((-X + .0115, yy, zz), (-X + .0125, yy, zz), .01, 10)
        with paint('Connector') as s:
            s.rbox((-.03, -.06, zb0 - .001), (.04, .06, zb0 + .012), .003, 1)
            for yy in (-.03, .03):
                cores.knurled(s, (.005, yy, zb0 + .012), (.005, yy, zb0 + .026), .016, 24, .0006)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for zz in (zb0 + .1, 1.17, Z - .1):
                    s.bolt((0, sy * bw, zz), (0, -sy, 0), .004, 'socket', 6)
        # Cable runs: from the bay's connector along the inner faces of the rails to the rear deck, in P-clamps.
        for sy in (-1, 1):
            path = [(.005 + .0, sy * .03, zb0 - .002), (.005, sy * .03, zb0 - .06), (-.02, sy * .2, zb0 - .1),
                    (-.03, sy * (ri - .02), zb0 - .2), (-.03, sy * (ri - .02), -1.3), (-.01, sy * (ri - .02), -1.42),
                    (floor - .01, sy * (ri - .02), -1.46)]
            with paint('Cable') as s:
                s.tube_path(geo.smooth_path(path, 4), .009, 8)
            with paint('Clamp') as s:
                for zz in (-1.1, -.75, -.4, .0, .35):
                    clamp_band(s, (-.03, sy * (ri - .02), zz), (0, 0, 1), .009, .012, .0016, 8)
                    lo, hi = sorted((sy * (ri - .009), sy * (ri + .001)))
                    s.box((-.04, lo, zz - .006), (-.02, hi, zz + .006))
        with paint('Rivet') as s:                              # floor sheets riveted to the rails' top chords
            for a, b in ((-Z + .07, -.62), (-.58, .38)):
                for yy in (ri - .012, -(ri - .012)):
                    rivet_row(s, (floor, yy, a + .02), (floor, yy, b - .02), (1, 0, 0), .06, .0026)
        return s


# -- ChassisDune: a desert racer's tube frame ---------------------------------------------------------------------------
def bent(points, radius, per=5):
    """A polyline with each corner bent round (a tube bender's work): straight runs joined by arcs of about 'radius'."""
    P = [Vector(p) for p in points]
    out = [P[0]]
    for a, c, b in zip(P, P[1:], P[2:]):
        u, w = (a - c), (b - c)
        lu, lw = u.length, w.length
        u.normalize()
        w.normalize()
        ang = math.acos(max(-1., min(1., u.dot(w))))
        d = min(radius / max(math.tan(ang / 2), 1e-6), lu * .45, lw * .45)
        p0, p2 = c + u * d, c + w * d
        for k in range(per + 1):
            t = k / per
            out.append(p0 * (1 - t) ** 2 + c * 2 * t * (1 - t) + p2 * t * t)
    out.append(P[-1])
    return out


def weld(s, centre, axis, r, n=12):
    """A weld bead round a tube where it meets another: a ring a little fatter than the tube."""
    c, d = Vector(centre), Vector(axis).normalized()
    u, w = geo.basis(d)
    ring = [c + (u * math.cos(math.tau * i / n) + w * math.sin(math.tau * i / n)) * (r + .0008) for i in range(n)]
    s.tube_path(ring, .0022, 5, cap=False, closed=True)


class ChassisDune:
    SURFACES = ['Tube', 'Weld', 'Plate', 'Floor', 'Skid', 'Hood', 'Fastener', 'Bolt', 'Rivet', 'Lamp', 'Reflector',
                'Lens', 'Strap', 'Gusset', 'Tab']

    def __init__(self, p, slots):
        self.p, self.slots = p, slots
        self.x, self.y, self.z = p['size']
        self.top = p['hoopTop']

    def build(self):
        s = Shape()
        paint = Painter(s, self.slots)
        X, Y, Z = self.x / 2, self.y / 2, self.z / 2           # .175, .60, 1.70
        r = .016                                               # 1.25 inch chromoly
        rh = .025                                              # the roll hoop: 2 inch
        xl0, xl1 = -X + .0, -X + .07                           # lower rails (box section), X
        yl = Y - .015                                          # lower rails' centre, Y
        xu, yu = X - r - .002, Y - r - .002                    # upper rails' centre
        floor = xl1 + .005                                     # floor pan top: -0.10, where seats and batteries sit
        zh = sum(self.p['hoop']['z']) / 2                      # roll hoop -0.45
        zd = .8                                                # dash hoop / firewall
        zr, zf = -Z + .08, Z - .15                             # rear and front ends of the rails
        mounts = (-1.25, 1.25)                                 # corner mounting plates (dims, ready-made rovers)
        posts = [zr, -1.43, -1.07, zh, zd, 1.07, 1.43, zf]
        with paint('Tube') as s:
            for sy in (-1, 1):
                lo, hi = sorted((sy * (Y - .03), sy * Y))
                s.rbox((xl0, lo, zr - .02), (xl1, hi, zf + .02), .003, 1)                 # lower rail, box section
                s.cylinder((xu, sy * yu, zr - .02), (xu, sy * yu, zf + .02), r, 12)      # upper rail and door bar
                for zz in posts:
                    s.cylinder((xl1 - .005, sy * yu, zz), (xu, sy * yu, zz), r, 12)
                for a, b in zip(posts, posts[1:]):              # diagonals in the side bays that carry no plate
                    if a < zh < b or a < zd < b or any(a - .01 <= m - .18 and b + .01 >= m + .18 for m in mounts):
                        continue
                    if zh <= a and b <= zd:
                        continue                               # the cockpit side stays open
                    s.cylinder((xl1 - .005, sy * yu, a + .02), (xu - .005, sy * yu, b - .02), r * .9, 10)
            for zz in (zr, -1.25, -.9, zh, 0., .4, zd, 1.25, zf):                         # floor cross tubes
                s.cylinder((xl0 + .035, -yl, zz), (xl0 + .035, yl, zz), r, 12)
            for zz in (zr, zh, zd, zf):                                                     # top cross tubes
                s.cylinder((xu, -yu, zz), (xu, yu, zz), r, 12)
            # Bumpers bent from the upper rails round the nose and the tail.
            for sz, z0, z1 in ((1, zf, Z - r - .001), (-1, zr, -Z + r + .001)):
                path = bent([(xu, -yu, z0), (xu - .03, -yu + .08, z1), (xu - .03, yu - .08, z1), (xu, yu, z0)], .08)
                s.tube_path(path, r, 12)
                path = bent([(xl1 - .01, -yl + .02, z0 + sz * .02), (-.07, -yl + .14, z1 - sz * .002),
                             (-.07, yl - .14, z1 - sz * .002), (xl1 - .01, yl - .02, z0 + sz * .02)], .08)
                s.tube_path(path, r * .9, 10)
                for yy in (-.2, .2):                                                       # bumper uprights
                    s.cylinder((-.07, yy, z1 - sz * .004), (xu - .03, yy, z1 - sz * .004), r * .9, 10)
            # The roll hoop with its harness bar, rear braces and a lamp bar across the top.
            yp = (Y + self.p['hoop']['halfWidth']) / 2 - .003                              # posts .572, welds inside Y .60
            xt = self.top - rh                                                              # top bar 1.15
            hoop = bent([(xl1 - .005, -yp, zh), (xt, -yp, zh), (xt, yp, zh), (xl1 - .005, yp, zh)], .16, 7)
            s.tube_path(hoop, rh, 14)
            s.cylinder((.55, -yp, zh), (.55, yp, zh), r * 1.1, 12)                         # harness bar
            for sy in (-1, 1):
                path = bent([(xt - .12, sy * (yp - .03), zh - .01), (xu + .05, sy * (yu - .01), -1.33),
                             (xu, sy * yu, -1.36)], .05)
                s.tube_path(path, r * 1.05, 12)
        # Weld beads where tubes meet.
        with paint('Weld') as s:
            for sy in (-1, 1):
                for zz in posts:
                    weld(s, (xl1 + .002, sy * yu, zz), (1, 0, 0), r, 10)
                    weld(s, (xu - r - .002, sy * yu, zz), (1, 0, 0), r, 10)
                weld(s, (xl1 + .004, sy * yp, zh), (1, 0, 0), rh, 12)
                weld(s, (.55, sy * (yp - rh - .002), zh), (0, 1, 0), r * 1.1, 10)
        # Corner mounting plates on both sides, flat at Y +-0.60, gusseted into the rails.
        with paint('Plate') as s:
            for sy in (-1, 1):
                for m in mounts:
                    lo, hi = sorted((sy * (Y - .011), sy * (Y - .0035)))
                    s.rbox((-X + .004, lo, m - .2), (X - .004, hi, m + .24), .005, 1)
        with paint('Bolt') as s:
            for sy in (-1, 1):
                for m in mounts:
                    for xx in (-X + .03, -.06, .06, X - .03):
                        for dz in (-.17, .0, .21):
                            s.bolt((xx, sy * (Y - .0035), m + dz), (0, sy, 0), .0045, 'hex', 6)
        with paint('Gusset') as s:
            for sy in (-1, 1):
                for zz in (zh, zd):
                    for sz in (-1, 1):
                        s.prism([(0, 0), (.07, 0), (0, .07)], (xu - r - .001, sy * (yu - .002), zz + sz * r),
                                (-1, 0, 0), (0, 0, sz), -.002, .002)
                for sz in (-1, 1):                              # hoop to rail
                    s.prism([(0, 0), (.09, 0), (0, .09)], (xu + r + .001, sy * yp, zh + sz * rh), (1, 0, 0), (0, 0, sz),
                            -.0025, .0025)
        # Floor pan over the cockpit and the rear tray, skid plate under the nose, a firewall at the dash hoop.
        with paint('Floor') as s:
            s.rbox((floor - .004, -Y + .03, zr + .02), (floor, Y - .03, zd - .02), .0015, 1)
            s.rbox((xl0 + .03, -.5, zd), (xu - .02, .5, zd + .004), .0015, 1)                # firewall
        with paint('Rivet') as s:
            for zz in (zr + .04, -1.25, -.9, zh, 0., .4, zd - .04):
                rivet_row(s, (floor, -Y + .05, zz), (floor, Y - .05, zz), (1, 0, 0), .07, .0026)
            for sy in (-1, 1):
                rivet_row(s, (floor, sy * (Y - .045), zr + .05), (floor, sy * (Y - .045), zd - .05), (1, 0, 0), .09, .0026)
        with paint('Skid') as s:
            path = [(-X + .004, 0, zd - .05), (-X + .004, 0, 1.42), (-.075, 0, Z - .03)]
            prof = [(-.004, -.5), (.004, -.5), (.004, .5), (-.004, .5)]
            s.sweep(bent(path, .1, 4), prof, (0, 1, 0))
        with paint('Fastener') as s:
            for zz in (.85, 1.05, 1.25):
                for yy in (-.4, 0., .4):
                    s.bolt((-X + .003, yy, zz), (-1, 0, 0), .006, 'button', 8)
        # Rear tray: tie-down rails and straps for two batteries side by side.
        with paint('Tab') as s:
            for yy in (-.5, -.012, .5):
                s.rbox((floor - .001, yy - .012, -1.6), (floor + .025, yy + .012, -.55), .002, 1)
            for yy in (-.25, .25):
                for zz in (-1.45, -.7):
                    s.tube((floor + .015, yy, zz), (floor + .015 + .004, yy, zz), .02, .012, 10)
        with paint('Strap') as s:
            for yy in (-.25, .25):
                s.rbox((floor, yy - .02, -1.55), (floor + .003, yy + .02, -.6), .001, 1)
        # Hood: a sheet over the nose with quarter-turn fasteners; the core goes on it.
        beaded(paint, (X - .0085, -Y + .04, zd + .02), (X - .0045, Y - .04, zf + .03), pitch=.19, bead=.03, h=.004,
               along='Z', slot='Hood')
        with paint('Hood') as s:                               # the sheet's edges folded down over the tubes
            for sy in (-1, 1):
                lo, hi = sorted((sy * (Y - .04), sy * (Y - .043)))
                s.box((X - .035, lo, zd + .02), (X - .0045, hi, zf + .03))
        with paint('Fastener') as s:
            for sy in (-1, 1):
                for zz in (zd + .07, (zd + zf) / 2, zf - .03):
                    s.cylinder((X - .005, sy * (Y - .08), zz), (X - .0028, sy * (Y - .08), zz), .009, 10)
                    s.box((X - .003, sy * (Y - .08) - .007, zz - .0012), (X - .0012, sy * (Y - .08) + .007, zz + .0012))
        # Lamp bar: four round lamps on brackets in front of the hoop's top bar.
        zl = zh + rh + .03
        with paint('Tube') as s:
            s.rbox((xt - .07, -.48, zh + rh - .004), (xt - .045, .48, zh + rh + .012), .003, 1)
        for yy in (-.39, -.13, .13, .39):
            with paint('Lamp') as s:
                s.rbox((xt - .07, yy - .01, zh + rh + .004), (xt - .02, yy + .01, zl - .025), .002, 1)
                s.lathe([(0, -.03), (.048, -.03), (.055, .0), (.058, .035), (.05, .04), (0, .04)], (xt - .036, yy, zl),
                        (0, 0, 1), 20)
            with paint('Reflector') as s:
                s.cylinder((xt - .036, yy, zl + .036), (xt - .036, yy, zl + .0395), .049, 20)
            with paint('Lens') as s:
                s.lathe([(0, .039), (.0505, .039), (.047, .046), (0, .05)], (xt - .036, yy, zl), (0, 0, 1), 20)
        return s


BODIES = {'ChassisS': ChassisS, 'ChassisM': ChassisM, 'ChassisL': ChassisL, 'ChassisDune': ChassisDune}


def vm(name, p, coll, mat):
    """The picking mesh: the collider boxes, so a held part snaps where it will rest."""
    s = Shape(p['subparts'][0]['pivot'])
    for h in p['hulls']:                   # each a hair smaller, so boxes that touch share no edge
        s.box([v + .0003 for v in h['box']['min']], [v - .0003 for v in h['box']['max']])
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
    # The middle body splice hides the centre of each large side face from the packing ray,
    # although almost the entire panel is exposed. Retain the left panel's texel density for its pencil mark.
    visible = (lambda face: face.material_index == slots.index['Panel'] and face.normal.x < -.9
               and face.calc_area() > .2) if name == 'ChassisM' else None
    cores.pack([obj], mount=False, visible_face=visible)
    vm(name, p, coll, geo.material(spec.material_name(p['set'])))
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{name}.blend'), compress=True)
    print('SAVED', name, flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    build(argv[argv.index('--part') + 1])


if __name__ == '__main__':
    main()
