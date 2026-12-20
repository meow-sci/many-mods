"""Run with Python from art/complex: python -m unittest test_pavement."""
import unittest

import pavement as pav


def rect(x, y, w, h):
    return [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]


class ColliderSink:
    def __init__(self):
        self.hulls = []

    def collider_hull(self, points):
        self.hulls.append(points)


class PavementTests(unittest.TestCase):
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
