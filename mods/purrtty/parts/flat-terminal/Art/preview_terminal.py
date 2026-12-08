"""Render the Flat Terminal previews (Charcoal and Beige) in a throwaway scene.

Run after create_terminal.py. Writes Art/Charcoal-preview.png and Art/Beige-preview.png and
removes its scene, camera and lights again.
"""
from pathlib import Path
import math

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
COLLECTION = 'purrTTY_FlatTerminal'


def render():
    coll = bpy.data.collections[COLLECTION]
    window_scene = bpy.context.window.scene if bpy.context.window else None
    scene = bpy.data.scenes.new('purrTTY_FlatTerminal_Preview')
    scene.collection.children.link(coll)
    scene.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in {
        e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items} \
        else 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x, scene.render.resolution_y = 960, 720
    scene.render.film_transparent = False
    world = bpy.data.worlds.new('purrTTY_FlatTerminal_PreviewWorld')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs['Color'].default_value = (.18, .19, .21, 1)
    world.node_tree.nodes['Background'].inputs['Strength'].default_value = .6
    scene.world = world

    cam_data = bpy.data.cameras.new('purrTTY_FlatTerminal_PreviewCam')
    cam_data.lens = 60
    cam = bpy.data.objects.new('purrTTY_FlatTerminal_PreviewCam', cam_data)
    scene.collection.objects.link(cam)
    cam.location = Vector((.38, -.42, .55))
    cam.rotation_euler = (Vector((0, 0, .015)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam

    extra = [cam, ]
    for name, loc, energy in (('Key', (.6, -.5, .9), 60), ('Fill', (-.7, .2, .5), 20)):
        light = bpy.data.lights.new('purrTTY_FlatTerminal_Preview' + name, 'AREA')
        light.energy = energy
        light.size = .6
        obj = bpy.data.objects.new(light.name, light)
        scene.collection.objects.link(obj)
        obj.location = loc
        obj.rotation_euler = (Vector((0, 0, 0)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        extra.append(obj)

    bezel = bpy.data.objects['purrTTY_FlatTerminal_Bezel_authoring']
    for finish in ('Charcoal', 'Beige'):
        bezel.data.materials[0] = bpy.data.materials['purrTTY_FlatTerminal_' + finish]
        scene.render.filepath = str(ROOT / 'Art' / (finish + '-preview.png'))
        bpy.ops.render.render(write_still=True, scene=scene.name)
    bezel.data.materials[0] = bpy.data.materials['purrTTY_FlatTerminal_Charcoal']

    for obj in extra:
        data = obj.data
        bpy.data.objects.remove(obj, do_unlink=True)
        if isinstance(data, bpy.types.Camera):
            bpy.data.cameras.remove(data)
        else:
            bpy.data.lights.remove(data)
    bpy.data.scenes.remove(scene)
    bpy.data.worlds.remove(world)
    if window_scene is not None:
        bpy.context.window.scene = window_scene


if __name__ == '__main__':
    render()
    print('previews written')
