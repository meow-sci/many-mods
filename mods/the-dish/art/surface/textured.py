"""Save out/the-dish-textured.blend: the model wearing its baked game textures, one material per set, as in the game.
Render it with preview.py to check UVs and textures without starting KSA.

    blender --background --factory-startup out/the-dish.blend --python surface/textured.py
"""
from pathlib import Path

import bpy

OUT = Path(__file__).resolve().parents[1] / 'out'
SETS = {'Tower': 'Tower', 'Turret': 'Machinery', 'Hub': 'Machinery', 'Reflector': 'Reflector', 'BackStructure': 'Steel',
        'FocusCabin': 'Cabin'}


def material(name):
    mat = bpy.data.materials.new(f'Game_{name}')
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes['Principled BSDF']

    def image(which, colour):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.image = bpy.data.images.load(str(OUT / 'textures' / f'{name}_{which}.png'))
        node.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
        return node.outputs[0]

    tree.links.new(image('Diffuse', True), bsdf.inputs['Base Color'])
    split = tree.nodes.new('ShaderNodeSeparateColor')
    tree.links.new(image('ORM', False), split.inputs[0])
    tree.links.new(split.outputs[1], bsdf.inputs['Roughness'])
    tree.links.new(split.outputs[2], bsdf.inputs['Metallic'])
    bump = tree.nodes.new('ShaderNodeNormalMap')
    tree.links.new(image('Normal', False), bump.inputs['Color'])
    tree.links.new(bump.outputs[0], bsdf.inputs['Normal'])
    return mat


made = {}
for part, name in SETS.items():
    mesh = bpy.data.objects[f'TheDish_{part}'].data
    made.setdefault(name, None)
    made[name] = made[name] or material(name)
    mesh.polygons.foreach_set('material_index', [0] * len(mesh.polygons))
    mesh.materials.clear()
    mesh.materials.append(made[name])
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'the-dish-textured.blend'))
