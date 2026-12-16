"""Block compression for the complex's textures: PNG in, KTX2 out (BC7 for colour, ORM and emissive, BC5 for normals,
BC4 for alpha), with the full mip chain in the file. Pure numpy, no external encoder.

    python compress.py [PNG ...] [--out DIR] [--check]       (Blender's Python has numpy: see make.ps1)
    python compress.py --test                                 # a small test pair into out/compress-test/

What the game does with it (read in the decompiled game, `KSA/TextureReference.cs`, `RenderCore/TextureAsset.cs`,
`RenderCore/SimpleVkTexture.cs`, `Brutal.TextureApi/TextureLoader.cs`, `Brutal.TextureApi.Ktx/Loader.cs`):

- A texture's file extension picks the loader: .ktx/.ktx2 go to libktx, .png/.jpg/.tga to stb, .dds to gli. So a
  `<Diffuse Path="Complex_X_Diffuse.ktx2"/>` is legal wherever a PNG is.
- A KTX2 that is not supercompressed is uploaded in its own VkFormat (BC1..BC7 all have VkFormat values). A Basis
  supercompressed one is transcoded at load to the format a sidecar `<name>.toml` asks for (`scblockformatfamily`),
  and to plain RGBA32 when there is none: so we write plain BC, not Basis.
- Block-compressed images are never mip-mapped by the game (`FillMipChain` only for uncompressed); the file must carry
  every level, which this tool writes, smallest last in the level index and smallest first in the file, as KTX2 wants.
- The static object shader turns the diffuse from gamma to linear by hand, so colour is stored as UNORM (vkFormat 145),
  never _SRGB, or it would be linearised twice. Normals use only .rg (z rebuilt), so BC5 (141) loses nothing; alpha
  uses .r, so BC4 (139).

Sizes, 2048 square with mips: RGBA8 PNG decoded 22.4 MB of video memory; BC7 5.6 MB; BC5 5.6 MB; BC4 2.8 MB.
Not verified in the game by this tool (no game run here): see docs/complex/art.md, "Texture compression".
"""
import argparse
import struct
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE / 'surfaces'))

VK = {'BC4': 139, 'BC5': 141, 'BC7': 145}
WEIGHTS4 = np.array([0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64], np.int32)


# -- blocks ------------------------------------------------------------------------------------------------------------------------
def blocks(img):
    """H x W x C uint8/float -> (N, 16, C) in raster order of blocks and of texels inside a block."""
    h, w, c = img.shape
    b = img.reshape(h // 4, 4, w // 4, 4, c).transpose(0, 2, 1, 3, 4)
    return b.reshape(-1, 16, c)


def unblocks(b, h, w):
    c = b.shape[-1]
    return b.reshape(h // 4, w // 4, 4, 4, c).transpose(0, 2, 1, 3, 4).reshape(h, w, c)


class Bits:
    """Little-endian bit writer over N 128-bit (or 64-bit) blocks, held as two uint64 words."""

    def __init__(self, n, words=2):
        self.w = np.zeros((n, words), np.uint64)
        self.pos = 0

    def put(self, values, nbits):
        v = np.asarray(values).astype(np.uint64) & np.uint64((1 << nbits) - 1)
        i, o = divmod(self.pos, 64)
        self.w[:, i] |= v << np.uint64(o)
        if o + nbits > 64:
            self.w[:, i + 1] |= v >> np.uint64(64 - o)
        self.pos += nbits

    def bytes(self):
        return self.w.astype('<u8').tobytes()


class Reader:
    def __init__(self, data, words=2):
        self.w = np.frombuffer(data, '<u8').reshape(-1, words)
        self.pos = 0

    def get(self, nbits):
        i, o = divmod(self.pos, 64)
        v = self.w[:, i] >> np.uint64(o)
        if o + nbits > 64:
            v |= self.w[:, i + 1] << np.uint64(64 - o)
        self.pos += nbits
        return (v & np.uint64((1 << nbits) - 1)).astype(np.int32)


# -- BC7 mode 6: one subset, RGBA 7.7.7.7 endpoints with a p-bit each, 4-bit indices ------------------------------------------------
def _axis(px):
    mean = px.mean(1)
    d = px - mean[:, None]
    cov = np.einsum('nki,nkj->nij', d, d)
    v = np.ones((px.shape[0], px.shape[2]), np.float32)
    for _ in range(8):
        v = np.einsum('nij,nj->ni', cov, v)
        v /= np.maximum(np.linalg.norm(v, axis=1, keepdims=True), 1e-9)
    return mean, v


def _quant_endpoint(e):
    """Best (7-bit, p-bit) for each endpoint (N, 4) -> values (N, 4) 0..255, c7 (N, 4), p (N,)."""
    best = None
    for p in (0, 1):
        c7 = np.clip(np.round((e - p) / 2), 0, 127).astype(np.int32)
        val = c7 * 2 + p
        err = ((val - e) ** 2).sum(1)
        if best is None:
            best = [val, c7, np.full(len(e), p, np.int32), err]
        else:
            m = err < best[3]
            best[0][m], best[1][m], best[2][m], best[3][m] = val[m], c7[m], p, err[m]
    return best[0], best[1], best[2]


def _palette(v0, v1):
    return ((64 - WEIGHTS4)[None, :, None] * v0[:, None] + WEIGHTS4[None, :, None] * v1[:, None] + 32) >> 6


def _nearest(px, pal):
    d = ((px[:, :, None, :] - pal[:, None, :, :].astype(np.float32)) ** 2).sum(-1)
    return d.argmin(-1).astype(np.int32)


def bc7_encode(img, refine=2):
    """img H x W x 4 uint8 -> BC7 mode 6 blocks (bytes)."""
    px = blocks(img.astype(np.float32))
    n = px.shape[0]
    mean, axis = _axis(px)
    t = np.einsum('nki,ni->nk', px - mean[:, None], axis)
    e0 = np.clip(mean + t.min(1)[:, None] * axis, 0, 255)
    e1 = np.clip(mean + t.max(1)[:, None] * axis, 0, 255)
    for it in range(refine + 1):
        v0, c0, p0 = _quant_endpoint(e0)
        v1, c1, p1 = _quant_endpoint(e1)
        pal = _palette(v0, v1)
        idx = _nearest(px, pal)
        if it == refine:
            break
        # least squares refit of the endpoints for the chosen weights
        w = WEIGHTS4[idx].astype(np.float32) / 64
        a, b = 1 - w, w
        aa, ab, bb = (a * a).sum(1), (a * b).sum(1), (b * b).sum(1)
        ax, bx = np.einsum('nk,nkc->nc', a, px), np.einsum('nk,nkc->nc', b, px)
        det = aa * bb - ab * ab
        ok = np.abs(det) > 1e-6
        ne0 = (bb[:, None] * ax - ab[:, None] * bx) / np.where(ok, det, 1)[:, None]
        ne1 = (aa[:, None] * bx - ab[:, None] * ax) / np.where(ok, det, 1)[:, None]
        e0 = np.where(ok[:, None], np.clip(ne0, 0, 255), e0)
        e1 = np.where(ok[:, None], np.clip(ne1, 0, 255), e1)
    # the anchor (texel 0) index must have its top bit clear: swap the endpoints where it does not
    sw = idx[:, 0] >= 8
    c0[sw], c1[sw] = c1[sw].copy(), c0[sw].copy()
    p0[sw], p1[sw] = p1[sw].copy(), p0[sw].copy()
    idx[sw] = 15 - idx[sw]
    bits = Bits(n)
    bits.put(np.full(n, 1 << 6), 7)
    for ch in range(4):
        bits.put(c0[:, ch], 7)
        bits.put(c1[:, ch], 7)
    bits.put(p0, 1)
    bits.put(p1, 1)
    bits.put(idx[:, 0], 3)
    for k in range(1, 16):
        bits.put(idx[:, k], 4)
    return bits.bytes()


def bc7_decode_mode6(data, h, w):
    r = Reader(data)
    mode = r.get(7)
    assert (mode == 64).all(), 'only mode 6 blocks'
    c = np.zeros((len(mode), 2, 4), np.int32)
    for ch in range(4):
        c[:, 0, ch] = r.get(7)
        c[:, 1, ch] = r.get(7)
    p0, p1 = r.get(1), r.get(1)
    v0, v1 = c[:, 0] * 2 + p0[:, None], c[:, 1] * 2 + p1[:, None]
    idx = np.stack([r.get(3)] + [r.get(4) for _ in range(15)], 1)
    pal = _palette(v0, v1)
    out = np.take_along_axis(pal, idx[:, :, None].repeat(4, 2), 1)
    return unblocks(out, h, w).astype(np.uint8)


# -- BC4 / BC5 ---------------------------------------------------------------------------------------------------------------------------
def bc4_encode(chan):
    """chan H x W uint8 -> BC4 UNORM blocks (8 bytes each), eight-value mode, endpoints refined by a search."""
    px = blocks(chan[..., None].astype(np.float32))[..., 0]
    n = px.shape[0]
    hi, lo = px.max(1), px.min(1)
    best_err = np.full(n, np.inf)
    best = None
    for dh, dl in ((0, 0), (-1, 1), (-2, 2), (1, -1)):
        r0 = np.clip(np.round(hi + dh), 0, 255)
        r1 = np.clip(np.round(lo + dl), 0, 255)
        r1 = np.minimum(r1, r0 - 1)
        r0 = np.where(r1 < 0, 1, r0)
        r1 = np.maximum(r1, 0)
        pal = np.stack([r0, r1] + [((7 - k) * r0 + k * r1) / 7 for k in range(1, 7)], 1)
        pal = np.floor(pal + .5)
        d = (px[:, :, None] - pal[:, None, :]) ** 2
        idx = d.argmin(-1)
        err = d.min(-1).sum(1)
        m = err < best_err
        best_err = np.where(m, err, best_err)
        if best is None:
            best = [r0.copy(), r1.copy(), idx.copy()]
        else:
            best[0][m], best[1][m], best[2][m] = r0[m], r1[m], idx[m]
    bits = Bits(n, 1)
    bits.put(best[0].astype(np.int64), 8)
    bits.put(best[1].astype(np.int64), 8)
    for k in range(16):
        bits.put(best[2][:, k], 3)
    return bits.bytes()


def bc4_decode(data, h, w):
    r = Reader(data, 1)
    r0, r1 = r.get(8).astype(np.float32), r.get(8).astype(np.float32)
    idx = np.stack([r.get(3) for _ in range(16)], 1)
    pal = np.stack([r0, r1] + [((7 - k) * r0 + k * r1) / 7 for k in range(1, 7)], 1)
    six = r0 <= r1
    if six.any():
        p6 = np.stack([r0, r1] + [((5 - k) * r0 + k * r1) / 5 for k in range(1, 5)] + [np.zeros_like(r0), np.full_like(r0, 255)], 1)
        pal[six] = p6[six]
    out = np.take_along_axis(np.floor(pal + .5), idx, 1)
    return unblocks(out[..., None], h, w)[..., 0].astype(np.uint8)


def bc5_encode(img):
    a = np.frombuffer(bc4_encode(img[..., 0]), '<u8')
    b = np.frombuffer(bc4_encode(img[..., 1]), '<u8')
    return np.stack([a, b], 1).tobytes()


def bc5_decode(data, h, w):
    words = np.frombuffer(data, '<u8').reshape(-1, 2)
    return np.stack([bc4_decode(words[:, 0].tobytes(), h, w), bc4_decode(words[:, 1].tobytes(), h, w)], -1)


# -- mips and KTX2 ------------------------------------------------------------------------------------------------------------------------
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


def dfd(kind):
    model = {'BC4': 131, 'BC5': 132, 'BC7': 134}[kind]
    plane = {'BC4': 8, 'BC5': 16, 'BC7': 16}[kind]
    samples = {'BC4': [(0, 63, 0)], 'BC5': [(0, 63, 0), (64, 63, 1)], 'BC7': [(0, 127, 0)]}[kind]
    block = struct.pack('<IHH', 0, 2, 24 + 16 * len(samples))
    block += struct.pack('<BBBB', model, 1, 1, 0)                 # BT.709 primaries, linear transfer (UNORM), straight alpha
    block += struct.pack('<BBBB', 3, 3, 0, 0)
    block += struct.pack('<8B', plane, 0, 0, 0, 0, 0, 0, 0)
    for off, length, chan in samples:
        block += struct.pack('<HBB4BII', off, length, chan, 0, 0, 0, 0, 0, 0xFFFFFFFF)
    return struct.pack('<I', 4 + len(block)) + block


def write_ktx2(path, kind, levels, width, height):
    """levels: list of encoded byte strings, level 0 (largest) first."""
    n = len(levels)
    head = 12 + 4 * 9 + 4 * 4 + 8 * 2
    index_len = 24 * n
    d = dfd(kind)
    dfd_off = head + index_len
    pos = dfd_off + len(d)
    order = list(range(n - 1, -1, -1))                            # smallest level first in the file
    offsets = [0] * n
    body = b''
    for lv in order:
        pad = (-pos) % 16
        body += b'\0' * pad
        pos += pad
        offsets[lv] = pos
        body += levels[lv]
        pos += len(levels[lv])
    out = b'\xabKTX 20\xbb\r\n\x1a\n'
    out += struct.pack('<9I', VK[kind], 1, width, height, 0, 0, 1, n, 0)
    out += struct.pack('<4I2Q', dfd_off, len(d), 0, 0, 0, 0)
    for lv in range(n):
        out += struct.pack('<3Q', offsets[lv], len(levels[lv]), 0)
    out += d + body
    Path(path).write_bytes(out)
    return len(out)


def read_ktx2(path):
    data = Path(path).read_bytes()
    assert data[:12] == b'\xabKTX 20\xbb\r\n\x1a\n'
    vk, _, w, h, _, _, _, n, sc = struct.unpack_from('<9I', data, 12)
    lv = [struct.unpack_from('<3Q', data, 80 + 24 * i) for i in range(n)]
    return vk, w, h, [data[o:o + ln] for o, ln, _ in lv]


# -- per map ----------------------------------------------------------------------------------------------------------------------------
def kind_for(name):
    if name.endswith('_Normal'):
        return 'BC5'
    if name.endswith('_Alpha'):
        return 'BC4'
    return 'BC7'


def compress(png, out_dir, check=False):
    import common as C
    name = Path(png).stem
    img = np.clip(np.round(C.read_png(png) * 255), 0, 255).astype(np.uint8)
    if img.ndim == 2:
        img = img[..., None]
    h, w = img.shape[:2]
    kind = kind_for(name)
    if kind == 'BC7':
        if img.shape[2] == 3:
            img = np.concatenate([img, np.full((h, w, 1), 255, np.uint8)], -1)
        chain = mips(img, linear_rgb=name.endswith(('_Diffuse', '_Emissive')))
        enc = [bc7_encode(m) for m in chain]
    elif kind == 'BC5':
        chain = mips(img[..., :2], False)
        enc = [bc5_encode(m) for m in chain]
    else:
        chain = mips(img[..., :1], False)
        enc = [bc4_encode(m[..., 0]) for m in chain]
    path = Path(out_dir) / f'{name}.ktx2'
    size = write_ktx2(path, kind, enc, w, h)
    report = dict(name=name, kind=kind, ktx2=size, png=Path(png).stat().st_size, vram_rgba8=int(h * w * 4 * 4 / 3),
                  vram_bc=sum(len(e) for e in enc))
    if check:
        _, _, _, lv = read_ktx2(path)
        if kind == 'BC7':
            dec = bc7_decode_mode6(lv[0], h, w).astype(np.float32)
            ref = img.astype(np.float32)
        elif kind == 'BC5':
            dec = bc5_decode(lv[0], h, w).astype(np.float32)
            ref = img[..., :2].astype(np.float32)
        else:
            dec = bc4_decode(lv[0], h, w)[..., None].astype(np.float32)
            ref = img[..., :1].astype(np.float32)
        mse = ((dec - ref) ** 2).mean()
        report['psnr'] = 10 * np.log10(255 ** 2 / max(mse, 1e-9))
        report['decoded'] = dec
    return report


def main():
    a = argparse.ArgumentParser()
    a.add_argument('pngs', nargs='*')
    a.add_argument('--out', default='')
    a.add_argument('--check', action='store_true')
    a.add_argument('--test', action='store_true', help='a small test pair (one tiling material, one atlas) into out/compress-test')
    a = a.parse_args()
    import common as C
    pngs = a.pngs
    out = Path(a.out) if a.out else C.TEXTURES
    if a.test:
        out = HERE / 'out' / 'compress-test'
        pngs = [str(C.TEXTURES / f'Complex_{n}.png') for n in ('Terrazzo_Diffuse', 'Terrazzo_Normal', 'Terrazzo_ORM',
                                                                 'Signs_Diffuse', 'Foliage_Alpha')]
        a.check = True
    out.mkdir(parents=True, exist_ok=True)
    for p in pngs:
        r = compress(p, out, a.check)
        line = (f"{r['name']}: {r['kind']} ktx2 {r['ktx2'] / 1e6:.2f} MB (png {r['png'] / 1e6:.2f} MB), video memory "
                f"{r['vram_bc'] / 1e6:.2f} MB against {r['vram_rgba8'] / 1e6:.2f} MB as RGBA8")
        if 'psnr' in r:
            line += f", PSNR {r['psnr']:.1f} dB"
            dec = r['decoded']
            if dec.shape[2] == 2:
                dec = np.concatenate([dec, np.full(dec.shape[:2] + (1,), 255.)], -1)
            C.write_png(out / f"{r['name']}.decoded.png", np.clip(dec / 255, 0, 1)[..., :max(1, min(4, dec.shape[2]))]
                        if dec.shape[2] != 1 else dec[..., 0] / 255)
        print(line, flush=True)


if __name__ == '__main__':
    main()
