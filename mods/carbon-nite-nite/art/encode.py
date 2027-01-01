"""Carbon Nite Nite encoder adapted from the Trek Wars UASTC writer."""
import ctypes as C
import os
from pathlib import Path
import struct

import numpy as np
from PIL import Image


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
    # RGBA levels already end on a four-byte boundary. Write straight into
    # one allocation instead of repeatedly copying an ever larger mip chain.
    out = bytearray(pos + sum(level.nbytes for level in levels))
    out[:12] = b'\xabKTX 20\xbb\r\n\x1a\n'
    struct.pack_into('<9I4I2Q', out, 12, 37, 1, w, h, 0, 0, 1, n, 0, off, len(d), 0, 0, 0, 0)
    out[off:pos] = d
    for k in reversed(range(n)):
        level = np.ascontiguousarray(levels[k])
        struct.pack_into('<3Q', out, 80 + 24*k, pos, level.nbytes, level.nbytes)
        memoryview(out)[pos:pos+level.nbytes] = memoryview(level).cast('B')
        pos += level.nbytes
    return out


def must(code, what):
    if code:
        raise RuntimeError(f'libktx: {what} failed with {code}')


def encode(lib, png, output):
    with Image.open(png) as image:
        side = 256 if png.stem.startswith("CNN_Arm_") else 2048
        if image.size != (side, side):
            raise ValueError(f"Expected a {side}px square atlas in {png}")
        pixels = np.asarray(image.convert("RGBA"))
    normal = png.stem.endswith("_Normal")
    if normal:
        # Basis stores the two BC5 components in color and alpha.
        pixels = pixels[..., [0, 0, 0, 1]]
    emissive = png.stem.endswith("_Emissive")
    if emissive and not (np.array_equal(pixels[..., 0], pixels[..., 1]) and
                         np.array_equal(pixels[..., 0], pixels[..., 2])):
        raise ValueError(f"BC4 requires a monochrome emissive map in {png}")
    # Keep the source masters. Use the same filtered levels as the original
    # chains so the smaller output has exactly the original lower mips.
    skip = 2 if png.stem == "CNN_Poses_Emissive" else int(emissive or png.stem.endswith("_ORM"))
    data = raw_ktx2(mips(pixels, png.stem.endswith("_Diffuse") or emissive)[skip:])
    raw = (C.c_ubyte * len(data)).from_buffer(data)
    tex = C.c_void_p()
    must(lib.ktxTexture2_CreateFromMemory(raw, C.c_size_t(len(data)), 1, C.byref(tex)), "reading RGBA")
    try:
        del raw, data, pixels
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
            f"scblockformatfamily = {5 if normal else 4 if emissive else 6}\n", encoding="utf-8", newline="\n")
        print(f"Encoded {path.name} ({path.stat().st_size:,} bytes)", flush=True)
    finally:
        lib.ktxTexture2_Destroy(tex)


if __name__ == "__main__":
    import sys
    art = Path(__file__).resolve().parent
    lib = C.CDLL(str(Path(sys.argv[1]) / "blender.shared" / "ktx.dll"))
    (art.parent/'assets'/'Textures').mkdir(exist_ok=True)
    for png in art.glob("CNN_*.png"):
        encode(lib, png, art.parent / "assets" / "Textures")
