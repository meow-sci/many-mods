"""Fast look-and-refine rounds for Wide Dean: builds, textures and renders only that plushie (about 10 s).

    blender --background --factory-startup --python mods/floaty-mcfloatface/art/wide_dean_preview.py

Writes its textures to assets/Textures/FloatyWideDean_*.png and six views to art/previews/wide-dean-*.png, plus the
sheet art/previews/wide-dean.png. The shape and paint live in make_indicators.py (the DEAN_* knobs, wide_dean(),
wide_dean_textures()); re-run make_indicators.py for the GLBs once the look is settled.
"""

import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import make_indicators as mi  # noqa: E402


def main():
    for d in (mi.TEXTURES, mi.PREVIEWS):
        d.mkdir(parents=True, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    obj, _, info = mi.wide_dean()
    maps = mi.wide_dean_textures(info)
    obj.hide_render = True
    camo = mi.studio()
    mi.wide_dean_previews(obj, mi.material("widedean", (maps["Diffuse"], maps["Normal"], maps["ORM"])), camo)
    print(f"wrote {mi.PREVIEWS / 'wide-dean.png'}")


main()
