"""Shallow formed gold on the deflector. This atlas island clears the saucer by at least 35 px."""
import numpy as np
from PIL import Image


def lay_foil(diffuse, orm, normal):
    # Stock CoreSurfacesB foil averages RGB 232/179/102, roughness 40/255,
    # metallic 255/255. Generate our own much flatter surface in dish space.
    rng = np.random.default_rng(1701)
    size = 352
    y, x = np.mgrid[:size, :size] - 175.5

    def noise(n):
        field = Image.fromarray(rng.standard_normal((n, n)).astype('f'))
        return np.asarray(field.resize((size, size), Image.Resampling.BICUBIC))

    # Light undulation in the sheet with a few short softened tension ridges.
    height = .058 * noise(10) + .023 * noise(27) + .005 * noise(62)
    warp = 1.9 * noise(8) + .5 * noise(21)
    for angle in np.linspace(0, 2*np.pi, 22, endpoint=False):
        theta = angle + rng.uniform(-.10, .10)
        radius = rng.uniform(41, 169)
        u = x - radius * np.cos(theta)
        v = y - radius * np.sin(theta)
        phi = theta + rng.uniform(-1.2, 1.2)
        along = u * np.cos(phi) + v * np.sin(phi)
        across = v * np.cos(phi) - u * np.sin(phi) + warp
        width = rng.uniform(1.4, 3.1)
        length = rng.uniform(11, 31)
        height += rng.uniform(.07, .17) * np.exp(-.5*((along/length)**2 + (across/width)**2))

    dy, dx = np.gradient(2.65 * height)
    # Image rows point down. Tangent V points up.
    scale = 1 / np.sqrt(1 + dx*dx + dy*dy)
    tint = .54 * noise(14) + .24 * noise(51) + .16 * noise(132)
    sheen = 2.3 * noise(22) + 1.3 * noise(76)
    mask = Image.fromarray(np.uint8((x*x + y*y) < 175**2)*255)

    def write(target, channels):
        rgb = np.dstack(channels).round().clip(0, 255).astype('uint8')
        target.paste(Image.fromarray(rgb), (0, 0), mask)

    write(diffuse, (232 + 2*tint, 179 + 5*tint, 102 + 6*tint))
    write(orm, (253 + tint, 41 + sheen, np.full_like(x, 250)))
    write(normal, (127.5*(1-dx*scale), 127.5*(1+dy*scale), 127.5*(1+scale)))
