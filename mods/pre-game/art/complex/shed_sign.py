"""Simon’s Shed. Open channel letters beside the VAB's high bay.

The outlines and socket centres share a 20-unit cap height. Counter vertices match
their outer corners in order, so a single strip fills each end of the O and D.
"""
import math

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

# Follow the centre of the enamel stroke, with one bulb in the apostrophe.
STEM = (2, 6, 10, 14, 18)
LAMPS = {
    'S': [(11, 16), (6.5, 18), (2, 16), (2, 11.8), (6.5, 10),
          (11, 8.2), (11, 4), (6.5, 2), (2, 4)],
    'I': [(2.25, z) for z in STEM],
    'M': [(x, z) for x in (2, 15) for z in STEM] + [(5.6, 12.5), (8.5, 7.5), (11.4, 12.5)],
    'O': [(x, z) for x in (2, 12) for z in (5, 10, 15)] + [(x, z) for x in (5, 9) for z in (2, 18)],
    'N': [(x, z) for x in (2, 12) for z in STEM] + [(5.4, 13.2), (7, 10), (8.6, 6.8)],
    '’': [(2.25, 18)],
    'H': [(x, z) for x in (2, 12) for z in STEM] + [(7, 10)],
    'E': [(2, z) for z in STEM] + [(x, z) for x in (6.25, 10.5) for z in (2, 18)] + [(8, 10)],
    'D': [(2, z) for z in STEM] + [(6, 2), (10, 2.5), (12, 6), (12, 10), (12, 14), (10, 17.5), (6, 18)],
}
LENS = [(math.cos(math.tau * i / 7), math.sin(math.tau * i / 7)) for i in range(7)]


def bow(x, tangent=None):
    """Rail depth in metres, or its tangent plane at a letter's centre."""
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
    # A flat case sits tangent to the curved rail. Fold the skin back into the
    # channel over a glint of exposed steel, then step down to the red enamel.
    centre = x + scale * width / 2

    def vertex(p, depth):
        u = x + p[0] * scale
        return point(u, base + p[1] * scale, bow(u, centre) + depth)

    def band(a, b):
        for j in range(len(a)):
            s.face([a[j-1], a[j], b[j], b[j-1]])

    rear, front = [], []
    for i, path in enumerate(LETTERS[ch]):
        outer = [Vector(p) for p in path]
        sign = 1 if i == 0 else -1
        edge = list(bevel(outer, sign * .17))
        inset = list(bevel(outer, sign * .46))
        profile = ((outer, -.09), (outer, .55), (edge, .60), (inset, .60), (inset, .37))
        back, side, roll, lip, face = [[s.vert(vertex(p, d)) for p in loop] for loop, d in profile]
        band(back, side)
        with s.cell('BrushedSteel'):
            band(side, roll)
        band(roll, lip)
        band(lip, face)
        rear.append(back)
        front.append(face)
    # One continuous patch across the strips of the O and D. Crop both axes
    # to the glyph's proportions, including the shorter apostrophe.
    crop = (0, min(z for _, z in LETTERS[ch][0]) / 20, width / 20, 1)
    for cap, cell in ((rear, 'PaintedGreyMetal'), (front, 'SafetyRed')):
        with s.cell(cell, mode='fit', rect=crop):
            if len(cap) == 1:
                s.face(cap[0])
            else:
                band(*cap)

    # One tapered brass socket and a flush warm lens, recessed below the rim.
    # Only the lens cap samples the atlas's night-only emissive cell.
    lenses = []
    with s.cell('Brass'):
        for u, z in LAMPS[ch]:
            _, rim = s.rings([[vertex((u + r * dx, z + r * dz), d) for dx, dz in LENS]
                              for r, d in ((.78, .35), (.53, .49))], cap1=False)
            lenses.append(rim)
    with s.cell('LampGlow', mode='box', rect=(.25, .25, .75, .75)):
        for rim in lenses:
            s.face(rim)


def build(s, point):
    for line, base, scale, gap in (('SIMON’S', .7, .272, 2.4), ('SHED', -6.35, .30, 3.6)):
        widths = [max(u for u, _ in LETTERS[ch][0]) for ch in line]
        x = -.5 * scale * (sum(widths) + gap * (len(line) - 1))
        for ch, width in zip(line, widths):
            letter(s, point, ch, x, base, scale, width)
            x += (width + gap) * scale
