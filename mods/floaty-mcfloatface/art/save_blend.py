"""Saves a plushie as an openable .blend in models/: the mesh with its material and packed textures, its collision
hulls (hidden, in their own collection), and the studio lights and camera of the previews.

    blender --background --factory-startup --python mods/floaty-mcfloatface/art/save_blend.py -- kiwi-shark

The shapes still come from make_indicators.py, which is what makes the game's GLBs and PNGs: a .blend here is a copy
to open and look at (or to start hand edits from), not the source. Re-run this after changing the script.
"""

import math
import sys
import tempfile
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import make_indicators as mi  # noqa: E402

MODELS = mi.MOD / "models"
# name: (builder, texture painter, material name), as make_indicators.py and assets/FloatyIndicators.xml name them
PLUSHIES = {
    "kiwi-shark": (mi.kiwi_shark, mi.kiwi_shark_textures, "FloatyMcFloatface_KiwiShark_Material"),
}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    names = argv or list(PLUSHIES)
    MODELS.mkdir(parents=True, exist_ok=True)
    for name in names:
        build, paint, mat_name = PLUSHIES[name]
        bpy.ops.wm.read_homefile(use_empty=True)
        with tempfile.TemporaryDirectory() as tmp:
            mi.TEXTURES = Path(tmp)  # never touch the mod's assets: the PNGs are packed into the .blend
            obj, hulls, _ = build()
            maps = paint()
            mat = mi.material(mat_name, (maps["Diffuse"], maps["Normal"], maps["ORM"]))
            for img in (maps["Diffuse"], maps["Normal"], maps["ORM"]):
                img.pack()
                img.filepath = img.filepath_raw = "//textures/" + img.name + ".png"
        obj.data.materials.append(mat)
        coll = bpy.data.collections.new("Collision")
        bpy.context.scene.collection.children.link(coll)
        for key, points in hulls.items():
            hull = mi.hull_object(key, points)
            bpy.context.scene.collection.objects.unlink(hull)
            coll.objects.link(hull)
            hull.display_type = "WIRE"
            hull.hide_render = True
        bpy.context.view_layer.layer_collection.children["Collision"].hide_viewport = True
        mi.studio()
        cam = bpy.context.scene.camera
        cam.location = (0.25, -0.30, 0.12)
        cam.rotation_euler = (-cam.location).to_track_quat("-Z", "Y").to_euler()
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        path = MODELS / f"{name}.blend"
        bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True)
        print(f"wrote {path}")


main()
