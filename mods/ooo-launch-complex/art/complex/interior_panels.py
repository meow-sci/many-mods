"""Thin printed and lit surfaces mounted on solid interior furniture."""
import kit
from kit import layout as lay


def panel(s, cell, centre, half_u, half_v, **mapping):
    """A two-sided card at the exposed plane. Put the four corners on the usual atlas
    cell with s.cell(). Wind the two sides explicitly, as for the foliage cards.
    Separate loops keep opposite normals where the faces meet after welding."""
    if kit.KEEP not in s.bm.faces.layers.int:
        s.bm.faces.layers.int.new(kit.KEEP)
    pts = [lay.add(centre, lay.add(lay.mul(half_u, u), lay.mul(half_v, v)))
           for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    mapping.setdefault('axis', lay.cross(half_u, half_v))
    with s.cell(cell, **mapping):
        keep = s.bm.faces.layers.int[kit.KEEP]
        # Use the same diagonal on both sides. Even the flat screen of a tilted
        # console can be a few microns out of plane after conversion to float32.
        for corners in (pts, (pts[0], pts[3], pts[2], pts[1])):
            a, b, c, d = [s.vert(p) for p in corners]
            s.face((a, b, c))[keep] = 1
            s.face((a, c, d))[keep] = 1
