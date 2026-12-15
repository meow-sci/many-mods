"""Save art/<Name>.blend, the kept copy of a finished part: the model as the game draws it, one material per set reading
the installed textures in ../assets/Textures by relative path (nothing packed; the scripts rebuild everything else).

    blender --background --factory-startup --python-exit-code 1 out/<Name>.blend --python keep.py
"""
import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402


def game_material(set_name):
    mat = bpy.data.materials.new(spec.material_name(set_name))
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes['Principled BSDF']

    def image(which, colour, y):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.location = (-700, y)
        node.image = bpy.data.images.load(str(spec.TEXTURES / f'{spec.texture_name(set_name, which)}.png'))
        node.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
        return node.outputs[0]

    tree.links.new(image('Diffuse', True, 400), bsdf.inputs['Base Color'])
    split = tree.nodes.new('ShaderNodeSeparateColor')
    split.location = (-350, 50)
    tree.links.new(image('ORM', False, 50), split.inputs[0])
    tree.links.new(split.outputs[1], bsdf.inputs['Roughness'])
    tree.links.new(split.outputs[2], bsdf.inputs['Metallic'])
    nmap = tree.nodes.new('ShaderNodeNormalMap')
    nmap.location = (-350, -300)
    tree.links.new(image('Normal', False, -300), nmap.inputs['Color'])
    tree.links.new(nmap.outputs[0], bsdf.inputs['Normal'])
    if (spec.TEXTURES / f'{spec.texture_name(set_name, "Emissive")}.png').exists():      # lit parts glow as in the game
        tree.links.new(image('Emissive', True, -650), bsdf.inputs['Emission Color'])
        bsdf.inputs['Emission Strength'].default_value = 4.
    return mat


bpy.context.preferences.filepaths.save_version = 0        # no .blend1 backups beside the kept file
data = spec.load()
for name, p in data['parts'].items():
    if name not in bpy.data.collections:
        continue
    mat = game_material(p['set'])
    for o in bpy.data.collections[name].all_objects:
        if o.type == 'MESH' and not o.name.endswith('_VM'):
            o.data.polygons.foreach_set('material_index', [0] * len(o.data.polygons))
            o.data.materials.clear()
            o.data.materials.append(mat)
    for m in [m for m in bpy.data.materials if m.users == 0]:
        bpy.data.materials.remove(m)
    path = spec.ART / f'{name}.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True, relative_remap=True)
    bpy.ops.file.make_paths_relative()
    bpy.ops.wm.save_mainfile(compress=True)
    print('SAVED', path.name, path.stat().st_size // 1024, 'KB', [i.filepath for i in bpy.data.images])
