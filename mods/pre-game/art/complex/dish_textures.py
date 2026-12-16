"""Copy The Dish's baked atlases (mods/the-dish/assets/Textures: our own art, made by its art/surface scripts; the
third-party SketchUp model its docs name was a measuring check only and none of it is in these maps) into the launch
complex's textures, at most 2048 px, as Complex_Dish<Set>_<Map>.png.

    blender --background --factory-startup --python dish_textures.py
"""
import sys
from pathlib import Path

import bpy

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout  # noqa: E402
import materials  # noqa: E402

SRC = layout.MOD.parent / 'the-dish' / 'assets' / 'Textures'
SETS = {'DishTower': 'Tower', 'DishMachinery': 'Machinery', 'DishReflector': 'Reflector', 'DishSteel': 'Steel', 'DishCabin': 'Cabin'}


def main():
    for name, src in SETS.items():
        for which in materials.maps(name):
            im = bpy.data.images.load(str(SRC / f'{src}_{which}.png'))
            im.colorspace_settings.name = 'sRGB' if which == 'Diffuse' else 'Non-Color'
            w = min(im.size[0], materials.TABLE[name][1])
            if im.size[0] != w:
                im.scale(w, w)
            out = layout.TEXTURES / f'{materials.tex_name(name, which)}.png'
            im.filepath_raw = str(out)
            im.file_format = 'PNG'
            im.save()
            print('COPY', src, which, '->', out.name, w, flush=True)


if __name__ == '__main__':
    main()
