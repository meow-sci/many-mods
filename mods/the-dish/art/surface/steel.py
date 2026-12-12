"""Tileable painted-steel texture for the back structure's tubes: U runs along the tube (4 m per tile), V around it.

    python steel.py OUT_DIR [SIZE]      writes Steel_{Diffuse,Normal,ORM}.png
"""
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import fbm, normal_from_height, smooth, srgb_hex, write_png


def main():
    out = Path(sys.argv[1])
    size = int(sys.argv[2]) if len(sys.argv) > 2 else 1024
    v, u = np.meshgrid((np.arange(size) + .5) / size, (np.arange(size) + .5) / size, indexing='ij')
    u, v = u.astype(np.float32), v.astype(np.float32)
    n = lambda a, b, seed, o=4: fbm(u * a, v * b, seed, o, period_x=a, period_y=b)
    broad, grime, streak, fine = n(3, 2, 1), n(9, 3, 2), n(4, 24, 3), n(64, 24, 4, 3)
    paint, worn, dirt, rust = map(srgb_hex, ('#a3a7a8', '#8d9192', '#6b665e', '#7a4f34'))

    col = paint * np.ones((size, size, 1), np.float32)
    wear = smooth(.48, .70, broad * .6 + grime * .4)[..., None]
    col = col * (1 - .7 * wear) + worn * (.7 * wear)
    soil = smooth(.50, .78, streak * .6 + grime * .4)[..., None] * .55
    col = col * (1 - soil) + dirt * soil
    spots = smooth(.70, .78, fine * .45 + grime * .55)[..., None]
    col = col * (1 - .65 * spots) + rust * (.65 * spots)
    col *= (1 + (fine - .5) * .10)[..., None]

    height = .0012 * (fine - .5) - .0008 * spots[..., 0]
    rough = np.clip(.58 + .14 * soil[..., 0] + .22 * spots[..., 0] + .08 * (fine - .5), 0, 1)
    metal = np.clip(.35 - .3 * soil[..., 0] - .35 * spots[..., 0], 0, 1)
    write_png(out / 'Steel_Diffuse.png', col)
    write_png(out / 'Steel_Normal.png', normal_from_height(height, .6 / size, wrap=True))
    write_png(out / 'Steel_ORM.png', np.stack([np.ones_like(rough), rough, metal], -1))
    print('steel', size)


if __name__ == '__main__':
    main()
