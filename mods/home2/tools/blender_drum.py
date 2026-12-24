"""Build the home2 drum from assets/home2-dims.json: art/home2.blend, assets/Meshes/Home2.glb and Home2_Collision.glb.

    blender --background --factory-startup --python-exit-code 1 --python tools/blender_drum.py

Blender +Z is the spin axis with the open end at +Z; the exporter turns (x, y, z) into the game's (z, x, y), so an angle
here is the contract's theta (from game +Y towards +Z). Every surface stays inside the four rectangles of the contract:
shell, spoke slab, hub, lip. The floor is exactly the colliders' facets (apothem = floorRadiusM). Relief on the outside,
on the hub's faces and round the windows is cut INTO the solid, never added on top, so nothing lacks a collider.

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
SLAB0, SLAB1, HUB = D['spokeSlabMinX'], D['spokeSlabMaxX'], D['hubRadiusM']
SPOKE_X, SPOKE_HALF = (SLAB0 + SLAB1) / 2, D['spokeWidthM'] / 2
SPOKES = [math.radians(D['spokePhaseDeg'] + k * 360 / D['spokeCount']) for k in range(D['spokeCount'])]

COLS = FACETS * 2                                   # half facets; column c spans angles (c, c+1) * STEP from the phase
STEP = math.tau / COLS
SYSTEM, COVER = D['counterweights'], D['counterweights']['cover']
ACROSS = [r for r in SYSTEM['rods'] if r['along'] == 'radius']
TRIMS = [r for r in SYSTEM['rods'] if r['along'] == 'axis']
COLUMN, FOOT, FOOT_HIGH = SYSTEM['columnWidthM'] / 2, SYSTEM['columnFootWidthM'] / 2, SYSTEM['columnFootHeightM']
CHAMFER, WALL = 1.2, .65                            # of a column; with this wall its bore is a plain square
CHANNEL, CHANNEL_FLOOR = 3.2, FLOOR + 1.5           # the tube along the wall goes this far into the shell; half its width
NECK = 5.0                                          # as NECK_RADIUS in gen_drum.py
FLAT = math.cos(math.pi / FACETS)                   # apothem / corner radius
RING = 4.0                                          # width of the bands that close the shell at both ends
SKIN, GLASS, LONGERON = OUTER - .55, OUTER - 1.0, OUTER - .20      # corner radii of the outside relief
SECTOR = COLS // 6
assert COLS % 6 == 0 and abs(math.remainder(SPOKES[0] - PHASE, STEP)) < 1e-9, 'strip borders must fall on half facets'
FIRST = round((SPOKES[0] - PHASE) / STEP)           # column where the first land strip starts (under spoke 0)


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


def floor(end):
    """The land and farm strips from the hub end to x = end, one quad per half facet and 10 m: (floor, farmland)."""
    b, farm, rng, sow = Builder('Floor'), Builder('Farm'), random.Random(2), random.Random(7)
    xs = sorted({*cells(-HALF, end), *(x + 5. for x in CROSSINGS), COVER['minX'], COVER['maxX']})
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
            if road:
                # Half a road on each side of its centre line, walkways on the outer sides, the lights on the row's places.
                target, band, flip = b, 'road', False
                offset = (PITCH / 2 - road['firstM'] - ALONG) % PITCH
                v = (0., H) if c % COLS in ROADS else (H, 0.)
                offset += 0 if v[0] else 2 * PITCH                      # the two halves are not each other's mirror image
                if x1 <= road['firstM'] - PITCH / 2 or x0 >= road['lastM'] + PITCH / 2:
                    band, offset, v = 'deck', 0., (0., H)                # no lights under a spoke's foot: the road ends in deck plates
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
    """Closes the shell at one end (end = +1 open, -1 hub): outer band, chamfer, end face and the step to the hull."""
    x, inner = end * HALF, end * (HALF - RING)
    turns = round(math.tau * OUTER / 16)

    def poly(corner, at):
        return lambda i: (polygon(corner * FLAT, i), at)

    def flat(sign):
        return lambda a: AXIS * sign

    def ring(lower, upper, band, v, normal, scale=1):
        b.ring(lower, upper, COLS, band, v, normal, round(turns / scale), PHASE)
    ring(poly(GLASS - .1, inner), poly(OUTER, inner), 'truss', (0, 1.1), flat(-end))
    ring(poly(OUTER, inner), poly(OUTER, end * (HALF - 1.6)), 'plate', (0, 2.), radial)
    ring(poly(OUTER, end * (HALF - 1.6)), poly(OUTER, end * (HALF - .5)), 'accent', (0, 1), radial)
    ring(poly(OUTER, end * (HALF - .5)), poly(OUTER - .5, x), 'truss', (0, .7), lambda a: radial(a) + AXIS * end)
    ring(lambda i: (polygon(FLOOR, i), x), poly(FLOOR + 1.4, x), 'tread', (0, 1.3), flat(end))
    ring(poly(FLOOR + 1.4, x), poly(OUTER - .5, x), 'plate', (2, 4), flat(end))


def open_ring(start):
    b = Builder('Structure')
    end_band(b, 1)
    turns = round(math.tau * FLOOR / 16)

    def bottom(x):
        return lambda i: (polygon(FLOOR, i), x)

    def top(x):
        return lambda i: (polygon(LIP_TOP, i, D['lipFacets']), x)

    def between(x, t):
        return lambda i: (bottom(x)(i)[0] * (1 - t) + top(x)(i)[0] * t, x)

    def inward(a):
        return -radial(a)
    # Floor of the ring: tread plate, then hazard stripes three times their drawn size up to the lip.
    b.ring(bottom(start), bottom(start + 1.5), COLS, 'tread', (0, 1.5), inward, turns, PHASE)
    b.ring(bottom(start + 1.5), bottom(start + 3), COLS, 'tread', (.5, 2), inward, turns, PHASE)
    b.ring(bottom(start + 3), bottom(LIP_X), COLS, 'hazard', (0, 1), inward, round(turns / 3), PHASE)
    # Lip: accent on the face towards the drum, hazard stripes on the face towards space.
    b.ring(bottom(LIP_X), between(LIP_X, 2 / 3), COLS, 'plate', (0, 2), lambda a: -AXIS, turns, PHASE)
    b.ring(between(LIP_X, 2 / 3), top(LIP_X), COLS, 'accent', (0, 1), lambda a: -AXIS, turns, PHASE)
    b.ring(top(LIP_X), top(HALF), COLS, 'truss', (0, 2), inward, turns, PHASE)
    b.ring(bottom(HALF), top(HALF), COLS, 'hazard', (0, 1), lambda a: AXIS, round(turns / 3), PHASE)
    return b


# ---- hub end ----

def spoke(b, angle):
    r_axis, t_axis = radial(angle), radial(angle + math.pi / 2)
    axes = (r_axis, t_axis, AXIS)
    base = AXIS * SPOKE_X

    def at(r, t, x):
        return base + r_axis * r + t_axis * t + AXIS * x
    chord, reach = .5, SPOKE_HALF - .55
    # Solid roots at the hub and at the floor. The hub root starts inside the hub's drum, the foot ends on the floor.
    b.box(at(HUB + .5, 0, 0), axes, (1.5, SPOKE_HALF, SPOKE_HALF), 'plate', skip={(0, -1)})
    b.box(at(FLOOR - 1.25, 0, 0), axes, (1.25, SPOKE_HALF, SPOKE_HALF), 'plate', skip={(0, 1)})
    b.box(at(FLOOR - 2.75, 0, 0), axes, (.25, SPOKE_HALF - .35, SPOKE_HALF - .35), 'accent', skip={(0, 1)})
    r0, r1, bays = HUB + 2, FLOOR - 3, 20
    corners = [(-reach, -reach), (reach, -reach), (reach, reach), (-reach, reach)]
    for t, x in corners:
        b.tube(at(r0, t, x), at(r1, t, x), chord, 8, 'truss')
    levels = [r0 + (r1 - r0) * i / bays for i in range(bays + 1)]
    for i, r in enumerate(levels):
        if 0 < i < bays:
            for t, x in corners:
                b.box(at(r, t, x), axes, (.7, .55, .55), 'tread')
        for f in range(4):
            p, q = corners[f], corners[(f + 1) % 4]
            if 0 < i < bays:
                b.tube(at(r, *p), at(r, *q), .24, 6, 'truss', f * 3)
            if i < bays:
                if (i + f) % 2:
                    p, q = q, p
                b.tube(at(r, *p), at(levels[i + 1], *q), .21, 6, 'truss', f * 5)
        if i % 4 == 2:                                                  # painted collars on the lift shaft
            b.tube(at(r - .6, 0, 0), at(r + .6, 0, 0), 2.0, 12, 'accent', width=1)
            side = r_axis.orthogonal().normalized()                     # the same frame as tube()
            other = r_axis.cross(side)
            for end in (-.6, .6):
                for s in range(12):
                    ring = [(math.cos(math.tau * k / 12), math.sin(math.tau * k / 12)) for k in (s, s + 1)]
                    b.face([at(r + end, 0, 0) + (side * c + other * d) * q
                            for q in (1.6, 2.0) for c, d in (ring if q == 1.6 else ring[::-1])],
                           'truss', [(0, 0), (1, 0), (1, .4), (0, .4)], r_axis * end)
    b.tube(at(r0, 0, 0), at(r1, 0, 0), 1.7, 12, 'plate', width=1)


def hub(b):
    count = 96

    def circle(r, x):
        return lambda i: (r, x)
    turns = round(math.tau * HUB / 16)

    def ring(p, q, band, v, normal, repeats=turns):
        b.ring(circle(*p), circle(*q), count, band, v, normal, repeats)
    # Side: two flanges and a waist with two rows of windows.
    waist = HUB - .5
    for s, x in ((1, SLAB0), (-1, SLAB1)):
        ring((HUB - .15, x), (HUB, x + s * .15), 'truss', (0, .2), lambda a, s=s: radial(a) - AXIS * s)
        ring((HUB, x + s * .15), (HUB, x + s * 1.15), 'accent', (0, 1), radial)
        ring((HUB, x + s * 1.15), (waist, x + s * 1.15), 'truss', (0, .5), lambda a, s=s: AXIS * s)
        ring((waist, x + s * 1.15), (waist, x + s * 3.15), 'ports', (0, 2), radial)
    ring((waist, SLAB0 + 3.15), (waist, SPOKE_X), 'plate', (0, 2.85), radial)
    ring((waist, SPOKE_X), (waist, SLAB1 - 3.15), 'plate', (2.85, 0), radial)
    for s, x in ((-1, SLAB0), (1, SLAB1)):                              # s: outward direction of the face
        face, sunk = AXIS * s, x - s * .25

        def flat(a, face=face):
            return face
        # Mounting pad: flat and flush, the quadrant decal mirrored about the axis.
        for i in range(count):
            for r0, r1 in ((0, 2), (2, 4)):
                a = [math.tau * k / count for k in (i, i + 1)]
                corners = [(r0, a[0]), (r0, a[1]), (r1, a[1]), (r1, a[0])]
                b.face([polar(r, t, x) for r, t in corners], 'decal',
                       [(min(abs(r * math.cos(t)), 3.99), abs(r * math.sin(t))) for r, t in corners], face)
        ring((4, x), (5, x), 'hazard', (0, 1), flat, 2)
        ring((5, x), (5, sunk), 'truss', (0, .3), radial, 2)
        for r0, r1, band, v, repeats in ((5, 7, 'tread', (0, 2), 2), (7, 9, 'tread', (0, 2), 3), (9, 13, 'plate', (0, 4), 4),
                                         (13, 14, 'accent', (0, 1), 5), (14, 18, 'plate', (0, 4), 6),
                                         (18, 22, 'plate', (4, 0), 8)):
            ring((r0, sunk), (r1, sunk), band, v, flat, repeats)
        ring((22, sunk), (22, x), 'truss', (0, .3), lambda a: -radial(a), 8)
        ring((22, x), (23, x), 'hazard', (0, 1), flat, 9)
        ring((23, x), (HUB - .15, x), 'tread', (0, 1.85), flat, 9)
        for k in range(12):                                             # radial beams, flush with the plane
            a = math.radians(15 + 30 * k) + SPOKES[0]
            b.box(radial(a) * 13.5 + AXIS * (x - s * .125), (radial(a), radial(a + math.pi / 2), AXIS), (8.5, .3, .125),
                  'truss', skip={(2, -s)})
        for k in range(6):                                              # hatches, vents and equipment covers
            a, tile = SPOKES[0] + math.radians(60 * k), 1 + k % 3
            r_axis, t_axis = radial(a), radial(a + math.pi / 2)
            middle, half = r_axis * 17.6, 1.9
            top = middle + AXIS * (x - s * .05)
            corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
            b.face([top + r_axis * p * half - t_axis * q * half * s for p, q in corners], 'decal',
                   [(tile * 4 + 2 + q * 1.97, 2 - p * 1.99) for p, q in corners], face)
            b.box(middle + AXIS * (x - s * .15), (r_axis, t_axis, AXIS), (half, half, .1), 'truss', skip={(2, -1), (2, 1)})


def spoke_end():
    b = Builder('Structure')
    end_band(b, -1)
    for angle in SPOKES:
        spoke(b, angle)
    hub(b)
    return b


# ---- counterweights: columns across the drum, tubes along the wall ----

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


def octagon(half, chamfer):
    k = half - chamfer
    return [(half, -k), (half, k), (k, half), (-k, half), (-half, k), (-half, -k), (-k, -half), (k, -half)]


def column(b, rod):
    a, crossing = math.radians(rod['angleDeg']), rod['minM'] < 0
    outer, reach = FLOOR - FOOT_HIGH, rod['sizeM'][1] / 2 + .5
    inner = -outer if crossing else rod['minM'] - round(reach, 1)
    r_axis, t_axis = radial(a), radial(a + math.pi / 2)

    def point(s, t, x):
        return r_axis * s + t_axis * t + AXIS * (rod['x'] + x)
    holes = windows(inner if crossing else inner + .5, outer)
    for across, out in ((t_axis, AXIS), (t_axis, -AXIS), (AXIS, t_axis), (AXIS, -t_axis)):
        base = AXIS * rod['x']
        slotted(b, lambda s, t, d: base + r_axis * s + across * t + out * (COLUMN - d), (r_axis, across, out),
                inner, outer, COLUMN - CHAMFER, 2.0, COLUMN - WALL, WALL,
                # None where the neck stands against the column.
                [h for h in holes if across is AXIS or not crossing or h[0] > NECK or h[1] < -NECK], 1)
    corners = octagon(COLUMN, CHAMFER)
    for i in (1, 3, 5, 7):                                              # the chamfers: dark tracks for the lamps, a tick every 10 m
        p, q = corners[i], corners[(i + 1) % 8]
        normal = (t_axis * (p[0] + q[0]) + AXIS * (p[1] + q[1])).normalized()
        wide = math.dist(p, q)
        b.face([point(inner, *p), point(outer, *p), point(outer, *q), point(inner, *q)], 'truss',
               [(inner + HALF, 0), (outer + HALF, 0), (outer + HALF, wide), (inner + HALF, wide)], normal)
        side = r_axis.cross(normal)
        middle = [(p[j] + q[j]) / 2 for j in (0, 1)]
        for mark in range(math.ceil(rod['minM'] / 10), int(rod['maxM'] / 10) + 1):
            tall = .3 if mark % 5 == 0 else .12
            b.box(point(mark * 10., *middle), (r_axis, side, normal), (tall, wide / 2, .03), 'accent', skip={(2, -1)})
    b.tube(point(inner, 0, 0), point(outer, 0, 0), .4, 10, 'truss')     # the rod
    if not crossing:
        ring = [point(inner, *c) for c in corners]
        for j in range(1, 7):
            b.face([ring[0], ring[j], ring[j + 1]], 'plate',
                   [(corners[k][0] + COLUMN, min((corners[k][1] + COLUMN) / 2, 4)) for k in (0, j, j + 1)], -r_axis)
        square = [point(inner + .5, s * (COLUMN - WALL), t * (COLUMN - WALL)) for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        b.face(square, 'plate', [(0, 0), (4, 0), (4, 4), (0, 4)], r_axis)
    for end in ((1, -1) if crossing else (1,)):
        foot(b, lambda s, t, x, e=end: r_axis * (e * s) + t_axis * (e * t) + AXIS * (rod['x'] + x), 0.)
        square = [r_axis * end * outer + t_axis * s + AXIS * (rod['x'] + t)
                  for s, t in ((c * (COLUMN - WALL), d * (COLUMN - WALL)) for c, d in ((-1, -1), (1, -1), (1, 1), (-1, 1)))]
        b.face(square, 'plate', [(0, 0), (4, 0), (4, 4), (0, 4)], r_axis * -end)


def foot(b, point, down, closed=False):
    """Fairs a column into the wall: from the column's section to twice its width, the corners' bevels growing along. down: moves it
    along the radius, for the collision mesh, which has its own centre."""
    top, base = octagon(COLUMN, CHAMFER), octagon(FOOT, 3.)
    r0, r1 = FLOOR - FOOT_HIGH - down, FLOOR - down
    if closed:
        base = octagon(FOOT, 3.)
    for i in range(8):
        j = (i + 1) % 8
        corners = [point(r0, *top[i]), point(r0, *top[j]), point(r1 + (0 if closed else .3), *base[j]), point(r1 + (0 if closed else .3), *base[i])]
        normal = (corners[1] - corners[0]).cross(corners[3] - corners[0]).normalized()
        middle = sum(corners, Vector()) / 4 - point(r0, 0, 0)
        if normal.dot(middle - (point(r1, 0, 0) - point(r0, 0, 0)) / 2) < 0:
            normal = -normal
        w0, w1 = math.dist(top[i], top[j]) / 2, math.dist(base[i], base[j]) / 2
        # Two bands: painted plate, then hazard stripes at the floor.
        t = .86
        low = [corners[0].lerp(corners[3], t), corners[1].lerp(corners[2], t)]
        w = w0 + (w1 - w0) * t
        b.face([corners[0], corners[1], low[1], low[0]], 'plate', [(8 - w0, 0), (8 + w0, 0), (8 + w, 4), (8 - w, 4)], normal)
        b.face([low[0], low[1], corners[2], corners[3]], 'hazard', [(8 - w, 0), (8 + w, 0), (8 + w1, 1), (8 - w1, 1)], normal)
    if closed:
        for ring, r, sign in ((top, r0, -1), (base, r1, 1)):
            out = (point(1, 0, 0) - point(0, 0, 0)) * sign
            for j in range(1, 7):
                b.face([point(r, *ring[k]) for k in (0, j, j + 1)], 'plate', [(0, 0), (4, 0), (4, 4)], out)


def neck(b):
    """The drum that carries the crossing columns and the inner port: what shows of it beside and between them."""
    low, high = SLAB1, D['portInnerMountX']
    crossing = sorted((r for r in ACROSS if r['minM'] < 0), key=lambda r: r['x'])
    spans, x = [], low
    for rod in crossing:
        spans += [(x, rod['x'] - COLUMN, None), (rod['x'] - COLUMN, rod['x'] + COLUMN, math.radians(rod['angleDeg']))]
        x = rod['x'] + COLUMN
    spans.append((x, high, None))
    count = 48
    for x0, x1, a in spans:
        for i in range(count):
            t = [math.tau * k / count for k in (i, i + 1)]
            if a is None:
                b.face([polar(NECK, t[0], x0), polar(NECK, t[1], x0), polar(NECK, t[1], x1), polar(NECK, t[0], x1)], 'accent',
                       [(16 * t[0] / math.tau, 0), (16 * t[1] / math.tau, 0), (16 * t[1] / math.tau, min(x1 - x0, 1)), (16 * t[0] / math.tau, min(x1 - x0, 1))],
                       [radial(t[0]), radial(t[1]), radial(t[1]), radial(t[0])])
    for i in range(count):
        t = [math.tau * k / count for k in (i, i + 1)]
        for r0, r1, band in ((0, 2, 'decal'), (2, 4, 'decal'), (4, NECK, 'hazard')):
            corners = [(r0, t[0]), (r0, t[1]), (r1, t[1]), (r1, t[0])]
            metres = ([(min(abs(r * math.cos(k)), 3.99), abs(r * math.sin(k))) for r, k in corners] if band == 'decal'
                      else [(32 * k / math.tau, r - r0) for r, k in corners])
            b.face([polar(r, k, high) for r, k in corners], band, metres, AXIS)
            if r0 >= 4:                                                 # the undersides that stand out past the columns
                for x0, x1, a in spans:
                    if a is None:
                        for x, sign in ((x0, -1), (x1, 1)):
                            if x not in (low, high):
                                b.face([polar(r, k, x) for r, k in corners], 'truss', [(16 * k / math.tau, r - r0) for r, k in corners], AXIS * sign)


def cover(b, rod):
    """A tube along the wall: ramps and a roof with windows over the channel in which the weight runs."""
    a, r_axis, t_axis = math.radians(rod['angleDeg']), radial(math.radians(rod['angleDeg'])), radial(math.radians(rod['angleDeg']) + math.pi / 2)
    x0, x1, half, high, out = COVER['minX'], COVER['maxX'], COVER['roofHalfWidthM'], COVER['roofHeightM'], COVER['footHalfWidthM']
    roof, sunk = FLOOR - high, .04                                      # the skin lies this much under the colliders' face, for the lamps

    def point(x, t, r):
        return r_axis * r + t_axis * t + AXIS * x
    # Clear of the columns' feet at both ends.
    free = [r['x'] for r in ACROSS]
    lo = max([x + FOOT for x in free if x < 0], default=x0) + 1
    hi = min([x - FOOT for x in free if x > 0], default=x1) - 1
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
    for rod in ACROSS:
        column(b, rod)
    neck(b)
    for rod in TRIMS:
        cover(b, rod)
    return b




def weight(size):
    """A steel block between two striped collars, centred on its middle; the game draws it at its place on the rod."""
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


def lamps_across():
    """Four bars on the column's chamfers and a glowing belt round the weight."""
    b, size = Builder('Lamp'), ACROSS[0]['sizeM'][0] / 2
    corners = octagon(COLUMN, CHAMFER)
    for i in (1, 3, 5, 7):
        p, q = corners[i], corners[(i + 1) % 8]
        normal = (ROUND_AXIS * (p[0] + q[0]) + AXIS * (p[1] + q[1])).normalized()
        middle = ROUND_AXIS * (p[0] + q[0]) / 2 + AXIS * (p[1] + q[1]) / 2
        b.box(middle + normal * .04, (OUTWARDS, OUTWARDS.cross(normal), normal), (1.6, .6, .06), 'lamp', skip={(2, -1)})
    b.box(Vector(), (OUTWARDS, ROUND_AXIS, AXIS), (.25, size - .05, size - .05), 'lamp', skip={(0, -1), (0, 1)})
    return b


def lamps_along():
    b, rod = Builder('Lamp'), TRIMS[0]
    top = FLOOR - COVER['roofHeightM'] + .04 - rod['radiusM']
    for sign in (-1, 1):
        b.box(OUTWARDS * (top - .03) + ROUND_AXIS * sign * 2.95, (AXIS, ROUND_AXIS, OUTWARDS), (1.6, .3, .01), 'lamp', skip={(2, 1)})
    _, deep, wide = rod['sizeM']
    b.box(Vector(), (AXIS, ROUND_AXIS, OUTWARDS), (.25, wide / 2 - .05, deep / 2 - .05), 'lamp', skip={(0, -1), (0, 1)})
    return b


def foot_hull():
    b = Builder('Structure')
    foot(b, lambda r, t, x: OUTWARDS * r + ROUND_AXIS * t + AXIS * x, FLOOR - FOOT_HIGH / 2, closed=True)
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
    ring = Builder('Structure')
    lathe(ring, [(LIP_X, corner, (-1, 0)), (LIP_X, LIP_TOP / FLAT, (0, -1)), (HALF, LIP_TOP / FLAT, (1, 0)),
                 (HALF, OUTER, (0, 1)), (HALF - RING, OUTER, (-1, 0)), (HALF - RING, corner, (0, -1))], FACETS, phase)
    end = Builder('Structure')
    lathe(end, [(SLAB0, 0, (-1, 0)), (SLAB0, HUB, (0, 1)), (SLAB1, HUB, (1, 0)), (SLAB1, 0, (1, 0))], 48, 0, closed=False)
    for angle in SPOKES:
        end.box(radial(angle) * (HUB + FLOOR) / 2 + AXIS * SPOKE_X, (radial(angle), radial(angle + math.pi / 2), AXIS),
                ((FLOOR - HUB) / 2, SPOKE_HALF, SPOKE_HALF), 'plate', skip={(0, -1), (0, 1)})
    tube = Builder('Structure')
    for rod in ACROSS:
        a = math.radians(rod['angleDeg'])
        inner = -FLOOR if rod['minM'] < 0 else rod['minM'] - 3
        tube.box(radial(a) * (inner + FLOOR) / 2 + AXIS * rod['x'], (radial(a), radial(a + math.pi / 2), AXIS), ((FLOOR - inner) / 2, COLUMN, COLUMN), 'plate')
    for rod in TRIMS:
        a = math.radians(rod['angleDeg'])
        tube.box(radial(a) * (FLOOR - .5) + AXIS * (COVER['minX'] + COVER['maxX']) / 2, (radial(a), radial(a + math.pi / 2), AXIS),
                 (.5, COVER['roofHalfWidthM'], (COVER['maxX'] - COVER['minX']) / 2), 'plate')
    return {'Home2_Shell_VM': shell, 'Home2_SpokeEnd_VM': end, 'Home2_OpenRing_VM': ring, 'Home2_Tubes_VM': tube,
            '_ColMesh_Home2_Foot': foot_hull()}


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


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    start = HALF - 8                                                    # where the ring's own floor begins
    ground, farmland = floor(start)
    models = [('Home2_Shell', hull(), 'Hull'), ('Home2_Floor', ground, 'Floor'), ('Home2_Farm', farmland, 'Farm'),
              ('Home2_RoadLightLit', road_light(), sheets.LIGHT_SHEET), ('Home2_TubeLightLit', tube_light(), 'TubeLight'),
              ('Home2_SpokeEnd', spoke_end(), 'Structure'), ('Home2_OpenRing', open_ring(start), 'Structure'),
              ('Home2_Tubes', tubes(), 'Structure'), ('Home2_WeightEnd', weight(ACROSS[0]['sizeM']), 'Structure'),
              ('Home2_WeightWall', weight(TRIMS[0]['sizeM']), 'Structure'), ('Home2_LampEnd', lamps_across(), 'Lamp'),
              ('Home2_LampWall', lamps_along(), 'Lamp')]
    materials = {sheet: material(sheet) for sheet in (*sheets.SHEETS, *sheets.FLAT_SHEETS, sheets.LIGHT_SHEET)}
    objects = []
    for name, builder, sheet in models:
        collection = bpy.data.collections.new(name)
        scene.collection.children.link(collection)
        obj = builder.object(name, collection, materials[sheet])
        objects.append(obj)
        obj.hide_render = name.endswith('Lit')                           # nothing places these yet
        for i, rod in enumerate(r for r in SYSTEM['rods'] if name in (f'Home2_{k}{"Wall" if r["along"] == "axis" else "End"}' for k in ('Weight', 'Lamp'))):
            # Pictures show every weight at rest; the exported mesh stays round its own centre.
            a, along = math.radians(rod['angleDeg']), rod['along'] == 'axis'
            shown = bpy.data.objects.new(f'{name}.{rod["id"]}', obj.data)
            shown.matrix_world = Matrix.Translation(polar(rod['radiusM'] if along else rod['restM'], a, rod['restM'] if along else rod['x'])) @ Matrix.Rotation(a, 4, 'Z')
            collection.objects.link(shown)
            obj.hide_render = True
    vm = bpy.data.collections.new('Picking')
    scene.collection.children.link(vm)
    objects += [builder.object(name, vm, None) for name, builder in picking().items()]
    for obj in vm.objects:
        obj.hide_render = True
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    # The game leaves meshes named _Col... out of an atlas it draws from; they have to come in a HostOnly one.
    glb, hulls = Glb(), Glb()
    for obj in objects:
        vertices, indices = evaluated_geometry(obj, graph, True)
        (hulls if obj.name.startswith('_Col') else glb).mesh(obj.name, vertices, indices)
        print('MESH', obj.name, len(indices) // 3, 'triangles', len(vertices), 'vertices')
    for target, file in ((MOD / 'assets' / 'Meshes' / 'Home2.glb', glb), (MOD / 'assets' / 'Meshes' / 'Home2_Collision.glb', hulls)):
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(file.bytes())
        print('EXPORT', target.name, target.stat().st_size // 1024, 'KB')
    vm.hide_viewport = True
    bpy.context.preferences.filepaths.save_version = 0
    blend = MOD / 'art' / 'home2.blend'
    blend.unlink(missing_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(blend), compress=True, relative_remap=True)


if __name__ == '__main__':
    main()
