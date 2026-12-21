"""Assemble the existing cart running-gear GLB and native XML for website previews.

This does not export or change any game assets. The normal showcase renderer
consumes the temporary Blender files just like the other authored assemblies.
"""
import json
import sys
from pathlib import Path
from xml.etree import ElementTree as ET

import bpy
from mathutils import Euler, Matrix, Vector


def vector(element, default):
    return Vector([float(element.get(axis, value)) if element is not None else value
                   for axis, value in zip('XYZ', default)])


def paint(textures):
    material = bpy.data.materials.new('OutOfOptions_Rover_Cart')
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    shader = nodes.get('Principled BSDF')

    def image(channel, color_space):
        node = nodes.new('ShaderNodeTexImage')
        node.image = bpy.data.images.load(str(textures / f'OutOfOptions_Rover_Cart_{channel}.png'))
        node.image.colorspace_settings.name = color_space
        return node.outputs['Color']

    links.new(image('Diffuse', 'sRGB'), shader.inputs['Base Color'])
    orm = nodes.new('ShaderNodeSeparateColor')
    links.new(image('ORM', 'Non-Color'), orm.inputs['Color'])
    links.new(orm.outputs['Green'], shader.inputs['Roughness'])
    links.new(orm.outputs['Blue'], shader.inputs['Metallic'])
    normal = nodes.new('ShaderNodeNormalMap')
    links.new(image('Normal', 'Non-Color'), normal.inputs['Color'])
    links.new(normal.outputs['Normal'], shader.inputs['Normal'])
    return material


def main():
    repo, out = (Path(value).resolve() for value in sys.argv[sys.argv.index('--') + 1:])
    out.mkdir(parents=True, exist_ok=True)
    art = repo / 'mods/ooo-rovers/art'
    assets = art.parent / 'assets'
    xml = ET.parse(assets / 'OutOfOptionsCartGear.xml').getroot()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(assets / 'Meshes/OutOfOptions_Rover_CartGear.glb'))
    sources = {obj.name: obj for obj in bpy.context.scene.objects if obj.type == 'MESH'}
    sources.update({obj.data.name: obj for obj in sources.copy().values()})
    source_objects = set(sources.values())
    material = paint(art / 'textures')
    for obj in source_objects:
        obj.data.materials.clear()
        obj.data.materials.append(material)
    templates = {row.get('Id'): row for row in xml.findall('SubPart')}
    # GLTF import converts (x, y, z) to Blender (x, -z, y). The KSA part frame
    # is (up, lateral, forward); the preview frame is (lateral, forward, up).
    imported_to_ksa = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
    ksa_to_blender = Matrix(((0, 1, 0, 0), (0, 0, 1, 0), (1, 0, 0, 0), (0, 0, 0, 1)))
    manifest = {'parts': [], 'profiles': ['ksa']}
    for part in xml.findall('Part'):
        part_id = part.get('Id').removeprefix('OutOfOptions_Rover_')
        if not part.findall('SubParts/SubPart'):
            continue
        collection = bpy.data.collections.new(part_id)
        bpy.context.scene.collection.children.link(collection)
        for placement in part.findall('SubParts/SubPart'):
            template = templates[placement.get('Ref')]
            transform = placement.find('Transform')
            pos = vector(transform.find('Position'), (0, 0, 0))
            rot = vector(transform.find('Rotation'), (0, 0, 0))
            scale = vector(transform.find('Scale'), (1, 1, 1))
            local = Matrix.Translation(pos) @ Euler(rot, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((*scale, 1))
            for model in template.findall('Components/PartModel'):
                source = sources[model.find('Mesh').get('Ref')]
                obj = bpy.data.objects.new(placement.get('Key'), source.data)
                collection.objects.link(obj)
                obj.matrix_world = ksa_to_blender @ local @ imported_to_ksa @ source.matrix_world
        manifest['parts'].append({'id': part_id, 'label': part.get('DisplayName'), 'source': 'CartGear.blend', 'collection': part_id})
    for obj in source_objects:
        bpy.data.objects.remove(obj, do_unlink=True)
    # Store absolute image paths in the scratch blend so they still refer to the PNG masters.
    bpy.ops.wm.save_as_mainfile(filepath=str(out / 'CartGear.blend'), compress=True, relative_remap=False)
    (out / 'showcase.json').write_text(json.dumps(manifest, indent=2), encoding='utf8')


if __name__ == '__main__':
    main()
