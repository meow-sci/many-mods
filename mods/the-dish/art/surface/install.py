"""Copy the game's textures from out/textures/ to assets/Textures/, at the size each needs: the maps without fine detail
go in at half size, which keeps the release and the repository small.

    blender --background --factory-startup --python-exit-code 1 --python surface/install.py
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import write_png  # noqa: E402

ART = Path(__file__).resolve().parents[1]
SOURCE, TARGET = ART / 'out' / 'textures', ART.parent / 'assets' / 'Textures'
FULL = {'Reflector_Diffuse', 'Reflector_Normal', 'Tower_Diffuse', 'Machinery_Diffuse',
        'Steel_Diffuse', 'Steel_Normal', 'Steel_ORM'}
HALF = {'Reflector_ORM', 'Tower_Normal', 'Tower_ORM', 'Tower_Emissive', 'Machinery_Normal', 'Machinery_ORM',
        'Cabin_Diffuse', 'Cabin_Normal', 'Cabin_ORM'}

TARGET.mkdir(parents=True, exist_ok=True)
for name in sorted(FULL | HALF):
    image = bpy.data.images.load(str(SOURCE / f'{name}.png'))
    image.colorspace_settings.name = 'Non-Color'
    w, h = image.size
    a = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)[::-1, :, :3]
    if name in HALF:
        a = a.reshape(h // 2, 2, w // 2, 2, 3).mean((1, 3))
    write_png(TARGET / f'{name}.png', a)
    bpy.data.images.remove(image)
    print('INSTALLED', name, a.shape[0], (TARGET / f'{name}.png').stat().st_size // 1024, 'KB', flush=True)
