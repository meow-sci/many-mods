"""Build the home2 drum from assets/home2-dims.json: art/home2.blend and assets/Meshes/Home2.glb.

    blender --background --factory-startup --python-exit-code 1 --python tools/blender_drum.py

Blender +Z is the spin axis with the open end at +Z; the exporter turns (x, y, z) into the game's (z, x, y), so an angle
here is the contract's theta (from game +Y towards +Z). Every surface stays inside the four rectangles of the contract:
shell, spoke slab, hub, lip. The floor is exactly the colliders' facets (apothem = floorRadiusM). Relief on the outside,
on the hub's faces and round the windows is cut INTO the solid, never added on top, so nothing lacks a collider.

The game draws one material per mesh. The shell needs two (outside hull, inside floor), hence the extra Home2_Floor mesh.
"""
import json
import math
import random
import sys
from pathlib import Path

import bpy
from mathutils import Vector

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
            self.uvs.append(sheets.uv(self.sheet, band, *metres[i]))
        self.faces.append(tuple(range(start, start + len(kept))))

    def box(self, centre, axes, half, bands, skip=()):
        """axes: three unit vectors, half: half sizes. bands: one band, or per axis. UVs run along the longest side."""
        for i in range(3):
            j, k = (i + 1) % 3, (i + 2) % 3
            if half[j] < half[k]:
                j, k = k, j
            band = bands if isinstance(bands, str) else bands[i]
            high = sheets.rows(self.sheet)[band][2]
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


CROSSINGS = (-90, -40, 10, 60, 110)                 # cross roads on the land strips, 10 m wide, from this x


def floor(end):
    """The land and window strips from the hub end to x = end, one quad per half facet and 10 m."""
    b, rng = Builder('Floor'), random.Random(2)
    xs = sorted({*cells(-HALF, end), *(x + 5. for x in CROSSINGS)})
    block = {}
    for c in range(COLS):
        strip, k = strip_of(c)
        land, mirror = strip % 2 == 0, SECTOR - 1 - k
        edge, middle = min(k, mirror), min(abs(k - SECTOR // 2), abs(k - SECTOR // 2 + 1))
        a0, a1 = PHASE + c * STEP, PHASE + (c + 1) * STEP
        r0, r1 = polygon(FLOOR, c), polygon(FLOOR, c + 1)
        normal = -radial(PHASE + (c // 2 * 2 + (c % 2) * 2) * STEP)     # the facet's own flat normal
        for x0, x1 in zip(xs, xs[1:]):
            crossing = next((s for s in CROSSINGS if s <= x0 < s + 10), None)
            offset = rng.randrange(4) * 5.
            flip = rng.random() < .5
            v = (0., sheets.HALF_FACET)
            if not land:
                band = 'window'
            elif edge < 2 or middle == 0:
                # A road beside each window strip and one down the middle; walkways on their outer sides.
                band, offset, flip = 'road', 0., False
                centre_low = (k == 1 or k == SECTOR // 2 or mirror == 0)
                v = (0., v[1]) if centre_low else (v[1], 0.)
                if crossing is not None and middle == 0:
                    band, v = 'deck', (0., sheets.HALF_FACET)
            elif crossing is not None:
                half = x0 - crossing                                    # 0: approaching the centre line, 5: leaving it
                u = k * sheets.HALF_FACET
                w = (sheets.HALF_FACET, 0.) if half < 5 else (0., sheets.HALF_FACET)
                b.face([polar(r0, a0, x0), polar(r1, a1, x0), polar(r1, a1, x1), polar(r0, a0, x1)], 'road',
                       [(u, w[0]), (u + sheets.HALF_FACET, w[0]), (u + sheets.HALF_FACET, w[1]), (u, w[1])], normal)
                continue
            else:
                key = (strip, k // 5, sum(s + 10 <= x0 for s in CROSSINGS), int(x0 // 20))
                pick = block.setdefault(key, rng.random())
                band = 'green' if pick < .58 else 'tan' if pick < .88 else 'deck'
                if rng.random() < .06:
                    band = rng.choice(('green', 'tan', 'deck'))
                if rng.random() < .5:
                    v = (v[1], v[0])
            u = (x0 + 200 + offset, x1 + 200 + offset)
            u = (-u[0], -u[1]) if flip else u
            b.face([polar(r0, a0, x0), polar(r1, a1, x0), polar(r1, a1, x1), polar(r0, a0, x1)], band,
                   [(u[0], v[0]), (u[0], v[1]), (u[1], v[1]), (u[1], v[0])], normal)
    return b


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
            u = (x0 + 200 + rng.randrange(4) * 5., 0)
            u = (u[0], u[0] + x1 - x0)
            v = (0., 5.) if rng.random() < .5 else (5., 0.)
            b.face([at(r, 0) + AXIS * x0, at(r, 1) + AXIS * x0, at(r, 1) + AXIS * x1, at(r, 0) + AXIS * x1], band,
                   [(u[0], v[0]), (u[0], v[1]), (u[1], v[1]), (u[1], v[0])], n)
    turns = round(math.tau * OUTER / 20)
    for x in range(-120, 121, 20):                                      # hoops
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
    return {'Home2_Shell_VM': shell, 'Home2_SpokeEnd_VM': end, 'Home2_OpenRing_VM': ring}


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
    return m


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    start = HALF - 8                                                    # where the ring's own floor begins
    models = [('Home2_Shell', hull(), 'Hull'), ('Home2_Floor', floor(start), 'Floor'),
              ('Home2_SpokeEnd', spoke_end(), 'Structure'), ('Home2_OpenRing', open_ring(start), 'Structure')]
    materials = {sheet: material(sheet) for sheet in sheets.SHEETS}
    objects = []
    for name, builder, sheet in models:
        collection = bpy.data.collections.new(name)
        scene.collection.children.link(collection)
        objects.append(builder.object(name, collection, materials[sheet]))
    vm = bpy.data.collections.new('Picking')
    scene.collection.children.link(vm)
    objects += [builder.object(name, vm, None) for name, builder in picking().items()]
    for obj in vm.objects:
        obj.hide_render = True
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    glb = Glb()
    for obj in objects:
        vertices, indices = evaluated_geometry(obj, graph, True)
        glb.mesh(obj.name, vertices, indices)
        print('MESH', obj.name, len(indices) // 3, 'triangles', len(vertices), 'vertices')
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
