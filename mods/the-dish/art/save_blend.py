"""Write art/the-dish.blend, the copy of the model kept in the repository. Two scenes: 'Textured' wears the game's
textures (read from ../assets/Textures), 'Source' has the named surfaces that surface/bake.py paints.

    blender --background --factory-startup --python-exit-code 1 out/the-dish.blend --python save_blend.py
"""
from pathlib import Path

import bpy

ART = Path(__file__).resolve().parent
SETS = {'Tower': 'Tower', 'Turret': 'Machinery', 'Hub': 'Machinery', 'Reflector': 'Reflector', 'BackStructure': 'Steel',
        'FocusCabin': 'Cabin'}


def material(name):
    mat = bpy.data.materials.new(f'TheDish_{name}')
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes['Principled BSDF']

    def image(which, colour, y):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.location = (-700, y)
        node.image = bpy.data.images.load(str(ART.parent / 'assets' / 'Textures' / f'{name}_{which}.png'))
        node.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
        return node.outputs[0]

    tree.links.new(image('Diffuse', True, 400), bsdf.inputs['Base Color'])
    split = tree.nodes.new('ShaderNodeSeparateColor')
    split.location = (-350, 50)
    tree.links.new(image('ORM', False, 50), split.inputs[0])
    tree.links.new(split.outputs[1], bsdf.inputs['Roughness'])
    tree.links.new(split.outputs[2], bsdf.inputs['Metallic'])
    bump = tree.nodes.new('ShaderNodeNormalMap')
    bump.location = (-350, -300)
    tree.links.new(image('Normal', False, -300), bump.inputs['Color'])
    tree.links.new(bump.outputs[0], bsdf.inputs['Normal'])
    return mat


source = bpy.context.scene
source.name = 'Source'
textured = bpy.data.scenes.new('Textured')
textured.world = source.world
copies = {}
for o in source.objects:
    if not o.name.startswith('TheDish_') and o.type not in {'LIGHT', 'CAMERA'}:
        continue
    copy = o.copy()
    copy.name = o.name + '_Textured'
    if o.type == 'MESH':
        copy.data = o.data.copy()
        copy.data.name = copy.name
    textured.collection.objects.link(copy)
    copies[o] = copy
for o, copy in copies.items():
    if o.parent:
        copy.parent = copies[o.parent]
        copy.matrix_parent_inverse = o.matrix_parent_inverse
made = {name: material(name) for name in sorted(set(SETS.values()))}
for part, name in SETS.items():
    mesh = copies[bpy.data.objects[f'TheDish_{part}']].data
    mesh.polygons.foreach_set('material_index', [0] * len(mesh.polygons))
    mesh.materials.clear()
    mesh.materials.append(made[name])
bpy.context.window.scene = textured
path = ART / 'the-dish.blend'
bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True, relative_remap=True)
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_mainfile(compress=True)
print('SAVED', path.name, path.stat().st_size // 1024, 'KB', [i.filepath for i in bpy.data.images][:2])
