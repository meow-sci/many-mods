#!/usr/bin/env python3
"""Cut everything: exact shapes, damaged meshes, old saves, the vendored car models and, locally, the whole game.

Usage: python3 mods/purr2d2/tools/check_slices.py
   or: python3 mods/purr2d2/tools/check_slices.py --time "/path/to/Kitten Space Agency/Content/Core"
Any folder with a mod's *Assets.xml and Meshes/*.glb works. Game assets are only read.
"""
import argparse
import json
from pathlib import Path
import sys

from validate import DEFAULT_SOURCE, SLICE_SOURCES, _run_managed_project


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('content', nargs='*', type=Path, help='more content folders to cut, such as the installed Content/Core')
    parser.add_argument('--time', action='store_true', help='also measure the calculation of each part')
    parser.add_argument('--rounds', type=int, default=4, help='random variations of the damaged meshes (default: 4)')
    args = parser.parse_args()
    for folder in args.content:
        if not any(folder.glob('*Assets.xml')):
            parser.error(f'{folder} has no *Assets.xml')
    fixtures = DEFAULT_SOURCE / 'tests/fixtures'
    arguments = [str(p.resolve()) for p in (fixtures, fixtures / 'ksacars', *args.content)]
    arguments += [f'--rounds={args.rounds}'] + (['--time'] if args.time else [])
    required = [DEFAULT_SOURCE / p for p in SLICE_SOURCES] + sorted((DEFAULT_SOURCE / 'tests/slices').glob('*.cs'))
    code, log = _run_managed_project(DEFAULT_SOURCE, 'SliceChecks', required,
        'internal static class Program { static int Main() => SliceChecks.Run([' + ', '.join(map(json.dumps, arguments)) + ']); }')
    print(log)
    sys.exit(code)
