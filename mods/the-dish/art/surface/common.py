"""Shared numpy helpers for The Dish's procedural textures: noise, sRGB, height-to-normal, PNG output. No packages
beyond numpy (Blender's bundled Python has it)."""
import struct
import zlib

import numpy as np


def srgb_hex(code):
    """'#rrggbb' to a float sRGB triple 0..1 (all colour work here is done in sRGB, as sampled from photos)."""
    return np.array([int(code[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)


def smooth(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0), 0, 1)
    return t * t * (3 - 2 * t)


def value_noise(x, y, seed, period_x=None, period_y=None):
    """Smooth value noise on a unit lattice, roughly 0..1; integer periods make it wrap."""
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = (x - xi).astype(np.float32), (y - yi).astype(np.float32)
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)

    def lattice(a, b):
        if period_x:
            a = a % period_x
        if period_y:
            b = b % period_y
        h = (a * 374761393 + b * 668265263 + seed * 974634777) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((h ^ (h >> 16)) & 0xFFFF).astype(np.float32) / 65535

    a = lattice(xi, yi) * (1 - fx) + lattice(xi + 1, yi) * fx
    b = lattice(xi, yi + 1) * (1 - fx) + lattice(xi + 1, yi + 1) * fx
    return a * (1 - fy) + b * fy


def fbm(x, y, seed, octaves=4, period_x=None, period_y=None, gain=.5):
    total, weight, amp = 0, 0, 1
    for o in range(octaves):
        k = 1 << o
        total = total + amp * value_noise(x * k, y * k, seed + o * 17, period_x * k if period_x else None,
                                          period_y * k if period_y else None)
        weight += amp
        amp *= gain
    return total / weight


def cell_random(*cells, seed=0):
    """One random 0..1 per integer cell."""
    h = np.full(np.broadcast(*cells).shape, seed * 2654435761 & 0xFFFFFFFF, np.int64)
    for i, c in enumerate(cells):
        h = (h ^ (c.astype(np.int64) * (374761393 + i * 668265262))) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF).astype(np.float32) / 65535


def normal_from_height(height, metres_per_pixel, wrap=False, strength=1.0):
    """Tangent-space normal map (glTF/OpenGL: +Y = up the image) from a height field in metres. Row 0 is the top."""
    pad = 'wrap' if wrap else 'edge'
    h = np.pad(height, 1, mode=pad)
    dx = (h[1:-1, 2:] - h[1:-1, :-2]) / (2 * metres_per_pixel) * strength
    dy = (h[:-2, 1:-1] - h[2:, 1:-1]) / (2 * metres_per_pixel) * strength
    n = np.stack([-dx, -dy, np.ones_like(dx)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True) * .5 + .5


def write_png(path, rgb):
    """rgb: float 0..1, HxWx3, row 0 at the top."""
    data = (np.clip(rgb, 0, 1) * 255 + .5).astype(np.uint8)
    h, w, c = data.shape
    # Sub filter: compresses smooth textures far better than none.
    sub = data.copy()
    sub[:, 1:] = data[:, 1:] - data[:, :-1]
    raw = np.empty((h, w * c + 1), np.uint8)
    raw[:, 0] = 1
    raw[:, 1:] = sub.reshape(h, -1)

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw.tobytes(), 7)) + chunk(b'IEND', b''))
