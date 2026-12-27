"""Combine a supplied glTF skin and separate GLB Actions. Python 3.14+, Pillow."""
from compression import zstd
import json
from pathlib import Path
import struct
from xml.etree import ElementTree as ET

from PIL import Image


def texture(source, destination):
    if source.suffix.lower() != '.ktx2':
        Image.open(source).save(destination)
        return
    data = source.read_bytes()
    if data[:12] != b'\xabKTX 20\xbb\r\n\x1a\n':
        raise ValueError(source)
    fmt, _, w, h, depth, layers, faces, _, scheme = struct.unpack_from('<9I', data, 12)
    if depth or layers or faces != 1 or scheme not in (0, 2):
        raise ValueError(f"Unsupported KTX2 layout: {source}")
    offset, length, size = struct.unpack_from('<QQQ', data, 80)
    blocks = data[offset:offset+length]
    if scheme == 2:
        blocks = zstd.decompress(blocks)
    if len(blocks) != size:
        raise ValueError(source)
    codec = {131: 1, 132: 1, 133: 1, 134: 1, 145: 7, 146: 7}[fmt]
    Image.frombytes('RGBA', (w, h), blocks, 'bcn', (codec, f'BC{codec}')).save(destination)


def read(path):
    raw = path.read_bytes()
    if raw[:4] != b'glTF':
        doc = json.loads(raw)
        return doc, (path.parent / doc['buffers'][0]['uri']).read_bytes()
    length, tag = struct.unpack_from('<I4s', raw, 12)
    if tag != b'JSON' or raw[24+length:28+length] != b'BIN\0':
        raise ValueError(f'Expected two GLB chunks in {path}')
    return json.loads(raw[20:20+length]), raw[28+length:]


def combine(model, clips, target, materials):
    doc, body = read(model)
    for key in ('images', 'textures', 'materials', 'samplers'):
        doc.pop(key, None)  # material assignments come from the supplied XML
    doc.update(images=[], textures=[], materials=[])
    for name, refs in materials:
        pbr = {'metallicFactor': 0}
        mat = {'name': name, 'pbrMetallicRoughness': pbr}
        doc['materials'].append(mat)
        for channel, image in refs.items():
            if image == 'EmptyNormal':
                continue
            index = len(doc['images'])
            doc['images'].append({'uri': image + '.png'})
            doc['textures'].append({'source': index})
            ref = {'index': index}
            if channel == 'Diffuse':
                pbr['baseColorTexture'] = ref
            elif channel == 'Normal':
                mat['normalTexture'] = ref
            elif channel == 'AoRoughMetal':
                mat['occlusionTexture'] = pbr['metallicRoughnessTexture'] = ref
                pbr['metallicFactor'] = 1
        if 'Visor' in name:
            mat['alphaMode'] = 'BLEND'
            pbr['baseColorFactor'] = [1, 1, 1, .12]
    data = bytearray(body)
    indices = {n['name']: i for i, n in enumerate(doc['nodes']) if 'name' in n}
    for clip in clips:
        source, binary = read(clip)
        data.extend(bytes(-len(data) % 4))
        view_base, acc_base = len(doc['bufferViews']), len(doc['accessors'])
        for view in source['bufferViews']:
            view['byteOffset'] = view.get('byteOffset', 0) + len(data)
            doc['bufferViews'].append(view)
        data.extend(binary)
        for accessor in source['accessors']:
            accessor['bufferView'] += view_base
            doc['accessors'].append(accessor)
        for i, anim in enumerate(source['animations']):
            anim['name'] = clip.stem + (f'.{i}' if i else '')
            for sampler in anim['samplers']:
                for key in ('input', 'output'):
                    sampler[key] += acc_base
            for channel in anim['channels']:
                t = channel['target']
                name = source['nodes'][t['node']]['name']
                t['node'] = indices[name]
            doc.setdefault('animations', []).append(anim)
    doc['buffers'] = [dict(byteLength=len(data), uri=target.with_suffix('.bin').name)]
    target.with_suffix('.bin').write_bytes(data)
    target.write_text(json.dumps(doc), encoding='utf-8')


def prepare(core, out, variant=''):
    xml = ET.parse(core / 'CharacterAssets.xml')
    out.mkdir(parents=True, exist_ok=True)
    files = {e.get('Id'): core / e.get('Path') for e in xml.findall('File')}
    sources = {e.get('Id'): files[e.find('Source').get('Ref')] for e in xml.findall('GltfFile')}
    pbr = {m.get('Id'): {e.tag: e.get('Ref') for e in m} for m in xml.findall('PbrMaterial')}
    colors = xml.find(f"CharacterTextures[@Id='CharacterTextures{variant}']")
    head = colors.find('CharacterHeadMaterial').get('Ref')
    assignments = {'KittenGlb': [colors.find('CharacterEyeMaterial').get('Ref'), head,
                                 colors.find('CharacterBodyMaterial').get('Ref'), head, 'Sclera']}
    pbr['Sclera'] = {}
    for item in xml.findall('CharacterAttachment'):
        assignments[item.find('Source').get('Ref')] = [e.get('Ref') for e in item.find('Materials')]
    for key in ('KittenGlb', 'KittenMMUGlb', 'KittenHelmetGlb', 'KittenVisorGlb'):
        clips = [sources[e.get('Id')] for e in xml.findall('GltfFile')
                 if e.find('Skeleton') is not None and e.find('Skeleton').get('Ref') == key]
        if key == 'KittenGlb':
            # The older run take still ships separately from the active AnimRun reference.
            extra = sorted((core / 'Characters').glob('KSA_Cat.Anim.*.glb'))
            clips.extend(path for path in extra if path not in files.values())
        combine(sources[key], clips, out / (key + '.gltf'), [(n, pbr[n]) for n in assignments[key]])
    for t in xml.findall('Texture'):
        texture(core / t.get('Path'), out / (t.get('Id') + '.png'))
    xml.write(out / 'CharacterAssets.xml')


if __name__ == '__main__':
    import argparse
    p = argparse.ArgumentParser()
    p.add_argument('core', type=Path)
    p.add_argument('output', type=Path)
    p.add_argument('--variant', choices=['Siamese', 'Tuxedo'])
    args = p.parse_args()
    prepare(args.core, args.output, '_' + args.variant if args.variant else '')
