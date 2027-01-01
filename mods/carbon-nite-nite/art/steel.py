"""Metre-scale surface finish for the shell, liner and recessed fittings."""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def steel(tile):
    # Use a separate stream so changing the finish never changes the foil or paint.
    rng = np.random.default_rng(7190 + tile)
    n = 512
    aa = 4
    liner = tile == 2

    def noise(res):
        layer = Image.fromarray(rng.standard_normal((res, res), dtype=np.float32))
        return np.asarray(layer.resize((n, n), Image.Resampling.BICUBIC))

    # Sparse fans of glancing tool scratches, with occasional wider rubs.
    # Draw above atlas resolution to preserve a tapered end on fine cuts.
    mask = Image.new("L", (n * aa, n * aa))
    pen = ImageDraw.Draw(mask)

    def scrape(x, y, length, angle, strength, width):
        c, s = np.cos(angle), np.sin(angle)
        for j in range(rng.integers(2, 6)):
            start = rng.uniform(-.25, .15) * length
            distance = length * (1 if j == 0 else rng.uniform(.24, .85))
            depth = strength * (1 if j == 0 else rng.uniform(.18, .55))
            offset = j * rng.uniform(.8, 1.8)
            bow = rng.uniform(-.024, .024) * distance
            points = []
            for t in np.linspace(0, 1, 9):
                u = start + t * distance
                v = offset + bow * 4*t*(1-t) + rng.normal(0, .16)
                points.append((round(aa*(x+c*u-s*v)), round(aa*(y+s*u+c*v))))
            for i in range(8):
                pen.line(points[i:i+2], int(depth*(1-abs(i-3.5)*.16)),
                         max(1, round(width*aa*(1-i*.085))))

    for _ in range(33 if liner else 48):
        scrape(*rng.uniform(8, n-8, 2), rng.uniform(5, 35), rng.uniform(-3.14, 3.14),
               rng.uniform(65, 200), rng.uniform(.6, 1.55))
    if liner:
        # The slats sample one continuous region. Small contact patches appear
        # where boots and the suit brush the chamber, without repeating per rib.
        for x,y,length,angle in [(181,396,33,-.55),(290,410,22,-.9),
                                (313,201,36,.24),(139,131,20,.84),(226,246,17,-.1)]:
            scrape(x,y,length,angle,238,2.1)
    else:
        for _ in range(6):
            scrape(*rng.uniform(56, 456, 2), rng.uniform(28, 68), rng.uniform(-2, 2), 210, 1.45)

    mask = mask.resize((n, n), Image.Resampling.LANCZOS)
    cuts = np.asarray(mask, dtype='f') / 255
    rub = np.asarray(mask.filter(ImageFilter.GaussianBlur(2.6)), dtype='f') / 255
    lip = np.maximum(np.roll(cuts, 1, axis=0) - cuts, 0)
    # A fine satin grain under uneven hand polishing and very light oxidation.
    grain, flecks = noise(n), noise(186)
    cloud = .55*noise(5) + .30*noise(14) + .15*noise(51)
    patina = np.clip((noise(11)+.38*noise(36)+.18*flecks-1.12)*.48, 0, 1)
    pits = np.clip((grain+.38*flecks-2.35)*.84, 0, 1)
    buff = np.clip(.46*noise(8)+.26*noise(23)+.16*flecks, 0, 1)
    base, roughness, metalness = {
        1: ((173, 174, 171), 139, 235),
        2: ((122, 127, 128), 159, 182),
        3: ((51, 55, 56), 158, 164),
    }[tile]
    value = (5.5*cloud + 2.9*flecks + 3.8*grain - 17*patina + 6*buff
             - 27*pits + 75*cuts + 63*rub - 39*lip)
    color = np.array(base, dtype='f') + value[...,None]
    color[...,2] -= 7*patina
    rough = roughness + 10*cloud + 7*flecks + 8*grain + 32*patina - 16*buff - 61*cuts - 78*rub + 24*pits
    metal = metalness - 32*patina - 21*pits + 24*cuts
    height = .018*grain + .021*flecks + .065*cloud - .19*pits - .41*cuts + .09*lip
    return color, height, rough, metal, 255-34*pits-18*cuts
