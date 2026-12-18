"""The gateway's sloped foil lettering, enameled steel silhouettes and backlit destination."""
import math

import materials
from shed_sign import LETTERS


# Clockwise steel silhouettes. The A has a stencil bridge into its counter.
TITLE = {
    'J': [(0, 4.5), (3, 4.5), (3, 3.2), (3.5, 2.7), (5.65, 2.7), (6.15, 3.2), (6.15, 7.3),
          (2.1, 7.3), (2.1, 10), (9.2, 10), (9.2, 1.9), (7.3, 0), (1.9, 0), (0, 1.9)],
    'A': [(0, 0), (2.84, 10), (7.88, 10), (10.72, 0), (7.6, 0), (7.1, 1.8), (4.12, 1.8),
          (4.78, 4.3), (6.45, 4.3), (5.68, 7.32), (5.04, 7.32), (3.12, 0)],
    'Z': [(0, 0), (0, 2.4), (4.8, 7.4), (0, 7.4), (0, 10), (9.2, 10), (9.2, 7.6), (4.4, 2.6), (9.2, 2.6), (9.2, 0)],
    'Y': [(0, 10), (3.4, 10), (5.2, 6.3), (7, 10), (10.4, 10), (6.8, 3.6), (6.8, 0), (3.6, 0), (3.6, 3.6)],
}


def wrap(s, point, outline, index):
    """One piece of foil over a shallow bevel, with the returns unrolled separately."""
    from mcdeans_sign import inset
    uv = s.bm.loops.layers.uv.verify()
    u0, v0, u1, v1 = materials.CORE_FOIL_UV
    # A different cut of the stock sheet for each letter, including the two Zs.
    c, t = ((0, 1), (0, -1), (1, 0), (-1, 0), (0, 1))[index]
    xs, zs = zip(*outline)
    cx, cz = (min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2
    # An unrolled diagonal (especially on the A) can exceed the cap height.
    lengths = [math.dist(outline[i-1], p) for i, p in enumerate(outline)]
    span = max(max(xs) - min(xs), max(zs) - min(zs), max(lengths))
    scale = .98 * min(u1 - u0, v1 - v0) / span
    u = u0 + (u1 - u0) * (.46 + .02 * index)
    v = (v0 + v1) / 2

    def face(verts, coords):
        for loop, (x, z) in zip(s.face(verts).loops, coords):
            loop[uv].uv = (u + scale * (c * x - t * z), v + scale * (t * x + c * z))

    # The bevel shares its UV seam with the return, keeping the front continuous.
    inner = inset(outline, -.018)
    rear = [s.vert(point(x, z, .44)) for x, z in outline]
    rim = [s.vert(point(x, z, .51)) for x, z in outline]
    front = [s.vert(point(x, z, .53)) for x, z in inner]
    edge = [(x - cx, z - cz) for x, z in outline]
    cap = [(x - cx, z - cz) for x, z in inner]
    face(rear, edge)
    face(front, cap)
    for i, length in enumerate(lengths):
        a = i - 1
        face([rim[a], rim[i], front[i], front[a]], [edge[a], edge[i], cap[i], cap[a]])
        d = length / 2
        h = (span - .07) * i / (len(outline) - 1) - span / 2
        face([rear[a], rear[i], rim[i], rim[a]], [(-d, h), (d, h), (d, h + .07), (-d, h + .07)])


# Extend the Simon's Shed lettering on its original 20-unit grid.
DESTINATION = LETTERS | {
    'R': [[(0, 0), (4, 0), (4, 7), (6.5, 7), (10.5, 0), (15, 0), (10.9, 7.2), (14, 10.3),
           (14, 16.5), (10.5, 20), (0, 20)],
          [(4, 11), (9, 11), (10, 12), (10, 15), (9, 16), (4, 16)]],
    'V': [[(0, 20), (5.4, 0), (10.6, 0), (16, 20), (11.8, 20), (8, 5.3), (4.2, 20)]],
    'P': [[(0, 0), (4, 0), (4, 7), (10.5, 7), (14, 10.5), (14, 16.5), (10.5, 20), (0, 20)],
          [(4, 11), (9, 11), (10, 12), (10, 15), (9, 16), (4, 16)]],
    'G': [[(0, 3.5), (3.5, 0), (10.5, 0), (14, 3.5), (14, 11), (7, 11), (7, 7.5), (10, 7.5),
           (10, 5.5), (8.5, 4), (5.5, 4), (4, 5.5), (4, 14.5), (5.5, 16), (8.5, 16), (10, 14.5),
           (10, 13.5), (14, 13.5), (14, 16.5), (10.5, 20), (3.5, 20), (0, 16.5)]],
    'U': [[(0, 3.5), (3.5, 0), (10.5, 0), (14, 3.5), (14, 20), (10, 20), (10, 5.5),
           (8.5, 4), (5.5, 4), (4, 5.5), (4, 20), (0, 20)]],
}


def subtitle(s, point):
    from mathutils import Vector
    from mathutils.geometry import tessellate_polygon
    body = 'ROVER PROVING GROUNDS'
    gap = 3.5
    widths = [max(x for x, z in DESTINATION[ch][0]) if ch != ' ' else 8 for ch in body]
    scale = 11 / (sum(widths) + gap * (len(body) - 1))
    left = -5.5
    for ch, width in zip(body, widths):
        x0 = left
        left += (width + gap) * scale
        if ch == ' ':
            continue
        paths = DESTINATION[ch]
        loops = [[[point(x0 + x * scale, 6.395 + z * scale, depth) for x, z in path]
                  for depth in (.35, .44)] for path in paths]
        if ch in 'OD':
            # As on Simon's Shed, corresponding corners form a continuous strip around the counter.
            s.rings(loops[0] + loops[1][::-1], close_v=True)
        else:
            # Triangulate in the lettering plane before the site transform.
            rows = [s.rings(pair, cap0=False, cap1=False) for pair in loops]
            caps = tessellate_polygon([[Vector(p) for p in path] for path in paths])
            for end in (0, 1):
                row = [v for pair in rows for v in pair[end]]
                for tri in caps:
                    s.face([row[j] for j in tri])


def build(s, foil, point):
    from mcdeans_sign import inset
    lights = []
    with s.cell('PaintedWhiteMetal'):
        for i, (ch, left) in enumerate(zip('JAZZY', (0, 10, 21.72, 31.92, 42.12))):
            path = [((left - 26.26 + x + .22 * (z - 5)) * .106, 7.33 + z * .125) for x, z in TITLE[ch]]
            s.rings([[point(x, z, depth) for x, z in inset(path, -offset)]
                     for offset, depth in ((0, .35), (0, .43), (.015, .45), (.057, .45))])
            # The last band before the caps carries a diffuser. Keep it clear of
            # the foil returns so it can be seen from below as the cart approaches.
            lights.extend(s.bm.faces[-2 - len(path):-2])
            wrap(foil, point, inset(path, -.074), i)
    s.cell_faces(lights, 'LampGlow', mode='box')
    with s.cell('LampGlow', mode='box'):
        subtitle(s, point)
