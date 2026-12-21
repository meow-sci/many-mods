"""Run with Python from art/complex: python -m unittest test_pavement."""
import unittest
from contextlib import contextmanager
import math

import dish_yard
import admin_structure as admin
import pavement as pav
from grounds_roads import KERB, W, RoadBorders, tangents
import layout as lay


def rect(x, y, w, h):
    return [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]


class ColliderSink:
    def __init__(self):
        self.hulls = []

    def collider_hull(self, points):
        self.hulls.append(points)


class ShapeSink:
    def prism_z(self, outline, bottom, top):
        pass

    def rings(self, rings):
        pass

    @contextmanager
    def piece(self, *args, **kwargs):
        yield self


class PavementTests(unittest.TestCase):
    def test_admin_deck_and_gallery_use_disjoint_convex_supports(self):
        class DeckSink(ColliderSink, ShapeSink):
            pass

        sink = DeckSink()
        admin.floors(sink)
        floors = [poly for poly, _ in admin.DECK]
        supports = [pav.convex([p[:2] for p in hull]) for hull in sink.hulls]
        self.assertLess(len(supports), len(floors))
        self.assertAlmostEqual(sum(map(pav.area, floors)), sum(map(pav.area, supports)), places=5)
        for i, support in enumerate(supports):
            for other in supports[:i]:
                self.assertAlmostEqual(sum(pav.area(piece) for piece in pav.subtract(support, other)), pav.area(support), places=5)
        for poly, kind in admin.DECK:
            if kind == 'gallery':
                self.assertAlmostEqual(pav.area(pav.convex(poly)), pav.area(poly), places=6)

        # The stair notch formerly ended just before the straight overlook, leaving
        # an isolated triangular sliver with three intersecting glass panes.
        sliver = admin.A.site(-4.15, -41.6)
        self.assertFalse(any(lay.inside_poly(sliver, poly) for poly in floors))

        # The main overlook is straight. Internal radial floor joins must not
        # emit a short perpendicular rail or additional glass collider there.
        front = admin.MZ['frontU']
        for a, b, _ in admin.exterior_edges():
            ua, va = admin.A.local(a)
            ub, vb = admin.A.local(b)
            if abs(ua - front) < 1e-5 and abs(va) < 33:
                self.assertAlmostEqual(ub, front, places=5)
            if abs(ub - front) < 1e-5 and abs(vb) < 33:
                self.assertAlmostEqual(ua, front, places=5)

    def test_hall_parking_open_edge_clears_road_kerb(self):
        row = next(row for row in lay.L['parking']['rows'] if row['id'] == 'crew')
        outline = lay.parking_outline(row)
        road = lay.paths()[-1][0]
        tans = tangents(road, False)
        edge = [pav.section(p, t, -W / 2 - KERB, -W / 2)[0] for p, t in zip(road, tans)]

        def distance_to_kerb(point):
            distances = []
            for a, b in zip(edge, edge[1:]):
                ab = lay.sub(b, a)
                fraction = max(0, min(1, lay.dot(lay.sub(point, a), ab) / lay.dot(ab, ab)))
                distances.append(math.dist(point, lay.lerp(a, b, fraction)))
            return min(distances)

        # The open edge is the depth end of the row; the chargers sit
        # behind the opposite edge. The grass strip follows the curved kerb.
        gaps = [distance_to_kerb(lay.lerp(outline[2], outline[3], i / 20)) for i in range(21)]
        self.assertGreaterEqual(min(gaps), .29)
        self.assertLessEqual(max(gaps), .45)
        self.assertGreater(min(distance_to_kerb(p) for p in outline[:2]), 3.0)
        padded = pav.offset_convex(outline, .28)
        for cell in pav.strip_cells(road, tans, -W / 2 - KERB, W / 2 + KERB):
            outside = sum(pav.area(piece) for piece in pav.subtract(padded, pav.convex(cell)))
            self.assertAlmostEqual(outside, pav.area(padded), places=6)

    def test_plaza_connects_to_dome_aprons(self):
        plaza = lay.L['plaza']
        # Old gaps near the north end of the admin apron and the science
        # apron midway and just below the inter-dome entrance.
        for point in ((-312, -54), (-310, -60), (-251, -130), (-251, -132), (-263, -106), (-272, -108)):
            self.assertTrue(lay.inside_poly(point, plaza), point)

    def test_dish_fence_clears_paving_and_has_four_openings(self):
        radius = dish_yard.FENCE_R
        gates = dish_yard.fence_openings()
        arcs = list(dish_yard.fence_arcs())
        self.assertEqual(len(gates), 4)
        self.assertEqual(len(arcs), 4)
        for start, end in gates:
            self.assertGreaterEqual(2 * radius * math.sin((end - start) / 2), 5.2 - 1e-6)
        outline = dish_yard.path_outline()
        for arc in arcs:
            for a, b in zip(arc, arc[1:]):
                q0, q1 = dish_yard.P(radius, a)[:2], dish_yard.P(radius, b)[:2]
                tangent = lay.norm(lay.sub(q1, q0))
                collider = pav.convex(pav.section(q0, tangent, -.1, .1) + pav.section(q1, tangent, -.1, .1))
                outside = sum(pav.area(piece) for piece in pav.subtract(collider, outline))
                self.assertAlmostEqual(outside, pav.area(collider), places=6)

    def test_offset_is_constant_on_straight_edges(self):
        outer = pav.offset_convex(rect(0, 0, 10, 6), .3)
        self.assertEqual(len(outer), 4)
        self.assertAlmostEqual(pav.area(outer), 10.6 * 6.6)
        for actual, expected in zip(pav.bounds(outer), (-.3, -.3, 10.3, 6.3)):
            self.assertAlmostEqual(actual, expected)

    def test_borders_respect_intersecting_asphalt_and_priority_apron(self):
        paving = pav.Pavement()
        sink = ShapeSink()
        # The concrete frontage owns the whole end of the spur.
        paving.slab(sink, rect(2, 8, 6, 4), -.3, .01)
        roads = RoadBorders(paving)
        roads.strip(sink, [(0, 0), (10, 0)], [(1, 0), (1, 0)])
        roads.strip(sink, [(5, 0), (5, 10)], [(0, 1), (0, 1)])
        asphalt_count = len(paving.cells)
        roads.finish(sink)
        kerbs = [poly for poly, *_ in paving.cells[asphalt_count:]]
        self.assertTrue(any(lay.inside_poly((9, 3.15), poly) for poly in kerbs))
        self.assertTrue(any(lay.inside_poly((8.15, 6), poly) for poly in kerbs))
        self.assertFalse(any(lay.inside_poly((5, 3.15), poly) for poly in kerbs))
        self.assertFalse(any(lay.inside_poly((5, 9), poly) for poly in kerbs))
        self.assertTrue(any(lay.inside_poly((5, 9), cell[0]) and cell[2] == .01 for cell in paving.cells))
    def test_crossing_claims_have_the_union_area_and_disjoint_interiors(self):
        paving = pav.Pavement()
        paving.claim(rect(0, 0, 10, 4), -.3, 0)
        paving.claim(rect(4, -2, 4, 8), -.3, 0)
        cells = [poly for poly, *_ in paving.cells]
        self.assertAlmostEqual(sum(pav.area(poly) for poly in cells), 56)
        for i, poly in enumerate(cells):
            for other in cells[:i]:
                self.assertAlmostEqual(sum(pav.area(piece) for piece in pav.subtract(poly, other)), pav.area(poly))

    def test_reserved_area_is_not_emitted_as_a_second_collider(self):
        paving = pav.Pavement()
        paving.reserve(rect(0, 0, 6, 4))
        parts = paving.claim(rect(3, 0, 6, 4), -.3, 0)
        self.assertAlmostEqual(sum(pav.area(poly) for poly in parts), 12)
        sink = ColliderSink()
        paving.colliders(sink)
        self.assertEqual(len(sink.hulls), 1)
        self.assertEqual(min(x for x, y, z in sink.hulls[0]), 6)

    def test_collision_merges_flush_neighbors_without_bridging_a_gap_or_step(self):
        paving = pav.Pavement()
        paving.claim(rect(0, 0, 5, 3), -.3, 0)
        paving.claim(rect(0, 3, 5, 3), -.3, 0)
        paving.claim(rect(0, 6, 5, 3), -.3, .12)
        paving.claim(rect(5.1, 0, 5, 6), -.3, 0)
        sink = ColliderSink()
        paving.colliders(sink)
        self.assertEqual(len(sink.hulls), 3)
        self.assertTrue(any(max(y for x, y, z in hull) == 6 and min(y for x, y, z in hull) == 0
                            and max(x for x, y, z in hull) == 5 for hull in sink.hulls))

    def test_angled_gate_shares_exact_terminal_cross_section(self):
        incoming = (0.6, -0.8)
        outgoing = (0.0, -1.0)
        gate = (0.0, 0.0)
        a, b = pav.section(gate, incoming, -3, 3)
        path = pav.strip_cells([(-3, 4), gate], [incoming, incoming], -3, 3)
        approach = pav.convex(next(path))
        c, d = pav.section((0, -5), outgoing, -2.5, 2.5)
        extension = pav.convex([a, b, c, d])
        self.assertIn(a, approach)
        self.assertIn(b, approach)
        self.assertAlmostEqual(sum(pav.area(p) for p in pav.subtract(extension, approach)), pav.area(extension))


if __name__ == '__main__':
    unittest.main()
