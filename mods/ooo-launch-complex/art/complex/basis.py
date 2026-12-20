"""Small textures for the download: PNG in, Basis Universal KTX2 out, with the full mip chain, encoded by the libktx that comes
with Blender (no other tool needed).

    blender's python basis.py [PNG ...] --out DIR [--mode auto|etc1s|uastc] [--quality N] [--size MAX] [--check]

The game transcodes a Basis KTX2 at load to what the sidecar `<name>.toml` asks for (`scblockformatfamily`);
without the sidecar it becomes RGBA32 and costs four to eight times the video memory. Every .ktx2 gets its .toml.

ETC1S files are a third of the size of UASTC, but store a block's colour in 5 bits per channel: fine grain hides that, smooth pale
surfaces (cast concrete) get faint pink and green clouds. So diffuse maps get a little random offset per 4 x 4 block and channel
first: neighbouring blocks then round up and down in turn and the mean stays true (0.2 instead of 1.6 of 255 over 128 pixels).
Mode auto also measures how far the means of 32 pixel squares move and takes UASTC for a texture where that would still show.

    blender's python basis.py --all [--jobs 8]

converts every PNG master in art/textures whose content or settings changed since the last time into assets/Textures (the list is
art/textures/encoded.json) and removes outputs without a master. tools/check-stage.py fails when a master was not converted.
"""
import argparse
import ctypes as C
import hashlib
import json
import os
import struct
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
ART = Path(os.environ.get('KSA_ROVER_ART_ROOT', HERE.parent)).resolve()
MASTERS, OUT = ART / 'textures', ART.parent / 'assets' / 'Textures'
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE / 'surfaces'))
import common  # noqa: E402  (read_png)

BC1, BC4, BC5, BC7, RGBA32 = 2, 4, 5, 6, 13

# These opaque ETC1S maps were checked against the BC7 transcode at every mip. BC1 keeps their
# full texel density in half the bytes. New art, UASTC, sign colours, cutout masks and glow stay on BC7.
BC1_DIFFUSE = {
    'AdminCarpet', 'Asphalt', 'Ballast', 'CarpetTile', 'CastConcrete', 'CeilingPanel', 'CrewMachines', 'CrewWater',
    'Dish', 'DishCabin', 'DishMachinery', 'DishReflector', 'DishSteel', 'DishTower', 'EpoxyFloor',
    'Firebrick', 'FloorConcrete', 'Foliage', 'Glass', 'Grating', 'GreySteel', 'Grounds', 'Kerb', 'Lawn',
    'NetGlass', 'OakSlats', 'Pad', 'PadConcrete', 'PaintedWall', 'Paver', 'Proving', 'RailHead',
    'RailSteel', 'Railway', 'RedSand', 'VabCranes', 'VabMachines', 'WhiteSteel',
}
BC1_ORM = {
    'Asphalt', 'Ballast', 'CarpetTile', 'Cart', 'CastConcrete', 'CeilingPanel', 'DishCabin',
    'DishMachinery', 'DishReflector', 'DishSteel', 'Firebrick', 'FloorConcrete', 'Foliage',
    'GreySteel', 'Grounds', 'Kerb', 'Lawn', 'McDeans', 'NetGlass', 'Pad', 'PadConcrete', 'PadDecals',
    'PaintedWall', 'Paver', 'Props', 'RailSteel', 'RedSand', 'Screens', 'VabCranes', 'VabDecals',
}


def block_format(name, scheme):
    if name.endswith('_Normal'):
        return BC5
    if name.startswith('Complex_') and scheme == 1:  # KTX_SS_BASIS_LZ (ETC1S)
        surface, _, channel = name.removeprefix('Complex_').rpartition('_')
        if (channel == 'Diffuse' and surface in BC1_DIFFUSE) or (channel == 'ORM' and surface in BC1_ORM):
            return BC1
        if channel == 'Alpha' and surface in ('Glass', 'CrewWater'):
            return BC4  # StaticObject.frag samples red only. Keep sharp masks on their original format.
    return BC7


def sidecar(path):
    """Refresh the transcode target independently of the Basis payload. Return full-resolution block bytes."""
    with path.open('rb') as f:
        width, height, _, _, _, levels, scheme = struct.unpack_from('<7I', f.read(48), 20)
    target = block_format(path.stem, scheme)
    manifest = path.with_suffix('.toml')
    text = f'scblockformatfamily = {target}\n'
    if not manifest.exists() or manifest.read_text(encoding='utf-8') != text:
        manifest.write_text(text, encoding='utf-8', newline='\n')
    block = 8 if target in (BC1, BC4) else 16
    return sum(block * ((max(1, width >> i) + 3) // 4) * ((max(1, height >> i) + 3) // 4) for i in range(levels))


class Params(C.Structure):
    _fields_ = [('structSize', C.c_uint32), ('uastc', C.c_bool), ('verbose', C.c_bool), ('noSSE', C.c_bool), ('threadCount', C.c_uint32),
                ('compressionLevel', C.c_uint32), ('qualityLevel', C.c_uint32), ('maxEndpoints', C.c_uint32),
                ('endpointRDOThreshold', C.c_float), ('maxSelectors', C.c_uint32), ('selectorRDOThreshold', C.c_float),
                ('inputSwizzle', C.c_char * 4), ('normalMap', C.c_bool), ('separateRGToRGB_A', C.c_bool), ('preSwizzle', C.c_bool),
                ('noEndpointRDO', C.c_bool), ('noSelectorRDO', C.c_bool), ('uastcFlags', C.c_uint32), ('uastcRDO', C.c_bool),
                ('uastcRDOQualityScalar', C.c_float), ('uastcRDODictSize', C.c_uint32), ('uastcRDOMaxSmoothBlockErrorScale', C.c_float),
                ('uastcRDOMaxSmoothBlockStdDev', C.c_float), ('uastcRDODontFavorSimplerModes', C.c_bool),
                ('uastcRDONoMultithreading', C.c_bool)]


def library():
    here = Path(sys.executable).resolve()
    tries = [Path(os.environ['KTX_DLL'])] if 'KTX_DLL' in os.environ else []
    tries += [p / 'blender.shared' / 'ktx.dll' for p in here.parents]
    for p in tries:
        if p.exists():
            lib = C.CDLL(str(p))
            lib.ktxTexture_GetData.restype = C.c_void_p
            lib.ktxTexture_GetDataSize.restype = C.c_size_t
            return lib
    raise SystemExit("libktx not found: run with Blender's python, or set KTX_DLL")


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


def load(png):
    img = np.clip(np.round(common.read_png(png) * 255), 0, 255).astype(np.uint8)
    if img.ndim == 2:
        img = img[..., None]
    if img.shape[2] == 1:
        img = np.repeat(img, 3, -1)
    if img.shape[2] == 3:
        img = np.concatenate([img, np.full((*img.shape[:2], 1), 255, np.uint8)], -1)
    return img


def drift(dec, ref, n=32):
    """How far the colour of 32 x 32 pixel squares moves (0 to 255), the 95th percentile: what the eye sees as blotches."""
    h, w, c = ref.shape
    n = min(n, h, w)
    d = (dec.astype(np.float32) - ref).reshape(h // n, n, w // n, n, c).mean((1, 3))
    return float(np.percentile(np.abs(d).max(-1), 95))


LIMIT = {'_Diffuse': 1.6, '_Normal': 1.5}                    # other maps: 6
DITHER = 8
SETTINGS = 'etc1s-224 dither-8 uastc-40'                     # part of the key in encoded.json: change it when the encoding changes


def encode_auto(png, out_dir, quality=None, size=0, lib=None):
    rep = encode(png, out_dir, 'etc1s', quality, size, True, lib)
    limit = next((v for k, v in LIMIT.items() if rep['name'].endswith(k)), 6)
    if rep['drift'] > limit:
        first = rep
        rep = encode(png, out_dir, 'uastc', 40, size, True, lib)
        rep['etc1s'] = (first['ktx2'], first['drift'])
    return rep


def encode(png, out_dir, mode=None, quality=None, size=0, check=False, lib=None):
    lib = lib or library()
    name = Path(png).stem
    normal = name.endswith('_Normal')
    mode = mode or ('uastc' if normal else 'etc1s')
    img = load(png)
    colour = name.endswith(('_Diffuse', '_Emissive'))
    if normal:
        img = img[..., [0, 0, 0, 1]]                   # BC5 takes Basis' colour as red and its alpha as green; the game rebuilds z
    chain = mips(img, colour)
    while size and max(chain[0].shape[:2]) > size:
        chain = chain[1:]
    clean = chain
    if mode == 'etc1s' and name.endswith('_Diffuse'):
        rng = np.random.default_rng(1)
        chain = [c.copy() for c in chain]
        for c in chain:
            h, w = c.shape[:2]
            if min(h, w) >= 16:
                d = np.repeat(np.repeat((rng.random((h // 4, w // 4, 3)) - .5) * DITHER, 4, 0), 4, 1)
                c[..., :3] = np.clip(np.round(c[..., :3] + d), 0, 255)
    data = raw_ktx2(chain)
    tex = C.c_void_p()
    must(lib.ktxTexture2_CreateFromMemory(data, C.c_size_t(len(data)), 1, C.byref(tex)), 'reading the raw image')
    p = Params()
    p.structSize = C.sizeof(Params)
    p.threadCount = os.cpu_count() or 8
    if mode == 'etc1s':
        p.compressionLevel = 2
        p.qualityLevel = quality or 224
    else:
        p.uastc = True
        p.uastcFlags = 2
        p.uastcRDO = True
        p.uastcRDOQualityScalar = (quality or 20) / 10
        p.uastcRDODictSize = 8192
    must(lib.ktxTexture2_CompressBasisEx(tex, C.byref(p)), 'Basis encoding')
    if mode == 'uastc':
        must(lib.ktxTexture2_DeflateZstd(tex, 20), 'zstd')
    Path(out_dir).mkdir(parents=True, exist_ok=True)
    path = Path(out_dir) / f'{name}.ktx2'
    must(lib.ktxTexture2_WriteToNamedFile(tex, str(path).encode()), 'writing')
    sidecar(path)
    report = dict(name=name, mode=mode, png=Path(png).stat().st_size, ktx2=path.stat().st_size, side=chain[0].shape[0])
    if check:
        t2 = C.c_void_p()
        must(lib.ktxTexture2_CreateFromNamedFile(str(path).encode(), 1, C.byref(t2)), 'reading back')
        must(lib.ktxTexture2_TranscodeBasis(t2, RGBA32, 0), 'transcoding')
        raw = C.string_at(lib.ktxTexture_GetData(t2), lib.ktxTexture_GetDataSize(t2))
        h, w = chain[0].shape[:2]
        dec = np.frombuffer(raw[-h * w * 4:], np.uint8).reshape(h, w, 4)
        ch = [0, 3] if normal else [0, 1, 2]
        mse = ((dec[..., ch].astype(np.float32) - clean[0][..., ch]) ** 2).mean()
        report['psnr'] = round(float(10 * np.log10(255 ** 2 / max(mse, 1e-9))), 1)
        report['drift'] = round(drift(dec[..., ch], clean[0][..., ch]), 2)
        lib.ktxTexture2_Destroy(t2)
    lib.ktxTexture2_Destroy(tex)
    return report


def ship_settings(texture_prefix=None):
    """Read per-channel size and optional UASTC quality for an asset atlas."""
    if not os.environ.get('KSA_ROVER_ART_ROOT'):
        return {}, {}
    sys.path.insert(0, str(HERE.parents[2] / 'ooo-rovers' / 'art'))
    import spec
    sizes, qualities = {}, {}
    for atlas, params in spec.load()['sets'].items():
        roles = (*spec.MAPS, 'Emissive') if params.get('emissive') else spec.MAPS
        for role, size in params.get('ship', {}).items():
            if role not in roles or type(size) is not int or not 4 <= size <= params['size'] or size & (size - 1):
                raise ValueError(f'Invalid ship limit for {atlas} {role}: {size}')
            name = f'{texture_prefix}{atlas}_{role}' if texture_prefix is not None else spec.texture_name(atlas, role)
            sizes[name] = size
        for role, quality in params.get('uastc', {}).items():
            if role not in roles or type(quality) is not int or quality < 1:
                raise ValueError(f'Invalid UASTC quality for {atlas} {role}: {quality}')
            name = f'{texture_prefix}{atlas}_{role}' if texture_prefix is not None else spec.texture_name(atlas, role)
            qualities[name] = quality
    return sizes, qualities


def key(png, size=0, uastc=0):
    suffix = f' size-{size}' if size else ''
    override = f' force-uastc-{uastc}' if uastc else ''
    return hashlib.sha256(Path(png).read_bytes()).hexdigest()[:20] + ' ' + SETTINGS + override + suffix


def convert_all(jobs, texture_prefix=None):
    book = MASTERS / 'encoded.json'
    old = json.loads(book.read_text(encoding='utf-8')) if book.exists() else {}
    pngs = {p.stem: p for p in sorted(MASTERS.glob('*.png'))}
    sizes, qualities = ship_settings(texture_prefix)
    new = {n: key(p, sizes.get(n, 0), qualities.get(n, 0)) for n, p in pngs.items()}
    todo = [pngs[n] for n in pngs if old.get(n) != new[n] or not (OUT / f'{n}.ktx2').exists()]
    for n in set(old) - set(new):
        for ext in ('.ktx2', '.toml'):
            (OUT / f'{n}{ext}').unlink(missing_ok=True)
        print('removed', n)

    def convert(p):
        args = [sys.executable, __file__, str(p), '--out', str(OUT), '--size', str(sizes.get(p.stem, 0))]
        if p.stem in qualities:
            args += ['--mode', 'uastc', '--quality', str(qualities[p.stem])]
        return subprocess.run(args, capture_output=True, text=True)

    with ThreadPoolExecutor(jobs) as pool:
        runs = pool.map(convert, todo)
        for p, done in zip(todo, runs):
            print((done.stdout or done.stderr).strip(), flush=True)
            if done.returncode:
                raise SystemExit(f'{p.name} failed')
    resident = {n: sidecar(OUT / f'{n}.ktx2') for n in pngs}
    rover_root = bool(os.environ.get('KSA_ROVER_ART_ROOT'))
    label = 'Rover' if rover_root else 'Complex'
    site = [size for n, size in resident.items() if rover_root or n.startswith('Complex_')]
    print(f'{label}: {len(site)} textures, {sum(site) / 2**20:.2f} MiB in BC blocks at full resolution including stored mips')
    book.write_text(json.dumps(new, indent=1) + '\n', encoding='utf-8', newline='\n')
    print(len(todo), 'converted,', len(pngs), 'textures,', round(sum((OUT / f'{n}.ktx2').stat().st_size for n in pngs) / 1e6, 1), 'MB')


def main():
    a = argparse.ArgumentParser()
    a.add_argument('pngs', nargs='*')
    a.add_argument('--all', action='store_true')
    a.add_argument('--texture-prefix', help='Use this master filename prefix with the per-atlas ship limits.')
    a.add_argument('--jobs', type=int, default=8)
    a.add_argument('--out', default=str(OUT))
    a.add_argument('--mode', default='auto')
    a.add_argument('--quality', type=int)
    a.add_argument('--size', type=int, default=0)
    a.add_argument('--check', action='store_true')
    o = a.parse_args()
    if o.all:
        return convert_all(o.jobs, o.texture_prefix)
    lib = library()
    for png in o.pngs:
        rep = (encode_auto(png, o.out, o.quality, o.size, lib) if o.mode == 'auto' else
               encode(png, o.out, o.mode, o.quality, o.size, o.check, lib))
        print(json.dumps(rep), flush=True)


if __name__ == '__main__':
    main()
