#!/usr/bin/env python3
"""Stamp a mod's project <Version> and mod.toml version together (CI checkout only, never committed).

    stamp-release-version.py <version> <entry.csproj> <mod.toml>
"""
from pathlib import Path
import re
import sys

VERSION_PATTERN = r'[1-9][0-9]*\.[1-9][0-9]*\.0(?:-beta)?'


def stamp(version, project, manifest):
    if not re.fullmatch(VERSION_PATTERN, version):
        raise ValueError('Expected MAJOR.RUN.0 or MAJOR.RUN.0-beta')
    replacements = []
    for path, pattern, replacement in (
        (Path(project), r'<Version>[^<]+</Version>', f'<Version>{version}</Version>'),
        (Path(manifest), r'(?m)^version\s*=\s*"[^"\n]+"\s*$', f'version = "{version}"'),
    ):
        contents, count = re.subn(pattern, replacement, path.read_text())
        if count != 1:
            raise ValueError(f'{path}: expected exactly one version, found {count}')
        replacements.append((path, contents))
    # Validate both before writing either, so a failure never leaves them disagreeing.
    for path, contents in replacements:
        path.write_text(contents)


if __name__ == '__main__':
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    stamp(*sys.argv[1:])
