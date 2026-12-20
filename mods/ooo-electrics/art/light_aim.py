"""Build stock Actuate clips. Run with Python after changing a head pivot in dims.json."""
import json
import math
from pathlib import Path
import struct


def clip(pivot):
    # KSA.KeyframeAnimationData registers an unanimated child by SubPart Key. Its animated
    # parent's world transform replaces the XML transform, including the pivot translation.
    def tilt(degrees):
        half = math.radians(degrees) / 2
        return 0, math.sin(half), 0, math.cos(half)

    # Keep the factory 10-degree downward aim. It takes two seconds to make one full
    # revolution, like the stock fixtures. Intermediate quarter-turn keys are essential:
    # quaternion interpolation between the start and end alone would take the short path.
    times = (0, .5, 1, 1.5, 2)
    rotations = [component for i in range(len(times)) for component in tilt(-10 + 90 * i)]
    payload = struct.pack('<25f', *times, *rotations)
    gltf = {
        'asset': {'version': '2.0'},
        'scene': 0, 'scenes': [{'nodes': [0]}],
        'nodes': [{'name': 'Hinge', 'translation': pivot, 'children': [1]}, {'name': 'Head'}],
        'animations': [{
            'samplers': [{'input': 0, 'output': 1, 'interpolation': 'LINEAR'}],
            'channels': [{'sampler': 0, 'target': {'node': 0, 'path': 'rotation'}}],
        }],
        'accessors': [
            {'bufferView': 0, 'componentType': 5126, 'count': len(times), 'type': 'SCALAR', 'min': [0], 'max': [2]},
            {'bufferView': 1, 'componentType': 5126, 'count': len(times), 'type': 'VEC4'},
        ],
        'bufferViews': [{'buffer': 0, 'byteLength': 4 * len(times)},
                        {'buffer': 0, 'byteOffset': 4 * len(times), 'byteLength': 4 * len(rotations)}],
        'buffers': [{'byteLength': len(payload)}],
    }
    doc = json.dumps(gltf, separators=(',', ':')).encode('ascii')
    doc += b' ' * (-len(doc) % 4)
    chunks = struct.pack('<I4s', len(doc), b'JSON') + doc + struct.pack('<I4s', len(payload), b'BIN\0') + payload
    return struct.pack('<4sII', b'glTF', 2, 12 + len(chunks)) + chunks


if __name__ == '__main__':
    art = Path(__file__).resolve().parent
    animations = art.parent / 'assets/Animations'
    animations.mkdir(exist_ok=True)
    for name, part in json.loads((art / 'dims.json').read_text())['parts'].items():
        if part.get('family') == 'light' and 'headSize' in part:
            (animations / f'{name}.glb').write_bytes(clip(part['subparts'][1]['pivot']))
