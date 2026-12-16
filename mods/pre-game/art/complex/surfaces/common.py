"""Shared numpy helpers of the launch complex surfaces: tileable noise, cells, shapes, colour, height to normal, maps out.

Run the surface scripts with Blender's bundled Python (it has numpy; nothing else is needed):
    "<Blender>/5.3/python/bin/python.exe" surfaces/tiles.py [names]

Conventions: images are float32 arrays H x W x C, row 0 at the TOP of the image (as PNG stores it); u runs right, v up.
Tiling maps are made on a periodic lattice, so every noise here takes integer periods and wraps. Colours are sRGB hex
from the photographs; albedo checks work in linear. Heights are metres; normal maps are OpenGL style (+Y up the image),
as glTF and the game expect.
"""
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import layout  # noqa: E402
import materials  # noqa: E402

TEXTURES = layout.TEXTURES
OUT = HERE.parent / 'out' / 'surfaces'


# -- colour ------------------------------------------------------------------------------------------------------------------------
def hexc(code):
    return np.array([int(code[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)


def to_linear(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - .055)


def lerp(a, b, t):
    t = np.asarray(t, np.float32)
    if max(np.ndim(a), np.ndim(b)) == t.ndim + 1:          # colours (H x W x 3) by a mask (H x W)
        t = t[..., None]
    return a + (b - a) * t


def mix(base, colour, t):
    """Blend toward an sRGB hex colour (or array) by mask t (H x W)."""
    c = hexc(colour) if isinstance(colour, str) else colour
    return base + (c - base) * np.asarray(t, np.float32)[..., None]


def tint(img, t, amount):
    """Darken/brighten in linear by a factor 1 + amount * (t - .5) * 2 (t a 0..1 mask)."""
    lin = to_linear(img) * (1 + amount * (np.asarray(t)[..., None] - .5) * 2)
    return to_srgb(lin)


def albedo_report(name, rgb):
    """Mean, 2nd and 98th percentile linear luminance of a diffuse map."""
    lum = (to_linear(rgb) * np.array([.2126, .7152, .0722], np.float32)).sum(-1)
    return dict(name=name, mean=float(lum.mean()), p2=float(np.percentile(lum, 2)), p98=float(np.percentile(lum, 98)))


# -- grids and noise ----------------------------------------------------------------------------------------------------------------
def grid(n):
    """u, v pixel-centre coordinates 0..1 of an n x n image (v up, row 0 at the top)."""
    c = (np.arange(n, dtype=np.float32) + .5) / n
    u, v = np.meshgrid(c, c[::-1])
    return u, v


def _hash(*cells, seed=0):
    h = np.full(np.broadcast(*cells).shape, (seed * 2654435761 + 12345) & 0xFFFFFFFF, np.int64)
    for i, c in enumerate(cells):
        h = (h ^ ((np.asarray(c).astype(np.int64) & 0xFFFFFFFF) * (374761393 + i * 668265262))) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFFFF).astype(np.float32) / float(0xFFFFFF)


def rand(*cells, seed=0):
    """One random 0..1 per integer cell (any number of integer arrays)."""
    return _hash(*cells, seed=seed)


def value(x, y, period, seed=0):
    """Smooth value noise 0..1 on a unit lattice that wraps every `period` cells (x, y in lattice units)."""
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = (x - xi).astype(np.float32), (y - yi).astype(np.float32)
    fx, fy = fx * fx * fx * (fx * (fx * 6 - 15) + 10), fy * fy * fy * (fy * (fy * 6 - 15) + 10)
    px, py = (period, period) if np.isscalar(period) else period

    def at(a, b):
        return _hash(a % px, b % py, seed=seed)
    a = at(xi, yi) * (1 - fx) + at(xi + 1, yi) * fx
    b = at(xi, yi + 1) * (1 - fx) + at(xi + 1, yi + 1) * fx
    return a * (1 - fy) + b * fy


def fbm(u, v, cells, octaves=5, seed=0, gain=.5, lac=2):
    """Fractal value noise 0..1 over u, v in 0..1 with `cells` lattice cells across the tile; wraps at 1."""
    kx, ky = (cells, cells) if np.isscalar(cells) else cells
    total, weight, amp = 0., 0., 1.
    for o in range(octaves):
        total = total + amp * value(u * kx, v * ky, (int(kx), int(ky)), seed + 31 * o)
        weight += amp
        amp *= gain
        kx, ky = kx * lac, ky * lac
    return total / weight


def ridged(u, v, cells, octaves=4, seed=0):
    """Ridged noise 0..1 (cracks, veins: high along thin lines)."""
    total, weight, amp, k = 0., 0., 1., cells
    for o in range(octaves):
        n = 1 - np.abs(value(u * k, v * k, int(k), seed + 57 * o) * 2 - 1)
        total = total + amp * n * n
        weight += amp
        amp *= .5
        k *= 2
    return total / weight


def warp(u, v, cells, amount, seed=0):
    """Domain-warped coordinates (wrapping)."""
    du = (fbm(u, v, cells, 3, seed) - .5) * amount
    dv = (fbm(u, v, cells, 3, seed + 99) - .5) * amount
    return (u + du) % 1.0, (v + dv) % 1.0


def worley(u, v, cells, seed=0, jitter=1.0):
    """Tileable cellular noise: (F1, F2, cell id 0..1) with `cells` cells across, distances in cell units."""
    x, y = u * cells, v * cells
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    f1 = np.full(x.shape, 9., np.float32)
    f2 = np.full(x.shape, 9., np.float32)
    ident = np.zeros(x.shape, np.float32)
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            cx, cy = xi + dx, yi + dy
            wx, wy = cx % cells, cy % cells
            px = cx + .5 + (_hash(wx, wy, seed=seed) - .5) * jitter
            py = cy + .5 + (_hash(wx, wy, seed=seed + 1) - .5) * jitter
            d = np.sqrt((x - px) ** 2 + (y - py) ** 2)
            closer = d < f1
            f2 = np.where(closer, f1, np.minimum(f2, d))
            ident = np.where(closer, _hash(wx, wy, seed=seed + 2), ident)
            f1 = np.minimum(f1, d)
    return f1, f2, ident


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def blur(a, px, wrap=True):
    """Box blur of radius px, three passes (about Gaussian); wraps for tiling maps."""
    if px < 1:
        return a
    out = a.astype(np.float32)
    mode = 'wrap' if wrap else 'edge'
    for _ in range(3):
        for axis in (0, 1):
            pad = [(0, 0)] * out.ndim
            pad[axis] = (px, px)
            c = np.cumsum(np.pad(out, pad, mode=mode), axis=axis, dtype=np.float64)
            zero = [(0, 0)] * out.ndim
            zero[axis] = (1, 0)
            c = np.pad(c, zero)                                   # c[k] = sum of the first k padded values
            n = out.shape[axis]
            hi = np.take(c, np.arange(2 * px + 1, 2 * px + 1 + n), axis=axis)
            lo = np.take(c, np.arange(0, n), axis=axis)
            out = ((hi - lo) / (2 * px + 1)).astype(np.float32)
    return out


def scatter(n, count, radius_px, seed=0):
    """`count` random discs mask (soft) on an n x n tiling image, radius in px: blotches, stains."""
    rng = np.random.default_rng(seed)
    m = np.zeros((n, n), np.float32)
    yy, xx = np.mgrid[-radius_px:radius_px + 1, -radius_px:radius_px + 1]
    disc = np.clip(1 - np.sqrt(xx ** 2 + yy ** 2) / radius_px, 0, 1)
    for _ in range(count):
        cx, cy = rng.integers(0, n, 2)
        ix = (np.arange(-radius_px, radius_px + 1) + cx) % n
        iy = (np.arange(-radius_px, radius_px + 1) + cy) % n
        m[np.ix_(iy, ix)] = np.maximum(m[np.ix_(iy, ix)], disc * rng.uniform(.4, 1))
    return m


# -- height to normal and ambient occlusion -----------------------------------------------------------------------------------------
def normal_from_height(h, metres_per_px, wrap=True, strength=1.0):
    """Tangent-space normal (OpenGL, +Y up the image) 0..1 from a height field in metres, row 0 at the top."""
    mode = 'wrap' if wrap else 'edge'
    p = np.pad(h, 1, mode=mode)
    dx = (p[1:-1, 2:] - p[1:-1, :-2]) / (2 * metres_per_px) * strength
    dy = (p[:-2, 1:-1] - p[2:, 1:-1]) / (2 * metres_per_px) * strength      # up the image is +v
    n = np.stack([-dx, -dy, np.ones_like(dx)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True) * .5 + .5


def cavity(h, px, wrap=True):
    """0..1 occlusion from height: low where a point lies below its surroundings (radius px)."""
    d = h - blur(h, px, wrap)
    s = np.std(d) + 1e-9
    return np.clip(1 + d / (3 * s), 0, 1) * .5 + .5


# -- maps out ----------------------------------------------------------------------------------------------------------------------
def write_png(path, img):
    """img float 0..1: H x W (grey), H x W x 3 or x 4. Sub-filtered rows (small files for smooth maps)."""
    a = np.asarray(img)
    if a.ndim == 2:
        a = a[..., None]
    data = (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)
    h, w, c = data.shape
    ctype = {1: 0, 3: 2, 4: 6}[c]
    sub = data.copy()
    sub[:, 1:] = data[:, 1:] - data[:, :-1]
    raw = np.empty((h, w * c + 1), np.uint8)
    raw[:, 0] = 1
    raw[:, 1:] = sub.reshape(h, -1)

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, ctype, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw.tobytes(), 6)) + chunk(b'IEND', b''))


def read_png(path):
    """8-bit PNG (grey, RGB, RGBA; filters 0..4, not interlaced) to float 0..1 H x W x C."""
    b = Path(path).read_bytes()
    pos, idat, w = 8, b'', 0
    while pos < len(b):
        n = struct.unpack('>I', b[pos:pos + 4])[0]
        tag = b[pos + 4:pos + 8]
        body = b[pos + 8:pos + 8 + n]
        if tag == b'IHDR':
            w, h, depth, ctype = struct.unpack('>IIBB', body[:10])
            assert depth == 8, 'only 8-bit PNG'
        elif tag == b'IDAT':
            idat += body
        pos += 12 + n
    c = {0: 1, 2: 3, 4: 2, 6: 4}[ctype]
    raw = np.frombuffer(zlib.decompress(idat), np.uint8).reshape(h, w * c + 1)
    out = np.zeros((h, w * c), np.int32)
    prev = np.zeros(w * c, np.int32)
    for y in range(h):
        f, line = raw[y, 0], raw[y, 1:].astype(np.int32)
        if f == 0:
            cur = line
        elif f == 1:
            cur = line.copy()
            for x in range(c, w * c, c):          # slow path only for odd files; ours use numpy below
                cur[x:x + c] = (cur[x:x + c] + cur[x - c:x]) & 255
        elif f == 2:
            cur = (line + prev) & 255
        else:
            cur = line.copy()
            for x in range(w * c):
                a = cur[x - c] if x >= c else 0
                up = prev[x]
                ul = prev[x - c] if x >= c else 0
                if f == 3:
                    cur[x] = (line[x] + (a + up) // 2) & 255
                else:
                    p = a + up - ul
                    pa, pb, pc = abs(p - a), abs(p - up), abs(p - ul)
                    pr = a if pa <= pb and pa <= pc else (up if pb <= pc else ul)
                    cur[x] = (line[x] + pr) & 255
        out[y] = cur
        prev = cur
    return (out.reshape(h, w, c) / 255).astype(np.float32)


def install(name, maps, size=None):
    """Write Complex_<name>_<Map>.png for every map given ({'Diffuse': rgb, 'Normal': rgb, 'ORM': rgb, ...}), checking
    the map set against materials.TABLE."""
    need = set(materials.maps(name))
    assert need <= set(maps), f'{name}: missing maps {need - set(maps)}'
    for which in materials.maps(name):
        a = maps[which]
        path = TEXTURES / f'{materials.tex_name(name, which)}.png'
        write_png(path, a)
        print('WROTE', path.name, a.shape[1], 'px', path.stat().st_size // 1024, 'KB', flush=True)


def orm(ao, rough, metal):
    return np.stack([np.clip(ao, 0, 1), np.clip(rough, 0, 1), np.clip(metal, 0, 1) * np.ones_like(ao)], -1).astype(np.float32)
