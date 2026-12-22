"""PNG output without extra packages, and the flat 1024 block-out textures of every set that has no finished model yet.

    python textures.py            (any Python with numpy; Blender's own works)
"""
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402


def filtered(data):
    """The PNG filtered rows of data (HxWxC uint8): each row takes whichever of the five PNG filters leaves the smallest
    sum of differences (the usual heuristic), which is about a tenth smaller than 'Sub' everywhere. Lossless."""
    h, w, c = data.shape
    x = data.reshape(h, w * c).astype(np.int16)
    a = np.zeros_like(x)
    a[:, c:] = x[:, :-c]
    b = np.zeros_like(x)
    b[1:] = x[:-1]
    ab = np.zeros_like(x)
    ab[1:, c:] = x[:-1, :-c]
    p = a + b - ab
    pa, pb, pc = np.abs(p - a), np.abs(p - b), np.abs(p - ab)
    paeth = np.where((pa <= pb) & (pa <= pc), a, np.where(pb <= pc, b, ab))
    cands = [((x - f) & 255).astype(np.uint8) for f in (0, a, b, (a + b) >> 1, paeth)]
    score = np.stack([np.abs(f.view(np.int8).astype(np.int32)).sum(axis=1) for f in cands])
    pick = score.argmin(axis=0)
    raw = np.empty((h, w * c + 1), np.uint8)
    raw[:, 0] = pick
    for i, f in enumerate(cands):
        raw[pick == i, 1:] = f[pick == i]
    sub = np.empty_like(raw)               # 'Sub' alone: kept when it happens to pack smaller
    sub[:, 0] = 1
    sub[:, 1:] = cands[1]
    return raw, sub


def write_png(path, rgb):
    """rgb: float 0..1, HxWx3, row 0 at the top."""
    data = (np.clip(rgb, 0, 1) * 255 + .5).astype(np.uint8)
    h, w, c = data.shape
    body = min((zlib.compress(r.tobytes(), 9) for r in filtered(data)), key=len)

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0))
                + chunk(b'IDAT', body) + chunk(b'IEND', b''))


def read_png_size(path):
    with open(path, 'rb') as f:
        head = f.read(24)
    return struct.unpack('>II', head[16:24])


def finished_sets(data):
    """Sets whose parts all have a finished model (dims.json 'model' or 'kept'): their textures come from a bake."""
    by_set = {}
    for p in data['parts'].values():
        by_set.setdefault(p['set'], []).append('model' in p or p.get('kept', False))
    return {s for s, done in by_set.items() if all(done)}


def flat(data, size=1024):
    spec.TEXTURES.mkdir(parents=True, exist_ok=True)
    done = finished_sets(data)
    for name, s in data['sets'].items():
        if name in done or s.get('shared'):
            continue
        f = s['flat']
        rgb = [int(f['diffuse'][i:i + 2], 16) / 255 for i in (1, 3, 5)]
        maps = {'Diffuse': rgb, 'Normal': (.5, .5, 1.), 'ORM': (1., f['rough'], f['metal'])}
        for which, colour in maps.items():
            write_png(spec.TEXTURES / f'{spec.texture_name(name, which)}.png',
                      np.broadcast_to(np.array(colour, np.float32), (size, size, 3)))
        print('FLAT', name)


if __name__ == '__main__':
    flat(spec.load())
