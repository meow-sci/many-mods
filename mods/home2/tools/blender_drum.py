"""Build the home2 drum from assets/home2-dims.json: art/home2.blend and assets/Meshes/Home2.glb.

    blender --background --factory-startup --python-exit-code 1 --python tools/blender_drum.py

Blender +Z is the spin axis, end A (the docking end) at -Z; the exporter turns (x, y, z) into the game's (z, x, y), so an angle
here is the contract's theta (from game +Y towards +Z). The floor is exactly the colliders' facets (apothem = floorRadiusM); lips, spokes,
hubs, spine and cables are the colliders' boxes and cylinders. Relief on the outside is cut INTO the solid. What the mod's code only
shows somewhere (turntable, sled, cabins, ladder, searchlight head, light bar piece, weights, lit lights) is built round its own origin.

The game draws one material per mesh. The shell needs three (outside hull, inside floor, farmland), hence the extra Home2_Floor
and Home2_Farm meshes: together they are the floor, one quad for every half facet and 10 m.
"""
import json
import math
import random
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

MOD = Path(__file__).resolve().parents[1]
ROOT = MOD.parents[1]
sys.path[:0] = [str(MOD / 'art'), str(ROOT / 'tools' / 'modeling')]
import sheets  # noqa: E402
from export_parts import TO_KSA, evaluated_geometry  # noqa: E402
from part_format import Glb  # noqa: E402

D = json.loads((MOD / 'assets' / 'home2-dims.json').read_text())
FLOOR, HALF = D['floorRadiusM'], D['lengthM'] / 2
FACETS, PHASE = D['floorFacets'], math.radians(D['floorFacetPhaseDeg'])
OUTER = FLOOR + D['shellThicknessM']
LIP_TOP, LIP_X = FLOOR - D['lipHeightM'], HALF - D['lipThicknessM']
OUT_X, IN_X, HUB = D['spokeOuterX'], D['spokeInnerX'], D['hubRadiusM']     # a hub and its spokes: outer face, inner face, radius
SPOKE_HALF, SPINE, TABLE = D['spokeWidthM'] / 2, D['spineRadiusM'], D['turntableRadiusM']
SPOKES = [math.radians(D['spokePhaseDeg'] + k * 360 / D['spokeCount']) for k in range(D['spokeCount'])]

COLS = FACETS * 2                                   # half facets; column c spans angles (c, c+1) * STEP from the phase
STEP = math.tau / COLS
SYSTEM, COVER = D['counterweights'], D['counterweights']['cover']
ACROSS = [r for r in SYSTEM['rods'] if r['along'] == 'radius']
TRIMS = [r for r in SYSTEM['rods'] if r['along'] == 'axis']
CHANNEL, CHANNEL_FLOOR = 3.2, FLOOR + 1.5           # the tube along the wall goes this far into the shell; half its width
FLAT = math.cos(math.pi / FACETS)                   # apothem / corner radius
RING = 4.0                                          # width of the bands that close the shell at both ends
SKIN, GLASS, LONGERON = OUTER - .55, OUTER - 1.0, OUTER - .20      # corner radii of the outside relief
SECTOR = COLS // 6
assert COLS % 6 == 0, 'strip borders must fall on half facets'
FIRST = 0                                           # column where the first land strip starts


def polar(r, angle, x):
    """Game cylindrical coordinates to Blender's axes."""
    return Vector((r * math.cos(angle), r * math.sin(angle), x))


def radial(angle):
    return Vector((math.cos(angle), math.sin(angle), 0))


AXIS = Vector((0, 0, 1))
OUTWARDS, ROUND_AXIS = Vector((1, 0, 0)), Vector((0, 1, 0))     # a moving sub-part's own axes: away from the drum's axis, round it, along it


def polygon(apothem, col, facets=FACETS):
    """Radius of a regular polygon (facet 0 centred on the phase) at half-facet line `col`."""
    size = math.tau / facets
    return apothem / math.cos(math.remainder(col * STEP, size))


class Builder:
    """Collects triangles with their own UVs and normals; winding follows the wanted normal."""

    def __init__(self, sheet):
        self.sheet, self.points, self.uvs, self.normals, self.faces = sheet, [], [], [], []

    def face(self, points, band, metres, normals):
        """points: 3 or 4 corners in order; metres: (u, v) of each on the band; normals: one, or one per corner."""
        if isinstance(normals, Vector):
            normals = [normals] * len(points)
        kept = [i for i in range(len(points)) if (points[i] - points[i - 1]).length > 1e-6]
        if len(kept) < 3:
            return
        a, b, c = (points[i] for i in kept[:3])
        if (b - a).cross(c - a).dot(sum((normals[i] for i in kept), Vector())) < 0:
            kept.reverse()
        start = len(self.points)
        for i in kept:
            self.points.append(points[i])
            self.normals.append(normals[i].normalized())
            self.uvs.append(sheets.uv(self.sheet, band, *metres[i]) if self.sheet in sheets.SHEETS else metres[i])
        self.faces.append(tuple(range(start, start + len(kept))))

    def box(self, centre, axes, half, bands, skip=()):
        """axes: three unit vectors, half: half sizes. bands: one band, or per axis. UVs run along the longest side."""
        for i in range(3):
            j, k = (i + 1) % 3, (i + 2) % 3
            if half[j] < half[k]:
                j, k = k, j
            band = bands if isinstance(bands, str) else bands[i]
            high = sheets.rows(self.sheet)[band][2] if self.sheet in sheets.SHEETS else 1e9
            for sign in (-1, 1):
                if (i, sign) in skip:
                    continue
                middle = centre + axes[i] * half[i] * sign
                corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
                self.face([middle + axes[j] * half[j] * s + axes[k] * half[k] * t for s, t in corners], band,
                          [((s + 1) * half[j], min((t + 1) * half[k], high)) for s, t in corners], axes[i] * sign)

    def tube(self, a, b, radius, sides, band, start=0., width=None):
        """Smooth open tube; the band's height wraps round it (or `width` metres of it per side, repeating)."""
        along = (b - a).normalized()
        side = along.orthogonal().normalized()
        other = along.cross(side)
        length, high = (b - a).length, sheets.rows(self.sheet)[band][2]
        for i in range(sides):
            n = [side * math.cos(math.tau * t / sides) + other * math.sin(math.tau * t / sides) for t in (i, i + 1)]
            if width:
                per = int(high / width)
                v0 = (i % per) * width
                v = (v0, v0 + width)
            else:
                v = (high * i / sides, high * (i + 1) / sides)
            self.face([a + n[0] * radius, b + n[0] * radius, b + n[1] * radius, a + n[1] * radius], band,
                      [(start, v[0]), (start + length, v[0]), (start + length, v[1]), (start, v[1])], [n[0], n[0], n[1], n[1]])

    def ring(self, lower, upper, count, band, v, normal, repeats, phase=0., first=0, last=None):
        """Strip between two circles or polygons. lower/upper: i -> (radius, x). U runs round `repeats` times."""
        tile = sheets.SHEETS[self.sheet][0]
        for i in range(first, last if last is not None else count):
            at = [phase + math.tau * k / count for k in (i, i + 1)]
            p = [polar(lower(i)[0], at[0], lower(i)[1]), polar(lower(i + 1)[0], at[1], lower(i + 1)[1]),
                 polar(upper(i + 1)[0], at[1], upper(i + 1)[1]), polar(upper(i)[0], at[0], upper(i)[1])]
            u = [tile * repeats * k / count for k in (i, i + 1)]
            n = [normal(at[0]), normal(at[1]), normal(at[1]), normal(at[0])]
            self.face(p, band, [(u[0], v[0]), (u[1], v[0]), (u[1], v[1]), (u[0], v[1])], n)

    def object(self, name, collection, material):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        layer = mesh.uv_layers.new(name='UVMap')
        layer.uv.foreach_set('vector', [c for uv in self.uvs for c in uv])
        mesh.normals_split_custom_set([tuple(n) for n in self.normals])
        if material:
            mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        return obj


def strip_of(col):
    """(strip 0..5, column inside the strip). Even strips are land, odd ones windows."""
    local = (col - FIRST) % COLS
    return local // SECTOR, local % SECTOR


# ---- inside ----

def cells(start, stop, size=10.):
    """Break points along the axis: multiples of `size` between start and stop."""
    inner = [k * size for k in range(math.ceil(start / size + 1e-6), math.ceil(stop / size - 1e-6))]
    return [start, *inner, stop]


ALONG = 20 * math.ceil((HALF + 60) / 20)            # keeps U above 0 along the axis, in whole tiles of 20 m
H = sheets.HALF_FACET
DEG = math.degrees(STEP)                            # degrees in a half facet
LIGHTS = D['roadLights']
PITCH = LIGHTS['rows'][0]['spacingM']               # the road band has a light every PITCH metres, the first half a pitch in
# The roads are where the dimensions file has rows of lights: a road along the drum has its centre line on each angle of a row
# along the axis, a cross road 10 m wide its centre line on each x of a row round it.
ROADS = {round(a / DEG) % COLS: row for row in LIGHTS['rows'] if row['along'] == 'axis' for a in row['anglesDeg']}
ROUND = [row for row in LIGHTS['rows'] if row['along'] == 'round']
CROSSINGS = sorted({x - 5. for row in ROUND for x in row['xsM']})
APRON = 10 * math.ceil((max(row['lastM'] for row in LIGHTS['rows'] if row['along'] == 'axis') + PITCH / 2) / 10)     # the fields end here
assert all(row['firstM'] == -row['lastM'] for row in LIGHTS['rows'] if row['along'] == 'axis') and APRON < HALF, 'both ends are alike'
DITCHES = (11, SECTOR - 12)                         # the half facets of a farm strip with an irrigation channel along the drum
assert all(abs(a / DEG - round(a / DEG)) < 1e-9 for row in LIGHTS['rows'] if row['along'] == 'axis' for a in row['anglesDeg']), \
    'a road along the drum has its centre line between two half facets'


def cross_road(c, crossing):
    """Texture metres along the road band at the two sides of half facet c, where a cross road passes at this crossing; else None.
    The band's lights then lie on the angles of the row's span."""
    low, mid = (c % COLS) * DEG, (c % COLS + .5) * DEG
    for row in ROUND:
        if crossing + 5 not in row['xsM']:
            continue
        reach, scale = 1.5 * row['spacingDeg'], PITCH / row['spacingDeg']
        for first, last in row['spansDeg']:
            if first - reach <= mid <= last + reach:
                u = (low - first) * scale + PITCH / 2
                return u, u + DEG * scale
    return None


def crops(rng, quarters, count):
    """A crop for every field of a farm strip, never the same as the field before it or beside it."""
    out = []
    for q in range(quarters):
        out.append([])
        for i in range(count):
            taken = {out[q][i - 1] if i else None, out[q - 1][i] if q else None}
            out[q].append(rng.choice([crop for crop in sheets.CROPS if crop not in taken]))
    return out


def floor():
    """The land and farm strips from lip to lip, one quad per half facet and 10 m: (floor, farmland). Both ends are alike: the last 10 m
    are an apron of deck plates all round, where the roads end, the spokes stand and the cabins come down."""
    b, farm, rng, sow = Builder('Floor'), Builder('Farm'), random.Random(2), random.Random(7)
    xs = sorted({*cells(-HALF, HALF), *(x + 5. for x in CROSSINGS), COVER['minX'], COVER['maxX']})
    block = {}
    fields = {strip: crops(sow, 4, len(CROSSINGS) + 1) for strip in range(1, 6, 2)}
    for c in range(COLS):
        strip, k = strip_of(c)
        land = strip % 2 == 0
        a0, a1 = PHASE + c * STEP, PHASE + (c + 1) * STEP
        # Under a tube the floor is open: the weight's channel is there.
        covered = any(abs(math.remainder((a0 + a1) / 2 - math.radians(t['angleDeg']), math.tau)) < STEP for t in TRIMS)
        r0, r1 = polygon(FLOOR, c), polygon(FLOOR, c + 1)
        normal = -radial(PHASE + (c // 2 * 2 + (c % 2) * 2) * STEP)     # the facet's own flat normal
        road = ROADS.get(c) or ROADS.get((c + 1) % COLS)
        for x0, x1 in zip(xs, xs[1:]):
            if covered and x0 >= COVER['minX'] and x1 <= COVER['maxX']:
                continue
            corners = [polar(r0, a0, x0), polar(r1, a1, x0), polar(r1, a1, x1), polar(r0, a0, x1)]
            crossing = next((s for s in CROSSINGS if s <= x0 < s + 10), None)
            offset = rng.randrange(4) * 5.
            flip = rng.random() < .5
            v = (0., H)
            foot = x0 >= IN_X - 1e-6 or x1 <= -IN_X + 1e-6
            if x0 >= APRON or x1 <= -APRON or foot and any(
                    abs(math.remainder((a0 + a1) / 2 - spoke, math.tau)) * FLOOR < SPOKE_HALF + H for spoke in SPOKES):
                target, band = b, 'deck'                                 # the apron, and the plates a spoke stands on
            elif road:
                # Half a road on each side of its centre line, walkways on the outer sides, the lights on the row's places.
                target, band, flip = b, 'road', False
                offset = (PITCH / 2 - road['firstM'] - ALONG) % PITCH
                v = (0., H) if c % COLS in ROADS else (H, 0.)
                offset += 0 if v[0] else 2 * PITCH                      # the two halves are not each other's mirror image
            elif crossing is not None and (u := cross_road(c, crossing)):
                w = (H, 0.) if x0 - crossing < 5 else (0., H)           # towards the cross road's centre line, then away from it
                u = u if w[0] else (u[0] + 3 * PITCH, u[1] + 3 * PITCH)
                b.face(corners, 'road', [(u[0], w[0]), (u[1], w[0]), (u[1], w[1]), (u[0], w[1])], normal)
                continue
            elif land:
                target = b
                key = (strip, k // 5, sum(s + 10 <= x0 for s in CROSSINGS), int(x0 // 20))
                pick = block.setdefault(key, rng.random())
                band = 'green' if pick < .58 else 'tan' if pick < .88 else 'deck'
                if rng.random() < .06:
                    band = rng.choice(('green', 'tan', 'deck'))
                if rng.random() < .5:
                    v = (v[1], v[0])
            elif crossing is not None and x0 - crossing < 5:
                # Where no lane crosses the farmland, a channel does: its band runs round the drum, 5 texture metres a half facet.
                farm.face(corners, 'ditch', [(k * 5., 0.), (k * 5. + 5, 0.), (k * 5. + 5, H), (k * 5., H)], normal)
                continue
            elif k in DITCHES:
                target, band, offset, flip = farm, 'ditch', 0., False
            else:
                # A field: its rows run along the drum. Each quad takes another piece of the crop's band, so no stripe repeats.
                quarter = (k > DITCHES[0]) + (k > SECTOR // 2) + (k > DITCHES[1])
                target, band = farm, fields[strip][quarter][sum(s <= x0 for s in CROSSINGS)]
                offset, flip = sow.randrange(8) * 2.5, sow.random() < .5
                if sow.random() < .5:
                    v = (v[1], v[0])
            u = (x0 + ALONG + offset, x1 + ALONG + offset)
            u = (-u[0], -u[1]) if flip else u
            target.face(corners, band, [(u[0], v[0]), (u[0], v[1]), (u[1], v[1]), (u[1], v[0])], normal)
    return b, farm


# ---- outside ----

def hull():
    b, rng = Builder('Hull'), random.Random(3)
    x_end = HALF - RING
    xs = cells(-x_end, x_end)
    for c in range(COLS):
        strip, k = strip_of(c)
        window, edge = strip % 2 == 1, min(k, SECTOR - 1 - k)
        a0, a1 = PHASE + c * STEP, PHASE + (c + 1) * STEP

        def at(corner, i):
            return polar(polygon(corner * FLAT, c + i), a1 if i else a0, 0)
        n = [radial(a0), radial(a1), radial(a1), radial(a0)]
        if edge == 0:                                                   # longeron over each strip border
            r = LONGERON
            b.face([at(r, 0) - AXIS * x_end, at(r, 1) - AXIS * x_end, at(r, 1) + AXIS * x_end, at(r, 0) + AXIS * x_end],
                   'longeron', [(0, 0), (0, 2.5), (2 * x_end, 2.5), (2 * x_end, 0)], n)
            continue
        r = GLASS if window else SKIN
        for i in (0, 1):                                                # walls beside the longerons
            if edge == 1 and (k == 1) == (i == 0):
                side = radial(a1 if i else a0).cross(AXIS) * (-1 if i == 0 else 1)
                p, q = at(r, i), at(LONGERON, i)
                b.face([p - AXIS * x_end, q - AXIS * x_end, q + AXIS * x_end, p + AXIS * x_end], 'longeron',
                       [(0, 0), (0, .9), (2 * x_end, .9), (2 * x_end, 0)], side)
        for x0, x1 in zip(xs, xs[1:]):
            shade = random.Random(f'{strip}/{k // 4}/{x0 // 20}').random()
            band = 'window' if window else 'dark' if (shade < .28) != (rng.random() < .06) else 'light'
            u = (x0 + ALONG + rng.randrange(4) * 5., 0)
            u = (u[0], u[0] + x1 - x0)
            v = (0., 5.) if rng.random() < .5 else (5., 0.)
            b.face([at(r, 0) + AXIS * x0, at(r, 1) + AXIS * x0, at(r, 1) + AXIS * x1, at(r, 0) + AXIS * x1], band,
                   [(u[0], v[0]), (u[0], v[1]), (u[1], v[1]), (u[1], v[0])], n)
    turns = round(math.tau * OUTER / 20)
    for x in range(int(-HALF) + 20, int(HALF) - 19, 20):                # hoops
        def circle(r, at):
            return lambda i: (r, at)
        for side in (-1, 1):
            b.ring(circle(GLASS - .1, x + side * .6), circle(OUTER, x + side * .6), FACETS, 'rib', (1.4, 2.4),
                   lambda a, s=side: AXIS * s, turns, PHASE + STEP)
        b.ring(circle(OUTER, x - .6), circle(OUTER, x + .6), FACETS, 'rib', (0, 1.25), radial, turns, PHASE + STEP)
    return b


def end_band(b, end):
    """Closes the shell at one end (end = -1 for A, +1 for B): outer band, chamfer, end face and the step to the hull."""
    x, inner = end * HALF, end * (HALF - RING)
    turns = round(math.tau * OUTER / 16)

    def poly(corner, at):                                               # a corner at every crease of the floor: the faces between are flat
        return lambda i: (polygon(corner * FLAT, 2 * i + 1), at)

    def flat(sign):
        return lambda a: AXIS * sign

    def ring(lower, upper, band, v, normal, scale=1):
        b.ring(lower, upper, FACETS, band, v, normal, round(turns / scale), PHASE + STEP)
    ring(poly(GLASS - .1, inner), poly(OUTER, inner), 'truss', (0, 1.1), flat(-end))
    ring(poly(OUTER, inner), poly(OUTER, end * (HALF - 1.6)), 'plate', (0, 2.), radial)
    ring(poly(OUTER, end * (HALF - 1.6)), poly(OUTER, end * (HALF - .5)), 'accent', (0, 1), radial)
    ring(poly(OUTER, end * (HALF - .5)), poly(OUTER - .5, x), 'truss', (0, .7), lambda a: radial(a) + AXIS * end)
    ring(poly(FLOOR, x), poly(FLOOR + 1.4, x), 'tread', (0, 1.3), flat(end))
    ring(poly(FLOOR + 1.4, x), poly(OUTER - .5, x), 'plate', (2, 4), flat(end))


# ---- the two ends: lip, four spokes and a hub each ----

ELEV = D['elevators']
STRIPS = (0., 2., 6., 10., 14., 18., 22., 26.)      # a hub's face is plated in strips beside each spoke's line; their borders, m from it
SLOT, SLOT_DEEP = ELEV['topRadiusM'] - ELEV['heightM'], .4      # where a cabin's slot in the deck begins, and how deep it is
ROUNDING = 1.5                                      # of a spoke's corners
RAIL = 2.0                                          # half the gauge of the sleds' track
RAIL_END = max(p['radiusM'] for p in D['sleds']['places']) + 15.     # the rails end a sled's half length and a little past the last place
PAD = 5.0                                           # radius of the fixed port's pad
TABLE_DEEP = .5                                     # thickness of the turntable
assert ELEV['nearM'] in STRIPS and ELEV['farM'] in STRIPS and ELEV['nearM'] >= SPOKE_HALF, 'a cabin runs in a strip of its own beside the spoke'
assert len(SPOKES) == 4, 'the hub faces are plated in quarters'


def frame(angle):
    """Along a spoke and across it."""
    return radial(angle), radial(angle + math.pi / 2)


def spans(inner, outer):
    """Pieces of the half quarter beside a spoke's line, as distances from that line: none wider than 2 m, none across a strip's border."""
    top = outer / math.sqrt(2)
    marks = sorted({y for y in STRIPS if y < top - 1e-6} | {top} | ({inner / math.sqrt(2)} if inner else set()))
    out = []
    for a, c in zip(marks, marks[1:]):
        n = max(1, math.ceil((c - a) / 2 - 1e-9))
        out += [(a if i == 0 else a + (c - a) * i / n, c if i == n - 1 else a + (c - a) * (i + 1) / n) for i in range(n)]
    return out


def deck(b, x, facing, inner, slots=False, track=False):
    """A flat face of a hub at x, looking along the axis times facing, with a round hole of radius inner: plates in strips of 4 m beside each
    spoke's line, mitred between two spokes. slots: the cabins' slots are sunk into it. track: the strip under the rails is tread plate.
    Returns the pieces of its outer edge that no spoke hides, as (a, b, in a slot), and of its inner edge, as (a, b)."""
    rim, hole, out = [], [], AXIS * facing
    for angle in SPOKES:
        s_axis, t_axis = frame(angle)
        for side in (1, -1):
            def at(s, t, down=0.):
                return s_axis * s + t_axis * (t * side) + AXIS * x - out * down
            for ya, yb in spans(inner, HUB):
                y0 = max(s for s in STRIPS if s <= ya + 1e-9)
                left = [max(math.sqrt(max(inner ** 2 - y * y, 0.)), y) for y in (ya, yb)]
                right = [math.sqrt(max(HUB ** 2 - y * y, 0.)) for y in (ya, yb)]
                slot = slots and ELEV['nearM'] <= ya + 1e-9 and yb <= ELEV['farM'] + 1e-9
                stop = [SLOT, SLOT] if slot else right
                band = 'tread' if track and y0 == 0 else 'plate'
                b.face([at(left[0], ya), at(stop[0], ya), at(stop[1], yb), at(left[1], yb)], band,
                       [(left[0], ya - y0), (stop[0], ya - y0), (stop[1], yb - y0), (left[1], yb - y0)], out)
                if slot:
                    w = [min(y - ELEV['nearM'], ELEV['farM'] - y) for y in (ya, yb)]
                    b.face([at(SLOT, ya, SLOT_DEEP), at(right[0], ya, SLOT_DEEP), at(right[1], yb, SLOT_DEEP), at(SLOT, yb, SLOT_DEEP)], 'tread',
                           [(SLOT, w[0]), (right[0], w[0]), (right[1], w[1]), (SLOT, w[1])], out)
                    b.face([at(SLOT, ya), at(SLOT, yb), at(SLOT, yb, SLOT_DEEP), at(SLOT, ya, SLOT_DEEP)], 'truss',
                           [(ya, 0), (yb, 0), (yb, SLOT_DEEP), (ya, SLOT_DEEP)], s_axis)
                    for y, reach, sign in ((ya, right[0], 1), (yb, right[1], -1)):
                        if min(abs(y - ELEV['nearM']), abs(y - ELEV['farM'])) < 1e-9:
                            b.face([at(SLOT, y), at(reach, y), at(reach, y, SLOT_DEEP), at(SLOT, y, SLOT_DEEP)], 'truss',
                                   [(SLOT, 0), (reach, 0), (reach, SLOT_DEEP), (SLOT, SLOT_DEEP)], t_axis * (side * sign))
                if ya >= SPOKE_HALF - 2 - 1e-9:                         # also behind the spoke's rounded corners
                    rim.append((at(right[0], ya), at(right[1], yb), slot))
                if inner and yb <= inner / math.sqrt(2) + 1e-9:
                    hole.append((at(left[0], ya), at(left[1], yb)))
    return rim, hole


def around(point):
    """Angle about the axis and the unit vector away from it."""
    return math.atan2(point.y, point.x), Vector((point.x, point.y, 0)).normalized()


def hub_rim(b, rim, depth, inwards):
    """The round side of a hub between its spokes: painted flanges, two rows of windows, plates. inwards: from the outer face to the inner."""
    layers = [(0, 1, 'accent', 0, 1), (1, 3, 'ports', 0, 2), (3, depth / 2, 'plate', 0, depth / 2 - 3),
              (depth / 2, depth - 3, 'plate', depth / 2 - 3, 0), (depth - 3, depth - 1, 'ports', 2, 0), (depth - 1, depth, 'accent', 1, 0)]
    for pa, pb, slot in rim:
        (ta, na), (tb, nb) = around(pa), around(pb)
        ua = HUB * ta
        ub = ua + HUB * math.remainder(tb - ta, math.tau)
        for d0, d1, band, v0, v1 in layers:
            if slot and d0 == 0:
                d0 = v0 = SLOT_DEEP
            b.face([pa + inwards * d0, pb + inwards * d0, pb + inwards * d1, pa + inwards * d1], band,
                   [(ua, v0), (ub, v0), (ub, v1), (ua, v1)], [na, nb, nb, na])


def pit(b, hole, facing, deep):
    """The well in which the turntable turns: its wall and its floor."""
    out = AXIS * facing
    centre = Vector((0, 0, hole[0][0].z)) - out * deep
    for pa, pb in hole:
        (ta, na), (tb, nb) = around(pa), around(pb)
        ua = TABLE * ta
        ub = ua + TABLE * math.remainder(tb - ta, math.tau)
        b.face([pa, pb, pb - out * deep, pa - out * deep], 'truss', [(ua, 0), (ub, 0), (ub, deep), (ua, deep)], [-na, -nb, -nb, -na])
        b.face([centre, pa - out * deep, pb - out * deep], 'tread', [((ua + ub) / 2, 2), (ua, 0), (ub, 0)], out)


def beam(b, angle, end, track):
    """A spoke: a closed square beam with rounded corners from the hub to the floor. track: its outer face carries the sleds' rails and the
    cabins run beside it, so the clamps round it stay clear of both."""
    s_axis, t_axis = frame(angle)
    out = AXIS * end
    mid = AXIS * end * (OUT_X + IN_X) / 2
    h, c = SPOKE_HALF, ROUNDING

    def at(s, p):
        return mid + s_axis * s + t_axis * p[0] + out * p[1]

    def normal(n):
        return t_axis * n[0] + out * n[1]

    def side_of(k):
        """Face k of the section looks along n; `flat` gives a place on it, or on a square of another half width."""
        phi = k * math.pi / 2
        n = (round(math.cos(phi)), round(math.sin(phi)))
        along = (-n[1], n[0])
        return phi, n, lambda w, r=h: (n[0] * r + along[0] * w, n[1] * r + along[1] * w)
    pieces = []                                                         # round the section: (corner, its normal, next corner, its normal, band, v, v)
    for k in range(4):                                                  # k = 1 is the outer face
        phi, n, flat = side_of(k)
        rails = track and k == 1
        marks = [-(h - c), -RAIL, 0., RAIL, h - c] if rails else [-(h - c), -RAIL, RAIL, h - c]
        for w0, w1 in zip(marks, marks[1:]):
            base = 0. if w0 * w1 <= 0 else min(abs(w0), abs(w1))
            v = (0., w1 - w0) if w0 * w1 < 0 else (abs(w0) - base, abs(w1) - base)
            pieces.append((flat(w0), n, flat(w1), n, 'tread' if rails and abs(w0 + w1) < 3 else 'plate', *v))
        cx, cy = flat(h - c, h - c)
        for j in range(3):
            a0, a1 = phi + j * math.pi / 6, phi + (j + 1) * math.pi / 6
            n0, n1 = (math.cos(a0), math.sin(a0)), (math.cos(a1), math.sin(a1))
            pieces.append(((cx + c * n0[0], cy + c * n0[1]), n0, (cx + c * n1[0], cy + c * n1[1]), n1, 'truss', j * 2 / 3, (j + 1) * 2 / 3))
    for s0, s1, foot in ((HUB - .8, FLOOR - 3, False), (FLOOR - 3, FLOOR + .25, True)):
        for p0, n0, p1, n1, band, v0, v1 in pieces:
            u = (s0, s1)
            if foot and band != 'truss':                                # hazard stripes at the floor, three times their drawn size
                band, u, v0, v1 = 'hazard', (s0 / 3, s1 / 3), min(v0 / 3, 1), min(v1 / 3, 1)
            b.face([at(s0, p0), at(s1, p0), at(s1, p1), at(s0, p1)], band, [(u[0], v0), (u[1], v0), (u[1], v1), (u[0], v1)],
                   [normal(n0), normal(n0), normal(n1), normal(n1)])
    # Clamps where the lengths of the beam are joined: square frames, a hand wider than the beam.
    grow = h + .15
    for s in (75., 125., 175.):
        for k in range(4):
            if track and k == 1:
                continue
            _, n, flat = side_of(k)
            lo, hi = -grow, grow
            if track and k == 0:
                hi = h - c
            if track and k == 2:
                lo = -(h - c)
            b.face([at(s - .5, flat(lo, grow)), at(s + .5, flat(lo, grow)), at(s + .5, flat(hi, grow)), at(s - .5, flat(hi, grow))], 'accent',
                   [(lo + grow, 0), (lo + grow, 1), (hi + grow, 1), (hi + grow, 0)], normal(n))
            for side in (-1, 1):
                b.face([at(s + side * .5, flat(lo, h - c)), at(s + side * .5, flat(hi, h - c)), at(s + side * .5, flat(hi, grow)),
                        at(s + side * .5, flat(lo, grow))], 'truss',
                       [(lo + grow, 0), (hi + grow, 0), (hi + grow, grow - h + c), (lo + grow, grow - h + c)], s_axis * side)
            for w in ((hi,) if track and k == 0 else (lo,) if track and k == 2 else ()):
                b.face([at(s - .5, flat(w, h)), at(s + .5, flat(w, h)), at(s + .5, flat(w, grow)), at(s - .5, flat(w, grow))], 'truss',
                       [(0, 0), (1, 0), (1, .15), (0, .15)], out)
    if not track:
        return
    for side in (-1, 1):
        # A rail of the sleds, from the turntable's edge out along the spoke, and the guide of the cabin on this side.
        first, last = TABLE + .15, RAIL_END
        b.box(at((first + last) / 2, (side * RAIL, h + .02)), (s_axis, t_axis, out), ((last - first) / 2, .15, .02), 'truss', skip={(2, -1)})
        b.box(at((HUB + 1 + FLOOR - 1) / 2, (side * (h + .06), h - .3)), (s_axis, t_axis, out), ((FLOOR - HUB - 2) / 2, .06, .22), 'truss',
              skip={(1, -side)})
    b.box(at(RAIL_END + .4, (0, h + .2)), (s_axis, t_axis, out), (.3, RAIL + .6, .2), 'hazard', skip={(2, -1)})


def on_floor(angle, x, lift=0.):
    """A point on the floor's facets."""
    return polar(FLOOR / math.cos(math.remainder(angle - PHASE, math.tau / FACETS)) - lift, angle, x)


def cabin_stops(b, end):
    """Where a cabin comes down on the floor beside each spoke: tread plate between two hazard stripes."""
    x0, x1 = end * OUT_X, end * (OUT_X + ELEV['depthM'])
    for angle in SPOKES:
        for side in (-1, 1):
            a = [angle + side * math.atan2(t, FLOOR) for t in (ELEV['nearM'] + .2, ELEV['farM'] - .2)]
            wide = ELEV['farM'] - ELEV['nearM'] - .4
            normal = -radial((a[0] + a[1]) / 2)
            for f0, f1, band, v in ((0, .2, 'hazard', (0, .5)), (.2, .8, 'tread', (0, 1.5)), (.8, 1, 'hazard', (.5, 0))):
                xa, xb = x0 + (x1 - x0) * f0, x0 + (x1 - x0) * f1
                b.face([on_floor(a[0], xa, .03), on_floor(a[1], xa, .03), on_floor(a[1], xb, .03), on_floor(a[0], xb, .03)], band,
                       [(0, v[0]), (wide, v[0]), (wide, v[1]), (0, v[1])], normal)


def lip(b, end):
    """The ring that keeps things on the floor at an end: accent on the face towards the drum, hazard stripes towards space."""
    turns, phase = round(math.tau * FLOOR / 16), PHASE + STEP
    inner, outer = end * LIP_X, end * HALF

    def bottom(x):
        return lambda i: (FLOOR / FLAT, x)

    def top(x):
        return lambda i: (polygon(LIP_TOP, 2 * i + 1, D['lipFacets']), x)

    def between(x, t):
        return lambda i: (bottom(x)(i)[0] * (1 - t) + top(x)(i)[0] * t, x)

    def inward(a):
        return -radial(a)
    b.ring(bottom(inner), between(inner, 2 / 3), FACETS, 'plate', (0, 2), lambda a: -AXIS * end, turns, phase)
    b.ring(between(inner, 2 / 3), top(inner), FACETS, 'accent', (0, 1), lambda a: -AXIS * end, turns, phase)
    b.ring(top(inner), top(outer), FACETS, 'truss', (0, 2), inward, turns, phase)
    b.ring(bottom(outer), top(outer), FACETS, 'hazard', (0, 1), lambda a: AXIS * end, round(turns / 3), phase)


def end(sign):
    """End A (sign -1) has the turntable's well, the sleds' rails and the cabins' slots, guides and stops; end B the fixed port's pad."""
    b, first = Builder('Structure'), sign < 0
    end_band(b, sign)
    lip(b, sign)
    for angle in SPOKES:
        beam(b, angle, sign, first)
    outer, inner = sign * OUT_X, sign * IN_X
    rim, hole = deck(b, outer, sign, TABLE if first else PAD - .4, slots=first, track=first)
    hub_rim(b, rim, OUT_X - IN_X, -AXIS * sign)
    deck(b, inner, -sign, SPINE - .6)
    if first:
        pit(b, hole, sign, TABLE_DEEP + .1)
        cabin_stops(b, sign)
    else:
        # The fixed port's pad: flat, a hair above the plates, the quadrant decal mirrored about the axis.
        count, x = 32, outer + sign * .03
        for i in range(count):
            a = [math.tau * k / count for k in (i, i + 1)]
            for r0, r1 in ((0, 2), (2, 4)):
                corners = [(r0, a[0]), (r0, a[1]), (r1, a[1]), (r1, a[0])]
                b.face([polar(r, t, x) for r, t in corners], 'decal',
                       [(min(abs(r * math.cos(t)), 3.99), abs(r * math.sin(t))) for r, t in corners], AXIS * sign)
        b.ring(lambda i: (4, x), lambda i: (PAD, x), count, 'hazard', (0, 1), lambda a: AXIS * sign, 2)
    for k, angle in enumerate(SPOKES):                                  # a hatch, a vent or an equipment cover between two spokes
        r_axis, t_axis = frame(angle + math.pi / 4)
        top, half, tile = r_axis * 19. + AXIS * (outer + sign * .03), 1.9, 1 + k % 3
        corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
        b.face([top + r_axis * p * half - t_axis * q * half * sign for p, q in corners], 'decal',
               [(tile * 4 + 2 + q * 1.97, 2 - p * 1.99) for p, q in corners], AXIS * sign)
    return b


# ---- the spine: a tube from hub to hub, the searchlights' stations, and the cables of the end weights ----

STATION = 1.0                                       # how far a station stands out of the spine; it is twice as wide
SPOT = D['spotlights']
STATIONS = [SPOT['firstM'] + i * SPOT['spacingM'] for i in range(round((SPOT['lastM'] - SPOT['firstM']) / SPOT['spacingM']) + 1)]
STRIP_LENGTH = 22.0                                 # as src/Game/Fittings.cs spaces the pieces: two between stations 50 m apart
assert 2 * (STRIP_LENGTH + 2 * STATION) <= SPOT['spacingM'], 'two pieces of the light bar fit between two stations'


def head_places():
    """(x, angle) of every searchlight, in the order of SpotlightHeads.Places in src/Math/SpotlightHeads.cs."""
    return [(x, (i % 2) * math.pi / 2 + side * math.pi) for i, x in enumerate(STATIONS) for side in (0, 1)]


def strip_places():
    """The x of every piece of the light bar, in the order of ShowStrips in src/Game/Fittings.cs."""
    out = [STATIONS[0] - 13.]
    for x in STATIONS:
        out += [x + 13.] + ([x + 37.] if x != STATIONS[-1] else [])
    assert len(out) == D['sunStrip']['pieces']
    return out


def spine():
    b, count = Builder('Structure'), 24
    b.tube(AXIS * -IN_X, AXIS * IN_X, SPINE, count, 'plate', width=math.tau * SPINE / count)
    high = SPINE + STATION
    turns = round(math.tau * high / 16)
    for x in STATIONS:
        for side in (-1, 1):
            b.ring(lambda i: (SPINE, x + side * STATION), lambda i: (high, x + side * STATION), count, 'tread', (0, STATION),
                   lambda a, s=side: AXIS * s, turns)
        b.ring(lambda i: (high, x - STATION), lambda i: (high, x + STATION), count, 'truss', (0, 2 * STATION), radial, turns)
    for x, angle in head_places():                                      # the post a head turns on
        reach = SPOT['lampRadiusM'] - .15 - high
        b.box(polar(high + reach / 2, angle, x), (radial(angle), radial(angle + math.pi / 2), AXIS), (reach / 2, .22, .22), 'accent',
              skip={(0, -1)})
    thick = SYSTEM['cableRadiusM']
    for rod in ACROSS:
        a, roof = math.radians(rod['angleDeg']), FLOOR - COVER['roofHeightM']
        axes = (radial(a), radial(a + math.pi / 2), AXIS)
        b.tube(polar(SPINE - .2, a, rod['x']), polar(roof + .1, a, rod['x']), thick, 8, 'cable', start=SPINE)
        b.box(polar(SPINE + .5, a, rod['x']), axes, (.5, 2 * thick, 2 * thick), 'truss', skip={(0, -1)})
        b.box(polar(roof - .35, a, rod['x']), axes, (.4, 2.4 * thick, 2.4 * thick), 'truss', skip={(0, 1)})
    return b


# ---- what the mod's code shows somewhere: each round its own origin, in a sub-part's axes ----

def turntable():
    """A round deck with one track across it, along the sub-part's Y. Its origin is on the axis in the end's outer face; it looks along -X."""
    b, radius = Builder('Structure'), TABLE - .15
    edge = []
    marks = sorted({y for y in STRIPS if y < radius} | {radius})
    for side in (1, -1):
        for a, c in zip(marks, marks[1:]):
            n = max(1, math.ceil((c - a) / 2 - 1e-9))
            for i in range(n):
                ya, yb = a + (c - a) * i / n, (c if i == n - 1 else a + (c - a) * (i + 1) / n)
                reach = [math.sqrt(max(radius ** 2 - y * y, 0.)) for y in (ya, yb)]
                b.face([OUTWARDS * -reach[0] + ROUND_AXIS * side * ya, OUTWARDS * reach[0] + ROUND_AXIS * side * ya,
                        OUTWARDS * reach[1] + ROUND_AXIS * side * yb, OUTWARDS * -reach[1] + ROUND_AXIS * side * yb], 'tread' if a == 0 else 'plate',
                       [(16 - reach[0], ya - a), (16 + reach[0], ya - a), (16 + reach[1], yb - a), (16 - reach[1], yb - a)], -AXIS)
                for way in (-1, 1):
                    edge.append((OUTWARDS * way * reach[0] + ROUND_AXIS * side * ya, OUTWARDS * way * reach[1] + ROUND_AXIS * side * yb))
        b.box(ROUND_AXIS * side * RAIL - AXIS * .02, (OUTWARDS, ROUND_AXIS, AXIS), (radius - .05, .15, .02), 'truss', skip={(2, 1)})
    for pa, pb in edge:                                                 # the rim: hazard stripes, as it moves
        (ta, na), (tb, nb) = around(pa), around(pb)
        ua = radius * ta
        ub = ua + radius * math.remainder(tb - ta, math.tau)
        b.face([pa, pb, pb + AXIS * TABLE_DEEP, pa + AXIS * TABLE_DEEP], 'hazard', [(ua, 0), (ub, 0), (ub, TABLE_DEEP), (ua, TABLE_DEEP)], [na, nb, nb, na])
    return b


def sled():
    """A docking sled: +X is up, its length along Y. The port's plate in the middle, standing room at both ends."""
    b = Builder('Structure')
    long, wide, thick = 5., 3., .3
    plate = wide                                                        # the plate is as long as the sled is wide
    for sign in (-1, 1):
        b.face([AXIS * thick + OUTWARDS * sign * s + ROUND_AXIS * t for s, t in ((plate, -wide), (long, -wide), (long, wide), (plate, wide))], 'tread',
               [(0, 0), (0, long - plate), (2 * wide, long - plate), (2 * wide, 0)], AXIS)
        b.face([OUTWARDS * sign * long + ROUND_AXIS * t + AXIS * x for t, x in ((-wide, -thick), (wide, -thick), (wide, thick), (-wide, thick))], 'hazard',
               [(0, 0), (2 * wide, 0), (2 * wide, 2 * thick), (0, 2 * thick)], OUTWARDS * sign)
        b.face([ROUND_AXIS * sign * wide + OUTWARDS * s + AXIS * x for s, x in ((-long, -thick), (long, -thick), (long, thick), (-long, thick))], 'accent',
               [(0, 0), (2 * long, 0), (2 * long, 2 * thick), (0, 2 * thick)], ROUND_AXIS * sign)
        for other in (-1, 1):                                           # a quarter of the port's seat
            corners = [(0, 0), (plate, 0), (plate, wide), (0, wide)]
            b.face([AXIS * thick + OUTWARDS * sign * s + ROUND_AXIS * other * t for s, t in corners], 'decal',
                   [(min(s * 4 / plate, 3.99), t * 4 / wide) for s, t in corners], AXIS)
    b.face([-AXIS * thick + OUTWARDS * s + ROUND_AXIS * t for s, t in ((-long, -wide), (long, -wide), (long, wide), (-long, wide))], 'truss',
           [(0, 0), (2 * long, 0), (2 * long, 2), (0, 2)], -AXIS)
    return b


def cabin(spoke):
    """An elevator's cabin: two floors in an L, one to stand on at the hub (it faces out of the end, -X) and one at the floor of the drum (it
    faces the axis, +Y), and a wall on the side of the spoke (spoke = -1: at Z = -2, CabinA; +1: at Z = +2, CabinB). Its origin is the middle
    of the edge where the floors meet. The ladders on the wall are sub-parts of their own."""
    b = Builder('Structure')
    deep, high, half, slab = ELEV['depthM'], ELEV['heightM'], (ELEV['farM'] - ELEV['nearM']) / 2, .25
    across = ROUND_AXIS * -spoke                                        # from the wall to the open side
    marks = [-half, 0., half - .3, half]
    # (along the floor, its normal, how long)
    for run, up, long in ((OUTWARDS, -AXIS, high), (-AXIS, OUTWARDS, deep)):
        for z0, z1 in zip(marks, marks[1:]):
            edge = z1 == half                                           # a hazard stripe along the open side
            v = (0., .3) if edge else (2., 0.) if z0 < 0 else (0., z1 - z0)
            b.face([run * s + across * z for s, z in ((0, z0), (long, z0), (long, z1), (0, z1))], 'hazard' if edge else 'tread',
                   [(0, v[0]), (long, v[0]), (long, v[1]), (0, v[1])], up)
        b.box(run * long / 2 - up * slab / 2, (run, across, up), (long / 2, half, slab / 2), 'truss', skip={(2, 1)})
        # The guard rail on the floor's far edge: two posts (the wall is the third) and two bars.
        for z in (0., half - .08):
            b.box(run * (long - .06) + across * z + up * .55, (up, run, across), (.55, .05, .05), 'accent', skip={(0, -1)})
        for height in (.55, 1.1):
            b.box(run * (long - .06) + up * height, (across, run, up), (half, .04, .04), 'accent', skip={(0, -1), (0, 1)})
    # The wall: both its faces and its two free edges.
    thick = .03                                                         # thin: the ladders' feet stand on the plane Z = -2 or 2
    corners = [(0, 0), (deep, 0), (deep, high), (0, high)]
    for z, normal in ((-half + thick, across), (-half, -across)):
        b.face([-AXIS * s + OUTWARDS * t + across * z for s, t in corners], 'plate', [(s, t) for s, t in corners], normal)
    for a, c, normal in (((deep, 0), (deep, high), -AXIS), ((0, high), (deep, high), OUTWARDS)):
        b.face([-AXIS * s + OUTWARDS * t + across * z for (s, t), z in ((a, -half), (c, -half), (c, -half + thick), (a, -half + thick))], 'truss',
               [(0, 0), (high, 0), (high, thick), (0, thick)], normal)
    return b


def ladder():
    """A ladder to hold on to: two rails and nine rungs, standing off a wall at Z = 0 towards +Z; X across it, Y up it."""
    b = Builder('Structure')
    half, high, off = .225, 3., .15
    for side in (-1, 1):
        b.box(AXIS * side * (half - .025) + OUTWARDS * high / 2 + ROUND_AXIS * off, (OUTWARDS, AXIS, ROUND_AXIS), (high / 2, .025, .03), 'tread')
        for y in (.25, high - .25):                                     # the feet that hold it off the wall
            b.box(AXIS * side * (half - .025) + OUTWARDS * y + ROUND_AXIS * off / 2, (ROUND_AXIS, AXIS, OUTWARDS), (off / 2, .02, .03), 'tread',
                  skip={(0, -1), (0, 1)})
    reach, thick = half - .05, .022
    for i in range(9):
        # Yellow all over: each rung takes the middle of one yellow stripe of the hazard band.
        middle = OUTWARDS * (.4 + .3 * i) + ROUND_AXIS * off
        for up, side in ((OUTWARDS, ROUND_AXIS), (ROUND_AXIS, -OUTWARDS), (-OUTWARDS, -ROUND_AXIS), (-ROUND_AXIS, OUTWARDS)):
            b.face([middle + up * thick + AXIS * x * reach + side * t * thick for x, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'hazard',
                   [(.32 + .04 * i, 0), (.32 + .04 * i + 2 * reach, 0), (.32 + .04 * i + 2 * reach, 2 * thick), (.32 + .04 * i, 2 * thick)], up)
    return b


def head():
    """A searchlight's head: it shines along +X and turns about its origin."""
    b, count, radius, back, front = Builder('Structure'), 12, .62, -.75, .75
    b.tube(AXIS * back, AXIS * front, radius, count, 'truss')
    side = AXIS.orthogonal().normalized()                               # the same frame as tube()
    other = AXIS.cross(side)
    for i in range(count):
        at = [(math.cos(math.tau * k / count), math.sin(math.tau * k / count)) for k in (i, i + 1)]
        ring = [(side * c + other * s) * radius for c, s in at]
        b.face([AXIS * front, AXIS * front + ring[0], AXIS * front + ring[1]], 'lens',
               [(.5, .5), (.5 + .5 * at[0][0], .5 + .5 * at[0][1]), (.5 + .5 * at[1][0], .5 + .5 * at[1][1])], AXIS)
        b.face([AXIS * back, AXIS * back + ring[0], AXIS * back + ring[1]], 'tread',
               [(1, 1), (1 + at[0][0], 1 + at[0][1]), (1 + at[1][0], 1 + at[1][1])], -AXIS)
    b.box(AXIS * (back - .2), (AXIS, OUTWARDS, ROUND_AXIS), (.2, .35, .35), 'accent', skip={(0, 1)})
    b.box(Vector(), (ROUND_AXIS, AXIS, OUTWARDS), (radius + .2, .14, .14), 'tread', skip={(0, -1), (0, 1)})
    return b


def strip():
    """A piece of the light bar: half a tube over the spine, lit side about +Y. Its origin is on the axis at its middle."""
    b, radius, half, count = Builder('Strip'), D['sunStrip']['radiusM'], STRIP_LENGTH / 2, 12
    assert radius * math.cos(math.pi / 2 / count) > SPINE, 'the light bar stays outside the spine'

    def at(a):
        return OUTWARDS * math.cos(a) + ROUND_AXIS * math.sin(a)
    for i in range(count):
        a = [-math.pi / 2 + math.pi * k / count for k in (i, i + 1)]
        b.face([at(a[0]) * radius - AXIS * half, at(a[0]) * radius + AXIS * half, at(a[1]) * radius + AXIS * half, at(a[1]) * radius - AXIS * half],
               'lamp', [(0, 0), (1, 0), (1, 1), (0, 1)], [at(a[0]), at(a[0]), at(a[1]), at(a[1])])
    for sign in (-1, 1):                                                # its two long edges, down to the spine
        edge = at(sign * math.pi / 2)
        b.face([edge * SPINE - AXIS * half, edge * SPINE + AXIS * half, edge * radius + AXIS * half, edge * radius - AXIS * half], 'lamp',
               [(0, 0), (1, 0), (1, 1), (0, 1)], -OUTWARDS)
    return b


def weight_end(size):
    """An end weight: a drum on its cable, which runs along the sub-part's Y. Hazard bands at both ends, a collar where the cable goes in."""
    b, count = Builder('Structure'), 16
    radius, half = size[0] / 2, size[1] / 2

    def at(i):
        a = math.tau * i / count
        return AXIS * math.cos(a) + ROUND_AXIS * math.sin(a)
    tile = sheets.SHEETS['Structure'][0]
    for i in range(count):
        n, u = [at(i), at(i + 1)], [tile * i / count, tile * (i + 1) / count]
        for y0, y1, band, v in ((-half, -half + 1, 'hazard', (0, 1)), (-half + 1, 0, 'plate', (0, half - 1)), (0, half - 1, 'plate', (half - 1, 0)),
                                (half - 1, half, 'hazard', (1, 0))):
            b.face([n[0] * radius + OUTWARDS * y0, n[1] * radius + OUTWARDS * y0, n[1] * radius + OUTWARDS * y1, n[0] * radius + OUTWARDS * y1], band,
                   [(u[0], v[0]), (u[1], v[0]), (u[1], v[1]), (u[0], v[1])], [n[0], n[1], n[1], n[0]])
        for sign in (-1, 1):
            b.face([OUTWARDS * sign * half, n[0] * radius + OUTWARDS * sign * half, n[1] * radius + OUTWARDS * sign * half], 'tread',
                   [((u[0] + u[1]) / 2, 2), (u[0], 0), (u[1], 0)], OUTWARDS * sign)
    for sign in (-1, 1):
        b.box(OUTWARDS * sign * (half + .25), (OUTWARDS, AXIS, ROUND_AXIS), (.25, .9, .9), 'truss', skip={(0, -sign)})
    return b


def lamps_across():
    """A glowing belt round an end weight."""
    b, count, radius = Builder('Lamp'), 16, ACROSS[0]['sizeM'][0] / 2 + .05
    for i in range(count):
        n = [AXIS * math.cos(math.tau * k / count) + ROUND_AXIS * math.sin(math.tau * k / count) for k in (i, i + 1)]
        b.face([n[0] * radius - OUTWARDS * .3, n[1] * radius - OUTWARDS * .3, n[1] * radius + OUTWARDS * .3, n[0] * radius + OUTWARDS * .3], 'lamp',
               [(0, 0), (1, 0), (1, 1), (0, 1)], [n[0], n[1], n[1], n[0]])
    return b


# ---- counterweights: the tubes along the wall ----

BAY, OPENING, MARGIN = 12.0, 8.0, 2.0               # a window every BAY metres; the gap hides no weight


def windows(lo, hi):
    """Where the openings of a tube from lo to hi are, evenly spread."""
    count = max(int((hi - lo - 2 * MARGIN + BAY - OPENING) / BAY), 1)
    first = (lo + hi) / 2 - (count * BAY - (BAY - OPENING)) / 2
    return [(first + i * BAY, first + i * BAY + OPENING) for i in range(count)]


def slotted(b, at, axes, lo, hi, skin, opening, bore, wall, holes, bars):
    """A wall with a row of openings. at(s, t, d): along it, across it, depth below its outside. axes: along, across, outwards.
    skin, opening, bore: half widths of the outside, of the openings and of the inside."""
    along, across, out = axes
    cuts = [lo, *(v for hole in holes for v in hole), hi]
    for s0, s1 in zip(cuts, cuts[1:]):
        hole = (s0, s1) in holes
        for sign in (-1, 1):
            for d, edge, normal in ((0, skin, out), (wall, bore, -out)):
                b.face([at(s0, sign * opening, d), at(s1, sign * opening, d), at(s1, sign * edge, d), at(s0, sign * edge, d)], 'plate',
                       [(s0 + HALF, 0), (s1 + HALF, 0), (s1 + HALF, edge - opening), (s0 + HALF, edge - opening)], normal)
        if not hole:
            for d, normal in ((0, out), (wall, -out)):
                b.face([at(s0, -opening, d), at(s1, -opening, d), at(s1, opening, d), at(s0, opening, d)], 'plate',
                       [(s0 + HALF, 0), (s1 + HALF, 0), (s1 + HALF, min(2 * opening, 4)), (s0 + HALF, min(2 * opening, 4))], normal)
            continue
        for sign in (-1, 1):                                            # the frame's inside, painted
            b.face([at(s0, sign * opening, 0), at(s1, sign * opening, 0), at(s1, sign * opening, wall), at(s0, sign * opening, wall)], 'accent',
                   [(s0 + HALF, 0), (s1 + HALF, 0), (s1 + HALF, wall), (s0 + HALF, wall)], across * -sign)
        for s, normal in ((s0, along), (s1, -along)):
            b.face([at(s, -opening, 0), at(s, opening, 0), at(s, opening, wall), at(s, -opening, wall)], 'accent',
                   [(0, 0), (2 * opening, 0), (2 * opening, wall), (0, wall)], normal)
        for i in range(1, bars + 1):
            s = s0 + (s1 - s0) * i / (bars + 1)
            b.box(at(s, 0, .1), (along, across, out), (.09, opening, .09), 'truss', skip={(1, -1), (1, 1)})


def cover(b, rod):
    """A tube along the wall: ramps and a roof with windows over the channel in which the weight runs."""
    a, r_axis, t_axis = math.radians(rod['angleDeg']), radial(math.radians(rod['angleDeg'])), radial(math.radians(rod['angleDeg']) + math.pi / 2)
    x0, x1, half, high, out = COVER['minX'], COVER['maxX'], COVER['roofHalfWidthM'], COVER['roofHeightM'], COVER['footHalfWidthM']
    roof, sunk = FLOOR - high, .04                                      # the skin lies this much under the colliders' face, for the lamps

    def point(x, t, r):
        return r_axis * r + t_axis * t + AXIS * x
    lo, hi = x0 + 1, x1 - 1
    holes = windows(max(lo, rod['minM'] - 2 - MARGIN), min(hi, rod['maxM'] + 2 + MARGIN))
    slotted(b, lambda s, t, d: point(s, t, roof + sunk + d), (AXIS, t_axis, -r_axis), x0, x1, half, 2.3, CHANNEL, .3, holes, 3)
    facet = math.tau / FACETS
    rise = max(0., (out - FLOOR * math.tan(facet / 2)) * math.tan(facet))
    for sign in (-1, 1):
        top, low = (sign * half, roof + sunk), (sign * out, FLOOR - rise + .02)
        normal = (-r_axis * (out - half) + t_axis * sign * (low[1] - top[1])).normalized()
        wide = math.hypot(out - half, low[1] - top[1])
        # The ramp of rising angle begins with the row of lamps: one lens of the band for every spacing of the dimensions file.
        steps, bands = [0, 4 / wide, 6.4 / wide, 1], ('plate', 'tread', 'hazard')
        if sign > 0:
            steps, bands = [0, 2 * LAMPS['insetM'] / wide, *steps[1:]], ('lamps', *bands)
        for (f0, f1), band in zip(zip(steps, steps[1:]), bands):
            t0, t1 = (tuple(top[k] + (low[k] - top[k]) * f for k in (0, 1)) for f in (f0, f1))
            v = min((f1 - f0) * wide, sheets.rows('Structure')[band][2])
            for s0, s1 in zip(cells(x0, x1, 40.), cells(x0, x1, 40.)[1:]):
                u = [(s - LAMPS['firstM']) * LAMP_STEP / LAMPS['spacingM'] + LAMP_STEP / 2 if band == 'lamps' else s + HALF for s in (s0, s1)]
                b.face([point(s0, *t0), point(s1, *t0), point(s1, *t1), point(s0, *t1)], band,
                       [(u[0], 0), (u[1], 0), (u[1], v), (u[0], v)], normal)
        # The channel's side, and the lamp's track with a tick every 10 m.
        b.face([point(x0, sign * CHANNEL, roof), point(x1, sign * CHANNEL, roof), point(x1, sign * CHANNEL, CHANNEL_FLOOR), point(x0, sign * CHANNEL, CHANNEL_FLOOR)],
               'plate', [(x0 + HALF, 0), (x1 + HALF, 0), (x1 + HALF, 2.5), (x0 + HALF, 2.5)], t_axis * -sign)
        track = [point(x, sign * t, roof + sunk - .015) for x, t in ((lo, 2.6), (hi, 2.6), (hi, 3.3), (lo, 3.3))]
        b.face(track, 'truss', [(lo + HALF, 0), (hi + HALF, 0), (hi + HALF, .7), (lo + HALF, .7)], -r_axis)
        for mark in range(math.ceil(rod['minM'] / 10), int(rod['maxM'] / 10) + 1):
            tall = .3 if mark % 5 == 0 else .12
            b.face([point(mark * 10 + s * tall, sign * t, roof + sunk - .025) for s, t in ((-1, 2.6), (1, 2.6), (1, 3.3), (-1, 3.3))], 'accent',
                   [(0, 0), (2 * tall, 0), (2 * tall, .7), (0, .7)], -r_axis)
        for x, normal in ((x0, -AXIS), (x1, AXIS)):                     # ends, down into the floor
            b.face([point(x, 0, roof + sunk), point(x, sign * half, roof + sunk), point(x, *low), point(x, 0, FLOOR + .3)], 'plate',
                   [(0, 0), (half, 0), (out, 1), (0, 1)], normal)
    b.face([point(x, t, CHANNEL_FLOOR) for x, t in ((x0, -CHANNEL), (x1, -CHANNEL), (x1, CHANNEL), (x0, CHANNEL))], 'plate',
           [(x0 + HALF, 0), (x1 + HALF, 0), (x1 + HALF, 4), (x0 + HALF, 4)], -r_axis)
    for x, normal in ((x0, AXIS), (x1, -AXIS)):
        b.face([point(x, t, r) for t, r in ((-CHANNEL, roof), (CHANNEL, roof), (CHANNEL, CHANNEL_FLOOR), (-CHANNEL, CHANNEL_FLOOR))], 'plate',
               [(0, 0), (6.4, 0), (6.4, 2.5), (0, 2.5)], normal)
    b.tube(point(x0, 0, rod['radiusM']), point(x1, 0, rod['radiusM']), .25, 8, 'truss')


LAMPS = D['tubeLights']
LAMP_STEP = sheets.SHEETS['Structure'][0] / sheets.TUBE_LAMPS_PER_TILE     # texture metres from one lens of the 'lamps' band to the next
assert abs(sheets.rows('Structure')['lamps'][2] - 2 * LAMPS['insetM']) < 1e-9, "the 'lamps' band is as high as the strip it is painted on"


def ramp():
    """The ramp of rising angle of a tube, in the axes of a sub-part on the rod's line: (top edge, unit vector down it, normal)."""
    top = ROUND_AXIS * COVER['roofHalfWidthM'] + OUTWARDS * (FLOOR - COVER['roofHeightM'] + .04 - TRIMS[0]['radiusM'])
    facet = math.tau / FACETS
    rise = max(0., (COVER['footHalfWidthM'] - FLOOR * math.tan(facet / 2)) * math.tan(facet))
    low = ROUND_AXIS * COVER['footHalfWidthM'] + OUTWARDS * (FLOOR - rise + .02 - TRIMS[0]['radiusM'])
    down = (low - top).normalized()
    return top, down, AXIS.cross(down)


def tube_light():
    """One lit lamp of the row along a tube: a quad a hair above its painted lens. Its origin is on the rod's line, as the weight's lamp."""
    b = Builder('TubeLight')
    top, down, normal = ramp()
    assert normal.dot(OUTWARDS) < 0
    long, wide = (size / 2 + .02 for size in LAMPS['sizeM'])
    middle = top + down * LAMPS['insetM'] + normal * .012
    b.face([middle + AXIS * s * long + down * t * wide for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'lamp',
           [(0, 0), (1, 0), (1, 1), (0, 1)], normal)
    return b


def road_light():
    """One lit road light: a square liftM above the floor, facing the axis. Its origin is the light's place on the floor."""
    b, half = Builder(sheets.LIGHT_SHEET), LIGHTS['sizeM'] / 2
    b.face([-OUTWARDS * LIGHTS['liftM'] + AXIS * s * half + ROUND_AXIS * t * half for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'light',
           [(0, 1), (1, 1), (1, 0), (0, 0)], -OUTWARDS)
    return b


def tubes():
    b = Builder('Structure')
    for rod in TRIMS:
        cover(b, rod)
    return b




def weight(size):
    """A weight in a tube along the wall: a steel block between two striped collars, centred on its middle; the game draws it at its place."""
    b, (long, deep, wide) = Builder('Structure'), size
    axes, half = (OUTWARDS, ROUND_AXIS, AXIS), (deep / 2, wide / 2, long / 2)
    slide = 0 if deep > 3 else 2                                        # the axis it slides along
    core = [h - .12 for h in half]
    core[slide] = half[slide]
    b.box(Vector(), axes, core, 'plate')
    for sign in (-1, 1):
        collar = list(half)
        collar[slide] = .45
        b.box(axes[slide] * sign * (half[slide] - .7), axes, collar, 'hazard')
    return b


def lamps_along():
    b, rod = Builder('Lamp'), TRIMS[0]
    top = FLOOR - COVER['roofHeightM'] + .04 - rod['radiusM']
    for sign in (-1, 1):
        b.box(OUTWARDS * (top - .03) + ROUND_AXIS * sign * 2.95, (AXIS, ROUND_AXIS, OUTWARDS), (1.6, .3, .01), 'lamp', skip={(2, 1)})
    _, deep, wide = rod['sizeM']
    b.box(Vector(), (AXIS, ROUND_AXIS, OUTWARDS), (.25, wide / 2 - .05, deep / 2 - .05), 'lamp', skip={(0, -1), (0, 1)})
    return b


# ---- low-detail picking meshes ----

def lathe(b, profile, count, phase, closed=True):
    """Body of revolution from (x, radius, outward normal of the segment that starts here) points."""
    pairs = list(zip(profile, profile[1:] + profile[:1] if closed else profile[1:]))
    for (x0, r0, n), (x1, r1, _) in pairs:
        b.ring(lambda i: (r0, x0), lambda i: (r1, x1), count, 'plate', (0, 4), lambda a: radial(a) * n[1] + AXIS * n[0],
               8, phase)


def picking():
    corner, phase = FLOOR / FLAT, PHASE + STEP
    shell = Builder('Structure')
    lathe(shell, [(-HALF, corner, (0, -1)), (HALF, corner, (1, 0)), (HALF, OUTER, (0, 1)), (-HALF, OUTER, (-1, 0))], FACETS, phase)
    out = {'Home2_Shell_VM': shell}
    for name, sign in (('A', -1), ('B', 1)):
        end = Builder('Structure')
        lathe(end, [(sign * IN_X, 0, (-sign, 0)), (sign * IN_X, HUB, (0, 1)), (sign * OUT_X, HUB, (sign, 0)), (sign * OUT_X, 0, (sign, 0))], 48, 0,
              closed=False)
        lathe(end, [(sign * LIP_X, corner, (-sign, 0)), (sign * LIP_X, LIP_TOP / FLAT, (0, -1)), (sign * HALF, LIP_TOP / FLAT, (sign, 0)),
                    (sign * HALF, OUTER, (0, 1)), (sign * (HALF - RING), OUTER, (-sign, 0)), (sign * (HALF - RING), corner, (0, -1))], FACETS, phase)
        for angle in SPOKES:
            end.box(radial(angle) * (HUB + FLOOR) / 2 + AXIS * sign * (OUT_X + IN_X) / 2, (radial(angle), radial(angle + math.pi / 2), AXIS),
                    ((FLOOR - HUB) / 2, SPOKE_HALF, SPOKE_HALF), 'plate', skip={(0, -1), (0, 1)})
        out[f'Home2_End{name}_VM'] = end
    middle = Builder('Structure')
    lathe(middle, [(-IN_X, SPINE, (0, 1)), (IN_X, SPINE, (0, 1))], 12, 0, closed=False)
    for rod in ACROSS:
        a = math.radians(rod['angleDeg'])
        middle.box(radial(a) * (SPINE + FLOOR) / 2 + AXIS * rod['x'], (radial(a), radial(a + math.pi / 2), AXIS),
                   ((FLOOR - SPINE) / 2, SYSTEM['cableRadiusM'], SYSTEM['cableRadiusM']), 'plate', skip={(0, -1), (0, 1)})
    tube = Builder('Structure')
    for rod in TRIMS:
        a = math.radians(rod['angleDeg'])
        tube.box(radial(a) * (FLOOR - .5) + AXIS * (COVER['minX'] + COVER['maxX']) / 2, (radial(a), radial(a + math.pi / 2), AXIS),
                 (.5, COVER['roofHalfWidthM'], (COVER['maxX'] - COVER['minX']) / 2), 'plate')
    return {**out, 'Home2_Spine_VM': middle, 'Home2_Tubes_VM': tube}


# ---- materials, file output ----

def material(sheet):
    """The game's three maps on a Principled shader, for previews."""
    m = bpy.data.materials.new(f'Home2_{sheet}')
    m.use_nodes = True
    m.use_backface_culling = True
    tree = m.node_tree
    shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')

    def image(kind):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.image = bpy.data.images.load(str(MOD / 'assets' / 'Textures' / f'{sheet}_{kind}.png'), check_existing=True)
        node.image.colorspace_settings.name = 'sRGB' if kind == 'Diffuse' else 'Non-Color'
        return node.outputs[0]
    tree.links.new(image('Diffuse'), shader.inputs['Base Color'])
    bump = tree.nodes.new('ShaderNodeNormalMap')
    tree.links.new(image('Normal'), bump.inputs['Color'])
    tree.links.new(bump.outputs[0], shader.inputs['Normal'])
    split = tree.nodes.new('ShaderNodeSeparateColor')
    tree.links.new(image('ORM'), split.inputs[0])
    tree.links.new(split.outputs[1], shader.inputs['Roughness'])
    tree.links.new(split.outputs[2], shader.inputs['Metallic'])
    if (MOD / 'assets' / 'Textures' / f'{sheet}_Emissive.png').is_file():
        tree.links.new(image('Emissive'), shader.inputs['Emission Color'])
        shader.inputs['Emission Strength'].default_value = 1.
    return m


def shown():
    """Where the pictures show what the mod's code places: name -> matrices."""
    def turn(angle):
        return Matrix.Rotation(angle, 4, 'Z')

    def move(point):
        return Matrix.Translation(point)
    out = {name: [] for name in MOVING}
    for rod in SYSTEM['rods']:
        a, along = math.radians(rod['angleDeg']), rod['along'] == 'axis'
        place = move(polar(rod['radiusM'] if along else rod['restM'], a, rod['restM'] if along else rod['x'])) @ turn(a)
        for kind in ('Weight', 'Lamp'):
            out[f'Home2_{kind}{"Wall" if along else "End"}'].append(place)
    out['Home2_Turntable'].append(move(AXIS * -OUT_X) @ turn(SPOKES[0]))
    # A sled on the turntable and one on each spoke; its +X is out of the end.
    flip = Matrix.Rotation(math.pi, 4, 'X')
    places = [p for p in D['sleds']['places'] if p['radiusM'] == 0 or p['id'].endswith('far')]
    for p in places:
        a = math.radians(p['angleDeg'])
        out['Home2_Sled'].append(move(polar(p['radiusM'], a, -OUT_X - .3)) @ turn(a) @ flip)
    # The cabins as src/Game/Fittings.cs turns them: one at the hub and one at the floor on each spoke, three ladders on each wall.
    half = (ELEV['nearM'] + ELEV['farM']) / 2
    for k, angle in enumerate(SPOKES):
        for side in (-1, 1):
            corner = ELEV['topRadiusM'] if (side > 0) == (k % 2 == 0) else FLOOR - .28
            place = move(radial(angle) * corner + radial(angle + math.pi / 2) * side * half + AXIS * -OUT_X) @ turn(angle + math.pi)
            out['Home2_CabinA' if side < 0 else 'Home2_CabinB'].append(place)
            for i in range(3):
                # As CabinLadders.Foot in src/Math/Elevators.cs: on the wall, the rungs towards the open side.
                wall = Vector((0, side * (ELEV['farM'] - ELEV['nearM']) / 2, -.5 - .75 * i))
                out['Home2_Ladder'].append(place @ move(wall) @ Matrix.Rotation(math.pi / 2 * (side + 1), 4, 'X'))
    for x, angle in head_places():
        out['Home2_Head'].append(move(polar(SPOT['lampRadiusM'], angle, x)) @ turn(angle) @ Matrix.Rotation(math.pi / 2, 4, 'Y'))
    out['Home2_Strip'] = [move(AXIS * x) for x in strip_places()]
    return out


MOVING = ('Home2_Turntable', 'Home2_Sled', 'Home2_CabinA', 'Home2_CabinB', 'Home2_Ladder', 'Home2_Head', 'Home2_Strip', 'Home2_WeightEnd',
          'Home2_WeightWall', 'Home2_LampEnd', 'Home2_LampWall', 'Home2_RoadLightLit', 'Home2_TubeLightLit')


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    ground, farmland = floor()
    models = [('Home2_Shell', hull(), 'Hull'), ('Home2_Floor', ground, 'Floor'), ('Home2_Farm', farmland, 'Farm'),
              ('Home2_EndA', end(-1), 'Structure'), ('Home2_EndB', end(1), 'Structure'), ('Home2_Spine', spine(), 'Structure'),
              ('Home2_Tubes', tubes(), 'Structure'), ('Home2_Turntable', turntable(), 'Structure'), ('Home2_Sled', sled(), 'Structure'),
              ('Home2_CabinA', cabin(-1), 'Structure'), ('Home2_CabinB', cabin(1), 'Structure'), ('Home2_Ladder', ladder(), 'Structure'),
              ('Home2_Head', head(), 'Structure'), ('Home2_Strip', strip(), 'Strip'),
              ('Home2_WeightEnd', weight_end(ACROSS[0]['sizeM']), 'Structure'), ('Home2_WeightWall', weight(TRIMS[0]['sizeM']), 'Structure'),
              ('Home2_LampEnd', lamps_across(), 'Lamp'), ('Home2_LampWall', lamps_along(), 'Lamp'),
              ('Home2_RoadLightLit', road_light(), sheets.LIGHT_SHEET), ('Home2_TubeLightLit', tube_light(), 'TubeLight')]
    materials = {sheet: material(sheet) for sheet in (*sheets.SHEETS, *sheets.FLAT_SHEETS, sheets.LIGHT_SHEET)}
    objects, places = [], shown()
    assert {name for name, _, _ in models if name in MOVING} == set(MOVING)
    for name, builder, sheet in models:
        collection = bpy.data.collections.new(name)
        scene.collection.children.link(collection)
        obj = builder.object(name, collection, materials[sheet])
        objects.append(obj)
        # Pictures show every moving piece where the code would put it; the exported mesh stays round its own origin.
        obj.hide_render = name in MOVING
        for i, matrix in enumerate(places.get(name, [])):
            copy = bpy.data.objects.new(f'{name}.{i}', obj.data)
            copy.matrix_world = matrix
            collection.objects.link(copy)
    vm = bpy.data.collections.new('Picking')
    scene.collection.children.link(vm)
    objects += [builder.object(name, vm, None) for name, builder in picking().items()]
    for obj in vm.objects:
        obj.hide_render = True
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    glb, total = Glb(), 0
    for obj in objects:
        vertices, indices = evaluated_geometry(obj, graph, True)
        glb.mesh(obj.name, vertices, indices)
        drawn = max(len(places.get(obj.name, [])), 0 if obj.name in MOVING or obj.name.endswith('_VM') else 1)
        total += drawn * len(indices) // 3
        print('MESH', obj.name, len(indices) // 3, 'triangles', len(vertices), 'vertices, drawn', drawn, 'times')
    print('DRAWN', total, 'triangles with every piece in the pictures (lit lights not counted)')
    target = MOD / 'assets' / 'Meshes' / 'Home2.glb'
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(glb.bytes())
    print('EXPORT', target.name, target.stat().st_size // 1024, 'KB')
    vm.hide_viewport = True
    bpy.context.preferences.filepaths.save_version = 0
    blend = MOD / 'art' / 'home2.blend'
    blend.unlink(missing_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(blend), compress=True, relative_remap=True)


if __name__ == '__main__':
    main()
