"""Simon’s Shed. Raised ivory letters on individual navy steel silhouettes.

The outlines use a 20-unit cap height. Matching corner order lets a single strip
close each end of the O and D while leaving their counters open.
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


def bevel(path, width):
    """Offset each corner along its bisector, reversing the bevel around the counters."""
    from mathutils import Vector
    for i, p in enumerate(path):
        a = (p - path[i-1]).normalized()
        b = (path[(i+1) % len(path)] - p).normalized()
        m = (a + b) * (width / (1 + a.dot(b)))
        yield p + Vector((-m.y, m.x))


def letter(s, mount, ch, x, base, scale, width):
    from mathutils import Vector
    # Keep the face and all its bevels planar. Each letter follows the slope
    # and bearing of the glass at its own spot along the row.
    point = mount(x + scale * width / 2, base + scale * 10)

    def vertex(p, depth):
        return point((p.x - width / 2) * scale, (p.y - 10) * scale, depth)

    def band(a, b):
        for j in range(len(a)):
            s.face([a[j-1], a[j], b[j], b[j-1]])

    rear, front = [], []
    for i, path in enumerate(LETTERS[ch]):
        outline = [Vector(p) for p in path]

        def ring(inset, depth):
            loop = bevel(outline, -inset if i else inset)
            return [s.vert(vertex(p, depth)) for p in loop]

        # Inset is in letter units, depth in metres from the cable rail.
        # The backing grows by .8 on each side, keeping both S apertures open.
        back = ring(-.8, -.09)
        side = ring(-.8, .23)
        rim = ring(-.7, .26)
        ledge = ring(.02, .26)
        groove = ring(.08, .24)
        light = ring(.26, .27)
        trim = ring(.26, .295)
        face = ring(.46, .355)
        band(back, side)
        band(side, rim)
        band(rim, ledge)
        band(ledge, groove)
        # Tuck the diffuser into the reveal, below the brass return of the face.
        with s.cell('LampGlow', mode='box', rect=(.25, .25, .75, .75)):
            band(groove, light)
        with s.cell('Brass'):
            band(light, trim)
            band(trim, face)
        rear.append(back)
        front.append(face)

    # Keep the enamel continuous across both sides of a counter.
    crop = (0, min(z for _, z in LETTERS[ch][0]) / 20, width / 20, 1)
    for cap, cell in ((rear, 'PaintedBlueMetal'), (front, 'PaintedWhiteMetal')):
        with s.cell(cell, mode='fit', rect=crop):
            if len(cap) == 1:
                s.face(cap[0])
            else:
                band(*cap)


def build(s, mount):
    for line, base, scale, gap in (('SIMON’S', .7, .272, 2.4), ('SHED', -6.35, .30, 3.6)):
        widths = [max(u for u, _ in LETTERS[ch][0]) for ch in line]
        x = -.5 * scale * (sum(widths) + gap * (len(line) - 1))
        for ch, width in zip(line, widths):
            letter(s, mount, ch, x, base, scale, width)
            x += (width + gap) * scale
