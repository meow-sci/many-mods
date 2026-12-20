"""Stamp the approved One Way Works Spaceport identity on authored textures."""
from functools import lru_cache
from pathlib import Path

import numpy as np

MASTERS = Path(__file__).resolve().parents[5] / 'branding' / 'meowsci' / 'one-way-works'


@lru_cache(maxsize=5)
def _master(name):
    path = MASTERS / f'oww-{name}.png'
    # Blender's raw image loader handles the large transparent source efficiently.
    # Non-Color preserves the approved sRGB bytes for composition into draw.Canvas.
    import bpy
    img = bpy.data.images.load(str(path), check_existing=False)
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    pixels = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(pixels)
    bpy.data.images.remove(img)
    image = pixels.reshape(h, w, 4)[::-1]
    rows = np.flatnonzero(np.any(image[..., 3] > 0, axis=1))
    cols = np.flatnonzero(np.any(image[..., 3] > 0, axis=0))
    # Discard only the transparent presentation margin, keeping the exact
    # outlined lettering, transparent porthole and optical spacing in the mark.
    image = image[rows[0]:rows[-1]+1, cols[0]:cols[-1]+1].copy()
    image[..., :3] *= image[..., 3:]
    return image


def _stamp(cv, cx, cy, src, width, height):
    """Box-filter in premultiplied form without stretching or tinting the master."""
    scale = min(width / src.shape[1], height / src.shape[0])
    w, h = max(1, round(src.shape[1] * scale)), max(1, round(src.shape[0] * scale))
    x, y = round(cx - w / 2), round(cy - h / 2)
    by = np.linspace(0, src.shape[0], h + 1).round().astype(int)
    bx = np.linspace(0, src.shape[1], w + 1).round().astype(int)
    ny, nx = np.diff(by).astype(np.float32), np.diff(bx).astype(np.float32)
    assert np.all(nx > 0) and np.all(ny > 0) and 0 <= x <= cv.w - w and 0 <= y <= cv.h - h
    patch = np.add.reduceat(src, by[:-1], axis=0)
    patch = np.add.reduceat(patch, bx[:-1], axis=1)
    patch /= (ny[:, None] * nx[None, :])[..., None]
    dst = cv.img[y:y + h, x:x + w]
    old = dst[..., 3:] * (1 - patch[..., 3:])
    alpha = patch[..., 3:] + old
    dst[..., :3] = (patch[..., :3] + dst[..., :3] * old) / np.maximum(alpha, 1e-6)
    dst[..., 3:] = alpha


def emblem(cv, cx, cy, r):
    """Official circular FAREWELL seal at the requested physical diameter."""
    _stamp(cv, cx, cy, _master('farewell-seal'), 2*r, 2*r)


def wordmark(cv, cx, cy, width, height, palette='porcelain-navy'):
    """Approved outlined wordmark, fitted at its unaltered proportions."""
    _stamp(cv, cx, cy, _master(palette), width, height)
