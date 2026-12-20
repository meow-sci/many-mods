"""Brings the launch complex's textures to their download sizes and shares what can be shared (art.md "Texture budget").
Run it last, after every generator (tiles, atlases, bakes, module art), with Blender (its image loader reads any PNG fast):

    blender --background --factory-startup --python surfaces/compact.py [-- --dry]

* Bring every map down to materials.map_size with a box filter in linear light and renormalise the normals.
* A map with no content (every texel the same, as flat normals, black glow and plain ORM are) is pointed at one 4 px shared
  file, Complex_Flat_<Map>_<value>.png (Complex_Flat_Normal.png for the flat normal).
* A map equal to another material's (after sizing), or listed in materials.SHARE, is pointed at that material's file.
* The pointers go to surfaces/shared.json; the files no longer used are deleted, and assets/PreGameComplex_Materials.xml is
  written again (one Texture per file, named by every material that uses it).
"""
import hashlib
import json
import struct
import sys
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import common as C  # noqa: E402
from common import materials  # noqa: E402

T = C.TEXTURES
FLAT_STD = .6 / 255


def channels(path):
    ctype = Path(path).read_bytes()[25]
    return {0: 1, 2: 3, 4: 2, 6: 4}[ctype]


def load(path):
    """PNG to float H x W x C (row 0 at the top, raw values, no colour management)."""
    img = bpy.data.images.load(str(path), check_existing=False)
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    a = px.reshape(h, w, 4)[::-1]
    c = channels(path)
    return a[..., :1] if c in (1, 2) else a[..., :c]


def shrink(a, size, which):
    f = a.shape[0] // size
    if f <= 1:
        return a
    h, w, c = a.shape
    # Match the encoder's mip filter. Averaging sRGB directly darkens thin lamps. Alpha is already linear.
    colour = which in ('Diffuse', 'Emissive')
    if colour:
        a[..., :3] = C.to_linear(a[..., :3])
    a = a[:h - h % f, :w - w % f].reshape(h // f, f, w // f, f, c).mean((1, 3))
    if colour:
        a[..., :3] = C.to_srgb(a[..., :3])
    if which == 'Normal':
        n = a[..., :3] * 2 - 1
        n /= np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)
        a = np.concatenate([n * .5 + .5, a[..., 3:]], -1)
    return a


def main():
    dry = '--dry' in sys.argv
    table, owners, write, keep = {}, {}, {}, set()
    old_table = materials.shared()
    # Count each file once, even if an earlier pass already merged several maps.
    before = sum(load_size(path) ** 2 for path in T.glob('Complex_*.png'))
    after = 0
    for name in materials.TABLE:
        for which in materials.maps(name):
            own = materials.tex_name(name, which)
            path = T / f'{own}.png'
            if (name, which) in materials.SHARE:
                table[f'{name}/{which}'] = materials.tex_name(materials.SHARE[name, which], which)
                continue
            if not path.exists():
                # Revisit aliases too. Their old owner may now reduce to a swatch or share another file.
                path = T / f'{materials.tex_file(name, which, old_table)}.png'
                if not path.exists():
                    raise FileNotFoundError(f'{name}/{which}: missing master {path}')
            a = load(path)
            size = materials.map_size(name, which)
            a = shrink(a, size, which)
            q = (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)
            # Float32 accumulation on a million copies of one value can make a plain finish appear noisy.
            # A reduced normal can carry deliberate, very slight relief even after the box filter.
            if which == 'Normal' and (name, which) in materials.SIZE:
                flat = np.all(q == q[0, 0])
            else:
                flat = a.reshape(-1, a.shape[-1]).std(0, dtype=np.float64).max() < FLAT_STD
            if flat:
                v = q.reshape(-1, q.shape[-1])[0]
                stem = 'Complex_Flat_Normal' if which == 'Normal' else f'Complex_Flat_{which}_' + ''.join(f'{x:02x}' for x in v)
                # An opaque black colour also supplies zero glow and a zero red-channel alpha mask.
                if which in ('Diffuse', 'Emissive', 'Alpha') and tuple(v) in ((0, 0, 0), (0, 0, 0, 255)):
                    stem, v = 'Complex_Flat_Diffuse_000000ff', np.array([0, 0, 0, 255], np.uint8)
                if which == 'Normal':
                    q = np.broadcast_to(np.array([128, 128, 255], np.uint8), (4, 4, 3))
                else:
                    q = np.broadcast_to(v, (4, 4, len(v)))
                table[f'{name}/{which}'] = stem
                if stem not in write and not (T / f'{stem}.png').exists():
                    write[stem] = q.astype(np.float32) / 255
                continue
            # An RGB colour samples with alpha 1. Share it with an always-on RGBA glow (Screens),
            # never with night-only emission, data maps or BC5 normals.
            kind = 'colour' if which in ('Diffuse', 'Emissive') else which
            if kind == 'colour' and q.shape[-1] == 4 and np.all(q[..., 3] == 255):
                q = q[..., :3]
            key = (kind, q.shape, hashlib.md5(q.tobytes()).digest())
            if key in owners:
                table[f'{name}/{which}'] = owners[key]
                continue
            owners[key] = own
            keep.add(own)
            after += a.shape[0] * a.shape[1]
            if path.stem != own or a.shape[0] < load_size(path):
                write[own] = a
    for stem, a in write.items():
        print('WRITE', stem, a.shape[0], 'px')
        if not dry:
            C.write_png(T / f'{stem}.png', a)
    used = keep | set(table.values())
    after += 16 * sum(stem.startswith('Complex_Flat_') for stem in used)
    for path in sorted(T.glob('Complex_*.png')):
        stem = path.stem
        if stem in used or 'Rover' in stem or stem == 'Complex_ProvingHeight':
            continue
        print('DELETE', path.name)
        if not dry:
            path.unlink()
    if not dry:
        materials.SHARED_JSON.write_text(json.dumps(dict(sorted(table.items())), indent=1) + '\n', encoding='utf-8')
        materials.xml()
    print(f'COMPACT {len(keep)} own files, {len(table)} maps shared; {before / 1e6:.1f} -> {after / 1e6:.1f} megapixels')


def load_size(path):
    with path.open('rb') as f:
        return struct.unpack_from('>I', f.read(20), 16)[0]


main()
