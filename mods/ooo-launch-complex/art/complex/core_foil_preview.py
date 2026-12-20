"""Optional native foil for proving_preview.py. Run with Blender's bundled Python:

    "<Blender>/5.3/python/bin/python.exe" core_foil_preview.py "<KSA>/Content/Core/Textures"

Use the game version pinned by this repository. Only the ignored out/core-foil cache gets PNGs.
"""
import argparse
import struct
import tempfile
from pathlib import Path

import numpy as np
import OpenImageIO as oiio
import zstandard

from surfaces.common import write_png

OUT = Path(__file__).resolve().parent / 'out' / 'core-foil'


def decode(path, normal):
    """Wrap the top mip in a temporary DDS so Blender's OpenImageIO can decode Core's BC blocks."""
    data = path.read_bytes()
    vk, _, w, h, depth, layers, faces, _, scheme = struct.unpack_from('<9I', data, 12)
    offset, size, raw = struct.unpack_from('<3Q', data, 80)
    # Pinned CoreSurfacesB: Zstd-compressed BC5_UNORM (normal) or BC7_UNORM (colour and PBR).
    if (vk, depth, layers, faces, scheme, raw) != (141 if normal else 145, 0, 0, 1, 2, w * h):
        raise ValueError(f'{path}: Core foil texture format changed, recheck the atlas and decoder')
    blocks = zstandard.ZstdDecompressor().decompress(data[offset:offset + size], max_output_size=raw)
    header = struct.pack('<4s7I44x2I4s20xI16x', b'DDS ', 124, 0x81007, h, w, raw, 0, 1, 32, 4, b'DX10', 0x1000)
    dx10 = struct.pack('<5I', 83 if normal else 98, 3, 0, 1, 0)
    with tempfile.TemporaryDirectory(dir=OUT) as tmp:
        dds = Path(tmp) / 'foil.dds'
        dds.write_bytes(header + dx10 + blocks)
        image = oiio.ImageInput.open(str(dds))
        if image is None:
            raise ValueError(oiio.geterror())
        try:
            pixels = image.read_image(format=oiio.FLOAT)
        finally:
            image.close()
    if not normal:
        return pixels[..., :3]
    # KSA's SharedFrag.glsl reconstructs positive Z from BC5's two channels.
    xy = pixels[..., :2] * 2 - 1
    z = np.sqrt(np.maximum(0, 1 - (xy * xy).sum(axis=2)))
    return np.dstack((pixels[..., :2], .5 + .5 * z))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('textures', type=Path)
    args = parser.parse_args()
    OUT.mkdir(parents=True, exist_ok=True)
    for suffix in ('Diffuse', 'Normal', 'PBR'):
        source = args.textures / f'CoreSurfacesB_TextureAtlas_{suffix}.ktx2'
        target = OUT / f'CoreSurfacesB_{suffix}.png'
        write_png(target, decode(source, suffix == 'Normal'))
        print('PREVIEW', target)
