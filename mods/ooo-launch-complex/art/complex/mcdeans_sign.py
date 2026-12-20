"""Original channel letters, drawn in the same pixel frame as the yellow enamel on the atlas.

Each glyph has a closed outline, any counters, and a scatter of sockets. X increases to the right, Z
up from the baseline. The narrow folded edge projects past the lenses, like a real marquee.
"""
import math

from mathutils import Vector
from mathutils.geometry import tessellate_polygon

BASELINE = 1296
PITCH = .00108
GLYPHS = [
    # M
    (43, [[(0, 0), (0, 362), (8, 370), (96, 370), (155, 179), (214, 370),
           (302, 370), (310, 362), (310, 0), (230, 0), (230, 207), (177, 47),
           (133, 47), (80, 207), (80, 0)]],
     [(40, 42), (42, 202), (53, 326), (155, 111), (262, 326), (271, 60)]),
    # raised lowercase c
    (383, [[(198, 142), (194, 109), (179, 87), (149, 72), (102, 66), (61, 72),
            (28, 91), (7, 124), (0, 174), (0, 211), (8, 250), (31, 283), (63, 301),
            (108, 308), (153, 302), (181, 282), (195, 256), (198, 230), (133, 217),
            (126, 239), (110, 249), (91, 247), (79, 235), (74, 213), (74, 159),
            (79, 139), (93, 126), (112, 126), (127, 135), (134, 156)]],
     [(99, 97), (37, 197), (108, 277)]),
    # D
    (610, [[(0, 0), (0, 370), (115, 370), (166, 365), (209, 343), (235, 309),
            (249, 261), (252, 185), (249, 108), (235, 61), (209, 27), (166, 5), (115, 0)],
           [(91, 72), (122, 72), (147, 81), (159, 102), (164, 145), (164, 225),
            (159, 268), (147, 289), (122, 298), (91, 298)]],
     [(44, 37), (43, 209), (89, 333), (204, 233), (183, 57)]),
    # E
    (893, [[(0, 0), (0, 370), (215, 370), (215, 294), (91, 294), (91, 224),
            (193, 224), (193, 150), (91, 150), (91, 76), (219, 76), (219, 0)]],
     [(43, 36), (43, 175), (158, 187), (175, 332)]),
    # A
    (1137, [[(0, 0), (78, 365), (85, 370), (192, 370), (199, 365), (277, 0),
             (190, 0), (179, 68), (98, 68), (86, 0)],
            [(108, 137), (169, 137), (145, 290), (132, 290)]],
     [(51, 40), (82, 187), (131, 332), (141, 101), (228, 42)]),
    # N
    (1443, [[(0, 0), (0, 370), (86, 370), (187, 162), (187, 370), (267, 370),
             (267, 0), (184, 0), (80, 211), (80, 0)]],
     [(41, 46), (46, 325), (135, 184), (227, 311), (219, 49)]),
    # S
    (1744, [[(2, 102), (79, 117), (86, 91), (101, 74), (127, 68), (149, 72), (164, 85),
             (167, 105), (158, 121), (133, 137), (58, 170), (29, 192), (11, 221),
             (5, 252), (8, 286), (19, 319), (43, 346), (80, 366), (122, 374),
             (170, 371), (209, 354), (235, 322), (246, 282), (169, 267), (157, 293),
             (141, 301), (119, 303), (98, 295), (89, 280), (91, 262), (106, 248),
             (187, 211), (224, 186), (244, 158), (253, 117), (248, 70), (230, 37),
             (202, 14), (167, 0), (120, -4), (76, 2), (39, 21), (14, 55)]],
     [(49, 69), (141, 32), (205, 137), (108, 189), (53, 299), (186, 324)]),
]


def contours():
    for left, paths, lamps in GLYPHS:
        def place(point):
            x, z = point
            return left + x, BASELINE - z
        yield [[place(p) for p in path] for path in paths], [place(p) for p in lamps]


def inset(path, width):
    """Miter joins on the outer contour and the holes, wound oppositely."""
    out = []
    for i, p in enumerate(path):
        a = (Vector(p) - Vector(path[i-1])).normalized()
        b = (Vector(path[(i+1) % len(path)]) - Vector(p)).normalized()
        dx, dy = (a + b) * (width / (1 + a.dot(b)))
        out.append((p[0] - dy, p[1] + dx))
    return out


def marquee(s, mapped):
    def xyz(p, y):
        return (p[0] - 1024) * PITCH, y, 1.606 + (BASELINE - p[1]) * PITCH

    def face(points, normal):
        return [(1024 + p.x / PITCH, BASELINE - (p.z - 1.606) / PITCH) for p in points]

    for paths, lamps in contours():
        rear, front = [], []
        for path in paths:
            inner = inset(path, 5.5)
            rows = [[s.vert(xyz(p, y)) for p in line] for line, y in
                    ((path, -.004), (path, -.107), (inner, -.107), (inner, -.074))]
            for row, material in enumerate(('rim', 'rim', 'gold')):
                a, b = rows[row:row+2]
                with mapped(s, material):
                    for i in range(len(path)):
                        s.face([a[i-1], a[i], b[i], b[i-1]])
            rear.append(rows[0])
            front.append(rows[-1])
        for loops, mat in ((rear, 'rim'), (front, face)):
            verts = [v for loop in loops for v in loop]
            with mapped(s, mat):
                for indexes in tessellate_polygon([[Vector((v.co.x, v.co.z)) for v in loop] for loop in loops]):
                    s.face([verts[j] for j in indexes])

        # Recessed lamp caps. The sheet carries the metal sockets and their rust halos.
        with mapped(s, 'bulb'):
            for cx, cy in lamps:
                s.rings([[xyz((cx + r*math.cos(i*math.tau/7), cy + r*math.sin(i*math.tau/7)), y)
                          for i in range(7)] for r, y in ((12, -.073), (11, -.084), (6, -.091))])
