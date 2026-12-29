"""End-to-end check with the robot, no game assets or installation required."""
import argparse
import json
from pathlib import Path
import struct
import subprocess
from tempfile import TemporaryDirectory

from prepare import combine, read, texture, zstd

HERE = Path(__file__).resolve().parent


def tracks(path):
    with path.open('rb') as f:
        magic, count, frames, duration = struct.unpack('<4sIIf', f.read(16))
        assert (magic, frames, duration) == (b'EVA1', 151, 5.0)
        result = {}
        for _ in range(count):
            def name():
                return f.read(f.read(1)[0]).decode()
            key = name(), name()
            values = [struct.unpack('<10f', f.read(40)) for _ in range(frames)]
            assert len(set(values)) > 10 and values[0] == values[-1], key
            # Only the hips and shoulder blades slide. Preserve arm lengths
            # and the model's original scale throughout the exported loop.
            for sample in values:
                if key[0] not in {'Root_M', 'Scapula_L', 'Scapula_R'}:
                    assert max(abs(a-b) for a, b in zip(sample[:3], values[0][:3])) < .0002, key
                assert max(abs(x-1) for x in sample[7:]) < .0002, key
            result[key] = values
        assert not f.read()
        for side in ('_L', '_R'):
            for joint in ('Hip', 'Knee', 'Ankle', 'Scapula', 'Shoulder', 'Elbow', 'Wrist',
                          'IndexFinger1', 'MiddleFinger1', 'PinkyFinger1', 'ThumbFinger2'):
                assert any(bone == joint + side for bone, parent in result)
        return result


def compare(expected, actual):
    # Blender may flip a quaternion's sign or accumulate small matrix error when
    # rebuilding the complete armature instead of the lightweight robot rig.
    assert actual.keys() == expected.keys()
    for key, samples in expected.items():
        for a, b in zip(samples, actual[key]):
            assert max(abs(a[i]-b[i]) for i in (0, 1, 2, 7, 8, 9)) < .0002, key
            assert abs(sum(a[i]*b[i] for i in range(3, 7))) > .99999, key


def check(blender, temp):
    def run(*args):
        subprocess.run([blender, '-b', '--factory-startup', '--python-exit-code', '1', *args],
                       cwd=temp, check=True)

    master = HERE / 'Windmill Floss.blend'
    run(master, '-P', HERE / 'export.py', '--', 'dance.eva')
    expected = tracks(temp / 'dance.eva')
    shipped = HERE.parents[1] / 'mods/dance-party/lib/Windmill Floss.eva'
    compare(expected, tracks(shipped))

    # Recreate the two-file layout, with actual skin weights and bone channels.
    run(master, '--python-expr', "import bpy, os; bpy.ops.export_scene.gltf("
        "filepath=os.path.abspath('robot.glb'), export_format='GLB', export_frame_range=False)")
    doc, data = read(temp / 'robot.glb')
    del doc['animations']
    doc['buffers'][0]['uri'] = 'robot.bin'
    (temp / 'robot.bin').write_bytes(data)
    (temp / 'skin.gltf').write_text(json.dumps(doc))
    for fmt in (131, 145, 146):
        raw = bytes(8 if fmt == 131 else 16)
        blocks = zstd.compress(raw)
        header = bytearray(104)
        header[:12] = b'\xabKTX 20\xbb\r\n\x1a\n'
        struct.pack_into('<9I', header, 12, fmt, 1, 4, 4, 0, 0, 1, 1, 2)
        struct.pack_into('<QQQ', header, 80, 104, len(blocks), len(raw))
        (temp / 'sample.ktx2').write_bytes(header + blocks)
        texture(temp / 'sample.ktx2', temp / 'swatch.png')
    second = temp / 'second.glb'
    second.write_bytes((temp / 'robot.glb').read_bytes())
    combine(temp / 'skin.gltf', [temp / 'robot.glb', second], temp / 'KittenGlb.gltf',
            [(m['name'], {'Diffuse': 'swatch'}) for m in doc['materials']])
    (temp / 'CharacterAssets.xml').write_text('<Assets/>')
    run('-P', HERE / 'studio.py', '--', '.', 'studio.blend')
    run('studio.blend', '-P', HERE / 'export.py', '--', 'roundtrip.eva', '--action', 'robot')
    actual = tracks(temp / 'roundtrip.eva')
    compare(expected, actual)
    print(f'PASS: {len(actual)} animated joints, 151 poses each, five seconds')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('blender')
    with TemporaryDirectory() as folder:
        check(parser.parse_args().blender, Path(folder))
