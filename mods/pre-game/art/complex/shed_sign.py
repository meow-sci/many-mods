"""Simon’s Shed. Raised porcelain-white letters on a bowed enamel sign beside the VAB's high bay.

The lettering is drawn on a 20-unit cap height. Counter vertices match their outer corners
in order, so a single strip fills each end of the O and D. The apostrophe has its own cut.
"""

LETTERS = {
    'S': [[(13, 14), (13, 17), (10, 20), (3, 20), (0, 17), (0, 11), (3, 8), (8, 8),
           (9, 7), (9, 5), (8, 4), (5, 4), (4, 5), (4, 6), (0, 6), (0, 3), (3, 0),
           (10, 0), (13, 3), (13, 9), (10, 12), (5, 12), (4, 13), (4, 15), (5, 16),
           (8, 16), (9, 15), (9, 14)]],
    'I': [[(0, 0), (4.5, 0), (4.5, 20), (0, 20)]],
    'M': [[(0, 0), (4, 0), (4, 11.5), (7.5, 3.5), (9.5, 3.5), (13, 11.5), (13, 0),
           (17, 0), (17, 20), (12.5, 20), (8.5, 10.5), (4.5, 20), (0, 20)]],
    'O': [[(3.5, 0), (10.5, 0), (14, 3.5), (14, 16.5), (10.5, 20), (3.5, 20), (0, 16.5), (0, 3.5)],
          [(5.5, 4), (8.5, 4), (10, 5.5), (10, 14.5), (8.5, 16), (5.5, 16), (4, 14.5), (4, 5.5)]],
    'N': [[(0, 0), (4, 0), (4, 11.5), (10, 0), (14, 0), (14, 20), (10, 20), (10, 8.5),
           (4, 20), (0, 20)]],
    '’': [[(0, 12.5), (2, 12.5), (4.5, 16), (4.5, 20), (0, 20), (0, 15.8), (1.5, 15.8)]],
    'H': [[(0, 0), (4, 0), (4, 8), (10, 8), (10, 0), (14, 0), (14, 20), (10, 20),
           (10, 12), (4, 12), (4, 20), (0, 20)]],
    'E': [[(0, 0), (12.5, 0), (12.5, 4), (4, 4), (4, 8), (11, 8), (11, 12),
           (4, 12), (4, 16), (12.5, 16), (12.5, 20), (0, 20)]],
    'D': [[(0, 0), (10, 0), (14, 4), (14, 16), (10, 20), (0, 20)],
          [(4, 4), (8, 4), (10, 6), (10, 14), (8, 16), (4, 16)]],
}


def bow(x, tangent=None):
    """Backboard depth in metres, or its tangent plane at a letter's centre."""
    t = x if tangent is None else tangent
    return -t * (2 * x - t) / 180


def bevel(path, width):
    """Offset each corner along its bisector, reversing the bevel around the counters."""
    from mathutils import Vector
    for i, p in enumerate(path):
        a = (p - path[i-1]).normalized()
        b = (path[(i+1) % len(path)] - p).normalized()
        m = (a + b) * (width / (1 + a.dot(b)))
        yield p + Vector((-m.y, m.x))


def letter(s, point, ch, x, base, scale, width):
    from mathutils import Vector
    # Flat caps tangent to the board at each letter's centre. Bury the back edge slightly
    # so even the ends of the wide M meet the faceted skin.
    centre = x + scale * width / 2

    def vertex(p, depth):
        u = x + p.x * scale
        return point(u, base + p.y * scale, bow(u, centre) + depth)

    rear, front = [], []
    for i, path in enumerate(LETTERS[ch]):
        outer = [Vector(p) for p in path]
        inset = bevel(outer, (.08 if i == 0 else -.08) / scale)
        shell = [[vertex(p, d) for p in loop] for loop, d in ((outer, -.09), (outer, .31), (inset, .4))]
        with s.cell('Brass'):
            a, _, b = s.rings(shell, cap0=False, cap1=False)
        rear.append(a)
        front.append(b)
    for cap, cell in ((rear, 'PaintedBlueMetal'), (front, 'PaintedWhiteMetal')):
        with s.cell(cell):
            if len(cap) == 1:
                s.face(cap[0])
            else:
                a, b = cap
                for j in range(len(a)):
                    s.face([a[j-1], a[j], b[j], b[j-1]])


def build(s, point):
    # Clipped corners and a continuous folded edge. The skins use the rim's vertices.
    from mathutils import Vector
    top = [(-14, 6.65), (-13, 7.65), (-9, 7.65), (-4.5, 7.65), (0, 7.65),
           (4.5, 7.65), (9, 7.65), (13, 7.65), (14, 6.65)]
    outline = [Vector(p) for p in top + [(x, -h) for x, h in reversed(top)]]
    with s.cell('Brass'):
        rims = [[point(x, z, bow(x) + d) for x, z in path]
                for path, d in ((outline, -.35), (outline, -.12), (bevel(outline, -.19), 0))]
        rear, _, front = s.rings(rims, cap0=False, cap1=False)
    with s.cell('PaintedBlueMetal'):
        for cap in (rear, front):
            for i in range(len(top) - 1):
                s.face([cap[i], cap[i+1], cap[-i-2], cap[-i-1]])

    for line, base, scale, gap in (('SIMON’S', .7, .272, 2.4), ('SHED', -6.35, .30, 3.6)):
        widths = [max(u for u, _ in LETTERS[ch][0]) for ch in line]
        x = -.5 * scale * (sum(widths) + gap * (len(line) - 1))
        for ch, width in zip(line, widths):
            letter(s, point, ch, x, base, scale, width)
            x += (width + gap) * scale

    # A pair of four-point stars echoes the compass across the portal.
    with s.cell('Brass'):
        for x in (-11.7, 11.7):
            star = [(0, 1.8), (.32, .38), (1.25, 0), (.32, -.38),
                    (0, -1.8), (-.32, -.38), (-1.25, 0), (-.32, .38)]
            _, rim = s.rings([[point(x + u, v - 3.35, bow(x + u) + d) for u, v in star]
                              for d in (-.06, .15)], cap1=False)
            apex = s.vert(point(x, -3.35, bow(x) + .5))
            for i in range(len(star)):
                s.face([rim[i-1], rim[i], apex])
