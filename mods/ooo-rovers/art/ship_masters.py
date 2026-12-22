"""Brings PNG masters that were baked larger than they ship down to the sizes in dims.json, with the texture encoder's own box filter
(diffuse averaged in linear light). Run it after a 4096 bake and before the encoder:

    blender's python ship_masters.py WheelEarthBaja CornerMarsBaja
"""
import os
import struct
import sys
import zlib
from pathlib import Path

ART = Path(__file__).resolve().parent
os.environ.setdefault('KSA_ROVER_ART_ROOT', str(ART))
sys.path.insert(0, str(ART.parents[1] / 'ooo-launch-complex' / 'art' / 'complex'))
import basis  # noqa: E402
import spec  # noqa: E402


def write_png(path, rgb):
    """Rows stored as the difference to the row above, which packs far better than plain rows."""
    h, w = rgb.shape[:2]
    rows = (b'\x02' + ((rgb[i].astype('i2') - (rgb[i - 1] if i else 0)) % 256).astype('u1').tobytes() for i in range(h))

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))

    Path(path).write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0))
                           + chunk(b'IDAT', zlib.compress(b''.join(rows), 9)) + chunk(b'IEND', b''))


def main():
    sets = spec.load()['sets']
    for name in sys.argv[1:]:
        for which in ('Diffuse', 'Normal', 'ORM'):
            want = sets[name].get('ormSize', sets[name]['size']) if which == 'ORM' else sets[name]['size']
            path = ART / 'textures' / f'{spec.texture_name(name, which)}.png'
            img = basis.load(path)
            if img.shape[0] <= want:
                print(name, which, img.shape[0], 'kept')
                continue
            chain = basis.mips(img, which == 'Diffuse')
            write_png(path, next(c for c in chain if c.shape[0] == want)[..., :3])
            print(name, which, img.shape[0], '->', want)


if __name__ == '__main__':
    main()
