"""dims.json, read and resolved: mirrored twins filled in, names of every mesh, hull and texture. No Blender needed, so
check.py and the Blender scripts share it.
"""
import copy
import json
import os
from pathlib import Path

DEFAULT_ART = Path(__file__).resolve().parent
ART = Path(os.environ.get('KSA_ROVER_ART_ROOT', DEFAULT_ART)).resolve()
ASSETS = ART.parent / 'assets'
MESHES = ASSETS / 'Meshes'
ANIMATIONS = ASSETS / 'Animations'
TEXTURES = ART / 'textures'          # the PNG masters; ooo-launch-complex/art/complex/basis.py --all writes assets/Textures/*.ktx2 from them
OUT = ART / 'out'
MAPS = ('Diffuse', 'Normal', 'ORM')

_FLIP = {'+Y': '-Y', '-Y': '+Y'}


def _mirror_point(p):
    return [p[0], -p[1], p[2]]


def _mirror(part):
    """A left-hand part: the right-hand one with Y negated everywhere."""
    m = copy.deepcopy(part)
    m['side'] = -1
    for s in m['subparts']:
        s['pivot'] = _mirror_point(s['pivot'])
    for c in m['connectors'].values():
        c['at'] = _mirror_point(c['at'])
        c['faces'] = _FLIP.get(c['faces'], c['faces'])
    for h in m['hulls']:
        if 'cylinder' in h and h['cylinder']['axis'] == 'Y':
            cy = h['cylinder']
            cy['from'], cy['to'] = -cy['to'], -cy['from']
        if 'points' in h or 'beam' in h:
            raise ValueError(f"{part['name']}: mirrored parts take box and cylinder hulls only")
        if 'box' in h:
            lo, hi = h['box']['min'], h['box']['max']
            lo[1], hi[1] = -hi[1], -lo[1]
    return m


def load():
    data = json.loads((ART / 'dims.json').read_text())
    parts = data['parts']
    for name, part in list(parts.items()):
        if 'mirrorOf' in part:
            parts[name] = _mirror(parts[part['mirrorOf']])
            parts[name]['mirrorOf'] = part['mirrorOf']
        parts[name].setdefault('side', 1)
        parts[name]['name'] = name
    return data


def mesh_name(part, sub):
    return f'OutOfOptions_Rover_{part}_{sub}'


def hull_name(part, i):
    return f'_ColMesh_OutOfOptions_Rover_{part}_{i + 1}'


def mesh_file(part, collision=False):
    suffix = '_Collision' if collision else ''
    return f'OutOfOptions_Rover_{part}{suffix}.glb'


def texture_name(set_name, which):
    return f'OutOfOptions_Rover_{set_name}_{which}'


def material_name(set_name):
    return f'OutOfOptions_Rover_{set_name}'
