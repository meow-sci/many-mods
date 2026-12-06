#!/usr/bin/env python3
"""Check a mod's release ZIP against its validated stage folder and SHA-256 sidecar.

    check-release-archive.py <stage-dir> <zip>

The ZIP must hold exactly <mod-id>/<every stage file>, byte for byte, where <mod-id> is the stage
folder's name, and <zip>.sha256 must hold "<SHA256>  <zip file name>".
"""
import hashlib
from pathlib import Path
import sys
import zipfile


def check(stage, archive):
    stage, archive = Path(stage), Path(archive)
    prefix = stage.name + '/'
    expected = {prefix + path.relative_to(stage).as_posix(): path.read_bytes()
                for path in stage.rglob('*') if path.is_file()}
    if not expected:
        raise ValueError('Stage is empty')
    with zipfile.ZipFile(archive) as package:
        files = [item for item in package.infolist() if not item.is_dir()]
        names = [item.filename for item in files]
        if len(names) != len(set(names)) or set(names) != set(expected):
            raise ValueError(f'ZIP file list differs from stage: extra {sorted(set(names) - set(expected))}, '
                             f'missing {sorted(set(expected) - set(names))}')
        for item in files:
            if package.read(item) != expected[item.filename]:
                raise ValueError(f'ZIP contents differ from stage: {item.filename}')
    checksum = Path(str(archive) + '.sha256').read_text().split()
    if checksum != [hashlib.sha256(archive.read_bytes()).hexdigest().upper(), archive.name]:
        raise ValueError('ZIP checksum or sidecar file name differs')


if __name__ == '__main__':
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    check(sys.argv[1], sys.argv[2])
    print('PASS: release ZIP matches stage and checksum')
