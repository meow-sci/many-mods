"""Encode the NCC-1701 maps with Blender 5.3's libktx.

The KTX layout, mip filter and ABI follow the repository's launch complex
Basis encoder. These high-detail maps use UASTC without RDO and Zstd 3.
"""
import ctypes as C
import os
from pathlib import Path
import struct

import numpy as np
from PIL import Image

from bake_emission import bake


class Params(C.Structure):
    _fields_ = [('structSize', C.c_uint32), ('uastc', C.c_bool), ('verbose', C.c_bool), ('noSSE', C.c_bool), ('threadCount', C.c_uint32),
                ('compressionLevel', C.c_uint32), ('qualityLevel', C.c_uint32), ('maxEndpoints', C.c_uint32),
                ('endpointRDOThreshold', C.c_float), ('maxSelectors', C.c_uint32), ('selectorRDOThreshold', C.c_float),
                ('inputSwizzle', C.c_char * 4), ('normalMap', C.c_bool), ('separateRGToRGB_A', C.c_bool), ('preSwizzle', C.c_bool),
                ('noEndpointRDO', C.c_bool), ('noSelectorRDO', C.c_bool), ('uastcFlags', C.c_uint32), ('uastcRDO', C.c_bool),
                ('uastcRDOQualityScalar', C.c_float), ('uastcRDODictSize', C.c_uint32), ('uastcRDOMaxSmoothBlockErrorScale', C.c_float),
                ('uastcRDOMaxSmoothBlockStdDev', C.c_float), ('uastcRDODontFavorSimplerModes', C.c_bool),
                ('uastcRDONoMultithreading', C.c_bool)]


def mips(img, linear_rgb):
    """Box-filtered chain down to 4 x 4 (blocks need whole 4 x 4 tiles); colour averaged in linear light."""
    out = [img]
    f = img.astype(np.float32) / 255
    while min(f.shape[:2]) > 4:
        if linear_rgb:
            g = f.copy()
            g[..., :3] = np.where(g[..., :3] <= .04045, g[..., :3] / 12.92, ((g[..., :3] + .055) / 1.055) ** 2.4)
        else:
            g = f
        g = (g[0::2, 0::2] + g[1::2, 0::2] + g[0::2, 1::2] + g[1::2, 1::2]) / 4
        if linear_rgb:
            g[..., :3] = np.where(g[..., :3] <= .0031308, g[..., :3] * 12.92, 1.055 * np.maximum(g[..., :3], 0) ** (1 / 2.4) - .055)
        f = g
        out.append(np.clip(np.round(f * 255), 0, 255).astype(np.uint8))
    return out


def raw_ktx2(levels):
    """An uncompressed RGBA8 UNORM KTX2 in memory."""
    h, w = levels[0].shape[:2]
    n = len(levels)
    block = struct.pack('<IHH', 0, 2, 24 + 16 * 4) + struct.pack('<BBBB', 1, 1, 1, 0) + bytes(4) + struct.pack('<8B', 4, 0, 0, 0, 0, 0, 0, 0)
    for k, chan in enumerate((0, 1, 2, 15)):
        block += struct.pack('<HBB4BII', 8 * k, 7, chan, 0, 0, 0, 0, 0, 255)
    d = struct.pack('<I', 4 + len(block)) + block
    off = 80 + 24 * n
    pos = off + len(d)
    body, place = b'', [0] * n
    for k in range(n - 1, -1, -1):
        pad = (-pos) % 4
        body += bytes(pad)
        pos += pad
        place[k] = pos
        b = levels[k].tobytes()
        body += b
        pos += len(b)
    out = b'\xabKTX 20\xbb\r\n\x1a\n' + struct.pack('<9I', 37, 1, w, h, 0, 0, 1, n, 0) + struct.pack('<4I2Q', off, len(d), 0, 0, 0, 0)
    for k in range(n):
        out += struct.pack('<3Q', place[k], levels[k].nbytes, levels[k].nbytes)
    return out + d + body


def must(code, what):
    if code:
        raise RuntimeError(f'libktx: {what} failed with {code}')


def encode(lib, png, output):
    with Image.open(png) as image:
        if image.size != (4096, 4096):
            raise ValueError(f"Expected a 4K atlas in {png}")
        pixels = np.asarray(image.convert("RGBA"))
    normal = png.stem.endswith("_Normal")
    if normal:
        # Basis stores the two BC5 components in color and alpha.
        pixels = pixels[..., [0, 0, 0, 1]]
    data = raw_ktx2(mips(pixels, png.stem.endswith(("_Diffuse", "_Emissive"))))
    tex = C.c_void_p()
    must(lib.ktxTexture2_CreateFromMemory(data, C.c_size_t(len(data)), 1, C.byref(tex)), "reading RGBA")
    try:
        params = Params()
        params.structSize = C.sizeof(Params)
        params.threadCount = os.cpu_count() or 8
        params.uastc = True
        params.uastcFlags = 2
        must(lib.ktxTexture2_CompressBasisEx(tex, C.byref(params)), "Basis encoding")
        must(lib.ktxTexture2_DeflateZstd(tex, 3), "Zstd")
        path = output / (png.stem + ".ktx2")
        must(lib.ktxTexture2_WriteToNamedFile(tex, str(path).encode()), "writing KTX2")
        path.with_suffix(".toml").write_text(
            f"scblockformatfamily = {5 if normal else 6}\n", encoding="utf-8", newline="\n")
        print(f"Encoded {path.name} ({path.stat().st_size:,} bytes)", flush=True)
    finally:
        lib.ktxTexture2_Destroy(tex)


def textures(blender, masters, scratch):
    lib = C.CDLL(str(blender.parent / "blender.shared" / "ktx.dll"))
    output = scratch / "assets" / "Textures"
    output.mkdir(parents=True, exist_ok=True)
    for channel in ("Diffuse", "Normal", "ORM", "Emissive"):
        png = masters / f"TW1701_{channel}.png"
        if channel == "Emissive":
            bake(png, scratch / png.name)
            png = scratch / png.name
        encode(lib, png, output)
