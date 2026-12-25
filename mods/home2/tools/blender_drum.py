"""Build the home2 drum from assets/home2-dims.json: art/home2.blend and assets/Meshes/Home2.glb.

    blender --background --factory-startup --python-exit-code 1 --python tools/blender_drum.py

Blender +Z is the spin axis, end A at -Z, end B at +Z. Both ends dock: end B is end A turned half a turn about the line of spoke 1
(TURN, as gen_drum.turn), so nothing of it is mirrored and its numbers read. The the exporter turns (x, y, z) into the game's (z, x, y), so an angle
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
sys.path[:0] = [str(MOD / 'art'), str(MOD / 'tools'), str(ROOT / 'tools' / 'modeling')]
import gen_drum  # noqa: E402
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


# End A to end B and back, in Blender's axes: half a turn about the line of spoke 1.
TURN = Matrix.Rotation(2 * SPOKES[0], 4, 'Z') @ Matrix.Rotation(math.pi, 4, 'X')
assert all((TURN @ polar(1, a, 1) - polar(1, 2 * SPOKES[0] - a, -1)).length < 1e-5 for a in (0., 1., 4.))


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

    def turned(self):
        """The same at the other end."""
        self.points = [TURN @ p for p in self.points]
        self.normals = [TURN.to_3x3() @ n for n in self.normals]
        return self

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
BAY_X, DECK_R = ELEV['innerX'], ELEV['deckRadiusM']  # end A's hub is sunk to here between the spokes, outside a round deck of this radius
STUB = DECK_R + 1.                                  # a spoke's square root on the round deck ends here; the rounded beam begins
CABIN_MID = (ELEV['nearM'] + ELEV['farM']) / 2      # a cabin's middle, from the spoke's line
GUIDE = ELEV['depthM'] / 2 + .35                    # a cabin runs between two guide cables: this far from its middle along the axis
GUIDE_TOP = ELEV['topRadiusM'] - ELEV['heightM'] - 1.5      # the outer cable is held from here, above the cabin at the hub
ROUNDING = 1.5                                      # of a spoke's corners
RAIL = 2.0                                          # half the gauge of the sleds' track
RAIL_END = max(p['radiusM'] for p in D['sleds']['places']) + 15.     # the rails end a sled's half length and a little past the last place
TABLE_DEEP = .5                                     # thickness of the turntable
assert 0 < ELEV['nearM'] - SPOKE_HALF <= .1 and ELEV['gapM'] < .1 and abs(BAY_X + ELEV['depthM'] / 2 - (OUT_X + IN_X) / 2) < 1e-9, 'a cabin runs against the middle of a spoke\'s side'
assert SPOKE_HALF in STRIPS and TABLE < DECK_R < STUB < GUIDE_TOP and ELEV['rampFootM'] < HUB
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


def deck(b, x, facing, inner):
    """A flat face of a hub at x, looking along the axis times facing, with a round hole of radius inner: plates in strips of 4 m beside each
    spoke's line, mitred between two spokes. Returns the pieces of its outer edge that no spoke hides, and of its inner edge, as (a, b)."""
    rim, hole, out = [], [], AXIS * facing
    for angle in SPOKES:
        s_axis, t_axis = frame(angle)
        for side in (1, -1):
            def at(s, t):
                return s_axis * s + t_axis * (t * side) + AXIS * x
            for ya, yb in spans(inner, HUB):
                y0 = max(s for s in STRIPS if s <= ya + 1e-9)
                left = [max(math.sqrt(max(inner ** 2 - y * y, 0.)), y) for y in (ya, yb)]
                right = [math.sqrt(max(HUB ** 2 - y * y, 0.)) for y in (ya, yb)]
                b.face([at(left[0], ya), at(right[0], ya), at(right[1], yb), at(left[1], yb)], 'plate',
                       [(left[0], ya - y0), (right[0], ya - y0), (right[1], yb - y0), (left[1], yb - y0)], out)
                if ya >= SPOKE_HALF - 2 - 1e-9:                         # also behind the spoke's rounded corners
                    rim.append((at(right[0], ya), at(right[1], yb)))
                if inner and yb <= inner / math.sqrt(2) + 1e-9:
                    hole.append((at(left[0], ya), at(left[1], yb)))
    return rim, hole


def bay_wall(b, pa, pb, down, deep, normals, u):
    """A wall of the sunk part of end A's hub, from the edge of the high deck down: a hazard stripe along the edge, plates below."""
    stripe = .6
    for d0, d1, band, v in ((0, stripe, 'hazard', (0, stripe)), (stripe, (stripe + deep) / 2, 'plate', (0, (deep - stripe) / 2)),
                            ((stripe + deep) / 2, deep, 'plate', ((deep - stripe) / 2, 0))):
        b.face([pa + down * d0, pb + down * d0, pb + down * d1, pa + down * d1], band, [(u[0], v[0]), (u[1], v[0]), (u[1], v[1]), (u[0], v[1])], normals)


def docking_hub(b, sign):
    """The outer side of end A's hub, face for face the colliders of docking_hub in tools/gen_drum.py: a round deck round the turntable
    with the roots of the four spokes, the deck sunk to where the cabins stop between them out to the open rim, and in each quarter a
    ramp from the sunk deck up to the round one. Returns the edge of the turntable's well."""
    out, high, deep = AXIS * sign, sign * OUT_X, OUT_X - BAY_X
    low = sign * BAY_X
    rim, hole = [], []
    for angle in SPOKES:
        s_axis, t_axis = frame(angle)
        for side in (1, -1):
            def at(s, t, x):
                return s_axis * s + t_axis * (t * side) + AXIS * x
            across = t_axis * side
            # The high deck: tread under the rails, plates on the spoke's root, a striped ring round the turntable beside it.
            for ya, yb in spans(TABLE, DECK_R):
                root = yb <= SPOKE_HALF + 1e-9
                left = [max(math.sqrt(max(TABLE ** 2 - y * y, 0.)), y) for y in (ya, yb)]
                right = [STUB if root else math.sqrt(max(DECK_R ** 2 - y * y, 0.)) for y in (ya, yb)]
                y0 = max(m for m in STRIPS if m <= ya + 1e-9)
                corners = [at(left[0], ya, high), at(right[0], ya, high), at(right[1], yb, high), at(left[1], yb, high)]
                if root:
                    b.face(corners, 'tread' if y0 == 0 else 'plate', [(left[0], ya - y0), (right[0], ya - y0), (right[1], yb - y0), (left[1], yb - y0)], out)
                else:
                    b.face(corners, 'hazard', [(ya, 0), (ya, right[0] - left[0]), (yb, right[1] - left[1]), (yb, 0)], out)
                    (ta, na), (tb, nb) = around(corners[1]), around(corners[2])
                    ua = DECK_R * ta
                    bay_wall(b, corners[1], corners[2], -out, deep, [na, nb, nb, na], (ua, ua + DECK_R * math.remainder(tb - ta, math.tau)))
                if yb <= TABLE / math.sqrt(2) + 1e-9:
                    hole.append((corners[0], corners[3]))
            # The root's side from the round deck to where the beam begins, and its end round the beam.
            start = math.sqrt(DECK_R ** 2 - SPOKE_HALF ** 2)
            bay_wall(b, at(start, SPOKE_HALF, high), at(STUB, SPOKE_HALF, high), -out, deep, across, (start, STUB))
            b.face([at(STUB, 0, high), at(STUB, SPOKE_HALF, high), at(STUB, SPOKE_HALF, low), at(STUB, 0, low)], 'truss',
                   [(0, 0), (SPOKE_HALF, 0), (SPOKE_HALF, 2), (0, 2)], s_axis)
            # The sunk deck, out to the rim.
            top = HUB / math.sqrt(2)
            marks = sorted({m for m in STRIPS if SPOKE_HALF <= m < top} | {DECK_R / math.sqrt(2), top})
            for a, c in zip(marks, marks[1:]):
                n = max(1, math.ceil((c - a) / 2 - 1e-9))
                for i in range(n):
                    ya, yb = a + (c - a) * i / n, c if i == n - 1 else a + (c - a) * (i + 1) / n
                    y0 = max(m for m in STRIPS if m <= ya + 1e-9)
                    left = [max(math.sqrt(max(DECK_R ** 2 - y * y, 0.)), y) for y in (ya, yb)]
                    right = [math.sqrt(HUB ** 2 - y * y) for y in (ya, yb)]
                    b.face([at(left[0], ya, low), at(right[0], ya, low), at(right[1], yb, low), at(left[1], yb, low)], 'plate',
                           [(left[0], ya - y0), (right[0], ya - y0), (right[1], yb - y0), (left[1], yb - y0)], out)
                    rim.append((at(right[0], ya, low), at(right[1], yb, low)))
            edge = SPOKE_HALF - 2                                        # the rim goes on behind the spoke's rounded corners
            rim.append((at(math.sqrt(HUB ** 2 - edge ** 2), edge, low), at(math.sqrt(HUB ** 2 - SPOKE_HALF ** 2), SPOKE_HALF, low)))
    hub_rim(b, rim, BAY_X - IN_X, -out)
    # The ramps: tread plate between two hazard stripes, closed sides.
    foot, half = ELEV['rampFootM'], ELEV['rampWidthM'] / 2
    long = math.hypot(foot - DECK_R, deep)
    for angle in SPOKES:
        s_axis, t_axis = frame(angle + math.pi / len(SPOKES))

        def at(s, t, x):
            return s_axis * s + t_axis * t + AXIS * x
        for w0, w1, band, v in ((-half, -half + .5, 'hazard', (0, .5)), (-half + .5, 0, 'tread', (0, half - .5)), (0, half - .5, 'tread', (half - .5, 0)),
                                (half - .5, half, 'hazard', (.5, 0))):
            b.face([at(DECK_R, w0, high), at(DECK_R, w1, high), at(foot, w1, low), at(foot, w0, low)], band,
                   [(0, v[0]), (0, v[1]), (long, v[1]), (long, v[0])], out * (foot - DECK_R) + s_axis * deep)
            # Between the ramp's straight top and the round deck.
            b.face([at(DECK_R, w0, high), at(DECK_R, w1, high), at(math.sqrt(DECK_R ** 2 - w1 * w1), w1, high), at(math.sqrt(DECK_R ** 2 - w0 * w0), w0, high)],
                   band, [(0, v[0]), (0, v[1]), (.2, v[1]), (.2, v[0])], out)
        start = math.sqrt(DECK_R ** 2 - half ** 2)
        for w in (-half, half):
            b.face([at(start, w, high), at(DECK_R, w, high), at(foot, w, low), at(start, w, low)], 'plate',
                   [(0, 0), ((DECK_R - start) / 2, 0), ((foot - start) / 2, deep / 2), (0, deep / 2)], t_axis * w)
    return hole


def around(point):
    """Angle about the axis and the unit vector away from it."""
    return math.atan2(point.y, point.x), Vector((point.x, point.y, 0)).normalized()


def hub_rim(b, rim, depth, inwards):
    """The round side of a hub between its spokes: painted flanges, two rows of windows, plates; one row under the sunk deck of end A.
    inwards: from the outer face to the inner."""
    layers = [(0, 1, 'accent', 0, 1), (1, 3, 'ports', 0, 2), (3, depth / 2, 'plate', 0, depth / 2 - 3),
              (depth / 2, depth - 3, 'plate', depth / 2 - 3, 0), (depth - 3, depth - 1, 'ports', 2, 0), (depth - 1, depth, 'accent', 1, 0)]
    if depth < 8:
        layers = [(0, 1, 'accent', 0, 1), (1, 3, 'ports', 0, 2), (3, depth - 1, 'plate', 0, depth - 4), (depth - 1, depth, 'accent', 1, 0)]
    for pa, pb in rim:
        (ta, na), (tb, nb) = around(pa), around(pb)
        ua = HUB * ta
        ub = ua + HUB * math.remainder(tb - ta, math.tau)
        for d0, d1, band, v0, v1 in layers:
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
    """A spoke: a closed square beam with rounded corners from the hub to the floor. track: its outer face carries the sleds' rails and a
    cabin runs against the middle of each side between two guide cables, so the clamps round it stay clear of both and hold the cables."""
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
    for s0, s1, foot in ((STUB if track else HUB - .8, FLOOR - 3, False), (FLOOR - 3, FLOOR + .25, True)):
        for p0, n0, p1, n1, band, v0, v1 in pieces:
            u = (s0, s1)
            if foot and band != 'truss':                                # hazard stripes at the floor, three times their drawn size
                band, u, v0, v1 = 'hazard', (s0 / 3, s1 / 3), min(v0 / 3, 1), min(v1 / 3, 1)
            b.face([at(s0, p0), at(s1, p0), at(s1, p1), at(s0, p1)], band, [(u[0], v0), (u[1], v0), (u[1], v1), (u[0], v1)],
                   [normal(n0), normal(n0), normal(n1), normal(n1)])
    # Clamps where the lengths of the beam are joined: square frames, a hand wider than the beam.
    grow, gap = h + .15, ELEV['depthM'] / 2 + .15
    joints = (75., 125., 175.)
    for s in joints:
        for k in range(4):
            if track and k == 1:
                continue
            _, n, flat = side_of(k)
            along = (-n[1], n[0])
            runs = [(-grow, grow)]
            if track and k in (0, 2):                                   # open where the cabin passes, and short of the face with the rails
                runs = [(-grow, -gap), (gap, h - c)] if k == 0 else [(-(h - c), -gap), (gap, grow)]
            for lo, hi in runs:
                b.face([at(s - .5, flat(lo, grow)), at(s + .5, flat(lo, grow)), at(s + .5, flat(hi, grow)), at(s - .5, flat(hi, grow))], 'accent',
                       [(lo + grow, 0), (lo + grow, 1), (hi + grow, 1), (hi + grow, 0)], normal(n))
                for side in (-1, 1):
                    b.face([at(s + side * .5, flat(lo, h - c)), at(s + side * .5, flat(hi, h - c)), at(s + side * .5, flat(hi, grow)),
                            at(s + side * .5, flat(lo, grow))], 'truss',
                           [(lo + grow, 0), (hi + grow, 0), (hi + grow, grow - h + c), (lo + grow, grow - h + c)], s_axis * side)
                for w, way in ((lo, -1), (hi, 1)):
                    if abs(w) < grow - 1e-9:
                        b.face([at(s - .5, flat(w, h)), at(s + .5, flat(w, h)), at(s + .5, flat(w, grow)), at(s - .5, flat(w, grow))], 'truss',
                               [(0, 0), (1, 0), (1, .15), (0, .15)], normal(along) * way)
    if not track:
        return
    for side in (-1, 1):
        # A rail of the sleds, from the turntable's edge out along the spoke.
        first, last = TABLE + .15, RAIL_END
        b.box(at((first + last) / 2, (side * RAIL, h + .02)), (s_axis, t_axis, out), ((last - first) / 2, .15, .02), 'truss', skip={(2, -1)})
        # The two guide cables of the cabin on this side, one before and one behind it along the axis, on arms that hold them off the wall:
        # the one towards the drum's middle comes out of the hub's rim, the other hangs from an arm above the cabin's place at the hub.
        for off in (-GUIDE, GUIDE):
            top = GUIDE_TOP if off > 0 else math.sqrt(HUB ** 2 - CABIN_MID ** 2) - .3
            b.tube(at(top, (side * CABIN_MID, off)), at(FLOOR + .15, (side * CABIN_MID, off)), .06, 4, 'cable', start=top)
            for s in (*joints, *((GUIDE_TOP,) if off > 0 else ())):
                reach = CABIN_MID + .1 - h
                b.box(at(s, (side * (h + reach / 2), off)), (t_axis, s_axis, out), (reach / 2, .1, .1), 'truss', skip={(0, -side)})
    b.box(at(RAIL_END + .4, (0, h + .2)), (s_axis, t_axis, out), (.3, RAIL + .6, .2), 'hazard', skip={(2, -1)})


def on_floor(angle, x, lift=0.):
    """A point on the floor's facets."""
    return polar(FLOOR / math.cos(math.remainder(angle - PHASE, math.tau / FACETS)) - lift, angle, x)


def cabin_stops(b, end):
    """Where a cabin comes down on the floor beside each spoke: tread plate between two hazard stripes."""
    x0, x1 = end * (BAY_X + ELEV['gapM']), end * (BAY_X + ELEV['gapM'] + ELEV['depthM'])
    lift = .008                                                         # under the cabin's floor at rest, which is gapM above the highest facet
    assert lift < ELEV['gapM'] / 2
    for angle in SPOKES:
        for side in (-1, 1):
            a = [angle + side * math.atan2(t, FLOOR) for t in (ELEV['nearM'] + .2, ELEV['farM'] - .2)]
            wide = ELEV['farM'] - ELEV['nearM'] - .4
            normal = -radial((a[0] + a[1]) / 2)
            for f0, f1, band, v in ((0, .2, 'hazard', (0, .5)), (.2, .8, 'tread', (0, 1.5)), (.8, 1, 'hazard', (.5, 0))):
                xa, xb = x0 + (x1 - x0) * f0, x0 + (x1 - x0) * f1
                b.face([on_floor(a[0], xa, lift), on_floor(a[1], xa, lift), on_floor(a[1], xb, lift), on_floor(a[0], xb, lift)], band,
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
    """An end: the turntable's well, the sleds' rails, the sunk deck with its ramps and the cabins' cables and stops. Built as end A;
    end B is that turned."""
    b = Builder('Structure')
    end_band(b, -1)
    lip(b, -1)
    for angle in SPOKES:
        beam(b, angle, -1, True)
    deck(b, -IN_X, 1, SPINE - .6)
    pit(b, docking_hub(b, -1), -1, TABLE_DEEP + .1)
    cabin_stops(b, -1)
    for angle in SPOKES:
        end_beam(b, None, angle, -1)
        # The board that carries the end's letter (letters): hazard stripes round its rim, plates on its back beside the spoke.
        r_axis, t_axis = frame(angle)
        middle, half, thick = r_axis * BOARD['radiusM'] - AXIS * (OUT_X + BOARD['thickM'] / 2), BOARD['sizeM'] / 2, BOARD['thickM']
        for axis, other in ((r_axis, t_axis), (t_axis, r_axis)):
            for way in (-1, 1):
                b.face([middle + axis * way * half + other * s * half + AXIS * t * thick / 2 for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'hazard',
                       [(0, 0), (2 * half, 0), (2 * half, thick), (0, thick)], axis * way)
        strips = [-half + 2 * half * i / 9 for i in range(10)]
        for s0, s1 in zip(strips, strips[1:]):
            b.face([middle + AXIS * thick / 2 + r_axis * s + t_axis * q * half for s, q in ((s0, -1), (s0, 1), (s1, 1), (s1, -1))], 'plate',
                   [(0, 0), (2 * half, 0), (2 * half, s1 - s0), (0, s1 - s0)], AXIS)
    return b.turned() if sign > 0 else b


# ---- the names (the Labels sheet) ----

BOARD = D['endLetters']                              # an end's letter: on a square board on each spoke's outer face, and on its inner face
HULL_LETTERS = [math.radians(60 * strip + 30) for strip in (0, 2, 4)]     # on the hull: the middle of each strip of land
HULL_LETTER_X, HULL_LETTER_FACETS = (HALF - 100.6, HALF - 19.4), 7       # from the first rib to the fifth, on which it stands; its width
assert RAIL_END + BOARD['sizeM'] / 2 < BOARD['radiusM'] < FLOOR - 3 - BOARD['sizeM'] / 2 and BOARD['innerSizeM'][0] / 2 <= SPOKE_HALF - ROUNDING


def plate(b, name, centre, normal, up, size, lift=.012):
    """A plate of the Labels sheet: upright along `up` for who looks at the face against its normal, never mirrored."""
    right = up.cross(normal)
    b.face([centre + normal * lift + right * p * size[0] / 2 + up * q * size[1] / 2 for p, q in ((-1, 1), (1, 1), (1, -1), (-1, -1))], None,
           [sheets.label_uv(name, *at) for at in ((0, 0), (1, 0), (1, 1), (0, 1))], normal)


def letters(sign):
    """An end's letter. On the board on each spoke's outer face beyond the sleds' track, its top away from the axis like the figures of a
    dial: the spoke that is uppermost reads upright from a ship in front of the end. On each spoke's inner face, tall and narrow, its top
    to the axis: upright for who stands on the floor and looks at the end. Both are end A's turned. And three large ones on the outside
    of the hull over the land, for a ship beside the drum: their tops towards +X at both ends, standing on five ribs."""
    b, name = Builder(sheets.LABELS), sheets.ENDS[sign > 0]
    for angle in SPOKES:
        r_axis, _ = frame(angle)
        plate(b, name, r_axis * BOARD['radiusM'] - AXIS * (OUT_X + BOARD['thickM']), -AXIS, r_axis, (BOARD['sizeM'], BOARD['sizeM']), 0)
        plate(b, name, r_axis * BOARD['innerRadiusM'] - AXIS * IN_X, AXIS, -r_axis, BOARD['innerSizeM'], .02)
    if sign > 0:
        b.turned()
    x0, x1 = sorted(sign * x for x in HULL_LETTER_X)
    dark = [sheets.label_uv(name, *q) for q in ((.012, .3), (.03, .3), (.03, .7), (.012, .7))]    # the board's rim: a piece of the dark plate
    for angle in HULL_LETTERS:
        col = round((angle - PHASE) / STEP)
        lines = [col + 2 * i - HULL_LETTER_FACETS for i in range(HULL_LETTER_FACETS + 1)]       # the creases between its facets

        def at(line, x, r=OUTER + .12):
            return polar(r, PHASE + line * STEP, x)
        for i, (la, lb) in enumerate(zip(lines, lines[1:])):            # read from outside with +X up: the angle grows to the right
            b.face([at(la, x1), at(lb, x1), at(lb, x0), at(la, x0)], None,
                   [sheets.label_uv(name, *q) for q in ((i / len(lines[1:]), 0), ((i + 1) / len(lines[1:]), 0), ((i + 1) / len(lines[1:]), 1), (i / len(lines[1:]), 1))],
                   radial(PHASE + (la + lb) / 2 * STEP))
            for x, facing in ((x0, -AXIS), (x1, AXIS)):
                b.face([at(la, x), at(lb, x), at(lb, x, SKIN), at(la, x, SKIN)], None, dark, facing)
        for line, way in ((lines[0], -1), (lines[-1], 1)):
            b.face([at(line, x0), at(line, x1), at(line, x1, SKIN), at(line, x0, SKIN)], None, dark, radial(PHASE + line * STEP + way * math.pi / 2))
    return b


BEAM = D['endBeams']
LENS = 1.2                                          # a floodlight's lit lens is a square of this size
# What a floodlight may light, in the plane of the hub's outer face: its spoke from this radius inwards, and the hub's face. Both are taken
# a little smaller than they are, so that the soft edge of the light stays off the drum's inside: the spoke's half width by LIT_SPOKE_INSET,
# the hub's radius by LIT_HUB_INSET. A mask in each lamp's shade has an opening of this outline as seen from the middle of the lens.
LIT_SPOKE_FROM, LIT_SPOKE_INSET, LIT_HUB_INSET = 135., .2, .5
MASK_AT, MASK_PLATE = 2.7, .04                       # the mask's outer face, from the housing's front along the aim; its thickness


def lit_outline(arc=8):
    """The outline of what a floodlight lights as (radius along its spoke, across it): 12 corners, the hub's round side as a polygon inside it."""
    half, disc = SPOKE_HALF - LIT_SPOKE_INSET, HUB - LIT_HUB_INSET
    first = math.asin(half / disc)                                      # where the spoke's edge meets the hub's rim
    turn = [first + (math.tau - 2 * first) * i / (arc + 1) for i in range(arc + 2)]
    return [(LIT_SPOKE_FROM, half), *((disc * math.cos(a), disc * math.sin(a)) for a in turn), (LIT_SPOKE_FROM, -half)]


def end_beam(b, lamps, angle, sign):
    """A pillar that stands on the hull's end face at a spoke's angle and sticks out along the axis: a chamfered foot, a plated column,
    a painted and a striped band, a head with a cap, and on both sides of the head a floodlight's housing turned to the middle of the hub's
    outer face. b takes the beam and the housings, lamps the two lit lenses; either may be None."""
    r_axis, t_axis = frame(angle)
    out = AXIS * sign
    base, full = r_axis * BEAM['radiusM'] + out * HALF, BEAM['sizeM'] / 2
    slim, reach = full * .74, BEAM['reachM']

    def sleeve(s0, s1, h0, h1, band, v, lengthwise=False):
        """Four sides of a square section from s0 to s1 out of the end face, half as wide as h0 and h1 there."""
        for k in range(4):
            n = r_axis * math.cos(k * math.pi / 2) + t_axis * math.sin(k * math.pi / 2)
            side = out.cross(n)
            corners = [base + out * s0 + n * h0 - side * h0, base + out * s0 + n * h0 + side * h0,
                       base + out * s1 + n * h1 + side * h1, base + out * s1 + n * h1 - side * h1]
            u = k * 2 * max(h0, h1)
            metres = [(s0, 0), (s0, 2 * h0), (s1, 2 * h1), (s1, 0)] if lengthwise else \
                [(u, v[0]), (u + 2 * h0, v[0]), (u + 2 * h1, v[1]), (u, v[1])]
            b.face(corners, band, metres, n * (s1 - s0) + out * (h0 - h1))
    out_at = BEAM['lampOutM']
    head = (out_at - 1.0, min(out_at + 1.0, reach - .5))                 # the head holds the lamps
    if b:
        sleeve(0, .9, full, full, 'truss', (0, .9))
        sleeve(.9, 1.5, full, slim, 'tread', (0, .7))
        sleeve(1.5, head[0] - 2.1, slim, slim, 'plate', None, lengthwise=True)
        sleeve(head[0] - 2.1, head[0] - 1.5, slim, slim, 'accent', (0, .6))
        sleeve(head[0] - 1.5, head[0] - .3, slim, slim, 'hazard', (0, 1))
        sleeve(head[0] - .3, head[0], slim, full, 'tread', (0, .5))
        sleeve(*head, full, full, 'truss', (0, head[1] - head[0]))
        sleeve(head[1], reach, full, full * .6, 'tread', (0, .8))
        top = full * .6
        b.face([base + out * reach + r_axis * p * top + t_axis * q * top for p, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'accent',
               [(0, 0), (2 * top, 0), (2 * top, 1), (0, 1)], out)
    square = ((-1, -1), (1, -1), (1, 1), (-1, 1))
    for side in (-1, 1):
        lens = base + out * out_at + t_axis * side * BEAM['lampAsideM']
        aim = (out * OUT_X - lens).normalized()
        up = (out - aim * out.dot(aim)).normalized()
        across = aim.cross(up)
        if lamps:
            lamps.face([lens + (up * p + across * q) * LENS / 2 for p, q in square], 'lamp', [(0, 0), (1, 0), (1, 1), (0, 1)], aim)
        if not b:
            continue
        deep, wide, narrow = 1.1, LENS / 2 + .06, .42
        front = lens - aim * .02
        back = front - aim * deep
        for k in range(4):
            n = up * math.cos(k * math.pi / 2) + across * math.sin(k * math.pi / 2)
            edge = aim.cross(n)
            b.face([back + n * narrow - edge * narrow, back + n * narrow + edge * narrow, front + n * wide + edge * wide, front + n * wide - edge * wide],
                   'tread', [(wide - narrow, 0), (wide + narrow, 0), (2 * wide, deep), (0, deep)], n * deep - aim * (wide - narrow))
        b.face([back + (up * p + across * q) * narrow for p, q in square], 'accent', [(0, 0), (2 * narrow, 0), (2 * narrow, 2 * narrow), (0, 2 * narrow)], -aim)
        b.face([front + (up * p + across * q) * wide for p, q in square], 'lens', [(0, 0), (1, 0), (1, 1), (0, 1)], aim)
        # The bracket: an arm from the head into the housing's side.
        b.box(front - aim * deep / 2 - t_axis * side * (BEAM['lampAsideM'] - full) * .75, (t_axis, r_axis, out), (.45, .2, .3), 'accent',
              skip={(0, -1), (0, 1)})
        shade(b, front, aim, up, across, wide, lens, [out * OUT_X + r_axis * r + t_axis * t for r, t in lit_outline()])


def shade(b, front, aim, up, across, housing, lens, target):
    """A floodlight's shade: a square hood of plate round the lens, shadeHalfM wide inside, that stands shadeM out along the lamp's aim
    from the housing's front (a square of half width `housing`). The side towards the drum (-up) and both flanks have the full length;
    the side away from the drum is short, and the flanks' corners there are cut back obliquely. Inner and outer faces and every edge
    are modelled and it closes on the housing, so no light gets out behind it: the game casts the lamp's shadows from this mesh."""
    long, inner, plate, stripe = BEAM['shadeM'], BEAM['shadeHalfM'], .05, .3
    outer = inner + plate
    cut, short = .25, 1.0                                               # the flanks are whole up to here across; the short side's length outside
    assert housing <= inner and 0 < cut < inner and short < long - stripe
    tall, dark = sheets.rows('Structure')['sign'][2], sheets.SIGN_U + .25

    def at(l, u, a):
        return front + aim * l + up * u + across * a

    def ends(u):
        """How long the hood is at this height on its oblique cut."""
        return long + (short - long) * (u - cut) / (outer - cut)

    def inside(points, facing):
        b.face([at(*p) for p in points], 'sign', [(dark + l, (u + a + 2 * inner) / (4 * inner) * tall) for l, u, a in points], facing)

    def outside(points, facing, band='plate'):
        b.face([at(*p) for p in points], band, [(u + a + 2 * outer, l - (long - stripe)) if band == 'hazard' else (l, u + a + 2 * outer) for l, u, a in points],
               facing)

    def edge(points, facing):
        b.face([at(*p) for p in points], 'hazard', [(l + u + a + 2 * outer, i // 2 * plate) for i, (l, u, a) in enumerate(points)], facing)
    # Towards the drum.
    inside([(0, -inner, -inner), (long, -inner, -inner), (long, -inner, inner), (0, -inner, inner)], up)
    for l0, l1, band in ((0, long - stripe, 'plate'), (long - stripe, long, 'hazard')):
        outside([(l0, -outer, -outer), (l1, -outer, -outer), (l1, -outer, outer), (l0, -outer, outer)], -up, band)
    edge([(long, -outer, -outer), (long, -outer, outer), (long, -inner, outer), (long, -inner, -outer)], aim)
    # The flanks.
    for s in (-1, 1):
        inside([(0, -inner, s * inner), (long, -inner, s * inner), (long, cut, s * inner), (0, cut, s * inner)], -across * s)
        inside([(0, cut, s * inner), (long, cut, s * inner), (ends(inner), inner, s * inner), (0, inner, s * inner)], -across * s)
        for l0, l1, band in ((0, long - stripe, 'plate'), (long - stripe, long, 'hazard')):
            outside([(l0, -outer, s * outer), (l1, -outer, s * outer), (l1, cut, s * outer), (l0, cut, s * outer)], across * s, band)
        outside([(0, cut, s * outer), (long, cut, s * outer), (short, outer, s * outer), (0, outer, s * outer)], across * s)
        edge([(long, -inner, s * inner), (long, cut, s * inner), (long, cut, s * outer), (long, -inner, s * outer)], aim)
        edge([(long, cut, s * inner), (ends(inner), inner, s * inner), (short, outer, s * outer), (long, cut, s * outer)], aim * (outer - cut) + up * (long - short))
    # Away from the drum.
    inside([(0, inner, -inner), (ends(inner), inner, -inner), (ends(inner), inner, inner), (0, inner, inner)], -up)
    outside([(0, outer, -outer), (short, outer, -outer), (short, outer, outer), (0, outer, outer)], up)
    edge([(ends(inner), inner, -inner), (ends(inner), inner, inner), (short, outer, outer), (short, outer, -outer)], aim * (outer - cut) + up * (long - short))
    # The mask: a plate across the hood near its mouth, tight against the side towards the drum and both flanks and as high as the flanks
    # reach there (light that passes above it leaves away from the drum). Its opening is the target's outline as seen from the middle of the
    # lens, on both its faces, so the opening's sides lie along the light.
    top = cut + (long - MASK_AT) / (long - short) * (outer - cut)
    frame = [(-inner, -inner), (-inner, inner), (top, inner), (top, -inner)]            # (up, across)

    def seen(point, l):
        way = point - lens
        spot = lens + way * ((front + aim * l - lens).dot(aim) / way.dot(aim)) - front
        return spot.dot(up), spot.dot(across)

    def turn_of(p):
        return math.atan2(p[1], p[0]) % math.tau

    def edge_at(outline, a):
        """Where the ray from the aim's point at angle a leaves an outline that is star-shaped round it."""
        for p in outline:
            if abs(math.remainder(turn_of(p) - a, math.tau)) < 1e-9:
                return p
        for p, q in zip(outline, outline[1:] + outline[:1]):
            d, e = (math.cos(a), math.sin(a)), (q[0] - p[0], q[1] - p[1])
            det = d[0] * -e[1] + e[0] * d[1]
            if abs(det) > 1e-12:
                s, t = (p[0] * -e[1] + e[0] * p[1]) / det, (d[0] * p[1] - d[1] * p[0]) / det
                if s > 0 and -1e-9 <= t <= 1 + 1e-9:
                    return p[0] + e[0] * t, p[1] + e[1] * t
        raise AssertionError('the outline does not go round the aim')
    holes = []
    for l, facing, band in ((MASK_AT - MASK_PLATE, -aim, 'sign'), (MASK_AT, aim, 'plate')):
        hole = [seen(point, l) for point in target]
        steps = [math.remainder(turn_of(q) - turn_of(p), math.tau) for p, q in zip(hole, hole[1:] + hole[:1])]
        assert all(s > 0 for s in steps) or all(s < 0 for s in steps), 'the opening is star-shaped round the aim'
        assert all(-inner < u < top and abs(a) < inner for u, a in hole), 'the opening is inside the mask'
        turns = sorted({round(turn_of(p), 9) for p in hole + frame})
        for a0, a1 in zip(turns, turns[1:] + [turns[0] + math.tau]):
            corners = [edge_at(hole, a0), edge_at(hole, a1), edge_at(frame, a1), edge_at(frame, a0)]
            metres = [(dark + 3.5 + a + inner, (u + inner) / (2 * inner) * tall) if band == 'sign' else (u + inner, a + inner) for u, a in corners]
            b.face([at(l, u, a) for u, a in corners], band, metres, facing)
        holes.append((l, hole))
    (l0, back), (l1, fore) = holes
    middle = at((l0 + l1) / 2, 0, 0)                                    # every side of the opening looks at the aim
    for i in range(len(back)):
        j = (i + 1) % len(back)
        corners = [at(l0, *back[i]), at(l0, *back[j]), at(l1, *fore[j]), at(l1, *fore[i])]
        b.face(corners, 'sign', [(dark + 5 + .1 * i, 0), (dark + 5.1 + .1 * i, 0), (dark + 5.1 + .1 * i, MASK_PLATE), (dark + 5 + .1 * i, MASK_PLATE)],
               middle - (corners[0] + corners[1] + corners[2] + corners[3]) / 4)
    edge([(MASK_AT - MASK_PLATE, top, -inner), (MASK_AT - MASK_PLATE, top, inner), (MASK_AT, top, inner), (MASK_AT, top, -inner)], up)
    # Where it meets the housing: a frame from the housing's edge to the hood's outside, seen from behind.
    for k in range(4):
        n, e = ((up, across), (across, -up), (-up, -across), (-across, up))[k]
        b.face([front + n * housing - e * housing, front + n * housing + e * housing, front + n * outer + e * outer, front + n * outer - e * outer], 'accent',
               [(outer - housing, 0), (outer + housing, 0), (2 * outer, outer - housing), (0, outer - housing)], -aim)


def end_lamps():
    """The lit lenses of all the end beams' floodlights, in place."""
    b = Builder('Strip')
    for sign in (-1, 1):
        for angle in SPOKES:
            end_beam(None, b, angle, sign)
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
    """The x of the middle of every piece of the light bar: one before the first station, two between each two, one after the last."""
    out = [STATIONS[0] - 13.]
    for x in STATIONS:
        out += [x + 13.] + ([x + 37.] if x != STATIONS[-1] else [])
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


SLED_PLATE = sheets.LABEL_METRES['sled']             # a sled's name on its standing room
SLED_SIDE = (1.0, .5)                                # and on its long sides


def sled_label(name):
    """A sled's name: in the middle of each standing room, its top towards the sled's +Y (which the code points at the axis), and on both
    long sides, its top towards +X (out of the end). In the sled's own axes, as sled()."""
    b, long, wide, thick = Builder(sheets.LABELS), 5., 3., .3
    for sign in (-1, 1):
        plate(b, f'SLED {name}', AXIS * thick + OUTWARDS * sign * (long + wide) / 2, AXIS, OUTWARDS, SLED_PLATE)
        plate(b, f'SLED {name}', ROUND_AXIS * sign * wide, ROUND_AXIS * sign, AXIS, SLED_SIDE)
    return b


DIGIT = sheets.LABEL_METRES['cabin']                  # a cabin's name plate: wide, high


def sign(b, centre, normal, up):
    """The warning sign USE GRAB HANDLES of the 'sign' band: upright along `up` for who looks at the face against its normal."""
    right = up.cross(normal)
    wide, high = sheets.SIGN[0] / 2, sheets.SIGN[1] / 2
    edge, tall = .03, sheets.rows('Structure')['sign'][2]
    b.face([centre + normal * .012 + right * p * wide + up * q * high for p, q in ((-1, 1), (1, 1), (1, -1), (-1, -1))], 'sign',
           [(edge, 0), (sheets.SIGN_U - edge, 0), (sheets.SIGN_U - edge, tall), (edge, tall)], normal)


def cabin_at(spoke):
    """A place in a cabin's own axes: out of the end is -X (here -AXIS), to the axis +Y (OUTWARDS), a from the middle to the open side."""
    away = ROUND_AXIS * -spoke
    return lambda x, y, a: AXIS * x + OUTWARDS * y + away * a


def cabin_label(number, letter):
    """A cabin's name, 3B: on both walls across the axis, outside and inside, its top to the axis, and outside on the ceiling, its top
    towards the drum's middle. Beside the guide cable that passes the wall's middle, away from the ladders."""
    b, at = Builder(sheets.LABELS), cabin_at(-1 if number % 2 else 1)
    deep, high, half, thin = ELEV['depthM'], ELEV['heightM'], (ELEV['farM'] - ELEV['nearM']) / 2, ELEV['wallM']
    middle = half - .3 - .2 - DIGIT[0] / 2
    for x, facing in ((0, AXIS), (-thin, -AXIS), (-deep, -AXIS), (-deep + thin, AXIS)):
        plate(b, f'{number}{letter}', at(x, high / 2, middle), facing, OUTWARDS, DIGIT)
    plate(b, f'{number}{letter}', at(-deep / 2, high, middle), OUTWARDS, AXIS, DIGIT)
    return b


def cabin(number):
    """An elevator's cabin without its name (cabin_label), the same for every odd number and for every even one. It is exactly the five boxes of its colliders (src/Math/Elevators.cs), each wallM thick: floor (its outer face at
    Y = 0), ceiling (towards the axis, +Y), the walls towards the drum's middle (outer face at X = 0) and towards the end (out of the end
    is -X) and the wall at the spoke at Z = -2 (odd numbers) or +2 (even ones); the side away from the spoke is open over its full width
    and height, in a hazard frame. Its origin is the middle of the edge where the outer faces of the floor and of the wall towards the
    drum's middle meet. Inside, beside the name plate, both walls across the axis carry the warning sign. A sill over the cabin's whole depth leads up to the floor at the open side, the sixth
    box of the colliders: its top falls from the floor's top at the opening to sillEndM above the floor's underside, sillM further out, and
    it is sillThickM thick. The ladders on the inside of the wall at the spoke are sub-parts of their own."""
    b, spoke = Builder('Structure'), -1 if number % 2 else 1
    deep, high, half = ELEV['depthM'], ELEV['heightM'], (ELEV['farM'] - ELEV['nearM']) / 2
    thin, border = ELEV['wallM'], .3
    away = ROUND_AXIS * -spoke                                          # from the wall at the spoke to the open side

    def at(x, y, a):
        return AXIS * x + OUTWARDS * y + away * a
    # The four walls round the opening: (a corner of the outer face, along it, its length, into the room, paint inside, paint outside,
    # whether its end at the opening runs over the full length or between its two neighbours)
    walls = [((-deep, 0), (1, 0), deep, (0, 1), 'tread', 'truss', True), ((-deep, high), (1, 0), deep, (0, -1), 'plate', 'plate', True),
             ((0, 0), (0, 1), high, (-1, 0), 'plate', 'plate', False), ((-deep, 0), (0, 1), high, (1, 0), 'plate', 'plate', False)]
    for (x, y), run, long, into, inside, outside, full in walls:
        normal = AXIS * into[0] + OUTWARDS * into[1]
        scale = min(1., sheets.rows('Structure')[inside][2] / long, sheets.rows('Structure')[outside][2] / long)
        # The inner face lies between the inner faces of its three neighbours.
        for depth, facing, band, t0, t1, a0 in ((thin, normal, inside, thin, long - thin, -half + thin), (0, -normal, outside, 0, long, -half)):
            def on(t, a):
                return at(x + run[0] * t + into[0] * depth, y + run[1] * t + into[1] * depth, a)
            b.face([on(t0, a0), on(t1, a0), on(t1, half - border), on(t0, half - border)], band,
                   [(a0 + half, t0 * scale), (a0 + half, t1 * scale), (2 * half - border, t1 * scale), (2 * half - border, t0 * scale)], facing)
            b.face([on(t0, half - border), on(t1, half - border), on(t1, half), on(t0, half)], 'hazard',
                   [(t0, 0), (t1, 0), (t1, border), (t0, border)], facing)
        t0, t1 = (0, long) if full else (thin, long - thin)             # its end round the opening
        b.face([at(x + run[0] * t + into[0] * d, y + run[1] * t + into[1] * d, half) for t, d in ((t0, 0), (t1, 0), (t1, thin), (t0, thin))], 'hazard',
               [(t0, 0), (t1, 0), (t1, thin), (t0, thin)], away)
    # The wall at the spoke: outside the whole box's side, inside between the other four.
    b.face([at(-deep, 0, -half), at(0, 0, -half), at(0, high, -half), at(-deep, high, -half)], 'plate', [(0, 0), (deep, 0), (deep, high), (0, high)], -away)
    b.face([at(-deep + thin, thin, -half + thin), at(-thin, thin, -half + thin), at(-thin, high - thin, -half + thin), at(-deep + thin, high - thin, -half + thin)],
           'plate', [(thin, thin), (deep - thin, thin), (deep - thin, high - thin), (thin, high - thin)], away)
    # The sill: its top, its underside, its far end and its two sides.
    reach, fall, plate = ELEV['sillM'], thin - ELEV['sillEndM'], ELEV['sillThickM']
    long = math.hypot(reach, fall)
    lean = (plate * reach / long, plate * fall / long)                  # from the underside to the top: towards the axis, away from the spoke
    top, under = [(thin, half), (thin - fall, half + reach)], [(thin - lean[0], half - lean[1]), (thin - fall - lean[0], half + reach - lean[1])]
    slope = OUTWARDS * lean[0] + away * lean[1]
    for line, band, facing in ((top, 'hazard', slope), (under, 'truss', -slope)):
        b.face([at(-deep, *line[0]), at(0, *line[0]), at(0, *line[1]), at(-deep, *line[1])], band, [(0, 0), (deep, 0), (deep, long), (0, long)], facing)
    b.face([at(-deep, *top[1]), at(0, *top[1]), at(0, *under[1]), at(-deep, *under[1])], 'hazard', [(0, 0), (deep, 0), (deep, plate), (0, plate)],
           away * reach - OUTWARDS * fall)
    for x in (-deep, 0):
        b.face([at(x, *top[0]), at(x, *top[1]), at(x, *under[1]), at(x, *under[0])], 'hazard', [(0, 0), (long, 0), (long, plate), (0, plate)], AXIS * (1 if x == 0 else -1))
    middle = half - border - .2 - DIGIT[0] / 2                          # the name plate's place (cabin_label)
    # The warning sign inside, between the number and the ladders, its top to the axis.
    beside = middle - DIGIT[0] / 2 - .1 - sheets.SIGN[0] / 2
    assert beside - sheets.SIGN[0] / 2 > -half + thin + .2 + .05, 'the sign stays clear of the ladders, which stand 0.2 m off the wall at the spoke'
    for x, facing in ((-thin, -AXIS), (-deep + thin, AXIS)):
        sign(b, at(x, high / 2, beside), facing, OUTWARDS)
    return b


def hub_ladder():
    """A fixed ladder at end A's hub, from the sunk deck up a spoke's side and over its edge: X across it, Y up it (out of the end), the
    spoke's side at Z = 0 and its outer face at Y = spokeOuterX - innerX. Two rails that bend over the edge like a grab hoop and run in
    over the face, a yellow rung at every grab of gen_drum.hub_ladder, which also writes the <Grabs>. All of it is outside the spoke's box."""
    b = Builder('Structure')
    shape = gen_drum.hub_ladder(D)
    half, flat, slim, off = shape['half'], .03, .025, shape['off']
    path = [Vector((y, z)) for y, z in shape['rail']]

    def at(x, p):
        return AXIS * x + OUTWARDS * p[0] + ROUND_AXIS * p[1]
    turns = [Vector((-(q - p).y, (q - p).x)).normalized() for p, q in zip(path, path[1:])]      # each piece's side away from the spoke
    mitres = [turns[0]] + [(m + n).normalized() / (m + n).normalized().dot(m) for m, n in zip(turns, turns[1:])] + [turns[-1]]
    start = 0.
    for i, (p, q) in enumerate(zip(path, path[1:])):
        long = (q - p).length
        u = (start, start + long)
        start += long
        for side in (-1, 1):
            x = side * (half - slim)
            for way in (-1, 1):                                         # towards the spoke and away from it
                b.face([at(x - slim, p + mitres[i] * flat * way), at(x - slim, q + mitres[i + 1] * flat * way), at(x + slim, q + mitres[i + 1] * flat * way),
                        at(x + slim, p + mitres[i] * flat * way)], 'tread', [(u[0], 0), (u[1], 0), (u[1], 2 * slim), (u[0], 2 * slim)], at(0, turns[i] * way))
                b.face([at(x + way * slim, p - mitres[i] * flat), at(x + way * slim, q - mitres[i + 1] * flat), at(x + way * slim, q + mitres[i + 1] * flat),
                        at(x + way * slim, p + mitres[i] * flat)], 'tread', [(u[0], 0), (u[1], 0), (u[1], 2 * flat), (u[0], 2 * flat)], AXIS * way)
    for side in (-1, 1):
        for y in shape['feet']:                                         # the feet that hold it off the spoke's side
            b.box(AXIS * side * (half - slim) + OUTWARDS * y + ROUND_AXIS * off / 2, (ROUND_AXIS, AXIS, OUTWARDS), (off / 2, .02, .03), 'tread',
                  skip={(0, -1), (0, 1)})
    reach, thick = half - .05, .022
    for i, (y, z, (ny, nz)) in enumerate(shape['grabs']):
        # Yellow all over, as the cabins' ladder: each rung takes the middle of one yellow stripe of the hazard band.
        middle, out, along = at(0, (y, z)), at(0, (ny, nz)).normalized(), at(0, (-nz, ny)).normalized()
        first = .32 + .04 * (i % 9)
        for up, side in ((along, out), (out, -along), (-along, -out), (-out, along)):
            b.face([middle + up * thick + AXIS * x * reach + side * t * thick for x, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'hazard',
                   [(first, 0), (first + 2 * reach, 0), (first + 2 * reach, 2 * thick), (first, 2 * thick)], up)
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


SUN = D['sunStrip']
assert abs(SUN['slices'] * SUN['sliceDeg'] - 360) < 1e-9, 'the slices of the light bar close the circle'


def strip():
    """One slice of the light bar: sliceDeg of the circle about +Y, over the whole spine, a flat quad for each piece between the stations.
    Its origin is the middle of the drum on the axis; the game draws it turned about the axis for every lit slice."""
    b, radius, half, aside = Builder('Strip'), SUN['radiusM'], STRIP_LENGTH / 2, math.radians(SUN['sliceDeg']) / 2
    assert radius * math.cos(aside) > SPINE, 'the light bar stays outside the spine'
    edges = [(OUTWARDS * math.cos(a) + ROUND_AXIS * math.sin(a)) * radius for a in (-aside, aside)]
    for x in strip_places():
        b.face([edges[0] + AXIS * (x - half), edges[0] + AXIS * (x + half), edges[1] + AXIS * (x + half), edges[1] + AXIS * (x - half)],
               'lamp', [(0, 0), (1, 0), (1, 1), (0, 1)], OUTWARDS)
    return b


def weight_end(size):
    """An end weight: a drum on its cable, which runs along the sub-part's Y. Hazard bands at both ends, a collar where the cable goes in.
    The paint grows with the drum: the stripes go once round it, the plates twice."""
    b, count = Builder('Structure'), 16
    radius, half = size[0] / 2, size[1] / 2
    tile = sheets.SHEETS['Structure'][0]
    scale = math.tau * radius / tile                                    # metres of drum for a texture metre of the stripes
    band, plates = scale * 1., (half - scale) * 2 / scale               # the striped band's height; the plates' height in their own metres
    assert plates <= sheets.rows('Structure')['plate'][2] and band < half

    def at(i):
        a = math.tau * i / count
        return AXIS * math.cos(a) + ROUND_AXIS * math.sin(a)
    for i in range(count):
        n, u = [at(i), at(i + 1)], [tile * i / count, tile * (i + 1) / count]
        for y0, y1, paint, v, turns in ((-half, -half + band, 'hazard', (0, 1), 1), (-half + band, 0, 'plate', (0, plates), 2),
                                        (0, half - band, 'plate', (plates, 0), 2), (half - band, half, 'hazard', (1, 0), 1)):
            b.face([n[0] * radius + OUTWARDS * y0, n[1] * radius + OUTWARDS * y0, n[1] * radius + OUTWARDS * y1, n[0] * radius + OUTWARDS * y1], paint,
                   [(u[0] * turns, v[0]), (u[1] * turns, v[0]), (u[1] * turns, v[1]), (u[0] * turns, v[1])], [n[0], n[1], n[1], n[0]])
        for sign in (-1, 1):
            b.face([OUTWARDS * sign * half, n[0] * radius + OUTWARDS * sign * half, n[1] * radius + OUTWARDS * sign * half], 'tread',
                   [(u[0] + u[1], 2), (2 * u[0], 0), (2 * u[1], 0)], OUTWARDS * sign)
    collar = radius / 4
    for sign in (-1, 1):
        b.box(OUTWARDS * sign * (half + .25), (OUTWARDS, AXIS, ROUND_AXIS), (.25, collar, collar), 'truss', skip={(0, -sign)})
    return b


def lamps_across():
    """A glowing belt round an end weight."""
    b, count, radius = Builder('Lamp'), 16, ACROSS[0]['sizeM'][0] / 2 + .05
    high = ACROSS[0]['sizeM'][0] / 24
    for i in range(count):
        n = [AXIS * math.cos(math.tau * k / count) + ROUND_AXIS * math.sin(math.tau * k / count) for k in (i, i + 1)]
        b.face([n[0] * radius - OUTWARDS * high, n[1] * radius - OUTWARDS * high, n[1] * radius + OUTWARDS * high, n[0] * radius + OUTWARDS * high], 'lamp',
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
        # The channel's side.
        b.face([point(x0, sign * CHANNEL, roof), point(x1, sign * CHANNEL, roof), point(x1, sign * CHANNEL, CHANNEL_FLOOR), point(x0, sign * CHANNEL, CHANNEL_FLOOR)],
               'plate', [(x0 + HALF, 0), (x1 + HALF, 0), (x1 + HALF, 2.5), (x0 + HALF, 2.5)], t_axis * -sign)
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
    """One lit lamp of the row along a tube: a quad a hair above its painted lens. Its origin is on the rod's line."""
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


def steps(first, last, spacing):
    """As Steps in src/Math/FloorLights.cs."""
    return [first + i * spacing for i in range(int(math.floor((last - first) / spacing + 1e-6)) + 1)]


def safety_lights():
    """Lit copies of half of the road lights, in place: of each pair across a road one, on alternating sides from pair to pair along the
    road, in the order of RoadLightMap in src/Math/FloorLights.cs. One builder for each slice of the circle that a light's own angle is in."""
    count, half = D['safetySlices'], LIGHTS['sizeM'] / 2
    out = [Builder(sheets.LIGHT_SHEET) for _ in range(count)]

    def add(angle, x):
        r_axis, t_axis = frame(angle)
        middle = on_floor(angle, x) - r_axis * LIGHTS['liftM']
        out[int(math.degrees(angle) % 360 // (360 / count))].face(
            [middle + AXIS * s * half + t_axis * t * half for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))], 'light',
            [(0, 1), (1, 1), (1, 0), (0, 0)], -r_axis)
    for row in LIGHTS['rows']:
        if row['along'] == 'axis':
            aside = math.atan(row['sideM'] / FLOOR)
            for angle in row['anglesDeg']:
                for k, x in enumerate(steps(row['firstM'], row['lastM'], row['spacingM'])):
                    add(math.radians(angle) + (1 if k % 2 else -1) * aside, x)
        else:
            for x in row['xsM']:
                for span in row['spansDeg']:
                    for k, angle in enumerate(steps(*span, row['spacingDeg'])):
                        add(math.radians(angle), x + (1 if k % 2 else -1) * row['sideM'])
    return out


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
    band = sheets.rows('Structure')['hazard'][2] / 2                    # a collar is as long as the stripes are high
    for sign in (-1, 1):
        collar = list(half)
        collar[slide] = band
        b.box(axes[slide] * sign * (half[slide] - band - .4), axes, collar, 'hazard')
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
        for name in ('WeightWall',) if along else ('WeightEnd', 'LampEnd'):
            out[f'Home2_{name}'].append(place)
    # What stands at an end, for end A; end B's is the same turned.
    at_end = {}

    def put(name, matrix, named=None):
        at_end.setdefault(name, []).append((matrix, named))
    put('Home2_Turntable', move(AXIS * -OUT_X) @ turn(SPOKES[0]))
    # The sleds as the launch leaves them: 1 on the turntable, 2 to 4 on the first place of their spokes; a sled's +X is out of the end.
    flip = Matrix.Rotation(math.pi, 4, 'X')
    for number, p in enumerate([p for p in D['sleds']['places'] if p['radiusM'] == 0 or (p['id'].endswith('near') and not p['id'].startswith('1'))], 1):
        a = math.radians(p['angleDeg'])
        put('Home2_Sled', move(polar(p['radiusM'], a, -OUT_X - .3)) @ turn(a) @ flip, f'Home2_SledLabel{number}')
    # The cabins: one at the hub and one at the floor on each spoke, numbered spoke by spoke, the odd one on the side of falling angle;
    # three ladders on the wall at the spoke.
    for k, angle in enumerate(SPOKES):
        for side in (-1, 1):
            corner = ELEV['topRadiusM'] if (side > 0) == (k % 2 == 0) else ELEV['restRadiusM']
            place = move(radial(angle) * corner + radial(angle + math.pi / 2) * side * CABIN_MID + AXIS * -(BAY_X + ELEV['gapM'])) @ turn(angle + math.pi)
            number = 2 * k + (1 if side < 0 else 2)
            put('Home2_CabinOdd' if number % 2 else 'Home2_CabinEven', place, f'Home2_CabinLabel{number}')
            for i in range(3):
                # As CabinLadders.Foot in src/Math/Elevators.cs: on the wall, the rungs towards the open side.
                wall = Vector((0, side * ((ELEV['farM'] - ELEV['nearM']) / 2 - ELEV['wallM']), -.5 - .75 * i))
                put('Home2_Ladder', place @ move(wall) @ Matrix.Rotation(math.pi / 2 * (side + 1), 4, 'X'))
    # The hub's ladders stand where gen_drum.py writes them into the part: up is out of the end, the rungs away from the spoke's side.
    for angle in SPOKES:
        for side in (-1, 1):
            r_axis, t_axis = frame(angle)
            foot = r_axis * ELEV['ladderRadiusM'] + t_axis * side * SPOKE_HALF - AXIS * BAY_X
            put('Home2_HubLadder', move(foot) @ Matrix((-AXIS, t_axis * side, r_axis * side)).transposed().to_4x4())
    for letter, to_end in (('A', Matrix.Identity(4)), ('B', TURN)):
        for name, items in at_end.items():
            for matrix, named in items:
                out[name].append(to_end @ matrix)
                if named:
                    out[named + letter].append(to_end @ matrix)
    for x, angle in head_places():
        out['Home2_Head'].append(move(polar(SPOT['lampRadiusM'], angle, x)) @ turn(angle) @ Matrix.Rotation(math.pi / 2, 4, 'Y'))
    out['Home2_Strip'] = [turn(math.radians(SUN['sliceDeg'] * i)) for i in range(SUN['slices'] // 2)]      # a lit half
    return out


CABINS = ('Home2_CabinOdd', 'Home2_CabinEven')
CABIN_LABELS = tuple(f'Home2_CabinLabel{i}{e}' for e in sheets.ENDS for i in range(1, 2 * len(SPOKES) + 1))
SLED_LABELS = tuple(f'Home2_SledLabel{i}{e}' for e in sheets.ENDS for i in range(1, D['sleds']['perEnd'] + 1))
assert D['sleds']['perEnd'] == sheets.SLEDS_PER_END and 2 * len(SPOKES) == sheets.CABINS_PER_END, 'a cell of the Labels sheet for every name'
MOVING = ('Home2_Turntable', 'Home2_Sled', *CABINS, *CABIN_LABELS, *SLED_LABELS, 'Home2_Ladder', 'Home2_HubLadder', 'Home2_Head', 'Home2_Strip', 'Home2_WeightEnd',
          'Home2_WeightWall', 'Home2_LampEnd', 'Home2_RoadLightLit', 'Home2_TubeLightLit')


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    ground, farmland = floor()
    models = [('Home2_Shell', hull(), 'Hull'), ('Home2_Floor', ground, 'Floor'), ('Home2_Farm', farmland, 'Farm'),
              ('Home2_EndA', end(-1), 'Structure'), ('Home2_EndB', end(1), 'Structure'), ('Home2_Spine', spine(), 'Structure'),
              ('Home2_Tubes', tubes(), 'Structure'), ('Home2_Turntable', turntable(), 'Structure'), ('Home2_Sled', sled(), 'Structure'),
              ('Home2_CabinOdd', cabin(1), 'Structure'), ('Home2_CabinEven', cabin(2), 'Structure'),
              *((name, cabin_label(int(name[-2]), name[-1]), sheets.LABELS) for name in CABIN_LABELS),
              *((name, sled_label(name[-2:]), sheets.LABELS) for name in SLED_LABELS),
              ('Home2_EndA_Letters', letters(-1), sheets.LABELS), ('Home2_EndB_Letters', letters(1), sheets.LABELS),
              ('Home2_Ladder', ladder(), 'Structure'),
              ('Home2_HubLadder', hub_ladder(), 'Structure'),
              ('Home2_Head', head(), 'Structure'), ('Home2_Strip', strip(), 'Strip'),
              ('Home2_WeightEnd', weight_end(ACROSS[0]['sizeM']), 'Structure'), ('Home2_WeightWall', weight(TRIMS[0]['sizeM']), 'Structure'),
              ('Home2_LampEnd', lamps_across(), 'Lamp'), ('Home2_EndLamps', end_lamps(), 'Strip'),
              *((f'Home2_SafetyLights{i:02d}', b, sheets.LIGHT_SHEET) for i, b in enumerate(safety_lights())),
              ('Home2_RoadLightLit', road_light(), sheets.LIGHT_SHEET), ('Home2_TubeLightLit', tube_light(), 'TubeLight')]
    materials = {sheet: material(sheet) for sheet in (*sheets.SHEETS, *sheets.FLAT_SHEETS, sheets.LIGHT_SHEET, sheets.LABELS)}
    objects, places = [], shown()
    assert {name for name, _, _ in models if name in MOVING} == set(MOVING)
    for name, builder, sheet in models:
        collection = bpy.data.collections.new(name)
        scene.collection.children.link(collection)
        obj = builder.object(name, collection, materials[sheet])
        objects.append(obj)
        # Pictures show every moving piece where the code would put it; the exported mesh stays round its own origin.
        obj.hide_render = name in MOVING or name.startswith('Home2_SafetyLights')      # the code hides and shows those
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
    print('DRAWN', total, 'triangles with every piece in the pictures (half the light bar, every safety light, no other lit light)')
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
