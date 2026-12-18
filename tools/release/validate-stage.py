#!/usr/bin/env python3
"""Generic checks every mod's staged folder must pass before release.

    validate-stage.py <stage-dir> --mod-id <id> --project <entry.csproj> [--manifest <mod.toml>]

- the folder is named after the mod id; no symlinks; no empty files
- mod.toml is the source manifest byte for byte; its name is the project's <ModDisplayName>
  (defaults to <ModId>); its version is <Version>; [StarMap].EntryAssembly names a DLL in the folder
- a mod without a [StarMap] table is asset-only: it ships no DLL and every file of its `assets` list
- no host assembly is shipped and the entry .deps.json lists no host library: the loader's
  (StarMap*, 0Harmony) and every assembly the game itself provides - KSA, Brutal.*, Planet.*, and any
  other DLL name found in --host-dir (default: $KSA_DLL_DIR, the pinned game snapshot)
Mod-specific inventory checks belong in the mod's own folder.
"""
import argparse
import json
import os
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

try:
    import tomllib
except ModuleNotFoundError:  # Python < 3.11: minimal reader for the keys checked here.
    tomllib = None

HOST = re.compile(r'^(KSA|Brutal\..*|Planet\..*|StarMap.*|0Harmony|Lib\.Harmony)(\.dll)?$', re.IGNORECASE)


def read_manifest(text):
    if tomllib:
        return tomllib.loads(text)
    data = {}
    current = data
    for line in text.splitlines():
        line = line.strip()
        if not line or line.startswith('#'):
            continue
        if line.startswith('[') and line.endswith(']'):
            current = data.setdefault(line[1:-1].strip(), {})
            continue
        match = re.match(r'([A-Za-z0-9_]+)\s*=\s*"([^"]*)"', line)
        if match:
            current[match.group(1)] = match.group(2)
            continue
        match = re.match(r'([A-Za-z0-9_]+)\s*=\s*\[(.*)\]\s*$', line)
        if match:
            current[match.group(1)] = re.findall(r'"([^"]*)"', match.group(2))
    return data


def project_distribution(project, mod_id):
    root = ET.parse(project).getroot()
    versions = [element.text for element in root.iter('Version')]
    if len(versions) != 1 or not versions[0]:
        raise ValueError(f'{project}: expected exactly one <Version>')
    ids = [element.text for element in root.iter('ModId')]
    if ids != [mod_id]:
        raise ValueError(f'{project}: expected exactly one <ModId> equal to {mod_id!r}')
    names = [element.text for element in root.iter('ModDisplayName')]
    if len(names) > 1:
        raise ValueError(f'{project}: expected at most one <ModDisplayName>')
    display_name = names[0] if names else None
    return versions[0], display_name or mod_id


def host_names(host_dir):
    if not host_dir:
        return set()
    folder = Path(host_dir)
    if not folder.is_dir():
        raise ValueError(f'Host DLL folder {folder} does not exist')
    names = {path.stem.lower() for path in folder.glob('*.dll')}
    if not names:
        raise ValueError(f'Host DLL folder {folder} holds no DLLs')
    return names


def is_host(name, game):
    stem = name[:-4] if name.lower().endswith('.dll') else name
    return HOST.match(stem) is not None or stem.lower() in game


def check_asset_only(stage, files, data):
    dlls = [path.relative_to(stage).as_posix() for path in files if path.suffix.lower() == '.dll']
    if dlls:
        raise ValueError(f'mod.toml has no [StarMap] table, so nothing loads these DLLs: {dlls}')
    assets = data.get('assets') or []
    if not assets:
        raise ValueError('mod.toml has neither a [StarMap] table nor assets')
    missing = [name for name in assets if not (stage / name).is_file()]
    if missing:
        raise ValueError(f'mod.toml assets missing from the stage: {missing}')


def check(stage, mod_id, project, manifest, host_dir=None):
    stage, project, manifest = Path(stage), Path(project), Path(manifest)
    game = host_names(host_dir)
    if stage.name != mod_id:
        raise ValueError(f'Stage folder {stage.name} is not named after mod id {mod_id}')
    paths = list(stage.rglob('*'))
    files = [path for path in paths if path.is_file()]
    if not files:
        raise ValueError('Stage is empty')
    if any(path.is_symlink() for path in paths):
        raise ValueError('Stage contains a symlink')
    empty = [path.relative_to(stage).as_posix() for path in files if path.stat().st_size == 0]
    if empty:
        raise ValueError(f'Stage contains empty files: {empty}')
    host = [path.relative_to(stage).as_posix() for path in files
            if path.suffix.lower() == '.dll' and is_host(path.name, game)]
    if host:
        raise ValueError(f'Host assemblies shipped: {host}')

    staged = stage / 'mod.toml'
    if staged.read_bytes() != manifest.read_bytes():
        raise ValueError('Staged mod.toml differs from source manifest')
    data = read_manifest(staged.read_text())
    version, display_name = project_distribution(project, mod_id)
    if data.get('name') != display_name:
        raise ValueError(f"mod.toml name {data.get('name')!r} differs from ModDisplayName {display_name!r} (defaults to ModId)")
    if data.get('version') != version:
        raise ValueError(f"mod.toml version {data.get('version')!r} differs from project Version {version!r}")
    if 'StarMap' not in data:
        check_asset_only(stage, files, data)
        return
    entry = data['StarMap'].get('EntryAssembly')
    if not entry or not (stage / f'{entry}.dll').is_file():
        raise ValueError(f'[StarMap].EntryAssembly {entry!r} has no DLL in the stage')

    deps = stage / f'{entry}.deps.json'
    if deps.is_file():
        libraries = json.loads(deps.read_text()).get('libraries', {})
        shipped_host = [name for name in libraries if is_host(name.split('/')[0], game)]
        if shipped_host:
            raise ValueError(f'{deps.name} lists host libraries: {shipped_host}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('stage')
    parser.add_argument('--mod-id', required=True)
    parser.add_argument('--project', required=True)
    parser.add_argument('--manifest')
    parser.add_argument('--host-dir', default=os.environ.get('KSA_DLL_DIR'),
                        help='game DLL folder whose assembly names must never ship (default: $KSA_DLL_DIR)')
    args = parser.parse_args()
    check(args.stage, args.mod_id, args.project, args.manifest or Path(args.project).parent / 'mod.toml',
          args.host_dir)
    print(f'PASS: {args.mod_id} stage identity, version and host exclusions')
