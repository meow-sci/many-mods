"""Stamp the approved PSSPS Polaris artwork on shared atlas cells and locomotive plates."""
from functools import lru_cache
from pathlib import Path

import numpy as np

import common


@lru_cache(maxsize=1)
def _master():
    image = common.read_png(Path(__file__).with_name('branding') / 'NavyPorcelain.png')
    image[..., :3] *= image[..., 3:]
    return image


def emblem(cv, cx, cy, r):
    """Box-filter the cropped disc in premultiplied form so tiny patches have clean edges."""
    size = round(2 * r)
    x, y = round(cx - r), round(cy - r)
    src = _master()
    bounds = np.linspace(0, src.shape[0], size + 1).round().astype(int)
    counts = np.diff(bounds).astype(np.float32)
    assert np.all(counts > 0) and 0 <= x <= cv.w - size and 0 <= y <= cv.h - size
    patch = np.add.reduceat(src, bounds[:-1], axis=0)
    patch = np.add.reduceat(patch, bounds[:-1], axis=1)
    patch /= (counts[:, None] * counts[None, :])[..., None]
    dst = cv.img[y:y + size, x:x + size]
    old = dst[..., 3:] * (1 - patch[..., 3:])
    alpha = patch[..., 3:] + old
    dst[..., :3] = (patch[..., :3] + dst[..., :3] * old) / np.maximum(alpha, 1e-6)
    dst[..., 3:] = alpha
