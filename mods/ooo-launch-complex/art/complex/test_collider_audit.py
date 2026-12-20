"""Geometry checks for the exported collider audit (run with Blender's Python)."""
import itertools
import math
import unittest

from audit_colliders import Collider, contained, penetration, surface_overlap
from export import prune_contained_boxes


def box(index, lo, hi, building='road'):
    corners = list(itertools.product(*zip(lo, hi)))
    planes = []
    for k in range(3):
        axis = [0.0] * 3
        axis[k] = 1.0
        planes.append(axis + [hi[k]])
        planes.append([-v for v in axis] + [-lo[k]])
    # Exported hull faces can have multiple triangular planes with the same normal.
    return Collider('test', index, dict(building=building, moves=None, type='box', corners=corners, planes=planes * 2))


class OverlapTest(unittest.TestCase):
    def test_coplanar_overlap_measured_once(self):
        a = box(0, (0, 0, 0), (2, 1, 1))
        b = box(1, (1, 0, 0), (3, 1, 1))
        self.assertAlmostEqual(surface_overlap(a, b), 1)
        self.assertAlmostEqual(penetration(a, b), 1)

    def test_shared_edge_is_not_overlap(self):
        a = box(0, (0, 0, 0), (2, 1, 1))
        b = box(1, (2, 0, 0), (3, 1, 1))
        self.assertEqual(surface_overlap(a, b), 0)
        self.assertEqual(penetration(a, b), 0)

    def test_overhang_does_not_overlap_top(self):
        a = box(0, (0, 0, 0), (2, 1, 1))
        b = box(1, (1, 0, .8), (3, 1, 1.8))
        self.assertEqual(surface_overlap(a, b), 0)
        self.assertAlmostEqual(penetration(a, b), .2)

    def test_export_prunes_only_enclosed_boxes(self):
        def solid(center, size, yaw=0, building='road'):
            c, sn = math.cos(yaw), math.sin(yaw)
            return dict(type='box', centre=center, size=size, axes=[(c, sn, 0), (-sn, c, 0), (0, 0, 1)],
                        building=building, moves=None)
        outer = solid((0, 0, 0), (2, 2, 2))
        enclosed = solid((.2, .2, 0), (.7, .7, 1), math.pi / 4)
        adjacent = solid((1.1, 0, 0), (1, 1, 1))
        other_group = solid((0, 0, 0), (1, 1, 1), building='other')
        duplicate = solid((0, 0, 0), (2, 2, 2))
        self.assertEqual(prune_contained_boxes([outer, enclosed, adjacent, other_group, duplicate]),
                         [outer, adjacent, other_group])

    def test_containment_respects_activation_group(self):
        a = box(0, (0, 0, 0), (2, 2, 2))
        b = box(1, (.1, .1, .1), (1, 1, 1))
        c = box(2, (.1, .1, .1), (1, 1, 1), 'other')
        self.assertTrue(contained(b, a))
        self.assertFalse(contained(a, b))
        self.assertFalse(contained(c, a))


if __name__ == '__main__':
    unittest.main()
