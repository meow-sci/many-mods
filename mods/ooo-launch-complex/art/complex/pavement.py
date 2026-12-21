"""Offline partition of flat paved surfaces into non-overlapping convex cells.

Earlier claims own their footprint. Visible slabs and collision hulls share the
same outlines, so adjoining roads meet at a common edge rather than covering
one another with competing surfaces.
"""
import layout as lay

EPSILON = 1e-7


def convex(points):
    points = sorted(set(points))

    def turn(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    def chain(vertices):
        result = []
        for p in vertices:
            while len(result) >= 2 and turn(result[-2], result[-1], p) <= EPSILON:
                result.pop()
            result.append(p)
        return result

    return chain(points)[:-1] + chain(reversed(points))[:-1]


def offset_convex(points, distance):
    """Offset a convex outline by a constant distance, with beveled acute corners."""
    poly = convex(points)
    if len(poly) < 3:
        return []
    normals = [lay.norm((b[1] - a[1], a[0] - b[0])) for a, b in zip(poly, poly[1:] + poly[:1])]
    outer = []
    for i, point in enumerate(poly):
        a, b = normals[i - 1], normals[i]
        outer.extend((lay.add(point, lay.mul(a, distance)), lay.add(point, lay.mul(b, distance))))
        divisor = 1 + lay.dot(a, b)
        if divisor > EPSILON:
            miter = lay.mul(lay.add(a, b), distance / divisor)
            if lay.dot(miter, miter) <= (3 * distance) ** 2:
                outer.append(lay.add(point, miter))
    return convex(outer)


def bounds(poly):
    xs, ys = zip(*poly)
    return min(xs), min(ys), max(xs), max(ys)


def touches(a, b):
    return a[0] <= b[2] + EPSILON and b[0] <= a[2] + EPSILON and a[1] <= b[3] + EPSILON and b[1] <= a[3] + EPSILON


def area(poly):
    return abs(lay.poly_area(poly)) if len(poly) >= 3 else 0.0


def planes(poly):
    for a, b in zip(poly, poly[1:] + poly[:1]):
        normal = (b[1] - a[1], a[0] - b[0])
        yield normal, lay.dot(normal, a)


def subtract(poly, clip):
    """Convex pieces of poly outside the convex clip; no duplicate interiors."""
    if not touches(bounds(poly), bounds(clip)):
        return [poly]
    edges = list(planes(clip))
    intersection = poly
    for n, d in edges:
        if not intersection:
            return [poly]
        intersection = lay.clip_halfplane(intersection, n, d)
    if area(intersection) <= EPSILON:
        return [poly]
    outside = []
    remaining = poly
    for n, d in edges:
        part = convex(lay.clip_halfplane(remaining, lay.mul(n, -1), -d))
        if area(part) > EPSILON:
            outside.append(part)
        remaining = lay.clip_halfplane(remaining, n, d)
        if area(remaining) <= EPSILON:
            break
    return outside


class Pavement:
    def __init__(self):
        self.cells = []

    def claim(self, outline, bottom, top):
        poly = convex(outline)
        if area(poly) <= EPSILON:
            return []
        parts = [poly]
        outline_bounds = bounds(poly)
        for occupied, _, _, box in self.cells:
            if not touches(outline_bounds, box):
                continue
            parts = [part for p in parts for part in subtract(p, occupied)]
            if not parts:
                break
        self.cells.extend((part, bottom, top, bounds(part)) for part in parts)
        return parts

    def slab(self, shape, outline, bottom, top):
        for part in self.claim(outline, bottom, top):
            shape.prism_z(part, bottom, top)

    def strip(self, shape, points, tangents, left, right, bottom, top):
        """Keep untouched road runs as continuous ribbons; cut only cells that meet earlier paving."""
        sections = [section(p, t, left, right) for p, t in zip(points, tangents)]
        run = []

        def flush():
            if len(run) > 1:
                shape.rings([[(*a, bottom), (*b, bottom), (*b, top), (*a, top)] for a, b in run])
            run.clear()

        for a, b in zip(sections, sections[1:]):
            outline = convex([*a, *b])
            parts = self.claim(outline, bottom, top)
            if len(parts) == 1 and abs(area(outline) - area(parts[0])) <= EPSILON:
                if not run:
                    run.append(a)
                run.append(b)
            else:
                flush()
                for part in parts:
                    shape.prism_z(part, bottom, top)
        flush()

    def reserve(self, outline):
        """A neighboring module owns this footprint and its collision geometry."""
        self.claim(outline, None, None)

    def colliders(self, module):
        # Coalesce neighboring cells only when their union is itself convex and
        # has the exact combined area. Kerbs and road lanes then use fewer bodies.
        merged = []
        for poly, bottom, top, box in self.cells:
            if top is None:
                continue
            i = 0
            while i < len(merged):
                other, low, high, other_box = merged[i]
                if low == bottom and high == top and touches(box, other_box):
                    joined = convex(poly + other)
                    if (len(joined) <= 24 and max(box[2], other_box[2]) - min(box[0], other_box[0]) <= 40
                            and max(box[3], other_box[3]) - min(box[1], other_box[1]) <= 40
                            and abs(area(joined) - area(poly) - area(other)) <= EPSILON):
                        poly, box = joined, bounds(joined)
                        merged.pop(i)
                        i = 0
                        continue
                i += 1
            merged.append((poly, bottom, top, box))
        for poly, bottom, top, _ in merged:
            module.collider_hull([(x, y, z) for x, y in poly for z in (bottom, top)])


def section(p, tangent, left, right):
    """Road cross-section in the same lateral convention as grounds_roads.ribbon."""
    n = (tangent[1], -tangent[0])
    return [lay.add(p, lay.mul(n, distance)) for distance in (left, right)]


def strip_cells(points, tangents, left, right, closed=False):
    sections = [section(p, t, left, right) for p, t in zip(points, tangents)]
    if closed:
        sections.append(sections[0])
    for a, b in zip(sections, sections[1:]):
        yield [a[0], a[1], b[1], b[0]]
